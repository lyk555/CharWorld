using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgentFramework.Model;
using Newtonsoft.Json.Linq;

namespace AgentFramework.Core
{
    /// <summary>How one step of a turn ended; the node that ran it picks the outlet.</summary>
    public enum StepOutcome
    {
        Done,
        ToolCalls,
        Text,
        Compacted,
        EndTurn,
        ContextOverflow,
        Failed,
    }

    public sealed class StepResult
    {
        public StepOutcome Outcome;
        public string Text = "";
        public ErrorCategory Category = ErrorCategory.None;

        public static StepResult Done(string text = "") => new StepResult { Outcome = StepOutcome.Done, Text = text ?? "" };
        public static StepResult Of(StepOutcome outcome, string text = "") => new StepResult { Outcome = outcome, Text = text ?? "" };

        public static StepResult Failed(string text, ErrorCategory category = ErrorCategory.Unknown) =>
            new StepResult { Outcome = StepOutcome.Failed, Text = text ?? "", Category = category };

        public static StepResult Cancelled() => Failed("Agent run cancelled.", ErrorCategory.Cancelled);
    }

    /// <summary>The tool calls of one reply, from the reply to the last result.</summary>
    sealed class ToolBatch
    {
        public List<ToolInvocation> Calls;
        /// <summary>Each call's result message once it has one, in call order.</summary>
        public AgentMessage[] Results;
        /// <summary>Each call's observation (the images it showed), when it showed any.</summary>
        public AgentMessage[] Observations;
    }

    sealed class SubagentLink
    {
        public string Id = "";
        public string Agent = "";
        public string Description = "";
        public bool Ended;
    }

    /// <summary>
    /// A session: one agent's conversation and the services its flow graph uses. The session decides nothing about how a turn
    /// runs; it keeps the history, takes messages (queuing those sent while a turn runs), starts the graph, and offers the steps
    /// of a turn to the graph's nodes.
    ///
    /// Threads: the public methods may be called from any thread; the session's own work runs on a worker, one piece at a
    /// time for the whole session tree. Events are raised there, in order; read Conversation, Tasks and Usage from an event
    /// handler or once the session is idle.
    /// </summary>
    public sealed partial class AgentSession
    {
        /// <summary>
        /// The record format this framework writes and reads back (the session header's version). 2: turn records, usage
        /// records, tool_result records.
        /// </summary>
        public const int SessionFormatVersion = 2;

        const string NotExecuted = "{\"error\":\"Not executed: the user interrupted the turn before this call finished.\"}";

        /// <summary>The result a call gets when the process stopped while it ran and the session is resumed.</summary>
        public const string CallStoppedText = "The turn stopped before this call finished; there is no result. Call it again if you still need it.";
        public const string ProcessStoppedText ="The process stopped before this call finished; there is no result. Call it again if you still need it.";

        static readonly ErrorCategory[] RetryableCategories =
            { ErrorCategory.RateLimited, ErrorCategory.Overloaded, ErrorCategory.ServiceError, ErrorCategory.Timeout, ErrorCategory.Network };

        readonly SessionScheduler _scheduler;
        readonly NodeRegistry<AgentSession> _nodes;

        // ---- State (touched only on the scheduler) ----
        List<AgentMessage> _conversation = new List<AgentMessage>();
        SessionState _state = SessionState.Idle;
        List<AgentTask> _tasks = new List<AgentTask>();
        int _nextTaskId = 1;
        TurnResult _lastResult;
        string _sessionId;

        internal bool TurnActive;
        internal int TurnSerial;
        internal ToolBatch ActiveBatch;
        /// <summary>Messages before this index survive a compaction word for word.</summary>
        internal int AnchorCount;
        internal int ContextRequestCount;
        internal int LastCompactionRequest = -1;
        internal int ConsecutiveImmediateRefills;
        internal double ObservedTokensPerWeight = 1;
        internal long LastPromptWeight;
        internal bool OverflowCompacted;
        internal long OverflowInputLimit;
        internal bool ConversationRewritten;
        internal int ConsecutiveStopBlocks;
        internal bool RetriedEmptyTruncation;
        internal int ConsecutiveResponseCorrections;
        internal readonly Dictionary<string, string> SavedOutputsInternal = new Dictionary<string, string>();
        List<string> _invokedSkills = new List<string>();

        CancellationTokenSource _turnCts = new CancellationTokenSource();
        AgentMessage _turnMessage;
        List<AgentMessage> _queue = new List<AgentMessage>();
        int _pendingSends;
        Task _admitting = Task.CompletedTask;
        GraphHandle _graphRun;
        Action<bool> _messageWaiter;
        List<string> _graphErrors;
        List<TaskCompletionSource<TurnResult>> _idleWaiters = new List<TaskCompletionSource<TurnResult>>();
        bool _startContextDone;
        bool _headerWritten;
        int _persistedCount;
        int _persistedAnchor;
        AgentUsage _ownUsage = new AgentUsage();
        AgentUsage _subagentUsage = new AgentUsage();
        AgentUsage _usageReported = new AgentUsage();
        string _turnStructuredOutput = "";
        int _structuredRetries;
        string _structuredOutputFailure = "";
        List<AgentSession> _children = new List<AgentSession>();
        List<AgentSession> _held = new List<AgentSession>();
        List<SubagentLink> _links = new List<SubagentLink>();
        int _runningSubagents;
        bool _holdsSlot;
        // Subagents this session started in the background (Agent with run_in_background) that have not reported yet, the reports
        // not yet joined, and the step waiting for one.
        readonly List<AgentSession> _background = new List<AgentSession>();
        List<AgentMessage> _reports = new List<AgentMessage>();
        TaskCompletionSource<bool> _reportWaiter;
        bool _reminderIsNotABlock;
        // On the root: the workspace files a background agent has written while at work, and which agent; its own until it reports.
        readonly Dictionary<string, AgentSession> _claims = new Dictionary<string, AgentSession>(StringComparer.OrdinalIgnoreCase);

        sealed class GraphHandle
        {
            public CancellationTokenSource Stop = new CancellationTokenSource();
            public int Turn;
        }

