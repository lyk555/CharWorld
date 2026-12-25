using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace AgentFramework.Model
{
    /// <summary>
    /// An SSE stream ("data: {...}" events) of one attempt as it arrives: Chat Completions, Responses or Anthropic Messages events,
    /// built into one model response. A retry gets a fresh one.
    /// </summary>
    public sealed class SseStream
    {
        sealed class ToolCallChunks
        {
            public string Id = "";
            public readonly StringBuilder Name = new StringBuilder();
            public readonly StringBuilder Arguments = new StringBuilder();
            public string ExtraContent = "";
        }

        readonly bool _responses;
        public readonly bool IsAnthropic;
        public readonly AnthropicStream Anthropic = new AnthropicStream();
        string _responsesTerminalJson = "";
        string _responsesStreamError = "";
        readonly List<byte> _pending = new List<byte>();
        /// <summary>A data line arrived: the service did stream (else it answered with plain JSON).</summary>
        public bool SawDataLine { get; private set; }
        readonly StringBuilder _assistantMessage = new StringBuilder();
        readonly StringBuilder _reasoningSummary = new StringBuilder();
        string _summaryPartKey = "";
        string _finishReason = "";
        readonly SortedDictionary<int, ToolCallChunks> _toolCalls = new SortedDictionary<int, ToolCallChunks>();
        readonly ModelStreamHandlers _handlers;

        public SseStream(ModelProtocol protocol, ModelStreamHandlers handlers)
        {
            _responses = protocol == ModelProtocol.Responses;
            IsAnthropic = protocol == ModelProtocol.AnthropicMessages;
            _handlers = handlers ?? new ModelStreamHandlers();
        }

        /// <summary>The Responses API's function calls as they stream, by output index.</summary>
        readonly Dictionary<int, ToolInputSoFar> _streamingCalls = new Dictionary<int, ToolInputSoFar>();

        void ConsumeToolCallDeltas(JArray toolCalls)
        {
            foreach (var value in toolCalls)
            {
                if (!(value is JObject call))
                    continue;
                call.TryInt("index", out int index);
                if (!_toolCalls.TryGetValue(index, out var chunks))
                    _toolCalls[index] = chunks = new ToolCallChunks();
                if (call.TryStr("id", out string id) && id.Length > 0)
                    chunks.Id = id;
                string extra = ChatCompletionsProtocol.ExtraContentOf(call);
                if (extra.Length > 0)
                    chunks.ExtraContent = extra;
                if (call.Obj("function") is JObject function)
                {
                    if (function.TryStr("name", out string name))
                        chunks.Name.Append(name);
                    if (function.TryStr("arguments", out string arguments))
                    {
                        chunks.Arguments.Append(arguments);
                        if (arguments.Length > 0)
                            _handlers.OnToolInput?.Invoke(new ToolInputSoFar { Index = index, Id = chunks.Id ?? "", Name = chunks.Name.ToString(), Json = chunks.Arguments.ToString() });
                    }
                }
            }
        }

        void ConsumeResponsesEvent(JObject root)
        {
            string type = root.Str("type");
            if (type == "response.output_text.delta")
            {
                if (_responsesTerminalJson.Length == 0 && _responsesStreamError.Length == 0 && root.TryStr("delta", out string delta))
                {
                    _assistantMessage.Append(delta);
                    _handlers.OnText?.Invoke(delta);
                }
            }
            else if (type == "response.reasoning_summary_text.delta")
            {
                string item = root.Str("item_id") ?? "";
                root.TryInt("summary_index", out int part);
                if (_responsesTerminalJson.Length == 0 && _responsesStreamError.Length == 0 && root.TryStr("delta", out string delta))
                {
                    string key = item + ":" + part;
                    if (_reasoningSummary.Length > 0 && key != _summaryPartKey)
                        delta = "\n\n" + delta;
                    _summaryPartKey = key;
                    _reasoningSummary.Append(delta);
                    _handlers.OnReasoningSummary?.Invoke(delta);
                }
            }
            else if (type == "response.output_item.added" && root.Obj("item") is JObject added && added.Str("type") == "function_call")
            {
                // A function call begins: its id and name, for showing its arguments as they stream (the call itself is read from
                // the completed response).
                root.TryInt("output_index", out int at);
                _streamingCalls[at] = new ToolInputSoFar { Index = at, Id = added.Str("call_id") ?? "", Name = added.Str("name") ?? "" };
            }
            else if (type == "response.function_call_arguments.delta")
            {
                root.TryInt("output_index", out int at);
                if (_streamingCalls.TryGetValue(at, out var call) && root.TryStr("delta", out string piece) && piece.Length > 0)
                {
                    call.Json += piece;
                    _handlers.OnToolInput?.Invoke(new ToolInputSoFar { Index = call.Index, Id = call.Id, Name = call.Name, Json = call.Json });
                }
            }
            else if (type == "response.completed" || type == "response.failed" || type == "response.incomplete")
            {
                if (root.Obj("response") is JObject response)
                    _responsesTerminalJson = Json.Write(response);
                else
                    _responsesStreamError = "Responses terminal event has no response object.";
            }
            else if (type == "error")
            {
                string message = root.Str("message") ?? "", code = root.Str("code") ?? "";
                if (root.Obj("error") is JObject nested)
                {
                    if (message.Length == 0)
                        message = nested.Str("message") ?? "";
                    if (code.Length == 0)
                        code = nested.Str("code") ?? "";
                    if (code.Length == 0)
                        code = nested.Str("type") ?? "";
                }
                if (message.Length == 0)
                    message = "Provider returned an error event without a message.";
                _responsesStreamError = "Responses stream error: " + (code.Length == 0 ? "" : code + ": ") + message;
            }
        }

        /// <summary>One data payload (the text after "data:").</summary>
        public void ConsumeDataPayload(string payload)
        {
            var root = Json.ParseObject(payload);
            if (root == null)
            {
                if (_responses)
                    _responsesStreamError = "Invalid JSON in Responses event stream.";
                return;
            }
            if (_responses)
            {
                ConsumeResponsesEvent(root);
                return;
            }
            var choices = root.Arr("choices");
            if (choices == null || choices.Count == 0 || !(choices[0] is JObject choice))
                return;
            if (choice.TryStr("finish_reason", out string finish) && finish.Length > 0)
                _finishReason = finish;
            if (!(choice.Obj("delta") is JObject delta))
                return;
            if (delta.TryStr("content", out string content) && content.Length > 0)
            {
                _assistantMessage.Append(content);
                _handlers.OnText?.Invoke(content);
            }
            if (delta.TryStr("reasoning_summary", out string summary) && summary.Length > 0)
            {
                _reasoningSummary.Append(summary);
                _handlers.OnReasoningSummary?.Invoke(summary);
            }
            else if ((delta.TryStr("reasoning_content", out string thought) || delta.TryStr("reasoning", out thought)) && thought.Length > 0)
                _handlers.OnThinking?.Invoke(thought);
            if (delta.Arr("tool_calls") is JArray toolCalls)
                ConsumeToolCallDeltas(toolCalls);
        }

        /// <summary>One line of the stream: a data line is consumed; blank lines, event:, id: and comments are not.</summary>
        public void ConsumeLine(string line)
        {
            line = line.Trim();
            if (!line.StartsWith("data:", StringComparison.Ordinal))
                return;
            string payload = line.Substring(5).Trim();
            if (payload == "[DONE]")
                return;
            SawDataLine = true;
            if (IsAnthropic)
                AnthropicProtocol.ConsumeEvent(payload, Anthropic, _handlers.OnText, _handlers.OnToolInput, _handlers.OnThinking);
            else
                ConsumeDataPayload(payload);
        }

        /// <summary>
        /// Bytes as they arrive. Works on raw bytes so a UTF-8 sequence split across reads is decoded only once it is whole; a
        /// trailing unterminated line is consumed only at the final flush.
        /// </summary>
        public void ConsumeBytes(byte[] buffer, int offset, int count, bool finalFlush)
        {
            for (int i = 0; i < count; ++i)
            {
                byte b = buffer[offset + i];
                if (b == (byte)'\n')
                {
                    ConsumeLine(Encoding.UTF8.GetString(_pending.ToArray()));
                    _pending.Clear();
                }
                else
                    _pending.Add(b);
            }
            if (finalFlush && _pending.Count > 0)
            {
                ConsumeLine(Encoding.UTF8.GetString(_pending.ToArray()));
                _pending.Clear();
            }
        }

        // The reply is built from nothing: what the response held before (an earlier reply, say) does not survive into it.
        static void Clear(ModelResponse response)
        {
            var empty = new ModelResponse();
            response.Succeeded = empty.Succeeded;
            response.AssistantMessage = empty.AssistantMessage;
            response.ReasoningSummary = empty.ReasoningSummary;
            response.ToolCalls = empty.ToolCalls;
            response.FinishReason = empty.FinishReason;
            response.ErrorMessage = empty.ErrorMessage;
            response.RawResponseJson = empty.RawResponseJson;
            response.ResponsesOutputJson = empty.ResponsesOutputJson;
            response.AnthropicContentJson = empty.AnthropicContentJson;
            response.ServedBy = empty.ServedBy;
            response.ToolCallFailureJson = empty.ToolCallFailureJson;
            response.TruncatedOutputJson = empty.TruncatedOutputJson;
            response.TruncatedInToolCall = empty.TruncatedInToolCall;
            response.EmptyOutputDiagnosticJson = empty.EmptyOutputDiagnosticJson;
            response.ResponseHash = empty.ResponseHash;
            response.Usage = empty.Usage;
            response.PrechargedRetryModelCalls = empty.PrechargedRetryModelCalls;
            response.Attempts = empty.Attempts;
            response.Cancelled = empty.Cancelled;
            response.ErrorCategory = empty.ErrorCategory;
            response.HttpStatus = empty.HttpStatus;
        }

        public bool BuildResponse(ModelResponse response)
        {
            Clear(response);
            if (IsAnthropic)
                return AnthropicProtocol.BuildResponse(Anthropic, response);
            if (_responses)
            {
                if (_responsesStreamError.Length > 0 || _responsesTerminalJson.Length == 0)
                {
                    response.FinishReason = "responses_stream_incomplete";
                    response.ErrorMessage = _responsesStreamError.Length == 0
                        ? "Responses stream ended before its completion event; no tools were executed."
                        : _responsesStreamError;
                    return false;
                }
                return ResponsesProtocol.ParseResponse(_responsesTerminalJson, response);
            }
            response.FinishReason = _finishReason;
            response.AssistantMessage = _assistantMessage.ToString();
            response.ReasoningSummary = _reasoningSummary.ToString();
            foreach (var chunks in _toolCalls.Values)
            {
                var call = new ToolCall
                {
                    Id = chunks.Id,
                    Name = chunks.Name.ToString(),
                    ArgumentsJson = chunks.Arguments.ToString(),
                    ExtraContentJson = chunks.ExtraContent,
                };
                if (call.Name.Length > 0)
                    response.ToolCalls.Add(call);
            }
            return true;
        }
    }

    /// <summary>Model API error bodies: parsing, account and quota classification, the message shown.</summary>
    public static class ProviderErrors
    {
        public sealed class HttpError
        {
            public string Message = "";
            public string Type = "";
            public string Code = "";
        }

        public static string TrimForErrorMessage(string text, int maxChars = 2000) =>
            text.Length <= maxChars ? text : text.Substring(0, maxChars) + "...";

        public static bool TryParse(string body, out HttpError error)
        {
            error = new HttpError();
            var found = Json.ParseObject(body).Obj("error");
            if (found == null)
                return false;
            error.Message = found.Str("message") ?? "";
            error.Type = found.Str("type") ?? "";
            error.Code = found.Str("code") ?? "";
            return error.Message.Length > 0 || error.Type.Length > 0 || error.Code.Length > 0;
        }

        static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        // A 429 can mean account state, not a request-rate window; backoff cannot fix it.
        public static bool IsInactiveBilling(int status, HttpError error) =>
            status == 429 && (Is(error.Code, "billing_not_active") || Is(error.Type, "billing_not_active"));

        public static bool IsPermanentAccountError(int status, HttpError error)
        {
            if (status != 429)
                return false;
            return IsInactiveBilling(status, error) || Is(error.Type, "insufficient_quota") || Is(error.Code, "insufficient_quota") ||
                   Is(error.Code, "credit_balance_exhausted") || Is(error.Code, "billing_hard_limit_reached") ||
                   // Published account limits also need an outside change, unlike slow_down.
                   Is(error.Code, "organization_spend_limit_exceeded") || Is(error.Code, "project_spend_limit_exceeded") ||
                   Is(error.Code, "organization_usage_limit_exceeded");
        }

        static bool AnyOf(string reason, params string[] codes) => codes.Any(code => Is(reason, code));

        /// <summary>The kind of a failed request, from its reason code (the endpoint's code or type, else the framework's) and status.</summary>
        public static ErrorCategory Categorize(string reason, int status, bool cancelled)
        {
            reason = reason ?? "";
            if (cancelled || reason == "cancelled")
                return ErrorCategory.Cancelled;
            if (AnyOf(reason, "deadline_exceeded"))
                return ErrorCategory.Deadline;
            if (AnyOf(reason, "budget_exhausted"))
                return ErrorCategory.BudgetExhausted;
            if (AnyOf(reason, "missing_config", "missing_endpoint", "invalid_reasoning_config", "unsupported_provider"))
                return ErrorCategory.Configuration;
            if (AnyOf(reason, "missing_api_key", "invalid_api_key", "authentication_error", "permission_error"))
                return ErrorCategory.Authentication;
            if (AnyOf(reason, "insufficient_quota", "credit_balance_exhausted", "billing_hard_limit_reached", "billing_not_active",
                    "organization_spend_limit_exceeded", "project_spend_limit_exceeded", "organization_usage_limit_exceeded"))
                return ErrorCategory.QuotaExhausted;
            if (AnyOf(reason, "context_length_exceeded", "string_above_max_length"))
                return ErrorCategory.ContextOverflow;
            if (AnyOf(reason, "overloaded_error", "server_overloaded"))
                return ErrorCategory.Overloaded;
            if (AnyOf(reason, "rate_limit_exceeded", "rate_limit_error"))
                return ErrorCategory.RateLimited;
            if (AnyOf(reason, "content_filter", "refusal"))
                return ErrorCategory.Refusal;
            if (AnyOf(reason, "http_timeout"))
                return ErrorCategory.Timeout;
            if (AnyOf(reason, "invalid_json", "missing_choices", "invalid_choice", "missing_message", "responses_stream_incomplete",
                    "anthropic_stream_incomplete", "invalid_tool_call", "empty_output", "max_output_tokens"))
                return ErrorCategory.ModelFormat;
            if (AnyOf(reason, "http_request_failed", "http_process_request_failed"))
                return ErrorCategory.Network;
            if (status == 401 || status == 403)
                return ErrorCategory.Authentication;
            if (status == 402)
                return ErrorCategory.QuotaExhausted;
            if (status == 429)
                return ErrorCategory.RateLimited;
            if (status == 408 || status == 504)
                return ErrorCategory.Timeout;
            if (status == 503 || status == 529)
                return ErrorCategory.Overloaded;
            if (status >= 500)
                return ErrorCategory.ServiceError;
            if (status >= 400)
                return ErrorCategory.InvalidRequest;
            return ErrorCategory.Unknown;
        }

        public static string BuildMessage(int status, HttpError error)
        {
            if (IsInactiveBilling(status, error))
                return $"Model API billing is not active (billing_not_active); this request will not be retried. {TrimForErrorMessage(error.Message)}";
            if (IsPermanentAccountError(status, error))
            {
                if (Is(error.Code, "organization_spend_limit_exceeded") || Is(error.Code, "project_spend_limit_exceeded") ||
                    Is(error.Code, "organization_usage_limit_exceeded"))
                    return $"Model API account limit reached ({error.Code}); this request will not be retried. {TrimForErrorMessage(error.Message)}";
                string suffix = error.Code.Length == 0 ? "" : $" ({error.Code})";
                return $"Model API quota is exhausted{suffix}. " + (error.Message.Length == 0
                    ? "Add credits to the configured API organization or switch to a model provider with available quota."
                    : error.Message);
            }
            return $"HTTP model request failed with status {status}. Response: {TrimForErrorMessage(error.Message)}";
        }
    }
}
