using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GenerationGame.WorldLife;

namespace CharWorld.Life
{
    /// <summary>
    /// The ways people walk, on the floors of the built world (Ground): quarter-metre cells, storeys and stairs. A way is looked for from
    /// gate to gate of the squares it passes (a gate: a stretch of a square's edge one can walk across), so that a far way costs
    /// the squares between and not every cell of them; then pulled straight. Points come and go in the residents' frame. Safe from any thread.
    /// </summary>
    sealed class Ways : ILifeWideRoutes, ILifeFloor, ILifeHouses
    {
        /// <summary>How far (m) a point may be off the floor and still be put on it.</summary>
        public const double Reach = 4;
        const int N = Square.N, None = -1;
        const double Cell = .25;

        /// <summary>A place to stand: the cell (over the whole world) and which of its floors.</summary>
        internal readonly struct Spot : IEquatable<Spot>
        {
            public readonly int X, Z, L;
            public Spot(int x, int z, int l) => (X, Z, L) = (x, z, l);
            public bool Equals(Spot o) => X == o.X && Z == o.Z && L == o.L;
            public override bool Equals(object o) => o is Spot s && Equals(s);
            public override int GetHashCode() => (X * 73856093) ^ (Z * 19349663) ^ (L * 83492791);
        }

        sealed class Gate
        {
            public Spot Here, There;
            public int Tx, Tz;
            /// <summary>To the other gates of its square, metres (null: not worked out).</summary>
            public Dictionary<Gate, double> Inside;
            public Gate Other;
            /// <summary>Which part of its square it is in: gates with a way between them there, in either direction, have the same (0: not worked out).</summary>
            public int Part;
        }

        readonly Ground _ground;
        /// <summary>How much room what goes here needs beside the cell (0: a person; the squares already keep a step from what stands there), and the highest step it takes.</summary>
        readonly int _wide;
        readonly double _step;
        readonly object _lock = new object();
        readonly Dictionary<(int, int), List<Gate>> _gates = new Dictionary<(int, int), List<Gate>>();
        readonly Dictionary<(int, int), bool[][]> _shut = new Dictionary<(int, int), bool[][]>();
        readonly Dictionary<(long, long, long, long, long, long), double[][]> _kept = new Dictionary<(long, long, long, long, long, long), double[][]>();
        static readonly double[][] Nowhere = new double[0][];
        public int Asked { get; private set; }
        public int Missing { get; private set; }
        public Ways Wides;
        public ILifePaths Wide => Wides;
        /// <summary>The building a point is inside of (BuiltWorld.Housed, once it has its rooms).</summary>
        public volatile Func<double[], string> House = at => null;
        public string HouseAt(double[] at) => House(at);

        public Ways(Ground ground, int wide = 0, double step = .5)
        {
            _ground = ground;
            _wide = wide;
            _step = step;
            _squares = new Square[ground.Tiles * ground.Tiles];
            _next = new sbyte[ground.Tiles * ground.Tiles][];
        }

        /// <summary>The floor has changed somewhere: everything known of it is asked for again.</summary>
        public void Forget()
        {
            lock (_lock)
            {
                Array.Clear(_squares, 0, _squares.Length);
                Array.Clear(_next, 0, _next.Length);
                _gates.Clear();
                _shut.Clear();
                _kept.Clear();
            }
        }

        // ── the floor ──

        int Side => _ground.Tiles * N;
        readonly Square[] _squares;

        Square At(int tx, int tz) => _squares[tz * _ground.Tiles + tx] ??= _ground.At(tx, tz);

        int CellOf(double v) => (int)Math.Floor((v + _ground.Half) / Cell);
        double Mid(int c) => c * Cell - _ground.Half + Cell / 2;
        static int In(int x, int z) => (z & (N - 1)) * N + (x & (N - 1));

