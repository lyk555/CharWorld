using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GenerationGame.WorldCells;
using GenerationGame.WorldEco;
using NUnit.Framework;

namespace GenerationGame.WorldEco.Tests
{
    /// <summary>What lives on a town's ground and is only counted (Docs/CreaturesAndVehicles_Plan_20261221.md 6.1, 6.4).</summary>
    public class EcoFieldTests
    {
        const int Year = 28 * 24;

        // The sea to the south (y 0..40), a quay (40..48), a meadow (48..100); 100 metres wide.
        static CellSurface Surface(out CellMaterials materials, Func<int, int, string> what = null)
        {
            materials = CellMaterials.Common();
            var s = new CellSurface(100, 100);
            for (int y = 0; y < 100; ++y)
                for (int x = 0; x < 100; ++x)
                {
                    string m = what?.Invoke(x, y) ?? (y < 40 ? "water" : y < 48 ? "stone" : "plant");
                    if (m == "nothing")
                    {
                        s.Height[y * 100 + x] = float.NaN;
                        continue;
                    }
                    s.Sea[y * 100 + x] = m == "water";
                    s.Material[y * 100 + x] = (ushort)materials.IndexOf(m);
                }
            return s;
        }

        static EcoGround Ground(Func<int, int, string> what = null)
        {
            var s = Surface(out var materials, what);
            return EcoGround.Of(s, materials, 1, 0, 0);
        }

        static EcoHour Weather(int h, int patches)
        {
            var wet = new float[patches];
            for (int p = 0; p < patches; ++p)
                wet[p] = h / 24 % 4 == 0 ? 1 : p % 3 * .1f;
            return new EcoHour { Rain = h / 24 % 4 == 0 ? 1 : 0, Outdoors = 10 + 8 * Math.Sin(h * .01), Wet = wet };
        }

        static byte[] Saved(EcoField f)
        {
            var file = new MemoryStream();
            f.Save(file);
            return file.ToArray();
        }

        [Test]
        public void TheGroundInPatches()
        {
            var g = Ground((x, y) => x >= 80 && y >= 80 ? "nothing" : x >= 60 && x < 64 && y >= 60 && y < 64 ? "water" : x < 6 && y >= 48 ? "earth" : null);
            Assert.That((g.Nx, g.Ny, g.Size), Is.EqualTo((25, 25, 4.0)));
            Assert.That(g.Land[g.At(50, 10)], Is.EqualTo(EcoLand.Water));
            Assert.That(g.Land[g.At(50, 45)], Is.EqualTo(EcoLand.Paved));
            Assert.That(g.Land[g.At(50, 70)], Is.EqualTo(EcoLand.Grass));
            Assert.That(g.Land[g.At(1, 70)], Is.EqualTo(EcoLand.Earth));
            Assert.That(g.Land[g.At(90, 90)], Is.EqualTo(EcoLand.None));
            Assert.That(g.Land[g.At(62, 62)], Is.EqualTo(EcoLand.Paved), "a fountain is no sea");
            int half = g.At(5, 70);
            Assert.That(g.Metres[half * EcoGround.Lands + 1], Is.EqualTo(8), "half of it earth");
            Assert.That(g.Metres[half * EcoGround.Lands], Is.EqualTo(8), "half of it grass");
            Assert.That(g.At(-1, 5), Is.EqualTo(-1));
            Assert.That(g.Round(50, 70, 0), Has.Count.EqualTo(1));
        }

        [Test]
        public void EachLivesWhereItCan()
        {
            var f = new EcoField(Ground());
            for (int h = 0; h < 200; ++h)
                f.Step();
            for (int p = 0; p < f.Ground.Count; ++p)
                if (f.Ground.Land[p] == EcoLand.Water)
                    Assert.That((f.At("grass", p), f.At("rabbit", p), f.At("wolf", p), f.At("rat", p)), Is.EqualTo((0.0, 0.0, 0.0, 0.0)));
                else
                    Assert.That(f.At("cod", p), Is.EqualTo(0));
            Assert.That(f.Many("cod"), Is.GreaterThan(50));
            Assert.That(f.Many("rabbit"), Is.GreaterThan(10));
        }

        [TestCase(true, 1)]
        [TestCase(false, 1)]
        [TestCase(false, 5)]
        public void LeftAlone_NothingDiesOutOrRunsAway(bool open, int seed)
        {
            var f = new EcoField(Ground(), null, seed, new EcoOptions { Open = open });
            var kinds = new[] { "grass", "cod", "rabbit", "rat", "gull", "wolf" };
            double[] first = null;
            for (int year = 0; year < 10; ++year)
            {
                var sum = new double[kinds.Length];
                for (int h = 0; h < Year; ++h)
                {
                    f.Step(Weather(year * Year + h, f.Ground.Count));
                    for (int k = 0; k < kinds.Length; ++k)
                        sum[k] += f.Many(kinds[k]) / Year;
                }
                first = first ?? sum;
                for (int k = 0; k < kinds.Length; ++k)
                    Assert.That(sum[k], Is.InRange(first[k] * .75, first[k] * 1.25), kinds[k] + " in year " + (year + 1));
            }
        }