        AgentSession(CompiledDefinition definition, SessionOptions options, IModelProvider model, SessionScheduler scheduler, AgentSession parent,
            string subagentName, string subagentDescription)
        {
            Definition = definition;
            Options = options;
            Model = model ?? throw new ArgumentException("A session needs a model (SessionOptions.Model).");
            _scheduler = scheduler;
            _nodes = options.Nodes ?? AgentNodes.Registry;
            Checks = options.Checks ?? CheckRegistry.Default;
            Host = options.Host ?? new SessionHost();
            Parent = parent;
            Depth = parent == null ? 0 : parent.Depth + 1;
            SubagentName = subagentName ?? "";
            SubagentDescription = subagentDescription ?? "";
            _sessionId = string.IsNullOrEmpty(options.SessionId) ? "session-" + NewId() : options.SessionId;
            if (definition.SystemPrompt.Length > 0)
                _conversation.Add(AgentMessage.System(definition.SystemPrompt));
        }

        /// <summary>A session of the definition, with the host's tools, model and store.</summary>
        public static AgentSession Create(AgentDefinition definition, SessionOptions options)
        {
            if (definition == null)
                throw new ArgumentNullException(nameof(definition));
            options = (options ?? new SessionOptions()).Clone();
            var compiled = DefinitionCompiler.Compile(definition, options.ToolProviders, definition.MaxSubagentDepth > 0, options.ContentRoot);
            return new AgentSession(compiled, options, ModelFor(definition, options, options.Model), new SessionScheduler(), null, "", "");
        }

        static IModelProvider ModelFor(AgentDefinition definition, SessionOptions options, IModelProvider fallback) =>
            (!string.IsNullOrEmpty(definition.Model) ? options.ResolveModel?.Invoke(definition.Model) : null) ?? fallback;

        // ---- For hosts ----

        public CompiledDefinition Definition { get; }
        public SessionOptions Options { get; }
        public IModelProvider Model { get; }
        public SessionHost Host { get; }
        public CheckRegistry Checks { get; }
        public IProjectFiles Files => Options.Files;
        public FileTracker FileTracker { get; } = new FileTracker();

        /// <summary>As a subagent: who started it, how deep it is, and what it was started as.</summary>
        public AgentSession Parent { get; }
        public int Depth { get; }
        public string SubagentName { get; }
        public string SubagentDescription { get; }

        /// <summary>Raised on the session's worker, in order. A handler must be quick; SessionEventQueue hands them to a UI thread.</summary>
        public event Action<SessionEvent> Event;

        /// <summary>The session's id: the one it was made with, or the stored session's it took up (ResumeAsync).</summary>
        public string Id => _sessionId;

        public SessionState State => _state;
        internal SessionState StateInternal => _state;

        public TurnResult LastResult => _lastResult;

        /// <summary>The whole conversation, the system prompt first (a copy).</summary>
        public IReadOnlyList<AgentMessage> Conversation => _conversation.ToList();
        internal List<AgentMessage> ConversationInternal => _conversation;

        /// <summary>The task list (copies).</summary>
        public IReadOnlyList<AgentTask> Tasks => _tasks.Select(t => t.Clone()).ToList();
        internal List<AgentTask> TasksInternal => _tasks;

        public IReadOnlyList<string> InvokedSkills => _invokedSkills.ToList();
        public int Anchor => AnchorCount;

        /// <summary>Tokens spent so far, subagents included.</summary>
        public AgentUsage Usage
        {
            get
            {
                var total = _ownUsage.Clone();
                total.Add(_subagentUsage);
                return total;
            }
        }

        /// <summary>
        /// Gives the agent a message. With no turn under way it starts one; during a turn the message is queued and joins the
        /// conversation after the tool results of the reply being worked on (or starts the next turn when the turn ends first).
        /// </summary>
        public void Send(string text) => Send(AgentMessage.User(text));

        public void Send(AgentMessage message) => OnScheduler(() => SendOnScheduler(message));

        /// <summary>Sends a message and waits until the session has nothing more to do: the result of the last turn that ran.</summary>
        public Task<TurnResult> RunAsync(string text) => _scheduler.Run(() => RunOnScheduler(text));

        /// <summary>Completes once no turn is under way and no message waits.</summary>
        public Task<TurnResult> WhenIdleAsync() => _scheduler.Run(() => WhenIdleOnScheduler());

        /// <summary>
        /// Stops the turn under way. Every call of the reply being worked on gets a result (those that never finished say so) and a
        /// host message records the interruption, so the conversation stays a valid exchange for the next message.
        /// </summary>
        public void Interrupt(string reason = "") => OnScheduler(() => InterruptOnScheduler(reason));

        /// <summary>Ends the session for good: the turn under way stops, its subagents end, nothing more is taken.</summary>
        public void End() => OnScheduler(EndOnScheduler);

        /// <summary>At once when called from the session's own work (a tool, a check, an event handler); otherwise queued for it.</summary>
        void OnScheduler(Action action)
        {
            if (_scheduler.IsCurrent)
                action();
            else
                _scheduler.Post(action);
        }

        /// <summary>Runs a function on the session's worker (to read its state while it runs).</summary>
        public Task<T> ReadAsync<T>(Func<AgentSession, T> read) => _scheduler.Run(() => Task.FromResult(read(this)));

        /// <summary>A subagent this session started, by its session id or the description it was started with; null when none.</summary>
        public AgentSession FindSubagent(string to) => FindSubagent(to, out _);

        /// <summary>
        /// The subagents of this session's tree started in the background that have not reported yet (read on the session's worker: from a
        /// tool, a check or an event handler). A host may hold back work that would disturb them while they run.
        /// </summary>
        public int BackgroundAgentsAtWork => Root()._background.Count;

        // ---- Messages and turns ----

        internal void SendOnScheduler(AgentMessage message)
        {
            if (_state == SessionState.Ended)
                return;
            _state = SessionState.Running;
            ++_pendingSends;
            var checks = MessageChecks();
            if (checks.Count == 0)
            {
                Admit(message, "", "");
                return;
            }
            var previous = _admitting;
            _admitting = AdmitAfterChecks(previous, message, checks);
        }

        async Task AdmitAfterChecks(Task previous, AgentMessage message, List<JObject> checks)
        {
            try
            {
                await previous;
            }
            catch
            {
                // The message before had its own trouble.
            }
            try
            {
                var answers = await Core.Checks.RunAsync(this, Checks, checks,
                    new CheckSubject { Point = CheckPoint.Message, Text = Messages.TextOf(message) });
                var merged = Core.Checks.Merge(answers, CheckVerdict.Block, CheckVerdict.Deny);
                Admit(message, merged.Any ? (merged.Reasons.Length > 0 ? merged.Reasons : "A check refused the message.") : "", merged.Context);
            }
            catch (Exception e)
            {
                AgentLog.Error($"{Id} could not take a message: {e}");
                Admit(message, "The message could not be checked.", "");
            }
        }