        // What cannot be stood on by what goes here: the square's own, and for the wide what has too little room round it.
        bool[][] Shut(int tx, int tz)
        {
            var s = At(tx, tz);
            if (_wide == 0)
                return s.Bad;
            if (_shut.TryGetValue((tx, tz), out var b))
                return b;
            b = s.Bad.Select(x => (bool[])x.Clone()).ToArray();
            for (int l = 0; l < b.Length; ++l)
                for (int i = 0; i < Square.Cells; ++i)
                {
                    if (b[l][i])
                        continue;
                    int x = tx * N + (i & (N - 1)), z = tz * N + i / N;
                    double h = s.Height[l][i];
                    for (int d = -_wide; d <= _wide && !b[l][i]; ++d)
                        for (int e = -_wide; e <= _wide; ++e)
                            if (d * d + e * e <= _wide * _wide && FloorNear(x + d, z + e, h, Math.Max(.5, .3 * Math.Max(Math.Abs(d), Math.Abs(e)))) < 0)
                            {
                                b[l][i] = true;
                                break;
                            }
                }
            return _shut[(tx, tz)] = b;
        }

        bool Inside(int x, int z) => x >= 28 && z >= 28 && x < Side - 28 && z < Side - 28;

        int FloorNear(int x, int z, double y, double within)
        {
            if (!Inside(x, z))
                return None;
            var s = At(x >> 6, z >> 6);
            int i = In(x, z), best = None;
            for (int l = 0; l < s.Height.Length; ++l)
                if (s.Height[l][i] != Ground.None && !s.Bad[l][i] && Math.Abs(s.Height[l][i] - y) < within)
                {
                    within = Math.Abs(s.Height[l][i] - y);
                    best = l;
                }
            return best;
        }

        // The floor of a cell one comes to from height y (within a step), that can be stood on; -1 none.
        int Floor(int x, int z, double y)
        {
            if (!Inside(x, z))
                return None;
            var s = At(x >> 6, z >> 6);
            var shut = Shut(x >> 6, z >> 6);
            int i = In(x, z), best = None;
            double d = _step;
            for (int l = 0; l < s.Height.Length; ++l)
            {
                double e = Math.Abs(s.Height[l][i] - y);
                if (s.Height[l][i] != Ground.None && !shut[l][i] && e < d)
                {
                    d = e;
                    best = l;
                }
            }
            return best;
        }

        double High(Spot s) => At(s.X >> 6, s.Z >> 6).Height[s.L][In(s.X, s.Z)];

        double[] Point(Spot s) => new[] { Mid(s.X), -Mid(s.Z), High(s) };

        /// <summary>The nearest place to stand to a point (residents' frame) within reach; those on another storey only when nothing on its own is near.</summary>
        internal Spot? Stand(double[] at, double reach = Reach, double storey = 1.2)
        {
            int cx = CellOf(at[0]), cz = CellOf(-at[1]), r = (int)Math.Ceiling(reach / Cell);
            Spot? best = null;
            double least = double.PositiveInfinity;
            for (int ring = 0; ring <= r; ++ring)
            {
                if (best != null && ring * Cell > least + Cell)
                    break;
                for (int d = -ring; d <= ring; ++d)
                    for (int e = -ring; e <= ring; e += Math.Abs(d) == ring || ring == 0 ? 1 : 2 * ring)
                    {
                        int x = cx + d, z = cz + e;
                        if (!Inside(x, z))
                            continue;
                        var s = At(x >> 6, z >> 6);
                        var shut = Shut(x >> 6, z >> 6);
                        int i = In(x, z);
                        double flat = Math.Sqrt(Math.Pow(Mid(x) - at[0], 2) + Math.Pow(-Mid(z) - at[1], 2));
                        for (int l = 0; l < s.Height.Length; ++l)
                        {
                            if (s.Height[l][i] == Ground.None || shut[l][i])
                                continue;
                            double up = Math.Abs(s.Height[l][i] - at[2]), far = flat + up * 2 + (up > storey ? 50 : 0);
                            if (flat <= reach && far < least)
                            {
                                least = far;
                                best = new Spot(x, z, l);
                            }
                        }
                    }
            }
            return best;
        }

        /// <summary>A point put on the floor (null: none within reach).</summary>
        public double[] OnFloor(double[] at, double reach = Reach)
        {
            lock (_lock)
                return Stand(at, reach) is Spot s ? new[] { Mid(s.X), -Mid(s.Z), High(s) } : null;
        }

        static readonly (int X, int Z, double M)[] Steps =
        {
            (1, 0, 1), (-1, 0, 1), (0, 1, 1), (0, -1, 1), (1, 1, 1.41421356), (1, -1, 1.41421356), (-1, 1, 1.41421356), (-1, -1, 1.41421356),
        };

