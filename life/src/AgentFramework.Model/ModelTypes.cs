using System;
using System.Collections.Generic;
using System.Threading;

namespace AgentFramework.Model
{
    public enum MessageRole
    {
        System,
        User,
        Assistant,
        Tool,
    }

    /// <summary>
    /// What a message the framework itself puts into the conversation is for; None for everything else. The framework tells its
    /// own messages apart by this, never by their text or name.
    /// </summary>
    public enum HostMessage
    {
        None,
        // Compaction: the checkpoint that replaced the history, the summary the model wrote, the request for it.
        ContextCheckpoint,
        ContextSummary,
        SummaryRequest,
        // The application's note on the current step, for one request only.
        CurrentStep,
        // After a reply cut off at the output limit: go on from where it stopped.
        OutputLimitResume,
        // A malformed tool call or an empty reply handed back to the model.
        ToolCallError,
        EmptyOutputError,
        Interrupted,
        // A message the user sent while the agent was working, joined after the tool results.
        QueuedMessage,
        // The reason a check before the end kept the turn going.
        StopFeedback,
        // Context a check added.
        CheckContext,
        RewindSummary,
        SkillPreload,
        PlanMode,
        TaskNotice,
        ToolsChanged,
        GoalContinue,
        Instructions,
        Memory,
        // The report of a subagent started in the background, joined when it is done.
        AgentReport,
    }

    public enum ContentPartType
    {
        Text,
        // Remote image the model fetches itself.
        ImageUrl,
        // Image inlined as base64 in the request body.
        ImageBytes,
        // Registered artifact, resolved to one of the forms above before sending.
        ArtifactId,
    }

    /// <summary>Why a request failed; None on success.</summary>
    public enum ErrorCategory
    {
        None,
        Cancelled,
        Deadline,
        BudgetExhausted,
        Configuration,
        Authentication,
        QuotaExhausted,
        RateLimited,
        Overloaded,
        ServiceError,
        Timeout,
        Network,
        InvalidRequest,
        ContextOverflow,
        ContextThrashing,
        ModelFormat,
        Refusal,
        ToolInfrastructure,
        StateConflict,
        LimitReached,
        Unknown,
        StoreFailed,
    }

    /// <summary>The service decides which levels it accepts. None is an explicit request, not omission.</summary>
    public enum ReasoningEffort
    {
        None,
        Minimal,
        Low,
        Medium,
        High,
        XHigh,
        Max,
    }

    public sealed class ContentPart
    {
        public ContentPartType Type = ContentPartType.Text;
        public string Text = "";
        public string Url = "";
        public string ArtifactId = "";
        /// <summary>A tool's observation image may be retired when a newer observation arrives; user references may not.</summary>
        public bool IsObservation;
        public byte[] Bytes = Array.Empty<byte>();
        public string MimeType = "";
        /// <summary>Vision detail hint ("auto", "low", "high"); empty leaves it to the endpoint.</summary>
        public string Detail = "";

        public static ContentPart MakeText(string text) => new ContentPart { Type = ContentPartType.Text, Text = text ?? "" };

        public static ContentPart MakeImageUrl(string url, string detail = "") =>
            new ContentPart { Type = ContentPartType.ImageUrl, Url = url ?? "", Detail = detail ?? "" };

        public static ContentPart MakeImageBytes(byte[] bytes, string mimeType, string detail = "") =>
            new ContentPart { Type = ContentPartType.ImageBytes, Bytes = bytes ?? Array.Empty<byte>(), MimeType = mimeType ?? "", Detail = detail ?? "" };

        public ContentPart Clone()
        {
            var copy = (ContentPart)MemberwiseClone();
            return copy;
        }
    }

