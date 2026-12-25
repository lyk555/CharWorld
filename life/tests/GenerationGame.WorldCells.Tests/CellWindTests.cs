using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.WorldCells;
using NUnit.Framework;

namespace GenerationGame.WorldCells.Tests
{
    /// <summary>
    /// The wind in a town's cells (Docs/WorldPhysics_Plan_20261210.md 7.3, W8): the first step's shelter looking upwind, and the flow
    /// worked out round what is built (the second step): slower before a house, faster over and beside it, still behind; along a lane;
    /// through a house between two open doors and not with one; a door opened in one world worked out round it alone, much as the
    /// whole town worked out with it open; the same to the last bit for the same faces and way.
    /// </summary>
    public class CellWindTests
    {
        const int Floor = 1;

        static CellGrid Land(int nx, int ny, int nz = 16)
        {
            var grid = new CellGrid(CellMaterials.Common(), 0, 0, 0, nx, ny, nz);
            grid.GroundUnder((px, py) => Floor);
            return grid;
        }

        // A block of stone over [x0, x1) × [y0, y1), so many cells high.
        static void Block(CellGrid grid, int x0, int y0, int x1, int y1, int high)
        {
            int stone = grid.Materials.IndexOf("stone");
            for (int x = x0; x < x1; ++x)
                for (int y = y0; y < y1; ++y)
                    for (int z = Floor; z < Floor + high; ++z)
                        grid.SetFill(x, y, z, stone);
        }