        // Where one step leads (a diagonal only when both its sides are open).
        Spot? Go(Spot a, int dx, int dz)
        {
            double y = High(a);
            int l = Floor(a.X + dx, a.Z + dz, y);
            if (l < 0 || dx != 0 && dz != 0 && (Floor(a.X + dx, a.Z, y) < 0 || Floor(a.X, a.Z + dz, y) < 0))
                return null;
            return new Spot(a.X + dx, a.Z + dz, l);
        }

        // ── within a square ──

        readonly sbyte[][] _next;

        // To which floor each step leads from each place of a square, -1 none (or out of the square).
        sbyte[] Next(int tx, int tz)
        {
            var next = _next[tz * _ground.Tiles + tx];
            if (next != null)
                return next;
            var s = At(tx, tz);
            var shut = Shut(tx, tz);
            next = new sbyte[s.Height.Length * Square.Cells * 8];
            for (int l = 0, at = 0; l < s.Height.Length; ++l)
                for (int i = 0; i < Square.Cells; ++i)
                {
                    var a = new Spot(tx * N + (i & (N - 1)), tz * N + i / N, l);
                    bool open = s.Height[l][i] != Ground.None && !shut[l][i];
                    foreach (var (x, z, _) in Steps)
                        next[at++] = open && (a.X + x) >> 6 == tx && (a.Z + z) >> 6 == tz && Go(a, x, z) is Spot b ? (sbyte)b.L : (sbyte)-1;
                }
            return _next[tz * _ground.Tiles + tx] = next;
        }

        /// <summary>How far everything of a square is from a spot in it, without leaving it; and where each came from.</summary>
        sealed class Field
        {
            public float[] Far;
            public int[] Came;
            public int Tx, Tz;
            static int Index(Spot s) => s.L * Square.Cells + In(s.X, s.Z);
            public bool Reaches(Spot s, out double d)
            {
                d = s.X >> 6 == Tx && s.Z >> 6 == Tz ? Far[Index(s)] : float.PositiveInfinity;
                return d < float.PositiveInfinity;
            }
            public List<Spot> Back(Spot to)
            {
                var l = new List<Spot>();
                for (int i = Index(to); i >= 0; i = Came[i])
                    l.Add(new Spot(Tx * N + (i & (N - 1)), Tz * N + (i / N & (N - 1)), i / Square.Cells));
                l.Reverse();
                return l;
            }
        }

        readonly PriorityQueue<int, float> _open = new PriorityQueue<int, float>();

        Field Spread(Spot from, IReadOnlyCollection<Spot> until = null)
        {
            int tx = from.X >> 6, tz = from.Z >> 6;
            var s = At(tx, tz);
            var next = Next(tx, tz);
            int size = s.Height.Length * Square.Cells;
            var f = new Field { Far = new float[size], Came = new int[size], Tx = tx, Tz = tz };
            Array.Fill(f.Far, float.PositiveInfinity);
            int start = from.L * Square.Cells + In(from.X, from.Z);
            f.Far[start] = 0;
            f.Came[start] = -1;
            HashSet<int> left = until == null ? null : new HashSet<int>(until.Select(u => u.L * Square.Cells + In(u.X, u.Z)));
            _open.Clear();
            _open.Enqueue(start, 0);
            while (_open.TryDequeue(out int a, out float d))
            {
                if (d > f.Far[a])
                    continue;
                if (left != null && left.Remove(a) && left.Count == 0)
                    break;
                int l = a / Square.Cells, i = a % Square.Cells;
                for (int k = 0; k < 8; ++k)
                {
                    int m = next[a * 8 + k];
                    if (m < 0)
                        continue;
                    int j = i + Steps[k].X + Steps[k].Z * N, b = m * Square.Cells + j;
                    float e = d + (float)(Steps[k].M * Cell) + Math.Abs(s.Height[m][j] - s.Height[l][i]) * .4f;
                    if (e >= f.Far[b])
                        continue;
                    f.Far[b] = e;
                    f.Came[b] = a;
                    _open.Enqueue(b, e);
                }
            }
            return f;
        }

