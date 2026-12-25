using System.Collections.Generic;
using System.IO;
using System.Linq;
using GenerationGame.WorldCells;
using NUnit.Framework;

namespace GenerationGame.WorldCells.Tests
{
    /// <summary>A world's materials and its cells (Docs/WorldPhysics_Plan_20261210.md 7.1, 7.2).</summary>
    public class CellGridTests
    {
        [Test]
        public void TheCommonTableHasAirFirstAndWhatTurnsIntoWhat()
        {
            var t = CellMaterials.Common();
            Assert.That(t[0].Id, Is.EqualTo(CellMaterials.Air));
            Assert.That(t.Of("wood").Burns, Is.True);
            Assert.That(t.Of("stone").Burns, Is.False);
            Assert.That(t.Of("wood").Becomes.Single(b => b.When == CellChange.Burnt).Into, Is.EqualTo("charcoal"));
            Assert.That(t.Of("plant")[CellProperty.Density], Is.LessThan(1000), "leaves float");
            Assert.That(t.Of("metal")[CellProperty.Density], Is.GreaterThan(1000), "iron sinks");
            Assert.That(t.Notes, Is.Empty);
            foreach (var m in t.All)
                foreach (var b in m.Becomes)
                    Assert.That(b.Into == "" || t.IndexOf(b.Into) >= 0, m.Id + " becomes " + b.Into);
        }

        [Test]
        public void AWorldWritesItsOwnMaterialsAndIsToldWhatWasChanged()
        {
            var said = new List<CellMaterialSaid>
            {
                // Like wood but slower to catch, burning longer; one value out of range, one property that is not one.
                new CellMaterialSaid { Id = "ironwood", Name = "铁木", Like = "wood", Values = { ["ignites"] = 420, ["fuel"] = 2.5, ["passes_heat"] = 7, ["glow"] = 1 } },
                // A stone that turns to water when hot (a world's own reaction), and one like a material there is none of.
                new CellMaterialSaid
                {
                    Id = "salt_ice", Like = "stone", Values = { ["density"] = 950 },
                    Becomes = new List<CellBecomes> { new CellBecomes { When = CellChange.Above, Threshold = 5, Into = "water" } },
                },
                new CellMaterialSaid { Id = "dreamstuff", Like = "nothing", Becomes = new List<CellBecomes> { new CellBecomes { When = CellChange.Burnt, Into = "smoke_of_dreams" } } },
                // The common wood made harder to light in this world.
                new CellMaterialSaid { Id = "wood", Values = { ["ignites"] = 350 } },
            };
            var t = CellMaterials.World(said);
            var ironwood = t.Of("ironwood");
            Assert.That(ironwood.Name, Is.EqualTo("铁木"));
            Assert.That(ironwood[CellProperty.Ignites], Is.EqualTo(420));
            Assert.That(ironwood[CellProperty.Fuel], Is.EqualTo(2.5));
            Assert.That(ironwood[CellProperty.PassesHeat], Is.EqualTo(1), "held to its range");
            Assert.That(ironwood[CellProperty.Density], Is.EqualTo(t.Of("wood")[CellProperty.Density]), "what it leaves out is as wood");
            Assert.That(ironwood.Becomes.Single().Into, Is.EqualTo("charcoal"));
            Assert.That(t.Of("salt_ice").Becomes.Single().Into, Is.EqualTo("water"));
            Assert.That(t.Of("wood")[CellProperty.Ignites], Is.EqualTo(350));
            Assert.That(t.Of("dreamstuff").Becomes.Single().Into, Is.EqualTo(""), "turns into something there is none of: gone");
            Assert.That(CellMaterials.Common().Of("wood")[CellProperty.Ignites], Is.EqualTo(300), "another world's wood is as it was");
            string notes = string.Join("\n", t.Notes);
            TestContext.Out.WriteLine(notes);
            Assert.That(notes, Does.Contain("passes_heat 7 is out of 0..1; 1 is used"));
            Assert.That(notes, Does.Contain("\"glow\" is not a property"));
            Assert.That(notes, Does.Contain("like \"nothing\""));
            Assert.That(notes, Does.Contain("smoke_of_dreams"));
        }

