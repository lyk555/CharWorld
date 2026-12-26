using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace GenerationGame.WorldCells
{
    /// <summary>
    /// A thing that can burn, in one cell (Docs/WorldPhysics_Plan_20261210.md 7.1, 7.5): a stretch of wall or roof (with the faces it
    /// closes), a floor, a table, a woodpile, the grass on a patch of ground. Its material says how it catches and burns; how much of
    /// it there is, how much is still to burn, how wet it is, whether the weather reaches it.
    /// </summary>
    public sealed class CellPart
    {
        public int Id;
        /// <summary>What it is, for whoever reads the tools (house3.wall.n).</summary>
        public string Name = "";
        public int X, Y, Z;
        /// <summary>
        /// A wall, a door or a roof stands between two cells: the other one (Across false: in one cell only). It is as hot as the
        /// hotter of the two, and burning it heats both.
        /// </summary>
        public bool Across;
        public int X2, Y2, Z2;
        /// <summary>Its material (an index in the grid's materials).</summary>
        public int Material;
        /// <summary>Kilograms of it.</summary>
        public double Kilograms;
        /// <summary>The share of it not burnt yet (1 whole, 0 burnt away).</summary>
        public double Left = 1;
        /// <summary>How wet (0 dry .. 1 soaked: of what its material soaks up).</summary>
        public double Wet;
        public bool Burning;
        /// <summary>How much the weather reaches it (0 indoors .. 1 a roof, the grass; an outside wall about .3): rain wets it, it dries out of doors.</summary>
        public double Exposed;
        /// <summary>The faces it closes (a wall, a roof, a door): open once it has burnt through.</summary>
        public List<(int X, int Y, int Z, CellFace Face)> Closes = new List<(int, int, int, CellFace)>();
        /// <summary>It has burnt through: its faces are open.</summary>
        public bool Through;
        /// <summary>When it first caught, and when it burnt out (world seconds; NaN: not yet).</summary>
        public double Caught = double.NaN, Out = double.NaN;
        /// <summary>When it caught this time (a fire on it grows from there).</summary>
        public double Since = double.NaN;
        /// <summary>What it was cut from (the scene's object, a placed copy of one counting as its own; 0 when laid out by hand).</summary>
        public int Owner;
        /// <summary>The middle of what it was cut from, scene metres (where water is thrown at it, where a lamp falls).</summary>
        public float Mx, My, Mz;
        // The last pass of its fire that looked at it (a part standing in two blocks is looked at once a pass).
        internal int Looked;
        /// <summary>Seconds it has been soaked through (nine tenths of what it takes up) without a break, and seconds it has been what it is (kept where its material turns by either).</summary>
        public double Soaked, Age;
        /// <summary>Its material has turned into another by itself, or it is gone so (CellFire.Turn).</summary>
        public bool Turned;
        /// <summary>A loose part (CellFire.AddLoose) taken up out of the cells: in someone's hands, in no cell, nothing burns it.</summary>
        public bool Lifted;
        /// <summary>Of a loose part: the part cut from the town it was taken out of (-1: none), and the kilograms it took from it.</summary>
        public int From = -1;
        public double Took;

        /// <summary>A copy (another world's own: what burns in one does not in the other).</summary>
        public CellPart Copy()
        {
            var p = (CellPart)MemberwiseClone();
            p.Closes = new List<(int, int, int, CellFace)>(Closes);
            return p;
        }
    }

    public sealed class CellFireOptions
    {
        /// <summary>Minutes a dry piece of wood takes to burn away once it has caught (a material's burn_rate is against this).</summary>
        public double WoodMinutes = 25;
        /// <summary>
        /// The heat a kilogram of dry wood burning a second gives, in the heat's units (degrees a second it would warm a cell of air by
        /// alone; a hearth's fire is a quarter of one): fifteen megajoules a kilogram into a cubic metre of air (1.2 kilojoules a degree).
        /// </summary>
        public double HeatPerKilogram = 12000;
        /// <summary>
        /// How hot a flame is (degrees): what burns heats its cell toward this, as fast as it gives heat, and never past it (a room on
        /// fire is as hot as its flames).
        /// </summary>
        public double Flame = 900;
        /// <summary>
        /// What a part feels of each hotter cell beside it that it can see (through a face at least half open), of the difference;
        /// several burning round it add up, to no more than the hottest of them: the fire's glow, how a burning table sets the next one
        /// going, how a room goes up all at once and a fire on open ground spreads round, not along the grid.
        /// </summary>
        public double Glow = .5;
        /// <summary>The same of a cell corner to corner with it, on the same level (seen past both cells between).</summary>
        public double GlowCorner = .15;
        /// <summary>What is left of a thing that burnt and turned into another material (wood to charcoal), of its weight.</summary>
        public double Remains = .25;
        /// <summary>World seconds a step is while anything burns.</summary>
        public double Step = 60;
        /// <summary>How fast rain wets what it falls on: of what it soaks up, an hour of steady rain (rain 1) on what is fully exposed.</summary>
        public double RainWets = 2;
        /// <summary>How fast what is wet dries, against its material's hours.</summary>
        public double Dries = 1;
        /// <summary>The smoke's own numbers (null: the usual).</summary>
        public CellSmokeOptions Smoke;
        /// <summary>What this world has drifting in its air besides smoke.</summary>
        public List<CellDriftSaid> Drifts = new List<CellDriftSaid>();
        /// <summary>Makes a drift's own rule of its code (the host's: this module runs no code); null: none can be.</summary>
        public Func<string, ICellDriftRule> RuleOf;
        /// <summary>Litres of water a kilogram of a material that soaks up as wood (soaks 1) takes to be soaked.</summary>
        public double LitresPerKilogram = .5;
        /// <summary>Degrees of a cell of air a litre of water takes to boil away (2.26 megajoules against 1.2 kilojoules a degree).</summary>
        public double Boils = 1900;
        /// <summary>Of water thrown into a cell, the share that boils there at once (the rest runs down what it hits, wetting it).</summary>
        public double ThrownBoils = .03;
        /// <summary>
        /// Minutes a fire on dry wood takes to grow from where it caught to all of the part (faster for what burns faster): a lamp
        /// knocked over is a small flame first.
        /// </summary>
        public double Grows = 4;
        /// <summary>
        /// Out of doors in the wind a flame leans over: of its heat, the share carried into the next cell downwind (through an open
        /// face), the wind's speed over this many metres a second, at most MostLean (a gale lays a fire half over into the next cell).
        /// </summary>
        public double LeanSpeed = 10, MostLean = .5;
        /// <summary>
        /// Sparks: of what burns out under the sky in a wind over SparkWind metres a second, a kilogram burnt throws this many at a
        /// wind of ten metres a second (more in a harder wind); each flies downwind this many seconds of the wind (half again to
        /// one and a half, a little to the side) and lands on what is highest there; something dry that catches as easily as thatch,
        /// dry grass, straw (catching under SparkCatches degrees: not green leaves, not cloth) may catch from it, the drier the likelier
        /// (SparkTakes at the driest).
        /// </summary>
        public double SparksPerKilogram = 6, SparkWind = 2, SparkFlight = 1.2, SparkCatches = 240, SparkTakes = .25;
    }

    /// <summary>
    /// Fire in a town's cells (Docs/WorldPhysics_Plan_20261210.md 7.5): the same few rules everywhere, whoever lit it and whether
    /// anybody watches. A part catches when its cell is as hot as its material catches at and it is dry enough; burning, it heats its
    /// cell (CellHeat, as a hearth does) and is used up as fast as its material burns; burnt away it turns into what its material
    /// turns into (wood into charcoal, which can burn on) and opens the faces it closed, so the heat and the fire go through. Nothing
    /// else is written: the fire goes from part to part through the heat. Rain wets what is out in it, heat and dry weather dry it;
    /// water thrown wets what is in a cell and cools it. While anything burns the heat is worked out a minute at a time; else as the
    /// caller steps. The same each time: parts are gone through in the order of their ids, the heat's blocks in theirs.
    /// </summary>
    public sealed class CellFire
    {
        readonly CellGrid _grid;
        readonly CellHeat _heat;
        readonly List<CellPart> _parts;
        readonly Dictionary<int, CellPart> _byId = new Dictionary<int, CellPart>();
        readonly Dictionary<int, List<CellPart>> _byBlock = new Dictionary<int, List<CellPart>>();
        readonly Dictionary<long, List<CellPart>> _byCell = new Dictionary<long, List<CellPart>>();
        readonly List<CellPart> _exposed;
        readonly SortedDictionary<int, CellPart> _burning = new SortedDictionary<int, CellPart>();
        // The parts that have caught (burning, burnt, burnt through, or put out after catching), till they are mended.
        readonly SortedDictionary<int, CellPart> _touched = new SortedDictionary<int, CellPart>();
        public readonly CellFireOptions Options;

        /// <summary>The smoke what burns gives off (Docs/WorldPhysics_Plan_20261210.md 7.7), stepped with the fire.</summary>
        public readonly CellSmoke Smoke;

        /// <summary>What drifts in this world's air besides smoke (CellDriftSaid), each by itself; and milliseconds spent on them.</summary>
        public readonly IReadOnlyList<CellDrift> Drifts;
        public double DriftMs { get; private set; }

        /// <summary>How thick one of them is in a cell (0: none of it, or none of that name).</summary>
        public double DriftAt(string id, int x, int y, int z) => Drifts.FirstOrDefault(d => d.Said.Id == id)?.At(x, y, z) ?? 0;

        /// <summary>Degrees warmer (or colder) the drifts make a cell.</summary>
        public double ChillAt(int x, int y, int z)
        {
            double sum = 0;
            foreach (var d in Drifts)
                if (d.Said.Degrees != 0)
                    sum += d.Said.Degrees * d.At(x, y, z);
            return sum;
        }

        /// <summary>The heat as it stands, to read while a step of it is worked out, the drifts' warmth or cold with it.</summary>
        public CellHeatFrozen Freeze()
        {
            var frozen = _heat.Freeze();
            foreach (var d in Drifts)
                if (d.Said.Degrees != 0)
                    foreach (int b in d.Smoke.Blocks)
                        frozen.Add(b, d.Smoke.InBlock(b), d.Said.Degrees);
            return frozen;
        }

        /// <summary>Milliseconds spent stepping, by what: the weather, burning, the heat, boiling, catching, the smoke (what it costs, said by the tools).</summary>
        public readonly double[] Spent = new double[6];

        /// <summary>Goes up with every change (a step, a light, water thrown, a repair, a load): what shows the fire need look again only then.</summary>
        public int Version { get; private set; }

        /// <summary>The parts that have caught since they were cut or mended, in the order of their ids.</summary>
        public IEnumerable<CellPart> Touched => _touched.Values;

        /// <summary>World seconds the fire has gone (its own clock: what Step was given).</summary>
        public double Now { get; private set; }

        // The weather's temperature the last step was given (a flame's heat is toward its own temperature, kept as an excess over it).
        double _outdoors = 10;

        // Roofs and floors resting on what burns, which of them have fallen in, and which rest on each part.
        readonly List<CellRest> _rests;
        readonly bool[] _fallen;
        readonly Dictionary<int, List<int>> _restsOn = new Dictionary<int, List<int>>();
        // The coolest anything here catches at (degrees): a block nowhere near it is not looked at for catching.
        readonly double _leastIgnites;
        // The parts of a material that turns into another by itself here (nothing in most worlds), and how long since they were looked at.
        List<CellPart> _turning;
        double _sinceTurned;

        /// <summary>The hour of the day (0 to 24), set by whoever steps it: some materials turn by night or by day.</summary>
        public double Hour = 12;

        // Each pass over the parts its own number (CellPart.Looked); the names of the parts' flames in the heat, made once.
        int _pass;
        readonly Dictionary<int, (string Here, string There)> _names = new Dictionary<int, (string, string)>();

        public CellFire(CellGrid grid, CellHeat heat, IEnumerable<CellPart> parts, CellFireOptions options = null, IEnumerable<CellRest> rests = null)
        {
            _grid = grid;
            _heat = heat;
            Options = options ?? new CellFireOptions();
            _parts = parts.OrderBy(p => p.Id).ToList();
            Smoke = new CellSmoke(grid, heat, Options.Smoke);
            Drifts = Options.Drifts.Select(d => new CellDrift(grid, heat, d, d.Rule.Length > 0 ? Options.RuleOf?.Invoke(d.Rule) : null)).ToList();
            foreach (var p in _parts)
            {
                _byId[p.Id] = p;
                Index(p, p.X, p.Y, p.Z);
                if (p.Across && grid.BlockOf(p.X2, p.Y2, p.Z2) != grid.BlockOf(p.X, p.Y, p.Z))
                    Index(p, p.X2, p.Y2, p.Z2, cell: false);
                if (p.Across)
                    Index(p, p.X2, p.Y2, p.Z2, block: false);
                if (p.Burning)
                    _burning[p.Id] = p;
                if (p.Burning || p.Through || !double.IsNaN(p.Caught))
                    _touched[p.Id] = p;
            }
            _exposed = _parts.Where(p => p.Exposed > 0).ToList();
            _rests = (rests ?? Enumerable.Empty<CellRest>()).ToList();
            _fallen = new bool[_rests.Count];
            for (int r = 0; r < _rests.Count; ++r)
                foreach (int on in _rests[r].On)
                {
                    if (!_restsOn.TryGetValue(on, out var those))
                        _restsOn[on] = those = new List<int>();
                    those.Add(r);
                }
            _turning = _parts.Where(p => grid.Materials[p.Material].Turns).ToList();
            _leastIgnites = grid.Materials.All.Where(m => m.Burns).Select(m => m[CellProperty.Ignites]).DefaultIfEmpty(CellProperty.Ignites.Most).Min();
            foreach (var p in _burning.Values)
                Kindle(p);
        }

        /// <summary>A part by its id, or null.</summary>
        public CellPart Part(int id) => _byId.TryGetValue(id, out var p) ? p : null;

        /// <summary>The parts in a cell (a wall or a roof in both of its).</summary>
        public IReadOnlyList<CellPart> In(int x, int y, int z) =>
            _byCell.TryGetValue(Key(x, y, z), out var here) ? (IReadOnlyList<CellPart>)here : Array.Empty<CellPart>();

        /// <summary>The parts burning now, in the order of their ids.</summary>
        public IEnumerable<CellPart> BurningParts => _burning.Values;

        /// <summary>How many roofs and floors have fallen in.</summary>
        public int Fallen => _fallen.Count(f => f);

        /// <summary>The roofs and floors fallen in (the face each was, which the picture no longer draws).</summary>
        public IEnumerable<CellRest> FallenIn => Enumerable.Range(0, _rests.Count).Where(r => _fallen[r]).Select(r => _rests[r]);

        void Index(CellPart p, int x, int y, int z, bool block = true, bool cell = true)
        {
            if (block)
            {
                int b = _grid.BlockOf(x, y, z);
                if (!_byBlock.TryGetValue(b, out var inBlock))
                    _byBlock[b] = inBlock = new List<CellPart>();
                inBlock.Add(p);
            }
            if (cell)
            {
                long c = Key(x, y, z);
                if (!_byCell.TryGetValue(c, out var inCell))
                    _byCell[c] = inCell = new List<CellPart>();
                inCell.Add(p);
            }
        }

        public IReadOnlyList<CellPart> Parts => _parts;
        public int Burning => _burning.Count;

        // ── loose parts: what is carried about the town (Docs/HandledThings_Plan_20261222.md 24) ──

        /// <summary>
        /// The ids of loose parts start here, above any part cut from a town: a thing of the scene one can pick up (a crate, a basket),
        /// once it was moved from where it was built, burns, gets wet and dries where it now is, as a part of its own.
        /// </summary>
        public const int LooseIds = 1 << 28;

        /// <summary>Whether a part is a loose one (AddLoose), not cut from the town.</summary>
        public static bool IsLoose(CellPart p) => p.Id >= LooseIds;

        /// <summary>
        /// A loose part (its id LooseIds or more, not taken) into the fire: in its cell (or none, Lifted), among the parts in the order of
        /// their ids, rained on as Exposed says. As it stands: what it is made of, how much of it is left, how wet, whether alight.
        /// </summary>
        public void AddLoose(CellPart p)
        {
            if (p.Id < LooseIds || _byId.ContainsKey(p.Id))
                throw new ArgumentException($"a loose part's id is {LooseIds} or more and not taken: {p.Id}");
            p.Across = false;
            int at = _parts.BinarySearch(p, ById);
            _parts.Insert(at < 0 ? ~at : at, p);
            _byId[p.Id] = p;
            if (_grid.Materials[p.Material].Turns)
                _turning.Add(p);
            if (!p.Lifted)
                Settle(p);
            else if (p.Burning)
                Quench(p);
            if (p.Burning)
            {
                _burning[p.Id] = p;
                Kindle(p);
            }
            if (p.Burning || p.Through || !double.IsNaN(p.Caught))
                _touched[p.Id] = p;
            ++Version;
        }

        /// <summary>
        /// A loose part put somewhere else (its cell; the middle of it, scene metres; how much the weather reaches it there): what burns
        /// burns on there. Lifted false: it was in someone's hands.
        /// </summary>
        public void MoveLoose(int id, int x, int y, int z, float mx, float my, float mz, double exposed)
        {
            if (!_byId.TryGetValue(id, out var p) || !IsLoose(p) || !_grid.Inside(x, y, z))
                return;
            if (!p.Lifted && p.X == x && p.Y == y && p.Z == z && p.Exposed == exposed)
            {
                (p.Mx, p.My, p.Mz) = (mx, my, mz);
                return;
            }
            bool burning = p.Burning;
            if (burning)
                Quench(p);
            if (!p.Lifted)
                Unsettle(p);
            (p.X, p.Y, p.Z, p.Mx, p.My, p.Mz, p.Exposed, p.Lifted) = (x, y, z, mx, my, mz, exposed, false);
            Settle(p);
            if (burning)
            {
                p.Burning = true;
                _burning[p.Id] = p;
                Kindle(p);
            }
            ++Version;
        }

        /// <summary>A loose part taken up into someone's hands: in no cell; if it was alight it is put out (beaten out, dropped and stamped on).</summary>
        public void LiftLoose(int id)
        {
            if (!_byId.TryGetValue(id, out var p) || !IsLoose(p) || p.Lifted)
                return;
            if (p.Burning)
                Quench(p);
            Unsettle(p);
            p.Lifted = true;
            ++Version;
        }

        /// <summary>A loose part made new (what burnt away of it was got anew): of its material and weight again, whole, dry, never alight, where it lies.</summary>
        public void RenewLoose(int id, int material, double kilograms)
        {
            if (!_byId.TryGetValue(id, out var p) || !IsLoose(p) || material < 0)
                return;
            if (p.Burning)
                Quench(p);
            p.Material = material;
            p.Kilograms = kilograms;
            p.Left = 1;
            p.Wet = 0;
            p.Through = false;
            p.Caught = p.Out = p.Since = double.NaN;
            p.Turned = false;
            p.Age = p.Soaked = 0;
            _touched.Remove(p.Id);
            ++Version;
        }

        static readonly Comparer<CellPart> ById = Comparer<CellPart>.Create((a, b) => a.Id.CompareTo(b.Id));

        // Into the cell's and the block's lists, and the weather's, each in the order of the ids.
        void Settle(CellPart p)
        {
            void Into(List<CellPart> list)
            {
                int at = list.BinarySearch(p, ById);
                list.Insert(at < 0 ? ~at : at, p);
            }
            int b = _grid.BlockOf(p.X, p.Y, p.Z);
            if (!_byBlock.TryGetValue(b, out var inBlock))
                _byBlock[b] = inBlock = new List<CellPart>();
            Into(inBlock);
            long c = Key(p.X, p.Y, p.Z);
            if (!_byCell.TryGetValue(c, out var inCell))
                _byCell[c] = inCell = new List<CellPart>();
            Into(inCell);
            if (p.Exposed > 0)
                Into(_exposed);
        }

        void Unsettle(CellPart p)
        {
            if (_byBlock.TryGetValue(_grid.BlockOf(p.X, p.Y, p.Z), out var inBlock))
                inBlock.Remove(p);
            if (_byCell.TryGetValue(Key(p.X, p.Y, p.Z), out var inCell))
                inCell.Remove(p);
            _exposed.Remove(p);
        }

        long Key(int x, int y, int z) => ((long)z * _grid.Ny + y) * _grid.Nx + x;

        double Of(CellPart p, CellProperty property) => _grid.Materials[p.Material][property];

        bool CanBurn(CellPart p) => p.Left > 0 && Of(p, CellProperty.Fuel) > 0 && Of(p, CellProperty.Ignites) < CellProperty.Ignites.Most;

        /// <summary>
        /// How hot a part is: its cell's temperature (the hotter of the two for a wall), and the glow of a hotter cell beside it that it
        /// can see; with the weather's temperature outdoors.
        /// </summary>
        public double TemperatureOf(CellPart p, double outdoors)
        {
            double t = Felt(p.X, p.Y, p.Z);
            return outdoors + (p.Across ? Math.Max(t, Felt(p.X2, p.Y2, p.Z2)) : t);
        }

        // A cell's excess and the glow of the hotter cells it sees round it.
        double Felt(int x, int y, int z)
        {
            double here = _heat.ExcessAt(x, y, z), hottest = here, glow = 0;
            bool Open(int fx, int fy, int fz, CellFace face) => _heat.OpenOf(fx, fy, fz, face, out _) >= .5;
            void See(int nx, int ny, int nz, double share)
            {
                double t = _heat.ExcessAt(nx, ny, nz);
                if (t <= here)
                    return;
                hottest = Math.Max(hottest, t);
                glow += share * (t - here);
            }
            bool w = Open(x - 1, y, z, CellFace.East), e = Open(x, y, z, CellFace.East);
            bool s = Open(x, y - 1, z, CellFace.North), n = Open(x, y, z, CellFace.North);
            if (w) See(x - 1, y, z, Options.Glow);
            if (e) See(x + 1, y, z, Options.Glow);
            if (s) See(x, y - 1, z, Options.Glow);
            if (n) See(x, y + 1, z, Options.Glow);
            if (Open(x, y, z - 1, CellFace.Up)) See(x, y, z - 1, Options.Glow);
            if (Open(x, y, z, CellFace.Up)) See(x, y, z + 1, Options.Glow);
            if (Options.GlowCorner > 0)
            {
                // Corner to corner: seen past both cells between (the faces on both ways round open).
                if (w && s && Open(x - 1, y - 1, z, CellFace.North) && Open(x - 1, y - 1, z, CellFace.East)) See(x - 1, y - 1, z, Options.GlowCorner);
                if (e && s && Open(x + 1, y - 1, z, CellFace.North) && Open(x, y - 1, z, CellFace.East)) See(x + 1, y - 1, z, Options.GlowCorner);
                if (w && n && Open(x - 1, y, z, CellFace.North) && Open(x - 1, y + 1, z, CellFace.East)) See(x - 1, y + 1, z, Options.GlowCorner);
                if (e && n && Open(x + 1, y, z, CellFace.North) && Open(x, y + 1, z, CellFace.East)) See(x + 1, y + 1, z, Options.GlowCorner);
            }
            return here + Math.Min(hottest - here, glow);
        }

        /// <summary>Sets a part alight (a torch held to it, a lamp knocked over, a god's fire), if there is anything in it to burn and it is dry enough.</summary>
        public bool Light(int id)
        {
            if (!_byId.TryGetValue(id, out var p) || p.Burning || !CanBurn(p) || p.Wet > Of(p, CellProperty.BurnsWet))
                return false;
            p.Burning = true;
            if (double.IsNaN(p.Caught))
                p.Caught = Now;
            p.Since = Now;
            _burning[p.Id] = p;
            _touched[p.Id] = p;
            Kindle(p);
            ++Version;
            return true;
        }

        // The chimneys: where each hearth's smoke comes out over the roofs, and how much it gives off now (cells' worth a second).
        readonly SortedDictionary<string, (int X, int Y, int Z, double Rate)> _chimneys = new SortedDictionary<string, (int, int, int, double)>(StringComparer.Ordinal);

        /// <summary>
        /// A hearth's chimney: the cell over the roofs its smoke comes out into, and how much it gives off from now (cells' worth a
        /// second; 0 while the hearth is out), set again each step as the hearth burns (the world's LightHearths).
        /// </summary>
        public void SetChimney(string id, int x, int y, int z, double perSecond) => _chimneys[id] = (x, y, z, Math.Max(0, perSecond));

        /// <summary>The chimneys, by their hearths' ids in order: where they come out and how much they give off now.</summary>
        public IEnumerable<(int X, int Y, int Z, double Rate)> Chimneys => _chimneys.Values;

        /// <summary>The wind in the cells (none: still air): flames lean into the cell downwind, what is out in it dries faster.</summary>
        public CellWind Wind;

        /// <summary>The water on the town's surface (none: the weather and the parts' own exposure only): what lies at that surface
        /// is kept as wet as it is there (CellWater.WetIn).</summary>
        public CellWater Water;

        /// <summary>
        /// Water thrown into a cell (litres): some boils and cools the cell, what is in it gets wet, what burns there and gets too wet
        /// goes out. Returns the litres left over, that run down off what they hit (onto the ground under it: CellWater.Pour).
        /// </summary>
        public double Douse(int x, int y, int z, double litres)
        {
            ++Version;
            double boiled = litres * Options.ThrownBoils;
            _heat.TakeHeat(x, y, z, boiled * Options.Boils);
            double left = litres - boiled;
            if (!_byCell.TryGetValue(Key(x, y, z), out var here))
                return left;
            double share = litres / here.Count;
            foreach (var p in here)
            {
                double holds = Holds(p), was = p.Wet;
                p.Wet = Math.Min(1, p.Wet + share / holds);
                left -= (p.Wet - was) * holds;
                if (p.Burning && p.Wet > Of(p, CellProperty.BurnsWet))
                    Quench(p);
            }
            return Math.Max(0, left);
        }

        double Holds(CellPart p) => Math.Max(.1, p.Kilograms * Math.Max(.05, Of(p, CellProperty.Soaks)) * Options.LitresPerKilogram);

        /// <summary>
        /// Its smoke is not gone into (a fire lived through while nobody is there to see it): nine tenths of the work of a big one, and next to
        /// nothing of what burns depends on it. The air is clear from the moment this is said.
        /// </summary>
        public bool Smokeless
        {
            get => _smokeless;
            set
            {
                if (_smokeless = value)
                    Smoke.Clear();
            }
        }

        bool _smokeless;

        /// <summary>What burns burns out, here and now, and nothing more catches from it.</summary>
        public void BurnOut()
        {
            foreach (var p in _burning.Values)
                p.Left = 0;
            Burn(Options.Step);
            ++Version;
        }

        /// <summary>
        /// The fire and the heat on by `seconds`, with the weather (outdoors: degrees; rain: 0 none .. 1 steady): a minute at a time
        /// while anything burns, else in one step.
        /// </summary>
        public void Step(double seconds, double outdoors, double rain)
        {
            double left = seconds;
            while (left > 1e-6)
            {
                _outdoors = outdoors;
                _heat.Hottest = Math.Max(1, Options.Flame - outdoors);
                double dt = _burning.Count > 0 ? Math.Min(Options.Step, left) : left;
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                Weather(dt, rain, outdoors);
                long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
                Burn(dt);
                long t2 = System.Diagnostics.Stopwatch.GetTimestamp();
                _heat.Step(dt);
                long t3 = System.Diagnostics.Stopwatch.GetTimestamp();
                Now += dt;
                Boil(outdoors);
                long t4 = System.Diagnostics.Stopwatch.GetTimestamp();
                Catch(outdoors);
                Sparks(dt);
                if (_turning.Count > 0)
                    Turn(dt, outdoors);
                long t5 = System.Diagnostics.Stopwatch.GetTimestamp();
                // The smoke of what burns now (what caught just now gives off from the next step).
                Smoke.ClearGiven();
                foreach (var p in _burning.Values)
                {
                    double given = p.Kilograms * BurntShare(p) * Grown(p) * Of(p, CellProperty.BurnSmoke) * Smoke.Options.PerKilogram;
                    if (p.Across)
                    {
                        Smoke.Give(p.X, p.Y, p.Z, given / 2);
                        Smoke.Give(p.X2, p.Y2, p.Z2, given / 2);
                    }
                    else
                        Smoke.Give(p.X, p.Y, p.Z, given);
                }
                foreach (var c in _chimneys.Values)
                    if (c.Rate > 0)
                        Smoke.Give(c.X, c.Y, c.Z, c.Rate);
                if (!Smokeless)
                    Smoke.Step(dt);
                long t6 = System.Diagnostics.Stopwatch.GetTimestamp();
                foreach (var d in Drifts)
                    d.Step(dt, Hour, rain, outdoors, Wind);
                DriftMs += (System.Diagnostics.Stopwatch.GetTimestamp() - t6) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                double ms = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                Spent[0] += (t1 - t0) * ms;
                Spent[1] += (t2 - t1) * ms;
                Spent[2] += (t3 - t2) * ms;
                Spent[3] += (t4 - t3) * ms;
                Spent[4] += (t5 - t4) * ms;
                Spent[5] += (t6 - t5) * ms;
                left -= dt;
                ++Version;
            }
        }

        // Rain wets what is out in it (as much as it soaks up; what does not soak stays dry); everything wet dries as it would in still
        // air at its temperature, the material's hours at a mild one and faster warmer (past boiling, Boil has it); with the water,
        // what lies at its surface no drier than the water keeps it.
        void Weather(double dt, double rain, double outdoors)
        {
            var water = Water;
            var wind = Wind;
            foreach (var p in _exposed)
            {
                if (rain > 0 && Of(p, CellProperty.Soaks) > 0)
                    p.Wet = 1 - (1 - p.Wet) * Math.Exp(-rain * p.Exposed * Options.RainWets * dt / 3600);
                if (p.Wet > 0)
                    Dry(p, dt, Warmth(p, outdoors), wind == null || wind.Speed <= 0 ? 0 : p.Exposed * wind.Speed * WindOn(p, wind));
                // What lies at the surface rain falls on is as wet as the water there keeps it: a roof under snow, thatch not yet dried
                // out after the rain, a woodpile in a puddle.
                if (water != null && Of(p, CellProperty.Soaks) > 0)
                {
                    double kept = water.WetIn(p.X, p.Y, p.Z);
                    if (p.Across)
                        kept = Math.Max(kept, water.WetIn(p.X2, p.Y2, p.Z2));
                    if (kept > p.Wet)
                        p.Wet = kept;
                }
            }
            // Indoors, only what is warm dries noticeably: the parts in the blocks holding heat.
            int pass = ++_pass;
            foreach (int b in _heat.HeldBlocks())
                if (_byBlock.TryGetValue(b, out var those))
                    foreach (var p in those)
                        if (p.Exposed <= 0 && p.Wet > 0 && p.Looked != pass)
                        {
                            p.Looked = pass;
                            Dry(p, dt, Warmth(p, outdoors));
                        }
        }

        // How much of the wind gets to a part (the more of its two cells'), kept for the flow (till the wind turns, a door opens).
        float[] _partWind;
        int _partWindWay = -1;
        double WindOn(CellPart p, CellWind wind)
        {
            if (_partWind == null || _partWindWay != wind.Version)
            {
                _partWind = _partWind ?? new float[_parts.Count];
                for (int i = 0; i < _partWind.Length; ++i)
                    _partWind[i] = float.NaN;
                _partWindWay = wind.Version;
            }
            if (p.Id < 0 || p.Id >= _partWind.Length)
                return wind.Open(p.X, p.Y, p.Z);
            float open = _partWind[p.Id];
            if (float.IsNaN(open))
                _partWind[p.Id] = open = (float)(p.Across ? Math.Max(wind.Open(p.X, p.Y, p.Z), wind.Open(p.X2, p.Y2, p.Z2)) : wind.Open(p.X, p.Y, p.Z));
            return open;
        }

        // Faster warmer, and in the wind (a fresh breeze, five metres a second, dries twice as fast).
        void Dry(CellPart p, double dt, double temperature, double wind = 0)
        {
            if (Options.Dries <= 0)
                return;
            double hours = Math.Max(.05, Of(p, CellProperty.DriesHours)) / Options.Dries / (1 + Math.Max(0, Math.Min(100, temperature) - 20) / 30) / (1 + wind / 5);
            p.Wet = Math.Max(0, p.Wet - dt / 3600 / hours);
        }

        // A part's own cells' temperature, no glow (what warms the water in it).
        double Warmth(CellPart p, double outdoors)
        {
            double t = _heat.ExcessAt(p.X, p.Y, p.Z);
            return outdoors + (p.Across ? Math.Max(t, _heat.ExcessAt(p.X2, p.Y2, p.Z2)) : t);
        }

        // The most each held block is over the weather, this step (what could be hot enough near a part is no hotter than the most
        // of its block and the blocks round it).
        Dictionary<int, double> _most;

        Dictionary<int, double> Most()
        {
            var most = new Dictionary<int, double>();
            foreach (int b in _heat.HeldBlocks())
                most[b] = _heat.MostIn(b);
            return most;
        }

        // The hottest a part in a block could feel: the most of the block and of the 26 round it.
        double Near(int b)
        {
            int bx = b % _grid.Bx, by = b / _grid.Bx % _grid.By, bz = b / (_grid.Bx * _grid.By);
            double hot = 0;
            for (int dz = -1; dz <= 1; ++dz)
                for (int dy = -1; dy <= 1; ++dy)
                    for (int dx = -1; dx <= 1; ++dx)
                    {
                        int x = bx + dx, y = by + dy, z = bz + dz;
                        if (x < 0 || y < 0 || z < 0 || x >= _grid.Bx || y >= _grid.By || z >= _grid.Bz)
                            continue;
                        if (_most.TryGetValue((z * _grid.By + y) * _grid.Bx + x, out double m) && m > hot)
                            hot = m;
                    }
            return hot;
        }

        // Past boiling, the water in what is wet boils away with the heat of its cell above a hundred degrees: the cell stays near a
        // hundred till it is dry (wet grass by a fire takes the fire's heat, and the fire may burn out first).
        void Boil(double outdoors)
        {
            _most = Most();
            int pass = ++_pass;
            foreach (int b in _heat.HeldBlocks())
            {
                if (!_byBlock.TryGetValue(b, out var those) || outdoors + Near(b) <= 100)
                    continue;
                foreach (var p in those)
                {
                    if (p.Wet <= 0 || p.Looked == pass)
                        continue;
                    p.Looked = pass;
                    BoilIn(p, p.X, p.Y, p.Z, outdoors);
                    if (p.Across && p.Wet > 0)
                        BoilIn(p, p.X2, p.Y2, p.Z2, outdoors);
                }
            }
        }

        void BoilIn(CellPart p, int x, int y, int z, double outdoors)
        {
            double above = outdoors + _heat.ExcessAt(x, y, z) - 100;
            if (above <= 0)
                return;
            double water = p.Wet * Holds(p), boiled = Math.Min(water, above / Options.Boils);
            p.Wet = Math.Max(0, (water - boiled) / Holds(p));
            _heat.TakeHeat(x, y, z, boiled * Options.Boils);
        }

        /// <summary>How often what turns by itself is looked at (world seconds), at least.</summary>
        public const double TurnEvery = 10 * 60;

        // What this world says turns into something else by itself does (hot, cold, soaked or old enough, by night or day, beside some
        // material): the parts of those materials, every ten minutes; in the order of their ids, by how all of them stood before.
        void Turn(double dt, double outdoors)
        {
            _sinceTurned += dt;
            if (_sinceTurned < TurnEvery - 1e-6)
                return;
            double went = _sinceTurned;
            _sinceTurned = 0;
            bool night = Hour < 6 || Hour >= 20;
            var turns = new List<(CellPart Part, CellBecomes Into)>();
            foreach (var p in _turning)
            {
                if (p.Left <= 0)
                    continue;
                p.Age += went;
                p.Soaked = p.Wet >= .9 ? p.Soaked + went : 0;
                foreach (var b in _grid.Materials[p.Material].Becomes)
                    if (b.Said && b.When != CellChange.Burnt && Due(p, b, outdoors, night))
                    {
                        turns.Add((p, b));
                        break;
                    }
            }
            foreach (var (p, b) in turns)
                Become(p, b.Into.Length > 0 ? _grid.Materials.IndexOf(b.Into) : -1);
            if (turns.Count > 0)
            {
                _turning = _turning.Where(p => p.Left > 0 && _grid.Materials[p.Material].Turns).ToList();
                TurnedCount += turns.Count;
                ++Version;
            }
        }

        /// <summary>How many parts have turned into something else by themselves (for the tools).</summary>
        public int TurnedCount { get; private set; }

        bool Due(CellPart p, CellBecomes b, double outdoors, bool night)
        {
            switch (b.When)
            {
                case CellChange.Above: return TemperatureOf(p, outdoors) + ChillOf(p, true) > b.Threshold;
                case CellChange.Below: return Math.Min(_heat.ExcessAt(p.X, p.Y, p.Z), p.Across ? _heat.ExcessAt(p.X2, p.Y2, p.Z2) : double.MaxValue) + ChillOf(p, false) + outdoors < b.Threshold;
                case CellChange.In:
                    double least = Math.Max(.02, b.Threshold);
                    return DriftAt(b.Beside, p.X, p.Y, p.Z) >= least || p.Across && DriftAt(b.Beside, p.X2, p.Y2, p.Z2) >= least
                        || DriftAt(b.Beside, p.X, p.Y, p.Z + 1) >= least;
                case CellChange.Soaked: return p.Soaked > 0 && p.Soaked >= b.Threshold * 3600;
                case CellChange.Aged: return p.Age >= b.Threshold * 86400;
                case CellChange.Night: return night;
                case CellChange.Day: return !night;
                case CellChange.Beside:
                    int of = _grid.Materials.IndexOf(b.Beside);
                    return of > 0 && (Near(p.X, p.Y, p.Z, of, p) || p.Across && Near(p.X2, p.Y2, p.Z2, of, p));
                default: return false;
            }
        }

        // What the drifts make of a part's warmth: the warmest of its cells' (hot), the coldest.
        double ChillOf(CellPart p, bool hot)
        {
            if (Drifts.Count == 0)
                return 0;
            double a = ChillAt(p.X, p.Y, p.Z), b = p.Across ? ChillAt(p.X2, p.Y2, p.Z2) : a;
            return hot ? Math.Max(a, b) : Math.Min(a, b);
        }

        // Whether some of a material stands in a cell or one that shares a face with it: filling the cell, closing a face of it, or a part in it.
        bool Near(int x, int y, int z, int material, CellPart not)
        {
            bool In(int cx, int cy, int cz)
            {
                if (!_grid.Inside(cx, cy, cz))
                    return false;
                if (_grid.FillOf(cx, cy, cz) == material)
                    return true;
                for (int f = 0; f < 3; ++f)
                    if (_heat.OpenOf(cx, cy, cz, (CellFace)f, out ushort wall) < 1 && wall == material)
                        return true;
                if (_byCell.TryGetValue(Key(cx, cy, cz), out var here))
                    foreach (var q in here)
                        if (q != not && q.Left > 0 && q.Material == material)
                            return true;
                return false;
            }
            return In(x, y, z) || In(x - 1, y, z) || In(x + 1, y, z) || In(x, y - 1, z) || In(x, y + 1, z) || In(x, y, z - 1) || In(x, y, z + 1);
        }

        /// <summary>
        /// A part becomes another material (-1: nothing, it is gone, what it closed open and what rested on it fallen in), as much of it as there is
        /// of what it was.
        /// </summary>
        public void Become(CellPart p, int into)
        {
            if (p.Burning)
                Quench(p);
            p.Turned = true;
            p.Age = p.Soaked = 0;
            _touched[p.Id] = p;
            ++Version;
            if (into < 0)
            {
                p.Left = 0;
                Open(p);
                return;
            }
            double density = Math.Max(1, Of(p, CellProperty.Density));
            p.Material = into;
            p.Kilograms *= Of(p, CellProperty.Density) / density;
            p.Left = 1;
            foreach (var (x, y, z, face) in p.Closes)
                _heat.SetFace(x, y, z, face, _heat.OpenOf(x, y, z, face, out _), (ushort)into);
            if (_grid.Materials[into].Turns && !_turning.Contains(p))
                _turning = _turning.Concat(new[] { p }).OrderBy(q => q.Id).ToList();
        }

        // What a part closed is open (it burnt through, it is gone); a roof or a floor that rested on it and on nothing else left falls in.
        void Open(CellPart p)
        {
            if (p.Through)
                return;
            p.Through = true;
            foreach (var (x, y, z, face) in p.Closes)
                _heat.SetFace(x, y, z, face, 1, 0);
            if (_restsOn.TryGetValue(p.Id, out var resting))
                foreach (int r in resting)
                    if (!_fallen[r] && _rests[r].On.All(on => !_byId.TryGetValue(on, out var under) || under.Through))
                    {
                        _fallen[r] = true;
                        _heat.SetFace(_rests[r].X, _rests[r].Y, _rests[r].Z, _rests[r].Face, 1, 0);
                    }
        }

        void Burn(double dt)
        {
            foreach (var p in _burning.Values.ToList())
            {
                p.Left -= BurntShare(p) * dt;
                if (p.Left > 0)
                    continue;
                p.Left = 0;
                p.Burning = false;
                p.Out = Now + dt;
                _burning.Remove(p.Id);
                Unkindle(p);
                // Burnt through (the planks are gone, though charcoal may lie there and glow).
                Open(p);
                // It turns into what its material turns into burnt (charcoal, ash), lighter; or it is gone.
                var turns = _grid.Materials[p.Material].Becomes.FirstOrDefault(b => b.When == CellChange.Burnt);
                int into = turns != null && turns.Into.Length > 0 ? _grid.Materials.IndexOf(turns.Into) : -1;
                if (into >= 0)
                {
                    p.Material = into;
                    p.Kilograms *= Options.Remains;
                    p.Left = 1;
                }
            }
        }

        // The share of a burning part that burns away a second: its material's rate against wood's minutes, slower the wetter.
        double BurntShare(CellPart p) => Of(p, CellProperty.BurnRate) / (Options.WoodMinutes * 60) * (1 - .7 * p.Wet);

        // A burning part is a flame in its cell (half in each if it stands between two): it gives what burns of it a second times its
        // material's heat to a cell as cold as outdoors, less as the cell nears the flame's temperature, nothing past it. A fire just
        // caught is on a bit of it, and grows over the part in the material's minutes.
        // How far over the part a fire on it has grown (a tenth just caught, all of it in the material's minutes).
        double Grown(CellPart p)
        {
            double rate = Math.Max(.01, Of(p, CellProperty.BurnRate));
            return double.IsNaN(p.Since) ? 1 : Math.Max(.1, Math.Min(1, (Now - p.Since) / (Options.Grows * 60 / rate)));
        }

        void Kindle(CellPart p)
        {
            double grown = Grown(p);
            double power = grown * p.Kilograms * Of(p, CellProperty.Fuel) * BurntShare(p) * Of(p, CellProperty.BurnHeat) * Options.HeatPerKilogram;
            double toward = Math.Max(1, Options.Flame - _outdoors), pull = power / toward;
            var name = NameOf(p);
            if (p.Across)
            {
                Lean(name.Here, p.X, p.Y, p.Z, pull / 2, toward);
                Lean(name.There, p.X2, p.Y2, p.Z2, pull / 2, toward);
            }
            else
                Lean(name.Here, p.X, p.Y, p.Z, pull, toward);
        }

        /// <summary>Where the sparks' draws start (each world its own: the world's seed).</summary>
        public ulong SparkSeed = 1;

        /// <summary>Sparks that have set something alight (for the tools).</summary>
        public int SparksCaught { get; private set; }

        // What burns out under the sky in a wind throws sparks downwind (Options.SparksPerKilogram); one landing on something dry that
        // catches easily may set it alight. Each spark drawn from the seed, the moment, the part and its number: the same each time.
        void Sparks(double dt)
        {
            var wind = Wind;
            var o = Options;
            if (wind == null || wind.Speed < o.SparkWind || _burning.Count == 0)
                return;
            List<CellPart> lit = null;
            long moment = (long)Math.Round(Now * 10);
            foreach (var p in _burning.Values)
            {
                if (p.Exposed <= 0)
                    continue;
                int sz = p.Across ? Math.Max(p.Z, p.Z2) : p.Z;
                double speed = wind.SpeedAt(p.X, p.Y, sz + 1);
                if (speed < o.SparkWind)
                    continue;
                double expected = Grown(p) * p.Kilograms * BurntShare(p) * dt * o.SparksPerKilogram * speed / 10;
                int count = (int)Math.Floor(expected) + (Draw(moment, p.Id, -1) < expected - Math.Floor(expected) ? 1 : 0);
                for (int k = 0; k < Math.Min(count, 50); ++k)
                {
                    double far = speed * o.SparkFlight * (.5 + Draw(moment, p.Id, 3 * k)), aside = (Draw(moment, p.Id, 3 * k + 1) - .5) * far * .4;
                    int tx = (int)Math.Floor(p.X + .5 + (wind.X * far - wind.Y * aside) / _grid.Size);
                    int ty = (int)Math.Floor(p.Y + .5 + (wind.Y * far + wind.X * aside) / _grid.Size);
                    if (tx < 0 || ty < 0 || tx >= _grid.Nx || ty >= _grid.Ny)
                        continue;
                    int top = wind.TopOf(tx, ty);
                    double chance = Draw(moment, p.Id, 3 * k + 2);
                    for (int tz = Math.Max(0, top - 1); tz <= top && tz < _grid.Nz; ++tz)
                    {
                        if (!_byCell.TryGetValue(Key(tx, ty, tz), out var here))
                            continue;
                        foreach (var q in here)
                        {
                            if (q.Burning || q.Exposed <= 0 || !CanBurn(q) || Of(q, CellProperty.Ignites) > o.SparkCatches)
                                continue;
                            double dry = 1 - q.Wet / Math.Max(.01, Of(q, CellProperty.BurnsWet));
                            if (dry > 0 && chance < o.SparkTakes * dry)
                                (lit ?? (lit = new List<CellPart>())).Add(q);
                        }
                    }
                }
            }
            if (lit == null)
                return;
            foreach (var q in lit)
                if (Light(q.Id))
                    ++SparksCaught;
        }

        // A draw from 0 to 1 for a spark.
        double Draw(long moment, int part, int k)
        {
            ulong x = SparkSeed ^ 0x9E3779B97F4A7C15UL;
            x = Mix(x + (ulong)moment * 0xBF58476D1CE4E5B9UL);
            x = Mix(x + (ulong)(uint)part * 0x94D049BB133111EBUL);
            x = Mix(x + (ulong)(uint)(k + 7));
            return (x >> 11) * (1.0 / (1UL << 53));
        }

        static ulong Mix(ulong z)
        {
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        // A flame in a cell, leaning with the wind (Options.LeanSpeed): some of its heat goes into the cell downwind, if the face
        // between is open (the hot air carried off; a fire runs downwind).
        void Lean(string id, int x, int y, int z, double pull, double toward)
        {
            double share = 0;
            int nx = x, ny = y;
            var wind = Wind;
            if (wind != null && wind.Speed > 0)
            {
                // The way the wind goes there (round the house, along the lane), on the level.
                wind.Flow(x, y, z, out double fx, out double fy, out _);
                share = Math.Min(Options.MostLean, wind.Speed * Math.Sqrt(fx * fx + fy * fy) / Options.LeanSpeed);
                if (Math.Abs(fx) >= Math.Abs(fy))
                    nx += fx > 0 ? 1 : -1;
                else
                    ny += fy > 0 ? 1 : -1;
                if (share <= 0 || !_grid.Inside(nx, ny, z) || _grid.FillOf(nx, ny, z) != 0
                    || _heat.OpenOf(Math.Min(x, nx), Math.Min(y, ny), z, nx != x ? CellFace.East : CellFace.North, out _) < .5)
                    share = 0;
            }
            _heat.SetFlame(id, x, y, z, pull * (1 - share), toward);
            string lee = LeeName(id);
            if (share > 0)
                _heat.SetFlame(lee, nx, ny, z, pull * share, toward);
            else
                _heat.SetSource(lee, x, y, z, 0);
        }

        readonly Dictionary<string, string> _lee = new Dictionary<string, string>(StringComparer.Ordinal);
        string LeeName(string id)
        {
            if (!_lee.TryGetValue(id, out var lee))
                _lee[id] = lee = id + ">";
            return lee;
        }

        void Unkindle(CellPart p)
        {
            var name = NameOf(p);
            _heat.SetSource(name.Here, p.X, p.Y, p.Z, 0);
            _heat.SetSource(LeeName(name.Here), p.X, p.Y, p.Z, 0);
            if (p.Across)
            {
                _heat.SetSource(name.There, p.X2, p.Y2, p.Z2, 0);
                _heat.SetSource(LeeName(name.There), p.X2, p.Y2, p.Z2, 0);
            }
        }

        (string Here, string There) NameOf(CellPart p)
        {
            if (!_names.TryGetValue(p.Id, out var name))
            {
                string here = "fire." + p.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
                _names[p.Id] = name = (here, here + "+");
            }
            return name;
        }

        void Quench(CellPart p)
        {
            p.Burning = false;
            _burning.Remove(p.Id);
            Unkindle(p);
        }

        // What burns and is soaked goes out; what burns on gives the heat it burns at now; what is hot enough catches (looked for only
        // in blocks where something near is as hot as anything here catches at).
        void Catch(double outdoors)
        {
            foreach (var p in _burning.Values.ToList())
                // (Too wet, or this world's fire does not take it any more.)
                if (p.Wet > Of(p, CellProperty.BurnsWet) || Of(p, CellProperty.Ignites) >= CellProperty.Ignites.Most)
                    Quench(p);
                else
                    Kindle(p);
            _most = _most ?? Most();
            int pass = ++_pass;
            foreach (int b in _heat.HeldBlocks())
            {
                double near = outdoors + Near(b);
                if (!_byBlock.TryGetValue(b, out var those) || near < _leastIgnites)
                    continue;
                foreach (var p in those)
                {
                    if (p.Burning || p.Looked == pass)
                        continue;
                    p.Looked = pass;
                    // Nothing round it is as hot as it catches at (what it feels is no hotter than the most of its block and those round it).
                    if (Of(p, CellProperty.Ignites) > near || !CanBurn(p) || p.Wet > Of(p, CellProperty.BurnsWet))
                        continue;
                    if (TemperatureOf(p, outdoors) < Of(p, CellProperty.Ignites))
                        continue;
                    p.Burning = true;
                    if (double.IsNaN(p.Caught))
                        p.Caught = Now;
                    p.Since = Now;
                    _burning[p.Id] = p;
                    _touched[p.Id] = p;
                    Kindle(p);
                }
            }
        }

        /// <summary>
        /// Parts made as they were (a house repaired as it was, Docs/WorldPhysics_Plan_20261210.md 12.9): each given back its material,
        /// weight and dryness from the parts as cut, not burning, its faces and the roofs that rested on it back as the grid has them.
        /// </summary>
        public void Restore(IEnumerable<CellPart> asCut)
        {
            var mended = new HashSet<int>();
            foreach (var was in asCut)
            {
                if (!_byId.TryGetValue(was.Id, out var p))
                    continue;
                if (p.Burning)
                    Quench(p);
                p.Material = was.Material;
                p.Kilograms = was.Kilograms;
                p.Left = 1;
                p.Wet = 0;
                p.Through = false;
                p.Caught = p.Out = p.Since = double.NaN;
                p.Turned = false;
                p.Age = p.Soaked = 0;
                foreach (var (x, y, z, face) in p.Closes)
                    _heat.ClearFace(x, y, z, face);
                mended.Add(p.Id);
                _touched.Remove(p.Id);
            }
            for (int r = 0; r < _rests.Count; ++r)
                if (_fallen[r] && _rests[r].On.Any(mended.Contains))
                {
                    _fallen[r] = false;
                    _heat.ClearFace(_rests[r].X, _rests[r].Y, _rests[r].Z, _rests[r].Face);
                }
            ++Version;
        }

        /// <summary>
        /// Which part of a town cut again (now, in grid) is each part of the town as it was cut before (before, in was): the same thing's,
        /// of the same material, in the same place; -1 for one that is gone. By their places in before.Parts (their ids). The cuts
        /// alone, no world's fire: worked out on any thread.
        /// </summary>
        public static int[] Same(CellGrid was, CellParts before, CellGrid grid, CellParts now)
        {
            var same = new int[before.Parts.Count];
            if (ReferenceEquals(before, now))
            {
                for (int i = 0; i < same.Length; ++i)
                    same[i] = i;
                return same;
            }
            var shift = CellShift.Between(was, grid);
            (string, string, int, int, int, int, int, int) KeyOf(CellParts cut, CellMaterials table, CellPart p, int dx, int dy, int dz) =>
                (cut.OwnerOf(p), table[p.Material].Id, p.X + dx, p.Y + dy, p.Z + dz,
                    p.Across ? p.X2 + dx : int.MinValue, p.Across ? p.Y2 + dy : int.MinValue, p.Across ? p.Z2 + dz : int.MinValue);
            var mine = new Dictionary<(string, string, int, int, int, int, int, int), int>(now.Parts.Count);
            foreach (var p in now.Parts)
            {
                var key = KeyOf(now, grid.Materials, p, 0, 0, 0);
                if (!mine.ContainsKey(key))
                    mine[key] = p.Id;
            }
            for (int i = 0; i < same.Length; ++i)
                same[i] = mine.TryGetValue(KeyOf(before, was.Materials, before.Parts[i], shift.X, shift.Y, shift.Z), out int id) ? id : -1;
            return same;
        }

        /// <summary>
        /// Takes the fire of another, of the town as it was cut before (this one new, on the town cut again, its heat carried already): each
        /// part that is the same (Same) is as wet, as burnt and as alight as it was, its faces open where it had burnt through, and the
        /// roofs fallen in are fallen in; what was built since is whole, what was taken down is gone.
        /// </summary>
        public void Carry(CellFire from, CellParts before, int[] same)
        {
            var shift = CellShift.Between(from._grid, _grid);
            Now = from.Now;
            _outdoors = from._outdoors;
            foreach (var was in from._parts)
            {
                // A loose part goes along as it is (the world puts it where it lies again in the town cut anew).
                if (IsLoose(was))
                {
                    if (_byId.ContainsKey(was.Id))
                        continue;
                    var loose = was.Copy();
                    int itsMaterial = _grid.Materials.IndexOf(from._grid.Materials[was.Material].Id);
                    if (itsMaterial < 0)
                        continue;
                    loose.Material = itsMaterial;
                    loose.From = was.From >= 0 && was.From < same.Length ? same[was.From] : -1;
                    (loose.X, loose.Y, loose.Z) = (was.X + shift.X, was.Y + shift.Y, was.Z + shift.Z);
                    if (!loose.Lifted && !_grid.Inside(loose.X, loose.Y, loose.Z))
                        loose.Lifted = true;
                    AddLoose(loose);
                    continue;
                }
                bool caught = !double.IsNaN(was.Caught) || was.Through || was.Left < 1 || was.Turned;
                if (!caught && was.Wet <= 0 && was.Age <= 0 || same[was.Id] < 0)
                    continue;
                var p = Part(same[was.Id]);
                p.Wet = was.Wet;
                p.Age = was.Age;
                p.Soaked = was.Soaked;
                p.Turned = was.Turned;
                int material = caught ? _grid.Materials.IndexOf(from._grid.Materials[was.Material].Id) : -1;
                if (material < 0)
                    continue;
                p.Material = material;
                // The same share of it is left (cut again, the same thing may weigh a little more or less).
                double cut = before.Parts[was.Id].Kilograms;
                p.Kilograms = cut > 0 ? was.Kilograms * (p.Kilograms / cut) : was.Kilograms;
                p.Left = was.Left;
                p.Caught = was.Caught;
                p.Out = was.Out;
                p.Since = was.Since;
                p.Through = was.Through;
                _touched[p.Id] = p;
                if (p.Through)
                    foreach (var (x, y, z, face) in p.Closes)
                        _heat.SetFace(x, y, z, face, 1, 0);
                else if (p.Turned)
                    foreach (var (x, y, z, face) in p.Closes)
                        _heat.SetFace(x, y, z, face, _heat.OpenOf(x, y, z, face, out _), (ushort)p.Material);
                if (!was.Burning)
                    continue;
                p.Burning = true;
                _burning[p.Id] = p;
                Kindle(p);
            }
            var fallen = new HashSet<(int, int, int, CellFace)>(from.FallenIn.Select(r => (r.X + shift.X, r.Y + shift.Y, r.Z + shift.Z, r.Face)));
            for (int r = 0; fallen.Count > 0 && r < _rests.Count; ++r)
                if (fallen.Contains((_rests[r].X, _rests[r].Y, _rests[r].Z, _rests[r].Face)))
                {
                    _fallen[r] = true;
                    _heat.SetFace(_rests[r].X, _rests[r].Y, _rests[r].Z, _rests[r].Face, 1, 0);
                }
            Smoke.Carry(from.Smoke);
            foreach (var d in Drifts)
                if (from.Drifts.FirstOrDefault(x => x.Said.Id == d.Said.Id) is CellDrift had)
                    d.Smoke.Carry(had.Smoke);
            _sinceTurned = from._sinceTurned;
            TurnedCount = from.TurnedCount;
            _turning = _parts.Where(p => p.Left > 0 && _grid.Materials[p.Material].Turns).ToList();
            ++Version;
        }

        // (With loose parts the magic says so, and they are written whole before the rest: a fire without them is written as before.)
        const string Magic = "GGFIRE2", Before = "GGFIRE1", WithDrifts = "GGFIRE3", WithLoose = "GGFIRE4", WithLooseAndDrifts = "GGFIRE5";

        /// <summary>
        /// Writes what has changed in the parts (Docs/WorldSave_Plan_20261211.md): those wet, burning or burnt, the roofs fallen in, the
        /// fire's clock. The heat is the heat's (the faces opened are kept there). Load, on a fire made from the same parts as cut, goes
        /// on exactly as this would have.
        /// </summary>
        public void Save(Stream stream)
        {
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true))
            {
                var loose = _parts.Where(IsLoose).ToList();
                w.Write(loose.Count > 0 ? Drifts.Count > 0 ? WithLooseAndDrifts : WithLoose : Drifts.Count > 0 ? WithDrifts : Magic);
                w.Write(Now);
                w.Write(_outdoors);
                if (loose.Count > 0)
                {
                    w.Write(loose.Count);
                    foreach (var p in loose)
                    {
                        w.Write(p.Id);
                        w.Write(p.Name ?? "");
                        w.Write(_grid.Materials[p.Material].Id);
                        w.Write(p.Kilograms);
                        w.Write(p.X);
                        w.Write(p.Y);
                        w.Write(p.Z);
                        w.Write(p.Mx);
                        w.Write(p.My);
                        w.Write(p.Mz);
                        w.Write(p.Exposed);
                        w.Write(p.Owner);
                        w.Write(p.Lifted);
                        w.Write(p.From);
                        w.Write(p.Took);
                    }
                }
                var changed = _parts.Where(p => p.Wet > 0 || !double.IsNaN(p.Caught) || p.Burning || p.Through || p.Turned || p.Age > 0).ToList();
                w.Write(changed.Count);
                foreach (var p in changed)
                {
                    w.Write(p.Id);
                    bool caught = !double.IsNaN(p.Caught) || p.Through || p.Left < 1 || p.Turned, aged = p.Age > 0 || p.Soaked > 0;
                    w.Write((byte)((p.Burning ? 1 : 0) | (p.Through ? 2 : 0) | (caught ? 4 : 0) | (aged ? 8 : 0) | (p.Turned ? 16 : 0)));
                    w.Write(p.Wet);
                    if (aged)
                    {
                        w.Write(p.Age);
                        w.Write(p.Soaked);
                    }
                    if (!caught)
                        continue;
                    w.Write(_grid.Materials[p.Material].Id);
                    w.Write(p.Kilograms);
                    w.Write(p.Left);
                    w.Write(p.Caught);
                    w.Write(p.Out);
                    w.Write(p.Since);
                }
                var fallen = Enumerable.Range(0, _fallen.Length).Where(r => _fallen[r]).ToList();
                w.Write(fallen.Count);
                foreach (int r in fallen)
                    w.Write(r);
            }
            Smoke.Save(stream);
            if (Drifts.Count == 0)
                return;
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true))
                w.Write(Drifts.Count);
            foreach (var d in Drifts)
            {
                using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true))
                    w.Write(d.Said.Id);
                d.Smoke.Save(stream);
            }
        }

        /// <summary>Takes up what Save wrote, on a fire made from the parts as cut (a part of a material this world has not is left as cut).</summary>
        public void Load(Stream stream)
        {
            bool smoke, drifts;
            using (var r = new BinaryReader(stream, System.Text.Encoding.UTF8, true))
            {
                string magic = r.ReadString();
                if (magic != Magic && magic != Before && magic != WithDrifts && magic != WithLoose && magic != WithLooseAndDrifts)
                    throw new InvalidDataException("not a town's fire");
                smoke = magic != Before;
                drifts = magic == WithDrifts || magic == WithLooseAndDrifts;
                Now = r.ReadDouble();
                _outdoors = r.ReadDouble();
                if (magic == WithLoose || magic == WithLooseAndDrifts)
                {
                    int loose = r.ReadInt32();
                    for (int i = 0; i < loose; ++i)
                    {
                        var p = new CellPart { Id = r.ReadInt32(), Name = r.ReadString() };
                        int material = _grid.Materials.IndexOf(r.ReadString());
                        p.Kilograms = r.ReadDouble();
                        (p.X, p.Y, p.Z) = (r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
                        (p.Mx, p.My, p.Mz) = (r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                        p.Exposed = r.ReadDouble();
                        p.Owner = r.ReadInt32();
                        p.Lifted = r.ReadBoolean();
                        p.From = r.ReadInt32();
                        p.Took = r.ReadDouble();
                        // (Of a material this world has not, or where this town has no cell: not taken.)
                        if (material < 0 || _byId.ContainsKey(p.Id))
                            continue;
                        p.Material = material;
                        if (!p.Lifted && !_grid.Inside(p.X, p.Y, p.Z))
                            p.Lifted = true;
                        AddLoose(p);
                    }
                }
                int count = r.ReadInt32();
                for (int i = 0; i < count; ++i)
                {
                    int id = r.ReadInt32();
                    byte flags = r.ReadByte();
                    double wet = r.ReadDouble();
                    var p = Part(id);
                    double age = 0, soaked = 0;
                    if ((flags & 8) != 0)
                    {
                        age = r.ReadDouble();
                        soaked = r.ReadDouble();
                    }
                    if (p != null)
                    {
                        p.Wet = wet;
                        p.Age = age;
                        p.Soaked = soaked;
                        p.Turned = (flags & 16) != 0;
                    }
                    if ((flags & 4) == 0)
                        continue;
                    int material = _grid.Materials.IndexOf(r.ReadString());
                    double kg = r.ReadDouble(), left = r.ReadDouble(), caught = r.ReadDouble(), gone = r.ReadDouble(), since = r.ReadDouble();
                    if (p == null || material < 0)
                        continue;
                    p.Material = material;
                    p.Kilograms = kg;
                    p.Left = left;
                    p.Caught = caught;
                    p.Out = gone;
                    p.Since = since;
                    p.Through = (flags & 2) != 0;
                    p.Burning = (flags & 1) != 0;
                    if (p.Burning)
                        _burning[p.Id] = p;
                    _touched[p.Id] = p;
                }
                count = r.ReadInt32();
                for (int i = 0; i < count; ++i)
                {
                    int at = r.ReadInt32();
                    if (at >= 0 && at < _fallen.Length)
                        _fallen[at] = true;
                }
                ++Version;
            }
            _turning = _parts.Where(p => p.Left > 0 && _grid.Materials[p.Material].Turns).ToList();
            // The smoke after it (kept since the fire had smoke).
            if (smoke)
                Smoke.Load(stream);
            if (!drifts)
                return;
            int kept;
            using (var r = new BinaryReader(stream, System.Text.Encoding.UTF8, true))
                kept = r.ReadInt32();
            for (int i = 0; i < kept; ++i)
            {
                string id;
                using (var r = new BinaryReader(stream, System.Text.Encoding.UTF8, true))
                    id = r.ReadString();
                // (One this world no longer has is read past.)
                (Drifts.FirstOrDefault(d => d.Said.Id == id)?.Smoke ?? new CellSmoke(_grid, _heat)).Load(stream);
            }
        }
    }
}