        List<Gate> GatesOf(int tx, int tz)
        {
            if (_gates.TryGetValue((tx, tz), out var list))
                return list;
            list = new List<Gate>();
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int ox = tx + dx, oz = tz + dz;
                if (ox < 0 || oz < 0 || ox >= _ground.Tiles || oz >= _ground.Tiles)
                    continue;
                // Both sides of an edge make the same gates: looked at from the lower square.
                var s = At(tx, tz);
                bool low = dx + dz > 0;
                var run = new List<(Spot, Spot)>[s.Height.Length + At(ox, oz).Height.Length + 1];
                var from = low ? (tx, tz) : (ox, oz);
                var floors = At(from.Item1, from.Item2).Height.Length;
                void Close(int l)
                {
                    var r = run[l];
                    run[l] = null;
                    if (r == null || r.Count == 0)
                        return;
                    // (A long stretch has a gate every four metres.)
                    int parts = Math.Max(1, (int)Math.Ceiling(r.Count / 16.0));
                    for (int k = 0; k < parts; ++k)
                    {
                        var (a, b) = r[(int)((k + .5) * r.Count / parts)];
                        list.Add(low ? new Gate { Here = a, There = b, Tx = ox, Tz = oz } : new Gate { Here = b, There = a, Tx = ox, Tz = oz });
                    }
                }
                for (int i = 0; i < N; ++i)
                    for (int l = 0; l < floors; ++l)
                    {
                        int x = dx != 0 ? from.Item1 * N + N - 1 : from.Item1 * N + i, z = dz != 0 ? from.Item2 * N + N - 1 : from.Item2 * N + i;
                        Spot? a = null, b = null;
                        if (Inside(x, z) && !Shut(x >> 6, z >> 6)[l][In(x, z)] && At(x >> 6, z >> 6).Height[l][In(x, z)] != Ground.None)
                        {
                            a = new Spot(x, z, l);
                            b = Go(a.Value, Math.Abs(dx), Math.Abs(dz));
                        }
                        if (b == null)
                        {
                            Close(l);
                            continue;
                        }
                        // The floors of two cells side by side may be two storeys: the run ends where the height breaks.
                        if (run[l] != null && run[l].Count > 0 && Math.Abs(High(run[l][run[l].Count - 1].Item1) - High(a.Value)) >= _step)
                            Close(l);
                        (run[l] ??= new List<(Spot, Spot)>()).Add((a.Value, b.Value));
                    }
                for (int l = 0; l < floors; ++l)
                    Close(l);
            }
            return _gates[(tx, tz)] = list;
        }

        Gate Across(Gate g) => g.Other ??= GatesOf(g.Tx, g.Tz).FirstOrDefault(o => o.Here.Equals(g.There) && o.There.Equals(g.Here));

        Dictionary<Gate, double> InsideOf(Gate g, int tx, int tz)
        {
            if (g.Inside != null)
                return g.Inside;
            var all = GatesOf(tx, tz);
            var far = Spread(g.Here, all.Select(o => o.Here).ToList());
            g.Inside = new Dictionary<Gate, double>();
            foreach (var o in all)
                if (o != g && far.Reaches(o.Here, out double d))
                    g.Inside[o] = d;
            return g.Inside;
        }

        // The gates in the same part of its square as a gate, itself too.
        IEnumerable<Gate> Together(Gate g)
        {
            int tx = g.Here.X >> 6, tz = g.Here.Z >> 6;
            var all = GatesOf(tx, tz);
            if (g.Part == 0)
            {
                var next = Next(tx, tz);
                var up = new int[next.Length / 8];
                for (int i = 0; i < up.Length; ++i)
                    up[i] = i;
                int Top(int i)
                {
                    while (up[i] != i)
                        i = up[i] = up[up[i]];
                    return i;
                }
                for (int i = 0; i < up.Length; ++i)
                    for (int k = 0; k < 8; ++k)
                        if (next[i * 8 + k] is sbyte m && m >= 0)
                            up[Top(i)] = Top(m * Square.Cells + i % Square.Cells + Steps[k].X + Steps[k].Z * N);
                foreach (var o in all)
                    o.Part = Top(o.Here.L * Square.Cells + In(o.Here.X, o.Here.Z)) + 1;
            }
            return all.Where(o => o.Part == g.Part);
        }

        // ── ways ──

        /// <summary>So many gates are looked at from the one end before one begins from the other too.</summary>
        const int Soon = 64;

