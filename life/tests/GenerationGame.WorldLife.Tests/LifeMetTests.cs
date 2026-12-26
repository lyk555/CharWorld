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

        // A tavern where three drink the whole evening, ten metres by ten, its door to the west; a hen house by it, open, with nobody in it.
        const string Evening = @"
life.weather{ clear = 1 }
life.place{ id = 'tavern', name = '酒馆', kind = 'tavern', building = '酒馆', at = {25, 200, 0}, inside = true, open = {0, 24} }
life.place{ id = 'coop', name = '鸡舍', kind = 'yard', building = '鸡舍', at = {25, 230, 0}, inside = true }
life.goods{ id = 'meat', name = '肉', price = 4, food = true }
for i = 1, 3 do
  life.place{ id = 'h' .. i, kind = 'home', building = 'h' .. i, at = {300 + 20 * i, 0, 0}, inside = true }
  life.person{ id = 'p' .. i, name = '客' .. i, code = 'people/p' .. i, home = 'h' .. i, at = {25, 199 + i, 0} }
  life.habit('p' .. i, { { from = 0, at = 'tavern', doing = 'drink' } })
end
";

        /// <summary>Open ground with the two houses on it: into one and out of it by its door, else straight on (through a house too, if one lies in the way).</summary>
        sealed class TwoHouses : ILifePaths, ILifeHouses
        {
            public double Metres(double[] a, double[] b) => Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]));

            static double Middle(string house) => house == "酒馆" ? 200 : 230;

            public string HouseAt(double[] at) => new[] { "酒馆", "鸡舍" }.FirstOrDefault(h => Math.Abs(at[0] - 25) < 5 && Math.Abs(at[1] - Middle(h)) < 5);

            public double[][] Way(double[] a, double[] b)
            {
                string from = HouseAt(a), to = HouseAt(b);
                double[] Door(string h, double x) => new[] { x, Middle(h), 0 };
                var way = new System.Collections.Generic.List<double[]> { a };
                if (from != to && from != null)
                    way.AddRange(new[] { Door(from, 20.2), Door(from, 19.5) });
                if (from != to && to != null)
                    way.AddRange(new[] { Door(to, 19.5), Door(to, 20.2) });
                way.Add(b);
                return way.ToArray();
            }
        }

        static (LifeWorld World, LifeCreature Beast, TwoHouses Houses) ByTheTavern(string species, double x, double y, double hunger, ulong seed = 3)
        {
            var town = LifeCode.Evaluate(Evening, out string error);
            Assert.That(error, Is.Empty);
            var houses = new TwoHouses();
            var world = new LifeWorld(town, seed, 19 * LifeWorld.Hour, houses);
            world.Advance(world.Now + Minute);
            var c = world.JoinAnimal(new LifeAnimal { Id = species + ".1", Species = species, Herd = LifeWorld.MetHerd, OfTheWorld = true, At = new[] { x, y, 0 } }, new[] { x, y, 0 });
            c.Body.Hunger = hunger;
            return (world, c, houses);
        }

        [Test]
        public void AWolfDoesNotGoInWherePeopleAreNorAmongThem()
        {
            foreach (string species in new[] { "wolf", "deer" })
                foreach (double hunger in new[] { .2, 1.5 })
                    for (ulong seed = 1; seed <= 6; ++seed)
                    {
                        var (w, wolf, houses) = ByTheTavern(species, 8, 200, hunger, seed);
                        var sat = w.StateOf("p1").Where(w.Now);
                        Assert.That(houses.HouseAt(sat), Is.EqualTo("酒馆"), "they sit in it");
                        for (int i = 0, all = 0; i < 8 * 60 && !wolf.Gone; ++i)
                        {
                            w.Advance(w.Now + Minute);
                            var at = wolf.Body.Where(w.Now);
                            int there = new[] { "p1", "p2", "p3" }.Count(p => w.StateOf(p).Doing != "sleep" && houses.HouseAt(w.StateOf(p).Where(w.Now)) == "酒馆");
                            Assert.That(houses.HouseAt(at), Is.Not.EqualTo("酒馆"), $"{species} {hunger} {seed}: {LifeLog.Clock(w.Now)} {wolf.Body.Doing}, {there} there");
                            all = there == 3 ? all + 1 : 0;
                            if (!wolf.Body.Walking && all > 30)
                                Assert.That(Math.Sqrt(Math.Pow(at[0] - 25, 2) + Math.Pow(at[1] - 200, 2)), Is.GreaterThan(8), $"it does not stay by the door: {wolf.Body.Doing}");
                        }
                    }
        }

        [Test]
        public void OneThatIsInTheTavernGoesOut()
        {
            // (As a world kept before this was so may have it: at rest in the middle of the room, people all about.)
            for (ulong seed = 1; seed <= 12; ++seed)
            {
                var (w, wolf, houses) = ByTheTavern("wolf", 24, 200, .3, seed);
                Assert.That(houses.HouseAt(wolf.Body.Where(w.Now)), Is.EqualTo("酒馆"));
                double till = w.Now + 40 * Minute;
                while (w.Now < till && houses.HouseAt(wolf.Body.Where(w.Now)) != null)
                    w.Advance(w.Now + Minute / 2);
                Assert.That(houses.HouseAt(wolf.Body.Where(w.Now)), Is.Null, wolf.Body.Doing);
                // (Till the next noon: by day it sleeps, and where it lives is in there.)
                for (int i = 0; i < 17 * 30; ++i)
                {
                    w.Advance(w.Now + 2 * Minute);
                    Assert.That(houses.HouseAt(wolf.Body.Where(w.Now)), Is.Null, $"and stays out: {LifeLog.Clock(w.Now)} {wolf.Body.Doing}");
                }
            }
        }

        [Test]
        public void StarvedItSlipsIntoAHenHouseLeftOpenFedItDoesNot()
        {
            foreach (double hunger in new[] { 1.4, .7 })
            {
                var (w, wolf, houses) = ByTheTavern("wolf", 0, 245, hunger);
                var hen = w.JoinAnimal(new LifeAnimal { Id = "hen", Species = "hen", Owner = "p1", Home = "coop" }, new[] { 25.0, 230, 0 });
                hen.Shut = true;
                bool inside = false;
                for (int i = 0; i < 240 && !hen.Gone; ++i)
                {
                    w.Advance(w.Now + Minute / 4);
                    inside |= houses.HouseAt(wolf.Body.Where(w.Now)) == "鸡舍";
                }
                Assert.That(inside, Is.EqualTo(hunger > 1), string.Join("\n", Did(w, "died")));
                Assert.That(hen.Gone, Is.EqualTo(hunger > 1));
            }
        }

        [Test]
        public void ARatGoesInAsItAlwaysDid()
        {
            var (w, rat, houses) = ByTheTavern("rat", 15, 200, .2);
            bool inside = false;
            for (int i = 0; i < 12 * 60 && !inside; ++i)
            {
                w.Advance(w.Now + Minute);
                inside = houses.HouseAt(rat.Body.Where(w.Now)) != null;
            }
            Assert.That(inside);
        }

        // The same evening with a wolf of the town's own in the tavern (nobody's; none the player met), from noon on: by day it sleeps.
        static (LifeWorld World, TwoHouses Houses) WithItsOwn(string wolf, ulong seed)
        {
            var town = LifeCode.Evaluate(Evening + "life.place{ id = 'square', kind = 'square', at = {0, 0, 0} }\nlife.animal{ id = 'grey', species = 'wolf', at = {24, 200, 0}, " + wolf + " }", out string error);
            Assert.That(error, Is.Empty);
            var houses = new TwoHouses();
            return (new LifeWorld(town, seed, Noon, houses), houses);
        }

        static bool Within(LifeWorld w, TwoHouses houses) => houses.HouseAt(w.Creature("grey").Body.Where(w.Now)) == "酒馆";

        static int MinutesIn(LifeWorld w, TwoHouses houses)
        {
            int inside = 0;
            for (int i = 0; i < 24 * 60; ++i)
            {
                w.Advance(w.Now + Minute);
                inside += Within(w, houses) ? 1 : 0;
            }
            return inside;
        }

        [Test]
        public void WhereThePlayerIsNotTheWildGoesOnAsItDid()
        {
            for (ulong seed = 1; seed <= 3; ++seed)
            {
                var (w, houses) = WithItsOwn("", seed);
                Assert.That(MinutesIn(w, houses), Is.GreaterThan(200), "it sleeps where it always did");
            }
        }

        [Test]
        public void OneThatLivesThereOrGoesAboutWithSomebodyIsNotKeptOut()
        {
            foreach (string wolf in new[] { "home = 'tavern'", "follows = 'p1'" })
            {
                var (w, houses) = WithItsOwn(wolf, 1);
                w.PlayerAt("square", w.Now);
                Assert.That(MinutesIn(w, houses), Is.GreaterThan(200), wolf);
            }
        }

        [Test]
        public void AsleepInThereItGoesOutAsSoonAsThePlayerComes()
        {
            for (ulong seed = 1; seed <= 4; ++seed)
            {
                var (w, houses) = WithItsOwn("", seed);
                w.Advance(Noon + 2 * LifeWorld.Hour);
                Assert.That(Within(w, houses) && w.Creature("grey").Body.Doing == "sleep");
                w.PlayerAt("square", w.Now);
                w.Advance(w.Now + Minute);
                Assert.That(Within(w, houses), Is.False, w.Creature("grey").Body.Doing);
                Assert.That(MinutesIn(w, houses), Is.Zero, "and stays out");
            }
        }
    }
}
