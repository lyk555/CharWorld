using System;
using System.Collections.Generic;
using System.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// Ways round what stands parked (Docs/CreaturesAndVehicles_Plan_20261221.md 26): a cart, a car, an aeroplane on the ground stands
    /// where it was left, and the floor the ways are measured on does not know it. A way the world takes that goes through one goes round
    /// it instead: by its corners, its size as its kind says grown by the body of whoever goes, on the side the floor lets one go straight
    /// (ILifeFloor) and the shorter of the two. Only what the world itself has standing is gone round, so a world copied ahead and the one
    /// shown take the same ways. A world with no vehicles, or no floor to ask, takes its ways as they were.
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>How far round what stands those on foot, on horseback, with a cart keep (metres from its side): their bodies and a little.</summary>
        public const double FootRound = .35, WideRound = .85;

        /// <summary>What the world has standing parked now, as those on foot go round it (development: the middle, which way, half its length and width).</summary>
        public string ParkedWords() => string.Join("; ", Parked(FootRound).Select(s => $"{s.Id} at {s.X:0.0},{s.Y:0.0},{s.Z:0.0} way {Math.Atan2(s.Ay, s.Ax) * 180 / Math.PI:0} half {s.HalfLong:0.00}x{s.HalfWide:0.00}"));

        /// <summary>Whether something stands parked over that spot, for a body that size (nobody stands about there).</summary>
        public bool ParkedOver(double[] at, double body = FootRound) => _vehicles.Count > 0 && Parked(body).Any(s => Math.Abs(s.Z - at[2]) < 2 && Inside(s, at));

        // What stands in the way: its middle (scene metres), its way along and across, half its length and width grown by a body.
        struct Stand
        {
            public double X, Y, Z, Ax, Ay, HalfLong, HalfWide;
            public string Id;
        }

        /// <summary>
        /// The way, round each vehicle standing parked that it goes through (body: how far from its sides to keep, FootRound or WideRound).
        /// What stands where either end of a leg is (the cart one walks to, the one ridden off) is not gone round on that leg.
        /// </summary>
        double[][] RoundParked(double[][] way, double body, ILifePaths paths)
        {
            if (way == null || way.Length < 2 || _vehicles.Count == 0 || !(paths is ILifeFloor floor))
                return way;
            var stands = Parked(body);
            if (stands.Count == 0)
                return way;
            var list = new List<double[]>(way);
            var tries = new Dictionary<string, int>(StringComparer.Ordinal);
            bool changed = false;
            for (int round = 0; round < 16; ++round)
            {
                int leg = -1;
                Stand hit = default;
                for (int i = 0; i + 1 < list.Count && leg < 0; ++i)
                    foreach (var s in stands)
                        if ((!tries.TryGetValue(s.Id, out int n) || n < 2) && Through(s, list[i], list[i + 1]))
                        {
                            leg = i;
                            hit = s;
                            break;
                        }
                if (leg < 0)
                    break;
                tries[hit.Id] = (tries.TryGetValue(hit.Id, out int had) ? had : 0) + 1;
                var detour = Round(hit, list[leg], list[leg + 1], floor);
                if (detour == null)
                {
                    // No way round on the floor (it stands across an alley): the way stays as it was there.
                    tries[hit.Id] = 2;
                    continue;
                }
                list.InsertRange(leg + 1, detour);
                changed = true;
            }
            return changed ? list.ToArray() : way;
        }

        // The vehicles standing parked now: on wheels or on the ground (not a boat, not on rails), nobody on it, not on its way.
        List<Stand> Parked(double body)
        {
            var stands = new List<Stand>();
            foreach (var v in _vehicles)
            {
                var kind = VehicleKind(v.Thing.Kind);
                if (kind == null || kind.Goes == "water" || kind.Goes == "rail" || v.Driver.Length > 0 || v.AtSea(Now))
                    continue;
                var b = v.Body;
                if (b.Walking && Now < b.Arrive)
                    continue;
                var at = b.Where(Now);
                double a = b.Face * Math.PI / 180;
                stands.Add(new Stand
                {
                    Id = v.Id, X = at[0], Y = at[1], Z = at[2], Ax = Math.Cos(a), Ay = Math.Sin(a),
                    HalfLong = Math.Max(.3, kind.Long / 2) + body, HalfWide = Math.Max(.2, kind.Wide / 2) + body,
                });
            }
            stands.Sort((p, q) => string.CompareOrdinal(p.Id, q.Id));
            return stands;
        }

        // Along and across it, from its middle.
        static (double U, double W) Local(Stand s, double[] p)
        {
            double dx = p[0] - s.X, dy = p[1] - s.Y;
            return (dx * s.Ax + dy * s.Ay, -dx * s.Ay + dy * s.Ax);
        }

        static bool Inside(Stand s, double[] p, double shrink = 0)
        {
            var (u, w) = Local(s, p);
            return Math.Abs(u) < s.HalfLong - shrink && Math.Abs(w) < s.HalfWide - shrink;
        }

        // Whether going straight from a to b goes into it (not just along its edge), at its height, neither end in it.
        static bool Through(Stand s, double[] a, double[] b, double shrink = .02)
        {
            if (Inside(s, a) || Inside(s, b))
                return false;
            var (u0, w0) = Local(s, a);
            var (u1, w1) = Local(s, b);
            double enter = 0, leave = 1;
            bool Clip(double from, double by, double half)
            {
                half -= shrink;
                if (Math.Abs(by) < 1e-12)
                    return Math.Abs(from) < half;
                double t0 = (-half - from) / by, t1 = (half - from) / by;
                if (t0 > t1)
                    (t0, t1) = (t1, t0);
                enter = Math.Max(enter, t0);
                leave = Math.Min(leave, t1);
                return enter < leave;
            }
            if (!Clip(u0, u1 - u0, s.HalfLong) || !Clip(w0, w1 - w0, s.HalfWide) || leave - enter < 1e-6)
                return false;
            // Over it or under it (a bridge, a floor above): not in its way.
            double z = a[2] + (b[2] - a[2]) * ((enter + leave) / 2);
            return Math.Abs(z - s.Z) < 2;
        }

        // The corners to go by from a to b round it, the shortest that keeps off it and that the floor lets one go straight along; null: none.
        static List<double[]> Round(Stand s, double[] a, double[] b, ILifeFloor floor)
        {
            const double Margin = .05;
            var nodes = new List<double[]> { a, b };
            double dx = b[0] - a[0], dy = b[1] - a[1], all = dx * dx + dy * dy;
            foreach (var (su, sw) in new[] { (1, 1), (-1, 1), (-1, -1), (1, -1) })
            {
                double u = su * (s.HalfLong + Margin), w = sw * (s.HalfWide + Margin);
                double x = s.X + u * s.Ax - w * s.Ay, y = s.Y + u * s.Ay + w * s.Ax;
                // (Its height as the leg's there.)
                double k = all > 1e-9 ? Math.Max(0, Math.Min(1, ((x - a[0]) * dx + (y - a[1]) * dy) / all)) : 0;
                nodes.Add(new[] { x, y, a[2] + (b[2] - a[2]) * k });
            }
            var barred = new HashSet<(int, int)>();
            for (int attempt = 0; attempt < 8; ++attempt)
            {
                var path = Shortest(nodes, s, barred);
                if (path == null)
                    return null;
                int bad = -1;
                for (int i = 0; i + 1 < path.Count && bad < 0; ++i)
                    if (!floor.Clear(nodes[path[i]], nodes[path[i + 1]]))
                        bad = i;
                if (bad < 0)
                {
                    var corners = new List<double[]>();
                    for (int i = 1; i + 1 < path.Count; ++i)
                        corners.Add(nodes[path[i]]);
                    return corners;
                }
                barred.Add((Math.Min(path[bad], path[bad + 1]), Math.Max(path[bad], path[bad + 1])));
            }
            return null;
        }

        // From node 0 to node 1 by legs that do not go into it (Dijkstra over six nodes); null when there is none.
        static List<int> Shortest(List<double[]> nodes, Stand s, HashSet<(int, int)> barred)
        {
            int n = nodes.Count;
            var far = new double[n];
            var from = new int[n];
            var done = new bool[n];
            for (int i = 0; i < n; ++i)
            {
                far[i] = double.PositiveInfinity;
                from[i] = -1;
            }
            far[0] = 0;
            while (true)
            {
                int at = -1;
                for (int i = 0; i < n; ++i)
                    if (!done[i] && !double.IsInfinity(far[i]) && (at < 0 || far[i] < far[at]))
                        at = i;
                if (at < 0 || at == 1)
                    break;
                done[at] = true;
                for (int to = 0; to < n; ++to)
                {
                    if (done[to] || to == at || barred.Contains((Math.Min(at, to), Math.Max(at, to))) || Through(s, nodes[at], nodes[to], .01))
                        continue;
                    double x = nodes[to][0] - nodes[at][0], y = nodes[to][1] - nodes[at][1];
                    double d = far[at] + Math.Sqrt(x * x + y * y);
                    if (d < far[to])
                    {
                        far[to] = d;
                        from[to] = at;
                    }
                }
            }
            if (double.IsInfinity(far[1]))
                return null;
            var path = new List<int>();
            for (int i = 1; i >= 0; i = from[i])
                path.Add(i);
            path.Reverse();
            return path;
        }
    }
}
