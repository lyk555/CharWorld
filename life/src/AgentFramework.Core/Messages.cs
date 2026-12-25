using System;
using System.Collections.Generic;
using System.Linq;
using AgentFramework.Model;
using Newtonsoft.Json.Linq;

namespace AgentFramework.Core
{
    /// <summary>A reply's tool calls as the conversation keeps them: the Chat Completions form.</summary>
    public static class ToolCallsJson
    {
        public static string Make(IEnumerable<ToolInvocation> calls)
        {
            var array = new JArray();
            foreach (var call in calls)
            {
                var json = new JObject
                {
                    ["id"] = call.Id,
                    ["type"] = "function",
                    ["function"] = new JObject { ["name"] = call.Name, ["arguments"] = call.ArgumentsJson ?? "{}" },
                };
                if (!string.IsNullOrEmpty(call.ExtraContentJson) && Json.ParseObject(call.ExtraContentJson) is JObject extra)
                    json["extra_content"] = extra;
                array.Add(json);
            }
            return array.Count == 0 ? "" : Json.Write(array);
        }

        /// <summary>The calls of a reply; empty for a message without any.</summary>
        public static List<ToolInvocation> Parse(AgentMessage message)
        {
            var calls = new List<ToolInvocation>();
            if (message == null || message.Role != MessageRole.Assistant || string.IsNullOrEmpty(message.ToolCallsJson))
                return calls;
            foreach (var value in Json.ParseArray(message.ToolCallsJson) ?? new JArray())
            {
                if (!(value is JObject call))
                    continue;
                var function = call.Obj("function");
                calls.Add(new ToolInvocation
                {
                    Id = call.Str("id") ?? "",
                    Name = function.Str("name") ?? "",
                    ArgumentsJson = function.Str("arguments") ?? "{}",
                    ExtraContentJson = call.Obj("extra_content") is JObject extra ? Json.Write(extra) : "",
                });
            }
            return calls;
        }

        /// <summary>The reply with the arguments of the given calls replaced, in every form it keeps them (clearing old inputs).</summary>
        public static AgentMessage WithArguments(AgentMessage message, IReadOnlyDictionary<string, string> argumentsById)
        {
            var copy = message.Clone();
            var calls = Parse(message);
            foreach (var call in calls)
                if (argumentsById.TryGetValue(call.Id, out var replaced))
                    call.ArgumentsJson = replaced;
            copy.ToolCallsJson = Make(calls);
            // The native forms are replayed as they are; they say the same calls, so they change too.
            if (Json.ParseArray(copy.AnthropicContentJson) is JArray blocks)
            {
                foreach (var block in blocks.OfType<JObject>())
                    if (block.Str("type") == "tool_use" && block.Str("id") is string id && argumentsById.TryGetValue(id, out var args))
                        block["input"] = Json.ParseObject(args) ?? new JObject();
                copy.AnthropicContentJson = Json.Write(blocks);
            }
            if (Json.ParseArray(copy.ResponsesOutputJson) is JArray items)
            {
                foreach (var item in items.OfType<JObject>())
                    if (item.Str("type") == "function_call" && item.Str("call_id") is string id && argumentsById.TryGetValue(id, out var args))
                        item["arguments"] = args;
                copy.ResponsesOutputJson = Json.Write(items);
            }
            return copy;
        }
    }

    public static class Messages
    {
        public static AgentMessage ToolResult(ToolInvocation call, string content) => new AgentMessage
        {
            Role = MessageRole.Tool,
            Content = content ?? "",
            Name = call.Name,
            ToolCallId = call.Id,
        };

        /// <summary>Whether a tool result is a failure: its content is {"error": ...}.</summary>
        public static bool IsError(AgentMessage message) =>
            message.Role == MessageRole.Tool && message.Content.StartsWith("{", StringComparison.Ordinal) &&
            Json.ParseObject(message.Content)?.Str("error") != null;

        /// <summary>The text of a message: its content, or its text parts when it has only parts.</summary>
        public static string TextOf(AgentMessage message)
        {
            if (!string.IsNullOrEmpty(message.Content) || message.ContentParts.Count == 0)
                return message.Content;
            return string.Concat(message.ContentParts.Where(p => p.Type == ContentPartType.Text).Select(p => p.Text));
        }

        public static int ImageCount(AgentMessage message) => message.ContentParts.Count(p => p.Type != ContentPartType.Text);
    }

    /// <summary>
    /// A conversation message as a stored session keeps it: role, kind, content,
    /// name, tool_call_id, tool_calls, the native reply forms, served_by and parts. An image is kept by an id the store knows
    /// (an "image" part with its "artifact"), never its bytes, unless the session has no store to keep it in ("image_bytes").
    /// </summary>
    public static class MessageJson
    {
        static void SetIfNotEmpty(JObject json, string field, string value)
        {
            if (!string.IsNullOrEmpty(value))
                json[field] = value;
        }

