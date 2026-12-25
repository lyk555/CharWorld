using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgentFramework.Model;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace AgentFramework.Core.Tests
{
    /// <summary>One request a test model was sent.</summary>
    sealed class SentRequest
    {
        public List<AgentMessage> Messages;
        public List<ModelTool> Tools;
        public ModelRequestOptions Options;
        public int Number;

        public string System => Messages.Count > 0 && Messages[0].Role == MessageRole.System ? Messages[0].Content : "";
        public AgentMessage Last => Messages[Messages.Count - 1];
    }

    /// <summary>
    /// A scripted model for the session tests: it answers each request with the next reply of its script (a function of the request,
    /// so a reply can be anything a real provider gives back, failures included), records what it was sent, streams the text and
    /// answers later, as a network model does. Calls without an id get call_&lt;request&gt;_&lt;n&gt;.
    /// </summary>
    sealed class TestModel : IModelProvider
    {
        readonly object _lock = new object();
        readonly Queue<Func<SentRequest, CancellationToken, Task<ModelResponse>>> _script = new Queue<Func<SentRequest, CancellationToken, Task<ModelResponse>>>();
        int _count;

        public TestModel(params Func<SentRequest, ModelResponse>[] replies)
        {
            foreach (var reply in replies)
                Then(reply);
        }

        public ModelConfig Config { get; } = new ModelConfig { Name = "test-model", EndpointUrl = "test://model" };
        public readonly List<SentRequest> Requests = new List<SentRequest>();
        /// <summary>Answers requests once the script is used up (instead of failing them).</summary>
        public Func<SentRequest, CancellationToken, Task<ModelResponse>> Otherwise;
        public long InputLimit;

        public TestModel Then(Func<SentRequest, ModelResponse> reply)
        {
            _script.Enqueue((r, c) => Task.FromResult(reply(r)));
            return this;
        }

        public TestModel ThenAsync(Func<SentRequest, CancellationToken, Task<ModelResponse>> reply)
        {
            _script.Enqueue(reply);
            return this;
        }

        public bool TryGetContextInputTokenLimit(out long limit, out string error)
        {
            limit = InputLimit;
            error = "";
            return true;
        }

        public ModelCall Start(IReadOnlyList<AgentMessage> messages, IReadOnlyList<ModelTool> tools, ModelRequestOptions options = null,
            ModelStreamHandlers stream = null)
        {
            options = options ?? new ModelRequestOptions();
            SentRequest request;
            Func<SentRequest, CancellationToken, Task<ModelResponse>> answer;
            lock (_lock)
            {
                request = new SentRequest
                {
                    Messages = messages.Select(m => m.Clone()).ToList(),
                    Tools = (tools ?? Array.Empty<ModelTool>()).ToList(),
                    Options = options,
                    Number = ++_count,
                };
                Requests.Add(request);
                answer = _script.Count > 0 ? _script.Dequeue() : Otherwise;
            }
            var cancel = CancellationTokenSource.CreateLinkedTokenSource(options.CancellationToken);
            var task = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(1, cancel.Token);
                    var response = answer == null
                        ? new ModelResponse { FinishReason = "script_exhausted", ErrorMessage = $"The script has no reply for request {request.Number}.", ErrorCategory = ErrorCategory.InvalidRequest }
                        : await answer(request, cancel.Token);
                    int index = 0;
                    foreach (var call in response.ToolCalls)
                        if (string.IsNullOrEmpty(call.Id))
                            call.Id = $"call_{request.Number}_{++index}";
                    if (response.Usage.ModelCalls == 0)
                        response.Usage.ModelCalls = 1;
                    response.ServedBy = Config.EndpointUrl;
                    if (response.Succeeded && response.AssistantMessage.Length > 0)
                        stream?.OnText?.Invoke(response.AssistantMessage);
                    if (response.ReasoningSummary.Length > 0)
                        stream?.OnReasoningSummary?.Invoke(response.ReasoningSummary);
                    return response;
                }
                catch (OperationCanceledException)
                {
                    return ModelProviderExtensions.CancelledResponse("");
                }
            });
            return new ModelCall(task, cancel);
        }
    }

    static class Reply
    {
        public static ModelResponse Text(string text, long input = 0, long output = 0, long cached = 0) => new ModelResponse
        {
            Succeeded = true,
            AssistantMessage = text,
            FinishReason = "stop",
            Usage = new ModelUsage { InputTokens = input, OutputTokens = output, CachedInputTokens = cached, ModelCalls = 1 },
        };

        public static ModelResponse Call(string name, object arguments, string id = "", string text = "") =>
            Calls(text, (id, name, arguments));

        public static ModelResponse Calls(params (string Id, string Name, object Arguments)[] calls) => Calls("", calls);

        public static ModelResponse Calls(string text, params (string Id, string Name, object Arguments)[] calls)
        {
            var response = new ModelResponse { Succeeded = true, AssistantMessage = text, FinishReason = "tool_calls", Usage = new ModelUsage { ModelCalls = 1 } };
            foreach (var call in calls)
                response.ToolCalls.Add(new ToolCall
                {
                    Id = call.Id ?? "",
                    Name = call.Name,
                    ArgumentsJson = call.Arguments is string s ? s : Json.Write(JToken.FromObject(call.Arguments ?? new { })),
                });
            return response;
        }

        public static ModelResponse WithUsage(this ModelResponse response, long input, long output, long cached = 0)
        {
            response.Usage = new ModelUsage { InputTokens = input, OutputTokens = output, CachedInputTokens = cached, ModelCalls = 1 };
            return response;
        }

        public static ModelResponse Failure(ErrorCategory category, string message, string finishReason = "error") => new ModelResponse
        {
            Succeeded = false, ErrorCategory = category, ErrorMessage = message, FinishReason = finishReason,
        };
    }

    static class Tools
    {
        static ToolSpec Spec(string name, string description, string schema, bool readOnly, bool? together = null) => new ToolSpec
        {
            Name = name, Description = description, InputSchemaJson = schema, ReadOnly = readOnly, ConcurrencySafe = together,
        };

        public const string EchoSchema = "{\"type\":\"object\",\"properties\":{\"text\":{\"type\":\"string\"}},\"required\":[\"text\"]}";

        /// <summary>A read-only tool that hands its text back.</summary>
        public static readonly ITool Echo = new FunctionTool(Spec("echo", "Hands the text back.", EchoSchema, true),
            (args, context) => ToolOutcome.Ok(new JObject { ["echo"] = args.Str("text") }));

        /// <summary>A read-only tool whose result is size characters long.</summary>
        public static readonly ITool Big = new FunctionTool(
            Spec("big", "Returns a long text.", "{\"type\":\"object\",\"properties\":{\"size\":{\"type\":\"integer\"}},\"required\":[\"size\"]}", true),
            (args, context) => ToolOutcome.Ok(new string('x', args.TryInt("size", out int size) ? size : 0)));

        public static ITool Make(string name, Func<JObject, ToolContext, Task<ToolOutcome>> execute, bool readOnly = false, bool? together = null,
            double timeoutSeconds = 0, string schema = "{\"type\":\"object\",\"properties\":{}}") =>
            new FunctionTool(new ToolSpec
            {
                Name = name, Description = name, InputSchemaJson = schema, ReadOnly = readOnly, ConcurrencySafe = together, TimeoutSeconds = timeoutSeconds,
            }, execute);
    }

    static class Support
    {
        public static AgentDefinition Agent(string name = "tester", string prompt = "You are a test agent.", params string[] tools) =>
            new AgentDefinition { Name = name, SystemPrompt = prompt, Tools = tools.ToList() };

        public static SessionOptions Options(IModelProvider model, params ITool[] hostTools) => new SessionOptions
        {
            Model = model,
            ToolProviders = new List<IToolProvider> { new ToolProvider(hostTools) },
        };

        public static AgentSession Session(AgentDefinition definition, IModelProvider model, params ITool[] hostTools) =>
            AgentSession.Create(definition, Options(model, hostTools));

        public static T Wait<T>(Task<T> task, int timeoutMs = 20000)
        {
            Assert.That(task.Wait(timeoutMs), Is.True, "finishes in time");
            return task.Result;
        }

        public static TurnResult Run(AgentSession session, string text) => Wait(session.RunAsync(text));

        public static TurnResult Idle(AgentSession session) => Wait(session.WhenIdleAsync());

        /// <summary>The conversation's shape: each message's role, with its host kind.</summary>
        public static List<string> Shape(IEnumerable<AgentMessage> messages) =>
            messages.Select(m => m.Kind != HostMessage.None ? $"{MessageNames.Role(m.Role)}:{MessageNames.Host(m.Kind)}"
                : !string.IsNullOrEmpty(m.ObservedToolCallId) ? "user:observation" : MessageNames.Role(m.Role)).ToList();

        public sealed class Result
        {
            public string Name;
            public bool IsError;
            public JObject Json;
            public override string ToString() => $"{Name} {(IsError ? "error" : "ok")} {Json}";
        }

        public static List<Result> ToolResults(AgentSession session) =>
            session.Conversation.Where(m => m.Role == MessageRole.Tool).Select(m => new Result
            {
                Name = m.Name,
                IsError = Messages.IsError(m),
                Json = Json.ParseObject(m.Content) ?? new JObject { ["text"] = m.Content },
            }).ToList();

        public static JObject J(string json) => Json.ParseObject(json);

        public static bool Same(JToken a, JToken b) => JToken.DeepEquals(a, b);

        /// <summary>A sink that keeps every record.</summary>
        public sealed class Recorder
        {
            readonly object _lock = new object();
            public readonly List<JObject> Records = new List<JObject>();
            public void Sink(JObject record)
            {
                lock (_lock)
                    Records.Add((JObject)record.DeepClone());
            }

            public List<string> Types(string sessionId = null)
            {
                lock (_lock)
                    return Records.Where(r => sessionId == null || r.Str("session_id") == sessionId).Select(r => r.Str("type")).ToList();
            }

            public JObject First(string type)
            {
                lock (_lock)
                    return Records.FirstOrDefault(r => r.Str("type") == type);
            }

            public List<JObject> All(string type)
            {
                lock (_lock)
                    return Records.Where(r => r.Str("type") == type).ToList();
            }
        }

        public static readonly byte[] TinyPng = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");
    }
}
