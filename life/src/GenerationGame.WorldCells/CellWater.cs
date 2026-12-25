using System;
using System.IO;

namespace GenerationGame.WorldCells
{
    /// <summary>
    /// The surface rain falls on, column by column over a grid (CellCutter.CutSurface): over each column's middle the highest
    /// surface facing up (a roof, the street, a cart's bed, the top of a crown) and what it is; the sea and the rivers, water that takes
    /// any. Ground under a roof is not on it: rain does not reach it, it stays dry.
    /// </summary>
    public sealed class CellSurface
    {
        public readonly int Nx, Ny;
        /// <summary>Scene metres (NaN: nothing under the column).</summary>
        public readonly float[] Height;
        /// <summary>What it is (an index in the grid's materials; 0 nothing).</summary>
        public readonly ushort[] Material;
        /// <summary>Water that takes any (the sea, a river): what runs into it is gone.</summary>
        public readonly bool[] Sea;
        /// <summary>What it was cut from (as the grid's Source).</summary>
        public string Source = "";

        public CellSurface(int nx, int ny)
        {
            Nx = nx;
            Ny = ny;
            Height = new float[nx * ny];
            Material = new ushort[nx * ny];
            Sea = new bool[nx * ny];
        }

        const string Magic = "GGSURF4";

        public void Save(Stream stream)
        {
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true))
            {
                w.Write(Magic);
                w.Write(Source ?? "");
                w.Write(Nx);
                w.Write(Ny);
                for (int i = 0; i < Height.Length; ++i)
                {
                    w.Write(Height[i]);
                    w.Write(Material[i]);
                    w.Write(Sea[i]);
                }
            }
        }

        /// <summary>A surface saved by Save (null: not one, or for another grid).</summary>
        public static CellSurface Load(Stream stream, CellGrid grid)
        {
            using (var r = new BinaryReader(stream, System.Text.Encoding.UTF8, true))
            {
                if (r.ReadString() != Magic)
                    return null;
                string source = r.ReadString();
                int nx = r.ReadInt32(), ny = r.ReadInt32();
                if (nx != grid.Nx || ny != grid.Ny)
                    return null;
                var s = new CellSurface(nx, ny) { Source = source };
                for (int i = 0; i < s.Height.Length; ++i)
                {
                    s.Height[i] = r.ReadSingle();
                    s.Material[i] = r.ReadUInt16();
                    s.Sea[i] = r.ReadBoolean();
                }
                return s;
            }
        }
    }

    public sealed class CellWaterOptions
    {
        /// <summary>Millimetres of water an hour of steady rain (rain 1) brings.</summary>
        public double RainMm = 4;
        /// <summary>Seconds a round of the running water is (a step of the world is gone through in rounds).</summary>
        public double Round = 300;
        /// <summary>Of how much higher the water stands than a neighbour's (metres), the share that runs to it in a round (as much as there is).</summary>
        public double Flow = .2;
        /// <summary>It runs to the neighbours it stands lower than (a world's own law, LifeRules.WaterRuns).</summary>
        public bool Uphill;
        /// <summary>Millimetres a surface takes up before water stands on it, of a material soaking up as wood does (soaks 1).</summary>
        public double HoldMm = 6;
        /// <summary>Millimetres an hour what is soaked in sinks away (into the ground under it, the gaps of a roof), of a material soaking as wood does.</summary>
        public double SeepMm = .4;
        /// <summary>
        /// Millimetres an hour standing water sinks into a surface already soaked full, of a material soaking as wood does (earth drinks
        /// a puddle in a few hours, stone hardly): the ground under it takes it, as it took the soaked water first.
        /// </summary>
        public double SinksMm = 6;
        /// <summary>
        /// Millimetres an hour of standing water that finds its way away anyway: between paving stones, into gutters and drains, through
        /// a roof's laps (a town is built so the rain goes; a flat square does not fill like a basin).
        /// </summary>
        public double DrainMm = 2;
        /// <summary>Millimetres an hour dried off in mild weather (10 degrees; faster warmer, slower colder), none while it rains.</summary>
        public double DryMm = .3;
        /// <summary>Millimetres of water (as snow) an hour of steady snow lays.</summary>
        public double SnowMm = 1.5;
        /// <summary>Millimetres of the snow's water an hour each degree over freezing melts (the air's, and the warmth of the cell over it).</summary>
        public double MeltMm = .15;
        /// <summary>Standing water from this deep is a puddle (millimetres).</summary>
        public double PuddleMm = 1;
    }

    /// <summary>
    /// Water on a town's surface (Docs/WorldPhysics_Plan_20261210.md 7.4), column by column over what rain falls on (CellSurface), by
    /// the same few rules everywhere: rain falls on what is under the open sky (under a roof, the street stays dry) and is soaked up
    /// first, as much as the surface takes (earth a good deal, stone hardly any), and some always drains away; the rest stands and runs to the neighbours it stands
    /// higher than, off a roof's eaves onto the street, down the street to the harbour, into the sea; where it can go no lower it
    /// gathers (a puddle). What is soaked in sinks away; it dries in dry weather, faster the warmer. Snow lies where it falls, and melts
    /// over freezing, and where the cell over it is warm (by a chimney, over a heated room). Gone through in rounds of five minutes, all
    /// columns at once from where the last round left them: the same each time.
    /// </summary>
    public sealed class CellWater
    {
        readonly CellGrid _grid;
        readonly CellSurface _surface;
        readonly CellHeat _heat;
        public readonly CellWaterOptions Options;
        // Millimetres a column has standing on it, soaked into it, and lying as snow (its water).
        readonly float[] _standing, _soaked, _snow;
        // What each column takes up (millimetres), and the four neighbours' columns (-1: none: off the grid, or nothing there).
        readonly float[] _hold;
        float[] _moved;
        readonly int[] _to = new int[4];
        readonly double[] _out = new double[4];

        public CellWater(CellGrid grid, CellSurface surface, CellHeat heat = null, CellWaterOptions options = null)
        {
            _grid = grid;
            _surface = surface;
            _heat = heat;
            Options = options ?? new CellWaterOptions();
            int n = grid.Nx * grid.Ny;
            _standing = new float[n];
            _soaked = new float[n];
            _snow = new float[n];
            _hold = new float[n];
            var table = grid.Materials;
            for (int c = 0; c < n; ++c)
                _hold[c] = surface.Sea[c] || float.IsNaN(surface.Height[c]) ? 0 : (float)(Options.HoldMm * table[surface.Material[c]][CellProperty.Soaks]);
        }

        public CellSurface Surface => _surface;

        /// <summary>Millimetres standing on a column (a puddle, a film of running water).</summary>
        public double StandingAt(int x, int y) => In(x, y) ? _standing[y * _grid.Nx + x] : 0;

        /// <summary>How wet a column's surface is: 0 dry .. 1 soaked through or with water standing on it.</summary>
        public double WetAt(int x, int y)
        {
            if (!In(x, y))
                return 0;
            int c = y * _grid.Nx + x;
            if (_standing[c] > .05f || _surface.Sea[c])
                return 1;
            return _hold[c] > 0 ? Math.Min(1, _soaked[c] / _hold[c]) : 0;
        }

        /// <summary>
        /// How wet the water keeps what lies at a column's surface, in the cell `z` (a roof's covering, what lies on the ground): as
        /// wet as the surface (WetAt), or damp under snow; 0 for what is not at the surface (a wall, what is under a roof).
        /// </summary>
        public double WetIn(int x, int y, int z)
        {
            if (!In(x, y))
                return 0;
            Prepare();
            int c = y * _grid.Nx + x;
            if (_kind[c] != 1 || _over[c] != z)
                return 0;
            return Math.Max(WetAt(x, y), _snow[c] >= 1 ? SnowWets : 0);
        }

        /// <summary>How wet what lies under snow is kept (WetIn).</summary>
        public const double SnowWets = .8;

        /// <summary>Millimetres of water lying as snow on a column.</summary>
        public double SnowAt(int x, int y) => In(x, y) ? _snow[y * _grid.Nx + x] : 0;

        bool In(int x, int y) => x >= 0 && y >= 0 && x < _grid.Nx && y < _grid.Ny;

        /// <summary>Snow laid over every column under the sky that is not water (millimetres of its water): the snow there is when the world begins.</summary>
        public void LaySnow(double mm)
        {
            for (int c = 0; c < _snow.Length; ++c)
                if (!_surface.Sea[c] && !float.IsNaN(_surface.Height[c]))
                    _snow[c] = (float)Math.Max(0, mm);
        }

        /// <summary>Water poured onto a column (millimetres over its square metre: a bucket of ten litres is ten).</summary>
        public void Pour(int x, int y, double mm)
        {
            if (In(x, y) && mm > 0)
                _standing[y * _grid.Nx + x] += (float)mm;
        }

        /// <summary>
        /// The water on by `seconds` in the weather (outdoors: degrees; rain: 0 none .. 1 steady, falling as snow when `snow`), in
        /// rounds: fallen, soaked up, run off, gathered, sunk away, dried; snow laid and melted (the cells' warmth as it is now).
        /// </summary>
        public void Step(double seconds, double outdoors, double rain, bool snow)
        {
            if (seconds <= 0)
                return;
            int rounds = Math.Max(1, (int)Math.Ceiling(seconds / Options.Round - 1e-9));
            double dt = seconds / rounds;
            Warmth();
            for (int i = 0; i < rounds; ++i)
                Round(dt, outdoors, rain, snow);
        }

        /// <summary>How much water there is in all (litres: millimetres over square metres), standing, soaked in and as snow.</summary>
        public double Litres
        {
            get
            {
                double sum = 0;
                double area = _grid.Size * _grid.Size;
                for (int c = 0; c < _standing.Length; ++c)
                    sum += (_standing[c] + _soaked[c] + _snow[c]) * area;
                return sum;
            }
        }

        /// <summary>
        /// Over the land (not the sea): cubic metres of water standing, soaked in and lying as snow; of the land's columns, the share
        /// with snow on them (a millimetre of its water or more) and with water standing (a puddle: PuddleMm or more).
        /// </summary>
        public void Totals(out double standing, out double soaked, out double snow, out double snowy, out double puddles)
        {
            standing = soaked = snow = 0;
            int land = 0, white = 0, wet = 0;
            double area = _grid.Size * _grid.Size / 1000;
            for (int c = 0; c < _standing.Length; ++c)
            {
                if (_surface.Sea[c] || float.IsNaN(_surface.Height[c]))
                    continue;
                ++land;
                standing += _standing[c] * area;
                soaked += _soaked[c] * area;
                snow += _snow[c] * area;
                if (_snow[c] >= 1)
                    ++white;
                if (_standing[c] >= Options.PuddleMm)
                    ++wet;
            }
            snowy = land > 0 ? (double)white / land : 0;
            puddles = land > 0 ? (double)wet / land : 0;
        }

        // Each column's kind (0 nothing under it, 1 land, 2 water that takes any), how fast what is soaked into it sinks away (mm an
        // hour), the cell its surface lies in (-1: outside the cells), and, for a step, how much warmer than the air that cell is.
        byte[] _kind;
        float[] _seep, _warmth, _sinks;
        int[] _over;

        void Prepare()
        {
            if (_kind != null)
                return;
            int n = _grid.Nx * _grid.Ny;
            _kind = new byte[n];
            _seep = new float[n];
            _sinks = new float[n];
            _warmth = new float[n];
            _over = new int[n];
            var table = _grid.Materials;
            for (int c = 0; c < n; ++c)
            {
                _over[c] = -1;
                if (float.IsNaN(_surface.Height[c]))
                    continue;
                _kind[c] = _surface.Sea[c] ? (byte)2 : (byte)1;
                _seep[c] = (float)(Options.SeepMm * table[_surface.Material[c]][CellProperty.Soaks]);
                _sinks[c] = (float)(Options.SinksMm * table[_surface.Material[c]][CellProperty.Soaks]);
                int x = c % _grid.Nx, y = c / _grid.Nx;
                _grid.Middle(x, y, 0, out double px, out double py, out _);
                if (_grid.CellAt(px, py, _surface.Height[c] + .05, out _, out _, out int z))
                    _over[c] = z;
            }
        }

        /// <summary>Degrees warmer or colder something drifting makes a cell (CellFire.ChillAt); null: nothing does. Colder than freezing, what stands freezes (and lies as snow does).</summary>
        public Func<int, int, int, double> Chill;

        /// <summary>The wind in the cells (none: still air): wet ground dries faster where it blows.</summary>
        public CellWind Wind;

        // How much warmer than the air the cell each wet or snowy column's surface lies in is (the heat's; none without it), and how
        // fast the wind blows over it.
        void Warmth()
        {
            Prepare();
            int nx = _grid.Nx;
            var wind = Wind;
            if (_windy == null)
                _windy = new float[_snow.Length];
            // How much of the wind gets to each column's surface, kept till the flow changes (the wind turns, a door opens).
            if (wind != null && (_windOpen == null || _windWay != wind.Version))
            {
                _windOpen = _windOpen ?? new float[_snow.Length];
                for (int c = 0; c < _windOpen.Length; ++c)
                    _windOpen[c] = float.NaN;
                _windWay = wind.Version;
            }
            for (int c = 0; c < _snow.Length; ++c)
            {
                bool any = (_snow[c] > 0 || _soaked[c] > 0 || _standing[c] > 0) && _over[c] >= 0;
                _warmth[c] = any && _heat != null ? (float)Math.Max(0, _heat.ExcessAt(c % nx, c / nx, _over[c])) : 0;
                if (any && Chill != null)
                    _warmth[c] += (float)Chill(c % nx, c / nx, _over[c]);
                if (any && wind != null && wind.Speed > 0)
                {
                    if (float.IsNaN(_windOpen[c]))
                        _windOpen[c] = (float)wind.Open(c % nx, c / nx, _over[c]);
                    _windy[c] = (float)wind.Speed * _windOpen[c];
                }
                else
                    _windy[c] = 0;
            }
        }

        float[] _windy, _windOpen;
        int _windWay = -1;

        void Round(double dt, double outdoors, double rain, bool snow)
        {
            Prepare();
            var o = Options;
            int n = _grid.Nx * _grid.Ny;
            double hours = dt / 3600;
            float fall = (float)(rain * (snow ? o.SnowMm : o.RainMm) * hours);
            float drain = (float)(o.DrainMm * hours);
            // Drying: none while it rains, more the warmer (nothing below freezing), as mild weather at ten degrees; over a hot cell (a
            // roof over a fire) it steams off, rain or not.
            float dryMild = rain > 0 ? 0 : (float)(o.DryMm * hours), dryHot = (float)(o.DryMm * hours / 5);
            float melt = (float)(o.MeltMm * hours), air = (float)outdoors;
            bool anyStanding = false;
            for (int c = 0; c < n; ++c)
            {
                byte kind = _kind[c];
                if (kind == 0)
                    continue;
                if (kind == 2)
                {
                    _standing[c] = _soaked[c] = _snow[c] = 0;
                    continue;
                }
                float standing = _standing[c], soaked = _soaked[c], lying = _snow[c];
                if (fall == 0 && standing == 0 && soaked == 0 && lying == 0)
                    continue;
                if (fall > 0)
                {
                    if (snow)
                        lying += fall;
                    else
                        standing += fall;
                }
                // Snow melts over freezing: the air's degrees, and what the cell over it is warmer than the air.
                if (lying > 0)
                {
                    float degrees = air + _warmth[c];
                    if (degrees > 0)
                    {
                        float m = Math.Min(lying, melt * degrees);
                        lying -= m;
                        standing += m;
                    }
                }
                // In the cold of something drifting here, a puddle freezes over.
                if (Chill != null && standing > 0 && air + _warmth[c] < 0)
                {
                    float f = Math.Min(standing, (float)(hours * -(air + _warmth[c]) * 1.5));
                    standing -= f;
                    lying += f;
                }
                // Soaked up as far as it takes; some always drains away; sunk away, dried off: what stands first, then what is soaked in.
                float hold = _hold[c];
                if (standing > 0 && soaked < hold)
                {
                    float take = Math.Min(standing, hold - soaked);
                    standing -= take;
                    soaked += take;
                }
                standing = Math.Max(0, standing - drain - (soaked >= hold ? _sinks[c] * (float)hours : 0));
                if (soaked > 0)
                    soaked = Math.Max(0, soaked - _seep[c] * (float)hours);
                float warm = air + _warmth[c];
                // A fresh breeze (five metres a second) dries it twice as fast.
                float dry = dryMild * Math.Max(0, Math.Min(3, (warm + 5) / 15)) * (1 + _windy[c] / 5) + (warm > 60 ? dryHot * (warm - 60) : 0);
                if (dry > 0)
                {
                    float off = Math.Min(standing, dry);
                    standing -= off;
                    soaked = Math.Max(0, soaked - (dry - off));
                }
                if (standing < 1e-4f)
                    standing = 0;
                else
                    anyStanding = true;
                _standing[c] = standing;
                _soaked[c] = soaked;
                _snow[c] = lying;
            }
            if (anyStanding)
                Run();
        }

        // Standing water runs to the neighbours it stands higher than: of the difference a share, or all it has if more is asked of
        // it (off an eave, down a step); all columns at once, from where they stood.
        void Run()
        {
            int nx = _grid.Nx, ny = _grid.Ny, n = nx * ny;
            if (_moved == null)
            {
                _moved = new float[n];
                _level = new double[n];
            }
            var h = _surface.Height;
            for (int c = 0; c < n; ++c)
            {
                _moved[c] = 0;
                _level[c] = _kind[c] == 0 ? double.NaN : h[c] + _standing[c] / 1000.0;
            }
            double share = Options.Flow * 1000;
            var to = _to;
            var out4 = _out;
            for (int y = 0; y < ny; ++y)
                for (int x = 0; x < nx; ++x)
                {
                    int c = y * nx + x;
                    float have = _standing[c];
                    if (have <= 0)
                        continue;
                    double level = _level[c], asked = 0;
                    int k = 0;
                    for (int d = 0; d < 4; ++d)
                    {
                        int nb;
                        if (d == 0) { if (x == 0) continue; nb = c - 1; }
                        else if (d == 1) { if (x + 1 >= nx) continue; nb = c + 1; }
                        else if (d == 2) { if (y == 0) continue; nb = c - nx; }
                        else { if (y + 1 >= ny) continue; nb = c + nx; }
                        double lower = Options.Uphill ? _level[nb] - level : level - _level[nb];
                        if (!(lower > 0))
                            continue;
                        to[k] = nb;
                        out4[k] = share * lower;
                        asked += out4[k];
                        ++k;
                    }
                    if (k == 0)
                        continue;
                    double scale = asked > have ? have / asked : 1;
                    for (int i = 0; i < k; ++i)
                    {
                        float moved = (float)(out4[i] * scale);
                        _moved[to[i]] += moved;
                        _moved[c] -= moved;
                    }
                }
            for (int c = 0; c < n; ++c)
                if (_moved[c] != 0)
                    _standing[c] = Math.Max(0, _standing[c] + _moved[c]);
        }

        double[] _level;

        /// <summary>Millimetres of standing water a picture shows as deep as it shows (Picture's green).</summary>
        public const double PictureStanding = 10;
        /// <summary>Millimetres of the snow's water a picture shows as fully white (Picture's blue): thinner snow is patchy.</summary>
        public const double PictureSnow = 8;

        /// <summary>
        /// The water as a picture reads it, four bytes a column, x fastest: how wet (0..255), how much stands (to PictureStanding),
        /// how much snow (to PictureSnow), and how high the surface is, over the grid's height (0 its bottom, 255 its top; 0 too where
        /// there is no surface): what lies well below it in its column is under a roof, dry and bare.
        /// </summary>
        public byte[] Picture()
        {
            int n = _grid.Nx * _grid.Ny;
            var bytes = new byte[n * 4];
            double span = _grid.Nz * _grid.Size;
            byte B(double v) => (byte)Math.Round(255 * Math.Max(0, Math.Min(1, v)));
            for (int c = 0; c < n; ++c)
            {
                float h = _surface.Height[c];
                if (float.IsNaN(h))
                    continue;
                bool sea = _surface.Sea[c];
                bytes[c * 4] = sea ? (byte)255 : B(_standing[c] > .05f ? 1 : _hold[c] > 0 ? _soaked[c] / _hold[c] : 0);
                bytes[c * 4 + 1] = sea ? (byte)255 : B(_standing[c] / PictureStanding);
                bytes[c * 4 + 2] = B(_snow[c] / PictureSnow);
                bytes[c * 4 + 3] = B((h - _grid.Z0) / span);
            }
            return bytes;
        }

        /// <summary>
        /// Takes the water of another, of the town as it was cut before: what stood, was soaked in or lay as snow on each column, where the
        /// surface there is what it was; on what was built since there is none yet (a new roof is dry, with no snow).
        /// </summary>
        public void Carry(CellWater from)
        {
            var shift = CellShift.Between(from._grid, _grid);
            for (int y = 0; y < from._grid.Ny; ++y)
                for (int x = 0; x < from._grid.Nx; ++x)
                {
                    int was = y * from._grid.Nx + x, c = (y + shift.Y) * _grid.Nx + x + shift.X;
                    if (!In(x + shift.X, y + shift.Y) || _surface.Sea[c] || !(Math.Abs(_surface.Height[c] - from._surface.Height[was]) < .5f))
                        continue;
                    _standing[c] = from._standing[was];
                    _soaked[c] = from._soaked[was];
                    _snow[c] = from._snow[was];
                }
        }

        const string Magic = "GGWATER1";

        /// <summary>Writes the water: each column with any (standing, soaked in, as snow).</summary>
        public void Save(Stream stream)
        {
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true))
            {
                w.Write(Magic);
                w.Write(_grid.Nx);
                w.Write(_grid.Ny);
                int count = 0;
                for (int c = 0; c < _standing.Length; ++c)
                    if (_standing[c] > 0 || _soaked[c] > 0 || _snow[c] > 0)
                        ++count;
                w.Write(count);
                for (int c = 0; c < _standing.Length; ++c)
                    if (_standing[c] > 0 || _soaked[c] > 0 || _snow[c] > 0)
                    {
                        w.Write(c);
                        w.Write(_standing[c]);
                        w.Write(_soaked[c]);
                        w.Write(_snow[c]);
                    }
            }
        }

        /// <summary>Reads water written by Save into this one (dry where none was written); false: not the water of this grid.</summary>
        public bool Load(Stream stream)
        {
            using (var r = new BinaryReader(stream, System.Text.Encoding.UTF8, true))
            {
                if (r.ReadString() != Magic || r.ReadInt32() != _grid.Nx || r.ReadInt32() != _grid.Ny)
                    return false;
                Array.Clear(_standing, 0, _standing.Length);
                Array.Clear(_soaked, 0, _soaked.Length);
                Array.Clear(_snow, 0, _snow.Length);
                int count = r.ReadInt32();
                for (int i = 0; i < count; ++i)
                {
                    int c = r.ReadInt32();
                    _standing[c] = r.ReadSingle();
                    _soaked[c] = r.ReadSingle();
                    _snow[c] = r.ReadSingle();
                }
                return true;
            }
        }
    }
}
