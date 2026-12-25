using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using static AgentFramework.Model.Tests.TestSupport;

namespace AgentFramework.Model.Tests
{
    public class AnthropicTests
    {
        // A reply that thinks, says something and calls two tools, as the API returns it.
        const string ToolReply = """
            {"id":"msg_1","type":"message","role":"assistant","model":"fixture","content":[
            {"type":"thinking","thinking":"Read the document first.","signature":"sig-fixture"},
            {"type":"text","text":"正在读取"},
            {"type":"tool_use","id":"toolu_1","name":"scene_document_read","input":{"id":"first"}},
            {"type":"tool_use","id":"toolu_2","name":"scene_document_read","input":{"id":"missing"}}],
            "stop_reason":"tool_use","usage":{"input_tokens":20,"cache_read_input_tokens":100,"cache_creation_input_tokens":5,"output_tokens":30}}
            """;

        static ModelConfig Config() => new ModelConfig
        {
            Protocol = ModelProtocol.AnthropicMessages,
            EndpointUrl = "https://api.deepseek.com/anthropic/v1/messages",
            Model = "deepseek-v4-pro",
        };

        static HttpModelProvider Provider(ModelConfig config) => new HttpModelProvider(config);

        // The content blocks of a request's message Index (empty when there is no such message).
        static List<JToken> Blocks(JObject request, int index)
        {
            var messages = request.Arr("messages");
            if (messages == null || index < 0 || index >= messages.Count)
                return new List<JToken>();
            var content = (messages[index] as JObject).Arr("content");
            return content == null ? new List<JToken>() : content.ToList();
        }

        static string Field(JToken block, string name) => (block as JObject).Str(name) ?? "";

        static ModelTool ReadTool() =>
            new ModelTool("scene.document_read", "Reads a document.", """{"type":"object","properties":{"id":{"type":"string"}}}""");

        // A conversation that has everything: the system prompt, an image, a replayed reply with its thinking, two results of one
        // step (one failed), the observation of the first and a request-scoped note.
        static List<AgentMessage> Conversation()
        {
            var user = AgentMessage.User("Build from image");
            user.ContentParts = new List<ContentPart>
                { ContentPart.MakeText(user.Content), ContentPart.MakeImageBytes(new byte[] { 1, 2, 3 }, "image/png") };
            var reply = new ModelResponse();
            AnthropicProtocol.ParseResponse(ToolReply, reply);
            var assistant = AgentMessage.Assistant(reply.AssistantMessage);
            assistant.AnthropicContentJson = reply.AnthropicContentJson;
            var result = AgentMessage.Make(MessageRole.Tool, "{\"ok\":true}");
            result.ToolCallId = "toolu_1";
            var failed = AgentMessage.Make(MessageRole.Tool, "{\"error\":\"no such id\"}");
            failed.ToolCallId = "toolu_2";
            var observation = new AgentMessage { ObservedToolCallId = "toolu_1" };
            observation.ContentParts = new List<ContentPart>
            {
                ContentPart.MakeText("Generated observation from tool call toolu_1."),
                ContentPart.MakeImageUrl("data:image/jpeg;base64,/9j/"),
            };
            var note = AgentMessage.User("WORKSPACE: revision=4");
            note.RequestScoped = true;
            return new List<AgentMessage> { AgentMessage.System("rules"), user, assistant, result, failed, observation, note };
        }

