using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace AgentFramework.Model
{
    public enum ModelProtocol
    {
        ChatCompletions,
        Responses,
        /// <summary>Anthropic's Messages API, as Anthropic and compatible services (DeepSeek's /anthropic) serve it. The key goes as x-api-key.</summary>
        AnthropicMessages,
    }

    /// <summary>The reasoning parameters the service takes.</summary>
    public enum ReasoningFormat
    {
        /// <summary>No reasoning parameters.</summary>
        ProviderDefault,
        ReasoningEffort,
        /// <summary>Gateway thinking object (thinking.type).</summary>
        ThinkingObject,
        /// <summary>Gateway thinking boolean (enable_thinking).</summary>
        EnableThinking,
        CustomJson,
        /// <summary>Anthropic Messages: output_config.effort with adaptive thinking (thinking off at None).</summary>
        OutputConfigEffort,
    }

    /// <summary>What goes back with an assistant turn whose reasoning the service does not have.</summary>
    public enum ReasoningReplay
    {
        /// <summary>The turn goes without reasoning: most services take that.</summary>
        None,
        /// <summary>While thinking is on the service refuses a turn without reasoning (DeepSeek): a placeholder goes with it.</summary>
        Placeholder,
        /// <summary>Gemini 3 refuses a step's first tool call without a thought signature: the value its documentation gives goes with it.</summary>
        GeminiSkipSignature,
    }

    /// <summary>How a request asks the service to cache its stable prefix.</summary>
    public enum PromptCacheMarkers
    {
        /// <summary>The service caches prefixes on its own, or not at all.</summary>
        None,
        OpenAIResponses,
        /// <summary>cache_control breakpoints where Claude Code puts them.</summary>
        Anthropic,
    }

    /// <summary>
    /// How to reach one model: everything a request needs. A project whose players bring their own key leaves ApiKey empty and
    /// fills it in on the request's copy (ModelOverride).
    /// </summary>
    public sealed class ModelConfig
    {
        /// <summary>What diagnostics call this config (the asset's name).</summary>
        public string Name = "model";
        public ModelProtocol Protocol = ModelProtocol.ChatCompletions;
        public string EndpointUrl = "https://api.openai.com/v1/chat/completions";
        public string ApiKey = "";
        /// <summary>Names this config to ModelOverride. Empty: requests use it as it is.</summary>
        public string OverrideGroup = "";
        public string Model = "gpt-4.1-mini";
        public double Temperature = 0.2;
        /// <summary>0 sends no output cap (Anthropic Messages, which requires one, sends ContextOutputReserveTokens).</summary>
        public int MaxTokens;
        public double TimeoutSeconds = 60;
        /// <summary>Requests open at this endpoint at once, across every agent using it; 0: no limit.</summary>
        public int MaxConcurrentRequests;
        /// <summary>Verified capacity of the deployment; 0 means unknown.</summary>
        public int ContextWindowTokens;
        public int ContextOutputReserveTokens = 16384;
        public int ContextGrowthReserveTokens = 8192;
        public double ContextSafetyMargin = 0.1;
        public PromptCacheMarkers PromptCacheMarkers = PromptCacheMarkers.None;
        /// <summary>Chat Completions: max_completion_tokens instead of max_tokens.</summary>
        public bool UseMaxCompletionTokens;
        public bool OmitTemperature;
        public bool StreamResponse = true;
        /// <summary>Responses: ask for the public reasoning summary.</summary>
        public bool RequestReasoningSummary = true;
        public ReasoningFormat ReasoningFormat = ReasoningFormat.ProviderDefault;
        public ReasoningEffort ReasoningEffort = ReasoningEffort.Medium;
        /// <summary>With OutputConfigEffort: thinking.type adaptive, which current Claude models require.</summary>
        public bool AdaptiveThinking = true;
        public ReasoningReplay ReasoningReplay = ReasoningReplay.None;
        public bool EnableThinking = true;
        /// <summary>0 omits the budget.</summary>
        public int ThinkingBudgetTokens;
        /// <summary>A JSON object merged at the request root; core request fields cannot be replaced.</summary>
        public string CustomReasoningJson = "";
        public RetryPolicy RetryPolicy = new RetryPolicy();

        public ModelConfig Clone()
        {
            var copy = (ModelConfig)MemberwiseClone();
            copy.RetryPolicy = RetryPolicy.Clone();
            return copy;
        }

        int AnthropicMaxTokens => MaxTokens > 0 ? MaxTokens : Math.Max(1, ContextOutputReserveTokens);

        public bool ApplyOutputTokenLimit(JObject request, out string error)
        {
            error = "";
            if (MaxTokens < 0)
            {
                error = "MaxTokens must be zero (omit the project output cap) or positive.";
                return false;
            }
            if (Protocol == ModelProtocol.AnthropicMessages)
                request["max_tokens"] = AnthropicMaxTokens;
            else if (MaxTokens > 0)
                request[Protocol == ModelProtocol.Responses ? "max_output_tokens" : UseMaxCompletionTokens ? "max_completion_tokens" : "max_tokens"] =
                    MaxTokens;
            return true;
        }

        /// <summary>The effort's name as the services take it; empty for a value that is not one.</summary>
        public static string EffortName(ReasoningEffort effort)
        {
            switch (effort)
            {
                case ReasoningEffort.None: return "none";
                case ReasoningEffort.Minimal: return "minimal";
                case ReasoningEffort.Low: return "low";
                case ReasoningEffort.Medium: return "medium";
                case ReasoningEffort.High: return "high";
                case ReasoningEffort.XHigh: return "xhigh";
                case ReasoningEffort.Max: return "max";
                default: return "";
            }
        }

        // Fields a custom reasoning extension cannot set: it configures reasoning, not messages, tools or output contract.
        static readonly HashSet<string> CoreRequestFields = new HashSet<string>
        {
            "model", "messages", "tools", "tool_choice", "functions", "function_call", "parallel_tool_calls", "response_format", "stream",
            "stream_options", "temperature", "max_tokens", "max_completion_tokens", "n", "input", "instructions", "previous_response_id",
            "conversation", "store", "include", "text", "max_output_tokens", "background",
        };

        static int AnthropicThinkingBudget(ReasoningEffort effort)
        {
            switch (effort)
            {
                case ReasoningEffort.Minimal: return 1024;
                case ReasoningEffort.Low: return 4000;
                case ReasoningEffort.Medium: return 10000;
                case ReasoningEffort.High: return 31999;
                case ReasoningEffort.XHigh: return 47999;
                case ReasoningEffort.Max: return 63999;
                default: return 0;
            }
        }

        bool AnthropicThinking(ReasoningEffort level, bool thinking, JObject parameters, out string error)
        {
            error = "";
            if (ReasoningFormat == ReasoningFormat.ProviderDefault)
                return true;
            if (ReasoningFormat == ReasoningFormat.OutputConfigEffort)
            {
                bool off = level == ReasoningEffort.None;
                string effort = EffortName(level);
                if (effort.Length == 0)
                {
                    error = "ReasoningEffort is invalid.";
                    return false;
                }
                parameters["thinking"] = Json.Typed(off ? "disabled" : AdaptiveThinking ? "adaptive" : "enabled");
                // Current Claude models send their thinking blocks empty unless a summary is asked for.
                if (!off && AdaptiveThinking && RequestReasoningSummary)
                    parameters["thinking"]["display"] = "summarized";
                if (!off)
                    parameters["output_config"] = new JObject { ["effort"] = effort };
                return true;
            }
            bool byEffort = ReasoningFormat == ReasoningFormat.ReasoningEffort;
            if (!byEffort && ReasoningFormat != ReasoningFormat.ThinkingObject)
            {
                error = "Anthropic Messages uses Reasoning Effort, the thinking object or Custom Reasoning JSON; enable_thinking is a " +
                        "Chat Completions gateway field.";
                return false;
            }
            bool on = byEffort ? level != ReasoningEffort.None : thinking;
            int wanted = byEffort ? AnthropicThinkingBudget(level) : ThinkingBudgetTokens;
            if (wanted < 0 || (byEffort && on && wanted == 0))
            {
                error = byEffort ? "ReasoningEffort is invalid." : "ThinkingBudgetTokens must be zero (omit) or positive.";
                return false;
            }
            var block = Json.Typed(on ? "enabled" : "disabled");
            // Thinking counts toward max_tokens and has to leave room under it.
            int budget = Math.Min(wanted, AnthropicMaxTokens - 1);
            if (on && wanted > 0 && budget < 1024)
            {
                error = $"A thinking budget takes at least 1024 tokens below max_tokens ({AnthropicMaxTokens}); raise MaxTokens.";
                return false;
            }
            if (on && wanted > 0)
                block["budget_tokens"] = budget;
            parameters["thinking"] = block;
            return true;
        }

        /// <summary>
        /// Only the explicit reasoning fields. Options may replace the effort: sent as the effort with Reasoning Effort and Output
        /// Config Effort; with the thinking formats None turns thinking off and any other level on. Anthropic Messages turns the
        /// effort into thinking {type, budget_tokens} (Claude Code's think, think hard and ultrathink budgets).
        /// </summary>
        public bool BuildReasoningParameters(out JObject parameters, out string error, ModelRequestOptions options = null)
        {
            parameters = new JObject();
            error = "";
            bool overridden = options != null && options.OverrideReasoningEffort;
            ReasoningEffort level = overridden ? options.ReasoningEffort : ReasoningEffort;
            bool thinking = overridden ? level != ReasoningEffort.None : EnableThinking;
            if (Protocol == ModelProtocol.AnthropicMessages && ReasoningFormat != ReasoningFormat.CustomJson)
                return AnthropicThinking(level, thinking, parameters, out error);
            switch (ReasoningFormat)
            {
                case ReasoningFormat.ProviderDefault:
                    return true;
                case ReasoningFormat.ReasoningEffort:
                {
                    string effort = EffortName(level);
                    if (effort.Length == 0)
                    {
                        error = "ReasoningEffort is invalid.";
                        return false;
                    }
                    if (Protocol == ModelProtocol.Responses)
                        parameters["reasoning"] = new JObject { ["effort"] = effort };
                    else
                        parameters["reasoning_effort"] = effort;
                    return true;
                }
                case ReasoningFormat.ThinkingObject:
                case ReasoningFormat.EnableThinking:
                {
                    if (Protocol == ModelProtocol.Responses)
                    {
                        error = "Responses uses Reasoning Effort or Custom Reasoning JSON; gateway thinking formats are for Chat Completions.";
                        return false;
                    }
                    if (ThinkingBudgetTokens < 0)
                    {
                        error = "ThinkingBudgetTokens must be zero (omit) or positive.";
                        return false;
                    }
                    if (ReasoningFormat == ReasoningFormat.ThinkingObject)
                    {
                        var block = Json.Typed(thinking ? "enabled" : "disabled");
                        if (thinking && ThinkingBudgetTokens > 0)
                            block["budget_tokens"] = ThinkingBudgetTokens;
                        parameters["thinking"] = block;
                    }
                    else
                    {
                        parameters["enable_thinking"] = thinking;
                        if (thinking && ThinkingBudgetTokens > 0)
                            parameters["thinking_budget"] = ThinkingBudgetTokens;
                    }
                    return true;
                }
                case ReasoningFormat.CustomJson:
                {
                    var custom = Json.ParseObject(CustomReasoningJson);
                    if (custom == null || custom.Count == 0)
                    {
                        error = "CustomReasoningJson must be a non-empty JSON object.";
                        return false;
                    }
                    foreach (var field in custom.Properties())
                        if (field.Name.Trim().Length == 0 || CoreRequestFields.Contains(field.Name.ToLowerInvariant()))
                        {
                            error = "CustomReasoningJson cannot override core request fields or use an empty field name.";
                            return false;
                        }
                    parameters = custom;
                    return true;
                }
                case ReasoningFormat.OutputConfigEffort:
                    error = "Output Config Effort is an Anthropic Messages format; use Reasoning Effort with the other protocols.";
                    return false;
                default:
                    error = "ReasoningFormat is invalid.";
                    return false;
            }
        }

        /// <summary>The key with surrounding whitespace removed; false with a diagnostic when there is none.</summary>
        public bool ResolveApiKey(out string apiKey, out string error)
        {
            apiKey = (ApiKey ?? "").Trim();
            error = "";
            if (apiKey.Length > 0)
                return true;
            error = $"Model config '{Name}' has an empty Api Key. Fill in the API key in the settings.";
            return false;
        }

        /// <summary>Whether another service wrote this assistant turn, so its reasoning and signatures cannot go back to this one.</summary>
        public bool IsForeignTurn(AgentMessage message) =>
            string.IsNullOrEmpty(message.ServedBy) ? !string.IsNullOrEmpty(OverrideGroup) : message.ServedBy != EndpointUrl;

        public bool ResolveContextInputTokenLimit(out long limit, out string error)
        {
            limit = 0;
            error = "";
            if (ContextWindowTokens == 0)
                return true;
            if (ContextWindowTokens < 0 || ContextOutputReserveTokens < 1 || ContextGrowthReserveTokens < 0 || double.IsNaN(ContextSafetyMargin) ||
                double.IsInfinity(ContextSafetyMargin) || ContextSafetyMargin < 0 || ContextSafetyMargin > .5)
            {
                error = "Invalid model context capacity/reserves configuration";
                return false;
            }
            limit = (long)Math.Floor(ContextWindowTokens * (1.0 - ContextSafetyMargin)) - Math.Max(MaxTokens, ContextOutputReserveTokens) -
                    ContextGrowthReserveTokens;
            if (limit > 0)
                return true;
            error = "Model context reserves leave no input capacity; configure the verified window and reserves";
            return false;
        }
    }

    /// <summary>
    /// Lets the application change what a config's requests use while it runs (its players' own service, key, model or effort)
    /// without touching the config: a config that names an OverrideGroup is sent as a copy with this function applied.
    /// </summary>
    public static class ModelOverride
    {
        static readonly object Lock = new object();
        static Action<ModelConfig> _apply;
        static long _revision = 1;

        /// <summary>Replaces the function (at most one in a process), returning the one it replaces.</summary>
        public static Action<ModelConfig> Set(Action<ModelConfig> apply)
        {
            lock (Lock)
            {
                var previous = _apply;
                _apply = apply;
                ++_revision;
                return previous;
            }
        }

        /// <summary>What the function gives has changed: the next requests take new copies.</summary>
        public static void Changed()
        {
            lock (Lock)
                ++_revision;
        }

        public static bool AppliesTo(ModelConfig config)
        {
            lock (Lock)
                return config != null && !string.IsNullOrEmpty(config.OverrideGroup) && _apply != null;
        }

        public static void ApplyTo(ModelConfig copy)
        {
            Action<ModelConfig> apply;
            lock (Lock)
                apply = _apply;
            apply?.Invoke(copy);
        }

        public static long Revision
        {
            get
            {
                lock (Lock)
                    return _revision;
            }
        }
    }
}
