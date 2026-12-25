using System;
using System.Linq;
using NUnit.Framework;

namespace GenerationGame.WorldMachines.Tests
{
    public sealed class MachineTests
    {
        readonly Nature _real = NatureReal.World();

        static MachinePart Chain(Nature n, string gift, string laws)
        {
            var p = new MachinePart(n.Gift(gift));
            foreach (string id in laws.Split(' '))
                p = new MachinePart(n.Law(id), p);
            return p;
        }

        MachinePlace Place(double fit)
        {
            var p = new MachinePlace { Fit = fit };
            p.Gifts["stream"] = _real.Gift("stream").At(5886, 3);
            p.Gifts["wind"] = _real.Gift("wind").At(200000, 7);
            return p;
        }

        MachineSum Sum(string gift, string laws, double watts, double bar = 1, double load = 0, double fit = .5) =>
            MachineWorks.Sum(_real, new Machine(Chain(_real, gift, laws)), Place(fit), watts, bar, load);

        /// <summary>Within twice and half of what there was.</summary>
        static void Near(double got, double low, double high) => Assert.That(got, Is.InRange(low / 2, high * 2));

        [Test]
        public void TheRealNatureComesNearMachinesThereWere()
        {
            Near(Sum("stream", "waterwheel gear millstone", 1e5).Gives, 2000, 5000);
            Near(Sum("wind", "sails gear millstone", .6 * Math.PI * 100 * 343).Gives, 5000, 18000);
            // Of the coal's heat, half a per cent in the water lifted; .3 to .63 of engines there were.
            Near(Sum("coal", "grate boiler valve condenser pump", 8e5, .1).Gives / 8e5, .005, .005);
            Near(Sum("wood", "grate boiler valve cylinder crank wheels", 6e5, 3, 2500, .6).Speed * 3.6, 4, 4);
            var horse = Sum("horse", "shafts", 600, 1, 1000);
            Near(horse.Speed, 1, 1);
        }

        [Test]
        public void WhatDoesNothingSaysWhy()
        {
            Assert.That(Sum("wind", "sails wheels", 5000, 1, 250).Why, Is.Not.Empty, "a windmill nailed to the ground goes nowhere");
            Assert.That(Sum("coal", "grate boiler valve cylinder crank wheels", 500, 1, 250).Why, Is.Not.Empty, "too small to move itself");
            Assert.That(MachineWorks.Sum(_real, new Machine(Chain(_real, "wood", "grate")), Place(.5), 1000).Why, Is.Not.Empty);
            Assert.That(Sum("wood", "grate boiler valve cylinder pump", 1e5, 500).Why, Is.Not.Empty, "nothing stands five hundred bar");
            var there = new MachinePlace();
            Assert.That(MachineWorks.Sum(_real, new Machine(Chain(_real, "stream", "waterwheel gear millstone")), there, 1000).Why, Is.Not.Empty, "no stream here");
        }

        [Test]
        public void TruerPartsAndAFlywheelDoMore()
        {
            Assert.That(Sum("coal", "grate boiler valve cylinder pump", 3e5, 3, 0, .9).Gives, Is.GreaterThan(1.5 * Sum("coal", "grate boiler valve cylinder pump", 3e5, 3, 0, .4).Gives));
            Assert.That(Sum("hand", "crank flywheel millstone", 75).Gives, Is.GreaterThan(1.5 * Sum("hand", "crank millstone", 75).Gives));
        }

        [Test]
        public void ASailNeverOutrunsTheWind()
        {
            foreach (double load in new[] { 60.0, 500, 2500 })
                Assert.That(Sum("wind", "sailcart", 50000, 1, load).Speed, Is.LessThan(7));
        }

        [Test]
        public void OffTheGroundOnlyPaddlesGo()
        {
            var n = NatureReal.World();
            n.Laws.Add(new NatureLaw { Id = "up", Name = "陶把热成变轻", Takes = "heat", Gives = "lift", Share = 5, Of = new[] { "stone" } });
            var up = Chain(n, "coal", "grate up");
            var place = new MachinePlace { Fit = .8 };
            Assert.That(MachineWorks.Sum(n, new Machine(Chain(n, "horse", "gin wheels"), up), place, 3000, 1, 250).Why, Is.Not.Empty);
            var hauled = MachineWorks.Sum(n, new Machine(Chain(n, "hauler", "shafts"), up), place, 6000, 1, 500);
            Assert.That(hauled.Why, Is.Empty);
            Assert.That(hauled.Floats, Is.True);
            Assert.That(MachineWorks.Sum(n, new Machine(Chain(n, "coal", "grate boiler valve cylinder crank wheels"), up), place, 100000, 3, 500).Why, Is.Not.Empty);
            var blown = MachineWorks.Sum(n, new Machine(Chain(n, "coal", "grate boiler valve cylinder crank gear paddles"), up), place, 100000, 3, 500);
            Assert.That(blown.Why, Is.Empty);
            Assert.That(blown.Floats && blown.Speed > .5, Is.True);
        }

