using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace GenerationGame.WorldCells
{
    public sealed class CellSmokeOptions
    {
        /// <summary>Seconds a round of the smoke is (a minute of the fire is gone through in a few).</summary>
        public double Round = 20;
        /// <summary>
        /// Seconds out of doors smoke takes to settle into what is being given off (it thins out and is carried off in a minute or two;
        /// in a breeze a chimney's column is as long as it gets in well under this):
        /// a longer step with no smoke indoors goes through its last this many seconds in rounds, what was there before thinned out as
        /// it would have in the rest.
        /// </summary>
        public double Settles = 120;
        /// <summary>Cells the wind carries smoke at most in one of its steps (Drift), and its steps at most in a round (a round of twenty
        /// seconds: eight metres a second; a harder wind carries it no faster).</summary>
        public double DriftCells = 8;
        public int MostDriftSteps = 20;
        /// <summary>
        /// Of a cell's smoke, the share a second that rises into the cell above where the face between is open and it has room: under
        /// a roof (hot smoke goes up fast), and under the open sky (it has cooled, and mixes as it goes: a column, not a thread).
        /// </summary>
        public double Rise = .25, RiseInTheOpen = .12;
        /// <summary>It goes down instead, as fast (a world's own law, LifeRules.SmokeRises).</summary>
        public bool Sinks;
        /// <summary>Of the difference with a neighbour on the same level, the share a second that spreads to it through the face between (as open as it is); under the open sky.</summary>
        public double Spread = .03, SpreadInTheOpen = .025;
        /// <summary>Of what a cell holds over the most, the share pushed out a pass to its open neighbours, any way (a room full of smoke pushes it down and out of its door).</summary>
        public double Push = .5;
        /// <summary>Passes of the pushing a round; how much less it is pushed down than up or along.</summary>
        public int PushPasses = 3;
        public double Down = .15;
        /// <summary>The share a second lost out under the sky (it thins out and is carried off), and indoors (it settles, leaks out at the cracks).</summary>
        public double SkyLoss = .015, IndoorLoss = 1.0 / 900;
        /// <summary>
        /// Of smoke out of doors, the share a second more it is mixed into the air for each metre a second of wind there (at five metres
        /// a second, about four times as fast as in still air: a fire's smoke trails off over a street or two, not across the town); in
        /// a lee as at half the town's wind at least.
        /// </summary>
        public double WindMixes = .01;
        /// <summary>How much of the wind's speed carries it (a world's own drift may be heavier than smoke: CellDrift).</summary>
        public double Carried = 1;
        /// <summary>The most smoke a cell holds: 1 is as thick as smoke is (nothing to see through, nothing to breathe).</summary>
        public double Most = 1;
        /// <summary>Cells' worth of thick smoke a kilogram of dry wood gives burning (a material's burn_smoke is against this).</summary>
        public double PerKilogram = 60;
        /// <summary>
        /// A block holding less than this in all (and given none) is let go: clear air (and a cell with less than a five-hundredth).
        /// Little: a chimney's thin column holds less than a fifth in a block over its pot, and was let go block by block.
        /// </summary>
        public double Gone = .01;
        /// <summary>
        /// Seconds after smoke was last given off under a roof (something burning indoors) that a long step with thick smoke indoors is
        /// still gone through round by round: a fire's smoke clearing out of the rooms it filled. Without a fire, smoke under a roof
        /// is chimney smoke that has crept in under the eaves or into a roof space (it spreads in from the column beside the pot, and
        /// gathers under the boards), and the step is gone through as any other quiet one: two minutes of rounds, what was there before
        /// thinned as in the rest. Counted for all smoke indoors, a few roof spaces by the chimneys of a winter's evening had a month's
        /// quiet steps going through half an hour of rounds forty times over (Docs/WorldPhysics_Plan_20261210.md 31).
        /// </summary>
        public double FireSmokeLingers = 3 * 3600;
    }

    /// <summary>
    /// Smoke in a town's cells (Docs/WorldPhysics_Plan_20261210.md 7.7): how thick it is in each cell (0 clear .. 1 thick), kept only
    /// where there is any, by the same few rules everywhere. What burns gives it off; it rises fast where the face above is open and
    /// the cell above has room, so under a ceiling it gathers and spreads along it and a room fills from the top down; it goes out at
    /// doors, windows and what has burnt through as they are open (the heat's faces); under the open sky it goes on up as a column and
    /// thins out. Gone through in rounds of a few seconds, the rising in each column from the bottom up (smoke goes up several
    /// cells a round), the spreading all at once: the same each time.
    /// </summary>
    public sealed class CellSmoke
    {
        readonly CellGrid _grid;
        readonly CellHeat _heat;
        readonly SortedDictionary<int, float[]> _smoke = new SortedDictionary<int, float[]>();
        readonly SortedDictionary<long, double> _given = new SortedDictionary<long, double>();
        public readonly CellSmokeOptions Options;
        /// <summary>Milliseconds spent rising, drifting, spreading, pushing over, thinning; blocks held over the rounds, rounds (for the tools).</summary>
        public readonly double[] Spent = new double[7];

        public CellSmoke(CellGrid grid, CellHeat heat, CellSmokeOptions options = null)
        {
            _grid = grid;
            _heat = heat;
            Options = options ?? new CellSmokeOptions();
            _geoOf = new Geo[grid.Blocks];
            _deltaOf = new float[grid.Blocks][];
            _markedOf = new bool[grid.Blocks][];
        }

        /// <summary>How thick the smoke is in a cell (0 none .. 1 thick; a little more where it is given off).</summary>
        public double At(int x, int y, int z) =>
            _grid.Inside(x, y, z) && _smoke.TryGetValue(_grid.BlockOf(x, y, z), out var cells) ? cells[CellGrid.Local(x, y, z)] : 0;

        /// <summary>The blocks holding smoke, in order.</summary>
        public IEnumerable<int> Blocks => _smoke.Keys;

        /// <summary>The smoke of a block's cells (by CellGrid.Local), or null.</summary>
        public float[] InBlock(int block) => _smoke.TryGetValue(block, out var cells) ? cells : null;

        /// <summary>Holds this much in a cell from now (a drift gone about by a rule of its own: CellDrift).</summary>
        internal void Set(int block, int index, float value)
        {
            if (value > 0 || _smoke.ContainsKey(block))
                Cells(block)[index] = value;
        }

        /// <summary>Lets go the blocks that hold next to nothing.</summary>
        internal void Tidy()
        {
            foreach (int b in _smoke.Where(p => p.Value.Sum() < Options.Gone).Select(p => p.Key).ToList())
                _smoke.Remove(b);
        }

        /// <summary>How many cells hold some (more than a hundredth).</summary>
        public int Smoky => _smoke.Values.Sum(c => c.Count(v => v > .01f));

        long Key(int x, int y, int z) => ((long)z * _grid.Ny + y) * _grid.Nx + x;

        /// <summary>Smoke given off in a cell from now on, cells' worth a second (what is burning there; set again each step).</summary>
        public void Give(int x, int y, int z, double perSecond)
        {
            if (!_grid.Inside(x, y, z) || perSecond <= 0)
                return;
            long k = Key(x, y, z);
            _given.TryGetValue(k, out double was);
            _given[k] = was + perSecond;
        }

        /// <summary>Clear air everywhere.</summary>
        internal void Clear() => _smoke.Clear();

        /// <summary>Nothing is given off any more (the fire's step sets what is, burning, again).</summary>
        public void ClearGiven() => _given.Clear();

        float[] Cells(int block)
        {
            if (!_smoke.TryGetValue(block, out var cells))
                _smoke[block] = cells = new float[CellGrid.BBB];
            return cells;
        }

        // What a block's cells are to the smoke, kept to hand (looked at again where faces change, CellHeat.FacesMoved): how open
        // each cell's east, north and upper face is (0 where the next cell is solid), whether it is solid, under the open sky, in the grid.
        sealed class Geo
        {
            public readonly float[] East = new float[CellGrid.BBB], North = new float[CellGrid.BBB], Up = new float[CellGrid.BBB];
            public readonly bool[] Solid = new bool[CellGrid.BBB], Sky = new bool[CellGrid.BBB], Inside = new bool[CellGrid.BBB];
            // The wind in each cell (CellWind.Flow: x, y, z, a share of the town's), and how far along it each cell's smoke can go
            // (cells), for the flow over the block (CellWind.VersionAt) they were worked out from (NaN: not yet); the drift it was
            // last looked at in.
            public float[] Flow, Free;
            public int FlowVersion = -1, Looked = -1;
        }

        // The drifts gone through (what is kept of the wind with a block is looked at once a drift).
        int _drifts;

        // What is kept of the wind with a block, as the flow over it is now (once a drift).
        /// <summary>For the tools: cells whose wind and whose reach downwind were worked out afresh (kept with their block till the flow there changes), and blocks forgotten.</summary>
        public long FlowWorkedOut, FreeWorkedOut, BlocksRefreshed;

        void Fresh(Geo g, int x, int y, CellWind wind)
        {
            if (g.Looked == _drifts)
                return;
            g.Looked = _drifts;
            int version = wind.VersionAt(x, y);
            if (g.Flow != null && g.FlowVersion == version)
                return;
            ++BlocksRefreshed;
            g.FlowVersion = version;
            g.Flow = g.Flow ?? new float[3 * CellGrid.BBB];
            g.Free = g.Free ?? new float[CellGrid.BBB];
            for (int k = 0; k < CellGrid.BBB; ++k)
            {
                g.Flow[3 * k] = float.NaN;
                g.Free[k] = float.NaN;
            }
        }

        // The wind in a cell (CellWind.Flow), kept with its block for the flow it was worked out from.
        void FlowIn(Geo g, int i, int x, int y, int z, CellWind wind, out float fx, out float fy, out float fz)
        {
            Fresh(g, x, y, wind);
            if (float.IsNaN(g.Flow[3 * i]))
            {
                ++FlowWorkedOut;
                if (g.Solid[i] || !g.Inside[i])
                {
                    g.Flow[3 * i] = g.Flow[3 * i + 1] = g.Flow[3 * i + 2] = 0;
                }
                else
                {
                    // Against a wall, a shut face or the ground the smoke goes along it, not into it (a cell's wind is the mean of
                    // its faces': next to a wall it can lean toward it).
                    wind.Flow(x, y, z, out double a, out double b, out double c);
                    int block = _grid.BlockOf(x, y, z);
                    if (a != 0 && Toward(block, g, i, a > 0 ? 1 : -1, 0, 0) < .5f)
                        a = 0;
                    if (b != 0 && Toward(block, g, i, 0, b > 0 ? 1 : -1, 0) < .5f)
                        b = 0;
                    if (c != 0 && Toward(block, g, i, 0, 0, c > 0 ? 1 : -1) < .5f)
                        c = 0;
                    g.Flow[3 * i] = (float)a;
                    g.Flow[3 * i + 1] = (float)b;
                    g.Flow[3 * i + 2] = (float)c;
                }
            }
            fx = g.Flow[3 * i];
            fy = g.Flow[3 * i + 1];
            fz = g.Flow[3 * i + 2];
        }

        // How open the face is from a cell to its neighbour a way (off the grid: open, the smoke goes out).
        float Toward(int block, Geo g, int i, int dx, int dy, int dz)
        {
            var (nb, _, open) = Next(block, g, i, dx, dy, dz);
            return nb < 0 ? 1 : open;
        }

        // How much of the town's wind there is in a cell.
        float WindIn(Geo g, int i, int x, int y, int z, CellWind wind)
        {
            FlowIn(g, i, x, y, z, wind, out float fx, out float fy, out float fz);
            return (float)Math.Sqrt(fx * fx + fy * fy + fz * fz);
        }

        /// <summary>Of the town's wind, the least in a cell that carries its smoke along (a share).</summary>
        public const double LeastCarries = .02;

        // Each block's, by its number (kept to hand: looked up for every cell the smoke moves through).
        readonly Geo[] _geoOf;

        bool Solid(int x, int y, int z) => !_grid.Inside(x, y, z) || _grid.FillOf(x, y, z) != 0;

        Geo GeoOf(int block)
        {
            var g = _geoOf[block];
            if (g != null)
                return g;
            g = new Geo();
            _grid.BlockCorner(block, out int bx, out int by, out int bz);
            int B = CellGrid.B;
            for (int i = 0; i < CellGrid.BBB; ++i)
            {
                int x = bx + i % B, y = by + i / B % B, z = bz + i / (B * B);
                bool inside = _grid.Inside(x, y, z);
                g.Inside[i] = inside;
                g.Solid[i] = Solid(x, y, z);
                if (!inside || g.Solid[i])
                    continue;
                g.Sky[i] = _grid.SkyOver(x, y, z);
                g.East[i] = Solid(x + 1, y, z) ? 0 : (float)_heat.OpenOf(x, y, z, CellFace.East, out _);
                g.North[i] = Solid(x, y + 1, z) ? 0 : (float)_heat.OpenOf(x, y, z, CellFace.North, out _);
                // Out of the top of the cells it goes up and away.
                g.Up[i] = z + 1 >= _grid.Nz ? 1 : Solid(x, y, z + 1) ? 0 : (float)_heat.OpenOf(x, y, z, CellFace.Up, out _);
            }
            _geoOf[block] = g;
            return g;
        }

        // Seconds since smoke was last given off under a roof (FireSmokeLingers); kept with the smoke.
        double _sinceGivenIndoors = double.PositiveInfinity;

        /// <summary>The smoke on by `seconds`: given off, risen, spread, thinned, in rounds.</summary>
        public void Step(double seconds)
        {
            foreach (int block in _heat.FacesMoved())
                _geoOf[block] = null;
            if (seconds <= 0 || _smoke.Count == 0 && _given.Count == 0)
                return;
            // Not longer rounds in a long step: a round's rise carries a column's smoke up whole, and in a long one nearly all of it
            // goes out of the top, leaving a chimney's column empty over its pot.
            bool givenIndoors = false;
            foreach (long k in _given.Keys)
            {
                int x = (int)(k % _grid.Nx), y = (int)(k / _grid.Nx % _grid.Ny), z = (int)(k / ((long)_grid.Nx * _grid.Ny));
                if (!_grid.SkyOver(x, y, z))
                {
                    givenIndoors = true;
                    break;
                }
            }
            if (givenIndoors)
                _sinceGivenIndoors = 0;
            bool fireSmoke = _sinceGivenIndoors < Options.FireSmokeLingers;
            _sinceGivenIndoors += seconds;
            if (seconds > 1.5 * Options.Settles && !(fireSmoke && AnyIndoors()))
            {
                Fade(Math.Exp(-Options.SkyLoss * (seconds - Options.Settles)));
                seconds = Options.Settles;
            }
            int rounds = Math.Max(1, (int)Math.Ceiling(seconds / Options.Round - 1e-9));
            double dt = seconds / rounds;
            for (int i = 0; i < rounds; ++i)
                Round(dt);
        }

        // Whether smoke worth keeping is under a roof: more than two thick cells' worth in all (a room a fire filled; not the wisps
        // of the chimneys' smoke under the eaves).
        bool AnyIndoors()
        {
            double sum = 0;
            foreach (var pair in _smoke)
            {
                var g = GeoOf(pair.Key);
                var cells = pair.Value;
                for (int i = 0; i < CellGrid.BBB; ++i)
                    if (g.Inside[i] && !g.Sky[i])
                        sum += cells[i];
                if (sum > 2)
                    return true;
            }
            return false;
        }

        // All the smoke thinned by a share (what is left), the blocks left with too little let go.
        void Fade(double left)
        {
            var empty = new List<int>();
            foreach (var pair in _smoke)
            {
                var cells = pair.Value;
                double sum = 0;
                for (int i = 0; i < CellGrid.BBB; ++i)
                {
                    cells[i] *= (float)left;
                    if (cells[i] < 2e-3f)
                        cells[i] = 0;
                    sum += cells[i];
                }
                if (sum < Options.Gone)
                    empty.Add(pair.Key);
            }
            foreach (int b in empty)
                _smoke.Remove(b);
        }

        void Round(double dt)
        {
            // Given off: in a wind a little at each of the drift's steps (a column trailing off downwind, not puffs a round apart).
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            bool blown = Wind != null && Wind.Speed > 0;
            if (blown)
                Drift(dt);
            else
                Give(dt);
            long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
            if (Options.Sinks)
                Sink(dt);
            else
                Rise(dt);
            long t2 = System.Diagnostics.Stopwatch.GetTimestamp();
            Spread(dt);
            long t3 = System.Diagnostics.Stopwatch.GetTimestamp();
            PushOver();
            long t4 = System.Diagnostics.Stopwatch.GetTimestamp();
            Thin(dt);
            long t5 = System.Diagnostics.Stopwatch.GetTimestamp();
            double ms = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            Spent[0] += (t2 - t1) * ms;
            Spent[1] += (t1 - t0) * ms;
            Spent[2] += (t3 - t2) * ms;
            Spent[3] += (t4 - t3) * ms;
            Spent[4] += (t5 - t4) * ms;
            Spent[5] += _smoke.Count;
            Spent[6] += 1;
        }

        // Up through each column from the bottom: what has risen into a cell goes on up in the same round, as far as there is room.
        void Rise(double dt)
        {
            float up = (float)(1 - Math.Exp(-Options.Rise * dt)), upInTheOpen = (float)(1 - Math.Exp(-Options.RiseInTheOpen * dt)), most = (float)Options.Most;
            int B = CellGrid.B, BB = CellGrid.BB;
            // In the order of the blocks (from the lowest level up), each block's cells from its bottom layer up: a column goes up whole.
            foreach (int block in _smoke.Keys.ToList())
            {
                if (!_smoke.TryGetValue(block, out var cells))
                    continue;
                var g = GeoOf(block);
                _grid.BlockCorner(block, out int bx, out int by, out int bz);
                float[] aboveBlock = null;
                for (int i = 0; i < CellGrid.BBB; ++i)
                {
                    float s = cells[i];
                    if (s <= 1e-5f || !g.Inside[i])
                        continue;
                    float open = g.Up[i];
                    if (open <= .02f)
                        continue;
                    int lz = i / BB, z = bz + lz;
                    float rate = g.Sky[i] ? upInTheOpen : up;
                    if (z + 1 >= _grid.Nz)
                    {
                        // Out of the top of the cells: gone up.
                        cells[i] = s * (1 - rate);
                        continue;
                    }
                    float[] above;
                    int j;
                    if (lz + 1 < B)
                    {
                        above = cells;
                        j = i + BB;
                    }
                    else
                    {
                        above = aboveBlock ?? (aboveBlock = Cells(_grid.BlockOf(bx, by, z + 1)));
                        j = i % BB;
                    }
                    float room = Math.Max(0, most - above[j]);
                    float moved = Math.Min(s * rate * open, room);
                    if (moved <= 0)
                        continue;
                    cells[i] = s - moved;
                    above[j] += moved;
                }
            }
        }

        // Down through each column from the top, as Rise goes up: what has sunk into a cell goes on down in the same round.
        void Sink(double dt)
        {
            float down = (float)(1 - Math.Exp(-Options.Rise * dt)), downInTheOpen = (float)(1 - Math.Exp(-Options.RiseInTheOpen * dt)), most = (float)Options.Most;
            int B = CellGrid.B, BB = CellGrid.BB;
            foreach (int block in _smoke.Keys.Reverse().ToList())
            {
                if (!_smoke.TryGetValue(block, out var cells))
                    continue;
                var g = GeoOf(block);
                _grid.BlockCorner(block, out int bx, out int by, out int bz);
                if (bz == 0 && B > _grid.Nz)
                    continue;
                float[] belowBlock = null;
                Geo under = null;
                for (int i = CellGrid.BBB - 1; i >= 0; --i)
                {
                    float s = cells[i];
                    int lz = i / BB;
                    if (s <= 1e-5f || !g.Inside[i] || bz + lz == 0)
                        continue;
                    float[] below;
                    int j;
                    float open;
                    if (lz > 0)
                    {
                        below = cells;
                        j = i - BB;
                        open = g.Up[j];
                    }
                    else
                    {
                        int b = _grid.BlockOf(bx, by, bz - 1);
                        under = under ?? GeoOf(b);
                        j = i + CellGrid.BBB - BB;
                        open = under.Up[j];
                        if (open <= .02f)
                            continue;
                        below = belowBlock ?? (belowBlock = Cells(b));
                    }
                    if (open <= .02f)
                        continue;
                    float moved = Math.Min(s * (g.Sky[i] ? downInTheOpen : down) * open, Math.Max(0, most - below[j]));
                    if (moved <= 0)
                        continue;
                    cells[i] = s - moved;
                    below[j] += moved;
                }
            }
        }

        // Along each level to the neighbours, as much as the difference and the face between let it, all at once.
        // In the order the blocks came in (what follows goes through them so); found by the block's number (_deltaOf).
        readonly Dictionary<int, float[]> _delta = new Dictionary<int, float[]>();
        readonly float[][] _deltaOf;

        float[] Delta(int block)
        {
            var d = _deltaOf[block];
            if (d == null)
                _delta[block] = _deltaOf[block] = d = new float[CellGrid.BBB];
            return d;
        }

        // A neighbour of cell i of a block (dx, dy, dz one of ±1 on one axis): its block and index, and the face between's openness.
        (int Block, int Index, float Open) Next(int block, Geo g, int i, int dx, int dy, int dz)
        {
            int B = CellGrid.B;
            int lx = i % B + dx, ly = i / B % B + dy, lz = i / CellGrid.BB + dz;
            int nb = block, ni;
            if (lx < 0 || ly < 0 || lz < 0 || lx >= B || ly >= B || lz >= B)
            {
                _grid.BlockCorner(block, out int bx, out int by, out int bz);
                int x = bx + lx, y = by + ly, z = bz + lz;
                if (!_grid.Inside(x, y, z))
                    return (-1, 0, 0);
                nb = _grid.BlockOf(x, y, z);
                ni = CellGrid.Local(x, y, z);
            }
            else
                ni = (lz * B + ly) * B + lx;
            // A face is kept by the cell on its low side.
            var ng = nb == block ? g : GeoOf(nb);
            if (ng.Solid[ni])
                return (-1, 0, 0);
            float open = dx > 0 ? g.East[i] : dy > 0 ? g.North[i] : dz > 0 ? g.Up[i] : dx < 0 ? ng.East[ni] : dy < 0 ? ng.North[ni] : ng.Up[ni];
            return (nb, ni, open);
        }

        float Value(int block, int index) => _smoke.TryGetValue(block, out var cells) ? cells[index] : 0;

        /// <summary>The wind in the cells (none: still air): out of doors the smoke goes with it (Drift).</summary>
        public CellWind Wind;

        // What is given off this long (seconds), into the cells it is given in.
        void Give(double seconds)
        {
            foreach (var pair in _given)
            {
                long k = pair.Key;
                int x = (int)(k % _grid.Nx), y = (int)(k / _grid.Nx % _grid.Ny), z = (int)(k / ((long)_grid.Nx * _grid.Ny));
                Cells(_grid.BlockOf(x, y, z))[CellGrid.Local(x, y, z)] += (float)(pair.Value * seconds);
            }
        }

        // Carried by the wind, in a few steps of the round: each step, all of a cell's smoke where the wind is (out of doors, and
        // indoors where a draught goes through) goes the way the wind goes there, as far as it carries it in the step (at most
        // DriftCells), but no further than it can go that way (a wall, the eaves, a shut door: FreeIn), and lands shared among the
        // four cells round where it gets to (the cells' middles, on the level it got to; not past a wall); off the grid it is gone.
        // What is given off where the wind is is laid along the way it is carried in the step (a column trailing off, not puffs a
        // step apart). All the cells at once each step, from where they were: the same each time. A gale's steps are at most
        // MostDriftSteps a round (it then goes no faster).
        void Drift(double dt)
        {
            ++_drifts;
            var wind = Wind;
            var o = Options;
            double size = _grid.Size;
            double cellsPerRound = wind.Speed * o.Carried * dt / size;
            int steps = Math.Max(1, Math.Min(o.MostDriftSteps, (int)Math.Ceiling(cellsPerRound / o.DriftCells - 1e-9)));
            double perStep = cellsPerRound / steps;
            double sub = dt / steps;
            int B = CellGrid.B;
            // The cells carried: those holding some where the wind is, and each one smoke is carried into (from the step after).
            foreach (var (block, index) in _active)
                _markedOf[block][index] = false;
            _active.Clear();
            foreach (var pair in _smoke)
            {
                var g = GeoOf(pair.Key);
                var cells = pair.Value;
                _grid.BlockCorner(pair.Key, out int bx, out int by, out int bz);
                for (int i = 0; i < CellGrid.BBB; ++i)
                    if (cells[i] > 1e-3f && g.Inside[i] && !g.Solid[i] && WindIn(g, i, bx + i % B, by + i / B % B, bz + i / (B * B), wind) >= LeastCarries)
                        Mark(pair.Key, i);
            }
            for (int step = 0; step < steps; ++step)
            {
                ClearDelta();
                // Given off: where the wind is not, where it is; where it is, along the way it carries it this step.
                foreach (var pair in _given)
                {
                    long k = pair.Key;
                    int x = (int)(k % _grid.Nx), y = (int)(k / _grid.Nx % _grid.Ny), z = (int)(k / ((long)_grid.Nx * _grid.Ny));
                    int block = _grid.BlockOf(x, y, z), i = CellGrid.Local(x, y, z);
                    var g = GeoOf(block);
                    float amount = (float)(pair.Value * sub);
                    FlowIn(g, i, x, y, z, wind, out float fx, out float fy, out float fz);
                    double speed = Math.Sqrt(fx * fx + fy * fy + fz * fz);
                    double reach = speed >= LeastCarries ? Math.Min(perStep * speed, FreeIn(g, i, x, y, z, wind)) : 0;
                    if (reach < .5)
                    {
                        Delta(block)[i] += amount;
                        if (speed >= LeastCarries)
                            Mark(block, i);
                        continue;
                    }
                    int m = (int)Math.Ceiling(reach);
                    for (int j = 0; j < m; ++j)
                        Land(x, y, z, block, i, (j + .5) / m * reach, fx / speed, fy / speed, fz / speed, amount / m, false);
                }
                int count = _active.Count;
                int heldBlock = -1;
                float[] cells = null;
                Geo hg = null;
                int bx = 0, by = 0, bz = 0;
                for (int a = 0; a < count; ++a)
                {
                    var (block, i) = _active[a];
                    if (block != heldBlock)
                    {
                        heldBlock = block;
                        cells = _smoke.TryGetValue(block, out var held) ? held : null;
                        hg = GeoOf(block);
                        _grid.BlockCorner(block, out bx, out by, out bz);
                    }
                    if (cells == null)
                        continue;
                    float c = cells[i];
                    // Next to nothing (half what is let go as clear air) is not carried.
                    if (c <= 1e-3f)
                        continue;
                    int x = bx + i % B, y = by + i / B % B, z = bz + i / (B * B);
                    FlowIn(hg, i, x, y, z, wind, out float fx, out float fy, out float fz);
                    double speed = Math.Sqrt(fx * fx + fy * fy + fz * fz);
                    if (speed < LeastCarries)
                        continue;
                    double reach = Math.Min(perStep * speed, FreeIn(hg, i, x, y, z, wind));
                    if (reach < .05)
                        continue;
                    Land(x, y, z, block, i, reach, fx / speed, fy / speed, fz / speed, c, true);
                }
                Apply();
            }
        }

        // Smoke from a cell (x, y, z) landing so many cells along (ux, uy, uz) from its middle, shared among the four cells round
        // there on the level it got to (a share that would land in something solid, past a wall from where it got to, or under a roof
        // where no wind goes, stays where it was); `moved`: it was in the cell and leaves it.
        void Land(int x, int y, int z, int block, int i, double reach, double ux, double uy, double uz, float amount, bool moved)
        {
            double tx = x + .5 + ux * reach, ty = y + .5 + uy * reach, tz = z + .5 + uz * reach;
            int hx = (int)Math.Floor(tx), hy = (int)Math.Floor(ty), hz = (int)Math.Floor(tz);
            int x0 = (int)Math.Floor(tx - .5), y0 = (int)Math.Floor(ty - .5);
            double wx = tx - .5 - x0, wy = ty - .5 - y0;
            float stays = 0;
            for (int k = 0; k < 4; ++k)
            {
                int cx = x0 + (k & 1), cy = y0 + (k >> 1);
                float share = (float)(((k & 1) != 0 ? wx : 1 - wx) * ((k >> 1) != 0 ? wy : 1 - wy)) * amount;
                if (share <= 0)
                    continue;
                if (!_grid.Inside(cx, cy, hz))
                    continue;
                int nb = _grid.BlockOf(cx, cy, hz), ni = CellGrid.Local(cx, cy, hz);
                var ng = GeoOf(nb);
                // Nor is it blown under a roof where the wind does not go (a pocket under the eaves, a room with one door): still air
                // takes smoke only as it spreads. Dropped there, a chimney's whole column gathered thick under the eaves beside it.
                if (ng.Solid[ni] || !Reaches(hx, hy, hz, cx, cy) || !ng.Sky[ni] && WindIn(ng, ni, cx, cy, hz, Wind) < LeastCarries)
                {
                    stays += share;
                    continue;
                }
                Delta(nb)[ni] += share;
                Mark(nb, ni);
            }
            if (moved)
                Delta(block)[i] -= amount - stays;
            else if (stays > 0)
            {
                Delta(block)[i] += stays;
                Mark(block, i);
            }
        }

        // Whether air goes from a cell to one beside it on the same level (one step along x, y or both: either way round) through
        // faces at least half open.
        bool Reaches(int x, int y, int z, int tx, int ty)
        {
            if (tx == x && ty == y)
                return true;
            if (!_grid.Inside(x, y, z))
                return false;
            if (tx == x || ty == y)
                return OpenBetween(x, y, z, tx, ty);
            return OpenBetween(x, y, z, tx, y) && OpenBetween(tx, y, z, tx, ty) || OpenBetween(x, y, z, x, ty) && OpenBetween(x, ty, z, tx, ty);
        }

        bool OpenBetween(int x, int y, int z, int tx, int ty)
        {
            if (!_grid.Inside(tx, ty, z))
                return false;
            int lx = Math.Min(x, tx), ly = Math.Min(y, ty);
            var g = GeoOf(_grid.BlockOf(lx, ly, z));
            int li = CellGrid.Local(lx, ly, z);
            if (GeoOf(_grid.BlockOf(tx, ty, z)).Solid[CellGrid.Local(tx, ty, z)])
                return false;
            return (tx != x ? g.East[li] : g.North[li]) >= .5f;
        }

        // How far a cell's smoke can go the way the wind goes there (cells, up to DriftCells): to the first cell it cannot get into
        // (something solid, a face less than half open on the way: a wall, the eaves, a shut door), kept with its block for the flow.
        float FreeIn(Geo g, int i, int x, int y, int z, CellWind wind)
        {
            Fresh(g, x, y, wind);
            float free = g.Free[i];
            if (!float.IsNaN(free))
                return free;
            ++FreeWorkedOut;
            FlowIn(g, i, x, y, z, wind, out float fx, out float fy, out float fz);
            double speed = Math.Sqrt(fx * fx + fy * fy + fz * fz);
            double most = Options.DriftCells;
            free = (float)most;
            if (speed > 0)
            {
                double ux = fx / speed, uy = fy / speed, uz = fz / speed;
                int px = x, py = y, pz = z;
                for (double t = .5; t <= most; t += .5)
                {
                    int cx = (int)Math.Floor(x + .5 + ux * t), cy = (int)Math.Floor(y + .5 + uy * t), cz = (int)Math.Floor(z + .5 + uz * t);
                    if (cx == px && cy == py && cz == pz)
                        continue;
                    // Off the grid it goes on (and is gone); into the ground, or something in the way, it stops.
                    if (!_grid.Inside(cx, cy, cz) && cz >= 0)
                        break;
                    if (!_grid.Inside(cx, cy, cz) || !Passes(px, py, pz, cx, cy, cz))
                    {
                        free = (float)Math.Max(0, t - .5);
                        break;
                    }
                    px = cx;
                    py = cy;
                    pz = cz;
                }
            }
            g.Free[i] = free;
            return free;
        }

        // Whether air goes from a cell into one next to it (along any of the axes, or more than one at once: some way round).
        bool Passes(int x, int y, int z, int tx, int ty, int tz)
        {
            if (Solid(tx, ty, tz))
                return false;
            if (tz == z)
                return Reaches(x, y, z, tx, ty);
            // Up or down first, then along; or along, then up or down.
            bool vertical(int ax, int ay)
            {
                int lz = Math.Min(z, tz);
                if (Solid(ax, ay, z) || Solid(ax, ay, tz))
                    return false;
                var g = GeoOf(_grid.BlockOf(ax, ay, lz));
                return g.Up[CellGrid.Local(ax, ay, lz)] >= .5f;
            }
            return vertical(x, y) && Reaches(x, y, tz, tx, ty) || Reaches(x, y, z, tx, ty) && vertical(tx, ty);
        }

        // The cells the wind carries smoke from this round (Drift), in the order they were found, and which are among them.
        readonly List<(int Block, int Index)> _active = new List<(int, int)>();
        readonly bool[][] _markedOf;

        void Mark(int block, int index)
        {
            var marks = _markedOf[block] ?? (_markedOf[block] = new bool[CellGrid.BBB]);
            if (marks[index])
                return;
            marks[index] = true;
            _active.Add((block, index));
        }


        static readonly (int, int, int)[] Level = { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0) };

        void Spread(double dt)
        {
            float share = (float)Math.Min(.2, 1 - Math.Exp(-Options.Spread * dt)), shareInTheOpen = (float)Math.Min(.2, 1 - Math.Exp(-Options.SpreadInTheOpen * dt));
            ClearDelta();
            foreach (var pair in _smoke)
            {
                int block = pair.Key;
                var cells = pair.Value;
                var g = GeoOf(block);
                for (int i = 0; i < CellGrid.BBB; ++i)
                {
                    float s = cells[i];
                    if (s <= 1e-5f || !g.Inside[i])
                        continue;
                    float mine = g.Sky[i] ? shareInTheOpen : share;
                    foreach (var (dx, dy, dz) in Level)
                    {
                        var (nb, ni, open) = Next(block, g, i, dx, dy, dz);
                        if (nb < 0 || open <= .02f)
                            continue;
                        float other = nb == block ? cells[ni] : Value(nb, ni);
                        if (other >= s)
                            continue;
                        float moved = (s - other) * mine * open;
                        Delta(block)[i] -= moved;
                        Delta(nb)[ni] += moved;
                    }
                }
            }
            Apply();
        }

        // The changes made ready for another pass: the arrays kept (blocks let go drop theirs), zeroed.
        void ClearDelta()
        {
            List<int> gone = null;
            foreach (var pair in _delta)
            {
                if (!_smoke.ContainsKey(pair.Key))
                    (gone ?? (gone = new List<int>())).Add(pair.Key);
                else
                    Array.Clear(pair.Value, 0, CellGrid.BBB);
            }
            if (gone != null)
                foreach (int b in gone)
                {
                    _delta.Remove(b);
                    _deltaOf[b] = null;
                }
        }

        void Apply()
        {
            foreach (var pair in _delta)
            {
                var cells = Cells(pair.Key);
                var d = pair.Value;
                for (int i = 0; i < CellGrid.BBB; ++i)
                    if (d[i] != 0)
                        cells[i] = Math.Max(0, cells[i] + d[i]);
            }
        }

        static readonly (int, int, int)[] Round6 = { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };
        readonly (int Block, int Index)[] _to = new (int, int)[6];
        readonly double[] _weight = new double[6];

        // What is more than a cell holds pushed out to its open neighbours, every way (down less: hot smoke pushes up and along far
        // sooner), the more to those with room: a full room's smoke goes out of its door before it comes down to the floor. A few
        // passes, each all at once.
        void PushOver()
        {
            float most = (float)Options.Most, push = (float)Options.Push;
            for (int pass = 0; pass < Options.PushPasses; ++pass)
            {
                ClearDelta();
                bool any = false;
                foreach (var pair in _smoke)
                {
                    int block = pair.Key;
                    var cells = pair.Value;
                    Geo g = null;
                    for (int i = 0; i < CellGrid.BBB; ++i)
                    {
                        float s = cells[i];
                        if (s <= most * 1.001f)
                            continue;
                        g = g ?? GeoOf(block);
                        if (!g.Inside[i])
                            continue;
                        int n = 0;
                        double total = 0;
                        foreach (var (dx, dy, dz) in Round6)
                        {
                            var (nb, ni, open) = Next(block, g, i, dx, dy, dz);
                            if (nb < 0 || open <= .02f)
                                continue;
                            float other = nb == block ? cells[ni] : Value(nb, ni);
                            _to[n] = (nb, ni);
                            _weight[n] = open * (dz < 0 ? Options.Down : 1) * (.2 + Math.Max(0, most - other));
                            total += _weight[n];
                            ++n;
                        }
                        if (total <= 0)
                            continue;
                        any = true;
                        float away = (s - most) * push;
                        Delta(block)[i] -= away;
                        for (int k = 0; k < n; ++k)
                            Delta(_to[k].Block)[_to[k].Index] += (float)(away * _weight[k] / total);
                    }
                }
                if (!any)
                    return;
                Apply();
            }
        }

        // Thinned out: fast under the open sky, slowly indoors; a block with next to none left (and nothing given off in it) let go.
        void Thin(double dt)
        {
            float sky = (float)Math.Exp(-Options.SkyLoss * dt), indoors = (float)Math.Exp(-Options.IndoorLoss * dt);
            var given = new HashSet<int>();
            foreach (long k in _given.Keys)
            {
                int x = (int)(k % _grid.Nx), y = (int)(k / _grid.Nx % _grid.Ny), z = (int)(k / ((long)_grid.Nx * _grid.Ny));
                given.Add(_grid.BlockOf(x, y, z));
            }
            var empty = new List<int>();
            var wind = Wind;
            double mixing = wind == null ? 0 : Options.WindMixes * wind.Speed;
            foreach (var pair in _smoke)
            {
                var cells = pair.Value;
                var g = GeoOf(pair.Key);
                double sum = 0;
                int bx = -1, by = 0, bz = 0, B = CellGrid.B;
                for (int i = 0; i < CellGrid.BBB; ++i)
                {
                    if (cells[i] <= 0)
                        continue;
                    float keep = g.Sky[i] ? sky : indoors;
                    // In the wind out of doors it is mixed into the air faster, the harder it blows there; in a lee no less than at
                    // half the town's wind (the wind eddies there: it is still on the whole, not calm).
                    if (mixing > 0 && g.Sky[i])
                    {
                        if (bx < 0)
                            _grid.BlockCorner(pair.Key, out bx, out by, out bz);
                        keep *= (float)Math.Exp(-mixing * Math.Max(.5, WindIn(g, i, bx + i % B, by + i / B % B, bz + i / (B * B), wind)) * dt);
                    }
                    cells[i] *= keep;
                    if (cells[i] < 2e-3f)
                        cells[i] = 0;
                    sum += cells[i];
                }
                if (sum < Options.Gone && !given.Contains(pair.Key))
                    empty.Add(pair.Key);
            }
            foreach (int b in empty)
                _smoke.Remove(b);
        }

        /// <summary>Takes the smoke of another, of the town as it was cut before: where it hung (what gives it off is set again each step).</summary>
        public void Carry(CellSmoke from)
        {
            var shift = CellShift.Between(from._grid, _grid);
            foreach (var pair in from._smoke)
            {
                from._grid.BlockCorner(pair.Key, out int bx, out int by, out int bz);
                for (int l = 0; l < CellGrid.BBB; ++l)
                {
                    float v = pair.Value[l];
                    int x = bx + l % CellGrid.B + shift.X, y = by + l / CellGrid.B % CellGrid.B + shift.Y, z = bz + l / CellGrid.BB + shift.Z;
                    if (v != 0 && _grid.Inside(x, y, z) && _grid.FillOf(x, y, z) == 0)
                        Cells(_grid.BlockOf(x, y, z))[CellGrid.Local(x, y, z)] = v;
                }
            }
            _sinceGivenIndoors = from._sinceGivenIndoors;
        }

        const string Magic = "GGSMOKE2", MagicBefore = "GGSMOKE1";

        /// <summary>Writes where the smoke is (the blocks holding any) and what is given off.</summary>
        public void Save(Stream stream)
        {
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true))
            {
                w.Write(Magic);
                w.Write(_smoke.Count);
                foreach (var pair in _smoke)
                {
                    w.Write(pair.Key);
                    foreach (float v in pair.Value)
                        w.Write(v);
                }
                w.Write(_given.Count);
                foreach (var pair in _given)
                {
                    w.Write(pair.Key);
                    w.Write(pair.Value);
                }
                w.Write(_sinceGivenIndoors);
            }
        }

        /// <summary>Takes up what Save wrote.</summary>
        public void Load(Stream stream)
        {
            using (var r = new BinaryReader(stream, System.Text.Encoding.UTF8, true))
            {
                string magic = r.ReadString();
                if (magic != Magic && magic != MagicBefore)
                    throw new InvalidDataException("not a town's smoke");
                _smoke.Clear();
                _given.Clear();
                int count = r.ReadInt32();
                for (int i = 0; i < count; ++i)
                {
                    int block = r.ReadInt32();
                    var cells = new float[CellGrid.BBB];
                    for (int c = 0; c < cells.Length; ++c)
                        cells[c] = r.ReadSingle();
                    if (block < 0 || block >= _grid.Blocks)
                        throw new InvalidDataException("a block the grid has not: " + block);
                    _smoke[block] = cells;
                }
                count = r.ReadInt32();
                for (int i = 0; i < count; ++i)
                {
                    long k = r.ReadInt64();
                    _given[k] = r.ReadDouble();
                }
                // Kept before it was: as though something had just burnt indoors (its smoke gone through round by round a while).
                _sinceGivenIndoors = magic == Magic ? r.ReadDouble() : 0;
            }
        }
    }
}