        // The events of a reply that thinks, says hello and calls a tool whose input streams in two pieces.
        internal static string StreamEvents(string stopReason, string secondInputPiece = """ \"first\"}""")
        {
            string[] lines =
            {
                "event: message_start",
                """data: {"type":"message_start","message":{"id":"msg_s","type":"message","role":"assistant","content":[],"model":"fixture","stop_reason":null,"usage":{"input_tokens":10,"cache_read_input_tokens":90,"output_tokens":1}}}""",
                "event: ping", """data: {"type":"ping"}""",
                """data: {"type":"content_block_start","index":0,"content_block":{"type":"thinking","thinking":""}}""",
                """data: {"type":"content_block_delta","index":0,"delta":{"type":"thinking_delta","thinking":"先读"}}""",
                """data: {"type":"content_block_delta","index":0,"delta":{"type":"thinking_delta","thinking":"文档"}}""",
                """data: {"type":"content_block_delta","index":0,"delta":{"type":"signature_delta","signature":"sig-stream"}}""",
                """data: {"type":"content_block_stop","index":0}""",
                """data: {"type":"content_block_start","index":1,"content_block":{"type":"text","text":""}}""",
                """data: {"type":"content_block_delta","index":1,"delta":{"type":"text_delta","text":"你好"}}""",
                """data: {"type":"content_block_stop","index":1}""",
                """data: {"type":"content_block_start","index":2,"content_block":{"type":"tool_use","id":"toolu_s","name":"scene_read","input":{}}}""",
                """data: {"type":"content_block_delta","index":2,"delta":{"type":"input_json_delta","partial_json":"{\"id\":"}}""",
                """data: {"type":"content_block_delta","index":2,"delta":{"type":"input_json_delta","partial_json":""" + "\"" + secondInputPiece +
                "\"}}",
                """data: {"type":"content_block_stop","index":2}""", "event: message_delta",
                """data: {"type":"message_delta","delta":{"stop_reason":""" + "\"" + stopReason +
                "\",\"stop_sequence\":null},\"usage\":{\"output_tokens\":42}}",
                "event: message_stop", """data: {"type":"message_stop"}""",
            };
            var events = "";
            foreach (string line in lines)
                events += line + (line.StartsWith("event:", StringComparison.Ordinal) ? "\r\n" : "\n\n");
            return events;
        }

        static string Left(string text, string upTo) => text.Substring(0, text.IndexOf(upTo, StringComparison.Ordinal));

        static int Count(string text, string of) => (text.Length - text.Replace(of, "").Length) / of.Length;

        // The body: system prompt on top, user and assistant turns with their blocks, a replayed reply's thinking unchanged, the
        // results of one step together and first, then the observation.
        [Test]
        public void RequestShape()
        {
            var model = Config();
            Assert.That(Provider(model).BuildRequestPreview(Conversation(), new[] { ReadTool() }, true, null, out string body, out string error),
                Is.True, "The request builds: " + error);
            var root = Parse(body);
            Assert.That(root.Str("model"), Is.EqualTo("deepseek-v4-pro"), "Model");
            Assert.That((bool)root["stream"], Is.True, "Streams");
            Assert.That((int)root["max_tokens"], Is.EqualTo(model.ContextOutputReserveTokens), "No project cap: the output reserve is max_tokens");
            Assert.That(root.ContainsKey("input") || root.ContainsKey("max_output_tokens") || root.ContainsKey("reasoning_effort") ||
                        root.ContainsKey("thinking"), Is.False, "No other protocol's fields");
            var system = root.Arr("system");
            Assert.That(system.Count == 1 && Field(system[0], "text") == "rules", Is.True, "The system prompt is a top-level text block");
            var messages = root.Arr("messages");
            Assert.That(messages.Count, Is.EqualTo(3), "User, assistant, user");
            Assert.That(Field(messages[0], "role") + Field(messages[1], "role") + Field(messages[2], "role"), Is.EqualTo("userassistantuser"),
                "Roles");
            var first = Blocks(root, 0);
            Assert.That(first.Count == 2 && Field(first[0], "type") == "text" && Field(first[1], "type") == "image", Is.True,
                "Text, then the image");
            var source = first.Count == 2 ? (first[1] as JObject).Obj("source") : new JObject();
            Assert.That(source.Str("type") == "base64" && source.Str("media_type") == "image/png" && source.Str("data") == "AQID", Is.True,
                "An inline image goes as base64 with its media type");
            var reply = Blocks(root, 1);
            Assert.That(reply.Count, Is.EqualTo(4), "The reply is replayed block for block");
            Assert.That(Field(reply[0], "thinking"), Is.EqualTo("Read the document first."), "Its thinking first");
            Assert.That(Field(reply[0], "signature"), Is.EqualTo("sig-fixture"), "With its signature unchanged");
            Assert.That((reply[2] as JObject).Obj("input").Str("id"), Is.EqualTo("first"), "A call's input stays an object");
            var step = Blocks(root, 2);
            Assert.That(step.Count, Is.EqualTo(5), "Two results, the observation's note and image, the note");
            Assert.That(Field(step[0], "tool_use_id") == "toolu_1" && Field(step[1], "tool_use_id") == "toolu_2", Is.True,
                "Both results of the step first, in one message");
            Assert.That((step[0] as JObject).ContainsKey("is_error"), Is.False, "A result is not an error");
            Assert.That((bool)step[1]["is_error"], Is.True, "A failed call's result is");
            Assert.That((step[3] as JObject).Obj("source").Str("media_type"), Is.EqualTo("image/jpeg"), "A data URI goes as base64 too");
            Assert.That(Field(step[4], "text"), Does.Contain("revision=4"), "The request-scoped note comes last");
            var tools = root.Arr("tools");
            Assert.That(tools.Count == 1 && Field(tools[0], "name") == "scene_document_read" && (tools[0] as JObject).ContainsKey("input_schema") &&
                        !(tools[0] as JObject).ContainsKey("parameters"), Is.True, "Tools as name, description and input_schema");
            Assert.That(root.Obj("tool_choice").Str("type"), Is.EqualTo("auto"), "tool_choice auto");
            Assert.That(body, Does.Not.Contain("cache_control"), "No cache markers unless the asset asks for them");
        }

