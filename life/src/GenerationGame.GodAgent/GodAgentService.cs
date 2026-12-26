using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgentFramework.Core;
using AgentFramework.Model;
using GenerationGame.ModelSettings;
using GenerationGame.Text;
using Newtonsoft.Json.Linq;

namespace GenerationGame.GodAgent
{
    public sealed class GodAgentOptions
    {
        /// <summary>The model, made when the agent's session is.</summary>
        public Func<IModelProvider> Model;
        /// <summary>Assets/StreamingAssets/GodAgent (System.md: its words).</summary>
        public string ContentRoot;
        /// <summary>Where the conversation is kept (FileSessionStore), so a world opened again goes on with it; null starts anew.</summary>
        public string SessionsFolder;
        public string SessionId;
        /// <summary>The agents it hands work to.</summary>
        public IReadOnlyList<IGodWorker> Workers = new List<IGodWorker>();
        /// <summary>What it does with its own hands (the host's tools: the world looked at and acted on); it knows nothing more of them.</summary>
        public IReadOnlyList<ITool> Hands = new List<ITool>();
        /// <summary>What the world is now in a line (how much stands in it, how many live there), said with each of the player's messages; null: nothing.</summary>
        public Func<string> World;
        /// <summary>"en" or "zh"; null follows the interface.</summary>
        public string Language;
        public Func<string, ReasoningEffort?> ReasoningEffortFor;
        public long ModelInputLimit;
        public Action<JObject> Sink;
        public Action<string> Log;
    }

    /// <summary>
    /// The one the player talks to in god mode (Docs/GodChat_Plan_20261218.md 4): it reads what the player said and hands the work to the
    /// agents that do it, each in a conversation of its own that goes on (building; the residents). It does not retell: the player's
    /// words, what they selected and their pictures go to the agent as they are, and the god's agent only adds what that one cannot
    /// know. The agents' own words are shown to the player as they come, so for one piece of work it says nothing itself (a call marked
    /// last ends its turn with the agent's reply, with no second question to the model). What the player says while an agent works goes
    /// to that agent. It knows no scene, no town, no rules: only its workers, and the tools the host gives it for its own hands (the
    /// world looked at, acted on, its people made). One request at a time.
    /// </summary>
    public sealed class GodAgentService : IDisposable
    {
        /// <summary>The definition's name: whose events are the conversation's own (BuildFeed.Lead).</summary>
        public const string Name = "GodAgent";

        sealed class Host : SessionHost
        {
            readonly GodAgentService owner;

            public Host(GodAgentService owner) => this.owner = owner;

            public override string Snapshot() => owner.options.World?.Invoke() ?? "";

            public override IReadOnlyList<AgentMessage> ShapeRequest(IReadOnlyList<AgentMessage> messages)
            {
                if (messages.Count == 0 || messages[0].Role != MessageRole.System || !messages[0].Content.StartsWith(owner.promptStart, StringComparison.Ordinal))
                    return messages;
                var shaped = messages.ToList();
                var system = shaped[0].Clone();
                bool english = owner.options.Language != null ? owner.options.Language == "en" : GT.IsEnglish;
                system.Content = system.Content + "\n\n" + (!english ? "The player's language is Chinese." :
                    "This world is in English, whatever language the player writes in: every name and every sentence you put into it (people, places, news, things, creatures, forces, what somebody says) is in English, with names that fit its place and time, never pinyin. The Chinese in the examples only shows where words go. Answer the player in the language they write in.");
                shaped[0] = system;
                return shaped;
            }
        }

        // One of the agents, as this one sees it.
        sealed class Hand
        {
            public IGodWorker Worker;
            public readonly SemaphoreSlim Turn = new SemaphoreSlim(1, 1);
            /// <summary>How many of the request's words it has been given.</summary>
            public int Given;
            public bool Working;
            /// <summary>The work that words said meanwhile went into, and those words.</summary>
            public readonly List<Task<GodWorkDone>> More = new List<Task<GodWorkDone>>();
            public readonly List<string> Meanwhile = new List<string>();
        }

        readonly GodAgentOptions options;
        readonly FileSessionStore sessions;
        readonly string prompt, promptStart;
        readonly List<Hand> hands;
        readonly object gate = new object();
        // The words of the request under way, in order.
        readonly List<GodSaid> said = new List<GodSaid>();
        Task<TurnResult> request;
        string undone = "";
        AgentSession current;
        bool opened;

        public GodAgentService(GodAgentOptions options)
        {
            this.options = options ?? throw new ArgumentNullException(nameof(options));
            if (options.Model == null || options.Workers == null || options.Workers.Count == 0)
                throw new ArgumentException("The god's agent needs a model and agents to hand work to.");
            string file = Path.Combine(options.ContentRoot ?? "", "System.md");
            if (!File.Exists(file))
                throw new FileNotFoundException("The god's agent's content has no System.md.", file);
            prompt = File.ReadAllText(file, Encoding.UTF8).Replace("\r\n", "\n");
            promptStart = prompt.Trim();
            hands = options.Workers.Select(w => new Hand { Worker = w }).ToList();
            if (!string.IsNullOrEmpty(options.SessionsFolder))
                sessions = new FileSessionStore(options.SessionsFolder);
            Definition = Define();
            current = NewSession(options.SessionId);
        }

