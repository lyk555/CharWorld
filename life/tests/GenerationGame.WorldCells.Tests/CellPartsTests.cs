using System.Collections.Generic;
using System.IO;
using System.Linq;
using GenerationGame.WorldCells;
using NUnit.Framework;

namespace GenerationGame.WorldCells.Tests
{
    /// <summary>Parts cut from what was built (Docs/WorldPhysics_Plan_20261210.md 7.1 “部件从哪来”): how much they weigh, where they stand, what rests on them.</summary>
    public class CellPartsTests
    {
        // A box's triangles (outward), as a mesh: positions and indices.
        static (float[] Positions, uint[] Indices) Box(double x0, double y0, double z0, double x1, double y1, double z1)
        {
            var p = new List<float>();
            foreach (var (x, y, z) in new[] { (x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1) })
            {
                p.Add((float)x);
                p.Add((float)y);
                p.Add((float)z);
            }
            uint[] i =
            {
                0, 2, 1, 0, 3, 2, // bottom (facing down)
                4, 5, 6, 4, 6, 7, // top
                0, 1, 5, 0, 5, 4, // south
                2, 3, 7, 2, 7, 6, // north
                1, 2, 6, 1, 6, 5, // east
                3, 0, 4, 3, 4, 7, // west
            };
            return (p.ToArray(), i);
        }

        static void Add(CellCutter cutter, (float[] Positions, uint[] Indices) mesh, int material, int owner) =>
            cutter.Add(mesh.Positions, mesh.Indices, 0, mesh.Indices.Length, material, owner);

        static double Weight(IEnumerable<CellPart> parts, int owner) => parts.Where(p => p.Owner == owner).Sum(p => p.Kilograms);

        [Test]
        public void ABoardWeighsItsWoodAThickBlockWhatChars_AndLeavesASheet()
        {
            var m = CellMaterials.Common();
            var cutter = new CellCutter();
            Add(cutter, Box(2.1, 2.1, 2.4, 4.1, 3.1, 2.42), m.IndexOf("wood"), 0);             // a board 2 × 1 m, 2 cm thick
            Add(cutter, Box(6.1, 2.1, 2.1, 7.1, 3.1, 3.1), m.IndexOf("wood"), 1);              // a block of wood a metre cube
            // A leaf card (one quad, drawn one side), and a crown drawn as a closed box of leaves.
            cutter.Add(new float[] { 2.2f, 6.2f, 2.5f, 3.2f, 6.2f, 2.5f, 3.2f, 7.2f, 2.5f, 2.2f, 7.2f, 2.5f }, new uint[] { 0, 1, 2, 0, 2, 3 }, 0, 6, m.IndexOf("plant"), 2);
            Add(cutter, Box(6.1, 6.1, 2.1, 7.1, 7.1, 3.1), m.IndexOf("plant"), 3);
            var grid = cutter.Cut(m, 0, 0, 0, 10, 10, 6);
            var parts = cutter.CutParts(grid);
            TestContext.Out.WriteLine($"board {Weight(parts, 0):0.0} kg, block {Weight(parts, 1):0.0} kg, leaf card {Weight(parts, 2):0.00} kg, crown {Weight(parts, 3):0.0} kg");
            Assert.That(Weight(parts, 0), Is.EqualTo(2 * 1 * .02 * 600).Within(1), "a board weighs its volume of wood");
            Assert.That(Weight(parts, 1), Is.EqualTo(6 * cutter.Depth * 600).Within(2), "of a solid block only what chars in a fire counts");
            Assert.That(Weight(parts, 2), Is.EqualTo(cutter.Sheet * 300).Within(.05), "a leaf card is a sheet");
            Assert.That(Weight(parts, 3), Is.EqualTo(6 * cutter.Sheet * 300).Within(.3), "air goes through leaves: a crown is no solid");
        }

        [Test]
        public void ABeamsEndAgainstAStoneWallIsOnItsOwnSide()
        {
            var m = CellMaterials.Common();
            var cutter = new CellCutter();
            Add(cutter, Box(4.85, 0, 0, 5.15, 8, 4), m.IndexOf("stone"), 0);                   // a wall on the faces between x 4 and 5
            Add(cutter, Box(2.2, 3.4, 2.3, 4.85, 3.6, 2.5), m.IndexOf("wood"), 1);             // a beam built into it from the west
            var grid = cutter.Cut(m, 0, 0, 0, 10, 8, 5);
            var beam = cutter.CutParts(grid).Where(p => p.Owner == 1).ToList();
            Assert.That(beam, Is.Not.Empty);
            Assert.That(beam.All(p => p.X <= 4 && (!p.Across || p.X2 <= 4)), Is.True, "no part of it stands across the stone into the next cell");
        }

