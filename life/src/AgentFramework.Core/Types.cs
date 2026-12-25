using System;
using System.Collections.Generic;
using AgentFramework.Model;

namespace AgentFramework.Core
{
    // The words every part of the framework shares: usage, how a turn ended, tasks, session events. Messages are the model
    // layer's AgentMessage. Nothing here knows about scenes, stories or any other project concept.

    public enum TurnOutcome
    {
        Success,
        Interrupted,
        Cancelled,
        Failed,
    }

    public enum SessionState
    {
        Idle,
        Running,
        Ended,
    }

    /// <summary>Tokens a session spent (Session.Usage adds its subagents').</summary>
    public sealed class AgentUsage
    {
        public long Input;
        public long CachedInput;
        public long CacheWrite;
        public long Output;
        public long ModelCalls;

        public AgentUsage Clone() => (AgentUsage)MemberwiseClone();

        public void Add(AgentUsage other)
        {
            if (other == null)
                return;
            Input += other.Input;
            CachedInput += other.CachedInput;
            CacheWrite += other.CacheWrite;
            Output += other.Output;
            ModelCalls += other.ModelCalls;
        }

        public AgentUsage Minus(AgentUsage other) => new AgentUsage
        {
            Input = Input - other.Input,
            CachedInput = CachedInput - other.CachedInput,
            CacheWrite = CacheWrite - other.CacheWrite,
            Output = Output - other.Output,
            ModelCalls = ModelCalls - other.ModelCalls,
        };

        public bool IsEmpty => Input == 0 && Output == 0 && ModelCalls == 0;

        /// <summary>One model call's account; a cache figure the service did not give counts as 0.</summary>
        public static AgentUsage Of(ModelUsage usage) => new AgentUsage
        {
            Input = usage?.InputTokens ?? 0,
            CachedInput = Math.Max(0, usage?.CachedInputTokens ?? 0),
            CacheWrite = Math.Max(0, usage?.CacheWriteInputTokens ?? 0),
            Output = usage?.OutputTokens ?? 0,
            ModelCalls = Math.Max(1, usage?.ModelCalls ?? 1),
        };

        public override bool Equals(object obj) =>
            obj is AgentUsage o && o.Input == Input && o.CachedInput == CachedInput && o.CacheWrite == CacheWrite && o.Output == Output &&
            o.ModelCalls == ModelCalls;

        public override int GetHashCode() => (Input, CachedInput, CacheWrite, Output, ModelCalls).GetHashCode();

        public override string ToString() =>
            $"input {Input}, cached {CachedInput}, cache write {CacheWrite}, output {Output}, model calls {ModelCalls}";
    }

    public sealed class TurnResult
    {
        public TurnOutcome Outcome;
        /// <summary>The reply the turn ended with (success).</summary>
        public string FinalMessage = "";
        /// <summary>Why it did not succeed.</summary>
        public string Message = "";
        public ErrorCategory Category = ErrorCategory.None;
        /// <summary>A failure that may pass if the same message is sent again (rate limit, network, the service).</summary>
        public bool Retryable;
        /// <summary>For an agent with an output schema: the reply as the JSON that matched it.</summary>
        public string StructuredOutput = "";
        /// <summary>The session's own usage so far (subagents not included).</summary>
        public AgentUsage Usage = new AgentUsage();
        public string SessionId = "";

        public override string ToString() => $"{Outcome}: {(Outcome == TurnOutcome.Success ? FinalMessage : Message)}";
    }

    public enum AgentTaskStatus
    {
        Pending,
        InProgress,
        Completed,
    }

    public sealed class AgentTask
    {
        public string Id = "";
        public string Subject = "";
        public string Description = "";
        public AgentTaskStatus Status = AgentTaskStatus.Pending;

        public AgentTask Clone() => (AgentTask)MemberwiseClone();

        public static string StatusName(AgentTaskStatus status) =>
            status == AgentTaskStatus.InProgress ? "in_progress" : status == AgentTaskStatus.Completed ? "completed" : "pending";

