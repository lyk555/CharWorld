using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.WorldCells;

namespace GenerationGame.WorldEco
{
    /// <summary>The town's year: how many days each season has, spring to winter (all 0: no seasons, a year of 28 days), and which the first day is in.</summary>
    public sealed class EcoCalendar
    {
        public int[] Days = { 7, 7, 7, 7 };
        /// <summary>The first day's season: 0 spring .. 3 winter.</summary>
        public int Starts;

        /// <summary>The year the traits' days are of.</summary>
        public const double UsualYear = 28;

        public double YearDays => Days.Sum() is int days && days > 0 ? days : UsualYear;

        /// <summary>How much of a trait's day a day here is worth.</summary>
        public double Fold => UsualYear / YearDays;

        /// <summary>The season, 0 the first of spring .. 4 the last of winter, so many days since the world began; -1 without seasons.</summary>
        public double SeasonAt(double days)
        {
            int year = Days.Sum();
            if (year <= 0)
                return -1;
            for (int i = 0; i < Starts; ++i)
                days += Days[i];
            days %= year;
            for (int i = 0; i < 4; ++i)
            {
                if (days < Days[i])
                    return i + days / Days[i];
                days -= Days[i];
            }
            return 0;
        }

        public EcoCalendar Copy() => new EcoCalendar { Days = (int[])Days.Clone(), Starts = Starts };
    }

    /// <summary>One hour's weather, as whoever keeps the world has it; what is left out is the usual.</summary>
    public sealed class EcoHour
    {
        /// <summary>The season (EcoCalendar.SeasonAt); NaN: the calendar's. A world whose season stands still gives the one it stands in.</summary>
        public double Season = double.NaN;
        /// <summary>Degrees outdoors; NaN: the season's usual.</summary>
        public double Outdoors = double.NaN;
        public double Rain;
        /// <summary>How wet each patch's ground is now (0..1, EcoField.Wetness); null: never too dry nor too wet.</summary>
        public float[] Wet;
        /// <summary>Degrees on each patch; null: as outdoors.</summary>
        public float[] Degrees;
    }

    public sealed class EcoOptions
    {
        public EcoCalendar Calendar = new EcoCalendar();
        /// <summary>The ground goes on beyond the scene's edges (kinds come in from there); false: an island, what is gone from it is gone.</summary>
        public bool Open = true;
        /// <summary>Usual degrees in the middle of each season.</summary>
        public double[] Degrees = { 11, 19, 11, 3 };
        /// <summary>How wet the ground is when nobody says.</summary>
        public double Wet = .7;
        /// <summary>Hours the ground under the grass takes to soak while its top is wet, and days to dry out while it is dry: grass lives through a dry week.</summary>
        public double SoaksHours = 6, DriesDays = 10;
        /// <summary>The most of what a patch has that can be taken from it at once (Take): the last ones are not found.</summary>
        public double TakenAtMost = .5;
        /// <summary>How much better or worse than the mean the ground is from patch to patch, for plants.</summary>
        public double Uneven = .2;
    }

    /// <summary>
    /// What lives on a town's ground and is only counted (Docs/CreaturesAndVehicles_Plan_20261221.md 6.1): grass, fish, rabbits, rats,
    /// gulls, wolves: how much of each a patch of four metres has (a share of an animal is how likely one is there). An hour a step,
    /// every patch from itself and the four beside it, all at once from how they stood:
    /// a kind grows towards what the patch holds of it, which is by the ground and by what there is to eat (more than it holds starve);
    /// eats, more surely the more food there is, seldom the last of it; is eaten; strays to where there is more room. Beyond the edge the
    /// same ground goes on with nobody taking anything from it: four patches more, one of each ground, by the same rules.
    /// The same calls give the same counts, to the last bit; no random numbers once it has begun.
    /// </summary>
    public sealed partial class EcoField
    {
        public readonly EcoGround Ground;
        public readonly EcoOptions Options;
        public EcoKinds Kinds { get; private set; }
        public int Seed { get; private set; }
        /// <summary>Hours since the world began.</summary>
        public long Hours { get; private set; }

