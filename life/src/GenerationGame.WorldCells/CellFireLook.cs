using System;
using System.Collections.Generic;
using System.Linq;

namespace GenerationGame.WorldCells
{
    /// <summary>
    /// What a town's fire looks like now (Docs/WorldPhysics_Plan_20261210.md 7.9), for the picture to draw, over the box round what
    /// has burnt: what each face between two cells is (as a part stands on the face between the two cells along the way it faces,
    /// CellCutter.CutParts), how sooty and how hot each cell is, and the flames. A part in one cell only (against what does not burn)
    /// stands on its cell's faces shut by what does not burn.
    /// </summary>
    public sealed class CellFireLook
    {
        /// <summary>A face's code: untouched; charred up to Charred (that far); burnt through (what burns there is gone); fallen in (all of it).</summary>
        public const byte Untouched = 0, Charred = 253, BurntThrough = 254, FallenIn = 255;
        /// <summary>Degrees over the weather where what lies in a cell begins to glow, and where it glows as a flame.</summary>
        public const double GlowFrom = 250, GlowFull = 900;

        /// <summary>The box's low cell and its size in cells.</summary>
        public int X0, Y0, Z0, Nx, Ny, Nz;
        /// <summary>Four bytes a cell, x fastest, then y, then z: its east, north and upper faces' codes, and nothing.</summary>
        public byte[] Faces = new byte[0];
        /// <summary>Two bytes a cell: its soot and how hot it glows (0..255).</summary>
        public byte[] Cells = new byte[0];
        /// <summary>Parts charred or burnt, burnt through; roofs and floors fallen in.</summary>
        public int Touched, Through, Fallen;

        /// <summary>
        /// A fire's flame: where (scene metres), how strongly what burns there burns (a part's kilograms burning a minute's worth at
        /// wood's pace, about), and the room over it (metres up to the first ceiling still shut: a fire in a room stays under its
        /// ceiling until that burns through or falls in; at most MostRoom).
        /// </summary>
        public struct Flame
        {
            public double X, Y, Z, Power, Room;
            public long Cell;
        }

        /// <summary>The most room over a flame looked for (metres).</summary>
        public const double MostRoom = 6;

        int Index(int x, int y, int z) => ((z - Z0) * Ny + (y - Y0)) * Nx + (x - X0);

        bool InBox(int x, int y, int z) => x >= X0 && y >= Y0 && z >= Z0 && x < X0 + Nx && y < Y0 + Ny && z < Z0 + Nz;

        /// <summary>A face's code (0 outside the box): the face along `face` of cell (x, y, z).</summary>
        public byte FaceOf(int x, int y, int z, CellFace face) => InBox(x, y, z) ? Faces[Index(x, y, z) * 4 + (int)face] : (byte)0;

        /// <summary>A cell's soot (0 outside the box).</summary>
        public byte SootOf(int x, int y, int z) => InBox(x, y, z) ? Cells[Index(x, y, z) * 2] : (byte)0;

        /// <summary>A cell's glow (0 outside the box).</summary>
        public byte GlowOf(int x, int y, int z) => InBox(x, y, z) ? Cells[Index(x, y, z) * 2 + 1] : (byte)0;

