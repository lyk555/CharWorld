using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace AgentFramework.Model
{
    /// <summary>One Anthropic Messages event stream as it arrives: the message its events build, block by block.</summary>
    public sealed class AnthropicStream
    {
        /// <summary>The message of message_start, with the stop reason and usage message_delta adds.</summary>
        public JObject Message;
        /// <summary>The content blocks as content_block_start opened them, by index.</summary>
        public List<JObject> Blocks = new List<JObject>();
        public Dictionary<int, System.Text.StringBuilder> Deltas = new Dictionary<int, System.Text.StringBuilder>();
        public Dictionary<int, System.Text.StringBuilder> Signatures = new Dictionary<int, System.Text.StringBuilder>();
        public bool Stopped;
        /// <summary>Text went out to the listeners: a stream broken off after that is not sent again.</summary>
        public bool TextShown;
        public string ErrorType = "";
        public string Error = "";
    }

    /// <summary>The Anthropic Messages API (https://docs.anthropic.com/en/api/messages), as Anthropic and compatible services serve it.</summary>
    public static class AnthropicProtocol
    {
        /// <summary>The anthropic-version header every request carries.</summary>
        public const string ApiVersion = "2023-06-01";

        // The API refuses a text block that is empty or only whitespace.
        static void AddText(JArray blocks, string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return;
            var block = Json.Typed("text");
            block["text"] = text;
            blocks.Add(block);
        }

        // An image part as an image block: inline bytes and data URIs as base64 data, any other URL as a url source.
        static JObject ImageBlock(ContentPart part)
        {
            var source = new JObject();
            string mediaType = part.MimeType, data = null;
            if (part.Type == ContentPartType.ImageBytes && part.Bytes.Length > 0)
                data = Convert.ToBase64String(part.Bytes);
            else if (part.Type == ContentPartType.ImageUrl && part.Url.StartsWith("data:", StringComparison.Ordinal))
            {
                // data:<media type>;base64,<data>
                int comma = part.Url.IndexOf(',');
                if (comma < 0)
                    return null;
                string header = part.Url.Substring(0, comma);
                if (!header.EndsWith(";base64", StringComparison.Ordinal))
                    return null;
                data = part.Url.Substring(comma + 1);
                mediaType = header.Substring(5, header.Length - 12);
            }
            else if (part.Type == ContentPartType.ImageUrl && part.Url.Length > 0)
            {
                source["type"] = "url";
                source["url"] = part.Url;
            }
            else
                return null;
            if (data != null)
            {
                source["type"] = "base64";
                source["media_type"] = string.IsNullOrEmpty(mediaType) ? "image/png" : mediaType;
                source["data"] = data;
            }
            var image = Json.Typed("image");
            image["source"] = source;
            return image;
        }

        // A message's own content as blocks: its text, or its parts. Only user turns carry images.
        static bool ContentBlocks(AgentMessage message, JArray output, out string error)
        {
            error = "";
            if (!message.HasRichContent())
            {
                AddText(output, message.Content);
                return true;
            }
            foreach (var part in message.ContentParts)
            {
                if (part.Type == ContentPartType.Text)
                {
                    AddText(output, part.Text);
                    continue;
                }
                var image = message.Role == MessageRole.Assistant ? null : ImageBlock(part);
                if (image == null)
                {
                    error = "Anthropic Messages input contains an unresolved or unsupported image part.";
                    return false;
                }
                output.Add(image);
            }
            return true;
        }

        // Tool calls kept in the Chat Completions form (a reply that came from another protocol) as tool_use blocks.
        static bool ToolUseBlocks(string toolCallsJson, JArray output, out string error)
        {
            error = "";
            var calls = Json.ParseArray(toolCallsJson);
            if (calls == null)
            {
                error = "Tool call history is invalid JSON.";
                return false;
            }
            foreach (var value in calls)
            {
                var call = value as JObject;
                var function = call.Obj("function");
                string id = call.Str("id"), name = function.Str("name"), arguments = function.Str("arguments");
                JObject input = new JObject();
                if (call == null || string.IsNullOrEmpty(id) || function == null || name == null || arguments == null ||
                    (arguments.Trim().Length > 0 && (input = Json.ParseObject(arguments)) == null))
                {
                    error = "Tool call history is missing id, name or an arguments object.";
                    return false;
                }
                var use = Json.Typed("tool_use");
                use["id"] = id;
                use["name"] = ToolNames.Sanitize(name);
                use["input"] = input;
                output.Add(use);
            }
            return true;
        }

        static bool IsThinking(JToken value)
        {
            string type = (value as JObject).Str("type");
            return type == "thinking" || type == "redacted_thinking";
        }

        // An assistant turn: the reply's own blocks when this service wrote it in this protocol (thinking blocks and their
        // signatures as they came, which the API requires back), else its text and tool calls. With placeholder a turn without
        // thinking takes an empty thinking block (ReasoningReplay.Placeholder).
        static bool AssistantBlocks(AgentMessage message, ModelConfig config, bool placeholder, JArray output, out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(message.AnthropicContentJson) || config.IsForeignTurn(message))
            {
                if (!ContentBlocks(message, output, out error) ||
                    (!string.IsNullOrEmpty(message.ToolCallsJson) && !ToolUseBlocks(message.ToolCallsJson, output, out error)))
                    return false;
            }
            else
            {
                var native = Json.ParseArray(message.AnthropicContentJson);
                if (native == null || native.Any(v => !(v is JObject)))
                {
                    error = "Saved Anthropic content is not a JSON block array.";
                    return false;
                }
                foreach (var block in native)
                    output.Add(block.DeepClone());
            }
            if (placeholder && output.Count > 0 && !output.Any(IsThinking))
            {
                var thinking = Json.Typed("thinking");
                thinking["thinking"] = "";
                thinking["signature"] = "";
                output.Insert(0, thinking);
            }
            return true;
        }

        // A tool result as a tool_result block. A failed call's result is {"error": ...}, and is marked as an error.
        static JObject ToolResultBlock(AgentMessage message, out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(message.ToolCallId))
            {
                error = "Tool result is missing its tool_use id.";
                return null;
            }
            var result = Json.Typed("tool_result");
            result["tool_use_id"] = message.ToolCallId;
            var parts = new JArray();
            if (message.HasRichContent() && !ContentBlocks(message, parts, out error))
                return null;
            if (parts.Count > 0)
                result["content"] = parts;
            else if (!string.IsNullOrEmpty(message.Content))
                result["content"] = message.Content;
            if (message.Content.StartsWith("{", StringComparison.Ordinal) && Json.ParseObject(message.Content).Str("error") != null)
                result["is_error"] = true;
            return result;
        }

        sealed class Turn
        {
            public bool Assistant;
            public readonly JArray Content = new JArray();
            // Its leading tool_result blocks: after a tool_use they have to come first.
            public int ToolResults;
        }

        // Consecutive messages of one role are one turn, so the results of one step's calls go back in one user message.
        static void AddToTurn(List<Turn> turns, bool assistant, JArray blocks, bool toolResults)
        {
            if (blocks.Count == 0)
                return;
            if (turns.Count == 0 || turns[turns.Count - 1].Assistant != assistant)
                turns.Add(new Turn { Assistant = assistant });
            var turn = turns[turns.Count - 1];
            // Detached first: a token that still has a parent is copied when added, and the cache marks go on these very blocks.
            var list = blocks.ToList();
            blocks.Clear();
            if (!toolResults)
            {
                foreach (var block in list)
                    turn.Content.Add(block);
                return;
            }
            int at = turn.ToolResults;
            foreach (var block in list)
                turn.Content.Insert(at++, block);
            turn.ToolResults += list.Count;
        }

        // The conversation as the system prompt and turns. Blocks of request-scoped messages are noted in volatileBlocks: no
        // cache marker goes on them, since the next request does not repeat them.
        static bool BuildTurns(IReadOnlyList<AgentMessage> messages, ModelConfig config, bool placeholder, JArray system, List<Turn> turns,
            HashSet<JToken> volatileBlocks, out string error)
        {
            error = "";
            foreach (var message in messages)
            {
                // The system messages before the conversation are the system prompt; a later one keeps its place as user text.
                if (message.Role == MessageRole.System && turns.Count == 0)
                {
                    AddText(system, message.Content);
                    continue;
                }
                var blocks = new JArray();
                if (message.Role == MessageRole.Tool)
                {
                    var result = ToolResultBlock(message, out error);
                    if (result == null)
                        return false;
                    blocks.Add(result);
                }
                else if (!(message.Role == MessageRole.Assistant
                               ? AssistantBlocks(message, config, placeholder, blocks, out error)
                               : ContentBlocks(message, blocks, out error)))
                    return false;
                if (message.RequestScoped)
                    foreach (var block in blocks)
                        volatileBlocks.Add(block);
                AddToTurn(turns, message.Role == MessageRole.Assistant, blocks, message.Role == MessageRole.Tool);
            }
            return true;
        }

        // The tools as {name, description, input_schema}; a tool without a schema takes no input.
        static bool BuildTools(IReadOnlyList<ModelTool> tools, JArray output, out string error)
        {
            error = "";
            var names = new HashSet<string>();
            foreach (var tool in tools)
            {
                string name = ToolNames.Sanitize(tool.Name);
                JObject schema = Json.Typed("object");
                if (name.Length == 0 || name.Length > 64 || names.Contains(name))
                {
                    error = "Anthropic tool names must be unique after sanitization and no longer than 64 characters.";
                    return false;
                }
                if (!string.IsNullOrWhiteSpace(tool.InputSchemaJson) && (schema = Json.ParseObject(tool.InputSchemaJson)) == null)
                {
                    error = $"Tool {name}: input_schema must be a JSON schema object.";
                    return false;
                }
                names.Add(name);
                var json = new JObject { ["name"] = name };
                if (!string.IsNullOrEmpty(tool.Description))
                    json["description"] = tool.Description;
                json["input_schema"] = schema;
                output.Add(json);
            }
            return true;
        }

        // A required reply shape goes as output_config.format (structured outputs), beside an effort set there.
        static bool ApplyOutputSchema(ModelRequestOptions options, JObject root, out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(options.OutputSchemaJson))
                return true;
            var schema = Json.ParseObject(options.OutputSchemaJson);
            if (schema == null)
            {
                error = "Anthropic output schema is not a JSON object.";
                return false;
            }
            var output = root.Obj("output_config") ?? new JObject();
            var format = Json.Typed("json_schema");
            format["schema"] = schema;
            output["format"] = format;
            root["output_config"] = output;
            return true;
        }

        // Claude Code's breakpoints: the last tool, the end of the system prompt, and the last block the next request repeats
        // (not a request-scoped note, and not a thinking block, which cannot carry one).
        static void MarkCache(JArray tools, JArray system, List<Turn> turns, HashSet<JToken> volatileBlocks)
        {
            void Mark(JToken value) => ((JObject)value)["cache_control"] = Json.Typed("ephemeral");
            if (tools.Count > 0)
                Mark(tools[tools.Count - 1]);
            if (system.Count > 0)
                Mark(system[system.Count - 1]);
            for (int t = turns.Count - 1; t >= 0; --t)
                for (int i = turns[t].Content.Count - 1; i >= 0; --i)
                {
                    var value = turns[t].Content[i];
                    if (!volatileBlocks.Contains(value) && !IsThinking(value))
                    {
                        Mark(value);
                        return;
                    }
                }
        }

        static bool ThinkingEnabled(JObject root)
        {
            string type = root.Obj("thinking").Str("type");
            return type != null && type != "disabled";
        }

        /// <summary>Reads only the messages and the config: it may run on any thread.</summary>
        public static bool BuildRequest(ModelConfig config, IReadOnlyList<AgentMessage> messages, IReadOnlyList<ModelTool> tools, bool stream,
            ModelRequestOptions options, out string body, out string error)
        {
            body = "";
            options = options ?? new ModelRequestOptions();
            // Reasoning first: the core fields set after it are never replaced by a custom extension.
            if (!config.BuildReasoningParameters(out JObject root, out error, options))
                return false;
            root["model"] = config.Model;
            if (!config.ApplyOutputTokenLimit(root, out error))
                return false;
            if (stream)
                root["stream"] = true;
            // While thinking the API takes only its default temperature.
            if (!config.OmitTemperature && !ThinkingEnabled(root))
                root["temperature"] = config.Temperature;
            var system = new JArray();
            var jsonTools = new JArray();
            var turns = new List<Turn>();
            var volatileBlocks = new HashSet<JToken>(ReferenceEqualityComparer.Instance);
            bool placeholder = config.ReasoningReplay == ReasoningReplay.Placeholder && ThinkingEnabled(root);
            if (!BuildTurns(messages, config, placeholder, system, turns, volatileBlocks, out error) || !BuildTools(tools, jsonTools, out error) ||
                !ApplyOutputSchema(options, root, out error))
                return false;
            if (options.CacheConversationPrefix && config.PromptCacheMarkers == PromptCacheMarkers.Anthropic)
                MarkCache(jsonTools, system, turns, volatileBlocks);
            if (system.Count > 0)
                root[MessageNames.Role(MessageRole.System)] = system; // the field is named after the role
            var jsonMessages = new JArray();
            foreach (var turn in turns)
                jsonMessages.Add(new JObject
                {
                    ["role"] = MessageNames.Role(turn.Assistant ? MessageRole.Assistant : MessageRole.User),
                    ["content"] = turn.Content,
                });
            root["messages"] = jsonMessages;
            if (jsonTools.Count > 0)
            {
                root["tools"] = jsonTools;
                root["tool_choice"] = Json.Typed(options.DisallowToolCalls ? "none" : "auto");
            }
            body = Json.Write(root);
            return true;
        }

        static void Reset(ModelResponse response)
        {
            response.Usage = new ModelUsage();
            response.ToolCalls.Clear();
            response.AssistantMessage = "";
            response.ReasoningSummary = "";
            response.AnthropicContentJson = "";
            response.ErrorMessage = "";
            response.ToolCallFailureJson = "";
            response.EmptyOutputDiagnosticJson = "";
            response.TruncatedOutputJson = "";
            response.TruncatedInToolCall = false;
        }

        static bool Fail(ModelResponse response, string reason, string error)
        {
            response.ToolCalls.Clear();
            response.AssistantMessage = "";
            response.ReasoningSummary = "";
            response.AnthropicContentJson = "";
            response.FinishReason = reason;
            response.ErrorMessage = error;
            return false;
        }

        // Anthropic counts cache reads and writes apart from input_tokens; the framework's input includes both. A count the reply
        // does not give is unknown (-1), not zero.
        static void ReadUsage(JObject root, ModelUsage usage)
        {
            var found = root.Obj("usage");
            if (found == null)
                return;
            found.TryLong("input_tokens", out long input);
            found.TryLong("output_tokens", out usage.OutputTokens);
            long read = found.TryLong("cache_read_input_tokens", out long r) ? r : -1;
            long written = found.TryLong("cache_creation_input_tokens", out long w) ? w : -1;
            usage.CachedInputTokens = read >= 0 ? read : -1;
            usage.CacheWriteInputTokens = written >= 0 ? written : -1;
            usage.InputTokens = Math.Max(input, 0) + Math.Max(read, 0) + Math.Max(written, 0);
            usage.TotalTokens = usage.InputTokens + usage.OutputTokens;
        }

        // The diagnostic of a tool_use block that is not a complete call; none of the reply's calls run.
        static bool RejectToolCall(JArray content, int index, string field, string why, ModelResponse response)
        {
            var diagnostic = new JObject
            {
                ["error_type"] = "invalid_tool_call",
                ["output_index"] = index,
                ["field"] = field,
                ["error"] = why,
            };
            var rejected = new JArray();
            for (int i = 0; i < content.Count; ++i)
            {
                var use = content[i] as JObject;
                if (use.Str("type") != "tool_use")
                    continue;
                var record = new JObject { ["output_index"] = i };
                if (use.TryStr("id", out string id))
                    record["call_id"] = id;
                if (use.TryStr("name", out string name))
                    record["name"] = name;
                if (use.Obj("input") is JObject input)
                    record["arguments"] = Json.Write(input);
                else if (use.TryStr("input", out string text))
                    record["arguments"] = text;
                rejected.Add(record);
            }
            diagnostic["rejected_calls"] = rejected;
            response.ToolCallFailureJson = Json.Write(diagnostic);
            return Fail(response, "invalid_tool_call",
                $"Anthropic tool_use content[{index}].{field}: {why}. No calls from this response were executed.");
        }

        static bool ReadToolUse(JArray content, int index, HashSet<string> ids, ModelResponse response)
        {
            var use = (JObject)content[index];
            var call = new ToolCall();
            if (!use.TryStr("id", out call.Id) || call.Id.Length == 0)
                return RejectToolCall(content, index, "id", "must be a non-empty string", response);
            if (ids.Contains(call.Id))
                return RejectToolCall(content, index, "id", "duplicate id within this response; use a unique ID per call", response);
            if (!use.TryStr("name", out string name) || name.Length == 0)
                return RejectToolCall(content, index, "name", "must be a non-empty registered tool name", response);
            if (!(use.Obj("input") is JObject input))
                return RejectToolCall(content, index, "input", "must be one complete JSON object", response);
            ids.Add(call.Id);
            call.Name = name;
            call.ArgumentsJson = Json.Write(input);
            response.ToolCalls.Add(call);
            return true;
        }

        // The reply's text and tool calls. A thinking block's text stays in the blocks: it is replayed, never part of the text.
        static bool ReadBlocks(JArray content, ModelResponse response)
        {
            var ids = new HashSet<string>();
            for (int index = 0; index < content.Count; ++index)
            {
                var item = content[index] as JObject;
                string type = item.Str("type");
                if (type == null)
                    return Fail(response, "invalid_output", "Anthropic reply contains an invalid content block.");
                if (type == "text" && item.TryStr("text", out string text))
                    response.AssistantMessage += text;
                else if (type == "tool_use" && !ReadToolUse(content, index, ids, response))
                    return false;
            }
            return true;
        }

        // What a reply cut off at the output limit had written: its text, its text and tool_use blocks for the record (no
        // thinking), and whether a tool call had begun, which is never executed.
        static bool ReadTruncated(JArray content, string stop, ModelResponse response)
        {
            Fail(response, "max_output_tokens", "");
            var kept = new JArray();
            var text = new System.Text.StringBuilder();
            foreach (var value in content)
            {
                var item = value as JObject;
                string type = item.Str("type");
                if (type != "text" && type != "tool_use")
                    continue;
                kept.Add(value.DeepClone());
                response.TruncatedInToolCall |= type == "tool_use";
                if (type == "text" && item.TryStr("text", out string part))
                    text.Append(part);
            }
            response.TruncatedOutputJson = Json.Write(kept);
            response.AssistantMessage = text.ToString();
            response.ErrorMessage = $"Anthropic request did not complete: {stop} (" +
                                    (response.TruncatedInToolCall
                                        ? "the reply reached the output limit while writing a tool call, which was not executed"
                                        : text.Length == 0
                                            ? "the reply reached the output limit before writing any text or tool call"
                                            : "the reply reached the output limit while writing text") + ")";
            return false;
        }

        // Bounded structural metadata of a reply without usable text or calls: block types and sizes, never their content.
        static string EmptyOutputDiagnostic(JObject root, JArray content, string stop)
        {
            var diagnostic = new JObject
            {
                ["error_type"] = "empty_output",
                ["stop_reason"] = Left(stop, 80),
                ["content_blocks_count"] = content.Count,
            };
            if (root.Obj("usage").TryLong("output_tokens", out long outputTokens))
                diagnostic["output_tokens"] = outputTokens;
            var shapes = new JArray();
            for (int index = 0; index < Math.Min(content.Count, 64); ++index)
            {
                var item = content[index] as JObject;
                var shape = new JObject { ["index"] = index };
                if (item.TryStr("type", out string type))
                    shape["type"] = Left(type, 80);
                if (item.TryStr("text", out string text))
                {
                    shape["text_characters"] = text.Length;
                    shape["text_is_whitespace"] = text.Trim().Length == 0;
                }
                if (item.TryStr("thinking", out string thinking))
                    shape["thinking_characters"] = thinking.Length;
                shapes.Add(shape);
            }
            diagnostic["content_blocks"] = shapes;
            diagnostic["metadata_truncated"] = content.Count > 64;
            return Json.Write(diagnostic);
        }

        static string Left(string s, int n) => s.Length <= n ? s : s.Substring(0, n);

        // A message object, from the body or as a stream built it. end_turn and stop_sequence finish as "stop", tool_use as
        // "tool_calls"; max_tokens (and a full context window) as "max_output_tokens"; a refusal fails.
        static bool ParseMessage(JObject root, ModelResponse response)
        {
            Reset(response);
            ReadUsage(root, response.Usage);
            var content = root.Arr("content");
            if (content == null)
                return Fail(response, "missing_message", "Anthropic reply has no content array.");
            string stop = root.Str("stop_reason") ?? "";
            if (stop == "max_tokens" || stop == "model_context_window_exceeded")
                return ReadTruncated(content, stop, response);
            if (!ReadBlocks(content, response))
                return false;
            if (stop == "refusal")
                return Fail(response, "refusal", "Model refused the request: " + response.AssistantMessage);
            if (response.ToolCalls.Count == 0 && response.AssistantMessage.Trim().Length == 0)
            {
                response.EmptyOutputDiagnosticJson = EmptyOutputDiagnostic(root, content, stop);
                return Fail(response, "empty_output",
                    "Completed Anthropic reply contained no usable assistant text or tool calls. No calls from this response were executed.");
            }
            response.AnthropicContentJson = Json.Write(content);
            response.FinishReason = response.ToolCalls.Count == 0 ? "stop" : "tool_calls";
            return true;
        }

        public static bool ParseResponse(string body, ModelResponse response)
        {
            var root = Json.ParseObject(body);
            if (root != null)
                return ParseMessage(root, response);
            Reset(response);
            return Fail(response, "invalid_json", "Anthropic reply is not a JSON object.");
        }

        static void ReadErrorEvent(JObject e, AnthropicStream stream)
        {
            var error = e.Obj("error");
            stream.ErrorType = error.Str("type") ?? stream.ErrorType;
            string message = error.Str("message");
            if (string.IsNullOrEmpty(message))
                message = "the service sent an error event without a message";
            stream.Error = "Anthropic stream error: " + (stream.ErrorType.Length == 0 ? "" : stream.ErrorType + ": ") + message;
        }

        static void StartBlock(JObject e, AnthropicStream stream)
        {
            // More blocks than any reply holds means the stream is not what it claims to be.
            if (!e.TryInt("index", out int index) || index < 0 || index >= 4096 || !(e.Obj("content_block") is JObject opened))
            {
                stream.Error = "Anthropic content_block_start has no index or block.";
                return;
            }
            while (stream.Blocks.Count <= index)
                stream.Blocks.Add(null);
            stream.Blocks[index] = opened;
        }

        static void Append(Dictionary<int, System.Text.StringBuilder> map, int index, string piece)
        {
            if (!map.TryGetValue(index, out var builder))
                map[index] = builder = new System.Text.StringBuilder();
            builder.Append(piece);
        }

        static void ApplyDelta(JObject e, AnthropicStream stream, Action<string> onText, Action<ToolInputSoFar> onToolInput, Action<string> onThinking)
        {
            var delta = e.Obj("delta");
            string kind = delta.Str("type");
            if (!e.TryInt("index", out int index) || index < 0 || index >= stream.Blocks.Count || stream.Blocks[index] == null || kind == null)
            {
                stream.Error = "Anthropic content_block_delta for a block that did not start.";
                return;
            }
            string piece = null;
            if (kind == "signature_delta" && delta.TryStr("signature", out piece))
                Append(stream.Signatures, index, piece);
            else if ((kind == "text_delta" && delta.TryStr("text", out piece)) || (kind == "thinking_delta" && delta.TryStr("thinking", out piece)) ||
                     (kind == "input_json_delta" && delta.TryStr("partial_json", out piece)))
                Append(stream.Deltas, index, piece);
            if (kind == "text_delta" && !string.IsNullOrEmpty(piece))
            {
                stream.TextShown = true;
                onText?.Invoke(piece);
            }
            if (kind == "thinking_delta" && !string.IsNullOrEmpty(piece))
                onThinking?.Invoke(piece);
            if (kind == "input_json_delta" && !string.IsNullOrEmpty(piece) && onToolInput != null)
            {
                var block = stream.Blocks[index];
                onToolInput(new ToolInputSoFar { Index = index, Id = block.Str("id") ?? "", Name = block.Str("name") ?? "", Json = stream.Deltas[index].ToString() });
            }
        }

        // The stop reason, and usage counts that are cumulative: a null count keeps the count message_start gave.
        static void ApplyMessageDelta(JObject e, AnthropicStream stream)
        {
            if (stream.Message == null)
            {
                stream.Error = "Anthropic message_delta before message_start.";
                return;
            }
            if (e.Obj("delta") is JObject delta)
                foreach (var field in delta.Properties())
                    stream.Message[field.Name] = field.Value.DeepClone();
            if (!(e.Obj("usage") is JObject usage))
                return;
            var merged = stream.Message.Obj("usage") ?? new JObject();
            foreach (var field in usage.Properties())
                if (field.Value.Type == JTokenType.Integer || field.Value.Type == JTokenType.Float)
                    merged[field.Name] = field.Value.DeepClone();
            stream.Message["usage"] = merged;
        }

        // A block as its deltas left it. A tool's input that is not a JSON object stays as the text that streamed, so the parser
        // rejects the call with what was written.
        static JObject FinishedBlock(AnthropicStream stream, int index)
        {
            var item = (JObject)stream.Blocks[index].DeepClone();
            string type = item.Str("type");
            string delta = stream.Deltas.TryGetValue(index, out var d) ? d.ToString() : null;
            if (delta != null && type == "tool_use" && delta.Trim().Length > 0)
            {
                var input = Json.ParseObject(delta);
                if (input != null)
                    item["input"] = input;
                else
                    item["input"] = delta;
            }
            else if (delta != null && (type == "text" || type == "thinking"))
                item[type] = (item.Str(type) ?? "") + delta;
            if (stream.Signatures.TryGetValue(index, out var signature))
                item["signature"] = (item.Str("signature") ?? "") + signature;
            return item;
        }

        /// <summary>
        /// One event of a stream (its data line); text deltas go to onText as they come, a tool call's input so far to onToolInput.
        /// Thinking stays in the reply's blocks; onThinking is told of it as it comes.
        /// </summary>
        public static void ConsumeEvent(string payload, AnthropicStream stream, Action<string> onText, Action<ToolInputSoFar> onToolInput = null, Action<string> onThinking = null)
        {
            var e = Json.ParseObject(payload);
            string type = e.Str("type");
            if (type == null)
            {
                if (stream.Error.Length == 0)
                    stream.Error = "Invalid JSON in Anthropic event stream.";
                return;
            }
            if (type == "error")
            {
                ReadErrorEvent(e, stream);
                return;
            }
            // Nothing after an error or the stop belongs to the reply.
            if (stream.Error.Length > 0 || stream.Stopped)
                return;
            switch (type)
            {
                case "message_start":
                    if (e.Obj("message") is JObject message)
                        stream.Message = message;
                    else
                        stream.Error = "Anthropic message_start has no message.";
                    break;
                case "content_block_start":
                    StartBlock(e, stream);
                    break;
                case "content_block_delta":
                    ApplyDelta(e, stream, onText, onToolInput, onThinking);
                    break;
                case "message_delta":
                    ApplyMessageDelta(e, stream);
                    break;
                case "message_stop":
                    stream.Stopped = true;
                    break;
                // ping, content_block_stop and event types added later change nothing.
            }
        }

        /// <summary>The reply the stream built; false (with the reason) for an error event or a stream that ended before message_stop.</summary>
        public static bool BuildResponse(AnthropicStream stream, ModelResponse response)
        {
            Reset(response);
            if (stream.Error.Length > 0)
                return Fail(response, stream.ErrorType.Length == 0 ? "anthropic_stream_incomplete" : stream.ErrorType, stream.Error);
            if (!stream.Stopped || stream.Message == null)
                return Fail(response, "anthropic_stream_incomplete", "Anthropic stream ended before message_stop; no tools were executed.");
            var message = (JObject)stream.Message.DeepClone();
            var content = new JArray();
            for (int index = 0; index < stream.Blocks.Count; ++index)
                if (stream.Blocks[index] != null)
                    content.Add(FinishedBlock(stream, index));
            message["content"] = content;
            return ParseMessage(message, response);
        }

        static readonly Dictionary<string, int> Statuses = new Dictionary<string, int>
        {
            { "invalid_request_error", 400 }, { "authentication_error", 401 }, { "billing_error", 402 }, { "permission_error", 403 },
            { "not_found_error", 404 }, { "request_too_large", 413 }, { "rate_limit_error", 429 }, { "api_error", 500 }, { "timeout_error", 504 },
            { "overloaded_error", 529 },
        };

        /// <summary>The HTTP status an error type stands for; 0 for a type it does not know.</summary>
        public static int ErrorStatus(string errorType) => errorType != null && Statuses.TryGetValue(errorType, out int status) ? status : 0;

        /// <summary>The status a retry policy is asked about: an overload (529, overloaded_error) counts as the 503 the policies list.</summary>
        public static int RetryStatus(int httpStatus, string errorType) => httpStatus == 529 || errorType == "overloaded_error" ? 503 : httpStatus;
    }

    sealed class ReferenceEqualityComparer : IEqualityComparer<JToken>
    {
        public static readonly ReferenceEqualityComparer Instance = new ReferenceEqualityComparer();
        public bool Equals(JToken x, JToken y) => ReferenceEquals(x, y);
        public int GetHashCode(JToken obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
    }
}
