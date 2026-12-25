using System.IO;
using GenerationGame.WorldCells;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>Water in the residents' world (Docs/WorldPhysics_Plan_20261210.md 7.4, W7): with the cells' surface it rains on the town, snow lies in winter, and it is saved.</summary>
    public class LifeWaterTests
    {
        static string Town(string season, string sky) => $@"
life.calendar{{ week = 7, rest = 7, season = 30, starts = '{season}' }}
life.weather{{ {sky} = 1 }}
life.place{{ id = 'square', name = '广场', kind = 'square', at = {{8, 8, 1}} }}
life.person{{ id = 'hu', name = '老胡', code = 'people/hu', home = 'square' }}
";

        // Flat stone ground a metre up, a house's roof four metres up over x 4..7, y 4..7.
        static CellGrid Grid(bool second = false)
        {
            var m = CellMaterials.Common();
            var grid = new CellGrid(m, 0, 0, 0, 16, 16, 8);
            grid.GroundUnder((x, y) => 1);
            grid.Settle();
            var s = new CellSurface(16, 16);
            for (int y = 0; y < 16; ++y)
                for (int x = 0; x < 16; ++x)
                {
                    bool roof = x >= 4 && x < 8 && y >= 4 && y < 8 || second && x >= 11 && x < 14 && y >= 4 && y < 8;
                    s.Height[y * 16 + x] = roof ? 5 : 1;
                    s.Material[y * 16 + x] = (ushort)m.IndexOf(roof ? "ceramic" : "stone");
                }
            grid.Surface = s;
            return grid;
        }

        [Test]
        public void ATownBuiltOnKeepsItsWater_AndTheNewRoofIsDry()
        {
            var world = new LifeWorld(LifeCode.Evaluate(Town("winter", "clear"), out _), 1, 6 * LifeWorld.Hour);
            world.UseCells(Grid(), null);
            world.Advance(8 * LifeWorld.Hour);
            double lying = world.Water.SnowAt(1, 1);
            Assert.That(lying, Is.GreaterThan(1));
            var fit = world.BeginFit(Grid(second: true), null, null);
            LifeWorld.FitCells(fit);
            world.GoOnWithCells(fit);
            Assert.That(world.Water.SnowAt(1, 1), Is.EqualTo(lying), "the snow lies where it lay");
            Assert.That(world.Water.SnowAt(12, 5), Is.EqualTo(0), "none on the roof built since");
            world.Advance(20 * LifeWorld.Hour);
        }

        [Test]
        public void ItRainsOnTheTown_SnowLiesInWinter_AndTheWaterIsSaved()
        {
            var grid = Grid();
            var town = LifeCode.Evaluate(Town("summer", "rain"), out string error);
            Assert.That(error, Is.Empty);
            var world = new LifeWorld(town, 1, 6 * LifeWorld.Hour);
            world.UseCells(grid, null);
            Assert.That(world.Water, Is.Not.Null);
            Assert.That(world.Water.SnowAt(1, 1), Is.EqualTo(0), "no snow in summer");
            world.Advance(10 * LifeWorld.Hour);
            Assert.That(world.Water.WetAt(1, 1), Is.GreaterThan(.9), "rained on");

            var text = new StringWriter();
            var heat = new MemoryStream();
            world.SaveState(text, heat);
            var back = LifeWorld.LoadState(town, new StringReader(text.ToString()), null, 1, grid, new MemoryStream(heat.ToArray()));
            Assert.That(back.Water.WetAt(1, 1), Is.EqualTo(world.Water.WetAt(1, 1)));
            world.Advance(20 * LifeWorld.Hour);
            back.Advance(20 * LifeWorld.Hour);
            var a = new MemoryStream();
            var b = new MemoryStream();
            world.SaveState(new StringWriter(), a);
            back.SaveState(new StringWriter(), b);
            Assert.That(b.ToArray(), Is.EqualTo(a.ToArray()), "the heat and the water to the last bit");

            var winter = new LifeWorld(LifeCode.Evaluate(Town("winter", "clear"), out _), 1, 6 * LifeWorld.Hour);
            winter.UseCells(grid, null);
            Assert.That(winter.Water.SnowAt(1, 1), Is.EqualTo(LifeWorld.WinterSnowMm).Within(.01), "the season's snow lies in winter");

            var dry = new LifeWorld(town, 1, 6 * LifeWorld.Hour);
            var bare = new CellGrid(CellMaterials.Common(), 0, 0, 0, 16, 16, 8);
            bare.GroundUnder((x, y) => 1);
            bare.Settle();
            dry.UseCells(bare, null);
            Assert.That(dry.Water, Is.Null, "cells without the surface rain falls on: no water");
        }

        [Test]
        public void SnowTheGodSendsLiesWhateverTheSeason_AndMeltsAfter()
        {
            foreach (bool winter in new[] { true, false })
            {
                var world = new LifeWorld(LifeCode.Evaluate(Town("summer", "clear"), out _), 1, 6 * LifeWorld.Hour);
                world.UseCells(Grid(), null);
                world.Advance(22 * LifeWorld.Hour);
                var hands = new LifeHands(() => world) { SetRules = r => world.TakeRules(r) };
                var (ok, error, _) = hands.Run((winter ? "world.time{ season = 'winter' } " : "") + "world.happen{ kind = 'weather', sky = 'snow' }");
                Assert.That(ok, Is.True, error);
                world.Advance(34 * LifeWorld.Hour);
                Assert.That(world.Water.SnowAt(1, 1), Is.GreaterThan(3), "winter " + winter);
                if (winter)
                    continue;
                world.Advance(60 * LifeWorld.Hour);
                Assert.That(world.Water.SnowAt(1, 1), Is.EqualTo(0), "summer melts it");
            }
        }

        [Test]
        public void PeopleOutInTheRainGetWet_UnderARoofTheyDoNot_AndWetClothesAreCold()
        {
            const string code = @"
life.calendar{ week = 7, rest = 7, season = 30, starts = 'autumn' }
life.weather{ rain = 1 }
life.place{ id = 'square', name = '广场', kind = 'square', at = {10, 10, 1} }
life.place{ id = 'porch', name = '廊下', kind = 'square', at = {5.5, 5.5, 1} }
life.person{ id = 'hu', name = '老胡', code = 'people/hu', at = {10, 10, 1} }
life.habit('hu', { { from = 0, at = 'square', doing = 'work' } })
life.person{ id = 'li', name = '小李', code = 'people/li', at = {5.5, 5.5, 1} }
life.habit('li', { { from = 0, at = 'porch', doing = 'work' } })
";
            var town = LifeCode.Evaluate(code, out string error);
            Assert.That(error, Is.Empty);
            var world = new LifeWorld(town, 1, 6 * LifeWorld.Hour);
            world.UseCells(Grid(), null);
            world.Advance(9 * LifeWorld.Hour);
            var hu = world.StateOf("hu");
            var li = world.StateOf("li");
            Assert.That(world.UnderSky(hu), Is.True, "the square is open to the sky");
            Assert.That(world.UnderSky(li), Is.False, "the roof is over the porch");
            Assert.That(hu.Soaked, Is.GreaterThan(.5), "hours in the rain (as far as the world has gone through them for him): wet");
            Assert.That(li.Soaked, Is.EqualTo(0), "under the roof: dry");
            double dryFelt = world.FeltBy(li, world.Now);
            li.Soaked = 1;
            Assert.That(world.FeltBy(li, world.Now), Is.EqualTo(dryFelt - LifeRules.WetChills.Usual).Within(1e-9), "wet clothes are cold");
        }
    }
}