        internal async Task<TurnResult> RunOnScheduler(string text)
        {
            SendOnScheduler(AgentMessage.User(text));
            return await WhenIdleOnScheduler();
        }

        internal Task<TurnResult> WhenIdleOnScheduler()
        {
            if (_state != SessionState.Running)
                return Task.FromResult(_lastResult);
            var waiter = new TaskCompletionSource<TurnResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            _idleWaiters.Add(waiter);
            return waiter.Task;
        }

        List<JObject> MessageChecks() =>
            Definition.Graph.Nodes.Where(n => n.Kind == "AddMessage").SelectMany(n => Core.Checks.Of(n.Config, "messageChecks")).ToList();

        void Admit(AgentMessage message, string blocked, string context)
        {
            --_pendingSends;
            if (_state == SessionState.Ended)
                return;
            if (blocked.Length > 0)
            {
                Emit(new SessionEvent { Kind = SessionEventKind.MessageBlocked, Text = blocked });
                if (!TurnActive && _pendingSends == 0)
                    _state = SessionState.Idle;
                SettleIdle();
                return;
            }
            var messages = new List<AgentMessage>();
            if (context.Length > 0)
                messages.Add(AgentMessage.Host(HostMessage.CheckContext, context));
            messages.Add(message);
            if (TurnActive)
            {
                _queue.AddRange(messages);
                Emit(new SessionEvent { Kind = SessionEventKind.MessageQueued, Text = Messages.TextOf(message) });
                return;
            }
            StartTurn(messages);
        }

        void StartTurn(List<AgentMessage> messages)
        {
            TurnActive = true;
            ++TurnSerial;
            _state = SessionState.Running;
            _turnCts = new CancellationTokenSource();
            _turnStructuredOutput = "";
            _structuredRetries = 0;
            _structuredOutputFailure = "";
            // A turn_start without its turn_end tells a reader the process stopped during the turn.
            Record("turn_start", new JObject { ["turn"] = TurnSerial });
            var last = messages[messages.Count - 1];
            foreach (var preface in messages.Take(messages.Count - 1))
                AppendMessage(preface);
            Emit(new SessionEvent { Kind = SessionEventKind.TurnStarted, Text = Messages.TextOf(last) });
            _turnMessage = last;
            if (_messageWaiter != null)
            {
                var wake = _messageWaiter;
                _messageWaiter = null;
                wake(true);
            }
            else if (_graphRun == null)
                StartGraph();
        }

        void StartGraph()
        {
            // A graph that cannot run (an unknown node kind, a loop that never waits, a tool no provider has) fails the turn and says why.
            if (_graphErrors == null)
                _graphErrors = Definition.Problems.Concat(GraphExecutor.Validate(Definition.Graph, _nodes)).ToList();
            if (_graphErrors.Count > 0)
            {
                FinishTurn(false, "", $"The agent's flow graph cannot run: {string.Join(" ", _graphErrors)}", ErrorCategory.Configuration);
                return;
            }
            var handle = new GraphHandle { Turn = TurnSerial };
            _graphRun = handle;
            _scheduler.Forget(async () =>
            {
                var result = await GraphExecutor.RunAsync(Definition.Graph, _nodes, this,
                    new GraphRunOptions { Cancellation = handle.Stop.Token, OnTrace = Options.OnTrace });
                OnGraphEnded(handle, result);
            });
        }

