using System;
using System.IO;
using System.Linq;
using GenerationGame.WorldCells;
using NUnit.Framework;

namespace GenerationGame.WorldCells.Tests
{
    /// <summary>Heat in a town's cells (Docs/WorldPhysics_Plan_20261210.md 7.1, 7.6): rooms, hearths, walls, the sky; only where it changes.</summary>
    public class CellHeatTests
    {
        const double Minute = 60;

        /// <summary>A grid with ground under z = 2 (two cells of earth) and nothing else.</summary>
        static CellGrid Land(int x = 32, int y = 32, int z = 16, CellMaterials materials = null)
        {
            var grid = new CellGrid(materials ?? CellMaterials.Common(), 0, 0, 0, x, y, z);
            grid.GroundUnder((px, py) => 2);
            return grid;
        }

        /// <summary>
        /// A room: the cells [x, x + w) × [y, y + d) × [z, z + h) with walls of a material on the faces round them and a roof on top
        /// (the floor is the ground under them); a door is the face on the south wall at doorX, two cells high, left open or not.
        /// </summary>
        static void Room(CellGrid grid, int x, int y, int z, int w, int d, int h, string wall, int doorX = -1, double door = 0)
        {
            int m = grid.Materials.IndexOf(wall);
            for (int k = z; k < z + h; ++k)
            {
                for (int j = y; j < y + d; ++j)
                {
                    grid.SetFace(x - 1, j, k, CellFace.East, 0, m);
                    grid.SetFace(x + w - 1, j, k, CellFace.East, 0, m);
                }
                for (int i = x; i < x + w; ++i)
                {
                    bool isDoor = i == doorX && k < z + 2;
                    grid.SetFace(i, y - 1, k, CellFace.North, isDoor ? door : 0, m);
                    grid.SetFace(i, y + d - 1, k, CellFace.North, 0, m);
                }
            }
            for (int i = x; i < x + w; ++i)
                for (int j = y; j < y + d; ++j)
                    grid.SetFace(i, j, z + h - 1, CellFace.Up, 0, m);
        }

        static CellHeat Run(CellGrid grid, double hours, Action<CellHeat> light, CellHeatOptions options = null)
        {
            var heat = new CellHeat(grid, options);
            light(heat);
            for (int i = 0; i < hours * 60; ++i)
                heat.Step(Minute);
            return heat;
        }

        static double Mean(CellHeat heat, int x, int y, int z, int w, int d, int h)
        {
            double sum = 0;
            for (int k = z; k < z + h; ++k)
                for (int j = y; j < y + d; ++j)
                    for (int i = x; i < x + w; ++i)
                        sum += heat.ExcessAt(i, j, k);
            return sum / (w * d * h);
        }

        [Test]
        public void NothingHeatingKeepsNothing()
        {
            var grid = Land();
            Room(grid, 10, 10, 2, 4, 4, 3, "stone");
            grid.Settle();
            var heat = Run(grid, 2, h => { });
            Assert.That(heat.Held, Is.EqualTo(0));
            Assert.That(heat.LastStepped, Is.EqualTo(0));
            Assert.That(heat.ExcessAt(12, 12, 3), Is.EqualTo(0));
        }

        [Test]
        public void AHearthWarmsItsRoomAndTheTopMoreThanTheFloor()
        {
            var grid = Land();
            Room(grid, 10, 10, 2, 4, 4, 3, "stone", doorX: 11, door: 0);
            grid.Settle();
            var heat = Run(grid, 6, h => h.SetSource("hearth", 11, 12, 2, .25));
            double room = Mean(heat, 10, 10, 2, 4, 4, 3);
            double floor = Mean(heat, 10, 10, 2, 4, 4, 1), top = Mean(heat, 10, 10, 4, 4, 4, 1);
            double outside = heat.ExcessAt(20, 20, 3);
            TestContext.Out.WriteLine($"room {room:0.00}, floor {floor:0.00}, top {top:0.00}, outside {outside:0.000}");
            Assert.That(room, Is.GreaterThan(5), "a shut stone room with a hearth going for six hours is warm");
            Assert.That(top, Is.GreaterThan(floor + .5), "warm air rises");
            Assert.That(Math.Abs(outside), Is.LessThan(.05), "ten metres off in the open it is as the weather makes it");
        }

