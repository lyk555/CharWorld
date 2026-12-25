using System;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using static AgentFramework.Model.Tests.TestSupport;

namespace AgentFramework.Model.Tests
{
    public class HttpReasoningTests
    {
        [Test]
        public void RequestContract()
        {
            var config = new ModelConfig();
            var provider = new HttpModelProvider(config);
            config.Model = "gpt-5-test";
            config.UseMaxCompletionTokens = true;
            config.OmitTemperature = true;
            config.MaxTokens = 12000;
            var message = new AgentMessage { Role = MessageRole.User, Content = "Build a scene" };
            var tool = new ModelTool { Name = "scene.document_read", InputSchemaJson = "{\"type\":\"object\"}" };
            var options = new ModelRequestOptions();
            JObject Build(bool withTools, bool stream)
            {
                Assert.That(provider.BuildRequestPreview(new[] { message }, withTools ? new[] { tool } : Array.Empty<ModelTool>(), stream, options,
                    out string body, out string error), Is.True, "HTTP request body builds: " + error);
                var root = Json.ParseObject(body);
                Assert.That(root, Is.Not.Null, "HTTP body is valid JSON");
                return root ?? new JObject();
            }
            var r = Build(true, true);
            Assert.That(r.ContainsKey("reasoning_effort"), Is.False, "default with GPT-5 tools does not inject none");
            Assert.That(r.ContainsKey("thinking") || r.ContainsKey("enable_thinking"), Is.False, "default does not inject gateway thinking");
            config.ReasoningFormat = ReasoningFormat.ReasoningEffort;
            var levels = new[]
            {
                ReasoningEffort.None, ReasoningEffort.Minimal, ReasoningEffort.Low, ReasoningEffort.Medium, ReasoningEffort.High, ReasoningEffort.XHigh,
                ReasoningEffort.Max,
            };
            var expected = new[] { "none", "minimal", "low", "medium", "high", "xhigh", "max" };
            for (int i = 0; i < levels.Length; ++i)
                foreach (bool withTools in new[] { false, true })
                foreach (bool stream in new[] { false, true })
                {
                    config.ReasoningEffort = levels[i];
                    r = Build(withTools, stream);
                    Assert.That(r.Str("reasoning_effort"), Is.EqualTo(expected[i]), "asset effort survives tools and streaming");
                    Assert.That(r.ContainsKey("tools"), Is.EqualTo(withTools), "tools remain attached only to generator requests");
                    Assert.That(r.ContainsKey("stream"), Is.EqualTo(stream), "stream selection preserved");
                    Assert.That(r.ContainsKey("max_completion_tokens"), Is.True, "completion token limit retained");
                    Assert.That(r.ContainsKey("temperature"), Is.False, "omitted temperature stays omitted");
                }
            options.OutputSchemaName = "review";
            options.OutputSchemaJson = "{\"type\":\"object\",\"properties\":{},\"additionalProperties\":false}";
            r = Build(false, false);
            Assert.That(r.ContainsKey("response_format"), Is.True, "review output contract coexists with reasoning");
            foreach (var format in new[] { ReasoningFormat.ThinkingObject, ReasoningFormat.EnableThinking })
            {
                config.ReasoningFormat = format;
                config.ThinkingBudgetTokens = 4096;
                config.EnableThinking = true;
                r = Build(true, false);
                if (format == ReasoningFormat.ThinkingObject)
                {
                    var thinking = r.Obj("thinking");
                    Assert.That(thinking.Str("type"), Is.EqualTo("enabled"), "thinking enabled");
                    Assert.That((int)thinking["budget_tokens"], Is.EqualTo(4096), "nested thinking budget");
                }
                else
                {
                    Assert.That((bool)r["enable_thinking"], Is.True, "boolean thinking enabled");
                    Assert.That((int)r["thinking_budget"], Is.EqualTo(4096), "root thinking budget");
                }
                config.EnableThinking = false;
                r = Build(true, true);
                if (format == ReasoningFormat.ThinkingObject)
                {
                    Assert.That(r.Obj("thinking").Str("type"), Is.EqualTo("disabled"), "thinking explicitly disabled");
                    Assert.That(r.Obj("thinking").ContainsKey("budget_tokens"), Is.False, "disabled thinking omits saved budget");
                }
                else
                {
                    Assert.That((bool)r["enable_thinking"], Is.False, "boolean thinking disabled");
                    Assert.That(r.ContainsKey("thinking_budget"), Is.False, "disabled boolean omits saved budget");
                }
                config.EnableThinking = true;
                config.ThinkingBudgetTokens = 0;
                r = Build(false, false);
                Assert.That(r.ContainsKey("thinking_budget") || (r.ContainsKey("thinking") && r.Obj("thinking").ContainsKey("budget_tokens")),
                    Is.False, "zero budget means omission");
            }
            config.ReasoningFormat = ReasoningFormat.CustomJson;
            config.CustomReasoningJson = "{\"reasoning\":{\"effort\":\"high\",\"budget_tokens\":2048},\"enable_thinking\":true}";
            r = Build(true, false);
            Assert.That((int)r.Obj("reasoning")["budget_tokens"], Is.EqualTo(2048), "custom nested values reach HTTP root");
            Assert.That(r.ContainsKey("reasoning_effort"), Is.False, "custom mode does not also send standard effort");
            config.ReasoningFormat = ReasoningFormat.ProviderDefault;
            r = Build(false, false);
            Assert.That(r.ContainsKey("reasoning") || r.ContainsKey("enable_thinking"), Is.False,
                "switching back to default omits saved custom settings");
        }

