using System.Collections.Generic;
using GenerationGame.WorldCells;
using NUnit.Framework;

namespace GenerationGame.WorldCells.Tests
{
    /// <summary>Cutting built triangles into cells (Docs/WorldPhysics_Plan_20261210.md 7.1): walls on faces, doors open, ground, water.</summary>
    public class CellCutterTests
    {
        /// <summary>A box's twelve triangles.</summary>
        static void Box(CellCutter cutter, int material, double x0, double y0, double z0, double x1, double y1, double z1)
        {
            var p = new float[]
            {
                (float)x0, (float)y0, (float)z0, (float)x1, (float)y0, (float)z0, (float)x1, (float)y1, (float)z0, (float)x0, (float)y1, (float)z0,
                (float)x0, (float)y0, (float)z1, (float)x1, (float)y0, (float)z1, (float)x1, (float)y1, (float)z1, (float)x0, (float)y1, (float)z1,
            };
            var i = new uint[]
            {
                0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7, 0, 1, 5, 0, 5, 4, 1, 2, 6, 1, 6, 5, 2, 3, 7, 2, 7, 6, 3, 0, 4, 3, 4, 7,
            };
            cutter.Add(p, i, 0, i.Length, material);
        }

        /// <summary>
        /// Ground a little under z = 2 over 0..24 × 0..24; a stone house on it from x 8 to 14, y 8 to 13, walls 0.2 thick at whole metres
        /// plus a tenth (not on the grid's lines), 3 m high, a roof slab; a doorway 1 m wide and 2 high in the south wall at x 10.2..11.2;
        /// a glass window in the north wall.
        /// </summary>
        static (CellGrid Grid, CellMaterials Materials) House()
        {
            var materials = CellMaterials.Common();
            int stone = materials.IndexOf("stone"), earth = materials.IndexOf("earth"), glass = materials.IndexOf("glass");
            var cutter = new CellCutter();
            Box(cutter, earth, -2, -2, 1.5, 26, 26, 1.9);
            double z0 = 1.9, z1 = 4.9;
            Box(cutter, stone, 8.1, 8.1, z0, 8.3, 13.1, z1);       // west
            Box(cutter, stone, 13.9, 8.1, z0, 14.1, 13.1, z1);     // east
            Box(cutter, stone, 8.1, 12.9, z0, 14.1, 13.1, z1);     // north
            Box(cutter, glass, 10.2, 12.95, 3, 11.2, 13.05, 4);    // a window in it (the wall's own boxes are around it below)
            Box(cutter, stone, 8.1, 8.1, z0, 10.2, 8.3, z1);       // south, west of the door
            Box(cutter, stone, 11.2, 8.1, z0, 14.1, 8.3, z1);      // south, east of the door
            Box(cutter, stone, 10.2, 8.1, 3.9, 11.2, 8.3, z1);     // over the door
            Box(cutter, stone, 8.1, 8.1, z1, 14.1, 13.1, z1 + .3); // roof
            var grid = cutter.Cut(materials, 0, 0, 0, 24, 24, 12);
            return (grid, materials);
        }

