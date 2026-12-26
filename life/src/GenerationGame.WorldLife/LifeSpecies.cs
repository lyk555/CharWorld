using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GenerationGame.Lua;
using GenerationGame.Text;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>What an animal gives its keeper: so much every so many days; Every 0: once, when it is slaughtered (meat).</summary>
    public sealed class LifeYield
    {
        public double Every, Much = 1;
    }

    /// <summary>
    /// What a kind of animal is like (Docs/CreaturesAndVehicles_Plan_20261221.md 5.1, 5.3): the numbers and words the program's rules for
    /// animals read, open to whoever makes the world: the common ones the program knows (Common), over them what the town's code says
    /// (life.species), over that what the god says (rules.json). A kind nobody has heard of is a new row, not new program.
    /// </summary>
    public sealed class LifeSpecies
    {
        public string Id = "", Name = "", Who = "", Plan = "quadruped";
        /// <summary>What it eats: grass, scraps, the ids of goods, of other species, person.</summary>
        public List<string> Eats = new List<string>();
        /// <summary>What it keeps away from: ids of species, person, fire, storm, engine.</summary>
        public List<string> Fears = new List<string>();
        /// <summary>When it is about: day, night, any.</summary>
        public string Active = "day";
        /// <summary>Portions it eats a day; days it lives with nothing; how strong it is (a grown man 1); metres a second at a walk and at a run.</summary>
        public double ADay = 1, Lasts = 8, Strength = .3, Walk = 1, Run = 4;
        /// <summary>Metres it sees, smells (down the wind; half across, none up it), and is heard at when it calls.</summary>
        public double Sees = 40, Smells = 20, Loud = 30;
        /// <summary>Shoulder height (metres), as big as it is drawn and as it weighs in a fight.</summary>
        public double Height = .5;
        /// <summary>Keeps together with its own; takes to people; flies.</summary>
        public bool Herd, Tame, Flies;
        /// <summary>Young each one bears a year (the town's year); how many people it carries; whether it can be put to a cart.</summary>
        public double Young;
        public int Carries;
        public bool Pulls;
        /// <summary>Its gait at a walk when it is not its plan's own (motion.manner walk: amble, pace, trot, ...); "" its code's.</summary>
        public string Gait = "";
        public SortedDictionary<string, LifeYield> Gives = new SortedDictionary<string, LifeYield>(StringComparer.Ordinal);
        /// <summary>How it makes up its mind where the table does not say (Lua, LifeDecide); "": by the table alone.</summary>
        public string Decides = "";
        /// <summary>How those only counted change on a patch of ground (Lua, a function's body; WorldEco); "": by the numbers.</summary>
        public string Spreads = "";
        /// <summary>What it is heard to say.</summary>
        public string Call = "";

        /// <summary>Whether its strength was said outright (else it goes with its size when that is changed).</summary>
        bool _strengthSaid;

        LifeSpecies Copy()
        {
            var c = (LifeSpecies)MemberwiseClone();
            c.Eats = Eats.ToList();
            c.Fears = Fears.ToList();
            c.Gives = new SortedDictionary<string, LifeYield>(Gives.ToDictionary(g => g.Key, g => new LifeYield { Every = g.Value.Every, Much = g.Value.Much }), StringComparer.Ordinal);
            return c;
        }

        public static readonly string[] Plans = { "quadruped", "bird", "fish" };
        public static readonly string[] Actives = { "day", "night", "any" };

        // The numbers there are, by the word for them, with the range that makes sense.
        static readonly (string Key, double Least, double Most, Func<LifeSpecies, double> Get, Action<LifeSpecies, double> Set)[] Numbers =
        {
            ("a_day", 0, 200, s => s.ADay, (s, v) => s.ADay = v), ("lasts", .5, 365, s => s.Lasts, (s, v) => s.Lasts = v),
            ("strength", .001, 50, s => s.Strength, (s, v) => { s.Strength = v; s._strengthSaid = true; }),
            ("walk", .05, 30, s => s.Walk, (s, v) => s.Walk = v), ("run", .1, 60, s => s.Run, (s, v) => s.Run = v),
            ("sees", 0, 500, s => s.Sees, (s, v) => s.Sees = v), ("smells", 0, 1000, s => s.Smells, (s, v) => s.Smells = v),
            ("loud", 0, 2000, s => s.Loud, (s, v) => s.Loud = v),
            ("height", .02, 12, s => s.Height, (s, v) =>
            {
                // Twice as tall is eight times as heavy, and about four times as strong.
                if (!s._strengthSaid && s.Height > 0)
                    s.Strength = Math.Max(.001, Math.Min(50, s.Strength * Math.Pow(v / s.Height, 2)));
                s.Height = v;
            }),
            ("young", 0, 1000, s => s.Young, (s, v) => s.Young = v), ("carries", 0, 12, s => s.Carries, (s, v) => s.Carries = (int)Math.Round(v)),
        };

        static readonly (string Key, Func<LifeSpecies, bool> Get, Action<LifeSpecies, bool> Set)[] Flags =
        {
            ("herd", s => s.Herd, (s, v) => s.Herd = v), ("tame", s => s.Tame, (s, v) => s.Tame = v), ("flies", s => s.Flies, (s, v) => s.Flies = v),
            ("pulls", s => s.Pulls, (s, v) => s.Pulls = v),
        };

        static readonly (string Key, Func<LifeSpecies, string> Get, Action<LifeSpecies, string> Set)[] Words =
        {
            ("name", s => s.Name, (s, v) => s.Name = v), ("who", s => s.Who, (s, v) => s.Who = v), ("call", s => s.Call, (s, v) => s.Call = v),
            ("gait", s => s.Gait, (s, v) => s.Gait = v), ("decides", s => s.Decides, (s, v) => s.Decides = v), ("spreads", s => s.Spreads, (s, v) => s.Spreads = v),
        };

        /// <summary>Every field there is, for whoever asks what may be said.</summary>
        public static IEnumerable<string> Fields => new[] { "id", "like", "plan", "eats", "fears", "active", "gives" }.Concat(Numbers.Select(n => n.Key)).Concat(Flags.Select(f => f.Key)).Concat(Words.Select(w => w.Key));

        /// <summary>
        /// Takes what is said over what it is (only what is said changes); what was held to its range goes into `notes`. Throws a
        /// FormatException, saying what there is, at a field or a word there is none of.
        /// </summary>
        public LifeSpecies With(JObject said, List<string> notes = null)
        {
            var s = Copy();
            foreach (var field in said.Properties())
            {
                string key = field.Name;
                var value = field.Value;
                if (key == "id" || key == "like" || value.Type == JTokenType.Null)
                    continue;
                var number = Numbers.FirstOrDefault(n => n.Key == key);
                if (number.Key != null)
                {
                    if (value.Type != JTokenType.Integer && value.Type != JTokenType.Float)
                        throw new FormatException(key + " is a number");
                    double v = (double)value, held = Math.Max(number.Least, Math.Min(number.Most, v));
                    if (held != v)
                        notes?.Add($"{Id}: {key} {v.ToString("0.###", CultureInfo.InvariantCulture)} held to {held.ToString("0.###", CultureInfo.InvariantCulture)}");
                    number.Set(s, held);
                    continue;
                }
                var flag = Flags.FirstOrDefault(f => f.Key == key);
                if (flag.Key != null)
                {
                    if (value.Type != JTokenType.Boolean)
                        throw new FormatException(key + " is true or false");
                    flag.Set(s, (bool)value);
                    continue;
                }
                var word = Words.FirstOrDefault(w => w.Key == key);
                if (word.Key != null)
                {
                    if (value.Type != JTokenType.String)
                        throw new FormatException(key + " is words (a string)");
                    word.Set(s, ((string)value).Trim());
                    continue;
                }
                switch (key)
                {
                    case "plan":
                        s.Plan = One(value, Plans, "plan");
                        break;
                    case "active":
                        s.Active = One(value, Actives, "active");
                        break;
                    case "eats":
                        s.Eats = List(value, "eats");
                        break;
                    case "fears":
                        s.Fears = List(value, "fears");
                        break;
                    case "gives":
                        if (!(value is JObject gives))
                        {
                            if (value is JArray none && none.Count == 0)
                            {
                                s.Gives.Clear();
                                break;
                            }
                            throw new FormatException("gives is a table of goods: { egg = { every = 1, much = 1 }, meat = 12 } (a number alone: once, when it is slaughtered)");
                        }
                        s.Gives.Clear();
                        foreach (var g in gives.Properties())
                            s.Gives[g.Name] = g.Value is JObject how ? new LifeYield { Every = Math.Max(.05, Num(how["every"], 1)), Much = Math.Max(0, Num(how["much"], 1)) }
                                : new LifeYield { Every = 0, Much = Math.Max(0, Num(g.Value, 1)) };
                        break;
                    default:
                        throw new FormatException($"no such field \"{key}\"; there are {string.Join(", ", Fields)}");
                }
            }
            if (s.Run < s.Walk)
                s.Run = s.Walk;
            if (s.Name.Length == 0)
                s.Name = s.Id;
            return s;
        }

        static double Num(JToken v, double otherwise) => v == null || v.Type == JTokenType.Null ? otherwise
            : v.Type == JTokenType.Integer || v.Type == JTokenType.Float ? (double)v : throw new FormatException("a number is wanted, not " + v.Type);

        static string One(JToken value, string[] known, string what)
        {
            string word = value.Type == JTokenType.String ? ((string)value).Trim() : "";
            return Array.IndexOf(known, word) >= 0 ? word : throw new FormatException($"{what} is one of {string.Join(", ", known)}");
        }

        static List<string> List(JToken value, string what)
        {
            if (value.Type == JTokenType.String)
                return new List<string> { ((string)value).Trim() };
            if (!(value is JArray a) || a.Any(x => x.Type != JTokenType.String))
                throw new FormatException(what + " is a list of words: { \"grass\", \"fish\" }");
            return a.Select(x => ((string)x).Trim()).Where(x => x.Length > 0).Distinct().ToList();
        }

        /// <summary>All of it as a table, as it is said (world.species shows it).</summary>
        public JObject Json()
        {
            var o = new JObject { ["id"] = Id, ["name"] = Name, ["plan"] = Plan, ["eats"] = new JArray(Eats), ["fears"] = new JArray(Fears), ["active"] = Active };
            foreach (var n in Numbers)
                o[n.Key] = Math.Round(n.Get(this), 4);
            foreach (var f in Flags)
                o[f.Key] = f.Get(this);
            foreach (var w in Words)
                if (w.Key != "name" && w.Get(this).Length > 0)
                    o[w.Key] = w.Get(this);
            if (Gives.Count > 0)
                o["gives"] = new JObject(Gives.Select(g => new JProperty(g.Key, g.Value.Every > 0 ? (JToken)new JObject { ["every"] = g.Value.Every, ["much"] = g.Value.Much } : g.Value.Much)));
            return o;
        }

        // ---- the common ones ----

        static readonly Dictionary<string, LifeSpecies> Table = new Dictionary<string, LifeSpecies>(StringComparer.Ordinal);
        static readonly List<string> Order = new List<string>();

        static void Common(string id, string name, string plan, string eats, double aDay, string active, double height, double strength, double walk, double run,
            double sees, double smells, double loud, string fears = "", bool herd = false, bool tame = false, bool flies = false, double young = 1, double lasts = 8, int carries = 0, bool pulls = false,
            string call = "", string who = "", string gait = "", params (string Goods, double Every, double Much)[] gives)
        {
            List<string> Split(string s) => s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            var x = new LifeSpecies
            {
                Id = id, Name = name, Plan = plan, Eats = Split(eats), ADay = aDay, Active = active, Height = height, Strength = strength, Walk = walk, Run = run, Sees = sees, Smells = smells, Loud = loud,
                Fears = Split(fears), Herd = herd, Tame = tame, Flies = flies, Young = young, Lasts = lasts, Carries = carries, Pulls = pulls, Call = call, Who = who, Gait = gait,
            };
            foreach (var g in gives)
                x.Gives[g.Goods] = new LifeYield { Every = g.Every, Much = g.Much };
            Table[id] = x;
            Order.Add(id);
        }

        static LifeSpecies()
        {
            Common("horse", Tongue.S("马"), "quadruped", "grass hay grain", 3, "day", 1.55, 3, 1.6, 9, 150, 40, 120, "wolf fire storm engine", tame: true, young: .5, lasts: 12, carries: 1, pulls: true, call: Tongue.S("嘶——"),
                who: Tongue.S("一匹干活的马，结实，毛色普通"), gives: ("meat", 0, 60));
            Common("donkey", Tongue.S("驴"), "quadruped", "grass hay grain", 2, "day", 1.1, 1.5, 1.3, 6, 120, 40, 300, "wolf fire", tame: true, young: .5, lasts: 14, carries: 1, pulls: true, call: Tongue.S("昂——昂——"), who: Tongue.S("一头灰驴，大耳朵"), gives: ("meat", 0, 35));
            Common("camel", Tongue.S("骆驼"), "quadruped", "grass hay grain", 3, "day", 1.9, 3, 1.4, 8, 200, 60, 100, "fire", herd: true, tame: true, young: .3, lasts: 25, carries: 1, pulls: true, call: Tongue.S("嗷——"), who: Tongue.S("一匹单峰骆驼"), gait: "pace", gives: ("meat", 0, 70));
            Common("cow", Tongue.S("牛"), "quadruped", "grass hay", 4, "day", 1.35, 3, 1.1, 6, 100, 40, 200, "wolf fire", herd: true, tame: true, young: .7, lasts: 12, pulls: true, call: Tongue.S("哞——"), who: Tongue.S("一头奶牛，花的"),
                gives: new[] { ("milk", 1.0, 6.0), ("meat", 0.0, 80.0) });
            Common("sheep", Tongue.S("羊"), "quadruped", "grass hay", 1.2, "day", .7, .5, .9, 5.5, 100, 40, 60, "wolf dog fire", herd: true, tame: true, young: 1.2, lasts: 10, call: Tongue.S("咩——"), who: Tongue.S("绵羊，毛厚，黑脸或白脸"),
                gives: new[] { ("wool", 28.0, 3.0), ("meat", 0.0, 12.0) });
            Common("goat", Tongue.S("山羊"), "quadruped", "grass hay scraps", 1, "day", .7, .5, 1, 5.5, 100, 40, 60, "wolf fire", herd: true, tame: true, young: 1.5, lasts: 10, call: Tongue.S("咩咩"), who: Tongue.S("山羊，有角有胡子"),
                gives: new[] { ("milk", 1.0, 2.0), ("meat", 0.0, 10.0) });
            Common("pig", Tongue.S("猪"), "quadruped", "scraps grain grass", 2, "day", .75, 1, .9, 4.5, 40, 100, 80, "wolf fire", tame: true, young: 6, lasts: 12, call: Tongue.S("哼哼"), who: Tongue.S("一头家猪，粉的带黑斑"), gives: ("meat", 0, 40));
            Common("dog", Tongue.S("狗"), "quadruped", "meat fish scraps bread", 1, "any", .55, .35, 1.4, 8, 80, 150, 120, "fire", tame: true, young: 2, lasts: 12, call: Tongue.S("汪！汪！"), who: Tongue.S("一条看家的土狗"));
            Common("cat", Tongue.S("猫"), "quadruped", "fish rat meat scraps", .5, "night", .25, .05, .9, 8, 60, 40, 25, "dog fire", tame: true, young: 4, lasts: 12, call: Tongue.S("喵——"), who: Tongue.S("一只家猫"));
            Common("hen", Tongue.S("鸡"), "bird", "grain scraps grass", .3, "day", .3, .03, .5, 3, 30, 5, 40, "cat dog wolf fire", herd: true, tame: true, young: 8, lasts: 8, call: Tongue.S("咯咯"), who: Tongue.S("家鸡，有母鸡也有公鸡"),
                gives: new[] { ("egg", 2.0, 1.0), ("meat", 0.0, 2.0) });
            Common("duck", Tongue.S("鸭"), "bird", "grain scraps grass fish", .3, "day", .3, .03, .45, 2, 30, 5, 50, "cat dog wolf fire", herd: true, tame: true, young: 8, lasts: 8, call: Tongue.S("嘎嘎"), who: Tongue.S("家鸭"),
                gives: new[] { ("egg", 2.5, 1.0), ("meat", 0.0, 2.0) });
            Common("gull", Tongue.S("海鸥"), "bird", "fish scraps", .3, "day", .3, .04, .6, 11, 250, 10, 120, "person dog cat", herd: true, flies: true, young: 1.5, lasts: 8, call: Tongue.S("嘎——"), who: Tongue.S("银鸥，灰背白身，黄嘴"));
            Common("crow", Tongue.S("乌鸦"), "bird", "grain scraps meat", .2, "day", .25, .03, .5, 11, 250, 10, 120, "cat fire", herd: true, flies: true, young: 2, lasts: 8, call: Tongue.S("呀——呀——"), who: Tongue.S("乌鸦，通体黑亮"));
            Common("owl", Tongue.S("猫头鹰"), "bird", "rat rabbit", .2, "night", .3, .05, .4, 9, 200, 5, 150, "person fire", flies: true, young: 2, lasts: 10, call: Tongue.S("咕——呜——"), who: Tongue.S("仓鸮，白心形脸"));
            Common("hawk", Tongue.S("鹰"), "bird", "rabbit rat hen", .3, "day", .4, .1, .5, 18, 400, 5, 200, "person fire", flies: true, young: 1, lasts: 10, call: Tongue.S("唳——"), who: Tongue.S("一只苍鹰"));
            Common("cod", Tongue.S("鳕鱼"), "fish", "", .1, "any", .2, .01, .8, 3, 10, 20, 0, "person", herd: true, young: 30, lasts: 30, who: Tongue.S("鳕鱼，橄榄色，肚皮白"), gives: ("fish", 0, 1));
            Common("rabbit", Tongue.S("兔子"), "quadruped", "grass", .15, "any", .2, .02, .6, 9, 60, 30, 5, "person dog wolf cat hawk fire", young: 12, lasts: 6, who: Tongue.S("野兔，灰褐"), gives: ("meat", 0, 2));
            Common("rat", Tongue.S("老鼠"), "quadruped", "grain bread scraps", .05, "night", .08, .005, .5, 3, 15, 30, 3, "cat person owl", young: 20, lasts: 5, call: Tongue.S("吱"), who: Tongue.S("灰老鼠"));
            Common("deer", Tongue.S("鹿"), "quadruped", "grass", 1.5, "any", 1, 1, 1.3, 13, 150, 200, 60, "person dog wolf fire", herd: true, young: .8, lasts: 14, who: Tongue.S("赤鹿"), gives: ("meat", 0, 30));
            Common("wolf", Tongue.S("狼"), "quadruped", "sheep goat deer rabbit hen pig meat", 2, "night", .8, .8, 1.6, 11, 120, 500, 1500, "fire", herd: true, young: 2, lasts: 14, call: Tongue.S("嗷呜——"), who: Tongue.S("灰狼，瘦，毛乱"));
        }

        /// <summary>The common animals the program knows, in order.</summary>
        public static IReadOnlyList<string> CommonIds => Order;

        /// <summary>A common one by its id (null: none).</summary>
        public static LifeSpecies CommonOf(string id) => Table.TryGetValue(id ?? "", out var s) ? s : null;

        /// <summary>
        /// A species as a world has it: the common one of that id (or the one it is said to be like, or a plain beast), with what the
        /// town's code and then the god say of it. Throws a FormatException at what does not read.
        /// </summary>
        public static LifeSpecies Made(string id, IEnumerable<JObject> said, Func<string, LifeSpecies> other = null, List<string> notes = null)
        {
            var words = said.Where(o => o != null).ToList();
            string like = words.Select(o => o["like"]?.Type == JTokenType.String ? ((string)o["like"]).Trim() : "").LastOrDefault(x => x.Length > 0) ?? "";
            LifeSpecies from = CommonOf(id);
            if (like.Length > 0 && like != id)
            {
                from = other?.Invoke(like) ?? CommonOf(like) ?? throw new FormatException($"like \"{like}\": there is no such animal; there are {string.Join(", ", Order)}");
                from = from.Copy();
                from._strengthSaid = false;
            }
            if (from == null)
            {
                if (words.Count == 0)
                    return null;
                from = new LifeSpecies();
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
    /// One animal with a name or a place in someone's herd (life.animal, life.herd): what species, whose, where it lives, whom it goes
    /// about with, where it grazes. Its look is its species', the variant-th of them, or one of its own (Who).
    /// </summary>
    public sealed class LifeAnimal
    {
        public string Id = "", Species = "", Name = "", Who = "", Code = "", Owner = "", Home = "", Follows = "", Range = "", Herd = "";
        public int Variant = 1;
        /// <summary>Put in by the god, or born here: not in the town's code, so the code read again does not take it away.</summary>
        public bool OfTheWorld;
        /// <summary>Where it was put when it has no home (the scene's metres); null: at its home.</summary>
        public double[] At;

        public LifeAnimal Copy() => (LifeAnimal)MemberwiseClone();
    }

    /// <summary>A flock as the town's code writes it: how many of a species, whose, where it is penned, where it grazes.</summary>
    public sealed class LifeHerdCode
    {
        public string Id = "", Species = "", Owner = "", Home = "", Range = "";
        public int Count;
    }

    /// <summary>The animals part of the life code: life.species, life.animal, life.herd (what they name is written before them).</summary>
    static class LifeAnimalCode
    {
        /// <summary>The folder an animal's own look is made in (one of a species: its kind's folder, LifeCode.KindsFolder).</summary>
        public const string Folder = "animals";
        public const int MostInHerd = 200;

        /// <summary>
        /// The Lua side: a table goes over as JSON. (Kept apart from LifeCode's prelude, which hands every field by its place.)
        /// </summary>
        public const string Prelude = @"
do
local function quote(s) return '""' .. s:gsub('[%c""\\]', function(c) return string.format('\\u%04x', c:byte()) end) .. '""' end
local function json(v, deep)
  local t = type(v)
  if t == 'nil' then return 'null' elseif t == 'boolean' then return tostring(v)
  elseif t == 'number' then if v ~= v or v == math.huge or v == -math.huge then return 'null' end return math.type(v) == 'integer' and tostring(v) or string.format('%.17g', v)
  elseif t == 'string' then return quote(v) elseif t ~= 'table' then error('a ' .. t .. ' cannot stand in it', 0) end
  if deep > 8 then error('a table too deep', 0) end
  local parts = {}
  if #v > 0 or next(v) == nil then for i = 1, #v do parts[i] = json(v[i], deep + 1) end return '[' .. table.concat(parts, ',') .. ']' end
  local keys = {}
  for k in pairs(v) do keys[#keys + 1] = tostring(k) end
  table.sort(keys)
  for _, k in ipairs(keys) do local x = v[k] if x == nil then x = v[tonumber(k)] end parts[#parts + 1] = quote(k) .. ':' .. json(x, deep + 1) end
  return '{' .. table.concat(parts, ',') .. '}'
end
__life_json = json
local ask, pcall, error, type, tostring = {}, pcall, error, type, tostring
local function add(name, example, f)
  life[name] = function(o)
    if type(o) ~= 'table' then error('life.' .. name .. ' takes a table: ' .. example, 2) end
    local ok, back = pcall(f, json(o, 0))
    if not ok then error((tostring(back):gsub('^[^:]*prelude:%d+: ', '')), 2) end
    return o.id
  end
end
add('species', 'life.species{ id = ""sheep"", eats = { ""grass"" }, a_day = 1.2 }', __life_species)
add('animal', 'life.animal{ id = ""dog.gate"", species = ""dog"", name = ""大黄"", owner = ""wang"", home = ""gate"" }', __life_animal)
add('herd', 'life.herd{ id = ""flock.liu"", species = ""sheep"", count = 20, owner = ""liu"", home = ""pen.liu"", range = ""pasture.north"" }', __life_herd)
add('wild', 'life.wild{ species = ""cod"", much = 1 }', __life_wild)
end
";

        public static void Install(LuaSandbox lua, LifeTown town, Func<object, string, string> idOf)
        {
            LuaSandbox.HostFunction Over(string what, Action<JObject> take) => a =>
            {
                try
                {
                    take(JToken.Parse(a.Length > 0 ? a[0] as string ?? "{}" : "{}") as JObject ?? new JObject());
                }
                catch (FormatException e)
                {
                    throw new LuaSandbox.HostError(what + ": " + e.Message);
                }
                return null;
            };
            lua.Register("__life_species", Over("life.species", o => Species(town, o, idOf(Said(o, "id"), "life.species"))));
            lua.Register("__life_animal", Over("life.animal", o => Animal(town, o, idOf(Said(o, "id"), "life.animal"))));
            lua.Register("__life_wild", Over("life.wild", o => Wild(town, o)));
            lua.Register("__life_herd", Over("life.herd", o => Herd(town, o, idOf(Said(o, "id"), "life.herd"))));
        }

        static string Said(JObject o, string key) => o[key] == null || o[key].Type == JTokenType.Null ? null : o[key].Type == JTokenType.String ? ((string)o[key]).Trim() : throw new FormatException(key + " is words (a string)");
        static string Word(JObject o, string key) => Said(o, key) ?? "";

        static void Only(JObject o, params string[] known)
        {
            var odd = o.Properties().Select(p => p.Name).Where(n => !known.Contains(n)).ToList();
            if (odd.Count > 0)
                throw new FormatException($"no such field: {string.Join(", ", odd)}; there are {string.Join(", ", known)}");
        }

        static void Species(LifeTown town, JObject o, string id)
        {
            if (town.SpeciesSaid.ContainsKey(id))
                throw new FormatException($"\"{id}\" is written twice");
            if (town.Kind(id) != null)
                throw new FormatException($"\"{id}\" is a life.kind of people already (a species and a kind are not called the same)");
            town.TakeColours(o, id);
            // Tried at once, so what does not read is told on its line.
            LifeSpecies.Made(id, new[] { o }, town.SpeciesAs);
            town.SpeciesSaid[id] = o;
            string decides = Word(o, "decides");
            if (decides.Length > 0 && LifeDecide.Problem(decides) is string problem && problem.Length > 0)
                throw new FormatException($"\"{id}\": decides: {problem}");
            string spreads = Word(o, "spreads");
            if (spreads.Length > 0 && LifeSpreadRule.Problem(spreads) is string wrong && wrong.Length > 0)
                throw new FormatException($"\"{id}\": spreads: {wrong}");
        }

        static string OfSpecies(LifeTown town, JObject o, string id)
        {
            string species = Word(o, "species");
            if (species.Length == 0 || town.SpeciesAs(species) == null)
                throw new FormatException($"\"{id}\": species is one written before it (life.species) or a common one ({string.Join(", ", LifeSpecies.CommonIds)}); no \"{species}\"");
            return species;
        }

        static string OfPerson(LifeTown town, JObject o, string key, string id)
        {
            string who = Word(o, key);
            if (who.Length > 0 && town.Person(who) == null)
                throw new FormatException($"\"{id}\": {key}: no person \"{who}\" yet (write life.person first)");
            return who;
        }

        static string OfPlace(LifeTown town, JObject o, string key, string id)
        {
            string at = Word(o, key);
            if (at.Length > 0 && town.Place(at) == null)
                throw new FormatException($"\"{id}\": {key} is a place written before it (no \"{at}\")");
            return at;
        }

        static void Fresh(LifeTown town, string id)
        {
            if (town.Animals.Any(x => x.Id == id) || town.Person(id) != null || town.Herds.Any(h => h.Id == id))
                throw new FormatException($"the id \"{id}\" is used twice");
        }

        static void Animal(LifeTown town, JObject o, string id)
        {
            town.TakeColours(o, id);
            Only(o, "id", "species", "name", "who", "owner", "home", "follows", "range", "variant", "at");
            Fresh(town, id);
            string species = OfSpecies(town, o, id);
            var x = new LifeAnimal
            {
                Id = id, Species = species, Name = Word(o, "name"), Who = Word(o, "who"), Owner = OfPerson(town, o, "owner", id), Home = OfPlace(town, o, "home", id),
                Follows = OfPerson(town, o, "follows", id), Range = OfPlace(town, o, "range", id),
            };
            x.Code = x.Who.Length > 0 ? Folder + "/" + id : LifeCode.KindsFolder + "/" + species;
            x.Variant = o["variant"] != null ? Math.Max(1, (int)o["variant"]) : x.Who.Length > 0 ? 1 : town.Animals.Count(a => a.Species == species && a.Who.Length == 0) + 1;
            if (o["at"] is JArray at && at.Count >= 2)
                x.At = new[] { (double)at[0], (double)at[1], at.Count > 2 ? (double)at[2] : 0 };
            if (x.Home.Length == 0 && x.At == null)
            {
                // (Someone's, with nowhere said: at their home.)
                x.Home = x.Owner.Length > 0 ? town.Person(x.Owner).Home : "";
                if (x.Home.Length == 0)
                    throw new FormatException($"\"{id}\" needs somewhere to live: home (a place) or at");
            }
            town.Animals.Add(x);
        }

        static void Wild(LifeTown town, JObject o)
        {
            Only(o, "species", "much");
            string species = OfSpecies(town, o, "life.wild");
            if (town.Wild.Any(w => w.Species == species))
                throw new FormatException($"\"{species}\" is written twice");
            double much = o["much"] == null ? 1 : o["much"].Type == JTokenType.Integer || o["much"].Type == JTokenType.Float ? (double)o["much"] : throw new FormatException("much is a number: 1 as many as such land holds");
            town.Wild.Add(new LifeWild { Species = species, Much = Math.Max(0, Math.Min(20, much)) });
        }

        static void Herd(LifeTown town, JObject o, string id)
        {
            town.TakeColours(o, id);
            Only(o, "id", "species", "count", "owner", "home", "range");
            Fresh(town, id);
            string species = OfSpecies(town, o, id);
            int count = o["count"] != null && (o["count"].Type == JTokenType.Integer || o["count"].Type == JTokenType.Float) ? (int)Math.Round((double)o["count"]) : 0;
            if (count < 1 || count > MostInHerd)
                throw new FormatException($"\"{id}\": count is how many there are, 1 to {MostInHerd} (more of them, wild: life.wild)");
            string home = OfPlace(town, o, "home", id), owner = OfPerson(town, o, "owner", id);
            if (home.Length == 0)
                home = owner.Length > 0 ? town.Person(owner).Home : throw new FormatException($"\"{id}\" needs home: where they are kept at night");
            var herd = new LifeHerdCode { Id = id, Species = species, Count = count, Owner = owner, Home = home, Range = OfPlace(town, o, "range", id) };
            town.Herds.Add(herd);
            int before = town.Animals.Count(a => a.Species == species && a.Who.Length == 0);
            for (int i = 1; i <= count; ++i)
                town.Animals.Add(new LifeAnimal
                {
                    Id = id + "." + i, Species = species, Owner = owner, Home = home, Range = herd.Range, Herd = id, Code = LifeCode.KindsFolder + "/" + species, Variant = before + i,
                });
        }
    }
}
