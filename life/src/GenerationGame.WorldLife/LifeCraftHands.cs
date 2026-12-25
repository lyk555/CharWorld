using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Lua;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// The god's hands on what people can do (Docs/CraftAndInvention_Plan_20261222.md 10.1): world.knows (who can do what, how well, what
    /// is being worked out, what is lost), world.teach (someone knows a craft from now), world.recipe (a new thing and the way of making
    /// it, or a better way of making something: his word is not held to a step past what the town has).
    /// </summary>
    static class LifeCraftHands
    {
        static double R(double v, int digits = 2) => Math.Round(v, digits);

        /// <summary>world.knows(): every craft, who can do it; world.knows(who): one person's, and what they are working out.</summary>
        public static JToken Knows(LifeWorld w, JToken of)
        {
            string who = LifeHands.Text(of);
            if (who.Length > 0 && !(w.Craft(who) is LifeMake))
            {
                string id = Whose(w, who);
                var o = new JObject
                {
                    ["who"] = id, ["name"] = w.Name(id),
                    ["crafts"] = new JArray(w.Crafts(id).Select(c => (JToken)new JObject { ["id"] = c.Craft, ["name"] = w.CraftName(c.Craft), ["skill"] = R(c.Skill), ["hides"] = w.Hides(id, c.Craft) })),
                };
                if (w.TryOf(id) is LifeTry x)
                    o["working_out"] = Trying(x);
                if (w.StateOf(id)?.Offers.Count > 0)
                    o["sells_of_their_own"] = new JArray(w.StateOf(id).Offers);
                return o;
            }
            var all = new JObject
            {
                ["crafts"] = new JArray(w.TownCrafts().Where(c => who.Length == 0 || c.Craft == who).Select(c =>
                {
                    var m = w.Craft(c.Craft);
                    var o = Row(w, m);
                    o["by"] = new JArray(c.Who.Select(k => (JToken)new JObject { ["who"] = k.Who, ["name"] = w.Name(k.Who), ["skill"] = R(k.Skill) }));
                    return (JToken)o;
                })),
            };
            var trying = w.People.Where(p => p.Try != null).Select(p =>
            {
                var t = Trying(p.Try);
                t["who"] = p.Person.Id;
                t["name"] = w.Name(p.Person.Id);
                return (JToken)t;
            }).ToList();
            if (trying.Count > 0)
                all["working_out"] = new JArray(trying);
            if (w.LostCrafts.Count > 0)
                all["lost"] = new JArray(w.LostCrafts.Select(l => (JToken)new JObject { ["id"] = l.Key, ["name"] = w.CraftName(l.Key), ["since_day"] = LifeWorld.DayOf(l.Value) + 1 }));
            return all;
        }

        // (The player too, whose crafts are the world's as anyone's.)
        static string Whose(LifeWorld w, string who) => who == LifeWorld.PlayerId ? who : LifeHands.PersonId(w, who);

        static JObject Trying(LifeTry x)
        {
            var o = new JObject { ["what"] = x.What, ["why"] = x.Why, ["tried"] = x.Tried, ["days_for_a_good_hand"] = R(x.Days, 1) };
            if (x.Lacks.Length > 0)
                o["lacks"] = x.Lacks;
            return o;
        }

        // A way of making and what comes of it, as world.recipe takes it.
        static JObject Row(LifeWorld w, LifeMake m)
        {
            var g = w.Goods(m.Makes);
            var o = new JObject { ["id"] = m.Id, ["name"] = w.CraftName(m.Id), ["makes"] = m.Makes, ["goods"] = g?.Name ?? m.Makes, ["per_hour"] = R(m.PerHour, 3) };
            if (m.Uses.Count > 0)
                o["uses"] = new JObject(m.Uses.Select(u => new JProperty(u.Key, R(u.Value, 3))));
            if (m.Needs.Count > 0)
                o["needs"] = new JArray(m.Needs);
            if (m.Heat > 0)
                o["heat"] = m.Heat;
            if (m.At.Length > 0)
                o["at"] = m.At;
            if (m.Hard != 1)
                o["hard"] = R(m.Hard);
            if (g != null)
                o["price"] = g.Price;
            if (g?.Does != null && g.Does.Any)
                o["does"] = g.Does.Json();
            if (m.OfTheWorld)
            {
                o["new_since_day"] = LifeWorld.DayOf(m.Since) + 1;
                if (m.By.Length > 0)
                    o["worked_out_by"] = w.Name(m.By);
            }
            return o;
        }

        /// <summary>world.teach{ who, make, skill }: they know it so well from now, and do it.</summary>
        public static JToken Teach(LifeWorld w, JObject o)
        {
            if (o == null)
                throw new LuaSandbox.HostError("takes a table: world.teach{ who = \"...\", make = \"bread\", skill = .8 }");
            LifeHands.Fields(o, "who", "make", "skill");
            string who = Whose(w, LifeHands.Text(o["who"]));
            string problem = w.Teach(who, LifeHands.Text(o["make"]), LifeHands.Number(o, "skill", .8), w.Now);
            if (problem.Length > 0)
                throw new LuaSandbox.HostError(problem);
            return Knows(w, who);
        }

        static readonly string[] RecipeFields = { "who", "name", "better", "like", "looks", "does", "uses", "needs", "heat", "at", "per_hour", "hard", "price", "keeps_days", "made", "wet" };

        /// <summary>world.recipe{ … }: a new thing and how it is made, or a better way of making goods there are; who = who knows it.</summary>
        public static JToken Recipe(LifeWorld w, JObject o)
        {
            if (o == null)
                throw new LuaSandbox.HostError("takes a table: world.recipe{ name = \"...\", like = \"lamp\", does = { light = 3 }, uses = { iron = 1 }, per_hour = .5 }; world.knows() shows those there are");
            LifeHands.Fields(o, RecipeFields);
            string who = LifeHands.Text(o["who"]);
            if (who.Length > 0)
                who = LifeHands.PersonId(w, who);
            foreach (string key in new[] { "uses" })
                foreach (var p in (o[key] as JObject)?.Properties() ?? Enumerable.Empty<JProperty>())
                    if (w.Goods(p.Name) == null)
                        throw new LuaSandbox.HostError($"{key}: no goods \"{p.Name}\"; there are {string.Join(", ", w.Town.Goods.Select(g => g.Id))}");
            var said = LifeRecipeSaid.Read(o);
            if (said.Notes.Count > 0)
                throw new LuaSandbox.HostError("does: " + string.Join("; ", said.Notes));
            string craft = w.PutRecipe(who, said, w.Now, out string problem);
            if (craft == null)
                throw new LuaSandbox.HostError(problem + (said.Notes.Count > 0 ? " (" + string.Join("; ", said.Notes) + ")" : "") + "; does is one or more of " + string.Join(", ", LifeUses.Names));
            var made = Row(w, w.Craft(craft));
            if (said.Notes.Count > 0)
                made["notes"] = new JArray(said.Notes);
            if (who.Length == 0)
                made["known_by"] = "nobody yet: world.teach{ who, make = \"" + craft + "\" }";
            return made;
        }

        /// <summary>What a newcomer knows (world.happen{ kind = "newcomer", knows = { nails = .9 } or { "nails" } }).</summary>
        public static SortedDictionary<string, double> NewcomerKnows(LifeWorld w, JToken said)
        {
            var knows = new SortedDictionary<string, double>(StringComparer.Ordinal);
            if (said is JArray list)
                foreach (var x in list)
                    knows[LifeHands.Text(x)] = .9;
            else if (said is JObject map)
                foreach (var p in map.Properties())
                    knows[p.Name] = LifeHands.Number(map, p.Name, .9);
            else if (LifeHands.Text(said).Length > 0)
                knows[LifeHands.Text(said)] = .9;
            foreach (string craft in knows.Keys)
                if (w.Craft(craft) == null && !craft.StartsWith("mend.", StringComparison.Ordinal))
                    throw new LuaSandbox.HostError($"knows: no way of making \"{craft}\"; there are {string.Join(", ", w.Town.Makes.Select(m => m.Id).Distinct())} (world.recipe makes a new one first)");
            return knows;
        }
    }
}
