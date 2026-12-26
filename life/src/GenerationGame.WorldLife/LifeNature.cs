using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GenerationGame.Lua;
using GenerationGame.Text;
using GenerationGame.WorldMachines;
using Says = GenerationGame.WorldMachines.NatureWords;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// What lies in or stands on a piece of ground and can be got out of it (life.ground; Docs/Machines_Plan_20261223.md 6.1): a seam, a
    /// clay pit, a wood. It gets harder to get at as it goes: deeper and wetter, or thinner and further off.
    /// </summary>
    public sealed class LifeDeposit
    {
        public string Id = "", Name = "", Goods = "";
        /// <summary>The place whose people work it ("" none yet: one comes to be when it is found); where it is.</summary>
        public string Place = "";
        public double[] At;
        /// <summary>How much there is of it; how much a metre of going down gives; how far down it begins; cubic metres of water a day for each metre of depth; square metres across.</summary>
        public double Holds = 2000, Metre = 60, Deep = 1, Wet = .1, Area = 6;
        /// <summary>What a hand gets out of it an hour at the top; the share of what stands that grows again a year (a wood; 0: it does not).</summary>
        public double PerHour = 5, Grows;
        /// <summary>Nobody knows of it; and, when it lies under another, which (come upon by digging that so deep).</summary>
        public bool Hidden;
        public string Under = "";

        static readonly string[] Fields = { "id", "name", "goods", "at", "point", "holds", "metre", "deep", "wet", "area", "per_hour", "grows", "hidden", "under" };

        /// <summary>One as it is said, by the town's code and then the god; a FormatException, saying what there is, at what does not read.</summary>
        public static LifeDeposit Made(string id, IEnumerable<JObject> said, LifeTown town)
        {
            var g = new LifeDeposit { Id = id, Name = id };
            foreach (var o in said.Where(o => o != null))
                foreach (var p in o.Properties())
                {
                    var v = p.Value;
                    double Num(double least, double most) => v.Type == JTokenType.Integer || v.Type == JTokenType.Float ? Math.Max(least, Math.Min(most, (double)v)) : throw new FormatException(p.Name + " is a number");
                    string Word() => v.Type == JTokenType.String ? ((string)v).Trim() : throw new FormatException(p.Name + " is words (a string)");
                    switch (p.Name)
                    {
                        case "id": break;
                        case "name": g.Name = Word(); break;
                        case "goods": g.Goods = Word(); break;
                        case "at": g.Place = Word(); break;
                        case "point":
                            g.At = v is JArray a && a.Count >= 2 && a.All(x => x.Type == JTokenType.Integer || x.Type == JTokenType.Float) ? new[] { (double)a[0], (double)a[1], a.Count > 2 ? (double)a[2] : 0 } : throw new FormatException("point is {x, y, z}");
                            break;
                        case "holds": g.Holds = Num(1, 1e9); break;
                        case "metre": g.Metre = Num(.1, 1e7); break;
                        case "deep": g.Deep = Num(0, 500); break;
                        case "wet": g.Wet = Num(0, 50); break;
                        case "area": g.Area = Num(1, 1e4); break;
                        case "per_hour": g.PerHour = Num(.01, 1e4); break;
                        case "grows": g.Grows = Num(0, 10); break;
                        case "hidden": g.Hidden = v.Type == JTokenType.Boolean ? (bool)v : throw new FormatException("hidden is true or false"); break;
                        case "under": g.Under = Word(); break;
                        default: throw new FormatException($"no such field \"{p.Name}\"; there are {string.Join(", ", Fields)}");
                    }
                }
            if (town != null)
            {
                if (town.Goods.All(x => x.Id != g.Goods))
                    throw new FormatException($"goods is what comes out of it, a life.goods written before it (no \"{g.Goods}\")");
                if (g.Place.Length > 0 && town.Place(g.Place) == null)
                    throw new FormatException($"at is the place whose people work it, written before it (no \"{g.Place}\")");
                if (g.Place.Length == 0 && g.At == null)
                    throw new FormatException("at (a place) or point ({x, y, z}): where it is");
            }
            return g;
        }

        public JObject Json()
        {
            var o = new JObject { ["id"] = Id, ["name"] = Name, ["goods"] = Goods, ["holds"] = Holds, ["per_hour"] = PerHour };
            if (Place.Length > 0)
                o["at"] = Place;
            if (At != null)
                o["point"] = new JArray(At);
            if (Grows > 0)
                o["grows"] = Grows;
            else
                (o["metre"], o["deep"], o["wet"], o["area"]) = (Metre, Deep, Wet, Area);
            if (Hidden)
                o["hidden"] = true;
            if (Under.Length > 0)
                o["under"] = Under;
            return o;
        }
    }

    /// <summary>How a piece of ground stands: how much is gone from it, the water in it (cubic metres, worked out till when), whether it is known, who dug there last.</summary>
    public sealed class LifeGroundNow
    {
        public double Taken, Water, Till;
        public bool Found;
        public string By = "";
        public int Noted;
    }

    public sealed partial class LifeTown
    {
        /// <summary>What the town's code says of this world's nature (life.nature; null: nothing), and its grounds (life.ground), by id.</summary>
        public JObject NatureCode;
        public SortedDictionary<string, JObject> GroundsSaid = new SortedDictionary<string, JObject>(StringComparer.Ordinal);

        /// <summary>Whether anything is said of nature or the ground here: only then is anything seen, found, smelted or joined by itself.</summary>
        public bool Natural => NatureCode != null || GroundsSaid.Count > 0 || Rules.Nature != null || Rules.Grounds.Count > 0;

        Nature _nature;
        JObject _natureCode, _natureRules;

        /// <summary>This world's nature: the real one, unless its code or its god says other.</summary>
        public Nature Nature
        {
            get
            {
                if (_nature != null && ReferenceEquals(_natureCode, NatureCode) && ReferenceEquals(_natureRules, Rules.Nature))
                    return _nature;
                Nature made;
                try
                {
                    made = NatureSaid.Made(NatureSaid.Over(NatureCode, Rules.Nature), LifeNatureCode.Rule);
                }
                catch (FormatException)
                {
                    // (What the god said names something the code no longer has: the code's alone.)
                    made = NatureSaid.Made(NatureCode, LifeNatureCode.Rule);
                }
                (_natureCode, _natureRules) = (NatureCode, Rules.Nature);
                return _nature = made;
            }
        }

        public IEnumerable<string> GroundIds => GroundsSaid.Keys.Concat(Rules.Grounds.Keys).Distinct().OrderBy(x => x, StringComparer.Ordinal);

        /// <summary>A piece of ground as this town has it, with what its rules say of it; null: none.</summary>
        public LifeDeposit Ground(string id)
        {
            GroundsSaid.TryGetValue(id ?? "", out var code);
            Rules.Grounds.TryGetValue(id ?? "", out var rules);
            return code == null && rules == null ? null : LifeDeposit.Made(id, new[] { code, rules }, null);
        }
    }

    /// <summary>The nature part of the life code: life.nature, life.ground.</summary>
    static class LifeNatureCode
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
add('nature', 'life.nature{ made_up = 7 } (or {} for nature as it is)', __life_nature)
add('ground', 'life.ground{ id = ""pit"", name = ""煤坑"", goods = ""coal"", at = ""pit"", holds = 5000, metre = 80, wet = .2 }', __life_ground)
end
";

        public static void Install(LuaSandbox lua, LifeTown town, Func<object, string, string> idOf)
        {
            JObject Of(object[] a) => JToken.Parse(a.Length > 0 ? a[0] as string ?? "{}" : "{}") as JObject ?? new JObject();
            lua.Register("__life_nature", a =>
            {
                if (town.NatureCode != null)
                    throw new LuaSandbox.HostError("life.nature is written once");
                if (town.Things.Any(x => x.Machine != null))
                    throw new LuaSandbox.HostError("life.nature goes before the first life.machine (its parts are of this nature)");
                try
                {
                    var said = Of(a);
                    NatureSaid.Made(said, Rule);
                    town.NatureCode = said;
                }
                catch (FormatException e)
                {
                    throw new LuaSandbox.HostError("life.nature: " + e.Message);
                }
                return null;
            });
            lua.Register("__life_ground", a =>
            {
                var o = Of(a);
                string id = idOf(o["id"]?.Type == JTokenType.String ? (string)o["id"] : null, "life.ground");
                if (town.GroundsSaid.ContainsKey(id))
                    throw new LuaSandbox.HostError($"life.ground: \"{id}\" is written twice");
                try
                {
                    LifeDeposit.Made(id, new[] { o }, town);
                }
                catch (FormatException e)
                {
                    throw new LuaSandbox.HostError($"life.ground \"{id}\": {e.Message}");
                }
                town.GroundsSaid[id] = o;
                return null;
            });
        }

        /// <summary>
        /// The share a law gives as a piece of Lua: an expression, or a body with return, of watts, level (how strong what comes in is) and
        /// fit (how true the part is made, 0 to 1). A FormatException when it does not read. What fails as it runs gives nothing.
        /// </summary>
        public static Func<NatureAt, double> Rule(string code)
        {
            var lua = new LuaSandbox(new LuaLimits { MemoryBytes = 8L * 1024 * 1024, Steps = 100000 });
            string body = System.Text.RegularExpressions.Regex.IsMatch(code, @"\breturn\b") ? code : "return " + code;
            var made = lua.Run("function __share(watts, level, fit) " + body + "\nend\n__share(1000, 1, .5)", "rule", 0);
            if (!made.Ok)
            {
                lua.Dispose();
                throw new FormatException("rule: " + made.Error.Split('\n')[0]);
            }
            string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);
            return at =>
            {
                // (Two worlds of a town may ask on two threads.)
                lock (lua)
                {
                    var ran = lua.Run($"return tostring((__share({N(at.Watts)}, {N(at.Level)}, {N(at.Fit)})))", "rule", 0);
                    return ran.Ok && double.TryParse(ran.Value?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && !double.IsNaN(v) && !double.IsInfinity(v) ? Math.Max(0, Math.Min(1000, v)) : 0;
                }
            };
        }
    }

    /// <summary>
    /// The ground and the fire (Docs/Machines_Plan_20261223.md 6; P2): what is dug gets deeper and wetter, what is felled grows back
    /// slowly, so the work there is of a kind grows by itself; what nobody knew of is come upon; and stuffs put in a fire hot enough turn
    /// into others, seen the first time by chance. A town that says nothing of nature or its ground is as it was.
    /// </summary>
    public sealed partial class LifeWorld
    {
        readonly SortedDictionary<string, LifeGroundNow> _grounds = new SortedDictionary<string, LifeGroundNow>(StringComparer.Ordinal);
        [LifeNotSaved] SortedDictionary<string, LifeDeposit> _groundOf;
        [LifeNotSaved] LifeRules _groundRules;

        /// <summary>Whether this world has nature going on in it (LifeTown.Natural).</summary>
        public bool Natural => Trading && _town.Natural;

        /// <summary>What a hand gives lifting and winding, watts of work done.</summary>
        const double Lifting = 37.5;
        double Weight => MachineWorks.G * _town.Rules[LifeRules.Gravity];

        /// <summary>The grounds, as they are now.</summary>
        public IEnumerable<(LifeDeposit Ground, LifeGroundNow Now)> Grounds => GroundsNow().Values.Select(g => (g, NowOf(g)));

        SortedDictionary<string, LifeDeposit> GroundsNow()
        {
            if (_groundOf == null || !ReferenceEquals(_groundRules, _town.Rules))
            {
                _groundRules = _town.Rules;
                _groundOf = new SortedDictionary<string, LifeDeposit>(StringComparer.Ordinal);
                foreach (string id in _town.GroundIds)
                    _groundOf[id] = _town.Ground(id);
            }
            return _groundOf;
        }

        LifeGroundNow NowOf(LifeDeposit g)
        {
            if (!_grounds.TryGetValue(g.Id, out var now))
                _grounds[g.Id] = now = new LifeGroundNow { Found = !g.Hidden, Till = Now };
            return now;
        }

        /// <summary>How deep it is dug now (metres; a wood: 0).</summary>
        public double DepthOf(LifeDeposit g) => g.Grows > 0 ? 0 : g.Deep + NowOf(g).Taken / Math.Max(.1, g.Metre);

        /// <summary>The place whose people work it (null: none yet).</summary>
        LifePlace PlaceOf(LifeDeposit g) => _town.Place(g.Place.Length > 0 ? g.Place : "ground." + g.Id);

        LifeDeposit GroundOf(LifeMake m) => m.Ground.Length > 0 && GroundsNow().TryGetValue(m.Ground, out var g) ? g : null;

        // ── what weighs what, what is what ──

        /// <summary>Kilograms of one of some goods: as the code says, else by what it is carried in.</summary>
        public double KilogramsEach(LifeGoods g)
        {
            if (g == null)
                return 1;
            if (g.Kilograms > 0)
                return g.Kilograms;
            if (g.Fuel)
                return 10;
            switch (g.Size)
            {
                case "handful": return .5 / g.Per;
                case "hand": return 2 / g.Per;
                case "armful": return 8 / g.Per;
                case "load": return 40 / g.Per;
                case "cask": return 80 / g.Per;
                default: return 1;
            }
        }

        /// <summary>What stuff of nature's some goods are ("" none): as the code says, else by their id, else firewood for what is burnt.</summary>
        public string StuffOf(LifeGoods g)
        {
            if (g == null)
                return "";
            if (g.Stuff.Length > 0)
                return g.Stuff;
            var n = _town.Nature;
            if (n.Stuff(g.Id) != null || n.Smelts.Any(s => s.Gives == g.Id || s.Takes.Any(k => k.Key == g.Id)))
                return g.Id;
            return g.Fuel ? "wood" : "";
        }

        IEnumerable<LifeGoods> GoodsOf(string stuff) => _town.Goods.Where(g => StuffOf(g) == stuff);

        /// <summary>The stuffs to be had here: what lies about anywhere, what somebody has or the ship sells, iron where there is a forge.</summary>
        HashSet<string> Has()
        {
            var has = new HashSet<string>(StringComparer.Ordinal) { "wood", "stone", "cloth" };
            foreach (var g in _town.Goods)
                if (StuffOf(g) is string stuff && stuff.Length > 0 && (_town.Ship?.Sells.ContainsKey(g.Id) == true || _people.Any(r => !r.Gone && Have(r.State.Stock, g.Id) >= 1)))
                    has.Add(stuff);
            double hottest = _town.Places.Select(p => p.Heat > 0 ? p.Heat : LifeTradeCode.ForgeHeat(p.Kind)).DefaultIfEmpty(0).Max();
            if (hottest >= 1000)
                has.Add("iron");
            if (hottest >= 850)
                has.Add("ceramic");
            return has;
        }

        // ── digging and felling ──

        // The water that came in and what the pumps there took out, up to a moment.
        void GroundUpTo(LifeDeposit g, double t)
        {
            var now = NowOf(g);
            double hours = (t - now.Till) / Hour;
            if (g.Grows > 0 || g.Wet <= 0 || !now.Found || now.Taken <= 0 || hours <= 0)
            {
                now.Till = Math.Max(now.Till, t);
                return;
            }
            var place = PlaceOf(g);
            var pumps = place == null ? null : _town.Things.Where(x => x.Machine != null && x.Machine.Work == "pump" && x.At == place.Id).ToList();
            int steps = (int)Math.Max(1, Math.Min(48, Math.Ceiling(hours / 2)));
            double each = hours / steps, depth = DepthOf(g), most = g.Area * depth;
            for (int i = 0; i < steps; ++i)
            {
                double from = now.Till + i * each * Hour;
                now.Water = Math.Min(most, now.Water + g.Wet * depth * each / 24);
                if (pumps != null)
                    foreach (var x in pumps)
                    {
                        if (now.Water <= .01)
                            break;
                        double w = MachineGives(x, from + each / 2 * Hour, out string why), an = w * 3600 / (1000 * Weight * Math.Max(1, depth) + 1e-9);
                        double ran = an <= 0 ? each : Math.Min(each, now.Water / an);
                        now.Water = Math.Max(0, now.Water - an * ran);
                        Ran(x, from, from + ran * Hour, an > 0, w / Man, why.Length > 0 ? why : Tongue.S("劲太小"));
                    }
            }
            now.Till = t;
        }

        // Hours of a hand in the ground, who would cut n of it at the top: first what water is in the way is got out, then cut and wound up.
        double Dig(Resident r, LifeDeposit g, double n, double hours, double t)
        {
            var now = NowOf(g);
            double left = g.Holds - now.Taken;
            if (!now.Found || left <= 0 || n <= 0 || hours <= 0)
                return 0;
            if (g.Grows > 0)
            {
                n = Math.Min(left, n * (.25 + .75 * left / g.Holds));
                now.Taken += n;
                now.By = r.State.Person.Id;
                return n;
            }
            GroundUpTo(g, t);
            double depth = DepthOf(g);
            double bail = now.Water * 1000 * Weight * depth / (Lifting * 3600);
            double bailed = Math.Min(hours, bail);
            if (bail > 0)
                now.Water *= 1 - bailed / bail;
            hours -= bailed;
            if (hours <= 1e-6)
                return 0;
            double cut = (hours + bailed) / n, wind = Lifting;
            LifeNamedThing hoist = null;
            foreach (var x in _town.Things)
                if (x.Machine != null && x.Machine.Work == "hoist" && x.At == r.State.Place && MachineGives(x, t, out _) is double w && w > wind)
                    (hoist, wind) = (x, w);
            // (As much again of rope, basket and stone as of what is wanted.)
            double up = 2 * KilogramsEach(Goods(g.Goods)) * Weight * depth / (wind * 3600);
            n = Math.Min(left, hours / (cut + up));
            if (hoist != null)
                Ran(hoist, t - n * up * Hour, t, true, wind / Man, "");
            now.Taken += n;
            now.By = r.State.Person.Id;
            int metres = (int)(DepthOf(g) / 5);
            if (metres > now.Noted)
            {
                now.Noted = metres;
                CraftNote(t, Tongue.F($"{g.Name}挖到 {metres * 5} 米深了{(now.Water > .5 || bailed > .5 ? Tongue.S("，下面老是积水") : "")}"));
            }
            return n;
        }

        /// <summary>How many times the work it is now to get goods out of the ground that it was at first (1: as it was, or they come out of none).</summary>
        public double HarderNow(string goods) => !HasGrounds ? 1 : _harder.TryGetValue(goods, out double h) ? h : HarderAt(goods);

        bool HasGrounds => _town.GroundsSaid.Count > 0 || _town.Rules.Grounds.Count > 0;

        // Worked out once a day (GroundDay): prices go by it.
        readonly SortedDictionary<string, double> _harder = new SortedDictionary<string, double>(StringComparer.Ordinal);

        double HarderAt(string goods)
        {
            double easiest = double.PositiveInfinity;
            foreach (var g in GroundsNow().Values)
            {
                if (g.Goods != goods || !NowOf(g).Found || g.Holds - NowOf(g).Taken < 1)
                    continue;
                double cut = 1 / g.PerHour, now = cut, depth = DepthOf(g);
                if (g.Grows > 0)
                    now = cut / (.25 + .75 * (1 - NowOf(g).Taken / g.Holds));
                else if (PlaceOf(g) is LifePlace at)
                {
                    // (As it is done there now: what winds and pumps there does it instead of a back.)
                    double winds = Math.Max(Lifting, _town.Things.Where(x => x.Machine?.Work == "hoist" && x.At == at.Id && ThingState(x.Id) == "good").Select(x => x.Machine.Usual * .5).DefaultIfEmpty(0).Max());
                    double pumps = _town.Things.Where(x => x.Machine?.Work == "pump" && x.At == at.Id && ThingState(x.Id) == "good").Sum(x => x.Machine.Usual * .5) * 86400;
                    now = cut + 2 * KilogramsEach(Goods(goods)) * Weight * depth / (winds * 3600) + Math.Max(0, g.Wet * depth * 1000 * Weight * depth - pumps) / (Lifting * 3600) / (8 * g.PerHour);
                }
                else
                    now = cut + 2 * KilogramsEach(Goods(goods)) * Weight * depth / (Lifting * 3600) + g.Wet * depth * 1000 * Weight * depth / (Lifting * 3600) / (8 * g.PerHour);
                double first = g.Grows > 0 ? cut : cut + 2 * KilogramsEach(Goods(goods)) * Weight * g.Deep / (Lifting * 3600);
                easiest = Math.Min(easiest, now / first);
            }
            return double.IsInfinity(easiest) ? 1 : Math.Max(1, Math.Min(6, easiest));
        }

        // A day of the ground: what grows back, what is come upon.
        void GroundDay(int day, double t)
        {
            foreach (var g in GroundsNow().Values.ToList())
            {
                var now = NowOf(g);
                if (g.Grows > 0 && now.Taken > 0)
                {
                    double stands = Math.Max(g.Holds * .01, g.Holds - now.Taken);
                    now.Taken = Math.Max(0, now.Taken - g.Grows / YearDays * stands * (now.Taken / g.Holds));
                }
                GroundUpTo(g, t);
                if (now.Found)
                    continue;
                Resident finder = null;
                if (g.Under.Length > 0)
                {
                    if (GroundsNow().TryGetValue(g.Under, out var over) && NowOf(over).Found && DepthOf(over) >= g.Deep)
                        finder = Find(NowOf(over).By);
                }
                else
                {
                    var at = g.At ?? _town.Place(g.Place)?.At;
                    double near = 150 * 150;
                    foreach (var r in _people)
                    {
                        if (finder != null || at == null || r.Gone || Small(r) || Hash(r.Index, day, StringHash(g.Id), 171) >= .002 * (.5 + r.State.Person.Trait("curious")) * _town.Rules[LifeRules.Reveals])
                            continue;
                        foreach (string where in new[] { r.State.Person.Work, r.State.Person.Home, r.State.Place })
                            if (finder == null && _town.Place(where) is LifePlace p && Far2(p.At, at) < near)
                                finder = r;
                    }
                }
                if (finder != null)
                    ComeUpon(finder, g, t);
            }
            _harder.Clear();
            if (HasGrounds)
                foreach (var g in _town.Goods)
                    _harder[g.Id] = HarderAt(g.Id);
        }

        /// <summary>Someone comes upon what lies in the ground: it is known from now, they dig it on the side, and the town hears.</summary>
        void ComeUpon(Resident r, LifeDeposit g, double t)
        {
            var now = NowOf(g);
            now.Found = true;
            now.Till = t;
            if (PlaceOf(g) == null)
                AddPlace(new LifePlace { Id = "ground." + g.Id, Name = g.Name, Kind = "mine", At = (double[])(g.At ?? r.State.To).Clone() });
            DigRow(g, r.State.Person.Id, t);
            string craft = "dig." + g.Id;
            var know = KnowOf(r, craft, t);
            know.Skill = know.Peak = Math.Max(know.Skill, .4);
            TakeUp(r, craft);
            if (r != _player)
                Offer(r, g.Goods, true);
            string text = Tongue.F($"{Name(r.State.Person.Id)}在{(_town.Place(g.Under.Length > 0 ? GroundsNow()[g.Under].Place : g.Place)?.Name ?? Tongue.S("镇外"))}发现了{Goods(g.Goods).Name}");
            CraftNote(t, text);
            First("ground:" + g.Id, text, t);
            Spread("found", r.State.Person.Id, Tongue.F($"{text}。"), "", t, .7);
        }

        // The way of digging it, when the town's code has nobody at it.
        void DigRow(LifeDeposit g, string by, double t)
        {
            string craft = "dig." + g.Id;
            if (Craft(craft) != null)
                return;
            _madeMakes.Add(new LifeMake { Id = craft, Name = g.Grows > 0 ? Tongue.F($"砍{Goods(g.Goods).Name}") : Tongue.F($"挖{Goods(g.Goods).Name}"), Makes = g.Goods, PerHour = g.PerHour, Ground = g.Id, Hard = .5, Rain = .5, OfTheWorld = true, By = by, Since = t });
            LayMade();
        }

        // ── what fire makes ──

        /// <summary>Smelting somebody here has seen, by its row in nature.</summary>
        readonly SortedDictionary<string, double> _smelted = new SortedDictionary<string, double>(StringComparer.Ordinal);

        public bool SmeltSeen(string id) => _smelted.ContainsKey(id);

        // Whoever works at a fire hot enough, with what goes in it lying by: now and then it falls in, and somebody looks.
        void SmeltDay(int day, double t)
        {
            var n = _town.Nature;
            foreach (var place in _town.Places.ToList())
            {
                double heat = place.Gone ? 0 : HeatAt(place);
                if (heat < 300 || place.Kind == "home")
                    continue;
                var here = _people.Where(r => !r.Gone && r.State.Person.Work == place.Id).ToList();
                foreach (var s in n.Smelts)
                {
                    if (s.Old || _smelted.ContainsKey(s.Id) || s.Heat > heat || here.Count == 0 || !s.Takes.All(k => Lying(here, k.Key)))
                        continue;
                    var r = here[(int)(Hash(here[0].Index, day, StringHash(s.Id), 172) * here.Count)];
                    if (Hash(r.Index, day, StringHash(s.Id), 173) < .01 * s.Shows * _town.Rules[LifeRules.Reveals])
                        Smelted(r, s, t, Tongue.F($"火里混进了{string.Join(Tongue.S("和"), s.Takes.Select(k => StuffName(k.Key)))}，灰里扒出一块"));
                }
            }
        }

        // (There is always ash and charcoal by a fire of wood, and sand and clay underfoot.)
        bool Lying(List<Resident> here, string stuff) => stuff == "ash" || stuff == "charcoal" || stuff == "wood" || stuff == "stone" || GoodsOf(stuff).Any(g => here.Any(r => Have(r.State.Stock, g.Id) >= 1));

        public string StuffName(string stuff) => _town.Nature.Stuff(stuff)?.Name ?? GoodsOf(stuff).FirstOrDefault()?.Name ?? Says.Plain(stuff);

        /// <summary>A new stuff out of the fire: seen by someone, who can make it from now, not well yet.</summary>
        void Smelted(Resident r, NatureSmelt s, double t, string how)
        {
            _smelted[s.Id] = t;
            string craft = "smelt." + s.Id;
            var of = _town.Nature.Stuff(s.Gives);
            var goods = GoodsOf(s.Gives).FirstOrDefault();
            var uses = new SortedDictionary<string, double>(StringComparer.Ordinal);
            double price = 1.5 / 3;
            foreach (var k in s.Takes)
            {
                var g = GoodsOf(k.Key).OrderByDescending(x => _people.Any(p => !p.Gone && Have(p.State.Stock, x.Id) >= 1)).FirstOrDefault() ?? (k.Key == "charcoal" ? _town.Goods.FirstOrDefault(x => x.Fuel) : null);
                if (g == null)
                    continue;
                // (Four kilograms of wood to one of charcoal, where charcoal is not sold.)
                double each = k.Value / s.Share / KilogramsEach(g) * (k.Key == "charcoal" && StuffOf(g) != "charcoal" ? 4 : 1);
                uses[g.Id] = Math.Round((uses.TryGetValue(g.Id, out double had) ? had : 0) + each, 3);
                price += each * g.Price;
            }
            if (goods == null)
            {
                string id = Goods(s.Gives) == null ? s.Gives : NewGoods(s.Gives);
                string name = of?.Name ?? Says.Plain(s.Gives);
                goods = new LifeGoods { Id = id, Name = name, Price = Math.Max(.1, Math.Round(price * 13) / 10), Stuff = s.Gives, Kilograms = 1, Made = s.Gives, Like = s.Gives, Looks = Tongue.F($"一块{name}"), OfTheWorld = true, By = r.State.Person.Id, Since = t, Does = new LifeUses() };
                // It does instead of what it is like, the better the stronger it is.
                if (of != null && of.Like.Length > 0 && GoodsOf(of.Like).FirstOrDefault() is LifeGoods like && _town.Nature.Stuff(of.Like) is NatureStuff old)
                    goods.Does.Stuff[like.Id] = Math.Round(Math.Min(Step, Math.Max(.5, Math.Sqrt(of.Strength / old.Strength))) * KilogramsEach(goods) / KilogramsEach(like), 3);
                _madeGoods.Add(goods);
            }
            if (Craft(craft) == null)
                _madeMakes.Add(new LifeMake { Id = craft, Name = s.Own ? Tongue.F($"烧{goods.Name}") : s.Name, Makes = goods.Id, PerHour = Math.Round(3 / KilogramsEach(goods), 3), Uses = uses, Heat = s.Heat, OfTheWorld = true, By = r.State.Person.Id, Since = t });
            LayMade();
            var know = KnowOf(r, craft, t);
            know.Skill = know.Peak = Math.Max(know.Skill, .4);
            TakeUp(r, craft);
            if (r != _player)
                Offer(r, goods.Id, true);
            string text = Tongue.F($"{Name(r.State.Person.Id)}：{how}{goods.Name}来");
            CraftNote(t, text);
            First("smelt:" + s.Id, text, t);
            SpreadCraft(r.State.Person.Id, Tongue.F($"{text}。"), goods.Id, .7, t);
            LastTries.Add((r.State.Person.Id, Tongue.S("看见的新东西"), true, Tongue.F($"{how}{goods.Name}来")));
            Invented?.Invoke(goods, Craft(craft));
        }

        // ── a day of nature (CraftDay) ──

        void NatureDay(int day, double t)
        {
            GroundDay(day, t);
            SmeltDay(day, t);
            SeeDay(day, t);
            MachinesDay(day, t);
            BooksDay(day, t);
            WonderDay(day, t);
        }

        /// <summary>The grounds in words, for the god and the log.</summary>
        public JArray GroundsJson() => new JArray(Grounds.Select(x =>
        {
            var o = x.Ground.Json();
            o["known"] = x.Now.Found;
            o["left"] = Math.Round(x.Ground.Holds - x.Now.Taken, 1);
            if (x.Ground.Grows <= 0)
            {
                o["depth"] = Math.Round(DepthOf(x.Ground), 1);
                o["water"] = Math.Round(x.Now.Water, 1);
            }
            o["harder"] = Math.Round(HarderNow(x.Ground.Goods), 2);
            return (JToken)o;
        }));
    }
}
