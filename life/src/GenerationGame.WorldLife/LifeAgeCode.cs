using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Lua;
using GenerationGame.Text;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// The stages of a life and where they begin, in years (life.ages; Docs/LifeCycle_Plan_20261222.md 4.1): in arms, a child, half-grown,
    /// grown, old. A town that says nothing of ages has none of this (LifeTown.Ages null), and lives as it did.
    /// </summary>
    public sealed class LifeAges
    {
        public double Child = 3, Youth = 12, Adult = 16, Old = 55;
        /// <summary>How old the player is when the world begins.</summary>
        public double Player = 28;

        public const int InArms = 0, AChild = 1, HalfGrown = 2, Grown = 3, AnOld = 4;
        public static readonly string[] StageIds = { "in_arms", "child", "youth", "adult", "old" };
        public static readonly string[] StageNames = { Tongue.S("怀里抱的"), Tongue.S("孩子"), Tongue.S("半大"), Tongue.S("成人"), Tongue.S("老人") };

        public int StageAt(double age) => age < Child ? InArms : age < Youth ? AChild : age < Adult ? HalfGrown : age < Old ? Grown : AnOld;
    }

    /// <summary>Who treats the ill (life.heal): for how much, how much good it does (0 to 1), whether they help at births.</summary>
    public sealed class LifeHealer
    {
        public string Who = "";
        public double Price = 2, Helps = .5;
        public bool Birth;
        /// <summary>The illnesses they know (none said: any).</summary>
        public List<string> Ills = new List<string>();
    }

    /// <summary>
    /// An illness, as numbers (an open table, as vehicles and animals: life.illness, world.illness; Docs/LifeCycle_Plan_20261222.md 5.2):
    /// how one comes by it, how it passes on, how long, how hard, whether it lays one up, how long one is safe from it after.
    /// </summary>
    public sealed class LifeIllness
    {
        public string Id = "", Name = "";
        /// <summary>The chance a day of coming by it of oneself: chilled through all day, wet through all day, with nothing left of one's strength, having eaten what had gone off, having given birth; and in each season, for anyone.</summary>
        public double Cold, Wet, Weak, Foul, Birth;
        public double[] Seasons = new double[4];
        /// <summary>The chance an hour of taking it from someone who has it, in one room with them.</summary>
        public double Spread;
        /// <summary>Days it is carried and passed on before it shows; days it lasts, from and to.</summary>
        public double Hidden, From = 3, To = 6;
        /// <summary>How much of one's strength it takes a day (strength is 0 to 1).</summary>
        public double Harm = .03;
        /// <summary>It keeps one at home; else one goes about with it.</summary>
        public bool Lays = true;
        /// <summary>Days after it in which one does not take it again (less than nought: never again).</summary>
        public double Safe;
        /// <summary>Goods that help against it, by id ("" none in particular; anything that heals helps too).</summary>
        public string Cure = "";

        static readonly string[] Causes = { "cold", "wet", "weak", "foul", "birth", "spring", "summer", "autumn", "winter" };
        static readonly string[] Fields = { "id", "name", "like", "catch", "spread", "hidden", "days", "harm", "lays", "safe", "cure" };

        static readonly Dictionary<string, LifeIllness> Common = new[]
        {
            new LifeIllness { Id = "chill", Name = Tongue.S("风寒"), Cold = .5, Wet = .12, Weak = .02, Seasons = new[] { .004, .001, .005, .012 }, Spread = .008, Hidden = .5, From = 3, To = 6, Harm = .035, Safe = 10 },
            new LifeIllness { Id = "flux", Name = Tongue.S("痢疾"), Foul = .35, Weak = .01, Seasons = new[] { .001, .005, .002, .0005 }, Spread = .006, Hidden = .5, From = 3, To = 7, Harm = .06, Safe = 14 },
            new LifeIllness { Id = "consumption", Name = Tongue.S("痨病"), Weak = .012, Seasons = new[] { .0001, .0001, .0001, .0002 }, Spread = .0004, Hidden = 4, From = 28, To = 84, Harm = .024, Lays = false },
            new LifeIllness { Id = "childbed", Name = Tongue.S("产后热"), Birth = .06, From = 3, To = 7, Harm = .1 },
            new LifeIllness { Id = "plague", Name = Tongue.S("瘟疫"), Spread = .035, Hidden = 1.5, From = 4, To = 8, Harm = .21, Safe = -1 },
        }.ToDictionary(x => x.Id, StringComparer.Ordinal);

        public static IEnumerable<string> CommonIds => Common.Keys;
        public static LifeIllness CommonOf(string id) => id != null && Common.TryGetValue(id, out var x) ? x.Copy() : null;

        public LifeIllness Copy()
        {
            var c = (LifeIllness)MemberwiseClone();
            c.Seasons = (double[])Seasons.Clone();
            return c;
        }

        /// <summary>One made of what is said of it, a layer over another, over the common one of its name (or the one it is like); null: nothing known of it.</summary>
        public static LifeIllness Made(string id, IEnumerable<JObject> said, Func<string, LifeIllness> other)
        {
            var made = CommonOf(id);
            foreach (var o in said.Where(o => o != null))
            {
                if (o["like"]?.Type == JTokenType.String)
                {
                    made = other((string)o["like"])?.Copy() ?? CommonOf((string)o["like"]) ?? throw new FormatException($"\"{id}\": like is an illness there is ({string.Join(", ", CommonIds)}); no \"{o["like"]}\"");
                    made.Id = id;
                }
                made = made ?? new LifeIllness { Id = id, Name = id };
                made.Take(o);
            }
            return made;
        }

        void Take(JObject o)
        {
            var odd = o.Properties().Select(p => p.Name).Where(n => Array.IndexOf(Fields, n) < 0).ToList();
            if (odd.Count > 0)
                throw new FormatException($"\"{Id}\": no such field: {string.Join(", ", odd)}; there are {string.Join(", ", Fields)}");
            double Number(JToken v, string what, double least, double most) =>
                v.Type == JTokenType.Integer || v.Type == JTokenType.Float ? Math.Max(least, Math.Min(most, (double)v)) : throw new FormatException($"\"{Id}\": {what} is a number from {least} to {most}");
            if (o["name"]?.Type == JTokenType.String)
                Name = (string)o["name"];
            if (o["cure"]?.Type == JTokenType.String)
                Cure = (string)o["cure"];
            if (o["lays"]?.Type == JTokenType.Boolean)
                Lays = (bool)o["lays"];
            if (o["spread"] is JToken spread)
                Spread = Number(spread, "spread (the chance an hour in one room)", 0, 1);
            if (o["hidden"] is JToken hidden)
                Hidden = Number(hidden, "hidden (days before it shows)", 0, 365);
            if (o["harm"] is JToken harm)
                Harm = Number(harm, "harm (of one's strength a day)", 0, 5);
            if (o["safe"] is JToken safe)
                Safe = Number(safe, "safe (days after it one does not take it again; -1 never)", -1, 100000);
            if (o["days"] is JArray days && days.Count == 2)
            {
                From = Number(days[0], "days[1]", .1, 5000);
                To = Math.Max(From, Number(days[1], "days[2]", .1, 5000));
            }
            else if (o["days"] is JToken one)
                From = To = Number(one, "days (how many, or { from, to })", .1, 5000);
            if (o["catch"] is JToken given)
            {
                if (!(given is JObject c))
                    throw new FormatException($"\"{Id}\": catch is the chance a day by what brings it on: catch = {{ cold = .3, winter = .01 }} ({string.Join(", ", Causes)})");
                foreach (var p in c.Properties())
                {
                    double v = Number(p.Value, "catch." + p.Name, 0, 1);
                    switch (p.Name)
                    {
                        case "cold": Cold = v; break;
                        case "wet": Wet = v; break;
                        case "weak": Weak = v; break;
                        case "foul": Foul = v; break;
                        case "birth": Birth = v; break;
                        default:
                            int season = Array.IndexOf(LifeWorld.SeasonIds, p.Name);
                            Seasons[season >= 0 ? season : throw new FormatException($"\"{Id}\": catch has {p.Name}; there are {string.Join(", ", Causes)}")] = v;
                            break;
                    }
                }
            }
        }

        public JObject Json()
        {
            var c = new JObject();
            void Put(string key, double v)
            {
                if (v > 0)
                    c[key] = v;
            }
            Put("cold", Cold);
            Put("wet", Wet);
            Put("weak", Weak);
            Put("foul", Foul);
            Put("birth", Birth);
            for (int i = 0; i < 4; ++i)
                Put(LifeWorld.SeasonIds[i], Seasons[i]);
            return new JObject { ["id"] = Id, ["name"] = Name, ["catch"] = c, ["spread"] = Spread, ["hidden"] = Hidden, ["days"] = new JArray(From, To), ["harm"] = Harm, ["lays"] = Lays, ["safe"] = Safe, ["cure"] = Cure };
        }
    }

    public sealed partial class LifeTown
    {
        /// <summary>The stages of a life here (life.ages, or anyone written with an age); null: nobody ages.</summary>
        public LifeAges Ages;
        /// <summary>What the code says of illnesses, by id (over the common ones).</summary>
        public SortedDictionary<string, JObject> IllnessesSaid = new SortedDictionary<string, JObject>(StringComparer.Ordinal);
        public List<LifeHealer> Healers = new List<LifeHealer>();
        /// <summary>Names for those born here (life.names): boys', girls'; none: made of the family's and a few common ones.</summary>
        public List<string> BoysNames = new List<string>(), GirlsNames = new List<string>();

        /// <summary>An illness as this town has it, with what its rules say of it; null: none of that name.</summary>
        public LifeIllness IllnessAs(string id)
        {
            if (string.IsNullOrEmpty(id))
                return null;
            IllnessesSaid.TryGetValue(id, out var code);
            Rules.Illnesses.TryGetValue(id, out var rules);
            return LifeIllness.Made(id, new[] { code, rules }, other => other == id ? null : IllnessAs(other));
        }

        public IEnumerable<string> KnownIllnesses() => LifeIllness.CommonIds.Concat(IllnessesSaid.Keys).Concat(Rules.Illnesses.Keys).Distinct();
    }

    /// <summary>The ages, illness and families part of the life code: life.ages, life.illness, life.heal, life.names, and life.person's and life.kind's age, sex, parents.</summary>
    static class LifeAgeCode
    {
        /// <summary>After LifeAnimalCode's prelude (which leaves __life_json): the person and the kind as before, then what is said of their age.</summary>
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
add('ages', 'life.ages{ child = 3, youth = 12, adult = 16, old = 55 }', __life_ages)
add('illness', 'life.illness{ id = ""pox"", name = ""天花"", spread = .03, days = { 6, 10 }, harm = .1 }', __life_illness)
add('heal', 'life.heal{ who = ""wu"", price = 2, helps = .5, birth = true }', __life_heal)
add('names', 'life.names{ boys = { ""大海"" }, girls = { ""小莲"" } }', __life_names)
local person, kind, age, ages = life.person, life.kind, __life_age, __life_kind_ages
local function over(first, second, what)
  return function(o)
    local ok, back = pcall(first, o)
    if not ok then error((tostring(back):gsub('^[^:]*prelude:%d+: ', '')), 2) end
    if type(o) == 'table' and (o.age ~= nil or o.ages ~= nil or o.sex ~= nil or o.parents ~= nil) then
      ok, back = pcall(second, o.id, json({ age = o.age, ages = o.ages, sex = o.sex, parents = o.parents }, 0))
      if not ok then error((tostring(back):gsub('^[^:]*prelude:%d+: ', '')), 2) end
    end
    return o.id
  end
end
life.person = over(person, age, 'life.person')
life.kind = over(kind, ages, 'life.kind')
end
";

        static double Number(JObject o, string key, double otherwise, double least, double most, string what)
        {
            var v = o[key];
            if (v == null || v.Type == JTokenType.Null)
                return otherwise;
            double d = v.Type == JTokenType.Integer || v.Type == JTokenType.Float ? (double)v : throw new LuaSandbox.HostError($"{what}: {key} is a number");
            return d >= least && d <= most ? d : throw new LuaSandbox.HostError($"{what}: {key} is from {least} to {most}");
        }

        static string Sex(JObject o, string what)
        {
            if (o["sex"] == null || o["sex"].Type == JTokenType.Null)
                return "";
            switch ((o["sex"].ToString()).Trim().ToLowerInvariant())
            {
                case "f": case "female": case "woman": case "girl": case "女": return "f";
                case "m": case "male": case "man": case "boy": case "男": return "m";
                default: throw new LuaSandbox.HostError(what + ": sex is \"woman\" or \"man\"");
            }
        }

        static void Only(JObject o, string what, params string[] fields)
        {
            var odd = o.Properties().Select(p => p.Name).Where(n => Array.IndexOf(fields, n) < 0).ToList();
            if (odd.Count > 0)
                throw new LuaSandbox.HostError($"{what}: no such field: {string.Join(", ", odd)}; there are {string.Join(", ", fields)}");
        }

        public static void Install(LuaSandbox lua, LifeTown town)
        {
            JObject Table(object[] a, int i) => JToken.Parse(a.Length > i ? a[i] as string ?? "{}" : "{}") as JObject ?? new JObject();
            lua.Register("__life_ages", a =>
            {
                var o = Table(a, 0);
                Only(o, "life.ages", "child", "youth", "adult", "old", "player");
                var ages = town.Ages ?? new LifeAges();
                ages.Child = Number(o, "child", ages.Child, 0, 200, "life.ages");
                ages.Youth = Number(o, "youth", ages.Youth, 0, 400, "life.ages");
                ages.Adult = Number(o, "adult", ages.Adult, 0, 600, "life.ages");
                ages.Old = Number(o, "old", ages.Old, 1, 100000, "life.ages");
                ages.Player = Number(o, "player", ages.Player, 1, 100000, "life.ages");
                if (!(ages.Child <= ages.Youth && ages.Youth <= ages.Adult && ages.Adult < ages.Old))
                    throw new LuaSandbox.HostError("life.ages: the stages go in order: child (walks by itself), youth (helps at work), adult, old, in years");
                town.Ages = ages;
                return null;
            });
            lua.Register("__life_age", a =>
            {
                var o = Table(a, 1);
                var person = town.Person(a[0] as string ?? "");
                if (person == null)
                    return null;
                string what = $"life.person \"{person.Id}\"";
                if (o["age"] != null)
                {
                    person.Age = Number(o, "age", 0, 0, 100000, what);
                    town.Ages = town.Ages ?? new LifeAges();
                }
                person.Sex = Sex(o, what);
                if (o["parents"] is JToken given && given.Type != JTokenType.Null)
                {
                    var parents = given is JArray list ? list.Select(x => x.ToString()).ToList() : given.Type == JTokenType.String ? new List<string> { (string)given } : throw new LuaSandbox.HostError(what + ": parents is their ids: parents = { \"zhou\", \"zhous\" }");
                    foreach (string id in parents)
                        if (town.Person(id) == null || id == person.Id)
                            throw new LuaSandbox.HostError($"{what}: parents: no person \"{id}\" yet (write the parents first)");
                    person.Parents = parents.Take(2).ToList();
                }
                return null;
            });
            lua.Register("__life_kind_ages", a =>
            {
                var o = Table(a, 1);
                var kind = town.Kind(a[0] as string ?? "");
                if (kind == null)
                    return null;
                string what = $"life.kind \"{kind.Id}\"";
                kind.Sex = Sex(o, what);
                if (o["ages"] is JToken ages && ages.Type != JTokenType.Null)
                {
                    if (!(ages is JArray two) || two.Count != 2 || two.Any(x => x.Type != JTokenType.Integer && x.Type != JTokenType.Float) || (double)two[0] < 0 || (double)two[1] < (double)two[0])
                        throw new LuaSandbox.HostError(what + ": ages is from how old to how old they are: ages = { 20, 50 }");
                    kind.Ages = new[] { (double)two[0], (double)two[1] };
                    town.Ages = town.Ages ?? new LifeAges();
                }
                return null;
            });
            lua.Register("__life_illness", a =>
            {
                var o = Table(a, 0);
                string id = o["id"]?.Type == JTokenType.String ? (string)o["id"] : throw new LuaSandbox.HostError("life.illness needs an id (id = \"pox\")");
                if (town.IllnessesSaid.ContainsKey(id))
                    throw new LuaSandbox.HostError($"life.illness: \"{id}\" is written twice");
                try
                {
                    LifeIllness.Made(id, new[] { o }, town.IllnessAs);
                }
                catch (FormatException e)
                {
                    throw new LuaSandbox.HostError("life.illness: " + e.Message);
                }
                town.IllnessesSaid[id] = o;
                return null;
            });
            lua.Register("__life_heal", a =>
            {
                var o = Table(a, 0);
                Only(o, "life.heal", "who", "price", "helps", "birth", "ills");
                string who = o["who"]?.ToString() ?? "";
                if (town.Person(who) == null)
                    throw new LuaSandbox.HostError($"life.heal: who treats the ill is a person written before it (no \"{who}\")");
                town.Healers.Add(new LifeHealer
                {
                    Who = who, Price = Number(o, "price", 2, 0, 10000, "life.heal"), Helps = Number(o, "helps", .5, 0, 1, "life.heal"),
                    Birth = o["birth"]?.Type == JTokenType.Boolean && (bool)o["birth"], Ills = (o["ills"] as JArray)?.Select(x => x.ToString()).ToList() ?? new List<string>(),
                });
                return null;
            });
            lua.Register("__life_names", a =>
            {
                var o = Table(a, 0);
                Only(o, "life.names", "boys", "girls");
                List<string> Of(string key) => (o[key] as JArray)?.Select(x => x.ToString().Trim()).Where(x => x.Length > 0).Distinct().ToList() ?? new List<string>();
                town.BoysNames = Of("boys");
                town.GirlsNames = Of("girls");
                return null;
            });
        }
    }
}
