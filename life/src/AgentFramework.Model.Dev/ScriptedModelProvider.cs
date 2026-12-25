using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AgentFramework.Model.Dev
{
    public sealed class ScriptedToolCall
    {
        public string Tool = "";
        public string ArgumentsJson = "{}";

        public ScriptedToolCall() { }

        public ScriptedToolCall(string tool, string argumentsJson = "{}")
        {
            Tool = tool;
            ArgumentsJson = argumentsJson;
        }
    }

    /// <summary>One answer of a scripted model.</summary>
    public sealed class ScriptedReply
    {
        /// <summary>Answers only a request whose last message contains this; empty answers the next request in order.</summary>
        public string WhenLastMessageContains = "";
        public string Text = "";
        public List<ScriptedToolCall> ToolCalls = new List<ScriptedToolCall>();
        /// <summary>Fails the request as this kind of error instead of answering.</summary>
        public ErrorCategory Failure = ErrorCategory.None;
        /// <summary>How long the answer takes; the text streams in pieces over that time.</summary>
        public double Seconds;
        /// <summary>
        /// How long the tool calls take to write, after the text: their input streams in pieces over that time (OnToolInput), as
        /// a model writing code does; 0: they come whole.
        /// </summary>
        public double ToolSeconds;
        public int InputTokens;
        public int OutputTokens;
    }

    /// <summary>The script a ScriptedModelProvider answers from.</summary>
    public sealed class ModelScript
    {
        public List<ScriptedReply> Replies = new List<ScriptedReply>();
        /// <summary>What every request gets once the script is used up; empty fails them.</summary>
        public string ReplyWhenExhausted = "";
    }

    /// <summary>A model that answers from a script: for tests, demos and recorded walkthroughs. Each provider starts at the script's top.</summary>
    public sealed class ScriptedModelProvider : IModelProvider
    {
        readonly object _lock = new object();
        readonly HashSet<int> _used = new HashSet<int>();
        int _calls;

        public ScriptedModelProvider(ModelScript script, ModelConfig config = null)
        {
            Script = script ?? new ModelScript();
            Config = config ?? new ModelConfig { Name = "scripted", EndpointUrl = "scripted://model" };
        }

        public ModelScript Script { get; }
        public ModelConfig Config { get; }

        /// <summary>Every request this provider was sent, as it was sent.</summary>
        public readonly List<IReadOnlyList<AgentMessage>> Requests = new List<IReadOnlyList<AgentMessage>>();

        /// <summary>The tools each request offered, by the same index as Requests.</summary>
        public readonly List<IReadOnlyList<ModelTool>> RequestTools = new List<IReadOnlyList<ModelTool>>();

        public bool TryGetContextInputTokenLimit(out long limit, out string error) => Config.ResolveContextInputTokenLimit(out limit, out error);

        static string LastText(IReadOnlyList<AgentMessage> messages)
        {
            if (messages.Count == 0)
                return "";
            var last = messages[messages.Count - 1];
            return last.Content + string.Concat(last.ContentParts.Select(p => p.Text));
        }

        ScriptedReply NextReply(IReadOnlyList<AgentMessage> messages)
        {
            string last = LastText(messages);
            // A reply waiting for this message first, then the next reply in order.
            foreach (bool matching in new[] { true, false })
                for (int index = 0; index < Script.Replies.Count; ++index)
                {
                    var reply = Script.Replies[index];
                    bool conditional = !string.IsNullOrEmpty(reply.WhenLastMessageContains);
                    if (_used.Contains(index) || conditional != matching || (conditional && !last.Contains(reply.WhenLastMessageContains)))
                        continue;
                    _used.Add(index);
                    return reply;
                }
            return null;
        }

        public ModelCall Start(IReadOnlyList<AgentMessage> messages, IReadOnlyList<ModelTool> tools, ModelRequestOptions options = null,
            ModelStreamHandlers stream = null)
        {
            options = options ?? new ModelRequestOptions();
            stream = stream ?? new ModelStreamHandlers();
            var snapshot = messages.Select(m => m.Clone()).ToList();
            ScriptedReply reply;
            var response = new ModelResponse();
            lock (_lock)
            {
                Requests.Add(snapshot);
                RequestTools.Add((tools ?? new List<ModelTool>()).ToList());
                reply = NextReply(snapshot);
                ++_calls;
                if (reply != null && reply.Failure != ErrorCategory.None)
                {
                    response.ErrorCategory = reply.Failure;
                    response.FinishReason = "scripted_failure";
                    response.ErrorMessage = "Scripted failure: " + reply.Failure;
                }
                else if (reply != null || !string.IsNullOrEmpty(Script.ReplyWhenExhausted))
                {
                    response.Succeeded = true;
                    response.AssistantMessage = reply != null ? reply.Text : Script.ReplyWhenExhausted;
                    foreach (var call in reply?.ToolCalls ?? new List<ScriptedToolCall>())
                        response.ToolCalls.Add(new ToolCall { Id = "scripted_" + Guid.NewGuid().ToString("N"), Name = call.Tool, ArgumentsJson = call.ArgumentsJson });
                    response.FinishReason = response.ToolCalls.Count == 0 ? "stop" : "tool_calls";
                    response.Usage.InputTokens = reply?.InputTokens ?? 0;
                    response.Usage.OutputTokens = reply?.OutputTokens ?? 0;
                }
                else
                {
                    response.ErrorCategory = ErrorCategory.InvalidRequest;
                    response.FinishReason = "script_exhausted";
                    response.ErrorMessage = $"The script has no reply for request {_calls}.";
                }
            }
            response.Usage.ModelCalls = 1;
            response.ServedBy = Config.EndpointUrl;
            var cancel = CancellationTokenSource.CreateLinkedTokenSource(options.CancellationToken);
            double seconds = reply?.Seconds ?? 0;
            var task = AnswerAsync(response, seconds, reply?.ToolSeconds ?? 0, stream, cancel.Token, options.CancellationMessage);
            return new ModelCall(task, cancel);
        }

        static async Task<ModelResponse> AnswerAsync(ModelResponse response, double seconds, double toolSeconds, ModelStreamHandlers stream,
            CancellationToken cancel, string cancelMessage)
        {
            // Always later, as a network model answers; the text streams in step with the time the reply takes.
            string text = response.AssistantMessage;
            int shown = 0;
            var started = DateTime.UtcNow;
            try
            {
                do
                {
                    await Task.Delay(seconds > 0 ? 15 : 1, cancel).ConfigureAwait(false);
                    double fraction = seconds <= 0 ? 1 : Math.Min(1, (DateTime.UtcNow - started).TotalSeconds / seconds);
                    int now = (int)Math.Floor(text.Length * fraction);
                    if (response.Succeeded && now > shown)
                    {
                        stream.OnText?.Invoke(text.Substring(shown, now - shown));
                        shown = now;
                    }
                    if (fraction >= 1)
                        break;
                } while (true);
                // Then the calls, one after the other, each over its share of the time by its length.
                if (response.Succeeded && toolSeconds > 0 && stream.OnToolInput != null && response.ToolCalls.Count > 0)
                {
                    int total = Math.Max(1, response.ToolCalls.Sum(c => (c.ArgumentsJson ?? "").Length));
                    for (int i = 0; i < response.ToolCalls.Count; ++i)
                    {
                        var call = response.ToolCalls[i];
                        string json = call.ArgumentsJson ?? "";
                        double share = toolSeconds * json.Length / total;
                        var begun = DateTime.UtcNow;
                        int sent = 0;
                        while (sent < json.Length)
                        {
                            await Task.Delay(15, cancel).ConfigureAwait(false);
                            double f = share <= 0 ? 1 : Math.Min(1, (DateTime.UtcNow - begun).TotalSeconds / share);
                            // At least eight pieces however late the waits come back (a busy machine: one wait took all the time).
                            int now = Math.Max(sent + 1, Math.Min((int)Math.Floor(json.Length * f), sent + Math.Max(1, json.Length / 8)));
                            sent = Math.Min(json.Length, now);
                            stream.OnToolInput(new ToolInputSoFar { Index = i, Id = call.Id, Name = call.Name, Json = json.Substring(0, sent) });
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                return ModelProviderExtensions.CancelledResponse(cancelMessage);
            }
            return response;
        }
    }
}
