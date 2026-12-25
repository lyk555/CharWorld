using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using static AgentFramework.Model.Tests.TestSupport;

namespace AgentFramework.Model.Tests
{
    public class ResponsesTests
    {
        const string ToolReply = """
            {"id":"resp_fixture","status":"completed","output":[
            {"type":"reasoning","id":"rs_fixture","summary":[],"encrypted_content":"opaque-fixture"},
            {"type":"function_call","id":"fc_item","call_id":"call_execute","name":"scene_document_read","arguments":"{\"id\":\"first\"}","status":"completed"},
            {"type":"message","id":"msg_fixture","role":"assistant","status":"completed","content":[{"type":"output_text","text":"正在构建","annotations":[]}]}],
            "usage":{"input_tokens":25,"output_tokens":15,"total_tokens":40}}
            """;

        [Test]
        public void RequestAndToolContinuation()
        {
            var config = new ModelConfig
            {
                Protocol = ModelProtocol.Responses,
                Model = "gpt-6-astra",
                ReasoningFormat = ReasoningFormat.ReasoningEffort,
                ReasoningEffort = ReasoningEffort.High,
                OmitTemperature = true,
                MaxTokens = 12000,
            };
            var user = new AgentMessage { Content = "Build from image" };
            user.ContentParts = new List<ContentPart>
            {
                new ContentPart { Type = ContentPartType.Text, Text = user.Content },
                new ContentPart { Type = ContentPartType.ImageBytes, Bytes = new byte[] { 1, 2, 3 }, MimeType = "image/png" },
            };
            var tool = new ModelTool { Name = "scene.document_read", InputSchemaJson = "{\"type\":\"object\",\"properties\":{\"id\":{\"type\":\"string\"}}}" };
            var response = new ModelResponse();
            Assert.That(ResponsesProtocol.ParseResponse(ToolReply, response), Is.True, "Native response parses");
            Assert.That(response.ToolCalls.Count, Is.EqualTo(1), "One tool returned");
            Assert.That(response.ToolCalls[0].Id, Is.EqualTo("call_execute"), "Tool result uses call_id rather than output item id");
            var assistant = new AgentMessage
            {
                Role = MessageRole.Assistant,
                Content = response.AssistantMessage,
                ResponsesOutputJson = response.ResponsesOutputJson,
            };
            // The message's stored form is its JSON fields.
            string saved = JsonConvert.SerializeObject(assistant);
            var restored = JsonConvert.DeserializeObject<AgentMessage>(saved);
            Assert.That(restored, Is.Not.Null, "Conversation checkpoint deserializes");
            Assert.That(restored.ResponsesOutputJson, Is.EqualTo(assistant.ResponsesOutputJson), "Checkpoint preserves opaque output");
            var result = new AgentMessage { Role = MessageRole.Tool, ToolCallId = response.ToolCalls[0].Id, Content = "{\"ok\":true}" };
            Assert.That(ResponsesProtocol.BuildRequest(config, new[] { user, assistant, result }, new[] { tool }, true, null, out string body,
                out string error), Is.True, "Image, tools and native continuation build: " + error);
            var root = Json.ParseObject(body);
            Assert.That(root, Is.Not.Null, "Request is JSON");
            Assert.That(root.ContainsKey("messages") || root.ContainsKey("reasoning_effort") || root.ContainsKey("max_completion_tokens"), Is.False,
                "No Chat Completions envelope");
            Assert.That((int)root["max_output_tokens"], Is.EqualTo(12000), "Responses token limit");
            Assert.That(root.Obj("reasoning").Str("effort"), Is.EqualTo("high"), "Reasoning setting retained with tools");
            Assert.That(root.Obj("reasoning").Str("summary"), Is.EqualTo("auto"), "Public summary requested");
            Assert.That(root.ContainsKey("temperature"), Is.False, "Temperature omitted");
            Assert.That((bool)root["store"], Is.False, "Server-side storage disabled");
            var input = root.Arr("input");
            Assert.That(input.Count, Is.EqualTo(5), "User, reasoning, call, assistant and tool output preserved once");
            Assert.That(input[1].Value<string>("encrypted_content"), Is.EqualTo("opaque-fixture"), "Encrypted reasoning replayed");
            Assert.That(input[4].Value<string>("call_id"), Is.EqualTo("call_execute"), "Tool output is linked");
            var parts = input[0]["content"];
            Assert.That(parts[1].Value<string>("image_url"), Is.EqualTo("data:image/png;base64,AQID"), "Vision image format");
            var function = (Newtonsoft.Json.Linq.JObject)root.Arr("tools")[0];
            Assert.That(function.ContainsKey("function"), Is.False, "Function definition is flat");
            Assert.That((bool)function["strict"], Is.False, "Optional tool fields remain optional");
            var options = new ModelRequestOptions
            {
                OutputSchemaName = "review",
                OutputSchemaJson = "{\"type\":\"object\",\"properties\":{},\"additionalProperties\":false}",
            };
            Assert.That(ResponsesProtocol.BuildRequest(config, new[] { user }, new ModelTool[0], false, options, out body, out error), Is.True,
                "Review schema builds");
            root = Parse(body);
            Assert.That(root.Obj("text").Obj("format").Str("name"), Is.EqualTo("review"), "Review uses text.format");
            options.OutputSchemaJson = "broken";
            Assert.That(ResponsesProtocol.BuildRequest(config, new[] { user }, new ModelTool[0], false, options, out body, out error), Is.False,
                "Malformed review contract cannot be silently dropped");
            Assert.That(body, Is.Empty, "Failed build clears body");
            config.RequestReasoningSummary = false;
            Assert.That(ResponsesProtocol.BuildRequest(config, new[] { user }, new ModelTool[0], false, null, out body, out error), Is.True,
                "Summary opt-out request builds");
            root = Parse(body);
            Assert.That(root.Obj("reasoning").ContainsKey("summary"), Is.False, "Summary disabled for incompatible gateways");
            config.ReasoningFormat = ReasoningFormat.ThinkingObject;
            Assert.That(ResponsesProtocol.BuildRequest(config, new[] { user }, new ModelTool[0], false, null, out body, out error), Is.False,
                "Chat gateway thinking rejected in Responses");
        }