        // Claude Code's cache breakpoints, when the asset asks for them and the agent keeps its history stable.
        [Test]
        public void CacheBreakpoints()
        {
            var model = Config();
            model.PromptCacheMarkers = PromptCacheMarkers.Anthropic;
            var options = new ModelRequestOptions();
            Assert.That(Provider(model).BuildRequestPreview(Conversation(), new[] { ReadTool() }, false, options, out string body, out _), Is.True,
                "Builds");
            Assert.That(body, Does.Not.Contain("cache_control"), "No markers while the history is not kept stable");
            options.CacheConversationPrefix = true;
            Assert.That(Provider(model).BuildRequestPreview(Conversation(), new[] { ReadTool() }, false, options, out body, out _), Is.True,
                "Builds with markers");
            var root = Parse(body);
            bool Marked(JToken value) => (value as JObject).ContainsKey("cache_control");
            Assert.That(Marked(root.Arr("tools").Last), Is.True, "The last tool");
            Assert.That(Marked(root.Arr("system").Last), Is.True, "The end of the system prompt");
            var step = Blocks(root, 2);
            Assert.That(step.Count == 5 && Marked(step[3]) && !Marked(step[4]), Is.True,
                "The last block the next request repeats, not the request-scoped note after it");
            Assert.That(step.Count == 5 ? (step[3] as JObject).Obj("cache_control").Str("type") : "", Is.EqualTo("ephemeral"), "Ephemeral");
            Assert.That(Count(body, "cache_control"), Is.EqualTo(3), "Three breakpoints, within the API's four");
            // A thinking block cannot carry a marker: with nothing after the replayed reply, the marker goes on its last call.
            var replayed = Conversation().Take(3).ToList();
            replayed.Add(AgentMessage.User("again"));
            replayed[replayed.Count - 1].RequestScoped = true;
            Assert.That(Provider(model).BuildRequestPreview(replayed, Array.Empty<ModelTool>(), false, options, out body, out _), Is.True, "Builds");
            var reply = Blocks(Parse(body), 1);
            Assert.That(reply.Count == 4 && Marked(reply[3]) && !Marked(reply[0]), Is.True, "On the reply's last block, not its thinking");
        }

