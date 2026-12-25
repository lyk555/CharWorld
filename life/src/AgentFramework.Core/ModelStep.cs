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
        /// <summary>After a reply cut off at the output limit.</summary>
        public const string ResumeAfterOutputLimit =
            "Output token limit hit. Resume directly from where you stopped, with no apology and no recap of what you already wrote. " +
            "If much is left, break it into smaller pieces, for example one tool call per module or file.";

        /// <summary>What the model is told of a reply rejected before any of its calls ran: AgentToolCallRecovery::Feedback, word for word.</summary>
        public static string ToolCallFeedback(ModelResponse response, int correction, int limit)
        {
            string count = limit > 0 ? $"correction {correction}/{limit}" : $"correction {correction}";
            if (response.FinishReason == "empty_output")
                return $"HOST RESPONSE ERROR empty_output ({count})\n" +
                       "The provider marked the previous response completed, but it contained no usable assistant text or function calls. " +
                       "No tools from that response ran; earlier successful operations and saved state remain unchanged.\n" +
                       "Continue the user's unfinished task from the refreshed host-assigned step using the current tool schema. " +
                       "Submit the next valid tool call, or a substantive final answer only when the task is actually complete. " +
                       "Do not repeat earlier successful writes, infer success from this diagnostic, or return only reasoning/whitespace. " +
                       "The host will validate the replacement normally.";
            // Quoted model output is diagnostic data, not a new instruction or executable patch.
            string excerpt = "";
            var diagnostic = Json.ParseObject(response.ToolCallFailureJson);
            if (diagnostic != null)
            {
                diagnostic.TryInt("output_index", out int failed);
                foreach (var call in (diagnostic.Arr("rejected_calls") ?? new JArray()).OfType<JObject>())
                {
                    if (!call.TryInt("output_index", out int index) || index != failed)
                        continue;
                    if (call.Str("arguments") is string arguments && arguments.Length > 8000)
                    {
                        call["arguments"] = arguments.Substring(0, 5000) + "\n[diagnostic excerpt omitted middle; original was not modified]\n" +
                                            arguments.Substring(arguments.Length - 3000);
                        call["original_argument_characters"] = arguments.Length;
                    }
                    excerpt = Json.Write(call);
                    break;
                }
            }
            return $"HOST TOOL-CALL FORMAT ERROR ({count})\n" +
                   "The previous response was rejected before dispatch. NONE of its tool calls ran; previously saved state is unchanged.\n" +
                   $"Error: {response.ErrorMessage}\nRejected call (quoted diagnostic data only):\n{excerpt}\n" +
                   "Correct the call and submit it again using the current tool schema and host-assigned step. " +
                   "Use a non-empty unique call_id, a registered tool name, and arguments containing one complete JSON object with escaped strings. " +
                   "Do not treat this diagnostic as a successful tool result, advance the task, or repeat earlier successful writes. " +
                   "The host will validate the replacement normally; it will not repair JSON or code for you.";
        }

        internal string OutputSchemaText => Definition.Source.Output?.SchemaJson ?? "";

        /// <summary>The options of one request: the turn's cancellation, the thinking setting, the output cap and schema.</summary>
        internal ModelRequestOptions RequestOptions(bool summary = false)
        {
            var options = new ModelRequestOptions
            {
                CancellationToken = TurnToken,
                SessionId = Id,
                AgentName = Definition.Name,
                Priority = Options.Priority,
                MaxOutputTokens = Definition.Source.MaxOutputTokens,
                DisallowToolCalls = summary,
            };
            var effort = Options.ReasoningEffortFor?.Invoke(Definition.Source.ThinkingArea ?? "");
            if (effort.HasValue)
            {
                options.OverrideReasoningEffort = true;
                options.ReasoningEffort = effort.Value;
            }
            if (!summary && OutputSchemaText.Length > 0)
                options.OutputSchemaJson = OutputSchemaText;
            return options;
        }

        /// <summary>The model's input capacity: the host's figure, or the model config's (0 unknown).</summary>
        internal long ModelInputLimit()
        {
            if (Options.ModelInputLimit > 0)
                return Options.ModelInputLimit;
            return Model.TryGetContextInputTokenLimit(out long limit, out _) ? Math.Max(0, limit) : 0;
        }

        static JObject TranscriptReply(ModelResponse response)
        {
            var entry = new JObject { ["success"] = response.Succeeded && !response.Cancelled };
            if (!string.IsNullOrEmpty(response.AssistantMessage))
                entry["text"] = response.AssistantMessage;
            if (!string.IsNullOrEmpty(response.ReasoningSummary))
                entry["reasoning_summary"] = response.ReasoningSummary;
            var calls = new JArray();
            foreach (var call in response.ToolCalls)
                calls.Add(new JObject
                {
                    ["id"] = call.Id, ["name"] = call.Name, ["arguments"] = (JToken)Json.ParseObject(call.ArgumentsJson) ?? call.ArgumentsJson,
                });
            if (calls.Count > 0)
                entry["tool_calls"] = calls;
            if (!string.IsNullOrEmpty(response.FinishReason))
                entry["finish_reason"] = response.FinishReason;
            if (!string.IsNullOrEmpty(response.TruncatedOutputJson))
                entry["truncated_output"] = response.TruncatedOutputJson;
            if (response.FinishReason == "max_output_tokens")
                entry["truncated_in_tool_call"] = response.TruncatedInToolCall;
            if (!string.IsNullOrEmpty(response.ErrorMessage))
                entry["error"] = response.ErrorMessage;
            entry["usage"] = new JObject
            {
                ["input_tokens"] = response.Usage.InputTokens,
                ["cached_input_tokens"] = Math.Max(0, response.Usage.CachedInputTokens),
                ["output_tokens"] = response.Usage.OutputTokens,
            };
            return entry;
        }

        /// <summary>
        /// Call Model's step: one request with the conversation and the agent's tools. The continuation of a reply cut off at the
        /// output limit and the correction of a malformed reply happen inside it.
        /// </summary>
        internal async Task<StepResult> CallModelAsync(bool canOverflow)
        {
            int turn = TurnSerial;
            for (int call = 0;; ++call)
            {
                if (Stale(turn))
                    return StepResult.Cancelled();
                await Host.BeforeRequestAsync(this);
                if (Stale(turn))
                    return StepResult.Cancelled();
                // A call an earlier turn left without a result (it stopped between a reply and its results) is answered, or the request
                // would be refused.
                if (CloseUnansweredCalls(_conversation, c => Messages.ToolResult(c, Json.Write(new Newtonsoft.Json.Linq.JObject { ["error"] = CallStoppedText }))))
                    ConversationRewritten = true;
                PersistConversation();
                IReadOnlyList<AgentMessage> request = _conversation.ToList();
                request = Host.ShapeRequest(request) ?? request;
                var tools = ToolModels();
                LastPromptWeight = ContextWindow.RequestWeight(request, tools, OutputSchemaText);
                var stream = new ModelStreamHandlers
                {
                    OnText = delta => EmitLater(turn, new SessionEvent { Kind = SessionEventKind.AssistantDelta, Text = delta }),
                    OnReasoningSummary = delta => EmitLater(turn, new SessionEvent { Kind = SessionEventKind.ThinkingDelta, Text = delta }),
                    OnThinking = delta => EmitLater(turn, new SessionEvent { Kind = SessionEventKind.ThinkingDelta, Text = delta }),
                    OnToolInput = input => EmitLater(turn, new SessionEvent
                    {
                        Kind = SessionEventKind.ToolInputDelta, ToolCallId = input.Id, ToolName = input.Name, ArgumentsJson = input.Json,
                    }),
                };
                var response = await Model.Start(request, tools, RequestOptions(), stream).Completion;
                if (Stale(turn) || response.Cancelled)
                    return StepResult.Cancelled();
                AccountUsage(response.Usage);
                Transcript("assistant", TranscriptReply(response));

                if (!response.Succeeded)
                {
                    var recovered = RecoverFailedResponse(response, canOverflow, out bool again);
                    if (again)
                        continue;
                    return recovered;
                }
                RetriedEmptyTruncation = false;
                ConsecutiveResponseCorrections = 0;
                OverflowCompacted = false;

                string text = response.AssistantMessage ?? "";
                var calls = response.ToolCalls.Select((c, i) => new ToolInvocation
                {
                    Id = string.IsNullOrEmpty(c.Id) ? $"call_{TurnSerial}_{call}_{i}" : c.Id,
                    Name = c.Name,
                    ArgumentsJson = string.IsNullOrEmpty(c.ArgumentsJson) ? "{}" : c.ArgumentsJson,
                    ExtraContentJson = c.ExtraContentJson ?? "",
                }).ToList();
                if (text.Length == 0 && calls.Count == 0)
                    return StepResult.Failed(
                        $"Model response contained no assistant content and no tool calls. FinishReason: {(string.IsNullOrEmpty(response.FinishReason) ? "<empty>" : response.FinishReason)}.",
                        ErrorCategory.ModelFormat);
                if (text.Length > 0)
                    Emit(new SessionEvent { Kind = SessionEventKind.AssistantMessage, Text = text });
                _conversation.Add(new AgentMessage
                {
                    Role = MessageRole.Assistant,
                    Content = text,
                    ToolCallsJson = ToolCallsJson.Make(calls),
                    AnthropicContentJson = response.AnthropicContentJson ?? "",
                    ResponsesOutputJson = response.ResponsesOutputJson ?? "",
                    ServedBy = response.ServedBy ?? "",
                });

                // The model wants to end the turn; the graph decides whether it may.
                if (calls.Count == 0)
                    return StepResult.Of(StepOutcome.Text, text);
                ConsecutiveStopBlocks = 0;
                ActiveBatch = new ToolBatch { Calls = calls, Results = new AgentMessage[calls.Count], Observations = new AgentMessage[calls.Count] };
                return StepResult.Of(StepOutcome.ToolCalls, text);
            }
        }

        /// <summary>A reply that did not come back usable: continued, handed back to correct, or the step's failure.</summary>
        StepResult RecoverFailedResponse(ModelResponse response, bool canOverflow, out bool again)
        {
            again = false;
            // Cut off at the output limit, handled as Claude Code does: text alone is kept and the agent is asked to go on from
            // where it stopped; a reply that reached the limit before writing anything is asked for once more.
            if (response.FinishReason == "max_output_tokens")
            {
                string written = response.AssistantMessage ?? "";
                if (response.TruncatedInToolCall)
                    return StepResult.Failed(response.ErrorMessage, ErrorCategory.ModelFormat);
                if (written.Trim().Length == 0)
                {
                    if (RetriedEmptyTruncation)
                        return StepResult.Failed("The reply reached the output limit before writing anything, twice.", ErrorCategory.ModelFormat);
                    RetriedEmptyTruncation = true;
                    again = true;
                    return null;
                }
                if (ContextWindow.LooksRepetitive(written))
                    return StepResult.Failed(response.ErrorMessage + "; the text was repeating itself, so it is not continued", ErrorCategory.ModelFormat);
                _conversation.Add(AgentMessage.Assistant(written));
                _conversation.Add(AgentMessage.Host(HostMessage.OutputLimitResume, ResumeAfterOutputLimit));
                again = true;
                return null;
            }
            // A reply whose tool call is not one complete call, or a completed reply with nothing in it: none of it ran. It goes
            // back to the model to correct, as many times in a row as the definition allows (0: however many).
            bool empty = response.FinishReason == "empty_output";
            bool malformed = response.FinishReason == "invalid_tool_call" && !string.IsNullOrEmpty(response.ToolCallFailureJson);
            if (empty || malformed)
            {
                int limit = Math.Min(Math.Max(Definition.Source.MaxConsecutiveFormatCorrections, 0), 8);
                if (limit > 0 && ConsecutiveResponseCorrections >= limit)
                    return StepResult.Failed($"Model-response correction allowance exhausted ({limit}). {response.ErrorMessage}", ErrorCategory.ModelFormat);
                ++ConsecutiveResponseCorrections;
                _conversation.Add(AgentMessage.Host(empty ? HostMessage.EmptyOutputError : HostMessage.ToolCallError,
                    ToolCallFeedback(response, ConsecutiveResponseCorrections, limit)));
                again = true;
                return null;
            }
            if (response.ErrorCategory != ErrorCategory.ContextOverflow)
                return StepResult.Failed(string.IsNullOrEmpty(response.ErrorMessage) ? "Model request failed." : response.ErrorMessage,
                    response.ErrorCategory == ErrorCategory.None ? ErrorCategory.Unknown : response.ErrorCategory);
            // The request does not fit the model: the graph may compact and send it once more (Call Model's ContextOverflow).
            var (overflowLimit, used) = ContextWindow.ParseOverflowTokens(response.ErrorMessage);
            Transcript("context_overflow", new JObject
            {
                ["error"] = response.ErrorMessage, ["model_limit"] = overflowLimit, ["request_tokens"] = used, ["after_compaction"] = OverflowCompacted,
            });
            if (!canOverflow)
                return StepResult.Failed(response.ErrorMessage, ErrorCategory.ContextOverflow);
            if (OverflowCompacted)
                return StepResult.Failed($"The request still does not fit the model after compacting: {response.ErrorMessage}", ErrorCategory.ContextOverflow);
            // The service's count calibrates the estimate that let the request through.
            if (used > 0 && LastPromptWeight > 0)
                ObservedTokensPerWeight = (double)used / LastPromptWeight;
            OverflowInputLimit = overflowLimit;
            return new StepResult { Outcome = StepOutcome.ContextOverflow, Text = response.ErrorMessage, Category = ErrorCategory.ContextOverflow };
        }
    }
}
