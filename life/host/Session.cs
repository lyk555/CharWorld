using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgentFramework.Model;
using GenerationGame.ModelSettings;
using GenerationGame.WorldLife;
using GenerationGame.WorldMind;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CharWorld.Life
{
    /// <summary>
    /// A town living in a built world, for whoever shows it. All of the world's happens on the thread of Run.
    /// In the world's folder: life/life.lua (the town as its code makes it), life/state (as it is now: now.json, minds.json, and the last
    /// mornings' in auto-&lt;day&gt;), life/log (what happened, a day to a file), life/thoughts (what its people thought).
    /// </summary>
    sealed partial class Session : IDisposable
    {
        /// <summary>World seconds a second (walking takes as long as it takes: LifeWorld's pace), and how much faster while the player sleeps or waits.</summary>
        public const double Pace = 6, RestPace = 400;
        const ulong Seed = 1;
        const double DayBegins = 4;
        const int MorningsKept = 3;
        /// <summary>How long (the world's seconds) one stays before one is "there" and not passing by.</summary>
        const double Settled = 120;

        public readonly BuiltWorld Built;
        public readonly Bodies Bodies;
        public LifeWorld World { get; private set; }
        public string Problem { get; private set; } = "";
        readonly string _folder;
        readonly BlockingCollection<string> _in = new BlockingCollection<string>();
        readonly ConcurrentQueue<Action> _done = new ConcurrentQueue<Action>();
        readonly TextWriter _out;
        LifeTown _town;
        DateTime _codeRead;
        IModelProvider _people;
        MindAhead _ahead;
        MindLog _thoughts;
        readonly Elements _elements = new Elements();
        readonly Movers _movers;
        string _minds;
        int _deedsSeen, _morning;
        double _replanAt = double.PositiveInfinity, _passTo = double.NaN, _rate = 1;
        bool _running = true, _quit, _mindsOn, _was;
        // The player: where their feet are, the place that is, since when.
        double[] _me;
        string _place = "", _told = "";
        double _since;
        readonly CancellationTokenSource _stop = new CancellationTokenSource();
        Task _keeping = Task.CompletedTask;

        public Session(string folder, BuiltWorld built)
        {
            _folder = Path.Combine(folder, "life");
            Built = built;
            Bodies = new Bodies(built, Pace);
            _movers = new Movers(built);
            _out = TextWriter.Synchronized(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
            Models.Spent = o => Tell("cost", o);
        }

        string Code => Path.Combine(_folder, LifeCode.FileName);
        string StateFolder => Path.Combine(_folder, "state");
        string JournalFolder => Path.Combine(_folder, LifeJournal.FolderName);
        internal string CellsFolder => Path.Combine(_folder, "cells");
        string ThoughtsFolder => Path.Combine(_folder, "thoughts");

        void Tell(string what, JToken value) => _out.WriteLine(new JObject { [what] = value }.ToString(Formatting.None));
        static void Log(string line) => Console.Error.WriteLine(line);

        // ── the town ──

        internal LifeTown Read()
        {
            Problem = "";
            if (!File.Exists(Code))
            {
                Problem = "none";
                return null;
            }
            _codeRead = File.GetLastWriteTimeUtc(Code);
            var files = new List<(string, string)> { (LifeCode.FileName, File.ReadAllText(Code, Encoding.UTF8)) };
            string placed = Path.Combine(_folder, LifeCode.PlacedName);
            if (File.Exists(placed))
                files.Add((LifeCode.PlacedName, File.ReadAllText(placed, Encoding.UTF8)));
            var town = LifeCode.Evaluate(files, out string error);
            if (town == null && files.Count > 1)
                town = LifeCode.Evaluate(files.Take(1), out error);
            if (town == null)
            {
                Problem = error;
                return null;
            }
            town.Rules = LifeRules.Of(_folder);
            Built.Tell(town);
            return town;
        }

        /// <summary>The town from where it was left, or from its first morning.</summary>
        public void Open()
        {
            _town = Read();
            if (_town == null)
                return;
            string from = null;
            bool changes = false;
            var folders = new List<string> { StateFolder };
            if (Directory.Exists(StateFolder))
                folders.AddRange(Directory.GetDirectories(StateFolder, "auto-*").OrderByDescending(f => f, StringComparer.Ordinal));
            foreach (string folder in folders)
            {
                string file = Path.Combine(folder, "now.json");
                if (!File.Exists(file))
                    continue;
                try
                {
                    using (var reader = new StreamReader(file, Encoding.UTF8))
                        World = LifeWorld.LoadState(_town, reader, Built.Ways, Pace);
                    string minds = Path.Combine(folder, "minds.json");
                    _minds = File.Exists(minds) ? File.ReadAllText(minds, Encoding.UTF8) : null;
                    // (Before the code is taken: they still have the homes they had.)
                    var stood = Stands.Since(folder, Built, _town);
                    if (stood.Count > 0)
                    {
                        foreach (var s in stood.Take(20))
                            Log($"{s.How}: {s.Name}, seen from {s.Round.Count} spots");
                        World.StandsNow(stood);
                    }
                    foreach (string changed in World.TakeTown(_town))
                    {
                        Log("changed since: " + changed);
                        changes = true;
                    }
                    from = folder;
                    break;
                }
                catch (Exception e)
                {
                    Log($"{file} cannot be read: {e.Message}");
                    World = null;
                }
            }
            World ??= new LifeWorld(_town, Seed, DayBegins * LifeWorld.Hour, Built.Ways, Pace);
            SceneThings();
            GetDown();
            if (Built.Stand(World))
                _town.TakeFurniture(Built.Furniture());
            Physics(from, changes);
            _morning = Morning(World.Now);
            _deedsSeen = World.Deeds.Count;
            World.Happened += Happened;
            OpenJournal();
        }

        /// <summary>
        /// The town's heat, fire, rain and wind, in the cells of what is built (Cells): on from what was kept in a folder, or begun. When
        /// something was built or the town's places changed since, it goes on from there in the cells as they are now.
        /// </summary>
        void Physics(string from, bool changed)
        {
            Cells cells;
            try
            {
                cells = Cells.Of(Built, _town, CellsFolder);
            }
            catch (IOException e)
            {
                Log("the town has no heat and no weather in it: " + e.Message);
                return;
            }
            if (cells == null)
                return;
            var hearths = Hearths();
            (_housesCut, _cutting) = (Built.HousesDone(), null);
            string kept = from == null ? null : Path.Combine(from, "heat.bin");
            byte[] heat = kept != null && World.HadCells && File.Exists(kept) ? File.ReadAllBytes(kept) : null;
            var was = heat == null || World.CellsFrom == cells.Source ? cells : Cells.Kept(CellsFolder, World.CellsFrom, _town.Rules.Materials(null));
            bool went = World.UseCellsAgain((was ?? cells).Grid, hearths, heat == null || was == null ? null : new MemoryStream(heat), null, (was ?? cells).Parts);
            if (heat != null && !went)
                Log("the heat kept is of another time; it begins again");
            if (went && (changed || !ReferenceEquals(was, cells)))
                Refit(cells, hearths);
            if (cells.Took > 0)
                Log($"cut into {cells.Grid.Nx} x {cells.Grid.Ny} x {cells.Grid.Nz} cells, {cells.Parts.Parts.Count} parts, in {cells.Took:0.0} s");
        }

        // The houses of the residents' own that the cells were last cut with.
        string _housesCut = "", _cuttingFor = "";
        bool _housesTold;
        Task<Cells> _cutting;

        void Refit(Cells cells, List<LifeHearth> hearths)
        {
            _cutting = null;
            _housesCut = Built.HousesDone();
            var fit = World.BeginFit(cells.Grid, hearths, cells.Parts);
            LifeWorld.FitCells(fit);
            World.GoOnWithCells(fit);
        }

        static int Morning(double t) => LifeWorld.DayOf(t - DayBegins * LifeWorld.Hour);

        /// <summary>What does not fit between the town's code and the built world.</summary>
        public IEnumerable<string> Problems()
        {
            // (Those nobody wrote are not the writer's to mend.)
            foreach (var p in _town.Places.Where(p => p.Kind != BuiltWorld.UnwrittenKind))
            {
                if (p.Building.Length > 0 && !Built.Buildings.Contains(p.Building) && !p.Building.StartsWith(BuiltWorld.HousePrefix, StringComparison.Ordinal))
                    yield return $"{p.Id}: 没有叫「{p.Building}」的房子";
                if (Built.Ways.OnFloor(p.At, 3) == null)
                    yield return $"{p.Id}: 那儿站不了人";
                else if (Built.Ways.Way(_town.Places[0].At, p.At) == null)
                    yield return $"{p.Id}: 走不到";
            }
            foreach (var s in _town.Spots)
                if (Built.Ways.OnFloor(s.At, 2) == null)
                    yield return $"{s.Id}: 那儿站不了人";
        }

        // ── keeping ──

        // What stands in the world (Stands): the same as long as this runs.
        string _stands;

        void Keep(bool wait, bool morning = false)
        {
            if (World == null)
                return;
            var text = new StringWriter();
            var heat = new MemoryStream();
            World.SaveState(text, heat);
            string minds = _ahead != null ? _ahead.ShownMinds.State() : _minds;
            var days = LifeJournal.Due(World, JournalFolder);
            int day = LifeWorld.DayOf(World.Now);
            var journal = JournalToKeep();
            string stands = _stands ??= Stands.Text(Built);
            void Write()
            {
                try
                {
                    Directory.CreateDirectory(StateFolder);
                    // (The heat first: a state without its heat begins it again, a heat without its state is never read.)
                    string warm = Path.Combine(StateFolder, "heat.bin");
                    if (heat.Length > 0)
                    {
                        File.WriteAllBytes(warm + ".part", heat.ToArray());
                        File.Move(warm + ".part", warm, true);
                    }
                    Put(Path.Combine(StateFolder, "now.json"), text.ToString());
                    Put(Path.Combine(StateFolder, Stands.File), stands);
                    if (minds != null)
                        Put(Path.Combine(StateFolder, "minds.json"), minds);
                    LifeJournal.Write(JournalFolder, days);
                    journal();
                    if (!morning)
                        return;
                    string auto = Path.Combine(StateFolder, "auto-" + (day + 1).ToString("00000"));
                    Directory.CreateDirectory(auto);
                    foreach (string name in StateFiles)
                        if (File.Exists(Path.Combine(StateFolder, name)))
                            File.Copy(Path.Combine(StateFolder, name), Path.Combine(auto, name), true);
                    foreach (string old in Directory.GetDirectories(StateFolder, "auto-*").OrderByDescending(f => f, StringComparer.Ordinal).Skip(MorningsKept))
                        Directory.Delete(old, true);
                }
                catch (Exception e)
                {
                    Log("the town cannot be kept: " + e.Message);
                }
            }
            _keeping = _keeping.ContinueWith(_ => Write());
            if (wait)
                _keeping.Wait();
            _thoughts?.Append(ThoughtsFolder);
        }

        // Whole or not at all.
        static void Put(string file, string text)
        {
            File.WriteAllText(file + ".part", text, new UTF8Encoding(false));
            File.Move(file + ".part", file, true);
        }

        // ── the minds ──

        void Minds(bool on)
        {
            if (World == null || on == (_ahead != null))
                return;
            if (!on)
            {
                _minds = _ahead.ShownMinds.State();
                _ahead.Dispose();
                _ahead = null;
                World.WithoutMinds();
                return;
            }
            var model = Models.For(ModelArea.People, "people.mind", 120, ReasoningEffort.Low);
            if (model == null)
                return;
            _thoughts ??= MindLog.Newest(ThoughtsFolder, 2000);
            _ahead = new MindAhead(World, _minds, new ModelMind(model), _thoughts, World.Now, World.Now, new MindAheadOptions { Parallel = 12 });
            _ahead.Problem += p => Log("minds: " + p);
            _deedsSeen = World.Deeds.Count;
        }

        // ── what is told of it ──

        void Happened(LifeEvent e)
        {
            Note(e);
            // (What befell the player with an animal: said to them.)
            if (!_quiet && e.Kind == LifeEvent.Kinds.Beast && (e.Other == "bit" || e.Other == "beaten" || e.Other == "died") && e.Doing.Contains(LifeWorld.PlayerName))
                Tell("note", e.Doing.Replace(LifeWorld.PlayerName, "你"));
            if (!_quiet && e.Kind == LifeEvent.Kinds.Talk && e.Talk != null && e.Talk.Lines.Count > 0)
                Say(e.Talk);
        }

        void Say(LifeTalk talk) => Tell("talk", new JObject
        {
            ["a"] = talk.A, ["b"] = talk.B, ["kind"] = talk.Kind, ["at"] = Math.Round(talk.Time, 1),
            ["lines"] = new JArray(talk.Lines.Select(l => new JArray(l.Who, l.Text, Math.Round(talk.Time + l.At, 1), Math.Round(l.Seconds, 1)))),
        });

        readonly HashSet<string> _shown = new HashSet<string>(StringComparer.Ordinal);

        JObject Person(LifePerson p)
        {
            var kind = p.Kind.Length > 0 ? _town.Kind(p.Kind) : null;
            string dress = p.Dress.Length > 0 ? p.Dress : kind?.Dress ?? "";
            var o = new JObject { ["id"] = p.Id, ["name"] = p.Name, ["work"] = _town.Place(p.Work)?.Name ?? "", ["about"] = p.About.Length > 0 ? p.About : p.Who.Length > 0 ? p.Who : kind?.Who ?? "" };
            if (dress.Length > 0)
                o["dress"] = JToken.Parse(dress);
            if (World.StateOf(p.Id) is LifeState s && s.Stage >= 0)
                o["stage"] = s.Stage;
            return o;
        }

        void Show(double speed, bool all)
        {
            var world = World;
            if (all)
            {
                _shown.Clear();
                if (_town.Dressed.TryGetValue(LifeWorld.PlayerId, out string worn))
                    Tell("hero", JToken.Parse(worn));
                Tell("open", new JObject { ["title"] = Built.Title, ["pace"] = Pace, ["now"] = world.Now, ["minds"] = _ahead != null });
            }
            // (A house has gone up, or come down: the floor, the furniture, the ways are not what they were.)
            if (Built.Stand(world))
            {
                _town.TakeFurniture(Built.Furniture());
                Bodies.Look();
                // (One is done: it keeps the rain out and warm in, and burns, like any other.)
                _housesTold = true;
            }
            // (Cut beside the town, which goes on meanwhile: a big one takes a quarter of a minute.)
            if (_housesTold && _cutting == null)
            {
                _housesTold = false;
                if (World.HadCells && Built.HousesDone() is string done && done != _housesCut && Cells.ToCut(Built, _town, CellsFolder) is Func<Cells> cut)
                    (_cutting, _cuttingFor) = (Task.Run(cut), done);
            }
            if (_cutting != null && _cutting.IsCompleted)
            {
                var cut = _cutting;
                _cutting = null;
                _housesCut = _cuttingFor;
                if (cut.IsFaulted)
                    Log("the cells cannot be cut again: " + cut.Exception.GetBaseException().Message);
                else if (cut.Result != null)
                {
                    Refit(cut.Result, Hearths());
                    _housesCut = _cuttingFor;
                    _ahead?.Replan();
                }
            }
            _elements.Watch(world);
            if (all || _elementsTold.Elapsed.TotalSeconds > .25)
            {
                _elements.Tell(Tell, all);
                _elementsTold.Restart();
            }
            Bodies.Follow(world, world.Now, null);
            foreach (string id in Bodies.Gone)
            {
                _shown.Remove(id);
                Tell("gone", id);
            }
            Bodies.Gone.Clear();
            foreach (var b in Bodies.All)
            {
                if (_shown.Add(b.Id))
                    Tell("person", Person(b.State.Person));
                if (all || b.Told != b.Version)
                    Tell("body", Bodies.Tell(b));
            }
            _movers.Tell(Tell, world, all);
            Aboard(world, all);
            _wild.Tell(Tell, world, _me ?? _stood, all);
            if (!_quiet && !world.PlayerResting)
                _wild.Meet(world, Built, _me);
            if (!_quiet)
            {
                Near(all);
                Self(all);
                TellFresh();
            }
            if (all)
                foreach (var t in world.Talks.Where(t => t.Lines.Count > 0 && t.On(world.Now)).ToList())
                    Say(t);
            // The sky, when it has turned enough to be seen.
            var sky = world.SkyShown(world.Now);
            double season = world.SeasonShown(world.Now);
            var o = new JObject();
            if (sky is LifeSkyShown k)
                foreach (var (name, v) in new[] { ("cloud", k.Cloud), ("rain", k.Rain), ("wind", k.Wind), ("wet", k.Wet), ("lying", k.Lying) })
                    o[name] = Math.Round(v * 50) / 50;
            if (sky is LifeSkyShown w)
            {
                o["from"] = Math.Round(w.WindFrom / 5) * 5;
                o["snow"] = w.Snow;
            }
            if (!double.IsNaN(season))
                o["season"] = Math.Round(season, 2);
            // (The light stands at an hour while the clock goes on: the god's.)
            if (!double.IsNaN(_town.Rules.Time.LightAt))
                o["light"] = _town.Rules.Time.LightAt;
            string said = o.ToString(Formatting.None);
            if (all || said != _skySaid)
                Tell("sky", o);
            _skySaid = said;
            if (all || Math.Abs(speed - _speedSaid) > .01 || _clockSaid.Elapsed.TotalSeconds > (speed > 60 ? .3 : 2))
            {
                Tell("clock", new JArray(Math.Round(world.Now, 2), Math.Round(speed, 3), world.PlayerResting ? 1 : 0));
                _speedSaid = speed;
                _clockSaid.Restart();
            }
        }

        readonly Stopwatch _elementsTold = Stopwatch.StartNew();
        string _skySaid = "";
        double _speedSaid = -1;
        readonly Stopwatch _clockSaid = Stopwatch.StartNew();

        // ── the player ──

        /// <summary>The place somebody is at who stands there: a room's building's (the nearest of its places), or out of doors the nearest place within a few metres.</summary>
        string PlaceAt(double[] at)
        {
            var room = Built.RoomAt(at);
            string building = room?.Building ?? "";
            // (A shop with a home over it, both said to be at the building's middle: below it is the shop, above it the home.)
            bool above = room != null && room.Y > Built.RoomsOf(building).Min(r => r.Y) + 1.5;
            LifePlace best = null;
            double least = double.PositiveInfinity;
            foreach (var p in _town.Places)
            {
                if (building.Length > 0 ? p.Building != building || !p.Inside : p.Inside)
                    continue;
                double d = Math.Sqrt(Math.Pow(p.At[0] - at[0], 2) + Math.Pow(p.At[1] - at[1], 2)) + Math.Abs(p.At[2] - at[2]) * 2 + (building.Length > 0 && p.Kind == "home" != above ? 1 : 0);
                if (d < least && (building.Length > 0 || d < 9))
                {
                    least = d;
                    best = p;
                }
            }
            return best?.Id ?? "";
        }

        void Me()
        {
            if (_me == null || World.PlayerResting)
                return;
            string at = PlaceAt(_me);
            if (at != _place)
            {
                _place = at;
                _since = World.Now;
            }
            if (_place != _told && (_place.Length == 0 || World.Now - _since >= Settled))
                World.PlayerAt(_told = _place);
        }

        string _with = "";

        void With(string id)
        {
            if (World == null)
                return;
            if (_with.Length > 0 && _with != id)
                World.PlayerLeaves(_with);
            _with = id;
            Stay();
        }

        /// <summary>They stay on while the box is open, whatever else came up; and nobody stays on from when it was last left open.</summary>
        void Stay()
        {
            foreach (string id in World.People.Where(s => s.Talk != null && s.Talk.Stays > World.Now && s.Person.Id != _with).Select(s => s.Person.Id).ToList())
                World.PlayerLeaves(id);
            if (_with.Length > 0 && World.StaysTill(_with) < World.Now + 5 * LifeWorld.Minute && _clock.Elapsed.TotalSeconds >= _stayAt)
            {
                _stayAt = _clock.Elapsed.TotalSeconds + 5;
                World.PlayerStays(_with);
            }
        }

        double _stayAt;

        void Say(string id, string words)
        {
            var ask = World.SayAsk(id, words, _ahead != null && _ahead.ShownMinds.Minds.TryGetValue(id, out var mind) ? MindAsks.Inside(World, mind, words) : "");
            var model = Models.For(ModelArea.People, "people.talk", 45, ReasoningEffort.Low);
            if (ask == null || model == null)
            {
                Tell("answer", new JObject { ["who"] = id, ["none"] = ask == null ? "asleep" : "nobody" });
                return;
            }
            var messages = new List<AgentMessage> { AgentMessage.System(ask.System) };
            foreach (var (player, text) in ask.Turns)
                messages.Add(player ? AgentMessage.User(text) : AgentMessage.Assistant(text.TrimStart().StartsWith("{", StringComparison.Ordinal) ? text : new JObject { ["say"] = text }.ToString(Formatting.None)));
            messages.Add(AgentMessage.User(ask.User));
            Task.Run(async () =>
            {
                string text = "", error = "";
                using var late = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                // (Somebody answering through files is given their time.)
                if (Models.Relay.Length == 0)
                    late.CancelAfter(TimeSpan.FromSeconds(45));
                try
                {
                    var r = await model.Start(messages, Array.Empty<ModelTool>(), new ModelRequestOptions { CancellationToken = late.Token, AgentName = "people.talk", MaxOutputTokens = 600 }).Completion;
                    text = r.Succeeded ? r.AssistantMessage : "";
                    error = r.Succeeded ? "" : r.ErrorMessage;
                }
                catch (Exception e)
                {
                    error = e.Message;
                }
                _done.Enqueue(() =>
                {
                    var said = LifeSaid.Read(text);
                    var talk = said == null ? null : World.PlayerSays(id, words, said, ask);
                    if (talk == null)
                    {
                        if (error.Length > 0)
                            Log($"{id} did not answer: {error}");
                        Tell("answer", new JObject { ["who"] = id, ["none"] = said == null ? "silent" : "gone" });
                    }
                    else
                        Tell("answer", new JObject { ["who"] = id, ["say"] = said.Say, ["mood"] = said.Mood });
                });
            });
        }

        // ── what it is told ──

        void Told(string line)
        {
            if (line.Length == 0)
                return;
            JObject o;
            try
            {
                o = JObject.Parse(line);
            }
            catch (JsonException)
            {
                return;
            }
            foreach (var p in o.Properties())
                switch (p.Name)
                {
                    case "run": _running = (bool)p.Value; break;
                    case "rate": _rate = Math.Max(0, (double)p.Value); break;
                    case "me": _me = p.Value.Type == JTokenType.Null ? null : Frame.ToLife(p.Value); _stood = _me ?? _stood;
                        if (_me != null)
                            _riding = p.Value.Count() > 5 ? new[] { _me[0], _me[1], _me[2], Frame.Face((double)p.Value[3]), (double)p.Value[4], (double)p.Value[5] } : null;
                        break;
                    case "touch": Touch(p.Value); break;
                    case "idea":
                        if (World != null)
                            Idea((string)p.Value);
                        break;
                    // On to an hour of the day (the next time it is that hour).
                    case "hour":
                        if (World != null)
                        {
                            double to = LifeWorld.DayOf(World.Now) * LifeWorld.Day + (double)p.Value * LifeWorld.Hour;
                            _passTo = to <= World.Now + 1 ? to + LifeWorld.Day : to;
                        }
                        break;
                    case "minds": Minds(_mindsOn = (bool)p.Value); break;
                    // Another model for the people: the minds begin again with it (one that had stopped asking asks again).
                    case "people":
                        if (!Models.Uses((string)p.Value ?? ""))
                        {
                            bool thinking = _ahead != null;
                            Minds(false);
                            Models.Use((string)p.Value ?? "");
                            Minds(thinking);
                        }
                        break;
                    // Whom the player has the box open to (null: nobody any more): they stay as long as it is open.
                    case "with": With((string)p.Value ?? ""); break;
                    case "say":
                        if (World != null)
                            Say((string)p.Value["who"], (string)p.Value["words"]);
                        break;
                    case "choices":
                        if (World != null)
                            Tell("choices", new JObject { ["who"] = p.Value, ["all"] = new JArray(World.PlayerChoices((string)p.Value).Select(c => new JObject { ["kind"] = c.Kind, ["label"] = c.Label, ["detail"] = c.Detail, ["amount"] = c.Amount })) });
                        break;
                    case "do":
                        if (World != null)
                            Did(p.Value);
                        break;
                    case "all": _was = false; break;
                    // (To look at a house without waiting for it: begun on a plot by somebody, and done when that is said.)
                    case "house":
                        if (World != null)
                        {
                            string plot = (string)p.Value["plot"] ?? "", not = World.BeginHouse((string)p.Value["owner"], plot, "", World.Now);
                            if (not.Length == 0 && (bool?)p.Value["done"] == true)
                                not = World.FinishHouse(plot, World.Now);
                            if (not.Length > 0)
                                Log("house: " + not);
                        }
                        break;
                    // The god's hands (God.cs): a piece of Lua, a look from above, how things stand.
                    case "hands": Act((int)p.Value["id"], (string)p.Value["code"] ?? "", (bool?)p.Value["fresh"] == true); break;
                    case "map": Above((int)p.Value["id"], p.Value["of"] as JObject ?? new JObject()); break;
                    case "news": Tell("news", new JObject { ["id"] = p.Value["id"], ["t"] = News() }); break;
                    case "keep": Keep(false); break;
                    // What the player looks up (Chronicle.cs).
                    case "journal": case "folk": case "card": case "sheet":
                        if (World != null)
                            Asked(p.Name, p.Value);
                        break;
                    case "quit": _quit = true; break;
                }
        }

        // ── living ──

        public void Run(TextReader input)
        {
            new Thread(() =>
            {
                for (string line; (line = input.ReadLine()) != null;)
                    _in.Add(line);
                _in.Add("{\"quit\":1}");
            }) { IsBackground = true }.Start();
            Begin();
            var clock = Stopwatch.StartNew();
            double last = 0, looked = 0;
            while (!_quit)
            {
                if (_in.TryTake(out string line, 50))
                    do
                        Told(line);
                    while (!_quit && _in.TryTake(out line));
                while (_done.TryDequeue(out var done))
                    done();
                double now = clock.Elapsed.TotalSeconds, dt = Math.Min(1, now - last);
                last = now;
                // The town's code written again (its agent, or by hand): taken as it is now.
                if (now - looked > 1)
                {
                    looked = now;
                    _thoughts?.Append(ThoughtsFolder);
                    if (File.Exists(Code) && File.GetLastWriteTimeUtc(Code) != _codeRead)
                        Again();
                }
                if (World == null)
                    continue;
                double speed = Live(dt);
                Show(speed, !_was);
                _was = true;
            }
            _stop.Cancel();
            GetDown();
            Keep(true);
        }

        /// <summary>The town at an hour, told as to somebody who has just opened it.</summary>
        public int ShowAt(double t)
        {
            _quiet = true;
            Begin();
            if (World == null)
                return 1;
            // (Every step worked out here and now: what is shown is all there is to show.)
            World.AsyncHeat = false;
            while (World.Now < t)
            {
                if (Burn.Building != null && World.Now >= Burn.Since)
                {
                    if (World.SetAlight(Burn.Building, "god", "", World.Now) is string why && why.Length > 0)
                        Log(why);
                    Burn = default;
                }
                World.Advance(Math.Min(t, World.Now + 60));
                Bodies.Follow(World, World.Now, null);
            }
            _quiet = false;
            Show(0, true);
            return 0;
        }

        /// <summary>A house set alight on the way to the hour that is shown (ShowAt), to look at it.</summary>
        public (string Building, double Since) Burn;

        bool _quiet;
        /// <summary>What is said is not told as it is said.</summary>
        public bool Quiet { set => _quiet = value; }

        void Begin()
        {
            Open();
            if (World == null)
                Tell(Problem == "none" ? "none" : "problem", Problem == "none" ? (JToken)true : Problem);
            else
            {
                foreach (string p in Problems())
                    Log(p);
                World.AsyncHeat = true;
                if (_mindsOn)
                    Minds(true);
                // (Kept while they thought for themselves, opened with nobody to answer for them.)
                if (_ahead == null)
                    World.WithoutMinds();
            }
        }

        void Again()
        {
            if (World == null)
            {
                Begin();
                _was = false;
                return;
            }
            var town = Read();
            if (town == null)
            {
                Tell("problem", Problem);
                return;
            }
            _town = town;
            foreach (string changed in World.TakeTown(town))
                Log("changed: " + changed);
            if (World.HadCells && Cells.Of(Built, _town, CellsFolder) is Cells cells)
                Refit(cells, Hearths());
            else if (!World.HadCells)
                Physics(null, false);
            _ahead?.Replan();
            _was = false;
        }

        /// <summary>On by dt real seconds; how fast it went, world seconds a second.</summary>
        double Live(double dt)
        {
            Me();
            Stay();
            Bodies.You = _me ?? _stood;
            bool resting = World.PlayerResting || !double.IsNaN(_passTo);
            double pace = Pace * (resting ? RestPace : _rate), speed = 0, before = World.Now;
            // (While years go by on a copy, this one stands.)
            bool running = (_running || !double.IsNaN(_passTo)) && double.IsNaN(_yearsDone);
            // At most a quarter of an hour at once.
            double step = Math.Min(dt, 15 * LifeWorld.Minute / Math.Max(1, pace));
            if (!double.IsNaN(_passTo))
                step = Math.Min(step, Math.Max(0, _passTo - World.Now) / pace);
            if (_ahead == null)
            {
                // (A minute at a time, and shown after a tenth of a second of it: hurrying through a town of many is seen as it goes.)
                double to = World.Now + step * pace, began = _clock.Elapsed.TotalSeconds;
                while (running && World.Now < to - 1e-6 && (World.Now == before || _clock.Elapsed.TotalSeconds - began < .1))
                    World.Advance(Math.Min(to, World.Now + LifeWorld.Minute));
            }
            else
            {
                _ahead.Step(step, pace, running);
                if (World.Deeds.Count != _deedsSeen)
                {
                    var done = World.Deeds.Skip(_deedsSeen).Select(d => d.Kind).ToList();
                    _deedsSeen = World.Deeds.Count;
                    if (done.Any(k => !LifeWorld.OwnDeed(k) || k == LifeWorld.WorkDeed))
                        _replanAt = _clock.Elapsed.TotalSeconds + (done.All(k => k == "listen" || k == "say" || k == LifeWorld.ByeDeed || LifeWorld.OwnDeed(k) && k != LifeWorld.WorkDeed) ? 20 : 1);
                }
                if (_clock.Elapsed.TotalSeconds >= _replanAt)
                {
                    _replanAt = double.PositiveInfinity;
                    _ahead.Replan();
                }
            }
            if (!double.IsNaN(_passTo) && World.Now >= _passTo - .01)
                _passTo = double.NaN;
            speed = dt > 0 ? (World.Now - before) / dt : 0;
            if (Morning(World.Now) != _morning)
            {
                _morning = Morning(World.Now);
                Keep(false, true);
            }
            // (What is told is how fast it means to go; a step cut short by the clock's grain is not a change of pace.)
            if (!running || speed <= 0)
            {
                _went.Clear();
                return 0;
            }
            if (!resting)
                return _ahead == null ? pace : speed;
            // (Hurrying, a town of many goes as fast as it can be worked out, not as fast as it means to: what it made of the last seconds.)
            double at = _clock.Elapsed.TotalSeconds;
            _went.Enqueue((at, World.Now));
            while (_went.Count > 2 && at - _went.Peek().At > 2)
                _went.Dequeue();
            var first = _went.Peek();
            return at - first.At > .2 ? Math.Min(pace, (World.Now - first.Now) / (at - first.At)) : Math.Min(pace, speed) / 2;
        }

        readonly Queue<(double At, double Now)> _went = new Queue<(double At, double Now)>();

        readonly Stopwatch _clock = Stopwatch.StartNew();

        public void Dispose()
        {
            _stop.Cancel();
            _ahead?.Dispose();
        }
    }
}
