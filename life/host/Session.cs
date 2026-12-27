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
using GenerationGame.Text;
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
        public LifeWorld World
        {
            get => _world;
            private set
            {
                _world = value;
                if (value != null)
                    value.Worded = Worded;
            }
        }

        LifeWorld _world;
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
        MindWords _words;
        readonly Elements _elements = new Elements();
        readonly Movers _movers;
        string _minds;
        int _deedsSeen, _morning;
        double _replanAt = double.PositiveInfinity, _passTo = double.NaN, _rate = 1;
        bool _running = true, _quit, _mindsOn, _was, _began;
        // The player: where their feet are, the place that is, since when.
        double[] _me;
        string _place = "", _told = "";
        double _since;
        readonly CancellationTokenSource _stop = new CancellationTokenSource();
        Task _keeping = Task.CompletedTask;
        volatile bool _bookOwed;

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

        void Tell(string what, JToken value) => _out.WriteLine(Realm.Out(what, value).ToString(Formatting.None));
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
            string placed = Path.Combine(_folder, LifeCode.PlacedName);
            // (Whoever writes it may still have it open: the town would end there, and with it all it lived since it was kept.)
            Free(Code);
            Free(placed);
            _codeRead = File.GetLastWriteTimeUtc(Code);
            var files = new List<(string, string)> { (LifeCode.FileName, File.ReadAllText(Code, Encoding.UTF8)) };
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
            SkyFrom(town);
            Onward(town);
            Built.Tell(town);
            return town;
        }

        /// <summary>The town from where it was left, or from its first morning.</summary>
        public void Open()
        {
            _town = Read();
            if (_town == null)
                return;
            string from = Load(Built.Ways, true, out bool changes);
            _began = World == null;
            World ??= new LifeWorld(_town, Seed, Begins, Built.Ways, Pace);
            if (_began && Home != null)
                World.PlayerElsewhere();
            if (_sky != null)
                World.TakeSky(_sky);
            SceneThings();
            GetDown();
            CatchUp(from);
            if (Built.Stand(World))
                _town.TakeFurniture(Built.Furniture());
            // (Beside others, what a wind does is worked out while the rest goes on: it is the same either way.)
            World.AsyncHeat = !double.IsNaN(To);
            if (!Passes || Burnt)
                Physics(from, changes);
            Burns();
            _morning = Morning(World.Now);
            _deedsSeen = World.Deeds.Count;
            World.Happened += Happened;
            OpenJournal();
        }

        /// <summary>The town as it was left, World: from which folder; null: it never was. Seen: what of it is seen no more is looked at first.</summary>
        string Load(ILifeRoutes ways, bool seen, out bool changes)
        {
            changes = false;
            _stamp = Stamp();
            var folders = new List<string> { StateFolder };
            if (Directory.Exists(StateFolder))
                folders.AddRange(Directory.GetDirectories(StateFolder, "auto-*").OrderByDescending(f => f, StringComparer.Ordinal));
            foreach (string folder in folders)
            {
                string file = Path.Combine(folder, "now.json");
                if (!File.Exists(file))
                    continue;
                foreach (string name in StateFiles)
                    Free(Path.Combine(folder, name));
                try
                {
                    using (var reader = new StreamReader(file, Encoding.UTF8))
                        World = LifeWorld.LoadState(_town, reader, ways, Pace);
                    _minds = File.Exists(Path.Combine(folder, "minds.json")) ? folders.SkipWhile(f => f != folder).Select(MindsIn).FirstOrDefault(m => m != null) : null;
                    // (Before the code is taken: they still have the homes they had.)
                    var stood = seen ? Stands.Since(folder, Built, _town) : null;
                    if (stood?.Count > 0)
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
                    return folder;
                }
                // (Broken off, not only held shut again in the meantime: that is no reason to go back to an earlier morning.)
                catch (Exception e) when (e is not (IOException or UnauthorizedAccessException))
                {
                    Log($"{file} cannot be read: {e.Message}");
                    World = null;
                    // (What is kept next takes its place: whatever can still be had from it is not thrown away by that.)
                    if (folder == StateFolder)
                        File.Copy(file, Path.Combine(folder, $"unread-{DateTime.Now:yyyyMMdd-HHmmss}.json"), true);
                }
            }
            return null;
        }

        // What the people had in mind when they were kept in a folder. One that is broken off counts for nothing, and those of the last morning are taken (null: none, they begin anew):
        // it is only read when they are to think, and the town would end there every time.
        string MindsIn(string folder)
        {
            string file = Path.Combine(folder, "minds.json");
            if (!File.Exists(file))
                return null;
            string text = File.ReadAllText(file, Encoding.UTF8);
            try
            {
                using (var json = new JsonTextReader(new StringReader(text)))
                {
                    json.Read();
                    json.Skip();
                    if (json.TokenType == JsonToken.EndObject)
                        return text;
                }
            }
            catch (JsonException)
            {
            }
            Log(file + " is broken off");
            return null;
        }

        // Another program may hold a file shut for a moment (one that keeps folders the same on two computers, or looks for viruses). That is waited for, and when it lasts there is no town rather than
        // one that begins anew: the first time that were kept, all the years of the one that could not be read would be gone.
        static void Free(string file)
        {
            for (var since = Stopwatch.StartNew(); ; Thread.Sleep(100))
                try
                {
                    if (File.Exists(file))
                        File.OpenRead(file).Dispose();
                    return;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException && since.Elapsed.TotalSeconds < 20)
                {
                }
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
            // (It lived on without them: what is burnt is burnt, the warmth and the wet begin again as the weather is now.)
            // (After years at once, from null, nothing is new: what lives wild catches up with them as it always did.)
            bool old = from != null && World.HeatIsOld;
            if (old)
                World.WindFromNow();
            bool went = World.UseCellsAgain((was ?? cells).Grid, hearths, heat == null || was == null ? null : new MemoryStream(heat), null, (was ?? cells).Parts);
            if (heat != null && !went)
                Log("the heat kept is of another time; it begins again");
            if (old)
                World.EcoFromNow();
            if (went && (old || changed || !ReferenceEquals(was, cells)))
                Refit(cells, hearths, old);
            if ((!went || old) && (Home != null || !double.IsNaN(To)))
                World.GroundAsItWas();
            if (cells.Took > 0)
                Log($"cut into {cells.Grid.Nx} x {cells.Grid.Ny} x {cells.Grid.Nz} cells, {cells.Parts.Parts.Count} parts, in {cells.Took:0.0} s");
        }

        // The houses of the residents' own that the cells were last cut with.
        string _housesCut = "", _cuttingFor = "";
        bool _housesTold;
        Task<Cells> _cutting;

        void Refit(Cells cells, List<LifeHearth> hearths, bool afresh = false)
        {
            _cutting = null;
            _housesCut = Built.HousesDone();
            var fit = World.BeginFit(cells.Grid, hearths, cells.Parts);
            LifeWorld.FitCells(fit);
            World.GoOnWithCells(fit, afresh);
        }

        static int Morning(double t) => LifeWorld.DayOf(t - DayBegins * LifeWorld.Hour);

        /// <summary>What does not fit between the town's code and the built world.</summary>
        public IEnumerable<string> Problems()
        {
            // (Those nobody wrote are not the writer's to mend.)
            foreach (var p in _town.Places.Where(p => p.Kind != BuiltWorld.UnwrittenKind))
            {
                if (p.Building.Length > 0 && !Built.Buildings.Contains(p.Building) && !p.Building.StartsWith(BuiltWorld.HousePrefix, StringComparison.Ordinal))
                    yield return Tongue.F($"{p.Id}: 没有叫「{p.Building}」的房子");
                if (Built.Ways.OnFloor(p.At, 3) == null)
                    yield return Tongue.F($"{p.Id}: 那儿站不了人");
                else if (Built.Ways.Way(_town.Places[0].At, p.At) == null)
                    yield return Tongue.F($"{p.Id}: 走不到");
            }
            foreach (var s in _town.Spots)
                if (Built.Ways.OnFloor(s.At, 2) == null)
                    yield return Tongue.F($"{s.Id}: 那儿站不了人");
            foreach (var l in _town.Lines.Where(l => l.Onward != null))
                if (OnwardTo(l) is not string to)
                    yield return Tongue.F($"{l.Id}: onward.land 写的是这块地自己");
                else if (!Directory.Exists(to))
                    yield return Tongue.F($"{l.Id}: onward.land 写的「{l.Onward.Land}」不是这儿的一块地");
        }

        // ── keeping ──

        // What stands in the world (Stands): the same as long as this runs.
        string _stands;

        // When now.json was written, as this one read it or wrote it last: another time, and it is somebody else's (a world of one town may be open in two windows).
        DateTime _stamp;

        DateTime Stamp() => File.GetLastWriteTimeUtc(Path.Combine(StateFolder, "now.json"));

        // asked: whoever asked for it by that number is told when it is on the disk ("kept"), or why it is not. timed: by the clock, not because anybody said so; never over what another window has written.
        void Keep(bool wait, bool morning = false, JToken asked = null, bool timed = false)
        {
            void Answer(string not)
            {
                if (asked != null)
                    Tell("kept", new JObject { ["id"] = asked, ["not"] = not });
            }
            if (World == null)
            {
                Answer("nobody lives here");
                return;
            }
            if (timed && Stamp() != _stamp)
            {
                Log("the town was kept by another window: not by the clock here");
                Answer("");
                return;
            }
            var text = new StringWriter();
            var heat = new MemoryStream();
            World.SaveState(text, heat);
            if (heat.Length == 0 && _warm != null)
                heat.Write(_warm);
            string minds = _ahead != null ? _ahead.ShownMinds.State() : _minds;
            var days = LifeJournal.Due(World, JournalFolder);
            int day = LifeWorld.DayOf(World.Now);
            // (What went wrong the last time may have kept lines of the book from it: all of it once more.)
            if (_bookOwed)
                _journalKept = -1;
            _bookOwed = false;
            var journal = JournalToKeep();
            string stands = _stands ??= Stands.Text(Built);
            void Write()
            {
                var waits = Stopwatch.StartNew();
                string not = "";
                bool book = false;
                try
                {
                    Directory.CreateDirectory(StateFolder);
                    // (The heat first: a state without its heat begins it again, a heat without its state is never read.)
                    string warm = Path.Combine(StateFolder, "heat.bin");
                    if (heat.Length > 0)
                    {
                        Down(warm + ".part", heat.ToArray());
                        Take(warm, waits);
                    }
                    Put(Path.Combine(StateFolder, "now.json"), text.ToString(), waits);
                    _stamp = Stamp();
                    Put(Path.Combine(StateFolder, Stands.File), stands, waits);
                    if (minds != null)
                        Put(Path.Combine(StateFolder, "minds.json"), minds, waits);
                    LifeJournal.Write(JournalFolder, days);
                    journal();
                    book = true;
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
                    Log("the town cannot be kept: " + (not = e.Message));
                }
                finally
                {
                    if (!book)
                        _bookOwed = true;
                    Answer(not);
                }
            }
            _keeping = _keeping.ContinueWith(_ => Write());
            if (wait)
                _keeping.Wait();
            _thoughts?.Append(ThoughtsFolder);
        }

        // Whole or not at all.
        static void Put(string file, string text, Stopwatch waits = null)
        {
            Down(file + ".part", new UTF8Encoding(false).GetBytes(text));
            Take(file, waits);
        }

        // What was written beside a file takes its place. Another program that only reads the old one just then (Free) forbids that too: of a town's state it is waited for, or all that was lived since
        // the last time would be gone when the game is left (engine/towns.mjs ends it after 15 seconds).
        static void Take(string file, Stopwatch waits)
        {
            for (; ; Thread.Sleep(100))
                try
                {
                    File.Move(file + ".part", file, true);
                    return;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException && waits?.Elapsed.TotalSeconds < 12)
                {
                }
        }

        // On the disk itself before it takes the place of the last one: when a computer fails, a file that was only just renamed is there in its full length with nothing but zeros in it.
        static void Down(string file, byte[] bytes)
        {
            using (var to = File.Create(file))
            {
                to.Write(bytes);
                to.Flush(true);
            }
        }

        // ── what people say to each other ──

        /// <summary>The English of what the program says.</summary>
        internal static string Table(string root) => System.IO.Path.Combine(root, "life", "content", "Tongue", "en.json");

        bool _talksOn = Environment.GetEnvironmentVariable("CHARWORLD_TALKS") == "1";

        // (Shown at an hour, or with nobody to ask, they say the few lines the program has.)
        bool Worded => _talksOn && !_quiet && Models.Any;

        /// <summary>Their words are asked of the residents' model (MindWords), in the town the player is in; in the others nobody hears them, and nothing is said.</summary>
        void Words(bool anew = false)
        {
            if (World != null)
                World.Worded = Worded;
            bool on = Worded && _leads;
            if (on == (_words != null) && !anew)
                return;
            // (The minds ask for them ahead: they begin again with whoever puts them into words from now on.)
            bool thinking = _ahead != null;
            Minds(false);
            _words?.Stop(Say);
            _words?.Dispose();
            _words = on && Models.For(ModelArea.People, "people.words", 60, ReasoningEffort.Low) is IModelProvider model ? new MindWords(new ModelMind(model), _thoughts ??= MindLog.Newest(ThoughtsFolder, 2000)) : null;
            // (Somebody answering through files is given their time.)
            if (_words != null && Models.Relay.Length > 0)
                _words.Patience = double.PositiveInfinity;
            Minds(thinking);
        }

        string _wordless = "";

        void Speak()
        {
            _words?.Pump(Say);
            if (_words != null && _words.Problem != _wordless)
                Log("what they said did not come: " + (_wordless = _words.Problem));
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
            _ahead = new MindAhead(World, _minds, new ModelMind(model), _thoughts, World.Now, World.Now, new MindAheadOptions { Parallel = 12, Words = _words });
            _ahead.Problem += p => Log("minds: " + p);
            _deedsSeen = World.Deeds.Count;
        }

        // ── what is told of it ──

        void Happened(LifeEvent e)
        {
            Note(e);
            // (What befell the player with an animal: said to them.)
            if (!_quiet && _leads && e.Kind == LifeEvent.Kinds.Beast && (e.Other == "bit" || e.Other == "beaten" || e.Other == "died" || e.Other == "putoff") && e.Doing.IndexOf(LifeWorld.PlayerName, StringComparison.OrdinalIgnoreCase) >= 0)
                Tell("note", Tongue.Line(Tongue.You(e.Doing, LifeWorld.PlayerName)));
            if (!_quiet && e.Kind == LifeEvent.Kinds.Talk && e.Talk != null && e.Talk.Lines.Count > 0)
                Say(e.Talk);
            if (!_quiet && _words != null && e.Kind == LifeEvent.Kinds.Talk && LifeWorld.Wordless(e.Talk))
            {
                if (e.Talk.A == LifeWorld.PlayerId || e.Talk.B == LifeWorld.PlayerId)
                    Tell("waits", e.Talk.Partner(LifeWorld.PlayerId));
                _words.Take(World, e.Talk, _ahead?.ShownMinds.Minds);
            }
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
                if (Realm.Id.Length == 0 && _town.Dressed.TryGetValue(LifeWorld.PlayerId, out string worn))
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
            if (_leads)
                Abed(world);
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
            bool anew = all || _anew;
            _anew = false;
            if (_leads)
            {
                Aboard(world, anew);
                Asleep(world, anew);
                if (world.Eco == null && anew && !all)
                    Tell("wild", new JArray());
                _wild.Tell(Tell, world, _me ?? _stood, anew);
            }
            else
            {
                Collect();
                _fresh.Clear();
            }
            if (!_quiet && _leads && !world.PlayerResting)
                _wild.Meet(world, Built, _me);
            if (!_quiet && _leads)
            {
                Near(anew);
                Self(anew);
                TellFresh();
            }
            if (all)
                foreach (var t in world.Talks.Where(t => t.Lines.Count > 0 && t.On(world.Now)).ToList())
                    Say(t);
            // (The rest is the player's: told by the town that leads.)
            if (!_leads)
                return;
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
            if (anew || said != _skySaid)
                Tell("sky", o);
            _skySaid = said;
            if (anew || Math.Abs(speed - _speedSaid) > .01 || _clockSaid.Elapsed.TotalSeconds > (speed > 60 ? .3 : 2))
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
            if (World != null)
                World.PlayerStands = _me;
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
            int here = _crossings;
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
                    // (Said to somebody who has gone over into another town since.)
                    if (here != _crossings)
                    {
                        Tell("answer", new JObject { ["who"] = id, ["none"] = "gone" });
                        return;
                    }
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
            foreach (var p in o.Properties().ToList())
            {
                if (!(Realm.In(p.Name, p.Value) is JToken said) || World?.PlayerNowhere == true && Nobodys(p.Name, said))
                    continue;
                p.Value = said;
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
                        if (World != null && _leads)
                        {
                            double to = LifeWorld.DayOf(World.Now) * LifeWorld.Day + (double)p.Value * LifeWorld.Hour;
                            _passTo = to <= World.Now + 1 ? to + LifeWorld.Day : to;
                        }
                        break;
                    // Whether what they say to each other is a model's.
                    case "talks": _talksOn = (bool)p.Value; Words(); break;
                    // The interface is in another language from now on: what it is told again is in that.
                    case "ui":
                        Tongue.Show((string)p.Value, Table(Models.Root));
                        _nearNew = true;
                        _nearSaid = _selfSaid = "";
                        break;
                    case "minds": Minds((_mindsOn = (bool)p.Value) && _leads); break;
                    // Another model for the people: the minds begin again with it (one that had stopped asking asks again).
                    case "people":
                        if (!Models.Uses((string)p.Value ?? ""))
                        {
                            bool thinking = _ahead != null;
                            Minds(false);
                            Models.Use((string)p.Value ?? "");
                            Words(true);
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
                        using (Tongue.Shown())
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
                    case "keep": Keep(false, asked: p.Value["id"], timed: (bool?)p.Value["timed"] == true); break;
                    // What the player looks up (Chronicle.cs).
                    case "journal": case "folk": case "card": case "sheet":
                        if (World != null)
                            Asked(p.Name, p.Value);
                        break;
                    // A town among others (Lands.cs).
                    case "follow": Follow(p.Value); break;
                    case "leave": Leave((long)p.Value); break;
                    case "left": Left((long)p.Value); break;
                    case "arrive": Arrive(p.Value as JObject ?? new JObject()); break;
                    // What they sit in cannot take them over the border.
                    case "off": World?.PlayerDo(LifeWorld.PutOffDeed, "", ""); break;
                    case "beside": _movers.Beside = p.Value.Select(b => b.Select(v => (double)v).ToArray()).ToList(); break;
                    case "quit": _quit = true; break;
                }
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
                if (_in.TryTake(out string line, Hurries ? 0 : 50))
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
                    if (World != null)
                        Onward(World.Town);
                    SkyLook();
                }
                if (World == null)
                    continue;
                double speed = _leads ? Live(dt) : Behind();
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
            // (Its people were written while the others lived: it begins where the land is now.)
            if (!_leads && !(To >= _till))
                To = _till;
            Open();
            if (World == null)
                Tell(Problem == "none" ? "none" : "problem", Problem == "none" ? (JToken)true : Problem);
            else
            {
                // (Beside others it is opened again and again, and somebody waits: said the first time. A wide town's ways take seconds.)
                if (double.IsNaN(To) || _began)
                    foreach (string p in Problems())
                        Log(p);
                World.AsyncHeat = true;
                // (It remembers where they were: come back in the open, they are not in that house any more.)
                _told = World.PlayerPlace;
                Opened();
                World.ComeOut();
                Words();
                if (_mindsOn && _leads)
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
            Speak();
            bool resting = World.PlayerResting || !double.IsNaN(_passTo);
            double pace = Pace * (resting ? RestPace : _rate), speed = 0, before = World.Now;
            // (While years go by on a copy, this one stands.)
            bool running = (_running || !double.IsNaN(_passTo)) && double.IsNaN(_yearsDone);
            // At most a quarter of an hour at once.
            double step = Math.Min(dt, 15 * LifeWorld.Minute / Math.Max(1, pace));
            if (!double.IsNaN(_passTo))
                step = Math.Min(step, Math.Max(0, _passTo - World.Now) / pace);
            // (Nor over the border with who sits in it: it is the next town's from there on, Aboard.)
            if (pace > 0)
                step = Math.Min(step, Math.Max(0, World.PlayerTill - World.Now) / pace);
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
