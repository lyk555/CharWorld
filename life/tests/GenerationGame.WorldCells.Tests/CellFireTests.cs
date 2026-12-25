using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GenerationGame.WorldCells;
using NUnit.Framework;

namespace GenerationGame.WorldCells.Tests
{
    /// <summary>
    /// Fire in a town's cells (Docs/WorldPhysics_Plan_20261210.md 7.5, 10 W6): parts catch from the heat of their cells and the glow
    /// round them, burn as their material burns, open what they closed. The cell tool's set of fires (-fire all) has the pictures;
    /// these hold what came of them.
    /// </summary>
    public class CellFireTests
    {
        const int Floor = 1;
        const double Outdoors = 10;

        sealed class Town
        {
            public CellGrid Grid;
            public readonly List<CellPart> Parts = new List<CellPart>();
            public CellHeat Heat;
            public CellFire Fire;

            public CellPart Part(string name) => Fire.Parts.First(p => p.Name == name);
            public List<CellPart> Of(string house) => Fire.Parts.Where(p => p.Name.StartsWith(house + ".", StringComparison.Ordinal)).ToList();
            public int Caught(string house) => Of(house).Count(p => !double.IsNaN(p.Caught));
        }

        [Test]
        public void WhatAWorldSaysTurnsDoes()
        {
            // Stone that crumbles soaked half a day, wood that is ice beside ice, cloth gone by night, plaster that is earth after two days.
            CellMaterialSaid Says(string id, CellChange when, double threshold, string into, string beside = "") => new CellMaterialSaid
            {
                Id = id, Becomes = new List<CellBecomes> { new CellBecomes { When = when, Threshold = threshold, Into = into, Beside = beside } },
            };
            var m = CellMaterials.World(new[] { Says("stone", CellChange.Soaked, 12, ""), Says("wood", CellChange.Beside, 0, "ice", "ice"), Says("cloth", CellChange.Night, 0, ""), Says("plaster", CellChange.Aged, 2, "earth") });
            Assert.That(m.Of("stone").Turns && !m.Of("stone").Burns && !m.Of("water").Turns, Is.True, "the common table's own changes are done elsewhere");
            var t = Land(materials: m);
            CellPart Put(string name, string of, int x, double wet = 0)
            {
                var p = new CellPart { Id = t.Parts.Count, Name = name, X = x, Y = 5, Z = 3, Material = m.IndexOf(of), Kilograms = 10, Wet = wet };
                t.Grid.SetFace(x, 5, 3, CellFace.Up, 0, p.Material);
                p.Closes.Add((x, 5, 3, CellFace.Up));
                t.Parts.Add(p);
                return p;
            }
            CellPart wet = Put("wet", "stone", 2, 1), dry = Put("dry", "stone", 5), beside = Put("beside", "wood", 9), alone = Put("alone", "wood", 12), next = Put("next", "wood", 8),
                tent = Put("tent", "cloth", 16), old = Put("old", "plaster", 20);
            t.Grid.SetFill(10, 5, 3, m.IndexOf("ice"));
            t.Heat = new CellHeat(t.Grid);
            t.Fire = new CellFire(t.Grid, t.Heat, t.Parts) { Hour = 12 };
            void Hours(double n, double hour)
            {
                for (double h = 0; h < n; h += .5)
                {
                    t.Fire.Hour = hour;
                    wet.Wet = 1;
                    t.Fire.Step(1800, Outdoors, 0);
                }
            }
            Hours(6, 12);
            Assert.That((wet.Through, tent.Through), Is.EqualTo((false, false)));
            Assert.That((m[beside.Material].Id, m[next.Material].Id, m[alone.Material].Id), Is.EqualTo(("ice", "ice", "wood")), "it goes from one to the next, not across a gap");
            Assert.That(t.Heat.OpenOf(9, 5, 3, CellFace.Up, out ushort wall) < 1 && wall == m.IndexOf("ice"), Is.True);
            var stream = new MemoryStream();
            t.Fire.Save(stream);
            stream.Position = 0;
            var again = new CellFire(t.Grid, new CellHeat(t.Grid), t.Parts.Select(p => new CellPart { Id = p.Id, X = p.X, Y = p.Y, Z = p.Z, Material = m.IndexOf(p.Name == "tent" ? "cloth" : p.Name == "old" ? "plaster" : p.Name == "wet" || p.Name == "dry" ? "stone" : "wood"), Kilograms = 10, Closes = p.Closes }));
            again.Load(stream);
            Assert.That((again.Part(beside.Id).Material, again.Part(wet.Id).Soaked, again.Part(old.Id).Age), Is.EqualTo((beside.Material, wet.Soaked, old.Age)));
            Hours(7, 22);
            Assert.That((wet.Through, dry.Through, tent.Through), Is.EqualTo((true, false, true)));
            Assert.That(t.Heat.OpenOf(2, 5, 3, CellFace.Up, out _), Is.EqualTo(1), "what it closed is open");
            Assert.That(m[old.Material].Id, Is.EqualTo("plaster"));
            Hours(36, 12);
            Assert.That(m[old.Material].Id, Is.EqualTo("earth"));
        }

