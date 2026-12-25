using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    public class LifeWorldTests
    {
        // A small town: a square, a tavern, a bakery with a counter, a smithy, a shop open only in the morning, five houses.
        const string Town = @"
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'tavern', name = '酒馆', kind = 'tavern', at = {30, 15, 10}, open = {11, 24}, keeper = 'wang' }
life.spot{ id = 'tavern.t1', place = 'tavern', at = {28, 13, 10}, face = 30 }
life.spot{ id = 'tavern.t2', place = 'tavern', at = {29, 12, 10}, face = 30 }
life.place{ id = 'bakery', name = '面包铺', kind = 'bakery', at = {0, -40, 6}, open = {6, 14}, keeper = 'zhou', inside = true }
life.spot{ id = 'bakery.counter', place = 'bakery', at = {1, -41, 6}, face = 170 }
life.place{ id = 'smithy', name = '铁匠铺', kind = 'yard', at = {110, -2, 2} }
life.place{ id = 'shop', name = '杂货铺', kind = 'shop', at = {40, -20, 6}, open = {8, 12}, inside = true }
for i = 1, 5 do life.place{ id = 'h' .. i, kind = 'home', at = {-40 - 10 * i, 10, 15}, inside = true } end

life.person{ id = 'zhou', name = '老周', code = 'people/zhou', home = 'h1', work = 'bakery', nature = { social = .7, diligent = .9 } }
life.habit('zhou', { { from = 5, at = 'work', doing = 'work' }, { from = 8, at = 'bakery.counter', doing = 'work' },
  { from = 14, at = 'home', doing = 'rest' }, { from = 18, at = 'tavern', doing = 'drink' }, { from = 21.5, at = 'home', doing = 'sleep' } })
