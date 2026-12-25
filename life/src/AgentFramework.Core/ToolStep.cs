using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgentFramework.Model;
using Newtonsoft.Json.Linq;

namespace AgentFramework.Core
{
    /// <summary>Run Tools' settings, from its node.</summary>
    public sealed class RunToolsOptions
    {
        /// <summary>Null: as the agent's definition says.</summary>
        public ToolOrder? Order;
        public List<JObject> BeforeToolChecks = new List<JObject>();
        public List<JObject> AfterToolChecks = new List<JObject>();
        public List<JObject> AfterToolsChecks = new List<JObject>();
    }

    public sealed partial class AgentSession
    {
        static string TrimForError(string text, int max = 1000)
        {
            string trimmed = (text ?? "").Trim();
            return trimmed.Length <= max ? trimmed : trimmed.Substring(0, max) + "...";
        }

        static string Short(string text, int max = 200)
        {
            string flat = (text ?? "").Replace('\n', ' ').Replace('\r', ' ');
            return flat.Length <= max ? flat : flat.Substring(0, max) + "…";
        }

        /// <summary>The call's arguments as an object; null with what is wrong with them.</summary>
        static JObject CheckArguments(ITool tool, ToolInvocation call, out string error)
        {
            error = null;
            string text = call.ArgumentsJson ?? "";
            if (text.Trim().Length == 0)
            {
                error = $"Tool input is empty. Tool: {call.Name}";
                return null;
            }
            if (!(Json.Parse(text) is JObject args))
            {
                error = $"Tool input is not a JSON object. Tool: {call.Name}. Input starts with: {TrimForError(text)}";
                return null;
            }
            string invalid = JsonSchema.Validate(args, Json.ParseObject(tool.Spec.InputSchemaJson));
            if (invalid != null)
            {
                error = $"Tool input JSON schema validation failed: {invalid} Input starts with: {TrimForError(Json.Write(args))}";
                return null;
            }
            return args;
        }

        async Task<ToolOutcome> Execute(ITool tool, JObject args, ToolInvocation call)
        {
            // Not disposed: the tool may still hold its token (a call stopped or timed out goes on until it notices).
            var stop = CancellationTokenSource.CreateLinkedTokenSource(TurnToken);
            {
                if (stop.IsCancellationRequested)
                    return ToolOutcome.Stopped("The call was stopped.");
                double seconds = tool.Spec.TimeoutSeconds;
                Task<ToolOutcome> running;
                try
                {
                    running = tool.ExecuteAsync(args, new ToolContext { Call = call, Session = this, Cancellation = stop.Token }) ??
                              Task.FromResult(ToolOutcome.Fail("The tool gave no result."));
                }
                catch (Exception e)
                {
                    return ToolOutcome.Fail($"The tool failed: {e.Message}");
                }
                // A stopped turn does not wait for a tool that goes on regardless: what it hands back later is dropped. A call still
                // running at its timeout is reported to the model as timed out (it may try again), then stopped.
                var stopped = new TaskCompletionSource<ToolOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
                using (stop.Token.Register(() => stopped.TrySetResult(ToolOutcome.Stopped("The call was stopped."))))
                {
                    var waits = new List<Task> { running, stopped.Task };
                    Task timeout = null;
                    if (seconds > 0)
                    {
                        timeout = Task.Delay(TimeSpan.FromSeconds(seconds), stop.Token);
                        waits.Add(timeout);
                    }
                    var first = await Task.WhenAny(waits);
                    if (first == running)
                    {
                        try
                        {
                            return await running ?? ToolOutcome.Fail("The tool gave no result.");
                        }
                        catch (OperationCanceledException)
                        {
                            return ToolOutcome.Stopped("The call was stopped.");
                        }
                        catch (Exception e)
                        {
                            return ToolOutcome.Fail($"The tool failed: {e.Message}");
                        }
                    }
                    if (first == timeout && !timeout.IsCanceled)
                    {
                        stop.Cancel();
                        return ToolOutcome.Fail($"The tool did not finish within {seconds} seconds and was stopped.");
                    }
                    return ToolOutcome.Stopped("The call was stopped.");
                }
            }
        }

