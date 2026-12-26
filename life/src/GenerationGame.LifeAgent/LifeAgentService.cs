using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgentFramework.Core;
using AgentFramework.Model;
using GenerationGame.Text;

namespace GenerationGame.LifeAgent
{
    public sealed class LifeAgentOptions
    {
        /// <summary>The model, made when the agent's session is (the host builds it from ModelSettings, area Making).</summary>
        public Func<IModelProvider> Model;
        /// <summary>Assets/StreamingAssets/LifeAgent.</summary>
        public string ContentRoot;
        /// <summary>Where the agent's files are (life.lua, its notes): the file tools work here.</summary>
        public string ProjectFolder;
        /// <summary>The scene's life folder: where a saved life.lua goes and the people's character code is.</summary>
        public string LifeFolder;
        /// <summary>Where the conversation is kept (FileSessionStore), so a town opened again goes on with it; null starts anew.</summary>
        public string SessionsFolder;
        public ILifeScene Scene;
        /// <summary>"en" or "zh"; null follows the interface.</summary>
        public string Language;
        /// <summary>What else is so of this scene, in a sentence (its prompt has it at the end); "": nothing.</summary>
        public string Also = "";
        public string SessionId;
        public Func<string, ReasoningEffort?> ReasoningEffortFor;
        public long ModelInputLimit;
        public Action<Newtonsoft.Json.Linq.JObject> Sink;
        public Action<string> Log;
    }

    /// <summary>
    /// The residents' agent as one service (Docs/LivingWorld_Plan_20261128.md 8): its content, the live town, the agent's session with
    /// the three life tools and the file tools on the project folder. A request is whatever was said ("give this town people", "put a
    /// fishmonger here", a change to someone, a question), sent as it is; the agent writes the town's life code (life.lua) and saves it,
    /// and the host has the character agent make the people whose look is still to be made. It does not know the story, and only reads
    /// the scene. One request at a time.
    /// </summary>
    public sealed class LifeAgentService : IDisposable
    {
        sealed class LifeSessionHost : SessionHost
        {
            readonly LifeAgentService owner;

            public LifeSessionHost(LifeAgentService owner) => this.owner = owner;

            public override string Snapshot() =>
                $"The town has been saved {owner.Life.Saves} time(s) since it opened. life_info tells what it is; the project folder holds life.lua and your notes.";

            public override IReadOnlyList<AgentMessage> ShapeRequest(IReadOnlyList<AgentMessage> messages)
            {
                if (messages.Count == 0 || messages[0].Role != MessageRole.System || !messages[0].Content.StartsWith(owner.promptStart, StringComparison.Ordinal))
                    return messages;
                var shaped = messages.ToList();
                var system = shaped[0].Clone();
                system.Content = system.Content + "\n\n" + owner.LanguageLine();
                shaped[0] = system;
                return shaped;
            }
        }

        readonly LifeAgentOptions options;
        readonly FileSessionStore sessions;
        readonly ConcurrentQueue<SessionEvent> events = new ConcurrentQueue<SessionEvent>();
        readonly SemaphoreSlim turn = new SemaphoreSlim(1, 1);
        readonly string promptStart;
        AgentSession current;
        bool opened;

        public LifeAgentService(LifeAgentOptions options)
        {
            this.options = options ?? throw new ArgumentNullException(nameof(options));
            if (options.Model == null)
                throw new ArgumentException("The residents' agent needs a model (LifeAgentOptions.Model).");
            if (string.IsNullOrEmpty(options.ProjectFolder) || string.IsNullOrEmpty(options.LifeFolder))
                throw new ArgumentException("The residents' agent needs a project folder and the scene's life folder.");
            Content = LifeAgentContent.Load(options.ContentRoot);
            promptStart = Content.SystemPrompt.Trim();
            Directory.CreateDirectory(options.ProjectFolder);
            Project = new DiskProjectFiles(options.ProjectFolder);
            if (!string.IsNullOrEmpty(options.SessionsFolder))
                sessions = new FileSessionStore(options.SessionsFolder);
            Life = new LiveLife(Project, options.LifeFolder, options.Scene);
            Definition = LifeAgentDefinitions.Create(Content);
            current = NewSession(options.SessionId);
        }