        // The effort becomes a thinking budget the way Claude Code asks an Anthropic-compatible service; the budget stays below
        // max_tokens; while thinking no temperature is sent.
        [Test]
        public void ThinkingFromEffort()
        {
            var model = Config();
            var http = Provider(model);
            var options = new ModelRequestOptions();
            JObject Build()
            {
                Assert.That(http.BuildRequestPreview(new[] { AgentMessage.User("go") }, null, false, options, out string b, out string e), Is.True,
                    "Builds: " + e);
                return Parse(b);
            }
            int Budget(JObject root) => root.Obj("thinking").TryInt("budget_tokens", out int tokens) ? tokens : 0;

            Assert.That(!Build().ContainsKey("thinking") && Build().ContainsKey("temperature"), Is.True,
                "Provider default sends no thinking, and the temperature");
            model.ReasoningFormat = ReasoningFormat.ReasoningEffort;
            model.MaxTokens = 100000;
            var expected = new[]
            {
                (ReasoningEffort.Minimal, 1024), (ReasoningEffort.Low, 4000), (ReasoningEffort.Medium, 10000), (ReasoningEffort.High, 31999),
                (ReasoningEffort.XHigh, 47999), (ReasoningEffort.Max, 63999),
            };
            foreach (var (level, budget) in expected)
            {
                model.ReasoningEffort = level;
                var root = Build();
                Assert.That(Budget(root), Is.EqualTo(budget), "The effort's budget");
                Assert.That(root.Obj("thinking").Str("type"), Is.EqualTo("enabled"), "Thinking on");
                Assert.That(root.ContainsKey("temperature"), Is.False, "No temperature while thinking");
                Assert.That((int)root["max_tokens"], Is.EqualTo(100000), "The asset's cap");
            }
            model.ReasoningEffort = ReasoningEffort.None;
            Assert.That(Build().Obj("thinking").Str("type") == "disabled" && Budget(Build()) == 0 && Build().ContainsKey("temperature"), Is.True,
                "None turns thinking off");
            options.OverrideReasoningEffort = true;
            options.ReasoningEffort = ReasoningEffort.Low;
            Assert.That(Budget(Build()), Is.EqualTo(4000), "A request's own effort replaces the asset's");
            options.OverrideReasoningEffort = false;
            model.ReasoningEffort = ReasoningEffort.High;
            model.MaxTokens = 2000;
            Assert.That(Budget(Build()), Is.EqualTo(1999), "The budget stays below max_tokens");
            model.MaxTokens = 1000;
            Assert.That(http.BuildRequestPreview(new[] { AgentMessage.User("go") }, null, false, options, out string body, out string error),
                Is.False, "No room for the 1024 minimum fails before sending");
            Assert.That(error.Contains("1024") && body.Length == 0, Is.True, "And says why");
            model.MaxTokens = 0;
            model.ReasoningFormat = ReasoningFormat.ThinkingObject;
            model.ThinkingBudgetTokens = 2048;
            Assert.That(Budget(Build()), Is.EqualTo(2048), "The thinking object is the API's own");
            model.ReasoningFormat = ReasoningFormat.EnableThinking;
            Assert.That(http.BuildRequestPreview(new[] { AgentMessage.User("go") }, null, false, options, out body, out error), Is.False,
                "enable_thinking is not part of the API");
            model.ReasoningFormat = ReasoningFormat.CustomJson;
            model.CustomReasoningJson = """{"thinking":{"type":"adaptive"},"output_config":{"effort":"high"}}""";
            var custom = Build();
            Assert.That(custom.Obj("output_config").Str("effort") == "high" && !custom.ContainsKey("temperature"), Is.True,
                "Custom reasoning reaches the root, and thinking still drops the temperature");
        }

        // History from another protocol is converted, a required reply shape goes as output_config.format, and the key goes in the
        // headers rather than the body.
        [Test]
        public void OtherProtocolHistory()
        {
            var model = Config();
            var chatReply = AgentMessage.Assistant("Reading.");
            chatReply.ToolCallsJson = """[{"id":"call_1","type":"function","function":{"name":"scene.document_read","arguments":"{\"id\":\"a\"}"}}]""";
            chatReply.ResponsesOutputJson = """[{"type":"reasoning","encrypted_content":"not-for-anthropic"}]""";
            var chatResult = AgentMessage.Make(MessageRole.Tool, "{}");
            chatResult.ToolCallId = "call_1";
            Assert.That(Provider(model).BuildRequestPreview(new[] { AgentMessage.User("go"), chatReply, chatResult }, new[] { ReadTool() }, false,
                null, out string body, out _), Is.True, "Builds");
            var reply = Blocks(Parse(body), 1);
            Assert.That(reply.Count == 2 && Field(reply[0], "text") == "Reading." && Field(reply[1], "name") == "scene_document_read" &&
                        (reply[1] as JObject).Obj("input").Str("id") == "a", Is.True, "The text and the call as tool_use with its input object");
            Assert.That(body, Does.Not.Contain("not-for-anthropic"), "Another protocol's reasoning is not sent");
            Assert.That(Field(Blocks(Parse(body), 2)[0], "tool_use_id"), Is.EqualTo("call_1"), "The result answers it");
            chatReply.ToolCallsJson = """[{"id":"call_1","function":{"name":"x","arguments":"not json"}}]""";
            Assert.That(Provider(model).BuildRequestPreview(new[] { AgentMessage.User("go"), chatReply, chatResult }, null, false, null, out body,
                out _), Is.False, "A call whose arguments are no object fails before sending");
            var review = new ModelRequestOptions { OutputSchemaJson = """{"type":"object","properties":{}}""" };
            Assert.That(Provider(model).BuildRequestPreview(new[] { AgentMessage.User("go") }, null, false, review, out body, out _), Is.True,
                "Builds with a reply shape");
            Assert.That(Parse(body).Obj("output_config").Obj("format").Str("type"), Is.EqualTo("json_schema"), "As structured output");
            review.OutputSchemaJson = "broken";
            Assert.That(Provider(model).BuildRequestPreview(new[] { AgentMessage.User("go") }, null, false, review, out body, out _), Is.False,
                "A broken reply shape is not dropped silently");
            model.ApiKey = "fixture-secret-key";
            Assert.That(Provider(model).BuildRequestPreview(new[] { AgentMessage.User("go") }, null, false, null, out body, out _), Is.True,
                "Builds");
            Assert.That(body, Does.Not.Contain("fixture-secret-key"), "The key is never in the body");
            Assert.That(AnthropicProtocol.ApiVersion, Is.EqualTo("2023-06-01"), "The API version header");
        }

