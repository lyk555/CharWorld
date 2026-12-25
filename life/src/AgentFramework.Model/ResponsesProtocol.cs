using System;
using System.Collections.Generic;
using System.Text;
using Newtonsoft.Json.Linq;

namespace AgentFramework.Model
{
    /// <summary>OpenAI's Responses API.</summary>
    public static class ResponsesProtocol
    {
        static bool Fail(ModelResponse response, string reason, string error)
        {
            response.ToolCalls.Clear();
            response.AssistantMessage = "";
            response.ReasoningSummary = "";
            response.ResponsesOutputJson = "";
            response.FinishReason = reason;
            response.ErrorMessage = error;
            return false;
        }

        static string Left(string s, int n) => s.Length <= n ? s : s.Substring(0, n);

        static string EmptyOutputDiagnostic(JObject root, JArray output)
        {
            var diagnostic = new JObject
            {
                ["error_type"] = "empty_output",
                ["response_status"] = "completed",
                ["output_items_count"] = output.Count,
            };
            if (root.Obj("usage").Obj("output_tokens_details").TryLong("reasoning_tokens", out long reasoningTokens))
                diagnostic["reasoning_tokens"] = reasoningTokens;
            var items = new JArray();
            // Bounded structural metadata only. Do not copy output text, arguments, summaries or encrypted reasoning.
            for (int i = 0; i < Math.Min(output.Count, 64); ++i)
            {
                var o = output[i] as JObject;
                var item = new JObject { ["output_index"] = i };
                foreach (string key in new[] { "type", "role", "status" })
                    if (o.TryStr(key, out string value))
                        item[key] = Left(value, 80);
                if (o.Arr("content") is JArray content)
                {
                    item["content_parts_count"] = content.Count;
                    var parts = new JArray();
                    for (int p = 0; p < Math.Min(content.Count, 64); ++p)
                    {
                        if (!(content[p] is JObject part))
                            continue;
                        var shape = new JObject();
                        if (part.TryStr("type", out string type))
                            shape["type"] = Left(type, 80);
                        if (part.TryStr("text", out string text))
                        {
                            shape["text_characters"] = text.Length;
                            shape["text_is_whitespace"] = text.Trim().Length == 0;
                        }
                        parts.Add(shape);
                    }
                    item["content_parts"] = parts;
                }
                item["has_encrypted_content"] = o != null && o.ContainsKey("encrypted_content");
                items.Add(item);
            }
            diagnostic["output_items"] = items;
            diagnostic["metadata_truncated"] = output.Count > 64;
            return Json.Write(diagnostic);
        }

        // The reply's token usage; cached and cache-write counts only when they fit inside the input.
        static void ReadUsage(JObject root, ModelUsage usage)
        {
            var json = root.Obj("usage");
            if (json == null)
                return;
            json.TryLong("input_tokens", out usage.InputTokens);
            var details = json.Obj("input_tokens_details");
            if (details.TryLong("cached_tokens", out long cached) && cached >= 0 && cached <= usage.InputTokens)
                usage.CachedInputTokens = cached;
            if (details.TryLong("cache_write_tokens", out long written) && written >= 0 && written <= usage.InputTokens &&
                (usage.CachedInputTokens < 0 || written <= usage.InputTokens - usage.CachedInputTokens))
                usage.CacheWriteInputTokens = written;
            json.TryLong("output_tokens", out usage.OutputTokens);
            if (!json.TryLong("total_tokens", out usage.TotalTokens))
                usage.TotalTokens = usage.InputTokens + usage.OutputTokens;
        }

        // What a reply cut off at the output limit had written: its text, its message and function-call items (no reasoning),
        // and whether a function call had begun.
        static bool ReadTruncatedOutput(JObject root, ModelResponse response)
        {
            Fail(response, "max_output_tokens", "");
            var kept = new JArray();
            var text = new StringBuilder();
            foreach (var value in root.Arr("output") ?? new JArray())
            {
                var item = value as JObject;
                string type = item.Str("type");
                if (type != "message" && type != "function_call")
                    continue;
                kept.Add(value.DeepClone());
                response.TruncatedInToolCall |= type == "function_call";
                if (type == "message")
                    foreach (var part in item.Arr("content") ?? new JArray())
                        if ((part as JObject).TryStr("text", out string piece))
                            text.Append(piece);
            }
            response.TruncatedOutputJson = Json.Write(kept);
            response.AssistantMessage = text.ToString();
            response.ErrorMessage = "Responses request did not complete: incomplete max_output_tokens (" +
                                    (response.TruncatedInToolCall
                                        ? "the reply reached the output limit while writing a tool call, which was not executed"
                                        : text.Length == 0
                                            ? "the reply reached the output limit before writing any text or tool call"
                                            : "the reply reached the output limit while writing text") + ")";
            return false;
        }