        /// <summary>keepImage gives the id an image is stored under (storing it if need be), or null to keep its bytes inline.</summary>
        public static JObject ToJson(AgentMessage message, Func<ContentPart, string> keepImage)
        {
            var json = new JObject { ["role"] = MessageNames.Role(message.Role) };
            SetIfNotEmpty(json, "kind", MessageNames.Host(message.Kind));
            SetIfNotEmpty(json, "content", message.Content);
            SetIfNotEmpty(json, "name", message.Name);
            SetIfNotEmpty(json, "tool_call_id", message.ToolCallId);
            SetIfNotEmpty(json, "tool_calls", message.ToolCallsJson);
            SetIfNotEmpty(json, "responses_output", message.ResponsesOutputJson);
            SetIfNotEmpty(json, "anthropic_content", message.AnthropicContentJson);
            SetIfNotEmpty(json, "served_by", message.ServedBy);
            SetIfNotEmpty(json, "retention_key", message.ContextRetentionKey);
            SetIfNotEmpty(json, "observed_tool_call", message.ObservedToolCallId);
            if (message.Pinned)
                json["pinned"] = true;
            var parts = new JArray();
            foreach (var part in message.ContentParts)
            {
                var p = new JObject();
                SetIfNotEmpty(p, "detail", part.Detail);
                if (part.IsObservation)
                    p["observation"] = true;
                if (part.Type == ContentPartType.Text)
                {
                    p["type"] = "text";
                    p["text"] = part.Text;
                }
                else if (part.Type == ContentPartType.ImageUrl)
                {
                    p["type"] = "image_url";
                    p["url"] = part.Url;
                }
                else
                {
                    string id = part.Type == ContentPartType.ArtifactId ? part.ArtifactId : keepImage?.Invoke(part);
                    if (!string.IsNullOrEmpty(id))
                    {
                        p["type"] = "image";
                        var artifact = new JObject { ["id"] = id };
                        SetIfNotEmpty(artifact, "mime", part.MimeType);
                        artifact["bytes"] = part.Bytes?.Length ?? 0;
                        p["artifact"] = artifact;
                    }
                    else
                    {
                        p["type"] = "image_bytes";
                        SetIfNotEmpty(p, "mime", part.MimeType);
                        p["base64"] = Convert.ToBase64String(part.Bytes ?? Array.Empty<byte>());
                    }
                }
                parts.Add(p);
            }
            if (parts.Count > 0)
                json["parts"] = parts;
            return json;
        }

        /// <summary>
        /// The message a record holds; null when it is not one. Image parts kept by id come back as ArtifactId parts (with the
        /// mime type), for the session to fetch from its store.
        /// </summary>
        public static AgentMessage FromJson(JObject json)
        {
            if (json == null || !MessageNames.TryParseRole(json.Str("role"), out var role))
                return null;
            var message = new AgentMessage
            {
                Role = role,
                Kind = MessageNames.ParseHost(json.Str("kind") ?? ""),
                Content = json.Str("content") ?? "",
                Name = json.Str("name") ?? "",
                ToolCallId = json.Str("tool_call_id") ?? "",
                ToolCallsJson = json.Str("tool_calls") ?? "",
                ResponsesOutputJson = json.Str("responses_output") ?? "",
                AnthropicContentJson = json.Str("anthropic_content") ?? "",
                ServedBy = json.Str("served_by") ?? "",
                ContextRetentionKey = json.Str("retention_key") ?? "",
                ObservedToolCallId = json.Str("observed_tool_call") ?? "",
                Pinned = json["pinned"]?.Type == JTokenType.Boolean && (bool)json["pinned"],
            };
            foreach (var value in json.Arr("parts") ?? new JArray())
            {
                if (!(value is JObject p))
                    return null;
                var part = new ContentPart
                {
                    Detail = p.Str("detail") ?? "",
                    IsObservation = p["observation"] is JValue o && o.Type == JTokenType.Boolean && (bool)o,
                };
                switch (p.Str("type"))
                {
                    case "text":
                        part.Type = ContentPartType.Text;
                        part.Text = p.Str("text") ?? "";
                        break;
                    case "image_url":
                        part.Type = ContentPartType.ImageUrl;
                        part.Url = p.Str("url") ?? "";
                        break;
                    case "image_bytes":
                        part.Type = ContentPartType.ImageBytes;
                        part.MimeType = p.Str("mime") ?? "";
                        try
                        {
                            part.Bytes = Convert.FromBase64String(p.Str("base64") ?? "");
                        }
                        catch (FormatException)
                        {
                            return null;
                        }
                        break;
                    case "image":
                        var artifact = p.Obj("artifact");
                        part.Type = ContentPartType.ArtifactId;
                        part.ArtifactId = artifact.Str("id") ?? "";
                        part.MimeType = artifact.Str("mime") ?? "";
                        if (part.ArtifactId.Length == 0)
                            return null;
                        break;
                    default:
                        return null;
                }
                message.ContentParts.Add(part);
            }
            return message;
        }
    }
}
