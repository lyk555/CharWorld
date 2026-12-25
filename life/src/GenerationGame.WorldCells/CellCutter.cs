using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace GenerationGame.WorldCells
{
    /// <summary>
    /// Cuts a built scene into cells (Docs/WorldPhysics_Plan_20261210.md 7.1): what is given is triangles, each with the material it is
    /// made of (an index into the world's table; 0, air, for what stops nothing: an effect, a light's glow). Nothing about the scene's
    /// code is needed: only what was built.
    ///
    /// How open a face between two cells is: lines are run through the face along the axis joining the two cells' middles, Samples ×
    /// Samples of them evenly over it; a line that meets a triangle between the two middles is closed, by that triangle's material
    /// (the one met most closes the rest of the face). A face whose middle line is closed is all wall (a slanted wall crosses only
    /// some of the lines but always that one). A wall twenty centimetres thick, a door, a window stands on a face whatever
    /// the grid's alignment. A cell is ground up to the lowest surface facing up over its column's middle (the land, the sea bed: the
    /// top of what is solid under everything, not a solid's underside); the cells between that and the top of water over it are water.
    /// </summary>
    public sealed class CellCutter
    {
        /// <summary>Lines run through each face, along each side (Samples² a face; odd, so one runs through the face's middle).</summary>
        public int Samples = 5;
        /// <summary>How many threads it works on (the game leaves some for its frames); the same cells on any number.</summary>
        public ParallelOptions Threads = new ParallelOptions();


        // Triangles added together (one material of one object, or of one placed copy of it), in order: where they begin among the
        // triangles, whose they are, and the mesh they came from (its range, unmoved) with how much a placement scaled it.
        struct Run
        {
            public int First, Owner, Material;
            public float[] Positions;
            public uint[] Indices;
            public int MeshFirst, MeshCount;
            public float Scale;
            // Metres of stuff behind its surface, when whoever added it knows (else worked out from the mesh).
            public float Thick;
            // Where a placed copy stands (AddPlaced), or null.
            public float[] Placement;
        }

        readonly List<Run> _runs = new List<Run>();
        int _triangles;
        // The triangles laid out one after another (nine numbers each) and what each is of, made when first wanted (LaidOut).
        float[] _points;
        ushort[] _materials;

        public int Triangles => _triangles;

        /// <summary>
        /// Adds triangles: positions (three numbers a vertex, scene metres), indices (three a triangle), one material for them all, and
        /// whose they are (an object of the scene: parts are cut per owner, CutParts). The buffers are read when it is cut.
        /// </summary>
        public void Add(float[] positions, uint[] indices, int first, int count, int material, int owner = 0, double thick = 0) =>
            Put(new Run { Owner = owner, Material = material, Positions = positions, Indices = indices, MeshFirst = first, MeshCount = count, Scale = 1, Thick = (float)thick });

        void Put(Run run)
        {
            if (run.Material < 0 || run.Material > ushort.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(run.Material));
            run.First = _triangles;
            _runs.Add(run);
            _triangles += run.MeshCount / 3;
            _points = null;
            _materials = null;
        }

        /// <summary>
        /// Adds triangles placed by a transform (12 numbers: where the mesh's X, Y and Z axes go, then its origin), as a placed copy is
        /// (each copy its own owner: one tree of a row burns, the next may not).
        /// </summary>
        public void AddPlaced(float[] positions, uint[] indices, int first, int count, int material, float[] placement, int owner = 0)
        {
            double det = placement[0] * (placement[4] * placement[8] - placement[5] * placement[7])
                         - placement[3] * (placement[1] * placement[8] - placement[2] * placement[7])
                         + placement[6] * (placement[1] * placement[5] - placement[2] * placement[4]);
            Put(new Run
            {
                Owner = owner, Material = material, Positions = positions, Indices = indices, MeshFirst = first, MeshCount = count,
                Scale = (float)Math.Pow(Math.Abs(det), 1.0 / 3), Placement = placement,
            });
        }

        void LaidOut(out float[] points, out ushort[] materials)
        {
            if (_points == null)
            {
                var p = new float[9 * _triangles];
                var m = new ushort[_triangles];
                Parallel.For(0, _runs.Count, Threads, i =>
                {
                    var run = _runs[i];
                    var place = run.Placement;
                    int o = 9 * run.First;
                    for (int t = 0; t < run.MeshCount / 3; ++t)
                    {
                        m[run.First + t] = (ushort)run.Material;
                        for (int k = 0; k < 3; ++k, o += 3)
                        {
                            int v = (int)run.Indices[run.MeshFirst + 3 * t + k] * 3;
                            float x = run.Positions[v], y = run.Positions[v + 1], z = run.Positions[v + 2];
                            if (place == null)
                            {
                                p[o] = x;
                                p[o + 1] = y;
                                p[o + 2] = z;
                                continue;
                            }
                            p[o] = place[0] * x + place[3] * y + place[6] * z + place[9];
                            p[o + 1] = place[1] * x + place[4] * y + place[7] * z + place[10];
                            p[o + 2] = place[2] * x + place[5] * y + place[8] * z + place[11];
                        }
                    }
                });
                _points = p;
                _materials = m;
            }
            points = _points;
            materials = _materials;
        }

        /// <summary>The box round what was added, scene metres (min x, y, z, max x, y, z); all zero with nothing added.</summary>
        public double[] Bounds()
        {
            if (_triangles == 0)
                return new double[6];
            LaidOut(out float[] p, out _);
            var b = new double[] { double.MaxValue, double.MaxValue, double.MaxValue, double.MinValue, double.MinValue, double.MinValue };
            for (int i = 0; i < p.Length; i += 3)
                for (int k = 0; k < 3; ++k)
                {
                    b[k] = Math.Min(b[k], p[i + k]);
                    b[3 + k] = Math.Max(b[3 + k], p[i + k]);
                }
            return b;
        }

        /// <summary>
        /// Cuts what was added into a grid over a box (scene metres; cells of the given size). Triangles outside the box are left out.
        /// The grid is settled (sky worked out, blocks all one thing kept as nothing).
        /// </summary>
        public CellGrid Cut(CellMaterials materials, double x0, double y0, double z0, double x1, double y1, double z1, double size = 1)
        {
            int nx = (int)Math.Ceiling((x1 - x0) / size), ny = (int)Math.Ceiling((y1 - y0) / size), nz = (int)Math.Ceiling((z1 - z0) / size);
            var grid = new CellGrid(materials, x0, y0, z0, Math.Max(1, nx), Math.Max(1, ny), Math.Max(1, nz), size);
            int water = materials.IndexOf("water");
            LaidOut(out float[] p, out ushort[] m);

            // Ground and water: the lowest surface over each column's middle, and what it is.
            var lowest = new float[grid.Nx * grid.Ny];
            var lowestIs = new int[grid.Nx * grid.Ny];
            var waterTop = new float[grid.Nx * grid.Ny];
            for (int i = 0; i < lowest.Length; ++i)
            {
                lowest[i] = float.MaxValue;
                lowestIs[i] = -1;
                waterTop[i] = float.MinValue;
            }
            Lines(grid, p, m, 2, 1, (u, v, sample, t, material, triangle) =>
            {
                // Vertical lines through the middle of each column only (sample 0 of a 1 × 1 set).
                int c = v * grid.Nx + u;
                if (material == water)
                {
                    if (t > waterTop[c])
                        waterTop[c] = (float)t;
                    return;
                }
                if (material == 0 || !FacesUp(p, triangle))
                    return;
                if (t < lowest[c])
                {
                    lowest[c] = (float)t;
                    lowestIs[c] = material;
                }
            });
            for (int y = 0; y < grid.Ny; ++y)
                for (int x = 0; x < grid.Nx; ++x)
                {
                    int c = y * grid.Nx + x;
                    double ground = lowest[c] == float.MaxValue ? double.NegativeInfinity : lowest[c];
                    for (int z = 0; z < grid.Nz; ++z)
                    {
                        grid.Middle(x, y, z, out _, out _, out double pz);
                        if (pz < ground)
                            grid.SetFill(x, y, z, grid.Ground);
                        else if (water >= 0 && pz < waterTop[c])
                            grid.SetFill(x, y, z, water);
                        else
                            break;
                    }
                }

            // Faces: along each axis, Samples² lines through each face between two cells' middles. Per face: which lines are closed
            // (a bit each), and the two materials that closed the most of them (the first of them closes the rest of the face).
            int s = Math.Max(1, Math.Min(7, Samples | 1));
            ulong middle = 1UL << (s / 2 * s + s / 2);
            long cells = (long)grid.Nx * grid.Ny * grid.Nz;
            var mask = new ulong[cells];
            var first = new ushort[cells];
            var firstCount = new byte[cells];
            var second = new ushort[cells];
            var secondCount = new byte[cells];
            for (int axis = 0; axis < 3; ++axis)
            {
                Array.Clear(mask, 0, mask.Length);
                Array.Clear(firstCount, 0, firstCount.Length);
                Array.Clear(secondCount, 0, secondCount.Length);
                int n = axis == 0 ? grid.Nx : axis == 1 ? grid.Ny : grid.Nz;
                Lines(grid, p, m, axis, s, (u, v, sample, t, material, triangle) =>
                {
                    if (material == 0 || material == water)
                        return;
                    // The face between cell i and i + 1 is met by lines between their middles: i + .5 .. i + 1.5 (in cells).
                    int i = (int)Math.Floor((t - Origin(grid, axis)) / grid.Size - .5);
                    if (i < 0 || i >= n - 1)
                        return;
                    Cell(axis, i, u, v, out int x, out int y, out int z);
                    long c = ((long)z * grid.Ny + y) * grid.Nx + x;
                    ulong bit = 1UL << sample;
                    if ((mask[c] & bit) != 0)
                        return;
                    mask[c] |= bit;
                    var mat = (ushort)material;
                    if (firstCount[c] == 0 || first[c] == mat)
                    {
                        first[c] = mat;
                        ++firstCount[c];
                    }
                    else if (secondCount[c] == 0 || second[c] == mat)
                    {
                        second[c] = mat;
                        if (++secondCount[c] > firstCount[c])
                        {
                            (first[c], second[c]) = (second[c], first[c]);
                            (firstCount[c], secondCount[c]) = (secondCount[c], firstCount[c]);
                        }
                    }
                });
                var face = (CellFace)axis;
                for (long c = 0; c < cells; ++c)
                {
                    if (mask[c] == 0)
                        continue;
                    int x = (int)(c % grid.Nx), y = (int)(c / grid.Nx % grid.Ny), z = (int)(c / ((long)grid.Nx * grid.Ny));
                    // A wall running across the grid at a slant (a house turned on its plot, leaning a little) crosses only some of a
                    // face's lines though it shuts it; but it always crosses the line between the two cells' middles, since the middles
                    // are on its two sides. So a face whose middle line is shut is all wall. A doorway a metre wide or more leaves the
                    // middle line of at least one of its faces open; there the face is as open as its lines say.
                    double shut = Bits(mask[c]) / (double)(s * s);
                    double open = (mask[c] & middle) != 0 ? 0 : 1 - shut;
                    grid.SetFace(x, y, z, face, open, first[c]);
                }
            }
            grid.Settle();
            return grid;
        }

        /// <summary>
        /// The surface rain falls on over a grid cut from the same triangles (CellWater): over each column's middle, the highest
        /// surface facing up (more than a little: not a wall's top edge seen side on) and what it is, but for what air goes through (a
        /// tree's crown, a hedge: RainThrough; rain drips through to the ground under it); the sea, a river where water is the highest.
        /// Call after Cut.
        /// </summary>
        public CellSurface CutSurface(CellGrid grid)
        {
            LaidOut(out float[] p, out ushort[] m);
            int water = grid.Materials.IndexOf("water");
            var table = grid.Materials;
            var through = new bool[table.Count];
            for (int i = 0; i < table.Count; ++i)
                through[i] = table[i][CellProperty.PassesAir] >= RainThrough;
            var surface = new CellSurface(grid.Nx, grid.Ny);
            int n = grid.Nx * grid.Ny;
            // The highest of what rain does not go through, and of what it does (a crown, a hedge: what is under it is rained on).
            var top = new float[n];
            var topIs = new ushort[n];
            var leaves = new float[n];
            var leavesAre = new ushort[n];
            var waterTop = new float[n];
            for (int i = 0; i < n; ++i)
                top[i] = leaves[i] = waterTop[i] = float.MinValue;
            Lines(grid, p, m, 2, 1, (u, v, sample, t, material, triangle) =>
            {
                int c = v * grid.Nx + u;
                if (material == water)
                {
                    if (t > waterTop[c])
                        waterTop[c] = (float)t;
                    return;
                }
                if (material == 0 || material >= through.Length)
                    return;
                bool sieve = through[material];
                if (t <= (sieve ? leaves[c] : top[c]) || !Level(p, triangle))
                    return;
                if (sieve)
                {
                    leaves[c] = (float)t;
                    leavesAre[c] = (ushort)material;
                }
                else
                {
                    top[c] = (float)t;
                    topIs[c] = (ushort)material;
                }
            });
            for (int c = 0; c < n; ++c)
            {
                // Only what rain goes through over a column (a bush on nothing cut): that, as it is all there is.
                if (top[c] == float.MinValue && leaves[c] > float.MinValue)
                {
                    top[c] = leaves[c];
                    topIs[c] = leavesAre[c];
                }
                bool sea = waterTop[c] > float.MinValue && waterTop[c] >= top[c];
                surface.Height[c] = sea ? waterTop[c] : top[c] > float.MinValue ? top[c] : float.NaN;
                surface.Material[c] = sea ? (ushort)water : topIs[c];
                surface.Sea[c] = sea;
            }
            return surface;
        }

        /// <summary>
        /// How much air a material lets through for rain to go through it too (CutSurface): a crown, a hedge, a tuft of dry grass (half
        /// and more); not a cloth awning (a fifth), which keeps the rain off what is under it.
        /// </summary>
        public const double RainThrough = .5;

        // A triangle facing up more than a little (a quarter of its normal up: a roof as steep as 75 degrees still sheds rain onto
        // what is under its eaves, not a wall).
        static bool Level(float[] p, int t)
        {
            int o = 9 * t;
            double ax = p[o + 3] - p[o], ay = p[o + 4] - p[o + 1], az = p[o + 5] - p[o + 2], bx = p[o + 6] - p[o], by = p[o + 7] - p[o + 1], bz = p[o + 8] - p[o + 2];
            double nx = ay * bz - az * by, ny = az * bx - ax * bz, nz = ax * by - ay * bx;
            return nz > .25 * Math.Sqrt(nx * nx + ny * ny + nz * nz);
        }

        /// <summary>
        /// Metres of stuff behind a square metre of an open sheet of a material (a leaf card, a plane drawn one side only): its weight is
        /// this much of its material's density.
        /// </summary>
        public double Sheet = .005;
        /// <summary>
        /// How deep a fire burns into a thick piece from its surface while it burns there (metres; wood chars about this far in the time
        /// it burns, CellFireOptions.WoodMinutes): a board thinner than twice this burns whole, a beam or a slab drawn solid only this
        /// far in from each side (the core of a heavy timber is left charred).
        /// </summary>
        public double Depth = .02;
        /// <summary>Parts lighter than this are left out (a nail's worth).</summary>
        public double LeastKilograms = .05;
        /// <summary>A triangle is shared among the cells it crosses in pieces no longer than this (metres).</summary>
        public double Piece = .5;

        /// <summary>
        /// The parts what burns was cut into (Docs/WorldPhysics_Plan_20261210.md 7.1), over a grid cut from the same triangles: the
        /// pieces of one owner's triangles of one material that stand between the same two cells are one part. Every piece of surface
        /// lies between two cells' middles along the way it faces, so a wall, a roof, a floor, a table's top each stands between the two
        /// cells it parts, feeling both and heating both burning (a piece by the grid's edge is in its own cell only). How much a part
        /// weighs: a closed shape (a board, a door) weighs its volume of its material, shared among its parts by their surface, but of a
        /// thick one (a beam, a slab, a barrel drawn solid) only what is within Depth of its surface counts; an open one (leaf cards, a
        /// sheet drawn one side) and anything air goes through (a crown, a hedge, a sack) a thin sheet (Sheet). A face shut by what burns opens when the
        /// part of that material nearest it burns through (its Closes); a roof or a floor of what does not burn resting on parts that
        /// do falls in when they all have (rests). The same triangles give the same parts in the same order (ids).
        /// </summary>
        public List<CellPart> CutParts(CellGrid grid, List<CellRest> rests = null)
        {
            var table = grid.Materials;
            LaidOut(out float[] p, out _);
            var burns = new bool[table.Count];
            var density = new double[table.Count];
            var porous = new bool[table.Count];
            for (int i = 0; i < table.Count; ++i)
            {
                burns[i] = table[i].Parts;
                density[i] = table[i][CellProperty.Density];
                porous[i] = table[i][CellProperty.PassesAir] > 0;
            }
            int[] n = { grid.Nx, grid.Ny, grid.Nz };
            double[] origin = { grid.X0, grid.Y0, grid.Z0 };
            var burning = _runs.Where(q => q.MeshCount >= 3 && burns[q.Material]).ToList();
            // How much there is behind each mesh's surface, each mesh once (one placed many times is one; as the first of them is made of).
            var shapes = burning.GroupBy(q => (q.Positions, q.MeshFirst, q.MeshCount)).Select(g => g.First()).OrderByDescending(q => q.MeshCount).ToList();
            var behind = new double[shapes.Count];
            // What air goes through (a tree's crown, a hedge, a sack's cloth) is no solid even drawn as a closed shape: a sheet over it.
            Parallel.For(0, shapes.Count, Threads, i => behind[i] = porous[shapes[i].Material] ? Sheet
                : Math.Min(Depth, shapes[i].Thick > 0 ? shapes[i].Thick : StuffPerArea(shapes[i].Positions, shapes[i].Indices, shapes[i].MeshFirst, shapes[i].MeshCount, Sheet)));
            var perArea = new Dictionary<(float[], int, int), double>();
            for (int i = 0; i < shapes.Count; ++i)
                perArea[(shapes[i].Positions, shapes[i].MeshFirst, shapes[i].MeshCount)] = behind[i];
            // One owner's triangles of one material pile up apart from any other's: each such heap on its own, its runs in order.
            var owned = burning.GroupBy(q => (q.Owner, q.Material)).Select(g => g.ToList()).ToList();
            var piles = new Dictionary<(int Owner, int Material, int Axis, long Cell), Piled>[owned.Count];
            Parallel.For(0, owned.Count, Threads, g =>
            {
                var pieces = piles[g] = new Dictionary<(int Owner, int Material, int Axis, long Cell), Piled>();
                foreach (var run in owned[g])
                    Pile(grid, p, run, perArea[(run.Positions, run.MeshFirst, run.MeshCount)] * run.Scale * density[run.Material], burns, n, origin, pieces);
            });

            // In the order of their cells, then which way they face, what they are, whose: the same each time.
            var parts = new List<CellPart>();
            foreach (var pair in piles.SelectMany(q => q).Where(q => q.Value.Kilograms >= LeastKilograms)
                         .OrderBy(q => q.Key.Cell).ThenBy(q => q.Key.Axis).ThenBy(q => q.Key.Material).ThenBy(q => q.Key.Owner))
            {
                long c = pair.Key.Cell;
                int x = (int)(c % grid.Nx), y = (int)(c / grid.Nx % grid.Ny), z = (int)(c / ((long)grid.Nx * grid.Ny));
                var pile = pair.Value;
                var part = new CellPart
                {
                    Id = parts.Count, Owner = pair.Key.Owner, X = x, Y = y, Z = z, Material = pair.Key.Material, Kilograms = pile.Kilograms,
                    Mx = (float)(pile.X / pile.Area), My = (float)(pile.Y / pile.Area), Mz = (float)(pile.Z / pile.Area),
                    Name = pair.Key.Owner + "." + table[pair.Key.Material].Id,
                };
                if (pair.Key.Axis >= 0)
                {
                    part.Across = true;
                    part.X2 = x + (pair.Key.Axis == 0 ? 1 : 0);
                    part.Y2 = y + (pair.Key.Axis == 1 ? 1 : 0);
                    part.Z2 = z + (pair.Key.Axis == 2 ? 1 : 0);
                }
                // The weather reaches what has open sky over either side: a roof or the ground's grass all of it, a wall's outside a third.
                bool sky = grid.SkyOver(x, y, z) || part.Across && grid.SkyOver(part.X2, part.Y2, part.Z2);
                part.Exposed = !sky ? 0 : pair.Key.Axis == 2 || !part.Across ? 1 : .3;
                parts.Add(part);
            }

            // Which part shuts each face shut by what burns; which roofs rest on what burns.
            var byFace = new Dictionary<(long, int), List<CellPart>>();
            var byCell = new Dictionary<long, List<CellPart>>();
            long Key(int x, int y, int z) => ((long)z * grid.Ny + y) * grid.Nx + x;
            void Index<T>(Dictionary<T, List<CellPart>> map, T key, CellPart part)
            {
                if (!map.TryGetValue(key, out var list))
                    map[key] = list = new List<CellPart>();
                list.Add(part);
            }
            foreach (var part in parts)
            {
                Index(byCell, Key(part.X, part.Y, part.Z), part);
                if (part.Across)
                {
                    Index(byCell, Key(part.X2, part.Y2, part.Z2), part);
                    Index(byFace, (Key(part.X, part.Y, part.Z), part.X2 > part.X ? 0 : part.Y2 > part.Y ? 1 : 2), part);
                }
            }
            // Each block on its own, what it finds kept in order.
            var kept = Enumerable.Range(0, grid.Blocks).Where(b => grid.KindOf(b) == CellBlockKind.Kept).ToArray();
            var closed = new List<(CellPart Part, (int, int, int, CellFace) Face)>[kept.Length];
            var resting = new List<CellRest>[kept.Length];
            Parallel.For(0, kept.Length, Threads, k =>
            {
                var shutBy = closed[k] = new List<(CellPart, (int, int, int, CellFace))>();
                var restsHere = resting[k] = new List<CellRest>();
                grid.BlockCorner(kept[k], out int bx, out int by, out int bz);
                for (int z = bz; z < Math.Min(grid.Nz, bz + CellGrid.B); ++z)
                    for (int y = by; y < Math.Min(grid.Ny, by + CellGrid.B); ++y)
                        for (int x = bx; x < Math.Min(grid.Nx, bx + CellGrid.B); ++x)
                            for (int f = 0; f < 3; ++f)
                            {
                                double open = grid.OpenOf(x, y, z, (CellFace)f, out ushort wall);
                                if (open >= 1 || wall == 0)
                                    continue;
                                int ex = x + (f == 0 ? 1 : 0), ey = y + (f == 1 ? 1 : 0), ez = z + (f == 2 ? 1 : 0);
                                long here = Key(x, y, z);
                                if (burns[wall])
                                {
                                    CellPart shuts = null;
                                    if (byFace.TryGetValue((here, f), out var on))
                                        shuts = on.Where(q => q.Material == wall).OrderByDescending(q => q.Kilograms).ThenBy(q => q.Id).FirstOrDefault();
                                    if (shuts == null)
                                    {
                                        // The part of that material nearest the face's middle, of those in the two cells (within a metre and a half).
                                        double fx = grid.X0 + (x + (f == 0 ? 1 : .5)) * grid.Size, fy = grid.Y0 + (y + (f == 1 ? 1 : .5)) * grid.Size, fz = grid.Z0 + (z + (f == 2 ? 1 : .5)) * grid.Size;
                                        double best = 1.5 * 1.5;
                                        foreach (long c in new[] { here, Key(ex, ey, ez) })
                                            if (byCell.TryGetValue(c, out var near))
                                                foreach (var q in near)
                                                {
                                                    if (q.Material != wall)
                                                        continue;
                                                    double d = (q.Mx - fx) * (q.Mx - fx) + (q.My - fy) * (q.My - fy) + (q.Mz - fz) * (q.Mz - fz);
                                                    if (d < best || d == best && shuts != null && q.Id < shuts.Id)
                                                    {
                                                        best = d;
                                                        shuts = q;
                                                    }
                                                }
                                    }
                                    if (shuts != null)
                                        shutBy.Add((shuts, (x, y, z, (CellFace)f)));
                                }
                                else if (rests != null && open < .5 && Rests(grid, f, x, y, z, ex, ey, ez, byCell, Key, burns) is int[] on)
                                    restsHere.Add(new CellRest { X = x, Y = y, Z = z, Face = (CellFace)f, On = on });
                            }
            });
            for (int k = 0; k < kept.Length; ++k)
            {
                foreach (var (part, face) in closed[k])
                    part.Closes.Add(face);
                rests?.AddRange(resting[k]);
            }
            return parts;
        }

        // A run's triangles shared out among the cells, by which two they stand between (CutParts).
        void Pile(CellGrid grid, float[] p, Run run, double kgPerArea, bool[] burns, int[] n, double[] origin,
            Dictionary<(int Owner, int Material, int Axis, long Cell), Piled> pieces)
        {
            var c = new double[3];
            var cell = new int[3];
            for (int t = run.First; t < run.First + run.MeshCount / 3; ++t)
            {
                int o = 9 * t;
                double ax = p[o], ay = p[o + 1], az = p[o + 2];
                double ux = p[o + 3] - ax, uy = p[o + 4] - ay, uz = p[o + 5] - az;
                double vx = p[o + 6] - ax, vy = p[o + 7] - ay, vz = p[o + 8] - az;
                double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
                double area = .5 * Math.Sqrt(nx * nx + ny * ny + nz * nz);
                if (area < 1e-9)
                    continue;
                int axis = Math.Abs(nx) >= Math.Abs(ny) && Math.Abs(nx) >= Math.Abs(nz) ? 0 : Math.Abs(ny) >= Math.Abs(nz) ? 1 : 2;
                double longest = Math.Sqrt(Math.Max(ux * ux + uy * uy + uz * uz, Math.Max(vx * vx + vy * vy + vz * vz,
                    (vx - ux) * (vx - ux) + (vy - uy) * (vy - uy) + (vz - uz) * (vz - uz))));
                int k = Math.Max(1, Math.Min(24, (int)Math.Ceiling(longest / Piece)));
                double small = area / (k * k);
                for (int i = 0; i < k; ++i)
                    for (int j = 0; i + j < k; ++j)
                    {
                        // The piece pointing up, and (but along the far edge) the one pointing down beside it.
                        for (int down = 0; down < 2; ++down)
                        {
                            if (down == 1 && i + j > k - 2)
                                continue;
                            double a = (i + (down == 0 ? 1.0 / 3 : 2.0 / 3)) / k, b = (j + (down == 0 ? 1.0 / 3 : 2.0 / 3)) / k;
                            double cx = ax + ux * a + vx * b, cy = ay + uy * a + vy * b, cz = az + uz * a + vz * b;
                            if (!grid.CellAt(cx, cy, cz, out int x, out int y, out int z))
                                continue;
                            c[0] = cx;
                            c[1] = cy;
                            c[2] = cz;
                            cell[0] = x;
                            cell[1] = y;
                            cell[2] = z;
                            double frac = (c[axis] - origin[axis]) / grid.Size - cell[axis];
                            int lower = frac >= .5 ? cell[axis] : cell[axis] - 1;
                            int across = axis;
                            if (lower < 0 || lower + 1 >= n[axis])
                                across = -1;
                            else
                            {
                                // Against a face shut by what does not burn (a beam's end in a stone wall, a rug on a slab), it is on its own
                                // side of it, feeling only that: a fire beyond a wall reaches it through the wall, as heat.
                                int fx = axis == 0 ? lower : x, fy = axis == 1 ? lower : y, fz = axis == 2 ? lower : z;
                                if (grid.OpenOf(fx, fy, fz, (CellFace)axis, out ushort wall) < .5 && wall != 0 && !burns[wall])
                                    across = -1;
                                else
                                    cell[axis] = lower;
                            }
                            long key = ((long)cell[2] * grid.Ny + cell[1]) * grid.Nx + cell[0];
                            var id = (run.Owner, run.Material, across, key);
                            if (!pieces.TryGetValue(id, out var pile))
                                pieces[id] = pile = new Piled();
                            pile.Kilograms += small * kgPerArea;
                            pile.Area += small;
                            pile.X += cx * small;
                            pile.Y += cy * small;
                            pile.Z += cz * small;
                        }
                    }
            }
        }

        /// <summary>Metres from a face's middle, along the ground, within which what burns holds it up (a rafter beside a tile, a sill under a panel).</summary>
        public double Holds = 1.2;

        // What a face shut by what does not burn rests on, if it rests on what burns (null: it does not, or it is held up otherwise):
        // - a roof or a floor (an upper face): on what burns just under it, in the upper half of the cells under it and beside those
        //   (the rafters under the tiles, the joists under a slab; not the furniture of the room below);
        // - a steep roof or a panel (a face standing up): when nothing holds it up from below (not the same standing under it, not
        //   the ground, not a floor of what does not burn), on what burns beside it or just under it (a steep roof's rafters, the
        //   frame round a plaster panel, a window's frame).
        // Within Holds of the face's middle along the ground, two kilograms of it at least.
        int[] Rests(CellGrid grid, int f, int x, int y, int z, int ex, int ey, int ez, Dictionary<long, List<CellPart>> byCell, Func<int, int, int, long> key, bool[] burns)
        {
            double fx = grid.X0 + (x + (f == 0 ? 1 : .5)) * grid.Size, fy = grid.Y0 + (y + (f == 1 ? 1 : .5)) * grid.Size;
            bool Stone(int cx, int cy, int cz, CellFace face) =>
                !grid.Inside(cx, cy, cz) || grid.OpenOf(cx, cy, cz, face, out ushort w) < .5 && w != 0 && !burns[w];
            bool Filled(int cx, int cy, int cz) => !grid.Inside(cx, cy, cz) || grid.FillOf(cx, cy, cz) != 0;
            var cells = new List<(int X, int Y, int Z)>();
            double least;
            if (f == 2)
            {
                if (Filled(x, y, z))
                    return null;
                for (int dy = -1; dy <= 1; ++dy)
                    for (int dx = -1; dx <= 1; ++dx)
                        cells.Add((x + dx, y + dy, z));
                least = grid.Z0 + (z + .5) * grid.Size;
            }
            else
            {
                if (z == 0 || Stone(x, y, z - 1, (CellFace)f) || Filled(x, y, z - 1) || Filled(ex, ey, ez - 1) ||
                    Stone(x, y, z - 1, CellFace.Up) || Stone(ex, ey, ez - 1, CellFace.Up))
                    return null;
                cells.Add((x, y, z));
                cells.Add((ex, ey, ez));
                cells.Add((x, y, z - 1));
                cells.Add((ex, ey, ez - 1));
                least = double.NegativeInfinity;
            }
            var on = new List<CellPart>();
            foreach (var (cx, cy, cz) in cells)
                if (grid.Inside(cx, cy, cz) && byCell.TryGetValue(key(cx, cy, cz), out var those))
                    foreach (var q in those)
                        if (q.Kilograms >= .5 && q.Mz >= least && (q.Mx - fx) * (q.Mx - fx) + (q.My - fy) * (q.My - fy) <= Holds * Holds)
                            on.Add(q);
            return on.Sum(q => q.Kilograms) >= 2 ? on.Select(q => q.Id).Distinct().OrderBy(i => i).ToArray() : null;
        }

        // A point to the millimetre, in an order.
        readonly struct PointKey : IComparable<PointKey>
        {
            readonly int _x, _y, _z;

            public PointKey(int x, int y, int z)
            {
                _x = x;
                _y = y;
                _z = z;
            }

            public int CompareTo(PointKey o) => _x != o._x ? _x.CompareTo(o._x) : _y != o._y ? _y.CompareTo(o._y) : _z.CompareTo(o._z);
        }

        sealed class Piled
        {
            public double Kilograms, Area, X, Y, Z;
        }

        /// <summary>
        /// Metres of stuff behind a square metre of a mesh's surface: a closed shape (every edge shared by two of its triangles, but for
        /// a few) its volume over its surface; else an open sheet.
        /// </summary>
        static double StuffPerArea(float[] positions, uint[] indices, int first, int count, double sheet)
        {
            // Which of its vertices are one point (to the millimetre): by sorting them.
            uint low = uint.MaxValue, high = 0;
            for (int t = first; t < first + count / 3 * 3; ++t)
            {
                low = Math.Min(low, indices[t]);
                high = Math.Max(high, indices[t]);
            }
            int vertices = (int)(high - low) + 1;
            var keys = new PointKey[vertices];
            var order = new int[vertices];
            for (int i = 0; i < vertices; ++i)
            {
                int v = ((int)low + i) * 3;
                keys[i] = new PointKey((int)Math.Round(positions[v] * 1000), (int)Math.Round(positions[v + 1] * 1000), (int)Math.Round(positions[v + 2] * 1000));
                order[i] = i;
            }
            Array.Sort(keys, order);
            var ids = new int[vertices];
            for (int i = 1, id = 0; i < vertices; ++i)
                ids[order[i]] = keys[i].CompareTo(keys[i - 1]) == 0 ? id : ++id;
            // Its edges, as pairs of those points, sorted: how many triangles share each.
            var edges = new long[count / 3 * 3];
            long Edge(uint i, uint j)
            {
                int a = ids[i - low], b = ids[j - low];
                return a < b ? (long)a << 32 | (uint)b : (long)b << 32 | (uint)a;
            }
            int e = 0;
            double volume = 0, area = 0;
            int o = (int)indices[first] * 3;
            double ox = positions[o], oy = positions[o + 1], oz = positions[o + 2];
            for (int t = first; t + 2 < first + count; t += 3)
            {
                int a = (int)indices[t] * 3, b = (int)indices[t + 1] * 3, c = (int)indices[t + 2] * 3;
                double ax = positions[a] - ox, ay = positions[a + 1] - oy, az = positions[a + 2] - oz;
                double bx = positions[b] - ox, by = positions[b + 1] - oy, bz = positions[b + 2] - oz;
                double cx = positions[c] - ox, cy = positions[c + 1] - oy, cz = positions[c + 2] - oz;
                volume += (ax * (by * cz - bz * cy) - ay * (bx * cz - bz * cx) + az * (bx * cy - by * cx)) / 6;
                double ux = bx - ax, uy = by - ay, uz = bz - az, vx = cx - ax, vy = cy - ay, vz = cz - az;
                area += .5 * Math.Sqrt((uy * vz - uz * vy) * (uy * vz - uz * vy) + (uz * vx - ux * vz) * (uz * vx - ux * vz) + (ux * vy - uy * vx) * (ux * vy - uy * vx));
                edges[e++] = Edge(indices[t], indices[t + 1]);
                edges[e++] = Edge(indices[t + 1], indices[t + 2]);
                edges[e++] = Edge(indices[t + 2], indices[t]);
            }
            if (area < 1e-9 || edges.Length == 0)
                return sheet;
            Array.Sort(edges);
            int open = 0, different = 0;
            for (int i = 0, j; i < edges.Length; i = j)
            {
                for (j = i + 1; j < edges.Length && edges[j] == edges[i]; ++j)
                {
                }
                ++different;
                open += (j - i) % 2;
            }
            return open <= .02 * different ? Math.Max(sheet, Math.Min(.5, Math.Abs(volume) / area)) : sheet;
        }

        static double Origin(CellGrid grid, int axis) => axis == 0 ? grid.X0 : axis == 1 ? grid.Y0 : grid.Z0;

        /// <summary>A cell from its place along an axis and across it (u, v: the other two axes in order X, Y, Z).</summary>
        static void Cell(int axis, int i, int u, int v, out int x, out int y, out int z)
        {
            x = axis == 0 ? i : u;
            y = axis == 0 ? u : axis == 1 ? i : v;
            z = axis == 2 ? i : v;
        }

        /// <summary>Whether a triangle faces up (its winding, counter-clockwise seen from where it faces).</summary>
        static bool FacesUp(float[] p, int t)
        {
            int o = 9 * t;
            double ax = p[o + 3] - p[o], ay = p[o + 4] - p[o + 1], bx = p[o + 6] - p[o], by = p[o + 7] - p[o + 1];
            return ax * by - ay * bx > 0;
        }

        static int Bits(ulong value)
        {
            int n = 0;
            for (; value != 0; value &= value - 1)
                ++n;
            return n;
        }

        /// <summary>
        /// Runs lines along an axis, samples × samples of them over each cell's cross-section, and says each place one meets a
        /// triangle: the cross-section's cell (u, v: the other two axes in order X, Y, Z), which sample, where along the axis (scene
        /// metres) and the triangle's material. Triangles are binned by the lines they may cross; bins are worked in parallel, and
        /// what each row of cells (v) met is said in order, rows on many threads (met writes only of its own row's cells), so the result is
        /// the same each time.
        /// </summary>
        void Lines(CellGrid grid, float[] p, ushort[] m, int axis, int samples, Action<int, int, int, double, int, int> met)
        {
            int ua = axis == 0 ? 1 : 0, va = axis == 2 ? 1 : 2;
            int nu = ua == 0 ? grid.Nx : grid.Ny, nv = va == 1 ? grid.Ny : grid.Nz;
            double u0 = Origin(grid, ua), v0 = Origin(grid, va), size = grid.Size;
            int lu = nu * samples, lv = nv * samples;
            double step = size / samples;
            // The triangles by rows of lines (v), each row's in order: counted in stretches of the triangles, then put in their places.
            int count = m.Length, stretch = Math.Max(1 << 16, count / 64 + 1), stretches = (count + stretch - 1) / stretch;
            void Rows(int t, out int r0, out int r1)
            {
                int o = 9 * t;
                double minV = Math.Min(p[o + va], Math.Min(p[o + 3 + va], p[o + 6 + va])), maxV = Math.Max(p[o + va], Math.Max(p[o + 3 + va], p[o + 6 + va]));
                r0 = Math.Max(0, (int)Math.Ceiling((minV - v0) / step - .5));
                r1 = Math.Min(lv - 1, (int)Math.Floor((maxV - v0) / step - .5));
            }
            var next = new int[stretches][];
            Parallel.For(0, stretches, Threads, q =>
            {
                var rows = next[q] = new int[lv];
                int end = Math.Min(count, (q + 1) * stretch);
                for (int t = q * stretch; t < end; ++t)
                {
                    Rows(t, out int r0, out int r1);
                    for (int r = r0; r <= r1; ++r)
                        ++rows[r];
                }
            });
            var first = new int[lv + 1];
            int placed = 0;
            for (int r = 0; r < lv; ++r)
            {
                first[r] = placed;
                for (int q = 0; q < stretches; ++q)
                {
                    int here = next[q][r];
                    next[q][r] = placed;
                    placed += here;
                }
            }
            first[lv] = placed;
            var binned = new int[placed];
            Parallel.For(0, stretches, Threads, q =>
            {
                var at = next[q];
                int end = Math.Min(count, (q + 1) * stretch);
                for (int t = q * stretch; t < end; ++t)
                {
                    Rows(t, out int r0, out int r1);
                    for (int r = r0; r <= r1; ++r)
                        binned[at[r]++] = t;
                }
            });
            // A row of cells (v) at a time, its rows of lines in order: met writes only of the cells of its v, so rows on many threads.
            Parallel.For(0, nv, Threads, v =>
            {
                for (int sv = 0; sv < samples; ++sv)
                {
                    int r = v * samples + sv;
                    double lineV = v0 + (r + .5) * step;
                    for (int k = first[r]; k < first[r + 1]; ++k)
                    {
                        int t = binned[k], o = 9 * t;
                        double au = p[o + ua], av = p[o + va], aa = p[o + axis];
                        double bu = p[o + 3 + ua], bv = p[o + 3 + va], ba = p[o + 3 + axis];
                        double cu = p[o + 6 + ua], cv = p[o + 6 + va], ca = p[o + 6 + axis];
                        double area = (bu - au) * (cv - av) - (bv - av) * (cu - au);
                        if (Math.Abs(area) < 1e-12)
                            continue;
                        double minU = Math.Min(au, Math.Min(bu, cu)), maxU = Math.Max(au, Math.Max(bu, cu));
                        int c0 = Math.Max(0, (int)Math.Ceiling((minU - u0) / step - .5)), c1 = Math.Min(lu - 1, (int)Math.Floor((maxU - u0) / step - .5));
                        for (int c = c0; c <= c1; ++c)
                        {
                            double lineU = u0 + (c + .5) * step;
                            double w0 = ((bu - lineU) * (cv - lineV) - (bv - lineV) * (cu - lineU)) / area;
                            double w1 = ((cu - lineU) * (av - lineV) - (cv - lineV) * (au - lineU)) / area;
                            double w2 = 1 - w0 - w1;
                            if (w0 < 0 || w1 < 0 || w2 < 0)
                                continue;
                            met(c / samples, v, sv * samples + c % samples, w0 * aa + w1 * ba + w2 * ca, m[t], t);
                        }
                    }
                }
            });
        }
    }
}
