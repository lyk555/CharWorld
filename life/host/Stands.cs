using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GenerationGame.WorldLife;
using Newtonsoft.Json;

namespace CharWorld.Life
{
    /// <summary>
    /// What stands in the world, kept with the town's state (stands.json): the player has things built, pulled down and moved while the town
    /// stands still, and those who live there find it so when it goes on (LifeWorld.StandsNow). A town kept before there was such a file
    /// finds nothing new the first time.
    /// </summary>
    sealed class Stands
    {
        public const string File = "stands.json";
        /// <summary>What is smaller than this each way (metres) nobody talks about; what was moved less was not moved.</summary>
        const double Wide = 3, High = 4, Far = 1;

        sealed class One
        {
            [JsonProperty("n")] public string Name = "";
            /// <summary>The middle of its foot, as the town counts; how wide, how deep, how high.</summary>
            [JsonProperty("at")] public double[] At;
            [JsonProperty("size")] public double[] Size;
        }

        static List<One> Of(BuiltWorld built) => built.Halls.Where(h => h.Said && h.Box != null)
            .Select(h => new One
            {
                Name = h.Name, At = Frame.ToLife((h.Box[0] + h.Box[3]) / 2, h.Box[1], (h.Box[2] + h.Box[5]) / 2).Select(v => Math.Round(v, 2)).ToArray(),
                Size = new[] { h.Box[3] - h.Box[0], h.Box[5] - h.Box[2], h.Box[4] - h.Box[1] }.Select(v => Math.Round(v, 2)).ToArray(),
            }).Where(o => Math.Max(o.Size[0], o.Size[1]) >= Wide || o.Size[2] >= High).ToList();

        public static string Text(BuiltWorld built) => JsonConvert.SerializeObject(Of(built));

        static double Off(One a, One b) => Math.Sqrt((a.At[0] - b.At[0]) * (a.At[0] - b.At[0]) + (a.At[1] - b.At[1]) * (a.At[1] - b.At[1]));

        /// <summary>What stands otherwise than it did when the town was kept in a folder; the largest first.</summary>
        public static List<LifeStood> Since(string folder, BuiltWorld built, LifeTown town)
        {
            var changed = new List<LifeStood>();
            string file = Path.Combine(folder, File);
            if (!System.IO.File.Exists(file))
                return changed;
            List<One> was = null;
            try
            {
                was = JsonConvert.DeserializeObject<List<One>>(System.IO.File.ReadAllText(file, Encoding.UTF8));
            }
            catch (JsonException)
            {
            }
            // (Broken off, or nothing but zeros, as a computer that failed leaves it: then it is as if it had never been written. It is no reason to take the town beside it for broken too.)
            if (was == null)
                return changed;
            var now = Of(built);
            // Those of one name (thirty lamps) are told apart by where they are: the nearest two of then and now are the same one.
            foreach (string name in was.Concat(now).Select(o => o.Name).Distinct().ToList())
            {
                List<One> then = was.Where(o => o.Name == name).ToList(), here = now.Where(o => o.Name == name).ToList();
                foreach (var (a, b) in then.SelectMany(a => here.Select(b => (a, b))).OrderBy(p => Off(p.a, p.b)).ToList())
                    if (then.Contains(a) && here.Contains(b))
                    {
                        then.Remove(a);
                        here.Remove(b);
                        if (Off(a, b) > Far)
                            changed.Add(Stood(b, LifeStood.Moved, built, town));
                    }
                changed.AddRange(here.Select(o => Stood(o, LifeStood.New, built, town)));
                changed.AddRange(then.Select(o => Stood(o, LifeStood.Gone, built, town)));
            }
            return changed.OrderByDescending(c => c.Wide * c.High).ToList();
        }

        static LifeStood Stood(One o, string how, BuiltWorld built, LifeTown town)
        {
            var s = new LifeStood { Name = o.Name, How = how, At = o.At, Wide = Math.Max(o.Size[0], o.Size[1]), High = o.Size[2] };
            // Round it, as far off as one stands to see something so high whole, and up to four steps behind one another, wherever there is
            // floor one can walk to from the nearest place of the town.
            var from = town.Places.Where(p => p.Building != o.Name).OrderBy(p => (p.At[0] - o.At[0]) * (p.At[0] - o.At[0]) + (p.At[1] - o.At[1]) * (p.At[1] - o.At[1])).FirstOrDefault();
            if (from == null)
                return s;
            double first = 2.5 + Math.Min(5, s.High * .08);
            double[] beside = null, foot = { o.At[0], o.At[1], o.At[2] }, half = { o.Size[0] / 2, o.Size[1] / 2 };
            // (Its foot is where its lowest rooms are: a tower may be wider at the top than where it stands.)
            var rooms = built.RoomsOf(o.Name);
            if (rooms.Count > 0)
            {
                double low = rooms.Min(r => r.Y);
                var ground = rooms.Where(r => r.Y < low + 1.5).Select(r => (r.X, Z: -r.Z, W: Math.Abs(r.C) * r.HalfW + Math.Abs(r.S) * r.HalfD, D: Math.Abs(r.S) * r.HalfW + Math.Abs(r.C) * r.HalfD)).ToList();
                double x0 = ground.Min(g => g.X - g.W), x1 = ground.Max(g => g.X + g.W), y0 = ground.Min(g => g.Z - g.D), y1 = ground.Max(g => g.Z + g.D);
                foot = new[] { (x0 + x1) / 2, (y0 + y1) / 2, low };
                half = new[] { (x1 - x0) / 2, (y1 - y0) / 2 };
            }
            for (int row = 0; row < 4; ++row)
            {
                double off = first + row * 1.5;
                int round = Math.Max(12, Math.Min(48, (int)(2 * Math.PI * (Math.Max(half[0], half[1]) + off) / 1.5)));
                for (int k = 0; k < round; ++k)
                {
                    // (Nobody stands to a line.)
                    double loose = ((k * 7 + row * 3) % 5 - 2) * .12, a = (k + row * .5) * 2 * Math.PI / round, c = Math.Cos(a), n = Math.Sin(a);
                    // Out of its foot that way.
                    double edge = Math.Min(Math.Abs(c) < 1e-6 ? double.PositiveInfinity : half[0] / Math.Abs(c), Math.Abs(n) < 1e-6 ? double.PositiveInfinity : half[1] / Math.Abs(n));
                    var at = built.Ways.OnFloor(new[] { foot[0] + c * (edge + off + loose), foot[1] + n * (edge + off + loose), foot[2] }, .6);
                    if (at == null || Math.Abs(at[2] - foot[2]) > 4 || built.RoomAt(at) != null)
                        continue;
                    // (Straight over from one that can be come to is quicker found out than a way through the town.)
                    if (beside != null && built.Ways.Clear(beside, at) || built.Ways.Way(from.At, at) != null)
                        s.Round.Add(beside = at);
                }
            }
            return s;
        }
    }
}
