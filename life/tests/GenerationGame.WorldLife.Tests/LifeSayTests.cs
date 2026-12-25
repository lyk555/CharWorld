using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>L5, the first step: the player says anything to someone and they answer as themselves (LifeSay; the model is the host's).</summary>
    public class LifeSayTests
    {
        const string Town = @"
life.town{ about = '一座中世纪北方的港城' }
life.place{ id = 'bakery', name = '面包铺', kind = 'bakery', at = {0, -40, 6}, open = {6, 14}, keeper = 'zhou' }
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
for i = 1, 3 do life.place{ id = 'h' .. i, kind = 'home', at = {-40 - 10 * i, 10, 15}, inside = true } end
life.kind{ id = 'fisher', name = '渔民', who = '出海打鱼的渔民', voice = '嗓门大', wants = '多打几网鱼', never = '在船上说丧气话' }
life.person{ id = 'zhou', name = '老周', code = 'people/zhou', home = 'h1', work = 'bakery', money = 12,
  nature = { social = .8, warm = .8, temper = .2 },
  about = '开面包铺的，五十来岁，铺子是他爹传下来的', voice = '说话慢，爱拿面团打比方', wants = '把铺子传给儿子', never = '赊账给不还钱的人' }
life.habit('zhou', { { from = 6, at = 'work', doing = 'work' }, { from = 14, at = 'square', doing = 'chat' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'a', name = '阿海', kind = 'fisher', home = 'h2' }
life.habit('a', { { from = 6, at = 'square', doing = 'chat' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'b', name = '老秦', code = 'people/b', home = 'h3' }
life.habit('b', { { from = 6, at = 'square', doing = 'chat' }, { from = 22, at = 'home', doing = 'sleep' } })
life.bond('zhou', 'b', .6, '老朋友')
life.owes('b', 'zhou', 5, '面包账')
life.knows('zhou', { about = 'b', text = '老秦的船漏了，这几天没出海。' })
";

        static LifeWorld World()
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            world.Advance(9 * LifeWorld.Hour);
            return world;
        }

        [Test]
        public void TheCodeSaysWhoTheyAreAndHowTheyTalk()
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            var zhou = town.Person("zhou");
            Assert.That(zhou.About, Does.StartWith("开面包铺的"));
            Assert.That(zhou.Voice, Is.EqualTo("说话慢，爱拿面团打比方"));
            Assert.That(zhou.Wants, Is.EqualTo("把铺子传给儿子"));
            Assert.That(zhou.Never, Is.EqualTo("赊账给不还钱的人"));
            Assert.That(town.Kind("fisher").Voice, Is.EqualTo("嗓门大"));
            LifeCode.Evaluate("life.person{ id = 'x', who = 'a man', voice = 3 }", out error);
            Assert.That(error, Does.Contain("voice"));
        }

        [Test]
        public void TheAskSaysWhoTheyAreWhatTheyKnowAndHowToAnswer()
        {
            var world = World();
            var ask = world.SayAsk("zhou", "  老板，今天的面包新鲜吗？ ");
            Assert.That(ask.User, Is.EqualTo("老板，今天的面包新鲜吗？"));
            Assert.That(ask.System, Does.Contain("老周").And.Contain("开面包铺的").And.Contain("说话慢，爱拿面团打比方").And.Contain("把铺子传给儿子").And.Contain("赊账给不还钱的人"));
            Assert.That(ask.System, Does.Contain("面包铺").And.Contain("中世纪北方的港城"));
            Assert.That(ask.System, Does.Contain("老秦欠你 5 文"), "his debts");
            Assert.That(ask.System, Does.Contain("老秦，处得不错").Or.Contain("老秦，很亲近"), "the people he knows");
            Assert.That(ask.System, Does.Contain("以前没跟他打过交道"));
            Assert.That(ask.System, Does.Contain("1. ").And.Contain("老秦的船漏了"), "what he could tell");
            Assert.That(ask.Offered, Has.Count.EqualTo(1));
            Assert.That(ask.System, Does.Contain("\"say\"").And.Contain("\"feel\"").And.Contain("\"tell\""));
            Assert.That(ask.Turns, Is.Empty);
            // One of a kind: the kind's voice, wants, never, and who the kind is.
            var fisher = world.SayAsk("a", "你好");
            Assert.That(fisher.System, Does.Contain("出海打鱼的渔民").And.Contain("嗓门大").And.Contain("多打几网鱼"));
            Assert.That(world.SayAsk("nobody", "你好"), Is.Null);
        }

        [Test]
        public void TheAnswerIsSaidAndMovesWhatTheyThinkOfThePlayer()
        {
            var world = World();
            var ask = world.SayAsk("zhou", "你的面包是镇上最好的。");
            var listen = world.PlayerListens("zhou");
            Assert.That(listen.Lines, Is.Empty);
            Assert.That(world.StateOf("zhou").Talk, Is.SameAs(listen), "he stands and listens");
            // The clock goes on while the model answers.
            world.Advance(world.Now + 2 * LifeWorld.Minute);
            var said = LifeSaid.Read("好的：{\"say\": \"哈哈，面团揉得久，面包才香。你也尝尝？\", \"mood\": \"happy\", \"feel\": 1, \"why\": \"夸我的面包\", \"tell\": 1}");
            var talk = world.PlayerSays("zhou", "你的面包是镇上最好的。", said, ask);
            Assert.That(talk.Kind, Is.EqualTo("say"));
            Assert.That(talk.Lines.Single().Text, Is.EqualTo("哈哈，面团揉得久，面包才香。你也尝尝？"));
            Assert.That(talk.Lines.Single().Motion, Is.EqualTo("talk.happy"));
            Assert.That(talk.Lines.Single().Who, Is.EqualTo("zhou"));
            var zhou = world.StateOf("zhou");
            Assert.That(zhou.Close(LifeWorld.PlayerId), Is.GreaterThan(0));
            Assert.That(zhou.Bonds[LifeWorld.PlayerId].Why, Is.EqualTo("夸我的面包"));
            Assert.That(zhou.Memories.Any(m => m.Kind == "say" && m.With == LifeWorld.PlayerId && m.Feel > 0));
            Assert.That(world.Player.Heard.Any(h => h.News.Text.Contains("船漏了")), "he told the player what he knew");
            Assert.That(talk.News, Is.Not.Null);
            // Asked again, what was said is in the turns, and the news told is no longer offered.
            var next = world.SayAsk("zhou", "那我买一个。");
            // Their answer as they gave it (the whole JSON, so the model writes the next the same way).
            Assert.That(next.Turns[0].Text, Is.EqualTo("你的面包是镇上最好的。"));
            Assert.That(LifeSaid.Read(next.Turns[1].Text).Say, Is.EqualTo("哈哈，面团揉得久，面包才香。你也尝尝？"));
            Assert.That(next.Turns[0].Player, Is.True);
            Assert.That(next.Offered, Is.Empty);
            Assert.That(next.System, Does.Contain("说得你爱听"));
            // Something rude: he thinks less of the player.
            double before = zhou.Close(LifeWorld.PlayerId);
            world.PlayerSays("zhou", "你这面包是石头做的吧。", LifeSaid.Read("{\"say\": \"嫌硬就别吃。\", \"mood\": \"angry\", \"feel\": -1, \"why\": \"嫌我的面包\", \"tell\": 0}"), next);
            Assert.That(zhou.Close(LifeWorld.PlayerId), Is.LessThan(before));
            Assert.That(zhou.Talk.Lines.Single().Motion, Is.EqualTo("talk.angry"));
        }

        [Test]
        public void WhatWasSaidIsLivedAgainWithoutTheModel()
        {
            LifeWorld Play(bool again, LifeWorld from)
            {
                var world = World();
                if (!again)
                {
                    var ask = world.SayAsk("zhou", "听说镇上出了什么事？");
                    world.PlayerListens("zhou");
                    world.Advance(world.Now + LifeWorld.Minute);
                    world.PlayerSays("zhou", "听说镇上出了什么事？", LifeSaid.Read("{\"say\": \"老秦的船漏了。\", \"mood\": \"plain\", \"feel\": 0, \"why\": \"\", \"tell\": 1}"), ask);
                }
                else
                {
                    var town = LifeCode.Evaluate(Town, out _);
                    world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
                    foreach (var d in from.Deeds)
                        world.PlayerDo(d.Kind, d.Who, d.Detail, d.Time, d.Reply);
                }
                world.Advance(2 * LifeWorld.Day);
                return world;
            }
            var first = Play(false, null);
            var replayed = Play(true, first);
            Assert.That(replayed.Player.Heard.Select(h => h.News.Text), Is.EqualTo(first.Player.Heard.Select(h => h.News.Text)));
            Assert.That(replayed.StateOf("zhou").Close(LifeWorld.PlayerId), Is.EqualTo(first.StateOf("zhou").Close(LifeWorld.PlayerId)));
            Assert.That(replayed.Talks.Where(t => t.Kind == "say").Select(t => t.Lines.Single().Text), Is.EqualTo(new[] { "老秦的船漏了。" }));
            Assert.That(replayed.Talks.Select(t => t.Time), Is.EqualTo(first.Talks.Select(t => t.Time)), "the day went the same way");
        }

        static double Off(double[] a, double[] b) => System.Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]));

        static string Written(LifeWorld w)
        {
            var text = new System.IO.StringWriter();
            w.SaveState(text);
            return text.ToString();
        }

        [Test]
        public void SomeoneOnTheirWayStaysWhileThePlayerTalksAndThenGoesOn()
        {
            var world = World();
            // To the square at two.
            for (double t = 13.9 * LifeWorld.Hour; !world.StateOf("zhou").Walking; t += 5)
                world.Advance(t);
            var zhou = world.StateOf("zhou");
            world.Advance(world.Now + (zhou.Arrive - world.Now) * .4);
            var at = zhou.Where(world.Now);
            double left = zhou.Arrive - world.Now;
            Assert.That(Off(at, zhou.To), Is.GreaterThan(5));
            Assert.That(world.PlayerStays("zhou"), Is.Not.Null);
            world.Advance(world.Now + 8 * LifeWorld.Minute);
            Assert.That(zhou.Walking);
            Assert.That(Off(zhou.Where(world.Now), at), Is.LessThan(.01), "longer than anyone listens to a word");
            // What is said and done does not send them on.
            world.PlayerSays("zhou", "去哪儿？", LifeSaid.Read("{\"say\": \"去广场。\"}"), world.SayAsk("zhou", "去哪儿？"));
            world.Advance(world.Now + 1);
            world.PlayerDo("greet", "zhou");
            world.Advance(world.Now + 9 * LifeWorld.Minute);
            Assert.That(Off(zhou.Where(world.Now), at), Is.LessThan(.01), "after the answer too");
            Assert.That(world.StaysTill("zhou"), Is.GreaterThan(world.Now));
            // Kept and read back in the middle of it, it is the same.
            string kept = Written(world);
            var back = LifeWorld.LoadState(LifeCode.Evaluate(Town, out _), new System.IO.StringReader(kept));
            Assert.That(Written(back), Is.EqualTo(kept));
            Assert.That(back.StaysTill("zhou"), Is.EqualTo(world.StaysTill("zhou")));
            // Asked to stay once more, then let go: the rest of the way, no longer than it was.
            world.PlayerStays("zhou");
            world.Advance(world.Now + 1);
            world.PlayerLeaves("zhou");
            Assert.That(world.StaysTill("zhou"), Is.Zero);
            Assert.That(zhou.Arrive - world.Now, Is.EqualTo(left).Within(1));
            Assert.That(Off(zhou.Where(world.Now), at), Is.LessThan(.01));
            world.Advance(world.Now + left / 2);
            Assert.That(Off(zhou.Where(world.Now), at), Is.GreaterThan(2));
            world.Advance(world.Now + left / 2 + 5);
            Assert.That(zhou.Walking, Is.False);
            Assert.That(zhou.Place, Is.EqualTo("square"));
            // Lived again from the deeds, the same.
            var again = new LifeWorld(LifeCode.Evaluate(Town, out _), 1, 4 * LifeWorld.Hour);
            foreach (var d in world.Deeds)
                again.PlayerDo(d.Kind, d.Who, d.Detail, d.Time, d.Reply);
            world.Advance(2 * LifeWorld.Day);
            again.Advance(2 * LifeWorld.Day);
            Assert.That(again.Talks.Select(t => t.Time), Is.EqualTo(world.Talks.Select(t => t.Time)));
        }

        [Test]
        public void SomeoneWhoseHourIsUpStaysUntilThePlayerGoes()
        {
            var world = World();
            world.Advance(13.9 * LifeWorld.Hour);
            var zhou = world.StateOf("zhou");
            Assert.That(zhou.Place, Is.EqualTo("bakery"));
            for (int i = 0; i < 4; ++i)
            {
                world.PlayerStays("zhou");
                world.Advance(world.Now + 20 * LifeWorld.Minute);
                Assert.That(zhou.Place, Is.EqualTo("bakery"), LifeLog.Clock(world.Now));
                Assert.That(zhou.Walking, Is.False);
            }
            world.PlayerDo("greet", "zhou");
            world.Advance(world.Now + 1);
            world.PlayerLeaves("zhou");
            world.Advance(world.Now + LifeWorld.Minute);
            Assert.That(world.Events.Any(e => e.Person == "zhou" && e.Time > world.Now - LifeWorld.Minute && (e.Kind == LifeEvent.Kinds.Do || e.Kind == LifeEvent.Kinds.Go)), "on to the next thing at once");
            // Nobody lets them go: they go by themselves in the end.
            world.PlayerStays("a");
            world.Advance(world.Now + LifeWorld.StaySeconds + 1);
            Assert.That(world.StaysTill("a"), Is.Zero);
        }

        [Test]
        public void AnswersAreReadLeniently()
        {
            var plain = LifeSaid.Read("“嗯，今天风大。”\n");
            Assert.That(plain.Say, Is.EqualTo("嗯，今天风大。"));
            Assert.That(plain.Motion, Is.EqualTo("talk"));
            var odd = LifeSaid.Read("{\"say\": \"走开。\", \"mood\": \"furious\", \"feel\": \"-1\", \"tell\": \"0\"}");
            Assert.That(odd.Feel, Is.EqualTo(-1));
            Assert.That(odd.Mood, Is.EqualTo("plain"));
            Assert.That(LifeSaid.Read("{\"say\": \"\"}"), Is.Null);
            Assert.That(LifeSaid.Read("  "), Is.Null);
            var kept = LifeSaid.Read(LifeSaid.Read("{\"say\": \"好。\", \"mood\": \"sad\", \"feel\": 5, \"tell\": 2}").ToJson());
            Assert.That(kept.Feel, Is.EqualTo(1));
            Assert.That(kept.Tell, Is.EqualTo(2));
            Assert.That(kept.Mood, Is.EqualTo("sad"));
        }
    }
}
