using System.Collections.Generic;
using System.IO;
using System.Linq;
using GenerationGame.WorldCells;
using NUnit.Framework;

namespace GenerationGame.WorldCells.Tests
{
    /// <summary>Smoke in the cells (Docs/WorldPhysics_Plan_20261210.md 7.7): it gathers under a ceiling, fills a room from the top, goes out at a door and up.</summary>
    public class CellSmokeTests
    {
        const int Ground = 2, Top = 4;

        // A stone room over cells x 5..9, y 5..9, z 2..4 under a stone roof, its door (two cells high) in the middle of the south wall,
        // open or shut; a pile of wood in its north-west corner, alight.
        static (CellGrid Grid, CellHeat Heat, CellFire Fire) Room(bool door)
        {
            var m = CellMaterials.Common();
            var grid = new CellGrid(m, 0, 0, 0, 16, 16, 20);
            grid.GroundUnder((x, y) => Ground);
            int stone = m.IndexOf("stone");
            for (int z = Ground; z <= Top; ++z)
                for (int i = 5; i <= 9; ++i)
                {
                    grid.SetFace(4, i, z, CellFace.East, 0, stone);
                    grid.SetFace(9, i, z, CellFace.East, 0, stone);
                    grid.SetFace(i, 9, z, CellFace.North, 0, stone);
                    if (!(door && i == 7 && z < Ground + 2))
                        grid.SetFace(i, 4, z, CellFace.North, 0, stone);
                }
            for (int x = 5; x <= 9; ++x)
                for (int y = 5; y <= 9; ++y)
                    grid.SetFace(x, y, Top, CellFace.Up, 0, stone);
            grid.Settle();
            var heat = new CellHeat(grid);
            var parts = new List<CellPart> { new CellPart { Id = 0, X = 5, Y = 9, Z = Ground, Material = m.IndexOf("wood"), Kilograms = 30, Mx = 5.5f, My = 9.5f, Mz = Ground + .3f } };
            var fire = new CellFire(grid, heat, parts);
            Assert.That(fire.Light(0), Is.True);
            return (grid, heat, fire);
        }

        static string CellsSky(CellFire fire, int x, int y, int z) => "";

        static double Layer(CellSmoke smoke, int z) =>
            Enumerable.Range(5, 5).SelectMany(x => Enumerable.Range(5, 5).Select(y => smoke.At(x, y, z))).Average();

        [Test]
        public void SmokeGathersUnderTheCeilingGoesOutAtTheDoorAndUp_AndStaysInWithTheDoorShut()
        {
            var (_, _, open) = Room(door: true);
            var (_, _, shut) = Room(door: false);
            Assert.That(open.Smoke.Smoky, Is.EqualTo(0), "none before anything burns");
            for (int minute = 1; minute <= 6; ++minute)
            {
                open.Step(60, 10, 0);
                shut.Step(60, 10, 0);
                TestContext.Out.WriteLine($"minute {minute}: open: layers {Layer(open.Smoke, Ground):0.00} {Layer(open.Smoke, Ground + 1):0.00} {Layer(open.Smoke, Top):0.00}, " +
                                          $"at the door's top outside {open.Smoke.At(7, 4, Ground + 1):0.00}, over it {open.Smoke.At(7, 4, Top + 3):0.00}; " +
                                          $"shut: layers {Layer(shut.Smoke, Ground):0.00} {Layer(shut.Smoke, Ground + 1):0.00} {Layer(shut.Smoke, Top):0.00}, outside {shut.Smoke.At(7, 4, Ground + 1):0.00}");
            }
            TestContext.Out.WriteLine("column outside the door: " + string.Join(" ", Enumerable.Range(Ground, 12).Select(z => open.Smoke.At(7, 4, z).ToString("0.000"))) +
                                      $"; sky over it {open.Smoke.At(7, 4, Ground + 1)} {CellsSky(open, 7, 4, Ground + 1)}");
            Assert.That(Layer(open.Smoke, Top), Is.GreaterThan(Layer(open.Smoke, Ground) + .1), "thicker under the ceiling than on the floor");
            Assert.That(Layer(shut.Smoke, Top), Is.GreaterThan(.5), "the shut room filled from the top");
            Assert.That(open.Smoke.At(7, 4, Ground + 1), Is.GreaterThan(.02), "out at the door's top");
            Assert.That(Enumerable.Range(Top + 1, 6).Max(z => open.Smoke.At(7, 4, z)), Is.GreaterThan(.005), "and up outside");
            double outside = Enumerable.Range(0, 16).SelectMany(x => Enumerable.Range(0, 5).SelectMany(y => Enumerable.Range(Ground, 10).Select(z => shut.Smoke.At(x, y, z)))).Max();
            Assert.That(outside, Is.LessThan(1e-3), "nothing outside a shut stone room");
            Assert.That(Layer(shut.Smoke, Ground), Is.GreaterThan(Layer(open.Smoke, Ground)), "shut, it comes down lower");
        }

        [Test]
        public void SmokeIsKeptAndReadBackAndGoesOnTheSame()
        {
            var (grid, heat, fire) = Room(door: true);
            fire.Step(180, 10, 0);
            var kept = new MemoryStream();
            heat.Save(kept);
            fire.Save(kept);
            kept.Position = 0;
            var heat2 = new CellHeat(grid);
            heat2.Load(kept);
            var parts = new List<CellPart> { new CellPart { Id = 0, X = 5, Y = 9, Z = Ground, Material = grid.Materials.IndexOf("wood"), Kilograms = 30, Mx = 5.5f, My = 9.5f, Mz = Ground + .3f } };
            var fire2 = new CellFire(grid, heat2, parts);
            fire2.Load(kept);
            fire.Step(120, 10, 0);
            fire2.Step(120, 10, 0);
            var a = new List<float>();
            var b = new List<float>();
            foreach (int block in fire.Smoke.Blocks)
                a.AddRange(fire.Smoke.InBlock(block));
            foreach (int block in fire2.Smoke.Blocks)
                b.AddRange(fire2.Smoke.InBlock(block));
            Assert.That(a, Is.Not.Empty);
            Assert.That(b, Is.EqualTo(a), "to the last bit");
        }
    }
}