        /// <summary>A share of what a patch could hold that counts as room even with nothing to eat, so that they stray over it.</summary>
        const double Passable = .0001;
        /// <summary>The most a kind's own rule may heap on a patch, against what the ground holds well fed.</summary>
        const double Heaped = 20;
        /// <summary>Beyond the edge there are always some (of what the ground holds just then): what is to be had comes from somewhere.</summary>
        const double AlwaysBeyond = .05;
        /// <summary>The most rounds of straying in an hour.</summary>
        const int MostRounds = 8;

        // Patches of the ground, and after them the four beyond the edge (one of each EcoLand).
        readonly int _n, _m;
        // How many of each kind each patch has; how wet the ground is under the grass.
        float[][] _count;
        float[] _moist;
        // What the common numbers alone come to over a year on each ground, a unit of what it holds (kinds by Lands).
        double[][] _usual;
        // What each patch could hold of each kind, well fed; what it holds this hour; how good its ground is (plants).
        float[][] _holds, _room;
        float[] _good;
        // What of each kind is eaten this hour (kilograms), asked first.
        float[][] _eaten;
        float[] _moved;
        // For each kind that strays: the pairs of patches beside each other it can live on, and the patches at the edge with how many sides beyond.
        int[][] _from, _to, _rim;
        byte[] _sides;

        /// <summary>
        /// The kinds on this ground from the first hour: about as many as the numbers come to by themselves at that time of the year, a
        /// little more here and less there by the seed.
        /// </summary>
        public EcoField(EcoGround ground, EcoKinds kinds = null, int seed = 1, EcoOptions options = null)
        {
            Ground = ground;
            Options = options ?? new EcoOptions();
            Kinds = kinds ?? EcoKinds.Common();
            Seed = seed;
            _n = ground.Count;
            _m = _n + EcoGround.Lands;
            _moist = new float[_m];
            for (int p = 0; p < _m; ++p)
                _moist[p] = (float)Options.Wet;
            _sides = Sides();
            Lay();
            _count = Kinds.All.Select(k => new float[_m]).ToArray();
            Beyond(out _usual, out double[][] now);
            for (int k = 0; k < Kinds.Count; ++k)
                Settle(k, now[k]);
        }

        // Everything that follows from the ground, the kinds and the seed.
        void Lay()
        {
            int kinds = Kinds.Count;
            _good = new float[_m];
            for (int p = 0; p < _m; ++p)
                _good[p] = p < _n ? (float)(1 + Options.Uneven * (2 * Chance(Seed, p, "ground") - 1)) : 1;
            _holds = new float[kinds][];
            _from = new int[kinds][];
            _to = new int[kinds][];
            _rim = new int[kinds][];
            for (int k = 0; k < kinds; ++k)
            {
                var kind = Kinds[k];
                var holds = _holds[k] = new float[_m];
                double[] on = { kind[EcoTrait.OnGrass], kind[EcoTrait.OnEarth], kind[EcoTrait.OnPaved], kind[EcoTrait.OnWater] };
                double each = kind.Lies ? 0 : kind[EcoTrait.PerHectare] / 10000;
                for (int p = 0; p < _m; ++p)
                {
                    double metres = 0;
                    for (int l = 0; l < EcoGround.Lands; ++l)
                        metres += on[l] * (p < _n ? Ground.Metres[p * EcoGround.Lands + l] : p - _n == l ? Ground.Size * Ground.Size : 0);
                    holds[p] = (float)(each * metres * (kind.Plant ? _good[p] : 1));
                }
                if (kind.Lies || kind.Plant || kind[EcoTrait.Strays] <= 0)
                    continue;
                var from = new List<int>();
                var to = new List<int>();
                var rim = new List<int>();
                for (int y = 0; y < Ground.Ny; ++y)
                    for (int x = 0; x < Ground.Nx; ++x)
                    {
                        int p = y * Ground.Nx + x;
                        if (holds[p] <= 0)
                            continue;
                        if (x + 1 < Ground.Nx && holds[p + 1] > 0)
                        {
                            from.Add(p);
                            to.Add(p + 1);
                        }
                        if (y + 1 < Ground.Ny && holds[p + Ground.Nx] > 0)
                        {
                            from.Add(p);
                            to.Add(p + Ground.Nx);
                        }
                        if (_sides[p] > 0 && holds[_n + (int)Ground.Land[p]] > 0)
                            rim.Add(p);
                    }
                _from[k] = from.ToArray();
                _to[k] = to.ToArray();
                _rim[k] = rim.ToArray();
            }
            _room = Kinds.All.Select(k => new float[_m]).ToArray();
            _eaten = Kinds.All.Select(k => new float[_m]).ToArray();
            _moved = new float[_n];
            _spaces = null;
        }

