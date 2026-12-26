using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GenerationGame.Text;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// What something is good for (Docs/CraftAndInvention_Plan_20261222.md 6; life.goods{ does = ... }): a closed list, each tied to a
    /// system the world already has, so a thing nobody has thought of yet still does something. A thing may do several.
    /// </summary>
    public sealed class LifeUses
    {
        /// <summary>Meals one of it makes; how long one burns (a bundle of firewood: 1); how hot a fire it makes (degrees: a fuel, a bellows, a furnace).</summary>
        public double Food, Burns, Hot;
        /// <summary>The share of the cold it keeps off whoever wears it; hours one can go on working after dark by it; the share of an illness it takes off; how well one is thought of for having it (0 to 1).</summary>
        public double Warm, Light, Heals, Standing;
        /// <summary>A tool: how many times as fast a making goes with it (by what is made, or a way of making). Goods that keep so many times as long by it. Goods it does instead of, one of it for so many of those.</summary>
        public SortedDictionary<string, double> Faster = new SortedDictionary<string, double>(StringComparer.Ordinal), Keeps = new SortedDictionary<string, double>(StringComparer.Ordinal),
            Stuff = new SortedDictionary<string, double>(StringComparer.Ordinal);
        /// <summary>Building with it: the material it is like (it burns, soaks and holds warmth as that), how many times as fast a house goes up.</summary>
        public string Builds = "";
        public double BuildsFaster = 1;
        /// <summary>A vehicle: the kind it is like, how many times as much it holds and as fast it goes.</summary>
        public string Carries = "";
        public double Holds = 1, Speed = 1;
        /// <summary>Days one of it lasts in use (0: the usual for what it does).</summary>
        public double Lasts;

        public static readonly string[] Names = { "food", "burns", "hot", "warm", "light", "heals", "standing", "faster", "keeps", "stuff", "builds", "carries", "lasts" };

        public bool Any => Food > 0 || Burns > 0 || Hot > 0 || Warm > 0 || Light > 0 || Heals > 0 || Standing > 0 || Faster.Count > 0 || Keeps.Count > 0 || Stuff.Count > 0 || Builds.Length > 0 || Carries.Length > 0;

        /// <summary>Something one keeps and uses, not eats, burns or makes something of: one is enough.</summary>
        public bool Kept => Warm > 0 || Light > 0 || Standing > 0 || Faster.Count > 0 || Keeps.Count > 0 || Hot > 0 && Burns <= 0;

        /// <summary>A tool one works with: it breaks, and is mended by whoever can make it.</summary>
        public bool Tool => Faster.Count > 0 || Hot > 0 && Burns <= 0;

        /// <summary>Days it lasts in use: a light ten, what keeps food thirty, clothes and what one is seen with a year or so; a tool breaks instead (0).</summary>
        public double Days => Lasts > 0 ? Lasts : Tool ? 0 : Light > 0 ? 10 : Keeps.Count > 0 ? 30 : Warm > 0 ? 200 : 400;

        /// <summary>
        /// Read from what was written ({ food = 1.3 }, { faster = { bread = 1.2 }, lasts = 60 }, { builds = { like = "brick", faster = 1.2 } },
        /// { carries = { like = "handcart", holds = 1.3 } }). What does not read goes to `wrong` and is left out.
        /// </summary>
        public static LifeUses Read(JObject o, Action<string> wrong)
        {
            var u = new LifeUses();
            if (o == null)
                return u;
            double Num(JToken v, string key)
            {
                if (v.Type == JTokenType.Integer || v.Type == JTokenType.Float)
                    return Math.Max(0, (double)v);
                if (v.Type == JTokenType.String && double.TryParse((string)v, NumberStyles.Float, CultureInfo.InvariantCulture, out double read))
                    return Math.Max(0, read);
                wrong(key + " is a number");
                return 0;
            }
            void Map(JToken v, string key, SortedDictionary<string, double> into)
            {
                if (v is JObject map)
                    foreach (var p in map.Properties())
                    {
                        double n = Num(p.Value, key + "." + p.Name);
                        if (n > 0)
                            into[p.Name] = n;
                    }
                else if (!(v is JArray a && a.Count == 0))
                    wrong(key + " is a table of ids and numbers");
            }
            foreach (var p in o.Properties())
            {
                var v = p.Value;
                if (v.Type == JTokenType.Null)
                    continue;
                switch (p.Name)
                {
                    case "food": u.Food = Num(v, "food"); break;
                    case "burns": u.Burns = Num(v, "burns"); break;
                    case "hot": u.Hot = Num(v, "hot"); break;
                    case "warm": u.Warm = Math.Min(1, Num(v, "warm")); break;
                    case "light": u.Light = Math.Min(8, Num(v, "light")); break;
                    case "heals": u.Heals = Math.Min(1, Num(v, "heals")); break;
                    case "standing": u.Standing = Math.Min(1, Num(v, "standing")); break;
                    case "lasts": u.Lasts = Num(v, "lasts"); break;
                    case "faster": Map(v, "faster", u.Faster); break;
                    case "keeps": Map(v, "keeps", u.Keeps); break;
                    case "stuff": Map(v, "stuff", u.Stuff); break;
                    case "builds":
                        if (v is JObject b)
                        {
                            u.Builds = b["like"]?.ToString() ?? "";
                            if (b["faster"] != null)
                                u.BuildsFaster = Num(b["faster"], "builds.faster");
                        }
                        else if (v.Type == JTokenType.String)
                            u.Builds = (string)v;
                        else
                            wrong("builds is { like = a material, faster = 1.2 }");
                        break;
                    case "carries":
                        if (v is JObject c)
                        {
                            u.Carries = c["like"]?.ToString() ?? "";
                            if (c["holds"] != null)
                                u.Holds = Num(c["holds"], "carries.holds");
                            if (c["speed"] != null)
                                u.Speed = Num(c["speed"], "carries.speed");
                        }
                        else if (v.Type == JTokenType.String)
                            u.Carries = (string)v;
                        else
                            wrong("carries is { like = a kind of vehicle, holds = 1.2, speed = 1 }");
                        break;
                    default:
                        wrong($"no use \"{p.Name}\"; there are {string.Join(", ", Names)}");
                        break;
                }
            }
            return u;
        }

        /// <summary>Written back as it is read (what it does not do left out).</summary>
        public JObject Json()
        {
            var o = new JObject();
            void Put(string key, double v, double none = 0)
            {
                if (v != none)
                    o[key] = Math.Round(v, 3);
            }
            void Map(string key, SortedDictionary<string, double> map)
            {
                if (map.Count > 0)
                    o[key] = new JObject(map.Select(kv => new JProperty(kv.Key, Math.Round(kv.Value, 3))));
            }
            Put("food", Food);
            Put("burns", Burns);
            Put("hot", Hot);
            Put("warm", Warm);
            Put("light", Light);
            Put("heals", Heals);
            Put("standing", Standing);
            Map("faster", Faster);
            Map("keeps", Keeps);
            Map("stuff", Stuff);
            if (Builds.Length > 0)
                o["builds"] = new JObject { ["like"] = Builds, ["faster"] = Math.Round(BuildsFaster, 3) };
            if (Carries.Length > 0)
                o["carries"] = new JObject { ["like"] = Carries, ["holds"] = Math.Round(Holds, 3), ["speed"] = Math.Round(Speed, 3) };
            Put("lasts", Lasts);
            return o;
        }

        /// <summary>What it is good for, in a few words, for the log and the minds; names: what goods and ways of making are called.</summary>
        public string Words(Func<string, string> names)
        {
            string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
            string Share(double v) => Tongue.F($"{Math.Round(v * 10).ToString("0", CultureInfo.InvariantCulture)} 成");
            string More(double v) => v >= 1 ? Tongue.F($"快 {Share(v - 1)}") : Tongue.F($"慢 {Share(1 - v)}");
            var w = new List<string>();
            if (Food > 0) w.Add(Tongue.F($"能吃，一份顶 {N(Food)} 顿"));
            if (Burns > 0) w.Add(Tongue.F($"能烧，一份顶 {N(Burns)} 捆柴"));
            if (Hot > 0) w.Add(Tongue.F($"能把火烧到 {N(Hot)} 度"));
            if (Warm > 0) w.Add(Tongue.F($"穿着少冷 {Share(Warm)}"));
            if (Light > 0) w.Add(Tongue.F($"天黑后还能照着干 {N(Light)} 个钟头活"));
            if (Heals > 0) w.Add(Tongue.F($"病能短 {Share(Heals)}"));
            if (Standing > 0) w.Add(Tongue.S("体面"));
            foreach (var kv in Faster) w.Add(Tongue.F($"做{names(kv.Key)}{More(kv.Value)}"));
            foreach (var kv in Keeps) w.Add(Tongue.F($"让{names(kv.Key)}多放得住 {Share(kv.Value - 1)}"));
            foreach (var kv in Stuff) w.Add(Tongue.F($"能当{names(kv.Key)}用，一份顶 {N(kv.Value)}"));
            if (Builds.Length > 0) w.Add(Tongue.F($"盖房的料{(BuildsFaster > 1.001 ? Tongue.F($"，盖得{More(BuildsFaster)}") : "")}"));
            if (Carries.Length > 0) w.Add(Tongue.F($"能运东西{(Holds > 1.001 ? Tongue.F($"，多装 {Share(Holds - 1)}") : "")}{(Speed > 1.001 ? Tongue.F($"，{More(Speed)}") : "")}"));
            return string.Join(Tongue.S("；"), w);
        }
    }

    /// <summary>
    /// A way of making something new as it was written: by the referee of an idea, or the god (world.recipe): what comes of it (a new
    /// thing: name, what it is like, how it looks, what it is good for; or a better way of making goods there are: Better), and how it is made.
    /// </summary>
    public sealed class LifeRecipeSaid
    {
        public bool Can = true;
        public string Why = "", Name = "", Like = "", Looks = "", Better = "", At = "", Size = "", Made = "", Wet = "", From = "";
        public LifeUses Does = new LifeUses();
        public SortedDictionary<string, double> Uses = new SortedDictionary<string, double>(StringComparer.Ordinal);
        public List<string> Needs = new List<string>();
        public double Heat, PerHour, Hard = 1, Days = 7, Price, Keeps;
        /// <summary>It is a machine, joined of these parts (the world works out whether it goes: LifeSeen); null: goods or a way of making them.</summary>
        public LifeIdea Join;
        /// <summary>What did not read, or was held to what the world allows.</summary>
        public List<string> Notes = new List<string>();

        public static LifeRecipeSaid Read(JObject o)
        {
            var r = new LifeRecipeSaid();
            string Word(string key) => o[key] is JValue v && v.Type == JTokenType.String ? ((string)v).Trim() : "";
            double Num(string key, double otherwise)
            {
                var v = o[key];
                if (v == null || v.Type == JTokenType.Null)
                    return otherwise;
                if (v.Type == JTokenType.Integer || v.Type == JTokenType.Float)
                    return (double)v;
                return double.TryParse(v.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double n) ? n : otherwise;
            }
            r.Can = !(o["can"] is JValue can && can.Type == JTokenType.Boolean && !(bool)can);
            r.Why = Word("why");
            r.Name = Word("name");
            r.Like = Word("like");
            r.Looks = Word("looks");
            r.Better = Word("better");
            r.At = Word("at");
            r.Size = Word("size");
            r.Made = Word("made");
            r.Wet = Word("wet");
            r.From = Word("from");
            r.Heat = Math.Max(0, Num("heat", 0));
            r.PerHour = Math.Max(0, Num("per_hour", 0));
            r.Hard = Math.Max(.5, Math.Min(5, Num("hard", 1)));
            r.Days = Math.Max(1, Math.Min(60, Num("days", 7)));
            r.Price = Math.Max(0, Num("price", 0));
            r.Keeps = Math.Max(0, Num("keeps_days", 0));
            if (o["join"] is JObject join && join["work"]?.Type == JTokenType.String && ((string)join["work"]).Length > 0)
            {
                string Said(string key) => join[key]?.Type == JTokenType.String ? ((string)join[key]).Trim() : "";
                List<string> All(string key) => (join[key] as JArray ?? new JArray()).Where(x => x.Type == JTokenType.String).Select(x => ((string)x).Trim()).Where(x => x.Length > 0).ToList();
                r.Join = new LifeIdea { Do = "join", Work = Said("work"), At = Said("at"), Drive = Said("drive"), Parts = All("parts"), Lift = All("lift"), Called = r.Name };
            }
            r.Does = LifeUses.Read(o["does"] as JObject, r.Notes.Add);
            if (o["uses"] is JObject uses)
                foreach (var p in uses.Properties())
                    if ((p.Value.Type == JTokenType.Integer || p.Value.Type == JTokenType.Float) && (double)p.Value > 0)
                        r.Uses[p.Name] = (double)p.Value;
            if (o["needs"] is JArray needs)
                r.Needs.AddRange(needs.Where(n => n.Type == JTokenType.String).Select(n => ((string)n).Trim()).Where(n => n.Length > 0));
            return r;
        }
    }
}