        static Town Land(int x = 40, int y = 28, CellMaterials materials = null)
        {
            var grid = new CellGrid(materials ?? CellMaterials.Common(), 0, 0, 0, x, y, 12);
            grid.GroundUnder((px, py) => Floor);
            return new Town { Grid = grid };
        }

        /// <summary>
        /// A house of the cells [x, x + w) × [y, y + d) × [1, 4): walls of a material on the faces round them, a door in the south wall,
        /// a roof of thatch (or tiles on wooden rafters); what can burn is a part: wooden walls, the door, the roof, twenty kilograms of
        /// furniture on each square metre.
        /// </summary>
        static void House(Town t, string id, int x, int y, int w, int d, string walls = "wood", bool tiles = false)
        {
            var m = t.Grid.Materials;
            int wall = m.IndexOf(walls), wood = m.IndexOf("wood"), top = Floor + 2, doorX = x + w / 2;
            void Face(string name, int px, int py, int pz, int ox, int oy, CellFace face, int fx, int fy, int material)
            {
                t.Grid.SetFace(fx, fy, pz, face, 0, material);
                if (m[material][CellProperty.Fuel] <= 0)
                    return;
                var p = new CellPart { Name = name, X = px, Y = py, Z = pz, Across = true, X2 = ox, Y2 = oy, Z2 = pz, Material = material, Kilograms = 18, Exposed = .3 };
                p.Closes.Add((fx, fy, pz, face));
                t.Parts.Add(p);
            }
            for (int k = Floor; k <= top; ++k)
            {
                for (int j = y; j < y + d; ++j)
                {
                    Face($"{id}.w.{j}.{k}", x, j, k, x - 1, j, CellFace.East, x - 1, j, wall);
                    Face($"{id}.e.{j}.{k}", x + w - 1, j, k, x + w, j, CellFace.East, x + w - 1, j, wall);
                }
                for (int i = x; i < x + w; ++i)
                {
                    Face($"{id}.s.{i}.{k}", i, y, k, i, y - 1, CellFace.North, i, y - 1, i == doorX && k < Floor + 2 ? wood : wall);
                    Face($"{id}.n.{i}.{k}", i, y + d - 1, k, i, y + d, CellFace.North, i, y + d - 1, wall);
                }
            }
            for (int i = x; i < x + w; ++i)
                for (int j = y; j < y + d; ++j)
                {
                    t.Grid.SetFace(i, j, top, CellFace.Up, 0, m.IndexOf(tiles ? "ceramic" : "plant_dead"));
                    var roof = tiles
                        ? new CellPart { Material = wood, Kilograms = 12 }
                        : new CellPart { Material = m.IndexOf("plant_dead"), Kilograms = 30, Exposed = 1 };
                    roof.Name = $"{id}.roof.{i}.{j}";
                    roof.X = i;
                    roof.Y = j;
                    roof.Z = top;
                    roof.Across = true;
                    roof.X2 = i;
                    roof.Y2 = j;
                    roof.Z2 = top + 1;
                    roof.Closes.Add((i, j, top, CellFace.Up));
                    t.Parts.Add(roof);
                    t.Parts.Add(new CellPart { Name = $"{id}.stuff.{i}.{j}", X = i, Y = j, Z = Floor, Material = wood, Kilograms = 20 });
                }
        }

        static void Start(Town t, bool parallel = true, CellFireOptions options = null)
        {
            t.Grid.Settle();
            for (int i = 0; i < t.Parts.Count; ++i)
                t.Parts[i].Id = i;
            t.Heat = new CellHeat(t.Grid, new CellHeatOptions { Parallel = parallel });
            t.Fire = new CellFire(t.Grid, t.Heat, t.Parts, options);
        }