    public sealed class AgentMessage
    {
        public MessageRole Role = MessageRole.User;
        public string Content = "";
        public string Name = "";
        /// <summary>Local retention identity; never sent to the model.</summary>
        public string ContextRetentionKey = "";
        /// <summary>For an observation message (the images a tool call returned): that tool call. Local only.</summary>
        public string ObservedToolCallId = "";
        public HostMessage Kind = HostMessage.None;
        public string ToolCallId = "";
        /// <summary>The reply's tool calls in the Chat Completions form.</summary>
        public string ToolCallsJson = "";
        /// <summary>Opaque Responses output items, encrypted reasoning included, replayed with tool results.</summary>
        public string ResponsesOutputJson = "";
        /// <summary>The reply's Anthropic Messages content blocks, thinking and signatures included, replayed unchanged.</summary>
        public string AnthropicContentJson = "";
        /// <summary>For a reply: the endpoint that wrote it. Its reasoning goes back only to that endpoint (ModelConfig.IsForeignTurn).</summary>
        public string ServedBy = "";
        /// <summary>Multimodal payload. Empty: the message is the plain Content string.</summary>
        public List<ContentPart> ContentParts = new List<ContentPart>();
        /// <summary>Host state appended to one request only and never kept in the conversation.</summary>
        public bool RequestScoped;
        /// <summary>
        /// Kept word for word through compaction (ContextPolicy.KeepTaskMessage): the message the current turn started with, when it is
        /// not the session's first (that one ends the anchor). Local only; never sent as such.
        /// </summary>
        public bool Pinned;

        public static AgentMessage Make(MessageRole role, string content) => new AgentMessage { Role = role, Content = content ?? "" };
        public static AgentMessage User(string content) => Make(MessageRole.User, content);
        public static AgentMessage System(string content) => Make(MessageRole.System, content);
        public static AgentMessage Assistant(string content) => Make(MessageRole.Assistant, content);

        /// <summary>A message the framework puts into the conversation. Its Name carries the legacy host name.</summary>
        public static AgentMessage Host(HostMessage kind, string content, MessageRole role = MessageRole.User)
        {
            var message = Make(role, content);
            message.Kind = kind;
            message.Name = MessageNames.Host(kind);
            return message;
        }

        public bool HasRichContent()
        {
            foreach (var part in ContentParts)
                if (part.Type != ContentPartType.Text)
                    return true;
            return false;
        }

        public AgentMessage Clone()
        {
            var copy = (AgentMessage)MemberwiseClone();
            copy.ContentParts = new List<ContentPart>(ContentParts.Count);
            foreach (var part in ContentParts)
                copy.ContentParts.Add(part.Clone());
            return copy;
        }
    }

    /// <summary>What a model is offered of one tool: its name, what it does and its arguments' JSON schema.</summary>
    public sealed class ModelTool
    {
        public string Name = "";
        public string Description = "";
        public string InputSchemaJson = "{}";

        public ModelTool() { }

        public ModelTool(string name, string description, string inputSchemaJson)
        {
            Name = name ?? "";
            Description = description ?? "";
            InputSchemaJson = inputSchemaJson ?? "{}";
        }
    }

    public sealed class ToolCall
    {
        public string Id = "";
        public string Name = "";
        public string ArgumentsJson = "{}";
        /// <summary>What a Chat Completions service asks to get back with this call (its extra_content), e.g. Gemini's thought signature.</summary>
        public string ExtraContentJson = "";
    }

    /// <summary>Token accounting reported by the service.</summary>
    public sealed class ModelUsage
    {
        public long InputTokens;
        /// <summary>Cache reads, included in InputTokens. -1 means unavailable.</summary>
        public long CachedInputTokens = -1;
        public long CacheWriteInputTokens = -1;
        public long OutputTokens;
        public long TotalTokens;
        public int ModelCalls;

        /// <summary>Adds another account to this one; a cache figure one of them lacks makes the sum's unavailable (-1).</summary>
        public void Add(ModelUsage other)
        {
            if (other == null || (other.ModelCalls == 0 && other.InputTokens == 0 && other.OutputTokens == 0))
                return;
            CachedInputTokens = AddCache(CachedInputTokens, other.CachedInputTokens);
            CacheWriteInputTokens = AddCache(CacheWriteInputTokens, other.CacheWriteInputTokens);
            InputTokens += other.InputTokens;
            OutputTokens += other.OutputTokens;
            TotalTokens += other.TotalTokens;
            ModelCalls += other.ModelCalls;
        }