        [Test]
        public void AnOpenDoorLetsTheWarmthOut()
        {
            double Warmth(double door)
            {
                var grid = Land();
                Room(grid, 10, 10, 2, 4, 4, 3, "stone", doorX: 11, door: door);
                grid.Settle();
                var heat = Run(grid, 6, h => h.SetSource("hearth", 12, 12, 2, .25));
                return Mean(heat, 10, 10, 2, 4, 4, 3);
            }
            double shut = Warmth(0), open = Warmth(1);
            TestContext.Out.WriteLine($"shut {shut:0.00}, open {open:0.00}");
            Assert.That(open, Is.LessThan(shut * .8));
        }

        [Test]
        public void AWoodenWallLetsMoreHeatNextDoorThanAStoneOne()
        {
            double NextDoor(string between)
            {
                var grid = Land();
                Room(grid, 10, 10, 2, 4, 4, 3, "stone");
                Room(grid, 14, 10, 2, 4, 4, 3, "stone");
                int m = grid.Materials.IndexOf(between);
                for (int k = 2; k < 5; ++k)
                    for (int j = 10; j < 14; ++j)
                        grid.SetFace(13, j, k, CellFace.East, 0, m);
                grid.Settle();
                var heat = Run(grid, 6, h => h.SetSource("forge", 11, 12, 2, .4));
                return Mean(heat, 14, 10, 2, 4, 4, 3);
            }
            double stone = NextDoor("stone"), wood = NextDoor("wood");
            TestContext.Out.WriteLine($"through stone {stone:0.00}, through wood {wood:0.00}");
            Assert.That(stone, Is.GreaterThan(.05), "next to a forge the wall is warm");
            Assert.That(wood, Is.GreaterThan(stone * 1.5));
        }

        [Test]
        public void AFireUnderTheSkyWarmsLessThanOneUnderARoof()
        {
            var grid = Land();
            Room(grid, 10, 10, 2, 4, 4, 3, "stone");
            grid.Settle();
            var heat = Run(grid, 3, h =>
            {
                h.SetSource("hearth", 12, 12, 2, .25);
                h.SetSource("bonfire", 24, 24, 2, .25);
            });
            double inside = heat.ExcessAt(12, 12, 3), yard = heat.ExcessAt(24, 24, 3);
            TestContext.Out.WriteLine($"inside {inside:0.00}, in the open {yard:0.00}");
            Assert.That(grid.SkyOver(24, 24, 3), Is.True);
            Assert.That(grid.SkyOver(12, 12, 3), Is.False);
            Assert.That(yard, Is.LessThan(inside / 3));
        }

        [Test]
        public void OnlyTheBlocksAroundTheFireAreWorkedOut()
        {
            // 256 × 256 × 32 m: 4096 blocks; one room with a hearth in a corner.
            var grid = Land(256, 256, 32);
            Room(grid, 10, 10, 2, 4, 4, 3, "stone");
            grid.Settle();
            var heat = Run(grid, 2, h => h.SetSource("hearth", 12, 12, 2, .25));
            TestContext.Out.WriteLine($"blocks {grid.Blocks}, kept {grid.KeptBlocks}, held {heat.Held}, awake {heat.Awake}, stepped {heat.LastStepped}");
            Assert.That(heat.LastStepped, Is.LessThan(40));
            Assert.That(heat.Held, Is.LessThan(40));
        }

        [Test]
        public void ASettledRoomSleepsAndWhatItHoldsStays()
        {
            var grid = Land();
            Room(grid, 10, 10, 2, 4, 4, 3, "stone");
            grid.Settle();
            var heat = Run(grid, 30, h => h.SetSource("hearth", 12, 12, 2, .25));
            double held = heat.ExcessAt(12, 12, 3);
            Assert.That(heat.Awake, Is.EqualTo(0), "after a day and more the room has settled");
            Assert.That(heat.LastStepped, Is.EqualTo(0));
            Assert.That(held, Is.GreaterThan(5));
            // Asleep it is not worked out, but for the slow lane catching it up every quarter of an hour, which moves a settled room by
            // less than the change it was let sleep at.
            for (int i = 0; i < 15; ++i)
            {
                heat.Step(Minute);
                Assert.That(heat.ExcessAt(12, 12, 3), Is.EqualTo(held).Within(heat.Options.Quiet));
            }
            // The fire put out: it wakes and cools, most of the way in a day (the floor under it stays warm a long while, and gives it back),
            // asleep or not.
            heat.SetSource("hearth", 0, 0, 0, 0);
            for (int i = 0; i < 24 * 60; ++i)
                heat.Step(Minute);
            double cooled = heat.ExcessAt(12, 12, 3);
            for (int i = 0; i < 24 * 60; ++i)
                heat.Step(Minute);
            TestContext.Out.WriteLine($"held {held:0.00}, a day after {cooled:0.00}, two days after {heat.ExcessAt(12, 12, 3):0.00}");
            Assert.That(cooled, Is.LessThan(held * .3));
            Assert.That(heat.ExcessAt(12, 12, 3), Is.LessThan(cooled), "still cooling, though asleep");
        }

