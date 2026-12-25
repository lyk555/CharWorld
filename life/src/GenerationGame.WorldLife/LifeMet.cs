using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace GenerationGame.WorldLife
{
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
                if (!c.Beaten.ContainsKey(r.State.Person.Id) && !ShutIn(r.State, t) && Off(r.State.Where(t), here) is double off && off < least && Company(r, t) == 0)
                    (best, least) = (r, off);
            if (best != null)
                options.Add(new Want { Doing = "attack", Target = best.State.Person.Id, Kind = "person", Place = best.State.Place, To = Meet(c, kind, best.State, here, t), Score = score + .1 - least / 400, Minutes = 3, Run = true });
        }

        // Off into the open, not towards the houses: a wild one that has nowhere of its own.
        double[] IntoTheWild(double[] from, double[] here, LifeCreature c)
        {
            double away = Math.Atan2(here[1] - from[1], here[0] - from[0]);
            var paths = _routes as ILifePaths;
            foreach (double turn in new[] { 0, .6, -.6, 1.2, -1.2, 1.9, -1.9 })
                foreach (double far in new double[] { 45, 25 })
                {
                    double a = away + turn + (Draw(c, 62) - .5) * .5;
                    var to = new[] { here[0] + Math.Cos(a) * far, here[1] + Math.Sin(a) * far, here[2] };
                    if (paths == null || paths.Way(here, to) != null)
                        return to;
                }
            return null;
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
                CreatureDies(c, "被" + PlayerName + (speed > 0 ? "撞死了" : "打死了") + (got.Count > 0 ? "，得了" + string.Join("、", got) : ""), PlayerId, t);
                return;
            }
            Beast(c, "beaten", $"{PlayerName}{(speed > 0 ? "撞伤了" : "打伤了")}{name}", t);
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
