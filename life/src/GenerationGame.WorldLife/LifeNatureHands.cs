using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Lua;
using GenerationGame.WorldMachines;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// The god's hands on nature (Docs/Machines_Plan_20261223.md 10): world.nature (the laws of this world: read, changed, a whole other
    /// one made up), world.shown (someone sees one at work), world.ground (what lies in the ground), world.machine (one put there).
    /// </summary>
    static class LifeNatureHands
    {
        static double R(double v, int digits = 2) => Math.Round(v, digits);
        static JArray Words(IEnumerable<string> all) => new JArray(all);

        public static JToken Call(LifeWorld w, string name, JToken first, Func<Action<LifeRules>, JObject> change, Func<LifeWorld> after, Action did)
        {
            if (!w.Trading)
                throw new LuaSandbox.HostError("this town has no goods (life.goods): nothing is made or dug here");
            switch (name)
            {
                case "nature":
                {
                    JObject done = null;
                    if (first is JObject || first is JArray none && none.Count == 0)
                    {
                        string problem = "";
                        done = change(rules => problem = rules.SetNature(first as JObject ?? new JObject(), w.Town.NatureCode));
                        if (problem.Length > 0)
                            throw new LuaSandbox.HostError(problem);
                        w = after();
                    }
                    var o = Json(w);
                    if (done?["notes"] != null)
                        o["notes"] = done["notes"];
                    return o;
                }
                case "shown":
                {
                    if (!(first is JObject o))
                        throw new LuaSandbox.HostError("world.shown{ who = \"...\", law = \"...\" }: they see that law at work now; world.nature() lists the laws");
                    LifeHands.Fields(o, "who", "law");
                    string who = LifeHands.PersonId(w, LifeHands.Text(o["who"])), problem = w.ShowLaw(who, LifeHands.Text(o["law"]));
                    if (problem.Length > 0)
                        throw new LuaSandbox.HostError(problem);
                    did();
                    return new JObject { ["who"] = w.Name(who), ["sees"] = w.SightWords(LifeHands.Text(o["law"])) };
                }
                case "ground":
                {
                    if (first is JObject o)
                    {
                        string id = LifeHands.Text(o["id"]), problem = "";
                        change(rules => problem = rules.SetGround(id, o, w.Town));
                        if (problem.Length > 0)
                            throw new LuaSandbox.HostError(problem);
                        w = after();
                    }
                    return w.GroundsJson();
                }
                case "machine" when first is JObject o:
                {
                    LifeHands.Fields(o, "who", "work", "at", "drive", "parts", "lift", "name");
                    List<string> List(string key) => (o[key] as JArray ?? new JArray()).Select(LifeHands.Text).Where(x => x.Length > 0).ToList();
                    var idea = new LifeIdea { Work = LifeHands.Text(o["work"]), Drive = LifeHands.Text(o["drive"]), Parts = List("parts"), Lift = List("lift"), Called = LifeHands.Text(o["name"]) };
                    if (LifeHands.Text(o["at"]).Length > 0)
                        idea.At = LifeHands.PlaceId(w, LifeHands.Text(o["at"]));
                    var n = w.Town.Nature;
                    if (n.Kind(idea.Work)?.Out != true)
                        throw new LuaSandbox.HostError("work is what it does: " + string.Join(", ", n.Kinds.Where(k => k.Out).Select(k => k.Id)));
                    if (Says(n, idea) is string wrong && wrong.Length > 0)
                        throw new LuaSandbox.HostError(wrong);
                    string made = w.PutMachine(LifeHands.PersonId(w, LifeHands.Text(o["who"])), idea, out string problem);
                    if (made == null)
                        throw new LuaSandbox.HostError("it does not go: " + problem);
                    did();
                    return Machine(w, w.Thing(made));
                }
                default:
                    return new JArray(w.Machines.Select(x => (JToken)Machine(w, x)));
            }
        }

        static string Says(Nature n, LifeIdea idea)
        {
            var part = NatureWords.Chain(n, idea.Drive, idea.Parts, out string why);
            return part == null ? why : part.Gives != idea.Work ? $"its last part gives {part.Gives}, not {idea.Work}" : "";
        }

        static JObject Machine(LifeWorld w, LifeNamedThing x)
        {
            var m = x.Machine;
            var o = new JObject { ["id"] = x.Id, ["name"] = x.Name, ["owner"] = x.Owner, ["at"] = x.At, ["work"] = m.Work, ["drive"] = m.Drive, ["parts"] = Words(m.Parts), ["now"] = w.MachineWords(x), ["state"] = w.ThingState(x.Id) };
            if (m.Lift.Count > 0)
                o["lift"] = Words(m.Lift);
            if (m.Kilograms > 0)
                o["kg"] = R(m.Kilograms, 0);
            if (m.Burns > 0)
                (o["burns"], o["kg_an_hour"]) = (m.Fuel, R(m.Burns));
            if (x.Vehicle)
                (o["carries_kg"], o["metres_a_second"], o["off_the_ground"]) = (R(m.Load, 0), R(m.Speed), m.Floats);
            if (x.Maker.Length > 0)
                o["made_by"] = x.Maker;
            return o;
        }

        /// <summary>This world's nature as the god sees it: all of it, and who knows of what.</summary>
        static JObject Json(LifeWorld w)
        {
            var n = w.Town.Nature;
            int Known(string key) => w.People.Count(p => p.Seen.ContainsKey(key));
            string When(NatureWhen when) => when == 0 ? "always" : when.ToString().ToLowerInvariant();
            var o = new JObject
            {
                ["made_up"] = w.Town.Rules.Nature?["made_up"] ?? w.Town.NatureCode?["made_up"],
                ["seen_and_found_by_people"] = w.Natural,
                ["kinds"] = new JArray(n.Kinds.Where(k => !k.Out).Select(k => (JToken)(k.Id + " " + k.Name))), ["work"] = new JArray(n.Kinds.Where(k => k.Out).Select(k => (JToken)(k.Id + " " + k.Name))),
                ["gifts"] = new JArray(n.Gifts.Select(g => (JToken)new JObject { ["id"] = g.Id, ["name"] = g.Name, ["gives"] = g.Kind, ["of"] = g.Stuff, ["when"] = When(g.When), ["known_to"] = g.Own ? (JToken)Known("gift:" + g.Id) : "all" })),
                ["laws"] = new JArray(n.Laws.Select(l => (JToken)new JObject
                {
                    ["id"] = l.Id, ["name"] = l.Name, ["takes"] = l.Also.Length > 0 ? l.Takes + " + " + l.Also : l.Takes, ["gives"] = l.Gives, ["of"] = string.Join(" ", l.Of), ["when"] = When(l.When), ["share"] = R(Nature.BestShare(l), 3), ["known_to"] = l.Old ? (JToken)"all" : Known(l.Id),
                })),
                ["smelts"] = new JArray(n.Smelts.Select(s => (JToken)new JObject { ["id"] = s.Id, ["takes"] = new JObject(s.Takes.Select(k => new JProperty(k.Key, k.Value))), ["heat"] = s.Heat, ["gives"] = s.Gives, ["share"] = R(s.Share), ["found"] = s.Old || w.SmeltSeen(s.Id) })),
                ["stuffs"] = new JArray(n.Stuffs.Select(s => (JToken)(s.Id + " " + s.Name))),
            };
            if (n.Notes.Count > 0)
                o["notes"] = Words(n.Notes);
            return o;
        }
    }
}