        void StopGraph()
        {
            try
            {
                _graphRun?.Stop.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
            _graphRun = null;
            var waiter = _messageWaiter;
            _messageWaiter = null;
            waiter?.Invoke(false);
        }

        /// <summary>The graph came to its end by itself (a graph with no Wait For Message, or a failure nothing handled).</summary>
        void OnGraphEnded(GraphHandle handle, GraphRunResult result)
        {
            if (_graphRun != handle)
                return;
            _graphRun = null;
            if (!TurnActive)
                return;
            // A turn that started while the graph was ending: the graph starts again for it.
            if (_turnMessage != null && handle.Turn != TurnSerial)
            {
                StartGraph();
                return;
            }
            if (result.Status == GraphRunStatus.Completed)
                FinishTurn(true, result.Output, "", ErrorCategory.None);
            else
                FinishTurn(false, "", string.IsNullOrEmpty(result.Error) ? "The flow stopped." : result.Error,
                    result.Category == ErrorCategory.None ? ErrorCategory.Unknown : result.Category);
        }

        /// <summary>Wait For Message: true once a turn has a message for the graph; false when the run stops first.</summary>
        internal Task<bool> NextTurnMessage(CancellationToken cancellation)
        {
            if (_turnMessage != null)
                return Task.FromResult(true);
            var waiting = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _messageWaiter = received => waiting.TrySetResult(received);
            cancellation.Register(() => waiting.TrySetResult(false));
            return waiting.Task;
        }

        /// <summary>Add Message: the message the turn started with, once.</summary>
        internal AgentMessage TakeTurnMessage()
        {
            var message = _turnMessage;
            _turnMessage = null;
            return message;
        }

        internal CancellationToken TurnToken => _turnCts.Token;

        /// <summary>Whether what a step started for this turn should be dropped: the turn was interrupted or is over.</summary>
        internal bool Stale(int turn) => !TurnActive || TurnSerial != turn || _turnCts.IsCancellationRequested;

        /// <summary>Add Message's step: the message opens the turn; on the session's first turn the workspace's instructions come first.</summary>
        internal StepResult StepAddMessage(AgentMessage message)
        {
            if (!TurnActive)
                return StepResult.Failed("The agent could not take the message.", ErrorCategory.Configuration);
            ConsecutiveStopBlocks = 0;
            RetriedEmptyTruncation = false;
            ConsecutiveResponseCorrections = 0;
            OverflowCompacted = false;
            if (!_startContextDone)
            {
                _startContextDone = true;
                string instructions = StartInstructions();
                if (instructions.Length > 0)
                    AppendMessage(AgentMessage.Host(HostMessage.Instructions, instructions));
            }
            _conversation.Add(message);
            Transcript("user", new JObject { ["role"] = "user", ["text"] = Messages.TextOf(message) });
            if (Definition.Source.Context.KeepTaskMessage)
                KeepTaskMessage(message);
            ContextRequestCount = 0;
            LastCompactionRequest = -1;
            ConsecutiveImmediateRefills = 0;
            LastPromptWeight = 0;
            ObservedTokensPerWeight = 1;
            return StepResult.Done();
        }

        /// <summary>
        /// The message a turn starts with stays through compaction: the session's first ends the anchor (with the system prompt and the
        /// instructions before it); a later one is pinned on its own, the one before it no longer, so the history between them can still
        /// be compacted. (Moving the anchor to every turn's message would freeze the whole history once a follow-up turn began, a host's
        /// rebuild check or space check for one: compaction would free nothing.)
        /// </summary>
        void KeepTaskMessage(AgentMessage message)
        {
            int system = _conversation.Count > 0 && _conversation[0].Role == MessageRole.System ? 1 : 0;
            if (AnchorCount <= system)
            {
                AnchorCount = _conversation.Count;
                return;
            }
            foreach (var other in _conversation)
                other.Pinned = false;
            message.Pinned = true;
        }

        /// <summary>Join Queued's step: the messages sent while the turn ran join the conversation. How many joined.</summary>
        internal int StepJoinQueued()
        {
            int reports = JoinReports();
            var queued = _queue;
            _queue = new List<AgentMessage>();
            foreach (var message in queued)
            {
                var joined = message;
                if (joined.Kind == HostMessage.None)
                {
                    joined = message.Clone();
                    joined.Kind = HostMessage.QueuedMessage;
                    joined.Name = MessageNames.Host(HostMessage.QueuedMessage);
                }
                Emit(new SessionEvent { Kind = SessionEventKind.MessageInjected, Text = Messages.TextOf(message) });
                Transcript("user", new JObject { ["role"] = MessageNames.Role(joined.Role), ["text"] = Messages.TextOf(joined) });
                _conversation.Add(joined);
            }
            return reports + queued.Count;
        }

        /// <summary>Add Reminder's step: tells the model why the turn goes on; counts as a stop kept going.</summary>
        internal void StepAddReminder(string reason)
        {
            // Waiting for a background agent's report is not a check holding the turn: it does not count toward the cap.
            if (_reminderIsNotABlock)
                _reminderIsNotABlock = false;
            else
                ++ConsecutiveStopBlocks;
            AppendMessage(AgentMessage.Host(HostMessage.StopFeedback, reason));
        }

        /// <summary>End Turn's step.</summary>
        internal void EndTurnFromGraph(bool success, string finalMessage, string error, ErrorCategory category) =>
            FinishTurn(success, success ? finalMessage : "", success ? "" : error,
                success ? ErrorCategory.None : category == ErrorCategory.None ? ErrorCategory.Unknown : category);

        /// <summary>
        /// Check Output's step: null when the reply passes on (it fits the agent's output schema, there is none, or the rewrites
        /// allowed are used up and the turn will report that); otherwise what to tell the model.
        /// </summary>
        internal string CheckStructuredOutput(string reply)
        {
            var output = Definition.Source.Output;
            if (output == null || string.IsNullOrEmpty(output.SchemaJson))
                return null;
            string json = JsonSchema.StripJsonFence(reply);
            var parsed = Json.Parse(json);
            string error = parsed == null ? "The reply is not JSON." : JsonSchema.Validate(parsed, Json.ParseObject(output.SchemaJson));
            if (error == null)
            {
                _turnStructuredOutput = json;
                return null;
            }
            if (output.MaxRetries > 0 && _structuredRetries >= output.MaxRetries)
            {
                _structuredOutputFailure = $"The reply still did not match the output schema after {_structuredRetries} rewrites: {error}";
                return null;
            }
            ++_structuredRetries;
            return $"Your reply must be JSON that matches the output schema: {error} Reply again with the JSON only.";
        }

        static string OutcomeName(TurnOutcome outcome) => outcome.ToString().ToLowerInvariant();

        void FinishTurn(bool success, string finalMessage, string error, ErrorCategory category, bool interrupted = false)
        {
            if (!TurnActive)
                return;
            _turnMessage = null;
            ActiveBatch = null;
            // A turn waits for the agents it started in the background before it ends (Check Before End); one that ends anyway
            // (it failed, or was stopped) stops them, and their reports are not kept.
            foreach (var child in _background.ToList())
                child.EndOnScheduler();
            _reports.Clear();
            _claims.Clear();
            _reminderIsNotABlock = false;
            var outcome = success ? TurnOutcome.Success : interrupted ? TurnOutcome.Interrupted :
                category == ErrorCategory.Cancelled ? TurnOutcome.Cancelled : TurnOutcome.Failed;
            string message = error ?? "";
            if (!success && category == ErrorCategory.None)
                category = ErrorCategory.Unknown;
            PersistConversation();
            var usage = _ownUsage.Clone();
            var end = new JObject { ["success"] = success, ["cancelled"] = interrupted };
            if (!string.IsNullOrEmpty(finalMessage))
                end["final_message"] = finalMessage;
            if (!string.IsNullOrEmpty(error))
                end["error"] = error;
            end["usage"] = UsageJson(usage);
            Transcript("run_end", end);
            Record("turn_end", new JObject { ["outcome"] = OutcomeName(outcome) });
            if (success && _structuredOutputFailure.Length > 0)
            {
                outcome = TurnOutcome.Failed;
                category = ErrorCategory.ModelFormat;
                message = _structuredOutputFailure;
            }
            _lastResult = new TurnResult
            {
                Outcome = outcome,
                FinalMessage = finalMessage ?? "",
                Message = message,
                Category = outcome == TurnOutcome.Success ? ErrorCategory.None : category,
                Retryable = outcome != TurnOutcome.Success && RetryableCategories.Contains(category),
                StructuredOutput = outcome == TurnOutcome.Success ? _turnStructuredOutput : "",
                Usage = usage,
                SessionId = Id,
            };
            TurnActive = false;
            if (_state != SessionState.Ended)
                _state = _pendingSends > 0 ? SessionState.Running : SessionState.Idle;
            if (outcome == TurnOutcome.Failed)
                Emit(new SessionEvent { Kind = SessionEventKind.Error, Text = message, Category = _lastResult.Category });
            Emit(new SessionEvent { Kind = SessionEventKind.TurnEnded, Result = _lastResult, Text = success ? finalMessage : message });
            // A message that arrived while the model was only writing text starts the next turn. After an interrupt,
            // the interrupt starts it once the graph has stopped.
            if (!interrupted)
                StartQueuedTurn();
            SettleIdle();
        }

        void StartQueuedTurn()
        {
            if (TurnActive || _state == SessionState.Ended || _queue.Count == 0)
                return;
            // The next user message, with what the checks said before it.
            var next = new List<AgentMessage>();
            while (_queue.Count > 0)
            {
                var message = _queue[0];
                _queue.RemoveAt(0);
                next.Add(message);
                if (message.Kind != HostMessage.CheckContext)
                    break;
            }
            StartTurn(next);
        }

        void SettleIdle()
        {
            if (_state == SessionState.Running)
                return;
            var waiters = _idleWaiters;
            _idleWaiters = new List<TaskCompletionSource<TurnResult>>();
            foreach (var waiter in waiters)
                waiter.TrySetResult(_lastResult);
        }

        internal void InterruptOnScheduler(string reason)
        {
            if (!TurnActive)
                return;
            var batch = ActiveBatch;
            ActiveBatch = null;
            _turnCts.Cancel();
            // The subagents this turn started stop with it.
            foreach (var child in _children.ToList())
                child.EndOnScheduler();
            if (batch != null)
                for (int i = 0; i < batch.Calls.Count; ++i)
                {
                    var call = batch.Calls[i];
                    _conversation.Add(batch.Results[i] ?? Messages.ToolResult(call, NotExecuted));
                }
            AppendMessage(AgentMessage.Host(HostMessage.Interrupted, "[Request interrupted by user]"));
            StopGraph();
            FinishTurn(false, "", string.IsNullOrEmpty(reason) ? "Interrupted by the user." : reason, ErrorCategory.Cancelled, true);
            StartQueuedTurn();
        }

        internal void EndOnScheduler()
        {
            if (_state == SessionState.Ended)
                return;
            _queue.Clear();
            InterruptOnScheduler("The session ended.");
            StopGraph();
            foreach (var child in _children.Concat(_held).ToList())
                child.EndOnScheduler();
            _held.Clear();
            var link = Parent?._links.FirstOrDefault(l => l.Id == Id);
            if (link != null)
            {
                link.Ended = true;
                Parent.Record("subagent_end", new JObject { ["subagent_session_id"] = Id });
            }
            _state = SessionState.Ended;
            ReleaseSlot();
            Record("session_end", new JObject());
            Emit(new SessionEvent { Kind = SessionEventKind.SessionEnded });
            SettleIdle();
        }

        // ---- The conversation and its records ----

        internal void AppendMessage(AgentMessage message)
        {
            var entry = new JObject { ["role"] = MessageNames.Role(message.Role) };
            if (message.Kind != HostMessage.None)
                entry["kind"] = MessageNames.Host(message.Kind);
            entry["text"] = Messages.TextOf(message);
            Transcript(MessageNames.Role(message.Role), entry);
            _conversation.Add(message);
        }

        string Timestamp() => (Options.Now?.Invoke() ?? DateTime.UtcNow).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);

