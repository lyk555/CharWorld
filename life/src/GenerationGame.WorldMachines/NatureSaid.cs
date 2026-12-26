using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldMachines
{
    /// <summary>
    /// A world's nature as it is said (Docs/Machines_Plan_20261223.md 4.4): the real one, or one made up of a seed (made_up), with laws of
    /// its own over it (laws, kinds, gifts, smelts, by id: said again, the later stands) and without some (without). What is said is all
    /// that is kept: the nature is made of it again.
    /// </summary>
    public static class NatureSaid
    {
        public static readonly string[] Fields = { "made_up", "fire", "free", "kinds", "laws", "gifts", "smelts", "without" };
        static readonly string[] KindFields = { "id", "name" },
            LawFields = { "id", "name", "takes", "also", "gives", "of", "when", "share", "tight", "most", "least", "needs", "level", "shows", "sight", "rule", "stays" },
            GiftFields = { "id", "name", "gives", "of", "when", "watts", "level" }, SmeltFields = { "id", "name", "takes", "heat", "gives", "share", "shows" };

        /// <summary>What the town's code says with what the god says over it: lists put together, the god's row of an id in place of the code's. Null: nothing said.</summary>
        public static JObject Over(JObject under, JObject over)
        {
            if (under == null || over == null)
                return over ?? under;
            var o = (JObject)under.DeepClone();
            // (Another world's nature altogether: what was said of the one before goes.)
            if (over["made_up"] != null && !JToken.DeepEquals(over["made_up"], under["made_up"]))
                o = new JObject();
            foreach (var p in over.Properties())
                if (p.Value is JArray list && o[p.Name] is JArray was)
                {
                    var rows = was.Where(x => !(x is JObject r) || !list.OfType<JObject>().Any(y => JToken.DeepEquals(y["id"], r["id"]))).Concat(list).Select(x => x.DeepClone()).ToList();
                    o[p.Name] = new JArray(rows);
                }
                else
                    o[p.Name] = p.Value.DeepClone();
            // What is said again is there again.
            if (o["without"] is JArray without)
                foreach (string key in new[] { "laws", "gifts", "smelts" })
                    foreach (var row in (over[key] as JArray ?? new JArray()).OfType<JObject>())
                        foreach (var x in without.Where(x => JToken.DeepEquals(x, row["id"])).ToList())
                            if (!(over["without"] is JArray now && now.Any(y => JToken.DeepEquals(y, x))))
                                x.Remove();
            return o;
        }

        /// <summary>The nature said; a FormatException, saying what there is, at what does not read. `rule`: the share a piece of code gives (at: what comes in).</summary>
        public static Nature Made(JObject said, Func<string, Func<NatureAt, double>> rule = null)
        {
            if (said == null || !said.HasValues)
                return NatureReal.World();
            Check(said, Fields, "nature");
            bool fire = Flag(said, "fire", true), free = Flag(said, "free", false);
            Nature n;
            if (said["made_up"] != null && said["made_up"].Type != JTokenType.Null)
                n = NatureMadeUp.World((long)Number(said, "made_up", 0, 0, 1e9), new NatureMadeUpOptions { Fire = fire, MostShare = free ? 1.6 : 1 });
            else
            {
                n = NatureReal.Bare();
                NatureReal.Gifts(n);
                NatureReal.Handwork(n);
                if (fire)
                    NatureReal.Heat(n);
                NatureReal.Smelts(n);
            }
            foreach (var x in said["without"] as JArray ?? new JArray())
            {
                string id = x.ToString();
                if (n.Laws.RemoveAll(l => l.Id == id) + n.Gifts.RemoveAll(g => g.Id == id) + n.Smelts.RemoveAll(s => s.Id == id) == 0)
                    throw new FormatException($"without: no law, gift or smelt \"{id}\"; there are {string.Join(", ", n.Laws.Select(l => l.Id).Concat(n.Gifts.Select(g => g.Id)).Concat(n.Smelts.Select(s => s.Id)))}");
            }
            foreach (var o in Rows(said, "kinds"))
            {
                Check(o, KindFields, "kinds");
                string id = Id(o, "kinds");
                n.Kinds.RemoveAll(k => k.Id == id && k.Own);
                if (n.Kind(id) != null)
                    throw new FormatException($"kinds: \"{id}\" is there already");
                n.Kinds.Add(new NatureKind { Id = id, Name = Word(o, "name", id), Level = Tongue.S("强弱"), Own = true });
            }
            string Kind(JObject o, string key, bool end, string what)
            {
                string id = Word(o, key);
                var k = n.Kind(id);
                if (k == null || k.Out && !end)
                    throw new FormatException($"{what}: {key} is a kind of force: {string.Join(", ", n.Kinds.Where(x => end || !x.Out).Select(x => x.Id + " " + x.Name))} (no \"{id}\"; a new one goes in kinds first)");
                return id;
            }
            string Stuff(string id, string what) => n.Stuff(id) != null ? id : throw new FormatException($"{what}: no stuff \"{id}\"; there are {string.Join(", ", n.Stuffs.Select(s => s.Id + " " + s.Name))}");
            foreach (var o in Rows(said, "gifts"))
            {
                string id = Id(o, "gifts"), what = $"gifts \"{id}\"";
                Check(o, GiftFields, what);
                var g = new NatureGift
                {
                    Id = id, Kind = Kind(o, "gives", false, what), Stuff = Stuff(Word(o, "of"), what), Stands = 1 / Number(o, "watts", 5, .001, 1000), Level = Number(o, "level", 1, 0, 1e4), Watts = 20000, Own = true, When = When(o, what),
                };
                g.Name = Word(o, "name", Tongue.F($"放着的{n.Stuff(g.Stuff).Name}"));
                n.Gifts.RemoveAll(x => x.Id == id);
                n.Gifts.Add(g);
            }
            foreach (var o in Rows(said, "laws"))
            {
                string id = Id(o, "laws"), what = $"laws \"{id}\"";
                Check(o, LawFields, what);
                var l = new NatureLaw
                {
                    Id = id, Takes = Kind(o, "takes", false, what), Gives = Kind(o, "gives", true, what), Also = Word(o, "also").Length > 0 ? Kind(o, "also", false, what) : "", When = When(o, what), Own = true,
                    Of = (o["of"] is JArray of ? of.Select(x => x.ToString()) : new[] { Word(o, "of", "stone") }).Select(x => Stuff(x, what)).ToArray(),
                    Tight = Number(o, "tight", .2, 0, 1), Most = Number(o, "most", 40, .01, 1e5), Least = Number(o, "least", 2, 0, 1e5), Needs = Number(o, "needs", 0, 0, 1e4), Shows = Number(o, "shows", .6, 0, 1), Sight = Word(o, "sight"), Fixed = Flag(o, "stays", false),
                };
                l.Share = Number(o, "share", l.Gives == "lift" ? 5 : .6, 0, l.Gives == "lift" ? 1000 : 10);
                l.GivesLevel = Number(o, "level", l.Gives == "turn" ? 30 : l.Gives == "push" ? 20 : l.Gives == "heat" ? 600 : 1, 0, 1e4);
                l.Name = Word(o, "name", Tongue.F($"{string.Join(Tongue.S("、"), l.Of.Select(x => n.Stuff(x).Name))}做的{n.Kind(l.Takes).Name}变{n.Kind(l.Gives).Name}"));
                string code = Word(o, "rule");
                if (code.Length > 0)
                    l.ShareBy = rule?.Invoke(code) ?? throw new FormatException(what + ": rule cannot be run here");
                n.Laws.RemoveAll(x => x.Id == id);
                n.Laws.Add(l);
            }
            foreach (var o in Rows(said, "smelts"))
            {
                string id = Id(o, "smelts"), what = $"smelts \"{id}\"";
                Check(o, SmeltFields, what);
                var takes = (o["takes"] as JObject ?? throw new FormatException(what + ": takes is { stuff = kilograms, ... }")).Properties().Select(p => new KeyValuePair<string, double>(p.Name, Number(o["takes"] as JObject, p.Name, 1, 0, 1000))).ToList();
                string gives = Word(o, "gives");
                if (takes.Count == 0 || gives.Length == 0)
                    throw new FormatException(what + ": takes is what goes in, gives what comes out");
                if (n.Stuff(gives) == null)
                    n.Stuffs.Add(new NatureStuff { Id = gives, Name = Word(o, "name", gives), Like = "iron", Strength = 40, Gives = 1200, Hours = 3, Density = 5000, Own = true });
                n.Smelts.RemoveAll(s => s.Id == id);
                n.Smelts.Add(new NatureSmelt { Id = id, Name = Tongue.F($"烧出{(n.Stuff(gives)?.Name ?? gives)}"), Takes = takes, Heat = Number(o, "heat", 900, 20, 3000), Gives = gives, Share = Number(o, "share", .5, .001, 100), Shows = Number(o, "shows", .5, 0, 1), Own = true });
            }
            var ring = n.Ring();
            if (ring.Count > 0)
                n.Notes.Add("these laws in a ring give more than goes in: " + string.Join(" > ", ring.Select(l => l.Id)));
            return n;
        }

        static IEnumerable<JObject> Rows(JObject said, string key)
        {
            var t = said[key];
            if (t == null || t.Type == JTokenType.Null || t is JObject none && !none.HasValues)
                return Enumerable.Empty<JObject>();
            return t is JArray list && list.All(x => x is JObject) ? list.OfType<JObject>() : throw new FormatException(key + " is a list of tables: " + key + " = { { id = \"...\" } }");
        }

        static void Check(JObject o, string[] fields, string what)
        {
            var odd = o.Properties().Select(p => p.Name).Where(x => Array.IndexOf(fields, x) < 0).ToList();
            if (odd.Count > 0)
                throw new FormatException($"{what}: no such field: {string.Join(", ", odd)}; there are {string.Join(", ", fields)}");
        }

        static string Id(JObject o, string what) => Word(o, "id") is string id && id.Length > 0 && id.All(c => char.IsLetterOrDigit(c) || c == '.' || c == '_') ? id : throw new FormatException(what + ": each has an id (letters and digits)");
        static string Word(JObject o, string key, string otherwise = "") => o[key]?.Type == JTokenType.String && ((string)o[key]).Trim().Length > 0 ? ((string)o[key]).Trim() : otherwise;
        static bool Flag(JObject o, string key, bool otherwise) => o[key]?.Type == JTokenType.Boolean ? (bool)o[key] : otherwise;

        static double Number(JObject o, string key, double otherwise, double least, double most)
        {
            var v = o[key];
            if (v == null || v.Type == JTokenType.Null)
                return otherwise;
            return v.Type == JTokenType.Integer || v.Type == JTokenType.Float ? Math.Max(least, Math.Min(most, (double)v)) : throw new FormatException(key + " is a number");
        }

        static NatureWhen When(JObject o, string what)
        {
            var when = NatureWhen.Always;
            foreach (string word in o["when"] is JArray list ? list.Select(x => x.ToString()) : new[] { Word(o, "when") })
                when |= word == "" || word == "always" ? NatureWhen.Always : word == "night" ? NatureWhen.Night : word == "day" ? NatureWhen.Day : word == "rain" ? NatureWhen.Rain : word == "dry" ? NatureWhen.Dry : word == "cold" ? NatureWhen.Cold
                    : word == "warm" ? NatureWhen.Warm : throw new FormatException(what + ": when is night, day, rain, dry, cold, warm (or left out: always)");
            return when;
        }
    }
}
