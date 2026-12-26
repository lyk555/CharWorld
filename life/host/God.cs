using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgentFramework.Core;
using AgentFramework.Model;
using GenerationGame.GodAgent;
using GenerationGame.LifeAgent;
using GenerationGame.ModelSettings;
using GenerationGame.Text;
using GenerationGame.WorldLife;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Settings = GenerationGame.ModelSettings.ModelSettings;

namespace CharWorld.Life
{
    /// <summary>
    /// The one the player talks to about a world that stands, as a process: life.exe &lt;folder&gt; --god [--budget USD]. It hands what is said to
    /// the builder and to the residents' agent, or does it with its own hands (GodAgentService). Told {"say": words, "pointed": the spot
    /// pointed at, for the god, "spot": the same for those it hands work to} and
    /// {"stop": true}, it tells what it does in the builder's lines (words, tool, spent, end). The builder and the living town are other
    /// processes, which main.mjs has: what it wants of them it says as {"k": "hand", "id": n, "to": "build" or "town", ...} and is told
    /// {"done": {"id": n, ...}}. The residents' agent runs in here.
    /// </summary>
    static class God
    {
        static readonly object Out = new object();
        static readonly ConcurrentDictionary<int, TaskCompletionSource<JObject>> Asked = new ConcurrentDictionary<int, TaskCompletionSource<JObject>>();
        static int _asks;

        static void Tell(JObject o)
        {
            lock (Out)
                Console.Out.WriteLine(o.ToString(Formatting.None));
        }

        static Task<JObject> Ask(string to, JObject what, out int id)
        {
            id = Interlocked.Increment(ref _asks);
            var answer = Asked[id] = new TaskCompletionSource<JObject>(TaskCreationOptions.RunContinuationsAsynchronously);
            what["k"] = "hand";
            what["id"] = id;
            what["to"] = to;
            Tell(what);
            return answer.Task;
        }

        // The words, and the spot that was pointed at with them as world.js counts (the god is told it as the residents' world does: Pointed).
        static string With(GodWork work) => string.Join("\n", new[] { work.Message() }.Concat(work.Said.Select(s => s.Carried as string ?? "").Where(p => p.Length > 0).Distinct()));

        static string With(GodSaid said) => said.Carried is string spot && spot.Length > 0 ? said.Text + "\n" + spot : said.Text;

        /// <summary>The builder, in its own process and its own conversation.</summary>
        sealed class Builder : IGodWorker
        {
            readonly Func<string, string> _about;
            readonly Func<double> _left;
            Task<GodWorkDone> _under;

            public Builder(Func<string, string> about, Func<double> left) => (_about, _left) = (about, left);

            public string Tool => "build";
            public string About => _about(Tool);

            static double[] Point(JToken h) => Frame.ToLife((double)h["x"], (double)h["y"], (double)h["z"]);

            async Task<GodWorkDone> Build(string say, CancellationToken cancellation)
            {
                double left = _left();
                var answer = Ask("build", new JObject { ["say"] = say, ["most"] = double.IsInfinity(left) ? 0 : Math.Max(.0001, left) }, out int id);
                using (cancellation.Register(() => Tell(new JObject { ["k"] = "hand", ["id"] = id, ["to"] = "build", ["stop"] = true })))
                {
                    var o = await answer.ConfigureAwait(false);
                    var done = new GodWorkDone { Ok = (bool?)o["ok"] == true, Stopped = cancellation.IsCancellationRequested, Reply = (string)o["reply"] ?? "", Problem = (string)o["error"] ?? "" };
                    JArray Told(string key) => new JArray((o[key] as JArray ?? new JArray()).Take(30).Select(h => (JToken)new JObject { ["name"] = h["name"], ["at"] = new JArray(Point(h).Select(v => (JToken)Math.Round(v, 1))) }));
                    var changed = new JObject();
                    if (Told("made") is var made && made.Count > 0)
                        changed["new"] = made;
                    if (Told("moved") is var moved && moved.Count > 0)
                        changed["moved"] = moved;
                    if (o["gone"] is JArray gone && gone.Count > 0)
                        changed["gone"] = gone;
                    done.Changed = changed.Count > 0 ? changed : null;
                    return done;
                }
            }

