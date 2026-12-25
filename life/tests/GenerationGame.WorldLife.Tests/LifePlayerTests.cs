using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>
    /// The player living in the town (Docs/PlayerInWorld_Plan_20261210.md, P1; LifePlayer): somewhere, they are among those there (a
    /// debt someone would rather not ask for in front of people waits until they go), they see what goes on and learn names; they sleep
    /// to the morning and wait for someone, an hour, a shop to open; all of it read back from a state the same. Nowhere, the world is as
    /// it was.
    /// </summary>
    public class LifePlayerTests
    {
        // Two neighbours on the square of an afternoon, one owing the other, who would not ask for it in front of anyone.
        const string Square = @"
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'bakery', name = '面包铺', kind = 'bakery', at = {0, -40, 6}, open = {6, 14}, keeper = 'zhou' }
for i = 1, 2 do life.place{ id = 'h' .. i, kind = 'home', at = {-40 - 10 * i, 10, 15}, inside = true } end
life.person{ id = 'zhou', name = '老周', code = 'people/zhou', home = 'h1', work = 'bakery', money = 100, nature = { tact = 1, temper = 0, social = .5, talkative = .2 } }
life.habit('zhou', { { from = 6, at = 'work', doing = 'work' }, { from = 14, at = 'home', doing = 'rest' }, { from = 18, at = 'square', doing = 'chat' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'tie', name = '老铁', code = 'people/tie', home = 'h2', money = 0, nature = { tact = .5, social = .5, talkative = .2 } }
life.habit('tie', { { from = 6, at = 'home', doing = 'rest' }, { from = 18, at = 'square', doing = 'chat' }, { from = 22, at = 'home', doing = 'sleep' } })
life.bond('zhou', 'tie', .1, '邻居')
life.owes('tie', 'zhou', 30, '面包账')
";

        static LifeTown Town(string code)
        {
            var town = LifeCode.Evaluate(code, out string error);
            Assert.That(error, Is.Empty);
            return town;
        }

        static double At(int day, double hour) => (day - 1) * LifeWorld.Day + hour * LifeWorld.Hour;

        static string Talked(LifeWorld world) => string.Join("\n", world.Talks.Select(t => $"day {LifeWorld.DayOf(t.Time) + 1} {LifeLog.Clock(t.Time)} {t.Kind} {t.Outcome} {t.A} {t.B} {t.Place} saw:{string.Join(",", t.Saw)}"));

        static string Lines(LifeWorld world) => string.Join("\n", world.Events.Select(e => $"{e.Time:R} {e.Kind} {e.Person} {e.Other} {e.Place} {e.Doing} {e.Why}"));

        [Test]
        public void ThePlayerNowhereChangesNothing()
        {
            var alone = new LifeWorld(Town(LifeTalkTests.Town), 1, 4 * LifeWorld.Hour);
            alone.Advance(3 * LifeWorld.Day);
            var with = new LifeWorld(Town(LifeTalkTests.Town), 1, 4 * LifeWorld.Hour);
            // Leaving nowhere, getting up from no sleep: nothing.
            with.PlayerAt("", At(1, 9));
            with.PlayerDo(LifeWorld.WakeDeed, "", "", At(2, 9));
            with.Advance(3 * LifeWorld.Day);
            Assert.That(Lines(with), Is.EqualTo(Lines(alone)));
            Assert.That(Talked(with), Is.EqualTo(Talked(alone)));
        }

        [Test]
        public void ADebtIsNotAskedForInFrontOfThePlayerButOnceTheyAreGone()
        {
            var alone = new LifeWorld(Town(Square), 1, 4 * LifeWorld.Hour);
            alone.Advance(At(2, 0));
            var asked = alone.Talks.FirstOrDefault(t => t.Kind == "collect");
            Assert.That(asked, Is.Not.Null, "without anyone looking on he asks for it the first afternoon\n" + Talked(alone));
            Assert.That(asked.Time, Is.LessThan(At(1, 21)), Talked(alone));

            var watched = new LifeWorld(Town(Square), 1, 4 * LifeWorld.Hour);
            watched.PlayerAt("square", At(1, 12));
            watched.PlayerAt("", At(1, 21));
            watched.Advance(At(2, 0));
            Assert.That(watched.Talks.Any(t => t.Kind == "collect" && t.Time < At(1, 21)), Is.False, "not in front of the player\n" + Talked(watched));
            var later = watched.Talks.FirstOrDefault(t => t.Kind == "collect");
            Assert.That(later, Is.Not.Null, "once they are gone, he does\n" + Talked(watched));
            Assert.That(later.Saw, Is.Empty);
            // What went on while they were there they saw (the two greeting each other), and know the two by sight.
            var greet = watched.Talks.First(t => t.Kind == "greet" && t.Time < At(1, 21));
            Assert.That(greet.Saw, Does.Contain(LifeWorld.PlayerId));
            Assert.That(watched.Known.Keys, Is.EquivalentTo(new[] { "zhou", "tie" }));
            Assert.That(watched.Called("zhou"), Is.EqualTo("面包铺的人"), "not by name: nobody said it");
            Assert.That(watched.Events.Count(e => e.Kind == LifeEvent.Kinds.Met && e.Other == LifeWorld.PlayerId), Is.GreaterThanOrEqualTo(1), "they were there together");
        }

        [Test]
        public void AnEveningAtTheTavernTheySeeWhatGoesOnAndLearnNames()
        {
            // The baker asks the smith for his debt at the tavern in front of everyone (LifeTalkTests: tactless), most evenings.
            var town = Town(LifeTalkTests.Town);
            town.Plans.Clear();
            town.People.First(p => p.Id == "zhou").Nature["tact"] = 0;
            var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            for (int d = 1; d <= 8; ++d)
            {
                world.PlayerAt("tavern", At(d, 18.5));
                world.PlayerDo("greet", "wang", "", At(d, 18.6));
                world.PlayerAt("", At(d, 23));
            }
            world.Advance(8 * LifeWorld.Day);
            var quarrel = world.Talks.FirstOrDefault(t => t.Outcome == "quarrel" && t.Place == "tavern" && t.Saw.Contains(LifeWorld.PlayerId));
            Assert.That(quarrel, Is.Not.Null, Talked(world));
            Assert.That(world.Player.Heard.Any(h => h.News == quarrel.News && h.Saw), Is.True, "they know it, having seen it");
            var day = world.PlayerDay(LifeWorld.DayOf(quarrel.Time));
            Assert.That(day.Any(n => n.Kind == "saw" && n.Talk == quarrel), Is.True, string.Join("\n", day.Select(n => LifeLog.Clock(n.Time) + " " + n.Text)));
            Assert.That(day.Any(n => n.Kind == "went" && n.Text == "到了酒馆"), Is.True);
            Assert.That(day.Any(n => n.Kind == "with" && n.Talk.B == "wang"), Is.True, "they greeted the keeper");
            // The keeper they dealt with: known by name, and what he last said to them.
            Assert.That(world.Known["wang"].Named, Is.True);
            Assert.That(world.Known["wang"].Dealt, Is.GreaterThanOrEqualTo(1));
            Assert.That(world.Called("wang"), Is.EqualTo("wang"));
            TestContext.Out.WriteLine(string.Join("\n", day.Select(n => LifeLog.Clock(n.Time) + " " + n.Text)));
        }

        [Test]
        public void TheySleepToTheMorningAndWaitForWhatTheyWaitFor()
        {
            var world = new LifeWorld(Town(LifeTalkTests.Town), 1, 4 * LifeWorld.Hour);
            // Asleep on the square at night: up in the morning.
            world.PlayerAt("square", At(1, 23));
            world.PlayerDo(LifeWorld.SleepDeed, "", "", At(1, 23.2));
            world.Advance(At(2, 3));
            Assert.That(world.PlayerResting, Is.True);
            Assert.That(world.Player.Doing, Is.EqualTo("sleep"));
            world.Advance(At(2, 7));
            Assert.That(world.PlayerResting, Is.False);
            Assert.That((world.PlayerWoke, world.PlayerWokeAt), Is.EqualTo(("天亮了", At(2, 6.5))));
            // Waiting there for someone who comes in the morning (a: the square from eight).
            world.PlayerDo(LifeWorld.WaitDeed, "", "who:a", At(2, 7));
            world.Advance(At(2, 7.5));
            Assert.That(world.PlayerWaitsFor, Is.EqualTo("who:a"));
            world.Advance(At(2, 10));
            Assert.That(world.PlayerResting, Is.False);
            // (a has neither work nor a kind to be seen by.)
            Assert.That(world.PlayerWoke, Is.EqualTo("一个镇上的人来了"));
            Assert.That(world.PlayerWokeAt, Is.EqualTo(world.Events.First(e => e.Person == "a" && e.Kind == LifeEvent.Kinds.Arrive && e.Place == "square" && e.Time > At(2, 7)).Time));
            // Waiting for the bakery to open (shut from two in the afternoon to six in the morning).
            world.PlayerDo(LifeWorld.WaitDeed, "", "open:bakery", At(2, 15));
            world.Advance(At(3, 7));
            Assert.That((world.PlayerWoke, world.PlayerWokeAt), Is.EqualTo(("面包铺开门了", At(3, 6))));
            // Waiting till an hour; getting up before it of their own accord.
            world.PlayerDo(LifeWorld.WaitDeed, "", "until:" + At(3, 10).ToString("R"), At(3, 7));
            world.Advance(At(3, 11));
            Assert.That((world.PlayerWoke, world.PlayerWokeAt), Is.EqualTo(("到点了", At(3, 10))));
            world.PlayerDo(LifeWorld.WaitDeed, "", "until:" + At(3, 15).ToString("R"), At(3, 11));
            world.PlayerDo(LifeWorld.WakeDeed, "", "", At(3, 12));
            world.Advance(At(3, 13));
            Assert.That((world.PlayerWoke, world.PlayerWokeAt), Is.EqualTo(("", At(3, 12))));
            var notes = world.PlayerDay(1).Select(n => n.Text).ToList();
            Assert.That(notes, Does.Contain("天亮了"), string.Join("\n", notes));
            Assert.That(notes.Any(n => n.StartsWith("等") && n.EndsWith("来")), Is.True, string.Join("\n", notes));
        }

        [Test]
        public void ThePlayerAboutTheTownIsReadBackTheSame()
        {
            var town = Town(LifeTalkTests.Town);
            LifeWorld Make()
            {
                var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
                world.PlayerAt("tavern", At(1, 19));
                world.PlayerDo("greet", "zhou", "", At(1, 19.2));
                world.PlayerDo(LifeWorld.SleepDeed, "", "", At(1, 23.5));
                world.PlayerAt("square", At(2, 8));
                world.PlayerDo(LifeWorld.WaitDeed, "", "who:b", At(2, 8.1));
                world.PlayerAt("bakery", At(2, 13));
                return world;
            }
            LifeSaveTests.Check(town, Make, new[] { At(1, 19.1), At(1, 22), At(2, 2), At(2, 8.05), At(2, 8.15), At(2, 12) }, At(2, 16));
        }
    }
}