        long AddCache(long into, long from)
        {
            if (ModelCalls == 0)
                return from;
            return into >= 0 && from >= 0 ? into + from : -1;
        }

        public ModelUsage Clone() => (ModelUsage)MemberwiseClone();
    }

    public sealed class RetryPolicy
    {
        /// <summary>Total attempts including the first. 1 disables retrying.</summary>
        public int MaxAttempts = 3;
        public double InitialBackoffSeconds = 1.0;
        public double BackoffMultiplier = 2.0;
        public double MaxBackoffSeconds = 30.0;
        /// <summary>Fraction of the delay applied as random jitter, so clients that hit the same 429 do not retry in lockstep.</summary>
        public double JitterFraction = 0.25;
        public bool RespectRetryAfterHeader = true;
        /// <summary>A transport failure (no valid HTTP response at all) is retried too.</summary>
        public bool RetryOnConnectionFailure = true;
        /// <summary>Statuses worth another attempt. 4xx client errors are left out on purpose: a malformed request stays malformed.</summary>
        public List<int> RetryableStatusCodes = new List<int> { 408, 409, 425, 429, 500, 502, 503, 504 };

        public RetryPolicy Clone()
        {
            var copy = (RetryPolicy)MemberwiseClone();
            copy.RetryableStatusCodes = new List<int>(RetryableStatusCodes);
            return copy;
        }
    }

    /// <summary>One attempt of one model request, kept on the response so cost and latency can be told per attempt.</summary>
    public sealed class AttemptRecord
    {
        public int AttemptIndex;
        public int HttpStatusCode;
        public string FinishReason = "";
        public string ResponseHash = "";
        public double RetryAfterSeconds;
        public double WaitedSeconds;
        public double DurationSeconds;
        public string ErrorMessage = "";
    }

    public sealed class ModelResponse
    {
        /// <summary>Whether the request produced a usable reply.</summary>
        public bool Succeeded;
        public string AssistantMessage = "";
        /// <summary>Only the service's public reasoning summary, apart from the assistant text.</summary>
        public string ReasoningSummary = "";
        public List<ToolCall> ToolCalls = new List<ToolCall>();
        public string FinishReason = "";
        public string ErrorMessage = "";
        public string RawResponseJson = "";
        public string ResponsesOutputJson = "";
        public string AnthropicContentJson = "";
        /// <summary>The endpoint that wrote the reply, for AgentMessage.ServedBy.</summary>
        public string ServedBy = "";
        /// <summary>Diagnostic of a rejected tool-call batch: call fields only, never reasoning or credentials.</summary>
        public string ToolCallFailureJson = "";
        /// <summary>A reply stopped at the output limit: its message and call items, for the run's record (no reasoning).</summary>
        public string TruncatedOutputJson = "";
        public bool TruncatedInToolCall;
        /// <summary>Structure of a completed reply without usable text or calls: types and counts only.</summary>
        public string EmptyOutputDiagnosticJson = "";
        /// <summary>Hash of the raw response; an identical repair reply means the model has nothing new to say.</summary>
        public string ResponseHash = "";
        public ModelUsage Usage = new ModelUsage();
        /// <summary>Retry attempts charged at dispatch; in Usage, but not settled again by the caller.</summary>
        public int PrechargedRetryModelCalls;
        public List<AttemptRecord> Attempts = new List<AttemptRecord>();
        public bool Cancelled;
        public ErrorCategory ErrorCategory = ErrorCategory.None;
        /// <summary>HTTP status of the last attempt; 0 when no reply arrived.</summary>
        public int HttpStatus;
    }

    /// <summary>Lets transport retries take their share of a run's model-call allowance.</summary>
    public interface IRetryBudget
    {
        /// <summary>Takes one model call for a retry; false (with the reason) when the allowance is spent.</summary>
        bool TryChargeRetry(out string reason);
    }

