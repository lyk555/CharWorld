using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using GenerationGame.LifeAgent;
using GenerationGame.Lua;
using GenerationGame.Text;
using GenerationGame.WorldLife;
using GenerationGame.WorldMind;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CharWorld.Life
{
    /// <summary>
    /// The god's own hands on the world as it lives (LifeHands: world.now(), world.happen{…}, world.law{…}…), with what is this world's own:
    /// what is built, people put in, dressed and sent away, the clock run on, the minds. A script runs beside the world; each of its calls
    /// is answered on the world's own thread.
    /// </summary>
    sealed partial class Session
    {
        LifeHands _hands;
        // Where the player last stood.
        double[] _stood;
        string _yearsNews = "";
        Task _years = Task.CompletedTask;
        double _yearsDone = double.NaN;

        static JToken First(JArray a) => a.Count > 0 ? a[0] : null;
        static JObject Table(JArray a, string like) => First(a) as JObject ?? throw new LuaSandbox.HostError("takes a table: " + like);
        static double R(double v) => Math.Round(v, 1);

        LifeHands Hands()
        {
            if (_hands != null)
                return _hands;
            _hands = new LifeHands(() => World)
            {
                On = work =>
                {
                    var answer = new TaskCompletionSource<JToken>(TaskCreationOptions.RunContinuationsAsynchronously);
                    _done.Enqueue(() =>
                    {
                        try
                        {
                            answer.SetResult(work());
                        }
                        catch (Exception e)
                        {
                            answer.SetException(e);
                        }
                    });
                    _in.Add("");
                    return answer.Task.WaitAsync(_stop.Token).GetAwaiter().GetResult();
                },
                Say = Log, SetRules = TakeRules, Did = () => { Keep(false); _ahead?.Replan(); }, Pass = to => { Leads(); _passTo = to > World.Now ? to : double.NaN; }, PassYears = Years,
                YearsAsk = years =>
                {
                    if (_ahead == null)
                        return "";
                    int asks = World.People.Count(s => World.StageOf(s.Person.Id) >= LifeAges.Grown) * (int)Math.Ceiling(years);
                    return $"the residents think for themselves now, and are asked about their year at each year's end: about {asks} questions to the player's model. Tell the player so in a sentence and ask whether to go on; " +
                           "when they agree, say it again with agreed = true (or world.set{ minds = false } first: then the years cost nothing)";
                },
            };
            _hands.Extra["now"] = _ => Now();
            _hands.Extra["person"] = a => Card(LifeHands.Text(First(a)));
            _hands.Extra["happen"] = a => LifeHands.Happen(World, First(a) as JObject, (kind, h, at) => kind == "weather" && _sky != null ? SkyElsewhere : World.Happen(kind, h, out string problem, at) ? "" : problem);
            _hands.Extra["things"] = a => Things(First(a));
            _hands.Extra["make"] = a => Make(Table(a, "world.make{ words = \"...\", dress = {...}, at = {x, y, z} }"));
            _hands.Extra["place"] = a => Place(Table(a, "world.place{ who = ..., at = {x, y, z} }"));
            _hands.Extra["remove"] = a => Remove(LifeHands.Text(First(a)));
            _hands.Extra["set"] = a => Set(Table(a, "world.set{ minds = true }"));
            return _hands;
        }

        /// <summary>A script of the god's, begun now; what came of it is told when it ends ({"hands": {id, ok, error, printed}}).</summary>
        void Act(int id, string code, bool fresh)
        {
            if (World == null)
            {
                Tell("hands", new JObject { ["id"] = id, ["ok"] = false, ["error"] = Problem == "none" || Problem == "" ? "nobody lives here yet, and nothing goes on: `residents` writes who lives here first" : "the town's code cannot be read: " + Problem });
                return;
            }
            var hands = Hands();
            if (fresh)
                hands.NewRequest();
            Task.Run(() =>
            {
                JObject told;
                try
                {
                    var (ok, error, receipt) = hands.Run(code);
                    told = new JObject { ["id"] = id, ["ok"] = ok, ["error"] = error, ["printed"] = receipt["printed"] };
                }
                catch (Exception e)
                {
                    told = new JObject { ["id"] = id, ["ok"] = false, ["error"] = e.Message };
                }
                Tell("hands", told);
            });
        }

        /// <summary>What the look from above shows and its legend; the picture is made by whoever asked ({"map": {id, request, legend}}).</summary>
        void Above(int id, JObject args)
        {
            if (World == null)
            {
                Tell("map", new JObject { ["id"] = id, ["error"] = "nobody lives here yet" });
                return;
            }
            var request = LiveLife.MapOf(_town, World, args, 1024, out var legend);
            Tell("map", new JObject { ["id"] = id, ["legend"] = legend, ["request"] = JObject.FromObject(request) });
        }

        /// <summary>How the world is, in a line, for the god's agent with what the player says; what became of the years that went by is told once.</summary>
        string News()
        {
            if (World == null)
                return Tongue.S("（这个世界现在：没有人住，也没有时间在走。）");
            string at = _stood == null ? "" : Tongue.F($"玩家站在（{R(_stood[0])}, {R(_stood[1])}, {R(_stood[2])}）{(PlaceAt(_stood) is string p && p.Length > 0 ? Tongue.F($"，{(_town.Place(p).Name.Length > 0 ? _town.Place(p).Name : p)}") : "")}。");
            string text = Tongue.F($"（这个世界现在：{Built.Buildings.Count} 栋有名字的房子，有 {World.People.Count()} 个人，第 {LifeWorld.DayOf(World.Now) + 1} 天 {LifeLog.Clock(World.Now)}。{at}{(World.RulesStopped.Any() ? Tongue.F($"自己订的规矩里，出了错、停着的：{string.Join(Tongue.S("；"), World.RulesStopped)}。") : "")}{(double.IsNaN(_yearsDone) ? "" : Tongue.F($"一口气过的那几年还在过，过了 {_yearsDone * 100:0}%。"))}{(_yearsNews.Length > 0 ? Tongue.F($"一口气过的那几年过完了，镇上的事：\n{_yearsNews}\n") : "")}）");
            _yearsNews = "";
            return text;
        }

        // ── looking ──

        JToken Now()
        {
            var now = LifeHands.Now(World);
            now["minds"] = _ahead != null;
            if (!double.IsNaN(_yearsDone))
                now["years_going_by"] = $"{_yearsDone * 100:0}%";
            if (_stood != null)
                now["player_looks_at"] = new JArray(_stood.Select(v => (JToken)R(v)));
            return now;
        }

        // What the world knows of them and, where they have a mind of their own, what is in it.
        JToken Card(string who)
        {
            var person = LifeHands.Person(World, who);
            var card = _ahead?.ShownMinds.Card((string)person["id"]);
            if (card == null)
                return person;
            void Put(string key, IEnumerable<string> lines)
            {
                var all = lines.Where(l => l.Length > 0).Select(l => (JToken)l).ToList();
                if (all.Count > 0)
                    person[key] = new JArray(all);
            }
            Put("today", card.Today);
            Put("last_night", new[] { card.Night });
            Put("on_their_mind", card.Concerns);
            Put("views", card.Views);
            Put("grudges", card.Grudges);
            Put("promises", card.Promises);
            Put("remembers", card.Memories);
            return person;
        }

        const int MostThings = 120;

        // The buildings by their names, and what is in them for somebody to use (老锚酒馆 hearth).
        JToken Things(JToken asked)
        {
            LifeHands.Fields(asked as JObject, "named", "near", "within");
            string pattern = LifeHands.Text(asked is JObject o ? o["named"] : asked);
            var match = new Regex(Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", "."), RegexOptions.IgnoreCase);
            var near = (asked as JObject)?["near"] as JArray;
            double within = asked is JObject q ? LifeHands.Number(q, "within", 20) : 20;
            var found = new List<(double Size, JObject Said)>();
            foreach (var h in Built.Halls.Where(h => h.Box != null && h.Name.Length > 0 && match.IsMatch(h.Name)))
            {
                double[] a = Frame.ToLife(h.Box[0], h.Box[1], h.Box[5]), b = Frame.ToLife(h.Box[3], h.Box[4], h.Box[2]);
                if (near != null && near.Count >= 2)
                {
                    double x = (double)near[0], y = (double)near[1], dx = Math.Max(0, Math.Max(a[0] - x, x - b[0])), dy = Math.Max(0, Math.Max(a[1] - y, y - b[1]));
                    if (dx * dx + dy * dy > within * within)
                        continue;
                }
                var said = new JObject { ["name"] = h.Name, ["at"] = new JArray(R((a[0] + b[0]) / 2), R((a[1] + b[1]) / 2), R(a[2])), ["size"] = new JArray(R(b[0] - a[0]), R(b[1] - a[1]), R(b[2] - a[2])) };
                if (Built.WaysIn.TryGetValue(h.Name, out var ways))
                    said["before_its_door"] = new JArray(ways[0].Outside.Select(v => (JToken)R(v)));
                found.Add(((b[0] - a[0]) * (b[1] - a[1]) * (b[2] - a[2]), said));
            }
            foreach (var f in Built.Fittings.Where(f => pattern.Length > 0 && match.IsMatch(f.Building + " " + f.Kind)))
                if (near == null || near.Count < 2 || Math.Pow(f.At[0] - (double)near[0], 2) + Math.Pow(f.At[1] - (double)near[1], 2) <= within * within)
                    found.Add((0, new JObject { ["name"] = (f.Building + " " + f.Kind).Trim(), ["at"] = new JArray(f.At.Select(v => (JToken)R(v))) }));
            var list = new JArray(found.OrderByDescending(t => t.Size).Take(MostThings).Select(t => (JToken)t.Said));
            if (found.Count > MostThings)
                list.Add(new JObject { ["more"] = $"{found.Count} in all; the largest {MostThings} are here" });
            return list;
        }

        // ── people ──

        // Where: {x, y, z} (or {x, y}: the ground there), a place, a building, somebody (beside them); not said: where the player stands.
        double[] At(JToken at)
        {
            double[] Floor(double[] p, double down) => Built.Ways.OnFloor(p, down) ?? throw new LuaSandbox.HostError($"nobody can stand at {R(p[0])}, {R(p[1])}");
            if (at is JArray l && l.Count >= 2)
                return l.Count > 2 ? Floor(new[] { (double)l[0], (double)l[1], (double)l[2] }, 3) : Floor(new[] { (double)l[0], (double)l[1], 0 }, 500);
            string name = LifeHands.Text(at);
            if (name.Length == 0)
                return _stood == null ? throw new LuaSandbox.HostError("at = {x, y, z}, a place or somebody: where they are to stand") : Beside(_stood);
            if (World.StateOf(name) != null || World.People.Any(s => s.Person.Name == name))
                return Beside(Bodies.Of(LifeHands.PersonId(World, name))?.At(World.Now) ?? World.StateOf(LifeHands.PersonId(World, name)).Where(World.Now));
            if (Built.WaysIn.TryGetValue(name, out var ways))
                return Floor(ways[0].Outside, 3);
            return Floor(_town.Place(LifeHands.PlaceId(World, name)).At, 3);
        }

        // A step or two from somebody, on the same floor.
        double[] Beside(double[] p)
        {
            foreach (double far in new[] { 1.3, 1.8, .8 })
                for (int k = 0; k < 8; ++k)
                    if (Built.Ways.OnFloor(new[] { p[0] + far * Math.Cos(k * Math.PI / 4 - .8), p[1] + far * Math.Sin(k * Math.PI / 4 - .8), p[2] }, .6) is double[] on && Math.Abs(on[2] - p[2]) < .5)
                        return on;
            return p;
        }

        double Facing(JObject o, double[] at) => o["face"] != null && o["face"].Type != JTokenType.Null ? LifeHands.Number(o, "face", 0)
            : _stood != null && Math.Abs(_stood[0] - at[0]) + Math.Abs(_stood[1] - at[1]) > .3 ? (Math.Atan2(_stood[1] - at[1], _stood[0] - at[0]) * 180 / Math.PI + 360) % 360 : 315;

        static readonly HashSet<string> Worn = new HashSet<string> { "top", "arm", "leg", "skirt", "belt", "rope", "cloak", "cape", "hood", "wimple", "helm", "plate", "sword", "shield", "hold", "hat", "hatColor", "hair", "bun", "long", "beard", "apron", "bag", "tall", "wide", "coat", "mark", "mane", "body", "trim" };

        static JObject Dress(JToken said)
        {
            if (!(said is JObject o))
                throw new LuaSandbox.HostError("dress = { top = {.3, .4, .5}, leg = ..., hair = ... }: how they are drawn");
            foreach (var p in o.Properties())
                if (!Worn.Contains(p.Name))
                    throw new LuaSandbox.HostError($"dress has no \"{p.Name}\" (it has: {string.Join(", ", Worn)})");
            return o;
        }

        JToken Make(JObject o)
        {
            LifeHands.Fields(o, "words", "who", "at", "name", "face", "dress");
            string words = LifeHands.Text(o["words"]).Trim(), who = LifeHands.Text(o["who"]);
            if (who.Length > 0)
            {
                // Everything not named stays as it is; false takes something off.
                string id = who == LifeWorld.PlayerId || World.Creature(who) != null || World.Vehicle(who) != null || World.Species(who) != null || World.VehicleKind(who) != null ? who : LifeHands.PersonId(World, who);
                var person = _town.Person(id) ?? World.StateOf(id)?.Person;
                string had = _town.Dressed.TryGetValue(id, out string given) ? given : person == null ? "" : person.Dress.Length > 0 ? person.Dress : person.Kind.Length > 0 ? _town.Kind(person.Kind)?.Dress ?? "" : "";
                var dress = had.Length > 0 ? JObject.Parse(had) : new JObject();
                foreach (var p in Dress(o["dress"]).Properties())
                    if (p.Value.Type == JTokenType.Boolean && !(bool)p.Value)
                        dress.Remove(p.Name);
                    else
                        dress[p.Name] = p.Value;
                _town.Dressed[id] = dress.ToString(Formatting.None);
                Placed();
                return new JObject { ["who"] = id, ["looks_so_now"] = true };
            }
            if (words.Length == 0)
                throw new LuaSandbox.HostError("words: who they are and how they look, in a sentence");
            string made = _town.NewId();
            var at = At(o["at"]);
            var someone = new LifePerson
            {
                Id = made, Name = LifeHands.Text(o["name"]), Who = words, At = at, HasAt = true, Face = Facing(o, at), Placed = true, Code = LifeCode.PeopleFolder + "/" + made,
            };
            _town.People.Add(someone);
            if (o["dress"] != null)
                _town.Dressed[made] = someone.Dress = Dress(o["dress"]).ToString(Formatting.None);
            Placed();
            return new JObject { ["who"] = made, ["stands_there"] = true };
        }

        // Whom the god put in, dressed and sent away is written down (placed.lua), and the town read again with it.
        void Placed()
        {
            Directory.CreateDirectory(_folder);
            Put(Path.Combine(_folder, LifeCode.PlacedName), LifeCode.Write(_town));
            Again();
            if (Problem.Length > 0)
                throw new LuaSandbox.HostError(Problem);
        }

        JToken Place(JObject o)
        {
            LifeHands.Fields(o, "who", "at", "face");
            string id = LifeHands.PersonId(World, LifeHands.Text(o["who"]));
            var person = _town.Person(id);
            if (person == null || !person.Placed)
                throw new LuaSandbox.HostError($"{World.Name(id)} has a day of their own and goes about by it; where they live, work and go is for `residents` to write (world.go sends them somewhere for a while)");
            person.At = At(o["at"]);
            person.HasAt = true;
            person.Face = Facing(o, person.At);
            Placed();
            return new JObject { ["who"] = id, ["stands_there"] = true };
        }

        JToken Remove(string who)
        {
            string id = LifeHands.PersonId(World, who), name = World.Name(id);
            var person = _town.Person(id);
            World.Leave(id);
            _town.Dressed.Remove(id);
            if (person != null)
            {
                _town.People.Remove(person);
                if (!person.Placed)
                    _town.Left.Add(id);
                Placed();
            }
            Keep(false);
            return new JObject { ["gone"] = name };
        }

        JToken Set(JObject o)
        {
            LifeHands.Fields(o, "minds");
            if (o["minds"] == null || o["minds"].Type != JTokenType.Boolean)
                throw new LuaSandbox.HostError("minds is true or false");
            bool on = (bool)o["minds"];
            if (on && !_town.People.Any(p => p.Habit.Count > 0))
                throw new LuaSandbox.HostError("nobody here has a day of their own yet: `residents` writes them first");
            if (on && !Models.Any)
                throw new LuaSandbox.HostError("there is no model to think with");
            Minds((_mindsOn = on) && _leads);
            Tell("minds", _ahead != null);
            return new JObject { ["minds"] = _ahead != null };
        }

        // ── the world's own rules ──

        void TakeRules(LifeRules rules)
        {
            if (_sky != null && (new LifeSkyOver { Time = rules.Time, Warmer = rules[LifeRules.Warmer] }.Text(false) != new LifeSkyOver { Time = _sky.Time, Warmer = _sky.Warmer }.Text(false)))
                throw new LuaSandbox.HostError(SkyElsewhere);
            Directory.CreateDirectory(_folder);
            void Write(string name, string text)
            {
                string file = Path.Combine(_folder, name);
                if (text.Length > 0)
                    Put(file, text);
                else
                    File.Delete(file);
            }
            string was = _town.Rules.Physics();
            Write(LifeRules.FileName, rules.Says ? rules.Write() : "");
            Write(LifeRules.CodeName, rules.Code);
            _town.Rules = LifeRules.Of(_folder);
            _sky?.Into(_town);
            World.TakeRules(_town.Rules);
            // Its physics takes them with its cells.
            if (World.HadCells && _town.Rules.Physics() != was && Cells.Of(Built, _town, CellsFolder) is Cells cells)
                Refit(cells, Hearths());
            _ahead?.Replan();
            Keep(false);
            SkyLook();
        }

        // ── years at once ──

        void Years(double years)
        {
            Leads();
            if (!_years.IsCompleted)
                throw new LuaSandbox.HostError("years are going by already");
            if (World.Blazes.Any(b => b.Open))
                throw new LuaSandbox.HostError("something is on fire; when it is out");
            double from = World.Now, until = World.YearsOn(years);
            int year = World.YearOf(World.Now);
            Keep(true);
            string before = Path.Combine(StateFolder, "before-years");
            Directory.CreateDirectory(before);
            foreach (string name in StateFiles)
                if (File.Exists(Path.Combine(StateFolder, name)))
                    File.Copy(Path.Combine(StateFolder, name), Path.Combine(before, name), true);
            var snapshot = World.Snapshot();
            bool minds = _ahead != null, worded = Worded;
            string state = minds ? _ahead.ShownMinds.State() : _minds;
            if (minds)
                Minds(false);
            var model = minds ? Models.For(GenerationGame.ModelSettings.ModelArea.People, "people.years", 120, AgentFramework.Model.ReasoningEffort.Low) : null;
            _yearsDone = 0;
            Tell("years", new JObject { ["begin"] = years });
            _years = Task.Run(async () =>
            {
                LifeWorld made = null;
                string problem = "";
                try
                {
                    var bare = snapshot.Bare();
                    bare.Worded = worded;
                    if (model != null)
                    {
                        var town = MindTown.LoadState(bare, new StringReader(state), new ModelMind(model), _thoughts, new MindOptions());
                        await town.LiveYearsAsync(until, d => _yearsDone = d, _stop.Token).ConfigureAwait(false);
                        state = town.State();
                    }
                    else
                    {
                        bare.WithoutMinds();
                        bare.LiveYears(until, d => _yearsDone = d, null, _stop.Token);
                    }
                    made = bare;
                }
                catch (OperationCanceledException) when (_stop.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception e)
                {
                    problem = e.Message;
                    Log("the years could not be gone through: " + e);
                }
                _done.Enqueue(() =>
                {
                    _yearsDone = double.NaN;
                    if (made == null)
                        _yearsNews = Tongue.F($"那几年没有过成（{problem}），世界还是原来的时候。");
                    else
                    {
                        var hadCells = World.HadCells;
                        made.UseRoutes(Built.Ways);
                        World = made;
                        SceneThings();
                        if (_sky != null)
                            made.TakeSky(_sky);
                        _minds = state;
                        Bodies.Forget();
                        if (hadCells)
                        {
                            Physics(null, false);
                            World.AsyncHeat = true;
                        }
                        World.Happened += Happened;
                        Collect();
                        _morning = Morning(World.Now);
                        _deedsSeen = World.Deeds.Count;
                        var text = new StringBuilder();
                        for (int y = year; y <= made.YearOf(made.Now); ++y)
                            text.AppendLine(LifeAnnals.Chapter(made, y));
                        string all = text.ToString().Trim();
                        _yearsNews = all.Length <= 6000 ? all : Tongue.F($"{all.Substring(0, 6000)}\n……（world.lives(哪一年) 看其余的）");
                        _was = false;
                        Keep(false);
                    }
                    if (minds && _leads)
                        Minds(true);
                    var lives = made?.Chronicle.Where(x => x.Time > from).ToList();
                    Tell("years", new JObject { ["end"] = made != null, ["born"] = lives?.Count(x => x.Kind == "born") ?? 0, ["died"] = lives?.Count(x => x.Kind == "died" && x.Other.Length == 0) ?? 0, ["people"] = World.People.Count() });
                    Meanwhile();
                });
                _in.Add("");
            });
        }

        static readonly string[] StateFiles = { "now.json", "minds.json", "heat.bin", Stands.File };
        List<LifeHearth> Hearths() => Built.Hearths().Select(f => new LifeHearth { Building = f.Building, X = f.At[0], Y = f.At[1], Z = f.At[2] }).ToList();
    }
}
