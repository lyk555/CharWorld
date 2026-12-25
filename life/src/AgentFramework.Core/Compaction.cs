using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AgentFramework.Model;
using Newtonsoft.Json.Linq;

namespace AgentFramework.Core
{
    public sealed partial class AgentSession
    {
        const int MaxSummaryCharacters = 16000;

        /// <summary>Where compaction starts: after the system prompt and the anchored messages.</summary>
        int CompactionStart()
        {
            int system = _conversation.Count > 0 && _conversation[0].Role == MessageRole.System ? 1 : 0;
            return Math.Min(Math.Max(AnchorCount, system), Math.Max(system, _conversation.Count));
        }

        /// <summary>What the replaced history said, when no summary could be written: the replies' openings and the errors.</summary>
        static string ArchivedNotes(IEnumerable<AgentMessage> messages)
        {
            string notes = "";
            foreach (var message in messages)
            {
                if (message.Role == MessageRole.Assistant && message.Content.Length > 0)
                    notes += "\nAssistant: " + (message.Content.Length > 800 ? message.Content.Substring(0, 800) : message.Content);
                if (message.Role != MessageRole.Tool || !message.Content.StartsWith("{", StringComparison.Ordinal))
                    continue;
                if (Json.ParseObject(message.Content)?.Str("error") is string error)
                    notes += $"\nHistorical error ({message.Name}): {(error.Length > 1600 ? error.Substring(0, 1600) : error)}";
            }
            return notes.Length > 6000 ? notes.Substring(notes.Length - 6000) : notes;
        }

