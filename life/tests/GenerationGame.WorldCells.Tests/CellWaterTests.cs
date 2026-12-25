using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GenerationGame.WorldCells;
using NUnit.Framework;

namespace GenerationGame.WorldCells.Tests
{
    /// <summary>Water on a town's surface (Docs/WorldPhysics_Plan_20261210.md 7.4): rain falls, soaks in, runs off, gathers, dries; snow lies and melts.</summary>
    public class CellWaterTests
    {
        static (float[] Positions, uint[] Indices) Box(double x0, double y0, double z0, double x1, double y1, double z1)
        {
            var p = new List<float>();
            foreach (var (x, y, z) in new[] { (x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1) })
            {
                p.Add((float)x);
                p.Add((float)y);
                p.Add((float)z);
            }
            uint[] i = { 0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7, 0, 1, 5, 0, 5, 4, 2, 3, 7, 2, 7, 6, 1, 2, 6, 1, 6, 5, 3, 0, 4, 3, 4, 7 };
            return (p.ToArray(), i);
        }

        // A street of stone (y 0..3) and a strip of earth beside it (y 3..6) falling two centimetres a metre from x 0 to the sea at x
        // 10; at x 3 a dip five centimetres deep in the street; a stone house x 6..8, y 0..2, three metres high (its flat roof).
        static (CellGrid Grid, CellSurface Surface) Town()
        {
            var m = CellMaterials.Common();
            var cutter = new CellCutter();
            void Add((float[] Positions, uint[] Indices) b, string material) => cutter.Add(b.Positions, b.Indices, 0, b.Indices.Length, m.IndexOf(material), 0);
            for (int x = 0; x < 10; ++x)
            {
                double top = 1 - .02 * x - (x == 3 ? .05 : 0);
                Add(Box(x, 0, 0, x + 1, 3, top), "stone");
                Add(Box(x, 3, 0, x + 1, 6, 1 - .02 * x), "earth");
            }
            Add(Box(10, 0, 0, 12, 6, .2), "earth");
            Add(Box(10, 0, .2, 12, 6, .6), "water");
            Add(Box(6, 0, 0, 8, 2, 3), "stone");
            var grid = cutter.Cut(m, 0, 0, 0, 12, 6, 5);
            return (grid, cutter.CutSurface(grid));
        }

        [Test]
        public void TheSurfaceIsWhatRainFallsOn()
        {
            var (grid, s) = Town();
            int C(int x, int y) => y * grid.Nx + x;
            Assert.That(s.Height[C(0, 1)], Is.EqualTo(1).Within(1e-4));
            Assert.That(s.Height[C(3, 1)], Is.EqualTo(.89).Within(1e-4), "the dip");
            Assert.That(s.Height[C(6, 1)], Is.EqualTo(3).Within(1e-4), "the roof");
            Assert.That(s.Material[C(1, 4)], Is.EqualTo(grid.Materials.IndexOf("earth")));
            Assert.That(s.Sea[C(11, 1)], Is.True);
            Assert.That(s.Height[C(11, 1)], Is.EqualTo(.6).Within(1e-4));
            var copy = new MemoryStream();
            s.Save(copy);
            copy.Position = 0;
            var back = CellSurface.Load(copy, grid);
            Assert.That(back.Height, Is.EqualTo(s.Height));
            Assert.That(back.Material, Is.EqualTo(s.Material));
        }