life.person{ id = 'smith', name = '铁匠', code = 'people/smith', home = 'h2', work = 'smithy', nature = { social = .3, diligent = .7 } }
life.habit('smith', { { from = 6, at = 'bakery', doing = 'eat' }, { from = 6.75, at = 'work', doing = 'work' }, { from = 12, at = 'tavern', doing = 'eat' },
  { from = 13, at = 'work', doing = 'work' }, { from = 19, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'wang', name = '老王', code = 'people/wang', home = 'h3', work = 'tavern', nature = { social = .9 } }
life.habit('wang', { { from = 9, at = 'square', doing = 'walk' }, { from = 11, at = 'tavern.t1', doing = 'work' }, { from = 23.5, at = 'home', doing = 'sleep' } })
life.person{ id = 'widow', name = '寡妇', code = 'people/widow', home = 'h4', nature = { social = .9, curious = .6 } }
life.habit('widow', { { from = 7, at = 'home', doing = 'rest' }, { from = 9, at = 'shop', doing = 'shop' }, { from = 10, at = 'home', doing = 'rest' },
  { from = 15, at = 'shop', doing = 'shop' }, { from = 16, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'boy', name = '阿海', code = 'people/boy', home = 'h5', nature = { curious = 1, social = .6, diligent = .2 } }
life.habit('boy', { { from = 7, at = 'square', doing = 'rest' }, { from = 12, at = 'home', doing = 'rest' }, { from = 23, at = 'home', doing = 'sleep' } })
life.person{ id = 'p1', code = 'people/p1', at = {5, 5, 10}, face = 90 }
";

        static LifeTown MakeTown()
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            return town;
        }

        static LifeWorld Run(ulong seed, int days)
        {
            var world = new LifeWorld(MakeTown(), seed, 4 * LifeWorld.Hour);
            world.Advance(days * LifeWorld.Day);
            return world;
        }

        static string Said(LifeWorld world) => string.Join("\n", world.Events.Select(e => $"{e.Time:0.###} {e.Kind} {e.Person} {e.Other} {e.Place} {e.Doing} {e.Why} {e.Seconds:0.###}"));

        [Test]
        public void TheSameSeedGivesTheSameDays()
        {
            Assert.That(Said(Run(7, 3)), Is.EqualTo(Said(Run(7, 3))));
            Assert.That(Said(Run(7, 3)), Is.Not.EqualTo(Said(Run(8, 3))), "another seed, other days");
        }

        [Test]
        public void ADayLooksLikeTheirDayButNotLikeYesterday()
        {
            var world = Run(3, 4);
            var log = LifeLog.Write(world, 0, 4);
            TestContext.Out.WriteLine(log);
            // The habit shows: in the middle of the morning the baker is at his counter every day, the smith at his forge.
            var morning = new LifeWorld(MakeTown(), 3, 4 * LifeWorld.Hour);
            for (int day = 0; day < 4; ++day)
            {
                morning.Advance(day * LifeWorld.Day + 10 * LifeWorld.Hour);
                Assert.That(morning.StateOf("zhou").Spot, Is.EqualTo("bakery.counter"), $"day {day + 1}");
                Assert.That(morning.StateOf("smith").Place, Is.EqualTo("smithy"), $"day {day + 1}");
            }
            // But days are not copies: some people's days differ from their other days, and some forks were not the habit's.
            int differ = world.Town.People.Where(p => p.Habit.Count > 0)
                .Count(p => Enumerable.Range(1, 3).Select(d => LifeLog.Signature(world, p.Id, d)).Distinct().Count() > 1);
            Assert.That(differ, Is.GreaterThanOrEqualTo(3), log);
            Assert.That(world.Events.Count(e => e.Kind == LifeEvent.Kinds.Go && e.Why != LifeWhy.Habit), Is.GreaterThan(4), log);
            // And the hours wander a little: the baker does not set off at the same minute every day.
            var setOff = Enumerable.Range(1, 3).Select(d => world.Events.First(e => e.Person == "zhou" && e.Kind == LifeEvent.Kinds.Go && LifeWorld.DayOf(e.Time) == d).Time % LifeWorld.Day).ToList();
            Assert.That(setOff.Distinct().Count(), Is.EqualTo(3));
            Assert.That(setOff.Max() - setOff.Min(), Is.LessThan(1.5 * LifeWorld.Hour));
        }

        [Test]
        public void PeopleAreTogetherWhereTheyMeet()
        {
            var world = Run(5, 2);
            var met = world.Events.Where(e => e.Kind == LifeEvent.Kinds.Met).ToList();
            Assert.That(met.Any(e => e.Place == "tavern" && new[] { e.Person, e.Other }.Contains("wang")), "the tavern keeper meets whoever drinks there");
            Assert.That(met.All(e => e.Seconds >= LifeWorld.MeetSeconds));
            Assert.That(met.All(e => e.Person != e.Other));
        }

        [Test]
        public void ANeedTakesOverFreeTime()
        {
            // The boy's habit has no meals in it: hunger has to send him somewhere to eat, and loneliness somewhere with people.
            var world = Run(11, 3);
            var boy = world.Events.Where(e => e.Person == "boy" && e.Kind == LifeEvent.Kinds.Go).ToList();
            Assert.That(boy.Any(e => e.Why == LifeWhy.Hungry && e.Doing == "eat"), string.Join("\n", boy.Select(e => LifeLog.Clock(e.Time) + " " + e.Place + " " + e.Why)));
            Assert.That(world.StateOf("boy").Hunger, Is.LessThan(1.5));
            // Needs stay within their bounds after days.
            foreach (var s in world.People.Where(s => s.Person.Habit.Count > 0))
                Assert.That(new[] { s.Hunger, s.Tired, s.Lonely }, Has.All.InRange(0.0, 1.5));
        }

        [Test]
        public void AShutPlaceSendsThemElsewhere()
        {
            // The widow's afternoon habit is the shop, which shuts at noon.
            var world = Run(2, 2);
            var afternoon = world.Events.Where(e => e.Person == "widow" && e.Kind == LifeEvent.Kinds.Go && LifeWorld.HourOf(e.Time) > 14.5 && LifeWorld.HourOf(e.Time) < 16).ToList();
            Assert.That(afternoon.Any(e => e.Place == "shop"), Is.False);
            Assert.That(world.Events.Any(e => e.Person == "widow" && e.Why == LifeWhy.Closed));
            // In the morning it is open and she goes.
            Assert.That(world.Events.Any(e => e.Person == "widow" && e.Kind == LifeEvent.Kinds.Go && e.Place == "shop"));
        }

        [Test]
        public void ASpotHoldsOnePerson()
        {
            var world = new LifeWorld(MakeTown(), 9, 4 * LifeWorld.Hour);
            for (double t = 4 * LifeWorld.Hour; t < 3 * LifeWorld.Day; t += 5 * LifeWorld.Minute)
            {
                world.Advance(t);
                var taken = world.People.Where(s => s.Spot.Length > 0).GroupBy(s => s.Spot).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
                Assert.That(taken, Is.Empty, LifeLog.Clock(t));
            }
        }

        [Test]
        public void WalkingTakesTimeAndInsideIsOutOfSight()
        {
            var world = new LifeWorld(MakeTown(), 4, 4 * LifeWorld.Hour);
            LifeEvent go = null;
            world.Happened += e => { if (go == null && e.Kind == LifeEvent.Kinds.Go && e.Person == "zhou") go = e; };
            world.Advance(6 * LifeWorld.Hour);
            Assert.That(go, Is.Not.Null);
            Assert.That(go.Seconds, Is.GreaterThan(30), "from his house to the bakery is a walk");
            var during = new LifeWorld(MakeTown(), 4, 4 * LifeWorld.Hour);
            during.Advance(go.Time + go.Seconds / 2);
            var zhou = during.StateOf("zhou");
            Assert.That(zhou.Walking, Is.True);
            var mid = zhou.Where(during.Now);
            Assert.That(mid[0], Is.InRange(Math.Min(zhou.From[0], zhou.To[0]), Math.Max(zhou.From[0], zhou.To[0])));
            during.Advance(go.Time + go.Seconds + 1);
            Assert.That(during.StateOf("zhou").Walking, Is.False);
            // Asleep at home: inside, out of sight.
            during.Advance(LifeWorld.Day + 2 * LifeWorld.Hour);
            Assert.That(during.StateOf("zhou").Inside, Is.True);
            Assert.That(during.StateOf("zhou").Place, Is.EqualTo("h1"));
        }

        /// <summary>Every way goes round by a corner 50 m north of the start: walking follows it and takes its length.</summary>
        sealed class RoundAbout : ILifePaths
        {
            public double Metres(double[] a, double[] b) => throw new InvalidOperationException("the way's length is used");

            public double[][] Way(double[] a, double[] b) => new[] { a, new[] { a[0], a[1] + 50, a[2] }, b };
        }

        [Test]
        public void WalkingFollowsTheWay()
        {
            var world = new LifeWorld(MakeTown(), 4, 4 * LifeWorld.Hour, new RoundAbout());
            LifeEvent go = null;
            world.Happened += e => { if (go == null && e.Kind == LifeEvent.Kinds.Go && e.Person == "zhou") go = e; };
            world.Advance(6 * LifeWorld.Hour);
            // The same day again, stopped while he walks.
            var again = new LifeWorld(MakeTown(), 4, 4 * LifeWorld.Hour, new RoundAbout());
            again.Advance(go.Time + 1);
            var zhou = again.StateOf("zhou");
            Assert.That(zhou.Walking, Is.True);
            double length = zhou.Along[zhou.Along.Length - 1];
            Assert.That(length, Is.GreaterThan(100));
            Assert.That(zhou.Arrive - zhou.Leave, Is.EqualTo(go.Seconds).Within(1e-6));
            Assert.That(length / go.Seconds, Is.InRange(1.15, 1.45), "walked at a walking pace along the whole way");
            // A third of the way along the first leg is straight north of where he set off, not on the line to the bakery.
            double firstLeg = zhou.Along[1];
            var at = zhou.Where(zhou.Leave + (zhou.Arrive - zhou.Leave) * (firstLeg / 3 / length));
            Assert.That(at[0], Is.EqualTo(zhou.From[0]).Within(1e-6));
            Assert.That(at[1], Is.EqualTo(zhou.From[1] + firstLeg / 3).Within(1e-6));
            Assert.That(zhou.Where(zhou.Arrive), Is.EqualTo(zhou.To));
        }

        [Test]
        public void TheClocksPaceLengthensTheWalks()
        {
            // A clock six times as fast as walking: the same walk is six times as long on the ledger.
            var slow = new LifeWorld(MakeTown(), 4, 4 * LifeWorld.Hour);
            var fast = new LifeWorld(MakeTown(), 4, 4 * LifeWorld.Hour, pace: 6);
            slow.Advance(5 * LifeWorld.Hour);
            fast.Advance(5 * LifeWorld.Hour);
            var a = slow.Events.First(e => e.Kind == LifeEvent.Kinds.Go && e.Person == "zhou");
            var b = fast.Events.First(e => e.Kind == LifeEvent.Kinds.Go && e.Person == "zhou");
            Assert.That(b.Time, Is.EqualTo(a.Time));
            Assert.That(b.Seconds, Is.EqualTo(6 * a.Seconds).Within(1e-6));
        }

        [Test]
        public void PeopleJoinAndLeaveWhileItRuns()
        {
            var world = Run(6, 1);
            var town = world.Town;
            var newcomer = new LifePerson { Id = "p9", Code = "people/p9", At = new[] { 1.0, 2, 10 }, HasAt = true, Face = 45, Placed = true };
            var state = world.Join(newcomer);
            Assert.That(state.Where(world.Now), Is.EqualTo(new[] { 1.0, 2, 10 }));
            Assert.That(town.Person("p9"), Is.SameAs(newcomer));
            world.Leave("zhou");
            Assert.That(world.StateOf("zhou"), Is.Null);
            Assert.That(town.Person("zhou"), Is.Null);
            int before = world.Events.Count;
            world.Advance(2 * LifeWorld.Day);
            Assert.That(world.Events.Skip(before).Any(e => e.Person == "zhou" || e.Other == "zhou"), Is.False, "gone for good");
            Assert.That(world.Events.Skip(before).Any(e => e.Person == "smith"), "the others live on");
            Assert.That(world.People.Count(), Is.EqualTo(6));
        }

        [Test]
        public void SomeonePutSomewhereStandsThere()
        {
            var world = Run(1, 2);
            var p1 = world.StateOf("p1");
            Assert.That(p1.Where(world.Now), Is.EqualTo(new[] { 5.0, 5, 10 }));
            Assert.That(p1.Face, Is.EqualTo(90));
            Assert.That(world.Events.Any(e => e.Person == "p1"), Is.False);
        }

        [Test]
        public void AFortnightIsQuick()
        {
            // The town log is made by running days without a picture: fourteen days of a town many times this size in moments.
            var town = MakeTown();
            var big = new LifeTown { Places = town.Places, Spots = town.Spots };
            for (int i = 0; i < 20; ++i)
                foreach (var p in town.People.Where(p => p.Habit.Count > 0))
                    big.People.Add(new LifePerson { Id = p.Id + i, Name = p.Name, Code = p.Code, Home = p.Home, Work = p.Work, Nature = p.Nature, Habit = p.Habit });
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var world = new LifeWorld(big, 1, 4 * LifeWorld.Hour);
            world.Advance(14 * LifeWorld.Day);
            TestContext.Out.WriteLine($"{big.People.Count} people, 14 days: {world.Events.Count} events in {clock.Elapsed.TotalSeconds:0.00} s");
            Assert.That(clock.Elapsed.TotalSeconds, Is.LessThan(10));
        }
    }
}
