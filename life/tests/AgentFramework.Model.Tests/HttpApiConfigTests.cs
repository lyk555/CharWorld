using System;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using static AgentFramework.Model.Tests.TestSupport;

namespace AgentFramework.Model.Tests
{
    public class HttpApiConfigTests
    {
        // The config's key is the only credential source.
        [Test]
        public void AssetIsOnlyCredentialSource()
        {
            var config = new ModelConfig { ApiKey = "  fixture-asset-key  " };
            string key = "stale-key", error = "stale-error";
            Assert.That(config.ResolveApiKey(out key, out error), Is.True, "The config's key works");
            Assert.That(key, Is.EqualTo("fixture-asset-key"), "Surrounding whitespace is trimmed");
            Assert.That(error, Is.Empty, "Success clears stale errors");

            config.ApiKey = " \t\n";
            Assert.That(config.ResolveApiKey(out key, out error), Is.False, "An empty key does not fall back to an external source");
            Assert.That(key, Is.Empty, "Failure clears stale credential output");
            Assert.That(error.Contains("Api Key") && error.Contains(config.Name), Is.True, "Failure points to the config's Api Key field");
            Assert.That(error, Does.Not.Contain("fixture-asset-key"), "Failure does not include the previous credential");

            config.EndpointUrl = "http://127.0.0.1:1/v1/chat/completions";
            var response = Await(new HttpModelProvider(config).RequestAsync(Array.Empty<AgentMessage>()));
            Assert.That(response.Succeeded, Is.False, "Empty asset credential is rejected before HTTP dispatch");
            Assert.That(response.FinishReason, Is.EqualTo("missing_api_key"), "Missing-key diagnostic is returned");
            Assert.That(response.Attempts, Is.Empty, "No request sent");
        }

        // A config reaches a request as its Clone, so what persists is checked through Clone.
        [Test]
        public void SettingsPersistIndependently()
        {
            var generator = new ModelConfig
            {
                Protocol = ModelProtocol.Responses,
                EndpointUrl = "https://generator.example.invalid/v1/responses",
                Model = "fixture-generation-model",
                ApiKey = "fixture-generation-key",
                Temperature = .35,
                MaxTokens = 4096,
                TimeoutSeconds = 90,
                StreamResponse = false,
                UseMaxCompletionTokens = true,
                OmitTemperature = true,
                ReasoningFormat = ReasoningFormat.ReasoningEffort,
                ReasoningEffort = ReasoningEffort.High,
            };
            generator.RetryPolicy.MaxAttempts = 3;
            var restored = generator.Clone();
            Assert.That(restored.Protocol, Is.EqualTo(ModelProtocol.Responses), "Protocol persists");
            Assert.That(restored.EndpointUrl, Is.EqualTo(generator.EndpointUrl), "Endpoint persists");
            Assert.That(restored.Model, Is.EqualTo(generator.Model), "Model persists");
            Assert.That(restored.ApiKey, Is.EqualTo(generator.ApiKey), "Key persists");
            Assert.That(restored.Temperature, Is.EqualTo(generator.Temperature), "Temperature persists");
            Assert.That(restored.MaxTokens, Is.EqualTo(generator.MaxTokens), "Token limit persists");
            Assert.That(restored.TimeoutSeconds, Is.EqualTo(generator.TimeoutSeconds), "Timeout persists");
            Assert.That(restored.RetryPolicy.MaxAttempts, Is.EqualTo(generator.RetryPolicy.MaxAttempts), "Retry limit persists");
            Assert.That(restored.RetryPolicy, Is.Not.SameAs(generator.RetryPolicy), "The copy has its own retry policy");
            Assert.That(restored.StreamResponse, Is.False, "Streaming persists");
            Assert.That(restored.UseMaxCompletionTokens && restored.OmitTemperature, Is.True, "Protocol options persist");
            Assert.That(restored.ReasoningEffort, Is.EqualTo(ReasoningEffort.High), "Reasoning persists");
            var reviewer = new ModelConfig { ApiKey = "fixture-review-key" };
            Assert.That(reviewer.Protocol, Is.EqualTo(ModelProtocol.ChatCompletions), "Other assets retain Chat Completions compatibility by default");
            Assert.That(reviewer.ResolveApiKey(out string key, out _), Is.True, "Review key resolves independently");
            Assert.That(key, Is.EqualTo(reviewer.ApiKey), "Review uses its own config");
            Assert.That(generator.ApiKey, Is.EqualTo("fixture-generation-key"), "Generator key is unchanged");
        }