        /// <summary>
        /// Manage Context's step: keeps the conversation inside the model's window, as Claude Code does.
        /// The window is the policy's (200K by default) capped by the model's input capacity. Older tool results are cleared first;
        /// when that does not free enough, the same model writes a handoff summary and everything after the anchors is replaced by one
        /// checkpoint (the summary, then the files read or edited last, the task list and the skills used). A context that refills
        /// within two requests after each of three compactions in a row stops automatic compaction and says what fills it.
        /// force: compact now whatever the size (after the service said a request did not fit).
        /// </summary>
        internal async Task<StepResult> ManageContextAsync(bool force, string summaryInstructions)
        {
            int turn = TurnSerial;
            if (Stale(turn))
                return StepResult.Cancelled();
            if (force)
                OverflowCompacted = true;
            var policy = Definition.Source.Context ?? new ContextPolicy();
            var tools = ToolModels();
            long Weigh(IEnumerable<AgentMessage> messages) => ContextWindow.RequestWeight(messages, tools, OutputSchemaText);

            ++ContextRequestCount;
            long inputLimit = ModelInputLimit();
            // After the service said a request did not fit, the limit it gave is the model's real one.
            if (force && OverflowInputLimit > 0)
                inputLimit = inputLimit > 0 ? Math.Min(inputLimit, OverflowInputLimit) : OverflowInputLimit;
            OverflowInputLimit = 0;
            // The service's own count of the last request sets the estimate right both ways: up when the text packs more tokens than a
            // quarter of its characters, down when it packs fewer or the images cost less than their fixed allowance.
            double calibration = Math.Max(ContextWindow.LowestCalibration, ObservedTokensPerWeight);
            double before = Weigh(_conversation) * calibration;
            bool capacityPressure = inputLimit > 0 && before >= inputLimit;

            if (!policy.Compaction)
            {
                if (force)
                    return StepResult.Failed(
                        "The model said the request does not fit, and this agent keeps its whole history (its Claude Code context management is off), so nothing can be compacted.",
                        ErrorCategory.ContextOverflow);
                if (capacityPressure)
                    return StepResult.Failed(
                        $"Context capacity recovery cannot fit the current requirements, working source and recent exchanges within {inputLimit} input tokens (estimate {Math.Round(before)}). History was retained; narrow the active context or correct the verified model capacity/reserves.",
                        ErrorCategory.ContextOverflow);
                return StepResult.Done();
            }

            // The configured window, capped by the model's input capacity (0 means unknown).
            double limit = policy.ContextTokenLimit;
            if (inputLimit > 0)
                limit = limit > 0 ? Math.Min(limit, inputLimit) : inputLimit;
            if (!force && (limit <= 0 || before < limit))
                return StepResult.Done();

            // Thrashing guard: compaction succeeded but the context refilled to the limit right away.
            bool immediate = LastCompactionRequest >= 0 && ContextRequestCount - LastCompactionRequest <= ContextWindow.ImmediateRefillRequests;
            ConsecutiveImmediateRefills = immediate ? ConsecutiveImmediateRefills + 1 : 0;
            int start = CompactionStart();
            if (ConsecutiveImmediateRefills >= ContextWindow.ThrashingRefills)
                return StepResult.Failed(
                    $"Autocompact is thrashing: the context refilled to its limit ({Math.Round(limit)} tokens) within {ContextWindow.ImmediateRefillRequests} requests after each of the last {ContextWindow.ThrashingRefills} compactions. Largest items: {ContextWindow.LargestMessages(_conversation, start, 3)}. Read large sources in smaller parts or narrow the request; automatic compaction stopped.",
                    ErrorCategory.ContextThrashing);

            // 1. Clear older tool results first; that alone suffices when it frees enough room.
            var clearing = ContextWindow.ClearOldToolResults(_conversation, start, policy.KeepRecentToolResults, policy.ExcludeToolsFromClearing,
                policy.ClearToolInputsOf);
            double afterClearing = Weigh(clearing.Messages) * calibration;
            // Clearing rewrites the cached prefix: one that saves too little is not worth it.
            if (clearing.Cleared > 0 && before - afterClearing < policy.MinClearedTokens)
            {
                clearing = new ContextWindow.Clearing { Messages = _conversation.ToList() };
                afterClearing = before;
            }
            bool CommitClearing()
            {
                if (clearing.Cleared <= 0)
                    return false;
                Archive(clearing.Originals);
                SetConversation(clearing.Messages);
                LastCompactionRequest = ContextRequestCount;
                Transcript("tool_results_cleared", new JObject
                {
                    ["cleared_tool_results"] = clearing.Cleared,
                    ["dropped_images"] = clearing.Images,
                    ["tokens_estimate_before"] = Math.Round(before),
                    ["tokens_estimate_after"] = Math.Round(afterClearing),
                });
                Emit(new SessionEvent { Kind = SessionEventKind.Compacted, Text = "" });
                return true;
            }
            // A forced compaction summarizes: the request it follows did not fit, and the estimate that let it through was wrong.
            if (!force && clearing.Cleared > 0 && afterClearing <= limit * policy.ClearTargetFraction && CommitClearing())
                return StepResult.Done();

            // 2. Summarize: everything after the anchors becomes one checkpoint.
            string snapshot = Host.Snapshot();
            if (string.IsNullOrEmpty(snapshot))
                snapshot = $"SESSION {Id}: the conversation so far is summarized below.";
            string instruction = string.IsNullOrEmpty(policy.SummaryInstruction) ? ContextWindow.DefaultSummaryInstruction : policy.SummaryInstruction;
            if (!string.IsNullOrEmpty(summaryInstructions))
                instruction += "\n\n" + summaryInstructions;
            // The summary request resends the history, so it must fit the model. When the full history does not, summarize the
            // history after tool-result clearing; failing that, the checkpoint keeps notes of the history instead of a summary.
            double instructionTokens = Math.Ceiling(instruction.Length / 4.0) * calibration;
            bool askForSummary = true;
            if (inputLimit > 0 && before + instructionTokens > inputLimit)
                askForSummary = afterClearing + instructionTokens <= inputLimit && CommitClearing();

            int length = _conversation.Count;
            var archived = _conversation.Skip(CompactionStart()).Where(m => m.Kind != HostMessage.ContextCheckpoint && !m.Pinned).ToList();
            string summary = "";
            if (askForSummary)
            {
                // The same history and tools as a normal request (so the cached prefix holds), then the instruction for this request
                // only; the reply may not call tools, and only its text is used.
                var request = _conversation.ToList();
                var ask = AgentMessage.Host(HostMessage.SummaryRequest, instruction);
                ask.RequestScoped = true;
                request.Add(ask);
                LastPromptWeight = Weigh(request);
                var response = await Model.Start(request, tools, RequestOptions(true)).Completion;
                if (Stale(turn) || response.Cancelled)
                    return StepResult.Cancelled();
                string failure = "";
                AccountUsage(response.Usage);
                if (!response.Succeeded)
                    failure = string.IsNullOrEmpty(response.ErrorMessage) ? "The summary request failed." : response.ErrorMessage;
                else
                {
                    summary = (response.AssistantMessage ?? "").Trim();
                    if (summary.Length == 0)
                        failure = "empty summary";
                }
                if (summary.Length > MaxSummaryCharacters)
                    summary = summary.Substring(0, MaxSummaryCharacters) + "\n[summary truncated]";
                var entry = new JObject { ["success"] = failure.Length == 0, ["summary"] = summary };
                if (failure.Length > 0)
                    entry["error"] = failure;
                Transcript("compaction_summary", entry);
            }

            // The plan indexes this exact history; anything else is a stale plan.
            if (_conversation.Count != length)
                return StepResult.Done();
            string checkpoint = summary.Length == 0
                ? $"{snapshot}\nRECENT ARCHIVED NOTES (historical claims; may be superseded; full history remains readable):\n{ArchivedNotes(archived)}"
                : $"{snapshot}\nYOUR HANDOFF SUMMARY (you wrote it just before this archive; where it differs from the state above, the state is authoritative; full history remains readable):\n{summary}";
            // Claude Code: the summary replaces the history; recent files, the task list and loaded skills come back.
            string restored = RestoredContext(_conversation);
            // The summary is archived with the exchanges it replaces, so the history shows what the agent carried forward.
            if (summary.Length > 0)
                archived.Add(AgentMessage.Host(HostMessage.ContextSummary, summary, MessageRole.Assistant));
            Archive(archived);
            SetConversation(ContextWindow.ReplaceWithCheckpoint(_conversation, CompactionStart(), checkpoint + restored));
            LastCompactionRequest = ContextRequestCount;
            Emit(new SessionEvent { Kind = SessionEventKind.Compacted, Text = summary });
            return StepResult.Of(StepOutcome.Compacted, summary);
        }
    }
}