        /// <summary>A result too long for the conversation is kept as a session file; the model gets its start, its end and where the rest is.</summary>
        string Spill(ITool tool, ToolInvocation call, bool success, string content, out string savedPath)
        {
            savedPath = null;
            var policy = Definition.Source.ToolOutput;
            int limit = policy.LimitFor(tool.Spec);
            // Read keeps its own pages under the limit; what it reads is never kept again.
            if ((!success && !policy.SpillFailures) || limit <= 0 || content.Length <= limit || tool.Spec.Name == "Read")
                return content;
            savedPath = ToolOutputPolicy.SavedOutputPath(call.Id);
            KeepOutput(savedPath, content);
            int head = Math.Min(policy.HeadChars, content.Length);
            int tail = Math.Min(policy.TailChars, content.Length - head);
            bool canRead = Definition.FindTool("Read") != null, canGrep = Definition.FindTool("Grep") != null;
            string howToRead = canRead
                ? $"Read it with Read (file_path \"{savedPath}\", offset and limit for a part){(canGrep ? $", or search it with Grep (glob \"{savedPath}\")" : "")}."
                : $"The full text is kept at {savedPath}.";
            return Json.Write(new JObject
            {
                ["output_saved"] = savedPath,
                ["chars"] = content.Length,
                ["head"] = content.Substring(0, head),
                ["tail"] = tail > 0 ? content.Substring(content.Length - tail) : "",
                ["how_to_read"] = howToRead,
            });
        }

