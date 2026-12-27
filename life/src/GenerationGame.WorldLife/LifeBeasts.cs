using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GenerationGame.Text;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// What is done to the animals from outside their own lives (Docs/CreaturesAndVehicles_Plan_20261221.md 5.5): the town's code changed,
    /// the god's happenings, a deed the referee ruled on; and what the god's hands show of them.
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>Every species this world has a row for: the common ones, the town's code's, the god's.</summary>
        public IEnumerable<string> KnownSpecies() => LifeSpecies.CommonIds.Concat(_town.SpeciesSaid.Keys).Concat(_town.Rules.Species.Keys).Distinct();

        // The town's code read again: what it says of its species, new animals to live here, those it no longer has gone.
        void TakeAnimals(LifeTown code, List<string> said)
        {
            bool species = _town.SpeciesSaid.Count != code.SpeciesSaid.Count || _town.SpeciesSaid.Any(s => !code.SpeciesSaid.TryGetValue(s.Key, out var now) || !JToken.DeepEquals(now, s.Value));
            _town.SpeciesSaid = code.SpeciesSaid;
            _town.VehiclesSaid = code.VehiclesSaid;
            _town.HandlesSaid = code.HandlesSaid;
            _town.Lines = code.Lines;
            _town.Things = code.Things;
            _town.Mends = code.Mends;
            _vehicleKinds = null;
            SowVehicles();
            _town.Animals = code.Animals;
            _town.Herds = code.Herds;
            if (!_town.Wild.Select(w => (w.Species, w.Much)).SequenceEqual(code.Wild.Select(w => (w.Species, w.Much))))
            {
                _town.Wild = code.Wild;
                EcoKindsChanged();
                said.Add("what lives wild here, as the code has it now");
            }
            if (species)
            {
                SpeciesChanged();
                said.Add("what its animals are like, as the code has it now");
            }
            var there = new HashSet<string>(code.Animals.Select(a => a.Id), StringComparer.Ordinal);
            foreach (var c in _creatures.Where(c => !c.Gone && !c.Animal.OfTheWorld && !there.Contains(c.Id)).ToList())
            {
                LeaveAnimal(c.Id);
                said.Add("an animal gone: " + c.Id);
            }
            foreach (var a in code.Animals)
            {
                var mine = _creatures.FirstOrDefault(c => c.Id == a.Id);
                if (mine == null)
                {
                    AddCreature(a, Now);
                    said.Add("an animal came to live here: " + a.Id);
                    continue;
                }
                // (Dead or slaughtered: it does not come back because the code still names it.)
                if (mine.Gone)
                    continue;
                bool look = mine.Animal.Code != a.Code || mine.Animal.Variant != a.Variant;
                mine.Animal.Name = mine.Body.Person.Name = a.Name;
                mine.Animal.Who = a.Who;
                mine.Animal.Code = mine.Body.Person.Code = a.Code;
                mine.Animal.Variant = mine.Body.Person.Variant = a.Variant;
                mine.Animal.Species = a.Species;
                if (mine.Animal.Home != a.Home)
                    mine.Animal.Home = mine.Body.Person.Home = a.Home;
                mine.Animal.Range = a.Range;
                mine.Animal.Follows = a.Follows;
                if (look)
                    said.Add("an animal looks as the code has it now: " + a.Id);
            }
        }

        // The animals a word names: one by its id or name, or all of a species, a herd.
        IEnumerable<LifeCreature> BeastsOf(string what)
        {
            what = (what ?? "").Trim();
            if (what.Length == 0)
                return Enumerable.Empty<LifeCreature>();
            var one = Creature(what) ?? Creatures.FirstOrDefault(c => c.Animal.Name == what);
            if (one != null)
                return new[] { one };
            string species = Species(what) != null ? what : KnownSpecies().FirstOrDefault(s => Species(s)?.Name == what) ?? "";
            return Creatures.Where(c => c.Animal.Herd == what || species.Length > 0 && c.Animal.Species == species);
        }

        void BeastsHappen(string kind, LifeHappening h, double t)
        {
            switch (kind)
            {
                case "beasts":
                {
                    int n = (int)Math.Max(1, Math.Min(60, h.Amount > 0 ? Math.Round(h.Amount) : 1));
                    double[] at = null;
                    var place = _town.Place(h.At);
                    if (place == null && !string.IsNullOrEmpty(h.At))
                    {
                        var parts = h.At.Split(',').Select(x => double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : double.NaN).ToArray();
                        if (parts.Length >= 2 && parts.All(v => !double.IsNaN(v)))
                            at = new[] { parts[0], parts[1], parts.Length > 2 ? parts[2] : 0 };
                    }
                    string owner = h.Who ?? "";
                    var home = place ?? (owner.Length > 0 && _byId.TryGetValue(owner, out var o) ? _town.Place(o.State.Person.Home) : null);
                    if (home == null && at == null)
                        // From outside: by the way in.
                        home = _town.Places.FirstOrDefault(p => p.Kind == "gate") ?? _town.Places.FirstOrDefault(p => p.Kind == "quay") ?? _town.Places.FirstOrDefault();
                    string herd = n > 1 ? NewAnimalId(h.Like + "s") : "";
                    for (int i = 0; i < n; ++i)
                    {
                        string id = NewAnimalId(h.Like);
                        var a = new LifeAnimal
                        {
                            Id = id, Species = h.Like, Name = n == 1 ? (h.Name ?? "").Trim() : "", Who = (h.Text ?? "").Trim(), Owner = owner, Home = owner.Length > 0 && home != null ? home.Id : "", Herd = herd, OfTheWorld = true,
                            Variant = _creatures.Count(c => c.Animal.Species == h.Like) + 1, At = at ?? home?.At,
                        };
                        a.Code = a.Who.Length > 0 ? LifeAnimalCode.Folder + "/" + (herd.Length > 0 ? herd : id) : LifeCode.KindsFolder + "/" + h.Like;
                        var from = at ?? home?.At;
                        AddCreature(a, t, from != null ? new[] { from[0] + 2.5 * Math.Cos(i * 2.4) * Math.Sqrt(i), from[1] + 2.5 * Math.Sin(i * 2.4) * Math.Sqrt(i), from[2] } : null);
                    }
                    var species = Species(h.Like);
                    string words = n > 1 ? Tongue.F($"来了 {n} 只{species.Name}") : (h.Name ?? "").Length > 0 ? owner.Length > 0 ? Tongue.F($"{Name(owner)}得了一只{species.Name}，叫{h.Name.Trim()}") : Tongue.F($"来了一只{species.Name}，叫{h.Name.Trim()}") : owner.Length > 0 ? Tongue.F($"{Name(owner)}得了一只{species.Name}") : Tongue.F($"来了一只{species.Name}");
                    Beast(_creatures.Last(), "came", words, t);
                    if (species.Strength >= .5 && owner.Length == 0)
                        Spread("beast", "", Tongue.F($"镇子边上有{species.Name}{(n > 1 ? Tongue.F($"，{n} 只") : "")}。"), home?.Id ?? "", t, .6);
                    break;
                }
                case "spook":
                    foreach (var c in BeastsOf(h.Who).ToList())
                    {
                        c.Shut = false;
                        double[] here = c.Body.Where(t);
                        Frighten(c, "", 1.3, t);
                        c.Afraid = "";
                        // Bolted: off somewhere, not home.
                        Set(c, Of(c), new Want { Doing = "flee", What = "", To = Refuge(c, here, here, here, t), Minutes = 10, Run = true }, t);
                        Beast(c, "spooked", Tongue.F($"{CreatureName(c)}惊了{(string.IsNullOrWhiteSpace(h.Text) ? "" : Tongue.F($"：{h.Text.Trim()}"))}"), t);
                        if (c.Animal.Owner.Length > 0 && Of(c).Height > .9)
                            Strays(c, Tongue.S("惊了，挣脱跑了"), t);
                    }
                    break;
                case "murrain":
                {
                    var ill = BeastsOf(h.Who).ToList();
                    foreach (var c in ill)
                    {
                        c.Flesh -= .3 + .9 * Hash(500000 + c.Index, c.Forks, 50, 705);
                        if (c.Flesh <= 0)
                            CreatureDies(c, Tongue.S("得瘟病死了"), "", t);
                    }
                    if (ill.Count > 0)
                        Spread("beast", "", Tongue.F($"{Of(ill[0]).Name}闹瘟病，死了 {ill.Count(c => c.Gone)} 只。"), "", t, .6);
                    break;
                }
                case "beastgone":
                    foreach (var c in BeastsOf(h.Who).ToList())
                    {
                        Beast(c, "left", Tongue.F($"{CreatureName(c)}走了"), t);
                        LeaveAnimal(c.Id);
                    }
                    break;
                case "killbeast":
                    foreach (var c in BeastsOf(h.Who).ToList())
                        CreatureDies(c, string.IsNullOrWhiteSpace(h.Text) ? Tongue.S("死了") : h.Text.Trim(), "", t);
                    break;
                case "givebeast":
                    foreach (var c in BeastsOf(h.Who).ToList())
                        Give(c, h.Like, t);
                    break;
            }
        }

        /// <summary>An animal is someone's from now: it lives where they live.</summary>
        void Give(LifeCreature c, string to, double t)
        {
            if (!_byId.TryGetValue(to, out var r) || r.Gone)
                return;
            string was = c.Animal.Owner, name = CreatureName(c);
            c.Animal.Owner = to;
            c.Animal.Home = c.Body.Person.Home = r.State.Person.Home;
            if (c.Animal.Follows == was)
                c.Animal.Follows = "";
            c.Animal.Range = "";
            c.Lost = false;
            Beast(c, "given", was.Length > 0 && was != to ? Tongue.F($"{Name(was)}的{Of(c).Name}归了{Name(to)}") : Tongue.F($"{Name(to)}收养了{name}"), t);
        }

        // What a deed does to an animal (the referee's `animal`): why not, or "".
        LifeCreature BeastOf(string what, Resident who) => BeastsOf(what).OrderBy(x => Off(x.Body.Where(Now), who.State.To)).FirstOrDefault();

        // (`kept`: what it is to its owner is the ledger's, LifeLedger; they are not told here whose doing it was.)
        string DoneToBeast(string what, string verb, Resident who, string to, double t, bool kept = false)
        {
            var c = BeastOf(what, who);
            if (c == null)
                return "no animal \"" + what + "\"";
            string by = who.State.Person.Id;
            switch (verb)
            {
                case "kill":
                    CreatureDies(c, kept ? Tongue.S("让人打死了") : Tongue.F($"被{Name(by)}打死了"), kept ? "" : by, t);
                    if (!kept && c.Animal.Owner.Length > 0 && c.Animal.Owner != by && _byId.TryGetValue(c.Animal.Owner, out var o) && !o.Gone)
                        Nudge(o, by, -.35, Tongue.F($"打死了我的{Of(c).Name}"));
                    return "";
                case "slaughter":
                    return c.Animal.Owner == by || c.Animal.Owner.Length == 0 ? Slaughter(c, by, t) : CreatureName(c) + " is not theirs to slaughter";
                case "chase":
                    c.Beaten[by] = t + 2 * Day;
                    Frighten(c, by, 1.2, t);
                    return "";
                case "tie":
                    c.Shut = true;
                    return "";
                case "free":
                    c.Shut = false;
                    return "";
                case "feed":
                    c.Trough = Math.Max(c.Trough, Of(c).ADay);
                    c.Body.Hunger = Math.Max(0, c.Body.Hunger - .7);
                    c.Beaten.Remove(by);
                    return "";
                case "take":
                case "give":
                {
                    string new_ = verb == "give" && to.Length > 0 ? to : by;
                    if (!_byId.ContainsKey(new_))
                        return "no one \"" + new_ + "\"";
                    if (!kept && c.Animal.Owner.Length > 0 && c.Animal.Owner != by && _byId.TryGetValue(c.Animal.Owner, out var owner) && !owner.Gone)
                        Nudge(owner, by, -.3, Tongue.F($"牵走了我的{Of(c).Name}"));
                    Give(c, new_, t);
                    return "";
                }
                default:
                    return "what is done to it is kill, slaughter, chase, tie, free, feed, take or give, not \"" + verb + "\"";
            }
        }

        // ── shown ──

        /// <summary>An animal as the hands show it: all the world knows of it.</summary>
        public JObject BeastJson(LifeCreature c, bool all = false)
        {
            var kind = Of(c);
            var s = c.Body;
            var o = new JObject
            {
                ["id"] = c.Id, ["name"] = c.Animal.Name, ["species"] = c.Animal.Species, ["owner"] = c.Animal.Owner, ["home"] = c.Animal.Home, ["place"] = s.Place, ["doing"] = s.Walking ? s.Doing + " (on the way)" : s.Doing,
                ["at"] = P(s.Where(Now)), ["hungry"] = Math.Round(s.Hunger, 2), ["well_kept"] = Math.Round(c.Flesh, 2), ["hurt"] = Math.Round(c.Hurt, 2),
            };
            if (c.Animal.Herd.Length > 0)
                o["herd"] = c.Animal.Herd;
            if (c.Lost)
                o["lost"] = true;
            if (!all)
                return o;
            if (c.Animal.Who.Length > 0)
                o["looks"] = c.Animal.Who;
            o["follows"] = c.Animal.Follows;
            o["range"] = c.Animal.Range;
            o["trough"] = Math.Round(c.Trough / Math.Max(1e-6, kind.ADay), 2);
            o["afraid"] = Math.Round(c.Fright, 2);
            o["shut_in"] = c.Shut;
            o["gives_now"] = new JObject(c.Yield.Where(y => y.Value >= .05).Select(y => new JProperty(y.Key, Math.Round(y.Value, 1))));
            if (c.Mouth.Length > 0)
                o["in_its_mouth"] = c.Mouth;
            if (c.Hoard.Count > 0)
                o["hoard"] = new JObject(c.Hoard.Select(x => new JProperty(x.Key, Math.Round(x.Value, 1))));
            if (c.Keep != "{}")
                o["keeps"] = JToken.Parse(c.Keep);
            return o;
        }
    }
}