        [Test]
        public void TheSameCallsGiveTheSame_AndASavedOneGoesOnTheSame()
        {
            var ground = Ground();
            void Go(EcoField f, int from, int to)
            {
                for (int h = from; h < to; ++h)
                {
                    if (h % 24 == 6)
                    {
                        f.Take("cod", ground.Round(40, 20, 15), 12);
                        f.Take("grass", ground.Round(50, 75, 12), 30);
                        f.Put("grain", ground.At(50, 45), 2);
                    }
                    f.Step(Weather(h, ground.Count));
                }
            }
            var a = new EcoField(ground, null, 3);
            var b = new EcoField(ground, null, 3);
            a.SetRule("rabbit", new Level());
            b.SetRule("rabbit", new Level());
            Go(a, 0, 900);
            Go(b, 0, 400);
            string path = TestTemp.File("eco", ".bin");
            using (var file = File.Create(path))
                b.Save(file);
            // (Into one of another seed: the save says which.)
            var c = new EcoField(ground, null, 8);
            c.SetRule("rabbit", new Level());
            using (var file = File.OpenRead(path))
                Assert.That(c.Load(file), Is.True);
            var d = b.Copy();
            d.SetRule("rabbit", new Level());
            Go(b, 400, 900);
            Go(c, 400, 900);
            Go(d, 400, 900);
            Assert.That(Saved(b), Is.EqualTo(Saved(a)));
            Assert.That(Saved(c), Is.EqualTo(Saved(a)), "read back");
            Assert.That(Saved(d), Is.EqualTo(Saved(a)), "copied");
            Assert.That(Saved(new EcoField(ground, null, 4)), Is.Not.EqualTo(Saved(new EcoField(ground, null, 3))), "another seed");
        }

        [Test]
        public void ASaveOfAnotherGround_OrCutShort_IsRefused()
        {
            byte[] saved = Saved(new EcoField(Ground()));
            var other = new EcoField(Ground((x, y) => x < 20 ? "stone" : null));
            byte[] before = Saved(other);
            Assert.That(other.Load(new MemoryStream(saved)), Is.False);
            Assert.That(Saved(other), Is.EqualTo(before));
            var same = new EcoField(Ground(), null, 2);
            before = Saved(same);
            Assert.That(same.Load(new MemoryStream(saved, 0, saved.Length / 2)), Is.False);
            Assert.That(Saved(same), Is.EqualTo(before));
        }

        [Test]
        public void TooManySheepEatAPastureBare_AndItComesBack()
        {
            var ground = Ground();
            double After(int sheep, out EcoField f, out List<int> pasture)
            {
                f = new EcoField(ground);
                pasture = ground.Round(50, 74, 18);
                for (int h = 0; h < Year; ++h)
                {
                    f.Take("grass", pasture, sheep * 1.5 / 24);
                    f.Step();
                }
                return f.Many("grass", pasture);
            }
            // (A thousand square metres: a sixth of the plan's pasture.)
            double none = After(0, out _, out _), few = After(2, out _, out _), many = After(40, out var bare, out var where);
            Assert.That(few, Is.GreaterThan(none * .7));
            Assert.That(many, Is.LessThan(none * .2));
            Assert.That(bare.Many("rabbit", where), Is.LessThan(.5 * new EcoField(ground).Many("rabbit", where)), "nothing left there for the rabbits");
            for (int h = 0; h < 14 * 24; ++h)
                bare.Step();
            Assert.That(bare.ShareAt("grass", where[0]), Is.GreaterThan(.7), "two weeks of spring and summer later");
        }

