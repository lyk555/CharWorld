using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;
using GenerationGame.WorldCells;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>A hearth of a building (the scene's answer, asked/hearths.json): where its fire burns, scene metres.</summary>
    public sealed class LifeHearth
    {
        public string Building = "";
        public double X, Y, Z;
    }

    /// <summary>
    /// The world's physics on the ledger (Docs/WorldPhysics_Plan_20261210.md 7.5, 7.6, W5): the town cut into cells with the heat in
    /// them, the hearths of its buildings, and the cold as people feel it. A world given no cells (UseCells) is as it was: no one is
    /// cold and nothing burns. With cells, the heat goes on in steps of HeatStep from the first midnight, whatever the ledger is
    /// advanced by, with the hearths as the ledger has them between its events, so the same seed and deeds give the same heat.
    ///
    /// Hearths (as habit has it, before any mind decides): one burns while someone of its building is there and awake and it is cool
    /// out (under 16 degrees) or a meal is being cooked (six to eight, five to seven); one is banked low through a cold night (under 8)
    /// while someone sleeps there. In a town whose goods have firewood (life.goods{ fuel = true }), a fire burns it: a bundle in two
    /// hours going, a fifth of that banked, from the home's larder (a shop's from its keeper's stock); with none, it does not burn. Someone at home
    /// in their free time with little left goes and buys some, from whoever sells it or the ship. Doors (the ways in the scene's code answered): shut, but for a place that
    /// keeps open hours while it is open; each world keeps its own (CellHeat.SetFace), the grid is shared.
    ///
    /// Cold (a need, as hunger is): how cold someone feels where they are (the cell a metre over where they stand, outdoors in the
    /// wind as much of it as gets there (WindOn), in clothes wet from the rain (UnderSky, SoakedBy), warmer at work or on the move, warmer still asleep in their bed) works it up below a line (10 degrees in
    /// summer clothes, lower as people dress for a colder season) and down above; cold for long, their temper goes;
    /// chilled through for hours, they fall ill; cold in their free time, they go somewhere warm.
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>The heat is worked out every half world hour (each step one step back, steady for any length).</summary>
        public const double HeatStep = 30 * Minute;
        // A hearth's fire going, and banked for the night (degrees a second it would warm a cell of air by on its own).
        double HearthFire => _town.Rules[LifeRules.HearthFire];
        double HearthBanked => HearthFire / LifeRules.HearthFire.Usual * .08;

        /// <summary>
        /// The line below which someone gets colder at a moment (degrees, as felt; LifeRules.ColdBelow in summer clothes); above it they warm
        /// up. People dress for the season: the colder the season, the lower the line. What each one wears does not count yet
        /// (CharacterData's clothes could say how warm they are).
        /// </summary>
        public double ComfortableAt(double t)
        {
            double season = SeasonWarmthAt(t), comfortable = _town.Rules[LifeRules.ColdBelow];
            return double.IsNaN(season) ? comfortable : comfortable - Math.Max(0, Math.Min(10, (15 - season) * .6));
        }

        // The scene's cells and the heat in them (the heat saved apart: SaveState's stream).
        [LifeNotSaved] CellGrid _cellGrid;
        [LifeNotSaved] CellHeat _heat;
        // The water on the town's surface (W7: rain, puddles, wet, snow), with the cells when they have a surface.
        [LifeNotSaved] CellWater _water;

        // The wind in the cells (W8: which way and how fast it goes in each, round the houses, CellWind), with the cells; set from
        // the weather at the start of each step of the heat, its flow worked out for the faces this world has then (a door open, a
        // wall burnt through: CellWind.Changed), on a worker with AsyncHeat, before the step.
        [LifeNotSaved] CellWind _wind;
        [LifeNotSaved] System.Threading.Tasks.Task _windWork;
        // What the flow being read was worked out with: the way the wind blew and how fast (the weather at the start of the heat's step;
        // a speed under 0: none yet), and the faces not as in the town's flow (CellWind.Changed). Kept, so a world read back works out
        // the very same flow without asking the weather again (which stretch of it is kept depends on who asked last).
        double _windX, _windY, _windSpeed = -1;
        List<long> _windFaces;

        /// <summary>The wind in the town's cells, or null (no cells, or before the first step of its heat).</summary>
        public CellWind Wind => _wind;

        // The wind in the cells as the weather has it at the start of the heat's step, given to what it blows on.
        void BlowWind()
        {
            if (_cellGrid == null)
                return;
            SettleWind();
            var w = WeatherAt(_heatAt);
            _windX = w.WindX;
            _windY = w.WindY;
            _windSpeed = !HasWeather ? 0 : w.WindSpeed;
            _windFaces = null;
            StartWind();
        }

        // The wind as kept (_windX, _windY, _windSpeed), with this world's faces now (none kept: as they are) or as kept (_windFaces),
        // its flow begun.
        void StartWind()
        {
            if (_wind == null)
                _wind = new CellWind(_cellGrid, _doors.SelectMany(d => d.Faces));
            double speed = _windSpeed;
            _wind.Set(_windX, _windY, speed);
            if (_windFaces == null)
                _windFaces = new List<long>(_wind.Changed(_heat));
            // It carries warmth out of a house it goes through (two doors open on a windy day), as it does smoke.
            _heat.Wind = _wind;
            if (_fire != null)
            {
                _fire.Wind = _wind;
                _fire.Smoke.Wind = _wind;
            }
            if (_water != null)
                _water.Wind = _wind;
            if (speed <= 0)
                return;
            var wind = _wind;
            var faces = _windFaces.ToArray();
            if (_asyncHeat)
            {
                _windWork = System.Threading.Tasks.Task.Run(() => wind.Settle(faces));
                // The town's flow for the way it will blow next (the weather a few hours on, looked at without keeping it), worked
                // out meanwhile.
                var next = PeekWeather(_heatAt + 3 * Hour);
                int way = CellWind.WayOf(next.WindX, next.WindY);
                if (way != wind.Way)
                    wind.Prepare(way);
            }
            else
                wind.Settle(faces);
        }

        // The weather at a moment, the world's weather kept as it was (WeatherAt keeps the stretch asked for and the skies worked out so
        // far, and those are written with the world: looking ahead must not change them).
        LifeWeather PeekWeather(double t)
        {
            var kept = _lastWeather;
            int skies = _skies.Count;
            var w = WeatherAt(t);
            _lastWeather = kept;
            if (_skies.Count > skies)
                _skies.RemoveRange(skies, _skies.Count - skies);
            return w;
        }

        // Waits for the wind's flow being worked out on a worker.
        void SettleWind()
        {
            var work = _windWork;
            if (work == null)
                return;
            _windWork = null;
            try
            {
                work.Wait();
            }
            catch (AggregateException e) when (e.InnerExceptions.Count == 1)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
            }
        }

        /// <summary>How much of the town's wind gets to where someone is (0 indoors with no draught, or in a lee .. 1 in the open), with
        /// the cells; on the way somewhere, most of it (a way is mostly in the street); indoors, where they would be (TemperatureOf).</summary>
        public double WindOn(LifeState s)
        {
            if (_wind == null || _wind.Speed <= 0)
                return s.Inside && !s.Walking ? 0 : 1;
            if (s.Walking)
                return .8;
            double[] at = s.To;
            if (s.Inside)
            {
                var place = _town.Place(s.Place);
                if (place == null || place.Ways.Count == 0)
                    return 0;
                at = Indoors(place, place.Ways[0]);
            }
            if (at == null || !_cellGrid.CellAt(at[0], at[1], at[2] + 1.5, out int x, out int y, out int z))
                return s.Inside ? 0 : 1;
            SettleWind();
            return _wind.Open(x, y, z);
        }

        /// <summary>The water on the town's surface, or null (no cells, or cells without the surface rain falls on).</summary>
        public CellWater Water => _water;

        /// <summary>Millimetres of the snow's water laid over the town when it takes its cells in winter (the snow of the season so far).</summary>
        public const double WinterSnowMm = 30;

        // The cold of what drifts here reaches the water on the ground.
        static void ChillWater(CellFire fire, CellWater water)
        {
            if (water != null && fire != null)
                water.Chill = fire.Drifts.Any(d => d.Said.Degrees != 0) ? fire.ChillAt : (Func<int, int, int, double>)null;
        }

        // The water for cells (none without their surface): snow already lying in winter.
        CellWater MakeWater(CellGrid grid, CellHeat heat)
        {
            if (grid.Surface == null)
                return null;
            var water = new CellWater(grid, grid.Surface, heat, WaterOptions(_town.Rules));
            if (SeasonOf(DayOf(Now)) == 3)
                water.LaySnow(WinterSnowMm);
            return water;
        }

        // The weather a step of the water is worked out in (at the heat's step's start): degrees outdoors, rain (0 none .. 1 steady), snow.
        (double Outdoors, double Rain, bool Snow) WaterWeather() => WaterWeather(_heatAt);

        (double Outdoors, double Rain, bool Snow) WaterWeather(double t)
        {
            var w = WeatherAt(t);
            double outdoors = OutdoorsAt(t);
            return (double.IsNaN(outdoors) ? Mild : outdoors, w.Wet ? Math.Max(.2, w.Rain) : 0, w.Snow);
        }

        // The water on by a step of the heat, in the weather at its start (worked out before, on the world's own thread).
        void StepWater(double step, (double Outdoors, double Rain, bool Snow) weather) =>
            _water?.Step(step, weather.Outdoors, weather.Rain, weather.Snow);

        /// <summary>
        /// The ground of a town whose cells have just begun, or begun again, as the weather until now left it. For a town beside others:
        /// they lie under one sky, and the snow and the wet would end in a line at the border. The rain of the last two days (what is
        /// older has dried), and the snow since the ground was bare, within the year. As cold as outdoors: the heat is only now beginning.
        /// </summary>
        public void GroundAsItWas()
        {
            if (_water == null)
                return;
            double snow = 0, most = 0, from = _heatAt - 2 * Day, first = Math.Max(0, _heatAt - YearDays * Day);
            // (What lies now is the most that fell less melted, of all the whiles that end now.)
            for (double t = _heatAt - HeatStep; t >= first; t -= HeatStep)
            {
                var w = WaterWeather(t);
                snow += ((w.Snow ? w.Rain * _water.Options.SnowMm : 0) - Math.Max(0, w.Outdoors) * _water.Options.MeltMm) * HeatStep / Hour;
                if (t < HeatStep && SeasonOf(0) == 3)
                    snow += WinterSnowMm;
                if (snow > most)
                    (most, from) = (snow, Math.Min(from, t));
            }
            from = Math.Max(first, from);
            _water.LaySnow(from < HeatStep && SeasonOf(0) == 3 ? WinterSnowMm : 0);
            for (double t = from; t < _heatAt; t += HeatStep)
                StepWater(HeatStep, WaterWeather(t));
        }

        readonly List<Fire> _fires = new List<Fire>();
        double _heatAt;
        readonly Dictionary<string, double> _coldHours = new Dictionary<string, double>(StringComparer.Ordinal);
        readonly List<(double Time, string Who)> _chilledIll = new List<(double, string)>();
        [LifeNotSaved] readonly System.Diagnostics.Stopwatch _heatWatch = new System.Diagnostics.Stopwatch();

        /// <summary>Who fell ill from the cold, and when.</summary>
        public IReadOnlyList<(double Time, string Who)> ChilledIll => _chilledIll;
        /// <summary>Seconds of the computer's time spent on the heat so far.</summary>
        public double HeatSeconds => _heatWatch.Elapsed.TotalSeconds;
        [LifeNotSaved] internal readonly System.Diagnostics.Stopwatch FireTurnWatch = new System.Diagnostics.Stopwatch();
        /// <summary>Seconds spent looking at the town's fires (alarms, buckets, ends), for the tools.</summary>
        public double FireTurnSeconds => FireTurnWatch.Elapsed.TotalSeconds;



        /// <summary>The hearths a scene's code says it has (its asked/hearths.json: an answer of { building, at = {x, y, z} }).</summary>
        public static List<LifeHearth> HearthsOf(string json)
        {
            var hearths = new List<LifeHearth>();
            var root = JToken.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
            foreach (var item in ((root as JObject)?["answer"] as JArray ?? root as JArray ?? new JArray()).OfType<JObject>())
                if (item["at"] is JArray at && at.Count == 3)
                    hearths.Add(new LifeHearth { Building = (string)item["building"] ?? "", X = (double)at[0], Y = (double)at[1], Z = (double)at[2] });
            return hearths;
        }

        // A doorway: the faces its way in crosses, and whether the door is shut now. Shut unless the place is one that opens its doors
        // to people (life.place's open hours) and is open; a home's door is kept shut. (The scene's door leaves are built standing
        // open: W4 makes them turn; here the cells only.)
        sealed class Door
        {
            public LifePlace Place;
            public readonly List<(int X, int Y, int Z, CellFace Face)> Faces = new List<(int, int, int, CellFace)>();
            public bool? Shut;
        }

        readonly List<Door> _doors = new List<Door>();

        /// <summary>How many doorways the world opens and shuts, and how many are shut now.</summary>
        public (int Doors, int Shut) Doors => (_doors.Count, _doors.Count(d => d.Shut == true));

        // The doorways of these places' buildings in a grid.
        static List<Door> DoorsOf(CellGrid grid, List<LifePlace> all)
        {
            var doors = new List<Door>();
            foreach (var place in all.Where(p => p.Inside && p.Building.Length > 0))
                foreach (var way in place.Ways)
                {
                    var door = new Door { Place = place };
                    // Two heights through a doorway two metres high: knee and head.
                    foreach (double up in new[] { .5, 1.5 })
                        Crossed(grid, way.Outside, way.Inside, Math.Max(way.Outside[2], way.Inside[2]) + up, door.Faces);
                    if (door.Faces.Count > 0)
                        doors.Add(door);
                }
            return doors;
        }

        // The faces a straight line at a height crosses from one point to another that are open (a doorway's), one axis at a time.
        static void Crossed(CellGrid grid, double[] from, double[] to, double z, List<(int, int, int, CellFace)> into)
        {
            double length = Math.Sqrt((to[0] - from[0]) * (to[0] - from[0]) + (to[1] - from[1]) * (to[1] - from[1]));
            int steps = Math.Max(1, (int)Math.Ceiling(length / .05));
            if (!grid.CellAt(from[0], from[1], z, out int cx, out int cy, out int cz))
                return;
            for (int k = 1; k <= steps; ++k)
            {
                double f = k / (double)steps;
                if (!grid.CellAt(from[0] + (to[0] - from[0]) * f, from[1] + (to[1] - from[1]) * f, z, out int nx, out int ny, out _))
                    return;
                while (cx != nx || cy != ny)
                {
                    int x = cx, y = cy;
                    if (cx != nx)
                        x += Math.Sign(nx - cx);
                    else
                        y += Math.Sign(ny - cy);
                    var face = x != cx ? CellFace.East : CellFace.North;
                    int fx = Math.Min(cx, x), fy = Math.Min(cy, y);
                    if (grid.OpenOf(fx, fy, cz, face, out _) >= .34 && !into.Contains((fx, fy, cz, face)))
                        into.Add((fx, fy, cz, face));
                    cx = x;
                    cy = y;
                }
            }
        }

        void ShutDoors(double t)
        {
            double hour = HourOf(t);
            int wood = _cellGrid.Materials.IndexOf("wood");
            foreach (var door in _doors)
            {
                bool shut = !(door.Place.Open != null && door.Place.OpenAt(hour));
                if (door.Shut == shut)
                    continue;
                door.Shut = shut;
                foreach (var (x, y, z, face) in door.Faces)
                    if (shut)
                        _heat.SetFace(x, y, z, face, 0, Math.Max(0, wood));
                    else
                        _heat.ClearFace(x, y, z, face);
            }
        }

        sealed class Fire
        {
            public string Id = "";
            public int X, Y, Z;
            /// <summary>The cells its heat goes into: the nearest to the fire the room's air reaches (a fire warms its room, not one cell).</summary>
            public List<(int X, int Y, int Z)> Cells = new List<(int, int, int)>();
            /// <summary>Whose wood it burns: a home's larder, or else a keeper's (their stock if they sell it, their home's if not); "" for neither: it burns nothing, as without firewood.</summary>
            public string Home = "", Keeper = "";
            /// <summary>It would have burnt, but there was no wood.</summary>
            public bool NoWood;
            public string[] Places = new string[0];
            public double Power;
            /// <summary>Where its smoke comes out: the cell over the top of its chimney (ChimneyTop; Z -1: not known yet).</summary>
            public int SmokeX, SmokeY, SmokeZ = -1;
        }

        /// <summary>Cells' worth of thick smoke a second a hearth going gives off at its chimney's top (banked, as much less as it burns:
        /// a wood fire in a hearth burns cleaner than a house on fire, a thin grey column).</summary>
        public const double HearthSmoke = .08;

        /// <summary>
        /// The cell a hearth's smoke comes out into: its flue goes straight up from the fire, and comes out at the top of what is
        /// built over it, a chimney standing over its roof; of the hearth's column and the ones round it, the one whose top is highest
        /// (the chimney stands out of the roof), the first cell over it with nothing above. False when there is none.
        /// </summary>
        public static bool ChimneyTop(CellGrid grid, int x, int y, int z, out int tx, out int ty, out int tz)
        {
            tx = ty = tz = -1;
            for (int dy = -1; dy <= 1; ++dy)
                for (int dx = -1; dx <= 1; ++dx)
                {
                    int cx = x + dx, cy = y + dy;
                    if (cx < 0 || cy < 0 || cx >= grid.Nx || cy >= grid.Ny)
                        continue;
                    int k = Math.Max(0, z);
                    while (k < grid.Nz && !(grid.SkyOver(cx, cy, k) && grid.FillOf(cx, cy, k) == 0))
                        ++k;
                    // The hearth's own column first, then nearer ones: the same each time.
                    if (k < grid.Nz && (k > tz || k == tz && dx == 0 && dy == 0))
                    {
                        tx = cx;
                        ty = cy;
                        tz = k;
                    }
                }
            return tz >= 0;
        }

        // A minute of a fire's heat begun and not yet come to (Docs/WorldPhysics_Plan_20261210.md 22): its length (0: none); the heat
        // as it stood when it began, which is what is read till the world comes to its end; the work of it on a worker (AsyncHeat).
        double _flight;
        // A quiet step's: how long after its end it is taken (QuietLag; 0 for a fire's minute, taken at its end).
        double _flightLag;
        [LifeNotSaved] CellHeatFrozen _frozen;
        [LifeNotSaved] System.Threading.Tasks.Task _flightWork;
        [LifeNotSaved] bool _asyncHeat;

        /// <summary>
        /// While something burns, each minute of the heat and the fire is worked out on a worker from when the world passes its start,
        /// and taken when the world comes to its end (the game's shown world: a big fire's minute is a tenth of a second or more of
        /// work). The world is the same either way: a minute is begun at its start in any case, and what the world reads meanwhile is
        /// the heat as it stood then.
        /// </summary>
        public bool AsyncHeat
        {
            get => _asyncHeat;
            set => _asyncHeat = value;
        }

        /// <summary>
        /// After each step of the heat and the fire is worked out, on the thread that worked it (a worker, with AsyncHeat): the heat and
        /// the fire as they are at its end, and nothing else at them meanwhile (what shows the fire reads them here).
        /// </summary>
        [field: LifeNotSaved]
        public event Action<LifeWorld> HeatStepped;

        /// <summary>Whether a step of the heat is being worked out on a worker now (the heat and the fire are not to be read).</summary>
        public bool HeatWorking => _flightWork != null && !_flightWork.IsCompleted;

        /// <summary>The town's cells (null without its physics).</summary>
        public CellGrid Cells => _cellGrid;
        /// <summary>The heat in the cells (null without its physics).</summary>
        public CellHeat CellHeat => _heat;

        /// <summary>How a world's heat is worked out when nothing else is said.</summary>
        public static CellHeatOptions HeatOptions() => new CellHeatOptions { SlowEvery = 60 * 60, SlowIterations = 4 };

        // The physics' numbers as a town's rules have them (as they always were, to the last bit, where it says nothing).
        static CellHeatOptions HeatOptions(LifeRules rules, CellHeatOptions given = null) => rules.Same ? given ?? HeatOptions() : rules.Into(given ?? HeatOptions());
        static CellFireOptions FireOptions(LifeRules rules)
        {
            if (rules.Same)
                return new CellFireOptions();
            var options = rules.Into(new CellFireOptions());
            options.Smoke = rules.Into(new CellSmokeOptions());
            return options;
        }
        static CellWaterOptions WaterOptions(LifeRules rules) => rules.Same ? new CellWaterOptions() : rules.Into(new CellWaterOptions());

        /// <summary>
        /// The world's own rules changed (its town's rules.json, Docs/GodChat_Plan_20261218.md 6): it runs by them from now, what has happened
        /// staying as it was. Its physics takes them when it takes its cells next (GoOnWithCells, with the materials as the rules have them): the
        /// caller gives them again.
        /// </summary>
        public void TakeRules(LifeRules rules)
        {
            SettleHeat();
            _town.Rules = rules ?? LifeRules.Usual;
            _lastWeather = null;
            _built.Clear();
            SpeciesChanged();
        }

        // What the cells its physics began on were cut from (CellGrid.Source; null: it has none).
        string _cellsOf;

        /// <summary>What the cells its physics runs in were cut from (CellGrid.Source); null: it has none.</summary>
        public string CellsFrom => _cellsOf;

        /// <summary>Whether its physics has begun (it has hearths and doors in its state, and wants its heat back with the cells).</summary>
        public bool HadCells => _cellsOf != null;

        /// <summary>
        /// The scene's cells for a world read back from its state (LoadState without them): its physics goes on as it was, with the
        /// heat SaveState wrote, when they are the cells it had (cut from the same code); otherwise, with no heat kept, or with heat
        /// that cannot be read (kept by another version), it begins now, as UseCells (Docs/WorldSave_Plan_20261211.md 9: the hearths
        /// and doors found again, the heat from the weather). True when the heat went on as it was.
        /// </summary>
        public bool UseCellsAgain(CellGrid grid, IEnumerable<LifeHearth> hearths, System.IO.Stream heat, CellHeatOptions options = null, CellParts parts = null)
        {
            if (_cellsOf != null && _cellsOf == (grid.Source ?? "") && heat != null && TakeCells(grid, heat, options, parts))
            {
                _hearthsGiven = hearths?.ToList();
                return true;
            }
            UseCells(grid, hearths, options, parts);
            return false;
        }

        // A world read back from its state takes the scene's cells again, and the heat as it was (its hearths and doors are in the
        // state; no heat given: none held), with the fire in the parts after it when it has them (none written: nothing has burnt or
        // got wet); false when the heat cannot be read.
        internal bool TakeCells(CellGrid grid, System.IO.Stream heat, CellHeatOptions options, CellParts parts = null)
        {
            SettleHeat();
            var taken = new CellHeat(grid, HeatOptions(_town.Rules, options));
            CellFire fire = null;
            CellHeatFrozen frozen = null;
            CellWater water = null;
            try
            {
                if (heat != null)
                    taken.Load(heat);
                if (parts != null)
                {
                    fire = new CellFire(grid, taken, parts.Fresh(), FireOptions(_town.Rules), parts.Rests);
                    if (heat != null && heat.CanSeek && heat.Position < heat.Length)
                        fire.Load(heat);
                }
                // A minute begun when it was kept: the heat as it stood at its start, to read till it is come to.
                if (_flight > 0 && heat != null && heat.CanSeek && heat.Position < heat.Length)
                    frozen = CellHeatFrozen.Load(heat, grid);
                // The water after them (none written: as when the cells were first taken).
                water = MakeWater(grid, taken);
                if (water != null && heat != null && heat.CanSeek && heat.Position < heat.Length && !water.Load(heat))
                    return false;
            }
            catch (System.IO.InvalidDataException)
            {
                return false;
            }
            catch (System.IO.EndOfStreamException)
            {
                return false;
            }
            if (_flight > 0 && frozen == null)
                return false;
            _cellGrid = grid;
            _wind = null;
            _windWork = null;
            _heat = taken;
            _cut = parts;
            _fire = fire;
            _frozen = frozen;
            _water = water;
            if (fire != null)
            {
                fire.Water = water;
                ChillWater(fire, water);
                fire.SparkSeed = _seed;
            }
            // A state kept before the chimneys: each hearth's found from the room it warms.
            foreach (var f in _fires)
                if (f.SmokeZ < 0 && ChimneyTop(grid, f.X, f.Y, f.Z, out int sx, out int sy, out int sz))
                {
                    f.SmokeX = sx;
                    f.SmokeY = sy;
                    f.SmokeZ = sz;
                }
            FindBuildings();
            // The wind as it was being read: the same flow, from the wind and faces it was worked out with.
            if (_windSpeed >= 0 && _windFaces != null)
                StartWind();
            return true;
        }

        /// <summary>
        /// Gives the world its physics: the town's cells and the hearths in its buildings (each to the places in its building, by
        /// life.place's building). Before the ledger is advanced. A hearth in no place's building, or outside the cells, is left out.
        /// </summary>
        public void UseCells(CellGrid grid, IEnumerable<LifeHearth> hearths, CellHeatOptions options = null, CellParts parts = null)
        {
            _cellGrid = grid ?? throw new ArgumentNullException(nameof(grid));
            _wind = null;
            _windWork = null;
            _windSpeed = -1;
            _windFaces = null;
            _cellsOf = grid.Source ?? "";
            // Worked out every half hour, four rounds a step; the sleeping blocks caught up every hour, four rounds (every quarter hour
            // would be every step, and more work than the awake ones). Within a degree of the heat worked out in steps of seconds by
            // the harbour's hearths and in a stone house (LifeColdTests), at a twelfth of the cost.
            SettleHeat();
            _heat = new CellHeat(grid, HeatOptions(_town.Rules, options));
            _water = MakeWater(grid, _heat);
            _heatAt = Math.Floor(Now / HeatStep) * HeatStep;
            _flight = 0;
            _flightLag = 0;
            _frozen = null;
            _hearthsUnknown = hearths == null;
            _hearthsGiven = hearths?.ToList();
            _doors.Clear();
            _doors.AddRange(DoorsOf(grid, _town.Places));
            _fires.Clear();
            _fires.AddRange(FiresOf(grid, _town.Places, _town.People.Select(p => p.Home), hearths));
            BeginFire(parts);
        }

        // The hearths in these places' buildings (a hearth in no place's building, or outside the cells, is left out).
        static List<Fire> FiresOf(CellGrid grid, List<LifePlace> all, IEnumerable<string> livedIn, IEnumerable<LifeHearth> hearths)
        {
            var fires = new List<Fire>();
            var homes = new HashSet<string>(livedIn, StringComparer.Ordinal);
            int n = 0;
            foreach (var h in hearths ?? Enumerable.Empty<LifeHearth>())
            {
                var places = all.Where(p => p.Building.Length > 0 && p.Building == h.Building).ToList();
                if (places.Count == 0 || !grid.CellAt(h.X, h.Y, h.Z + .2, out int x, out int y, out int z))
                    continue;
                var cells = Hearthside(grid, places, h, x, y, z);
                ChimneyTop(grid, x, y, z, out int sx, out int sy, out int sz);
                fires.Add(new Fire
                {
                    Id = "hearth." + (n++) + "." + h.Building, X = cells[0].X, Y = cells[0].Y, Z = cells[0].Z, Cells = cells,
                    SmokeX = sx, SmokeY = sy, SmokeZ = sz,
                    Places = places.Select(p => p.Id).ToArray(),
                    Home = places.Select(p => p.Id).FirstOrDefault(homes.Contains) ?? "",
                    Keeper = places.Select(p => p.Keeper).FirstOrDefault(k => k.Length > 0) ?? "",
                });
            }
            return fires;
        }

        // The hearths as they were named when the cells were last taken (null: nobody has asked the scene for them yet).
        [LifeNotSaved] List<LifeHearth> _hearthsGiven;

        /// <summary>The hearths its physics was given (null: none named), to give it its cells again with.</summary>
        public IReadOnlyList<LifeHearth> HearthsKnown => _hearthsGiven;

        /// <summary>Each hearth's building, how warm its own cell is over the weather (degrees), and how much it burns (for the tools).</summary>
        public IEnumerable<(string Places, double Excess, double Power)> HearthsNow =>
            _fires.Select(f => (string.Join(",", f.Places), HeatRead(f.X, f.Y, f.Z + 1), f.Power));

        /// <summary>Each hearth as a picture shows it: its cell's middle (scene metres), and how high it burns (0 out .. 1 a going fire).</summary>
        public IEnumerable<(double[] At, double Burns)> HearthsShown => _fires.Select(f =>
        {
            _cellGrid.Middle(f.X, f.Y, f.Z, out double x, out double y, out double z);
            return (new[] { x, y, z }, Math.Min(1, f.Power / HearthFire));
        });

        /// <summary>A home with fewer bundles than this goes and buys some (a winter day and night's worth).</summary>
        public const double WoodLow = 5;

        [LifeNotSaved] string _fuel;
        [LifeNotSaved] bool _fuelLooked;

        /// <summary>The goods burnt in hearths (life.goods{ fuel = true }), or null: then fires burn nothing (as in a town without firewood).</summary>
        public string FuelGoods
        {
            get
            {
                if (!_fuelLooked)
                {
                    _fuel = _town.Goods.FirstOrDefault(g => g.Fuel)?.Id;
                    _fuelLooked = true;
                }
                return _fuel;
            }
        }

        /// <summary>Bundles of firewood a home has.</summary>
        public double WoodAt(string home) => FuelGoods != null && _larders.TryGetValue(home ?? "", out var store) ? WoodIn(store) : 0;

        /// <summary>Whether a home has a hearth (so it burns wood, and its people buy it).</summary>
        public bool HasHearth(string home) => _fires.Any(f => f.Home == home && home.Length > 0);

        /// <summary>Hearths that would have burnt and had no wood, now.</summary>
        public int WithoutWood => _fires.Count(f => f.NoWood);

        // The wood a fire burns for one step (seconds long): from its home's larder, else its keeper's stock; false (and nothing taken) when short.
        bool Burn(Fire fire, double power, double seconds)
        {
            string fuel = FuelGoods;
            if (fuel == null)
                return true;
            double need = _town.Rules[LifeRules.WoodAnHour] * power / HearthFire * seconds / Hour;
            SortedDictionary<string, double> store = null;
            if (fire.Home.Length > 0)
                _larders.TryGetValue(fire.Home, out store);
            else if (fire.Keeper.Length > 0 && _byId.TryGetValue(fire.Keeper, out var keeper))
                // A shop's hearth: its keeper's own stock when they sell wood, else what their home has.
                store = WoodIn(keeper.State.Stock) > 0 || keeper.State.Person.Home.Length == 0 ? keeper.State.Stock
                    : _larders.TryGetValue(keeper.State.Person.Home, out var theirs) ? theirs : null;
            if (store == null || WoodIn(store) < need - 1e-9)
                return fire.Home.Length == 0 && fire.Keeper.Length == 0;
            if (UsesAny && _burnables)
                BurnFrom(store, need);
            else
                store[fuel] = Math.Max(0, Have(store, fuel) - need);
            return true;
        }

        // Little wood left at home: off to buy some (Choose); in free time, or, when it is nearly gone, as an errand from work.
        void Fetch(Resident r, double t, List<Choice> options, bool free, bool awake)
        {
            string fuel = FuelGoods;
            var s = r.State;
            var p = s.Person;
            if (fuel == null || _heat == null || !awake || s.Doing == "sleep" || p.Home.Length == 0 || !HasHearth(p.Home) || r.Refused.ContainsKey("fuel:" + DayOf(t)))
                return;
            double have = WoodAt(p.Home), hour = HourOf(t);
            if (have >= WoodLow || !free && have >= 2 || hour < 7 || hour >= 19 || s.Money < (Goods(fuel)?.Price ?? 1) + 1)
                return;
            double score = .5 + .2 * (WoodLow - have) + (s.Cold > .3 ? .3 : 0) - (free ? 0 : .3);
            foreach (var trade in _town.Trades.Where(x => _byId.ContainsKey(x.Who) && FuelFrom(_byId[x.Who]) != null))
            {
                var seller = _byId[trade.Who];
                // Only where the seller is now (a shop's hours say nothing when its keeper has gone to the tavern or to church).
                if (_town.Place(seller.State.Person.Work) is LifePlace shop && shop.OpenAt(hour) && seller.Present && !seller.State.Walking
                    && seller.State.Place == shop.Id)
                    options.Add(new Choice { Place = shop, Doing = "fuel", Why = LifeWhy.Fuel, Until = t + 25 * Minute, Score = score - Far(s.To, shop) });
            }
            var ship = _town.Ship;
            if (ship != null && ship.Sells.ContainsKey(fuel) && ShipIn(t) && _town.Place(ship.At) is LifePlace quay)
                options.Add(new Choice { Place = quay, Doing = "fuel", Why = LifeWhy.Fuel, Until = t + 30 * Minute, Score = score - Far(s.To, quay) });
        }

        // Come to buy firewood: from whoever sells it here, or the ship; into the home's larder (Arrived). Nobody to sell it: not again today.
        void BuyWood(Resident r, LifePlace place, List<Resident> here, double t)
        {
            string fuel = FuelGoods;
            var p = r.State.Person;
            if (fuel == null || p.Home.Length == 0)
                return;
            double want = Math.Floor(WoodLow * 2 - WoodAt(p.Home));
            if (want < 1)
                return;
            Resident seller = here.FirstOrDefault(x => x != r && FuelFrom(x) != null);
            if (seller != null)
            {
                fuel = FuelFrom(seller);
                want = Math.Ceiling(want / BundlesOf(Goods(fuel)));
            }
            double price = seller != null ? PriceOf(seller.State.Person.Id, fuel)
                : _town.Ship is LifeShip ship && ship.At == place.Id && ShipIn(t) && ship.Sells.TryGetValue(fuel, out double shipPrice) ? shipPrice : 0;
            double n = price <= 0 ? 0 : Math.Floor(Math.Min(want, Math.Min(seller != null ? Have(seller.State.Stock, fuel) : want, (r.State.Money - 1) / price)));
            if (n < 1)
            {
                r.Refused["fuel:" + DayOf(t)] = t + Day;
                return;
            }
            Deal(seller, r, fuel, n, price, place, t);
            if (!_larders.TryGetValue(p.Home, out var larder))
                _larders[p.Home] = larder = new SortedDictionary<string, double>(StringComparer.Ordinal);
            Add(r.State.Stock, fuel, -n);
            Add(larder, fuel, n);
        }

        /// <summary>How many hearths are burning, and how many banked (for the town log and the tools).</summary>
        public (int Burning, int Banked) Hearths => (_fires.Count(f => f.Power > 0 && f.Power >= HearthFire), _fires.Count(f => f.Power > 0 && f.Power < HearthFire));

        // The heat up to a moment, in whole steps, with the hearths as the ledger has them now (Advance calls it before each event):
        // half hours from the first midnight; a minute at a time while something burns, or is to be lit or doused (LifeFire), from where
        // the heat stands, till the next half hour. Which steps are taken depends on the world alone, not on how it is advanced.
        // The heat up to a moment. Without a fire, a step is worked out when the world comes to its end (to the next half hour, or
        // a minute once something is to be lit). While something burns (or is about to, or a fire is still being looked at), a minute
        // is begun as soon as the world is past its start: what is done to it then (hearths, doors, water, a light), then worked out at
        // once, or on a worker with AsyncHeat; the world reads the heat as it stood at its start till it comes to its end, and takes it
        // then. So what happens at a minute's very moment (the town looking at its fires, water thrown) sees the minute before come
        // to, and is done before the next is begun.
        void HeatUpTo(double t)
        {
            if (_heat == null)
                return;
            _heatWatch.Start();
            try
            {
                while (true)
                {
                    if (_flight > 0)
                    {
                        if (_heatAt + _flight + _flightLag > t)
                            return;
                        Land();
                        continue;
                    }
                    double step = NextHeatStep();
                    if (FireMinutes)
                    {
                        if (_heatAt >= t)
                            return;
                        FireDeedsDue();
                        SettleThings();
                        LightHearths(_heatAt, step);
                        ShutDoors(_heatAt);
                        Launch(step);
                        continue;
                    }
                    if (_heatAt + step > t)
                        return;
                    if (_fire != null)
                    {
                        FireDeedsDue();
                        SettleThings();
                    }
                    LightHearths(_heatAt, step);
                    ShutDoors(_heatAt);
                    LaunchQuiet(step);
                }
            }
            finally
            {
                _heatWatch.Stop();
            }
        }

        // A minute of a fire's heat begun: the heat kept as it stands to read meanwhile, the minute worked out now or on a worker.
        void Launch(double step)
        {
            SettleHeat();
            BlowWind();
            var (outdoors, rain) = StepWeather();
            var waterWeather = _water != null ? WaterWeather() : default;
            _frozen = _fire != null && _fire.Drifts.Count > 0 ? _fire.Freeze() : _heat.Freeze();
            _flight = step;
            var windWork = _windWork;
            void Work()
            {
                windWork?.Wait();
                _fire.Hour = HourOf(_heatAt);
                _fire.Step(step, outdoors, rain);
                StepWater(step, waterWeather);
                HeatStepped?.Invoke(this);
            }
            if (_asyncHeat)
                _flightWork = System.Threading.Tasks.Task.Run(Work);
            else
                Work();
        }

        /// <summary>
        /// Game seconds after a quiet step's end (one with nothing burning) the world takes its heat: the step is worked out when the
        /// world comes to its end, from what the town is doing then, as ever, but on a worker with AsyncHeat (the heat, the fire's
        /// weather, the water, the smoke, the picture's look at them), and read from a minute after; till then the world reads the heat
        /// as it stood, as during a fire's minute. Worked out at once elsewhere, read from the same moment: the same world either way.
        /// The heat's clock is at the step's end by then, so a fire set in that minute catches at its minute as ever.
        /// </summary>
        public const double QuietLag = 60;

        // A quiet step at its end: what the weather is, and the heat kept as it stands to read meanwhile, here; the step worked out now
        // or on a worker, taken QuietLag after its end.
        void LaunchQuiet(double step)
        {
            SettleHeat();
            BlowWind();
            var fireWeather = _fire != null ? StepWeather() : default;
            double fireHour = HourOf(_heatAt);
            var waterWeather = _water != null ? WaterWeather() : default;
            _frozen = _fire != null && _fire.Drifts.Count > 0 ? _fire.Freeze() : _heat.Freeze();
            _flight = step;
            _flightLag = QuietLag;
            var windWork = _windWork;
            void Work()
            {
                windWork?.Wait();
                if (_fire == null)
                    _heat.Step(step);
                else
                {
                    _fire.Hour = fireHour;
                    _fire.Step(step, fireWeather.Outdoors, fireWeather.Rain);
                }
                if (_water != null)
                    StepWater(step, waterWeather);
                HeatStepped?.Invoke(this);
            }
            if (_asyncHeat)
                _flightWork = System.Threading.Tasks.Task.Run(Work);
            else
                Work();
        }

        // The minute begun come to: its work done (waited for, if on a worker), the heat read as it is from here.
        void Land()
        {
            SettleHeat();
            _heatAt += _flight;
            _flight = 0;
            _flightLag = 0;
            _frozen = null;
        }

        /// <summary>
        /// Waits for a minute of the heat being worked out on a worker (before the world is written, copied, or given other cells): the
        /// heat and the fire are then as at that minute's end, and still read as at its start till the world comes to it.
        /// </summary>
        public void SettleHeat()
        {
            SettleWind();
            var work = _flightWork;
            if (work == null)
                return;
            _flightWork = null;
            try
            {
                work.Wait();
            }
            catch (AggregateException e) when (e.InnerExceptions.Count == 1)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
            }
        }

        // The heat of a cell as the world reads it: as it stood at the start of a minute begun, else as it is.
        double HeatRead(int x, int y, int z) => _frozen != null ? _frozen.ExcessAt(x, y, z)
            : _fire != null && _fire.Drifts.Count > 0 ? _heat.ExcessAt(x, y, z) + _fire.ChillAt(x, y, z) : _heat.ExcessAt(x, y, z);



        void LightHearths(double t, double seconds)
        {
            RuleHeats(t);
            if (_fire != null && Natural)
                MachinesSmoke(t);
            double outdoors = OutdoorsAt(t);
            double hour = HourOf(t);
            bool meal = hour >= 6 && hour < 8 || hour >= 17 && hour < 19;
            foreach (var fire in _fires)
            {
                bool awake = false, asleep = false;
                foreach (string place in fire.Places)
                    foreach (var s in At(place))
                        if (s.Doing == "sleep")
                            asleep = true;
                        else
                            awake = true;
                double power = double.IsNaN(outdoors) ? 0
                    : awake && (outdoors < 16 || meal) ? HearthFire
                    : asleep && outdoors < 8 ? HearthBanked : 0;
                fire.NoWood = false;
                if (power > 0 && !Burn(fire, power, seconds))
                {
                    fire.NoWood = true;
                    power = 0;
                }
                fire.Power = power;
                if (_fire != null && fire.SmokeZ >= 0)
                    _fire.SetChimney(fire.Id, fire.SmokeX, fire.SmokeY, fire.SmokeZ, power > 0 ? HearthSmoke * _town.Rules[LifeRules.SmokeAmount] * power / HearthFire : 0);
                for (int i = 0; i < fire.Cells.Count; ++i)
                    _heat.SetSource(fire.Id + "." + i, fire.Cells[i].X, fire.Cells[i].Y, fire.Cells[i].Z, power / fire.Cells.Count);
            }
        }

        /// <summary>
        /// The cells a hearth warms: the eight nearest its fire that air from inside the building reaches (from a metre and a half in from
        /// its door, through faces at least a third open, under its roof), nearest first. A fire sits in a firebox built into a wall, and
        /// at a metre a cell the fire's own cell may fall on the wall's far side, out in the street; and its heat goes out into the room,
        /// not into one cell (a cell in the firebox's nook, shut on three sides, would grow hotter than any fire).
        /// </summary>
        static List<(int X, int Y, int Z)> Hearthside(CellGrid grid, List<LifePlace> places, LifeHearth h, int fx, int fy, int fz)
        {
            var from = places.Where(p => p.Ways.Count > 0).Select(p => Indoors(p, p.Ways[0])).FirstOrDefault();
            if (from == null || !grid.CellAt(from[0], from[1], from[2] + 1, out int sx, out int sy, out int sz))
                return new List<(int, int, int)> { (fx, fy, fz) };
            var seen = new HashSet<(int, int, int)> { (sx, sy, sz) };
            var front = new Queue<(int X, int Y, int Z)>();
            front.Enqueue((sx, sy, sz));
            var reached = new List<((int, int, int) Cell, double Far)>();
            while (front.Count > 0)
            {
                var c = front.Dequeue();
                grid.Middle(c.X, c.Y, c.Z, out double mx, out double my, out double mz);
                reached.Add((c, (mx - h.X) * (mx - h.X) + (my - h.Y) * (my - h.Y) + (mz - h.Z - .5) * (mz - h.Z - .5)));
                foreach (var (dx, dy, dz) in new[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) })
                {
                    int x = c.X + dx, y = c.Y + dy, z = c.Z + dz;
                    if (Math.Abs(x - sx) + Math.Abs(y - sy) + Math.Abs(z - sz) > 24 || !grid.Inside(x, y, z) || seen.Contains((x, y, z)))
                        continue;
                    if (grid.FillOf(x, y, z) != 0 || grid.SkyOver(x, y, z))
                        continue;
                    var face = dx != 0 ? CellFace.East : dy != 0 ? CellFace.North : CellFace.Up;
                    if (grid.OpenOf(Math.Min(c.X, x), Math.Min(c.Y, y), Math.Min(c.Z, z), face, out _) < .34)
                        continue;
                    seen.Add((x, y, z));
                    front.Enqueue((x, y, z));
                }
            }
            // Nearest first; ties by the cell, so it is the same each time.
            return reached.OrderBy(r => r.Far).ThenBy(r => r.Cell).Take(8).Select(r => r.Cell).ToList();
        }

        /// <summary>A metre and a half further in than a way's inside point (that point is a step past the wall; its cell may be the doorway's).</summary>
        static double[] Indoors(LifePlace place, LifeWayIn way)
        {
            double dx = way.Inside[0] - way.Outside[0], dy = way.Inside[1] - way.Outside[1];
            double length = Math.Sqrt(dx * dx + dy * dy);
            return length < 1e-6 ? way.Inside : new[] { way.Inside[0] + 1.5 * dx / length, way.Inside[1] + 1.5 * dy / length, way.Inside[2] };
        }

        /// <summary>
        /// The temperature where someone is (degrees): the cell a metre over where they stand (inside a building, a metre and a half in
        /// from the door), inside or out; the outdoor temperature
        /// while they walk. NaN in a world without its physics or without seasons.
        /// </summary>
        public double TemperatureOf(LifeState s, double t)
        {
            double outdoors = OutdoorsAt(t);
            if (_heat == null || double.IsNaN(outdoors))
                return double.NaN;
            if (s.Walking)
                return outdoors;
            var place = _town.Place(s.Place);
            if (place == null)
                return outdoors;
            double[] at = s.Inside && place.Ways.Count > 0 ? Indoors(place, place.Ways[0]) : place.At;
            if (at == null || !_cellGrid.CellAt(at[0], at[1], at[2] + 1, out int x, out int y, out int z))
                return outdoors;
            return outdoors + HeatRead(x, y, z);
        }

        /// <summary>How cold or warm it feels to someone (degrees): where they are, colder out in the wind and in wet clothes, warmer asleep in a bed.</summary>
        public double FeltBy(LifeState s, double t)
        {
            double temperature = TemperatureOf(s, t);
            if (double.IsNaN(temperature))
                return double.NaN;
            var weather = WeatherAt(t);
            // The wind where they are: in a lee less of it, indoors none but a draught between open doors.
            temperature -= 6 * Math.Max(0, weather.Wind * WindOn(s) - .3);
            // In bed under the covers (out of what they had on); working or on the move, warm from it; wet clothes are cold.
            if (s.Doing == "sleep" && !s.Walking && s.Inside)
                return temperature + 10;
            temperature -= _town.Rules[LifeRules.WetChills] * s.Soaked;
            if (s.Walking || s.Doing == "work")
                temperature += 4;
            return temperature;
        }

        /// <summary>
        /// Whether someone is out under the sky, where rain falls on them: on the way somewhere (most of a way is in the open), or at a
        /// place out of doors with nothing over where they stand: with the town's water, the surface rain falls on over their spot is
        /// not a roof over their head (a stall's awning, a gallery, the eaves they stand under); without it, the place's own say.
        /// </summary>
        public bool UnderSky(LifeState s)
        {
            if (s.Walking)
                return true;
            if (s.Inside)
                return false;
            var place = _town.Place(s.Place);
            if (place == null)
                return false;
            double[] at = s.To;
            if (_water != null && at != null && _cellGrid.ColumnAt(at[0], at[1], out int x, out int y))
            {
                double over = _water.Surface.Height[y * _cellGrid.Nx + x];
                return double.IsNaN(over) || over < at[2] + 1.5;
            }
            return !Sheltered(place);
        }

        // Clothes over a stretch of hours (Chill): wet in the rain out under the sky (less in snow), splashed carrying water to a fire;
        // else drying, faster the warmer where they are, out of them asleep in bed.
        void SoakedBy(LifeState s, double t, double hours, bool sleeping)
        {
            var weather = WeatherAt(t);
            bool rained = weather.Wet && UnderSky(s);
            if (rained)
            {
                double rate = (weather.Snow ? .5 : 2) * Math.Max(.3, weather.Rain) * (weather.Sky == LifeSky.Storm ? 1.5 : 1);
                s.Soaked = 1 - (1 - s.Soaked) * Math.Exp(-rate * hours);
            }
            else if (s.Doing == "water" && !s.Walking && s.Soaked < .6)
                s.Soaked += (.6 - s.Soaked) * (1 - Math.Exp(-hours));
            else if (s.Soaked > 0)
            {
                double here = TemperatureOf(s, t);
                double dries = sleeping && s.Inside ? .5 : 4 / (1 + Math.Max(0, Math.Min(40, (double.IsNaN(here) ? 10 : here) - 5)) / 10);
                if (!s.Inside && !s.Walking)
                    dries /= 1 + weather.Wind;
                s.Soaked = Math.Max(0, s.Soaked - hours / dries);
            }
        }

        // Cold over a stretch of hours (UpdateNeeds): only in a world with its physics.
        void Chill(Resident r, double t, double hours, bool sleeping)
        {
            if (_heat == null)
                return;
            var s = r.State;
            SoakedBy(s, t, hours, sleeping);
            double felt = FeltBy(s, t);
            if (double.IsNaN(felt))
                return;
            double comfortable = ComfortableAt(t);
            // Where the hearths are not known, a room is not held to have none.
            if (_hearthsUnknown && s.Inside && !s.Walking)
                felt = Math.Max(felt, comfortable);
            if (felt < comfortable)
                s.Cold += hours * (comfortable - felt) / 20 * (1 - WarmOf(r));
            else
                s.Cold -= hours * (1 + (felt - comfortable) / 4);
            s.Cold = Math.Max(0, Math.Min(1.5, s.Cold));
            if (s.Cold > .6 && !sleeping)
                s.Mood = Math.Max(-1, s.Mood - hours * .1 * (s.Cold - .5));
            // Chilled through for hours on end: ill for a couple of days.
            string id = s.Person.Id;
            _coldHours.TryGetValue(id, out double through);
            through = s.Cold > 1.2 ? through + hours : Math.Max(0, through - hours);
            if (through > 6 && !Sick(r, t))
            {
                through = 0;
                if (Aging)
                {
                    FallIll(r, "chill", t, "", true);
                    _coldHours[id] = 0;
                    return;
                }
                _sickUntil[id] = t + 2 * Day;
                Comes("ill", () => new JObject { ["who"] = id });
                _chilledIll.Add((t, id));
                s.Mood = Math.Max(-1, s.Mood - .2);
                Spread("sick", id, Tongue.F($"{Name(id)}冻病了，得在家躺两天。"), s.Person.Home, t, .5);
            }
            _coldHours[id] = through;
        }

        // Cold in free time: home, or somewhere warm and open (the tavern), the colder the sooner (Choose).
        void Warm(Resident r, double t, List<Choice> options, bool free, bool awake)
        {
            var s = r.State;
            if (_heat == null || s.Cold < .5 || !free || !awake)
                return;
            var p = s.Person;
            double hour = HourOf(t);
            double score = (s.Cold - .4) * 2;
            if (p.Home.Length > 0 && _town.Place(p.Home) is LifePlace home)
                options.Add(new Choice { Place = home, Doing = "rest", Why = LifeWhy.Cold, Until = t + 90 * Minute, Score = score - Far(s.To, home) });
            foreach (var place in _town.Places.Where(pl => pl.Kind == "tavern" && pl.OpenAt(hour)))
                options.Add(new Choice
                {
                    Place = place, Doing = s.Short < .4 ? "drink" : "chat", Why = LifeWhy.Cold, Until = t + 60 * Minute,
                    Score = score - .1 + .05 * Math.Min(5, Here(place.Id)) - Far(s.To, place),
                });
        }
    }
}