        // A reply: text and calls, thinking kept for replay but never shown, usage with the cache counted into the input, and the
        // stop reasons.
        [Test]
        public void RepliesAndStopReasons()
        {
            var r = new ModelResponse();
            Assert.That(AnthropicProtocol.ParseResponse(ToolReply, r), Is.True, "A tool reply parses");
            Assert.That(r.ToolCalls.Count, Is.EqualTo(2), "Both calls");
            Assert.That(r.FinishReason, Is.EqualTo("tool_calls"), "tool_use finishes as tool_calls");
            Assert.That(r.AssistantMessage, Is.EqualTo("正在读取"), "Only the text is shown");
            Assert.That(r.ReasoningSummary.Length == 0 && !r.AssistantMessage.Contains("Read the document"), Is.True, "Thinking is never shown");
            Assert.That(r.ToolCalls[0].Id == "toolu_1" && r.ToolCalls[0].Name == "scene_document_read" &&
                        Parse(r.ToolCalls[0].ArgumentsJson).Str("id") == "first", Is.True, "The call");
            Assert.That(r.AnthropicContentJson, Does.Contain("sig-fixture"), "The blocks are kept with the signature");
            Assert.That(r.Usage.InputTokens, Is.EqualTo(125), "Input counts cache reads and writes");
            Assert.That(r.Usage.CachedInputTokens, Is.EqualTo(100), "Cached input is the cache read");
            Assert.That(r.Usage.CacheWriteInputTokens, Is.EqualTo(5), "Cache writes apart");
            Assert.That(r.Usage.TotalTokens, Is.EqualTo(155), "Total");
            foreach (string stop in new[] { "end_turn", "stop_sequence" })
            {
                Assert.That(AnthropicProtocol.ParseResponse($$"""{"content":[{"type":"text","text":"done"}],"stop_reason":"{{stop}}"}""", r), Is.True,
                    "A text reply parses");
                Assert.That(r.FinishReason, Is.EqualTo("stop"), "And finishes as stop");
                Assert.That(r.Usage.CachedInputTokens, Is.EqualTo(-1), "Missing cache counts are unknown");
            }
            string cut = ToolReply.Replace("\"stop_reason\":\"tool_use\"", "\"stop_reason\":\"max_tokens\"");
            Assert.That(AnthropicProtocol.ParseResponse(cut, r), Is.False, "A reply cut at max_tokens is not a finished one");
            Assert.That(r.FinishReason == "max_output_tokens" && r.TruncatedInToolCall && r.ToolCalls.Count == 0 && r.AssistantMessage == "正在读取",
                Is.True, "Its text is kept and its begun calls are not run");
            Assert.That(r.TruncatedOutputJson.Contains("toolu_1") && !r.TruncatedOutputJson.Contains("sig-fixture"), Is.True,
                "The record has no thinking");
            Assert.That(AnthropicProtocol.ParseResponse("""{"content":[],"stop_reason":"refusal"}""", r), Is.False, "A refusal fails");
            Assert.That(r.FinishReason, Is.EqualTo("refusal"), "As a refusal");
            Assert.That(AnthropicProtocol.ParseResponse(
                """{"content":[{"type":"thinking","thinking":"private","signature":"s"}],"stop_reason":"end_turn"}""", r), Is.False,
                "Thinking alone is an empty reply");
            Assert.That(r.FinishReason == "empty_output" && r.EmptyOutputDiagnosticJson.Length > 0 && !r.EmptyOutputDiagnosticJson.Contains("private"),
                Is.True, "Diagnosed without the thinking");
            Assert.That(AnthropicProtocol.ParseResponse(ToolReply.Replace("{\"id\":\"missing\"}", "\"{\\\"id\\\":\""), r), Is.False,
                "A call whose input is no object is rejected");
            Assert.That(r.FinishReason == "invalid_tool_call" && r.ToolCallFailureJson.Contains("rejected_calls") && r.ToolCalls.Count == 0, Is.True,
                "With the diagnostic, and none of the calls run");
            Assert.That(AnthropicProtocol.ParseResponse(ToolReply.Replace("toolu_2", "toolu_1"), r), Is.False, "Two calls with one id are rejected");
            Assert.That(AnthropicProtocol.ParseResponse("<html>", r), Is.False, "Not JSON");
            Assert.That(r.FinishReason, Is.EqualTo("invalid_json"), "Is invalid_json");
        }