        [Test]
        public void BlocksAllOneThingKeepNothingAndARoofShadesWhatIsUnderIt()
        {
            var grid = new CellGrid(CellMaterials.Common(), 0, 0, 0, 64, 64, 32);
            grid.GroundUnder((x, y) => 8);
            int stone = grid.Materials.IndexOf("stone");
            // A roof two cells above the ground over 4 × 4 cells.
            for (int x = 20; x < 24; ++x)
                for (int y = 20; y < 24; ++y)
                    grid.SetFace(x, y, 9, CellFace.Up, 0, stone);
            grid.Settle();
            Assert.That(grid.KeptBlocks, Is.EqualTo(1), "only the block with the roof is kept cell by cell");
            Assert.That(grid.KindOf(grid.BlockOf(0, 0, 0)), Is.EqualTo(CellBlockKind.Ground));
            Assert.That(grid.KindOf(grid.BlockOf(0, 0, 20)), Is.EqualTo(CellBlockKind.Sky));
            Assert.That(grid.SkyOver(21, 21, 8), Is.False);
            Assert.That(grid.SkyOver(21, 21, 10), Is.True);
            Assert.That(grid.SkyOver(30, 30, 8), Is.True);
            Assert.That(grid.FillOf(30, 30, 7), Is.EqualTo(grid.Ground));
            Assert.That(grid.CellAt(21.5, 21.5, 9.5, out int cx, out int cy, out int cz) && cx == 21 && cy == 21 && cz == 9, Is.True);
        }

        [Test]
        public void AGridSavedAndReadBackIsTheSame()
        {
            var said = new List<CellMaterialSaid> { new CellMaterialSaid { Id = "reed", Like = "plant" } };
            var materials = CellMaterials.World(said);
            var grid = new CellGrid(materials, 10, -20, 1, 24, 24, 16) { Source = "print-1" };
            grid.GroundUnder((x, y) => 3);
            int reed = materials.IndexOf("reed"), wood = materials.IndexOf("wood");
            grid.SetFill(5, 5, 5, wood);
            for (int x = 0; x < 6; ++x)
                grid.SetFace(x, 6, 4, CellFace.Up, .25, reed);
            grid.Settle();
            var kept = new MemoryStream();
            grid.Save(kept);
            kept.Position = 0;
            var back = CellGrid.Load(kept, materials);
            Assert.That(back.Source, Is.EqualTo("print-1"));
            Assert.That(back.Nx, Is.EqualTo(grid.Nx));
            Assert.That(back.X0, Is.EqualTo(10));
            for (int z = 0; z < 16; ++z)
                for (int y = 0; y < 24; ++y)
                    for (int x = 0; x < 24; ++x)
                    {
                        Assert.That(back.FillOf(x, y, z), Is.EqualTo(grid.FillOf(x, y, z)));
                        Assert.That(back.SkyOver(x, y, z), Is.EqualTo(grid.SkyOver(x, y, z)));
                        Assert.That(back.OpenOf(x, y, z, CellFace.Up, out ushort w1), Is.EqualTo(grid.OpenOf(x, y, z, CellFace.Up, out ushort w2)));
                        Assert.That(w1, Is.EqualTo(w2));
                    }

            // Read against a world that has no reed: its faces are air, and it is said.
            kept.Position = 0;
            var notes = new List<string>();
            var common = CellGrid.Load(kept, CellMaterials.Common(), notes);
            common.OpenOf(2, 6, 4, CellFace.Up, out ushort wall);
            Assert.That(wall, Is.EqualTo(0));
            Assert.That(notes.Single(), Does.Contain("\"reed\""));
        }
    }
}