        // How many of a patch's four sides are beyond the scene: off the map, or nothing there that goes on to the map's edge.
        byte[] Sides()
        {
            var sides = new byte[_n];
            if (!Options.Open)
                return sides;
            int nx = Ground.Nx, ny = Ground.Ny;
            var beyond = new bool[_n];
            var next = new Queue<int>();
            void Out(int x, int y)
            {
                if (x < 0 || y < 0 || x >= nx || y >= ny || beyond[y * nx + x] || Ground.Land[y * nx + x] != EcoLand.None)
                    return;
                beyond[y * nx + x] = true;
                next.Enqueue(y * nx + x);
            }
            for (int x = 0; x < nx; ++x)
            {
                Out(x, 0);
                Out(x, ny - 1);
            }
            for (int y = 0; y < ny; ++y)
            {
                Out(0, y);
                Out(nx - 1, y);
            }
            while (next.Count > 0)
            {
                int p = next.Dequeue();
                Out(p % nx - 1, p / nx);
                Out(p % nx + 1, p / nx);
                Out(p % nx, p / nx - 1);
                Out(p % nx, p / nx + 1);
            }
            for (int p = 0; p < _n; ++p)
            {
                int x = p % nx, y = p / nx;
                bool Beyond(int i, int j) => i < 0 || j < 0 || i >= nx || j >= ny || beyond[j * nx + i];
                sides[p] = (byte)((Beyond(x - 1, y) ? 1 : 0) + (Beyond(x + 1, y) ? 1 : 0) + (Beyond(x, y - 1) ? 1 : 0) + (Beyond(x, y + 1) ? 1 : 0));
            }
            return sides;
        }

        /// <summary>Years the ground beyond the edge is lived through before the world begins, to find what is usual; the usual is the mean of the last two.</summary>
        const int YearsBefore = 8;

        // What the kinds come to by themselves on each of the four grounds, a unit of what it holds: over a year, and at this hour of it.
        void Beyond(out double[][] usual, out double[][] now)
        {
            var kept = _count;
            var moist = (float[])_moist.Clone();
            long hours = Hours;
            _count = Kinds.All.Select(k => new float[_m]).ToArray();
            for (int k = 0; k < Kinds.Count; ++k)
                for (int p = _n; p < _m; ++p)
                    _count[k][p] = _holds[k][p] * .5f;
            for (int p = _n; p < _m; ++p)
                _moist[p] = (float)Options.Wet;
            long year = (long)Math.Round(Options.Calendar.YearDays * 24);
            usual = Kinds.All.Select(k => new double[EcoGround.Lands]).ToArray();
            var hour = new EcoHour();
            Hours = hours % year;
            for (long h = 0; h < YearsBefore * year; ++h)
            {
                Weather(hour, _n, out double season);
                Eat(_n, _m, season);
                for (int k = 0; k < Kinds.Count; ++k)
                    Grow(k, _n, _m, season);
                ++Hours;
                if (h >= (YearsBefore - 2) * year)
                    for (int k = 0; k < Kinds.Count; ++k)
                        for (int l = 0; l < EcoGround.Lands; ++l)
                            usual[k][l] += Share(k, l) / (2 * year);
            }
            now = Kinds.All.Select(k => new double[EcoGround.Lands]).ToArray();
            for (int k = 0; k < Kinds.Count; ++k)
                for (int l = 0; l < EcoGround.Lands; ++l)
                    now[k][l] = Share(k, l);
            _count = kept;
            _moist = moist;
            Hours = hours;
        }

        double Share(int k, int land) => _holds[k][_n + land] > 0 ? _count[k][_n + land] / (double)_holds[k][_n + land] : 0;