        /// <summary>The conversation's instructions go in the field for them (a relay fills an empty one with its own), unless the cache is marked.</summary>
        [Test]
        public void InstructionsHaveTheirOwnField()
        {
            var messages = new List<AgentMessage> { AgentMessage.System("You build scenes."), AgentMessage.User("A bridge") };
            JObject Request(ModelConfig config, ModelRequestOptions options)
            {
                Assert.That(ResponsesProtocol.BuildRequest(config, messages, new List<ModelTool>(), false, options, out string body, out string error), Is.True, error);
                return JObject.Parse(body);
            }
            var plain = Request(new ModelConfig { Protocol = ModelProtocol.Responses, Model = "m" }, new ModelRequestOptions());
            Assert.That((string)plain["instructions"], Is.EqualTo("You build scenes."));
            Assert.That(plain["input"].Select(m => (string)m["role"]), Is.EqualTo(new[] { "user" }));
            var marked = Request(new ModelConfig { Protocol = ModelProtocol.Responses, Model = "m", PromptCacheMarkers = PromptCacheMarkers.OpenAIResponses },
                new ModelRequestOptions { CacheConversationPrefix = true });
            Assert.That(marked["instructions"], Is.Null);
            Assert.That(marked["input"].Select(m => (string)m["role"]), Is.EqualTo(new[] { "system", "user" }));
        }

