using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace GenerationGame.WorldCells
{
    /// <summary>
    /// The cells the wind's flow is worked out in (CellWind, Docs/WorldPhysics_Plan_20261210.md 7.3, the second step): columns of the
    /// grid where something stands or grows near, each from its floor (the ground, the sea) up to a cap a few metres over the highest
    /// thing round it. For each cell, how open each of its six faces is to the air (0..255: the face's open part, times as little as
    /// the closer of the two cells lets through: a crown, a hedge), and whether the flow reaches it (Live: joined through open faces to
    /// the open air round the cells: over the cap, a column left out, off the grid; a room shut all round is not). Columns are kept
    /// one after the other, row by row, each cell over the one under it.
    /// </summary>
    internal sealed class WindCells
    {
        /// <summary>The first column (grid cells) and how many each way.</summary>
        public readonly int X0, Y0, Nx, Ny;
        /// <summary>Per column: the lowest cell, one over the highest, where its first cell is kept (Hi == Lo: none).</summary>
        public readonly int[] Lo, Hi, Start;
        public readonly int Count;
        /// <summary>Six a cell: -x, +x, -y, +y, -z, +z.</summary>
        public readonly byte[] Faces;
        public readonly bool[] Live;

        public WindCells(int x0, int y0, int nx, int ny, int[] lo, int[] hi)
        {
            X0 = x0;
            Y0 = y0;
            Nx = nx;
            Ny = ny;
            Lo = lo;
            Hi = hi;
            Start = new int[nx * ny];
            int n = 0;
            for (int c = 0; c < nx * ny; ++c)
            {
                Start[c] = n;
                n += Math.Max(0, hi[c] - lo[c]);
            }
            Count = n;
            Faces = new byte[6 * n];
            Live = new bool[n];
        }

        /// <summary>The cell at grid (x, y, z), or -1 when it is not one of these.</summary>
        public int Index(int x, int y, int z)
        {
            x -= X0;
            y -= Y0;
            if (x < 0 || y < 0 || x >= Nx || y >= Ny)
                return -1;
            int c = y * Nx + x;
            return z >= Lo[c] && z < Hi[c] ? Start[c] + z - Lo[c] : -1;
        }

        public bool HasColumn(int x, int y)
        {
            x -= X0;
            y -= Y0;
            if (x < 0 || y < 0 || x >= Nx || y >= Ny)
                return false;
            int c = y * Nx + x;
            return Hi[c] > Lo[c];
        }

        /// <summary>The highest cell of a column (one over: Hi), or 0 when the column is not one of these.</summary>
        public int CapOf(int x, int y)
        {
            x -= X0;
            y -= Y0;
            if (x < 0 || y < 0 || x >= Nx || y >= Ny)
                return 0;
            int c = y * Nx + x;
            return Hi[c] > Lo[c] ? Hi[c] : 0;
        }
    }

    /// <summary>
    /// A steady flow worked out in WindCells (Docs/WorldPhysics_Plan_20261210.md 7.3): the wind as it would be with nothing but what
    /// stands upwind of each cell (CellWind.Shelter: the first step), made to go round what is built (as much air into each cell as out
    /// of it, none through what is shut) with as little change as it takes: the mass-consistent way of the diagnostic wind models of
    /// towns (Röckle's, QUIC-URB's: a first guess, then the least change that keeps the air from piling up). The change is the gradient of one number a cell
    /// (Lambda); it comes of one sparse linear system, solved by conjugate gradients with a multigrid step as the preconditioner (cells
    /// of two, four, eight metres; Jacobi smoothing). Every sum is taken in the same order on any number of threads: the same flow
    /// to the last bit for the same cells and wind.
    /// </summary>
    internal static class WindSolve
    {
        /// <summary>How much easier the flow is changed up and down than along the ground (1: the same).</summary>
        public const double Upward = 1;
        /// <summary>The solve stops when what is left over is this share of what it began with, or after MostRounds.</summary>
        public const double Enough = 2e-3;
        public const int MostRounds = 60;
        const double Damping = .8;
        const int Smoothing = 2, CoarsestRounds = 40, SmallestLevel = 1500;

        /// <summary>Rounds the last solve took and what was left over (for the tools).</summary>
        [ThreadStatic] public static int LastRounds;
        [ThreadStatic] public static double LastLeft;

        sealed class Level
        {
            public int Nx, Ny, Count;
            public int[] Lo, Hi, Start;
            // Coupling to the next cell along +x, +y, +z (0: none); the sum of every coupling a cell has, and of those to the open air.
            public float[] Gx, Gy, Gz, D;
            public float[] X, B, T;
            public Level Coarser;

            public int Index(int x, int y, int z)
            {
                if (x < 0 || y < 0 || x >= Nx || y >= Ny)
                    return -1;
                int c = y * Nx + x;
                return z >= Lo[c] && z < Hi[c] ? Start[c] + z - Lo[c] : -1;
            }
        }

        static void Rows(int rows, int count, Action<int> row)
        {
            if (count > 20000 && rows > 1)
                Parallel.For(0, rows, row);
            else
                for (int y = 0; y < rows; ++y)
                    row(y);
        }

        // The finest level from the cells: couplings across open faces between live cells, the open air's in the sum only.
        static Level Finest(WindCells cells)
        {
            var l = new Level
            {
                Nx = cells.Nx, Ny = cells.Ny, Count = cells.Count, Lo = cells.Lo, Hi = cells.Hi, Start = cells.Start,
                Gx = new float[cells.Count], Gy = new float[cells.Count], Gz = new float[cells.Count], D = new float[cells.Count],
            };
            float up = (float)Upward;
            Rows(cells.Ny, cells.Count, y =>
            {
                for (int x = 0; x < cells.Nx; ++x)
                {
                    int c = y * cells.Nx + x;
                    for (int z = cells.Lo[c]; z < cells.Hi[c]; ++z)
                    {
                        int i = cells.Start[c] + z - cells.Lo[c];
                        if (!cells.Live[i])
                            continue;
                        float d = 0;
                        for (int f = 0; f < 6; ++f)
                        {
                            float g = cells.Faces[6 * i + f] / 255f * (f >= 4 ? up : 1);
                            d += g;
                        }
                        l.D[i] = d;
                        int j = l.Index(x + 1, y, z);
                        if (j >= 0 && cells.Live[j])
                            l.Gx[i] = cells.Faces[6 * i + 1] / 255f;
                        j = l.Index(x, y + 1, z);
                        if (j >= 0 && cells.Live[j])
                            l.Gy[i] = cells.Faces[6 * i + 3] / 255f;
                        j = l.Index(x, y, z + 1);
                        if (j >= 0 && cells.Live[j])
                            l.Gz[i] = cells.Faces[6 * i + 5] / 255f * up;
                    }
                }
            });
            return l;
        }

        // Cells of twice the size: a cell where any of its eight is; coupled by half what couples their halves (twice as far apart,
        // four times the face), and to the open air by half theirs.
        static Level Coarsen(Level f)
        {
            int nx = (f.Nx + 1) / 2, ny = (f.Ny + 1) / 2;
            var lo = new int[nx * ny];
            var hi = new int[nx * ny];
            for (int k = 0; k < lo.Length; ++k)
            {
                lo[k] = int.MaxValue;
                hi[k] = int.MinValue;
            }
            for (int y = 0; y < f.Ny; ++y)
                for (int x = 0; x < f.Nx; ++x)
                {
                    int fc = y * f.Nx + x, cc = (y / 2) * nx + x / 2;
                    for (int z = f.Lo[fc]; z < f.Hi[fc]; ++z)
                        if (f.D[f.Start[fc] + z - f.Lo[fc]] > 0)
                        {
                            lo[cc] = Math.Min(lo[cc], z / 2);
                            hi[cc] = Math.Max(hi[cc], z / 2 + 1);
                        }
                }
            var c = new Level { Nx = nx, Ny = ny, Lo = lo, Hi = hi, Start = new int[nx * ny] };
            int n = 0;
            for (int k = 0; k < lo.Length; ++k)
            {
                if (hi[k] < lo[k])
                {
                    lo[k] = 0;
                    hi[k] = 0;
                }
                c.Start[k] = n;
                n += hi[k] - lo[k];
            }
            c.Count = n;
            c.Gx = new float[n];
            c.Gy = new float[n];
            c.Gz = new float[n];
            c.D = new float[n];
            var inner = new float[n];
            for (int y = 0; y < f.Ny; ++y)
                for (int x = 0; x < f.Nx; ++x)
                {
                    int fc = y * f.Nx + x;
                    for (int z = f.Lo[fc]; z < f.Hi[fc]; ++z)
                    {
                        int i = f.Start[fc] + z - f.Lo[fc];
                        if (f.D[i] <= 0)
                            continue;
                        int I = c.Index(x / 2, y / 2, z / 2);
                        c.D[I] += f.D[i];
                        if (f.Gx[i] > 0)
                        {
                            if ((x + 1) / 2 == x / 2)
                                inner[I] += f.Gx[i];
                            else
                                c.Gx[I] += f.Gx[i] / 2;
                        }
                        if (f.Gy[i] > 0)
                        {
                            if ((y + 1) / 2 == y / 2)
                                inner[I] += f.Gy[i];
                            else
                                c.Gy[I] += f.Gy[i] / 2;
                        }
                        if (f.Gz[i] > 0)
                        {
                            if ((z + 1) / 2 == z / 2)
                                inner[I] += f.Gz[i];
                            else
                                c.Gz[I] += f.Gz[i] / 2;
                        }
                    }
                }
            for (int I = 0; I < n; ++I)
                c.D[I] = Math.Max(0, (c.D[I] - 2 * inner[I]) / 2);
            return c;
        }

        static Level Levels(WindCells cells)
        {
            var finest = Finest(cells);
            var l = finest;
            for (int k = 0; k < 8 && l.Count > SmallestLevel && l.Nx > 2 && l.Ny > 2; ++k)
            {
                l.Coarser = Coarsen(l);
                l = l.Coarser;
            }
            for (l = finest; l != null; l = l.Coarser)
            {
                l.X = new float[l.Count];
                l.B = new float[l.Count];
                l.T = new float[l.Count];
            }
            return finest;
        }

        // out = A v at each cell (A: the sum of couplings times the cell, less each coupling times its neighbour).
        static void Apply(Level l, float[] v, float[] o)
        {
            Rows(l.Ny, l.Count, y =>
            {
                for (int x = 0; x < l.Nx; ++x)
                {
                    int c = y * l.Nx + x;
                    int lo = l.Lo[c], hi = l.Hi[c];
                    if (hi <= lo)
                        continue;
                    int start = l.Start[c] - lo;
                    // The columns either side: where their cell at z is kept, and which z they have.
                    int w = x > 0 ? c - 1 : -1, e = x + 1 < l.Nx ? c + 1 : -1, s = y > 0 ? c - l.Nx : -1, nn = y + 1 < l.Ny ? c + l.Nx : -1;
                    int wLo = w >= 0 ? l.Lo[w] : 0, wHi = w >= 0 ? l.Hi[w] : 0, wS = w >= 0 ? l.Start[w] - wLo : 0;
                    int eLo = e >= 0 ? l.Lo[e] : 0, eHi = e >= 0 ? l.Hi[e] : 0, eS = e >= 0 ? l.Start[e] - eLo : 0;
                    int sLo = s >= 0 ? l.Lo[s] : 0, sHi = s >= 0 ? l.Hi[s] : 0, sS = s >= 0 ? l.Start[s] - sLo : 0;
                    int nLo = nn >= 0 ? l.Lo[nn] : 0, nHi = nn >= 0 ? l.Hi[nn] : 0, nS = nn >= 0 ? l.Start[nn] - nLo : 0;
                    for (int z = lo; z < hi; ++z)
                    {
                        int i = start + z;
                        float d = l.D[i];
                        if (d <= 0)
                        {
                            o[i] = 0;
                            continue;
                        }
                        double sum = d * v[i];
                        if (l.Gx[i] > 0)
                            sum -= l.Gx[i] * v[eS + z];
                        if (l.Gy[i] > 0)
                            sum -= l.Gy[i] * v[nS + z];
                        if (l.Gz[i] > 0)
                            sum -= l.Gz[i] * v[i + 1];
                        if (z >= wLo && z < wHi && l.Gx[wS + z] > 0)
                            sum -= l.Gx[wS + z] * v[wS + z];
                        if (z >= sLo && z < sHi && l.Gy[sS + z] > 0)
                            sum -= l.Gy[sS + z] * v[sS + z];
                        if (z > lo && l.Gz[i - 1] > 0)
                            sum -= l.Gz[i - 1] * v[i - 1];
                        o[i] = (float)sum;
                    }
                }
            });
        }

        // Jacobi: each cell moved Damping of the way to what its neighbours make it (X from X, through T).
        static void Smooth(Level l)
        {
            Apply(l, l.X, l.T);
            float damping = (float)Damping;
            var x = l.X;
            var b = l.B;
            var t = l.T;
            var d = l.D;
            Rows(l.Ny, l.Count, y =>
            {
                int from = l.Start[y * l.Nx], to = y + 1 < l.Ny ? l.Start[(y + 1) * l.Nx] : l.Count;
                for (int i = from; i < to; ++i)
                    x[i] = d[i] > 0 ? x[i] + damping * (b[i] - t[i]) / d[i] : 0;
            });
        }

        // One V of the multigrid from nothing: smoothed, what is left over handed down and what comes back added, smoothed again (the
        // same both ways, so the step is symmetric, as conjugate gradients want).
        static void Cycle(Level l)
        {
            Array.Clear(l.X, 0, l.Count);
            if (l.Coarser == null)
            {
                for (int k = 0; k < CoarsestRounds; ++k)
                    Smooth(l);
                return;
            }
            for (int k = 0; k < Smoothing; ++k)
                Smooth(l);
            Apply(l, l.X, l.T);
            var c = l.Coarser;
            Array.Clear(c.B, 0, c.Count);
            // Down: each coarse cell the sum of what is left over in its eight, row by row of the coarse cells (one thread a row).
            Rows(c.Ny, l.Count, cy =>
            {
                for (int fy = 2 * cy; fy < Math.Min(l.Ny, 2 * cy + 2); ++fy)
                    for (int x = 0; x < l.Nx; ++x)
                    {
                        int fc = fy * l.Nx + x;
                        for (int z = l.Lo[fc]; z < l.Hi[fc]; ++z)
                        {
                            int i = l.Start[fc] + z - l.Lo[fc];
                            if (l.D[i] > 0)
                                c.B[c.Index(x / 2, cy, z / 2)] += l.B[i] - l.T[i];
                        }
                    }
            });
            Cycle(c);
            Rows(l.Ny, l.Count, y =>
            {
                for (int x = 0; x < l.Nx; ++x)
                {
                    int fc = y * l.Nx + x;
                    for (int z = l.Lo[fc]; z < l.Hi[fc]; ++z)
                    {
                        int i = l.Start[fc] + z - l.Lo[fc];
                        if (l.D[i] > 0)
                            l.X[i] += c.X[c.Index(x / 2, y / 2, z / 2)];
                    }
                }
            });
            for (int k = 0; k < Smoothing; ++k)
                Smooth(l);
        }

        static double Dot(Level l, float[] a, float[] b, double[] rows)
        {
            Rows(l.Ny, l.Count, y =>
            {
                int from = l.Start[y * l.Nx], to = y + 1 < l.Ny ? l.Start[(y + 1) * l.Nx] : l.Count;
                double sum = 0;
                for (int i = from; i < to; ++i)
                    sum += (double)a[i] * b[i];
                rows[y] = sum;
            });
            double all = 0;
            for (int y = 0; y < l.Ny; ++y)
                all += rows[y];
            return all;
        }

        /// <summary>
        /// Solves the cells' flow for what flows into each cell beyond what flows out (b: the first guess's, with the open air's
        /// part), from x (the first guess at the answer, here the answer): the conjugate gradients, a V of the multigrid each round.
        /// </summary>
        internal static void Solve(WindCells cells, float[] b, float[] x)
        {
            var l = Levels(cells);
            int n = cells.Count;
            var r = new float[n];
            var p = new float[n];
            var ap = new float[n];
            var rows = new double[l.Ny];
            for (int i = 0; i < n; ++i)
                if (l.D[i] <= 0)
                    x[i] = 0;
            Apply(l, x, ap);
            for (int i = 0; i < n; ++i)
                r[i] = l.D[i] > 0 ? b[i] - ap[i] : 0;
            double first = Math.Sqrt(Dot(l, r, r, rows));
            LastRounds = 0;
            LastLeft = 0;
            if (first <= 0)
                return;
            Array.Copy(r, l.B, n);
            Cycle(l);
            Array.Copy(l.X, p, n);
            double rz = Dot(l, r, l.X, rows);
            for (int round = 1; round <= MostRounds; ++round)
            {
                Apply(l, p, ap);
                double pap = Dot(l, p, ap, rows);
                if (pap <= 0)
                    break;
                float alpha = (float)(rz / pap);
                Rows(l.Ny, n, y =>
                {
                    int from = l.Start[y * l.Nx], to = y + 1 < l.Ny ? l.Start[(y + 1) * l.Nx] : n;
                    for (int i = from; i < to; ++i)
                    {
                        x[i] += alpha * p[i];
                        r[i] -= alpha * ap[i];
                    }
                });
                double left = Math.Sqrt(Dot(l, r, r, rows));
                LastRounds = round;
                LastLeft = left / first;
                if (left <= Enough * first)
                    break;
                Array.Copy(r, l.B, n);
                Cycle(l);
                double next = Dot(l, r, l.X, rows);
                float beta = (float)(next / rz);
                rz = next;
                var z = l.X;
                Rows(l.Ny, n, y =>
                {
                    int from = l.Start[y * l.Nx], to = y + 1 < l.Ny ? l.Start[(y + 1) * l.Nx] : n;
                    for (int i = from; i < to; ++i)
                        p[i] = z[i] + beta * p[i];
                });
            }
        }
    }
}