        static void Burn(Town t, double hours, double rain = 0, Action<int> everyMinute = null)
        {
            for (int minute = 1; minute <= hours * 60; ++minute)
            {
                everyMinute?.Invoke(minute);
                t.Fire.Step(60, Outdoors, rain);
            }
        }

        [Test]
        public void ALampKnockedOverBurnsAWoodenHouseDownAndItIsNoHotterThanFlames()
        {
            var t = Land();
            House(t, "a", 10, 10, 5, 5);
            Start(t);
            Assert.That(t.Fire.Light(t.Part("a.stuff.12.12").Id), Is.True);
            double hottest = 0;
            int lateAll = -1;
            Burn(t, 3, everyMinute: minute =>
            {
                for (int x = 8; x < 17; ++x)
                    for (int y = 8; y < 17; ++y)
                        for (int z = Floor; z < 6; ++z)
                            hottest = Math.Max(hottest, t.Heat.ExcessAt(x, y, z));
                if (lateAll < 0 && t.Caught("a") == t.Of("a").Count)
                    lateAll = minute;
            });
            TestContext.Out.WriteLine($"all caught by minute {lateAll}; hottest {hottest + Outdoors:0}°");
            Assert.That(t.Caught("a"), Is.EqualTo(t.Of("a").Count), "the whole house caught");
            Assert.That(lateAll, Is.InRange(4, 30), "a small flame first, the room going up all at once some minutes later");
            Assert.That(t.Of("a").Where(p => p.Name.Contains(".roof.")).All(p => p.Through), Is.True, "the roof burnt through");
            Assert.That(hottest + Outdoors, Is.InRange(700, t.Fire.Options.Flame + 40), "a room on fire is as hot as its flames, no hotter");
            Assert.That(t.Fire.Burning, Is.EqualTo(0), "burnt out in three hours");
        }

        [Test]
        public void OneThreadAndManyBurnTheSame()
        {
            Town Run(bool parallel)
            {
                var t = Land();
                House(t, "a", 6, 10, 5, 5);
                House(t, "b", 13, 10, 5, 5);
                Start(t, parallel);
                t.Fire.Light(t.Part("a.stuff.8.12").Id);
                Burn(t, 1.5);
                return t;
            }
            var one = Run(false);
            var many = Run(true);
            for (int i = 0; i < one.Fire.Parts.Count; ++i)
            {
                CellPart a = one.Fire.Parts[i], b = many.Fire.Parts[i];
                Assert.That((b.Left, b.Wet, b.Material, b.Burning, b.Through), Is.EqualTo((a.Left, a.Wet, a.Material, a.Burning, a.Through)), a.Name);
                Assert.That(b.Caught, Is.EqualTo(a.Caught).Or.NaN, a.Name);
            }
            for (int x = 0; x < 40; ++x)
                for (int y = 0; y < 28; ++y)
                    for (int z = 0; z < 12; ++z)
                        Assert.That(many.Heat.ExcessAt(x, y, z), Is.EqualTo(one.Heat.ExcessAt(x, y, z)));
            Assert.That(one.Caught("b"), Is.GreaterThan(0), "the fire went from one house to the other");
        }

        [Test]
        public void AStoneHouseKeepsItsFireInAndAWoodenOneSetsTheNextAlight()
        {
            foreach (bool stone in new[] { true, false })
            {
                var t = Land();
                House(t, "a", 8, 10, 6, 5, stone ? "stone" : "wood", tiles: stone);
                House(t, "b", 16, 10, 6, 5, stone ? "stone" : "wood", tiles: stone);
                Start(t);
                t.Fire.Light(t.Part("a.stuff.10.12").Id);
                Burn(t, 4);
                TestContext.Out.WriteLine($"{(stone ? "stone" : "wood")}: a {t.Caught("a")}/{t.Of("a").Count}, b {t.Caught("b")}/{t.Of("b").Count}");
                Assert.That(t.Caught("a"), Is.EqualTo(t.Of("a").Count), "the house the fire was in burnt: its furniture, its rafters, its door");
                if (stone)
                    Assert.That(t.Caught("b"), Is.EqualTo(0), "two metres off, behind stone walls and tiles, the next house is spared");
                else
                    Assert.That(t.Caught("b"), Is.EqualTo(t.Of("b").Count), "two metres between wooden houses with thatch is not enough");
            }
        }