        string NewId()
        {
            string id = Options.NewId?.Invoke();
            return string.IsNullOrEmpty(id) ? Guid.NewGuid().ToString("N").Substring(0, 12) : id;
        }

        /// <summary>One record of the session's stream: to the sink, and (all but the transcript's event.* ones) to the store.</summary>
        internal void Record(string type, JObject fields)
        {
            // The header comes before anything else the session writes.
            if (!_headerWritten && type != "session")
            {
                _headerWritten = true;
                Record("session", new JObject { ["version"] = SessionFormatVersion, ["agent"] = Definition.Name, ["created"] = Timestamp() });
            }
            var record = new JObject { ["type"] = type, ["session_id"] = Id, ["timestamp"] = Timestamp() };
            foreach (var field in fields.Properties())
                record[field.Name] = field.Value;
            try
            {
                Options.Sink?.Invoke(record);
            }
            catch (Exception e)
            {
                AgentLog.Warning($"Could not send a {type} record of {Id}: {e.Message}");
            }
            try
            {
                if (!type.StartsWith("event.", StringComparison.Ordinal))
                    Options.Store?.Append(Id, record);
            }
            catch (Exception e)
            {
                AgentLog.Warning($"Could not store a {type} record of {Id}: {e.Message}");
            }
        }

        /// <summary>A message as a record keeps it; with a store, its images go to the store (once each) and the record names them.</summary>
        JObject MessageRecord(AgentMessage message, bool keepImages = true) =>
            MessageJson.ToJson(message, part =>
            {
                if (!string.IsNullOrEmpty(part.ArtifactId))
                    return part.ArtifactId;
                if (Options.Store == null || !keepImages)
                    return null;
                string id = "img-" + NewImageId();
                try
                {
                    Options.Store.PutImage(Id, id, part.Bytes, part.MimeType);
                }
                catch (Exception e)
                {
                    AgentLog.Warning($"Could not store an image of {Id}: {e.Message}");
                }
                part.ArtifactId = id;
                return id;
            });

        static string NewImageId() => Guid.NewGuid().ToString("N").Substring(0, 12);

        /// <summary>
        /// A call's result as soon as it is there, before it joins the conversation with the rest of the reply's: a turn the process
        /// stops during comes back with the results that were in. The reply goes on record first.
        /// </summary>
        internal void RecordToolResult(AgentMessage message)
        {
            if (Options.Store == null)
                return;
            PersistConversation();
            Record("tool_result", new JObject { ["message"] = MessageRecord(message) });
        }

        /// <summary>A long tool result kept as a session file (outputs/&lt;call&gt;.txt), on record so that a resumed session has it too.</summary>
        internal void KeepOutput(string path, string content)
        {
            SavedOutputsInternal[path] = content;
            if (Options.Store != null)
                Record("saved_output", new JObject { ["path"] = path, ["content"] = content });
        }

        /// <summary>What happened, for whoever reads the session later: the model's replies as returned, each tool result whole.</summary>
        internal void Transcript(string type, JObject entry)
        {
            var fields = new JObject { ["agent"] = Definition.Name };
            foreach (var field in entry.Properties())
                fields[field.Name] = field.Value;
            Record("event." + type, fields);
        }

