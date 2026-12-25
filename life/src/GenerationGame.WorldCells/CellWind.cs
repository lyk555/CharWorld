using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace GenerationGame.WorldCells
{
    /// <summary>
    /// The wind in a town's cells (Docs/WorldPhysics_Plan_20261210.md 7.3): the town's wind, the way it blows and how fast, and in
    /// each cell which way and how fast it goes there.
    ///
    /// First (the first step, Shelter): out of doors, as much of it as gets to a cell looking upwind along the tops of what is built
    /// and grown (each column's highest cell with something over it): what stands higher than the cell shelters it, the more the
    /// higher it stands over the cell and the nearer it is (behind a wall five metres high the ground has half the wind twenty metres
    /// off, less nearer: Lee); under a roof, none. Then (the second step) that is made into a flow that goes round what is built: as
    /// much air into each cell as out, none through a wall or a shut door, with as little change as that takes (WindSolve). So the
    /// wind turns along a lane, goes faster round a corner and over a roof, comes down into the lee behind a house, and blows through
    /// a house between two open doors (none with only one). Worked out for the whole town once for each of the sixty-four ways the
    /// wind can come (the doors shut: Doors), a few hundred milliseconds; where this world's faces differ from that (a door open, a
    /// wall burnt through) a stretch round them (Tile, Margin) is worked out again, held to the town's flow at its edges. The same
    /// faces and way give the same flow to the last bit.
    /// </summary>
    public sealed class CellWind
    {
        /// <summary>Of how high something upwind stands over a cell, the metres behind it where the cell has half the wind (less nearer, more further).</summary>
        public const double Lee = 4;
        /// <summary>Metres upwind looked along.</summary>
        public const double Reach = 40;
        /// <summary>Columns round a column looked at for what stands there: where nothing does, the flow is the first step's.</summary>
        public const int Round = 8;
        /// <summary>Cells of air the flow is worked out in over the highest thing within Round (over that it is the first step's).</summary>
        public const int Over = 6;
        /// <summary>Columns a side of the stretches worked out again where faces differ, and the columns round one held to the town's flow.</summary>
        public const int Tile = 16, Margin = 8;
        /// <summary>The most of the town's wind a cell can have (round a corner, over a ridge).</summary>
        public const double Most = 2;
        /// <summary>The ways round the way it blows (degrees) the first guess looks upwind along: the wind comes down a lane across it.</summary>
        static readonly double[] Fan = { -60, -45, -30, -15, 0, 15, 30, 45, 60 };

        readonly CellGrid _grid;
        readonly Town _town;
        double _x = 1, _y, _speed;
        int _way = -1;
        readonly object _lock = new object();
        Field _field;
        long[] _changed = new long[0];
        int _version;

        // Each flow worked out has its own number (VersionAt).
        static int _made;

        sealed class WayFlow
        {
            public readonly int Id = System.Threading.Interlocked.Increment(ref _made);
            public int Way;
            public double Dx, Dy;
            public float[] Lambda;
            // The first guess (two a cell, x and y, in 127ths of the town's wind).
            public sbyte[] First;
            public int Rounds;
            public double Left, Seconds;
        }

        sealed class Patch
        {
            public readonly int Id = System.Threading.Interlocked.Increment(ref _made);
            public long Key;
            public WindCells Cells;
            public float[] Lambda;
            public sbyte[] First;
        }

        sealed class Field
        {
            public WayFlow Way;
            public Dictionary<int, Patch> Patches = new Dictionary<int, Patch>();
            public long[] Changed;
            public int Version;
        }

        /// <summary>
        /// The wind in a grid's cells, the doors given shut in the town's flow (a world's open ones are worked out where they are:
        /// Settle). Worlds of the same grid and doors share the town's flow for each way.
        /// </summary>
        public CellWind(CellGrid grid, IEnumerable<(int X, int Y, int Z, CellFace Face)> doors = null)
        {
            _grid = grid;
            _town = Town.For(grid, doors);
        }

        static readonly int[] Dx6 = { -1, 1, 0, 0, 0, 0 }, Dy6 = { 0, 0, -1, 1, 0, 0 }, Dz6 = { 0, 0, 0, 0, -1, 1 };

        /// <summary>Which of the sixty-four ways round a wind blowing along (x, y) is (east 0, counting toward north).</summary>
        public static int WayOf(double x, double y) =>
            Math.Abs(x) + Math.Abs(y) < 1e-12 ? 0 : (int)Math.Round(Math.Atan2(y, x) / (2 * Math.PI) * 64) & 63;

        /// <summary>The way the wind blows (level: x, y of the scene; any length), to the nearest of sixty-four, and how fast, metres a second.</summary>
        public void Set(double x, double y, double speed)
        {
            int way = WayOf(x, y);
            _speed = Math.Max(0, speed);
            if (way == _way)
                return;
            _way = way;
            double a = way / 64.0 * 2 * Math.PI;
            _x = Math.Cos(a);
            _y = Math.Sin(a);
        }

        /// <summary>Which of the sixty-four ways round it blows.</summary>
        public int Way => _way < 0 ? 0 : _way;

        /// <summary>Changes each time the flow in the cells does (a new way, a door, a wall): what is kept of it is looked at again.</summary>
        public int Version => _field?.Version ?? 0;

        /// <summary>
        /// Changes each time the flow over a column does (a new way; a door or a wall in its stretch): what is kept of it there (a
        /// block's) is looked at again. Each stretch of Tile columns has one.
        /// </summary>
        public int VersionAt(int x, int y)
        {
            var field = Current();
            if (field.Patches.Count > 0 && x >= 0 && y >= 0 && x < _grid.Nx && y < _grid.Ny
                && field.Patches.TryGetValue(y / Tile * ((_grid.Nx + Tile - 1) / Tile) + x / Tile, out var patch))
                return patch.Id;
            return field.Way.Id;
        }

        /// <summary>The way it blows (a unit vector, the scene's x and y) and how fast in the open, metres a second.</summary>
        public double X => _x;
        public double Y => _y;
        public double Speed => _speed;

        /// <summary>A column's lowest cell air goes through (over the water where it is sea).</summary>
        public int FloorOf(int x, int y) => _town.Floor[y * _grid.Nx + x];

        /// <summary>The first cell up a column with nothing over it.</summary>
        public int TopOf(int x, int y) => _town.Top[y * _grid.Nx + x];

        /// <summary>Starts working out the town's flow for a way it will blow (on a worker), so it is there when the wind turns.</summary>
        public void Prepare(int way) => _town.Prepare(way);

        /// <summary>
        /// The faces of a world (its heat's: a door open, a wall burnt) that are not as in the town's flow, each as its key times 256
        /// and how open it is (0..255), in order: what Settle is given.
        /// </summary>
        public long[] Changed(CellHeat heat)
        {
            var list = new List<long>();
            foreach (long key in _town.Doors)
            {
                var (x, y, z, face) = _town.Unkey(key);
                int open = (int)Math.Round(heat.OpenOf(x, y, z, face, out _) * 255);
                if (open > 0)
                    list.Add(key * 256 + open);
            }
            foreach (var pair in heat.ChangedFaces)
            {
                if (_town.Doors.Contains(pair.Key))
                    continue;
                var (x, y, z, face) = _town.Unkey(pair.Key);
                int open = (int)Math.Round(pair.Value * 255), was = (int)Math.Round(_grid.OpenOf(x, y, z, face, out _) * 255);
                if (open != was)
                    list.Add(pair.Key * 256 + open);
            }
            list.Sort();
            return list.ToArray();
        }

        /// <summary>
        /// Works out the flow for the way it blows and a world's faces (Changed): the town's for the way, if not yet, and the stretches
        /// round faces that differ from it. On the thread working out the world's step; read from then (Open, Flow).
        /// </summary>
        public void Settle(long[] changed)
        {
            changed = changed ?? new long[0];
            int way = Way;
            var flow = _town.WayFlowFor(way);
            Field was;
            lock (_lock)
                was = _field;
            var field = new Field { Way = flow, Changed = changed };
            // The faces by the stretches they are in (each face in its two cells' stretches), and the stretches round each.
            var dirty = new SortedSet<int>();
            int tx = (_grid.Nx + Tile - 1) / Tile;
            foreach (long packed in changed)
            {
                var (x, y, z, face) = _town.Unkey(packed / 256);
                dirty.Add(y / Tile * tx + x / Tile);
                int nx = x + (face == CellFace.East ? 1 : 0), ny = y + (face == CellFace.North ? 1 : 0);
                if (nx < _grid.Nx && ny < _grid.Ny)
                    dirty.Add(ny / Tile * tx + nx / Tile);
            }
            var cells = _town.BaseCells();
            foreach (int tile in dirty)
            {
                int x0 = tile % tx * Tile - Margin, y0 = tile / tx * Tile - Margin;
                int x1 = Math.Min(_grid.Nx, x0 + Tile + 2 * Margin), y1 = Math.Min(_grid.Ny, y0 + Tile + 2 * Margin);
                x0 = Math.Max(0, x0);
                y0 = Math.Max(0, y0);
                var mine = new Dictionary<long, int>();
                ulong key = 14695981039346656037UL ^ (ulong)way;
                foreach (long packed in changed)
                {
                    var (x, y, z, face) = _town.Unkey(packed / 256);
                    int nx = x + (face == CellFace.East ? 1 : 0), ny = y + (face == CellFace.North ? 1 : 0);
                    if (!(x >= x0 && x < x1 && y >= y0 && y < y1) && !(nx >= x0 && nx < x1 && ny >= y0 && ny < y1))
                        continue;
                    mine[packed / 256] = (int)(packed % 256);
                    key = (key ^ (ulong)packed) * 1099511628211UL;
                }
                if (was != null && was.Way == flow && was.Patches.TryGetValue(tile, out var kept) && kept.Key == (long)key)
                {
                    field.Patches[tile] = kept;
                    continue;
                }
                field.Patches[tile] = MakePatch(flow, cells, x0, y0, x1 - x0, y1 - y0, mine, (long)key);
            }
            bool same = was != null && was.Way == flow && was.Patches.Count == field.Patches.Count;
            if (same)
                foreach (var pair in field.Patches)
                    if (!was.Patches.TryGetValue(pair.Key, out var p) || p != pair.Value)
                    {
                        same = false;
                        break;
                    }
            lock (_lock)
            {
                if (same)
                {
                    _changed = changed;
                    return;
                }
                field.Version = ++_version;
                _field = field;
                _changed = changed;
            }
        }

        /// <summary>The town's flow for its way: the rounds the solve took, what was left over, seconds (for the tools).</summary>
        public (int Rounds, double Left, double Seconds, int Cells) Solved
        {
            get
            {
                var f = Current();
                return f == null ? (0, 0, 0, 0) : (f.Way.Rounds, f.Way.Left, f.Way.Seconds, _town.BaseCells().Count);
            }
        }

        // A stretch worked out again where this world's faces differ from the town's: its cells with those faces, held at its edges
        // to the town's flow.
        /// <summary>For the tools: the town's flows worked out (one a way) and the stretches worked out again round a world's faces, how many and milliseconds.</summary>
        public static long WaysSolved, WayTicks, PatchesSolved, PatchTicks;

        Patch MakePatch(WayFlow town, WindCells all, int x0, int y0, int nx, int ny, Dictionary<long, int> faces, long key)
        {
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                return MakePatchNow(town, all, x0, y0, nx, ny, faces, key);
            }
            finally
            {
                System.Threading.Interlocked.Increment(ref PatchesSolved);
                System.Threading.Interlocked.Add(ref PatchTicks, System.Diagnostics.Stopwatch.GetTimestamp() - started);
            }
        }

        Patch MakePatchNow(WayFlow town, WindCells all, int x0, int y0, int nx, int ny, Dictionary<long, int> faces, long key)
        {
            var cells = _town.Build(x0, y0, nx, ny, faces, all, town);
            var p = new Patch { Key = key, Cells = cells, Lambda = new float[cells.Count], First = new sbyte[2 * cells.Count] };
            for (int y = 0; y < ny; ++y)
                for (int x = 0; x < nx; ++x)
                {
                    int c = y * nx + x;
                    for (int z = cells.Lo[c]; z < cells.Hi[c]; ++z)
                    {
                        int i = cells.Start[c] + z - cells.Lo[c], j = all.Index(x0 + x, y0 + y, z);
                        p.First[2 * i] = town.First[2 * j];
                        p.First[2 * i + 1] = town.First[2 * j + 1];
                        p.Lambda[i] = town.Lambda[j];
                    }
                }
            var b = _town.Divergence(cells, p.First, (all, town));
            WindSolve.Solve(cells, b, p.Lambda);
            return p;
        }

        // The open air's number round a stretch: the town's flow's where it is worked out, else nothing.
        static double Outside((WindCells Cells, WayFlow Flow)? round, int x, int y, int z)
        {
            if (round == null)
                return 0;
            int j = round.Value.Cells.Index(x, y, z);
            return j >= 0 ? round.Value.Flow.Lambda[j] : 0;
        }


        /// <summary>
        /// The first step's share of the town's wind at a cell (0 under a roof, in a lee .. 1 in the open): looking upwind along the
        /// tops of what stands there, without the flow round it.
        /// </summary>
        public double Shelter(int x, int y, int z)
        {
            if (!_grid.Inside(x, y, z))
                return z >= _grid.Nz ? 1 : 0;
            if (z < _town.Top[y * _grid.Nx + x])
                return 0;
            var samples = new List<(double, double)>();
            _town.Samples(x, y, _x, _y, samples, out double highest);
            return Town.ShelterOf(samples, highest, z * _grid.Size);
        }

        Field Current()
        {
            var f = _field;
            if (f != null && f.Way.Way == Way)
                return f;
            // Not settled for the way it blows (a tool, a test): worked out with the faces last given.
            Settle(_changed);
            return _field;
        }

        /// <summary>How much of the town's wind gets to a cell (0 indoors with no draught, in a lee .. 1 in the open, more round a corner).</summary>
        public double Open(int x, int y, int z)
        {
            Flow(x, y, z, out double fx, out double fy, out double fz);
            return Math.Min(Most, Math.Sqrt(fx * fx + fy * fy + fz * fz));
        }

        /// <summary>How fast the wind blows in a cell, metres a second (Open times the town's).</summary>
        public double SpeedAt(int x, int y, int z) => _speed * Open(x, y, z);

        /// <summary>
        /// The wind in a cell as a share of the town's (the scene's x, y, z: along the town's way it is about 1 in the open): which way
        /// and how much of it goes there.
        /// </summary>
        public void Flow(int x, int y, int z, out double fx, out double fy, out double fz)
        {
            fx = fy = fz = 0;
            if (_grid.Nx == 0)
                return;
            var field = Current();
            if (!_grid.Inside(x, y, z))
            {
                if (z >= _grid.Nz || x < 0 || y < 0 || x >= _grid.Nx || y >= _grid.Ny)
                {
                    fx = field.Way.Dx;
                    fy = field.Way.Dy;
                }
                return;
            }
            Span<double> q = stackalloc double[6];
            if (!Through(field, x, y, z, q, null, 0))
                return;
            fx = (q[0] + q[1]) / 2;
            fy = (q[2] + q[3]) / 2;
            fz = (q[4] + q[5]) / 2;
        }

        /// <summary>
        /// The wind through each face of a cell as a share of the town's (west, east, south, north, down, up; along +x, +y, +z: so
        /// through the east face it is what goes from this cell to the one east of it), and whether air goes through the cell at all.
        /// What goes through a face is the same seen from either cell. Out of the cells the flow is worked out in, the first step's
        /// wind on every face.
        /// </summary>
        public bool Through(int x, int y, int z, Span<double> q)
        {
            q.Clear();
            if (_grid.Nx == 0 || !_grid.Inside(x, y, z))
                return false;
            return Through(Current(), x, y, z, q, null, 0);
        }

        // Through, for a field: out of the cells worked out, the first step's share from what stands upwind of the column (`upwind`,
        // its highest `highest`: worked out once a column, for a picture) or as kept by cell (OpenAbove).
        bool Through(Field field, int x, int y, int z, Span<double> q, List<(double Top, double D)> upwind, double highest)
        {
            q.Clear();
            int tx = (_grid.Nx + Tile - 1) / Tile;
            WindCells cells;
            float[] lambda;
            sbyte[] first;
            (WindCells, WayFlow)? round = null;
            if (field.Patches.Count > 0 && field.Patches.TryGetValue(y / Tile * tx + x / Tile, out var patch))
            {
                cells = patch.Cells;
                lambda = patch.Lambda;
                first = patch.First;
                round = (_town.BaseCells(), field.Way);
            }
            else
            {
                cells = _town.BaseCells();
                lambda = field.Way.Lambda;
                first = field.Way.First;
            }
            int i = cells.Index(x, y, z);
            if (i < 0)
            {
                // Not worked out here: the first step's wind, over the floor and out of what is solid.
                int c = y * _grid.Nx + x;
                if (z < _town.Floor[c] || _town.Pass(x, y, z) <= 0 || (_town.Cap[c] > _town.Floor[c] && z < _town.Cap[c]))
                    return false;
                double s = upwind == null ? _town.OpenAbove(x, y, z, field.Way)
                    : z < _town.Top[c] ? 0 : Town.ShelterOf(upwind, highest, z * _grid.Size);
                q[0] = q[1] = s * field.Way.Dx;
                q[2] = q[3] = s * field.Way.Dy;
                return true;
            }
            if (!cells.Live[i])
                return false;
            double up = WindSolve.Upward;
            for (int f = 0; f < 6; ++f)
            {
                byte g = cells.Faces[6 * i + f];
                if (g == 0)
                    continue;
                int ax = x + Dx6[f], ay = y + Dy6[f], az = z + Dz6[f];
                int j = cells.Index(ax, ay, az);
                double lj = j >= 0 ? lambda[j] : Outside(round, ax, ay, az);
                double along = 0;
                if (f < 4)
                {
                    int axis = f < 2 ? 0 : 1;
                    along = (first[2 * i + axis] + (j >= 0 ? first[2 * j + axis] : first[2 * i + axis])) / 254.0;
                }
                // Along +x (+y, +z) through the face: the first step's, and the change toward the higher number.
                double toward = (f & 1) == 1 ? lj - lambda[i] : lambda[i] - lj;
                q[f] = g / 255.0 * (along + (f >= 4 ? up : 1) * toward);
            }
            return true;
        }

        /// <summary>
        /// The wind as a picture for what shows it (Docs/WorldPhysics_Plan_20261210.md 7.12: grass and leaves sway in the wind where
        /// they are, people's hair and clothes go with it): the level wind (x, y) as a share of the town's, averaged over the cells of
        /// clear air in each box `step` cells a side, from the bottom of the grid up to a little over the highest thing that stands
        /// (over that the wind is as in the top boxes). Cells among leaves (a crown, a hedge) are left out: the air among them is still
        /// (the flow goes round a crown as round something half solid), but the leaves sway in the wind round the tree, not in what
        /// they shelter themselves. A box with no clear air (the ground, the sea, inside a big crown, a thick wall) takes the first
        /// over it with some: grass sways in the wind just over the ground.
        /// </summary>
        public CellWindPicture Picture(int step = 2)
        {
            step = Math.Max(1, step);
            var field = Current();
            int nx = (_grid.Nx + step - 1) / step, ny = (_grid.Ny + step - 1) / step;
            int highestCell = 0;
            for (int c = 0; c < _grid.Nx * _grid.Ny; ++c)
                highestCell = Math.Max(highestCell, Math.Max(Math.Min(_grid.Nz, _town.Top[c]), _town.Cap[c]));
            int cellsUp = Math.Min(_grid.Nz, highestCell + Over);
            int nz = Math.Max(1, (cellsUp + step - 1) / step);
            var flow = new sbyte[2 * nx * ny * nz];
            Parallel.For(0, ny, ty =>
            {
                var upwind = new List<(double, double)>();
                Span<double> q = stackalloc double[6];
                var sum = new double[2 * nz];
                var count = new int[nz];
                for (int tx = 0; tx < nx; ++tx)
                {
                    Array.Clear(sum, 0, sum.Length);
                    Array.Clear(count, 0, count.Length);
                    for (int y = ty * step; y < Math.Min(_grid.Ny, (ty + 1) * step); ++y)
                        for (int x = tx * step; x < Math.Min(_grid.Nx, (tx + 1) * step); ++x)
                        {
                            _town.Samples(x, y, field.Way.Dx, field.Way.Dy, upwind, out double highest);
                            for (int z = 0; z < Math.Min(_grid.Nz, nz * step); ++z)
                                if (!_town.InLeaves(x, y, z) && Through(field, x, y, z, q, upwind, highest))
                                {
                                    int tz = z / step;
                                    sum[2 * tz] += (q[0] + q[1]) / 2;
                                    sum[2 * tz + 1] += (q[2] + q[3]) / 2;
                                    ++count[tz];
                                }
                        }
                    for (int tz = 0; tz < nz; ++tz)
                    {
                        // A box with no clear air (the ground, a crown, a thick wall) as the first over it with some.
                        int from = tz;
                        while (from < nz && count[from] == 0)
                            ++from;
                        if (from == nz)
                            continue;
                        int o = 2 * ((tz * ny + ty) * nx + tx);
                        flow[o] = CellWindPicture.Byte(sum[2 * from] / count[from]);
                        flow[o + 1] = CellWindPicture.Byte(sum[2 * from + 1] / count[from]);
                    }
                }
            });
            return new CellWindPicture(_grid.X0, _grid.Y0, _grid.Z0, _grid.Size * step, nx, ny, nz, flow, field.Way.Dx, field.Way.Dy, field.Version);
        }

        // What every world of a town (its cells, its doors) shares: the columns, the town's cells and its flow for each way it has
        // blown (worked out once, read by every world: the minds' worlds that run ahead are copies of the shown one).
        sealed class Town
        {
            readonly CellGrid _grid;
            // Each column's top: the first cell from the bottom with nothing over it (Nz: none); its floor: its lowest cell air goes
            // through, over the water where it is sea; its cap: one over the highest cell of the flow (0: none worked out there).
            public readonly int[] Top, Floor, Cap;
            readonly float[] Passes;
            public readonly HashSet<long> Doors;
            readonly object _lock = new object();
            readonly Lazy<WindCells> _cells;
            readonly Dictionary<int, Task<WayFlow>> _ways = new Dictionary<int, Task<WayFlow>>();
            readonly List<int> _waysUsed = new List<int>();
            readonly Dictionary<int, Dictionary<long, float>> _open = new Dictionary<int, Dictionary<long, float>>();

            static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CellGrid, Dictionary<ulong, Town>> Towns =
                new System.Runtime.CompilerServices.ConditionalWeakTable<CellGrid, Dictionary<ulong, Town>>();

            /// <summary>The town of a grid with these doors (made the first time).</summary>
            public static Town For(CellGrid grid, IEnumerable<(int X, int Y, int Z, CellFace Face)> doors)
            {
                var keys = new HashSet<long>();
                foreach (var f in doors ?? Enumerable.Empty<(int, int, int, CellFace)>())
                    if (grid.Inside(f.X, f.Y, f.Z))
                        keys.Add((((long)f.Z * grid.Ny + f.Y) * grid.Nx + f.X) * 3 + (int)f.Face);
                ulong hash = 14695981039346656037UL;
                foreach (long k in keys.OrderBy(k => k))
                    hash = (hash ^ (ulong)k) * 1099511628211UL;
                var towns = Towns.GetValue(grid, g => new Dictionary<ulong, Town>());
                lock (towns)
                {
                    if (!towns.TryGetValue(hash, out var town) || town.Changes != grid.Changes)
                        towns[hash] = town = new Town(grid, keys);
                    return town;
                }
            }

            // The grid's changes when the town was made (a grid changed after: made again).
            public readonly int Changes;

            Town(CellGrid grid, HashSet<long> doors)
            {
                _grid = grid;
                Changes = grid.Changes;
                Doors = doors;
                _cells = new Lazy<WindCells>(() => Build(0, 0, _grid.Nx, _grid.Ny, null, null, null));
                int nx = grid.Nx, ny = grid.Ny;
                Top = new int[nx * ny];
                Floor = new int[nx * ny];
                Cap = new int[nx * ny];
                Passes = new float[grid.Materials.Count];
                Passes[0] = 1;
                for (int m = 1; m < Passes.Length; ++m)
                    Passes[m] = (float)Math.Max(0, Math.Min(1, grid.Materials[m][CellProperty.PassesAir]));
                var surface = grid.Surface;
                for (int y = 0; y < ny; ++y)
                    for (int x = 0; x < nx; ++x)
                    {
                        int c = y * nx + x;
                        int z = grid.Nz;
                        while (z > 0 && grid.SkyOver(x, y, z - 1) && grid.FillOf(x, y, z - 1) == 0)
                            --z;
                        Top[c] = z;
                        int f = 0;
                        while (f < grid.Nz && Pass(x, y, f) <= 0)
                            ++f;
                        if (surface != null && surface.Sea[c] && !float.IsNaN(surface.Height[c]))
                            f = Math.Max(f, (int)Math.Ceiling((surface.Height[c] - grid.Z0) / grid.Size - .5));
                        Floor[c] = Math.Min(grid.Nz, f);
                    }
                // Where something stands within Round (a roof, a crown, a wall, the ground rising two metres or more), the flow is worked
                // out up to Over over the highest of it.
                var most = new int[nx * ny];
                var least = new int[nx * ny];
                var built = new bool[nx * ny];
                var rowMost = new int[nx * ny];
                var rowLeast = new int[nx * ny];
                var rowBuilt = new bool[nx * ny];
                for (int y = 0; y < ny; ++y)
                    for (int x = 0; x < nx; ++x)
                    {
                        int m = 0, l = grid.Nz;
                        bool b = false;
                        for (int k = Math.Max(0, x - Round); k <= Math.Min(nx - 1, x + Round); ++k)
                        {
                            int c = y * nx + k;
                            m = Math.Max(m, Top[c]);
                            l = Math.Min(l, Floor[c]);
                            b |= Top[c] > Floor[c];
                        }
                        rowMost[y * nx + x] = m;
                        rowLeast[y * nx + x] = l;
                        rowBuilt[y * nx + x] = b;
                    }
                for (int y = 0; y < ny; ++y)
                    for (int x = 0; x < nx; ++x)
                    {
                        int m = 0, l = grid.Nz;
                        bool b = false;
                        for (int k = Math.Max(0, y - Round); k <= Math.Min(ny - 1, y + Round); ++k)
                        {
                            m = Math.Max(m, rowMost[k * nx + x]);
                            l = Math.Min(l, rowLeast[k * nx + x]);
                            b |= rowBuilt[k * nx + x];
                        }
                        most[y * nx + x] = m;
                        least[y * nx + x] = l;
                        built[y * nx + x] = b || m - l >= 2;
                    }
                for (int c = 0; c < nx * ny; ++c)
                {
                    int cap = Math.Min(grid.Nz, most[c] + Over);
                    Cap[c] = built[c] && cap > Floor[c] ? cap : 0;
                }
            }

            /// <summary>Whether a cell of air is among leaves (a crown, a hedge: a face of it half shut by what air goes through).</summary>
            public bool InLeaves(int x, int y, int z)
            {
                for (int f = 0; f < 3; ++f)
                {
                    var face = (CellFace)f;
                    if (_grid.OpenOf(x, y, z, face, out ushort wall) < 1 && wall != 0 && Passes[wall] > 0)
                        return true;
                    int ax = x - (f == 0 ? 1 : 0), ay = y - (f == 1 ? 1 : 0), az = z - (f == 2 ? 1 : 0);
                    if (_grid.Inside(ax, ay, az) && _grid.OpenOf(ax, ay, az, face, out wall) < 1 && wall != 0 && Passes[wall] > 0)
                        return true;
                }
                return false;
            }

            public float Pass(int x, int y, int z)
            {
                int fill = _grid.FillOf(x, y, z);
                return fill == 0 ? 1 : Passes[fill];
            }

            public long FaceKey(int x, int y, int z, CellFace face) => (((long)z * _grid.Ny + y) * _grid.Nx + x) * 3 + (int)face;

            public (int X, int Y, int Z, CellFace Face) Unkey(long key)
            {
                var face = (CellFace)(key % 3);
                long c = key / 3;
                return ((int)(c % _grid.Nx), (int)(c / _grid.Nx % _grid.Ny), (int)(c / ((long)_grid.Nx * _grid.Ny)), face);
            }

            public WindCells BaseCells() => _cells.Value;

            /// <summary>Starts working out the town's flow for a way it will blow (on a worker), so it is there when the wind turns.</summary>
            public void Prepare(int way)
            {
                way &= 63;
                lock (_lock)
                {
                    if (_ways.ContainsKey(way))
                        return;
                    _ways[way] = Task.Run(() => SolveWay(way));
                    Used(way);
                }
            }

            // Four ways kept, the latest asked for (a world's field holds on to its own).
            void Used(int way)
            {
                _waysUsed.Remove(way);
                _waysUsed.Add(way);
                while (_waysUsed.Count > 4)
                {
                    _ways.Remove(_waysUsed[0]);
                    _waysUsed.RemoveAt(0);
                }
            }

            public WayFlow WayFlowFor(int way)
            {
                Task<WayFlow> task;
                lock (_lock)
                {
                    if (!_ways.TryGetValue(way, out task))
                        _ways[way] = task = new Task<WayFlow>(() => SolveWay(way));
                    Used(way);
                }
                if (task.Status == TaskStatus.Created)
                {
                    try
                    {
                        task.RunSynchronously();
                    }
                    catch (InvalidOperationException)
                    {
                        // Begun meanwhile on another thread.
                    }
                }
                return task.GetAwaiter().GetResult();
            }

            WayFlow SolveWay(int way)
            {
                long started = System.Diagnostics.Stopwatch.GetTimestamp();
                try
                {
                    return SolveWayNow(way);
                }
                finally
                {
                    System.Threading.Interlocked.Increment(ref WaysSolved);
                    System.Threading.Interlocked.Add(ref WayTicks, System.Diagnostics.Stopwatch.GetTimestamp() - started);
                }
            }

            WayFlow SolveWayNow(int way)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var cells = BaseCells();
                double a = way / 64.0 * 2 * Math.PI, dx = Math.Cos(a), dy = Math.Sin(a);
                var flow = new WayFlow { Way = way, Dx = dx, Dy = dy, Lambda = new float[cells.Count], First = new sbyte[2 * cells.Count] };
                // The first guess in each cell (under a roof none): the wind looked for upwind along a fan of ways round the way it blows
                // (Fan), each as much of its share as gets there along it. In the open, the town's wind; in a lane across the wind, what
                // comes along the lane.
                var fx = new double[Fan.Length];
                var fy = new double[Fan.Length];
                var fw = new double[Fan.Length];
                double all = 0;
                for (int k = 0; k < Fan.Length; ++k)
                {
                    double phi = Fan[k] * Math.PI / 180;
                    fx[k] = Math.Cos(a + phi);
                    fy[k] = Math.Sin(a + phi);
                    fw[k] = Math.Cos(phi);
                    all += fw[k] * fw[k];
                }
                Parallel.For(0, cells.Ny, y =>
                {
                    var samples = new List<(double Top, double D)>[Fan.Length];
                    var highest = new double[Fan.Length];
                    for (int k = 0; k < Fan.Length; ++k)
                        samples[k] = new List<(double, double)>();
                    for (int x = 0; x < cells.Nx; ++x)
                    {
                        int c = y * cells.Nx + x;
                        if (cells.Hi[c] <= cells.Lo[c])
                            continue;
                        double above = double.NegativeInfinity;
                        for (int k = 0; k < Fan.Length; ++k)
                        {
                            Samples(x, y, fx[k], fy[k], samples[k], out highest[k]);
                            above = Math.Max(above, highest[k]);
                        }
                        for (int z = Math.Max(cells.Lo[c], Top[c]); z < cells.Hi[c]; ++z)
                        {
                            int i = cells.Start[c] + z - cells.Lo[c];
                            double h = z * _grid.Size, ux = 0, uy = 0;
                            if (h >= above)
                            {
                                ux = dx;
                                uy = dy;
                            }
                            else
                            {
                                for (int k = 0; k < Fan.Length; ++k)
                                {
                                    double share = fw[k] * ShelterOf(samples[k], highest[k], h) / all;
                                    ux += share * fx[k];
                                    uy += share * fy[k];
                                }
                            }
                            flow.First[2 * i] = (sbyte)Math.Round(127 * Math.Max(-1, Math.Min(1, ux)));
                            flow.First[2 * i + 1] = (sbyte)Math.Round(127 * Math.Max(-1, Math.Min(1, uy)));
                        }
                    }
                });
                var b = Divergence(cells, flow.First, null);
                WindSolve.Solve(cells, b, flow.Lambda);
                flow.Rounds = WindSolve.LastRounds;
                flow.Left = WindSolve.LastLeft;
                flow.Seconds = watch.Elapsed.TotalSeconds;
                return flow;
            }

            // What flows into each cell beyond what flows out with the first step's wind, and the open air's part (held at the town's flow
            // round a stretch; nothing round the town): the right side of the flow's sums.
            public float[] Divergence(WindCells cells, sbyte[] first, (WindCells Cells, WayFlow Flow)? round)
            {
                var b = new float[cells.Count];
                double up = WindSolve.Upward;
                Parallel.For(0, cells.Ny, y =>
                {
                    for (int x = 0; x < cells.Nx; ++x)
                    {
                        int c = y * cells.Nx + x;
                        for (int z = cells.Lo[c]; z < cells.Hi[c]; ++z)
                        {
                            int i = cells.Start[c] + z - cells.Lo[c];
                            if (!cells.Live[i])
                                continue;
                            double sum = 0;
                            int gx = cells.X0 + x, gy = cells.Y0 + y;
                            for (int f = 0; f < 6; ++f)
                            {
                                byte g = cells.Faces[6 * i + f];
                                if (g == 0)
                                    continue;
                                int j = cells.Index(gx + Dx6[f], gy + Dy6[f], z + Dz6[f]);
                                double along = 0;
                                if (f < 4)
                                {
                                    int axis = f < 2 ? 0 : 1;
                                    along = (first[2 * i + axis] + (j >= 0 ? first[2 * j + axis] : first[2 * i + axis])) / 254.0;
                                }
                                double outward = (f & 1) == 1 ? 1 : -1;
                                sum += g / 255.0 * outward * along;
                                if (j < 0)
                                    sum += g / 255.0 * (f >= 4 ? up : 1) * Outside(round, gx + Dx6[f], gy + Dy6[f], z + Dz6[f]);
                            }
                            b[i] = (float)sum;
                        }
                    }
                });
                return b;
            }

            // The cells of a stretch (all of it: the town's) with its faces: the doors shut but those given, with those given as given.
            public WindCells Build(int x0, int y0, int nx, int ny, Dictionary<long, int> faces, WindCells town, WayFlow townFlow)
            {
                var lo = new int[nx * ny];
                var hi = new int[nx * ny];
                for (int y = 0; y < ny; ++y)
                    for (int x = 0; x < nx; ++x)
                    {
                        int c = (y0 + y) * _grid.Nx + x0 + x;
                        if (Cap[c] > Floor[c])
                        {
                            lo[y * nx + x] = Floor[c];
                            hi[y * nx + x] = Cap[c];
                        }
                    }
                var cells = new WindCells(x0, y0, nx, ny, lo, hi);
                double Open(int x, int y, int z, CellFace face)
                {
                    long key = FaceKey(x, y, z, face);
                    if (faces != null && faces.TryGetValue(key, out int open))
                        return open / 255.0;
                    if (Doors.Contains(key))
                        return 0;
                    return _grid.OpenOf(x, y, z, face, out _);
                }
                Parallel.For(0, ny, y =>
                {
                    for (int x = 0; x < nx; ++x)
                    {
                        int c = y * nx + x;
                        int gx = x0 + x, gy = y0 + y;
                        for (int z = lo[c]; z < hi[c]; ++z)
                        {
                            int i = cells.Start[c] + z - lo[c];
                            float pass = Pass(gx, gy, z);
                            if (pass <= 0)
                                continue;
                            for (int f = 0; f < 6; ++f)
                            {
                                int ax = gx + Dx6[f], ay = gy + Dy6[f], az = z + Dz6[f];
                                double open;
                                switch (f)
                                {
                                    case 0: open = ax < 0 ? 1 : Open(ax, gy, z, CellFace.East); break;
                                    case 1: open = Open(gx, gy, z, CellFace.East); break;
                                    case 2: open = ay < 0 ? 1 : Open(gx, ay, z, CellFace.North); break;
                                    case 3: open = Open(gx, gy, z, CellFace.North); break;
                                    case 4: open = az < 0 ? 0 : Open(gx, gy, az, CellFace.Up); break;
                                    default: open = Open(gx, gy, z, CellFace.Up); break;
                                }
                                if (open <= 0)
                                    continue;
                                double g;
                                if (cells.Index(ax, ay, az) >= 0)
                                    g = open * Math.Min(pass, Pass(ax, ay, az));
                                else if (ax < 0 || ay < 0 || ax >= _grid.Nx || ay >= _grid.Ny || az >= _grid.Nz)
                                    g = open * pass;
                                else if (az < Floor[ay * _grid.Nx + ax] || Pass(ax, ay, az) <= 0)
                                    g = 0;
                                else if (town != null && town.Index(ax, ay, az) is int j && j >= 0)
                                    g = town.Live[j] ? open * Math.Min(pass, Pass(ax, ay, az)) : 0;
                                else
                                    g = open * Math.Min(pass, Pass(ax, ay, az));
                                cells.Faces[6 * i + f] = (byte)Math.Round(255 * Math.Max(0, Math.Min(1, g)));
                            }
                        }
                    }
                });
                // Live: reached from the open air through open faces.
                var queue = new Queue<int>();
                var where = new int[cells.Count * 3];
                for (int y = 0; y < ny; ++y)
                    for (int x = 0; x < nx; ++x)
                    {
                        int c = y * nx + x;
                        for (int z = lo[c]; z < hi[c]; ++z)
                        {
                            int i = cells.Start[c] + z - lo[c];
                            where[3 * i] = x0 + x;
                            where[3 * i + 1] = y0 + y;
                            where[3 * i + 2] = z;
                            for (int f = 0; f < 6; ++f)
                                if (cells.Faces[6 * i + f] > 0 && cells.Index(x0 + x + Dx6[f], y0 + y + Dy6[f], z + Dz6[f]) < 0)
                                {
                                    cells.Live[i] = true;
                                    queue.Enqueue(i);
                                    break;
                                }
                        }
                    }
                while (queue.Count > 0)
                {
                    int i = queue.Dequeue();
                    for (int f = 0; f < 6; ++f)
                    {
                        if (cells.Faces[6 * i + f] == 0)
                            continue;
                        int j = cells.Index(where[3 * i] + Dx6[f], where[3 * i + 1] + Dy6[f], where[3 * i + 2] + Dz6[f]);
                        if (j < 0 || cells.Live[j])
                            continue;
                        cells.Live[j] = true;
                        queue.Enqueue(j);
                    }
                }
                return cells;
            }

            // The tops upwind of a column, each with how far upwind (metres), and the highest.
            public void Samples(int x, int y, double dx, double dy, List<(double Top, double D)> samples, out double highest)
            {
                samples.Clear();
                highest = double.NegativeInfinity;
                double size = _grid.Size, step = size / 2;
                double px = x + .5, py = y + .5;
                for (double d = step; d <= Reach; d += step)
                {
                    int cx = (int)Math.Floor(px - dx * d / size), cy = (int)Math.Floor(py - dy * d / size);
                    if (cx < 0 || cy < 0 || cx >= _grid.Nx || cy >= _grid.Ny)
                        break;
                    double top = Top[cy * _grid.Nx + cx] * size;
                    samples.Add((top, d));
                    highest = Math.Max(highest, top);
                }
            }

            public static double ShelterOf(List<(double Top, double D)> samples, double highest, double h)
            {
                if (h >= highest)
                    return 1;
                double most = 0;
                foreach (var (top, d) in samples)
                    if (top > h)
                        most = Math.Max(most, (top - h) * Lee / d);
                return 1 / (1 + most * most);
            }

            // Out of the cells worked out (over their cap, a column with nothing near): the first step's share, kept by cell for the way.
            public double OpenAbove(int x, int y, int z, WayFlow way)
            {
                long key = ((long)z * _grid.Ny + y) * _grid.Nx + x;
                lock (_open)
                {
                    if (!_open.TryGetValue(way.Way, out var kept))
                    {
                        if (_open.Count >= 4)
                            _open.Clear();
                        _open[way.Way] = kept = new Dictionary<long, float>();
                    }
                    if (kept.TryGetValue(key, out float open))
                        return open;
                    if (z < Top[y * _grid.Nx + x])
                        open = 0;
                    else
                    {
                        var samples = new List<(double, double)>();
                        Samples(x, y, way.Dx, way.Dy, samples, out double highest);
                        open = (float)ShelterOf(samples, highest, z * _grid.Size);
                    }
                    kept[key] = open;
                    return open;
                }
            }
        }
    }
}
