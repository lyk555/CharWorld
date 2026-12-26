using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// Animals that bite (Docs/CreaturesAndVehicles_Plan_20261221.md 5.4). Who gets the better of whom is worked out from how strong both
    /// sides are, how many there are, whether the other sleeps or is alone: no dice for a death. A scratch from a cat, a wolf's bite, a
    /// pack at night: one rule. People bitten lie ill as after a fire, may die; the town hears of it, keeps in after dark, beats the beast
    /// when it meets it, and holds it against whoever owns it.
    /// </summary>
    public sealed partial class LifeWorld
    {
        // Bites a person has had and not got over (heals by a quarter a day; 1: laid up; 2: dead), when each was last bitten.
        readonly SortedDictionary<string, double> _bitten = new SortedDictionary<string, double>(StringComparer.Ordinal);
        readonly SortedDictionary<string, double> _bittenAt = new SortedDictionary<string, double>(StringComparer.Ordinal);
        /// <summary>Beasts the town is after (by id: till when), and how wary people are of the dark (0 to 1.5; a third less each day).</summary>
        readonly SortedDictionary<string, double> _hunted = new SortedDictionary<string, double>(StringComparer.Ordinal);
        double _wary, _waryAt;

        /// <summary>How badly someone is bitten (0 not; 1 laid up; 2 dead).</summary>
        public double BittenOf(string id) => _bitten.TryGetValue(id ?? "", out double b) ? Math.Max(0, b - .25 * (Now - _bittenAt[id]) / Day) : 0;

        /// <summary>How wary the town is of going out in the dark (0: not).</summary>
        public double WaryNow(double t) => _wary <= 0 ? 0 : _wary * Math.Pow(.67, Math.Max(0, t - _waryAt) / Day);

        void Attacks(LifeCreature c, LifeSpecies kind, double t)
        {
            string id = c.Target;
            var prey = Creature(id);
            var folk = prey == null ? FolkOf(id) : null;
            var other = prey?.Body ?? folk?.State;
            if (other == null || Off(other.Where(t), c.Body.To) > BiteReach + (other.Walking ? 4 : 2) || folk != null && ShutIn(other, t))
                return;
            // Those of its kind that go for the same one with it.
            var pack = _creatures.Where(x => !x.Gone && x.Animal.Species == c.Animal.Species && (x == c || x.Target == id && Off(x.Body.Where(t), other.Where(t)) < 15)).ToList();
            double ours = pack.Sum(x => Of(x).Strength * (.4 + .6 * x.Flesh) * (1 - .5 * x.Hurt));
            bool asleep = other.Doing == "sleep" && !other.Walking;
            var against = prey != null ? Of(prey) : null;
            double theirs = prey != null ? against.Strength * (.4 + .6 * prey.Flesh) * (1 - .5 * prey.Hurt)
                : (1 - .4 * Math.Min(1, BittenOf(id))) * (Sick(folk, t) ? .5 : 1) + .6 * Math.Min(4, Company(folk, t));
            if (asleep)
                theirs *= .3;
            double q = ours / Math.Max(1e-6, ours + theirs);
            // How bad: next to nothing where it is much the weaker, a killing where it is much the stronger.
            double harm = Math.Max(.01, (q - .12) * 1.25 + (Hash(500000 + c.Index, c.Forks, 40, 702) - .5) * .12);
            double back = Math.Max(0, (1 - q) * .45 - .08) * (asleep ? .3 : 1);
            string name = CreatureName(c);
            c.Hurt += back * Math.Min(1, theirs / Math.Max(.01, Of(c).Strength) * .25);
            Comes("mauled", () => new JObject { ["who"] = id, ["by"] = c.Id, ["species"] = c.Animal.Species, ["how_bad"] = Math.Round(Math.Min(2, harm), 2), ["place"] = c.Body.Place });
            if (prey == null)
            {
                Bites(c, kind, folk, harm, q, pack.Count, t);
                return;
            }
            prey.Hurt += harm;
            if (q <= .72 && prey.Hurt < 1)
            {
                Beast(c, "bit", Tongue.F($"{name}扑{CreatureName(prey)}，没得手"), t);
                c.Beaten[id] = t + 3 * Hour;
                Frighten(prey, c.Id, .8, t);
                return;
            }
            double feast = Math.Max(kind.ADay, against.Strength * 8);
            CreatureDies(prey, Tongue.F($"被{name}咬死了"), c.Id, t);
            foreach (var x in pack)
                if (Of(x).Eats.Contains(prey.Animal.Species))
                    Eats(x, Of(x), ref feast);
            Comes("eaten", () => new JObject { ["who"] = prey.Id, ["by"] = c.Id, ["species"] = c.Animal.Species });
            if (prey.Animal.Owner.Length > 0)
                Blame(prey.Animal.Owner, c, .25, t);
        }

        void Bites(LifeCreature c, LifeSpecies kind, Resident r, double harm, double q, int many, double t)
        {
            string id = r.State.Person.Id, beast = CreatureName(c), who = id == PlayerId ? PlayerName : Name(id);
            double was = BittenOf(id), now = was + harm;
            _bitten[id] = now;
            _bittenAt[id] = t;
            bool bad = harm >= .35;
            string pack = many > 1 ? Tongue.F($"{many} 只{kind.Name}") : beast, how = harm < .12 ? Tongue.S("抓伤了") : harm < .35 ? Tongue.S("咬了") : Tongue.S("狠狠咬伤了");
            if (r == _player)
            {
                Beast(c, "bit", Tongue.F($"{pack}{how}{PlayerName}"), t);
                r.State.Mood = Math.Max(-1, r.State.Mood - .15 - .3 * Math.Min(1, harm));
                // The player's own consequences are soft: laid up, not dead.
                if (now >= 1)
                {
                    _bitten[id] = .9;
                    r.State.Tired = 1.2;
                }
                PlayerStir(t, Tongue.F($"被{pack}咬了"));
            }
            else if (now >= 2 || now >= 1.4 && q > .7)
            {
                bool eaten = kind.Eats.Contains("person");
                Beast(c, "killed", Tongue.F($"{who}被{pack}咬死了{(eaten ? Tongue.S("，吃掉了") : "")}"), t);
                if (eaten)
                    foreach (var x in _creatures.Where(x => !x.Gone && x.Animal.Species == c.Animal.Species && (x == c || x.Target == id)))
                        x.Body.Hunger = 0;
                Comes("eaten", () => new JObject { ["who"] = id, ["by"] = c.Id, ["species"] = c.Animal.Species });
                Die(r, Tongue.F($"被{pack}{(eaten ? Tongue.S("吃了") : Tongue.S("咬死了"))}"), t);
                Wary(.9, t);
            }
            else
            {
                Beast(c, "bit", Tongue.F($"{pack}{how}{who}"), t);
                r.State.Mood = Math.Max(-1, r.State.Mood - .1 - .4 * Math.Min(1, harm));
                if (now >= 1 && was < 1 || bad && !Sick(r, t))
                {
                    _sickUntil[id] = Math.Max(_sickUntil.TryGetValue(id, out double until) ? until : 0, t + (1 + 3 * Math.Min(1, now)) * Day);
                    Comes("ill", () => new JObject { ["who"] = id });
                }
                Remember(r, "beast.bit", "", r.State.Place, -.3 - .4 * Math.Min(1, harm), t);
                React(id, Tongue.F($"你被{pack}{(harm < .12 ? Tongue.S("抓伤了", "by") : Tongue.S("咬了", "by"))}。"), c.Animal.Owner, r.State.Place, t);
                if (r.State.Doing == "sleep" || !r.State.Walking && r.Next > t + 2 * Minute)
                    Queue(r, t + 2 * Minute);
            }
            // Told of: a scratch between neighbours, a mauling all over the town.
            if (harm >= .12)
                Announce("beast", FolkOf(id) == r && r != _player ? id : "", Tongue.F($"{who}被{pack}{(bad ? Tongue.S("咬成重伤") : Tongue.S("咬了", "by"))}。"), r.State.Place, t, bad ? .8 : .4);
            if (bad)
                Wary(.45, t);
            Blame(id, c, Math.Min(.5, .06 + harm * .5), t);
            // Somebody's own that bit is chased off; what does harm the town is after.
            if (harm >= .12)
                _hunted[c.Id] = t + (bad ? 6 : 2) * Day;
            c.Beaten[id] = t + (q < .3 ? 2 * Day : 5 * Hour);
            if (q < .45)
            {
                if (r != _player && Draw(c, 41) < .5)
                    Beast(c, "beaten", Tongue.F($"{who}把{beast}打跑了"), t);
                c.Hurt += .12;
                Frighten(c, id, 1, t);
            }
            if (!c.Gone && c.Hurt >= 1)
                CreatureDies(c, Tongue.F($"被{who}打死了"), id, t);
        }

        void Wary(double more, double t)
        {
            _wary = Math.Min(1.5, WaryNow(t) + more);
            _waryAt = t;
        }

        // Whoever owns the beast is held to it: a grudge, less of one between friends.
        void Blame(string victim, LifeCreature c, double much, double t)
        {
            string owner = c.Animal.Owner;
            if (owner.Length == 0 || owner == victim || !_byId.TryGetValue(victim, out var r) || r.Gone || !_byId.TryGetValue(owner, out var o) || o.Gone)
                return;
            if (r.State.Person.Home.Length > 0 && r.State.Person.Home == o.State.Person.Home)
                return;
            Nudge(r, owner, -much, Tongue.F($"{CreatureName(c)}伤了人"));
            if (much > .2)
                r.State.Mood = Math.Max(-1, r.State.Mood - .1);
        }

        // Someone comes by a beast the town is after: they beat it, if they are up to it (not the timid alone against a strong one).
        void HuntedMet(Resident r, double t)
        {
            if (_hunted.Count == 0 || r == _player || r.State.Doing == "sleep")
                return;
            foreach (string gone in _hunted.Where(h => h.Value <= t || Creature(h.Key) == null).Select(h => h.Key).ToList())
                _hunted.Remove(gone);
            foreach (string id in _hunted.Keys.ToList())
            {
                var c = Creature(id);
                if (c == null || Off(c.Body.Where(t), r.State.To) > 14 || Keeps(r.State.Person, c))
                    continue;
                var kind = Of(c);
                double ours = 1 + .6 * Math.Min(4, Company(r, t)), theirs = kind.Strength * (1 - .5 * c.Hurt);
                double nerve = r.State.Person.Trait("temper") + .5 * r.State.Person.Trait("curious", .3);
                if (ours < theirs * (1.4 - .5 * nerve))
                    continue;
                c.Hurt += ours / (ours + theirs) * (.5 + .4 * Hash(r.Index, r.Forks, 0, 703));
                string who = Name(r.State.Person.Id), beast = CreatureName(c);
                if (c.Hurt < 1)
                {
                    Beast(c, "beaten", Tongue.F($"{who}拿棍子把{beast}赶跑了"), t);
                    Frighten(c, r.State.Person.Id, 1.2, t);
                    return;
                }
                _hunted.Remove(id);
                CreatureDies(c, Tongue.F($"被{who}打死了"), r.State.Person.Id, t);
                if (c.Animal.Owner.Length == 0)
                    Announce("beast", r.State.Person.Id, Tongue.F($"{who}把{beast}打死了。"), r.State.Place, t, .6);
                else if (_byId.TryGetValue(c.Animal.Owner, out var o) && !o.Gone)
                    Nudge(o, r.State.Person.Id, -.2, Tongue.F($"打死了{beast}"));
                return;
            }
        }

        // The dark, when beasts have been at people: home, or not out at all, unless there is company to go with (Choose's scores).
        double DarkFear(LifePlace place, double t, Resident r)
        {
            if (_wary <= 0 || place == null)
                return 0;
            double hour = HourOf(t), wary = WaryNow(t);
            if (wary < .05 || hour >= 6 && hour < 19.5 || place.Id == r.State.Place && r.Present || place.Id == r.State.Person.Home || place.Id == HomeOf(r.State.Person))
                return 0;
            // (With others about to go the same way, half as bad.)
            bool company = r.Present && _present.TryGetValue(r.State.Place, out var here) && here.Count(Awake) >= 3;
            return wary * (company ? .35 : .8);
        }
    }
}