        // An asset that names a group goes with a copy the override has filled in; the asset stays as it was, and a change takes the
        // next request.
        [Test]
        public void OverrideFillsACopy()
        {
            string key = "first";
            var previous = ModelOverride.Set(copy =>
            {
                copy.ApiKey = key;
                copy.EndpointUrl = "https://override.example.invalid/v1/chat/completions";
            });
            try
            {
                var asset = new ModelConfig { EndpointUrl = "https://asset.example.invalid/v1/chat/completions", ApiKey = "asset-key" };
                var provider = new HttpModelProvider(asset);
                Assert.That(provider.EffectiveConfig, Is.SameAs(asset), "Without a group the asset goes as it is");
                asset.OverrideGroup = "Group";
                var copy = provider.EffectiveConfig;
                Assert.That(copy, Is.Not.SameAs(asset), "With a group a copy goes");
                Assert.That(copy.ApiKey, Is.EqualTo("first"), "The copy has the override");
                Assert.That(asset.ApiKey, Is.EqualTo("asset-key"), "The asset has its own");
                Assert.That(provider.EffectiveConfig, Is.SameAs(copy), "The copy lasts until something changes");
                key = "second";
                ModelOverride.Changed();
                Assert.That(provider.EffectiveConfig.ApiKey, Is.EqualTo("second"), "A change takes the next request");
            }
            finally
            {
                ModelOverride.Set(previous);
            }
        }

        // Which turns count as another service's.
        [Test]
        public void ForeignTurns()
        {
            var config = new ModelConfig { EndpointUrl = "https://a.example.invalid" };
            var turn = new AgentMessage();
            Assert.That(config.IsForeignTurn(turn), Is.False, "Unmarked, on an asset whose service cannot change: its own");
            config.OverrideGroup = "Group";
            Assert.That(config.IsForeignTurn(turn), Is.True, "Unmarked, where the service can change: not known to be its own");
            turn.ServedBy = config.EndpointUrl;
            Assert.That(config.IsForeignTurn(turn), Is.False, "Marked with this endpoint");
            turn.ServedBy = "https://b.example.invalid";
            Assert.That(config.IsForeignTurn(turn), Is.True, "Marked with another");
        }

        // What a Chat Completions service sends with a tool call (Gemini's thought signature) comes back to that service with the
        // call, from a reply whole or streamed; another service does not get it.
        [Test]
        public void ToolCallExtraContent()
        {
            const string signature = "\"extra_content\":{\"google\":{\"thought_signature\":\"SIG\"}}";
            var config = new ModelConfig { EndpointUrl = "https://a.example.invalid/v1/chat/completions" };
            var provider = new HttpModelProvider(config);
            var whole = new ModelResponse();
            string reply = "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"tool_calls\":[{\"id\":\"c1\",\"type\":\"function\"," + signature +
                           ",\"function\":{\"name\":\"look\",\"arguments\":\"{}\"}}]},\"finish_reason\":\"tool_calls\"}]}";
            Assert.That(HttpModelProvider.ParseResponseBody(provider.EffectiveConfig, reply, whole), Is.True, "A whole reply parses");
            Assert.That(whole.ToolCalls.Count, Is.EqualTo(1), "One call");
            if (whole.ToolCalls.Count == 1)
                Assert.That(whole.ToolCalls[0].ExtraContentJson, Does.Contain("SIG"), "It keeps what came with it");
            var stream = new SseStream(ModelProtocol.ChatCompletions, null);
            stream.ConsumeDataPayload("{\"choices\":[{\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"c1\"," + signature +
                                      ",\"function\":{\"name\":\"look\",\"arguments\":\"{}\"}}]}}]}");
            var streamed = new ModelResponse();
            Assert.That(stream.BuildResponse(streamed), Is.True, "A stream builds");
            Assert.That(streamed.ToolCalls.Count, Is.EqualTo(1), "One streamed call");
            Assert.That(streamed.ToolCalls[0].ExtraContentJson, Does.Contain("SIG"), "It keeps what came with it");
            var turn = new AgentMessage
            {
                Role = MessageRole.Assistant,
                ToolCallsJson = "[{\"id\":\"c1\",\"type\":\"function\"," + signature + ",\"function\":{\"name\":\"look\",\"arguments\":\"{}\"}}]",
                ServedBy = config.EndpointUrl,
            };
            Assert.That(provider.BuildRequestPreview(new[] { turn }, null, false, null, out string body, out _), Is.True, "Builds");
            Assert.That(body, Does.Contain("SIG"), "It goes back to the service that sent it");
            turn.ServedBy = "https://b.example.invalid/v1/chat/completions";
            Assert.That(provider.BuildRequestPreview(new[] { turn }, null, false, null, out body, out _), Is.True, "Builds");
            Assert.That(body, Does.Not.Contain("SIG"), "Another service does not get it");
        }