    /// <summary>A point in time a request has to finish by, on a monotonic clock.</summary>
    public sealed class ModelDeadline
    {
        readonly long _endTicks;

        ModelDeadline(long endTicks) => _endTicks = endTicks;

        public static ModelDeadline After(TimeSpan span) =>
            new ModelDeadline(System.Diagnostics.Stopwatch.GetTimestamp() + (long)(span.TotalSeconds * System.Diagnostics.Stopwatch.Frequency));

        public double RemainingSeconds =>
            (double)(_endTicks - System.Diagnostics.Stopwatch.GetTimestamp()) / System.Diagnostics.Stopwatch.Frequency;

        public bool HasExpired => RemainingSeconds <= 0;
    }

    /// <summary>Per-request settings. A default instance behaves as a plain request.</summary>
    public sealed class ModelRequestOptions
    {
        /// <summary>Puts the service's cache markers on the stable prefix (ModelConfig.PromptCacheMarkers says which).</summary>
        public bool CacheConversationPrefix;
        /// <summary>When set, RetryPolicy is used for this call instead of the config's.</summary>
        public bool OverrideRetryPolicy;
        public RetryPolicy RetryPolicy = new RetryPolicy();
        public string IdempotencyKey = "";
        /// <summary>JSON schema the reply must satisfy.</summary>
        public string OutputSchemaJson = "";
        public string OutputSchemaName = "agent_response";
        public bool StrictSchema = true;
        /// <summary>Where the request waits when its endpoint is at its limit: higher goes first.</summary>
        public int Priority;
        public string SessionId = "";
        public string AgentName = "";
        /// <summary>A text-only reply while the same tools are still offered, so the cached prefix stays (the summary before compaction).</summary>
        public bool DisallowToolCalls;
        /// <summary>Replaces the config's reasoning effort for this request.</summary>
        public bool OverrideReasoningEffort;
        public ReasoningEffort ReasoningEffort = ReasoningEffort.Medium;
        public ModelDeadline Deadline;
        public CancellationToken CancellationToken;
        /// <summary>What a cancelled request says; empty says "Model request cancelled."</summary>
        public string CancellationMessage = "";
        public IRetryBudget RetryBudget;
        /// <summary>The longest reply in tokens for this request; 0 keeps the config's MaxTokens.</summary>
        public int MaxOutputTokens;

        public ModelRequestOptions Clone()
        {
            var copy = (ModelRequestOptions)MemberwiseClone();
            copy.RetryPolicy = RetryPolicy.Clone();
            return copy;
        }
    }

    /// <summary>Where the pieces of a streaming reply go as they come. Called on a worker thread.</summary>
    public sealed class ModelStreamHandlers
    {
        public Action<string> OnText;
        public Action<string> OnReasoningSummary;
        /// <summary>Thinking the service hands out as it is, not as a summary of its own: to be shown, never part of the reply.</summary>
        public Action<string> OnThinking;
        /// <summary>
        /// A tool call's input as the model writes it, before the call is whole: what has come of its JSON so far (not yet a
        /// whole JSON object), with the call's id and tool name as far as they are known. For showing what is being written; the
        /// call itself comes in the response as before.
        /// </summary>
        public Action<ToolInputSoFar> OnToolInput;
    }

    /// <summary>A tool call's input while it streams (ModelStreamHandlers.OnToolInput).</summary>
    public sealed class ToolInputSoFar
    {
        /// <summary>Which call of the reply (the order the model writes them in).</summary>
        public int Index;
        public string Id = "", Name = "";
        /// <summary>The input JSON as far as it has come.</summary>
        public string Json = "";
    }

    /// <summary>How a request in flight is going.</summary>
    public sealed class ModelActivity
    {
        public double StartedAt;
        public bool Streaming;
        /// <summary>When bytes last arrived; 0 before any.</summary>
        public double LastReceivedAt;
        public int Attempt;
        public int MaxAttempts;
        public double AttemptStartedAt;
        public double AttemptTimeoutSeconds;
    }
}