        [Test]
        public void WallsCloseTheirFacesAndTheDoorwayIsOpen()
        {
            var (grid, materials) = House();
            int stone = materials.IndexOf("stone");
            // Inside the house, cells 9..13 × 9..12; ground under z = 2 (cells 0 and 1).
            Assert.That(grid.FillOf(11, 10, 0), Is.EqualTo(grid.Ground));
            Assert.That(grid.FillOf(11, 10, 1), Is.EqualTo(grid.Ground));
            Assert.That(grid.FillOf(11, 10, 2), Is.EqualTo(0), "the house's floor level is air");
            // The west wall (x 8.1..8.3) stands between the middles of cells 7 and 8 (7.5 .. 8.5): cell 7's east face.
            Assert.That(grid.OpenOf(7, 10, 3, CellFace.East, out ushort west), Is.LessThan(.1));
            Assert.That(west, Is.EqualTo(stone));
            // The south wall (y 8.1..8.3) is cell 7's north face; the doorway at x 10.2..11.2, z 1.9..3.9 opens cell (10, 7, 2) and (10, 7, 3) partly.
            double door = grid.OpenOf(10, 7, 2, CellFace.North, out _) + grid.OpenOf(11, 7, 2, CellFace.North, out _);
            Assert.That(door, Is.GreaterThanOrEqualTo(.7), "most of the metre-wide doorway is open (the face whose middle line meets the jamb is wall)");
            Assert.That(grid.OpenOf(13, 7, 3, CellFace.North, out _), Is.LessThan(.1), "beside the door the wall is shut");
            // The roof (z 4.9..5.2) is the up face of cells at z 4.
            Assert.That(grid.OpenOf(11, 10, 4, CellFace.Up, out ushort roof), Is.LessThan(.1));
            Assert.That(roof, Is.EqualTo(stone));
            Assert.That(grid.SkyOver(11, 10, 3), Is.False, "under the roof");
            Assert.That(grid.SkyOver(18, 18, 3), Is.True, "in the yard");
            // The window: its face is closed by glass.
            grid.OpenOf(10, 12, 3, CellFace.North, out ushort pane);
            Assert.That(pane, Is.EqualTo(materials.IndexOf("glass")).Or.EqualTo(stone));
        }

        [Test]
        public void ACutHouseKeepsItsHearthWarmAndLetsItOutAtTheDoor()
        {
            var (grid, _) = House();
            var heat = new CellHeat(grid);
            heat.SetSource("hearth", 9, 11, 2, .25);
            for (int i = 0; i < 4 * 60; ++i)
                heat.Step(60);
            double inside = heat.ExcessAt(12, 10, 3), atTheDoor = heat.ExcessAt(10, 7, 2), yard = heat.ExcessAt(20, 20, 3);
            TestContext.Out.WriteLine($"inside {inside:0.00}, just out of the door {atTheDoor:0.00}, the yard {yard:0.000}");
            Assert.That(inside, Is.GreaterThan(3));
            Assert.That(atTheDoor, Is.GreaterThan(yard + .05), "warm air comes out of the doorway");
            Assert.That(yard, Is.LessThan(.05));
        }

        [Test]
        public void UnderTheSeaIsWater()
        {
            var materials = CellMaterials.Common();
            var cutter = new CellCutter();
            Box(cutter, materials.IndexOf("earth"), 0, 0, -6, 16, 16, -4);     // sea bed, its top at -4
            Box(cutter, materials.IndexOf("water"), 0, 0, -.01, 16, 16, 0);    // the sea's surface at 0
            Box(cutter, materials.IndexOf("wood"), 4, 4, 0, 6, 12, 1);         // a jetty on it
            var grid = cutter.Cut(materials, 0, 0, -8, 16, 16, 8);
            int water = materials.IndexOf("water");
            // Cells are a metre from z = -8: cell 3 is -5..-4 (ground), 4..7 is -4..0 (water), 8 up is air.
            Assert.That(grid.FillOf(2, 2, 3), Is.EqualTo(grid.Ground));
            Assert.That(grid.FillOf(2, 2, 5), Is.EqualTo(water));
            Assert.That(grid.FillOf(2, 2, 7), Is.EqualTo(water));
            Assert.That(grid.FillOf(2, 2, 8), Is.EqualTo(0));
            Assert.That(grid.FillOf(5, 8, 5), Is.EqualTo(water), "under the jetty too");
            Assert.That(grid.SkyOver(2, 2, 9), Is.True);
        }

        [Test]
        public void CuttingIsTheSameEachTime()
        {
            var a = House().Grid;
            var b = House().Grid;
            var first = new System.IO.MemoryStream();
            var second = new System.IO.MemoryStream();
            a.Save(first);
            b.Save(second);
            Assert.That(second.ToArray(), Is.EqualTo(first.ToArray()));
        }
    }
}
