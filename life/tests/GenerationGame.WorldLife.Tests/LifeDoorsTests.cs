using System.IO;
using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>
    /// Doors (Docs/WorldPhysics_Plan_20261210.md 6.5, W4; LifeDoors): whom a building's door lets through, and knocking at one shut to
    /// the player: whoever is in comes and opens, and stands there a few minutes for them; asleep in the night, they mind being woken
    /// and do not open to one they hardly know; nobody in, nobody answers.
    /// </summary>
    public class LifeDoorsTests
    {
        // A baker whose shop is open in the morning, home in the afternoon, asleep from ten; a keeper away at the tavern from eleven.
        const string Town = @"
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'bakery', name = '面包铺', kind = 'bakery', at = {0, -40, 6}, open = {6, 14}, keeper = 'zhou', building = 'house.bakery', inside = true }
life.place{ id = 'tavern', name = '酒馆', kind = 'tavern', at = {30, 15, 10}, open = {11, 24}, keeper = 'wang' }
life.place{ id = 'h1', name = '老周家', kind = 'home', at = {-50, 10, 15}, inside = true, building = 'house.h1' }
life.place{ id = 'h2', name = '王掌柜家', kind = 'home', at = {-60, 10, 15}, inside = true, building = 'house.h2' }
life.person{ id = 'zhou', name = '老周', code = 'people/zhou', home = 'h1', work = 'bakery', money = 40, nature = { social = .5 } }
life.habit('zhou', { { from = 6, at = 'work', doing = 'work' }, { from = 14, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'wang', name = '王掌柜', code = 'people/wang', home = 'h2', work = 'tavern', money = 50 }
life.habit('wang', { { from = 8, at = 'home', doing = 'rest' }, { from = 11, at = 'work', doing = 'work' }, { from = 23.5, at = 'home', doing = 'sleep' } })
";

        static LifeTown Read()
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            return town;
        }

        static LifeWorld World() => new LifeWorld(Read(), 1, 4 * LifeWorld.Hour);

        static double At(int day, double hour) => (day - 1) * LifeWorld.Day + hour * LifeWorld.Hour;

        static string Day(LifeWorld world) => string.Join("\n", world.PlayerDay(0).Select(n => n.Text));

        static LifeTalk Door(LifeWorld world, double after) =>
            world.Talks.LastOrDefault(t => (t.Kind == "door" || t.Kind == LifeWorld.KnockDeed) && t.Time >= after);

        [Test]
        public void ADoorLetsThePlayerThroughWhenItStandsOpen()
        {
            var world = World();
            world.PlayerAt("square", At(1, 7));
            world.Advance(At(1, 8));
            Assert.That(world.StandsOpen("house.bakery"), Is.True, "the shop in its hours");
            Assert.That(world.PlayerMayPass("house.bakery"), Is.True);
            Assert.That(world.PlayerMayPass("house.h1"), Is.False, "a home's door is shut to them");
            Assert.That(world.PlayerMayPass("house.nobody"), Is.True, "a building of no place is nobody's");
            world.Advance(At(1, 16));
            Assert.That(world.StandsOpen("house.bakery"), Is.False, "shut after its hours");
            Assert.That(world.PlayerMayPass("house.bakery"), Is.False);
        }

        [Test]
        public void KnockedAtTheyComeOpenAndWait()
        {
            var world = World();
            world.PlayerAt("square", At(1, 7));
            world.Advance(At(1, 16));
            Assert.That((world.StateOf("zhou").Place, world.StateOf("zhou").Walking), Is.EqualTo(("h1", false)), "home in the afternoon");
            double t = world.Now;
            world.PlayerDo(LifeWorld.KnockDeed, "", "house.h1");
            var opened = Door(world, t);
            Assert.That(opened, Is.Not.Null);
            Assert.That((opened.Kind, opened.Outcome, opened.A, opened.B), Is.EqualTo(("door", "opened", "zhou", LifeWorld.PlayerId)));
            Assert.That(opened.Lines, Is.Not.Empty, "he says something at the door");
            Assert.That(world.PlayerMayPass("house.h1"), Is.True, "let in a while");
            Assert.That(world.AtDoor("zhou"), Is.EqualTo("house.h1"), "the picture puts him at the door");
            Assert.That(world.PlayerDay(0).Any(n => n.Text == "敲了老周家的门，老周来开了门"), Is.True);
            // Talking to him is what they came for; the model is told of the knock.
            var ask = world.SayAsk("zhou", "老周，打扰了，想跟你借个火。");
            Assert.That(ask.System, Does.Contain("他刚才敲你家的门，你来开的门。"));
            world.PlayerListens("zhou");
            Assert.That(world.PlayerCalls, Is.Empty);
            world.Advance(t + LifeWorld.DoorWait + 2 * LifeWorld.Minute);
            Assert.That(world.Talks.Any(x => x.Kind == "door" && x.Outcome == "ignored"), Is.False, "answered: not minded");
            Assert.That(world.AtDoor("zhou"), Is.Empty);
            world.Advance(t + LifeWorld.Hour);
            Assert.That(world.PlayerMayPass("house.h1"), Is.False, "shut to them again after a while");
        }

        [Test]
        public void OpenedToAndNotAnsweredTheyShutItAgain()
        {
            var world = World();
            world.PlayerAt("square", At(1, 7));
            world.Advance(At(1, 16));
            double t = world.Now;
            double close = world.StateOf("zhou").Close(LifeWorld.PlayerId);
            world.PlayerDo(LifeWorld.KnockDeed, "", "house.h1");
            Assert.That(world.PlayerCalls.Single().Who, Is.EqualTo("zhou"));
            // (Walking off meanwhile is no answer, and no walking off from one at a door.)
            world.PlayerAt("", t + LifeWorld.Minute);
            world.Advance(t + LifeWorld.DoorWait + 2 * LifeWorld.Minute);
            var ignored = world.Talks.SingleOrDefault(x => x.Kind == "door" && x.Outcome == "ignored");
            Assert.That(ignored, Is.Not.Null);
            Assert.That(ignored.Time, Is.EqualTo(t + LifeWorld.DoorWait).Within(LifeWorld.Minute));
            Assert.That(world.StateOf("zhou").Close(LifeWorld.PlayerId), Is.LessThan(close), "he minds it a little");
            Assert.That(world.Talks.Any(x => x.Kind == "approach"), Is.False, "not a grudge of coming up to them");
            Assert.That(world.PlayerDay(0).Any(n => n.Text == "老周开了门，我没说话，老周又关上了"), Is.True);
        }

        [Test]
        public void WokenInTheNightTheyDoNotOpenToAStranger()
        {
            var world = World();
            world.PlayerAt("square", At(1, 7));
            world.Advance(At(1, 23));
            Assert.That(world.StateOf("zhou").Doing, Is.EqualTo("sleep"));
            double t = world.Now;
            double mood = world.StateOf("zhou").Mood;
            world.PlayerDo(LifeWorld.KnockDeed, "", "house.h1");
            var answered = Door(world, t);
            Assert.That((answered.Kind, answered.Outcome, answered.About), Is.EqualTo(("door", "refused", "太晚了")));
            Assert.That(world.StateOf("zhou").Doing, Is.EqualTo("sleep"), "back to bed");
            Assert.That(world.StateOf("zhou").Mood, Is.LessThan(mood));
            Assert.That(world.StateOf("zhou").Close(LifeWorld.PlayerId), Is.LessThan(0), "woken in the night: he minds it");
            Assert.That(world.PlayerMayPass("house.h1"), Is.False);
            Assert.That(world.PlayerCalls, Is.Empty);
            Assert.That(world.PlayerDay(0).Any(n => n.Text == "敲了老周家的门，老周隔着门说太晚了，没开"), Is.True, Day(world));
        }

        [Test]
        public void NobodyInNobodyAnswers()
        {
            var world = World();
            world.PlayerAt("square", At(1, 7));
            world.Advance(At(1, 13));
            Assert.That(world.StateOf("wang").Place, Is.EqualTo("tavern"));
            double t = world.Now;
            world.PlayerDo(LifeWorld.KnockDeed, "", "house.h2");
            var knocked = Door(world, t);
            Assert.That((knocked.Kind, knocked.Outcome, knocked.A), Is.EqualTo((LifeWorld.KnockDeed, "nobody", LifeWorld.PlayerId)));
            Assert.That(world.PlayerMayPass("house.h2"), Is.False);
            Assert.That(world.PlayerDay(0).Any(n => n.Text == "敲了王掌柜家的门，没人应"), Is.True, Day(world));
        }

        [Test]
        public void KnockingIsKeptAndLivedAgainTheSame()
        {
            var world = World();
            world.PlayerAt("square", At(1, 7));
            world.Advance(At(1, 16));
            world.PlayerDo(LifeWorld.KnockDeed, "", "house.h1");
            world.Advance(world.Now + 2 * LifeWorld.Minute);
            var text = new StringWriter();
            world.SaveState(text);
            var again = LifeWorld.LoadState(Read(), new StringReader(text.ToString()));
            Assert.That(again.PlayerMayPass("house.h1"), Is.True, "let in, kept");
            Assert.That(again.AtDoor("zhou"), Is.EqualTo("house.h1"), "at the door, kept");
            world.Advance(At(2, 9));
            again.Advance(At(2, 9));
            var a = new StringWriter();
            var b = new StringWriter();
            world.SaveState(a);
            again.SaveState(b);
            Assert.That(b.ToString(), Is.EqualTo(a.ToString()), "read back, the same world on");
        }
    }
}