        void Settle(int k, double[] share)
        {
            for (int p = 0; p < _m; ++p)
            {
                int land = p < _n ? (int)Ground.Land[p] : p - _n;
                _count[k][p] = land >= EcoGround.Lands ? 0 : (float)(_holds[k][p] * share[land] * (p < _n ? .8 + .4 * Chance(Seed, p, Kinds[k].Id) : 1));
            }
        }

        /// <summary>
        /// The world's table changed (a new kind, other traits): taken up as they stand now. Kinds there were keep their counts and what was
        /// usual of them; new ones are there at once as many as is usual (settled), or only where they are put and beyond the edge; ones
        /// there are no more of are gone. Rules are given again after (SetRule).
        /// </summary>
        public void TakeKinds(EcoKinds kinds, bool settled = true)
        {
            var were = Kinds;
            var count = _count;
            var usual = _usual;
            Kinds = kinds;
            _rules = null;
            Lay();
            _count = Kinds.All.Select(k => new float[_m]).ToArray();
            Beyond(out _usual, out double[][] now);
            for (int k = 0; k < kinds.Count; ++k)
            {
                int was = were.IndexOf(kinds[k].Id);
                if (was >= 0)
                {
                    _count[k] = count[was];
                    _usual[k] = usual[was];
                    for (int p = 0; p < _m; ++p)
                        if (_holds[k][p] <= 0 && !kinds[k].Lies)
                            _count[k][p] = 0;
                    continue;
                }
                Settle(k, now[k]);
                if (!settled)
                    Array.Clear(_count[k], 0, _n);
            }
        }

        /// <summary>One like this one that goes on by itself (the rules, which belong to whoever runs them, are given to it again).</summary>
        public EcoField Copy()
        {
            var copy = (EcoField)MemberwiseClone();
            copy._count = _count.Select(c => (float[])c.Clone()).ToArray();
            copy._moist = (float[])_moist.Clone();
            copy._usual = _usual.Select(u => (double[])u.Clone()).ToArray();
            copy._rules = null;
            copy._degrees = null;
            copy._stopped = new SortedDictionary<string, string>(_stopped, StringComparer.Ordinal);
            copy.Lay();
            return copy;
        }

        // A number 0..1 of this seed, patch and word: the same everywhere.
        static double Chance(int seed, int patch, string word)
        {
            ulong h = 14695981039346656037UL;
            foreach (char c in word)
                h = (h ^ c) * 1099511628211UL;
            h ^= (ulong)(uint)seed * 0x9E3779B97F4A7C15UL + (ulong)(uint)patch * 0xBF58476D1CE4E5B9UL;
            h = (h ^ (h >> 30)) * 0xBF58476D1CE4E5B9UL;
            h = (h ^ (h >> 27)) * 0x94D049BB133111EBUL;
            h ^= h >> 31;
            return (h >> 11) / 9007199254740992.0;
        }

        // ---- An hour

        /// <summary>One hour on, in this weather (null: the usual).</summary>
        public void Step(EcoHour hour = null)
        {
            hour = hour ?? new EcoHour();
            Weather(hour, 0, out double season);
            Eat(0, _m, season);
            var ruled = Rules(hour, season);
            for (int k = 0; k < Kinds.Count; ++k)
                if (ruled != null && ruled[k] != null)
                    Array.Copy(ruled[k], _count[k], _m);
                else
                {
                    Grow(k, 0, _m, season);
                    if (_from[k] != null)
                        Stray(k);
                }
            ++Hours;
        }

        float[] _degrees;

        void Weather(EcoHour hour, int from, out double season)
        {
            season = double.IsNaN(hour.Season) ? Options.Calendar.SeasonAt(Hours / 24.0) : hour.Season;
            var d = Options.Degrees;
            double outdoors = double.IsNaN(hour.Outdoors) ? InSeason(season, d[0], d[1], d[2], d[3]) : hour.Outdoors;
            if (_degrees == null || _degrees.Length != _m)
                _degrees = new float[_m];
            double wet = 0;
            int land = 0;
            if (hour.Wet != null)
                for (int p = 0; p < _n; ++p)
                    if (Ground.Land[p] < EcoLand.Paved)
                    {
                        wet += hour.Wet[p];
                        ++land;
                    }
            double beyond = land > 0 ? wet / land : Options.Wet;
            double soaks = Math.Min(1, 1 / Math.Max(1, Options.SoaksHours)), dries = Math.Min(1, 1 / Math.Max(1, Options.DriesDays * 24));
            for (int p = from; p < _m; ++p)
            {
                _degrees[p] = p < _n && hour.Degrees != null ? hour.Degrees[p] : (float)outdoors;
                double now = hour.Wet == null ? Options.Wet : p < _n ? hour.Wet[p] : beyond, was = _moist[p];
                _moist[p] = (float)(was + (now - was) * (now > was ? soaks : dries));
            }
        }

