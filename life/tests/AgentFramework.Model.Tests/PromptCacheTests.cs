using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace AgentFramework.Model.Tests
{
    public class PromptCacheTests
    {
        static JArray InputItems(string body) => Json.ParseObject(body).Arr("input") ?? new JArray();

        static string ItemText(JToken value) => Json.Write(value);

        static void Exchange(List<AgentMessage> history, int i)
        {
            history.Add(new AgentMessage
            {
                Role = MessageRole.Assistant,
                ResponsesOutputJson = $"[{{\"type\":\"function_call\",\"call_id\":\"c{i}\",\"name\":\"scene_read\",\"arguments\":\"{{}}\"}}]",
            });
            history.Add(new AgentMessage { Role = MessageRole.Tool, Name = "scene.read", ToolCallId = $"c{i}", Content = $"{{\"result\":{i}}}" });
        }

        static AgentMessage Tail(int revision) =>
            new AgentMessage { Role = MessageRole.User, RequestScoped = true, Content = $"WORKSPACE: revision={revision}" };

        // Implicit prompt caching writes at the end of the latest user/tool message and later requests can only reuse such
        // boundaries. A per-request status note sent as "user" moved every write onto text the next request never repeats.
        [Test]
        public void CacheStableRequestTail()
        {
            var config = new ModelConfig { Protocol = ModelProtocol.Responses, Model = "gpt-6-luna" };
            var first = new AgentMessage { Content = "# System\nrules\n# User\nbuild a bench" };
            var history = new List<AgentMessage> { first };
            Exchange(history, 1);
            var requestA = history.ToList();
            requestA.Add(Tail(3));
            Assert.That(ResponsesProtocol.BuildRequest(config, requestA, new ModelTool[0], false, null, out string bodyA, out _), Is.True,
                "Request A builds");
            Exchange(history, 2);
            var requestB = history.ToList();
            requestB.Add(Tail(4));
            Assert.That(ResponsesProtocol.BuildRequest(config, requestB, new ModelTool[0], false, null, out string bodyB, out _), Is.True,
                "Request B builds");
            var a = InputItems(bodyA);
            var b = InputItems(bodyB);
            Assert.That(a.Count >= 2 && b.Count > a.Count, Is.True, "Both requests have input");
            Assert.That(a.Last.Value<string>("role"), Is.EqualTo("developer"), "Request-scoped tail is a developer message, never a cache write point");
            Assert.That(a[a.Count - 2].Value<string>("type"), Is.EqualTo("function_call_output"), "Latest eligible item of A is its last tool output");
            bool prefix = true;
            for (int i = 0; i < a.Count - 1; ++i)
                prefix &= ItemText(a[i]) == ItemText(b[i]);
            Assert.That(prefix, Is.True, "Everything A wrote to cache is repeated byte-for-byte at the start of B");
            Assert.That(a[0].Value<string>("role"), Is.EqualTo("user"), "Ordinary user messages keep the user role");

            config.Protocol = ModelProtocol.ChatCompletions;
            var provider = new HttpModelProvider(config);
            Assert.That(provider.BuildRequestPreview(requestA, null, false, null, out string chat, out _), Is.True, "Chat request builds");
            Assert.That(chat, Does.Not.Contain("\"developer\""), "Chat Completions is not given a developer role it may not accept");
        }
    }
}