        [Test]
        public void WhatIsTakenIsWhatWasThere()
        {
            var f = new EcoField(Ground());
            var sea = f.Ground.Round(50, 16, 14);
            Assert.That(f.Against("cod", sea), Is.EqualTo(1).Within(.15));
            double before = f.Many("cod", sea);
            Assert.That(f.Take("cod", sea, 5), Is.EqualTo(5).Within(1e-3));
            Assert.That(f.Many("cod", sea), Is.EqualTo(before - 5).Within(1e-3));
            double got = f.Take("cod", sea, 1e6);
            Assert.That(got, Is.EqualTo((before - 5) / 2).Within(1e-2), "not the last ones");
            Assert.That(f.Against("cod", sea), Is.LessThan(.6));
            Assert.That(f.Take("cod", f.Ground.Round(50, 75, 10), 5), Is.EqualTo(0), "no fish in a meadow");
            Assert.That(f.Take("unicorn", sea, 5), Is.EqualTo(0));
            for (int h = 0; h < 60 * 24; ++h)
                f.Step();
            Assert.That(f.Against("cod", sea), Is.GreaterThan(.9), "they are back");
            // Gone from an island is gone; where the ground goes on, they come in.
            foreach (bool open in new[] { true, false })
            {
                var g = new EcoField(Ground(), null, 1, new EcoOptions { Open = open });
                for (int p = 0; p < g.Ground.Count; ++p)
                    g.Set("rabbit", p, 0);
                for (int h = 0; h < 2 * Year; ++h)
                    g.Step();
                Assert.That(g.Many("rabbit"), open ? Is.GreaterThan(5) : (NUnit.Framework.Constraints.IConstraint)Is.EqualTo(0));
            }
        }

        [Test]
        public void GrainBringsRats()
        {
            var f = new EcoField(Ground());
            int house = f.Ground.At(50, 45);
            var near = f.Ground.Round(50, 45, 12);
            double before = f.Many("rat", near);
            f.Set("grain", house, 100);
            for (int h = 0; h < 7 * 24; ++h)
                f.Step();
            Assert.That(f.Many("rat", near), Is.GreaterThan(before * 3));
            Assert.That(f.At("grain", house), Is.InRange(90, 99.9), "a little of it gone");
        }

        // Neither born nor dying: only a little levelled out.
        sealed class Level : IEcoRule
        {
            public string Work(int count, EcoRuled at, float[] next)
            {
                for (int i = 0; i < count; ++i)
                    next[i] = at.Here[i] * .9f + at.Around[i] * .1f;
                return "";
            }
        }

        sealed class Rule : IEcoRule
        {
            public Func<int, EcoRuled, float[], string> Is;
            public string Work(int count, EcoRuled at, float[] next) => Is(count, at, next);
        }

        [Test]
        public void AKindGoesByARuleOfItsOwn_UntilItFails()
        {
            var f = new EcoField(Ground());
            var plain = new EcoField(Ground());
            int asked = 0;
            f.SetRule("rabbit", new Rule
            {
                Is = (n, at, next) =>
                {
                    ++asked;
                    Assert.That(at.Hour, Is.EqualTo(asked - 1));
                    Assert.That(at.Food.Take(n).Max(), Is.GreaterThan(1), "grass");
                    Assert.That(at.Eaters.Take(n).Max(), Is.GreaterThan(0), "wolves");
                    if (asked == 3)
                        return "it broke";
                    for (int i = 0; i < n; ++i)
                        next[i] = i % 3 == 0 ? float.NaN : i % 3 == 1 ? -1 : 1e30f;
                    return "";
                },
            });
            f.Step();
            f.Step();
            Assert.That(f.StoppedOf("rabbit"), Is.EqualTo(""));
            for (int p = 0; p < f.Ground.Count; ++p)
                Assert.That(f.At("rabbit", p), Is.InRange(0, 3), "held to what is sane");
            f.Step();
            f.Step();
            Assert.That(asked, Is.EqualTo(3));
            Assert.That(f.StoppedOf("rabbit"), Is.EqualTo("it broke"));
            // One that fails at once changes nothing.
            f = new EcoField(Ground());
            f.SetRule("cod", new Rule { Is = (n, at, next) => "no" });
            for (int h = 0; h < 50; ++h)
            {
                f.Step();
                plain.Step();
            }
            Assert.That(Enumerable.Range(0, f.Ground.Count).Select(p => f.At("cod", p)), Is.EqualTo(Enumerable.Range(0, f.Ground.Count).Select(p => plain.At("cod", p))));
        }

        [Test]
        public void AWorldsOwnKinds()
        {
            var said = new EcoKindSaid { Id = "locust", Like = "rabbit", Name = "蝗虫", Foods = new List<EcoFood> { new EcoFood("grass"), new EcoFood("manna") } };
            said.Values["per_hectare"] = 50000;
            said.Values["weight"] = .002;
            said.Values["wings"] = 4;
            said.Values["on_grass"] = 7;
            var kinds = EcoKinds.World(new[] { said, new EcoKindSaid { Id = "elk", Like = "deer" } }, new[] { "grass", "locust", "wolf" });
            Assert.That(kinds.All.Select(k => k.Id), Is.EquivalentTo(new[] { "grass", "locust", "wolf" }));
            Assert.That(kinds.Of("locust")[EcoTrait.OnGrass], Is.EqualTo(1));
            Assert.That(kinds.Of("locust")[EcoTrait.Young], Is.EqualTo(EcoKinds.Common().Of("rabbit")[EcoTrait.Young]));
            foreach (string note in new[] { "wings", "on_grass", "manna", "deer", "wolf eats" })
                Assert.That(kinds.Notes.Any(n => n.Contains(note)), Is.True, note);

            // Taken up while the world goes on: those there were as they stood, the new ones there, the others gone.
            var f = new EcoField(Ground());
            for (int h = 0; h < 100; ++h)
                f.Step();
            double grass = f.Many("grass");
            f.TakeKinds(kinds);
            Assert.That(f.Many("grass"), Is.EqualTo(grass));
            Assert.That(f.Many("locust"), Is.GreaterThan(0));
            Assert.That(f.Many("rabbit"), Is.EqualTo(0));
            f.Step();
        }

