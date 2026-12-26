using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>Routes that also know the houses: which a point is inside of, by its building's name ("" for one nobody named); null out of doors.</summary>
    public interface ILifeHouses
    {
        string HouseAt(double[] at);
    }

    /// <summary>
    /// The big animals that are only counted (life.wild: deer, wolves), met by the player: where the player walks out of doors some of those
    /// counted round about are beasts of the world while they are near, with a hunger, a fear and wounds of their own, and are counted again
    /// when the player is far. Where the player is out in the open, and which come out where, is said with a deed (whoever shows the world
    /// chooses ground they can stand on), so the world lived again does it again; with nobody walking about, none of it happens.
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>
        /// The player is out in the open here, with the wild about them: "x,y,z", then for each beast that comes out ";species,x,y,z". Said
        /// every few seconds while there is any about.
        /// </summary>
        public const string OutDeed = "outdoors";

        /// <summary>The player goes for a wild animal (Who: its id) with their hands, or ran into it at so many metres a second (Detail).</summary>
        public const string StrikeDeed = "strike";

        /// <summary>The herd of those met: counted again when the player is this far, metres.</summary>
        public const string MetHerd = "wild.met";
        public const double MetFar = 150;

        // Where the player is out in the open, and how long that holds (they said so a moment ago).
        double[] _outAt;
        double _outTill = double.NegativeInfinity;

        /// <summary>The player as the animals may meet them: at a place, or out in the open.</summary>
        bool PlayerOut => _player.Present || _outAt != null && Now <= _outTill;

        static bool OutsideDeed(string kind) => kind == OutDeed || kind == StrikeDeed;

        bool PlayerOutside(LifeDeed deed, double t)
        {
            if (deed.Kind == StrikeDeed)
            {
                Strikes(deed.Who, deed.Detail, t);
                return true;
            }
            if (deed.Kind != OutDeed)
                return false;
            var said = deed.Detail.Split(';').Select(p => p.Split(',')).ToList();
            double[] Point(IEnumerable<string> of) => of.Select(p => double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : double.NaN).ToArray();
            var at = Point(said[0]);
            if (at.Length != 3 || at.Any(double.IsNaN))
                return true;
            _outAt = at;
            _outTill = t + 10 * Minute;
            var s = _player.State;
            if (!s.Inside && !s.Walking)
                s.To = (double[])at.Clone();
            foreach (var far in _creatures.Where(c => !c.Gone && c.Animal.Herd == MetHerd && Off(c.Body.Where(t), at) > MetFar).ToList())
                GoesWild(far);
            foreach (var one in said.Skip(1).Where(p => p.Length == 4))
            {
                var here = Point(one.Skip(1));
                if (_eco == null || here.Any(double.IsNaN) || Species(one[0]) is not LifeSpecies kind || _eco.Kinds.IndexOf(kind.Id) < 0 || _eco.Take(kind.Id, _eco.Ground.Round(at[0], at[1], MetFar * .7), 1) < .3)
                    continue;
                var c = AddCreature(new LifeAnimal { Id = NewAnimalId(kind.Id), Species = kind.Id, Herd = MetHerd, OfTheWorld = true, Code = LifeCode.KindsFolder + "/" + kind.Id, Variant = 1 + (int)(Hash(700, DayOf(t), _creatures.Count, 708) * 6), At = here }, t, here);
                c.Born = t;
                // (Wild, some of them are hungrier than others.)
                c.Body.Hunger = .2 + 1.3 * Draw(c, 7);
                QueueCreature(c, t + 2);
            }
            // Whoever comes near is noticed at once, not when they have done with what they are at.
            foreach (var c in _creatures.Where(c => !c.Gone && c.Rider.Length == 0 && c.Animal.Owner.Length == 0 && c.Next > t + 2))
            {
                var kind = Of(c);
                double off = Off(c.Body.Where(t), at);
                bool shy = kind.Fears.Contains("person") && !(c.Body.Doing == "flee" && c.Body.Walking) && off < Shies(c, kind);
                bool after = c.Target == PlayerId && c.Body.Walking && Off(c.Body.To, at) > 4;
                if (shy || after || c.Target != PlayerId && off < 45 && Lone(c, kind) && !c.Asleep && !c.Beaten.ContainsKey(PlayerId) && c.Body.Doing != "flee")
                    QueueCreature(c, t + 1);
            }
            return true;
        }

        // How near a person may come before it is off: a wild one met in the open sees them sooner than one that lives by the houses.
        static double Shies(LifeCreature c, LifeSpecies kind) => kind.Flies ? 4 : (12 + 10 * Math.Min(1.5, kind.Height)) * (c.Animal.Herd == MetHerd ? .9 : .6);

        // One of those met that lives on meat and is starved goes for somebody alone (nobody else awake by them).
        bool Lone(LifeCreature c, LifeSpecies kind) => c.Animal.Herd == MetHerd && c.Body.Hunger > 1 && kind.Strength >= .5 && kind.Eats.Contains("meat");

        void GoesForTheLone(LifeCreature c, LifeSpecies kind, List<Want> options, double[] here, double score, double t)
        {
            if (!Lone(c, kind) || kind.Eats.Contains("person"))
                return;
            Resident best = null;
            double least = 60;
            foreach (var r in Folk())
                if (!c.Beaten.ContainsKey(r.State.Person.Id) && !ShutIn(r.State, t) && !r.State.Inside && Off(r.State.Where(t), here) is double off && off < least && Company(r, t) == 0)
                    (best, least) = (r, off);
            if (best != null)
                options.Add(new Want { Doing = "attack", Target = best.State.Person.Id, Kind = "person", Place = best.State.Place, To = Meet(c, kind, best.State, here, t), Score = score + .1 - least / 400, Minutes = 3, Run = true });
        }

        // Off into the open, not towards the houses: a wild one that has nowhere of its own.
        double[] IntoTheWild(double[] from, double[] here, LifeCreature c, double t)
        {
            double away = Math.Atan2(here[1] - from[1], here[0] - from[0]);
            var paths = _routes as ILifePaths;
            foreach (double turn in new[] { 0, .6, -.6, 1.2, -1.2, 1.9, -1.9 })
                foreach (double far in new double[] { 45, 25 })
                {
                    double a = away + turn + (Draw(c, 62) - .5) * .5;
                    var to = new[] { here[0] + Math.Cos(a) * far, here[1] + Math.Sin(a) * far, here[2] };
                    if ((paths == null || paths.Way(here, to) != null) && (!Wary(c, Of(c)) || Suits(c, Of(c), here, to, false, t)))
                        return to;
                }
            return null;
        }

        // ── out of people's way ──

        /// <summary>
        /// Big, wild and nobody's (a deer, a wolf; not a rat or a bird, nor what people keep, nor one that goes about with somebody): it stays out
        /// of houses and away from where people are together. (Where the player is not, the wild goes on as it always did.)
        /// </summary>
        bool Wary(LifeCreature c, LifeSpecies kind) =>
            c.Animal.Owner.Length == 0 && !kind.Tame && !kind.Flies && kind.Height >= .5 && c.Animal.Follows.Length == 0 && (c.Animal.Herd == MetHerd || _playerLives);

        // In a house that is not where it lives (one may: a bear in its cage).
        bool Intrudes(LifeCreature c, LifeSpecies kind, double[] at) => Wary(c, kind) && HouseAt(at) is string house && !Lives(c, house);

        bool Lives(LifeCreature c, string house) => _town.Place(c.Animal.Home) is LifePlace home && (home.Building == house || home.Id == house);

        /// <summary>The player comes, or a world kept before they kept away is read back: one that is where it would not go now (in a house) thinks again at once.</summary>
        public void ComeOut()
        {
            foreach (var c in _creatures.Where(c => !c.Gone && c.Rider.Length == 0 && c.Next > Now + 1))
                if (Intrudes(c, Of(c), c.Body.Where(Now)) || c.Body.Walking && Intrudes(c, Of(c), c.Body.To))
                    QueueCreature(c, Now + 1);
        }

        // The house a point is in, null out of doors. Where the routes do not know, by the places one goes into.
        string HouseAt(double[] at) => _routes is ILifeHouses houses ? houses.HouseAt(at)
            : _town.Places.FirstOrDefault(p => p.Inside && !p.Gone && Off(p.At, at) < 4) is LifePlace p ? p.Building.Length > 0 ? p.Building : p.Id : null;

        // A few people awake together (a market, before a tavern): not a place for it.
        bool Gathered(double[] at, double t) => Folk().Count(r => r.State.Doing != "sleep" && !ShutIn(r.State, t) && Off(r.State.Where(t), at) < 12) > 2;

        // A house it may slip into: open, nobody's home, and nobody in it (a hen house left open).
        bool Unkept(string house, double t) => !_town.Places.Any(p => !p.Gone && (p.Building == house || p.Id == house) && (p.Kind == "home" || !p.OpenAt(HourOf(t))))
            && !Folk().Any(r => HouseAt(r.State.Where(t)) == house);

        // Whether it would go there: out of doors, by a way that leads through no house (out of the one it is in, though), and not among people.
        // For food, starved, into an open house with nobody in it.
        bool Suits(LifeCreature c, LifeSpecies kind, double[] here, double[] to, bool food, double t)
        {
            string into = HouseAt(to);
            if (into == null ? Gathered(to, t) : !Lives(c, into) && (!food || c.Body.Hunger <= 1 || !Unkept(into, t)))
                return false;
            var way = CreatureWay(c, kind, here, to);
            if (way == null || _routes is not ILifeHouses)
                return true;
            string within = HouseAt(way[0]);
            for (int i = 1; i < way.Length; ++i)
            {
                double[] a = way[i - 1], b = way[i];
                int steps = Math.Max(1, (int)Math.Ceiling(Off(a, b) / .5));
                for (int k = 1; k <= steps; ++k)
                {
                    double u = (double)k / steps;
                    string house = HouseAt(new[] { a[0] + (b[0] - a[0]) * u, a[1] + (b[1] - a[1]) * u, a[2] + (b[2] - a[2]) * u });
                    if (house == within)
                        continue;
                    if (house != null && house != into)
                        return false;
                    within = house;
                }
            }
            // (Put on the floor, a point in a wall may have come out inside.)
            return within == into;
        }

        // The nearest spot about a point that suits it, farther and farther out (null: none).
        double[] Elsewhere(LifeCreature c, LifeSpecies kind, double[] here, double[] at, double t)
        {
            for (int i = 0, ways = 0; i < 24 && ways < 5; ++i)
            {
                double a = (Draw(c, 63) + i * .382) * Math.PI * 2, r = 5 + 2 * i;
                var to = new[] { at[0] + Math.Cos(a) * r, at[1] + Math.Sin(a) * r, at[2] };
                if (HouseAt(to) != null || Gathered(to, t))
                    continue;
                ++ways;
                if ((_routes is not ILifePaths || CreatureWay(c, kind, here, to) != null) && Suits(c, kind, here, to, false, t))
                    return to;
            }
            return null;
        }

        // What a big wild one might do, but not where people are: what it is after there it lets be, for the rest another spot does. So one that is in
        // a house (it was there before anybody came, or before this was so) goes out. What its species' own code says is not held to this, nor is
        // one said to live on people.
        void KeepsAway(LifeCreature c, LifeSpecies kind, List<Want> options, double t)
        {
            if (!Wary(c, kind))
                return;
            double[] here = c.Body.Where(t);
            for (int i = options.Count - 1; i >= 0; --i)
            {
                var w = options[i];
                double[] to = w.To ?? here;
                bool after = !string.IsNullOrEmpty(w.Target) || w.Doing == "eat" && Goods(w.What) != null;
                if (w.Kind == "person" && kind.Eats.Contains("person") || Suits(c, kind, here, to, w.Doing == "attack" || w.Doing == "eat", t))
                    continue;
                if (after || Elsewhere(c, kind, here, to, t) is not double[] other)
                {
                    options.RemoveAt(i);
                    continue;
                }
                w.To = other;
                w.Place = "";
                options[i] = w;
            }
            // (Nowhere at all: where it is, not where it was going.)
            if (options.Count == 0)
                options.Add(new Want { Doing = "rest", To = here, Minutes = 5 });
        }

        void Strikes(string id, string detail, double t)
        {
            var c = Creature(id);
            if (c == null || c.Animal.Owner.Length > 0)
                return;
            var kind = Of(c);
            double speed = double.TryParse(detail, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 0;
            double ours = (1 - .4 * Math.Min(1, BittenOf(PlayerId))) * (HeldBy(PlayerId) != null ? 1.3 : 1), theirs = Math.Max(.02, kind.Strength * (.4 + .6 * c.Flesh) * (1 - .5 * c.Hurt));
            string name = CreatureName(c);
            c.Hurt += speed > 0 ? (speed - 1.5) * .12 / Math.Max(.4, kind.Strength) : ours / (ours + theirs) * (.4 + .4 * Draw(c, 42));
            if (c.Hurt >= 1)
            {
                var got = new List<string>();
                foreach (var g in kind.Gives.Where(g => g.Value.Every <= 0))
                    if (Goods(g.Key) is LifeGoods goods && Math.Round(g.Value.Much * Math.Max(.3, c.Flesh)) is double much && much >= 1)
                    {
                        Add(_player.State.Stock, g.Key, much);
                        got.Add($"{goods.Name} {much:0}");
                    }
                CreatureDies(c, Tongue.F($"被{PlayerName}{(speed > 0 ? Tongue.S("撞死了") : Tongue.S("打死了"))}{(got.Count > 0 ? Tongue.F($"，得了{string.Join(Tongue.S("、"), got)}") : "")}"), PlayerId, t);
                return;
            }
            Beast(c, "beaten", Tongue.F($"{PlayerName}{(speed > 0 ? Tongue.S("撞伤了") : Tongue.S("打伤了"))}{name}"), t);
            // Cornered, what is strong turns on whoever struck it, now and then; else it is off.
            if (speed <= 0 && kind.Eats.Contains("meat") && theirs > ours * .5 && Draw(c, 43) < .3 && PlayerOut)
                Bites(c, kind, _player, .1 + .25 * Draw(c, 44), theirs / (ours + theirs), 1, t);
            if (c.Gone)
                return;
            c.Beaten[PlayerId] = t + 5 * Hour;
            Frighten(c, PlayerId, 1.2, t);
        }
    }
}