            public Task<GodWorkDone> WorkAsync(GodWork work, CancellationToken cancellation) =>
                _under = Build(With(work), cancellation);

            // (It goes into the turn the builder is at, and ends with it.)
            public Task<GodWorkDone> SayAsync(GodSaid said)
            {
                Tell(new JObject { ["k"] = "hand", ["id"] = 0, ["to"] = "build", ["more"] = With(said) });
                return _under;
            }
        }

        /// <summary>The residents' agent, on the world as it is built when it is asked.</summary>
        sealed class People : IGodWorker, IDisposable
        {
            readonly string _root, _folder;
            readonly Func<string, string> _about;
            readonly Purse _purse;
            readonly Func<double> _left;
            Ground _ground;
            DateTime _built;
            LifeAgentService _agent;

            public People(string root, string folder, Func<string, string> about, Purse purse, Func<double> left) => (_root, _folder, _about, _purse, _left) = (root, folder, about, purse, left);

            public string Tool => "residents";
            public string About => _about(Tool);

            /// <summary>The world as it is built now.</summary>
            public BuiltWorld World()
            {
                string file = Ground.Of(_folder);
                var at = File.GetLastWriteTimeUtc(file);
                if (_ground == null || at != _built)
                {
                    _agent?.Dispose();
                    _agent = null;
                    _ground?.Dispose();
                    _ground = new Ground(_root, file);
                    _built = at;
                    _world = new BuiltWorld(_ground);
                    LifeCode.World = _world.Lua();
                }
                return _world;
            }
            BuiltWorld _world;

            LifeAgentService Agent()
            {
                var built = World();
                if (_agent == null)
                {
                    _agent = Residents.Open(_root, _folder, built, _purse);
                    _agent.Event += e =>
                    {
                        if (e.Kind == SessionEventKind.AssistantMessage && e.Text.Trim().Length > 0)
                            Tell(new JObject { ["k"] = "words", ["t"] = _last = e.Text.Trim() });
                        else if (e.Kind == SessionEventKind.ThinkingDelta)
                            Tell(new JObject { ["k"] = "thinking", ["t"] = e.Text });
                        else if (e.Kind == SessionEventKind.ToolStarted)
                            Tell(new JObject { ["k"] = "tool", ["tool"] = "people" });
                        else if (e.Kind == SessionEventKind.ToolFinished && !e.Success)
                            Tell(new JObject { ["k"] = "note", ["t"] = "people: " + e.Summary });
                        else if (e.Kind == SessionEventKind.Usage && e.Usage != null)
                        {
                            _purse.Spent += _purse.Of(e.Usage);
                            Spent?.Invoke();
                        }
                    };
                }
                return _agent;
            }
            string _last = "";
            public Action Spent;

            async Task<GodWorkDone> Work(string words, CancellationToken cancellation)
            {
                var agent = Agent();
                _purse.Refill();
                _purse.Most = _left();
                _last = "";
                using (cancellation.Register(() => agent.Interrupt("the player stopped it")))
                {
                    var r = await agent.SubmitAsync(words).ConfigureAwait(false);
                    bool ok = r.Outcome == TurnOutcome.Success;
                    return new GodWorkDone { Ok = ok, Stopped = r.Outcome == TurnOutcome.Interrupted, Reply = _last, Problem = ok ? "" : r.Message ?? r.Outcome.ToString() };
                }
            }

            public Task<GodWorkDone> WorkAsync(GodWork work, CancellationToken cancellation) =>
                Work(With(work), cancellation);

            public Task<GodWorkDone> SayAsync(GodSaid said) => Work(With(said), CancellationToken.None);

            public void Dispose()
            {
                _agent?.Dispose();
                _ground?.Dispose();
            }
        }