        /// <summary>A value given in the middle of each season, between them; without seasons their mean.</summary>
        static double InSeason(double season, double spring, double summer, double autumn, double winter)
        {
            if (season < 0)
                return (spring + summer + autumn + winter) / 4;
            double at = (season + 3.5) % 4, into = at - Math.Floor(at);
            double Of(int i) => (i & 3) == 0 ? spring : (i & 3) == 1 ? summer : (i & 3) == 2 ? autumn : winter;
            return Of((int)at) * (1 - into) + Of((int)at + 1) * into;
        }

        // What the patches from .. to hold of each kind this hour, and what is eaten there, all from how they stood.
        void Eat(int from, int to, double season)
        {
            var kinds = Kinds;
            double fold = Options.Calendar.Fold, days = fold / 24;
            double hectare = Ground.Size * Ground.Size / 10000;
            for (int k = 0; k < kinds.Count; ++k)
                Array.Clear(_eaten[k], from, to - from);
            for (int k = 0; k < kinds.Count; ++k)
            {
                var kind = kinds[k];
                if (kind.Lies)
                    continue;
                var room = _room[k];
                var holds = _holds[k];
                var count = _count[k];
                double now = InSeason(season, kind[EcoTrait.Spring], kind[EcoTrait.Summer], kind[EcoTrait.Autumn], kind[EcoTrait.Winter]);
                if (kind.Plant)
                {
                    // What a plant holds by the season (in winter less than half stands) and the water.
                    double stands = .4 + .6 * Math.Min(1, now);
                    for (int p = from; p < to; ++p)
                        room[p] = (float)(holds[p] * stands * Math.Min(1, 1.25 * _moist[p] / (_moist[p] + .25)));
                    continue;
                }
                // What is there of what it eats, against where it finds half of what it wants: it finds a share that rises as the square and
                // levels off, so the last of the food is hardly looked for (and what is hunted lasts).
                double finds = kind[EcoTrait.Finds], eats = kind[EcoTrait.Eats] * days, searches = kind[EcoTrait.Searches] * hectare;
                var foods = new List<(float[] Count, float[] Eaten, double Kilos)>();
                foreach (var f in kind.Foods)
                    if (kinds.IndexOf(f.Of) is int of && of >= 0 && of != k && f.Readily > 0)
                        foods.Add((_count[of], _eaten[of], f.Readily * kinds[of][EcoTrait.Weight]));
                for (int p = from; p < to; ++p)
                {
                    if (holds[p] <= 0)
                    {
                        room[p] = 0;
                        continue;
                    }
                    double there = 0;
                    foreach (var f in foods)
                        there += f.Count[p] * f.Kilos;
                    double a = there / searches, found = a * a / (1 + a * a);
                    room[p] = (float)(holds[p] * (finds + (1 - finds) * found));
                    double eaten = count[p] * eats * (1 - finds) * found;
                    if (eaten > 0)
                        foreach (var f in foods)
                            f.Eaten[p] += (float)(eaten * f.Count[p] * f.Kilos / there);
                }
            }
            for (int k = 0; k < kinds.Count; ++k)
            {
                var count = _count[k];
                var eaten = _eaten[k];
                double weight = kinds[k][EcoTrait.Weight];
                // (Never more than half of what is there in an hour.)
                for (int p = from; p < to; ++p)
                    if (eaten[p] > 0)
                        count[p] = (float)(count[p] - Math.Min(count[p] * .5, eaten[p] / weight));
            }
        }