        List<Spot> Find(Spot a, Spot b)
        {
            (int, int) ta = (a.X >> 6, a.Z >> 6), tb = (b.X >> 6, b.Z >> 6);
            var fromA = Spread(a);
            double least = ta == tb && fromA.Reaches(b, out double whole) ? whole : double.PositiveInfinity;
            var fromB = Spread(b);
            var far = new Dictionary<Gate, double>();
            var came = new Dictionary<Gate, Gate>();
            var open = new PriorityQueue<Gate, double>();
            double Left(Gate g) => Math.Sqrt(Math.Pow(g.Here.X - b.X, 2) + Math.Pow(g.Here.Z - b.Z, 2)) * Cell;
            foreach (var g in GatesOf(ta.Item1, ta.Item2))
                if (fromA.Reaches(g.Here, out double d))
                {
                    far[g] = d;
                    open.Enqueue(g, d + Left(g));
                }
            Gate last = null;
            // What there is no way to (a roof, an islet, a corner shut off by things) mostly hangs together with little else: from that end one is soon through with it,
            // where from the other the whole land would be looked over first, a minute and more. One part of a square at a time, as long as no way is found.
            var hangs = new HashSet<Gate>();
            var next = new Queue<Gate>();
            void Hangs(Gate g)
            {
                foreach (var o in Together(g))
                    if (hangs.Add(o))
                        next.Enqueue(o);
            }
            if (double.IsPositiveInfinity(least))
            {
                foreach (var g in GatesOf(tb.Item1, tb.Item2))
                    if (fromB.Reaches(g.Here, out _))
                        Hangs(g);
                if (hangs.Count == 0)
                    return null;
            }
            bool through = false;
            int looked = 0;
            var done = new HashSet<Gate>();
            while (open.TryDequeue(out var g, out double rank) && rank < least)
            {
                if (!done.Add(g))
                    continue;
                if (!through && double.IsPositiveInfinity(least) && ++looked > Soon)
                {
                    for (int had = hangs.Count; had == hangs.Count && next.TryDequeue(out var o);)
                        if (Across(o) is Gate there)
                            Hangs(there);
                    if (next.Count == 0)
                    {
                        if (!far.Keys.Any(hangs.Contains))
                            return null;
                        through = true;
                    }
                }
                double d = far[g];
                (int, int) t = (g.Here.X >> 6, g.Here.Z >> 6);
                if (t == tb && fromB.Reaches(g.Here, out double rest) && d + rest < least)
                {
                    least = d + rest;
                    last = g;
                }
                void Reach(Gate o, double e)
                {
                    if (o == null || far.TryGetValue(o, out double was) && was <= e)
                        return;
                    far[o] = e;
                    came[o] = g;
                    done.Remove(o);
                    open.Enqueue(o, e + Left(o));
                }
                Reach(Across(g), d + Cell);
                foreach (var o in InsideOf(g, t.Item1, t.Item2))
                    Reach(o.Key, d + o.Value);
            }
            if (double.IsPositiveInfinity(least))
                return null;
            if (last == null)
                return fromA.Back(b);
            var gates = new List<Gate> { last };
            while (came.TryGetValue(gates[gates.Count - 1], out var p))
                gates.Add(p);
            gates.Reverse();
            var way = fromA.Back(gates[0].Here);
            for (int i = 1; i <= gates.Count; ++i)
            {
                Spot from = gates[i - 1].Here, to = i < gates.Count ? gates[i].Here : b;
                if (from.X >> 6 != to.X >> 6 || from.Z >> 6 != to.Z >> 6)
                {
                    way.Add(to);
                    continue;
                }
                // (The last of it was found from its end: a step that goes one way only is gone the other way round.)
                var along = Spread(from, new[] { to });
                way.AddRange((along.Reaches(to, out _) ? along.Back(to) : Enumerable.Reverse(fromB.Back(from))).Skip(1));
            }
            return way;
        }

        // Whether one walks straight from one cell to another, keeping to the floor; where one ends up.
        bool Straight(Spot a, Spot b)
        {
            int dx = b.X - a.X, dz = b.Z - a.Z, n = Math.Max(Math.Abs(dx), Math.Abs(dz));
            var at = a;
            for (int i = 1; i <= n; ++i)
            {
                int x = a.X + (int)Math.Round((double)dx * i / n), z = a.Z + (int)Math.Round((double)dz * i / n);
                if (x == at.X && z == at.Z)
                    continue;
                if (!(Go(at, x - at.X, z - at.Z) is Spot s))
                    return false;
                at = s;
            }
            return at.Equals(b);
        }

