using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GenerationGame.WorldCells;
using GenerationGame.WorldLife;
using Newtonsoft.Json.Linq;

namespace CharWorld.Life
{
    /// <summary>
    /// The heat, the fire, the rain and the snow of the town, for whoever draws it (engine/air.mjs). What is looked at after each step of the
    /// heat (on the thread that worked it out) is told when next the town is shown, and only what changed. All of it in the cells' own frame:
    /// x to the right, y away from the viewer (the character world's -z), z up.
    /// </summary>
    sealed class Elements
    {
        const int Tile = 16;
        /// <summary>The most fires told as lights.</summary>
        const int MostLights = 12;

        sealed class Look
        {
            public CellGrid Grid;
            public byte[] Ground;
            public CellFireLook Burnt;
            public CellFireLook.Volume Air;
            public CellFireLook.PlumeSet Plumes;
            public List<CellFireLook.Flame> Flames;
        }

        readonly object _lock = new object();
        Look _ready;
        LifeWorld _world;
        CellGrid _told;
        byte[] _ground;
        bool _burnt, _air, _plumes;
        string _hearths = "", _blazes = "";

        public void Watch(LifeWorld world)
        {
            if (ReferenceEquals(_world, world))
                return;
            if (_world != null)
                _world.HeatStepped -= Stepped;
            _world = world;
            if (world != null)
                world.HeatStepped += Stepped;
        }

        // After a step, on the thread that worked it out: nothing else is at the heat and the fire till this returns.
        void Stepped(LifeWorld world)
        {
            var fire = world.TownFire;
            var look = new Look { Grid = world.Cells, Ground = world.Water?.Picture() };
            if (fire != null)
            {
                look.Burnt = CellFireLook.Of(fire, world.Cells, world.CellHeat);
                look.Air = CellFireLook.Field(fire, world.Cells, world.CellHeat);
                look.Plumes = CellFireLook.Plumes(fire, world.Cells);
                look.Flames = fire.Burning > 0 ? CellFireLook.Flames(fire, world.Cells, world.CellHeat) : null;
            }
            lock (_lock)
                _ready = look;
        }

        /// <summary>What changed since it was last told; everything there is to somebody who has just begun to look.</summary>
        public void Tell(Action<string, JToken> tell, bool all)
        {
            if (_world?.Cells == null)
                return;
            Look look;
            lock (_lock)
            {
                look = _ready;
                _ready = null;
            }
            if (all && look == null && !_world.HeatWorking)
            {
                Stepped(_world);
                lock (_lock)
                    (look, _ready) = (_ready, null);
            }
            var g = look?.Grid ?? _world.Cells;
            if (all || !ReferenceEquals(g, _told))
            {
                _told = g;
                _ground = null;
                _burnt = _air = _plumes = true;
                _hearths = _blazes = "";
                tell("cells", new JObject { ["at"] = new JArray(g.X0, g.Y0, g.Z0), ["n"] = new JArray(g.Nx, g.Ny, g.Nz) });
            }
            if (look != null)
                Tell(tell, look, g);
            var hearths = new JArray(_world.HearthsShown.Select(h => new JArray(Math.Round(h.At[0], 1), Math.Round(h.At[2], 1), Math.Round(-h.At[1], 1), Math.Round(h.Burns, 1))));
            Once(tell, "hearths", hearths, ref _hearths);
            Once(tell, "blazes", new JArray(_world.Blazes.Where(b => b.Open).Select(b => b.Building)), ref _blazes);
        }

        static void Once(Action<string, JToken> tell, string name, JArray what, ref string was)
        {
            string now = what.ToString(Newtonsoft.Json.Formatting.None);
            if (now == was)
                return;
            was = now;
            tell(name, what);
        }

        void Tell(Action<string, JToken> tell, Look look, CellGrid g)
        {
            if (look.Ground != null)
            {
                // The squares of sixteen cells in which something changed.
                var tiles = new JArray();
                int across = (g.Nx + Tile - 1) / Tile, away = (g.Ny + Tile - 1) / Tile;
                for (int t = 0; t < across * away; ++t)
                {
                    int x0 = t % across * Tile, y0 = t / across * Tile, wide = Math.Min(Tile, g.Nx - x0);
                    bool changed = _ground == null || _ground.Length != look.Ground.Length;
                    for (int y = y0; y < Math.Min(g.Ny, y0 + Tile) && !changed; ++y)
                        changed = !look.Ground.AsSpan((y * g.Nx + x0) * 4, wide * 4).SequenceEqual(_ground.AsSpan((y * g.Nx + x0) * 4, wide * 4));
                    if (!changed)
                        continue;
                    var b = new byte[Tile * Tile * 4];
                    for (int y = y0; y < Math.Min(g.Ny, y0 + Tile); ++y)
                        Buffer.BlockCopy(look.Ground, (y * g.Nx + x0) * 4, b, (y - y0) * Tile * 4, wide * 4);
                    tiles.Add(new JArray(t, Convert.ToBase64String(b)));
                }
                _ground = look.Ground;
                if (tiles.Count > 0)
                    tell("ground", tiles);
            }
            var c = look.Burnt;
            if (c != null || _burnt)
                tell("burnt", c == null ? null : new JObject { ["at"] = new JArray(c.X0, c.Y0, c.Z0), ["n"] = new JArray(c.Nx, c.Ny, c.Nz), ["faces"] = Convert.ToBase64String(c.Faces), ["cells"] = Convert.ToBase64String(c.Cells) });
            _burnt = c != null;
            var v = look.Air;
            if (v != null || _air)
                tell("smoke", v == null ? null : new JObject
                {
                    ["at"] = new JArray(v.X0, v.Y0, v.Z0), ["n"] = new JArray(v.Nx, v.Ny, v.Nz), ["cells"] = Convert.ToBase64String(v.Cells),
                    ["fat"] = new JArray(v.FX0, v.FY0, v.FZ0), ["fn"] = new JArray(v.FNx, v.FNy, v.FNz), ["flame"] = Convert.ToBase64String(v.Flame),
                    // The strongest fires, gathered four metres at a time, to light what is round them.
                    ["lights"] = new JArray((look.Flames ?? new List<CellFireLook.Flame>()).GroupBy(f => (Math.Floor(f.X / 4), Math.Floor(f.Y / 4), Math.Floor(f.Z / 4))).Select(q => (Power: q.Sum(f => f.Power), All: q))
                        .OrderByDescending(q => q.Power).Take(MostLights).Select(q => new JArray(Math.Round(q.All.Sum(f => f.X * f.Power) / q.Power, 1), Math.Round(q.All.Sum(f => f.Z * f.Power) / q.Power + .5, 1), Math.Round(-q.All.Sum(f => f.Y * f.Power) / q.Power, 1), Math.Round(q.Power, 1)))),
                });
            _air = v != null;
            var p = look.Plumes;
            if (p != null || _plumes)
                tell("plumes", p == null ? null : new JObject { ["wide"] = CellFireLook.PlumeWide, ["high"] = CellFireLook.PlumeHigh, ["at"] = new JArray(p.Corners.Select(q => new JArray(q.X, q.Y, q.Z))), ["cells"] = Convert.ToBase64String(p.Cells) });
            _plumes = p != null;
        }
    }
}
