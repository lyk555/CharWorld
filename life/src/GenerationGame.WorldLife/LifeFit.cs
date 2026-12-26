using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.WorldCells;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// A town's cells made ready for a world that is going on (LifeWorld.FitCells): what takes long and depends only on the scene and
    /// the town's places, worked out on a worker; LifeWorld.GoOnWithCells then takes it in a moment.
    /// </summary>
    public sealed class LifeCellsFit
    {
        internal CellGrid Grid;
        internal CellParts Parts;
        // The cells the world has now, and what their parts are in these (CellFire.Same).
        internal CellGrid Was;
        internal CellParts Before;
        internal int[] Same;
        // The wind as it blows now, its flow in these cells worked out.
        internal double WindX, WindY, WindSpeed;
        internal CellWind Wind;
        internal List<LifeHearth> Hearths;
        // What it was fitted to: the places as they were (and the ways into them).
        internal List<(LifePlace Place, string Building, List<LifeWayIn> Ways)> Places;
        internal List<string> Homes;
        internal Dictionary<string, List<LifeWayIn>> WaysInto;
        internal LifeRules Rules;
        internal CellHeat Heat;
        internal CellFire Fire;
        internal CellWater Water;
        internal object Doors, Hearthfires, Buildings;
        internal Dictionary<int, string[]> PartOf;
    }

    public sealed partial class LifeWorld
    {
        // Nobody has asked the scene yet where its hearths are (the cells were given with none named): the rooms are not held to be cold.
        bool _hearthsUnknown;

        /// <summary>
        /// The town's places as they are now, for FitCells: on the world's own thread. hearths: null when nobody has asked the scene for
        /// them yet (nobody is taken to be cold indoors till then).
        /// </summary>
        public LifeCellsFit BeginFit(CellGrid grid, IEnumerable<LifeHearth> hearths, CellParts parts) => new LifeCellsFit
        {
            Grid = grid ?? throw new ArgumentNullException(nameof(grid)), Parts = parts, Hearths = hearths?.ToList(),
            Rules = _town.Rules, Was = _cellGrid, Before = _cut, WindX = _windX, WindY = _windY, WindSpeed = _windSpeed,
            Places = _town.Places.Select(p => (p, p.Building, p.Ways)).ToList(), Homes = _town.People.Select(p => p.Home).ToList(), WaysInto = _town.WaysInto,
        };

        /// <summary>Works out what BeginFit asked for: on any thread, while the world goes on.</summary>
        public static void FitCells(LifeCellsFit fit)
        {
            var places = fit.Places.Select(p => p.Place).ToList();
            fit.Heat = new CellHeat(fit.Grid, HeatOptions(fit.Rules));
            fit.Water = fit.Grid.Surface != null ? new CellWater(fit.Grid, fit.Grid.Surface, fit.Heat, WaterOptions(fit.Rules)) : null;
            fit.Fire = fit.Parts != null ? new CellFire(fit.Grid, fit.Heat, fit.Parts.Fresh(), FireOptions(fit.Rules), fit.Parts.Rests) : null;
            fit.Hearthfires = FiresOf(fit.Grid, places, fit.Homes, fit.Hearths);
            var (buildings, partOf) = BuildingsOf(fit.Grid, fit.Parts, places, fit.WaysInto);
            fit.Buildings = buildings;
            fit.PartOf = partOf;
            var doors = DoorsOf(fit.Grid, places);
            fit.Doors = doors;
            fit.Same = fit.Parts != null && fit.Before != null ? CellFire.Same(fit.Was, fit.Before, fit.Grid, fit.Parts) : null;
            fit.Wind = new CellWind(fit.Grid, doors.SelectMany(d => d.Faces));
            if (fit.WindSpeed > 0)
            {
                fit.Wind.Set(fit.WindX, fit.WindY, fit.WindSpeed);
                fit.Wind.Settle(new long[0]);
            }
        }

        /// <summary>Whether what was worked out still fits (the rules, the places, the cells as they were): else it is worked out again, which takes long.</summary>
        public bool Fits(LifeCellsFit fit) => fit.Heat != null && ReferenceEquals(fit.Rules, _town.Rules) && ReferenceEquals(fit.Was, _cellGrid) && ReferenceEquals(fit.Before, _cut)
                                              && fit.Places.SequenceEqual(_town.Places.Select(p => (p, p.Building, p.Ways)));

        /// <summary>
        /// The town was built on, or its places changed: the world goes on from this moment in the cells as they are now
        /// (Docs/GodChat_Plan_20261218.md 5), as warm, wet, snowed on and burnt as it was where it was not built on; what is new is
        /// whole, dry and as cold as the weather, and from now on it keeps the wind out, warms by its hearth and can burn. Nothing that
        /// happened is done again. A world with no cells yet begins its physics now, as UseCells. Afresh: it lived a while without its
        /// cells (HeatIsOld): what is burnt stays burnt, but it is as warm and wet as the weather makes it now, and nothing is caught up with.
        /// </summary>
        public void GoOnWithCells(LifeCellsFit fit, bool afresh = false)
        {
            SettleHeat();
            // A step begun is taken as done (it is at its end, or a minute of a fire from it).
            if (_flight > 0)
                Land();
            // The places changed while it was worked out (a house finished, the town's code taken): fitted to them as they are.
            if (!Fits(fit))
            {
                fit = BeginFit(fit.Grid, fit.Hearths, fit.Parts);
                FitCells(fit);
            }
            var heat = _heat;
            var fire = _fire;
            var water = _water;
            _hearthsUnknown = fit.Hearths == null;
            _hearthsGiven = fit.Hearths;
            var fires = _fires.ToList();
            _cellGrid = fit.Grid;
            _cellsOf = fit.Grid.Source ?? "";
            _heat = fit.Heat;
            _fire = fit.Fire;
            _water = fit.Water;
            _cut = fit.Parts;
            _buildings = (SortedDictionary<string, Building>)fit.Buildings;
            _partOf = fit.PartOf;
            _doors.Clear();
            _doors.AddRange((List<Door>)fit.Doors);
            _fires.Clear();
            _fires.AddRange((List<Fire>)fit.Hearthfires);
            foreach (var f in _fires)
                if (fires.FirstOrDefault(x => x.Places.SequenceEqual(f.Places)) is Fire was)
                {
                    f.Power = was.Power;
                    f.NoWood = was.NoWood;
                }
            _frozen = null;
            if (heat == null || afresh)
                _heatAt = Math.Floor(Now / HeatStep) * HeatStep;
            else
                _heat.Carry(heat);
            if (_water != null)
            {
                if (water != null && !afresh)
                    _water.Carry(water);
                else if (SeasonOf(DayOf(Now)) == 3)
                    _water.LaySnow(WinterSnowMm);
            }
            if (_fire != null)
            {
                _fire.Water = _water;
                ChillWater(_fire, _water);
                _fire.SparkSeed = _seed;
                if (fire != null)
                {
                    _fire.Carry(fire, fit.Before, fit.Same);
                    // What was to be lit or doused, by what it is now; gone, not.
                    _fireDeeds.RemoveAll(d => d.Part >= 0 && fit.Same[d.Part] < 0);
                    foreach (var d in _fireDeeds.Where(d => d.Part >= 0))
                        d.Part = fit.Same[d.Part];
                }
            }
            // A house taken down while it burnt: that fire is over.
            foreach (var blaze in _blazes.Where(b => b.Open && (_fire == null || !_buildings.ContainsKey(b.Building))))
                blaze.Ended = Now;
            ShutDoors(_heatAt);
            _wind = fit.Wind;
            _windWork = null;
            _windFaces = null;
            if (_windSpeed >= 0)
                BlowWind();
            // What shows the heat, the fire and the water looks at them as they are now (as after a step, on the same thread).
            if (HeatStepped == null)
                return;
            var blown = _windWork;
            void Look()
            {
                blown?.Wait();
                HeatStepped?.Invoke(this);
            }
            if (_asyncHeat)
                _flightWork = System.Threading.Tasks.Task.Run(Look);
            else
                Look();
        }
    }
}