        [Test]
        public void InvalidSettingsFailBeforeDispatch()
        {
            var config = new ModelConfig { EndpointUrl = "http://127.0.0.1:1/v1/chat/completions" };
            var provider = new HttpModelProvider(config);
            config.ReasoningFormat = ReasoningFormat.CustomJson;
            foreach (string json in new[]
                     {
                         "", "[]", "{}", "{invalid}", "{\"messages\":[]}", "{\"tools\":[]}", "{\"model\":\"other\"}", "{\"stream\":false}",
                         "{\"max_completion_tokens\":1}", "{\"response_format\":null}", "{\"\":true}",
                     })
            {
                config.CustomReasoningJson = json;
                string body = "stale request";
                Assert.That(provider.BuildRequestPreview(Array.Empty<AgentMessage>(), Array.Empty<ModelTool>(), false, null, out body, out string error),
                    Is.False, "invalid extension is rejected: " + json);
                Assert.That(body, Is.Empty, "failed serialization clears stale body");
                Assert.That(error, Is.Not.Empty, "failure is actionable");
            }
            var call = provider.Start(Array.Empty<AgentMessage>(), Array.Empty<ModelTool>());
            var response = Await(call.Completion);
            Assert.That(response.Succeeded, Is.False, "invalid config fails the actual request entry point");
            Assert.That(response.FinishReason, Is.EqualTo("invalid_reasoning_config"), "configuration failure precedes credential lookup");
            Assert.That(response.Attempts, Is.Empty, "no HTTP attempt was started");
            // A call has one Completion task, which ends once; a finished call reports no activity.
            Assert.That(call.Activity, Is.Null, "invalid request does not remain active");
            config.ReasoningFormat = ReasoningFormat.ThinkingObject;
            config.ThinkingBudgetTokens = -1;
            Assert.That(config.BuildReasoningParameters(out _, out _), Is.False, "negative budget rejected outside the editor too");
            config.ReasoningFormat = ReasoningFormat.ReasoningEffort;
            config.ReasoningEffort = (ReasoningEffort)255;
            Assert.That(config.BuildReasoningParameters(out _, out _), Is.False, "invalid effort rejected");
            config.ReasoningFormat = (ReasoningFormat)255;
            Assert.That(config.BuildReasoningParameters(out _, out _), Is.False, "invalid format rejected");
        }

        // What carries a config to a request is its Clone (the copy ModelOverride fills in), so persistence is checked through
        // that.
        [Test]
        public void AssetSerialization()
        {
            var generator = new ModelConfig
            {
                ReasoningFormat = ReasoningFormat.CustomJson,
                ReasoningEffort = ReasoningEffort.High,
                EnableThinking = false,
                ThinkingBudgetTokens = 8192,
                CustomReasoningJson = "{\"reasoning_effort\":\"high\"}",
            };
            var restored = generator.Clone();
            Assert.That(restored.ReasoningFormat, Is.EqualTo(generator.ReasoningFormat), "format persists");
            Assert.That(restored.ReasoningEffort, Is.EqualTo(generator.ReasoningEffort), "effort persists");
            Assert.That(restored.EnableThinking, Is.False, "switch persists");
            Assert.That(restored.ThinkingBudgetTokens, Is.EqualTo(8192), "budget persists");
            Assert.That(restored.CustomReasoningJson, Is.EqualTo(generator.CustomReasoningJson), "custom JSON persists");
            var reviewer = new ModelConfig();
            Assert.That(reviewer.ReasoningFormat, Is.EqualTo(ReasoningFormat.ProviderDefault), "another model asset retains provider default");
        }
    }
}