        /// <summary>How the fire looks now; null when nothing has burnt (nor is burning).</summary>
        public static CellFireLook Of(CellFire fire, CellGrid grid, CellHeat heat)
        {
            var table = grid.Materials;
            var touched = fire.Touched.ToList();
            var fallen = fire.FallenIn.ToList();
            if (touched.Count == 0 && fallen.Count == 0)
                return null;

            // The box round it: two cells more along the ground, one below and two above (the soot goes up).
            int x0 = int.MaxValue, y0 = int.MaxValue, z0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue, z1 = int.MinValue;
            void Take(int x, int y, int z)
            {
                x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); z0 = Math.Min(z0, z);
                x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); z1 = Math.Max(z1, z);
            }
            foreach (var p in touched)
            {
                Take(p.X, p.Y, p.Z);
                if (p.Across)
                    Take(p.X2, p.Y2, p.Z2);
            }
            foreach (var r in fallen)
                Take(r.X, r.Y, r.Z);
            x0 = Math.Max(0, x0 - 2); y0 = Math.Max(0, y0 - 2); z0 = Math.Max(0, z0 - 1);
            x1 = Math.Min(grid.Nx - 1, x1 + 2); y1 = Math.Min(grid.Ny - 1, y1 + 2); z1 = Math.Min(grid.Nz - 1, z1 + 2);
            var look = new CellFireLook
            {
                X0 = x0, Y0 = y0, Z0 = z0, Nx = x1 - x0 + 1, Ny = y1 - y0 + 1, Nz = z1 - z0 + 1, Touched = touched.Count, Fallen = fallen.Count,
            };
            int cells = look.Nx * look.Ny * look.Nz;
            look.Faces = new byte[cells * 4];
            look.Cells = new byte[cells * 2];
            void Face(int x, int y, int z, int axis, byte code)
            {
                if (!look.InBox(x, y, z))
                    return;
                int i = look.Index(x, y, z) * 4 + axis;
                if (code > look.Faces[i])
                    look.Faces[i] = code;
            }
            void Soot(int x, int y, int z, double share)
            {
                if (!look.InBox(x, y, z))
                    return;
                int i = look.Index(x, y, z) * 2;
                byte b = (byte)Math.Round(255 * Math.Max(0, Math.Min(1, share)));
                if (b > look.Cells[i])
                    look.Cells[i] = b;
            }
            // A face shut by what does not burn (a part on its own side of it stands against one of these).
            bool Stone(int x, int y, int z, CellFace face) =>
                grid.Inside(x, y, z) && grid.OpenOf(x, y, z, face, out ushort wall) < .5 && wall != 0 && !table[wall].Burns;