        // An event stream: text shown as it comes, thinking and its signature assembled for replay, a call's input assembled from its
        // pieces, usage from message_start and message_delta; an error event or a stream that stops early is no reply.
        [Test]
        public void StreamAssembly()
        {
            string visible = "";
            var inputs = new List<ToolInputSoFar>();
            var handlers = new ModelStreamHandlers { OnText = text => visible += text, OnToolInput = input => inputs.Add(input) };
            var state = new SseStream(ModelProtocol.AnthropicMessages, handlers);
            Feed(StreamEvents("tool_use"), state);
            Assert.That(visible, Is.EqualTo("你好"), "The text, whole though its UTF-8 came byte by byte, and nothing else");
            Assert.That(inputs.Select(i => i.Json), Is.EqualTo(new[] { "{\"id\":", "{\"id\": \"first\"}" }), "The call's input as it came, piece by piece");
            Assert.That(inputs.All(i => i.Id == "toolu_s" && i.Name == "scene_read" && i.Index == 2), Is.True, "With the call's id and tool");
            var r = new ModelResponse();
            Assert.That(state.BuildResponse(r), Is.True, "The stream builds a reply: " + r.ErrorMessage);
            Assert.That(r.ToolCalls.Count, Is.EqualTo(1), "One call");
            Assert.That(Parse(r.ToolCalls[0].ArgumentsJson).Str("id"), Is.EqualTo("first"), "The call's input from its pieces");
            Assert.That(r.FinishReason, Is.EqualTo("tool_calls"), "Finishes as tool_calls");
            Assert.That(r.AnthropicContentJson.Contains("先读文档") && r.AnthropicContentJson.Contains("sig-stream"), Is.True,
                "Thinking and its signature are kept for replay");
            Assert.That(r.Usage.InputTokens == 100 && r.Usage.CachedInputTokens == 90 && r.Usage.OutputTokens == 42, Is.True,
                "Usage: message_start's input, message_delta's output");
            var cutStream = new SseStream(ModelProtocol.AnthropicMessages, handlers);
            Feed(StreamEvents("max_tokens", """\"fir"""), cutStream);
            Assert.That(cutStream.BuildResponse(r), Is.False, "A stream cut at max_tokens");
            Assert.That(r.FinishReason == "max_output_tokens" && r.TruncatedInToolCall, Is.True, "Stopped while writing a call");
            var broken = new SseStream(ModelProtocol.AnthropicMessages, handlers);
            Feed(StreamEvents("tool_use", """\"fir"""), broken);
            Assert.That(broken.BuildResponse(r), Is.False, "A call whose input never closed");
            Assert.That(r.FinishReason == "invalid_tool_call" && r.ToolCallFailureJson.Contains("fir") && r.ToolCalls.Count == 0, Is.True,
                "Is rejected with what was written");
            string events = StreamEvents("end_turn");
            var early = new SseStream(ModelProtocol.AnthropicMessages, handlers);
            Feed(Left(events, "event: message_delta"), early);
            Assert.That(early.BuildResponse(r), Is.False, "A stream that ends before message_stop");
            Assert.That(r.FinishReason == "anthropic_stream_incomplete" && r.ToolCalls.Count == 0, Is.True, "Runs nothing");
            var overloaded = new SseStream(ModelProtocol.AnthropicMessages, handlers);
            Feed(Left(events, "event: message_delta") +
                 "event: error\ndata: {\"type\":\"error\",\"error\":{\"type\":\"overloaded_error\",\"message\":\"Overloaded\"}}\n\n", overloaded);
            Assert.That(overloaded.BuildResponse(r), Is.False, "An error event");
            Assert.That(r.FinishReason == "overloaded_error" && r.ErrorMessage.Contains("Overloaded"), Is.True, "Fails with its type and message");
            Assert.That(ProviderErrors.Categorize(r.FinishReason, AnthropicProtocol.ErrorStatus(r.FinishReason), false),
                Is.EqualTo(ErrorCategory.Overloaded), "Overloaded");
            Assert.That(AnthropicProtocol.ErrorStatus("overloaded_error") * 1000 + AnthropicProtocol.ErrorStatus("rate_limit_error"),
                Is.EqualTo(529429), "Anthropic's statuses");
            Assert.That(AnthropicProtocol.RetryStatus(529, ""), Is.EqualTo(503), "An overload is retried as a 503");
            Assert.That(AnthropicProtocol.RetryStatus(400, "invalid_request_error"), Is.EqualTo(400), "Other statuses as they are");
        }