        [Test]
        public void LongerSeasonsAreTheSameYearSlower_AndNoSeasonsHold()
        {
            double Rabbits(int days)
            {
                var f = new EcoField(Ground(), null, 1, new EcoOptions { Calendar = new EcoCalendar { Days = new[] { days, days, days, days } } });
                int year = (days == 0 ? 28 : days * 4) * 24;
                double sum = 0;
                for (int h = 0; h < 2 * year; ++h)
                {
                    f.Step();
                    sum += f.Many("rabbit") / (2 * year);
                }
                return sum;
            }
            double usual = Rabbits(7);
            Assert.That(Rabbits(21), Is.EqualTo(usual).Within(usual * .02));
            Assert.That(Rabbits(0), Is.EqualTo(usual).Within(usual * .15));
            var calendar = new EcoCalendar { Days = new[] { 7, 7, 7, 20 }, Starts = 3 };
            Assert.That(calendar.SeasonAt(10), Is.EqualTo(3.5));
            Assert.That(calendar.SeasonAt(20), Is.EqualTo(0));
            Assert.That(calendar.SeasonAt(41), Is.EqualTo(3));
        }

        [Test]
        public void WhateverTheTraits_TheCountsStaySane()
        {
            var dice = new Random(5);
            var ground = Ground();
            for (int round = 0; round < 12; ++round)
            {
                var said = EcoKinds.Common().All.Where(k => !k.Lies).Select(k =>
                {
                    var s = new EcoKindSaid { Id = k.Id };
                    foreach (var t in EcoTrait.All)
                        if (t != EcoTrait.Lies && t != EcoTrait.Roots && dice.NextDouble() < .4)
                            s.Values[t.Name] = dice.NextDouble() < .2 ? t.Least : dice.NextDouble() < .2 ? t.Most : t.Least + (t.Most - t.Least) * Math.Pow(dice.NextDouble(), 4);
                    return s;
                }).ToList();
                var f = new EcoField(ground, EcoKinds.World(said), round);
                for (int h = 0; h < Year; ++h)
                    f.Step();
                foreach (var kind in f.Kinds.All.Where(k => !k.Lies))
                    for (int p = 0; p < ground.Count; ++p)
                    {
                        double v = f.At(kind.Id, p);
                        Assert.That(v >= 0 && v <= 100000 * .0016 * 1.3, Is.True, $"round {round}: {kind.Id} {v}");
                    }
            }
        }

        [Test]
        public void HowWetTheTownsWaterMakesIt()
        {
            var surface = Surface(out var materials);
            var grid = new CellGrid(materials, 0, 0, 0, 100, 100, 8);
            // (A grid's columns are whole blocks: as many as the surface has, or this is no test of it.)
            if (grid.Nx != surface.Nx || grid.Ny != surface.Ny)
            {
                var wider = new CellSurface(grid.Nx, grid.Ny);
                for (int i = 0; i < wider.Height.Length; ++i)
                    wider.Material[i] = (ushort)materials.IndexOf(i / grid.Nx < 40 ? "water" : "earth");
                for (int i = 0; i < wider.Height.Length; ++i)
                    wider.Sea[i] = i / grid.Nx < 40;
                surface = wider;
            }
            var ground = EcoGround.Of(grid, surface);
            var f = new EcoField(ground);
            var water = new CellWater(grid, surface);
            Assert.That(f.Wetness(water).Max(), Is.EqualTo(0));
            water.Step(3 * 3600, 10, 1, false);
            var wet = f.Wetness(water);
            Assert.That(wet[ground.At(50, 70)], Is.GreaterThan(.9));
            Assert.That(wet[ground.At(50, 10)], Is.EqualTo(0));
            for (int h = 0; h < 24; ++h)
                f.Step(new EcoHour { Wet = wet });
            Assert.That(f.MoistAt(ground.At(50, 70)), Is.GreaterThan(.9));
        }
    }
}
