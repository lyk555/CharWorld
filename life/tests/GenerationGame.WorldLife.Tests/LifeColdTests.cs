using System.Collections.Generic;
using System.Linq;
using GenerationGame.WorldCells;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>The world's physics on the ledger (Docs/WorldPhysics_Plan_20261210.md 7.5, 7.6, W5): hearths, the heat in the cells, the cold.</summary>
    public class LifeColdTests
    {
        // A hard winter all through (seasons of nine days, beginning in winter, -8 on the whole); two stone houses, a square in the open.
        // Hu stays home of an evening; Lin sits out on the square till late; Wan has no home and stays out on the square day and night.
        internal const string Town = @"
life.calendar{ week = 7, rest = 7, season = 9, starts = 'winter' }
life.weather{ clear = 1, warmth = { winter = -8 }, swing = 4 }
life.place{ id = 'square', name = '广场', kind = 'square', at = {22, 24, 2} }
life.place{ id = 'h1', name = '胡家', kind = 'home', at = {12, 12, 2}, inside = true, building = 'b1' }
life.place{ id = 'h2', name = '林家', kind = 'home', at = {32, 12, 2}, inside = true, building = 'b2' }
life.person{ id = 'hu', name = '老胡', code = 'people/hu', home = 'h1' }
life.habit('hu', { { from = 6, at = 'square', doing = 'chat' }, { from = 16, at = 'home', doing = 'home' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'lin', name = '林嫂', code = 'people/lin', home = 'h2' }
life.habit('lin', { { from = 7, at = 'home', doing = 'home' }, { from = 18, at = 'square', doing = 'chat' }, { from = 23, at = 'home', doing = 'sleep' } })
life.person{ id = 'wan', name = '老万', code = 'people/wan', at = {22, 25, 2} }
life.habit('wan', { { from = 0, at = 'square', doing = 'rest' } })
";

        internal static CellGrid Cells()
        {
            var grid = new CellGrid(CellMaterials.Common(), 0, 0, 0, 48, 32, 16);
            grid.GroundUnder((x, y) => 2);
            Room(grid, 10, 10, 2, 5, 5, 3);
            Room(grid, 30, 10, 2, 5, 5, 3);
            grid.Settle();
            return grid;
        }

        static void Room(CellGrid grid, int x, int y, int z, int w, int d, int h)
        {
            int stone = grid.Materials.IndexOf("stone");
            for (int k = z; k < z + h; ++k)
            {
                for (int j = y; j < y + d; ++j)
                {
                    grid.SetFace(x - 1, j, k, CellFace.East, 0, stone);
                    grid.SetFace(x + w - 1, j, k, CellFace.East, 0, stone);
                }
                for (int i = x; i < x + w; ++i)
                {
                    grid.SetFace(i, y - 1, k, CellFace.North, 0, stone);
                    grid.SetFace(i, y + d - 1, k, CellFace.North, 0, stone);
                }
            }
            for (int i = x; i < x + w; ++i)
                for (int j = y; j < y + d; ++j)
                    grid.SetFace(i, j, z + h - 1, CellFace.Up, 0, stone);
        }

        internal static readonly List<LifeHearth> Hearths = new List<LifeHearth>
        {
            new LifeHearth { Building = "b1", X = 10.5, Y = 13.5, Z = 2.1 },
            new LifeHearth { Building = "b2", X = 30.5, Y = 13.5, Z = 2.1 },
        };

        static LifeWorld World(bool cells)
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            if (cells)
                world.UseCells(Cells(), Hearths);
            return world;
        }

        internal static LifeState Who(LifeWorld world, string id) => world.People.Single(p => p.Person.Id == id);

        [Test]
        public void AHearthsSmokeComesOutOverItsRoof()
        {
            var grid = Cells();
            Assert.That(grid.CellAt(10.5, 13.5, 2.3, out int x, out int y, out int z), Is.True);
            Assert.That(LifeWorld.ChimneyTop(grid, x, y, z, out int tx, out int ty, out int tz), Is.True);
            Assert.That((tx, ty, tz), Is.EqualTo((10, 13, 5)), "straight up, the first cell over the roof (rooms 2..4 high)");
        }

        [Test]
        public void WithoutCellsNoOneIsCold()
        {
            var world = World(cells: false);
            Assert.That(world.OutdoorsAt(LifeWorld.Day + 2 * LifeWorld.Hour), Is.LessThan(0), "it is winter: cold out");
            world.Advance(2 * LifeWorld.Day);
            Assert.That(world.People.All(p => p.Cold == 0), Is.True);
            Assert.That(world.ChilledIll, Is.Empty);
        }

        [Test]
        public void ItIsColdBeforeDawnAndWarmerInTheAfternoon()
        {
            var world = World(cells: false);
            double dawn = world.OutdoorsAt(LifeWorld.Day + 4 * LifeWorld.Hour), afternoon = world.OutdoorsAt(LifeWorld.Day + 15 * LifeWorld.Hour);
            TestContext.Out.WriteLine($"winter: {dawn:0.0} before dawn, {afternoon:0.0} in the afternoon");
            Assert.That(afternoon, Is.GreaterThan(dawn + 5));
        }

        [Test]
        public void TheHalfHourStepsKeepUpWithTheHeatWorkedOutSecondBySecond()
        {
            // A stone house by a hearth lit when he comes home, and let die down at night: the world's long steps back (half an hour,
            // a few rounds) against many short steps forward (the heat as it goes). Going round too few times, or so as to make heat
            // out of nothing, the room warmed over hours, or ran away.
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            var fast = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            fast.UseCells(Cells(), Hearths);
            var exact = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            exact.UseCells(Cells(), Hearths, new GenerationGame.WorldCells.CellHeatOptions { Explicit = true });
            string line = "";
            foreach (int h in new[] { 18, 19, 21, 23, 26 })
            {
                // A half-hour step's heat is taken a minute after its end (LifeWorld.QuietLag).
                double t = LifeWorld.Day + h * LifeWorld.Hour + LifeWorld.QuietLag;
                fast.Advance(t);
                exact.Advance(t);
                double a = fast.TemperatureOf(Who(fast, "hu"), t), b = exact.TemperatureOf(Who(exact, "hu"), t);
                line += $"  {h % 24}:00 {a:0.0} / {b:0.0}";
                Assert.That(a, Is.EqualTo(b).Within(1.5), $"at {h % 24}:00");
            }
            TestContext.Out.WriteLine("老胡's home, half-hour steps / second by second:" + line + $"; the heat {fast.HeatSeconds:0.00} s / {exact.HeatSeconds:0.00} s");
        }

        [Test]
        public void AHearthWarmsTheHomeOfAnEveningAndWhoSitsOutGetsCold()
        {
            var world = World(cells: true);
            double evening = LifeWorld.Day + 21 * LifeWorld.Hour;
            world.Advance(evening);
            var hu = Who(world, "hu");
            var lin = Who(world, "lin");
            double atHome = world.TemperatureOf(hu, evening), outdoors = world.OutdoorsAt(evening);
            TestContext.Out.WriteLine($"21:00: outdoors {outdoors:0.0}, 老胡 at {hu.Place} {atHome:0.0} (cold {hu.Cold:0.00}), 林嫂 at {lin.Place} (cold {lin.Cold:0.00}); hearths {world.Hearths}");
            Assert.That(hu.Place, Is.EqualTo("h1"));
            Assert.That(atHome, Is.GreaterThan(outdoors + 8), "the hearth has been going since he came home");
            Assert.That(hu.Cold, Is.LessThan(.2));
            Assert.That(world.Hearths.Burning, Is.GreaterThanOrEqualTo(1));
        }

        [Test]
        public void TheColdGoHomeToGetWarm()
        {
            var world = World(cells: true);
            var seen = new List<LifeEvent>();
            world.Happened += e => seen.Add(e);
            world.Advance(LifeWorld.Day + 23 * LifeWorld.Hour);
            var warming = seen.Where(e => e.Why == LifeWhy.Cold).ToList();
            foreach (var e in warming.Take(5))
                TestContext.Out.WriteLine($"{LifeLog.Clock(e.Time)} {e.Person} {e.Kind} {e.Place} ({e.Doing})");
            Assert.That(warming.Any(e => e.Person == "lin" && e.Place == "h2"), Is.True, "林嫂 leaves the square for her own hearth before her time");
        }

        [Test]
        public void ChilledThroughAllNightTheHomelessFallIll()
        {
            var world = World(cells: true);
            world.Advance(2 * LifeWorld.Day);
            TestContext.Out.WriteLine(string.Join(", ", world.ChilledIll.Select(c => $"{c.Who} {LifeLog.Clock(c.Time)} on day {LifeWorld.DayOf(c.Time) + 1}")));
            Assert.That(world.ChilledIll.Select(c => c.Who), Does.Contain("wan"));
            Assert.That(world.ChilledIll.Select(c => c.Who), Does.Not.Contain("hu"), "who sleeps by a banked hearth is not");
        }

        [Test]
        public void HowTheLedgerIsAdvancedChangesNothing()
        {
            var once = World(cells: true);
            once.Advance(2 * LifeWorld.Day);
            var hourly = World(cells: true);
            for (int h = 1; h <= 48; ++h)
                hourly.Advance(h * LifeWorld.Hour);
            foreach (string id in new[] { "hu", "lin", "wan" })
                Assert.That(Who(hourly, id).Cold, Is.EqualTo(Who(once, id).Cold), id);
            Assert.That(hourly.CellHeat.ExcessAt(12, 12, 3), Is.EqualTo(once.CellHeat.ExcessAt(12, 12, 3)));
        }
    

        // Firewood: Hu's home has none at the start, Lin's has a few bundles; Mu keeps a woodshed by the square and sells it.
        const string Wood = Town + @"
life.place{ id = 'shed', name = '柴棚', kind = 'shop', at = {22, 20, 2}, open = {7, 18}, keeper = 'mu' }
life.person{ id = 'mu', name = '老木', code = 'people/mu', at = {22, 20, 2}, work = 'shed', money = 5 }
life.habit('mu', { { from = 7, at = 'work', doing = 'work' }, { from = 18, at = 'work', doing = 'rest' } })
life.goods{ id = 'wood', name = '柴', price = .5, fuel = true }
life.goods{ id = 'bread', name = '面包', price = 1, food = true }
life.trade{ who = 'mu', sells = { 'wood' }, keep = { wood = 100 } }
life.larder('h1', { bread = 6 })
life.larder('h2', { bread = 6, wood = 3 })
";

        static LifeWorld WoodWorld()
        {
            var town = LifeCode.Evaluate(Wood, out string error);
            Assert.That(error, Is.Empty);
            var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            world.UseCells(Cells(), Hearths);
            return world;
        }

        [Test]
        public void AHearthBurnsWoodAndWithoutWoodItDoesNotBurn()
        {
            var world = WoodWorld();
            Assert.That(world.FuelGoods, Is.EqualTo("wood"));
            double before = world.WoodAt("h2");
            // Five in the morning of a hard winter: both asleep at home, each fire banked for the night; Hu has no wood.
            world.Advance(5 * LifeWorld.Hour);
            TestContext.Out.WriteLine($"5:00: Lin's wood {before:0.0} -> {world.WoodAt("h2"):0.00}; without wood {world.WithoutWood}; hearths {world.Hearths}");
            Assert.That(world.WoodAt("h2"), Is.LessThan(before), "Lin's fire burns her wood");
            Assert.That(world.WithoutWood, Is.GreaterThanOrEqualTo(1), "Hu's hearth would burn, and has nothing to burn");
        }

        [Test]
        public void WithLittleWoodLeftTheyGoAndBuySome()
        {
            var world = WoodWorld();
            var seen = new List<LifeEvent>();
            world.Happened += e => seen.Add(e);
            double sellerHad = world.Stock("mu")["wood"];
            world.Advance(LifeWorld.Day);
            var trips = seen.Where(e => e.Why == LifeWhy.Fuel && e.Kind == LifeEvent.Kinds.Go).Select(e => $"{LifeLog.Clock(e.Time)} {e.Person}").ToList();
            TestContext.Out.WriteLine($"trips for wood: {string.Join(", ", trips)}; homes now: 胡 {world.WoodAt("h1"):0.0}, 林 {world.WoodAt("h2"):0.0}; 老木 {sellerHad:0} -> {world.Stock("mu")["wood"]:0}");
            Assert.That(trips.Any(t => t.EndsWith("hu")), Is.True, "Hu, with none at home, goes to buy");
            Assert.That(world.Stock("mu")["wood"], Is.LessThan(sellerHad), "and the woodshed sells");
            Assert.That(seen.Any(e => e.Kind == LifeEvent.Kinds.Talk && e.Talk?.Kind == "trade" && e.Talk.Detail.StartsWith("wood:")), Is.True);
        }
    }
}
