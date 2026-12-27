using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using System.Runtime.CompilerServices;
using GenerationGame.Text;
using GenerationGame.WorldCells;
using GenerationGame.WorldMachines;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// A building on fire (Docs/WorldPhysics_Plan_20261210.md 7.5): which, how it began (a god's fire, someone's deed, caught from
    /// another), when it began and went out, who came with water and how much they threw, and what came of it: how much of what could
    /// burn did, how much of its ceilings is open, whether it can be lived in, the goods lost, who was hurt or died.
    /// </summary>
    public sealed class LifeBlaze
    {
        public string Building = "", Place = "";
        /// <summary>How it began: "god", "deed" (Who did it), "caught" (from another: From), or "" (it caught by itself).</summary>
        public string How = "", Who = "", From = "";
        public double Began, Ended = double.NaN;
        /// <summary>Who saw it or smelt it (each once), who came with water, and who came to watch.</summary>
        public readonly List<string> Seen = new List<string>(), Helpers = new List<string>(), Watchers = new List<string>();
        /// <summary>Who its smoke drove out of a house (theirs, or where they were).</summary>
        public readonly List<string> Smoked = new List<string>();
        public int Buckets;
        /// <summary>Kilograms burnt; the share of what could burn that did; the share of its ceilings open to what is above.</summary>
        public double Burnt, Share, Opened, GoodsLost;
        public bool Unlivable;
        public readonly List<string> Hurt = new List<string>(), Dead = new List<string>();
        /// <summary>The news of it (LifeNews.Id).</summary>
        public int News;

        public bool Open => double.IsNaN(Ended);
    }

    /// <summary>Something set alight or doused at a moment, done to the fire at the next minute it reaches it (the heat goes in whole steps).</summary>
    public sealed class LifeFireDeed
    {
        public double Time;
        public int Part = -1;
        public string Building = "";
        public bool Douse;
        public double Litres;
        /// <summary>The building mended: its parts as cut again (done between two minutes of the fire).</summary>
        public bool Mend;
        /// <summary>Done at a point of the scene (LifeRuleBook: a rule's doing): what is of From (-1: anything) within so many metres becomes Into
        /// (-1: nothing), the nearest thing that burns is lit, or water is poured there (Douse and Point).</summary>
        public bool Change, Light, Point;
        public double X, Y, Z, Within;
        public int From = -1, Into = -1;
    }

    public sealed partial class LifeWorld
    {
        /// <summary>World seconds a step of the heat is while something burns (and while something is about to be lit).</summary>
        public const double FireStep = 60;
        /// <summary>How often the town looks at a fire: who sees it, who is in it, who throws water.</summary>
        public const double FireTurn = 2 * Minute;
        /// <summary>How far from where they stand someone can throw a bucket (metres; how high, over the ground they stand on).</summary>
        public const double Reach = 8, ReachUp = 4;

        double BucketLitres => _town.Rules[LifeRules.Bucket];
        /// <summary>A building whose rooms are no warmer than this over the weather on average, with nothing in it burning, is out.</summary>
        public const double Cooled = 30;
        /// <summary>The temperature taken for a town without seasons (the fire's heat is kept over the weather's).</summary>
        const double Mild = 15;
        const int FireDue = -99999;

        [LifeNotSaved] CellParts _cut;
        [LifeNotSaved] CellFire _fire;
        [LifeNotSaved] SortedDictionary<string, Building> _buildings;
        [LifeNotSaved] Dictionary<int, string[]> _partOf;

        readonly List<LifeBlaze> _blazes = new List<LifeBlaze>();
        readonly List<LifeFireDeed> _fireDeeds = new List<LifeFireDeed>();
        // How hurt each one is (0 well, 1 hurt: ill for days, 2 dead), where a household whose house is not fit to live in stays, how
        // badly each building burnt (the share of what could burn) till it is repaired, who died and why.
        readonly SortedDictionary<string, double> _hurt = new SortedDictionary<string, double>(StringComparer.Ordinal);
        readonly SortedDictionary<string, string> _lodging = new SortedDictionary<string, string>(StringComparer.Ordinal);
        readonly SortedDictionary<string, double> _damaged = new SortedDictionary<string, double>(StringComparer.Ordinal);
        readonly SortedDictionary<string, bool> _unlivable = new SortedDictionary<string, bool>(StringComparer.Ordinal);
        readonly List<(double Time, string Who, string Why)> _died = new List<(double, string, string)>();
        // The names of those who died (no longer the town's people, still remembered by name).
        readonly SortedDictionary<string, string> _dead = new SortedDictionary<string, string>(StringComparer.Ordinal);
        double _fireAt = double.PositiveInfinity;
        // The places full of smoke when the town last looked at its fires (nobody stays in them, nobody goes in).
        readonly SortedSet<string> _smoky = new SortedSet<string>(StringComparer.Ordinal);

        /// <summary>Thick enough at the head to wake a sleeper, and to drive anyone out of a place (0..1 of thick smoke).</summary>
        public const double SmokeWakes = .5, SmokeDrives = .3;
        /// <summary>Metres off a fire's column of smoke is seen from, out of doors and awake.</summary>
        public const double PlumeReach = 150;

        /// <summary>Whether a place was full of smoke when the town last looked at its fires.</summary>
        public bool Smoky(string place) => _smoky.Contains(place ?? "");

        /// <summary>The fires so far (the town log's, LifeTool's).</summary>
        public IReadOnlyList<LifeBlaze> Blazes => _blazes;
        /// <summary>The fire in the town's parts (null without them).</summary>
        public CellFire TownFire => _fire;
        /// <summary>The parts as cut (null without them).</summary>
        public CellParts Parts => _cut;
        /// <summary>Whether the world has its fire: cells, and the parts of the town that burn.</summary>
        public bool HasFire => _fire != null;
        /// <summary>Who died, when and why.</summary>
        public IReadOnlyList<(double Time, string Who, string Why)> Died => _died;
        /// <summary>Where someone whose house burnt stays now ("" at home).</summary>
        public string LodgingOf(string id) => _lodging.TryGetValue(id, out string at) ? at : "";
        /// <summary>How hurt someone is (0 well, 1 hurt, 2 dead).</summary>
        public double HurtOf(string id) => _hurt.TryGetValue(id, out double h) ? h : 0;
        /// <summary>Whether a building burnt so it cannot be lived in (till repaired).</summary>
        public bool Unlivable(string building) => building.Length > 0 && _unlivable.ContainsKey(building);


        // A building as the fire sees it: its places, the cells air reaches from inside its doors, its parts (its object's, wherever
        // they are, and whatever is in its rooms), its ceilings (the shut faces over its rooms), its door, and how far the nearest water is.
        sealed class Building
        {
            public string Id = "";
            public readonly List<LifePlace> Places = new List<LifePlace>();
            public readonly HashSet<(int, int, int)> Cells = new HashSet<(int, int, int)>();
            public int[] Parts = new int[0];
            public readonly List<(int X, int Y, int Z)> Ceilings = new List<(int, int, int)>();
            public double Kilograms;
            public double[] Door = new double[3];
            public double Water = double.PositiveInfinity;
            /// <summary>The nearest water to its door (where its surface is, scene metres), or null; which way is out of its door along
            /// the ground; the middle of its rooms.</summary>
            public double[] WaterAt;
            public double[] Outward = { 1, 0 };
            public double[] Middle;
            /// <summary>Nobody of the town has a place in it (built since, or what stands in the open): the place nearest to it, where
            /// whoever comes to its fire is said to be.</summary>
            public LifePlace Near;
            /// <summary>No building of a name: what stands about in one stretch of the open (LooseStretch metres a side).</summary>
            public bool Loose => Id.Length > 0 && Id[0] == '@';
        }

        // How wide a stretch of what stands in the open burns as one fire; how near another fire it is part of that one.
        const double LooseStretch = 24, LooseReach = 12;

        // Where each grid's water is, column by column (the sea, a pool, a fountain): found once a grid.
        static readonly ConditionalWeakTable<CellGrid, List<(float X, float Y)>> WaterOf = new ConditionalWeakTable<CellGrid, List<(float, float)>>();

        static List<(float X, float Y)> Waters(CellGrid grid) => WaterOf.GetValue(grid, g =>
        {
            var found = new List<(float, float)>();
            int water = g.Materials.IndexOf("water");
            if (water < 0)
                return found;
            for (int y = 0; y < g.Ny; ++y)
                for (int x = 0; x < g.Nx; ++x)
                    for (int z = g.Nz - 1; z >= 0; --z)
                    {
                        ushort fill = g.FillOf(x, y, z);
                        if (fill == 0)
                            continue;
                        if (fill == water)
                        {
                            g.Middle(x, y, z, out double mx, out double my, out _);
                            found.Add(((float)mx, (float)my));
                        }
                        break;
                    }
            return found;
        });

        // The world's buildings, from its places (by life.place's building) and the parts as cut.
        void FindBuildings() => (_buildings, _partOf) = BuildingsOf(_cellGrid, _cut, _town.Places, _town.WaysInto);

        static (SortedDictionary<string, Building> Buildings, Dictionary<int, string[]> PartOf) BuildingsOf(CellGrid grid, CellParts cut, List<LifePlace> all, Dictionary<string, List<LifeWayIn>> waysInto)
        {
            var buildings = new SortedDictionary<string, Building>(StringComparer.Ordinal);
            var partOf = new Dictionary<int, string[]>();
            if (cut == null || grid == null)
                return (buildings, partOf);
            var waters = Waters(grid);
            foreach (var place in all.Where(p => p.Building.Length > 0 && p.Ways.Count > 0))
            {
                if (!buildings.TryGetValue(place.Building, out var b))
                {
                    buildings[place.Building] = b = new Building { Id = place.Building, Door = (double[])place.Ways[0].Outside.Clone() };
                    double best = double.PositiveInfinity;
                    foreach (var (wx, wy) in waters)
                    {
                        double d = (wx - b.Door[0]) * (wx - b.Door[0]) + (wy - b.Door[1]) * (wy - b.Door[1]);
                        if (d < best)
                        {
                            best = d;
                            b.WaterAt = new double[] { wx, wy, b.Door[2] };
                        }
                    }
                    b.Water = Math.Sqrt(best);
                    double ox = place.Ways[0].Outside[0] - place.Ways[0].Inside[0], oy = place.Ways[0].Outside[1] - place.Ways[0].Inside[1];
                    double ol = Math.Sqrt(ox * ox + oy * oy);
                    if (ol > 1e-6)
                        b.Outward = new[] { ox / ol, oy / ol };
                }
                b.Places.Add(place);
                foreach (var way in place.Ways)
                {
                    var from = Indoors(place, way);
                    if (grid.CellAt(from[0], from[1], from[2] + 1, out int x, out int y, out int z))
                        foreach (var c in grid.Indoors(x, y, z, 24))
                            b.Cells.Add(c);
                }
            }
            foreach (var b in buildings.Values)
                if (b.Cells.Count > 0)
                {
                    double mx = 0, my = 0, mz = 0;
                    foreach (var (x, y, z) in b.Cells)
                    {
                        grid.Middle(x, y, z, out double cx, out double cy, out double cz);
                        mx += cx;
                        my += cy;
                        mz += cz;
                    }
                    b.Middle = new[] { mx / b.Cells.Count, my / b.Cells.Count, mz / b.Cells.Count };
                }
            var byCell = new Dictionary<(int, int, int), List<string>>();
            foreach (var b in buildings.Values)
            {
                foreach (var c in b.Cells)
                {
                    if (!byCell.TryGetValue(c, out var those))
                        byCell[c] = those = new List<string>();
                    those.Add(b.Id);
                    if (!b.Cells.Contains((c.Item1, c.Item2, c.Item3 + 1)) && grid.OpenOf(c.Item1, c.Item2, c.Item3, CellFace.Up, out _) < .5)
                        b.Ceilings.Add(c);
                }
            }
            var parts = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            foreach (var p in cut.Parts)
            {
                var mine = new SortedSet<string>(StringComparer.Ordinal);
                string owner = cut.OwnerOf(p);
                if (buildings.ContainsKey(owner))
                    mine.Add(owner);
                if (byCell.TryGetValue((p.X, p.Y, p.Z), out var here))
                    mine.UnionWith(here);
                if (p.Across && byCell.TryGetValue((p.X2, p.Y2, p.Z2), out var there))
                    mine.UnionWith(there);
                if (mine.Count == 0)
                    continue;
                partOf[p.Id] = mine.ToArray();
                foreach (string b in mine)
                {
                    if (!parts.TryGetValue(b, out var list))
                        parts[b] = list = new List<int>();
                    list.Add(p.Id);
                }
            }
            // What the town's code has no place in (a shop built since, a tree, a stall): it burns, is seen and is fought all the same.
            var others = new SortedDictionary<string, List<CellPart>>(StringComparer.Ordinal);
            foreach (var p in cut.Parts.Where(p => !partOf.ContainsKey(p.Id)))
            {
                string owner = cut.OwnerOf(p);
                string id = owner.Length > 0 && owner[0] != '.' ? owner : "@" + Math.Floor(p.Mx / LooseStretch) + "," + Math.Floor(p.My / LooseStretch);
                if (!others.TryGetValue(id, out var those))
                    others[id] = those = new List<CellPart>();
                those.Add(p);
                partOf[p.Id] = new[] { id };
            }
            foreach (var pair in others)
            {
                buildings[pair.Key] = Placeless(pair.Key, pair.Value, all, waysInto, waters);
                parts[pair.Key] = pair.Value.Select(p => p.Id).ToList();
            }
            foreach (var b in buildings.Values)
            {
                b.Parts = parts.TryGetValue(b.Id, out var list) ? list.ToArray() : new int[0];
                b.Kilograms = b.Parts.Sum(id => cut.Parts[id].Kilograms);
            }
            return (buildings, partOf);
        }

        // A building nobody has a place in: its door as the scene says it, else the middle of the side of it toward the nearest place.
        static Building Placeless(string id, List<CellPart> parts, List<LifePlace> all, Dictionary<string, List<LifeWayIn>> waysInto, List<(float X, float Y)> waters)
        {
            double x0 = parts.Min(p => p.Mx), x1 = parts.Max(p => p.Mx), y0 = parts.Min(p => p.My), y1 = parts.Max(p => p.My), z0 = parts.Min(p => p.Mz);
            var b = new Building { Id = id, Middle = new[] { (x0 + x1) / 2, (y0 + y1) / 2, z0 } };
            b.Near = all.Where(p => !p.Gone && p.At != null).OrderBy(p => p.Building.Length == 0 ? 0 : 1).ThenBy(p => Far2(p.At, b.Middle)).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault();
            if (waysInto != null && waysInto.TryGetValue(id, out var ways) && ways.Count > 0)
            {
                b.Door = (double[])ways[0].Outside.Clone();
                double ox = ways[0].Outside[0] - ways[0].Inside[0], oy = ways[0].Outside[1] - ways[0].Inside[1], ol = Math.Sqrt(ox * ox + oy * oy);
                if (ol > 1e-6)
                    b.Outward = new[] { ox / ol, oy / ol };
            }
            else
            {
                double dx = b.Near != null ? b.Near.At[0] - b.Middle[0] : 1, dy = b.Near != null ? b.Near.At[1] - b.Middle[1] : 0;
                bool alongX = Math.Abs(dx) >= Math.Abs(dy);
                b.Outward = alongX ? new double[] { dx < 0 ? -1 : 1, 0 } : new double[] { 0, dy < 0 ? -1 : 1 };
                b.Door = new[] { alongX ? dx < 0 ? x0 : x1 : b.Middle[0], alongX ? b.Middle[1] : dy < 0 ? y0 : y1, z0 };
            }
            double best = double.PositiveInfinity;
            foreach (var (wx, wy) in waters)
            {
                double d = (wx - b.Door[0]) * (wx - b.Door[0]) + (wy - b.Door[1]) * (wy - b.Door[1]);
                if (d < best)
                {
                    best = d;
                    b.WaterAt = new double[] { wx, wy, b.Door[2] };
                }
            }
            b.Water = Math.Sqrt(best);
            return b;
        }

        // The fire on the heat (UseCells, TakeCells): each world burns its own copies of the parts.
        void BeginFire(CellParts parts)
        {
            _cut = parts;
            _fire = parts == null ? null : new CellFire(_cellGrid, _heat, parts.Fresh(), FireOptions(_town.Rules), parts.Rests);
            if (_fire != null)
            {
                _fire.Water = _water;
                ChillWater(_fire, _water);
                _fire.SparkSeed = _seed;
            }
            FindBuildings();
        }

        /// <summary>
        /// Something in a building is set alight now (a god's fire, someone's deed: how, who): the heaviest thing that burns on its
        /// lowest floor and stands in no wall (a lamp knocked over onto the furniture), else anything of it that burns. Why not, or "".
        /// </summary>
        public string SetAlight(string building, string how, string who, double t)
        {
            if (_fire == null)
                return "this world has no fire (no cells and parts)";
            if (!_buildings.TryGetValue(building ?? "", out var b))
                return "no building \"" + building + "\"";
            // What is lit is chosen when it is done (the fire may be being worked out now): here, only whether anything of it burns.
            if (!Burns(building))
                return "nothing in " + building + " burns";
            _fireDeeds.Add(new LifeFireDeed { Time = t, Building = building });
            if (!_blazes.Any(x => x.Open && x.Building == building))
                _lit[building] = (how ?? "", who ?? "");
            FireAt(t + FireTurn);
            return "";
        }

        bool Burns(string building) => _buildings.TryGetValue(building, out var b) && b.Parts.Any(id => _cellGrid.Materials[_cut.Parts[id].Material].Burns);

        // What a fire set in a building catches first: the heaviest thing that burns on its lowest floor and stands in no wall (a lamp
        // knocked over onto the furniture), else anything of it that burns; null when nothing of it can.
        CellPart Lamp(Building b)
        {
            int floor = b.Cells.Count > 0 ? b.Cells.Min(c => c.Item3) : int.MinValue;
            var burns = b.Parts.Select(id => _fire.Part(id)).Where(p => p != null && p.Left > 0 && !p.Burning && _cellGrid.Materials[p.Material].Burns).ToList();
            return burns.Where(p => p.Closes.Count == 0 && (p.Z == floor || p.Z == floor - 1)).OrderByDescending(p => p.Kilograms).ThenBy(p => p.Id).FirstOrDefault()
                   ?? burns.OrderByDescending(p => p.Kilograms).ThenBy(p => p.Id).FirstOrDefault();
        }

        // Why a building's next blaze began, when someone set it going (kept till it begins).
        readonly SortedDictionary<string, (string How, string Who)> _lit = new SortedDictionary<string, (string, string)>(StringComparer.Ordinal);

        /// <summary>Water thrown on what burns in a building, from its door (litres, a bucket at a time on the burning nearest); why not, or "".</summary>
        public string DouseIn(string building, double litres, double t)
        {
            if (_fire == null)
                return "this world has no fire";
            if (!_buildings.ContainsKey(building ?? ""))
                return "no building \"" + building + "\"";
            _fireDeeds.Add(new LifeFireDeed { Time = t, Building = building, Douse = true, Litres = Math.Max(0, litres) });
            return "";
        }

        void FireAt(double t)
        {
            // On a whole minute: between two minutes of the heat, never in one.
            t = Math.Ceiling(t / FireStep - 1e-9) * FireStep;
            if (t >= _fireAt)
                return;
            if (!double.IsInfinity(_fireAt))
                _queue.Remove((_fireAt, FireDue));
            _fireAt = t;
            _queue.Add((t, FireDue));
        }

        // The deeds done to the fire by the moment the heat has come to (SetAlight, DouseIn): at the first whole minute at or after each.
        void FireDeedsDue()
        {
            for (int i = 0; i < _fireDeeds.Count; ++i)
            {
                var d = _fireDeeds[i];
                if (d.Time > _heatAt)
                    continue;
                _fireDeeds.RemoveAt(i--);
                if (d.Change || d.Light || d.Point)
                    PointDeed(d);
                else if (d.Mend)
                {
                    if (_buildings.TryGetValue(d.Building, out var mended))
                        _fire.Restore(mended.Parts.Select(id => _cut.Parts[id]));
                }
                else if (!d.Douse)
                {
                    var lamp = d.Part >= 0 ? _fire.Part(d.Part) : _buildings.TryGetValue(d.Building, out var lit) ? Lamp(lit) : null;
                    if (lamp != null)
                        _fire.Light(lamp.Id);
                }
                else if (_buildings.TryGetValue(d.Building, out var b))
                    for (double left = d.Litres; left > 0; left -= BucketLitres)
                        if (!Throw(b.Door, Math.Min(BucketLitres, left)))
                            break;
            }
        }

        // The length of the heat's next step from where it stands: a minute while anything burns or is about to be lit, else up to the
        // next half hour (so a world without a fire steps as it always did).
        double NextHeatStep()
        {
            if (FireMinutes)
                return FireStep;
            return Math.Floor(_heatAt / HeatStep + 1e-9) * HeatStep + HeatStep - _heatAt;
        }

        // The heat goes a minute at a time, each begun at its start: something burns, is about to be lit or doused, or the town is
        // still looking at a fire (its looks are on whole minutes, so each comes between two minutes, never in one).
        bool FireMinutes => _fire != null && (_fire.Burning > 0 || _fireDeeds.Count > 0 || !double.IsInfinity(_fireAt));

        // The weather a step of the fire is worked out in: the temperature outdoors, the rain (0 none .. 1 steady; snow wets a little).
        (double Outdoors, double Rain) StepWeather()
        {
            var w = WeatherAt(_heatAt);
            double outdoors = OutdoorsAt(_heatAt);
            return (double.IsNaN(outdoors) ? Mild : outdoors, !w.Wet ? 0 : w.Snow ? .3 : Math.Max(.2, w.Rain));
        }

        /// <summary>Whether a place is in a building on fire now.</summary>
        public bool OnFire(LifePlace place) => place != null && place.Building.Length > 0 && _blazes.Any(b => b.Open && b.Building == place.Building);

        // ── the town looks at its fires ──

        void FireTurnNow(double t)
        {
            // A quiet step being worked out on a worker (its minute after): done first, the fire and its smoke as they then stand.
            SettleHeat();
            _fireAt = double.PositiveInfinity;
            if (_fire == null)
                return;
            var burning = new SortedDictionary<string, List<CellPart>>(StringComparer.Ordinal);
            foreach (var p in _fire.BurningParts)
                if (_partOf.TryGetValue(p.Id, out var those))
                    foreach (string b in those)
                    {
                        if (!burning.TryGetValue(b, out var list))
                            burning[b] = list = new List<CellPart>();
                        list.Add(p);
                    }
            // (What stands in the open beside another fire is part of that one: no news of its own.)
            bool Beside(List<CellPart> those) => _blazes.Any(x => x.Open && burning.TryGetValue(x.Building, out var near)
                && those.Any(p => near.Any(q => (p.Mx - q.Mx) * (p.Mx - q.Mx) + (p.My - q.My) * (p.My - q.My) <= LooseReach * LooseReach)));
            foreach (var pair in burning.OrderBy(x => _buildings[x.Key].Loose ? 1 : 0).ThenBy(x => x.Key, StringComparer.Ordinal))
                if (!_blazes.Any(x => x.Open && x.Building == pair.Key) && !(_buildings[pair.Key].Loose && Beside(pair.Value)))
                    BeginBlaze(pair.Key, pair.Value, t);
            // Out when nothing of it burns and it has cooled (a room still hot catches again).
            foreach (var blaze in _blazes.Where(x => x.Open).ToList())
                if (!burning.ContainsKey(blaze.Building) && Through(_buildings[blaze.Building]) < Cooled)
                    EndBlaze(blaze, t);
            if (burning.Count > 0)
                Alarm(burning, t);
            Smoked(t);
            Buckets(burning, t);
            if (_fire.Burning > 0 || _fireDeeds.Count > 0 || _blazes.Any(x => x.Open))
                FireAt(t + FireTurn);
            else
                _smoky.Clear();
        }

        LifePlace PlaceOf(Building b) => b.Places.FirstOrDefault();

        // Where whoever comes to its fire is said to be: its own place, else the nearest.
        LifePlace PlaceBy(Building b) => PlaceOf(b) ?? b.Near;

        string NameOf(Building b) => PlaceOf(b) is LifePlace p ? PlaceName(p.Id) : b.Id[0] != '@' && b.Id[0] != '#' ? b.Id : b.Near != null ? Tongue.F($"{PlaceName(b.Near.Id)}边上") : Tongue.S("路边");

        /// <summary>What people call what burns (LifeBlaze.Building).</summary>
        public string FireName(string building) => _buildings != null && _buildings.TryGetValue(building ?? "", out var b) ? NameOf(b) : building ?? "";

        /// <summary>
        /// The fires someone has before their eyes at this moment (whether or not the town has looked at them yet), or has seen and
        /// knows are burning still, and those they saw go out today: in words to them, for the model (SayAsk); "" when there are none.
        /// </summary>
        string FireWords(Resident r)
        {
            if (_fire == null)
                return "";
            SettleHeat();
            var s = r.State;
            var at = s.Where(Now);
            var seen = new List<(double Far, string Text)>();
            var burning = new Dictionary<string, List<CellPart>>(StringComparer.Ordinal);
            foreach (var p in _fire.BurningParts)
                foreach (string b in _partOf.TryGetValue(p.Id, out var those) ? those : new[] { "" })
                {
                    if (!burning.TryGetValue(b, out var list))
                        burning[b] = list = new List<CellPart>();
                    list.Add(p);
                }
            foreach (var pair in burning)
            {
                var b = pair.Key.Length > 0 ? _buildings[pair.Key] : null;
                var blaze = _blazes.FirstOrDefault(x => x.Open && x.Building == pair.Key);
                double far = Math.Sqrt(pair.Value.Min(p => (p.Mx - at[0]) * (p.Mx - at[0]) + (p.My - at[1]) * (p.My - at[1]) + (p.Mz - at[2]) * (p.Mz - at[2])));
                bool sees = far <= (s.Inside ? 25 : 60) || !s.Inside && far <= PlumeReach && Plume(pair.Value);
                if (!sees && (blaze == null || !blaze.Seen.Contains(s.Person.Id)))
                    continue;
                string text = Tongue.F($"{(b != null ? NameOf(b) : Tongue.S("近旁有东西"))}着火了，{(sees ? Tongue.F($"你看得见，{(far <= 12 ? Tongue.S("就在跟前") : Tongue.F($"离你 {Math.Round(far / 5) * 5:0} 米"))}") : Tongue.S("你看见过，这会儿还没灭"))}{(pair.Value.Count >= 30 ? Tongue.S("，火很大") : pair.Value.Count <= 3 ? Tongue.S("，火刚起来，还小") : Tongue.S("，烧得正旺"))}");
                if (blaze != null)
                    text += Tongue.F($"，烧了 {Math.Max(1, Math.Round((Now - blaze.Began) / Minute)):0} 分钟{(blaze.Helpers.Count > 0 ? Tongue.F($"，有 {blaze.Helpers.Count} 个人去救") : "")}");
                if (b != null && Of(r, b))
                    text += Tongue.S("，那儿是你住或干活的地方");
                if (blaze != null && r.FireDuty == blaze.Building)
                    text += Tongue.S("，你正要去提水救火");
                else if (blaze != null && r.Watching == blaze.Building)
                    text += Tongue.S("，你是来看火的");
                seen.Add((far, text));
            }
            var text_ = new System.Text.StringBuilder();
            if (seen.Count > 0)
                text_.Append(Tongue.F($"眼下正着着火：{string.Join(Tongue.S("；"), seen.OrderBy(x => x.Far).ThenBy(x => x.Text, StringComparer.Ordinal).Take(3).Select(x => x.Text))}。这是此刻最要紧的事，你心里清楚；他问出了什么事、这里怎么了，说的就是它。起火的缘故你不知道就说不知道。\n"));
            var over = _blazes.Where(x => !x.Open && Now - x.Ended < Day / 2 && x.Seen.Contains(s.Person.Id)).OrderByDescending(x => x.Ended).Take(2).ToList();
            if (over.Count > 0)
                text_.Append(Tongue.F($"你亲眼见过的：{string.Join(Tongue.S("；"), over.Select(x => Tongue.F($"{FireName(x.Building)}着过火，{Math.Max(1, Math.Round((Now - x.Ended) / Minute)):0} 分钟前灭的")))}。\n"));
            return text_.ToString();
        }

        // How thick the smoke is about the head (a metre and a half up) of someone where they stand, of someone in a place (inside it, a
        // metre and a half in from its door); 0 without a fire.
        double SmokeOf(LifeState s)
        {
            SettleHeat();
            if (_fire == null || s.Walking)
                return 0;
            var place = _town.Place(s.Place);
            double[] at = place == null ? s.To : s.Inside && place.Ways.Count > 0 ? Indoors(place, place.Ways[0]) : s.To;
            return at != null && _cellGrid.CellAt(at[0], at[1], at[2] + 1.5, out int x, out int y, out int z) ? _fire.Smoke.At(x, y, z) : 0;
        }

        double SmokeIn(LifePlace place)
        {
            SettleHeat();
            if (_fire == null || place == null || place.Ways.Count == 0)
                return 0;
            var at = Indoors(place, place.Ways[0]);
            return _cellGrid.CellAt(at[0], at[1], at[2] + 1.5, out int x, out int y, out int z) ? _fire.Smoke.At(x, y, z) : 0;
        }

        // Whether a fire shows as a column of smoke over the roofs: thick enough a few metres over what burns of it.
        bool Plume(List<CellPart> burning)
        {
            foreach (var p in burning.Take(40))
                for (int dz = 3; dz <= 14; dz += 2)
                    if (_fire.Smoke.At(p.X, p.Y, p.Z + dz) >= .1)
                        return true;
            return false;
        }

        // Whose a building is: the keeper of a place in it, else the first who lives there.
        string OwnerOf(Building b)
        {
            foreach (var place in b.Places)
                if (place.Keeper.Length > 0 && _byId.TryGetValue(place.Keeper, out var k) && !k.Gone)
                    return place.Keeper;
            var homes = new HashSet<string>(b.Places.Select(p => p.Id), StringComparer.Ordinal);
            return _people.Where(r => !r.Gone && homes.Contains(r.State.Person.Home)).Select(r => r.State.Person.Id).FirstOrDefault() ?? "";
        }

        // Whether someone lives or works in a building.
        bool Of(Resident r, Building b) => b.Places.Any(p => p.Id == r.State.Person.Home || p.Id == r.State.Person.Work || p.Keeper == r.State.Person.Id);

        void BeginBlaze(string building, List<CellPart> burning, double t)
        {
            var b = _buildings[building];
            var place = PlaceOf(b);
            var blaze = new LifeBlaze { Building = building, Place = place?.Id ?? "", Began = t };
            if (_lit.TryGetValue(building, out var lit))
            {
                blaze.How = lit.How;
                blaze.Who = lit.Who;
                _lit.Remove(building);
            }
            else
            {
                // Caught from another on fire: the nearest of them.
                var from = _blazes.Where(x => x.Open && _buildings.ContainsKey(x.Building))
                    .OrderBy(x => Far2(_buildings[x.Building].Door, b.Door)).ThenBy(x => x.Building, StringComparer.Ordinal).FirstOrDefault();
                if (from != null)
                {
                    blaze.How = "caught";
                    blaze.From = from.Building;
                }
            }
            _blazes.Add(blaze);
            Comes("fire", () => new JObject { ["building"] = blaze.Building, ["place"] = blaze.Place, ["by"] = blaze.How });
            string text = Tongue.F($"{NameOf(b)}着火了{(blaze.How == "caught" && _buildings.TryGetValue(blaze.From, out var fb) ? Tongue.F($"（{NameOf(fb)}的火烧过来的）") : "")}。");
            var news = NewNews("fire", blaze.Who, OwnerOf(b), PlaceBy(b)?.Id ?? "", t, 0, .9, blaze.Who.Length > 0, text);
            blaze.News = news.Id;
        }

        // How hot a building is through: its rooms' cells, on average over the weather.
        double Through(Building b)
        {
            if (b.Cells.Count == 0)
                return 0;
            double sum = 0;
            foreach (var (x, y, z) in b.Cells)
                sum += HeatRead(x, y, z);
            return sum / b.Cells.Count;
        }

        // News of a fire (kind fire, or death), told by whoever it starts from and to whoever is awake where it starts, and from there
        // round the town as news goes (as Spread does with what happens from outside).
        void Announce(string kind, string from, string text, string place, double t, double weight)
        {
            string at = place.Length > 0 ? place : from.Length > 0 && _byId.TryGetValue(from, out var f) ? f.State.Place : "";
            var n = NewNews(kind, from, "", at, t, 0, weight, false, text);
            if (from.Length > 0 && _byId.TryGetValue(from, out var teller) && !teller.Gone)
                Hear(teller, n, "", true, t, "");
            if (at.Length > 0 && _present.TryGetValue(at, out var here))
                foreach (var x in here.Where(Awake).ToList())
                    Hear(x, n, "", true, t, "");
        }

        static double Far2(double[] a, double[] b) => (a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]);

        // Who is in it, who sees it: inside, they get out (asleep, once the heat or the smoke wakes them) or are hurt; near enough and
        // awake (or asleep close by, once it roars), they know of it, and those who would help come with water.
        // The places full of smoke now (nobody stays in them, nobody goes in); whoever is in one and awake, or woken by it, gets out
        // knowing of the fire it comes from (the nearest burning).
        void Smoked(double t)
        {
            _smoky.Clear();
            foreach (var place in _town.Places)
                if (place.Building.Length > 0 && place.Ways.Count > 0 && SmokeIn(place) >= SmokeDrives)
                    _smoky.Add(place.Id);
            if (_smoky.Count == 0)
                return;
            var open = _blazes.Where(x => x.Open && _buildings.ContainsKey(x.Building)).ToList();
            foreach (var r in _people)
            {
                var s = r.State;
                if (r.Gone || !r.Present || s.Walking || !s.Inside || !_smoky.Contains(s.Place))
                    continue;
                if (s.Doing == "sleep" && SmokeOf(s) < SmokeWakes)
                    continue;
                var near = open.OrderBy(b => Far2(_buildings[b.Building].Door, s.To)).ThenBy(b => b.Building, StringComparer.Ordinal).FirstOrDefault();
                if (near != null)
                {
                    if (!near.Smoked.Contains(s.Person.Id))
                        near.Smoked.Add(s.Person.Id);
                    Sees(r, near, t, Math.Sqrt(Far2(_buildings[near.Building].Door, s.To)));
                }
                if (r.Next > t + Minute)
                    Queue(r, t + Minute);
            }
        }

        void Alarm(SortedDictionary<string, List<CellPart>> burning, double t)
        {
            double outdoors = OutdoorsAt(t);
            if (double.IsNaN(outdoors))
                outdoors = Mild;
            var open = _blazes.Where(x => x.Open && burning.ContainsKey(x.Building)).ToList();
            // A column of smoke over the roofs is seen far off by those out of doors.
            var plumes = new HashSet<LifeBlaze>(open.Where(x => Plume(burning[x.Building])));
            // A fire someone knows of is shouted about: the sleepers near it are woken by it (not only by the fire itself, later).
            var shouted = new HashSet<LifeBlaze>(open.Where(x => x.Seen.Count > 0));
            foreach (var r in _people.ToList())
            {
                if (r.Gone)
                    continue;
                var s = r.State;
                bool asleep = s.Doing == "sleep" && !s.Walking;
                var here = r.Present && !s.Walking ? _town.Place(s.Place) : null;
                var mine = here != null && s.Inside ? open.FirstOrDefault(x => here.Building == x.Building) : null;
                if (mine != null)
                {
                    // In the burning building, somewhere in it: as hot as the house is through (its rooms' cells on average; the
                    // smoke that would wake them first is W7's). Awake, or woken (it is filling with heat, or it has burnt a while:
                    // the noise, the smell), they get out now, burnt on the way as hot as it is; asleep and not woken, it burns them
                    // as they lie, and through, they die.
                    double hot = outdoors + Through(_buildings[mine.Building]);
                    double smoke = Math.Min(1.5, SmokeOf(s));
                    bool out_ = !asleep || hot > 40 || smoke >= SmokeWakes;
                    // Out through it, burnt and choked as hot and as thick as it is; asleep in it, a little more each look.
                    double harm = out_ ? Math.Max(0, hot - 60) / 400 + smoke * .25 : FireTurn / Minute * (Math.Max(0, hot - 40) / 250 + smoke * .06);
                    if (harm > 0)
                    {
                        _hurt.TryGetValue(s.Person.Id, out double was);
                        double now = was + harm;
                        _hurt[s.Person.Id] = now;
                        if (now >= 2)
                        {
                            mine.Dead.Add(s.Person.Id);
                            Die(r, Tongue.F($"没能从{PlaceName(here.Id)}的火里逃出来"), t);
                            continue;
                        }
                        if (now >= 1 && was < 1)
                            Burnt(r, mine, t);
                    }
                    if (out_)
                    {
                        Sees(r, mine, t, 0);
                        // Out now, whatever they knew of it before.
                        if (r.Present && !s.Walking && r.Next > t + Minute)
                            Queue(r, t + Minute);
                    }
                    continue;
                }
                var at = s.Where(t);
                foreach (var blaze in open)
                {
                    double far = double.PositiveInfinity;
                    foreach (var p in burning[blaze.Building])
                        far = Math.Min(far, (p.Mx - at[0]) * (p.Mx - at[0]) + (p.My - at[1]) * (p.My - at[1]) + (p.Mz - at[2]) * (p.Mz - at[2]));
                    far = Math.Sqrt(far);
                    if (!asleep && (far <= (s.Inside ? 25 : 60) || !s.Inside && far <= PlumeReach && plumes.Contains(blaze))
                        || asleep && (far <= 20 && t - blaze.Began >= 10 * Minute || far <= ShoutReach && shouted.Contains(blaze)))
                        Sees(r, blaze, t, far);
                }
            }
            PlayerAlarm(open, plumes, shouted, burning, t);
            if (_creatures.Count > 0)
                CreaturesAlarm(open, t);
        }

        // Someone knows of a fire (once): they have heard it; whether they come with water is the rules' (their own house or their work,
        // someone they are close to, a neighbour close by who would; not someone they cannot stand, not the ill); inside it, they get
        // out whether or not.
        void Sees(Resident r, LifeBlaze blaze, double t, double far)
        {
            string id = r.State.Person.Id;
            if (blaze.Seen.Contains(id))
                return;
            blaze.Seen.Add(id);
            var news = _news.FirstOrDefault(n => n.Id == blaze.News);
            if (news != null)
                Hear(r, news, "", true, t, "");
            var b = _buildings[blaze.Building];
            var theirs = _people.Where(x => !x.Gone && x != r && Of(x, b)).Select(x => x.State.Person.Id).ToList();
            bool own = Of(r, b);
            bool ill = Sick(r, t) || HurtOf(id) >= .5;
            bool spite = theirs.Count > 0 && theirs.All(o => r.State.Close(o) <= -.3);
            bool close = theirs.Any(o => r.State.Close(o) >= .3);
            bool neighbour = far <= 40 && Hash(r.Index, blaze.News, 0, 120) < .4 + .4 * r.State.Person.Trait("warm");
            bool helps = !ill && (own || !spite && (close || neighbour));
            // Not helping, and not ill: they come to watch a while, as most would (some stay at what they are about).
            if (!helps && !ill && far <= WatchReach && r.Watching.Length == 0 && Hash(r.Index, blaze.News, 1, 121) < WatchShare)
            {
                r.Watching = blaze.Building;
                r.WatchUntil = t + (20 + 25 * Hash(r.Index, blaze.News, 2, 122)) * Minute;
                blaze.Watchers.Add(id);
            }
            Remember(r, "fire", OwnerOf(b), blaze.Place, own ? -.8 : -.2, t);
            // Willing to help: with a bucket now, unless already at another fire (they stay at it, unless this one is their own house;
            // when that one is out they come to this).
            if (helps)
            {
                if (!blaze.Helpers.Contains(id))
                    blaze.Helpers.Add(id);
                if (own || r.FireDuty.Length == 0 || !_blazes.Any(x => x.Open && x.Building == r.FireDuty))
                {
                    r.FireDuty = blaze.Building;
                    r.Bucket = double.NaN;
                }
            }
            // Asleep or about something: up and about it now (out of a burning house whatever they do next).
            if (r.Present && !r.State.Walking && (r.State.Talk == null || !r.State.Talk.On(t) || own) && r.Next > t + Minute)
                Queue(r, t + Minute);
        }

        /// <summary>What someone on duty at a fire does next: to its door with a bucket, while it burns.</summary>
        Choice? FireDuty(Resident r, double t)
        {
            if (r.FireDuty.Length == 0)
                return null;
            var blaze = _blazes.FirstOrDefault(x => x.Open && x.Building == r.FireDuty);
            if (blaze == null || !_buildings.TryGetValue(r.FireDuty, out var b) || PlaceBy(b) == null)
            {
                r.FireDuty = "";
                return null;
            }
            return new Choice { Place = PlaceBy(b), Spot = FireSpot(b, r, false), Doing = "water", Why = LifeWhy.Fire, Until = t + 30 * Minute, Score = 10 };
        }

        /// <summary>What someone come to watch a fire does next: stands a little way out from its door, facing it, till it is out or they have seen enough.</summary>
        Choice? FireWatch(Resident r, double t)
        {
            if (r.Watching.Length == 0)
                return null;
            var blaze = _blazes.FirstOrDefault(x => x.Open && x.Building == r.Watching);
            if (blaze == null || t >= r.WatchUntil || Sick(r, t) || !_buildings.TryGetValue(r.Watching, out var b) || PlaceBy(b) == null)
            {
                r.Watching = "";
                return null;
            }
            return new Choice { Place = PlaceBy(b), Spot = FireSpot(b, r, true), Doing = "watch", Why = LifeWhy.Fire, Until = r.WatchUntil, Score = 9 };
        }

        /// <summary>Metres within which the sleepers are woken by the shouting once a fire is known of.</summary>
        double ShoutReach => _town.Rules[LifeRules.ShoutReach];
        /// <summary>Metres within which those who see a fire and do not help come to watch it, and how many of them do.</summary>
        double WatchReach => _town.Rules[LifeRules.WatchReach];
        double WatchShare => _town.Rules[LifeRules.WatchShare];

        // Where someone stands at a fire, a spot of their own (it is in no town's code): with a bucket, just out of its door, side by
        // side; watching, out in the street a few metres on, spread along it, facing the house.
        LifeSpot FireSpot(Building b, Resident r, bool watching)
        {
            double h1 = Hash(r.Index, b.Id.Length, 3, 123), h2 = Hash(r.Index, b.Id.Length, 4, 124);
            double ox = b.Outward[0], oy = b.Outward[1], sx = -oy, sy = ox;
            double out_ = watching ? 7 + 6 * h1 : 1.8, side = watching ? (h2 - .5) * 10 : (h2 - .5) * 2.4;
            var at = new[] { b.Door[0] + ox * out_ + sx * side, b.Door[1] + oy * out_ + sy * side, b.Door[2] };
            var look = b.Middle ?? b.Door;
            return new LifeSpot
            {
                Id = "fire." + b.Id + "." + r.State.Person.Id, Place = PlaceBy(b).Id, Kind = watching ? "watch" : "water", At = at,
                Face = Math.Atan2(look[1] - at[1], look[0] - at[0]) * 180 / Math.PI,
            };
        }

        /// <summary>The nearest water to a building's door (where, and how far, metres), or null (no water in the cells, no such building).</summary>
        public (double[] At, double Metres)? WaterFor(string building) =>
            _buildings != null && _buildings.TryGetValue(building ?? "", out var b) && b.WaterAt != null ? (b.WaterAt, b.Water) : ((double[], double)?)null;

        /// <summary>
        /// Where someone at a fire is about, for the picture: the door of the building (outside), the nearest water to it (null: none),
        /// the middle of its rooms, whether they carry water (else they watch); null when they are at no fire.
        /// </summary>
        public (double[] Door, double[] Water, double[] Fire, bool Bucket)? AtFire(string id)
        {
            if (!_byId.TryGetValue(id, out var r) || r.Gone)
                return null;
            var s = r.State;
            string building = s.Doing == "water" ? r.FireDuty : s.Doing == "watch" ? r.Watching : "";
            if (building.Length == 0 || _buildings == null || !_buildings.TryGetValue(building, out var b))
                return null;
            return (b.Door, b.WaterAt, b.Middle ?? b.Door, s.Doing == "water");
        }

        // Those at a fire's door with buckets throw them, each as fast as they can fetch water from the nearest (the sea, a pool) and run
        // back: on what burns within their reach, the nearest; nothing burning in reach, on what is hottest of what has not caught yet
        // (to keep it from catching). Done with when it is out.
        void Buckets(SortedDictionary<string, List<CellPart>> burning, double t)
        {
            foreach (var r in _people)
            {
                var s = r.State;
                if (r.Gone || r.FireDuty.Length == 0 || !r.Present || s.Walking || s.Doing != "water" || !_buildings.TryGetValue(r.FireDuty, out var b))
                    continue;
                var blaze = _blazes.FirstOrDefault(x => x.Open && x.Building == r.FireDuty);
                if (blaze == null)
                {
                    // Out: on to the nearest other fire they would help at, if any; else back to their day.
                    string id = s.Person.Id;
                    var next = _blazes.Where(x => x.Open && x.Helpers.Contains(id) && _buildings.ContainsKey(x.Building))
                        .OrderBy(x => Far2(_buildings[x.Building].Door, s.To)).ThenBy(x => x.Building, StringComparer.Ordinal).FirstOrDefault();
                    r.FireDuty = next?.Building ?? "";
                    r.Bucket = double.NaN;
                    if (r.Next > t + Minute)
                        Queue(r, t + Minute);
                    continue;
                }
                // The first bucket a trip after they took it up here (not after they came: they may have been here for hours).
                double trip = 2 * Math.Min(b.Water, 400) / Math.Max(.5, r.Speed) * Pace + 30;
                // A powered pump near throws the water itself: no running for it, as fast as it gives, shared.
                if (Pumped(b.Door, t, out var pump) is double litres && litres > 0)
                {
                    trip = Math.Min(trip, Math.Max(10, BucketLitres * Math.Max(1, _people.Count(x => x.FireDuty == r.FireDuty && x.Present && x.State.Doing == "water")) / litres));
                    Ran(pump, t - FireTurn, t, true, litres * MachineWorks.G * 8 / Man, "");
                }
                if (double.IsNaN(r.Bucket))
                    r.Bucket = Math.Max(r.Arrived, t - FireTurn) + trip;
                while (r.Bucket <= t)
                {
                    if (Throw(s.To, BucketLitres))
                        ++blaze.Buckets;
                    r.Bucket += trip;
                }
            }
        }

        // A bucket thrown from where someone stands: on the nearest of what burns within their reach (whoever's it is), else on the
        // hottest of what has not caught (the next house's wall across the lane: to keep the fire from it); false when there is nothing
        // to throw it on.
        bool Throw(double[] from, double litres)
        {
            if (!_cellGrid.CellAt(from[0], from[1], from[2] + .5, out int cx, out int cy, out int cz))
                return false;
            int reach = (int)Math.Ceiling(Reach / _cellGrid.Size), up = (int)Math.Ceiling(ReachUp / _cellGrid.Size);
            CellPart best = null;
            double bestScore = double.PositiveInfinity;
            var seen = new HashSet<int>();
            for (int z = cz - 1; z <= cz + up; ++z)
                for (int y = cy - reach; y <= cy + reach; ++y)
                    for (int x = cx - reach; x <= cx + reach; ++x)
                        foreach (var p in _fire.In(x, y, z))
                        {
                            if (p.Left <= 0 || !seen.Add(p.Id))
                                continue;
                            double dx = p.Mx - from[0], dy = p.My - from[1], dz = p.Mz - from[2];
                            double far = dx * dx + dy * dy;
                            if (far > Reach * Reach || dz > ReachUp || dz < -1)
                                continue;
                            double score;
                            if (p.Burning)
                                score = far;
                            else
                            {
                                double hot = _fire.TemperatureOf(p, 0);
                                if (hot < 60 || !_cellGrid.Materials[p.Material].Burns)
                                    continue;
                                score = 1e6 - hot;
                            }
                            if (score < bestScore || score == bestScore && best != null && p.Id < best.Id)
                            {
                                bestScore = score;
                                best = p;
                            }
                        }
            if (best == null)
                return false;
            double runs = _fire.Douse(best.X, best.Y, best.Z, litres);
            RunsOff(best, runs);
            return true;
        }

        // What of a bucket runs down off what it was thrown on: out of doors (on a wall's outer face, a roof, a woodpile in the yard)
        // down to the ground at its foot, standing there and running off as rain does (CellWater.Pour); indoors it stays on the floor.
        void RunsOff(CellPart part, double litres)
        {
            if (_water == null || litres <= 0)
                return;
            int x, y;
            if (_cellGrid.SkyOver(part.X, part.Y, part.Z))
            {
                x = part.X;
                y = part.Y;
            }
            else if (part.Across && _cellGrid.SkyOver(part.X2, part.Y2, part.Z2))
            {
                x = part.X2;
                y = part.Y2;
            }
            else
                return;
            _water.Pour(x, y, litres / (_cellGrid.Size * _cellGrid.Size));
        }

        // Kilograms of a building burnt up to now.
        double BurntOf(Building b)
        {
            double burnt = 0;
            foreach (int id in b.Parts)
            {
                var now = _fire.Part(id);
                var was = _cut.Parts[id];
                burnt += now.Material == was.Material ? was.Kilograms * (1 - now.Left) : Math.Max(0, was.Kilograms - now.Kilograms * now.Left);
            }
            return burnt;
        }

        /// <summary>The share of a building burnt up to now, its fire still going or over.</summary>
        public double BurntShare(string building) => _fire != null && building != null && _buildings.TryGetValue(building, out var b) && b.Kilograms > 0 ? Math.Min(1, BurntOf(b) / b.Kilograms) : 0;

        // Out: what came of it. How much burnt, how much of its ceilings is open; the goods kept in it lost as much; not fit to live in
        // when a quarter of its ceilings is open or two fifths of it burnt: its household stays with someone close, or at the tavern,
        // till it is repaired; the town hears; those it was theirs to lose have something to make of it.
        void EndBlaze(LifeBlaze blaze, double t)
        {
            blaze.Ended = t;
            Comes("fireout", () => new JObject { ["building"] = blaze.Building, ["place"] = blaze.Place, ["burnt"] = Math.Round(blaze.Share, 2) });
            var b = _buildings[blaze.Building];
            double burnt = BurntOf(b);
            blaze.Burnt = burnt;
            blaze.Share = b.Kilograms > 0 ? Math.Min(1, burnt / b.Kilograms) : 0;
            blaze.Opened = b.Ceilings.Count == 0 ? 0 : b.Ceilings.Count(c => _heat.OpenOf(c.X, c.Y, c.Z, CellFace.Up, out _) >= .5) / (double)b.Ceilings.Count;
            blaze.Unlivable = blaze.Opened >= .25 || blaze.Share >= .4;
            _damaged.TryGetValue(b.Id, out double before);
            if (blaze.Share >= .05 && b.Places.Count > 0)
                _damaged[b.Id] = Math.Min(1, before + blaze.Share);
            // The goods kept in it: a home's larder, the stock of who keeps shop there.
            double lost = Math.Min(1, blaze.Share * 1.5);
            foreach (var place in b.Places)
            {
                if (_larders.TryGetValue(place.Id, out var larder))
                    foreach (string goods in larder.Keys.ToList())
                    {
                        blaze.GoodsLost += larder[goods] * lost;
                        larder[goods] *= 1 - lost;
                    }
                if (place.Keeper.Length > 0 && _byId.TryGetValue(place.Keeper, out var keeper) && keeper.State.Person.Work == place.Id)
                    foreach (string goods in keeper.State.Stock.Keys.ToList())
                    {
                        blaze.GoodsLost += keeper.State.Stock[goods] * lost;
                        keeper.State.Stock[goods] *= 1 - lost;
                    }
            }
            if (blaze.GoodsLost > 0 && Trading)
                TradeChanged();
            var place0 = PlaceBy(b);
            string name = NameOf(b);
            string owner = OwnerOf(b);
            string what = blaze.Unlivable ? b.Places.Count > 0 ? Tongue.S("烧得住不了人了") : Tongue.S("烧得不成样子了") : blaze.Share >= .1 ? Tongue.S("烧坏了一些") : Tongue.S("火扑灭了，没烧着多少");
            if (blaze.Unlivable && b.Places.Count > 0)
            {
                _unlivable[b.Id] = true;
                Lodge(b, t);
            }
            Announce("fire", owner, Tongue.F($"{name}的火灭了，{what}{(blaze.Helpers.Count > 0 ? Tongue.F($"，{blaze.Helpers.Count}个人提水救的火") : "")}。"), place0?.Id ?? "", t, .8);
            foreach (var r in _people.Where(x => !x.Gone && Of(x, b)).ToList())
            {
                r.State.Mood = Math.Max(-1, r.State.Mood - (blaze.Unlivable ? .6 : .3 * blaze.Share));
                React(r.State.Person.Id, Tongue.F($"你家（{name}）着的火灭了，{what}{(blaze.GoodsLost > .5 ? Tongue.F($"，里头的货烧掉了{blaze.GoodsLost.ToString("0")}件") : "")}{(blaze.Share >= .05 ? Tongue.F($"，修好要 {RepairCost(blaze.Share).ToString("0")} 文") : "")}。"), blaze.Who, place0?.Id ?? "", t);
            }
            foreach (string id in blaze.Helpers)
                if (_byId.TryGetValue(id, out var h) && !h.Gone)
                    foreach (string o in _people.Where(x => !x.Gone && Of(x, b)).Select(x => x.State.Person.Id).ToList())
                        if (o != id && _byId.TryGetValue(o, out var theirs))
                            Nudge(theirs, id, .1, Tongue.S("救过火"));
        }

        /// <summary>What repairing a building costs (coins): its materials, for how much of it burnt.</summary>
        public static double RepairCost(double share) => Math.Max(8, Math.Round(BuildCost * 1.5 * Math.Min(1, share)));

        // A household whose house burnt stays somewhere: with someone they are close to whose house stands, else at the tavern, else at
        // the church, else wherever they are.
        void Lodge(Building b, double t)
        {
            var homes = new HashSet<string>(b.Places.Select(p => p.Id), StringComparer.Ordinal);
            // Theirs, and those who were staying in it after their own burnt: somewhere else.
            foreach (var r in _people.Where(x => !x.Gone && (homes.Contains(x.State.Person.Home) || _lodging.TryGetValue(x.State.Person.Id, out string lodged) && homes.Contains(lodged))))
            {
                var s = r.State;
                string at = s.Bonds.Where(kv => kv.Value.Close >= .3 && _byId.TryGetValue(kv.Key, out var o) && !o.Gone && o.State.Person.Home.Length > 0
                                                && !homes.Contains(o.State.Person.Home) && !Unlivable(_town.Place(o.State.Person.Home)?.Building ?? "") && !_lodging.ContainsKey(kv.Key)
                                                && !OnFire(_town.Place(o.State.Person.Home)))
                    .OrderByDescending(kv => kv.Value.Close).ThenBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => _byId[kv.Key].State.Person.Home).FirstOrDefault()
                    ?? _town.Places.Where(p => (p.Kind == "tavern" || p.Kind == "church") && !Unlivable(p.Building) && !OnFire(p)).OrderBy(p => p.Kind == "tavern" ? 0 : 1)
                        .Select(p => p.Id).FirstOrDefault() ?? "";
                if (at.Length > 0)
                {
                    _lodging[s.Person.Id] = at;
                    Remember(r, "lodging", "", at, -.2, t);
                }
                else
                    _lodging.Remove(s.Person.Id);
            }
        }

        // Nobody chooses to go into a building on fire (but with a bucket, to its door), nor to live, work or buy in one burnt past
        // living in (but to repair it): somewhere else, or where they are, or anywhere open that stands.
        void AwayFromFire(Resident r, List<Choice> options, double t)
        {
            if (_fire == null || _blazes.Count == 0)
                return;
            bool Gone(LifePlace place) => OnFire(place) || place != null && (Unlivable(place.Building) || _smoky.Contains(place.Id));
            options.RemoveAll(o => Gone(o.Place) && o.Why != LifeWhy.Mend);
            if (options.Count > 0)
                return;
            var p = r.State.Person;
            var refuge = new[] { _town.Place(HomeOf(p)), _town.Place(r.State.Place) }.Concat(_town.Places.Where(Social))
                .FirstOrDefault(pl => pl != null && !Gone(pl));
            if (refuge != null)
                options.Add(new Choice { Place = refuge, Doing = "rest", Why = LifeWhy.Fire, Until = t + 30 * Minute, Score = 1 });
        }

        /// <summary>Where someone's home is now: where they stay while theirs is not fit to live in.</summary>
        string HomeOf(LifePerson p) => _lodging.TryGetValue(p.Id, out string at) && _town.Place(at) != null ? at : p.Home;

        // Hurt in a fire: ill for some days, and the town hears.
        void Burnt(Resident r, LifeBlaze blaze, double t)
        {
            string id = r.State.Person.Id;
            blaze.Hurt.Add(id);
            _sickUntil[id] = Math.Max(_sickUntil.TryGetValue(id, out double until) ? until : 0, t + 4 * Day);
            r.State.Mood = Math.Max(-1, r.State.Mood - .4);
            if (Aging)
                r.State.Health = Math.Max(.05, r.State.Health - .3);
            Comes("ill", () => new JObject { ["who"] = id });
            Announce("fire", id, Tongue.F($"{Name(id)}在火里烧伤了，得躺几天。"), blaze.Place, t, .7);
        }

        /// <summary>
        /// Someone dies (Docs/WorldPhysics_Plan_20261210.md 7.5 “人会死”): no longer in the town; what they had goes to someone of their
        /// household; the town hears, those close to them take it hard. Their mind thinks no more; others remember them.
        /// </summary>
        void Die(Resident r, string why, double t)
        {
            var s = r.State;
            string id = s.Person.Id, place = s.Place;
            WrongsLeft(r, true, t);
            if (Aging)
                LeavesBehind(r, t);
            var heir = Aging ? null : _people.FirstOrDefault(x => !x.Gone && x != r && s.Person.Home.Length > 0 && x.State.Person.Home == s.Person.Home);
            if (heir != null)
            {
                heir.State.Money += s.Money;
                foreach (var kv in s.Stock)
                    Add(heir.State.Stock, kv.Key, kv.Value);
            }
            _died.Add((t, id, why));
            Comes("died", () => new JObject { ["who"] = id, ["name"] = s.Person.Name, ["home"] = s.Person.Home, ["place"] = place, ["why"] = why });
            _dead[id] = s.Person.Name;
            _hurt.Remove(id);
            // What they were to react to (asked of the minds when the world next stops) is not asked of the dead.
            _reactions.RemoveAll(x => x.Who == id);
            var mourners = _people.Where(x => !x.Gone && x != r && (x.State.Close(id) >= .4 || Aging && Blood(id, x.State.Person.Id))).ToList();
            if (s.Ill != null)
                _ills = Math.Max(0, _ills - 1);
            _sickUntil.Remove(id);
            if (Aging)
            {
                Buries(r, mourners.Where(x => x.State.Stage >= LifeAges.HalfGrown && !Sick(x, t)).ToList(), t);
                Chronicled("died", id, "", Tongue.F($"{Name(id)}{why}，人没了。"), t);
            }
            Leave(id);
            Announce("death", "", Tongue.F($"{Name(id)}{why}，人没了。"), place, t, 1);
            foreach (var x in mourners)
            {
                x.State.Mood = Math.Max(-1, x.State.Mood - .6);
                Remember(x, "death", id, place, -.9, t);
                React(x.State.Person.Id, Tongue.F($"{Name(id)}{why}，人没了。"), id, place, t);
            }
        }

        // ── repair (as a house goes up: the materials, the days of work, hands hired) ──

        // Once a day, whoever a damaged building is: repaired as it was when they can pay for the materials (Docs/WorldPhysics_Plan_20261210.md
        // 12.9); not before the fire in it is out.
        void MaybeRepair(Resident r, double t)
        {
            // (A world that lives a while without its cells knows no buildings; whoever it is waits till it has them again.)
            if (_damaged.Count == 0 || _buildings == null)
                return;
            foreach (var pair in _damaged.ToList())
            {
                if (!_buildings.TryGetValue(pair.Key, out var b) || OwnerOf(b) != r.State.Person.Id || PlaceOf(b) == null)
                    continue;
                if (_blazes.Any(x => x.Open && x.Building == b.Id) || _sites.Any(x => !x.Finished && x.Repair == b.Id))
                    continue;
                double cost = RepairCost(pair.Value);
                if (r.State.Money < cost)
                    continue;
                r.State.Money -= cost;
                var place = PlaceOf(b);
                _sites.Add(new LifeSite { Plot = "", Owner = r.State.Person.Id, What = Tongue.F($"修烧坏的{PlaceName(place.Id)}"), Place = place.Id, Stage = 1, Began = t, Repair = b.Id, Scale = Math.Max(.1, pair.Value) });
                Spread("build", r.State.Person.Id, Tongue.F($"{Name(r.State.Person.Id)}买了料，动手修烧坏的{PlaceName(place.Id)}了。"), place.Id, t, .6);
            }
        }

        /// <summary>A building repaired: its parts as cut again, its ceilings and walls shut, its household back in.</summary>
        void Repaired(LifeSite site, double t)
        {
            if (_buildings == null || !_buildings.TryGetValue(site.Repair, out var b))
                return;
            // Its parts as cut again, between two minutes of the fire (it may be being worked out now).
            if (_fire != null)
            {
                _fireDeeds.Add(new LifeFireDeed { Time = t, Building = b.Id, Mend = true });
                FireAt(t);
            }
            // Doors set again as the hour has them (a burnt one was open).
            foreach (var door in _doors.Where(d => b.Places.Contains(d.Place)))
                door.Shut = null;
            _damaged.Remove(b.Id);
            _unlivable.Remove(b.Id);
            var homes = new HashSet<string>(b.Places.Select(p => p.Id), StringComparer.Ordinal);
            foreach (var r in _people.Where(x => !x.Gone && homes.Contains(x.State.Person.Home)))
                _lodging.Remove(r.State.Person.Id);
            Spread("build", site.Owner, Tongue.F($"{PlaceName(site.Place)}修好了，{Name(site.Owner)}家搬回去了。"), site.Place, t, .6);
        }

        // Free in the day and their house being repaired: they go and work at it. A house going up by the rules (nobody has a mind to plan
        // the day): its owner and their household, and whoever is close to them.
        void Mend(Resident r, double t, List<Choice> options, bool free, bool work, bool awake)
        {
            if (!free && !work || !awake || _sites.Count == 0)
                return;
            // By the rules, every other day of work goes to a house of their own (whoever keeps a shop keeps it open).
            bool off = work && RulesDecide && DayOf(t) % 2 == r.Index % 2 && Kept(r.State.Person.Id) == null;
            if (!free && !off)
                return;
            double hour = HourOf(t);
            if (hour < 8 || hour >= 17 || WeatherAt(t).Wet)
                return;
            var p = r.State.Person;
            var site = _sites.FirstOrDefault(x => !x.Finished && x.Repair.Length > 0 && _buildings != null && _buildings.TryGetValue(x.Repair, out var b) && Of(r, b))
                ?? (RulesDecide && AdultNow(r) ? _sites.FirstOrDefault(x => !x.Finished && x.Repair.Length == 0 && (x.Owner == p.Id || r.State.Spouse == x.Owner || r.State.Close(x.Owner) >= .6)) : null);
            if (site == null || _town.Place(site.Place) is not LifePlace place || off && site.Owner != p.Id && r.State.Spouse != site.Owner)
                return;
            options.Add(new Choice { Place = place, Doing = "work", Why = LifeWhy.Mend, Until = t + 2 * Hour, Score = (off ? 1.3 : site.Repair.Length > 0 || site.Owner == p.Id ? 1.05 : .9) - Far(r.State.To, place) });
        }

        // Hurt mends slowly (a day and more for a burn that laid them up).
        void Mending(Resident r, double hours)
        {
            string id = r.State.Person.Id;
            if (!_hurt.TryGetValue(id, out double h))
                return;
            h -= hours / 48;
            if (h <= 0)
                _hurt.Remove(id);
            else
                _hurt[id] = h;
        }
    }

    /// <summary>
    /// The fires in a town, in words (the town log's, LifeTool's fire.txt and its comparison of two worlds): each one, when, how it
    /// began, where it came from, how long it burnt, who came with water and how many buckets, how much burnt, whether the house can be
    /// lived in, the goods lost, who was hurt or died; then where the households burnt out stay and how the repairs went.
    /// </summary>
    public static class LifeFireLog
    {
        public static string Write(LifeWorld world)
        {
            var text = new System.Text.StringBuilder();
            if (world.Blazes.Count == 0)
                return "没有着过火。\n";
            string Place(LifeBlaze b) => world.FireName(b.Building);
            foreach (var b in world.Blazes)
            {
                string how = b.How == "god" ? "（上帝放的火）" : b.How == "deed" ? "（" + world.Name(b.Who) + "点的）"
                    : b.How == "caught" ? "（" + (world.Blazes.FirstOrDefault(x => x.Building == b.From) is LifeBlaze from ? Place(from) : b.From) + "烧过来的）" : "（自己着的）";
                text.Append("第 ").Append(LifeWorld.DayOf(b.Began) + 1).Append(" 天 ").Append(LifeLog.Clock(b.Began)).Append(' ').Append(Place(b)).Append("着火").Append(how);
                if (b.Open)
                    text.Append("，还在烧");
                else
                    text.Append("，烧了 ").Append(((b.Ended - b.Began) / LifeWorld.Minute).ToString("0")).Append(" 分钟灭了");
                text.Append("；看见的 ").Append(b.Seen.Count).Append(" 人，提水的 ").Append(b.Helpers.Count).Append(" 人（").Append(string.Join("、", b.Helpers.Take(12).Select(world.Name)))
                    .Append(b.Helpers.Count > 12 ? "……" : "").Append("），泼了 ").Append(b.Buckets).Append(" 桶")
                    .Append(b.Watchers.Count > 0 ? "，围着看的 " + b.Watchers.Count + " 人" : "")
                    .Append(b.Smoked.Count > 0 ? "，被烟熏出屋的 " + b.Smoked.Count + " 人（" + string.Join("、", b.Smoked.Take(8).Select(world.Name)) + (b.Smoked.Count > 8 ? "……" : "") + "）" : "")
                    .Append(world.WaterFor(b.Building) is var water && water.HasValue ? "（水在 " + water.Value.Metres.ToString("0") + " 米外，" + water.Value.At[0].ToString("0.0") + "," + water.Value.At[1].ToString("0.0") + "）" : "");
                if (!b.Open)
                {
                    text.Append("；烧掉 ").Append((b.Share * 100).ToString("0")).Append("%（").Append((b.Burnt / 1000).ToString("0.0")).Append(" 吨），顶上开了 ").Append((b.Opened * 100).ToString("0")).Append('%')
                        .Append(b.Unlivable ? "，住不了人了" : "，还能住");
                    if (b.GoodsLost > .5)
                        text.Append("，货烧掉 ").Append(b.GoodsLost.ToString("0")).Append(" 件");
                }
                if (b.Hurt.Count > 0)
                    text.Append("；烧伤：").Append(string.Join("、", b.Hurt.Select(world.Name)));
                if (b.Dead.Count > 0)
                    text.Append("；死了：").Append(string.Join("、", b.Dead.Select(world.Name)));
                text.Append("。\n");
            }
            var lodging = world.People.Select(p => (p, at: world.LodgingOf(p.Person.Id))).Where(x => x.at.Length > 0).ToList();
            if (lodging.Count > 0)
                text.Append("房子住不了的人现在住在：").Append(string.Join("；", lodging.GroupBy(x => x.at).Select(g => world.PlaceName(g.Key) + "（" + string.Join("、", g.Select(x => x.p.Person.Name)) + "）"))).Append("。\n");
            foreach (var site in world.Sites.Where(s => s.Repair.Length > 0))
                text.Append(world.Name(site.Owner)).Append("从第 ").Append(LifeWorld.DayOf(site.Began) + 1).Append(" 天起修").Append(world.PlaceName(site.Place))
                    .Append(site.Finished ? "，修好了" : "，修到" + LifeWorld.SiteStages[Math.Min(LifeWorld.SiteStages.Count - 1, site.Stage)]).Append("。\n");
            foreach (var (time, who, why) in world.Died)
                text.Append("第 ").Append(LifeWorld.DayOf(time) + 1).Append(" 天 ").Append(LifeLog.Clock(time)).Append(' ').Append(world.Name(who)).Append(why).Append("。\n");
            return text.ToString();
        }
    }
}