        /// <summary>
        /// Run Tools' step: the tool calls of the last reply. For each call: its arguments against the schema, the checks before
        /// it, the permissions, the call itself (with its timeout), the checks after it; then the results join the conversation in
        /// call order, followed by what the calls showed (their images). A call that cannot run is answered with why, and the turn
        /// goes on; only a broken tool stops it.
        /// </summary>
        internal async Task<StepResult> RunToolsAsync(RunToolsOptions options)
        {
            var batch = ActiveBatch;
            if (batch == null)
                return StepResult.Failed("The last reply asked for no tools.", ErrorCategory.Configuration);
            int turn = TurnSerial;
            var order = options.Order ?? Definition.Source.ToolOrder;
            var calls = batch.Calls;
            // The reply with the calls goes on record before any of them runs (a resumed session closes those calls).
            PersistConversation();
            var feedback = new string[calls.Count];
            string nonRetryableError = "";
            string finalToolMessage = "";

            void Finish(int index, ToolInvocation call, bool success, string content, string fullContent = null, string savedPath = null,
                string finalMessage = null, ToolOutcome outcome = null)
            {
                var message = Messages.ToolResult(call, content);
                batch.Results[index] = message;
                if (outcome != null && success && outcome.Images.Count > 0)
                {
                    var observation = new AgentMessage { Role = MessageRole.User, ObservedToolCallId = call.Id };
                    observation.ContentParts.Add(ContentPart.MakeText(string.IsNullOrEmpty(outcome.ImageNote)
                        ? $"Generated observation from tool call {call.Id}. Its details are in that tool result."
                        : outcome.ImageNote));
                    foreach (var image in outcome.Images)
                    {
                        var part = image.Clone();
                        part.IsObservation = true;
                        if (string.IsNullOrEmpty(part.Detail))
                            part.Detail = "high";
                        observation.ContentParts.Add(part);
                    }
                    batch.Observations[index] = observation;
                }
                // On record at once, so that a turn the process stops during comes back with the results that were in.
                RecordToolResult(message);
                var entry = new JObject
                {
                    ["tool_call_id"] = call.Id, ["name"] = call.Name, ["success"] = success, ["content"] = fullContent ?? content,
                };
                if (savedPath != null)
                    entry["output_saved"] = savedPath;
                if (!string.IsNullOrEmpty(finalMessage))
                    entry["final_message"] = finalMessage;
                if (batch.Observations[index] != null)
                    entry["images"] = Messages.ImageCount(batch.Observations[index]);
                Transcript("tool_result", entry);
                string summary = success ? fullContent ?? content : Json.ParseObject(content)?.Str("error") ?? content;
                Emit(new SessionEvent
                {
                    Kind = SessionEventKind.ToolFinished, ToolCallId = call.Id, ToolName = call.Name, ArgumentsJson = call.ArgumentsJson,
                    Success = success, Text = content, Summary = Short(summary),
                });
            }

            void Refuse(int index, ToolInvocation call, string error) =>
                Finish(index, call, false, Json.Write(new JObject { ["error"] = error }));

            async Task RunOne(int index)
            {
                var call = calls[index];
                var tool = Definition.FindTool(call.Name);
                Emit(new SessionEvent
                {
                    Kind = SessionEventKind.ToolStarted, ToolCallId = call.Id, ToolName = call.Name, ArgumentsJson = call.ArgumentsJson,
                    Summary = Short(call.ArgumentsJson),
                });
                if (tool == null)
                {
                    Refuse(index, call, $"Tool not found: {call.Name}. This call was not executed. Choose an available tool from the current tool schema.");
                    return;
                }
                // Arguments are checked against the schema before any check or permission sees them: an invalid call is answered with
                // what is wrong, and the turn goes on.
                var args = CheckArguments(tool, call, out string invalid);
                if (args == null)
                {
                    Refuse(index, call, invalid);
                    return;
                }
                var before = await Core.Checks.RunAsync(this, Checks, options.BeforeToolChecks,
                    new CheckSubject { Point = CheckPoint.BeforeTool, Call = call });
                if (Stale(turn))
                    return;
                var denied = Core.Checks.Merge(before, CheckVerdict.Deny, CheckVerdict.Block);
                var replaced = before.LastOrDefault(a => a.UpdatedArguments != null);
                if (replaced != null)
                {
                    // Arguments a check put in their place are checked as the model's were.
                    call = call.Clone();
                    call.ArgumentsJson = Json.Write(replaced.UpdatedArguments);
                    args = CheckArguments(tool, call, out invalid);
                    if (args == null)
                    {
                        Refuse(index, calls[index], $"A check replaced the arguments with ones that do not fit the tool: {invalid}");
                        return;
                    }
                }
                // Permissions: Claude Code's dontAsk. The definition's tools are allowed; its deny rules, the checks and the host's
                // hook may refuse a call.
                string refusal = Definition.Source.Permissions?.Decide(call);
                if (refusal == null && denied.Any)
                    refusal = denied.Reasons.Length > 0 ? denied.Reasons : "The tool call was not permitted.";
                if (refusal == null && Options.PermissionHook != null)
                {
                    try
                    {
                        refusal = Options.PermissionHook(this, call);
                    }
                    catch (Exception e)
                    {
                        refusal = $"The permission hook failed: {e.Message}";
                    }
                }
                if (!string.IsNullOrEmpty(refusal))
                {
                    Refuse(index, call, refusal);
                    return;
                }

                var outcome = await Execute(tool, args, call);
                if (Stale(turn))
                    return;
                // A failure goes back to the model as {"error": ...}; what the tool said besides, as diagnostics.
                string content;
                if (outcome.Success)
                    content = string.IsNullOrEmpty(outcome.Result) ? "{}" : outcome.Result;
                else
                {
                    var error = new JObject { ["error"] = string.IsNullOrEmpty(outcome.Error) ? "The tool failed." : outcome.Error };
                    if (!string.IsNullOrEmpty(outcome.Result) && outcome.Result != "{}")
                        error["diagnostics"] = outcome.Result;
                    content = Json.Write(error);
                }
                var after = await Core.Checks.RunAsync(this, Checks, options.AfterToolChecks, new CheckSubject
                {
                    Point = CheckPoint.AfterTool, Call = call, ResultSuccess = outcome.Success, ResultContent = content,
                });
                if (Stale(turn))
                    return;
                var reviewed = Core.Checks.Merge(after, CheckVerdict.Block, CheckVerdict.Deny);
                feedback[index] = string.Join("\n\n", new[] { denied.Context, reviewed.Context, reviewed.Reasons }.Where(p => p.Length > 0));
                string updated = after.LastOrDefault(a => a.UpdatedResult != null)?.UpdatedResult;
                if (updated != null && outcome.Success)
                    content = updated;
                if (outcome.Success && !string.IsNullOrEmpty(outcome.FinalMessage))
                    finalToolMessage = outcome.FinalMessage;
                if (!outcome.Success && !outcome.Retryable && !outcome.Cancelled && nonRetryableError.Length == 0)
                    nonRetryableError = $"Tool '{call.Name}' cannot be executed and will not be retried: " +
                                        (string.IsNullOrEmpty(outcome.Error) ? "non-retryable tool infrastructure failure" : outcome.Error);
                string shown = Spill(tool, call, outcome.Success, content, out string savedPath);
                Finish(index, call, outcome.Success, shown, content, savedPath, outcome.FinalMessage, outcome);
            }

            // Claude Code's order: consecutive calls that may run together do (read-only tools, Agent); every other call runs
            // alone, in order.
            bool Together(int index) => Definition.FindTool(calls[index].Name)?.Spec.RunsTogether == true;
            for (int first = 0; first < calls.Count;)
            {
                int end = first + 1;
                if (order == ToolOrder.AllTogether)
                    end = calls.Count;
                else if (order == ToolOrder.ClaudeCode && Together(first))
                    while (end < calls.Count && Together(end))
                        ++end;
                await Task.WhenAll(Enumerable.Range(first, end - first).Select(RunOne));
                if (Stale(turn))
                    return StepResult.Cancelled();
                first = end;
                if (nonRetryableError.Length > 0)
                {
                    // The turn is failing: the remaining calls are recorded as not executed, so every call still has a result.
                    for (int skipped = first; skipped < calls.Count; ++skipped)
                        Refuse(skipped, calls[skipped], "Not executed: an earlier call in this response failed and the run is stopping.");
                    break;
                }
            }

            ActiveBatch = null;
            for (int i = 0; i < calls.Count; ++i)
                _conversation.Add(batch.Results[i] ?? Messages.ToolResult(calls[i], "{\"error\":\"The call produced no result.\"}"));
            // What the calls showed comes after every result of the reply (the results follow the reply directly); then the pictures are
            // kept within the definition's budget (older observations retired), and a rewrite goes on record whole.
            int newObservations = _conversation.Count;
            foreach (var observation in batch.Observations)
                if (observation != null)
                    _conversation.Add(observation);
            if (_conversation.Count > newObservations && ImageBudgets.Fit(_conversation, newObservations, Definition.Source.Images))
                ConversationRewritten = true;
            if (nonRetryableError.Length > 0)
                return StepResult.Failed(nonRetryableError, ErrorCategory.ToolInfrastructure);
            if (finalToolMessage.Length > 0)
                return StepResult.Of(StepOutcome.EndTurn, finalToolMessage);
            // What the checks said, shown after this reply's results.
            foreach (string text in feedback)
                if (!string.IsNullOrEmpty(text))
                    AppendMessage(AgentMessage.Host(HostMessage.CheckContext, text));
            var ended = Core.Checks.Merge(await Core.Checks.RunAsync(this, Checks, options.AfterToolsChecks,
                new CheckSubject { Point = CheckPoint.AfterTools }), CheckVerdict.Block, CheckVerdict.Deny);
            if (Stale(turn))
                return StepResult.Cancelled();
            return ended.Any ? StepResult.Of(StepOutcome.EndTurn, ended.Reasons) : StepResult.Done();
        }
    }
}