        /// <summary>Writes the messages not yet on record; a rewritten history goes out whole, as a snapshot.</summary>
        internal void PersistConversation()
        {
            if (ConversationRewritten || _conversation.Count < _persistedCount)
            {
                Record("snapshot", new JObject { ["anchor"] = AnchorCount, ["messages"] = new JArray(_conversation.Select(m => MessageRecord(m))) });
                _persistedAnchor = AnchorCount;
            }
            else
            {
                for (int i = _persistedCount; i < _conversation.Count; ++i)
                    Record("message", new JObject { ["message"] = MessageRecord(_conversation[i]) });
                if (AnchorCount != _persistedAnchor)
                {
                    _persistedAnchor = AnchorCount;
                    Record("anchor", new JObject { ["count"] = AnchorCount });
                }
            }
            _persistedCount = _conversation.Count;
            ConversationRewritten = false;
        }

        /// <summary>The exchanges a compaction or a clearing replaced, kept on record.</summary>
        internal void Archive(IEnumerable<AgentMessage> messages) =>
            Record("archive", new JObject { ["messages"] = new JArray(messages.Select(m => MessageRecord(m, false))) });

        internal void SetConversation(List<AgentMessage> messages)
        {
            _conversation = messages;
            ConversationRewritten = true;
        }

        static JObject UsageJson(AgentUsage usage) => new JObject
        {
            ["input_tokens"] = usage.Input,
            ["cached_input_tokens"] = usage.CachedInput,
            ["output_tokens"] = usage.Output,
            ["model_calls"] = usage.ModelCalls,
        };

        /// <summary>One model call's tokens: counted, and used to calibrate the size estimate of the next prompt.</summary>
        internal void AccountUsage(ModelUsage modelUsage)
        {
            var usage = AgentUsage.Of(modelUsage);
            _ownUsage.Add(usage);
            if (usage.Input > 0 && LastPromptWeight > 0)
                ObservedTokensPerWeight = (double)usage.Input / LastPromptWeight;
            if (usage.Input > 0 || usage.Output > 0)
                Record("usage", new JObject
                {
                    ["model"] = Model.Config?.Name ?? "",
                    ["input_tokens"] = usage.Input,
                    ["cached_input_tokens"] = usage.CachedInput,
                    ["output_tokens"] = usage.Output,
                    ["total_tokens"] = usage.Input + usage.Output,
                    ["model_calls"] = usage.ModelCalls,
                });
            Emit(new SessionEvent { Kind = SessionEventKind.Usage, Usage = usage, TotalUsage = Usage });
        }

        internal void Emit(SessionEvent e)
        {
            e.SessionId = Id;
            e.Agent = Definition.Name;
            var handlers = Event;
            if (handlers == null)
                return;
            foreach (Action<SessionEvent> handler in handlers.GetInvocationList())
                try
                {
                    handler(e);
                }
                catch (Exception error)
                {
                    AgentLog.Error($"A listener of {Id} failed on {e.Kind}: {error.Message}");
                }
        }

        /// <summary>Raises an event from a model's worker thread, on the session's own, while the turn is still the same.</summary>
        internal void EmitLater(int turn, SessionEvent e) => _scheduler.Post(() =>
        {
            if (!Stale(turn))
                Emit(e);
        });

        // ---- Tools ----

        public IReadOnlyList<ITool> Tools => Definition.Tools;

        /// <summary>The tools as a request offers them.</summary>
        internal List<ModelTool> ToolModels()
        {
            var tools = Definition.Tools.Select(t => t.Spec.ToModelTool()).ToList();
            return (Host.ShapeTools(tools) ?? tools).ToList();
        }

        /// <summary>The longest result of this tool that goes to the model whole; 0 no limit.</summary>
        internal int ToolOutputLimit(string toolName)
        {
            var tool = Definition.FindTool(toolName);
            return tool == null ? 0 : Definition.Source.ToolOutput.LimitFor(tool.Spec);
        }

        public string ReadSavedOutput(string path) => path != null && SavedOutputsInternal.TryGetValue(path, out var text) ? text : null;

        internal Dictionary<string, string> SavedOutputs() => new Dictionary<string, string>(SavedOutputsInternal);

        // ---- Tasks ----

        public AgentTask AddTask(string subject, string description)
        {
            var task = new AgentTask { Id = (_nextTaskId++).ToString(CultureInfo.InvariantCulture), Subject = subject ?? "", Description = description ?? "" };
            _tasks.Add(task);
            NotifyTasksChanged();
            return task;
        }

        public AgentTask FindTask(string id) => _tasks.FirstOrDefault(t => t.Id == id);

        public void NotifyTasksChanged()
        {
            Record("tasks", new JObject { ["tasks"] = new JArray(_tasks.Select(BuiltInTools.TaskToJson)), ["next_id"] = _nextTaskId });
            Emit(new SessionEvent { Kind = SessionEventKind.TasksChanged, Tasks = Tasks });
        }

        // ---- Skills ----

        public Skill FindSkill(string name) => Definition.Skills.FirstOrDefault(s => s.Name == name);

        /// <summary>The skill's instructions, each "!{key}" replaced by what the host says it is now; an unknown key stays as written.</summary>
        public string LoadSkillInstructions(Skill skill)
        {
            string text = (skill.Markdown ?? "").Trim();
            for (int cursor = 0;;)
            {
                int start = text.IndexOf("!{", cursor, StringComparison.Ordinal);
                int end = start < 0 ? -1 : text.IndexOf('}', start + 2);
                if (end < 0)
                    break;
                string value = Host.SkillValue(skill.Name, text.Substring(start + 2, end - start - 2));
                if (value == null)
                {
                    cursor = end + 1;
                    continue;
                }
                text = text.Substring(0, start) + value + text.Substring(end + 1);
                cursor = start + value.Length;
            }
            return text;
        }

        public void NoteSkillInvoked(string name)
        {
            _invokedSkills.Remove(name);
            _invokedSkills.Add(name);
            Record("skill", new JObject { ["name"] = name });
        }

        /// <summary>A skill's file at skills/&lt;skill&gt;/&lt;path&gt;: its text; null when the path is not one (error set when the skill has no such file).</summary>
        internal string ReadSkillResource(string path, out string error)
        {
            error = null;
            if (path == null || !path.StartsWith("skills/", StringComparison.Ordinal))
                return null;
            string rest = path.Substring(7);
            int cut = rest.IndexOf('/');
            var skill = cut < 0 ? null : FindSkill(rest.Substring(0, cut));
            if (skill == null)
                return null;
            string file = rest.Substring(cut + 1);
            var resource = skill.Resources.FirstOrDefault(r => r.Path == file);
            if (resource == null)
                error = $"Skill {skill.Name} has no file {file}.";
            return resource?.Text;
        }

