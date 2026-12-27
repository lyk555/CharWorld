using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GenerationGame.WorldLife;
using GenerationGame.WorldMind;
using NUnit.Framework;

namespace GenerationGame.WorldMind.Tests
{
    /// <summary>Talks said by the two minds (Docs/SocialSim_Architecture_20261204.md 5, M2), with answers from a script.</summary>
    public class MindTalkTests
    {
        // The baker is owed by the smith; the boy hangs about the smithy by day; all three go to the tavern in the evening.
        const string Town = @"
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'tavern', name = '酒馆', kind = 'tavern', at = {30, 15, 10}, open = {11, 24} }
life.place{ id = 'smithy', name = '铁匠铺', kind = 'yard', at = {110, -2, 2} }
for i = 1, 3 do life.place{ id = 'h' .. i, kind = 'home', at = {-40 - 10 * i, 10, 15}, inside = true } end
life.person{ id = 'zhou', name = '老周', code = 'people/zhou', home = 'h1', money = 5, nature = { tact = 0, social = .6 } }
life.habit('zhou', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'tavern', doing = 'drink' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'tie', name = '老铁', code = 'people/tie', home = 'h2', work = 'smithy', money = 2, nature = { temper = .9, proud = .9 } }
life.habit('tie', { { from = 7, at = 'work', doing = 'work' }, { from = 18, at = 'tavern', doing = 'drink' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'boy', name = '阿海', code = 'people/boy', home = 'h3', nature = { social = .5 } }
life.habit('boy', { { from = 7, at = 'smithy', doing = 'rest' }, { from = 18, at = 'tavern', doing = 'drink' }, { from = 22, at = 'home', doing = 'sleep' } })
life.owes('tie', 'zhou', 28, '面包账')
life.bond('zhou', 'tie', .4, '老邻居')
life.bond('boy', 'zhou', .4, '常见')
life.bond('boy', 'tie', .4, '常见')
life.plan('zhou', { kind = 'collect', who = 'tie', why = '面包账' })
";

        sealed class ScriptMind : IMindModel
        {
            public Func<MindAsk, string> Answer;
            public int Calls;
            public readonly List<MindAsk> Asked = new List<MindAsk>();
            public string Name => "script";

            public Task<MindReply> AskAsync(MindAsk ask, CancellationToken cancel)
            {
                lock (Asked)
                {
                    ++Calls;
                    Asked.Add(ask);
                }
                return Task.FromResult(new MindReply { Text = Answer(ask), Model = Name });
            }
        }

        static LifeWorld World(string code = Town)
        {
            var town = LifeCode.Evaluate(code, out string error);
            Assert.That(error, Is.Empty);
            return new LifeWorld(town, 1, 4 * LifeWorld.Hour);
        }

        static string Turn(string say, string act = "none", double amount = 0, double days = 0, bool end = false, string think = "", double anger = 0) =>
            "{\"think\":\"" + think + "\",\"say\":\"" + say + "\",\"anger\":" + anger.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"act\":{\"kind\":\"" + act + "\",\"amount\":" + amount + ",\"days\":" + days + "},\"end\":" + (end ? "true" : "false") + "}";

        const string Quiet = "{\"self\":\"照常\",\"concerns\":[],\"views\":[],\"day\":[]}";

        static string Said(LifeWorld w) => string.Join("\n", w.Events.Select(e => $"{e.Time:0.###} {e.Kind} {e.Person} {e.Other} {e.Place} {e.Doing} {e.Why}"));

        [Test]
        public async Task ADebtAskedForIsSaidByTheTwoAndTheWorldTakesWhatWasPaid()
        {
            var world = World();
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind != "talk" ? Quiet
                    : ask.Talk.Kind != "collect" ? Turn("嗯", end: true)
                    : ask.Who == "zhou" ? (ask.Turn == 0 ? Turn("老铁，那笔面包账……", think: "当着人说他要恼") : Turn("行，剩下的你记着。", end: true))
                    // The smith offers more than anyone has: the world pays what he has on him, not the 100 he said.
                    : Turn("先拿这些，剩下的过几天。", "pay", 100, think: "丢人"),
            };
            var minds = new MindTown(world, model);
            await minds.LiveAsync(LifeWorld.Day);
            var talk = world.Talks.Single(t => t.Kind == "collect");
            Assert.That(talk.Spoken, Is.True);
            Assert.That(talk.Outcome, Is.EqualTo("part"));
            Assert.That(talk.Amount, Is.GreaterThan(0).And.LessThan(28), "what he had, not what he said");
            Assert.That(world.Debts.Single().Amount, Is.EqualTo(28 - talk.Amount).Within(1e-9));
            Assert.That(talk.Lines.Select(l => l.Who + ":" + l.Text), Is.EqualTo(new[] { "zhou:老周，那笔面包账……".Replace("老周，", "老铁，"), "tie:先拿这些，剩下的过几天。", "zhou:行，剩下的你记着。" }));
            Assert.That(LifeLog.Write(world, 0, 1), Does.Contain("老铁：先拿这些，剩下的过几天。"));

            // Into the minds: the words and how it went for the two, with what each thought (only their own); the words for whoever heard.
            var zhou = minds.Minds["zhou"].Memories.Single(m => m.Kind == "talk" && m.Text.Contains("讨"));
            Assert.That(zhou.Text, Does.Contain("老周向老铁讨账").And.Contain("「先拿这些，剩下的过几天。」").And.Contain("当着人说他要恼").And.Not.Contain("丢人"));
            Assert.That(minds.Minds["tie"].Memories.Single(m => m.Kind == "talk" && m.Text.Contains("讨")).Text, Does.Contain("丢人").And.Not.Contain("当着人说他要恼"));
            Assert.That(minds.Minds["boy"].Memories.Any(m => m.Kind == "saw" && m.Text.Contains("在旁边听见") && m.Text.Contains("先拿这些")), Is.True, talk.Place + " " + LifeLog.Clock(talk.Time) + " saw: " + string.Join(",", talk.Saw) + "\n" +
                string.Join("\n", minds.Minds["boy"].Memories.Select(m => m.Text)));
            // The one whose turn it was was told who is by and what was said so far.
            var second = model.Asked.First(a => a.Kind == "talk" && a.Turn == 1);
            Assert.That(second.Who, Is.EqualTo("tie"));
            Assert.That(second.User, Does.Contain("老周来找他，讨他欠老周的 28 文").And.Contain("旁边有 阿海").And.Contain("老周：老铁，那笔面包账……"));
            Assert.That(second.System, Does.Contain("anger 是他说这句时心里的火气").And.Not.Contain("flare"));
        }

        [Test]
        public async Task ARowIsTheWorldsQuarrel()
        {
            // Both hot, one after the other: the world makes a row of it (the minds only said how angry they were).
            var world = World();
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind != "talk" ? Quiet
                    : ask.Who == "zhou" ? Turn("老铁，还钱！", anger: .7) : Turn("你当着这么多人逼我？", anger: .8),
            };
            var minds = new MindTown(world, model);
            await minds.LiveAsync(LifeWorld.Day);
            var talk = world.Talks.Single(t => t.Kind == "collect");
            Assert.That(talk.Outcome, Is.EqualTo("quarrel"));
            Assert.That(talk.Lines[1].Motion, Is.EqualTo("talk.angry"));
            var last = model.Asked.Last(a => a.Kind == "talk");
            Assert.That(last.User, Does.Contain("老铁（动了气）：你当着这么多人逼我？").And.Contain("两人已经吵起来了"));
            Assert.That(world.StateOf("tie").Close("zhou"), Is.LessThan(0));
            // After a row, one line more for the other, then it is over.
            Assert.That(talk.Lines.Count, Is.EqualTo(3));
            // The grudges are the world's, and the minds are told: that night, and in the next talk between them.
            Assert.That(world.SoreDays("tie", "zhou"), Is.GreaterThan(1));
            await minds.LiveAsync(LifeWorld.Day + 4 * LifeWorld.Hour);
            var night = model.Asked.Last(a => a.Kind == "night" && a.Who == "tie");
            Assert.That(night.User, Does.Contain("他心里的气还没消的：老周"));
            Assert.That(night.User, Does.Contain("此刻心里："), "his mood, as the world has it");
            Assert.That(night.System, Does.Contain("不会因为一句好话就过去"));
        }