        [Test]
        public void ATiledRoofOnRaftersFallsInWhenTheRaftersHaveBurntThrough()
        {
            var m = CellMaterials.Common();
            var cutter = new CellCutter();
            Add(cutter, Box(0, 0, 0, 8, 8, 1), m.IndexOf("earth"), 9);                          // the ground
            Add(cutter, Box(2, 2, 3.9, 6, 6, 3.95), m.IndexOf("ceramic"), 0);                  // tiles across the faces between z 3 and 4
            for (int i = 0; i < 4; ++i)
                Add(cutter, Box(2.4 + i, 2, 3.75, 2.6 + i, 6, 3.9), m.IndexOf("wood"), 1 + i);   // rafters under them
            var grid = cutter.Cut(m, 0, 0, 0, 8, 8, 6);
            var rests = new List<CellRest>();
            var parts = cutter.CutParts(grid, rests);
            Assert.That(grid.OpenOf(3, 3, 3, CellFace.Up, out ushort wall), Is.LessThan(.5));
            Assert.That(m[wall].Id, Is.EqualTo("ceramic"));
            Assert.That(rests.Any(r => r.X == 3 && r.Y == 3 && r.Z == 3), Is.True, "the tiles over (3, 3) rest on the rafters");
            var heat = new CellHeat(grid);
            var fire = new CellFire(grid, heat, parts, null, rests);
            foreach (var p in fire.Parts.Where(p => p.Owner >= 1))
                fire.Light(p.Id);
            fire.Step(4 * 3600, 10, 0);
            Assert.That(fire.Parts.Where(p => p.Owner >= 1).All(p => p.Through), Is.True, "the rafters burnt through");
            Assert.That(fire.Fallen, Is.EqualTo(rests.Count), "every roof resting on them fell in");
            Assert.That(heat.OpenOf(3, 3, 3, CellFace.Up, out _), Is.EqualTo(1));
        }

        [Test]
        public void PartsAreKeptAndReadBackAsTheyWereCut()
        {
            var m = CellMaterials.Common();
            var cutter = new CellCutter();
            Add(cutter, Box(1.2, 1.2, 1.2, 3.8, 1.4, 2.8), m.IndexOf("wood"), 0);
            Add(cutter, Box(1, 3, 2.9, 4, 5, 2.95), m.IndexOf("ceramic"), 1);
            Add(cutter, Box(1.5, 3, 2.75, 1.7, 5, 2.9), m.IndexOf("wood"), 2);
            var grid = cutter.Cut(m, 0, 0, 0, 6, 6, 4);
            var cut = new CellParts { Source = "test" };
            cut.Owners.AddRange(new[] { "door", "tiles", "rafter" });
            cut.Parts.AddRange(cutter.CutParts(grid, cut.Rests));
            var kept = new MemoryStream();
            cut.Save(kept, m);
            kept.Position = 0;
            var back = CellParts.Load(kept, m);
            Assert.That(back.Source, Is.EqualTo("test"));
            Assert.That(back.Owners, Is.EqualTo(cut.Owners));
            string Line(CellPart p) => $"{p.Id} {p.Owner} {p.X},{p.Y},{p.Z} {p.Across} {p.X2},{p.Y2},{p.Z2} {p.Material} {(float)p.Kilograms} {(float)p.Exposed} {p.Mx},{p.My},{p.Mz} {string.Join(";", p.Closes)}";
            Assert.That(back.Parts.Select(Line), Is.EqualTo(cut.Parts.Select(Line)));
            Assert.That(back.Rests.Select(r => $"{r.X},{r.Y},{r.Z} {string.Join(",", r.On)}"), Is.EqualTo(cut.Rests.Select(r => $"{r.X},{r.Y},{r.Z} {string.Join(",", r.On)}")));
            Assert.That(cut.Parts.Sum(p => p.Closes.Count), Is.GreaterThan(0), "the door's wood shuts faces");
        }
    }
}