        public LifeAgentContent Content { get; }
        public DiskProjectFiles Project { get; }
        public LiveLife Life { get; }
        public AgentDefinition Definition { get; }
        public AgentSession Session => current;

        /// <summary>Everything the session tells, on its worker threads; a listener must not throw.</summary>
        public event Action<SessionEvent> Event;

        public bool TryDequeueEvent(out SessionEvent e) => events.TryDequeue(out e);

        string LanguageLine() => (options.Also.Length > 0 ? options.Also + "\n\n" : "") + LifeAgentContent.LanguageLine(options.Language != null ? options.Language == "en" : GT.IsEnglish);

        /// <summary>The system prompt as the model gets it (the language line at the end).</summary>
        public string SystemPrompt
        {
            get
            {
                var system = current.Conversation.FirstOrDefault();
                return (system?.Role == MessageRole.System ? system.Content : "") + "\n\n" + LanguageLine();
            }
        }

        AgentSession NewSession(string sessionId)
        {
            var session = AgentSession.Create(Definition, new SessionOptions
            {
                Model = options.Model(),
                Files = Project,
                ToolProviders = new List<IToolProvider> { LifeTools.For(Life) },
                Store = sessions,
                Sink = options.Sink,
                SessionId = sessionId ?? "",
                ModelInputLimit = options.ModelInputLimit,
                ReasoningEffortFor = options.ReasoningEffortFor,
                Host = new LifeSessionHost(this),
                ContentRoot = Content.Root,
            });
            session.Event += Forward;
            return session;
        }

        void Forward(SessionEvent e)
        {
            events.Enqueue(e);
            try
            {
                Event?.Invoke(e);
            }
            catch (Exception error)
            {
                options.Log?.Invoke("A residents' agent event listener failed: " + error);
            }
        }

        /// <summary>
        /// Opens the town: CLAUDE.md into the project folder, life.lua from the scene when the project has none yet, and the
        /// conversation it was written in when there is a sessions folder and it reads.
        /// </summary>
        public async Task OpenAsync()
        {
            if (opened)
                return;
            opened = true;
            Project.WriteText("CLAUDE.md", Content.ClaudeMd, out _);
            Life.Start();
            // (None kept yet: this is its first, kept under that id from now on.)
            if (sessions != null && !string.IsNullOrEmpty(options.SessionId) && File.Exists(sessions.RecordsPath(options.SessionId)))
            {
                string resumed = await current.ResumeAsync(options.SessionId).ConfigureAwait(false);
                if (resumed != null)
                {
                    options.Log?.Invoke("The town's conversation starts again: " + resumed);
                    if (current.Id == options.SessionId)
                    {
                        current.Event -= Forward;
                        current = NewSession(null);
                    }
                }
            }
        }

        /// <summary>Gives the agent a request, in any words and as they are, and waits for its turn to end.</summary>
        public async Task<TurnResult> SubmitAsync(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
                throw new ArgumentException("A nonempty message is required.");
            await turn.WaitAsync().ConfigureAwait(false);
            try
            {
                await OpenAsync().ConfigureAwait(false);
                current.Send(AgentMessage.User(message));
                return await current.WhenIdleAsync().ConfigureAwait(false);
            }
            finally
            {
                turn.Release();
            }
        }

        public void Interrupt(string reason = "") => current.Interrupt(reason);

        public void Dispose()
        {
            try
            {
                current.Interrupt("closed");
            }
            catch (Exception)
            {
                // A session that never started has nothing to stop.
            }
            Life.Dispose();
            turn.Dispose();
        }
    }
}