        [Test]
        public void RainKeepsTheFireInTheHouseItStartedIn()
        {
            foreach (double rain in new[] { 0, 1.0 })
            {
                var t = Land();
                House(t, "a", 8, 10, 5, 5);
                House(t, "b", 15, 10, 5, 5);
                Start(t);
                t.Fire.Step(3 * 3600, Outdoors, rain);
                t.Fire.Light(t.Part("a.stuff.10.12").Id);
                Burn(t, 4, rain);
                TestContext.Out.WriteLine($"rain {rain}: a {t.Caught("a")}/{t.Of("a").Count}, b {t.Caught("b")}/{t.Of("b").Count}");
                Assert.That(t.Caught("a"), Is.EqualTo(t.Of("a").Count), "inside, the house is dry: it burns rain or not");
                Assert.That(t.Caught("b"), rain > 0 ? Is.EqualTo(0) : Is.EqualTo(t.Of("b").Count), "the next one's wet roof and walls");
            }
        }

        [Test]
        public void BucketsOnTheNearWallSaveTheNextHouse()
        {
            foreach (bool buckets in new[] { true, false })
            {
                var t = Land();
                House(t, "a", 8, 10, 6, 5);
                House(t, "b", 16, 10, 6, 5);
                Start(t);
                t.Fire.Light(t.Part("a.stuff.10.12").Id);
                Burn(t, 4, everyMinute: minute =>
                {
                    if (!buckets || minute < 5 || minute > 120 || minute % 5 != 0)
                        return;
                    for (int y = 10; y < 15; ++y)
                        for (int z = Floor; z < Floor + 3; ++z)
                            t.Fire.Douse(15, y, z, 20);
                });
                TestContext.Out.WriteLine($"buckets {buckets}: b {t.Caught("b")}/{t.Of("b").Count}");
                Assert.That(t.Caught("b") < t.Of("b").Count / 4, Is.EqualTo(buckets));
            }
        }

        [Test]
        public void TheWindCarriesAFireToTheHouseDownwind()
        {
            var caught = new Dictionary<double, (int West, int East)>();
            var smoke = new Dictionary<double, (double West, double East)>();
            foreach (double way in new[] { 1.0, -1.0 })
            {
                var t = Land(44, 20);
                House(t, "w", 9, 8, 5, 5);
                House(t, "m", 19, 8, 6, 5);
                House(t, "e", 30, 8, 5, 5);
                Start(t);
                var wind = new CellWind(t.Grid);
                wind.Set(way, 0, 8);
                t.Fire.Wind = wind;
                t.Fire.Smoke.Wind = wind;
                t.Fire.Light(t.Part("m.stuff.21.10").Id);
                Burn(t, .5);
                smoke[way] = (Column(t, 15), Column(t, 28));
                Burn(t, 1.5);
                caught[way] = (t.Caught("w"), t.Caught("e"));
                TestContext.Out.WriteLine($"wind toward {(way > 0 ? "east" : "west")}: the west house {t.Caught("w")}, the middle {t.Caught("m")}/{t.Of("m").Count}, the east {t.Caught("e")}, by sparks {t.Fire.SparksCaught}; smoke half an hour in a street west {smoke[way].West:0.0}, east {smoke[way].East:0.0}");
            }
            Assert.That(caught[1].East, Is.GreaterThan(caught[1].West), "blowing east: the east house is the one it reaches");
            Assert.That(caught[-1].West, Is.GreaterThan(caught[-1].East), "blowing west: the west one");
            Assert.That(smoke[1].East, Is.GreaterThan(smoke[1].West), "the smoke goes with it");
            Assert.That(smoke[-1].West, Is.GreaterThan(smoke[-1].East));
        }

        static double Column(Town t, int x)
        {
            double sum = 0;
            for (int y = 0; y < t.Grid.Ny; ++y)
                for (int z = 0; z < t.Grid.Nz; ++z)
                    sum += t.Fire.Smoke.At(x, y, z);
            return Math.Round(sum, 2);
        }