        public static bool TryParseStatus(string name, out AgentTaskStatus status)
        {
            switch (name)
            {
                case "pending":
                    status = AgentTaskStatus.Pending;
                    return true;
                case "in_progress":
                    status = AgentTaskStatus.InProgress;
                    return true;
                case "completed":
                    status = AgentTaskStatus.Completed;
                    return true;
                default:
                    status = AgentTaskStatus.Pending;
                    return false;
            }
        }
    }

    /// <summary>A tool call as the session runs it: what the model asked for, its arguments as JSON text.</summary>
    public sealed class ToolInvocation
    {
        public string Id = "";
        public string Name = "";
        public string ArgumentsJson = "{}";
        /// <summary>What a Chat Completions service asked to get back with the call (Gemini's thought signature).</summary>
        public string ExtraContentJson = "";

        public ToolInvocation Clone() => (ToolInvocation)MemberwiseClone();
    }

    public enum SessionEventKind
    {
        /// <summary>A turn began; Text is the message it began with.</summary>
        TurnStarted,
        /// <summary>A piece of the reply as it streams; Text is the piece.</summary>
        AssistantDelta,
        /// <summary>A piece of the model's visible thinking (the service's reasoning summary, or its thinking as it hands it out) as it streams.</summary>
        ThinkingDelta,
        /// <summary>A whole reply's text, once it is in.</summary>
        AssistantMessage,
        /// <summary>A tool call began: ToolCallId, ToolName, ArgumentsJson, Summary.</summary>
        ToolStarted,
        /// <summary>A tool call ended: Success, Summary (what came back, short), Text (what the model sees).</summary>
        ToolFinished,
        /// <summary>A message sent while a turn ran was queued; it joins after the tool results under way.</summary>
        MessageQueued,
        /// <summary>A queued message joined the conversation.</summary>
        MessageInjected,
        /// <summary>A check refused a message; Text is why.</summary>
        MessageBlocked,
        /// <summary>The task list changed; Tasks is the list now.</summary>
        TasksChanged,
        /// <summary>The context was compacted; Text is the summary (empty when only old tool results were cleared).</summary>
        Compacted,
        /// <summary>One model call's tokens; Usage is that call's, TotalUsage the session's so far (subagents included).</summary>
        Usage,
        SubagentStarted,
        SubagentFinished,
        /// <summary>Something went wrong; Text says what, Category of what kind. A failed turn also ends with TurnEnded.</summary>
        Error,
        /// <summary>The turn is over; Result says how.</summary>
        TurnEnded,
        SessionEnded,
        /// <summary>A tool call's input as the model writes it: ToolCallId, ToolName (as far as known), ArgumentsJson so far (not yet whole JSON).</summary>
        ToolInputDelta,
    }

    /// <summary>
    /// What a session tells whoever listens. One type for everything, so a UI can queue them as they come (on a worker thread)
    /// and show them on its own (SessionEventQueue). Only the fields of the kind are set.
    /// </summary>
    public sealed class SessionEvent
    {
        public SessionEventKind Kind;
        public string SessionId = "";
        /// <summary>The definition the session runs.</summary>
        public string Agent = "";
        public string Text = "";
        public string ToolCallId = "";
        public string ToolName = "";
        public string ArgumentsJson = "";
        /// <summary>A short line for a UI: the call's arguments (started) or its result or error (finished).</summary>
        public string Summary = "";
        public bool Success;
        public ErrorCategory Category = ErrorCategory.None;
        public IReadOnlyList<AgentTask> Tasks;
        public AgentUsage Usage;
        public AgentUsage TotalUsage;
        public TurnResult Result;
        /// <summary>SubagentStarted / SubagentFinished: the subagent's session, to listen to it too.</summary>
        public AgentSession Subagent;
        public string SubagentSessionId = "";
        public DateTime Time = DateTime.UtcNow;

        public override string ToString() => $"{Kind} {SessionId} {ToolName} {Text}".Trim();
    }

    /// <summary>A trace of the graph executor, for debugging a flow.</summary>
    public sealed class TraceEvent
    {
        public string Type = "";
        public string Node = "";
        public string Outlet = "";
        public string Output = "";
        public string Error = "";
    }
}