        // A house of stone walls on the faces round [x, x + w) × [y, y + d) × [Floor, Floor + 3), roofed; a doorway two high in the
        // middle of the west wall and of the east wall, left open in the grid (returned: the faces of each).
        static (List<(int, int, int, CellFace)> West, List<(int, int, int, CellFace)> East) House(CellGrid grid, int x, int y, int w, int d)
        {
            int stone = grid.Materials.IndexOf("stone");
            int door = y + d / 2;
            var west = new List<(int, int, int, CellFace)>();
            var east = new List<(int, int, int, CellFace)>();
            for (int k = Floor; k < Floor + 3; ++k)
            {
                for (int j = y; j < y + d; ++j)
                {
                    if (j == door && k < Floor + 2)
                    {
                        west.Add((x - 1, j, k, CellFace.East));
                        east.Add((x + w - 1, j, k, CellFace.East));
                        continue;
                    }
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
                    grid.SetFace(i, j, Floor + 2, CellFace.Up, 0, stone);
            return (west, east);
        }

        static (double X, double Y, double Z, double Speed) At(CellWind wind, int x, int y, int z)
        {
            wind.Flow(x, y, z, out double fx, out double fy, out double fz);
            return (fx, fy, fz, Math.Sqrt(fx * fx + fy * fy + fz * fz));
        }

        static string Say((double X, double Y, double Z, double Speed) f) => $"{f.Speed:0.00} ({f.X:0.00}, {f.Y:0.00}, {f.Z:0.00})";

        [Test]
        public void TheFirstStepIsTheShelterLookingUpwind()
        {
            var grid = Land(40, 10, 12);
            // A wall five metres high across x 10, the ground a cell up.
            for (int y = 0; y < 10; ++y)
                for (int z = Floor; z < Floor + 5; ++z)
                    grid.SetFace(10, y, z, CellFace.East, 0, grid.Materials.IndexOf("stone"));
            for (int y = 0; y < 10; ++y)
                grid.SetFace(10, y, Floor + 4, CellFace.Up, 0, grid.Materials.IndexOf("stone"));
            grid.Settle();
            var wind = new CellWind(grid);
            wind.Set(1, 0, 6);
            double upwind = wind.Shelter(5, 5, Floor), close = wind.Shelter(13, 5, Floor), far = wind.Shelter(32, 5, Floor), high = wind.Shelter(13, 5, Floor + 8);
            TestContext.Out.WriteLine($"shelter: upwind {upwind:0.00}, three metres behind {close:0.00}, twenty-two behind {far:0.00}, over it {high:0.00}");
            Assert.That(upwind, Is.EqualTo(1));
            Assert.That(close, Is.LessThan(.1), "in its lee");
            Assert.That(far, Is.GreaterThan(.5).And.LessThan(1), "further off, most of it back");
            Assert.That(high, Is.EqualTo(1), "over the wall's top");
            wind.Set(-1, 0, 6);
            Assert.That(wind.Shelter(13, 5, Floor), Is.EqualTo(1), "the other way, that side is in the open");
        }

        [Test]
        public void TheFlowGoesRoundAHouse_SlowerBeforeIt_FasterOverAndBesideIt_StillBehindIt()
        {
            var grid = Land(70, 44);
            Block(grid, 25, 16, 31, 28, 6);
            grid.Settle();
            var wind = new CellWind(grid);
            wind.Set(1, 0, 6);
            var far = At(wind, 4, 22, Floor + 1);
            var before = At(wind, 23, 22, Floor + 1);
            var over = At(wind, 28, 22, Floor + 7);
            var beside = At(wind, 28, 14, Floor + 1);
            var corner = At(wind, 23, 17, Floor + 1);
            var behind = At(wind, 34, 22, Floor + 1);
            var down = At(wind, 50, 22, Floor + 1);
            TestContext.Out.WriteLine($"far upwind {Say(far)}; two metres before it {Say(before)}; over its roof {Say(over)}; two metres beside it {Say(beside)}; "
                                      + $"before its south corner {Say(corner)}; three metres behind {Say(behind)}; twenty behind {Say(down)}; solved {wind.Solved}");
            Assert.That(far.Speed, Is.EqualTo(1).Within(.1), "far upwind, the town's wind");
            Assert.That(before.Speed, Is.LessThan(.75 * far.Speed), "slows before the wall");
            Assert.That(before.Z, Is.GreaterThan(.05), "and goes up it");
            Assert.That(over.Speed, Is.GreaterThan(far.Speed), "faster over the roof");
            Assert.That(beside.Speed, Is.GreaterThan(.9 * far.Speed), "round the side");
            Assert.That(corner.Y, Is.LessThan(-.05), "before the corner it turns out round it");
            Assert.That(behind.Speed, Is.LessThan(.3), "still in its lee");
            Assert.That(down.Speed, Is.GreaterThan(behind.Speed), "coming back further off");
        }

        [Test]
        public void ALaneTurnsTheWindAlongIt()
        {
            var grid = Land(80, 40);
            // Two long rows, a lane three metres wide between them along x.
            Block(grid, 15, 8, 65, 18, 7);
            Block(grid, 15, 21, 65, 31, 7);
            grid.Settle();
            var wind = new CellWind(grid);
            // Thirty degrees across the lane.
            wind.Set(Math.Cos(Math.PI / 6), Math.Sin(Math.PI / 6), 6);
            var open = At(wind, 5, 19, Floor + 1);
            var lane = At(wind, 40, 19, Floor + 1);
            double openAngle = Math.Atan2(open.Y, open.X) * 180 / Math.PI, laneAngle = Math.Atan2(lane.Y, lane.X) * 180 / Math.PI;
            TestContext.Out.WriteLine($"in the open {Say(open)}, {openAngle:0} degrees; in the lane {Say(lane)}, {laneAngle:0} degrees; shelter there {wind.Shelter(40, 19, Floor + 1):0.00}");
            Assert.That(Math.Abs(laneAngle), Is.LessThan(Math.Abs(openAngle) / 3), "along the lane");
            Assert.That(lane.Speed, Is.GreaterThan(.1), "and some of it");
        }

        [Test]
        public void ADraughtGoesThroughAHouseWithADoorEachSide_NoneWithOne()
        {
            var grid = Land(60, 36);
            var (west, east) = House(grid, 25, 14, 8, 7);
            grid.Settle();
            // The doors open as cut: the town's flow has them open.
            var open = new CellWind(grid);
            open.Set(1, 0, 6);
            var through = At(open, 29, 17, Floor);
            var door = At(open, 25, 17, Floor);
            // The doors shut in the town's flow; a world with both open, then with the east one shut.
            var wind = new CellWind(grid, west.Concat(east));
            wind.Set(1, 0, 6);
            var heat = new CellHeat(grid);
            wind.Settle(wind.Changed(heat));
            var both = At(wind, 29, 17, Floor);
            var bothBeside = At(wind, 29, 12, Floor);
            foreach (var (x, y, z, face) in east)
                heat.SetFace(x, y, z, face, 0, grid.Materials.IndexOf("wood"));
            wind.Settle(wind.Changed(heat));
            var one = At(wind, 29, 17, Floor);
            foreach (var (x, y, z, face) in west)
                heat.SetFace(x, y, z, face, 0, grid.Materials.IndexOf("wood"));
            wind.Settle(wind.Changed(heat));
            var none = At(wind, 29, 17, Floor);
            TestContext.Out.WriteLine($"in the house, the doors open as cut {Say(through)}, by the west door {Say(door)}; both open in the world {Say(both)}; the east one shut {Say(one)}; both shut {Say(none)}");
            Assert.That(through.Speed, Is.GreaterThan(.05), "a draught between the doors (spread over the house)");
            Assert.That(door.Speed, Is.GreaterThan(.2), "faster through the door");
            Assert.That(through.X, Is.GreaterThan(0), "the way the wind blows");
            Assert.That(both.Speed, Is.EqualTo(through.Speed).Within(.05), "worked out round the house alone, much as the whole town with them open");
            Assert.That(both.X, Is.GreaterThan(0));
            Assert.That(bothBeside.Speed, Is.EqualTo(At(open, 29, 12, Floor).Speed).Within(.05), "and out beside it");
            Assert.That(one.Speed, Is.LessThan(.02), "one door: the air in it has nowhere to go");
            Assert.That(none.Speed, Is.EqualTo(0), "shut: none");
        }

        [Test]
        public void TheWindCarriesTheWarmthOutOfAHouseItBlowsThrough_LessWithOneDoor()
        {
            // The house with a door each side, a hearth in the middle of it, a night in the wind: both doors open, one, none; and still.
            double Warmth(double speed, bool eastOpen, bool westOpen, out double doorway)
            {
                var grid = Land(60, 36);
                var (west, east) = House(grid, 25, 14, 8, 7);
                grid.Settle();
                var wind = new CellWind(grid, west.Concat(east));
                var heat = new CellHeat(grid);
                int wood = grid.Materials.IndexOf("wood");
                if (!eastOpen)
                    foreach (var (x, y, z, face) in east)
                        heat.SetFace(x, y, z, face, 0, wood);
                if (!westOpen)
                    foreach (var (x, y, z, face) in west)
                        heat.SetFace(x, y, z, face, 0, wood);
                wind.Set(1, 0, speed);
                wind.Settle(wind.Changed(heat));
                heat.Wind = wind;
                heat.SetSource("hearth", 29, 17, Floor, 2);
                for (int k = 0; k < 16; ++k)
                    heat.Step(30 * 60);
                doorway = heat.ExcessAt(26, 17, Floor);
                double sum = 0;
                for (int x = 26; x < 33; ++x)
                    for (int y = 15; y < 21; ++y)
                        sum += heat.ExcessAt(x, y, Floor + 1);
                return sum / 42;
            }
            double still = Warmth(0, true, true, out double stillDoor), both = Warmth(6, true, true, out double bothDoor);
            double one = Warmth(6, false, true, out _), stillOne = Warmth(0, false, true, out _);
            double shut = Warmth(6, false, false, out _), stillShut = Warmth(0, false, false, out _);
            TestContext.Out.WriteLine($"the house's air over the weather after a night by its hearth: both doors open, still {still:0.0}°, a wind of 6 m/s {both:0.0}° " +
                                      $"(by the west door {stillDoor:0.0}° and {bothDoor:0.0}°); the east one shut, still {stillOne:0.0}°, in the wind {one:0.0}°; both shut {stillShut:0.0}° and {shut:0.0}°");
            Assert.That(both, Is.LessThan(.5 * still), "a draught carries the warmth out");
            Assert.That(bothDoor, Is.LessThan(.5 * stillDoor), "most of all by the door it comes in at");
            Assert.That(stillOne - one, Is.LessThan(.5 * (still - both)), "one door: no air goes through, only in and out of the door: much less");
            Assert.That(shut, Is.EqualTo(stillShut).Within(1e-6), "shut: none");
        }

        [Test]
        public void TheSameFacesAndWayGiveTheSameFlow()
        {
            CellWind Make(out CellGrid grid, out List<(int, int, int, CellFace)> doors)
            {
                grid = Land(64, 48);
                Block(grid, 10, 10, 18, 20, 5);
                Block(grid, 30, 25, 40, 30, 8);
                var (west, east) = House(grid, 44, 10, 8, 6);
                grid.Settle();
                doors = west.Concat(east).ToList();
                return new CellWind(grid, doors);
            }
            var a = Make(out var gridA, out var doorsA);
            var b = Make(out var gridB, out var doorsB);
            var heatA = new CellHeat(gridA);
            var heatB = new CellHeat(gridB);
            heatA.SetFace(doorsA[0].Item1, doorsA[0].Item2, doorsA[0].Item3, doorsA[0].Item4, 0, 0);
            heatB.SetFace(doorsB[0].Item1, doorsB[0].Item2, doorsB[0].Item3, doorsB[0].Item4, 0, 0);
            a.Set(1, .3, 5);
            a.Settle(a.Changed(heatA));
            // The other by another way first: what is kept of that does not change what comes after.
            b.Set(-1, 0, 5);
            b.Settle(b.Changed(heatB));
            b.Set(1, .3, 5);
            b.Settle(b.Changed(heatB));
            int differ = 0;
            for (int x = 0; x < gridA.Nx; ++x)
                for (int y = 0; y < gridA.Ny; ++y)
                    for (int z = 0; z < gridA.Nz; ++z)
                    {
                        a.Flow(x, y, z, out double ax, out double ay, out double az);
                        b.Flow(x, y, z, out double bx, out double by, out double bz);
                        if (ax != bx || ay != by || az != bz)
                            ++differ;
                    }
            Assert.That(differ, Is.EqualTo(0));
        }
    
        [Test]
        public void ThePictureShowsTheWindWhereItIs_ByALeafyCrownTheAirRoundIt()
        {
            // A stone house in the wind, a tree's crown (a 4 × 4 × 3 box of thick leaves) in the open downwind of it.
            var grid = Land(70, 44);
            Block(grid, 25, 16, 31, 28, 6);
            int plant = grid.Materials.IndexOf("plant");
            for (int x = 50; x < 54; ++x)
                for (int y = 20; y < 24; ++y)
                    for (int z = Floor + 2; z < Floor + 5; ++z)
                    {
                        grid.SetFace(x, y, z, CellFace.East, .15, plant);
                        grid.SetFace(x, y, z, CellFace.North, .15, plant);
                        grid.SetFace(x, y, z, CellFace.Up, .15, plant);
                    }
            grid.Settle();
            var wind = new CellWind(grid);
            wind.Set(1, 0, 6);
            var picture = wind.Picture();
            double Level(double x, double y, double z)
            {
                picture.At(x, y, z, out double fx, out double fy);
                return Math.Sqrt(fx * fx + fy * fy);
            }
            double far = Level(4, 22, Floor + .3), behind = Level(33.5, 22, Floor + .3), ground = Level(4, 22, Floor - 3);
            double crown = Level(52, 22, Floor + 3.5), crownCells = At(wind, 52, 22, Floor + 3).Speed, over = Level(28, 22, 40);
            TestContext.Out.WriteLine($"{picture.Nx}×{picture.Ny}×{picture.Nz} boxes; at grass height far upwind {far:0.00}, behind the house {behind:0.00}, "
                                      + $"in the ground under it {ground:0.00}; in the crown {crown:0.00} (its cells' own {crownCells:0.00}); high over the house {over:0.00}");
            Assert.That(far, Is.EqualTo(1).Within(.15), "the open: the town's wind");
            Assert.That(behind, Is.LessThan(.35), "the house's lee");
            Assert.That(ground, Is.EqualTo(far).Within(.05), "under the ground, the wind over it");
            Assert.That(crown, Is.GreaterThan(crownCells + .2), "the leaves sway in the air round them, not the still air among them");
            Assert.That(over, Is.GreaterThan(.8), "over everything, about the town's");
            picture.At(-50, 22, 3, out double ox, out double oy);
            Assert.That(ox, Is.EqualTo(1).Within(1e-9), "off the edge, the town's way");
            Assert.That(oy, Is.EqualTo(0).Within(1e-9));
            var again = wind.Picture();
            Assert.That(again.Flow, Is.EqualTo(picture.Flow), "the same flow, the same picture");
        }
    }
}