        // The provider retries what the API says to retry (an overload, at HTTP 529 or as an error event in a 200 stream, and rate
        // limits) and finishes what it does not (an invalid request).
        // Each case runs over a local HTTP server, and "retried" means a second attempt was made.
        [Test]
        public void ErrorsAndRetries()
        {
            var warnings = new List<string>();
            var previousWarning = ModelLog.OnWarning;
            ModelLog.OnWarning = message =>
            {
                lock (warnings)
                    warnings.Add(message);
            };
            try
            {
                ModelResponse Answer(bool stream, params Func<System.Net.HttpListenerContext, System.Threading.Tasks.Task>[] replies)
                {
                    using (var server = new LocalServer(replies))
                    {
                        var model = Config();
                        model.EndpointUrl = server.Url;
                        model.ApiKey = "fixture-key";
                        model.StreamResponse = stream;
                        model.RetryPolicy = FastRetries(2);
                        var response = Await(Provider(model).RequestAsync(new[] { AgentMessage.User("go") }, new[] { ReadTool() }));
                        Assert.That(server.Count, Is.EqualTo(response.Attempts.Count), "One HTTP request per attempt");
                        return response;
                    }
                }
                bool Retried(ModelResponse response, int firstStatus) =>
                    response.Attempts.Count == 2 && response.Attempts[0].HttpStatusCode == firstStatus && response.Succeeded;

                string overload = """{"type":"error","error":{"type":"overloaded_error","message":"Overloaded"}}""";
                var ok = LocalServer.Reply(200, ToolReply);
                Assert.That(Retried(Answer(false, LocalServer.Reply(529, overload), ok), 529), Is.True, "HTTP 529 is retried");
                Assert.That(Retried(Answer(false, LocalServer.Reply(429, """{"type":"error","error":{"type":"rate_limit_error","message":"Slow down"}}"""),
                    ok), 429), Is.True, "HTTP 429 is retried");
                string started = Left(StreamEvents("end_turn"), "data: {\"type\":\"content_block_start\"");
                var streamed = LocalServer.Stream(StreamEvents("end_turn"));
                Assert.That(Retried(Answer(true, LocalServer.Stream(started + "event: error\ndata: " + overload + "\n\n"), streamed), 200), Is.True,
                    "An overload event in a 200 stream is retried");
                string shown = Left(StreamEvents("end_turn"), "data: {\"type\":\"content_block_stop\",\"index\":1}");
                var last = Answer(true, LocalServer.Stream(shown + "event: error\ndata: " + overload + "\n\n"), streamed);
                Assert.That(last.Attempts.Count == 1 && !last.Succeeded && last.FinishReason == "overloaded_error" &&
                            last.ErrorCategory == ErrorCategory.Overloaded, Is.True,
                    "But not once its text went out, which listeners would see twice");
                last = Answer(true,
                    LocalServer.Stream(started + "data: {\"type\":\"error\",\"error\":{\"type\":\"invalid_request_error\",\"message\":\"bad field\"}}\n\n"),
                    streamed);
                Assert.That(last.Attempts.Count == 1 && !last.Succeeded && last.FinishReason == "invalid_request_error", Is.True,
                    "An invalid request in a stream finishes");
                Assert.That(last.ErrorCategory, Is.EqualTo(ErrorCategory.InvalidRequest), "As an invalid request");
                last = Answer(false,
                    LocalServer.Reply(400, """{"type":"error","error":{"type":"invalid_request_error","message":"max_tokens: Field required"}}"""), ok);
                Assert.That(last.Attempts.Count == 1 && !last.Succeeded && last.FinishReason == "invalid_request_error" &&
                            last.ErrorMessage.Contains("Field required"), Is.True, "HTTP 400 finishes with the API's message");
                last = Answer(false, ok);
                Assert.That(last.Attempts.Count == 1 && last.Succeeded && last.ToolCalls.Count == 2, Is.True, "A reply finishes the request");
                Assert.That(last.ToolCalls[0].Name, Is.EqualTo("scene.document_read"), "With the registered tool name restored");
                last = Answer(true, streamed);
                Assert.That(last.Attempts.Count == 1 && last.Succeeded && last.ToolCalls.Count == 1, Is.True, "So does a streamed one");
            }
            finally
            {
                ModelLog.OnWarning = previousWarning;
            }
            Assert.That(warnings.Count(w => w.Contains("retrying in")), Is.EqualTo(3), "Each retry is logged");
        }