        // While thinking is on, a service that wants reasoning with every turn gets a placeholder with a turn that has none.
        static bool WantsReasoningPlaceholder(ModelConfig config, JObject root)
        {
            string effort = root.Obj("reasoning").Str("effort");
            return config.ReasoningReplay == ReasoningReplay.Placeholder && effort != null && effort != "none";
        }

        static JObject ReasoningPlaceholder()
        {
            var text = Json.Typed("reasoning_text");
            text["text"] = ".";
            var placeholder = Json.Typed("reasoning");
            placeholder["summary"] = new JArray();
            placeholder["content"] = new JArray { text };
            return placeholder;
        }

        // A reply's own output items as they came, opaque reasoning included.
        static bool AddOwnOutput(AgentMessage message, bool placeholder, JArray input, out string error)
        {
            error = "";
            var output = Json.ParseArray(message.ResponsesOutputJson);
            if (output == null)
            {
                error = "Saved Responses output is not a JSON item array.";
                return false;
            }
            bool hasReasoning = false;
            foreach (var value in output)
            {
                if (!(value is JObject o))
                {
                    error = "Saved Responses output contains an invalid item.";
                    return false;
                }
                hasReasoning |= o.Str("type") == "reasoning";
            }
            if (placeholder && !hasReasoning)
                input.Add(ReasoningPlaceholder());
            foreach (var value in output)
                input.Add(value.DeepClone());
            return true;
        }

        /// <summary>Request-scoped host state goes as a developer message; every other message keeps its role.</summary>
        public static string RoleOf(AgentMessage message) =>
            message.RequestScoped && message.Role == MessageRole.User ? MessageNames.Developer : MessageNames.Role(message.Role);

        static void MarkCache(JObject part) => part["prompt_cache_breakpoint"] = new JObject { ["mode"] = "explicit" };