        public static int Run(string root, string folder, double budget)
        {
            var model = Models.For(ModelArea.Scene, "god", 600, ReasoningEffort.Low, true);
            var making = Models.For(ModelArea.Making, "residents", 1200, ReasoningEffort.High, true);
            if (model == null || making == null)
            {
                Tell(new JObject { ["k"] = "end", ["ok"] = false, ["how"] = "Failed", ["t"] = "no model", ["seconds"] = 0, ["usd"] = 0 });
                return 1;
            }
            string named = Models.Relay.Length > 0 ? "relay" : Settings.GetModel().Trim().Length > 0 ? Settings.GetModel().Trim() : Settings.DefaultModel();
            var price = Purse.Price(root, named);
            Purse purse = new Purse(model, price, double.PositiveInfinity), theirs = new Purse(making, price, double.PositiveInfinity);
            double most = budget > 0 ? budget : double.PositiveInfinity, began = 0, built = 0;
            double Mine() => purse.Spent + theirs.Spent - began;
            double Left() => most - Mine() - built;
            string content = Path.Combine(root, "life", "content", "GodAgent"), life = Path.Combine(folder, "life"), world = "";
            string About(string tool) => File.ReadAllText(Path.Combine(content, tool + ".txt"), Encoding.UTF8).Replace("\r\n", "\n").Trim();
            using var people = new People(root, folder, About, theirs, Left);
            var usage = new AgentUsage();
            void Spent() => Tell(new JObject { ["k"] = "spent", ["usd"] = Math.Round(Mine(), 4) });
            people.Spent = Spent;
            bool fresh = true;
            var hands = new List<ITool>
            {
                new FunctionTool(new ToolSpec
                {
                    Name = "world", Description = About("world"), TimeoutSeconds = 240,
                    InputSchemaJson = "{\"type\":\"object\",\"properties\":{\"code\":{\"type\":\"string\",\"description\":\"Lua; print (or return) what you want to see.\"}},\"required\":[\"code\"],\"additionalProperties\":false}",
                }, async (args, context) =>
                {
                    var o = await Ask("town", new JObject { ["ask"] = new JObject { ["hands"] = new JObject { ["code"] = (string)args["code"] ?? "", ["fresh"] = fresh } } }, out _).WaitAsync(context.Cancellation).ConfigureAwait(false);
                    fresh = false;
                    var receipt = new JObject { ["printed"] = o["printed"] ?? "" };
                    if ((bool?)o["ok"] == true)
                        return ToolOutcome.Ok(receipt);
                    var failed = ToolOutcome.Fail((string)o["error"] ?? "it did not go");
                    failed.Result = receipt.ToString(Formatting.None);
                    return failed;
                }),
                new FunctionTool(new ToolSpec
                {
                    Name = "look", Description = About("look"), ReadOnly = true, ConcurrencySafe = true, TimeoutSeconds = 120, NeverSpill = true,
                    InputSchemaJson = "{\"type\":\"object\",\"properties\":{\"centre\":{\"type\":\"array\",\"items\":{\"type\":\"number\"},\"minItems\":2,\"maxItems\":2},\"size\":{\"type\":\"number\",\"minimum\":10,\"maximum\":1000}},\"additionalProperties\":false}",
                }, async (args, context) =>
                {
                    var o = await Ask("town", new JObject { ["ask"] = new JObject { ["map"] = new JObject { ["of"] = args } } }, out _).WaitAsync(context.Cancellation).ConfigureAwait(false);
                    if (o["request"] == null)
                        return ToolOutcome.Fail((string)o["error"] ?? "there is no look at it now");
                    try
                    {
                        var request = o["request"].ToObject<LifeMapRequest>();
                        var image = await new Scene(root, folder, null).MapAsync(request, context.Cancellation).ConfigureAwait(false);
                        var said = LiveLife.MapResult(request, image, (JObject)o["legend"]);
                        said["axes"] = "metres; the picture looks down from +x -y: +x goes to the lower right, +y to the upper right";
                        return ToolOutcome.Ok(said, new List<ContentPart> { ContentPart.MakeImageBytes(image.Bytes, image.MediaType) });
                    }
                    catch (Exception e) when (!(e is OperationCanceledException))
                    {
                        return ToolOutcome.Fail(e.Message);
                    }
                }),
            };
            using var god = new GodAgentService(new GodAgentOptions
            {
                Model = () => purse, ContentRoot = content, SessionsFolder = Path.Combine(life, "talk"), SessionId = "god", Language = Tongue.English ? "en" : "zh", ModelInputLimit = 200000,
                Workers = new IGodWorker[] { new Builder(About, Left), people }, Hands = hands, World = () => world,
                // Reading one message and handing it on takes little thought; off stays off.
                ReasoningEffortFor = _ => Models.Relay.Length == 0 && Settings.GetEffort(ModelArea.Scene) == ModelEffort.Off ? (ReasoningEffort?)null : ReasoningEffort.Low,
                Log = line => Tell(new JObject { ["k"] = "note", ["t"] = "god: " + line }),
            });
            god.Event += e =>
            {
                switch (e.Kind)
                {
                    case SessionEventKind.ThinkingDelta:
                        Tell(new JObject { ["k"] = "thinking", ["t"] = e.Text });
                        break;
                    case SessionEventKind.AssistantMessage:
                        if (e.Text.Trim().Length > 0)
                            Tell(new JObject { ["k"] = "words", ["t"] = e.Text.Trim() });
                        break;
                    case SessionEventKind.ToolStarted:
                        Tell(new JObject { ["k"] = "tool", ["tool"] = "god." + e.ToolName });
                        break;
                    case SessionEventKind.ToolFinished:
                        if (!e.Success)
                            Tell(new JObject { ["k"] = "note", ["t"] = $"god {e.ToolName}: {e.Summary}" });
                        Tell(new JObject { ["k"] = "thinking" });
                        break;
                    case SessionEventKind.Usage:
                        if (e.Usage != null)
                        {
                            purse.Spent += purse.Of(e.Usage);
                            usage.Add(e.Usage);
                            Spent();
                        }
                        break;
                }
            };
            Task turn = Task.CompletedTask;
            for (string line; (line = Console.In.ReadLine()) != null;)
            {
                JObject o;
                try
                {
                    o = JObject.Parse(line);
                }
                catch (JsonException)
                {
                    continue;
                }
                if (o["done"] is JObject done)
                {
                    built += (double?)done["usd"] ?? 0;
                    if (Asked.TryRemove((int)done["id"], out var waiting))
                        waiting.TrySetResult(done);
                }
                else if ((bool?)o["stop"] == true)
                    god.Interrupt("the player stopped it");
                else if ((string)o["say"] is string say && say.Trim().Length > 0)
                {
                    var said = new GodSaid { Text = say, Pointed = (string)o["pointed"] ?? "", Carried = (string)o["spot"] };
                    if (!turn.IsCompleted)
                    {
                        _ = god.SubmitAsync(said);
                        continue;
                    }
                    began = purse.Spent + theirs.Spent;
                    built = 0;
                    purse.Refill();
                    purse.Most = most;
                    fresh = true;
                    turn = Task.Run(async () =>
                    {
                        var watch = Stopwatch.StartNew();
                        TurnResult r;
                        try
                        {
                            world = (string)(await Ask("town", new JObject { ["ask"] = new JObject { ["news"] = new JObject() } }, out _).ConfigureAwait(false))["t"] ?? "";
                            r = await god.SubmitAsync(said).ConfigureAwait(false);
                            await god.WhenIdleAsync().ConfigureAwait(false);
                        }
                        catch (Exception e)
                        {
                            r = new TurnResult { Outcome = TurnOutcome.Failed, Message = e.Message };
                        }
                        bool ok = r.Outcome == TurnOutcome.Success;
                        Tell(new JObject
                        {
                            ["k"] = "end", ["ok"] = ok, ["how"] = r.Outcome.ToString(), ["t"] = ok ? "" : r.Message, ["seconds"] = Math.Round(watch.Elapsed.TotalSeconds, 1), ["usd"] = Math.Round(Mine(), 4),
                            ["input"] = usage.Input, ["cached"] = usage.CachedInput, ["output"] = usage.Output, ["calls"] = usage.ModelCalls,
                        });
                        usage = new AgentUsage();
                    });
                }
            }
            god.Interrupt("closed");
            turn.Wait(3000);
            return 0;
        }
    }
}