        // The key goes as x-api-key with the API version, never in the body, as sent on the wire.
        [Test]
        public void CredentialHeaders()
        {
            using (var server = new LocalServer(LocalServer.Reply(200, ToolReply)))
            {
                var model = Config();
                model.EndpointUrl = server.Url;
                model.ApiKey = "  fixture-secret-key ";
                model.StreamResponse = false;
                Assert.That(Await(Provider(model).RequestAsync(new[] { AgentMessage.User("go") })).Succeeded, Is.True);
                Assert.That(server.Requests.TryPeek(out var received), Is.True);
                Assert.That(received.Headers["x-api-key"], Is.EqualTo("fixture-secret-key"));
                Assert.That(received.Headers["anthropic-version"], Is.EqualTo("2023-06-01"));
                Assert.That(received.Headers.ContainsKey("Authorization"), Is.False);
                Assert.That(received.Body, Does.Not.Contain("fixture-secret-key"));
            }
        }

        // Through an agent: the reply's blocks stay in the conversation and go back with the next request.
        // Checked at the protocol level: the conversation a session would keep is built by hand here.
        [Test]
        public void ThinkingStaysInHistory()
        {
            var answer = new ModelResponse();
            Assert.That(AnthropicProtocol.ParseResponse(
                """{"content":[{"type":"thinking","thinking":"Look first.","signature":"sig-1"},{"type":"tool_use","id":"toolu_r","name":"Read","input":{"file_path":"a.lua"}}],"stop_reason":"tool_use"}""",
                answer), Is.True, "The reply parses");
            var kept = AgentMessage.Assistant(answer.AssistantMessage);
            kept.AnthropicContentJson = answer.AnthropicContentJson;
            var result = AgentMessage.Make(MessageRole.Tool, "return 1\n");
            result.ToolCallId = answer.ToolCalls[0].Id;
            var request = new List<AgentMessage> { AgentMessage.System("rules"), AgentMessage.User("go"), kept, result };
            var config = new ModelConfig { Protocol = ModelProtocol.AnthropicMessages };
            Assert.That(AnthropicProtocol.BuildRequest(config, request, Array.Empty<ModelTool>(), false, null, out string body, out string error),
                Is.True, "The next request builds: " + error);
            var next = Parse(body);
            int turn = next.Arr("messages").ToList().FindIndex(m => Field(m, "role") == "assistant");
            var sent = Blocks(next, turn);
            var results = Blocks(next, turn + 1);
            Assert.That(sent.Count == 2 && Field(sent[0], "signature") == "sig-1" && Field(sent[0], "thinking") == "Look first." &&
                        results.Count > 0 && Field(results[0], "tool_use_id") == "toolu_r", Is.True,
                "It sends the thinking back with its signature, then the result");
        }
    }
}