        /// <summary>Reads only the messages and the config: it may run on any thread.</summary>
        public static bool BuildRequest(ModelConfig config, IReadOnlyList<AgentMessage> messages, IReadOnlyList<ModelTool> tools, bool stream,
            ModelRequestOptions options, out string body, out string error)
        {
            body = "";
            options = options ?? new ModelRequestOptions();
            if (!config.BuildReasoningParameters(out JObject root, out error, options))
                return false;
            if (config.RequestReasoningSummary && root.Obj("reasoning") is JObject reasoning && !reasoning.ContainsKey("summary"))
                reasoning["summary"] = "auto";
            root["model"] = config.Model;
            if (!config.ApplyOutputTokenLimit(root, out error))
                return false;
            root["stream"] = stream;
            // The conversation stays local; no server-side conversation is kept.
            root["store"] = false;
            root["include"] = new JArray { "reasoning.encrypted_content" };
            if (!config.OmitTemperature)
                root["temperature"] = config.Temperature;
            bool cachePrefix = options.CacheConversationPrefix && config.PromptCacheMarkers == PromptCacheMarkers.OpenAIResponses;
            if (cachePrefix)
                root["prompt_cache_options"] = new JObject { ["mode"] = "implicit" };
            bool placeholder = WantsReasoningPlaceholder(config, root);
            var input = new JArray();
            foreach (var message in messages)
            {
                // The conversation's own instructions go where the interface has them: a relay that finds that field empty puts instructions
                // of its own there (a coding assistant's). Not where the cache is marked: a mark needs a part of a message.
                if (!cachePrefix && messages.Count > 1 && ReferenceEquals(message, messages[0]) && message.Role == MessageRole.System &&
                    !message.HasRichContent() && !string.IsNullOrEmpty(message.Content))
                {
                    root["instructions"] = message.Content;
                    continue;
                }
                bool assistant = message.Role == MessageRole.Assistant;
                if (assistant && !string.IsNullOrEmpty(message.ResponsesOutputJson) && !config.IsForeignTurn(message))
                {
                    if (!AddOwnOutput(message, placeholder, input, out error))
                        return false;
                    continue;
                }
                if (assistant && placeholder)
                    input.Add(ReasoningPlaceholder());
                if (message.Role == MessageRole.Tool)
                {
                    if (string.IsNullOrEmpty(message.ToolCallId))
                    {
                        error = "Tool result is missing its Responses call_id.";
                        return false;
                    }
                    var result = Json.Typed("function_call_output");
                    result["call_id"] = message.ToolCallId;
                    if (cachePrefix)
                    {
                        var text = Json.Typed("input_text");
                        text["text"] = message.Content;
                        MarkCache(text);
                        result["output"] = new JArray { text };
                    }
                    else
                        result["output"] = message.Content;
                    input.Add(result);
                    continue;
                }
                if (!string.IsNullOrEmpty(message.Content) || message.ContentParts.Count > 0)
                {
                    var m = Json.Typed("message");
                    // Implicit caching writes at the end of the latest user/tool message; a request-scoped note as "user" would
                    // move that write onto text the next request never repeats.
                    m["role"] = RoleOf(message);
                    var content = new JArray();
                    void AddText(string text)
                    {
                        if (string.IsNullOrEmpty(text))
                            return;
                        var part = Json.Typed(assistant ? "output_text" : "input_text");
                        part["text"] = text;
                        if (cachePrefix && message.Role == MessageRole.System)
                            MarkCache(part);
                        if (assistant)
                            part["annotations"] = new JArray();
                        content.Add(part);
                    }
                    if (!message.HasRichContent())
                        AddText(message.Content);
                    else
                        foreach (var part in message.ContentParts)
                        {
                            if (part.Type == ContentPartType.Text)
                            {
                                AddText(part.Text);
                                continue;
                            }
                            string url = "";
                            if (part.Type == ContentPartType.ImageUrl)
                                url = part.Url;
                            else if (part.Type == ContentPartType.ImageBytes && part.Bytes.Length > 0)
                                url = $"data:{(string.IsNullOrEmpty(part.MimeType) ? "image/png" : part.MimeType)};base64,{Convert.ToBase64String(part.Bytes)}";
                            if (string.IsNullOrEmpty(url) || assistant)
                            {
                                error = "Responses input contains an unresolved or unsupported image part.";
                                return false;
                            }
                            var image = Json.Typed("input_image");
                            image["image_url"] = url;
                            image["detail"] = string.IsNullOrEmpty(part.Detail) ? "auto" : part.Detail;
                            content.Add(image);
                        }
                    m["content"] = content;
                    input.Add(m);
                }
                // Older or Chat Completions tool history when no native output was kept.
                if (assistant && !string.IsNullOrEmpty(message.ToolCallsJson))
                {
                    var calls = Json.ParseArray(message.ToolCallsJson);
                    if (calls == null)
                    {
                        error = "Tool call history is invalid JSON.";
                        return false;
                    }
                    foreach (var value in calls)
                    {
                        var o = value as JObject;
                        var function = o.Obj("function");
                        string id = o.Str("id"), name = function.Str("name"), arguments = function.Str("arguments");
                        if (string.IsNullOrEmpty(id) || function == null || name == null || arguments == null)
                        {
                            error = "Tool call history is missing id, name or arguments.";
                            return false;
                        }
                        var call = Json.Typed("function_call");
                        call["call_id"] = id;
                        call["name"] = ToolNames.Sanitize(name);
                        call["arguments"] = arguments;
                        input.Add(call);
                    }
                }
            }
            root["input"] = input;
            var jsonTools = new JArray();
            var names = new HashSet<string>();
            foreach (var tool in tools)
            {
                string name = ToolNames.Sanitize(tool.Name);
                if (name.Length == 0 || name.Length > 64 || names.Contains(name))
                {
                    error = "Responses tool names must be unique after sanitization and no longer than 64 characters.";
                    return false;
                }
                names.Add(name);
                var parameters = Json.ParseObject(tool.InputSchemaJson);
                if (parameters == null)
                {
                    error = "Responses function parameters must be a JSON schema object.";
                    return false;
                }
                var function = Json.Typed("function");
                function["name"] = name;
                function["description"] = tool.Description;
                function["parameters"] = parameters;
                // Optional tool fields stay optional; the host still checks every call.
                function["strict"] = false;
                jsonTools.Add(function);
            }
            if (jsonTools.Count > 0)
            {
                root["tools"] = jsonTools;
                root["tool_choice"] = options.DisallowToolCalls ? "none" : "auto";
            }
            if (!string.IsNullOrEmpty(options.OutputSchemaJson))
            {
                var schema = Json.ParseObject(options.OutputSchemaJson);
                if (schema == null)
                {
                    error = "Responses output schema is not a JSON object.";
                    return false;
                }
                var format = Json.Typed("json_schema");
                format["name"] = string.IsNullOrEmpty(options.OutputSchemaName) ? "agent_response" : options.OutputSchemaName;
                format["schema"] = schema;
                format["strict"] = options.StrictSchema;
                root["text"] = new JObject { ["format"] = format };
            }
            body = Json.Write(root);
            return true;
        }

