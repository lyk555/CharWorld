using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AgentFramework.Model;
using Newtonsoft.Json.Linq;

namespace AgentFramework.Core
{
    /// <summary>What the application answers for a session; every member may be left as it is.</summary>
    public class SessionHost
    {
        /// <summary>The value of "!{key}" in a skill's instructions, at the moment the skill is loaded; null leaves it as written.</summary>
        public virtual string SkillValue(string skill, string key) => null;

        /// <summary>The state of the work in the application's own words, which opens the checkpoint a compaction writes.</summary>
        public virtual string Snapshot() => null;

        /// <summary>More to give back to the model after a compaction.</summary>
        public virtual string RestoredContext(IReadOnlyList<AgentMessage> history) => null;

        /// <summary>Changes what one request shows the model; the conversation itself stays as it is.</summary>
        public virtual IReadOnlyList<AgentMessage> ShapeRequest(IReadOnlyList<AgentMessage> messages) => messages;

        /// <summary>
        /// Changes which tools one request offers the model and how they read (a tool left out, a schema without an argument); the
        /// definition's tools stay as they are, and a call to one left out still reaches it.
        /// </summary>
        public virtual IReadOnlyList<ModelTool> ShapeTools(IReadOnlyList<ModelTool> tools) => tools;

        /// <summary>
        /// Awaited before each request to the model: between two steps of the agent (its tool results in, its next reply not asked for).
        /// The application may hold the agent here for a while (the machine is short of memory); an interruption meanwhile ends the turn
        /// once this completes, so the application completes it when it interrupts. Subagents are asked too.
        /// </summary>
        public virtual Task BeforeRequestAsync(AgentSession session) => Task.CompletedTask;
    }

    public sealed class SessionOptions
    {
        /// <summary>The model the agent runs on (required unless ResolveModel gives one for the definition's Model).</summary>
        public IModelProvider Model;
        /// <summary>The provider for a definition's Model reference (subagents may run on another); null falls back to Model.</summary>
        public Func<string, IModelProvider> ResolveModel;
        /// <summary>The player's thinking setting for a definition's ThinkingArea; null leaves the model config's.</summary>
        public Func<string, ReasoningEffort?> ReasoningEffortFor;
        /// <summary>The project folder the file tools work on.</summary>
        public IProjectFiles Files;
        /// <summary>The host's tools; a definition names which of them its agent has. Subagents share them (the host's live resources).</summary>
        public List<IToolProvider> ToolProviders = new List<IToolProvider>();
        /// <summary>Where the session is kept so that it can be resumed; subagents keep theirs in the same store under their own id.</summary>
        public ISessionStore Store;
        /// <summary>Every record, the transcript's event.* ones included; subagents write to the same sink under their own session_id.</summary>
        public Action<JObject> Sink;
        public string SessionId = "";
        /// <summary>The model's input capacity in tokens; 0 asks the model config (ContextWindowTokens).</summary>
        public long ModelInputLimit;
        public SessionHost Host;
        /// <summary>Node kinds for the graph, when it uses more than the framework's own (AgentNodes.Registry.With(...)).</summary>
        public NodeRegistry<AgentSession> Nodes;
        public CheckRegistry Checks;
        /// <summary>Asked before each call the definition allows; may refuse it (the permission hook; the mode is always dontAsk).</summary>
        public PermissionHook PermissionHook;
        public Action<TraceEvent> OnTrace;
        public Func<DateTime> Now;
        /// <summary>Twelve characters for a new session id or image id.</summary>
        public Func<string> NewId;
        /// <summary>Resolves a definition's relative SkillsFolder.</summary>
        public string ContentRoot = "";
        /// <summary>Where the agent's requests wait when the endpoint is at its limit: higher goes first.</summary>
        public int Priority;

        public SessionOptions Clone()
        {
            var copy = (SessionOptions)MemberwiseClone();
            copy.ToolProviders = new List<IToolProvider>(ToolProviders ?? new List<IToolProvider>());
            return copy;
        }
    }

    /// <summary>
    /// Where a session tree (a session and its subagents) runs: one piece at a time, on the thread pool. Everything the session
    /// does, its nodes, checks and tool calls start here, so its state needs no locks; waiting (a model, a tool on its own thread,
    /// a subagent) lets the others go on, which is how subagents and tools run at the same time.
    /// </summary>
    sealed class SessionScheduler
    {
        readonly TaskScheduler _scheduler = new ConcurrentExclusiveSchedulerPair(TaskScheduler.Default, 1).ExclusiveScheduler;

        public bool IsCurrent => TaskScheduler.Current == _scheduler;

        public Task<T> Run<T>(Func<Task<T>> work) =>
            Task.Factory.StartNew(work, CancellationToken.None, TaskCreationOptions.DenyChildAttach, _scheduler).Unwrap();

        public Task Run(Func<Task> work) =>
            Task.Factory.StartNew(work, CancellationToken.None, TaskCreationOptions.DenyChildAttach, _scheduler).Unwrap();

        public void Post(Action action) =>
            Task.Factory.StartNew(() =>
            {
                try
                {
                    action();
                }
                catch (Exception e)
                {
                    AgentLog.Error("A session step failed: " + e);
                }
            }, CancellationToken.None, TaskCreationOptions.DenyChildAttach, _scheduler);

        /// <summary>Starts work without waiting for it; what it throws is logged.</summary>
        public void Forget(Func<Task> work) =>
            Run(work).ContinueWith(t => AgentLog.Error("A session step failed: " + t.Exception), CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    /// <summary>
    /// A session's events, kept for a UI that takes them on its own thread (Unity's main thread, once a frame). Events come on
    /// the session's worker threads; this queues them in order. Dispose stops listening.
    /// </summary>
    public sealed class SessionEventQueue : IDisposable
    {
        readonly ConcurrentQueue<SessionEvent> _queue = new ConcurrentQueue<SessionEvent>();
        readonly AgentSession _session;
        readonly bool _withSubagents;

        /// <summary>withSubagents: the events of subagents the session starts are queued too (their SessionId tells them apart).</summary>
        public SessionEventQueue(AgentSession session, bool withSubagents = false)
        {
            _session = session;
            _withSubagents = withSubagents;
            session.Event += OnEvent;
        }

        void OnEvent(SessionEvent e)
        {
            _queue.Enqueue(e);
            if (_withSubagents && e.Kind == SessionEventKind.SubagentStarted && e.Subagent != null)
                e.Subagent.Event += OnEvent;
        }

        public bool TryDequeue(out SessionEvent e) => _queue.TryDequeue(out e);

        /// <summary>Moves every event waiting into the list; how many.</summary>
        public int Drain(List<SessionEvent> into)
        {
            int count = 0;
            while (_queue.TryDequeue(out var e))
            {
                into.Add(e);
                ++count;
            }
            return count;
        }

        public int Count => _queue.Count;

        public void Dispose() => _session.Event -= OnEvent;
    }
}
