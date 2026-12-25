using System;
using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>The big wild ones met by the player out in the open: they run, they come for somebody alone when starved, they are hurt and killed.</summary>
    public class LifeMetTests
    {
        const string Town = @"
life.weather{ clear = 1 }
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 0} }
life.place{ id = 'h1', name = '王家', kind = 'home', at = {10, 0, 0}, inside = true }
life.person{ id = 'wang', name = '老王', code = 'people/wang', home = 'h1' }
life.habit('wang', { { from = 7, at = 'home', doing = 'home' }, { from = 22, at = 'home', doing = 'sleep' } })
life.goods{ id = 'meat', name = '肉', price = 4, food = true }
";
        const double Noon = 12 * LifeWorld.Hour, Minute = LifeWorld.Minute;

        static (LifeWorld World, LifeCreature Beast) With(string species, double x, double hunger, double from = Noon)
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            var world = new LifeWorld(town, 3, from);
            var c = world.JoinAnimal(new LifeAnimal { Id = species + ".1", Species = species, Herd = LifeWorld.MetHerd, OfTheWorld = true, At = new[] { x, 200.0, 0 } }, new[] { x, 200.0, 0 });
            c.Body.Hunger = hunger;
            return (world, c);
        }

        static void Out(LifeWorld w, double x, double y = 200) => w.PlayerDo(LifeWorld.OutDeed, "", FormattableString.Invariant($"{x},{y},0"));

        static double Away(LifeCreature c, double x, double t) => Math.Sqrt(Math.Pow(c.Body.Where(t)[0] - x, 2) + Math.Pow(c.Body.Where(t)[1] - 200, 2));

        static string[] Did(LifeWorld w, string kind) => w.Events.Where(e => e.Kind == LifeEvent.Kinds.Beast && e.Other == kind).Select(e => e.Doing).ToArray();

        [Test]
        public void ADeerRunsFromWhoeverComesNear()
        {
            var (w, deer) = With("deer", 0, .1);
            Out(w, 60);
            w.Advance(Noon + 5 * Minute);
            Assert.That(deer.Body.Doing, Is.Not.EqualTo("flee"), "nobody near yet");
            double x = deer.Body.Where(w.Now)[0] + 9;
            Out(w, x, deer.Body.Where(w.Now)[1]);
            w.Advance(w.Now + Minute);
            Assert.That(deer.Body.Doing, Is.EqualTo("flee"));
            Assert.That(Away(deer, x, w.Now), Is.GreaterThan(15));
        }

        [Test]
        public void AStarvedWolfGoesForWhoeverIsAloneAFedOneDoesNot()
        {
            foreach (double hunger in new[] { 1.5, .2 })
            {
                var (w, wolf) = With("wolf", 0, hunger, 23 * LifeWorld.Hour);
                for (int i = 0; i < 20 && Did(w, "bit").Length == 0; ++i)
                {
                    Out(w, 30);
                    w.Advance(w.Now + 30);
                }
                Assert.That(Did(w, "bit").Any(x => x.Contains(LifeWorld.PlayerName)), Is.EqualTo(hunger > 1), string.Join("\n", Did(w, "bit")));
                Assert.That(w.BittenOf(LifeWorld.PlayerId) > 0, Is.EqualTo(hunger > 1));
            }
        }

        [Test]
        public void StruckItWakesAndRunsAndDiesOfEnough()
        {
            var (w, deer) = With("deer", 0, .1, 23.5 * LifeWorld.Hour);
            w.Advance(w.Now + 30 * Minute);
            var at = deer.Body.Where(w.Now);
            Out(w, at[0] + 1, at[1]);
            w.PlayerDo(LifeWorld.StrikeDeed, deer.Id, "");
            w.Advance(w.Now + 20);
            Assert.That(deer.Hurt, Is.GreaterThan(.1));
            Assert.That(deer.Body.Doing, Is.EqualTo("flee"));
            Assert.That(Away(deer, at[0], w.Now) + Math.Abs(deer.Body.Where(w.Now)[1] - at[1]), Is.GreaterThan(20));
            for (int i = 0; i < 6 && !deer.Gone; ++i)
            {
                w.PlayerDo(LifeWorld.StrikeDeed, deer.Id, "6");
                w.Advance(w.Now + 5);
            }
            Assert.That(deer.Gone, Is.True, "run down again and again");
            Assert.That(w.Player.Stock.TryGetValue("meat", out double meat) ? meat : 0, Is.GreaterThan(5));
        }

        [Test]
        public void SomebodysOwnIsNotStruck()
        {
            var (w, _) = With("deer", 0, .1);
            var dog = w.JoinAnimal(new LifeAnimal { Id = "dog", Species = "dog", Owner = "wang", Home = "h1" });
            w.PlayerDo(LifeWorld.StrikeDeed, "dog", "");
            w.Advance(w.Now + Minute);
            Assert.That(dog.Hurt, Is.Zero);
        }
    }
}
