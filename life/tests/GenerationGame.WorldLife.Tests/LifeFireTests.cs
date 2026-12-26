using System.Collections.Generic;
using System.IO;
using System.Linq;
using GenerationGame.WorldCells;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>Fire in the residents' world (Docs/WorldPhysics_Plan_20261210.md 7.5, W6): set alight, seen, fought, what came of it, saved.</summary>
    public class LifeFireTests
    {
        // Summer, clear. Two wooden houses with thatch a metre apart (胡家, 林家), a stone house with a tiled roof on wooden rafters
        // (石家) eight metres off, a square, a pool by it. Hu and Lin are on the square in the day and home at night; Shi at home; the
        // Shis' three grown children (warm-hearted neighbours) on the square in the day. Hu and Shi are old friends.
        const string Town = @"
life.calendar{ week = 7, rest = 7, season = 30, starts = 'summer' }
life.weather{ clear = 1 }
life.place{ id = 'square', name = '广场', kind = 'square', at = {22, 24, 2} }
life.place{ id = 'h1', name = '胡家', kind = 'home', at = {12, 8, 2}, inside = true, building = 'b1' }
life.place{ id = 'h2', name = '林家', kind = 'home', at = {18, 8, 2}, inside = true, building = 'b2' }
life.place{ id = 'h3', name = '石家', kind = 'home', at = {32, 8, 2}, inside = true, building = 'b3' }
life.person{ id = 'hu', name = '老胡', code = 'people/hu', home = 'h1', money = 5 }
life.habit('hu', { { from = 7, at = 'square', doing = 'chat' }, { from = 18, at = 'home', doing = 'home' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'lin', name = '林嫂', code = 'people/lin', home = 'h2' }
life.habit('lin', { { from = 7, at = 'square', doing = 'chat' }, { from = 18, at = 'home', doing = 'home' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'shi', name = '老石', code = 'people/shi', home = 'h3' }
life.habit('shi', { { from = 7, at = 'home', doing = 'home' }, { from = 22, at = 'home', doing = 'sleep' } })
life.bond('hu', 'shi', .6, '老相识', .6)
for i = 1, 3 do
  life.person{ id = 'shi' .. i, name = '石家老' .. i, code = 'people/shi', home = 'h3', nature = { warm = 1 } }
  life.habit('shi' .. i, { { from = 7, at = 'square', doing = 'chat' }, { from = 20, at = 'home', doing = 'home' }, { from = 22, at = 'home', doing = 'sleep' } })
end
";

        const int Floor = 2, High = 3;

        // (The same town cut again on a box that reaches dx and dy metres further west and south, with what was built since: a wooden
        // house, b4, west of 胡家's; without 林家's when it was taken down.)
        static (CellGrid Grid, CellParts Parts) Cells(int dx = 0, int dy = 0, bool built = false, bool lin = true)
        {
            var m = CellMaterials.Common();
            var grid = new CellGrid(m, -dx, -dy, 0, 48 + dx, 32 + dy, 16);
            grid.GroundUnder((x, y) => Floor);
            // A pool by the square (water to the top of the ground).
            for (int x = 24 + dx; x < 27 + dx; ++x)
                for (int y = 18 + dy; y < 21 + dy; ++y)
                    grid.SetFill(x, y, Floor - 1, m.IndexOf("water"));
            var parts = new CellParts();
            parts.Owners.AddRange(new[] { "b1", "b2", "b3", "b4" });
            if (built)
                House(grid, parts, 3, 2 + dx, 10 + dy, 5, 5, wood: true);
            House(grid, parts, 0, 10 + dx, 10 + dy, 5, 5, wood: true);
            if (lin)
                House(grid, parts, 1, 16 + dx, 10 + dy, 5, 5, wood: true);
            House(grid, parts, 2, 30 + dx, 10 + dy, 5, 5, wood: false);
            grid.Settle();
            return (grid, parts);
        }

        // Walls on the faces round its cells (wood: parts of 18 kg that shut them; stone: shut, no parts), a door two cells high in the
        // middle of the south wall, a roof (thatch over wood; tiles over stone, resting on wooden rafters), 20 kg of things a floor cell.
        static void House(CellGrid grid, CellParts parts, int owner, int x0, int y0, int w, int d, bool wood)
        {
            var m = grid.Materials;
            int wall = m.IndexOf(wood ? "wood" : "stone"), door = x0 + w / 2, top = Floor + High - 1;
            void Wall(int fx, int fy, int z, CellFace face, int ix, int iy, int ox, int oy, bool opening)
            {
                grid.SetFace(fx, fy, z, face, opening ? 1 : 0, opening ? 0 : wall);
                if (!wood || opening)
                    return;
                var p = new CellPart { Id = parts.Parts.Count, Owner = owner, X = ix, Y = iy, Z = z, Across = true, X2 = ox, Y2 = oy, Z2 = z, Material = wall, Kilograms = 18, Exposed = .3,
                                       Mx = (float)grid.X0 + (ix + ox) / 2f + .5f, My = (float)grid.Y0 + (iy + oy) / 2f + .5f, Mz = z + .5f };
                p.Closes.Add((fx, fy, z, face));
                parts.Parts.Add(p);
            }
            for (int z = Floor; z <= top; ++z)
            {
                for (int y = y0; y < y0 + d; ++y)
                {
                    Wall(x0 - 1, y, z, CellFace.East, x0, y, x0 - 1, y, false);
                    Wall(x0 + w - 1, y, z, CellFace.East, x0 + w - 1, y, x0 + w, y, false);
                }
                for (int x = x0; x < x0 + w; ++x)
                {
                    Wall(x, y0 - 1, z, CellFace.North, x, y0, x, y0 - 1, x == door && z < Floor + 2);
                    Wall(x, y0 + d - 1, z, CellFace.North, x, y0 + d - 1, x, y0 + d, false);
                }
            }
            for (int x = x0; x < x0 + w; ++x)
                for (int y = y0; y < y0 + d; ++y)
                {
                    var roof = new CellPart { Id = parts.Parts.Count, Owner = owner, X = x, Y = y, Z = top, Mx = (float)grid.X0 + x + .5f, My = (float)grid.Y0 + y + .5f, Mz = top + .8f };
                    if (wood)
                    {
                        grid.SetFace(x, y, top, CellFace.Up, 0, m.IndexOf("plant_dead"));
                        roof.Across = true;
                        roof.X2 = x;
                        roof.Y2 = y;
                        roof.Z2 = top + 1;
                        roof.Material = m.IndexOf("plant_dead");
                        roof.Kilograms = 30;
                        roof.Exposed = 1;
                        roof.Closes.Add((x, y, top, CellFace.Up));
                        parts.Parts.Add(roof);
                    }
                    else
                    {
                        grid.SetFace(x, y, top, CellFace.Up, 0, m.IndexOf("ceramic"));
                        roof.Material = m.IndexOf("wood");
                        roof.Kilograms = 12;
                        parts.Parts.Add(roof);
                        parts.Rests.Add(new CellRest { X = x, Y = y, Z = top, Face = CellFace.Up, On = new[] { roof.Id } });
                    }
                    parts.Parts.Add(new CellPart { Id = parts.Parts.Count, Owner = owner, X = x, Y = y, Z = Floor, Material = m.IndexOf("wood"), Kilograms = 20, Mx = (float)grid.X0 + x + .5f, My = (float)grid.Y0 + y + .5f, Mz = Floor + .4f });
                }
        }

        static LifeTown TownWithWays(string code = Town)
        {
            var town = LifeCode.Evaluate(code, out string error);
            Assert.That(error, Is.Empty);
            LifeWayIn Way(double x) => new LifeWayIn { Outside = new[] { x, 8.5, Floor }, Inside = new[] { x, 10.8, Floor }, Width = 1 };
            town.TakeWays(new Dictionary<string, List<LifeWayIn>>
            {
                ["b1"] = new List<LifeWayIn> { Way(12.5) }, ["b2"] = new List<LifeWayIn> { Way(18.5) }, ["b3"] = new List<LifeWayIn> { Way(32.5) },
            });
            return town;
        }

        static LifeWorld World(bool parts = true)
        {
            var (grid, cut) = Cells();
            var world = new LifeWorld(TownWithWays(), 1, 4 * LifeWorld.Hour);
            world.UseCells(grid, null, null, parts ? cut : null);
            return world;
        }

        static double At(int day, double hour) => (day - 1) * LifeWorld.Day + hour * LifeWorld.Hour;

        static LifeBlaze Fire(LifeWorld world, string building) => world.Blazes.FirstOrDefault(b => b.Building == building);

        [Test]
        public void AFireSeenAtOnceByPeopleAwakeBurnsLessThanTheSameFireAtNight()
        {
            LifeBlaze Burn(double hour)
            {
                var world = World();
                Assert.That(world.Happen("fire", new LifeHappening { At = "h1" }, out string problem, At(2, hour)), Is.True, problem);
                world.Advance(At(2, hour) + 8 * LifeWorld.Hour);
                TestContext.Out.Write(LifeFireLog.Write(world));
                return Fire(world, "b1");
            }
            var day = Burn(15);
            var night = Burn(2.5);
            Assert.That(day, Is.Not.Null);
            Assert.That(night, Is.Not.Null);
            Assert.That(day.Open || night.Open, Is.False, "both out within eight hours");
            Assert.That(day.Helpers, Does.Contain("hu"), "his own house: he comes with water");
            Assert.That(day.Buckets, Is.GreaterThan(0));
            Assert.That(day.Share, Is.LessThan(night.Share), "found at once and fought, it burns less");
        }

        [Test]
        public void AWindPumpByTheSquareThrowsMoreWaterOnTheFire()
        {
            LifeBlaze Burn(string more)
            {
                var town = TownWithWays(Town.Replace("life.weather{ clear = 1 }", "life.weather{ clear = 0, cloudy = 1, rain = 0, storm = 0, lasts = 72 }") + more);
                var (grid, cut) = Cells();
                var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
                world.UseCells(grid, null, null, cut);
                Assert.That(world.Happen("fire", new LifeHappening { At = "h1" }, out string problem, At(2, 15)), Is.True, problem);
                world.Advance(At(2, 15) + 8 * LifeWorld.Hour);
                TestContext.Out.WriteLine(LifeFireLog.Write(world) + (more.Length > 0 ? world.MachineWords(world.Machines.First()) + $", ran {world.MachineNow("pump").Ran} s" : ""));
                return Fire(world, "b1");
            }
            var hand = Burn("");
            var pumped = Burn("life.machine{ id = 'pump', name = '风力水泵', owner = 'hu', at = 'square', drive = 'wind', parts = { 'sails', 'cam', 'pump' } }\n");
            Assert.That(hand.Open || pumped.Open, Is.False);
            double Rate(LifeBlaze b) => b.Buckets / (b.Ended - b.Began);
            Assert.That(Rate(pumped), Is.GreaterThan(Rate(hand)));
            Assert.That(pumped.Share, Is.LessThanOrEqualTo(hand.Share));
        }

        [Test]
        public void AHouseBurntPastLivingInIsLeftForSomewhereElseAndRepairedAsItWas()
        {
            var world = World();
            world.Happen("fire", new LifeHappening { At = "h1" }, out _, At(2, 2.5));
            world.Advance(At(2, 12));
            var blaze = Fire(world, "b1");
            TestContext.Out.Write(LifeFireLog.Write(world));
            Assert.That(blaze.Open, Is.False);
            Assert.That(blaze.Unlivable, Is.True, "a wooden house with thatch, at night: burnt past living in");
            Assert.That(world.Unlivable("b1"), Is.True);
            Assert.That(world.LodgingOf("hu"), Is.Not.Empty, "he stays somewhere else");
            Assert.That(world.StateOf("hu").Place, Is.Not.EqualTo("h1"));
            // Given the money for the materials, he repairs it, and is back in.
            world.Happen("money", new LifeHappening { Who = "hu", Amount = 100 }, out _, At(2, 13));
            world.Advance(At(12, 12));
            TestContext.Out.Write(LifeFireLog.Write(world));
            var site = world.Sites.Single(s => s.Repair == "b1");
            Assert.That(site.Finished, Is.True, "repaired within ten days");
            Assert.That(world.Unlivable("b1"), Is.False);
            Assert.That(world.LodgingOf("hu"), Is.Empty);
            Assert.That(world.TownFire.Parts.Where(p => p.Owner == 0).All(p => !p.Through && p.Left == 1 && !p.Burning), Is.True, "its parts as they were");
            world.Advance(At(13, 1));
            Assert.That(world.StateOf("hu").Place, Is.EqualTo("h1"), "asleep at home again");
        }

        [Test]
        public void AFireInTheStoneHouseStaysInIt()
        {
            var world = World();
            world.Happen("fire", new LifeHappening { At = "h3" }, out _, At(2, 3));
            world.Advance(At(2, 12));
            TestContext.Out.Write(LifeFireLog.Write(world));
            Assert.That(Fire(world, "b3"), Is.Not.Null);
            Assert.That(Fire(world, "b1") ?? Fire(world, "b2"), Is.Null, "the wooden houses eight metres off did not catch");
        }

        [Test]
        public void SomeoneAskedWithAFireBeforeThemSpeaksOfIt()
        {
            var world = World();
            world.Advance(At(2, 15));
            Assert.That(world.SayAsk("lin", "这里发生什么了").System, Does.Not.Contain("着火"));
            world.Happen("fire", new LifeHappening { At = "h1" }, out _, At(2, 15));
            world.Advance(At(2, 15.2));
            Assert.That(world.TownFire.Burning, Is.GreaterThan(0));
            string told = world.SayAsk("lin", "这里发生什么了").System;
            TestContext.Out.WriteLine(told);
            Assert.That(told, Does.Contain("眼下正着着火：").And.Contain("胡家着火了，你看得见"));
        }

        [Test]
        public void AFireInAHouseTheTownsCodeHasNoPlaceInIsSeenAndFoughtToo()
        {
            // b4 stands, and no life.place is in it.
            var (grid, cut) = Cells(12, 0, built: true);
            var world = new LifeWorld(TownWithWays(), 1, 4 * LifeWorld.Hour);
            world.UseCells(grid, null, null, cut);
            Assert.That(world.Happen("fire", new LifeHappening { At = "b4" }, out string problem, At(2, 15)), Is.True, problem);
            world.Advance(At(2, 15.2));
            var blaze = Fire(world, "b4");
            Assert.That(blaze, Is.Not.Null);
            Assert.That(blaze.Seen, Does.Contain("lin"));
            Assert.That(world.SayAsk("lin", "这里发生什么了").System, Does.Contain("b4着火了"));
            world.Advance(At(3, 6));
            TestContext.Out.Write(LifeFireLog.Write(world));
            Assert.That(blaze.Open, Is.False);
            Assert.That(blaze.Helpers.Count + blaze.Watchers.Count, Is.GreaterThan(0));
        }

        [Test]
        public void AWorldSavedInTheMiddleOfAFireGoesOnTheSame()
        {
            var (grid, cut) = Cells();
            var town = TownWithWays();
            var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            world.UseCells(grid, null, null, cut);
            world.Happen("fire", new LifeHappening { At = "h1" }, out _, At(2, 15));
            world.Advance(At(2, 15.3));
            Assert.That(world.TownFire.Burning, Is.GreaterThan(0), "burning as it is written");
            var text = new StringWriter();
            var heat = new MemoryStream();
            world.SaveState(text, heat);
            var back = LifeWorld.LoadState(town, new StringReader(text.ToString()), null, 1, grid, new MemoryStream(heat.ToArray()), null, cut);
            int from = world.Events.Count, kept = back.Events.Count;
            world.Advance(At(3, 6));
            back.Advance(At(3, 6));
            string Line(LifeEvent e) => $"{e.Time:R} {e.Kind} {e.Person} {e.Place} {e.Doing} {e.Why}";
            Assert.That(back.Events.Skip(kept).Select(Line), Is.EqualTo(world.Events.Skip(from).Select(Line)));
            string Write(LifeWorld w, MemoryStream h)
            {
                var t = new StringWriter();
                w.SaveState(t, h);
                return t.ToString();
            }
            var a = new MemoryStream();
            var b = new MemoryStream();
            Assert.That(Write(back, b), Is.EqualTo(Write(world, a)));
            Assert.That(b.ToArray(), Is.EqualTo(a.ToArray()), "the heat and the fire to the last bit");
        }

        // ── what one can pick up burns where it lies (LifeLoose) ──

        // A crate and a basket built into the stone house's floor (石家), each at the middle of a floor cell.
        static readonly LifeSceneThing Crate = new LifeSceneThing { Id = "crate", Kind = "crate", Object = "b3", X = 31.5, Y = 12.5, Z = Floor };
        static readonly LifeSceneThing Basket = new LifeSceneThing { Id = "basket", Kind = "basket", Object = "b3", X = 32.5, Y = 12.5, Z = Floor };

        static LifeWorld WithCrate(bool moved)
        {
            var world = World();
            world.TakeSceneThings(new[] { Crate, Basket });
            // Carried into 胡家 (the wooden house) the evening before.
            world.Advance(At(1, 20));
            if (moved)
            {
                world.Moved["crate"] = new LifeMovedThing { Id = "crate", Kind = "crate", X = 12.5, Y = 12.5, Z = Floor, Place = "h1", Since = At(1, 20) };
                world.Moved["basket"] = new LifeMovedThing { Id = "basket", Kind = "basket", X = 12.3, Y = 12.7, Z = Floor, Place = "h1", Since = At(1, 20) };
            }
            return world;
        }

        [Test]
        public void ThingsCarriedIntoAHouseThatBurnsBurnWithIt()
        {
            var still = WithCrate(false);
            var moved = WithCrate(true);
            foreach (var w in new[] { still, moved })
            {
                w.Happen("fire", new LifeHappening { At = "h1" }, out _, At(2, 2.5));
                w.Advance(At(2, 7));
            }
            TestContext.Out.Write(LifeFireLog.Write(moved));
            Assert.That(still.TownFire.Parts.Any(CellFire.IsLoose), Is.False, "never moved: part of where they were built");
            Assert.That(still.Moved, Is.Empty, "left in the stone house, they are whole");
            var loose = moved.TownFire.Parts.Where(CellFire.IsLoose).ToDictionary(p => p.Name);
            var crate = loose["thing:crate"];
            Assert.That((crate.X, crate.Y, crate.Z), Is.EqualTo((12, 12, Floor)), "in the cell it was put in");
            Assert.That(double.IsNaN(crate.Caught), Is.False, "it caught with the house");
            Assert.That(crate.Left, Is.LessThan(1));
            // The basket, a kilogram of straw, burnt away (to ash): broken, shown no more.
            Assert.That(moved.Cells.Materials[loose["thing:basket"].Material].Id, Is.EqualTo("ash"));
            Assert.That(moved.Moved["basket"].Broken, Is.True);
            // What the crate weighs went out of the stone house's floor with it.
            var floor = moved.TownFire.In(31, 12, Floor).Single(p => !CellFire.IsLoose(p) && !p.Across);
            Assert.That(floor.Kilograms, Is.EqualTo(20 - 12).Within(1e-9));
            Assert.That(still.TownFire.In(31, 12, Floor).Single(p => !CellFire.IsLoose(p) && !p.Across).Kilograms, Is.EqualTo(20));
            // The next morning the stone house's people fetch the crate back, charred; the basket they get anew two days on.
            moved.Advance(At(4, 8));
            Assert.That(moved.Moved.ContainsKey("crate"), Is.False);
            Assert.That((crate.X, crate.Y), Is.EqualTo((31, 12)), "back where it was built");
            Assert.That(crate.Left, Is.LessThan(1), "as charred as it was");
            Assert.That(moved.Moved.ContainsKey("basket"), Is.False);
            moved.Advance(At(4, 9));
            Assert.That(moved.Cells.Materials[loose["thing:basket"].Material].Id, Is.EqualTo("plant_dead"), "a new one");
            Assert.That(double.IsNaN(loose["thing:basket"].Caught), Is.True);
            Assert.That((loose["thing:basket"].X, loose["thing:basket"].Y), Is.EqualTo((32, 12)));
        }

        [Test]
        public void ACrateCarriedOutOfAHouseBeforeItBurnsIsLeftWhole()
        {
            var world = World();
            world.TakeSceneThings(new[] { new LifeSceneThing { Id = "crate", Kind = "crate", Object = "b1", X = 12.5, Y = 12.5, Z = Floor } });
            // Out on the square, and the house it was built into burns down (nobody puts it back into that).
            world.Advance(At(1, 20));
            world.Moved["crate"] = new LifeMovedThing { Id = "crate", Kind = "crate", X = 22.5, Y = 24.5, Z = Floor, Place = "square", Since = At(1, 20) };
            world.Happen("fire", new LifeHappening { At = "h1" }, out _, At(2, 2.5));
            world.Advance(At(2, 12));
            var crate = world.TownFire.Parts.Single(CellFire.IsLoose);
            Assert.That(crate.Left, Is.EqualTo(1));
            Assert.That(double.IsNaN(crate.Caught), Is.True);
            Assert.That(crate.Exposed, Is.GreaterThan(0), "out under the sky: rained on");
            Assert.That(world.Moved["crate"].Broken, Is.False);
            // Picked up: in nobody's cell.
            world.Moved["crate"].Holder = "hu";
            world.Advance(At(2, 13));
            Assert.That(crate.Lifted, Is.True);
            Assert.That(world.TownFire.In(22, 24, Floor).Contains(crate), Is.False);
        }

        [Test]
        public void ACrateBurningWhenTheWorldIsSavedBurnsOnReadBack()
        {
            var (grid, cut) = Cells();
            var town = TownWithWays();
            var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            world.UseCells(grid, null, null, cut);
            world.TakeSceneThings(new[] { Crate });
            world.Advance(At(2, 8));
            world.Moved["crate"] = new LifeMovedThing { Id = "crate", Kind = "crate", X = 12.5, Y = 12.5, Z = Floor, Place = "h1", Since = At(2, 8) };
            world.Happen("fire", new LifeHappening { At = "h1" }, out _, At(2, 15));
            double t = At(2, 15);
            do
                world.Advance(t += 60);
            while (!world.TownFire.Parts.Single(CellFire.IsLoose).Burning && t < At(2, 17));
            Assert.That(world.TownFire.Parts.Single(CellFire.IsLoose).Burning, Is.True, "the crate caught");
            var text = new StringWriter();
            var heat = new MemoryStream();
            world.SaveState(text, heat);
            var back = LifeWorld.LoadState(town, new StringReader(text.ToString()), null, 1, grid, new MemoryStream(heat.ToArray()), null, cut);
            back.TakeSceneThings(new[] { Crate });
            Assert.That(back.TownFire.Parts.Single(CellFire.IsLoose).Burning, Is.True, "read back alight");
            world.Advance(At(2, 20));
            back.Advance(At(2, 20));
            string Write(LifeWorld w, MemoryStream h)
            {
                var x = new StringWriter();
                w.SaveState(x, h);
                return x.ToString();
            }
            var a = new MemoryStream();
            var b = new MemoryStream();
            Assert.That(Write(back, b), Is.EqualTo(Write(world, a)));
            Assert.That(b.ToArray(), Is.EqualTo(a.ToArray()), "the heat and the fire to the last bit");
            Assert.That(back.TownFire.In(31, 12, Floor).Single(p => !CellFire.IsLoose(p) && !p.Across).Kilograms, Is.EqualTo(8).Within(1e-9), "taken out of the stone house once, not twice");
        }

        // ── the town built on while the world goes on (LifeWorld.GoOnWithCells) ──

        static void GoOn(LifeWorld world, CellGrid grid, CellParts cut, params LifeHearth[] hearths)
        {
            var fit = world.BeginFit(grid, hearths, cut);
            LifeWorld.FitCells(fit);
            world.GoOnWithCells(fit);
        }

        [Test]
        public void ATownCutAgainInTheMiddleOfAFireBurnsOnWhereItBurnt()
        {
            var world = World();
            world.Happen("fire", new LifeHappening { At = "h1" }, out _, At(2, 2.5));
            world.Advance(At(2, 2.5) + 25 * LifeWorld.Minute);
            var before = world.TownFire;
            int burning = before.Burning, through = before.Parts.Count(p => p.Through), events = world.Events.Count;
            Assert.That(burning, Is.GreaterThan(0));
            Assert.That(through, Is.GreaterThan(0), "some of it burnt through already");
            // Where the middle of the house is, as the cells have it.
            double Warm(LifeWorld w, double x, double y, double z) => w.Cells.CellAt(x, y, z, out int cx, out int cy, out int cz) ? w.CellHeat.ExcessAt(cx, cy, cz) : double.NaN;
            double was = Warm(world, 12.5, 12.5, 3.5);

            var (grid, cut) = Cells(10, 5, built: true);
            GoOn(world, grid, cut);
            Assert.That(world.TownFire, Is.Not.SameAs(before));
            Assert.That(world.TownFire.Burning, Is.EqualTo(burning));
            Assert.That(world.TownFire.Parts.Count(p => p.Through), Is.EqualTo(through));
            Assert.That(world.TownFire.BurningParts.All(p => cut.OwnerOf(p) != "b4"), Is.True, "what was built since is whole");
            Assert.That(Warm(world, 12.5, 12.5, 3.5), Is.EqualTo(was), "as hot as it was, in the same place");
            Assert.That(world.Events.Count, Is.EqualTo(events), "nothing is done again");
            var open = world.TownFire.Parts.First(p => p.Through && p.Closes.Count > 0).Closes[0];
            Assert.That(world.CellHeat.OpenOf(open.X, open.Y, open.Z, open.Face, out _), Is.EqualTo(1), "open where it had burnt through");
            world.Advance(At(2, 14));
            Assert.That(Fire(world, "b1").Open, Is.False, "and it goes out as a fire does");
        }

        [Test]
        public void ATownThatLivedOnWithoutItsCellsIsAsBurntAsItWasAndAsWarmAsTheWeather()
        {
            var world = World();
            world.Happen("fire", new LifeHappening { At = "h1" }, out _, At(2, 2.5));
            world.Advance(At(2, 14));
            Assert.That(world.StillAlight, Is.False);
            Assert.That(world.HeatIsOld, Is.False);
            int through = world.TownFire.Parts.Count(p => p.Through);
            Assert.That(through, Is.GreaterThan(0));
            // (With the money for the materials: who asks once a day whether to repair it has no buildings to ask of meanwhile.)
            world.Happen("money", new LifeHappening { Who = "hu", Amount = 100 }, out _, At(2, 13));
            var text = new StringWriter();
            var heat = new MemoryStream();
            world.SaveState(text, heat);

            var town = TownWithWays();
            var back = LifeWorld.LoadState(town, new StringReader(text.ToString()), new StraightRoutes());
            back.TakeTown(town);
            back.WithoutMinds();
            back.LiveYears(At(5, 14));
            Assert.That(back.HeatIsOld, Is.True);
            Assert.That(back.Unlivable("b1"), Is.True, "repaired with its cells, not without");
            Assert.That(back.Sites, Is.Empty);
            var (grid, cut) = Cells();
            Assert.That(back.UseCellsAgain(grid, null, new MemoryStream(heat.ToArray()), null, cut), Is.True);
            back.EcoFromNow();
            var fit = back.BeginFit(grid, null, cut);
            LifeWorld.FitCells(fit);
            back.GoOnWithCells(fit, true);
            Assert.That(back.HeatIsOld, Is.False);
            Assert.That(back.TownFire.Parts.Count(p => p.Through), Is.EqualTo(through), "as burnt as it was");
            back.Advance(At(12, 12));
            Assert.That(back.Sites.Single(s => s.Repair == "b1").Finished, Is.True, "and repaired as ever, now that it is there");
            Assert.That(back.Unlivable("b1"), Is.False);
        }

        [Test]
        public void AFireNobodySeesBurnsAsMuchWithoutItsSmokeAndCanBeBroughtToItsEndAtOnce()
        {
            LifeWorld Lit(double till, bool unseen)
            {
                var world = World();
                world.Happen("fire", new LifeHappening { At = "h1" }, out _, At(2, 2.5));
                world.Advance(At(2, 2.6));
                world.Unseen = unseen;
                world.Advance(till);
                world.Unseen = false;
                return world;
            }
            var (seen, not) = (Lit(At(2, 14), false), Lit(At(2, 14), true));
            Assert.That(not.StillAlight, Is.False);
            Assert.That(Fire(not, "b1").Share, Is.EqualTo(Fire(seen, "b1").Share).Within(.1));
            Assert.That(not.TownFire.Smoke.Blocks, Is.Empty);

            var out_ = Lit(At(2, 2.8), true);
            Assert.That(out_.StillAlight, Is.True);
            int burning = out_.TownFire.Burning, through = out_.TownFire.Parts.Count(p => p.Through);
            Assert.That(burning, Is.GreaterThan(0));
            out_.BurnOut();
            Assert.That(out_.StillAlight, Is.False);
            Assert.That(out_.TownFire.Burning, Is.EqualTo(0));
            Assert.That(out_.TownFire.Parts.Count(p => p.Through), Is.GreaterThan(through), "what burnt has burnt through");
            Assert.That(Fire(out_, "b1").Open, Is.False);
            Assert.That(Fire(out_, "b1").Share, Is.GreaterThan(0));
            Assert.That(out_.News.Any(n => n.Kind == "fire" && n.Text.Contains("火灭了")), Is.True, "and it is told as ever");

            // On without its cells, on the same world: they are there after, as burnt as they were.
            int gone = out_.TownFire.Parts.Count(p => p.Through);
            out_.WithoutMinds();
            out_.LiveWithoutCells(At(4, 14));
            Assert.That(out_.HeatIsOld, Is.True);
            out_.EcoFromNow();
            out_.WindFromNow();
            var (grid, cut) = Cells();
            var fit = out_.BeginFit(grid, null, cut);
            LifeWorld.FitCells(fit);
            out_.GoOnWithCells(fit, true);
            Assert.That(out_.TownFire.Parts.Count(p => p.Through), Is.EqualTo(gone));
            out_.Advance(At(5, 14));
            Assert.That(out_.StillAlight, Is.False, "nothing catches again");
        }

        [Test]
        public void WhatWasBuiltSinceCanBurnAndWhatWasTakenDownIsGone()
        {
            var world = World();
            world.Advance(At(2, 10));
            var (grid, cut) = Cells(10, 5, built: true);
            GoOn(world, grid, cut);
            // Somebody's place in the new house (the residents' agent wrote it after it was built): the same cells, fitted again.
            var town = LifeCode.Evaluate(Town + "life.place{ id = 'h4', name = '新房子', kind = 'home', at = {4, 8, 2}, inside = true, building = 'b4' }", out string error);
            Assert.That(error, Is.Empty);
            LifeWayIn Way(double x) => new LifeWayIn { Outside = new[] { x, 8.5, Floor }, Inside = new[] { x, 10.8, Floor }, Width = 1 };
            town.TakeWays(new Dictionary<string, List<LifeWayIn>>
            {
                ["b1"] = new List<LifeWayIn> { Way(12.5) }, ["b2"] = new List<LifeWayIn> { Way(18.5) }, ["b3"] = new List<LifeWayIn> { Way(32.5) }, ["b4"] = new List<LifeWayIn> { Way(4.5) },
            });
            world.TakeTown(town);
            GoOn(world, grid, cut, new LifeHearth { Building = "b4", X = 4.5, Y = 14, Z = 2 });
            Assert.That(world.HearthsNow.Count(), Is.EqualTo(1), "its hearth is the world's");
            Assert.That(world.Happen("fire", new LifeHappening { At = "h4" }, out string problem, At(2, 11)), Is.True, problem);
            world.Advance(At(2, 11.5));
            Assert.That(Fire(world, "b4"), Is.Not.Null);

            // 林家's house taken down while it burns: that fire is over, the rest goes on.
            world.Happen("fire", new LifeHappening { At = "h2" }, out _, At(2, 11.5));
            world.Advance(At(2, 12));
            Assert.That(Fire(world, "b2")?.Open, Is.True);
            var (after, left) = Cells(10, 5, built: true, lin: false);
            GoOn(world, after, left, new LifeHearth { Building = "b4", X = 4.5, Y = 14, Z = 2 });
            Assert.That(world.TownFire.BurningParts.Any(p => left.OwnerOf(p) == "b2"), Is.False);
            world.Advance(At(3, 4));
            Assert.That(world.Blazes.Any(b => b.Open), Is.False);
        }

        [Test]
        public void AWorldThatWentOnInNewCellsIsSavedAndGoesOnTheSame()
        {
            var world = World();
            world.Happen("fire", new LifeHappening { At = "h1" }, out _, At(2, 15));
            world.Advance(At(2, 15.3));
            var (grid, cut) = Cells(10, 5, built: true);
            GoOn(world, grid, cut);
            world.Advance(At(2, 15.6));
            var text = new StringWriter();
            var heat = new MemoryStream();
            world.SaveState(text, heat);
            var back = LifeWorld.LoadState(TownWithWays(), new StringReader(text.ToString()), null, 1, grid, new MemoryStream(heat.ToArray()), null, cut);
            world.Advance(At(3, 6));
            back.Advance(At(3, 6));
            var a = new MemoryStream();
            var b = new MemoryStream();
            var one = new StringWriter();
            var two = new StringWriter();
            world.SaveState(one, a);
            back.SaveState(two, b);
            Assert.That(two.ToString(), Is.EqualTo(one.ToString()));
            Assert.That(b.ToArray(), Is.EqualTo(a.ToArray()), "the heat and the fire to the last bit");
        }

        [Test]
        public void HowTheLedgerIsAdvancedChangesNothingInAFire()
        {
            var once = World();
            var hourly = World();
            foreach (var w in new[] { once, hourly })
                w.Happen("fire", new LifeHappening { At = "h2" }, out _, At(2, 16.2));
            once.Advance(At(3, 4));
            for (double t = At(1, 5); t <= At(3, 4); t += 17 * LifeWorld.Minute)
                hourly.Advance(t);
            hourly.Advance(At(3, 4));
            string Line(LifeEvent e) => $"{e.Time:R} {e.Kind} {e.Person} {e.Place} {e.Doing} {e.Why}";
            Assert.That(hourly.Events.Select(Line), Is.EqualTo(once.Events.Select(Line)));
            Assert.That(LifeFireLog.Write(hourly), Is.EqualTo(LifeFireLog.Write(once)));
        }

        [Test]
        public void PeopleAtAFireStandOutOfTheHouseTheHelpersKeepAtItAndTheShoutingWakesTheStreet()
        {
            // By day: those who come with water stand at the door, out of the house; those who only watch, out in the street; nobody
            // with a bucket stops to talk or trade there.
            var world = World();
            Assert.That(world.Happen("fire", new LifeHappening { At = "h2" }, out string problem, At(2, 15)), Is.True, problem);
            int atFire = 0, known = 0;
            for (double t = At(2, 15); t <= At(2, 16); t += 2 * LifeWorld.Minute)
            {
                world.Advance(t);
                foreach (var s in world.People)
                {
                    if (s.Walking || s.Doing != "water" && s.Doing != "watch")
                        continue;
                    ++atFire;
                    Assert.That(s.Inside, Is.False, s.Person.Id + " " + s.Doing + ": out of doors");
                    Assert.That(s.To[1], Is.LessThan(10), s.Person.Id + " " + s.Doing + ": south of the house, where its door is");
                    // (The minute after their fire went out they are still at its door, about to go: at no fire.)
                    var at = world.AtFire(s.Person.Id);
                    if (at == null)
                        continue;
                    ++known;
                    Assert.That(at.Value.Bucket, Is.EqualTo(s.Doing == "water"));
                    if (s.Doing == "water")
                        Assert.That(at.Value.Water, Is.Not.Null, "the pool by the square");
                }
            }
            var blaze = Fire(world, "b2");
            TestContext.Out.Write(LifeFireLog.Write(world));
            Assert.That(atFire, Is.GreaterThan(0));
            Assert.That(known, Is.GreaterThan(atFire / 2), "the picture is told where they are about");
            Assert.That(blaze.Helpers, Is.Not.Empty);
            Assert.That(blaze.Watchers.Intersect(blaze.Helpers), Is.Empty, "who helps does not stand and watch");
            Assert.That(blaze.Watchers.All(blaze.Seen.Contains), Is.True);
            double end = double.IsNaN(blaze.Ended) ? double.PositiveInfinity : blaze.Ended;
            Assert.That(world.Talks.Where(k => k.Place == "h2" && k.Time >= blaze.Began && k.Time < end && blaze.Helpers.Contains(k.A) && blaze.Helpers.Contains(k.B)),
                Is.Empty, "no talk between two with buckets at the fire");

            // By night: once anyone knows of it, the shouting wakes everyone asleep within ShoutReach.
            var night = World();
            Assert.That(night.Happen("fire", new LifeHappening { At = "h1" }, out problem, At(2, 2.5)), Is.True, problem);
            night.Advance(At(2, 4));
            var dark = Fire(night, "b1");
            TestContext.Out.Write(LifeFireLog.Write(night));
            Assert.That(dark.Seen, Is.SupersetOf(new[] { "hu", "lin", "shi", "shi1", "shi2", "shi3" }), "the street woken");
        }

        [Test]
        public void MinutesOfTheFireWorkedOutOnAWorkerLeaveTheWorldAsItWas()
        {
            // The game's shown world works each minute of a fire out on a worker, advanced a few seconds a frame; the tools' world where it
            // stands (that it may be advanced in any steps is HowTheLedgerIsAdvancedChangesNothingInAFire).
            var here = World();
            var worker = World();
            worker.AsyncHeat = true;
            int stepped = 0;
            worker.HeatStepped += _ => System.Threading.Interlocked.Increment(ref stepped);
            foreach (var w in new[] { here, worker })
                w.Happen("fire", new LifeHappening { At = "h2" }, out _, At(2, 16.2));
            for (double t = At(1, 5); t <= At(3, 4);)
            {
                here.Advance(t);
                worker.Advance(t);
                Assert.That(worker.TemperatureOf(worker.People.First(), t), Is.EqualTo(here.TemperatureOf(here.People.First(), t)).Or.NaN,
                    "read as the heat stood at the minute's start, whichever way it is worked out");
                t += t >= At(2, 16) && t < At(2, 19) ? 7 : 17 * LifeWorld.Minute;
            }
            here.Advance(At(3, 4));
            worker.Advance(At(3, 4));
            Assert.That(stepped, Is.GreaterThan(60), "told after each step");
            string Line(LifeEvent e) => $"{e.Time:R} {e.Kind} {e.Person} {e.Place} {e.Doing} {e.Why}";
            Assert.That(worker.Events.Select(Line), Is.EqualTo(here.Events.Select(Line)));
            Assert.That(LifeFireLog.Write(worker), Is.EqualTo(LifeFireLog.Write(here)));
            Assert.That(Written(worker), Is.EqualTo(Written(here)), "the state, the heat and the fire to the last bit");
        }

        [Test]
        public void QuietStepsWorkedOutOnAWorkerLeaveTheWorldAsItWas_AndAFireSetMeanwhileCatchesAtItsMinute()
        {
            // The game's shown world works each quiet half hour out on a worker when it comes to its end, taking its heat a minute
            // after (LifeWorld.QuietLag); the tools' world at once, taking it at the same moment. A god's fire set in the middle of a
            // half hour, and one set in the minute after a step's end, while it is being worked out.
            var here = World();
            var worker = World();
            worker.AsyncHeat = true;
            double firstSet = At(1, 15.25), secondSet = At(2, 6) + 20;
            void Set(double t, string place)
            {
                foreach (var w in new[] { here, worker })
                {
                    for (double u = w.Now; u < t; u = System.Math.Min(t, u + 7 * LifeWorld.Minute + 13))
                        w.Advance(u);
                    w.Advance(t);
                    Assert.That(w.Happen("fire", new LifeHappening { At = place }, out string problem, t), Is.True, problem);
                }
                Assert.That(worker.TemperatureOf(worker.People.First(), t), Is.EqualTo(here.TemperatureOf(here.People.First(), t)).Or.NaN);
            }
            Set(firstSet, "h1");
            Set(secondSet, "h3");
            for (double t = secondSet; t <= At(2, 9);)
            {
                here.Advance(t);
                worker.Advance(t);
                Assert.That(worker.TemperatureOf(worker.People.First(), t), Is.EqualTo(here.TemperatureOf(here.People.First(), t)).Or.NaN);
                t += 7 * LifeWorld.Minute + 13;
            }
            here.Advance(At(2, 9));
            worker.Advance(At(2, 9));
            TestContext.Out.WriteLine("blazes: " + string.Join("; ", here.Blazes.Select(b => $"{b.Building} {b.Began / 3600:0.000} h")));
            foreach (var (set, building) in new[] { (firstSet, "b1"), (secondSet, "b3") })
            {
                var blaze = Fire(here, building);
                Assert.That(blaze, Is.Not.Null, building + " caught");
                TestContext.Out.WriteLine($"{building}: set at {set / 3600:0.000} h, caught at {blaze.Began / 3600:0.000} h");
                // Lit at the first whole minute after it is set, seen at the town's next look (every two minutes): as with no worker.
                Assert.That(blaze.Began - set, Is.LessThanOrEqualTo(3 * LifeWorld.Minute), "at its minute, not the half hour's end");
            }
            string Line(LifeEvent e) => $"{e.Time:R} {e.Kind} {e.Person} {e.Place} {e.Doing} {e.Why}";
            Assert.That(worker.Events.Select(Line), Is.EqualTo(here.Events.Select(Line)));
            Assert.That(LifeFireLog.Write(worker), Is.EqualTo(LifeFireLog.Write(here)));
            Assert.That(Written(worker), Is.EqualTo(Written(here)), "the state, the heat and the fire to the last bit");
        }

        [Test]
        public void AWorldWrittenWhileAQuietStepIsWorkedOutGoesOnTheSame()
        {
            // Written in the minute after a quiet half hour's end (its heat worked out, not yet taken: LifeWorld.QuietLag).
            var (grid, cut) = Cells();
            var town = TownWithWays();
            var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            world.UseCells(grid, null, null, cut);
            world.AsyncHeat = true;
            world.Advance(At(1, 18) + 30);
            var text = new StringWriter();
            var heat = new MemoryStream();
            world.SaveState(text, heat);
            var back = LifeWorld.LoadState(town, new StringReader(text.ToString()), null, 1, grid, new MemoryStream(heat.ToArray()), null, cut);
            Assert.That(back.TemperatureOf(back.People.First(), back.Now), Is.EqualTo(world.TemperatureOf(world.People.First(), world.Now)).Or.NaN,
                "read as the heat stood before the step, both");
            int from = world.Events.Count, kept = back.Events.Count;
            world.Advance(At(2, 6));
            back.Advance(At(2, 6));
            string Line(LifeEvent e) => $"{e.Time:R} {e.Kind} {e.Person} {e.Place} {e.Doing} {e.Why}";
            Assert.That(back.Events.Skip(kept).Select(Line), Is.EqualTo(world.Events.Skip(from).Select(Line)));
            Assert.That(Written(back), Is.EqualTo(Written(world)));
        }

        [Test]
        public void AWorldWrittenInTheMiddleOfAMinuteWorkedOnAWorkerGoesOnTheSame()
        {
            var (grid, cut) = Cells();
            var town = TownWithWays();
            var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            world.UseCells(grid, null, null, cut);
            world.AsyncHeat = true;
            world.Happen("fire", new LifeHappening { At = "h1" }, out _, At(2, 15));
            world.Advance(At(2, 15.3) + 25);
            Assert.That(world.TownFire.Burning, Is.GreaterThan(0), "burning as it is written");
            var text = new StringWriter();
            var heat = new MemoryStream();
            world.SaveState(text, heat);
            var back = LifeWorld.LoadState(town, new StringReader(text.ToString()), null, 1, grid, new MemoryStream(heat.ToArray()), null, cut);
            int from = world.Events.Count, kept = back.Events.Count;
            world.Advance(At(3, 6));
            back.Advance(At(3, 6));
            string Line(LifeEvent e) => $"{e.Time:R} {e.Kind} {e.Person} {e.Place} {e.Doing} {e.Why}";
            Assert.That(back.Events.Skip(kept).Select(Line), Is.EqualTo(world.Events.Skip(from).Select(Line)));
            Assert.That(Written(back), Is.EqualTo(Written(world)));
        }

        // A world written: its state and, after it, its heat and fire (as bytes in hexadecimal).
        static string Written(LifeWorld w)
        {
            var text = new StringWriter();
            var heat = new MemoryStream();
            w.SaveState(text, heat);
            return text + "\n" + System.BitConverter.ToString(heat.ToArray());
        }

        [Test]
        public void WithTheTownsPartsAndNoFireEveryDayIsAsItWas()
        {
            var with = World(parts: true);
            var without = World(parts: false);
            with.Advance(At(4, 0));
            without.Advance(At(4, 0));
            string Line(LifeEvent e) => $"{e.Time:R} {e.Kind} {e.Person} {e.Place} {e.Doing} {e.Why}";
            Assert.That(with.Events.Select(Line), Is.EqualTo(without.Events.Select(Line)));
            Assert.That(with.Blazes, Is.Empty);
        }

        [Test]
        public void AFireCannotBePutWhereThereIsNothingToBurnOrNoPhysics()
        {
            var world = World(parts: false);
            Assert.That(world.Happen("fire", new LifeHappening { At = "h1" }, out string problem), Is.False);
            Assert.That(problem, Does.Contain("no fire"));
            var burning = World();
            Assert.That(burning.Happen("fire", new LifeHappening { At = "square" }, out problem), Is.False, "the square is no building");
        }

        // ---- the world's own rules (LifeRules) ----

        static LifeWorld Ruled(string rules, double to)
        {
            var town = TownWithWays();
            town.Rules = LifeRules.Read(rules);
            var (cut, parts) = Cells();
            var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            world.UseCells(cut.With(town.Rules.Materials("")), new LifeHearth[0], null, parts);
            world.Advance(to);
            return world;
        }

        [Test]
        public void WhereWoodDoesNotBurnTheThatchStillDoes()
        {
            var world = Ruled("{ matters: [ { id: 'wood', ignites: 5001 } ] }", 10 * LifeWorld.Hour);
            Assert.That(world.Happen("fire", new LifeHappening { At = "h1" }, out string problem), Is.True, problem);
            world.Advance(14 * LifeWorld.Hour);
            var fire = world.TownFire;
            int wood = world.Cells.Materials.IndexOf("wood");
            Assert.That(fire.Parts.Where(p => p.Material == wood).All(p => double.IsNaN(p.Caught)), Is.True);
            Assert.That(fire.Parts.Count(p => !double.IsNaN(p.Caught)), Is.GreaterThan(0), "the dry thatch of its roof");
        }

        [Test]
        public void TheGodsHandsChangeALawAndTryItOnACopy()
        {
            var world = Ruled("{}", 10 * LifeWorld.Hour);
            var hands = new LifeHands(() => world);
            hands.SetRules = rules => world.TakeRules(rules);
            string Run(string code)
            {
                var (ok, error, receipt) = hands.Run(code);
                Assert.That(ok, Is.True, error);
                return (string)receipt["printed"];
            }
            string Fires(string code) => Run(code + " local t = world.try{ days = .2, happen = { kind = 'fire', at = 'h1' } } return t.fires and t.fires[1] or 'none'");
            string burnt = Fires("");
            Assert.That(burnt, Does.Contain("胡家"));
            Assert.That(world.Blazes, Is.Empty, "the world itself is not touched");
            Assert.That(Run("return world.law{ flame = 40 }"), Is.EqualTo("{flame=40}"));
            Assert.That(world.Town.Rules[LifeRules.Flame], Is.EqualTo(40));
            Assert.That(Fires(""), Does.Contain(" 0% of it burnt"), "a flame no hotter than a warm day sets nothing alight");
            Assert.That(Run("world.law{ flame = 'usual' } return world.laws('flame')[1].value"), Is.EqualTo("900"));
            Assert.That(Run("return world.matter{ id = 'wood', ignites = 5001 }.matter.ignites"), Does.StartWith("5001"));
            Assert.That(Run("return world.matter('wood').name"), Is.EqualTo("木"));
            Assert.That(hands.Run("world.law{ luck = 2 }").Error, Does.Contain("there are wood_minutes"));
        }

        [Test]
        public void AColderWorldIsColdAllTheYearAndGoesOnTheSameReadBack()
        {
            const string Rules = "{ laws: { warmer: -30, hungers: 0, smoke_rises: -1, heat_rises: -1, water_runs: -1 }, matters: [ { id: 'plant_dead', becomes: [ { when: 'below', threshold: -5, into: '' } ] } ] }";
            var world = Ruled(Rules, 9 * LifeWorld.Hour);
            Assert.That(world.OutdoorsAt(world.Now), Is.LessThan(0));
            Assert.That(world.StateOf("hu").Hunger, Is.LessThan(Ruled("{}", 9 * LifeWorld.Hour).StateOf("hu").Hunger), "no hungrier than they began");
            Assert.That(world.TownFire.TurnedCount, Is.GreaterThan(0), "the thatch falls to nothing in the frost");
            Assert.That(world.TownFire.Parts.Any(p => p.Through), Is.True);
            world.Happen("fire", new LifeHappening { At = "h2" }, out _);
            world.Advance(9.5 * LifeWorld.Hour);
            var copy = world.Copy();
            world.Advance(15 * LifeWorld.Hour);
            copy.Advance(15 * LifeWorld.Hour);
            string Now(LifeWorld w)
            {
                var text = new StringWriter();
                var heat = new MemoryStream();
                w.SaveState(text, heat);
                return text + System.Convert.ToBase64String(heat.ToArray());
            }
            Assert.That(Now(copy), Is.EqualTo(Now(world)));
        }

        [Test]
        public void AColdMistComesOffTheStoneAtNightAndIsGoneByDay()
        {
            const string Rules = "{ matters: [ { id: 'wood', becomes: [ { when: 'in', beside: 'mist', threshold: .1, into: 'ice' } ] } ], " +
                                 "drifts: [ { id: 'mist', name: '月雾', from: ['stone'], when: 'night', much: .7, rises: 0, spreads: 2, carried: 0, hours: 1, degrees: -40 } ] }";
            var world = Ruled(Rules, 12 * LifeWorld.Hour);
            var fire = world.TownFire;
            Assert.That(fire.Drifts.Single().Sources, Is.GreaterThan(50));
            double By(double[] at) => (double)new LifeHands(() => world).Call("at", new Newtonsoft.Json.Linq.JArray { new Newtonsoft.Json.Linq.JArray(at) })["mist"];
            double Degrees(double[] at) => (double)new LifeHands(() => world).Call("at", new Newtonsoft.Json.Linq.JArray { new Newtonsoft.Json.Linq.JArray(at) })["degrees"];
            double[] by = { 29.5, 12.5, 2 }, far = { 2.5, 28.5, 2 };
            Assert.That(By(by), Is.EqualTo(0), "by day there is none");
            world.Advance(23 * LifeWorld.Hour);
            Assert.That(By(by), Is.GreaterThan(.2), "off the stone walls");
            Assert.That(Degrees(by), Is.LessThan(Degrees(far) - 5));
            Assert.That(new LifeHands(() => world).Run("return #world.people{ inside = 'mist' }").Receipt["printed"].ToString(), Is.Not.EqualTo("0"), "the Shis in their stone house");
            int ice = world.Cells.Materials.IndexOf("ice");
            Assert.That(fire.Parts.Count(p => p.Material == ice), Is.GreaterThan(0), "wood in it turns to ice");
            var copy = world.Copy();
            world.Advance(36 * LifeWorld.Hour);
            copy.Advance(36 * LifeWorld.Hour);
            Assert.That(By(by), Is.LessThan(.05), "gone hours after dawn");
            string Now(LifeWorld w)
            {
                var text = new StringWriter();
                var heat = new MemoryStream();
                w.SaveState(text, heat);
                return text + System.Convert.ToBase64String(heat.ToArray());
            }
            Assert.That(Now(copy), Is.EqualTo(Now(world)));
        }

        [Test]
        public void ADriftMayGoByARuleOfItsOwn()
        {
            // (It climbs: each cell takes what is under it. At a point by the houses.)
            string Rules(string rule) => "{ drifts: [ { id: 'gold', at: [[26.5, 4.5, 2]], much: 1, rule: '" + rule + "' } ] }";
            var world = Ruled(Rules("return math.max(v * .9, down * .95)"), 9 * LifeWorld.Hour);
            var gold = world.TownFire.Drifts.Single();
            Assert.That(gold.Stopped, Is.Empty);
            Assert.That(world.Cells.CellAt(26.5, 4.5, 2.3, out int x, out int y, out int z), Is.True);
            Assert.That((gold.At(x, y, z) > .8, gold.At(x, y, z + 6) > .5, gold.At(x + 2, y, z)), Is.EqualTo((true, true, 0d)), "straight up, not aside");
            var copy = world.Copy();
            world.Advance(12 * LifeWorld.Hour);
            copy.Advance(12 * LifeWorld.Hour);
            Assert.That(copy.TownFire.Drifts[0].At(x, y, z + 8), Is.EqualTo(world.TownFire.Drifts[0].At(x, y, z + 8)));
            Assert.That(LifeRules.Read(Rules("return nothing.here")).Drifts.Single().Rule, Is.Empty, "one that fails is not taken");
            Assert.That(LifeDriftRule.Problem("local x = v"), Does.Contain("return one"));
            // One that goes wrong later is stopped, and it drifts as smoke does.
            world = Ruled(Rules("if hour > 8 and hour < 11 then return {} end return v"), 10 * LifeWorld.Hour);
            Assert.That(world.RulesStopped.Single(), Does.Contain("gold"));
        }

        [Test]
        public void ADriftFillsWhatItReaches()
        {
            double Thick(double reach)
            {
                var world = Ruled("{ drifts: [ { id: 'fog', at: [[26.5, 4.5, 2]], much: .8, spreads: 1, hours: 2, reach: " + reach + " } ] }", 9 * LifeWorld.Hour);
                Assert.That(world.Cells.CellAt(26.5, 4.5, 2.3, out int x, out int y, out int z), Is.True);
                return world.TownFire.Drifts.Single().At(x + 2, y, z);
            }
            Assert.That(Thick(4), Is.GreaterThan(.1).And.GreaterThan(2 * Thick(0)));
        }
    }
}
