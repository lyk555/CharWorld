using NUnit.Framework;

namespace AgentFramework.Model.Tests
{
    public class OutputLimitTests
    {
        // A Responses reply stopped at the output limit, with the given output items.
        static string OutputLimitReply(string items) =>
            "{\"status\":\"incomplete\",\"incomplete_details\":{\"reason\":\"max_output_tokens\"}," +
            "\"usage\":{\"input_tokens\":10,\"output_tokens\":65536},\"output\":[" + items + "]}";

        static ModelResponse OutputLimitParsed(string items)
        {
            var r = new ModelResponse();
            ResponsesProtocol.ParseResponse(OutputLimitReply(items), r);
            return r;
        }

        static string OutputLimitText(string text) => $$"""{"type":"message","content":[{"type":"output_text","text":"{{text}}"}]}""";

        const string OutputLimitReasoning = """{"type":"reasoning","encrypted_content":"private-sentinel","summary":[]}""";
        const string OutputLimitCutCall = """{"type":"function_call","call_id":"cut","name":"save_test_value","arguments":"{\"Value\":"}""";

        // What a reply stopped at the output limit keeps, on both protocols: its text, whether a tool call had begun, and its
        // message and function-call items for the record without the reasoning.
        // Whether such a reply only repeats itself is the agent layer's (ContextWindow.LooksRepetitive, tested there).
        [Test]
        public void Parser()
        {
            var r = new ModelResponse();
            Assert.That(ResponsesProtocol.ParseResponse(OutputLimitReply(OutputLimitReasoning + "," + OutputLimitText("First the walls, then")), r),
                Is.False, "A cut-off reply is not a completed one");
            Assert.That(r.FinishReason, Is.EqualTo("max_output_tokens"), "It says why");
            Assert.That(r.AssistantMessage, Is.EqualTo("First the walls, then"), "The text so far is kept");
            Assert.That(r.TruncatedInToolCall, Is.False, "No tool call had begun");
            Assert.That(r.TruncatedOutputJson, Does.Contain("First the walls"), "The record has the text");
            Assert.That(r.TruncatedOutputJson, Does.Not.Contain("private-sentinel"), "but not the reasoning");
            Assert.That(r.Usage.OutputTokens, Is.EqualTo(65536L), "Its usage is counted");

            r = OutputLimitParsed(OutputLimitText("Writing the module:") + "," + OutputLimitCutCall);
            Assert.That(r.TruncatedInToolCall, Is.True, "Cut inside a tool call");
            Assert.That(r.ToolCalls, Is.Empty, "which is never executed");
            Assert.That(r.ErrorMessage, Does.Contain("tool call"), "and the error says so");
            Assert.That(r.TruncatedOutputJson, Does.Contain("\"cut\""), "The cut call is in the record");

            Assert.That(ResponsesProtocol.ParseResponse(
                """{"status":"incomplete","incomplete_details":{"reason":"content_filter"},"output":[]}""", r), Is.False,
                "Another unfinished reply stays what it was");
            Assert.That(r.FinishReason, Is.EqualTo("responses_not_completed"), "not an output limit");

            var chat = new ModelConfig { Protocol = ModelProtocol.ChatCompletions };
            Assert.That(HttpModelProvider.ParseResponseBody(chat, """{"choices":[{"finish_reason":"length","message":{"content":"Half a pla"}}]}""", r),
                Is.False, "Chat completions: \"length\" is not a finished answer");
            Assert.That(r.FinishReason, Is.EqualTo("max_output_tokens"), "it is the same stop");
            Assert.That(r.AssistantMessage, Is.EqualTo("Half a pla"), "with its text");
            Assert.That(HttpModelProvider.ParseResponseBody(chat,
                """{"choices":[{"finish_reason":"length","message":{"content":"","tool_calls":[{"id":"x","function":{"name":"save_test_value","arguments":"{\"Val"}}]}}]}""",
                r), Is.False, "Chat completions: a call cut by \"length\" is not executed");
            Assert.That(r.TruncatedInToolCall && r.ToolCalls.Count == 0, Is.True, "it was cut inside a tool call");
        }
    }
}