        // ---- What opens the conversation, and what comes back after a compaction ----

        string StartInstructions()
        {
            var parts = new List<string>();
            foreach (string name in Definition.Source.WorkspaceInstructions ?? new List<string>())
            {
                string text = Files?.ReadText(name);
                if (!string.IsNullOrWhiteSpace(text))
                    parts.Add($"Contents of {name} (instructions of the workspace):\n\n{text.TrimEnd()}");
            }
            return string.Join("\n\n", parts);
        }

        /// <summary>
        /// After a summary replaced the history: the files read or edited last (the most recent first), the task list, the skills
        /// loaded so far and the workspace's instructions. What was read before the summary has to be read again, except the
        /// files given back here.
        /// </summary>
        internal string RestoredContext(IReadOnlyList<AgentMessage> history)
        {
            var policy = Definition.Source.Context;
            string text = Host.RestoredContext(history) ?? "";
            var used = FileTracker.RecentlyUsed;
            FileTracker.ForgetSeen();
            for (int index = used.Count - 1, shown = 0; Files != null && index >= 0 && shown < policy.MaxRestoredFiles; --index)
            {
                string path = used[index];
                string content = Files.ReadText(path);
                // A file that is gone takes no place among them.
                if (content == null)
                    continue;
                ++shown;
                bool edited = FileTracker.WasEdited(path);
                string did = edited ? "edited" : "read";
                if (policy.MaxRestoredFileTokens > 0 && content.Length / 4 > policy.MaxRestoredFileTokens)
                {
                    text += $"\n\nYou {did} {path} recently; it is too long to repeat here, so read it {(edited ? "before changing it" : "again if you need it")}.";
                    continue;
                }
                FileTracker.NoteRead(path, BuiltInTools.VersionOf(content));
                text += $"\n\nYou {did} {path} recently; it now reads:\n{content}";
            }
            if (_tasks.Count > 0)
                text += $"\n\nYour task list: {Json.Write(new JArray(_tasks.Select(BuiltInTools.TaskToJson)))}";
            // The skills loaded so far come back, the most recent first, up to 5000 tokens each and 25000 in all.
            const int perSkillTokens = 5000, totalTokens = 25000;
            for (int index = _invokedSkills.Count - 1, spent = 0; index >= 0 && spent < totalTokens; --index)
            {
                var skill = FindSkill(_invokedSkills[index]);
                if (skill == null)
                    continue;
                string instructions = LoadSkillInstructions(skill);
                int tokens = Math.Min(Math.Min((instructions.Length + 3) / 4, perSkillTokens), totalTokens - spent);
                bool cut = tokens * 4 < instructions.Length;
                text += $"\n\nThe skill {skill.Name}, which you loaded earlier:\n{(cut ? instructions.Substring(0, tokens * 4) : instructions)}" +
                        (cut ? "\n[cut short: load the skill again for the rest]" : "");
                spent += tokens;
            }
            string start = StartInstructions();
            if (start.Length > 0)
                text += $"\n\n{start}";
            return text;
        }

        // ---- Subagents ----

        AgentSession Root()
        {
            var session = this;
            while (session.Parent != null)
                session = session.Parent;
            return session;
        }

        /// <summary>Starts a fresh session from one of the definition's subagents; it knows only what it is sent. Null with why when it cannot.</summary>
        internal AgentSession StartSubagent(string name, string toolCallId, string description, out string error)
        {
            error = null;
            var definition = Definition.Subagents.FirstOrDefault(s => s.Name == name);
            if (definition == null)
            {
                error = $"There is no agent {name}.";
                return null;
            }
            var root = Root();
            int maxDepth = root.Definition.Source.MaxSubagentDepth;
            if (Depth >= maxDepth)
            {
                error = $"Subagents may not nest more than {maxDepth} deep.";
                return null;
            }
            if (root._runningSubagents >= root.Definition.Source.MaxConcurrentSubagents)
            {
                error = $"{root._runningSubagents} subagents are already running; wait for one to finish.";
                return null;
            }
            // At the deepest level an agent is not offered the Agent tool. The host's tools are the same providers: the subagent
            // works on the same live resources, with only the tools its own definition names.
            var compiled = DefinitionCompiler.Compile(definition, Options.ToolProviders, Depth + 1 < maxDepth, Options.ContentRoot);
            var options = Options.Clone();
            options.SessionId = $"{Id}.agent-{NewId()}";
            var child = new AgentSession(compiled, options, ModelFor(definition, Options, Model), _scheduler, this, name, description);
            child._holdsSlot = true;
            ++root._runningSubagents;
            _children.Add(child);
            _links.Add(new SubagentLink { Id = child.Id, Agent = name, Description = description ?? "" });
            var link = new JObject
            {
                ["parent_session_id"] = Id, ["subagent_session_id"] = child.Id, ["tool_call_id"] = toolCallId, ["agent"] = name,
            };
            if (!string.IsNullOrEmpty(description))
                link["description"] = description;
            child.Record("parent", (JObject)link.DeepClone());
            Record("subagent", link);
            Emit(new SessionEvent
            {
                Kind = SessionEventKind.SubagentStarted, Subagent = child, SubagentSessionId = child.Id, ToolCallId = toolCallId, Text = name,
            });
            return child;
        }

        // ---- Subagents in the background ----

        /// <summary>Runs work on the session's worker without waiting for it.</summary>
        internal void Forget(Func<Task> work) => _scheduler.Forget(work);

        /// <summary>Whether the turn has background agents still at work, or reports of theirs not yet joined.</summary>
        internal bool AwaitsBackgroundAgents => _background.Count > 0 || _reports.Count > 0;

        internal int BackgroundAgentsRunning => _background.Count;

        internal void BackgroundStarted(AgentSession child) => _background.Add(child);

        /// <summary>A background agent is done: its report waits to be joined (at once when the turn waits for it).</summary>
        internal void BackgroundReported(AgentSession child, AgentMessage report)
        {
            if (!_background.Remove(child))
                return;
            foreach (var path in Root()._claims.Where(c => c.Value == child).Select(c => c.Key).ToList())
                Root()._claims.Remove(path);
            if (!TurnActive || _state == SessionState.Ended)
                return;
            _reports.Add(report);
            Record("agent_report", new JObject { ["subagent_session_id"] = child.Id });
            var waiter = _reportWaiter;
            _reportWaiter = null;
            waiter?.TrySetResult(true);
        }

