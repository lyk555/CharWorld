using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.WorldLife;
using Newtonsoft.Json.Linq;

namespace CharWorld.Life
{
    /// <summary>
    /// The houses the residents put up themselves on their plots: nothing of them is in the built world's file, so what they are is worked out
    /// here, the same every time: which way the door looks, where the walls are, what stands inside. The floor (engine/nav.mjs raise) has
    /// them from when their walls go up; done, they have a room and furniture like any other.
    /// </summary>
    sealed partial class BuiltWorld
    {
        /// <summary>A house of a plot is a building of this name, with the plot's id after it (LifeTown.HousePrefix).</summary>
        public const string HousePrefix = "resident.";
        /// <summary>The floor of it over the ground (engine/things.mjs house).</summary>
        const double Step = .18;

        sealed class House
        {
            public LifePlot Plot;
            public double X, Y, Z, Turn, W, D;
            public string Shown = "";
            public LifeWayIn Way;
            public JObject Said;
            public HouseLook Look = new HouseLook();
            public string Words;

            public double[] At(double across, double front, double up = 0)
            {
                double a = Turn * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
                return Frame.ToLife(X + across * c + front * s, Y + up, Z - across * s + front * c);
            }
        }

        readonly Dictionary<string, House> _houses = new Dictionary<string, House>(StringComparer.Ordinal);

        House Of(LifePlot plot)
        {
            if (_houses.TryGetValue(plot.Id, out var h) && Math.Abs(h.Plot.At[0] - plot.At[0]) + Math.Abs(h.Plot.At[1] - plot.At[1]) < .01 && h.Plot.Width == plot.Width && h.Plot.Depth == plot.Depth)
                return h;
            if (h != null)
                Raise(h, "");
            var at = Ways.OnFloor(plot.At, 2) ?? plot.At;
            h = new House { Plot = plot, X = plot.At[0], Z = -plot.At[1], Y = at[2], W = plot.Width - .6, D = plot.Depth - .6 };
            // The door to the front; where nobody can stand before it, to the back.
            foreach (double turn in new double[] { 0, 180 })
            {
                h.Turn = turn;
                h.Way = new LifeWayIn { Outside = h.At(0, h.D / 2 + .9), Inside = h.At(0, h.D / 2 - .7, Step), Width = 1 };
                if (Ways.OnFloor(h.Way.Outside, .7) != null)
                    break;
            }
            return _houses[plot.Id] = h;
        }

        /// <summary>The ways into the houses that may stand on a town's plots.</summary>
        void PlotWays(LifeTown town)
        {
            foreach (string gone in _houses.Keys.Where(id => town.Plots.All(p => p.Id != id)).ToList())
            {
                Raise(_houses[gone], "");
                WaysIn.Remove(HousePrefix + gone);
                _houses.Remove(gone);
            }
            foreach (var p in town.Plots)
                WaysIn[HousePrefix + p.Id] = new List<LifeWayIn> { Of(p).Way };
        }

        /// <summary>How the houses stand now is how the floor has them; true when something of that is new.</summary>
        public bool Stand(LifeWorld world)
        {
            bool changed = false;
            foreach (var s in world.Sites.Where(s => s.Repair.Length == 0))
                if (world.Town.Plots.FirstOrDefault(p => p.Id == s.Plot) is LifePlot plot)
                {
                    var h = Of(plot);
                    if (h.Words != s.What)
                        (h.Words, h.Look) = (s.What, HouseLook.Of(s.What, _lit ??= HouseLook.Lit(Ground.File)));
                    changed |= Raise(h, s.Cancelled ? "" : s.Finished ? "done" : s.Stage > 2 ? "walls" : "");
                }
            foreach (var h in _houses.Values.Where(h => h.Shown.Length > 0 && world.Sites.All(s => s.Plot != h.Plot.Id)))
                changed |= Raise(h, "");
            return changed;
        }

        bool? _lit;

        /// <summary>What the house on a plot is like (HouseLook).</summary>
        public JObject LookOf(LifePlot plot) => Of(plot).Look.Told();

        /// <summary>What the picture is told of a house (null: it has no walls yet), and which way it is turned (a face).</summary>
        public (JObject Raise, double Face) HouseOn(LifePlot plot)
        {
            var h = Of(plot);
            return (h.Said, Frame.Face(h.Turn));
        }

