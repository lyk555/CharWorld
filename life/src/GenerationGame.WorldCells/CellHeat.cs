using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GenerationGame.WorldCells
{
    public sealed class CellHeatOptions
    {
        /// <summary>How fast still air evens out between two neighbouring cells (a share of the difference a second).</summary>
        public double Mixing = 1.0 / 120;
        /// <summary>Warm air rising: through the open part of a face between two air cells, when the lower is the warmer, this many times as much.</summary>
        public double Rise = 3;
        /// <summary>How fast a cell with sky over it gives its warmth up to the sky (a share a second).</summary>
        public double SkyLoss = 1.0 / 300;
        /// <summary>A block whose cells all changed less than this (degrees) over a step is quiet.</summary>
        public double Quiet = .01;
        /// <summary>Quiet steps in a row before a block sleeps (keeps what it holds and is not worked out until something near it changes).</summary>
        public int SleepAfter = 3;
        /// <summary>A block holding less than this everywhere (degrees) and with nothing heating it is let go.</summary>
        public double Gone = .002;
        /// <summary>Warm air carried up through the open part of an upward face: a share of that face's conductance for each degree the lower cell is warmer than outdoors.</summary>
        public double Lift = .5;
        /// <summary>Warm air sinks instead: Rise and Lift work downward (a world's own law, LifeRules.HeatRises).</summary>
        public bool Sinks;
        /// <summary>A sleeping block is caught up in one long step after this many world seconds.</summary>
        public double SlowEvery = 15 * 60;
        /// <summary>How many times the long step goes round (more: nearer what it would be worked out minute by minute).</summary>
        public int SlowIterations = 6;
        /// <summary>
        /// Work the awake blocks out in many short steps forward (true: as close to the heat's own pace as it gets, and dear: a step a
        /// few seconds long) or in one step back, gone round FastIterations times (false, the default: steady for any length, so a step
        /// is the whole of what is asked; the heat spreads a few cells a step, and what it settles to is the same).
        /// </summary>
        public bool Explicit;
        /// <summary>How many times the one step back goes round for the awake blocks.</summary>
        public int FastIterations = 4;
        /// <summary>
        /// Each time round, how far past the value worked out to go (over-relaxation; 1 just to it). The air of a room evens out in
        /// minutes, a step is half an hour: going round just to the value, the warmth spreads a cell a round and a room takes hours
        /// to warm (5 to 8 degrees short of the steps forward of an evening, in a stone house by a hearth); at 1.9, four rounds come
        /// within a degree of them.
        /// </summary>
        public double Over = 1.9;
        /// <summary>Development: no block ever sleeps (to compare with: sleeping must not change what comes out by more than a little).</summary>
        public bool NeverSleep;
        /// <summary>Work the blocks out on several threads (the same to the last bit as on one: each block reads only what was before).</summary>
        public bool Parallel = true;
        /// <summary>
        /// The wind carrying warmth out of a house (CellHeat.Wind): through a face with a roof over it on at least one side (a doorway, a
        /// room), the air either side evens out this share a second for each metre a second of wind going through it. 1 is the air
        /// itself carried through (a metre of air through a square metre's face in a second is a cell's air). Out of doors the wind
        /// carries nothing here: the weather's air is already there, and a fire's heat leans with the wind by its own rule (CellFire).
        /// </summary>
        public double Draught = 1;
    }

    /// <summary>
    /// Heat in a town's cells (Docs/WorldPhysics_Plan_20261210.md 7.1, 7.6): kept as how much warmer each cell is than the weather makes
    /// it (outdoors at this hour), so a cell nothing heats holds 0 and nothing is kept for it, and the day getting colder changes
    /// nothing here. Only blocks where something is changing are worked out (“只算在变的地方”): a fire lit wakes its block, heat
    /// going out from it wakes the next ones, a block that has settled sleeps holding what it settled at. The same whether the player
    /// is there or not; the same each time (each step reads only what was before it).
    /// </summary>
    public sealed class CellHeat
    {
        const int B = CellGrid.B, BB = CellGrid.BB, BBB = CellGrid.BBB;


        readonly CellGrid _grid;
        public readonly CellHeatOptions Options;
        readonly Dictionary<int, State> _state = new Dictionary<int, State>();
        readonly Dictionary<int, Coefficients> _coefficients = new Dictionary<int, Coefficients>();
        int _gridChanges;
        // By name: what heats a cell is added up in the same order however the sources came and went (and after Load).
        readonly SortedDictionary<string, Source> _sources = new SortedDictionary<string, Source>(StringComparer.Ordinal);
        readonly HashSet<int> _poked = new HashSet<int>();
        // Faces this world has changed from the grid's (a door shut, a wall burnt through): the grid is shared by every world of a
        // scene, what happens to its faces is each world's own.
        readonly Dictionary<long, (double Open, ushort Wall)> _faces = new Dictionary<long, (double, ushort)>();

        long FaceKey(int x, int y, int z, CellFace face) => (((long)z * _grid.Ny + y) * _grid.Nx + x) * 3 + (int)face;

        /// <summary>
        /// Changes a face for this world only (a door shut or opened, a wall burnt through): how open it is and what closes the rest.
        /// The blocks either side are worked out again.
        /// </summary>
        public void SetFace(int x, int y, int z, CellFace face, double open, int wall)
        {
            if (!_grid.Inside(x, y, z))
                return;
            long key = FaceKey(x, y, z, face);
            var value = (Math.Max(0, Math.Min(1, open)), (ushort)wall);
            if (_faces.TryGetValue(key, out var was) && was == value)
                return;
            _faces[key] = value;
            FaceMoved(x, y, z);
            Poke(x, y, z);
        }

        /// <summary>Gives a face back to the grid's.</summary>
        public void ClearFace(int x, int y, int z, CellFace face)
        {
            if (_faces.Remove(FaceKey(x, y, z, face)))
            {
                FaceMoved(x, y, z);
                Poke(x, y, z);
            }
        }

        // The blocks whose faces changed (a face of a cell, the block and the ones round it), till someone takes them (FacesMoved).
        readonly HashSet<int> _facesMoved = new HashSet<int>();

        void FaceMoved(int x, int y, int z)
        {
            int b = _grid.BlockOf(x, y, z);
            _facesMoved.Add(b);
            foreach (int n in Neighbours(b))
                _facesMoved.Add(n);
        }

        /// <summary>The blocks whose faces have changed since the last asked (what keeps the faces to hand looks at them again).</summary>
        public List<int> FacesMoved()
        {
            var moved = _facesMoved.OrderBy(b => b).ToList();
            _facesMoved.Clear();
            return moved;
        }

        /// <summary>The faces this world has changed from the grid's (CellGrid's key: ((z × Ny + y) × Nx + x) × 3 + face) and how open each is.</summary>
        public IEnumerable<KeyValuePair<long, double>> ChangedFaces
        {
            get
            {
                foreach (var pair in _faces)
                    yield return new KeyValuePair<long, double>(pair.Key, pair.Value.Open);
            }
        }

        /// <summary>How open a face is in this world, and what closes the rest.</summary>
        public double OpenOf(int x, int y, int z, CellFace face, out ushort wall)
        {
            if (_grid.Inside(x, y, z) && _faces.TryGetValue(FaceKey(x, y, z, face), out var mine))
            {
                wall = mine.Wall;
                return mine.Open;
            }
            return _grid.OpenOf(x, y, z, face, out wall);
        }

        sealed class State
        {
            public float[] Now = new float[BBB], Next = new float[BBB];
            public readonly float[] Start = new float[BBB];
            public bool Awake;
            public int Quiet;
            /// <summary>The pass it is being worked out in (its Start is that pass's).</summary>
            public int Pass;
            /// <summary>World seconds since it was last worked out.</summary>
            public double Behind;

            public void Swap()
            {
                var t = Now;
                Now = Next;
                Next = t;
            }
        }

        // Per cell: conductance to -X, +X, -Y, +Y; down (closed part, open part), up (closed part, open part); 1 / heat capacity; sky loss.
        sealed class Coefficients
        {
            public readonly float[] G = new float[8 * BBB];
            public readonly float[] InverseCapacity = new float[BBB];
            public readonly float[] Sky = new float[BBB];
            // G without the wind (null till the wind has blown here), and the wind it was last blown with: its flow's version over
            // the block (-1: none) and how hard it carries (Blow).
            public float[] Still;
            public int Blown = -1;
            public double BlownAt;
        }

        /// <summary>
        /// The wind in the cells (null: none), carrying warmth out of a house where it goes through it (Options.Draught): a room with a
        /// door open each side cools fast in a wind, one with a single door hardly (no air goes through it). Set by the world, with
        /// its flow worked out before each step.
        /// </summary>
        public CellWind Wind;

        sealed class Source
        {
            public int X, Y, Z;
            public double Power;
            /// <summary>A flame: heat into the cell as Pull × (Toward − what the cell is), so the cell is never warmed past Toward by it.</summary>
            public double Pull, Toward;
        }

        /// <summary>Blocks being worked out (awake), held (something kept for them) and worked out in the last step.</summary>
        public int Awake => _state.Values.Count(s => s.Awake);
        public int Held => _state.Count;

        /// <summary>The blocks holding heat now, in order (where something may be warming: the fire looks only there).</summary>
        public List<int> HeldBlocks() => _state.Keys.OrderBy(b => b).ToList();
        public int LastStepped { get; private set; }
        public int LastSubsteps { get; private set; }
        /// <summary>Cells worked out, all steps together (a cell counted once a substep).</summary>
        public long CellUpdates { get; private set; }

        public CellHeat(CellGrid grid, CellHeatOptions options = null)
        {
            _grid = grid ?? throw new ArgumentNullException(nameof(grid));
            Options = options ?? new CellHeatOptions();
            _gridChanges = grid.Changes;
        }

        /// <summary>
        /// No cell is warmer than this over the weather (degrees; infinity: no bound). While something burns, the flames' heat: warm air
        /// carried up into a room shut overhead gathers under its ceiling (what makes the top of a room by a hearth the warmest), but the
        /// air of a room on fire is no hotter than its flames (CellFire sets it).
        /// </summary>
        public double Hottest = double.PositiveInfinity;

        /// <summary>How much warmer a cell is than the weather makes it (degrees).</summary>
        public double ExcessAt(int x, int y, int z) =>
            _grid.Inside(x, y, z) && _state.TryGetValue(_grid.BlockOf(x, y, z), out var s) ? s.Now[CellGrid.Local(x, y, z)] : 0;

        /// <summary>The most any cell of a block is warmer than the weather (0 for a block holding nothing).</summary>
        public double MostIn(int block)
        {
            if (!_state.TryGetValue(block, out var s))
                return 0;
            float most = 0;
            foreach (float v in s.Now)
                if (v > most)
                    most = v;
            return most;
        }

        /// <summary>A cell's temperature, given the outdoor temperature the weather makes at this hour.</summary>
        public double TemperatureAt(int x, int y, int z, double outdoors) => outdoors + ExcessAt(x, y, z);

        /// <summary>The heat as it stands now, kept to read while this goes on being stepped (on another thread, say).</summary>
        public CellHeatFrozen Freeze()
        {
            var now = new Dictionary<int, float[]>(_state.Count);
            foreach (var pair in _state)
                now[pair.Key] = (float[])pair.Value.Now.Clone();
            return new CellHeatFrozen(_grid, now);
        }

        /// <summary>
        /// Something heating a cell (a hearth's fire, a stove, a lamp), in degrees a second it would warm a cell of air by on its own;
        /// 0 or less takes it away. Changing it wakes its block.
        /// </summary>
        public void SetSource(string id, int x, int y, int z, double power)
        {
            if (!_grid.Inside(x, y, z))
                return;
            _sources.TryGetValue(id, out var old);
            if (power <= 0)
            {
                if (old == null)
                    return;
                _sources.Remove(id);
                _poked.Add(_grid.BlockOf(old.X, old.Y, old.Z));
                return;
            }
            if (old != null && old.X == x && old.Y == y && old.Z == z && old.Power == power && old.Pull == 0)
                return;
            if (old != null)
                _poked.Add(_grid.BlockOf(old.X, old.Y, old.Z));
            _sources[id] = new Source { X = x, Y = y, Z = z, Power = power };
            _poked.Add(_grid.BlockOf(x, y, z));
        }

        /// <summary>
        /// A flame in a cell (something burning): it gives the cell pull × (toward − the cell's excess) degrees a second, so it heats
        /// a cold cell as fast as the fire gives heat and never past the flame's own temperature (toward, as an excess over outdoors).
        /// Worked out with the step (a big fire in a small cell does not overshoot). pull 0 or less takes it away.
        /// </summary>
        public void SetFlame(string id, int x, int y, int z, double pull, double toward)
        {
            if (!_grid.Inside(x, y, z))
                return;
            if (pull <= 0)
            {
                SetSource(id, x, y, z, 0);
                return;
            }
            _sources.TryGetValue(id, out var old);
            if (old != null && old.X == x && old.Y == y && old.Z == z && old.Power == 0 && old.Pull == pull && old.Toward == toward)
                return;
            if (old != null)
                _poked.Add(_grid.BlockOf(old.X, old.Y, old.Z));
            _sources[id] = new Source { X = x, Y = y, Z = z, Pull = pull, Toward = toward };
            _poked.Add(_grid.BlockOf(x, y, z));
        }

        /// <summary>
        /// Takes heat out of a cell (water thrown on a fire boiling away): down by up to `degrees`, not below what the weather makes
        /// it. Wakes its block.
        /// </summary>
        public void TakeHeat(int x, int y, int z, double degrees)
        {
            if (!_grid.Inside(x, y, z) || degrees <= 0)
                return;
            int b = _grid.BlockOf(x, y, z);
            if (!_state.TryGetValue(b, out var s))
                return;
            int l = CellGrid.Local(x, y, z);
            s.Now[l] = (float)Math.Max(0, s.Now[l] - degrees);
            s.Awake = true;
            s.Quiet = 0;
            _poked.Add(b);
        }

        /// <summary>Wakes the block a cell is in and those beside it (a door opened, a wall burnt through, a window shut).</summary>
        public void Poke(int x, int y, int z)
        {
            if (!_grid.Inside(x, y, z))
                return;
            int b = _grid.BlockOf(x, y, z);
            _poked.Add(b);
            _coefficients.Remove(b);
            foreach (int n in Neighbours(b))
            {
                _poked.Add(n);
                _coefficients.Remove(n);
            }
        }

        IEnumerable<int> Neighbours(int b)
        {
            int bx = b % _grid.Bx, by = b / _grid.Bx % _grid.By, bz = b / (_grid.Bx * _grid.By);
            if (bx > 0) yield return b - 1;
            if (bx < _grid.Bx - 1) yield return b + 1;
            if (by > 0) yield return b - _grid.Bx;
            if (by < _grid.By - 1) yield return b + _grid.Bx;
            if (bz > 0) yield return b - _grid.Bx * _grid.By;
            if (bz < _grid.Bz - 1) yield return b + _grid.Bx * _grid.By;
        }

        /// <summary>The longest substep that keeps the working out steady (seconds).</summary>
        public double LongestSubstep
        {
            get
            {
                double k = Options.Mixing;
                double air = k * (4 + 2 * Math.Max(1, Options.Rise) + Options.Lift) + Options.SkyLoss;
                if (Wind != null)
                    air += 6 * CellWind.Most * Wind.Speed * Options.Draught;
                double least = CellProperty.HeatCapacity.Least;
                double solid = 6 * k / least;
                return .5 / Math.Max(air, solid);
            }
        }

        /// <summary>
        /// Lets the heat go on for some seconds of the world's time (once a world minute is plenty while nothing burns). The awake blocks
        /// and those beside them are worked out in substeps short enough to stay steady; each is then awake if it changed, asleep after
        /// a few quiet steps. A block asleep is not worked out until something beside it wakes, or until it has slept SlowEvery: then it
        /// is caught up in one long step (“算得稀”), so what drifts slowly (a warm floor cooling for days) still drifts; it wakes if it
        /// changed more than a little a minute. A block holding next to nothing is let go.
        /// </summary>
        public void Step(double seconds)
        {
            if (seconds <= 0)
                return;
            if (_gridChanges != _grid.Changes)
            {
                _coefficients.Clear();
                _gridChanges = _grid.Changes;
            }
            var stepping = new SortedSet<int>(_poked);
            _poked.Clear();
            foreach (var pair in _state)
                if (pair.Value.Awake || Options.NeverSleep)
                {
                    stepping.Add(pair.Key);
                    foreach (int n in Neighbours(pair.Key))
                        stepping.Add(n);
                }
            LastStepped = stepping.Count;
            LastSubsteps = 0;
            if (stepping.Count > 0)
            {
                var blocks = stepping.ToArray();
                var work = Prepare(blocks);
                int substeps = Options.Explicit ? (int)Math.Ceiling(seconds / LongestSubstep) : Math.Max(1, Options.FastIterations);
                float dt = (float)(Options.Explicit ? seconds / substeps : seconds);
                for (int k = 0; k < substeps; ++k)
                    if (Options.Explicit)
                    {
                        For(blocks.Length, i => Explicit(work, i, dt));
                        foreach (var st in work.States)
                            st.Swap();
                    }
                    else
                        Round(work, dt, null);
                LastSubsteps = substeps;
                CellUpdates += (long)substeps * blocks.Length * BBB;
                for (int i = 0; i < blocks.Length; ++i)
                    Settle(blocks[i], work.States[i], work.Powers[i], seconds);
            }
            // The rest held fall behind; those behind long enough are caught up together.
            var slow = new List<int>();
            foreach (var pair in _state)
                if (!stepping.Contains(pair.Key) && (pair.Value.Behind += seconds) >= Options.SlowEvery)
                    slow.Add(pair.Key);
            if (slow.Count == 0)
                return;
            slow.Sort();
            var slowBlocks = slow.ToArray();
            var late = Prepare(slowBlocks);
            var behind = late.States.Select(s => (float)s.Behind).ToArray();
            for (int k = 0; k < Options.SlowIterations; ++k)
                Round(late, 0, behind);
            CellUpdates += (long)Options.SlowIterations * slowBlocks.Length * BBB;
            for (int i = 0; i < slowBlocks.Length; ++i)
                Settle(slowBlocks[i], late.States[i], late.Powers[i], behind[i]);
        }

        void For(int count, Action<int> work)
        {
            if (Options.Parallel && count > 1)
                System.Threading.Tasks.Parallel.For(0, count, work);
            else
                for (int i = 0; i < count; ++i)
                    work(i);
        }

        // What a pass works on: each block's state, coefficients and heating, and the states beside it (null where nothing is held: 0).
        sealed class Pass
        {
            public int Stamp;
            public State[] States;
            public Coefficients[] Coefficients;
            public float[][] Powers;
            /// <summary>Flames' pulls on each cell (null where there are none): heat in is Powers − Pulls × the cell.</summary>
            public float[][] Pulls;
            public State[] Around;
        }

        int _passes;

        // The cells under a block's bottom as they were when the step began (warm air is carried up from a cell by what it was then:
        // taken out of it and put into the one above by the same rule, so nothing is made or lost on the way).
        // Likewise which way air rises through a face (faster up from the warmer below) is decided by the step's beginning: each step
        // is then one fixed set of equations, which going round settles on.
        static float[] StartOf(Pass pass, int i, int side)
        {
            var next = pass.Around[6 * i + side];
            return next == null ? null : next.Pass == pass.Stamp ? next.Start : next.Now;
        }

        Pass Prepare(int[] blocks)
        {
            var heated = new Dictionary<int, float[]>();
            var pulled = new Dictionary<int, float[]>();
            var inSet = new HashSet<int>(blocks);
            foreach (var source in _sources.Values)
            {
                int b = _grid.BlockOf(source.X, source.Y, source.Z);
                if (!inSet.Contains(b))
                    continue;
                if (!heated.TryGetValue(b, out var power))
                    heated[b] = power = new float[BBB];
                int l = CellGrid.Local(source.X, source.Y, source.Z);
                power[l] += (float)(source.Power + source.Pull * source.Toward);
                if (source.Pull > 0)
                {
                    if (!pulled.TryGetValue(b, out var pull))
                        pulled[b] = pull = new float[BBB];
                    pull[l] += (float)source.Pull;
                }
            }
            var pass = new Pass
            {
                Stamp = ++_passes, States = new State[blocks.Length], Coefficients = new Coefficients[blocks.Length], Powers = new float[blocks.Length][],
                Pulls = new float[blocks.Length][], Around = new State[6 * blocks.Length],
            };
            for (int i = 0; i < blocks.Length; ++i)
            {
                int b = blocks[i];
                if (!_state.TryGetValue(b, out var s))
                    _state[b] = s = new State();
                Array.Copy(s.Now, s.Start, BBB);
                s.Pass = pass.Stamp;
                pass.States[i] = s;
                pass.Coefficients[i] = CoefficientsOf(b);
                heated.TryGetValue(b, out pass.Powers[i]);
                pulled.TryGetValue(b, out pass.Pulls[i]);
            }
            var holders = new int[6];
            for (int i = 0; i < blocks.Length; ++i)
            {
                NeighbourBlocks(blocks[i], holders, 0);
                for (int d = 0; d < 6; ++d)
                    pass.Around[6 * i + d] = holders[d] >= 0 && _state.TryGetValue(holders[d], out var n) ? n : null;
            }
            return pass;
        }

        void Settle(int block, State s, float[] power, double seconds)
        {
            // Quiet is a change a minute; a long step is measured the same.
            double quiet = Options.Quiet * Math.Max(1, seconds / 60);
            s.Behind = 0;
            float change = 0, most = 0;
            for (int c = 0; c < BBB; ++c)
            {
                change = Math.Max(change, Math.Abs(s.Now[c] - s.Start[c]));
                most = Math.Max(most, Math.Abs(s.Now[c]));
            }
            if (change > quiet)
            {
                s.Awake = true;
                s.Quiet = 0;
            }
            else if (++s.Quiet >= Options.SleepAfter)
                s.Awake = false;
            if (most < Options.Gone && power == null)
                _state.Remove(block);
        }

        void NeighbourBlocks(int b, int[] into, int at)
        {
            int bx = b % _grid.Bx, by = b / _grid.Bx % _grid.By, bz = b / (_grid.Bx * _grid.By);
            int layer = _grid.Bx * _grid.By;
            into[at] = bx > 0 ? b - 1 : -1;
            into[at + 1] = bx < _grid.Bx - 1 ? b + 1 : -1;
            into[at + 2] = by > 0 ? b - _grid.Bx : -1;
            into[at + 3] = by < _grid.By - 1 ? b + _grid.Bx : -1;
            into[at + 4] = bz > 0 ? b - layer : -1;
            into[at + 5] = bz < _grid.Bz - 1 ? b + layer : -1;
        }

        /// <summary>The six neighbours of a cell as they are before this substep (0 outside or where nothing is held): -X, +X, -Y, +Y, below, above.</summary>
        static void Around(Pass pass, int i, int l, float[] e, out float w, out float ea, out float so, out float no, out float be, out float ab)
        {
            int lx = l % B, ly = l / B % B, lz = l / BB;
            var a = pass.Around;
            int at = 6 * i;
            w = lx > 0 ? e[l - 1] : a[at] != null ? a[at].Now[l + B - 1] : 0;
            ea = lx < B - 1 ? e[l + 1] : a[at + 1] != null ? a[at + 1].Now[l - (B - 1)] : 0;
            so = ly > 0 ? e[l - B] : a[at + 2] != null ? a[at + 2].Now[l + BB - B] : 0;
            no = ly < B - 1 ? e[l + B] : a[at + 3] != null ? a[at + 3].Now[l - (BB - B)] : 0;
            be = lz > 0 ? e[l - BB] : a[at + 4] != null ? a[at + 4].Now[l + BBB - BB] : 0;
            ab = lz < B - 1 ? e[l + BB] : a[at + 5] != null ? a[at + 5].Now[l - (BBB - BB)] : 0;
        }

        // Heat through the faces: even mixing (faster upward when the lower is warmer), and warm air carried up through the open part of
        // an upward face (Lift: a share of the open conductance for each degree it is warmer than outdoors), so the top of a room is warmest.
        void Explicit(Pass pass, int i, float dt)
        {
            var s = pass.States[i];
            var co = pass.Coefficients[i];
            float[] e = s.Now, next = s.Next, g = co.G, inverse = co.InverseCapacity, sky = co.Sky, power = pass.Powers[i], pulls = pass.Pulls[i];
            float rise = (float)Options.Rise, lift = (float)Options.Lift, hottest = (float)Math.Min(float.MaxValue, Hottest);
            bool sinks = Options.Sinks;
            for (int l = 0; l < BBB; ++l)
            {
                Around(pass, i, l, e, out float w, out float ea, out float so, out float no, out float be, out float ab);
                float c = e[l];
                int o = 8 * l;
                float sum = g[o] * (w - c) + g[o + 1] * (ea - c) + g[o + 2] * (so - c) + g[o + 3] * (no - c)
                    + (g[o + 4] + g[o + 5] * ((sinks ? c > be : be > c) ? rise : 1)) * (be - c) + (g[o + 6] + g[o + 7] * ((sinks ? ab > c : c > ab) ? rise : 1)) * (ab - c)
                    + lift * (sinks ? g[o + 7] * Math.Max(0, ab) - g[o + 5] * Math.Max(0, c) : g[o + 5] * Math.Max(0, be) - g[o + 7] * Math.Max(0, c));
                float heat = (power != null ? power[l] : 0) - (pulls != null ? pulls[l] * c : 0);
                next[l] = Math.Min(hottest, c + dt * (inverse[l] * (sum + heat) - sky[l] * c));
            }
        }

        // A long step taken backward (what the cell will be, from what is around it then), found by going round a few times: steady for
        // any length, which is what half an hour, or a sleeping block caught up after an hour, needs. Each time round does the cells of
        // one colour of a checkerboard, in place, then the other's (red-black Gauss-Seidel: what was just worked out is used at once),
        // and goes past each value by Over (over-relaxation): the warmth crosses a room in a few rounds, not a cell a round. Which way
        // air rises faster through a face, and whether warm air is carried up out of a cell, are decided by the step's beginning: each
        // step is then one fixed set of equations (carried up out of one cell and into the next by the same rule: nothing made or lost),
        // which the rounds settle on (decided by the values as they went, going past them made heat out of nothing and ran away).
        // Cells of one colour never touch, so the blocks can be worked on many threads and come out the same.
        void Implicit(Pass pass, int i, float dt, int colour)
        {
            var s = pass.States[i];
            var co = pass.Coefficients[i];
            float[] e = s.Now, start = s.Start, g = co.G, inverse = co.InverseCapacity, sky = co.Sky, power = pass.Powers[i], pulls = pass.Pulls[i];
            float rise = (float)Options.Rise, lift = (float)Options.Lift, over = (float)Options.Over, hottest = (float)Math.Min(float.MaxValue, Hottest);
            // The neighbour blocks' cells (null where nothing is held: 0). Written out here, not by Around: the game's runtime (Mono)
            // calls rather than inlines it, and divides where a loop over rows needs nothing of the sort (half the heat's time there).
            int at = 6 * i;
            var a = pass.Around;
            float[] aw = a[at]?.Now, aea = a[at + 1]?.Now, aso = a[at + 2]?.Now, ano = a[at + 3]?.Now, abe = a[at + 4]?.Now, aab = a[at + 5]?.Now;
            float[] startBelow = StartOf(pass, i, 4), startAbove = StartOf(pass, i, 5);
            bool sinks = Options.Sinks;
            for (int lz = 0; lz < B; ++lz)
                for (int ly = 0; ly < B; ++ly)
                {
                    int row = lz * BB + ly * B;
                    for (int lx = (lz + ly + colour) & 1; lx < B; lx += 2)
                    {
                        int l = row + lx;
                        float w = lx > 0 ? e[l - 1] : aw != null ? aw[l + B - 1] : 0;
                        float ea = lx < B - 1 ? e[l + 1] : aea != null ? aea[l - (B - 1)] : 0;
                        float so = ly > 0 ? e[l - B] : aso != null ? aso[l + BB - B] : 0;
                        float no = ly < B - 1 ? e[l + B] : ano != null ? ano[l - (BB - B)] : 0;
                        float be = lz > 0 ? e[l - BB] : abe != null ? abe[l + BBB - BB] : 0;
                        float ab = lz < B - 1 ? e[l + BB] : aab != null ? aab[l - (BBB - BB)] : 0;
                        float c = e[l];
                        int o = 8 * l;
                        float g0 = g[o], g1 = g[o + 1], g2 = g[o + 2], g3 = g[o + 3], g5 = g[o + 5], g7 = g[o + 7];
                        float sl = start[l], sb = lz > 0 ? start[l - BB] : startBelow != null ? startBelow[l + BBB - BB] : 0;
                        float sa = lz < B - 1 ? start[l + BB] : startAbove != null ? startAbove[l - (BBB - BB)] : 0;
                        float gd = g[o + 4] + g5 * ((sinks ? sl > sb : sb > sl) ? rise : 1), gu = g[o + 6] + g7 * ((sinks ? sa > sl : sl > sa) ? rise : 1);
                        float carriedOut = sl > 0 ? lift * (sinks ? g5 : g7) : 0;
                        float together = g0 + g1 + g2 + g3 + gd + gu + carriedOut, pull = pulls != null ? pulls[l] : 0;
                        float inflow = sinks ? g0 * w + g1 * ea + g2 * so + g3 * no + gd * be + (gu + (sa > 0 ? lift * g7 : 0)) * ab
                            : g0 * w + g1 * ea + g2 * so + g3 * no + (gd + (sb > 0 ? lift * g5 : 0)) * be + gu * ab;
                        float heat = power != null ? power[l] : 0;
                        float inv = inverse[l];
                        float q = 1 / (1 + dt * (inv * (together + pull) + sky[l]));
                        float solved = (start[l] + dt * inv * (inflow + heat)) * q;
                        // How much of the cell's value comes from its neighbours (0..1): going past the value pays only where it
                        // does (a long step); where the cell is mostly its own (a short step, a flame holding it) it only rings.
                        float share = dt * inv * together * q;
                        e[l] = Math.Min(hottest, c + (1 + (over - 1) * share * share) * (solved - c));
                    }
                }
        }

        // One time round the step back for all the blocks of a pass (each its own length when `lengths` is given): the cells of one
        // colour of a checkerboard, then the other's. Cells of one colour never touch, so the threads come out the same as one.
        void Round(Pass pass, float dt, float[] lengths)
        {
            For(pass.States.Length, i => Implicit(pass, i, lengths != null ? lengths[i] : dt, 0));
            For(pass.States.Length, i => Implicit(pass, i, lengths != null ? lengths[i] : dt, 1));
        }

        Coefficients CoefficientsOf(int b)
        {
            if (!_coefficients.TryGetValue(b, out var co))
                _coefficients[b] = co = StillOf(b);
            Blow(b, co);
            return co;
        }

        // The wind's part of a block's coefficients, as it blows now: through each face with a roof over it on one side or both, the
        // air either side evens out as fast as the wind goes through it (level faces as air; up and down with the closed part, not
        // lifted as warm air rising is).
        void Blow(int b, Coefficients co)
        {
            var wind = Wind;
            double carries = wind == null ? 0 : wind.Speed * Options.Draught;
            _grid.BlockCorner(b, out int x0, out int y0, out int z0);
            int version = carries > 0 ? wind.VersionAt(x0, y0) : -1;
            if (version == co.Blown && (version < 0 || carries == co.BlownAt))
                return;
            if (co.Still == null)
                co.Still = (float[])co.G.Clone();
            else
                Array.Copy(co.Still, co.G, co.G.Length);
            co.Blown = version;
            co.BlownAt = carries;
            if (version < 0)
                return;
            Span<double> q = stackalloc double[6];
            for (int l = 0; l < BBB; ++l)
            {
                int x = x0 + l % B, y = y0 + l / B % B, z = z0 + l / BB;
                if (!_grid.Inside(x, y, z) || _grid.FillOf(x, y, z) != 0 || !wind.Through(x, y, z, q))
                    continue;
                bool under = z < wind.TopOf(x, y);
                for (int f = 0; f < 6; ++f)
                {
                    if (q[f] == 0)
                        continue;
                    int ax = x + (f == 0 ? -1 : f == 1 ? 1 : 0), ay = y + (f == 2 ? -1 : f == 3 ? 1 : 0), az = z + (f == 4 ? -1 : f == 5 ? 1 : 0);
                    if (!under && !(_grid.Inside(ax, ay, az) && az < wind.TopOf(ax, ay)))
                        continue;
                    co.G[8 * l + (f < 4 ? f : f == 4 ? 4 : 6)] += (float)(carries * Math.Abs(q[f]));
                }
            }
        }

        Coefficients StillOf(int b)
        {
            var co = new Coefficients();
            var materials = _grid.Materials;
            float k = (float)Options.Mixing;
            _grid.BlockCorner(b, out int x0, out int y0, out int z0);
            for (int l = 0; l < BBB; ++l)
            {
                int x = x0 + l % B, y = y0 + l / B % B, z = z0 + l / BB;
                ushort fill = _grid.FillOf(x, y, z);
                co.InverseCapacity[l] = (float)(1 / materials[fill][CellProperty.HeatCapacity]);
                co.Sky[l] = fill == 0 && _grid.SkyOver(x, y, z) ? (float)Options.SkyLoss : 0;
                int o = 8 * l;
                Face(x, y, z, x - 1, y, z, x - 1, y, z, CellFace.East, k, out float closed, out float open);
                co.G[o] = closed + open;
                Face(x, y, z, x + 1, y, z, x, y, z, CellFace.East, k, out closed, out open);
                co.G[o + 1] = closed + open;
                Face(x, y, z, x, y - 1, z, x, y - 1, z, CellFace.North, k, out closed, out open);
                co.G[o + 2] = closed + open;
                Face(x, y, z, x, y + 1, z, x, y, z, CellFace.North, k, out closed, out open);
                co.G[o + 3] = closed + open;
                Face(x, y, z, x, y, z - 1, x, y, z - 1, CellFace.Up, k, out closed, out open);
                co.G[o + 4] = closed;
                co.G[o + 5] = open;
                Face(x, y, z, x, y, z + 1, x, y, z, CellFace.Up, k, out closed, out open);
                co.G[o + 6] = closed;
                co.G[o + 7] = open;
            }
            return co;
        }

        /// <summary>
        /// How much heat goes through the face between a cell and a neighbour (kept on the cell (fx, fy, fz)): between two air cells, the
        /// open part as air and the rest through what closes it; with a solid cell on either side, through the solid (the one heat
        /// gets through least). Below the grid is ground; elsewhere outside it, open air.
        /// </summary>
        void Face(int x, int y, int z, int nx, int ny, int nz, int fx, int fy, int fz, CellFace face, float k, out float closed, out float open)
        {
            var materials = _grid.Materials;
            ushort a = _grid.FillOf(x, y, z);
            ushort n = nz < 0 ? _grid.Ground : _grid.FillOf(nx, ny, nz);
            if (a != 0 || n != 0)
            {
                double pass = 1;
                if (a != 0)
                    pass = Math.Min(pass, materials[a][CellProperty.PassesHeat]);
                if (n != 0)
                    pass = Math.Min(pass, materials[n][CellProperty.PassesHeat]);
                closed = (float)(k * pass);
                open = 0;
                return;
            }
            double share = OpenOf(fx, fy, fz, face, out ushort wall);
            open = (float)(k * share);
            closed = (float)(k * (1 - share) * materials[wall][CellProperty.PassesHeat]);
        }

        /// <summary>
        /// Takes the warmth of another heat, of the town as it was cut before (this one new, on the town cut again): each place as warm
        /// as it was. What heats it and the faces shut or burnt through are set again by whoever sets them. All of it is awake: what
        /// was built or taken down is met at the next step.
        /// </summary>
        public void Carry(CellHeat from)
        {
            var shift = CellShift.Between(from._grid, _grid);
            State s = null;
            int held = -1;
            foreach (var pair in from._state)
            {
                from._grid.BlockCorner(pair.Key, out int bx, out int by, out int bz);
                for (int l = 0; l < BBB; ++l)
                {
                    float v = pair.Value.Now[l];
                    int x = bx + l % B + shift.X, y = by + l / B % B + shift.Y, z = bz + l / BB + shift.Z;
                    if (v == 0 || !_grid.Inside(x, y, z))
                        continue;
                    int b = _grid.BlockOf(x, y, z);
                    if (b != held)
                    {
                        if (!_state.TryGetValue(b, out s))
                            _state[b] = s = new State();
                        s.Awake = true;
                        s.Behind = Math.Max(s.Behind, pair.Value.Behind);
                        held = b;
                    }
                    s.Now[CellGrid.Local(x, y, z)] = v;
                }
            }
        }

        const string Magic = "GGHEAT3";

        /// <summary>
        /// Writes everything a step goes on from: each block held (what it holds, whether it is awake, how long it has been quiet and
        /// behind), what heats which cell, the faces this world changed, and the blocks woken for the next step. Load then goes on
        /// exactly as this would have, to the last bit.
        /// </summary>
        public void Save(Stream stream)
        {
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true))
            {
                w.Write(Magic);
                var keys = _state.Keys.OrderBy(b => b).ToList();
                w.Write(keys.Count);
                foreach (int b in keys)
                {
                    var s = _state[b];
                    w.Write(b);
                    w.Write(s.Awake);
                    w.Write(s.Quiet);
                    w.Write(s.Behind);
                    foreach (float v in s.Now)
                        w.Write(v);
                }
                w.Write(_sources.Count);
                foreach (var pair in _sources)
                {
                    w.Write(pair.Key);
                    w.Write(pair.Value.X);
                    w.Write(pair.Value.Y);
                    w.Write(pair.Value.Z);
                    w.Write(pair.Value.Power);
                    w.Write(pair.Value.Pull);
                    w.Write(pair.Value.Toward);
                }
                var faces = _faces.Keys.OrderBy(k => k).ToList();
                w.Write(faces.Count);
                foreach (long k in faces)
                {
                    w.Write(k);
                    w.Write(_faces[k].Open);
                    w.Write(_faces[k].Wall);
                }
                var poked = _poked.OrderBy(b => b).ToList();
                w.Write(poked.Count);
                foreach (int b in poked)
                    w.Write(b);
            }
        }

        /// <summary>Takes up what Save wrote, in place of what this holds (on the same grid).</summary>
        public void Load(Stream stream)
        {
            using (var r = new BinaryReader(stream, System.Text.Encoding.UTF8, true))
            {
                if (r.ReadString() != Magic)
                    throw new InvalidDataException("not the heat of a cell grid");
                _state.Clear();
                _sources.Clear();
                _faces.Clear();
                _poked.Clear();
                _coefficients.Clear();
                int count = r.ReadInt32();
                for (int i = 0; i < count; ++i)
                {
                    int b = r.ReadInt32();
                    var s = new State { Awake = r.ReadBoolean(), Quiet = r.ReadInt32(), Behind = r.ReadDouble() };
                    for (int c = 0; c < BBB; ++c)
                        s.Now[c] = r.ReadSingle();
                    if (b < 0 || b >= _grid.Blocks)
                        throw new InvalidDataException("a block the grid has not: " + b);
                    _state[b] = s;
                }
                count = r.ReadInt32();
                for (int i = 0; i < count; ++i)
                    _sources[r.ReadString()] = new Source
                    {
                        X = r.ReadInt32(), Y = r.ReadInt32(), Z = r.ReadInt32(), Power = r.ReadDouble(), Pull = r.ReadDouble(), Toward = r.ReadDouble(),
                    };
                count = r.ReadInt32();
                for (int i = 0; i < count; ++i)
                {
                    long k = r.ReadInt64();
                    _faces[k] = (r.ReadDouble(), r.ReadUInt16());
                }
                count = r.ReadInt32();
                for (int i = 0; i < count; ++i)
                    _poked.Add(r.ReadInt32());
            }
        }
    }

    /// <summary>
    /// The heat of a grid as it stood at a moment (CellHeat.Freeze): each cell's excess over the weather, to read while the heat
    /// itself is being worked on (a world working out a minute of a fire on a worker reads this meanwhile). Kept with the heat.
    /// </summary>
    public sealed class CellHeatFrozen
    {
        readonly CellGrid _grid;
        readonly Dictionary<int, float[]> _now;

        internal CellHeatFrozen(CellGrid grid, Dictionary<int, float[]> now)
        {
            _grid = grid;
            _now = now;
        }

        public double ExcessAt(int x, int y, int z) =>
            _grid.Inside(x, y, z) && _now.TryGetValue(_grid.BlockOf(x, y, z), out var cells) ? cells[CellGrid.Local(x, y, z)] : 0;

        public double TemperatureAt(int x, int y, int z, double outdoors) => outdoors + ExcessAt(x, y, z);

        // So much warmer where a drift is (CellFire.Freeze).
        internal void Add(int block, float[] thick, double degrees)
        {
            if (!_now.TryGetValue(block, out var cells))
                _now[block] = cells = new float[CellGrid.BBB];
            for (int i = 0; i < cells.Length; ++i)
                cells[i] += (float)(thick[i] * degrees);
        }

        const string Magic = "GGFROZEN1";

        public void Save(Stream stream)
        {
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true))
            {
                w.Write(Magic);
                w.Write(_now.Count);
                foreach (var pair in _now.OrderBy(p => p.Key))
                {
                    w.Write(pair.Key);
                    foreach (float v in pair.Value)
                        w.Write(v);
                }
            }
        }

        public static CellHeatFrozen Load(Stream stream, CellGrid grid)
        {
            using (var r = new BinaryReader(stream, System.Text.Encoding.UTF8, true))
            {
                if (r.ReadString() != Magic)
                    throw new InvalidDataException("not a grid's heat kept");
                int count = r.ReadInt32();
                var now = new Dictionary<int, float[]>(count);
                for (int i = 0; i < count; ++i)
                {
                    int block = r.ReadInt32();
                    var cells = new float[CellGrid.BBB];
                    for (int c = 0; c < cells.Length; ++c)
                        cells[c] = r.ReadSingle();
                    if (block < 0 || block >= grid.Blocks)
                        throw new InvalidDataException("a block the grid has not: " + block);
                    now[block] = cells;
                }
                return new CellHeatFrozen(grid, now);
            }
        }
    }
}
