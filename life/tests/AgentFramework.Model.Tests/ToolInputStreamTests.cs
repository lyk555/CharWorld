using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace AgentFramework.Model.Tests
{
    // A tool call's input as it streams (ModelStreamHandlers.OnToolInput), for showing code while it is written: chat completions'
    // tool_calls deltas and the Responses API's function_call_arguments deltas (Anthropic's input_json_delta: AnthropicTests).
    public class ToolInputStreamTests
    {
        [Test]
        public void ChatCompletionsStreamACallsArguments()
        {
            var inputs = new List<ToolInputSoFar>();
            var stream = new SseStream(ModelProtocol.ChatCompletions, new ModelStreamHandlers { OnToolInput = i => inputs.Add(i) });
            stream.ConsumeDataPayload("{\"choices\":[{\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"c1\",\"function\":{\"name\":\"scene_execute\",\"arguments\":\"\"}}]}}]}");
            stream.ConsumeDataPayload("{\"choices\":[{\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{\"arguments\":\"{\\\"code\\\":\"}}]}}]}");
            stream.ConsumeDataPayload("{\"choices\":[{\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{\"arguments\":\"\\\"a = 1\\\"}\"}}]}}]}");
            Assert.That(inputs.Select(i => i.Json), Is.EqualTo(new[] { "{\"code\":", "{\"code\":\"a = 1\"}" }), "As it came; nothing for an empty piece");
            Assert.That(inputs.All(i => i.Id == "c1" && i.Name == "scene_execute"), Is.True, "With the call's id and tool");
            var reply = new ModelResponse();
            Assert.That(stream.BuildResponse(reply) && reply.ToolCalls.Count == 1, Is.True, "The call itself is as before");
        }

        [Test]
        public void ResponsesStreamACallsArguments()
        {
            var inputs = new List<ToolInputSoFar>();
            var stream = new SseStream(ModelProtocol.Responses, new ModelStreamHandlers { OnToolInput = i => inputs.Add(i) });
            stream.ConsumeDataPayload("{\"type\":\"response.output_item.added\",\"output_index\":1,\"item\":{\"type\":\"function_call\",\"id\":\"fc_1\",\"call_id\":\"call_9\",\"name\":\"character_execute\",\"arguments\":\"\"}}");
            stream.ConsumeDataPayload("{\"type\":\"response.function_call_arguments.delta\",\"output_index\":1,\"item_id\":\"fc_1\",\"delta\":\"{\\\"code\\\":\"}");
            stream.ConsumeDataPayload("{\"type\":\"response.function_call_arguments.delta\",\"output_index\":1,\"item_id\":\"fc_1\",\"delta\":\"\\\"x\\\"}\"}");
            // A delta for a call that never began is not shown.
            stream.ConsumeDataPayload("{\"type\":\"response.function_call_arguments.delta\",\"output_index\":5,\"item_id\":\"fc_5\",\"delta\":\"{}\"}");
            Assert.That(inputs.Select(i => i.Json), Is.EqualTo(new[] { "{\"code\":", "{\"code\":\"x\"}" }));
            Assert.That(inputs.All(i => i.Id == "call_9" && i.Name == "character_execute" && i.Index == 1), Is.True, "With the call's id and tool");
        }
    }
}