        /// <summary>Those that are done, as text: other houses, other cells (Cells).</summary>
        public string HousesDone() => string.Concat(_houses.Values.Where(h => h.Shown == "done").OrderBy(h => h.Plot.Id, StringComparer.Ordinal).Select(h => FormattableString.Invariant($"|{HousePrefix}{h.Plot.Id}:{h.X:0.00},{h.Y:0.00},{h.Z:0.00},{h.Turn},{h.W},{h.D}{(h.Look.Key == "wood1" ? "" : "," + h.Look.Key)}")));

        /// <summary>
        /// What the houses that are done are made of, for the cells (heat, rain, fire): closed solids, as the picture has them
        /// (engine/things.mjs house). Whose, of what, its corners in the town's own places, its triangles looking out.
        /// </summary>
        public IEnumerable<(string Building, string Material, float[] Points, uint[] Corners)> HouseSolids()
        {
            foreach (var h in _houses.Values.Where(h => h.Shown == "done").OrderBy(h => h.Plot.Id, StringComparer.Ordinal))
                foreach (var (material, c) in SolidsOf(h.W, h.D, h.Look))
                {
                    var p = c.Select(q => h.At(q.U, q.V, q.Up)).ToArray();
                    // Corners 0-3 round the one side, 4-7 the other: two triangles to a face.
                    var t = new uint[] { 0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7, 0, 1, 5, 0, 5, 4, 1, 2, 6, 1, 6, 5, 2, 3, 7, 2, 7, 6, 3, 0, 4, 3, 4, 7 };
                    double six = 0;
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        double[] A = p[t[i]], B = p[t[i + 1]], C = p[t[i + 2]];
                        six += A[0] * (B[1] * C[2] - B[2] * C[1]) - A[1] * (B[0] * C[2] - B[2] * C[0]) + A[2] * (B[0] * C[1] - B[1] * C[0]);
                    }
                    if (six < 0)
                        for (int i = 0; i < t.Length; i += 3)
                            (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]);
                    yield return (HousePrefix + h.Plot.Id, material, p.SelectMany(q => q.Select(x => (float)x)).ToArray(), t);
                }
        }

        static IEnumerable<(string Material, (double U, double V, double Up)[] Corners)> SolidsOf(double w, double d, HouseLook look)
        {
            const double p = Step;
            double high = 2.7 * look.Floors;
            string wall = look.Matter;
            static (double, double, double)[] Box(double u, double v, double up, double wide, double deep, double tall)
            {
                double a = wide / 2, b = deep / 2, c = tall / 2;
                return new[] { (u - a, v - b, up - c), (u + a, v - b, up - c), (u + a, v + b, up - c), (u - a, v + b, up - c), (u - a, v - b, up + c), (u + a, v - b, up + c), (u + a, v + b, up + c), (u - a, v + b, up + c) };
            }
            yield return (wall, Box(0, 0, p / 2, w, d, p));
            foreach (int x in new[] { -1, 1 })
            {
                yield return (wall, Box(x * (w / 2 - .07), 0, p + high / 2, .14, d, high));
                yield return (wall, Box(x * (w / 4 + .275), d / 2 - .07, p + high / 2, w / 2 - .55, .14, high));
            }
            yield return (wall, Box(0, -(d / 2 - .07), p + high / 2, w, .14, high));
            yield return (wall, Box(0, d / 2 - .07, p + (high + 2.1) / 2, 1.2, .14, high - 2.1));
            yield return ("wood", Box(0, d / 2 - .04, p + 1.02, 1.08, .08, 2.04));
            // (The floors over the first.)
            for (int i = 1; i < look.Floors; ++i)
                yield return ("wood", Box(0, 0, p + 2.7 * i, w - .28, d - .28, .1));
            if (look.Made == "steel")
                yield return (wall, Box(0, 0, p + high + .07, w + .2, d + .2, .14));
            else
            {
                // The roof: a slope to each side, the gables under it.
                double rise = d * .42, half = w / 2 + .25, eave = p + high - .05, ridge = p + high + rise;
                foreach (int z in new[] { -1, 1 })
                    yield return ("wood", new[]
                    {
                        (-half, z * d * .58, eave - .06), (half, z * d * .58, eave - .06), (half, 0, ridge - .06), (-half, 0, ridge - .06),
                        (-half, z * d * .58, eave + .06), (half, z * d * .58, eave + .06), (half, 0, ridge + .06), (-half, 0, ridge + .06),
                    });
                foreach (int x in new[] { -1, 1 })
                    for (int i = 0; i < 3; ++i)
                        yield return ("wood", Box(x * (w / 2 - .07), 0, p + high + rise * (i + .5) / 3, .12, d * (1 - (i + .6) / 3), rise / 3));
            }
            foreach (var f in Fits(w, d))
            {
                (double a, double b) = f.Turn == 270 && f.Kind == "bed" ? (f.D, f.W) : (f.W, f.D);
                if (f.Kind == "bed")
                {
                    yield return ("wood", Box(f.U, f.V, p + .17, a, b, .34));
                    yield return ("cloth", Box(f.U, f.V, p + .42, a - .08, b - .12, .16));
                }
                else if (f.Kind == "table")
                    yield return ("wood", Box(f.U, f.V, p + .72, a, b, .07));
                else if (f.Kind == "hearth")
                    yield return ("stone", Box(f.U, f.V - .15, p + 1.2, a, b * .5, 2.4));
            }
        }

        // What stands in one of this size: the kind, across and to the front from its middle, how wide and deep, the way it is turned.
        static IEnumerable<(string Kind, double U, double V, double W, double D, double Turn)> Fits(double w, double d)
        {
            double hw = w / 2 - .2, hd = d / 2 - .2;
            yield return ("bed", hw - .5, -hd + 1, .95, 1.95, 0);
            if (hw < 1.6 || hd < 1.5)
                yield break;
            yield return ("hearth", -hw + .8, -hd + .32, 1.5, .6, 0);
            if (hw < 2.6 || hd < 1.9)
                yield break;
            if (hw >= 3.2)
                yield return ("bed", hw - 2.4, -hd + 1, .95, 1.95, 0);
            yield return ("bed", hw - 1, hd - .5, .95, 1.95, 270);
            double u = -hw + 1.45, v = hd - 1.35;
            yield return ("table", u, v, 1.1, .7, 0);
            yield return ("seat", u - .85, v, 0, 0, 90);
            yield return ("seat", u + .85, v, 0, 0, 270);
            yield return ("seat", u, v + .7, 0, 0, 180);
        }

        bool Raise(House h, string how)
        {
            if (h.Shown == how)
                return false;
            string building = HousePrefix + h.Plot.Id;
            h.Shown = how;
            Rooms.RemoveAll(r => r.Building == building);
            _roomsIn.Remove(building);
            Fittings.RemoveAll(f => f.Building == building);
            In.Remove(building);
            h.Said = null;
            if (how.Length > 0)
                h.Said = new JObject { ["x"] = Math.Round(h.X, 2), ["z"] = Math.Round(h.Z, 2), ["y"] = Math.Round(h.Y, 2), ["turn"] = h.Turn, ["w"] = h.W, ["d"] = h.D };
            if (how == "done")
            {
                double a = h.Turn * Math.PI / 180;
                var room = new Room { Name = "", Building = building, Hall = -1, X = h.X, Y = h.Y + Step, Z = h.Z, C = Math.Cos(a), S = Math.Sin(a), HalfW = h.W / 2 - .1, HalfD = h.D / 2 - .1, High = 2.7 };
                Rooms.Add(room);
                _roomsIn[building] = new List<Room> { room };
                var fits = Fits(h.W, h.D).ToList();
                h.Said["fits"] = new JArray(fits.Select(f => new JObject { ["k"] = f.Kind, ["at"] = new JArray(Math.Round(f.U, 2), Math.Round(f.V, 2)), ["w"] = f.Turn == 270 && f.Kind == "bed" ? f.D : f.W, ["d"] = f.Turn == 270 && f.Kind == "bed" ? f.W : f.D, ["turn"] = f.Turn }));
                foreach (var f in fits)
                {
                    // (Where the marks of engine/parts.mjs are: on the bed, the seat, the table; before the hearth.)
                    double up = f.Kind == "bed" ? .5 : f.Kind == "seat" ? .45 : f.Kind == "table" ? .76 : 0;
                    var made = new Fitting { Building = building, Hall = -1, Kind = f.Kind, At = h.At(f.U, f.V + (f.Kind == "hearth" ? .95 : 0), Step + up), Face = Frame.Face(h.Turn + f.Turn), Width = f.Kind == "bed" ? f.W : Math.Max(.5, f.W) };
                    Fittings.Add(made);
                    if (!In.TryGetValue(building, out var there))
                        In[building] = there = new List<Fitting>();
                    there.Add(made);
                }
            }
            Ground.Raise("site:" + h.Plot.Id, h.Said, h.X, h.Z, Math.Sqrt(h.W * h.W + h.D * h.D) / 2 + 3);
            for (var w = Ways; w != null; w = w.Wides)
                w.Forget();
            return true;
        }
    }
}