        public static bool ParseResponse(string body, ModelResponse response)
        {
            response.Usage = new ModelUsage();
            response.ToolCalls.Clear();
            response.AssistantMessage = "";
            response.ReasoningSummary = "";
            response.ResponsesOutputJson = "";
            response.ErrorMessage = "";
            response.ToolCallFailureJson = "";
            response.EmptyOutputDiagnosticJson = "";
            response.TruncatedOutputJson = "";
            response.TruncatedInToolCall = false;
            var root = Json.ParseObject(body);
            if (root == null)
                return Fail(response, "invalid_json", "Responses reply is not a JSON object.");
            ReadUsage(root, response.Usage);
            string status = root.Str("status") ?? "";
            if (status != "completed")
            {
                if (status == "incomplete" && root.Obj("incomplete_details").Str("reason") == "max_output_tokens")
                    return ReadTruncatedOutput(root, response);
                string detail = root.Obj("error").Str("message") ?? "";
                if (root.Obj("incomplete_details") is JObject incomplete)
                    detail = incomplete.Str("reason") ?? detail;
                return Fail(response, "responses_not_completed", "Responses request did not complete: " + status + " " + detail);
            }
            var output = root.Arr("output");
            if (output == null)
                return Fail(response, "missing_output", "Responses reply has no output array.");
            var callIds = new HashSet<string>();
            for (int itemIndex = 0; itemIndex < output.Count; ++itemIndex)
            {
                var o = output[itemIndex] as JObject;
                string type = o.Str("type");
                if (type == null)
                    return Fail(response, "invalid_output", "Responses output contains an invalid item.");
                if (type == "function_call")
                {
                    var call = new ToolCall();
                    bool Reject(string field, string why, int line = 0, int column = 0)
                    {
                        var diagnostic = new JObject
                        {
                            ["error_type"] = "invalid_tool_call",
                            ["output_index"] = itemIndex,
                            ["field"] = field,
                            ["error"] = why,
                        };
                        if (line > 0)
                            diagnostic["line"] = line;
                        if (column > 0)
                            diagnostic["column"] = column;
                        var rejected = new JArray();
                        for (int i = 0; i < output.Count; ++i)
                        {
                            if (!(output[i] is JObject v) || v.Str("type") != "function_call")
                                continue;
                            var record = new JObject { ["output_index"] = i };
                            foreach (string key in new[] { "call_id", "name", "arguments" })
                                if (v.TryGetValue(key, out var fieldValue))
                                    record[key] = fieldValue.DeepClone();
                            rejected.Add(record);
                        }
                        diagnostic["rejected_calls"] = rejected;
                        response.ToolCallFailureJson = Json.Write(diagnostic);
                        return Fail(response, "invalid_tool_call",
                            $"Responses function call output[{itemIndex}].{field}: {why}. No calls from this response were executed.");
                    }
                    if (!o.TryStr("call_id", out call.Id) || call.Id.Length == 0)
                        return Reject("call_id", "must be a non-empty string");
                    if (callIds.Contains(call.Id))
                        return Reject("call_id", "duplicate call_id within this response; use a unique ID per call");
                    if (!o.TryStr("name", out string name) || name.Length == 0)
                        return Reject("name", "must be a non-empty registered tool name");
                    if (!o.TryStr("arguments", out call.ArgumentsJson))
                        return Reject("arguments", "must be a string containing one complete JSON object");
                    if (Json.ParseObject(call.ArgumentsJson) == null)
                    {
                        string why = Json.ParseError(call.ArgumentsJson, out int line, out int column);
                        return Reject("arguments", why.Length == 0 ? "must decode to one complete JSON object, not an array or scalar" : why, line,
                            column);
                    }
                    callIds.Add(call.Id);
                    call.Name = name;
                    response.ToolCalls.Add(call);
                }
                else if (type == "message")
                {
                    var content = o.Arr("content");
                    if (content == null)
                        return Fail(response, "invalid_output", "Responses message has no content array.");
                    foreach (var value in content)
                    {
                        if (!(value is JObject part))
                            return Fail(response, "invalid_output", "Responses message contains an invalid content part.");
                        string partType = part.Str("type");
                        if (partType == "output_text" && part.TryStr("text", out string text))
                            response.AssistantMessage += text;
                        else if (partType == "refusal")
                            return Fail(response, "refusal", "Model refused the request: " + (part.Str("refusal") ?? ""));
                    }
                }
                else if (type == "reasoning")
                {
                    foreach (var value in o.Arr("summary") ?? new JArray())
                    {
                        if (!(value is JObject part) || part.Str("type") != "summary_text" || !part.TryStr("text", out string text) ||
                            text.Length == 0)
                            continue;
                        if (response.ReasoningSummary.Length > 0)
                            response.ReasoningSummary += "\n\n";
                        response.ReasoningSummary += text;
                    }
                }
                // Full reasoning items stay opaque, in their order, for replay.
            }
            if (response.ToolCalls.Count == 0 && response.AssistantMessage.Trim().Length == 0)
            {
                response.EmptyOutputDiagnosticJson = EmptyOutputDiagnostic(root, output);
                return Fail(response, "empty_output",
                    "Completed Responses reply contained no usable assistant text or function calls. No calls from this response were executed.");
            }
            response.ResponsesOutputJson = Json.Write(output);
            response.FinishReason = response.ToolCalls.Count == 0 ? "stop" : "tool_calls";
            return true;
        }
    }
}