        double[][] Pull(List<Spot> way)
        {
            var corners = new List<Spot> { way[0] };
            int at = 0;
            while (at < way.Count - 1)
            {
                // As far ahead as one sees straight: doubled, then halved back.
                int good = at + 1, step = 2;
                while (at + step < way.Count && Straight(way[at], way[at + step]))
                {
                    good = at + step;
                    step *= 2;
                }
                int bad = Math.Min(way.Count, at + step);
                while (bad - good > 1)
                {
                    int m = (good + bad) / 2;
                    if (Straight(way[at], way[m]))
                        good = m;
                    else
                        bad = m;
                }
                corners.Add(way[good]);
                at = good;
            }
            // Where the floor rises or falls between two corners (a stair, a hill) the way says so.
            var points = new List<double[]> { Point(corners[0]) };
            for (int i = 1; i < corners.Count; ++i)
            {
                var line = new List<double[]> { Point(corners[i - 1]) };
                Spot a = corners[i - 1], b = corners[i], s = a;
                int n = Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Z - a.Z));
                for (int k = 1; k <= n; ++k)
                {
                    int x = a.X + (int)Math.Round((double)(b.X - a.X) * k / n), z = a.Z + (int)Math.Round((double)(b.Z - a.Z) * k / n);
                    s = Go(s, x - s.X, z - s.Z) ?? b;
                    line.Add(new[] { Mid(a.X) + (Mid(b.X) - Mid(a.X)) * k / n, -(Mid(a.Z) + (Mid(b.Z) - Mid(a.Z)) * k / n), High(s) });
                }
                void Bends(int from, int to)
                {
                    int most = -1;
                    double off = .14;
                    for (int k = from + 1; k < to; ++k)
                    {
                        double h = line[from][2] + (line[to][2] - line[from][2]) * (k - from) / (to - from), e = Math.Abs(line[k][2] - h);
                        if (e > off)
                        {
                            off = e;
                            most = k;
                        }
                    }
                    if (most < 0)
                    {
                        points.Add(line[to]);
                        return;
                    }
                    Bends(from, most);
                    Bends(most, to);
                }
                Bends(0, line.Count - 1);
            }
            return points.ToArray();
        }

        static (long, long, long, long, long, long) Key(double[] a, double[] b, double by) =>
            ((long)Math.Round(a[0] * by), (long)Math.Round(a[1] * by), (long)Math.Round(a[2] * by), (long)Math.Round(b[0] * by), (long)Math.Round(b[1] * by), (long)Math.Round(b[2] * by));

        public double[][] Way(double[] from, double[] to)
        {
            var key = Key(from, to, 10);
            lock (_lock)
            {
                if (!_kept.TryGetValue(key, out var way))
                {
                    ++Asked;
                    way = Nowhere;
                    if (Stand(from) is Spot a && Stand(to) is Spot b)
                    {
                        if (a.Equals(b))
                            way = new[] { Point(a), Point(b) };
                        else if (Find(a, b) is List<Spot> found)
                            way = Pull(found);
                    }
                    if (way.Length == 0)
                        ++Missing;
                    _kept[key] = way;
                }
                return way.Length == 0 ? null : way;
            }
        }

        public bool Clear(double[] from, double[] to)
        {
            lock (_lock)
                return Stand(from, .3) is Spot a && Stand(to, .3) is Spot b && Straight(a, b);
        }

        public double Metres(double[] from, double[] to)
        {
            double x = from[0] - to[0], y = from[1] - to[1], z = from[2] - to[2];
            return Math.Sqrt(x * x + y * y + z * z) * 1.3;
        }

        public static double Length(double[][] way)
        {
            double sum = 0;
            for (int i = 1; i < way.Length; ++i)
                sum += Math.Sqrt(Math.Pow(way[i][0] - way[i - 1][0], 2) + Math.Pow(way[i][1] - way[i - 1][1], 2) + Math.Pow(way[i][2] - way[i - 1][2], 2));
            return sum;
        }
    }
}