        // Growing towards what the patches from .. to hold of a kind; those too many starve.
        void Grow(int k, int from, int to, double season)
        {
            var kind = Kinds[k];
            if (kind.Lies)
                return;
            var count = _count[k];
            var room = _room[k];
            bool plant = kind.Plant;
            double days = Options.Calendar.Fold / 24;
            double now = InSeason(season, kind[EcoTrait.Spring], kind[EcoTrait.Summer], kind[EcoTrait.Autumn], kind[EcoTrait.Winter]);
            double young = kind[EcoTrait.Young] * days / EcoCalendar.UsualYear * now, starves = Math.Min(1, days / kind[EcoTrait.StarvesDays]);
            double gone = plant ? 0 : Math.Min(1, days / EcoCalendar.UsualYear / kind[EcoTrait.Lasts]), roots = plant ? kind[EcoTrait.Roots] : 0;
            for (int p = from; p < to; ++p)
            {
                double v = count[p], most = room[p];
                if (v < most)
                {
                    // (Grass stands still by two degrees and in a drought's heat.)
                    double warm = plant ? Math.Max(0, Math.Min(1, (_degrees[p] - 2) / 10.0)) * Math.Max(0, Math.Min(1, (45 - _degrees[p]) / 10.0)) : 1;
                    v = Math.Min(most, v + young * warm * (v + roots * most) * (1 - v / most));
                }
                else
                    v -= (v - most) * starves;
                v -= v * gone;
                if (p >= _n)
                    v = Math.Max(v, AlwaysBeyond * most);
                count[p] = v < 1e-9 ? 0 : (float)v;
            }
        }

        // Straying: between two patches beside each other, from the one fuller for what it holds to the other; and over the edge.
        void Stray(int k)
        {
            var kind = Kinds[k];
            double metres = kind[EcoTrait.Strays], hour = metres * metres * Options.Calendar.Fold / 24, whole = .25 * Ground.Size * Ground.Size;
            int rounds = Math.Max(1, Math.Min(MostRounds, (int)Math.Ceiling(hour / whole)));
            float share = (float)Math.Min(.25, hour / rounds / (Ground.Size * Ground.Size));
            var count = _count[k];
            var room = _room[k];
            var holds = _holds[k];
            var from = _from[k];
            var to = _to[k];
            var moved = _moved;
            if (_spaces == null || _spaces.Length < from.Length)
                _spaces = new float[Math.Max(from.Length, _n * 2)];
            var spaces = _spaces;
            float Space(int p) => room[p] + (float)Passable * holds[p];
            for (int e = 0; e < from.Length; ++e)
            {
                float a = Space(from[e]), b = Space(to[e]);
                spaces[e] = b / (a + b);
            }
            for (int r = 0; r < rounds; ++r)
            {
                Array.Clear(moved, 0, _n);
                for (int e = 0; e < from.Length; ++e)
                {
                    int a = from[e], b = to[e];
                    float w = spaces[e], go = share * (count[a] * w - count[b] * (1 - w));
                    moved[a] -= go;
                    moved[b] += go;
                }
                foreach (int p in _rim[k])
                {
                    int o = _n + (int)Ground.Land[p];
                    // (The patch beyond is as this one is: as much paved, as much water.)
                    float like = holds[p] / holds[o], a = Space(p), b = Space(o) * like, w = b / (a + b);
                    moved[p] -= share * _sides[p] * (count[p] * w - count[o] * like * (1 - w));
                }
                for (int p = 0; p < _n; ++p)
                    count[p] = Math.Max(0, count[p] + moved[p]);
            }
        }

        float[] _spaces;

        // ---- Kinds that go by a rule of their own

        IEcoRule[] _rules;
        SortedDictionary<string, string> _stopped = new SortedDictionary<string, string>(StringComparer.Ordinal);

        /// <summary>Gives a kind a rule of its own (null takes it away); why it was stopped before is forgotten.</summary>
        public void SetRule(string kind, IEcoRule rule)
        {
            int k = Kinds.IndexOf(kind);
            if (k < 0)
                throw new ArgumentException("there is no kind \"" + kind + "\" here", nameof(kind));
            _rules = _rules ?? new IEcoRule[Kinds.Count];
            _rules[k] = rule;
            _stopped.Remove(kind);
        }

        /// <summary>Why a kind's own rule was stopped; "" when it was not.</summary>
        public string StoppedOf(string kind) => _stopped.TryGetValue(kind, out string why) ? why : "";