        public AgentDefinition Definition { get; }
        public AgentSession Session => current;

        /// <summary>Its own events (not the agents'), on worker threads; a listener must not throw.</summary>
        public event Action<SessionEvent> Event;

        AgentDefinition Define()
        {
            var definition = new AgentDefinition
            {
                Name = Name,
                SystemPrompt = prompt,
                ThinkingArea = ModelSettings.ModelSettings.AreaGroup(ModelArea.Scene),
                MaxOutputTokens = 16000,
                Tools = options.Workers.Select(w => w.Tool).Concat(options.Hands.Select(h => h.Spec.Name)).ToList(),
                ToolOrder = ToolOrder.ClaudeCode,
                Context = new ContextPolicy { Compaction = true, ContextTokenLimit = 200000 },
                BeforeEndBlockCap = 0,
                MaxSubagentDepth = 0,
                Graph = Templates.ClaudeCodeLoop(),
            };
            definition.Graph.Name = Name;
            return definition;
        }

        AgentSession NewSession(string sessionId)
        {
            var session = AgentSession.Create(Definition, new SessionOptions
            {
                Model = options.Model(),
                ToolProviders = new List<IToolProvider> { new ToolProvider(hands.Select(Tool).Concat(options.Hands)) },
                Store = sessions,
                Sink = options.Sink,
                SessionId = sessionId ?? "",
                ModelInputLimit = options.ModelInputLimit,
                ReasoningEffortFor = options.ReasoningEffortFor,
                Host = new Host(this),
                ContentRoot = options.ContentRoot,
            });
            session.Event += Forward;
            return session;
        }

        void Forward(SessionEvent e)
        {
            try
            {
                Event?.Invoke(e);
            }
            catch (Exception error)
            {
                options.Log?.Invoke("A god's agent event listener failed: " + error);
            }
        }

        // ---- handing work on ----

        const string WordsArgument = "words", LastArgument = "last";

        static readonly string Schema = new JObject
        {
            ["type"] = "object",
            ["properties"] = new JObject
            {
                [WordsArgument] = new JObject
                {
                    ["type"] = "string",
                    ["description"] = "What to add to the player's own words, which the agent gets as they are: which part is this agent's when they asked for " +
                                      "several things, what it cannot know (what another agent just did: names, places). Leave it out when the player's words say it all.",
                },
                [LastArgument] = new JObject
                {
                    ["type"] = "boolean",
                    ["description"] = "true when nothing is left to do after this: the agent's reply, which the player sees, ends your turn.",
                },
            },
            ["additionalProperties"] = false,
        }.ToString(Newtonsoft.Json.Formatting.None);

        // Two agents may work at the same time (two calls to one wait for each other); a piece of work takes as long as it takes.
        ITool Tool(Hand hand) => new FunctionTool(new ToolSpec
        {
            Name = hand.Worker.Tool, Description = hand.Worker.About, InputSchemaJson = Schema, ConcurrencySafe = true, TimeoutSeconds = 0, NeverSpill = true,
        }, (args, context) => HandOver(hand, ((string)args[WordsArgument] ?? "").Trim(), (bool?)args[LastArgument] == true, context.Cancellation));

        async Task<ToolOutcome> HandOver(Hand hand, string words, bool last, CancellationToken cancellation)
        {
            try
            {
                await hand.Turn.WaitAsync(cancellation).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return ToolOutcome.Stopped("The player stopped it.");
            }
            try
            {
                GodWork work;
                lock (gate)
                {
                    work = new GodWork { Said = said.Skip(hand.Given).ToList(), Words = words };
                    if (work.Said.Count == 0 && words.Length == 0)
                        return ToolOutcome.Fail($"{hand.Worker.Tool}: this agent has had the player's words already; say in \"words\" what it is to do now.");
                    hand.Given = said.Count;
                    hand.Working = true;
                    hand.More.Clear();
                    hand.Meanwhile.Clear();
                }
                var (done, meanwhile) = await Work(hand, work, cancellation).ConfigureAwait(false);
                if (done.Stopped)
                    return ToolOutcome.Stopped("The player stopped it.");
                var result = new JObject { ["reply"] = done.Reply };
                if (done.Changed != null)
                    result["changed"] = done.Changed;
                if (meanwhile.Count > 0)
                    result["said_meanwhile"] = new JArray(meanwhile);
                if (!done.Ok)
                    return new ToolOutcome
                    {
                        Success = false, Error = done.Problem.Length > 0 ? done.Problem : "the work did not end", Result = result.ToString(Newtonsoft.Json.Formatting.None),
                    };
                // (Something said meanwhile may be for another agent: the god's agent reads it before its turn ends.)
                return ToolOutcome.Ok(result, null, last && meanwhile.Count == 0 ? done.Reply : "");
            }
            catch (OperationCanceledException)
            {
                return ToolOutcome.Stopped("The player stopped it.");
            }
            catch (Exception e)
            {
                options.Log?.Invoke($"{hand.Worker.Tool}: {e}");
                return ToolOutcome.Fail($"{hand.Worker.Tool}: {e.Message}");
            }
            finally
            {
                hand.Turn.Release();
            }
        }

