using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GenerationGame.Lua;
using GenerationGame.Text;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// What a kind of vehicle is like (Docs/CreaturesAndVehicles_Plan_20261221.md 7.1): the program knows five ways of going (legs are an
    /// animal's own; wheels, rail, water, air), and reads the same few numbers of any of them. Open like the species: the common ones, over
    /// them the town's code's (life.vehicle), over that the god's (rules.json).
    /// </summary>
    public sealed class LifeVehicleKind
    {
        public string Id = "", Name = "", Who = "";
        /// <summary>How it goes: wheels, rail, water, air. By what: rider (whoever is on it tires), draught (animals pull it: Needs), engine (burns Fuel), wind.</summary>
        public string Goes = "wheels", By = "rider";
        /// <summary>Where: narrow (wherever people walk), wide (streets a cart fits), rail, water, air.</summary>
        public string Road = "wide";
        public SortedDictionary<string, int> Needs = new SortedDictionary<string, int>(StringComparer.Ordinal);
        public int Seats = 1;
        /// <summary>Loads it holds (a load: what a docker takes on a shoulder), metres a second, metres a second more each second, the least circle it turns in (metres).</summary>
        public double Holds, Speed = 2, Quickens = 1, Turns = 4;
        /// <summary>What an engine burns (goods; "" nothing counted) and how much of it a kilometre; how much its tank takes.</summary>
        public string Fuel = "";
        public double Burns = .5, Tank = 10;
        /// <summary>Metres it is heard; how big it is (long, wide, high).</summary>
        public double Loud, Long = 2, Wide = 1, High = 1.5;
        /// <summary>Two wheels: leans into a turn. In the air: straight up and down, or a run of so many metres first.</summary>
        public bool Leans;
        public string Lifts = "straight";
        public double Runway;

        public static readonly string[] Ways = { "wheels", "rail", "water", "air" }, Bys = { "rider", "draught", "engine", "wind" }, Roads = { "narrow", "wide", "rail", "water", "air" }, Liftings = { "straight", "runway" };

        LifeVehicleKind Copy()
        {
            var c = (LifeVehicleKind)MemberwiseClone();
            c.Needs = new SortedDictionary<string, int>(Needs, StringComparer.Ordinal);
            return c;
        }

        static readonly (string Key, double Least, double Most, Func<LifeVehicleKind, double> Get, Action<LifeVehicleKind, double> Set)[] Numbers =
        {
            ("seats", 1, 200, k => k.Seats, (k, v) => k.Seats = (int)Math.Round(v)), ("holds", 0, 5000, k => k.Holds, (k, v) => k.Holds = v), ("speed", .2, 120, k => k.Speed, (k, v) => k.Speed = v),
            ("quickens", .05, 30, k => k.Quickens, (k, v) => k.Quickens = v), ("turns", .3, 400, k => k.Turns, (k, v) => k.Turns = v), ("burns", 0, 100, k => k.Burns, (k, v) => k.Burns = v),
            ("tank", .1, 1000, k => k.Tank, (k, v) => k.Tank = v), ("loud", 0, 2000, k => k.Loud, (k, v) => k.Loud = v), ("long", .3, 120, k => k.Long, (k, v) => k.Long = v), ("wide", .2, 40, k => k.Wide, (k, v) => k.Wide = v),
            ("high", .2, 60, k => k.High, (k, v) => k.High = v), ("runway", 0, 4000, k => k.Runway, (k, v) => k.Runway = v),
        };

        public static IEnumerable<string> Fields => new[] { "id", "like", "name", "who", "goes", "by", "road", "needs", "fuel", "leans", "lifts" }.Concat(Numbers.Select(n => n.Key));

        /// <summary>What is said over what it is; out of range is held to it, and said in the notes. A FormatException, saying what there is, at what does not read.</summary>
        public LifeVehicleKind With(JObject said, List<string> notes = null)
        {
            var k = Copy();
            string Word(JToken v, string key) => v.Type == JTokenType.String ? ((string)v).Trim() : throw new FormatException(key + " is words (a string)");
            string One(JToken v, string[] known, string key) => Array.IndexOf(known, Word(v, key)) >= 0 ? Word(v, key) : throw new FormatException($"{key} is one of {string.Join(", ", known)}");
            foreach (var p in said.Properties())
            {
                var v = p.Value;
                if (p.Name == "id" || p.Name == "like" || v.Type == JTokenType.Null)
                    continue;
                var number = Numbers.FirstOrDefault(n => n.Key == p.Name);
                if (number.Key != null)
                {
                    // (holds = { load = 10 } as well as holds = 10.)
                    if (p.Name == "holds" && v is JObject what)
                        v = what["load"] ?? new JValue(0);
                    if (v.Type != JTokenType.Integer && v.Type != JTokenType.Float)
                        throw new FormatException(p.Name + " is a number");
                    double held = Math.Max(number.Least, Math.Min(number.Most, (double)v));
                    if (held != (double)v)
                        notes?.Add($"{Id}: {p.Name} {((double)v).ToString("0.###", CultureInfo.InvariantCulture)} held to {held.ToString("0.###", CultureInfo.InvariantCulture)}");
                    number.Set(k, held);
                    continue;
                }
                switch (p.Name)
                {
                    case "name": k.Name = Word(v, "name"); break;
                    case "who": k.Who = Word(v, "who"); break;
                    case "goes":
                        k.Goes = One(v, Ways, "goes");
                        if (said["road"] == null)
                            k.Road = k.Goes == "wheels" ? k.Road == "narrow" ? "narrow" : "wide" : k.Goes;
                        break;
                    case "by": k.By = One(v, Bys, "by"); break;
                    case "road": k.Road = One(v, Roads, "road"); break;
                    case "lifts": k.Lifts = One(v, Liftings, "lifts"); break;
                    case "fuel": k.Fuel = Word(v, "fuel"); break;
                    case "leans": k.Leans = v.Type == JTokenType.Boolean ? (bool)v : throw new FormatException("leans is true or false"); break;
                    case "needs":
                        k.Needs.Clear();
                        if (v is JObject needs)
                            foreach (var n in needs.Properties())
                                k.Needs[n.Name] = n.Value.Type == JTokenType.Integer || n.Value.Type == JTokenType.Float ? Math.Max(1, Math.Min(12, (int)Math.Round((double)n.Value))) : throw new FormatException("needs is a table of animals and how many: { horse = 1 }");
                        else if (!(v is JArray none && none.Count == 0))
                            throw new FormatException("needs is a table of animals and how many: { horse = 1 }");
                        break;
                    default:
                        throw new FormatException($"no such field \"{p.Name}\"; there are {string.Join(", ", Fields)}");
                }
            }
            if (k.Name.Length == 0)
                k.Name = k.Id;
            return k;
        }

        public JObject Json()
        {
            var o = new JObject { ["id"] = Id, ["name"] = Name, ["goes"] = Goes, ["by"] = By, ["road"] = Road };
            foreach (var n in Numbers)
                o[n.Key] = Math.Round(n.Get(this), 3);
            o["leans"] = Leans;
            if (Goes == "air")
                o["lifts"] = Lifts;
            if (Needs.Count > 0)
                o["needs"] = new JObject(Needs.Select(n => new JProperty(n.Key, n.Value)));
            if (Fuel.Length > 0)
                o["fuel"] = Fuel;
            if (Who.Length > 0)
                o["who"] = Who;
            return o;
        }

        static readonly Dictionary<string, LifeVehicleKind> Table = new Dictionary<string, LifeVehicleKind>(StringComparer.Ordinal);
        static readonly List<string> Order = new List<string>();

        static void Common(string id, string name, string goes, string by, string road, int seats, double holds, double speed, double quickens, double turns, double @long, double wide, double high, double loud = 10,
            string needs = "", string fuel = "", double burns = .5, double tank = 10, bool leans = false, string lifts = "straight", double runway = 0)
        {
            var k = new LifeVehicleKind
            {
                Id = id, Name = name, Goes = goes, By = by, Road = road, Seats = seats, Holds = holds, Speed = speed, Quickens = quickens, Turns = turns, Long = @long, Wide = wide, High = high, Loud = loud, Fuel = fuel, Burns = burns,
                Tank = tank, Leans = leans, Lifts = lifts, Runway = runway,
            };
            foreach (string n in needs.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                k.Needs[n.Split('=')[0]] = int.Parse(n.Split('=')[1], CultureInfo.InvariantCulture);
            Table[id] = k;
            Order.Add(id);
        }

        static LifeVehicleKind()
        {
            Common("handcart", Tongue.S("手推车"), "wheels", "rider", "narrow", 1, 3, 1.1, 1, 1.5, 1.8, .9, 1);
            Common("wheelbarrow", Tongue.S("独轮车"), "wheels", "rider", "narrow", 1, 2, 1.1, 1, 1, 1.5, .7, .8);
            Common("wagon", Tongue.S("货运马车"), "wheels", "draught", "wide", 2, 10, 2.5, .8, 5, 3.2, 1.5, 1.8, 40, "horse=1");
            Common("carriage", Tongue.S("马车"), "wheels", "draught", "wide", 5, 2, 3.5, 1, 6, 3.4, 1.6, 2.3, 40, "horse=2");
            Common("oxcart", Tongue.S("牛车"), "wheels", "draught", "wide", 2, 14, 1.2, .5, 5, 3, 1.5, 1.6, 30, "cow=1");
            Common("sledge", Tongue.S("雪橇"), "wheels", "draught", "wide", 2, 6, 3, .8, 5, 2.6, 1.2, 1, 10, "horse=1");
            Common("bicycle", Tongue.S("自行车"), "wheels", "rider", "narrow", 1, .5, 4.5, 1.5, 2.2, 1.75, .6, 1.05, 3, leans: true);
            Common("tricycle", Tongue.S("三轮车"), "wheels", "rider", "narrow", 2, 3, 3.2, 1, 2.5, 2.3, .95, 1.1, 3);
            Common("motorbike", Tongue.S("摩托车"), "wheels", "engine", "narrow", 2, 1, 14, 4, 3.5, 2.1, .8, 1.2, 150, fuel: "petrol", burns: .3, tank: 12, leans: true);
            Common("car", Tongue.S("汽车"), "wheels", "engine", "wide", 4, 3, 14, 3, 5.5, 4.2, 1.8, 1.5, 120, fuel: "petrol", burns: .7, tank: 40);
            Common("truck", Tongue.S("卡车"), "wheels", "engine", "wide", 3, 60, 11, 1.8, 8, 7, 2.3, 2.9, 160, fuel: "petrol", burns: 2, tank: 100);
            Common("bus", Tongue.S("公共汽车"), "wheels", "engine", "wide", 40, 5, 11, 1.5, 9, 10, 2.5, 3, 160, fuel: "petrol", burns: 2.5, tank: 150);
            Common("train", Tongue.S("火车"), "rail", "engine", "rail", 80, 400, 14, .4, 60, 40, 2.8, 3.8, 400, fuel: "coal", burns: 12, tank: 1000);
            Common("tram", Tongue.S("电车"), "rail", "engine", "rail", 40, 5, 7, .8, 18, 10, 2.3, 3.3, 80);
            Common("rowboat", Tongue.S("划艇"), "water", "rider", "water", 3, 3, 1.4, .6, 3, 3.8, 1.4, .8, 5);
            Common("boat", Tongue.S("渔船"), "water", "wind", "water", 4, 12, 2.6, .4, 9, 8, 2.6, 7, 8);
            Common("sailboat", Tongue.S("单桅船"), "water", "wind", "water", 4, 20, 3.2, .4, 11, 10, 3, 11, 8);
            Common("ship", Tongue.S("大帆船"), "water", "wind", "water", 30, 800, 4, .15, 60, 34, 8, 28, 30);
            Common("ferry", Tongue.S("渡船"), "water", "engine", "water", 40, 40, 4, .3, 25, 16, 5, 6, 120, fuel: "coal", burns: 6, tank: 200);
            Common("steamer", Tongue.S("轮船"), "water", "engine", "water", 100, 2000, 6, .15, 90, 50, 9, 18, 400, fuel: "coal", burns: 40, tank: 5000);
            Common("balloon", Tongue.S("热气球"), "air", "engine", "air", 3, 2, 3, .5, 6, 12, 12, 18, 60, fuel: "coal", burns: 1, tank: 20);
            Common("airship", Tongue.S("飞艇"), "air", "engine", "air", 20, 60, 14, .5, 60, 60, 16, 20, 250, fuel: "petrol", burns: 5, tank: 400);
            Common("aeroplane", Tongue.S("飞机"), "air", "engine", "air", 2, 2, 40, 6, 60, 8, 10, 2.8, 500, fuel: "petrol", burns: 1.5, tank: 120, lifts: "runway", runway: 120);
        }

        public static IReadOnlyList<string> CommonIds => Order;

        public static LifeVehicleKind CommonOf(string id) => Table.TryGetValue(id ?? "", out var k) ? k : null;

        /// <summary>A kind as a world has it: the common one (or the one it is said to be like), with what the town's code and then the god say.</summary>
        public static LifeVehicleKind Made(string id, IEnumerable<JObject> said, Func<string, LifeVehicleKind> other = null, List<string> notes = null)
        {
            var words = said.Where(o => o != null).ToList();
            string like = words.Select(o => o["like"]?.Type == JTokenType.String ? ((string)o["like"]).Trim() : "").LastOrDefault(x => x.Length > 0) ?? "";
            var from = CommonOf(id);
            if (like.Length > 0 && like != id)
                from = other?.Invoke(like) ?? CommonOf(like) ?? throw new FormatException($"like \"{like}\": there is no such vehicle; there are {string.Join(", ", Order)}");
            if (from == null)
            {
                if (words.Count == 0)
                    return null;
                from = new LifeVehicleKind();
            }
            var made = from.Copy();
            if (made.Id != id)
            {
                made.Id = id;
                made.Name = id;
            }
            foreach (var o in words)
                made = made.With(o, notes);
            return made;
        }
    }

    /// <summary>
    /// A line (life.line): a vehicle that comes by the clock: from outside to a place and off again (a train, a coach, an airliner; the
    /// ship from outside is one, life.ship), or round some stops in the town, where people get on and off for a fare. One on rails may come
    /// from the next town of the land and go on to another (LifeRails).
    /// </summary>
    public sealed partial class LifeRunLine
    {
        public string Id = "", Name = "", Vehicle = "";
        /// <summary>Where it stops, in order (one: it comes from outside, stands there, goes).</summary>
        public List<string> Stops = new List<string>();
        /// <summary>Every how many days; at which hours it sets off from the first stop (or comes in from outside); minutes it stands at each; what a ride costs.</summary>
        public int Every = 1;
        public List<double> Hours = new List<double>();
        public double Stays = 20, Fare = 1;
        /// <summary>Where it stands at its first stop, and which way its front points (null, NaN: whoever shows it finds room by the place).</summary>
        public double[] Point;
        public double Face = double.NaN;
    }

    public sealed partial class LifeTown
    {
        public SortedDictionary<string, JObject> VehiclesSaid = new SortedDictionary<string, JObject>(StringComparer.Ordinal);
        public List<LifeRunLine> Lines = new List<LifeRunLine>();

        /// <summary>A kind of vehicle as this town has it, with what its rules say of it; null: none of that name.</summary>
        public LifeVehicleKind VehicleAs(string id)
        {
            if (string.IsNullOrEmpty(id))
                return null;
            VehiclesSaid.TryGetValue(id, out var code);
            var rules = Rules.Vehicles.TryGetValue(id, out var said) ? said : null;
            return LifeVehicleKind.Made(id, new[] { code, rules }, other => other == id ? null : VehicleAs(other));
        }
    }

    /// <summary>The vehicles part of the life code: life.vehicle, life.line (life.thing takes any vehicle's kind).</summary>
    static class LifeVehicleCode
    {
        /// <summary>After LifeAnimalCode's prelude (which leaves __life_json).</summary>
        public const string Prelude = @"
do
local json, pcall, error, type, tostring = __life_json, pcall, error, type, tostring
local function add(name, example, f)
  life[name] = function(o)
    if type(o) ~= 'table' then error('life.' .. name .. ' takes a table: ' .. example, 2) end
    local ok, back = pcall(f, json(o, 0))
    if not ok then error((tostring(back):gsub('^[^:]*prelude:%d+: ', '')), 2) end
    return o.id
  end
end
add('vehicle', 'life.vehicle{ id = ""wagon"", name = ""货运马车"", seats = 2 }', __life_vehicle)
add('line', 'life.line{ id = ""train"", vehicle = ""train"", at = ""station"", hours = { 9, 17 }, stays = 20 }', __life_line)
end
";

        public static void Install(LuaSandbox lua, LifeTown town, Func<object, string, string> idOf)
        {
            LuaSandbox.HostFunction Over(string what, Action<JObject, string> take) => a =>
            {
                try
                {
                    var o = JToken.Parse(a.Length > 0 ? a[0] as string ?? "{}" : "{}") as JObject ?? new JObject();
                    take(o, idOf(o["id"]?.Type == JTokenType.String ? (string)o["id"] : null, what));
                }
                catch (FormatException e)
                {
                    throw new LuaSandbox.HostError(what + ": " + e.Message);
                }
                return null;
            };
            lua.Register("__life_vehicle", Over("life.vehicle", (o, id) =>
            {
                if (town.VehiclesSaid.ContainsKey(id))
                    throw new FormatException($"\"{id}\" is written twice");
                town.TakeColours(o, id);
                LifeVehicleKind.Made(id, new[] { o }, town.VehicleAs);
                town.VehiclesSaid[id] = o;
            }));
            lua.Register("__life_line", Over("life.line", (o, id) =>
            {
                var odd = o.Properties().Select(p => p.Name).Where(n => !LineFields.Contains(n)).ToList();
                if (odd.Count > 0)
                    throw new FormatException($"no such field: {string.Join(", ", odd)}; there are {string.Join(", ", LineFields)}");
                if (town.Lines.Any(l => l.Id == id))
                    throw new FormatException($"\"{id}\" is written twice");
                double Num(string key, double otherwise) => o[key] == null || o[key].Type == JTokenType.Null ? otherwise : o[key].Type == JTokenType.Integer || o[key].Type == JTokenType.Float ? (double)o[key] : throw new FormatException(key + " is a number");
                var line = new LifeRunLine { Id = id, Name = o["name"]?.ToString() ?? "", Vehicle = o["vehicle"]?.ToString() ?? "", Every = Math.Max(1, (int)Num("every", 1)), Stays = Math.Max(1, Math.Min(600, Num("stays", 20))), Fare = Math.Max(0, Num("fare", 1)) };
                var kind = town.VehicleAs(line.Vehicle) ?? throw new FormatException($"\"{id}\": vehicle is one written before it (life.vehicle) or a common one ({string.Join(", ", LifeVehicleKind.CommonIds)})");
                if (line.Name.Length == 0)
                    line.Name = kind.Name;
                if (o["at"] != null)
                    line.Stops.Add(o["at"].ToString());
                if (o["stops"] is JArray stops)
                    line.Stops.AddRange(stops.Select(s => s.ToString()));
                if (line.Stops.Count == 0)
                    throw new FormatException($"\"{id}\" needs where it stops: at (from outside), or stops (round the town)");
                foreach (string stop in line.Stops)
                    if (town.Place(stop) == null)
                        throw new FormatException($"\"{id}\": no place \"{stop}\" yet (write life.place first)");
                line.Hours = (o["hours"] is JArray hours ? hours : o["hours"] != null ? new JArray(o["hours"]) : new JArray(9)).Where(h => h.Type == JTokenType.Integer || h.Type == JTokenType.Float).Select(h => (double)h).Where(h => h >= 0 && h < 24).OrderBy(h => h).ToList();
                if (line.Hours.Count == 0)
                    throw new FormatException($"\"{id}\": hours are the hours of the day it comes: hours = {{ 9, 17.5 }}");
                // (Where it stands at its first stop, and which way: on the rails before the platform.)
                if (o["point"] is JArray p && p.Count >= 2 && p.All(x => x.Type == JTokenType.Integer || x.Type == JTokenType.Float))
                    line.Point = new[] { (double)p[0], (double)p[1], p.Count > 2 ? (double)p[2] : 0 };
                line.Face = Num("face", double.NaN);
                Rails(line, o);
                town.Lines.Add(line);
            }));
        }

        static readonly string[] LineFields = { "id", "name", "vehicle", "at", "stops", "every", "hours", "stays", "fare", "point", "face", "comes", "goes", "onward" };

        // The rails in and out, and what it goes on as in the next land.
        static void Rails(LifeRunLine line, JObject o)
        {
            FormatException No(string why) => new FormatException($"\"{line.Id}\": {why}");
            bool Has(string key) => o[key] != null && o[key].Type != JTokenType.Null;
            JObject Table(string key, string like, params string[] fields)
            {
                var t = o[key] as JObject ?? throw No($"{key} is a table: {key} = {like}");
                string odd = string.Join(", ", t.Properties().Select(p => p.Name).Where(n => !fields.Contains(n)));
                return odd.Length == 0 ? t : throw No($"{key} has no such field: {odd}; there are {string.Join(", ", fields)}");
            }
            double Far(double[] a, double[] b) => Math.Sqrt(Math.Pow(a[0] - b[0], 2) + Math.Pow(a[1] - b[1], 2));
            string At(double[] p) => FormattableString.Invariant($"at({p[0]:0.#}, {0 - p[1]:0.#})");
            LifeLineRails Way(string key, string from)
            {
                if (!Has(key))
                    return null;
                var t = Table(key, "{ by = { at(x, z), at(x, z) }, takes = 12 }", "by", "takes");
                if (!(t["by"] is JArray by) || by.Count < 2)
                    throw No($"{key}.by is two points or more along its rails, {from}: by = {{ at(x, z), at(x, z) }}");
                var way = new LifeLineRails { By = new double[by.Count][] };
                for (int i = 0; i < by.Count; ++i)
                {
                    if (!(by[i] is JArray p) || p.Count < 2 || p.Count > 3 || p.Any(x => x.Type != JTokenType.Integer && x.Type != JTokenType.Float))
                        throw No($"{key}.by: point {i + 1} is not at(x, z)");
                    way.By[i] = new[] { (double)p[0], (double)p[1], p.Count > 2 ? (double)p[2] : 0 };
                    if (i > 0 && Far(way.By[i - 1], way.By[i]) < .01)
                        throw No($"{key}.by: points {i} and {i + 1} are the same, {At(way.By[i])}");
                }
                if (t["takes"] is JToken takes)
                    way.Takes = (takes.Type == JTokenType.Integer || takes.Type == JTokenType.Float) && (double)takes > 0 && (double)takes <= 600 ? (double)takes : throw No($"{key}.takes is minutes, more than 0, 600 at the most");
                return way;
            }
            line.Comes = Way("comes", "from the border to where it stands");
            line.Goes = Way("goes", "from where it stands to the border");
            if (line.Railed && line.Stops.Count > 1)
                throw No("comes and goes are for a line with one stop (at); one with stops goes from one to the next");
            if (line.Comes != null && line.Goes != null && Far(line.Comes.By[line.Comes.By.Length - 1], line.Goes.By[0]) > 3)
                throw No($"goes begins at {At(line.Goes.By[0])}, but comes ends at {At(line.Comes.By[line.Comes.By.Length - 1])}: it goes off from where it stands");
            if (line.Railed && line.Point != null && Far(line.Point, line.Stands) > 3)
                throw No($"its rails have it stand at {At(line.Stands)}, but point is {At(line.Point)}");
            if (!Has("onward"))
                return;
            const string like = "{ land = \"e1\", line = \"east\", name = \"where to\" }";
            var on = Table("onward", like, "land", "line", "name");
            string Said(string key, bool empty) => on[key]?.Type == JTokenType.String && (empty || ((string)on[key]).Length > 0) ? (string)on[key] : throw No($"onward.{key} is {(key == "land" ? "the id of the land it goes on in (\"\": the one in the middle)" : key == "line" ? "the id of the line there" : "what one says one goes to")}: onward = {like}");
            if (line.Goes == null)
                throw No("onward needs goes: the rails to the border it goes over");
            line.Onward = new LifeLineOn { Land = Said("land", true), Line = Said("line", false), Name = Said("name", false) };
            if (line.Onward.Land.Any(c => !char.IsLetterOrDigit(c) && c != '-' && c != '_'))
                throw No($"onward.land is the id of a land, \"{line.Onward.Land}\" is none");
        }
    }
}