            foreach (var p in touched)
            {
                // A loose part (a crate carried off) chars no face of the town where it lies: soot over it while it burns, no more.
                if (CellFire.IsLoose(p))
                {
                    if (p.Burning && !p.Lifted)
                    {
                        Soot(p.X, p.Y, p.Z, .6);
                        Soot(p.X, p.Y, p.Z + 1, .4);
                    }
                    continue;
                }
                // Turned into something else by itself, no fire: gone, it is not drawn; else nothing of it is burnt.
                if (double.IsNaN(p.Caught) && !p.Through)
                    continue;
                // Charred from when it caught (a darkening at once), the more the more of it has burnt.
                double charred = p.Through ? 1 : Math.Min(1, .4 + .6 * (1 - p.Left));
                byte code = p.Through ? BurntThrough : (byte)Math.Round(charred * Charred);
                look.Through += p.Through ? 1 : 0;
                if (p.Across)
                    Face(p.X, p.Y, p.Z, p.X2 != p.X ? 0 : p.Y2 != p.Y ? 1 : 2, code);
                else
                    for (int f = 0; f < 3; ++f)
                    {
                        if (Stone(p.X, p.Y, p.Z, (CellFace)f))
                            Face(p.X, p.Y, p.Z, f, code);
                        int bx = p.X - (f == 0 ? 1 : 0), by = p.Y - (f == 1 ? 1 : 0), bz = p.Z - (f == 2 ? 1 : 0);
                        if (Stone(bx, by, bz, (CellFace)f))
                            Face(bx, by, bz, f, code);
                    }
                Soot(p.X, p.Y, p.Z, charred);
                Soot(p.X, p.Y, p.Z + 1, charred * .6);
                if (p.Across)
                {
                    Soot(p.X2, p.Y2, p.Z2, charred);
                    Soot(p.X2, p.Y2, p.Z2 + 1, charred * .6);
                }
            }
            foreach (var r in fallen)
                Face(r.X, r.Y, r.Z, (int)r.Face, FallenIn);
            // How hot each cell is: what lies there glows from a few hundred degrees to a flame's heat.
            for (int z = z0; z <= z1; ++z)
                for (int y = y0; y <= y1; ++y)
                    for (int x = x0; x <= x1; ++x)
                    {
                        double t = heat.ExcessAt(x, y, z);
                        if (t > GlowFrom)
                            look.Cells[look.Index(x, y, z) * 2 + 1] = (byte)Math.Round(255 * Math.Min(1, (t - GlowFrom) / (GlowFull - GlowFrom)));
                    }
            return look;
        }

        /// <summary>
        /// The smoke and the flames as two volumes for the picture to march through. The smoke over the box round the smoke and what
        /// burns (a cell more each way, four over what burns), two bytes a cell, x fastest, then y, then z: how thick (to 1), and how
        /// high over the floor or the ground under it (0 on it, 1 from Reach metres up). The flame on half cells, as close as half a
        /// metre to what burns (a wall's flame against the wall, on both its sides, not out in the street a cell away), over the box
        /// round it (a half cell more each way, Reach over what burns): two bytes a half cell, how much flame (what burns there,
        /// carried up through open ceilings, less each metre, the less the fainter it is), and how high over what burns under it (0
        /// where something burns and right under it, 1 from Reach metres up, or with nothing burning under it).
        /// </summary>
        public sealed class Volume
        {
            /// <summary>The smoke's box (cells) and its cells.</summary>
            public int X0, Y0, Z0, Nx, Ny, Nz;
            public byte[] Cells = new byte[0];
            /// <summary>The flame's box (half cells from the grid's low corner) and its half cells (empty when nothing burns).</summary>
            public int FX0, FY0, FZ0, FNx, FNy, FNz;
            public byte[] Flame = new byte[0];
        }

        /// <summary>Metres over a floor or what burns that the volume tells apart (more is all the same).</summary>
        public const double Reach = 4;

        /// <summary>What burns in a half cell (as Flames weighs a part) that is full of flame; less is less, as its square root.</summary>
        public const double FullFlame = 2;

        /// <summary>Of a burning wall's flame, the share on its face out under the sky (the rest is in the room it closes).</summary>
        public const double OutsideWall = .35;

        /// <summary>Cells round what burns (or burnt out in the last ten minutes) the fire's smoke is drawn over, each way along the ground
        /// (thinning out over the last Fades of them, so it has no edge).</summary>
        public const int Around = 45, Fades = 12;
        /// <summary>The least smoke the fire's volume is made big enough to hold (less is not seen).</summary>
        public const double Faintest = .004;

        /// <summary>A chimney's plume's box: cells across (each way: in the wind the chimney a little in from its upwind sides, the rest
        /// downwind, where the smoke goes; in still air round it), and up (from a cell under its top).</summary>
        public const int PlumeWide = 12, PlumeHigh = 16;

        // A plume's box's low corner (cells), its chimney's top at (x, y, z), the wind as it blows.
        static (int X, int Y, int Z) PlumeCorner(int x, int y, int z, CellWind wind)
        {
            int Off(double along) => wind == null || wind.Speed <= 0 || Math.Abs(along) < .3 ? PlumeWide / 2 : along > 0 ? 2 : PlumeWide - 3;
            return (x - Off(wind?.X ?? 0), y - Off(wind?.Y ?? 0), z - 1);
        }

        /// <summary>
        /// The chimneys' smoke, each in a box of its own over its chimney (PlumeWide across, PlumeHigh up from a cell under its top),
        /// packed side by side along x into one block of cells for the picture, a cell of nothing after each (so one does not bleed
        /// into the next): how thick, a byte a cell, x fastest, then y, then z. Only the chimneys with smoke over them.
        /// </summary>
        public sealed class PlumeSet
        {
            /// <summary>Each plume's box's low corner (cells).</summary>
            public readonly List<(int X, int Y, int Z)> Corners = new List<(int, int, int)>();
            /// <summary>The packed cells: (PlumeWide + 1) × Count along x, PlumeWide along y, PlumeHigh along z.</summary>
            public byte[] Cells = new byte[0];
            public int Count => Corners.Count;
        }

        // The columns the chimneys' plumes are drawn over, and the lowest cell of each (by y * Nx + x).
        static Dictionary<long, int> PlumeColumns(CellFire fire, CellGrid grid)
        {
            var columns = new Dictionary<long, int>();
            foreach (var c in fire.Chimneys)
            {
                var (x0, y0, z0) = PlumeCorner(c.X, c.Y, c.Z, fire.Smoke.Wind);
                for (int y = y0; y < y0 + PlumeWide; ++y)
                    for (int x = x0; x < x0 + PlumeWide; ++x)
                    {
                        if (x < 0 || y < 0 || x >= grid.Nx || y >= grid.Ny)
                            continue;
                        long k = (long)y * grid.Nx + x;
                        columns[k] = columns.TryGetValue(k, out int was) ? Math.Min(was, z0) : z0;
                    }
            }
            return columns;
        }

        /// <summary>The chimneys' smoke (PlumeSet); null when none has any over it.</summary>
        public static PlumeSet Plumes(CellFire fire, CellGrid grid)
        {
            var set = new PlumeSet();
            var kept = new List<byte[]>();
            int n = PlumeWide * PlumeWide * PlumeHigh;
            // A cell in two plumes' boxes (chimneys close together) is drawn in the first's only.
            var taken = new HashSet<long>();
            foreach (var c in fire.Chimneys)
            {
                var (x0, y0, z0) = PlumeCorner(c.X, c.Y, c.Z, fire.Smoke.Wind);
                var cells = new byte[n];
                bool any = false;
                for (int z = 0; z < PlumeHigh; ++z)
                    for (int y = 0; y < PlumeWide; ++y)
                        for (int x = 0; x < PlumeWide; ++x)
                        {
                            // Thinning out toward the box's sides and top over three cells (a chimney's trail downwind ends
                            // softly, not on a face).
                            int edge = Math.Min(Math.Min(Math.Min(x, PlumeWide - 1 - x), Math.Min(y, PlumeWide - 1 - y)), PlumeHigh - 1 - z);
                            double smoke = fire.Smoke.At(x0 + x, y0 + y, z0 + z) * Math.Min(1, (edge + .5) / 3);
                            if (smoke < .004 || !taken.Add(((long)(z0 + z) * grid.Ny + y0 + y) * grid.Nx + x0 + x))
                                continue;
                            cells[(z * PlumeWide + y) * PlumeWide + x] = (byte)Math.Max(1, Math.Round(255 * Math.Min(1, smoke)));
                            any = true;
                        }
                if (!any)
                    continue;
                set.Corners.Add((x0, y0, z0));
                kept.Add(cells);
            }
            if (set.Count == 0)
                return null;
            int across = (PlumeWide + 1) * set.Count;
            set.Cells = new byte[across * PlumeWide * PlumeHigh];
            for (int k = 0; k < set.Count; ++k)
                for (int z = 0; z < PlumeHigh; ++z)
                    for (int y = 0; y < PlumeWide; ++y)
                        Array.Copy(kept[k], (z * PlumeWide + y) * PlumeWide, set.Cells, (z * PlumeWide + y) * across + k * (PlumeWide + 1), PlumeWide);
            return set;
        }

        /// <summary>The smoke and the flames as a volume; null when there is neither.</summary>
        public static Volume Field(CellFire fire, CellGrid grid, CellHeat heat)
        {
            var table = grid.Materials;
            // What burns by the half cells it stands in: a part between two cells on the half cells either side of the face between
            // them, a part in one cell on its eight.
            int hnx = 2 * grid.Nx, hny = 2 * grid.Ny, hnz = 2 * grid.Nz;
            long Half(int hx, int hy, int hz) => ((long)hz * hny + hy) * hnx + hx;
            var flame = new Dictionary<long, double>();
            int x0 = int.MaxValue, y0 = int.MaxValue, z0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue, z1 = int.MinValue;
            void Take(int x, int y, int z)
            {
                x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); z0 = Math.Min(z0, z);
                x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); z1 = Math.Max(z1, z);
            }
            int hx0 = int.MaxValue, hy0 = int.MaxValue, hz0 = int.MaxValue, hx1 = int.MinValue, hy1 = int.MinValue, hz1 = int.MinValue;
            foreach (var p in fire.BurningParts)
            {
                double power = PowerOf(fire, table, p);
                if (power <= 0)
                    continue;
                int sx = 2 * p.X, sy = 2 * p.Y, sz = 2 * p.Z;
                if (p.Across)
                {
                    if (p.X2 != p.X)
                        sx = 2 * Math.Min(p.X, p.X2) + 1;
                    else if (p.Y2 != p.Y)
                        sy = 2 * Math.Min(p.Y, p.Y2) + 1;
                    else
                        sz = 2 * Math.Min(p.Z, p.Z2) + 1;
                }
                // A wall's flame mostly on its side in a room (a house burns inside and shows through its openings; out in the open
                // air its face only licks): of the two half cells across it, the one in a cell under the sky has less.
                bool wall = p.Across && p.Z2 == p.Z;
                for (int dz = 0; dz < 2; ++dz)
                    for (int dy = 0; dy < 2; ++dy)
                        for (int dx = 0; dx < 2; ++dx)
                        {
                            int hx = sx + dx, hy = sy + dy, hz = sz + dz;
                            double share = wall && grid.SkyOver(hx >> 1, hy >> 1, hz >> 1) ? OutsideWall : 1;
                            long key = Half(hx, hy, hz);
                            flame.TryGetValue(key, out double had);
                            flame[key] = had + power * share;
                        }
                hx0 = Math.Min(hx0, sx); hy0 = Math.Min(hy0, sy); hz0 = Math.Min(hz0, sz);
                hx1 = Math.Max(hx1, sx + 1); hy1 = Math.Max(hy1, sy + 1); hz1 = Math.Max(hz1, sz + 1);
                Take(p.X, p.Y, p.Z);
                if (p.Across)
                    Take(p.X2, p.Y2, p.Z2);
                Take(p.X, p.Y, Math.Min(grid.Nz - 1, Math.Max(p.Z, p.Z2) + (int)Reach + 1));
            }
            int B = CellGrid.B;
            // The chimneys' smoke is drawn on its own (Plumes): not here, or the box would be the whole town; nor smoke further off than
            // Around from what burns or burnt out in the last ten minutes (a chimney's trail far downwind).
            var plumes = PlumeColumns(fire, grid);
            int nx0 = int.MaxValue, ny0 = int.MaxValue, nx1 = int.MinValue, ny1 = int.MinValue;
            foreach (var p in fire.Parts)
                if (p.Burning || !double.IsNaN(p.Out) && p.Out > fire.Now - 600)
                {
                    int ax = p.Across ? p.X2 : p.X, ay = p.Across ? p.Y2 : p.Y;
                    nx0 = Math.Min(nx0, Math.Min(p.X, ax)); ny0 = Math.Min(ny0, Math.Min(p.Y, ay));
                    nx1 = Math.Max(nx1, Math.Max(p.X, ax)); ny1 = Math.Max(ny1, Math.Max(p.Y, ay));
                }
            // In a chimney's plume's box (over it, the fire's again), or too far off.
            bool Plume(int x, int y, int z) => plumes.TryGetValue((long)y * grid.Nx + x, out int from) && z >= from && z < from + PlumeHigh
                || x < nx0 - Around || x > nx1 + Around || y < ny0 - Around || y > ny1 + Around;
            // Toward Around, less of it.
            double Faded(int x, int y)
            {
                int off = Math.Max(Math.Max(nx0 - x, x - nx1), Math.Max(ny0 - y, y - ny1));
                return off <= Around - Fades ? 1 : Math.Max(0, (Around - off) / (double)Fades);
            }
            foreach (int block in fire.Smoke.Blocks)
            {
                var cells = fire.Smoke.InBlock(block);
                grid.BlockCorner(block, out int bx, out int by, out int bz);
                for (int i = 0; i < CellGrid.BBB; ++i)
                    if (cells[i] >= Faintest)
                    {
                        int x = bx + i % B, y = by + i / B % B, z = bz + i / (B * B);
                        if (!Plume(x, y, z))
                            Take(x, y, z);
                    }
            }
            if (x0 > x1)
                return null;
            x0 = Math.Max(0, x0 - 1); y0 = Math.Max(0, y0 - 1); z0 = Math.Max(0, z0 - 1);
            x1 = Math.Min(grid.Nx - 1, x1 + 1); y1 = Math.Min(grid.Ny - 1, y1 + 1); z1 = Math.Min(grid.Nz - 1, z1 + 1);
            var v = new Volume { X0 = x0, Y0 = y0, Z0 = z0, Nx = x1 - x0 + 1, Ny = y1 - y0 + 1, Nz = z1 - z0 + 1 };
            v.Cells = new byte[v.Nx * v.Ny * v.Nz * 2];
            byte Height(double metres) => (byte)Math.Round(255 * Math.Min(1, metres / Reach));
            // Smoke, and up each column how high over the floor (the last shut face under it).
            for (int y = y0; y <= y1; ++y)
                for (int x = x0; x <= x1; ++x)
                {
                    double overFloor = z0 == 0 || heat.OpenOf(x, y, z0 - 1, CellFace.Up, out _) < .5 ? 0 : Reach;
                    for (int z = z0; z <= z1; ++z)
                    {
                        int i = (((z - z0) * v.Ny + (y - y0)) * v.Nx + (x - x0)) * 2;
                        double smoke = Plume(x, y, z) ? 0 : fire.Smoke.At(x, y, z) * Faded(x, y);
                        if (smoke > 0)
                            v.Cells[i] = (byte)Math.Round(255 * Math.Min(1, smoke));
                        v.Cells[i + 1] = Height(overFloor + grid.Size / 2);
                        overFloor = heat.OpenOf(x, y, z, CellFace.Up, out _) >= .5 ? overFloor + grid.Size : 0;
                    }
                }
            if (flame.Count == 0)
                return v;
            // The flame's box: a half cell more each way (nothing at its edges), Reach more over what burns.
            hx0 = Math.Max(0, hx0 - 1); hy0 = Math.Max(0, hy0 - 1); hz0 = Math.Max(0, hz0 - 1);
            hx1 = Math.Min(hnx - 1, hx1 + 1); hy1 = Math.Min(hny - 1, hy1 + 1); hz1 = Math.Min(hnz - 1, hz1 + (int)(2 * Reach) + 1);
            v.FX0 = hx0; v.FY0 = hy0; v.FZ0 = hz0; v.FNx = hx1 - hx0 + 1; v.FNy = hy1 - hy0 + 1; v.FNz = hz1 - hz0 + 1;
            v.Flame = new byte[v.FNx * v.FNy * v.FNz * 2];
            double half = grid.Size / 2;
            // Up each half column: what burns there, carried up through ceilings that are open, a little less each half metre (a
            // fire's tongues go up past where it burns; under a ceiling still shut they stop), and how high over what burns.
            for (int hy = hy0; hy <= hy1; ++hy)
                for (int hx = hx0; hx <= hx1; ++hx)
                {
                    double carried = 0, overFlame = Reach;
                    for (int hz = hz0; hz <= hz1; ++hz)
                    {
                        int i = (((hz - hz0) * v.FNy + (hy - hy0)) * v.FNx + (hx - hx0)) * 2;
                        double here = flame.TryGetValue(Half(hx, hy, hz), out double power) ? Math.Min(1, Math.Sqrt(power / FullFlame)) : 0;
                        // (None in the box's top layer: the picture reads past the box's edges as its edges.)
                        double f = hz == hz1 ? 0 : Math.Max(here, carried);
                        if (here > 0)
                            overFlame = 0;
                        v.Flame[i] = (byte)Math.Round(255 * f);
                        // No flame here: as high over what burns as can be (its sides ragged), but right under a flame's foot none
                        // (it sits flat on what burns, it does not hang down from it).
                        v.Flame[i + 1] = f > 0 ? Height(overFlame) : flame.ContainsKey(Half(hx, hy, hz + 1)) ? (byte)0 : (byte)255;
                        // From a cell's lower half to its upper always; out of its top only through an open ceiling.
                        bool open = (hz & 1) == 0 || heat.OpenOf(hx >> 1, hy >> 1, hz >> 1, CellFace.Up, out _) >= .5;
                        // A strong fire's tongues reach higher than a weak one's (a full one's some five metres, a faint one's one).
                        carried = open ? f * Math.Sqrt(.5 + .32 * f) : 0;
                        overFlame = open ? overFlame + half : Reach;
                    }
                }
            return v;
        }

        /// <summary>
        /// One of the world's own drifts as the picture has it: the box of cells it is in (a cell more each way, nothing at its edges) and how
        /// thick it is in each, a byte, x fastest; null when there is none to see.
        /// </summary>
        public static Volume DriftField(CellDrift drift, CellGrid grid)
        {
            const float Seen = .01f;
            int x0 = int.MaxValue, y0 = int.MaxValue, z0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue, z1 = int.MinValue, B = CellGrid.B;
            foreach (int block in drift.Smoke.Blocks)
            {
                var cells = drift.Smoke.InBlock(block);
                grid.BlockCorner(block, out int bx, out int by, out int bz);
                for (int i = 0; i < CellGrid.BBB; ++i)
                    if (cells[i] >= Seen)
                    {
                        int x = bx + i % B, y = by + i / B % B, z = bz + i / (B * B);
                        x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); z0 = Math.Min(z0, z);
                        x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); z1 = Math.Max(z1, z);
                    }
            }
            if (x0 > x1)
                return null;
            // (The box may reach a cell past the grid: the picture reads nothing at its edges.)
            var v = new Volume { X0 = x0 - 1, Y0 = y0 - 1, Z0 = z0 - 1, Nx = x1 - x0 + 3, Ny = y1 - y0 + 3, Nz = z1 - z0 + 3 };
            v.Cells = new byte[v.Nx * v.Ny * v.Nz];
            foreach (int block in drift.Smoke.Blocks)
            {
                var cells = drift.Smoke.InBlock(block);
                grid.BlockCorner(block, out int bx, out int by, out int bz);
                for (int i = 0; i < CellGrid.BBB; ++i)
                    if (cells[i] >= Seen)
                        v.Cells[((bz + i / (B * B) - v.Z0) * v.Ny + (by + i / B % B - v.Y0)) * v.Nx + (bx + i % B - v.X0)] = (byte)Math.Round(255 * Math.Min(1, cells[i]));
            }
            // Down to the floor under it: a cell shut under it shows as it (read between cells, it would thin out to nothing at the ground).
            for (int z = 0; z + 1 < v.Nz; ++z)
                for (int c = 0; c < v.Nx * v.Ny; ++c)
                {
                    int i = z * v.Nx * v.Ny + c, up = i + v.Nx * v.Ny;
                    if (v.Cells[i] == 0 && v.Cells[up] > 0)
                    {
                        int x = v.X0 + c % v.Nx, y = v.Y0 + c / v.Nx;
                        if (z + v.Z0 < 0 || grid.Inside(x, y, z + v.Z0) && (grid.FillOf(x, y, z + v.Z0) != 0 || grid.OpenOf(x, y, z + v.Z0, CellFace.Up, out _) < .5))
                            v.Cells[i] = v.Cells[up];
                    }
                }
            return v;
        }

        /// <summary>How strongly a burning part burns (its kilograms, fuel, pace and heat, grown from when it caught, damped by wet).</summary>
        static double PowerOf(CellFire fire, CellMaterials table, CellPart p)
        {
            var m = table[p.Material];
            double rate = Math.Max(.01, m[CellProperty.BurnRate]);
            double grown = double.IsNaN(p.Since) ? 1 : Math.Max(.1, Math.Min(1, (fire.Now - p.Since) / (fire.Options.Grows * 60 / rate)));
            return grown * p.Kilograms * m[CellProperty.Fuel] * rate * m[CellProperty.BurnHeat] * (1 - .7 * p.Wet);
        }

        /// <summary>
        /// The flames now: what burns, gathered by the cell the middle of each lies in (one of its own), at the middle of them by how strongly each burns
        /// (its kilograms, fuel, pace and heat, grown from when it caught, damped by wet), in the order of the cells.
        /// </summary>
        public static List<Flame> Flames(CellFire fire, CellGrid grid, CellHeat heat)
        {
            var table = grid.Materials;
            var groups = new SortedDictionary<long, Flame>();
            foreach (var p in fire.BurningParts)
            {
                double power = PowerOf(fire, table, p);
                if (power <= 0)
                    continue;
                // The cell its middle lies in, if it is one of its own (a middle on a face between cells may lie in the next one over).
                if (!grid.CellAt(p.Mx, p.My, p.Mz, out int cx, out int cy, out int cz) ||
                    !(cx == p.X && cy == p.Y && cz == p.Z || p.Across && cx == p.X2 && cy == p.Y2 && cz == p.Z2))
                {
                    cx = p.X;
                    cy = p.Y;
                    cz = p.Z;
                }
                long key = ((long)cz * grid.Ny + cy) * grid.Nx + cx;
                groups.TryGetValue(key, out var g);
                g.Cell = key;
                g.Power += power;
                g.X += p.Mx * power;
                g.Y += p.My * power;
                g.Z += p.Mz * power;
                groups[key] = g;
            }
            var flames = new List<Flame>(groups.Count);
            foreach (var g in groups.Values)
            {
                var f = new Flame { Cell = g.Cell, Power = g.Power, X = g.X / g.Power, Y = g.Y / g.Power, Z = g.Z / g.Power };
                int x = (int)(g.Cell % grid.Nx), y = (int)(g.Cell / grid.Nx % grid.Ny), z = (int)(g.Cell / ((long)grid.Nx * grid.Ny));
                // Up through the ceilings open now (burnt through, fallen in, or none) to the first shut one.
                int top = z;
                while (top + 1 < grid.Nz && (top + 1 - z) * grid.Size < MostRoom && heat.OpenOf(x, y, top, CellFace.Up, out _) >= .5)
                    ++top;
                f.Room = Math.Max(0, Math.Min(MostRoom, grid.Z0 + (top + 1) * grid.Size - f.Z));
                flames.Add(f);
            }
            return flames;
        }
    }
}
