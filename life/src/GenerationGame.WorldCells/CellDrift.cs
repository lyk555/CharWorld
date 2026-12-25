using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace GenerationGame.WorldCells
{
    /// <summary>When a drift is given off.</summary>
    public enum CellDriftWhen
    {
        Always, Night, Day, Rain, Dry, Freezing,
    }

    /// <summary>
    /// What a world says of something of its own that drifts in its air (Docs/GodChat_Plan_20261218.md 6.4): a mist off the moonstones at
    /// night, a golden dust over the square: where it comes from, when, how it goes, how long it lasts, what it does to the warmth where it is.
    /// </summary>
    public sealed class CellDriftSaid
    {
        public string Id = "", Name = "";
        /// <summary>Its colour (linear-ish 0..1 each, as one would name it).</summary>
        public double R = .8, G = .85, B = .9;
        /// <summary>What it comes off: materials, by id (from every bit of one the air touches), and points of the scene.</summary>
        public List<string> From = new List<string>();
        public List<double[]> At = new List<double[]>();
        public CellDriftWhen When = CellDriftWhen.Always;
        /// <summary>How thick it is kept where it comes off (0..1; 1 nothing is seen through).</summary>
        public double Much = .6;
        /// <summary>1 goes up as smoke does, 0 stays at its height, less than 0 sinks; how readily it spreads along the ground and how much the wind carries it, smoke being 1; hours till it is gone.</summary>
        public double Rises, Spreads = 1, Carried = .3, Hours = 2;
        /// <summary>Metres it fills round where it comes off, along what is open and down to the ground (0: only what goes from there by itself).</summary>
        public double Reach;
        /// <summary>Degrees it is warmer (less than 0: colder) where it is thickest.</summary>
        public double Degrees;
        /// <summary>How it goes about, cell by cell, as the world's god wrote it (ICellDriftRule); "": by the smoke's rules, with the numbers above.</summary>
        public string Rule = "";

        public CellDriftSaid Copy()
        {
            var copy = (CellDriftSaid)MemberwiseClone();
            copy.From = new List<string>(From);
            copy.At = At.Select(p => (double[])p.Clone()).ToList();
            return copy;
        }
    }

    /// <summary>
    /// A drift's own rule: how thick it is in a cell five minutes on, from how thick it is there, above, below and round it (0..1: through
    /// what is open; what is shut has as much as the cell itself), the degrees there, the hour and the rain. Many cells at once.
    /// </summary>
    public interface ICellDriftRule
    {
        /// <summary>Works `count` cells out into `next`; "" or why it cannot (it is then not asked again).</summary>
        string Work(int count, float[] here, float[] above, float[] below, float[] around, float[] degrees, double hour, double rain, float[] next);
    }

    /// <summary>One of a world's own drifts going about in its cells: by the smoke's rules, with numbers of its own.</summary>
    public sealed class CellDrift
    {
        /// <summary>The most cells one comes off (more: evenly fewer of them, each as much more).</summary>
        public const int MostSources = 6000;

        public readonly CellDriftSaid Said;
        public readonly CellSmoke Smoke;
        readonly CellGrid _grid;
        // (And how thick it is kept there, of its Much: less the farther from where it comes off.)
        readonly List<(int X, int Y, int Z, double Share)> _sources;

        public int Sources => _sources.Count;

        // Its own rule (null: the smoke's), and why it was stopped ("" while it goes; from then on it goes by the smoke's).
        readonly ICellDriftRule _rule;
        readonly CellHeat _heat;
        public string Stopped { get; private set; } = "";

        public CellDrift(CellGrid grid, CellHeat heat, CellDriftSaid said, ICellDriftRule rule = null)
        {
            _rule = rule;
            _heat = heat;
            _grid = grid;
            Said = said;
            _sources = Filled(grid, said, SourcesOf(grid, said));
            var usual = new CellSmokeOptions();
            bool wide = _sources.Count > 1500;
            // Gone (a twentieth left) after its hours.
            double loss = 3 / Math.Max(60, said.Hours * 3600), up = Math.Abs(said.Rises);
            Smoke = new CellSmoke(grid, heat, new CellSmokeOptions
            {
                // Coarser rounds than a fire's, and the wind's steps fewer: what lasts for hours is gone through in half an hour of them.
                // (Off a whole sea, or filling a square, coarser still: it is given off nearly everywhere it goes.)
                Round = wide ? 300 : 150, Settles = Math.Min(wide ? 900 : 1800, Math.Max(300, 3 / loss)), FireSmokeLingers = 0, MostDriftSteps = 2,
                Rise = usual.Rise * up * .1, RiseInTheOpen = usual.RiseInTheOpen * up * .2, Sinks = said.Rises < 0, Down = said.Rises > 0 ? usual.Down : 1,
                Spread = usual.Spread * said.Spreads, SpreadInTheOpen = usual.SpreadInTheOpen * said.Spreads, SkyLoss = loss, IndoorLoss = loss,
                WindMixes = loss * .25 * said.Carried, Carried = said.Carried,
            });
        }

        // The cells of air beside what it comes off.
        public static List<(int X, int Y, int Z)> SourcesOf(CellGrid grid, CellDriftSaid said)
        {
            var of = new HashSet<int>(said.From.Select(id => grid.Materials.IndexOf(id)).Where(i => i > 0));
            var found = new SortedSet<(int Z, int Y, int X)>();
            void Air(int x, int y, int z)
            {
                if (grid.Inside(x, y, z) && grid.FillOf(x, y, z) == 0)
                    found.Add((z, y, x));
            }
            if (of.Count > 0)
                for (int b = 0; b < grid.Blocks; ++b)
                {
                    if (grid.KindOf(b) != CellBlockKind.Kept)
                        continue;
                    grid.BlockCorner(b, out int bx, out int by, out int bz);
                    for (int i = 0; i < CellGrid.BBB; ++i)
                    {
                        int x = bx + i % CellGrid.B, y = by + i / CellGrid.B % CellGrid.B, z = bz + i / CellGrid.BB;
                        if (of.Contains(grid.FillOf(x, y, z)))
                        {
                            Air(x, y, z + 1);
                            Air(x + 1, y, z);
                            Air(x - 1, y, z);
                            Air(x, y + 1, z);
                            Air(x, y - 1, z);
                        }
                        for (int f = 0; f < 3; ++f)
                            if (grid.OpenOf(x, y, z, (CellFace)f, out ushort wall) < 1 && of.Contains(wall))
                            {
                                // Off a floor up, off a wall both ways.
                                if (f != 2)
                                    Air(x, y, z);
                                Air(x + (f == 0 ? 1 : 0), y + (f == 1 ? 1 : 0), z + (f == 2 ? 1 : 0));
                            }
                    }
                }
            // (A point in the ground, or in something solid: the first air over it.)
            foreach (var p in said.At)
                if (grid.CellAt(p[0], p[1], Math.Max(grid.Z0 + .5, p[2] + .3), out int px, out int py, out int pz))
                {
                    while (pz + 1 < grid.Nz && grid.FillOf(px, py, pz) != 0)
                        ++pz;
                    Air(px, py, pz);
                }
            var all = found.Select(c => (c.X, c.Y, c.Z)).ToList();
            if (all.Count <= MostSources)
                return all;
            return Enumerable.Range(0, MostSources).Select(i => all[(int)((long)i * all.Count / MostSources)]).ToList();
        }

        /// <summary>The most cells one fills with its reach.</summary>
        public const int MostFilled = 14000;

        // What it fills: from where it comes off, through what is open, sideways and down (and up when it rises), the nearest first.
        static List<(int X, int Y, int Z, double Share)> Filled(CellGrid grid, CellDriftSaid said, List<(int X, int Y, int Z)> from)
        {
            var filled = from.Select(c => (c.X, c.Y, c.Z, 1.0)).ToList();
            if (said.Reach < grid.Size)
                return filled;
            var seen = new HashSet<(int, int, int)>(from);
            var next = new Queue<(int X, int Y, int Z, int FromX, int FromY, int FromZ)>(from.Select(c => (c.X, c.Y, c.Z, c.X, c.Y, c.Z)));
            while (next.Count > 0 && filled.Count < MostFilled)
            {
                var c = next.Dequeue();
                void To(int x, int y, int z, int fx, int fy, int fz, CellFace face)
                {
                    if (!grid.Inside(x, y, z) || grid.FillOf(x, y, z) != 0 || grid.OpenOf(fx, fy, fz, face, out _) < .34)
                        return;
                    double dx = x - c.FromX, dy = y - c.FromY, dz = z > c.FromZ ? z - c.FromZ : 0, far = Math.Sqrt(dx * dx + dy * dy + dz * dz) * grid.Size / said.Reach;
                    if (far > 1 || !seen.Add((x, y, z)))
                        return;
                    filled.Add((x, y, z, 1 - .7 * far * far));
                    next.Enqueue((x, y, z, c.FromX, c.FromY, c.FromZ));
                }
                To(c.X - 1, c.Y, c.Z, c.X - 1, c.Y, c.Z, CellFace.East);
                To(c.X + 1, c.Y, c.Z, c.X, c.Y, c.Z, CellFace.East);
                To(c.X, c.Y - 1, c.Z, c.X, c.Y - 1, c.Z, CellFace.North);
                To(c.X, c.Y + 1, c.Z, c.X, c.Y, c.Z, CellFace.North);
                To(c.X, c.Y, c.Z - 1, c.X, c.Y, c.Z - 1, CellFace.Up);
                if (said.Rises > 0)
                    To(c.X, c.Y, c.Z + 1, c.X, c.Y, c.Z, CellFace.Up);
            }
            return filled;
        }

        bool On(double hour, double rain, double outdoors)
        {
            switch (Said.When)
            {
                case CellDriftWhen.Night: return hour < 6 || hour >= 20;
                case CellDriftWhen.Day: return hour >= 6 && hour < 20;
                case CellDriftWhen.Rain: return rain > 0;
                case CellDriftWhen.Dry: return rain <= 0;
                case CellDriftWhen.Freezing: return outdoors < 0;
                default: return true;
            }
        }

        public void Step(double seconds, double hour, double rain, double outdoors, CellWind wind)
        {
            Smoke.Wind = Said.Carried > 0 ? wind : null;
            Smoke.ClearGiven();
            if (On(hour, rain, outdoors))
                foreach (var (x, y, z, share) in _sources)
                {
                    double much = Said.Much * share, lacking = much - Smoke.At(x, y, z);
                    // (Kept as thick as it comes off: what is lacking in five minutes, and what goes meanwhile.)
                    Smoke.Give(x, y, z, Math.Max(0, lacking) / 300 + much / 600);
                }
            if (_rule != null && Stopped.Length == 0 && ByRule(seconds, hour, rain, outdoors))
                return;
            Smoke.Step(seconds);
        }

        /// <summary>Seconds a round of its own rule is, and the cells it is asked for at most in one (the thickest blocks first).</summary>
        public const double RuleRound = 300;
        public const int MostRuled = 150000;

        // Its own rule, for every cell that holds some or is beside one that does, all of them from how they stood; a round each five minutes.
        bool ByRule(double seconds, double hour, double rain, double outdoors)
        {
            int rounds = Math.Max(1, (int)Math.Round(seconds / RuleRound));
            for (int round = 0; round < rounds; ++round)
            {
                if (On(hour, rain, outdoors))
                    foreach (var (x, y, z, share) in _sources)
                        if (Smoke.At(x, y, z) < Said.Much * share)
                            Smoke.Set(_grid.BlockOf(x, y, z), CellGrid.Local(x, y, z), (float)(Said.Much * share));
                var cells = new SortedSet<long>();
                void Take(int x, int y, int z)
                {
                    if (_grid.Inside(x, y, z) && _grid.FillOf(x, y, z) == 0)
                        cells.Add(((long)z * _grid.Ny + y) * _grid.Nx + x);
                }
                foreach (int b in Smoke.Blocks)
                {
                    var held = Smoke.InBlock(b);
                    _grid.BlockCorner(b, out int bx, out int by, out int bz);
                    for (int i = 0; i < CellGrid.BBB && cells.Count < MostRuled; ++i)
                        if (held[i] > .002f)
                        {
                            int x = bx + i % CellGrid.B, y = by + i / CellGrid.B % CellGrid.B, z = bz + i / CellGrid.BB;
                            Take(x, y, z);
                            Take(x - 1, y, z);
                            Take(x + 1, y, z);
                            Take(x, y - 1, z);
                            Take(x, y + 1, z);
                            Take(x, y, z - 1);
                            Take(x, y, z + 1);
                        }
                }
                int n = cells.Count;
                if (n == 0)
                    return true;
                var at = new (int X, int Y, int Z)[n];
                float[] here = new float[n], above = new float[n], below = new float[n], around = new float[n], degrees = new float[n], next = new float[n];
                int k = 0;
                foreach (long c in cells)
                {
                    int x = (int)(c % _grid.Nx), y = (int)(c / _grid.Nx % _grid.Ny), z = (int)(c / ((long)_grid.Nx * _grid.Ny));
                    at[k] = (x, y, z);
                    float v = here[k] = (float)Smoke.At(x, y, z);
                    float Through(int fx, int fy, int fz, CellFace face, int nx, int ny, int nz) =>
                        !_grid.Inside(nx, ny, nz) ? 0 : _heat.OpenOf(fx, fy, fz, face, out _) >= .5 ? (float)Smoke.At(nx, ny, nz) : v;
                    above[k] = Through(x, y, z, CellFace.Up, x, y, z + 1);
                    below[k] = Through(x, y, z - 1, CellFace.Up, x, y, z - 1);
                    around[k] = (Through(x - 1, y, z, CellFace.East, x - 1, y, z) + Through(x, y, z, CellFace.East, x + 1, y, z)
                                 + Through(x, y - 1, z, CellFace.North, x, y - 1, z) + Through(x, y, z, CellFace.North, x, y + 1, z)) / 4;
                    degrees[k] = (float)(outdoors + _heat.ExcessAt(x, y, z));
                    ++k;
                }
                string problem = _rule.Work(n, here, above, below, around, degrees, hour, rain, next);
                if (problem.Length > 0)
                {
                    Stopped = problem;
                    return false;
                }
                for (int i = 0; i < n; ++i)
                {
                    var (x, y, z) = at[i];
                    float v = next[i];
                    Smoke.Set(_grid.BlockOf(x, y, z), CellGrid.Local(x, y, z), float.IsNaN(v) ? 0 : Math.Max(0, Math.Min(1, v)) is float held && held > .002f ? held : 0);
                }
                Smoke.Tidy();
            }
            return true;
        }

        public double At(int x, int y, int z) => _grid.Inside(x, y, z) ? Smoke.At(x, y, z) : 0;
    }
}