        /// <summary>
        /// Check Before End: true once a background agent's report is there to join; false when none is at work, or the run stops.
        /// </summary>
        internal Task<bool> WaitForAgentReport(CancellationToken cancellation)
        {
            if (_reports.Count > 0)
                return Task.FromResult(true);
            if (_background.Count == 0)
                return Task.FromResult(false);
            var waiting = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _reportWaiter = waiting;
            cancellation.Register(() => waiting.TrySetResult(false));
            return waiting.Task;
        }

        /// <summary>The agent started in the background this session works for (itself, or the one it was started by); null for none.</summary>
        AgentSession BackgroundOwner()
        {
            var root = Root();
            for (var session = this; session != null; session = session.Parent)
                if (root._background.Contains(session))
                    return session;
            return null;
        }

        /// <summary>
        /// Before this session writes a file of the workspace: why it may not, when an agent started in the background has written that
        /// file while at work and has not reported yet (it is that agent's until then); null when it may. A background agent's own write
        /// makes the file its own.
        /// </summary>
        internal string ClaimForWrite(string path)
        {
            var root = Root();
            var owner = BackgroundOwner();
            if (root._claims.TryGetValue(path, out var holder) && holder != owner && root._background.Contains(holder))
                return $"{path} is being written by the agent started in the background as \"{holder.SubagentDescription}\" (agent_id {holder.Id}), " +
                       "which has not reported yet: the file is its own until its report comes. Leave it until then, or make the change in a " +
                       "file of your own and fit the two together once its report is in.";
            if (owner != null)
                root._claims[path] = owner;
            return null;
        }

        /// <summary>The background agents' reports join the conversation; how many.</summary>
        internal int JoinReports()
        {
            var reports = _reports;
            _reports = new List<AgentMessage>();
            foreach (var report in reports)
            {
                Transcript("user", new JObject { ["role"] = MessageNames.Role(report.Role), ["text"] = Messages.TextOf(report) });
                _conversation.Add(report);
            }
            return reports.Count;
        }

        /// <summary>After waiting at the end for a report: the reminder that says why the turn goes on, not counted as a check's block.</summary>
        internal string ReportReminder()
        {
            _reminderIsNotABlock = true;
            int left = _background.Count;
            return left == 0
                ? "Every agent you started in the background has now reported (above). Go on from their reports; the turn ends when you are done."
                : $"An agent you started in the background has reported (above); {left} still at work. Go on with what you can do now; your turn does " +
                  "not end before every one of them has reported, and their reports come to you as they finish.";
        }

        /// <summary>A subagent this session started, by its session id or the description it was started with.</summary>
        internal AgentSession FindSubagent(string to, out string error)
        {
            error = null;
            var live = _children.Concat(_held.Where(h => !_children.Contains(h))).Where(s => s._state != SessionState.Ended).ToList();
            var byId = live.FirstOrDefault(s => s.Id == to);
            if (byId != null)
                return byId;
            var named = live.Where(s => s.SubagentDescription == to).ToList();
            var links = _links.Where(l => l.Id == to || l.Description == to).ToList();
            if (named.Count > 1 || (named.Count == 0 && links.Count > 1))
            {
                error = $"More than one subagent was started as \"{to}\"; name one by its agent_id.";
                return null;
            }
            if (named.Count == 1)
                return named[0];
            error = links.Count == 1 ? $"The subagent {to} has ended; start a new one with Agent." : $"There is no subagent {to}.";
            return null;
        }

        /// <summary>A kept subagent takes a running slot again; why not, when it cannot.</summary>
        internal string Reactivate()
        {
            if (Parent == null || _state == SessionState.Ended)
                return $"The subagent {Id} has ended; start a new one with Agent.";
            if (_holdsSlot)
                return null;
            var root = Root();
            if (root._runningSubagents >= root.Definition.Source.MaxConcurrentSubagents)
                return $"{root._runningSubagents} subagents are already running; wait for one to finish.";
            _holdsSlot = true;
            ++root._runningSubagents;
            if (!Parent._children.Contains(this))
                Parent._children.Add(this);
            return null;
        }

        /// <summary>A subagent's turn is over: kept for SendMessage when its parent offers it, ended otherwise.</summary>
        internal void ParkOrEnd()
        {
            var parent = Parent;
            if (_state == SessionState.Ended)
                return;
            if (parent == null || Definition.Source.OneShot || parent.Definition.FindTool("SendMessage") == null)
            {
                EndOnScheduler();
                return;
            }
            ReleaseSlot();
            parent._held.Remove(this);
            parent._held.Add(this);
            // Past the parent's limit the oldest kept one ends.
            var kept = parent._held.Where(s => !s._holdsSlot && s._state != SessionState.Ended).ToList();
            for (int i = 0; i + parent.Definition.Source.MaxParkedSubagents < kept.Count; ++i)
                kept[i].EndOnScheduler();
            parent._held = parent._held.Where(s => s._state != SessionState.Ended).ToList();
        }

        void ReleaseSlot()
        {
            var parent = Parent;
            if (!_holdsSlot || parent == null)
                return;
            _holdsSlot = false;
            --parent.Root()._runningSubagents;
            parent._children.Remove(this);
            parent.AddSubagentUsage(this);
            parent.Emit(new SessionEvent
            {
                Kind = SessionEventKind.SubagentFinished, Subagent = this, SubagentSessionId = Id, Text = SubagentName, Result = _lastResult,
            });
        }

        /// <summary>A subagent kept for SendMessage finishes again later: each time, what it spent since the last.</summary>
        void AddSubagentUsage(AgentSession child)
        {
            var total = child.Usage;
            var spent = total.Minus(child._usageReported);
            child._usageReported = total;
            if (spent.IsEmpty)
                return;
            _subagentUsage.Add(spent);
            Record("subagent_usage", new JObject
            {
                ["agent"] = child.SubagentName,
                ["subagent_session_id"] = child.Id,
                ["input_tokens"] = spent.Input,
                ["cached_input_tokens"] = spent.CachedInput,
                ["output_tokens"] = spent.Output,
                ["total_tokens"] = spent.Input + spent.Output,
                ["model_calls"] = spent.ModelCalls,
            });
        }
    }
}