        // The work, and what the player said while it was done: that went into it, or started more as it ended; all of it done.
        async Task<(GodWorkDone Done, List<string> Meanwhile)> Work(Hand hand, GodWork work, CancellationToken cancellation)
        {
            try
            {
                var done = await hand.Worker.WorkAsync(work, cancellation).ConfigureAwait(false);
                for (int i = 0; ; ++i)
                {
                    Task<GodWorkDone> more;
                    lock (gate)
                    {
                        if (i >= hand.More.Count)
                        {
                            hand.Working = false;
                            return (done, hand.Meanwhile.ToList());
                        }
                        more = hand.More[i];
                    }
                    // (Its own reply comes last; what changed is the whole work's.)
                    var next = await more.ConfigureAwait(false);
                    next.Changed = done.Changed ?? next.Changed;
                    done = next;
                }
            }
            finally
            {
                lock (gate)
                    hand.Working = false;
            }
        }

        // ---- the player's words ----

        /// <summary>Takes the conversation up where it was left, when it was kept and reads.</summary>
        public async Task OpenAsync()
        {
            if (opened)
                return;
            opened = true;
            // (None kept yet: this is its first, kept under that id from now on.)
            if (sessions == null || string.IsNullOrEmpty(options.SessionId) || !File.Exists(sessions.RecordsPath(options.SessionId)))
                return;
            string problem = await current.ResumeAsync(options.SessionId).ConfigureAwait(false);
            if (problem == null)
                return;
            options.Log?.Invoke("The god's conversation starts again: " + problem);
            if (current.Id == options.SessionId)
            {
                current.Event -= Forward;
                current = NewSession(null);
            }
        }

        AgentMessage Message(GodSaid words, string before)
        {
            string world = options.World?.Invoke() ?? "";
            string text = before + words.Text + (words.Pointed.Length > 0 ? "\n" + words.Pointed : "") + (world.Length > 0 ? "\n" + world : "");
            var message = AgentMessage.User(text);
            if (words.Images.Count > 0)
            {
                message.ContentParts.Add(ContentPart.MakeText(text));
                message.ContentParts.AddRange(words.Images.Select(i => i.Clone()));
            }
            return message;
        }

        /// <summary>
        /// The player said something: a new request, which ends when all the work it asked for has; said while one is under way, it goes to
        /// the agent at work (or, when none is, joins the god's agent's turn), and ends with that request.
        /// </summary>
        public async Task<TurnResult> SubmitAsync(GodSaid words)
        {
            if (words == null || string.IsNullOrWhiteSpace(words.Text))
                throw new ArgumentException("A nonempty message is required.");
            await OpenAsync().ConfigureAwait(false);
            Task<TurnResult> mine;
            lock (gate)
            {
                if (request != null && !request.IsCompleted)
                {
                    said.Add(words);
                    var at = hands.FirstOrDefault(h => h.Working);
                    if (at != null)
                    {
                        at.Given = said.Count;
                        at.Meanwhile.Add(words.Text);
                        at.More.Add(Task.Run(() => at.Worker.SayAsync(words)));
                    }
                    else
                        current.Send(Message(words, ""));
                }
                else
                {
                    said.Clear();
                    said.Add(words);
                    foreach (var hand in hands)
                        hand.Given = 0;
                    var message = Message(words, undone);
                    undone = "";
                    current.Send(message);
                    request = current.WhenIdleAsync();
                }
                mine = request;
            }
            return await mine.ConfigureAwait(false);
        }

        /// <summary>The player took a request back (its words): said with their next message.</summary>
        public void Undone(string asked)
        {
            string words = asked.Length > 300 ? asked.Substring(0, 300) + "…" : asked;
            lock (gate)
                undone += $"(Before this message the player took back their request \"{words}\": the scene and the town's code are as they were before it; " +
                          "what had already happened in the world stays. Do not do it again unless asked.)\n\n";
        }

        /// <summary>Stops the turn and the agents at work for it.</summary>
        public void Interrupt(string reason = "") => current.Interrupt(reason);

        /// <summary>Waits for the request under way, and the agents at work for it, to end (after Interrupt).</summary>
        public async Task WhenIdleAsync()
        {
            Task<TurnResult> under;
            lock (gate)
                under = request;
            if (under == null)
                return;
            try
            {
                await under.ConfigureAwait(false);
            }
            catch (Exception)
            {
                // How it ended does not matter here.
            }
            foreach (var hand in hands)
            {
                await hand.Turn.WaitAsync().ConfigureAwait(false);
                hand.Turn.Release();
            }
        }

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
        }
    }
}