        // At the end, a zero-cap config is checked through Clone.
        [Test]
        public void OptionalOutputTokenLimit()
        {
            var config = new ModelConfig();
            Assert.That(config.MaxTokens, Is.EqualTo(0), "A new config has no added output cap");
            var provider = new HttpModelProvider(config);
            var user = new AgentMessage { Role = MessageRole.User, Content = "Offline token-limit contract fixture" };
            var tool = new ModelTool { Name = "scene.document_patch", InputSchemaJson = "{\"type\":\"object\"}" };
            foreach (var protocol in new[] { ModelProtocol.ChatCompletions, ModelProtocol.Responses })
            foreach (bool completionField in new[] { false, true })
            foreach (bool stream in new[] { false, true })
            foreach (int limit in new[] { 0, 12000 })
            {
                config.Protocol = protocol;
                config.UseMaxCompletionTokens = completionField;
                config.MaxTokens = limit;
                Assert.That(provider.BuildRequestPreview(new[] { user }, new[] { tool }, stream, null, out string body, out string error), Is.True,
                    "Request builds without an API call: " + error);
                var root = Json.ParseObject(body);
                Assert.That(root, Is.Not.Null, "Request JSON parses");
                string expected = protocol == ModelProtocol.Responses ? "max_output_tokens" : completionField ? "max_completion_tokens" : "max_tokens";
                foreach (string field in new[] { "max_output_tokens", "max_completion_tokens", "max_tokens" })
                {
                    Assert.That(root.ContainsKey(field), Is.EqualTo(limit > 0 && field == expected),
                        "Only an explicitly positive limit sends the matching field");
                    if (limit > 0 && field == expected)
                        Assert.That((int)root[field], Is.EqualTo(limit), "Positive limit preserved");
                }
                Assert.That(root.ContainsKey("tools"), Is.True, "Tool schema survives cap removal");
                Assert.That(root.ContainsKey("stream") && (bool)root["stream"], Is.EqualTo(stream), "Stream choice survives cap removal");
            }
            foreach (var protocol in new[] { ModelProtocol.ChatCompletions, ModelProtocol.Responses })
            {
                config.Protocol = protocol;
                config.MaxTokens = -1;
                Assert.That(provider.BuildRequestPreview(new[] { user }, null, false, null, out string body, out string error), Is.False,
                    "Negative output cap rejected before dispatch");
                Assert.That(body.Length == 0 && error.Contains("zero"), Is.True, "Invalid cap clears request body and explains how to disable it");
            }
            config.MaxTokens = 0;
            config.ApiKey = "fixture-key-retained";
            var restored = config.Clone();
            Assert.That(restored.MaxTokens, Is.EqualTo(0), "Uncapped asset loads without a positive default cap");
            Assert.That(restored.ApiKey, Is.EqualTo(config.ApiKey), "Credential survives zero-cap serialization");
        }
    }
}
