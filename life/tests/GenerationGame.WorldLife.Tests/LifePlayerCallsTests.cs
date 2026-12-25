using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>
    /// People coming to the player (Docs/PlayerInWorld_Plan_20261210.md 8, P4; LifePlayerCalls): one who owes them goes and pays it back;
    /// one meaning to talk to them comes up and waits, the player's answer is the answer, not answering is minded and remembered;
    /// one who could not find them leaves word with the tavern's keeper, who passes it on.
    /// </summary>
    public class LifePlayerCallsTests
    {
        // A baker free in the afternoon, a keeper at the tavern; the player keeps to the square.
        const string Town = @"
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'bakery', name = '面包铺', kind = 'bakery', at = {0, -40, 6}, open = {6, 14}, keeper = 'zhou' }
life.place{ id = 'tavern', name = '酒馆', kind = 'tavern', at = {30, 15, 10}, open = {11, 24}, keeper = 'wang' }
for i = 1, 2 do life.place{ id = 'h' .. i, kind = 'home', at = {-40 - 10 * i, 10, 15}, inside = true } end
life.person{ id = 'zhou', name = '老周', code = 'people/zhou', home = 'h1', work = 'bakery', money = 40, nature = { social = .5 } }
life.habit('zhou', { { from = 6, at = 'work', doing = 'work' }, { from = 14, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'wang', name = '王掌柜', code = 'people/wang', home = 'h2', work = 'tavern', money = 50 }
life.habit('wang', { { from = 8, at = 'home', doing = 'rest' }, { from = 11, at = 'work', doing = 'work' }, { from = 23.5, at = 'home', doing = 'sleep' } })
";

        static LifeWorld World()
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            return new LifeWorld(town, 1, 4 * LifeWorld.Hour);
        }

        static double At(int day, double hour) => (day - 1) * LifeWorld.Day + hour * LifeWorld.Hour;

        static string Talked(LifeWorld world) => string.Join("\n", world.Talks.Where(t => t.A == LifeWorld.PlayerId || t.B == LifeWorld.PlayerId)
            .Select(t => $"day {LifeWorld.DayOf(t.Time) + 1} {LifeLog.Clock(t.Time)} {t.Kind} {t.Outcome} {t.A} {t.B} {t.Place} {t.Amount:0.#} {t.About}"));

        [Test]
        public void OneWhoOwesThemComesToPayItBack()
        {
            var world = World();
            world.PlayerAt("bakery", At(1, 7));
            world.Advance(At(1, 7.1));
            // The player lends the baker eight, a day to pay back.
            world.PlayerListens("zhou");
            world.PlayerSays("zhou", "这八文你先拿去用，明天还我。", LifeSaid.Read("{\"say\": \"那就谢谢了。\", \"agreed\": [{\"what\": \"lend\", \"who\": \"he\", \"amount\": 8, \"days\": 1}]}"), world.SayAsk("zhou", "这八文你先拿去用"));
            Assert.That(world.Debts.Single(d => d.Debtor == "zhou" && d.Creditor == LifeWorld.PlayerId).Amount, Is.EqualTo(8));
            world.PlayerAt("square", At(1, 8));
            world.Advance(At(1, 20));
            Assert.That(world.Talks.Any(t => t.Kind == "repay" && t.A == "zhou"), Is.False, "not the day it was lent: tomorrow");
            world.Advance(At(2, 20));
            var paid = world.Talks.FirstOrDefault(t => t.Kind == "repay" && t.A == "zhou" && t.B == LifeWorld.PlayerId);
            Assert.That(paid, Is.Not.Null, "he came to the square and paid it back\n" + Talked(world));
            Assert.That(paid.Place, Is.EqualTo("square"));
            Assert.That(world.Debts.Any(d => d.Debtor == "zhou" && d.Amount > 0), Is.False);
            Assert.That(world.PlayerDay(LifeWorld.DayOf(paid.Time)).Any(n => n.Text.StartsWith("老周还了我 8 文")), Is.True);
        }

        [Test]
        public void MeaningToTalkTheyComeUpAndTheAnswerIsTheirs()
        {
            var world = World();
            world.PlayerAt("square", At(1, 7));
            world.Advance(At(1, 13));
            Assert.That(world.Intend("zhou", LifeWorld.PlayerId, "想问问他愿不愿意来铺子帮忙", false), Is.True, "the player can be meant");
            // He goes to find them in his free time (as he would anyone), within the two days he means it.
            LifeTalk came = null;
            for (double t = At(1, 14); t < At(2, 22) && came == null; t += LifeWorld.Minute)
            {
                world.Advance(t);
                came = world.Talks.FirstOrDefault(x => x.Kind == "approach" && x.A == "zhou");
            }
            Assert.That(came, Is.Not.Null, "he came to find them on the square\n" + Talked(world));
            Assert.That(came.Place, Is.EqualTo("square"));
            Assert.That(came.Lines, Is.Not.Empty);
            // Waiting for an answer: talking to him is it, and what he came about is what the model is told.
            world.Advance(came.Time + 3 * LifeWorld.Minute);
            Assert.That(world.PlayerCalls.Single().Who, Is.EqualTo("zhou"));
            world.PlayerListens("zhou");
            Assert.That(world.PlayerCalls, Is.Empty);
            Assert.That(world.SayAsk("zhou", "你找我？").System, Does.Contain("你刚才去找他，是想跟他说：想问问他愿不愿意来铺子帮忙"));
            Assert.That(came.Outcome, Is.EqualTo("answered"));
            Assert.That(world.PlayerDay(0).Any(n => n.Text == "老周来找我，有话说：想问问他愿不愿意来铺子帮忙"), Is.True, string.Join("\n", world.PlayerDay(0).Select(n => n.Text)));
        }

        [Test]
        public void NotAnsweredTheyMindIt()
        {
            var world = World();
            world.PlayerAt("square", At(1, 7));
            world.Advance(At(1, 13));
            world.Intend("zhou", LifeWorld.PlayerId, "想问问他愿不愿意来铺子帮忙", false);
            double before = world.StateOf("zhou").Close(LifeWorld.PlayerId);
            world.Advance(At(2, 23));
            var ignored = world.Talks.FirstOrDefault(t => t.Kind == "approach" && t.Outcome == "ignored");
            Assert.That(ignored, Is.Not.Null, Talked(world));
            Assert.That(world.StateOf("zhou").Close(LifeWorld.PlayerId), Is.LessThan(before));
            Assert.That(world.StateOf("zhou").Memories.Any(m => m.Kind == "ignored" && m.With == LifeWorld.PlayerId), Is.True);
            Assert.That(LifeLog.Describe(ignored, world), Does.StartWith("老周去找外乡人说话，外乡人不理"));
            // He stood there the twenty minutes, no longer, and talked with nobody else meanwhile.
            var came = world.Talks.Last(t => t.Kind == "approach" && t.A == "zhou" && t.Time < ignored.Time);
            Assert.That(ignored.Time - came.Time, Is.EqualTo(LifeWorld.CallWait).Within(LifeWorld.Minute), Talked(world));
            Assert.That(world.Talks.Any(t => (t.A == "zhou" || t.B == "zhou") && t.Time > came.Time && t.Time < ignored.Time), Is.False);
        }

        [Test]
        public void NotFoundTheyLeaveWordWithTheKeeper()
        {
            var world = World();
            // Somewhere once (they live here), then on the road for two days: nowhere to be found.
            world.PlayerAt("square", At(1, 7));
            world.PlayerAt("", At(1, 7.5));
            world.Advance(At(1, 8));
            world.Intend("zhou", LifeWorld.PlayerId, "那天的面包钱算错了，要找补给他", false, .5);
            world.Advance(At(2, 12));
            Assert.That(world.PlayerMessages.Single().Via, Is.EqualTo("wang"), "left with the tavern's keeper");
            // At the tavern, the keeper passes it on.
            world.PlayerAt("tavern", At(2, 12));
            world.Advance(At(2, 15));
            var told = world.Talks.FirstOrDefault(t => t.Kind == "message");
            Assert.That(told, Is.Not.Null, Talked(world));
            Assert.That((told.A, told.Detail), Is.EqualTo(("wang", "zhou")));
            Assert.That(told.Lines.Single().Text, Does.Contain("老周托我带话给你：那天的面包钱算错了"));
            Assert.That(world.PlayerMessages, Is.Empty);
        }

        [Test]
        public void ComingToThePlayerIsReadBackTheSame()
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            LifeWorld Make()
            {
                var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
                world.PlayerAt("square");
                world.Intend("zhou", LifeWorld.PlayerId, "想问问他愿不愿意来铺子帮忙", false);
                return world;
            }
            LifeSaveTests.Check(town, Make, new[] { At(1, 13), At(1, 15.2), At(1, 16.5), At(1, 19), At(2, 9) }, At(2, 20));
        }
    }
}