        [Test]
        public void TheBestSizeIsAsGoodAsTryingThemAll()
        {
            foreach (string laws in new[] { "grate boiler valve cylinder pump", "grate boiler valve cylinder crank wheels" })
            {
                var m = new Machine(Chain(_real, "coal", laws));
                Func<MachineSum, double> worth = s => Math.Min(s.Gives, 6000) / 60 - s.Costs;
                MachineWorks.Best(_real, m, Place(.6), worth, out double got);
                double all = double.MinValue;
                for (double w = 40; w < 3e6; w *= 1.6)
                    foreach (double bar in new[] { .1, .2, .35, .6, 1, 1.6, 2.5, 4, 6, 9 })
                        foreach (double load in new[] { 60.0, 120, 250, 500, 900, 1500, 2500, 4000 })
                        {
                            var s = MachineWorks.Sum(_real, m, Place(.6), w, bar, load);
                            if (s.Why.Length == 0)
                                all = Math.Max(all, worth(s));
                        }
                Assert.That(got, Is.GreaterThan(.97 * all), laws);
            }
        }

        [Test]
        public void WhatIsJoinedWhereItFits()
        {
            var cart = new MachinePart(_real.Law("wheels"), null);
            Assert.That(cart.Open, Is.EqualTo("turn"));
            cart = cart.With(new MachinePart(_real.Law("crank"), null));
            Assert.That(cart.Open, Is.EqualTo("push"));
            Assert.That(cart.Whole, Is.False);
            cart = cart.With(new MachinePart(_real.Gift("hand")));
            Assert.That(cart.Whole, Is.True);
            Assert.That(cart.Key, Is.EqualTo(Chain(_real, "hand", "crank wheels").Key));
        }

        [Test]
        public void TheRealNatureGivesNothingForNothing() => Assert.That(_real.Ring(), Is.Empty);

        [Test]
        public void ARingThatPaysIsFound()
        {
            var n = NatureReal.World();
            n.Kinds.Add(new NatureKind { Id = "k1", Name = "甲劲", Own = true });
            n.Laws.Add(new NatureLaw { Id = "a", Takes = "turn", Gives = "k1", Share = 1.5, Of = new[] { "iron" }, Own = true });
            Assert.That(n.Ring(), Is.Empty, "a law that gives more, and no way back");
            n.Laws.Add(new NatureLaw { Id = "b", Takes = "k1", Gives = "turn", Share = .8, Of = new[] { "iron" }, Own = true });
            var ring = n.Ring();
            Assert.That(ring.Select(l => l.Id), Does.Contain("a").And.Contain("b"));
            for (int i = 0; i < ring.Count; ++i)
                Assert.That(ring[(i + 1) % ring.Count].Takes, Is.EqualTo(ring[i].Gives));
            // And it does pay: round it goes, and more is there than went in.
            var m = new Machine(Chain(n, "hand", "crank a b a b a b a b a b a b flywheel gear millstone"));
            Assert.That(MachineWorks.Sum(n, m, new MachinePlace(), 75).Gives, Is.GreaterThan(75));
        }

        [Test]
        public void ASeedMakesOneNatureAndAnotherSeedAnother()
        {
            string All(long seed)
            {
                var n = NatureMadeUp.World(seed);
                return string.Join("\n", n.Laws.Where(l => l.Own).Select(l => NatureMadeUp.Words(n, l) + l.Tight + l.Most)) + string.Join("\n", n.Gifts.Where(g => g.Own).Select(g => NatureMadeUp.Words(n, g)));
            }
            Assert.That(All(7), Is.EqualTo(All(7)));
            Assert.That(All(7), Is.Not.EqualTo(All(8)));
        }

        [Test]
        public void MadeUpNaturesCanBeComeByAndGiveNothingForNothing()
        {
            for (int seed = 1; seed <= 100; ++seed)
            {
                var n = NatureMadeUp.World(seed);
                Assert.That(n.Laws.Count(l => l.Own), Is.EqualTo(26), "seed " + seed);
                Assert.That(NatureMadeUp.EndsOf(n).Count, Is.GreaterThanOrEqualTo(3), "seed " + seed);
                Assert.That(n.Ring(), Is.Empty, "seed " + seed);
                foreach (var l in n.Laws)
                {
                    Assert.That(n.Kind(l.Takes), Is.Not.Null);
                    Assert.That(n.Kind(l.Gives), Is.Not.Null);
                    Assert.That(l.Of.All(s => n.Stuff(s) != null));
                }
            }
        }

        [Test]
        public void WhatHoldsOnlyAtNightAndOnlyByDayNeverRuns()
        {
            Assert.That(Nature.Time(NatureWhen.Night | NatureWhen.Day), Is.Zero);
            Assert.That(Nature.Time(NatureWhen.Night), Is.EqualTo(.5));
        }

        [Test]
        public void WoodDoesNotStandAFire()
        {
            var n = NatureReal.World();
            n.Laws.Add(new NatureLaw { Id = "h", Name = "木把热成转", Takes = "heat", Gives = "turn", Share = .5, GivesLevel = 100, Of = new[] { "wood" } });
            Assert.That(MachineWorks.Sum(n, new Machine(Chain(n, "wood", "grate h millstone")), new MachinePlace(), 5000).Why, Is.Not.Empty);
            n.Laws.Last().Of = new[] { "wood", "iron" };
            var s = MachineWorks.Sum(n, new Machine(Chain(n, "wood", "grate h millstone")), new MachinePlace(), 5000);
            Assert.That(s.Why, Is.Empty);
            Assert.That(s.Parts.First(p => p.Part.Law?.Id == "h").Of.Id, Is.EqualTo("iron"));
        }
    }
}