        [Test]
        public void RainSoaksIn_RunsOffToTheSea_GathersInTheDip_AndDries()
        {
            var (grid, surface) = Town();
            var water = new CellWater(grid, surface);
            water.Step(3 * 3600, 10, 1, false);
            TestContext.Out.WriteLine("standing, street: " + string.Join(" ", Enumerable.Range(0, 12).Select(x => water.StandingAt(x, 1).ToString("0.0"))));
            TestContext.Out.WriteLine("standing, earth:  " + string.Join(" ", Enumerable.Range(0, 12).Select(x => water.StandingAt(x, 4).ToString("0.0"))));
            TestContext.Out.WriteLine("wet, earth:       " + string.Join(" ", Enumerable.Range(0, 12).Select(x => water.WetAt(x, 4).ToString("0.00"))));
            // Three hours of steady rain is twelve millimetres a square metre; most of it has run into the sea or soaked in.
            Assert.That(water.Litres, Is.LessThan(12 * 10 * 6 * .7), "much of it run into the sea");
            Assert.That(water.StandingAt(3, 1), Is.GreaterThan(10), "the dip in the street holds a puddle");
            Assert.That(water.StandingAt(1, 1), Is.LessThan(2), "the street up the slope only a film running off");
            Assert.That(water.StandingAt(11, 1), Is.EqualTo(0), "the sea takes it");
            Assert.That(water.WetAt(1, 1), Is.GreaterThan(.95), "the street is wet");
            Assert.That(water.WetAt(1, 4), Is.GreaterThan(.95), "and the earth soaked");
            Assert.That(water.StandingAt(6, 1) + water.StandingAt(7, 1), Is.LessThan(.5), "the roof runs off");
            Assert.That(water.StandingAt(5, 1), Is.GreaterThan(water.StandingAt(4, 1)), "onto the street under its eaves");

            // Dry hours after: the street dries first (it holds little), the earth later; the puddle last (it drains, dries, sinks away).
            water.Step(3 * 3600, 15, 0, false);
            TestContext.Out.WriteLine($"three dry hours: street {water.WetAt(1, 1):0.00}, earth {water.WetAt(1, 4):0.00}, puddle {water.StandingAt(3, 1):0.0} mm");
            Assert.That(water.WetAt(1, 1), Is.LessThan(.05), "the street is dry");
            Assert.That(water.StandingAt(3, 1), Is.GreaterThan(5), "the puddle is still there");
            water.Step(5 * 3600, 15, 0, false);
            TestContext.Out.WriteLine($"a dry day: earth {water.WetAt(1, 4):0.00}, puddle {water.StandingAt(3, 1):0.0} mm");
            Assert.That(water.WetAt(1, 4), Is.LessThan(.5), "the earth is drying");
        }

        [Test]
        public void SnowLies_AndMeltsOverFreezing_SoonerWhereItIsWarm()
        {
            var (grid, surface) = Town();
            var heat = new CellHeat(grid);
            var water = new CellWater(grid, surface, heat);
            water.Step(4 * 3600, -4, 1, true);
            Assert.That(water.SnowAt(1, 1), Is.EqualTo(6).Within(.01), "four hours of snow");
            Assert.That(water.SnowAt(11, 1), Is.EqualTo(0), "none on the sea");
            Assert.That(water.StandingAt(1, 1), Is.EqualTo(0), "none of it melted");
            // A warm cell over the street at x 1 (a chimney's warmth, a fire): the snow there goes first.
            grid.CellAt(1.5, 4.5, 1.05, out int hx, out int hy, out int hz);
            heat.SetSource("warm", hx, hy, hz, .2);
            heat.Step(3 * 3600);
            TestContext.Out.WriteLine($"warmth over the earth at x 1: {heat.ExcessAt(hx, hy, hz):0.0} degrees");
            water.Step(6 * 3600, -1, 0, false);
            Assert.That(water.SnowAt(5, 4), Is.EqualTo(6).Within(.01), "below freezing it lies");
            Assert.That(water.SnowAt(1, 4), Is.LessThan(5), "where it is warm it melts");
            water.Step(24 * 3600, 3, 0, false);
            Assert.That(water.SnowAt(5, 4), Is.LessThan(.01), "a day over freezing melts it all");
        }

        [Test]
        public void TheWaterSavedIsTheWaterRead_AndGoesOnTheSame()
        {
            var (grid, surface) = Town();
            var a = new CellWater(grid, surface);
            a.Step(3600, 2, 1, false);
            a.Step(3600, -2, .5, true);
            var saved = new MemoryStream();
            a.Save(saved);
            saved.Position = 0;
            var b = new CellWater(grid, surface);
            Assert.That(b.Load(saved), Is.True);
            a.Step(5 * 3600, 6, 0, false);
            b.Step(5 * 3600, 6, 0, false);
            for (int y = 0; y < grid.Ny; ++y)
                for (int x = 0; x < grid.Nx; ++x)
                {
                    Assert.That(b.StandingAt(x, y), Is.EqualTo(a.StandingAt(x, y)));
                    Assert.That(b.WetAt(x, y), Is.EqualTo(a.WetAt(x, y)));
                    Assert.That(b.SnowAt(x, y), Is.EqualTo(a.SnowAt(x, y)));
                }
        }
    }
}