        [Test]
        public void RepliesAndFailures()
        {
            var response = new ModelResponse();
            Assert.That(ResponsesProtocol.ParseResponse(ToolReply, response), Is.True, "Completed tool reply accepted");
            Assert.That(response.AssistantMessage, Is.EqualTo("正在构建"), "Only assistant text is displayed");
            Assert.That(response.ReasoningSummary, Is.Empty, "No invented summary or opaque reasoning exposure");
            string summarized = ToolReply.Replace("\"summary\":[]",
                "\"summary\":[{\"type\":\"summary_text\",\"text\":\"先确定布局\"},{\"type\":\"reasoning_text\",\"text\":\"raw-secret\"},{\"type\":\"summary_text\",\"text\":\"再完善材质\"}]");
            Assert.That(ResponsesProtocol.ParseResponse(summarized, response), Is.True, "Public summary response accepted");
            Assert.That(response.ReasoningSummary, Is.EqualTo("先确定布局\n\n再完善材质"), "Only public summary_text is presented");
            Assert.That(response.Usage.TotalTokens, Is.EqualTo(40), "Usage decoded");
            Assert.That(response.Usage.CachedInputTokens, Is.EqualTo(-1), "Missing cache details are unknown, not zero");
            string cachedReply = ToolReply.Replace("\"input_tokens\":25",
                "\"input_tokens\":25,\"input_tokens_details\":{\"cached_tokens\":20,\"cache_write_tokens\":5}");
            Assert.That(ResponsesProtocol.ParseResponse(cachedReply, response), Is.True, "Native cache usage parses");
            Assert.That(response.Usage.CachedInputTokens, Is.EqualTo(20), "Measured cached input retained");
            Assert.That(response.Usage.CacheWriteInputTokens, Is.EqualTo(5), "Measured cache writes retained separately");
            Assert.That(response.Usage.InputTokens, Is.EqualTo(25), "Cache subset never added on top of input");
            Assert.That(ResponsesProtocol.ParseResponse(ToolReply, response), Is.True, "Missing usage on next reply clears old cache report");
            Assert.That(response.Usage.CachedInputTokens, Is.EqualTo(-1), "Earlier cache report not reused");
            Assert.That(response.Usage.CacheWriteInputTokens, Is.EqualTo(-1), "Missing cache writes stay unknown");
            Assert.That(ResponsesProtocol.ParseResponse(cachedReply.Replace("\"cached_tokens\":20", "\"cached_tokens\":99"), response), Is.True,
                "Malformed cache subset does not corrupt a valid reply");
            Assert.That(response.Usage.CachedInputTokens, Is.EqualTo(-1), "Impossible cache count treated as unknown");
            foreach (string status in new[] { "incomplete", "failed", "in_progress" })
            {
                string bad = ToolReply.Replace("\"status\":\"completed\",\"output\"", "\"status\":\"" + status + "\",\"output\"");
                Assert.That(ResponsesProtocol.ParseResponse(bad, response), Is.False, "Incomplete reply never dispatches partial tools");
                Assert.That(response.ToolCalls, Is.Empty, "Failure clears previous calls");
                Assert.That(response.ReasoningSummary, Is.Empty, "Failure clears previous summary");
            }
            Assert.That(ResponsesProtocol.ParseResponse(ToolReply.Replace("call_id", "bad_id"), response), Is.False, "Missing call id rejected");
            Assert.That(ResponsesProtocol.ParseResponse(ToolReply.Replace("{\\\"id\\\":\\\"first\\\"}", "{"), response), Is.False,
                "Truncated argument JSON rejected");
            Assert.That(ResponsesProtocol.ParseResponse(
                """{"status":"completed","output":[{"type":"message","content":[{"type":"refusal","refusal":"fixture refusal"}]}]}""", response),
                Is.False, "Refusal is a failure");
            Assert.That(ResponsesProtocol.ParseResponse("{\"status\":\"completed\",\"output\":[]}", response), Is.False, "Empty output is a failure");
        }
    }
}