        // What the kinds with a rule of their own come to this hour (null for the others, and for one whose rule failed), all from how
        // the eating left them.
        float[][] Rules(EcoHour hour, double season)
        {
            float[][] come = null;
            for (int k = 0; _rules != null && k < Kinds.Count; ++k)
            {
                if (_rules[k] == null || Kinds[k].Lies || _stopped.ContainsKey(Kinds[k].Id))
                    continue;
                string problem = ByRule(k, hour, season, out float[] all);
                if (problem.Length > 0)
                    _stopped[Kinds[k].Id] = problem;
                else
                {
                    come = come ?? new float[Kinds.Count][];
                    come[k] = all;
                }
            }
            return come;
        }

        string ByRule(int k, EcoHour hour, double season, out float[] come)
        {
            var kind = Kinds[k];
            var holds = _holds[k];
            var count = _count[k];
            come = new float[_m];
            int[] at = Enumerable.Range(0, _m).Where(p => holds[p] > 0).ToArray();
            int n = at.Length;
            if (n == 0)
                return "";
            var given = new EcoRuled
            {
                Here = new float[n], Food = new float[n], Eaters = new float[n], Around = new float[n], Degrees = new float[n],
                Season = season, Hour = Hours % 24, Day = Hours / 24.0, Rain = hour.Rain,
            };
            var foods = kind.Foods.Where(f => Kinds.IndexOf(f.Of) >= 0 && Kinds.IndexOf(f.Of) != k).Select(f => (Of: Kinds.IndexOf(f.Of), Kilos: f.Readily * Kinds.Of(f.Of)[EcoTrait.Weight])).ToList();
            var eaters = Enumerable.Range(0, Kinds.Count).Where(o => o != k && !Kinds[o].Lies && Kinds[o].Foods.Any(f => f.Of == kind.Id && f.Readily > 0)).ToList();
            int nx = Ground.Nx, ny = Ground.Ny;
            for (int i = 0; i < n; ++i)
            {
                int p = at[i];
                float v = count[p];
                given.Here[i] = v;
                given.Degrees[i] = _degrees[p];
                foreach (var f in foods)
                    given.Food[i] += (float)(_count[f.Of][p] * f.Kilos);
                foreach (int o in eaters)
                    given.Eaters[i] += _count[o][p];
                if (p >= _n)
                {
                    given.Around[i] = v;
                    continue;
                }
                int x = p % nx, y = p / nx, beyond = _n + (int)Ground.Land[p];
                float Of(int q) => holds[q] > 0 ? count[q] : v;
                float sum = (x > 0 ? Of(p - 1) : 0) + (x + 1 < nx ? Of(p + 1) : 0) + (y > 0 ? Of(p - nx) : 0) + (y + 1 < ny ? Of(p + nx) : 0);
                int off = (x > 0 ? 0 : 1) + (x + 1 < nx ? 0 : 1) + (y > 0 ? 0 : 1) + (y + 1 < ny ? 0 : 1);
                given.Around[i] = (sum + off * (_sides[p] > 0 && holds[beyond] > 0 ? count[beyond] * holds[p] / holds[beyond] : v)) / 4;
            }
            var next = new float[n];
            string problem = _rules[k].Work(n, given, next) ?? "";
            if (problem.Length > 0)
                return problem;
            for (int i = 0; i < n; ++i)
                come[at[i]] = float.IsNaN(next[i]) ? 0 : Math.Max(0, Math.Min((float)Heaped * holds[at[i]], next[i]));
            return "";
        }

        // ---- What the world asks and does

        /// <summary>How many of a kind (a plant, what lies: kilograms or pieces) a patch has.</summary>
        public double At(string kind, int patch) => Kinds.IndexOf(kind) is int k && k >= 0 && patch >= 0 && patch < _n ? _count[k][patch] : 0;

        /// <summary>The same against what the patch holds well fed (0 bare .. 1 full; NaN where it cannot live): how high the grass stands.</summary>
        public double ShareAt(string kind, int patch) =>
            Kinds.IndexOf(kind) is int k && k >= 0 && patch >= 0 && patch < _n && _holds[k][patch] > 0 ? _count[k][patch] / (double)_holds[k][patch] : double.NaN;

        /// <summary>How wet the ground is under the grass (0..1).</summary>
        public double MoistAt(int patch) => patch >= 0 && patch < _n ? _moist[patch] : 0;

