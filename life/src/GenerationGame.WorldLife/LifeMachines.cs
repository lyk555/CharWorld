using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Lua;
using GenerationGame.Text;
using GenerationGame.WorldMachines;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// A machine as the town's code has it (life.machine; Docs/Machines_Plan_20261223.md 5): what drives it, its parts from there to the
    /// work, by the laws of the world's nature. How much it gives is worked out (MachineWorks), never said.
    /// </summary>
    public sealed class LifeMachineMade
    {
        /// <summary>A gift of nature: wind, stream, horse (any animal that pulls); the laws its parts work by, in order; the kind of work at its end.</summary>
        public string Drive = "", Work = "";
        public List<string> Parts = new List<string>();
        /// <summary>The animals that turn it (their ids).</summary>
        public List<string> Animals = new List<string>();
        /// <summary>Metres its sails sweep across; how true its parts are made (0 to 1).</summary>
        public double Wide = 12, Fit = .4;
        /// <summary>Parts that take weight off something that goes about, from what drives them ("" none).</summary>
        public List<string> Lift = new List<string>();
        /// <summary>How big it is built, where nothing on the spot says so (watts taken from what drives it); the bar it is built for; what it burns ("coal") and kilograms of it an hour; what it weighs; how near its weakest part is to giving way (0 to 1).</summary>
        public double Watts, Bar = 1, Burns, Kilograms, Strain;
        public string Fuel = "";
        /// <summary>What goes about: kilograms carried, metres a second, whether it is off the ground. And what it was worked out to give.</summary>
        public double Load, Speed, Usual;
        public bool Floats;
        /// <summary>The stuffs there were to make it of (null: any).</summary>
        public List<string> Has;
    }

    /// <summary>How a machine stands in a world: how far worn (1: it gives way), the hours it has run, till when they are counted, how often it broke; its animals' hours today.</summary>
    public sealed class LifeMachineNow
    {
        public double Worn, Ran, Till = double.NegativeInfinity, Pulled;
        public int Broke, Day = -1;
    }

    /// <summary>A machine's day, for the town log: hours it ran, hours someone was at it and it stood, why, the men its work came to (times the hours).</summary>
    public sealed class LifeMachineDay
    {
        public double Ran, Stood, Men;
        public string Why = "";
    }

    /// <summary>
    /// A stretch of running water, as the scene's code says it (asked/streams): its bed from one point down to another, how wide and deep
    /// the water is, and how far it drops at once (a fall, a weir). How much runs is worked out from how steep it is: a level ditch
    /// stands still and drives nothing.
    /// </summary>
    public sealed class LifeStream
    {
        public string Name = "";
        public double[] From = new double[3], To = new double[3];
        public double Width, Depth, Falls;

        double Long => Math.Max(1, Math.Sqrt(Math.Pow(To[0] - From[0], 2) + Math.Pow(To[1] - From[1], 2)));
        /// <summary>How steep it runs beside its falls (metres a metre).</summary>
        public double Slope => Math.Max(0, From[2] - To[2] - Falls) / Long;

        /// <summary>Cubic metres a second: Manning's formula for a stony brook, in a bed as wide and deep all along.</summary>
        public double Flow
        {
            get
            {
                double area = Width * Depth, round = Width + 2 * Depth;
                // (All its drop in one fall: above it the water still has to come, over a slope of a few in a thousand.)
                double slope = Slope > 0 ? Slope : Falls > 0 ? .002 : 0;
                return round <= 0 ? 0 : area * Math.Min(4, Math.Pow(area / round, 2.0 / 3) * Math.Sqrt(slope) / .04);
            }
        }

        /// <summary>The fall a wheel by it can have: its drop, and what a race of up to a hundred metres wins along the slope.</summary>
        public double Head => Falls + Slope * Math.Min(100, Long);

        /// <summary>Metres from a point to it, on the flat.</summary>
        public double Off(double x, double y)
        {
            double dx = To[0] - From[0], dy = To[1] - From[1], d2 = dx * dx + dy * dy;
            double k = d2 <= 0 ? 0 : Math.Max(0, Math.Min(1, ((x - From[0]) * dx + (y - From[1]) * dy) / d2));
            return Math.Sqrt(Math.Pow(From[0] + k * dx - x, 2) + Math.Pow(From[1] + k * dy - y, 2));
        }

        /// <summary>The streams an answer lists ({stream, from, to, width, depth, falls}; a kept question's record or the list itself); others passed over.</summary>
        public static List<LifeStream> Read(string json)
        {
            var all = new List<LifeStream>();
            JToken root;
            try
            {
                root = JToken.Parse(json);
            }
            catch (Newtonsoft.Json.JsonException)
            {
                return all;
            }
            bool Num(JToken t) => t != null && (t.Type == JTokenType.Float || t.Type == JTokenType.Integer);
            double[] Three(JToken t) => t is JArray a && a.Count == 3 && a.All(Num) ? a.Select(v => (double)v).ToArray() : null;
            foreach (var item in (root as JArray ?? (root as JObject)?["answer"] as JArray ?? new JArray()).OfType<JObject>())
                if (item["stream"]?.Type == JTokenType.String && Three(item["from"]) is double[] from && Three(item["to"]) is double[] to && Num(item["width"]) && Num(item["depth"]))
                    all.Add(new LifeStream
                    {
                        Name = (string)item["stream"], From = from[2] >= to[2] ? from : to, To = from[2] >= to[2] ? to : from, Width = Math.Max(0, (double)item["width"]), Depth = Math.Max(0, (double)item["depth"]),
                        Falls = Num(item["falls"]) ? Math.Max(0, (double)item["falls"]) : 0,
                    });
            return all;
        }
    }

    public sealed partial class LifeTown
    {
        /// <summary>The running water the scene's code has said (asked/streams); null: nobody has asked it.</summary>
        public List<LifeStream> Streams;
    }

    /// <summary>The machines part of the life code: life.machine (the people, places and animals it names written before it).</summary>
    static class LifeMachineCode
    {
        /// <summary>The kinds of work a machine does here so far, as life.make names them (its work).</summary>
        public static readonly string[] Works = { "grind", "saw", "pound", "pump", "blast", "hoist", "brew", "grow" };
        /// <summary>What more there is a use for here: light to work by, warmth, sound, going along (LifeWorld.MachinesDay, VehicleRow).</summary>
        static readonly string[] Others = { "light", "warm", "sound" };

        /// <summary>After LifeAnimalCode's prelude (which leaves __life_json).</summary>
        public const string Prelude = @"
do
local json, pcall, error, type, tostring, machine = __life_json, pcall, error, type, tostring, __life_machine
function life.machine(o)
  if type(o) ~= 'table' then error('life.machine takes a table: life.machine{ id = ""mill"", name = ""风磨"", owner = ""he"", at = ""mill"", drive = ""wind"", parts = { ""sails"", ""gear"", ""millstone"" } }', 2) end
  local ok, back = pcall(machine, json(o, 0))
  if not ok then error((tostring(back):gsub('^[^:]*prelude:%d+: ', '')), 2) end
  return o.id
end
end
";

        /// <summary>The parts as one machine, or null and why they do not go together.</summary>
        public static Machine Built(Nature nature, LifeMachineMade made, out string why)
        {
            var part = NatureWords.Chain(nature, made.Drive, made.Parts, out why);
            if (part == null)
                return null;
            if (Array.IndexOf(Works, part.Gives) < 0 && Array.IndexOf(Others, part.Gives) < 0)
            {
                why = $"its last part gives {part.Gives}, which is no work a machine does here; the work there is: " + string.Join(", ", nature.Laws.Where(l => Array.IndexOf(Works, l.Gives) >= 0).Select(l => $"{l.Id} (driven by {l.Takes}, does {l.Gives})"));
                return null;
            }
            return new Machine(part);
        }

        public static void Install(LuaSandbox lua, LifeTown town, Func<object, string, string> idOf)
        {
            lua.Register("__life_machine", a =>
            {
                var o = JToken.Parse(a.Length > 0 ? a[0] as string ?? "{}" : "{}") as JObject ?? new JObject();
                string Word(string key) => o[key]?.Type == JTokenType.String ? ((string)o[key]).Trim() : "";
                string id = idOf(Word("id").Length > 0 ? Word("id") : null, "life.machine"), what = $"life.machine \"{id}\"";
                LuaSandbox.HostError Wrong(string said) => new LuaSandbox.HostError(what + ": " + said);
                var odd = o.Properties().Select(p => p.Name).Where(n => !new[] { "id", "name", "owner", "users", "at", "drive", "parts", "animals", "wide", "fit", "point", "watts", "bar" }.Contains(n)).ToList();
                if (odd.Count > 0)
                    throw Wrong("no such field: " + string.Join(", ", odd));
                double Num(string key, double otherwise, double least, double most)
                {
                    var v = o[key];
                    if (v == null || v.Type == JTokenType.Null)
                        return otherwise;
                    double d = v.Type == JTokenType.Integer || v.Type == JTokenType.Float ? (double)v : throw Wrong(key + " is a number");
                    return d >= least && d <= most ? d : throw Wrong($"{key} is from {least} to {most}");
                }
                List<string> Words(string key) => o[key] == null || o[key].Type == JTokenType.Null ? new List<string>()
                    : o[key] is JArray list && list.All(x => x.Type == JTokenType.String) ? list.Select(x => (string)x).ToList() : throw Wrong(key + " is a list of ids");
                if (town.Things.Any(x => x.Id == id))
                    throw Wrong("written twice (or a life.thing has that id)");
                if (town.Person(Word("owner")) == null)
                    throw Wrong($"owner is the id of a person (no \"{Word("owner")}\")");
                if (town.Place(Word("at")) == null)
                    throw Wrong($"at is the place whose people work with it, written before it (no \"{Word("at")}\")");
                foreach (string user in Words("users"))
                    if (town.Person(user) == null)
                        throw Wrong($"users: no person \"{user}\"");
                var nature = town.Nature;
                var made = new LifeMachineMade { Drive = Word("drive"), Parts = Words("parts"), Animals = Words("animals"), Wide = Num("wide", 12, 1, 30), Fit = Num("fit", .4, .05, 1), Watts = Num("watts", 0, 0, 1e8), Bar = Num("bar", 1, .05, 50) };
                if (nature.Gift(made.Drive) == null)
                    throw Wrong("drive is what drives it: " + string.Join(", ", nature.Gifts.Select(g => g.Id)) + " (horse: any animal that pulls)");
                if (made.Drive == "horse" && made.Animals.Count == 0)
                    throw Wrong("animals: the ids of those that turn it (life.animal, written before it)");
                foreach (string animal in made.Animals)
                    if (!town.Animals.Any(x => x.Id == animal))
                        throw Wrong($"animals: no life.animal \"{animal}\" yet");
                var machine = Built(nature, made, out string why);
                if (machine == null)
                    throw Wrong(why);
                made.Work = machine.Main.Gives;
                // (As big as is worth it for a village, when the code does not say.)
                if (made.Drive != "wind" && made.Drive != "stream" && made.Drive != "horse")
                {
                    var size = made.Watts > 0 ? MachineWorks.Sum(nature, machine, new MachinePlace { Fit = made.Fit }, made.Watts, made.Bar)
                        : MachineWorks.Best(nature, machine, new MachinePlace { Fit = made.Fit }, s => s.Built > 3000 ? -s.Built : Math.Min(s.Gives, 3000) / 60 - s.Costs, out _);
                    if (size == null || size.Why.Length > 0)
                        throw Wrong("it does not go: " + (size?.Why ?? MachineWorks.Why(nature, machine, new MachinePlace { Fit = made.Fit })));
                    LifeWorld.Sized(made, machine, size);
                }
                double[] point = null;
                if (o["point"] is JArray p)
                    point = p.Count == 3 && p.All(x => x.Type == JTokenType.Integer || x.Type == JTokenType.Float) ? p.Select(x => (double)x).ToArray() : throw Wrong("point is {x, y, z}");
                town.Things.Add(new LifeNamedThing { Id = id, Kind = LifeNamedThing.MachineKind, Name = Word("name").Length > 0 ? Word("name") : id, Owner = Word("owner"), At = Word("at"), Users = Words("users"), Point = point, Machine = made });
                return null;
            });
        }
    }

    /// <summary>
    /// Machines at work in the town (Docs/Machines_Plan_20261223.md P1): whoever makes something by a kind of work (life.make work) at a
    /// place with a machine that does it makes it as many times faster as the machine is stronger than they are, as long as what drives it
    /// is there (the wind of the cell its sails stand in, the water of the stream by it, its animals not tired), and only as fast as they
    /// can feed it. It wears by the hours it runs, breaks at a part, and is mended as any thing with a name (LifeThings); while it stands,
    /// they work by hand as before. A town without machines is as it was.
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>What a man's arms give, watts; metres a second below which sails do not turn, above which they are reefed, and taken in.</summary>
        const double Man = 75, WindLeast = 3, WindFull = 9, WindMost = 11;
        /// <summary>Hours a day an animal walks in the gin.</summary>
        const double PullsADay = 8;

        readonly SortedDictionary<string, LifeMachineNow> _machines = new SortedDictionary<string, LifeMachineNow>(StringComparer.Ordinal);
        [LifeNotSaved] readonly Dictionary<string, Machine> _built = new Dictionary<string, Machine>(StringComparer.Ordinal);

        /// <summary>The machines there are.</summary>
        public IEnumerable<LifeNamedThing> Machines => _town.Things.Where(x => x.Machine != null);

        /// <summary>How a machine stands (null: it has not run yet).</summary>
        public LifeMachineNow MachineNow(string id) => _machines.TryGetValue(id ?? "", out var now) ? now : null;

        /// <summary>What a machine gives at a moment, watts of its work, were someone at it; or 0 and why.</summary>
        public double MachineGives(LifeNamedThing thing, double t, out string why)
        {
            why = "";
            var made = thing?.Machine;
            if (made == null)
                return 0;
            if (ThingState(thing.Id) != "good")
            {
                why = Tongue.S("坏了");
                return 0;
            }
            var nature = _town.Nature;
            var gift = nature.Gift(made.Drive);
            if (gift == null)
            {
                why = Tongue.S("再也推不动了");
                return 0;
            }
            var place = new MachinePlace { Fit = made.Fit };
            double watts = made.Watts;
            var at = thing.Point ?? _town.Place(thing.At)?.At ?? new double[3];
            switch (made.Drive)
            {
                case "wind":
                    double wind = SailWind(at, made.Wide, t);
                    if (wind < WindLeast || wind > WindMost)
                    {
                        why = wind < WindLeast ? Tongue.S("风太小") : Tongue.S("风太大，收了帆");
                        return 0;
                    }
                    wind = Math.Min(wind, WindFull);
                    watts = .6 * wind * wind * wind * Math.PI / 4 * made.Wide * made.Wide;
                    place.Gifts["wind"] = gift.At(watts, wind);
                    break;
                case "stream":
                    var stream = _town.Streams?.Where(s => s.Off(at[0], at[1]) <= 30).OrderByDescending(s => s.Flow * s.Head).FirstOrDefault();
                    if (stream == null || stream.Flow * stream.Head <= 0)
                    {
                        why = stream == null ? Tongue.S("旁边没有溪水") : Tongue.S("水是平的，没有落差");
                        return 0;
                    }
                    if (OutdoorsAt(t) < -4)
                    {
                        why = Tongue.S("水冻住了");
                        return 0;
                    }
                    // (Some goes by the wheel; a village's wheel takes no more than some ten kilowatts.)
                    watts = Math.Min(10000, 1000 * MachineWorks.G * .7 * stream.Flow * stream.Head);
                    place.Gifts["stream"] = gift.At(watts, stream.Head);
                    break;
                case "horse":
                    var able = made.Animals.Select(Creature).Where(c => c != null && !c.Gone && !c.Lost && c.Rider.Length == 0 && c.Flesh > .4 && c.Hurt < .5).ToList();
                    if (able.Count == 0)
                    {
                        why = Tongue.S("没有牲口拉");
                        return 0;
                    }
                    if (MachineNow(thing.Id) is LifeMachineNow now && now.Day == DayOf(t) && now.Pulled >= PullsADay)
                    {
                        why = Tongue.S("牲口累了");
                        return 0;
                    }
                    // (Two hundred watts for every man's strength it has: a horse six hundred.)
                    watts = able.Sum(c => 200 * (Species(c.Animal.Species)?.Strength ?? 0));
                    var horse = gift.At(watts, gift.Level);
                    horse.Whole = false;
                    place.Gifts["horse"] = horse;
                    break;
                case "hand":
                    // (Whoever is there turns it, as many as it was built for.)
                    int hands = Math.Max(1, _present.TryGetValue(thing.At, out var there) ? there.Count(x => x.State.Doing == "work" && !x.State.Walking) : 0);
                    watts = Math.Min(Math.Max(75, made.Watts), 75 * hands);
                    break;
            }
            if (Natural)
            {
                place.Now = WhenIs(t);
                place.Gravity = _town.Rules[LifeRules.Gravity];
                if (made.Has != null)
                    place.Has = new HashSet<string>(made.Has, StringComparer.Ordinal);
            }
            if (made.Burns > 0 && FuelLeft(thing) < made.Burns * .25)
            {
                why = Tongue.S("没有烧的了");
                return 0;
            }
            if (!_built.TryGetValue(thing.Id, out var machine) || machine == null)
                _built[thing.Id] = machine = LifeMachineCode.Built(nature, made, out _);
            if (machine == null || watts <= 0)
                return 0;
            var sum = MachineWorks.Sum(nature, machine, place, watts, made.Bar);
            if (sum.Why.Length == 0)
                lock (_turning)
                    _turning[thing.Id] = sum.Parts.Where(p => p.Part.Law != null).GroupBy(p => p.Part.Law.Id).ToDictionary(g => g.Key, g => g.First().Level);
            why = sum.Why;
            return sum.Why.Length > 0 ? 0 : sum.Gives;
        }

        // The wind on the sails: the town's, as much of it as gets to where they turn (over the roofs round it, in the cells).
        double SailWind(double[] at, double wide, double t)
        {
            double speed = HasWeather ? WeatherAt(t).WindSpeed : 0;
            if (_wind == null || _wind.Speed <= 0 || !_cellGrid.ColumnAt(at[0], at[1], out int x, out int y))
                return speed;
            SettleWind();
            int z = _wind.TopOf(x, y) + 1 + (int)Math.Ceiling(wide / 2);
            return z >= _cellGrid.Nz ? speed : speed * Math.Min(1.3, _wind.Open(x, y, z));
        }

        // How many times as fast as by hand a way of making goes over these hours, by the machine there; the machine worn by them, till
        // what there is to work on (so many hours by hand) is done.
        double MachineTimes(Resident r, LifeMake m, double hours, double t, double enough)
        {
            if (m.Work.Length == 0 || hours <= 0)
                return 1;
            string at = r.State.Place;
            LifeNamedThing best = null;
            double gives = 0;
            foreach (var x in _town.Things)
                if (x.Machine != null && x.At == at && x.Machine.Work == m.Work && MachineGives(x, t, out _) is double w && (best == null || w > gives))
                    (best, gives) = (x, w);
            if (best == null)
                return 1;
            // As many as work with it share it.
            int hands = _present.TryGetValue(at, out var here) ? Math.Max(1, here.Count(x => x.State.Doing == "work" && !x.State.Walking && MakesOf(x.State.Person).Any(y => y.Work == m.Work))) : 1;
            double did = 0;
            int parts = Math.Max(1, (int)Math.Ceiling(hours * 2 - 1e-9));
            double part = hours / parts;
            for (int i = 0; i < parts && did < enough; ++i)
            {
                double from = t - (hours - i * part) * Hour, times = 1;
                double w = MachineGives(best, from + part / 2 * Hour, out string why) / hands / (best.Machine.Drive == "hand" ? HandsLose : 1);
                if (w > Man)
                    times = 1 / (m.Tend + (1 - m.Tend) * Man / w);
                double took = Math.Min(part, (enough - did) / times);
                did += times * took;
                Ran(best, from, from + took * Hour, w > Man, w > Man ? w * hands / Man : 0, why.Length > 0 ? why : Tongue.S("劲太小"));
            }
            return did / hours;
        }

        // A stretch of time someone is at a machine, counted once however many are.
        void Ran(LifeNamedThing thing, double from, double to, bool runs, double men, string why)
        {
            if (!_machines.TryGetValue(thing.Id, out var now))
                _machines[thing.Id] = now = new LifeMachineNow();
            double h = (to - Math.Max(from, now.Till)) / Hour;
            if (h <= 1e-9)
                return;
            now.Till = to;
            var days = GoodsDay(to - Minute).Machines;
            if (!days.TryGetValue(thing.Id, out var day))
                days[thing.Id] = day = new LifeMachineDay();
            if (!runs)
            {
                day.Stood += h;
                day.Why = why;
                return;
            }
            day.Ran += h;
            if (thing.Machine.Burns > 0)
                BurnFuel(thing, thing.Machine.Burns * h);
            day.Men += men * h;
            now.Ran += h;
            // Some three hundred hours between breakdowns, more of one truly made; no two alike.
            now.Worn += h / (300 * (.5 + thing.Machine.Fit) * (.6 + .8 * Hash(0x3A71, _town.Things.IndexOf(thing), now.Broke, 611)));
            if (now.Day != DayOf(to - Minute))
            {
                now.Day = DayOf(to - Minute);
                now.Pulled = 0;
            }
            now.Pulled += h;
        }

        /// <summary>Machines worn through give way (Advance, before each thing that happens): at the part nearest it, else at one of those that move.</summary>
        void MachinesUpTo(double t)
        {
            if (_machines.Count == 0)
                return;
            foreach (var kv in _machines.ToList())
            {
                if (kv.Value.Worn < 1)
                    continue;
                kv.Value.Worn = 0;
                int n = kv.Value.Broke++;
                var parts = Thing(kv.Key)?.Machine?.Parts;
                if (parts != null && parts.Count > 0 && Bursts(Thing(kv.Key), n, t))
                    continue;
                if (parts != null && parts.Count > 0)
                    Break(kv.Key, Tongue.F($"{_town.Nature.Law(parts[(int)(Hash(0x3A72, _town.Things.IndexOf(Thing(kv.Key)), n, 612) * parts.Count)].Split('+')[0])?.Name}坏了"), t);
            }
        }

        // How fast each part of a machine goes (turns or strokes a minute, by its law) when it was last looked at.
        [LifeNotSaved] readonly Dictionary<string, Dictionary<string, double>> _turning = new Dictionary<string, Dictionary<string, double>>(StringComparer.Ordinal);

        /// <summary>How fast each part of a machine goes now (turns or strokes a minute, by its law's id); null: it stands. For the picture.</summary>
        public IReadOnlyDictionary<string, double> MachineTurns(LifeNamedThing thing)
        {
            if (thing?.Machine == null || MachineGives(thing, Now, out _) <= 0)
                return null;
            lock (_turning)
                return _turning.TryGetValue(thing.Id, out var t) ? t : null;
        }

        /// <summary>Where a machine stands (metres): its point, else before its place, each beside the last.</summary>
        public double[] MachineStands(LifeNamedThing thing)
        {
            if (thing.Point != null)
                return thing.Point;
            var place = _town.Place(thing.At);
            if (place?.At == null)
                return null;
            int k = _town.Things.Where(x => x.Machine != null && !x.Vehicle && x.At == thing.At).ToList().IndexOf(thing);
            double face = place.Face * Math.PI / 180, off = 3.5, side = (k + 1) / 2 * 5 * (k % 2 == 0 ? 1 : -1);
            return new[] { place.At[0] + Math.Cos(face) * off - Math.Sin(face) * side, place.At[1] + Math.Sin(face) * off + Math.Cos(face) * side, place.At[2] };
        }

        /// <summary>A vehicle of the town's own making that does not go now: one of its laws holds only at night, in rain ...</summary>
        bool NotNow(LifeNamedThing thing, double t)
        {
            if (thing.Machine == null || !Natural)
                return false;
            var when = _town.Nature.Gift(thing.Machine.Drive)?.When ?? NatureWhen.Always;
            foreach (string part in PartsOf(thing.Machine))
                when |= _town.Nature.Law(part)?.When ?? NatureWhen.Always;
            return (when & ~WhenIs(t)) != 0;
        }

        // The smoke of the machines that burn something, over where each stands.
        void MachinesSmoke(double t)
        {
            foreach (var x in _town.Things)
            {
                if (x.Machine == null || x.Machine.Burns <= 0 || x.Vehicle || !(MachineStands(x) is double[] at) || !_cellGrid.CellAt(at[0], at[1], at[2] + 1, out int cx, out int cy, out int cz) || !ChimneyTop(_cellGrid, cx, cy, cz, out int sx, out int sy, out int sz))
                    continue;
                _fire.SetChimney("machine." + x.Id, sx, sy, sz, MachineGives(x, t, out _) > 0 ? HearthSmoke * _town.Rules[LifeRules.SmokeAmount] * Math.Min(6, .5 + x.Machine.Burns / 10) : 0);
            }
        }

        /// <summary>What is lost of a hand's strength at such work without a machine: how much of it ends up in what is worked on.</summary>
        const double HandsLose = .3;

        /// <summary>A machine as big as this was worked out to be.</summary>
        internal static void Sized(LifeMachineMade made, Machine machine, MachineSum sum)
        {
            made.Watts = sum.Parts.Where(p => p.Part.Gift != null).Select(p => p.In).DefaultIfEmpty(0).Max();
            made.Bar = sum.Parts.Where(p => p.Part.Law?.Stands != null).Select(p => p.Level).DefaultIfEmpty(1).Max();
            (made.Burns, made.Kilograms, made.Usual, made.Strain) = (sum.Burns, sum.Kilograms, sum.Gives, sum.Parts.Select(p => p.Strain).DefaultIfEmpty(0).Max());
            made.Fuel = machine.All().Where(p => p.Gift != null && p.Gift.Weighs > 0).Select(p => p.Gift.Id).FirstOrDefault() ?? "";
        }

        /// <summary>What holds at a moment, as a law asks (night, rain, cold ...).</summary>
        public NatureWhen WhenIs(double t)
        {
            double hour = HourOf(t), out_ = OutdoorsAt(t);
            return (hour >= 6 && hour < 18 ? NatureWhen.Day : NatureWhen.Night) | (HasWeather && WeatherAt(t).Wet ? NatureWhen.Rain : NatureWhen.Dry) | (out_ < 5 ? NatureWhen.Cold : 0) | (out_ > 15 ? NatureWhen.Warm : 0);
        }

        // Whose stock a machine burns out of: its owner's, else whoever works with it.
        IEnumerable<Resident> Feeds(LifeNamedThing x) => new[] { x.Owner }.Concat(x.Users).Select(Find).Where(r => r != null && !r.Gone);

        double FuelLeft(LifeNamedThing x) => Feeds(x).Sum(r => _town.Goods.Where(g => StuffOf(g) == x.Machine.Fuel).Sum(g => Have(r.State.Stock, g.Id) * KilogramsEach(g)));

        void BurnFuel(LifeNamedThing x, double kilograms)
        {
            foreach (var r in Feeds(x))
                foreach (var g in _town.Goods)
                    if (kilograms > 1e-9 && StuffOf(g) == x.Machine.Fuel && Have(r.State.Stock, g.Id) is double have && have > 0)
                    {
                        double take = Math.Min(have, kilograms / KilogramsEach(g));
                        Add(r.State.Stock, g.Id, -take);
                        kilograms -= take * KilogramsEach(g);
                    }
        }

        // The day's end for the machines: fuel laid in for the ones that burn; what a sounding one does for those by it.
        void MachinesDay(int day, double t)
        {
            foreach (var x in _town.Things.ToList())
            {
                // Broken two days and not seen to (its owner is past work, or never gets to where the mender is): the mender is sent for.
                if (x.Machine != null && x.OfTheWorld && _things.TryGetValue(x.Id, out var ill) && ill.State == "broken" && t - ill.Since >= 2 * Day
                    && Find(x.Owner) is Resident whose && !whose.Gone && MenderOf(x) is LifeMend rule && Find(rule.By) is Resident hand && !hand.Gone)
                    StartMending(x, rule, whose, hand, t, hand == whose ? 0 : rule.Price);
                if (x.Machine == null || ThingState(x.Id) != "good")
                    continue;
                if (x.Machine.Burns > 0 && !x.Vehicle && Find(x.Owner) is Resident r && !r.Gone && FuelLeft(x) < x.Machine.Burns * 8 && FuelFor(x.Machine.Fuel) is LifeGoods fuel)
                {
                    double price = PriceToGet(r, fuel.Id), n = Math.Ceiling(Math.Min(x.Machine.Burns * 10 / KilogramsEach(fuel), double.IsInfinity(price) ? 0 : r.State.Money * .3 / Math.Max(.01, price)));
                    if (n >= 1 && Get(r, fuel.Id, n))
                        Add(r.State.Stock, fuel.Id, n);
                }
                if (x.Machine.Work == "sound" && MachineGives(x, t, out _) > 1)
                {
                    foreach (var p in _people)
                        if (!p.Gone && (p.State.Person.Work == x.At || p.State.Person.Home == x.At))
                            p.State.Mood = Math.Min(1, p.State.Mood + .08);
                    Ran(x, t - Hour, t, true, 1, "");
                }
            }
        }

        // What a machine at someone's home or work does for them now (light, warmth): watts of it.
        double MachineAt(Resident r, string work)
        {
            if (!Natural)
                return 0;
            double most = 0;
            foreach (var x in _town.Things)
                if (x.Machine != null && x.Machine.Work == work && (x.At == r.State.Place || x.At == r.State.Person.Work || x.At == r.State.Person.Home))
                    most = Math.Max(most, MachineGives(x, Now, out _));
            return most;
        }

        // One under pressure that gives way may burst: whoever is by it is hurt, and what burns there catches.
        bool Bursts(LifeNamedThing x, int n, double t)
        {
            if (x?.Machine == null || x.Machine.Strain <= 0 || Hash(0x3A73, _town.Things.IndexOf(x), n, 613) >= x.Machine.Strain * x.Machine.Strain)
                return false;
            Break(x.Id, Tongue.S("炸了"), t);
            if (_present.TryGetValue(x.At, out var here))
                foreach (var r in here.Where(r => r != _player && Hash(r.Index, n, StringHash(x.Id), 614) < .6).ToList())
                {
                    string id = r.State.Person.Id;
                    _sickUntil[id] = Math.Max(_sickUntil.TryGetValue(id, out double until) ? until : 0, t + 6 * Day);
                    if (Aging)
                        r.State.Health = Math.Max(.05, r.State.Health - .35);
                    Note(t, Tongue.F($"{Name(id)}被{x.Name}炸伤了"));
                }
            string building = _town.Place(x.At)?.Building ?? "";
            if (building.Length > 0 && x.Machine.Fuel.Length > 0)
                SetAlight(building, "machine", x.Owner, t);
            return true;
        }

        // How hot a fire gets with a powered bellows on it: no hotter than such a fire gets however hard it is blown.
        double Blown(LifePlace place, double heat)
        {
            if (heat <= 0 || heat >= BlownMost)
                return heat;
            foreach (var x in _town.Things)
                if (x.Machine != null && x.At == place.Id && x.Machine.Work == "blast")
                    heat = Math.Max(heat, heat + (BlownMost - heat) * (1 - Math.Exp(-Math.Max(0, MachineGives(x, Now, out _) - Man) / 1000)));
            return heat;
        }

        /// <summary>Degrees a charcoal fire gets to with all the air it can take.</summary>
        const double BlownMost = 1600;

        // The bellows running for whoever works at a hot fire.
        void Blows(Resident r, double hours, double t)
        {
            foreach (var x in _town.Things)
                if (x.Machine != null && x.At == r.State.Place && x.Machine.Work == "blast")
                {
                    double w = MachineGives(x, t, out string why);
                    Ran(x, t - hours * Hour, t, w > Man, w / Man, why.Length > 0 ? why : Tongue.S("劲太小"));
                }
        }

        // The water a powered pump near a fire throws, litres a second eight metres up (0: none runs within sixty metres).
        double Pumped(double[] at, double t, out LifeNamedThing pump)
        {
            pump = null;
            double most = 0;
            foreach (var x in _town.Things)
                if (x.Machine != null && x.Machine.Work == "pump" && (x.Point ?? _town.Place(x.At)?.At) is double[] stands && Far2(stands, at) <= 3600
                    && MachineGives(x, t, out _) / (MachineWorks.G * 8) is double litres && litres > most)
                    (pump, most) = (x, litres);
            return most;
        }

        /// <summary>How a machine does now, in words: 转着，顶 12 个人; 停着，风太小.</summary>
        public string MachineWords(LifeNamedThing thing)
        {
            // (What goes about gives what it gives when somebody drives it.)
            if (thing.Vehicle)
            {
                var row = VehicleKind(thing.Kind);
                return ThingState(thing.Id) != "good" ? Tongue.S("坏了") : row == null ? Tongue.S("走不了") : Tongue.F($"载 {thing.Machine.Load:0} 公斤，一小时走 {thing.Machine.Speed * 3.6:0.#} 公里{(thing.Machine.Floats ? Tongue.S("，离地") : "")}");
            }
            double w = MachineGives(thing, Now, out string why);
            return w > Man || Natural && w > 1 ? Tongue.F($"转得动，顶 {(w / Man < 9.5 && Natural ? Math.Round(w / Man, 1) : Math.Round(w / Man))} 个人") : Tongue.F($"停着，{(why.Length > 0 ? why : Tongue.S("劲太小"))}");
        }

        // The day's machines, a line of the town log.
        string MachineLines(LifeGoodsDay d) => Tongue.F($"  机器：{string.Join(Tongue.S("；"), d.Machines.Select(kv => Tongue.F($"{(Thing(kv.Key)?.Name ?? kv.Key)}{(kv.Value.Ran > 0 ? Tongue.F($"转了 {kv.Value.Ran:0.#} 个钟头（顶 {kv.Value.Men / kv.Value.Ran:0} 个人）") : Tongue.S("没转"))}{(kv.Value.Stood > .05 ? Tongue.F($"，停了 {kv.Value.Stood:0.#} 个钟头：{kv.Value.Why}") : "")}", "ran")))}\n");
    }
}