        [Test]
        public void SleepingChangesWhatComesOutOnlyALittle()
        {
            CellHeat RunWith(bool neverSleep)
            {
                var grid = Land();
                Room(grid, 10, 10, 2, 4, 4, 3, "stone", doorX: 11, door: .5);
                Room(grid, 18, 10, 2, 5, 4, 3, "wood");
                grid.Settle();
                var options = new CellHeatOptions { NeverSleep = neverSleep };
                var heat = new CellHeat(grid, options);
                heat.SetSource("hearth", 12, 12, 2, .25);
                for (int i = 0; i < 12 * 60; ++i)
                {
                    if (i == 5 * 60)
                        heat.SetSource("stove", 20, 12, 2, .15);
                    if (i == 8 * 60)
                        heat.SetSource("hearth", 0, 0, 0, 0);
                    heat.Step(Minute);
                }
                return heat;
            }
            var awake = RunWith(true);
            var sleeping = RunWith(false);
            double worst = 0;
            for (int z = 0; z < 16; ++z)
                for (int y = 0; y < 32; ++y)
                    for (int x = 0; x < 32; ++x)
                        worst = Math.Max(worst, Math.Abs(awake.ExcessAt(x, y, z) - sleeping.ExcessAt(x, y, z)));
            TestContext.Out.WriteLine($"worst difference {worst:0.0000} degrees; cell updates awake {awake.CellUpdates}, sleeping {sleeping.CellUpdates}");
            Assert.That(worst, Is.LessThan(.5));
            Assert.That(sleeping.CellUpdates, Is.LessThan(awake.CellUpdates));
        }

        [Test]
        public void ManyThreadsGiveTheSameToTheLastBit()
        {
            float[] RunWith(bool parallel)
            {
                var grid = Land(64, 64, 16);
                Room(grid, 10, 10, 2, 4, 4, 3, "stone", doorX: 11, door: 1);
                Room(grid, 30, 30, 2, 6, 6, 4, "wood");
                grid.Settle();
                var heat = Run(grid, 4, h =>
                {
                    h.SetSource("hearth", 12, 12, 2, .25);
                    h.SetSource("forge", 32, 32, 2, .5);
                }, new CellHeatOptions { Parallel = parallel });
                var all = new float[64 * 64 * 16];
                int n = 0;
                for (int z = 0; z < 16; ++z)
                    for (int y = 0; y < 64; ++y)
                        for (int x = 0; x < 64; ++x)
                            all[n++] = (float)heat.ExcessAt(x, y, z);
                return all;
            }
            Assert.That(RunWith(true), Is.EqualTo(RunWith(false)));
        }

        [Test]
        public void SavedAndReadBackGoesOnTheSame()
        {
            var grid = Land();
            Room(grid, 10, 10, 2, 4, 4, 3, "stone", doorX: 11, door: 1);
            grid.Settle();
            var straight = Run(grid, 3, h => h.SetSource("hearth", 12, 12, 2, .25));

            var first = Run(grid, 1.5, h => h.SetSource("hearth", 12, 12, 2, .25));
            var kept = new MemoryStream();
            first.Save(kept);
            kept.Position = 0;
            var again = new CellHeat(grid);
            again.Load(kept);
            again.SetSource("hearth", 12, 12, 2, .25);
            // The source is set again after reading: its block is poked, as it was not before saving; the rest goes on the same.
            for (int i = 0; i < 90; ++i)
                again.Step(Minute);
            Assert.That(again.ExcessAt(12, 12, 3), Is.EqualTo(straight.ExcessAt(12, 12, 3)).Within(1e-3));
            Assert.That(again.ExcessAt(11, 9, 2), Is.EqualTo(straight.ExcessAt(11, 9, 2)).Within(1e-3));
        }
    }
}
