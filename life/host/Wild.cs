using System;
using System.Diagnostics;
using System.Linq;
using GenerationGame.WorldLife;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CharWorld.Life
{
    /// <summary>What is only counted (life.wild) and to be seen from where the player is: of each kind how many, and about where most of them are.</summary>
    sealed class Wild
    {
        const double Around = 110;
        readonly Stopwatch _looked = Stopwatch.StartNew();
        string _said = "[]";

        public void Tell(Action<string, JToken> tell, LifeWorld world, double[] at, bool all)
        {
            if (world.Eco == null || !all && _looked.Elapsed.TotalSeconds < 2.5)
                return;
            _looked.Restart();
            var said = See(world, at ?? world.Town.Places.Select(p => p.At).FirstOrDefault(p => p != null) ?? new double[3]);
            string text = said.ToString(Formatting.None);
            if (!all && text == _said)
                return;
            _said = text;
            tell("wild", said);
        }

        readonly Stopwatch _met = Stopwatch.StartNew();
        double[] _metAt;

        /// <summary>
        /// The player walks out of doors where big animals are counted (deer, wolves): some of them come out as beasts of the world, where
        /// they can stand and not under the player's nose; they are told where the player is while there are any (LifeWorld.OutDeed).
        /// </summary>
        public void Meet(LifeWorld world, BuiltWorld built, double[] me)
        {
            if (world.Eco == null || me == null || _met.Elapsed.TotalSeconds < 1.5)
                return;
            _met.Restart();
            if (built.RoomAt(me) != null)
                return;
            var about = world.Creatures.Where(c => c.Animal.Herd == LifeWorld.MetHerd).ToList();
            var comes = "";
            foreach (var wild in world.Town.Wild)
            {
                var kind = world.Species(wild.Species);
                if (kind == null || kind.Plan != "quadruped" || kind.Height < .5 || world.Eco.Kinds.IndexOf(kind.Id) < 0)
                    continue;
                var near = world.Eco.Ground.Round(me[0], me[1], LifeWorld.MetFar * .7);
                int want = Math.Min(kind.Herd ? 4 : 2, (int)Math.Round(world.Eco.Many(kind.Id, near) + .3)), have = about.Count(c => c.Animal.Species == kind.Id);
                // (One at a time: they come in one after the other, near each other when they live in herds.)
                if (have >= want)
                    continue;
                var with = kind.Herd ? about.FirstOrDefault(c => c.Animal.Species == kind.Id)?.Body.Where(world.Now) : null;
                double most = 0;
                double[] at = null;
                foreach (int p in near)
                {
                    world.Eco.Ground.Middle(p, out double x, out double y);
                    double off = Math.Sqrt((x - me[0]) * (x - me[0]) + (y - me[1]) * (y - me[1]));
                    if (off < 32 || off > 95)
                        continue;
                    double worth = world.Eco.At(kind.Id, p) * (1.2 - off / 95) * (with == null ? 1 : 1 / (1 + (Math.Pow(x - with[0], 2) + Math.Pow(y - with[1], 2)) / 200));
                    if (worth > most && built.Ways.OnFloor(new[] { x, y, me[2] }, 12) is double[] f && Math.Abs(f[0] - x) + Math.Abs(f[1] - y) < 1.5 && built.RoomAt(new[] { f[0], f[1], f[2] + .5 }) == null)
                        (most, at) = (worth, f);
                }
                if (at != null)
                    comes += FormattableString.Invariant($";{kind.Id},{at[0]:0.0},{at[1]:0.0},{at[2]:0.00}");
            }
            bool wilds = about.Count > 0 || world.Creatures.Any(c => c.Animal.Herd == "wild.tonight");
            if (comes.Length == 0 && !wilds || comes.Length == 0 && _metAt != null && Math.Abs(_metAt[0] - me[0]) + Math.Abs(_metAt[1] - me[1]) < 1 && about.All(c => c.Target != LifeWorld.PlayerId) && _still++ < 12)
                return;
            _still = 0;
            _metAt = me;
            world.PlayerDo(LifeWorld.OutDeed, "", FormattableString.Invariant($"{me[0]:0.0},{me[1]:0.0},{me[2]:0.00}") + comes);
        }

        int _still;

        public static JArray See(LifeWorld world, double[] at)
        {
            var eco = world.Eco;
            var near = eco.Ground.Round(at[0], at[1], Around);
            double hour = LifeWorld.HourOf(world.Now);
            var said = new JArray();
            foreach (var wild in world.Town.Wild)
            {
                var kind = world.Species(wild.Species);
                if (kind == null || eco.Kinds.IndexOf(wild.Species) < 0)
                    continue;
                bool birds = kind.Plan == "bird", fish = kind.Plan == "fish", about = kind.Active == "any" || (kind.Active == "day") == (hour >= 5.5 && hour < 20.5);
                // (A wolf is no crowd to be shown: what is big is lived one by one, below.)
                if (!about && !fish || !birds && !fish && kind.Height >= .5)
                    continue;
                int many = (int)Math.Round(eco.Many(wild.Species, near));
                if (many < 2)
                    continue;
                double most = -1, x = at[0], y = at[1];
                foreach (int p in near)
                {
                    eco.Ground.Middle(p, out double mx, out double my);
                    double off = Math.Sqrt((mx - at[0]) * (mx - at[0]) + (my - at[1]) * (my - at[1]));
                    double worth = eco.At(wild.Species, p) * Math.Max(.02, 1.1 - off / (birds ? 60 : 45));
                    if (worth > most)
                        (most, x, y) = (worth, mx, my);
                }
                var o = new JObject { ["species"] = kind.Id, ["plan"] = birds ? "bird" : fish ? "fish" : "quad", ["high"] = kind.Height, ["n"] = Math.Min(birds || fish ? 40 : 5, many), ["x"] = Math.Round(x, 1), ["z"] = Math.Round(-y, 1) };
                if (world.Town.SpeciesSaid.TryGetValue(kind.Id, out var words) && words["like"] != null)
                    o["like"] = words["like"];
                string colours = world.Town.ColoursOf(kind.Id);
                if (colours.Length > 0)
                    o["dress"] = JToken.Parse(colours);
                said.Add(o);
            }
            return said;
        }
    }
}
