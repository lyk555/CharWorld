using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace AgentFramework.Model
{
    /// <summary>OpenAI's Chat Completions API and the many services that speak it.</summary>
    public static class ChatCompletionsProtocol
    {
        // A message's rich content as content parts; false when it has nothing but text (then the plain string form goes).
        static bool ContentParts(AgentMessage message, JArray parts)
        {
            if (!message.HasRichContent())
                return false;
            foreach (var part in message.ContentParts)
            {
                switch (part.Type)
                {
                    case ContentPartType.Text:
                        if (part.Text.Length == 0)
                            continue;
                        parts.Add(new JObject { ["type"] = "text", ["text"] = part.Text });
                        break;
                    case ContentPartType.ImageUrl:
                    case ContentPartType.ImageBytes:
                    {
                        string url;
                        if (part.Type == ContentPartType.ImageUrl)
                            url = part.Url;
                        else if (part.Bytes.Length > 0)
                            url = $"data:{(string.IsNullOrEmpty(part.MimeType) ? "image/png" : part.MimeType)};base64,{Convert.ToBase64String(part.Bytes)}";
                        else
                            url = "";
                        if (url.Length == 0)
                            continue;
                        var image = new JObject { ["url"] = url };
                        if (part.Detail.Length > 0)
                            image["detail"] = part.Detail;
                        parts.Add(new JObject { ["type"] = "image_url", ["image_url"] = image });
                        break;
                    }
                    default:
                        // An unresolved artifact is never sent: the resolver turns these into images first.
                        ModelLog.Error($"Content part references artifact '{part.ArtifactId}' that was never resolved; it will not be sent.");
                        continue;
                }
            }
            return parts.Count > 0;
        }

        // extra_content for a call Gemini did not write, with the value its documentation gives for that.
        static JObject SkippedThoughtSignature() =>
            new JObject { ["google"] = new JObject { ["thought_signature"] = "skip_thought_signature_validator" } };

        // A turn's tool calls as Chat Completions takes them back.
        static void PrepareToolCallHistory(ModelConfig config, AgentMessage message, JArray toolCalls)
        {
            for (int i = 0; i < toolCalls.Count; ++i)
            {
                if (!(toolCalls[i] is JObject call))
                    continue;
                // What the service asked to get back goes back to that service only; a step's first call needs a signature where
                // the service insists on one.
                if (config.IsForeignTurn(message))
                    call.Remove("extra_content");
                if (config.ReasoningReplay == ReasoningReplay.GeminiSkipSignature && i == 0 && !call.ContainsKey("extra_content"))
                    call["extra_content"] = SkippedThoughtSignature();
                // The function name sanitized in the history too, so later requests do not send the dotted name again.
                if (call.Obj("function") is JObject function && function.TryStr("name", out string name))
                    function["name"] = ToolNames.Sanitize(name);
            }
        }

        public static bool BuildRequest(ModelConfig config, IReadOnlyList<AgentMessage> messages, IReadOnlyList<ModelTool> tools, bool stream,
            ModelRequestOptions options, out string body, out string error)
        {
            body = "";
            options = options ?? new ModelRequestOptions();
            if (!config.BuildReasoningParameters(out JObject reasoning, out error, options))
                return false;
            var root = new JObject();
            foreach (var field in reasoning.Properties())
                root[field.Name] = field.Value.DeepClone();
            root["model"] = config.Model;
            if (stream)
                root["stream"] = true;
            if (!config.OmitTemperature)
                root["temperature"] = config.Temperature;
            if (!config.ApplyOutputTokenLimit(root, out error))
                return false;
            var jsonMessages = new JArray();
            foreach (var message in messages)
            {
                var json = new JObject { ["role"] = MessageNames.Role(message.Role) };
                if (message.Role == MessageRole.Tool)
                {
                    // Tool results are always plain text: the endpoints take no content parts on a tool message.
                    json["tool_call_id"] = message.ToolCallId;
                    json["content"] = message.Content;
                }
                else
                {
                    var parts = new JArray();
                    if (ContentParts(message, parts))
                        json["content"] = parts;
                    else
                        json["content"] = message.Content;
                }
                if (message.Role == MessageRole.Assistant && !string.IsNullOrEmpty(message.ToolCallsJson))
                {
                    var calls = Json.ParseArray(message.ToolCallsJson);
                    if (calls != null)
                    {
                        PrepareToolCallHistory(config, message, calls);
                        json["tool_calls"] = calls;
                    }
                }
                jsonMessages.Add(json);
            }
            root["messages"] = jsonMessages;
            var jsonTools = new JArray();
            foreach (var tool in tools)
            {
                var parameters = Json.ParseObject(tool.InputSchemaJson) ?? new JObject { ["type"] = "object" };
                jsonTools.Add(new JObject
                {
                    ["type"] = "function",
                    ["function"] = new JObject
                    {
                        ["name"] = ToolNames.Sanitize(tool.Name),
                        ["description"] = tool.Description,
                        ["parameters"] = parameters,
                    },
                });
            }
            if (jsonTools.Count > 0)
            {
                root["tools"] = jsonTools;
                root["tool_choice"] = options.DisallowToolCalls ? "none" : "auto";
            }
            if (!string.IsNullOrEmpty(options.OutputSchemaJson))
            {
                var schema = Json.ParseObject(options.OutputSchemaJson);
                if (schema != null)
                    root["response_format"] = new JObject
                    {
                        ["type"] = "json_schema",
                        ["json_schema"] = new JObject
                        {
                            ["name"] = string.IsNullOrEmpty(options.OutputSchemaName) ? "agent_response" : options.OutputSchemaName,
                            ["strict"] = options.StrictSchema,
                            ["schema"] = schema,
                        },
                    };
                else
                    // A malformed schema would otherwise look like the model ignoring the format it was asked for.
                    ModelLog.Error("OutputSchemaJson is not valid JSON; the request will be sent without response_format.");
            }
            body = Json.Write(root);
            return true;
        }

        /// <summary>A Chat Completions tool call's extra_content as JSON; empty when it has none.</summary>
        public static string ExtraContentOf(JObject toolCall) => toolCall.Obj("extra_content") is JObject extra ? Json.Write(extra) : "";

        /// <summary>A reply stopped at the output limit ("length") is not a finished one: the text so far is kept, calls begun are not run.</summary>
        public static bool StoppedAtOutputLimit(ModelResponse response)
        {
            if (response.FinishReason != "length")
                return false;
            response.TruncatedInToolCall = response.ToolCalls.Count > 0;
            response.ToolCalls.Clear();
            response.FinishReason = "max_output_tokens";
            response.ErrorMessage = response.TruncatedInToolCall
                ? "Model response stopped at the output limit while writing a tool call, which was not executed."
                : "Model response stopped at the output limit while writing text.";
            return true;
        }

        static void ParseUsage(JObject root, ModelUsage usage)
        {
            var json = root.Obj("usage");
            if (json == null)
                return;
            if (json.TryLong("prompt_tokens", out long input))
                usage.InputTokens = input;
            if (json.TryLong("completion_tokens", out long output))
                usage.OutputTokens = output;
            if (json.TryLong("total_tokens", out long total))
                usage.TotalTokens = total;
            if (usage.TotalTokens == 0)
                usage.TotalTokens = usage.InputTokens + usage.OutputTokens;
            if (json.Obj("prompt_tokens_details").TryLong("cached_tokens", out long cached) && cached >= 0 && cached <= usage.InputTokens)
                usage.CachedInputTokens = cached;
        }

        public static bool ParseResponse(string body, ModelResponse response)
        {
            var root = Json.ParseObject(body);
            if (root == null)
            {
                response.FinishReason = "invalid_json";
                response.ErrorMessage = "Model response body is not valid JSON.";
                return false;
            }
            var choices = root.Arr("choices");
            if (choices == null || choices.Count == 0)
            {
                response.FinishReason = "missing_choices";
                response.ErrorMessage = "Model response JSON does not contain a non-empty choices array.";
                return false;
            }
            if (!(choices[0] is JObject choice))
            {
                response.FinishReason = "invalid_choice";
                response.ErrorMessage = "Model response first choice is not an object.";
                return false;
            }
            response.FinishReason = choice.Str("finish_reason") ?? response.FinishReason;
            ParseUsage(root, response.Usage);
            if (!(choice.Obj("message") is JObject message))
            {
                response.FinishReason = "missing_message";
                response.ErrorMessage = "Model response choice does not contain a valid message object.";
                return false;
            }
            response.AssistantMessage = message.Str("content") ?? response.AssistantMessage;
            response.ReasoningSummary = message.Str("reasoning_summary") ?? response.ReasoningSummary;
            foreach (var value in message.Arr("tool_calls") ?? new JArray())
            {
                if (!(value is JObject callObject) || !(callObject.Obj("function") is JObject function))
                    continue;
                var call = new ToolCall
                {
                    Id = callObject.Str("id") ?? "",
                    Name = function.Str("name") ?? "",
                    ArgumentsJson = function.Str("arguments") ?? "{}",
                    ExtraContentJson = ExtraContentOf(callObject),
                };
                if (call.Name.Length > 0)
                    response.ToolCalls.Add(call);
            }
            return !StoppedAtOutputLimit(response);
        }
    }

    /// <summary>Where the framework's diagnostics go; the host sets it (Unity's console, a test's log). Nothing by default.</summary>
    public static class ModelLog
    {
        public static Action<string> OnError;
        public static Action<string> OnWarning;
        public static Action<string> OnInfo;

        public static void Error(string message) => OnError?.Invoke("[AgentFramework.Model] " + message);
        public static void Warning(string message) => OnWarning?.Invoke("[AgentFramework.Model] " + message);
        public static void Info(string message) => OnInfo?.Invoke("[AgentFramework.Model] " + message);
    }
}