        [Test]
        public void ABucketWetsWhatItHits_TheRestRunsOff()
        {
            var t = Land();
            House(t, "a", 8, 10, 6, 5);
            Start(t);
            var wall = t.Of("a").First(p => p.Across);
            double empty = t.Fire.Douse(2, 2, Floor, 10);
            Assert.That(empty, Is.EqualTo(10 * (1 - t.Fire.Options.ThrownBoils)).Within(1e-9), "on nothing: all but what boils runs off");
            double first = t.Fire.Douse(wall.X, wall.Y, wall.Z, 10);
            Assert.That(wall.Wet, Is.GreaterThan(0));
            Assert.That(first, Is.LessThan(empty), "a dry wall soaks some up");
            for (int i = 0; i < 40; ++i)
                t.Fire.Douse(wall.X, wall.Y, wall.Z, 10);
            Assert.That(t.Fire.Douse(wall.X, wall.Y, wall.Z, 10), Is.EqualTo(empty).Within(1e-9), "soaked: it all runs off");
        }

        [Test]
        public void DryGrassCarriesAFireRoundAndWetGrassDoesNot()
        {
            foreach (bool wet in new[] { false, true })
            {
                var t = Land(40, 40);
                int grass = t.Grid.Materials.IndexOf(wet ? "plant" : "plant_dead");
                for (int y = 2; y < 38; ++y)
                    for (int x = 2; x < 38; ++x)
                        t.Parts.Add(new CellPart { Name = $"grass.{x}.{y}", X = x, Y = y, Z = Floor, Material = grass, Kilograms = 1.2, Exposed = 1, Wet = wet ? .8 : 0 });
                t.Parts.Add(new CellPart { Name = "fire", X = 20, Y = 20, Z = Floor, Material = t.Grid.Materials.IndexOf("wood"), Kilograms = 60, Exposed = 1 });
                Start(t);
                t.Fire.Light(t.Part("fire").Id);
                Burn(t, 3);
                int caught = t.Fire.Parts.Count(p => p.Name.StartsWith("grass", StringComparison.Ordinal) && !double.IsNaN(p.Caught));
                if (wet)
                {
                    Assert.That(caught, Is.LessThan(10), "grass soaked by rain takes the fire's heat, and the fire goes out");
                    continue;
                }
                Assert.That(caught, Is.EqualTo(36 * 36), "dry grass burns to the edges");
                // Round, not along the grid: twelve metres along a row and twelve corner-ways come about together.
                double along = (t.Part("grass.32.20").Caught + t.Part("grass.8.20").Caught + t.Part("grass.20.32").Caught + t.Part("grass.20.8").Caught) / 4;
                double corner = (t.Part("grass.28.28").Caught + t.Part("grass.12.12").Caught + t.Part("grass.28.12").Caught + t.Part("grass.12.28").Caught) / 4;
                TestContext.Out.WriteLine($"twelve metres along {along / 60:0.0} min, corner-ways (11.3 m) {corner / 60:0.0} min");
                Assert.That(corner / along, Is.InRange(.75, 1.15));
            }
        }

        [Test]
        public void AHearthKeptAsItShouldBeSetsNothingAlight()
        {
            var t = Land();
            House(t, "a", 10, 10, 5, 5);
            Start(t);
            t.Heat.SetSource("hearth", 11, 13, Floor, .25);
            Burn(t, 12);
            Assert.That(t.Caught("a"), Is.EqualTo(0));
            Assert.That(t.Heat.ExcessAt(11, 13, Floor), Is.GreaterThan(5), "the hearth warms its corner");
        }

        [Test]
        public void TheHeatOfAFireIsSavedAndGoesOnTheSame()
        {
            var t = Land();
            House(t, "a", 10, 10, 5, 5);
            Start(t);
            t.Fire.Light(t.Part("a.stuff.12.12").Id);
            Burn(t, 10 / 60.0);
            var kept = new MemoryStream();
            t.Heat.Save(kept);
            var again = new CellHeat(t.Grid, t.Heat.Options);
            kept.Position = 0;
            again.Load(kept);
            for (int i = 0; i < 20; ++i)
            {
                t.Heat.Step(60);
                again.Step(60);
            }
            for (int x = 6; x < 20; ++x)
                for (int y = 6; y < 20; ++y)
                    for (int z = 0; z < 8; ++z)
                        Assert.That(again.ExcessAt(x, y, z), Is.EqualTo(t.Heat.ExcessAt(x, y, z)));
            Assert.That(t.Heat.ExcessAt(12, 12, Floor), Is.GreaterThan(200), "the flames were in what was saved");
        }
    }
}