        [Test]
        public async Task OneHotLineAnsweredCalmlyIsNoRow()
        {
            var world = World();
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind != "talk" ? Quiet
                    : ask.Who == "zhou" ? (ask.Turn == 0 ? Turn("老铁，还钱！", anger: .7) : Turn("行，三天。", end: true))
                    : Turn("我手头真没有，宽我三天。", "promise", days: 3, anger: .2),
            };
            var minds = new MindTown(world, model);
            await minds.LiveAsync(LifeWorld.Day);
            var talk = world.Talks.Single(t => t.Kind == "collect");
            Assert.That(talk.Outcome, Is.EqualTo("begged"));
            Assert.That(talk.Lines[0].Motion, Is.EqualTo("talk.angry"), "said angrily all the same");
            Assert.That(talk.Lines[1].Motion, Is.EqualTo("talk"));
        }

        static string Circling(string why) => Town.Replace("life.plan('zhou', { kind = 'collect', who = 'tie', why = '面包账' })", "").Replace("life.owes('tie', 'zhou', 28, '面包账')", "")
            + "life.plan('boy', { kind = 'talk', who = 'tie', why = '" + why + "' })\n";

        [Test]
        public async Task RoundAndRoundHeatedTheyPartOnBadTerms()
        {
            var world = World(Circling("船位的事"));
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind != "talk" ? Quiet
                    : ask.Who == "boy" ? Turn("那船位本来就是我的。", anger: .5) : Turn("谁先到算谁的。", anger: .4),
            };
            var minds = new MindTown(world, model);
            await minds.LiveAsync(LifeWorld.Day);
            var talk = world.Talks.Single(t => t.Kind == "talk");
            Assert.That(talk.Lines.Count, Is.EqualTo(LifeWorld.Circling), "ended by the world, not the line cap");
            Assert.That(talk.Soured, Is.True);
            Assert.That(talk.Outcome, Is.Not.EqualTo("quarrel"));
            Assert.That(world.SoreDays("boy", "tie"), Is.GreaterThan(0));
            Assert.That(world.SoreDays("tie", "boy"), Is.GreaterThan(world.SoreDays("boy", "tie")), "the hot-tempered one stays sore longer");
            Assert.That(LifeLog.Describe(talk, world), Does.Contain("阿海找老铁谈“船位的事”，不欢而散"));
            Assert.That(minds.Minds["tie"].Memories.Any(m => m.Kind == "talk" && m.Text.Contains("不欢而散")), Is.True);
        }

        [Test]
        public async Task ATalkStillHeatingUpOrGettingSomewhereIsLeftToRun()
        {
            // Climbing: each line a little hotter, short of a row; it runs to the line cap.
            var world = World(Circling("船位的事"));
            var model = new ScriptMind { Answer = ask => ask.Kind != "talk" ? Quiet : Turn("……", anger: .3 + .04 * ask.Turn) };
            await new MindTown(world, model).LiveAsync(LifeWorld.Day);
            var talk = world.Talks.Single(t => t.Kind == "talk");
            Assert.That(talk.Soured, Is.False);
            Assert.That(talk.Outcome, Is.Not.EqualTo("quarrel"));
            Assert.That(talk.Lines.Count, Is.EqualTo(8));
            // Heated but something gives (a promise every few lines): not going round in circles.
            var world2 = World(Circling("借钱修船"));
            var model2 = new ScriptMind
            {
                Answer = ask => ask.Kind != "talk" ? Quiet
                    : ask.Turn == 3 ? Turn("行，三天里给你。", "promise", 3, 3, anger: .4) : Turn("……", anger: .5),
            };
            await new MindTown(world2, model2).LiveAsync(LifeWorld.Day);
            Assert.That(world2.Talks.Single(t => t.Kind == "talk").Soured, Is.False);
        }

        [Test]
        public void TheSameAngerRunsHotterInTheHotTemperedTheDrunkAndTheSore()
        {
            var world = World();
            var ask = new LifeTalkAsk { Kind = "collect", A = "zhou", B = "tie", Place = "tavern" };
            // The smith (temper .9, proud .9) runs hotter than the baker (no tact, but even-tempered) on the same anger.
            Assert.That(world.Heat(ask, "tie", .5), Is.GreaterThan(world.Heat(new LifeTalkAsk { Kind = "talk", A = "tie", B = "boy" }, "boy", .5)));
            double before = world.Heat(ask, "tie", .5);
            // In front of four, pressed for a debt, the proud one burns hotter.
            ask.Saw.AddRange(new[] { "boy", "x", "y", "z" });
            Assert.That(world.Heat(ask, "tie", .5), Is.GreaterThan(before));
            // One line alone boils over only near the top; two hot ones in a row are a row.
            Assert.That(world.Flared(ask, new[] { ("tie", .5) }), Is.False);
            Assert.That(world.Flared(ask, new[] { ("tie", 1.0) }), Is.True);
            Assert.That(world.Flared(ask, new[] { ("zhou", .7), ("tie", .6) }), Is.True);
            Assert.That(world.Flared(ask, new[] { ("zhou", .7), ("tie", .2) }), Is.False);
        }

        [Test]
        public async Task SomeoneTheyMeanToTalkToIsFoundAndTheTalkIsTheirs()
        {
            var world = World(Town.Replace("life.plan('zhou', { kind = 'collect', who = 'tie', why = '面包账' })", "").Replace("life.owes('tie', 'zhou', 28, '面包账')", ""));
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind == "night"
                    ? (ask.Who == "boy" && ask.Day == 1 ? "{\"self\":\"想出海\",\"talks\":[{\"who\":\"tie\",\"about\":\"想跟老铁借点钱修船\",\"alone\":false}],\"day\":[]}" : Quiet)
                    : ask.Who == "boy" ? Turn("老铁，借我几文修船？") : Turn("拿去，三天还我。", "pay", 4, end: true),
            };
            var minds = new MindTown(world, model);
            await minds.LiveAsync(LifeWorld.Day + 4 * LifeWorld.Hour);
            Assert.That(minds.Diary(1), Does.Contain("想找老铁谈：想跟老铁借点钱修船"));
            Assert.That(world.StateOf("boy").Plans.Any(p => p.Kind == "talk" && p.Who == "tie"), Is.True);
            await minds.LiveAsync(2 * LifeWorld.Day);
            var talk = world.Talks.Single(t => t.Kind == "talk");
            Assert.That((talk.A, talk.B, talk.About), Is.EqualTo(("boy", "tie", "想跟老铁借点钱修船")));
            Assert.That(talk.Outcome, Is.EqualTo("talked"));
            Assert.That(talk.Amount, Is.EqualTo(4));
            Assert.That(world.StateOf("boy").Plans.Any(p => p.Kind == "talk"), Is.False, "done");
            Assert.That(LifeLog.Write(world, 1, 1), Does.Contain("阿海找老铁谈“想跟老铁借点钱修船”"));
            var opening = model.Asked.First(a => a.Kind == "talk" && a.Turn == 0);
            Assert.That(opening.User, Does.Contain("他来找老铁，想谈的是：想跟老铁借点钱修船"));
            Assert.That(model.Asked.First(a => a.Kind == "talk" && a.Turn == 1).User, Does.Contain("阿海来找他，说有话要说").And.Not.Contain("借点钱修船。\n"));
        }

        [Test]
        public async Task ATalkWantedAloneWithAKeeperNeverWithoutACrowdStillHappens()
        {
            // The keeper is at the tavern till late, never with fewer than six drinking; the boy wants a word with him, alone.
            string crowd = @"
life.place{ id = 'tavern', name = '酒馆', kind = 'tavern', at = {30, 15, 10}, open = {11, 24}, keeper = 'wang' }
for i = 1, 8 do life.place{ id = 'h' .. i, kind = 'home', at = {-40 - 10 * i, 10, 15}, inside = true } end
life.person{ id = 'wang', name = '王掌柜', code = 'people/wang', home = 'h1', work = 'tavern', money = 50 }
life.habit('wang', { { from = 11, at = 'work', doing = 'work' }, { from = 23, at = 'home', doing = 'sleep' } })
life.person{ id = 'boy', name = '阿海', code = 'people/boy', home = 'h2', money = 9 }
life.habit('boy', { { from = 7, at = 'home', doing = 'rest' }, { from = 18, at = 'tavern', doing = 'drink' }, { from = 22, at = 'home', doing = 'sleep' } })
for i = 1, 6 do
  life.person{ id = 'd' .. i, name = '酒客' .. i, code = 'people/d', home = 'h' .. (i + 2), money = 30 }
  life.habit('d' .. i, { { from = 7, at = 'home', doing = 'rest' }, { from = 11, at = 'tavern', doing = 'drink' }, { from = 22.5, at = 'home', doing = 'sleep' } })
end
";
            // (At his own door in the morning, if he is there at an hour one calls on people; else where he is all day.)
            foreach (bool home in new[] { true, false })
            {
                var world = World(home ? crowd : crowd.Replace("open = {11, 24}", "open = {7, 24}").Replace("from = 11, at = 'work'", "from = 7, at = 'work'").Replace("{ from = 7, at = 'home', doing = 'rest' }, { from = 11, at = 'tavern'", "{ from = 7, at = 'tavern'"));
                var model = new ScriptMind
                {
                    Answer = ask => ask.Kind == "night" ? (ask.Who == "boy" && ask.Day == 1 ? "{\"self\":\"\",\"talks\":[{\"who\":\"wang\",\"about\":\"那笔酒钱宽限几天\",\"alone\":true}],\"day\":[]}" : Quiet)
                        : Turn("嗯。", end: true),
                };
                await new MindTown(world, model).LiveAsync(LifeWorld.Day + 22 * LifeWorld.Hour);
                var talk = world.Talks.SingleOrDefault(t => t.Kind == "talk" && t.A == "boy");
                Assert.That(talk, Is.Not.Null, "had, crowd or not");
                Assert.That(talk.B, Is.EqualTo("wang"));
                if (home)
                    Assert.That((talk.Place, talk.Saw.Count), Is.EqualTo(("h1", 0)), "alone, as he wanted it");
                else
                    Assert.That(talk.Saw.Count, Is.GreaterThanOrEqualTo(3), "in front of the drinkers, there being no other time");
            }
        }

        [Test]
        public async Task WhatIsPromisedInATalkIsKeptByTheWorld()
        {
            // The boy owes the smith ten, goes to pay part and ask for more; the smith, well off, agrees to mend his boat hook.
            string town = Town.Replace("life.plan('zhou', { kind = 'collect', who = 'tie', why = '面包账' })", "").Replace("life.owes('tie', 'zhou', 28, '面包账')", "")
                .Replace("work = 'smithy', money = 2,", "work = 'smithy', money = 80,")
                // Four coins: what he pays, and too few to pay off the ten by the rules before they talk.
                .Replace("life.person{ id = 'boy', name = '阿海', code = 'people/boy', home = 'h3',", "life.person{ id = 'boy', name = '阿海', code = 'people/boy', home = 'h3', money = 4,")
                + "life.owes('boy', 'tie', 10, '借的')\nlife.plan('boy', { kind = 'talk', who = 'tie', why = '还上一点，再借点修船' })\n";
            var world = World(town);
            var model = new ScriptMind();
            // The boy pays four, then promises five back in three days; the smith promises to mend his boat hook in two.
            var boyTurns = 0;
            model.Answer = ask => ask.Kind != "talk" ? Quiet
                : ask.Talk.Kind != "talk" ? Turn("改天再说", end: true)
                : ask.Who == "boy" ? (boyTurns++ == 0 ? Turn("先还你四文，再借五文修船。", "pay", 4) : Turn("三天后五文一定还上。", "promise", 5, 3, end: true))
                : ask.Turn == 1 ? Turn("行，五文拿去。顺便你那船钩子我两天里给你修好。", "promise", 0, 2) : Turn("就这么说。", end: true);
            var minds = new MindTown(world, model);
            await minds.LiveAsync(LifeWorld.Day + 4 * LifeWorld.Hour);
            var talk = world.Talks.Single(t => t.Kind == "talk");
            Assert.That(world.Debts.Single(d => d.Debtor == "boy").Amount, Is.EqualTo(10 - 4 + 5), "four paid against it, five promised on it");
            Assert.That(world.Debts.Single(d => d.Debtor == "boy").Promised, Is.EqualTo(talk.Time + 3 * LifeWorld.Day).Within(1e-6));
            Assert.That(world.StateOf("tie").Plans.Any(p => p.Kind == "promise" && p.Who == "boy" && p.Why == "还上一点，再借点修船"), Is.True);
            Assert.That(world.StateOf("boy").Plans.Any(p => p.Kind == "promised" && p.Who == "tie"), Is.True);
            // Both are told that night.
            var night = model.Asked.Last(a => a.Kind == "night" && a.Who == "boy");
            Assert.That(night.User, Does.Contain("老铁答应过他：还上一点，再借点修船（还剩").And.Contain("他欠 老铁（tie）11 文"));
            Assert.That(model.Asked.Last(a => a.Kind == "night" && a.Who == "tie").User, Does.Contain("他答应过阿海：还上一点，再借点修船"));
        }

        [Test]
        public async Task BeforeTheyWakeTheMindsOnlyListen()
        {
            // A day by the rules alone (a warm-up): the debt is asked for by the rules, the minds take it in, nobody is asked anything.
            var world = World();
            var model = new ScriptMind { Answer = ask => ask.Kind == "talk" ? Turn("嗯", end: true) : Quiet };
            var minds = new MindTown(world, model);
            world.Advance(LifeWorld.Day);
            Assert.That(minds.Awake, Is.False);
            Assert.That(world.Pending, Is.Null);
            Assert.That(world.Feelings, Is.False);
            var collect = world.Talks.First(t => t.Kind == "collect");
            Assert.That(collect.Spoken, Is.False, "the rules said it");
            Assert.That(minds.Minds["tie"].Memories.Any(m => m.Text.Contains("老周向老铁讨")), Is.True, "but he remembers it");
            Assert.That(model.Calls, Is.EqualTo(0));
            // Then they take over: the night is theirs, and so are the talks from then on.
            await minds.LiveAsync(LifeWorld.Day + 4 * LifeWorld.Hour);
            Assert.That(minds.Awake, Is.True);
            Assert.That(world.Feelings, Is.True);
            Assert.That(model.Asked.Any(a => a.Kind == "night" && a.Day == 1), Is.True);
            Assert.That(model.Asked.First(a => a.Kind == "night" && a.Who == "tie").User, Does.Contain("老周向老铁讨"), "what he took in before waking");
        }

        [Test]
        public async Task TalksAskedAgainAreNotAskedAndTheDaysAreTheSame()
        {
            string Answer(MindAsk ask) => ask.Kind != "talk" ? Quiet : ask.Who == "zhou" ? Turn("老铁，那笔账。") : Turn("三天后。", "promise", days: 3, end: true);
            var first = new ScriptMind { Answer = Answer };
            var w1 = World();
            var m1 = new MindTown(w1, first);
            await m1.LiveAsync(2 * LifeWorld.Day);
            string folder = TestTemp.Folder("talks");
            m1.Log.Save(folder);
            Assert.That(first.Asked.Count(a => a.Kind == "talk"), Is.GreaterThan(0));
            var again = new ScriptMind { Answer = Answer };
            var w2 = World();
            await new MindTown(w2, again, MindLog.Load(folder)).LiveAsync(2 * LifeWorld.Day);
            Assert.That(again.Calls, Is.EqualTo(0));
            Assert.That(Said(w2), Is.EqualTo(Said(w1)));
            Assert.That(w2.Talks.Where(t => t.Spoken).SelectMany(t => t.Lines.Select(l => l.Text)), Is.EqualTo(w1.Talks.Where(t => t.Spoken).SelectMany(t => t.Lines.Select(l => l.Text))));
        }

        [Test]
        public void WhenThingsWereIsSaidAsOneWouldSayIt()
        {
            double now = 10 * LifeWorld.Day + 8 * LifeWorld.Hour + 32 * LifeWorld.Minute;
            Assert.That(MindAsks.Ago(now - 30, now), Is.EqualTo("刚才"));
            Assert.That(MindAsks.Ago(now - 8 * LifeWorld.Minute, now), Is.EqualTo("8 分钟前"), "a talk minutes ago is not yesterday");
            Assert.That(MindAsks.Ago(now - 2 * LifeWorld.Hour, now), Does.StartWith("今天 "));
            Assert.That(MindAsks.Ago(now - 14 * LifeWorld.Hour, now), Does.StartWith("昨天 "));
            Assert.That(MindAsks.Ago(now - 3 * LifeWorld.Day, now), Is.EqualTo("3 天前"));
        }

        [Test]
        public void WithoutMindsAPlannedTalkIsSettledByTheRulesAndTheWorldNeverWaits()
        {
            var world = World(Town + "life.plan('boy', { kind = 'talk', who = 'zhou', why = '想问问他' })");
            world.Advance(2 * LifeWorld.Day);
            Assert.That(world.Pending, Is.Null);
            // (LifeWrongs.SpeaksOf: granted, turned down or blown up over, by who the two are; turned down, asked once more some days on.)
            var talk = world.Talks.First(t => t.A == "boy" && t.B == "zhou" && t.Kind == "talk");
            Assert.That(talk.Outcome, Is.AnyOf("agreed", "refused", "quarrel"));
            Assert.That(talk.About, Is.EqualTo("想问问他"));
            Assert.That(world.StateOf("boy").Plans.Count(p => p.Kind == "talk"), Is.EqualTo(talk.Outcome == "refused" ? 1 : 0));
            Assert.That(world.Talks.Any(t => t.Spoken), Is.False);
        }

        [Test]
        public void AWaitingTalkStopsTheWorld()
        {
            var world = World();
            world.Minded = (kind, a, b) => true;
            world.Advance(LifeWorld.Day);
            Assert.That(world.Pending, Is.Not.Null);
            Assert.That(world.Pending.Kind, Is.EqualTo("collect"));
            Assert.That(world.Pending.Owed, Is.EqualTo(28));
            Assert.That(world.Now, Is.LessThan(LifeWorld.Day));
            Assert.Throws<InvalidOperationException>(() => world.Advance(LifeWorld.Day));
            var talk = world.Finish(new LifeTalkSaid { Acts = { new LifeTalkAct { Who = "tie", Kind = "promise", Days = 5 } } });
            Assert.That(talk.Outcome, Is.EqualTo("begged"));
            Assert.That(world.Debts.Single().Promised, Is.EqualTo(talk.Time + 5 * LifeWorld.Day).Within(1e-6));
            world.Minded = null;
            world.Advance(LifeWorld.Day);
            Assert.That(world.Now, Is.EqualTo(LifeWorld.Day));
        }
    }
}