        /// <summary>How many of a kind there are on these patches (null: everywhere).</summary>
        public double Many(string kind, IReadOnlyList<int> patches = null)
        {
            int k = Kinds.IndexOf(kind);
            double sum = 0;
            if (k >= 0)
                for (int i = 0; i < (patches?.Count ?? _n); ++i)
                    sum += _count[k][patches == null ? i : patches[i]];
            return sum;
        }

        /// <summary>
        /// How many there are on these patches (null: everywhere) against what is usual there: what the kind comes to in a mean year with
        /// nobody taking any. 1 as usual, 1.3 three tenths more; 0 where there are none and never were. What was usual stays so when a rule or
        /// a trait is changed later, so that the change shows.
        /// </summary>
        public double Against(string kind, IReadOnlyList<int> patches = null)
        {
            int k = Kinds.IndexOf(kind);
            if (k < 0)
                return 0;
            double usual = 0;
            for (int i = 0; i < (patches?.Count ?? _n); ++i)
            {
                int p = patches == null ? i : patches[i];
                if (Ground.Land[p] != EcoLand.None)
                    usual += _holds[k][p] * _usual[k][(int)Ground.Land[p]];
            }
            return usual > 0 ? Many(kind, patches) / usual : 0;
        }

        /// <summary>
        /// Takes so many of a kind from these patches (fish caught, rabbits shot, grass the flock standing there has grazed, in kilograms), from
        /// each by how many it has: gives how many were to be had. Not the last ones: at most a half of what is there at once
        /// (EcoOptions.TakenAtMost), of a plant not what its roots are worth; of what lies, all.
        /// </summary>
        public double Take(string kind, IReadOnlyList<int> patches, double much)
        {
            int k = Kinds.IndexOf(kind);
            if (k < 0 || !(much > 0))
                return 0;
            var count = _count[k];
            double most = Kinds[k].Lies ? 1 : Options.TakenAtMost, stubble = Kinds[k].Plant ? Kinds[k][EcoTrait.Roots] : 0, there = 0;
            double Of(int p) => Math.Max(0, count[p] - stubble * _holds[k][p]) * most;
            foreach (int p in patches)
                there += Of(p);
            if (there <= 0)
                return 0;
            double share = Math.Min(1, much / there), got = 0;
            foreach (int p in patches)
            {
                float was = count[p];
                count[p] = Math.Max(0, (float)(was - Of(p) * share));
                got += was - count[p];
            }
            return got;
        }

        /// <summary>Puts so many of a kind on a patch (rabbits let go, grain laid up); less than 0 takes them.</summary>
        public void Put(string kind, int patch, double much) => Set(kind, patch, At(kind, patch) + much);

        /// <summary>Says how many of a kind a patch has from now (the grain there is in a house; 0 the grass where it burnt).</summary>
        public void Set(string kind, int patch, double much)
        {
            if (Kinds.IndexOf(kind) is int k && k >= 0 && patch >= 0 && patch < _n && !double.IsNaN(much))
                _count[k][patch] = (float)Math.Max(0, Math.Min(1e9, much));
        }

        /// <summary>
        /// How wet each patch's ground is (EcoHour.Wet) of the town's water (CellWater): the mean of its columns, 0
        /// for water. `into` is used again when it is given.
        /// </summary>
        public float[] Wetness(CellWater water, float[] into = null)
        {
            into = into ?? new float[_n];
            var surface = water.Surface;
            int per = (surface.Nx + Ground.Nx - 1) / Ground.Nx;
            for (int p = 0; p < _n; ++p)
            {
                double wet = 0;
                int land = 0, x0 = p % Ground.Nx * per, y0 = p / Ground.Nx * per;
                if (Ground.Land[p] != EcoLand.Water && Ground.Land[p] != EcoLand.None)
                    for (int y = y0; y < Math.Min(surface.Ny, y0 + per); ++y)
                        for (int x = x0; x < Math.Min(surface.Nx, x0 + per); ++x)
                        {
                            wet += water.WetAt(x, y);
                            ++land;
                        }
                into[p] = land > 0 ? (float)(wet / land) : 0;
            }
            return into;
        }
    }
}
