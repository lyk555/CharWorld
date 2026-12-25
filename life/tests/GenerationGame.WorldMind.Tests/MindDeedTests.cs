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
    /// <summary>Deeds a mind plans at night, ruled on by the referee and done by the world (Docs/SocialSim_Architecture_20261204.md 4.3, 29).</summary>
    public class MindDeedTests
    {
        // The boy owes the smith two (too little for the rules to ask for, and he has too little to pay it off by them) and spends his mornings at the smithy; the baker keeps the square all day, alone.
        const string Town = @"
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'smithy', name = '铁匠铺', kind = 'yard', at = {110, -2, 2} }
for i = 1, 3 do life.place{ id = 'h' .. i, kind = 'home', at = {-40 - 10 * i, 10, 15}, inside = true } end
life.person{ id = 'zhou', name = '老周', code = 'people/zhou', home = 'h1', money = 5 }
life.habit('zhou', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'tie', name = '老铁', code = 'people/tie', home = 'h2', work = 'smithy', money = 2 }
life.habit('tie', { { from = 7, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'boy', name = '阿海', code = 'people/boy', home = 'h3', money = 3 }
life.habit('boy', { { from = 7, at = 'smithy', doing = 'rest' }, { from = 18, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.owes('boy', 'tie', 2, '借的')
life.bond('boy', 'tie', .4, '常见')
";

        const string Quiet = "{\"self\":\"照常\",\"concerns\":[],\"views\":[],\"day\":[]}";

        sealed class ScriptMind : IMindModel
        {
            public Func<MindAsk, string> Answer;
            public readonly List<MindAsk> Asked = new List<MindAsk>();
            public string Name => "script";

            public Task<MindReply> AskAsync(MindAsk ask, CancellationToken cancel)
            {
                lock (Asked)
                    Asked.Add(ask);
                return Task.FromResult(new MindReply { Text = Answer(ask), Model = Name });
            }
        }

        static LifeWorld World()
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            return new LifeWorld(town, 1, 4 * LifeWorld.Hour);
        }

        /// <summary>A first night where one person plans one deed; every other night quiet.</summary>
        static string Night(MindAsk ask, string who, string deed) =>
            ask.Who == who && ask.Day == 1 ? "{\"self\":\"想着这件事\",\"concerns\":[],\"views\":[],\"day\":[],\"deeds\":[" + deed + "]}" : Quiet;

        const string Paid = "{\"ok\":true,\"why\":\"钱在他身上\",\"minutes\":10,\"ops\":[{\"op\":\"money\",\"who\":\"boy\",\"to\":\"tie\",\"amount\":2},{\"op\":\"seen\",\"text\":\"阿海把两文钱塞到老铁手里\"}]}";

        [Test]
        public async Task ADeedPlannedAtNightIsDoneTheNextDayAndTheWorldKeepsIt()
        {
            var world = World();
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind == "night" ? Night(ask, "boy", "{\"what\":\"还老铁两文\",\"who\":\"tie\",\"at\":\"\",\"from\":\"8:00\"}")
                    : ask.Kind == "referee" ? Paid : "{}",
            };
            var minds = new MindTown(world, model);
            await minds.LiveAsync(LifeWorld.Day + 12 * LifeWorld.Hour);
            var deed = world.Talks.Single(t => t.Kind == "deed");
            Assert.That((deed.A, deed.B, deed.Outcome), Is.EqualTo(("boy", "tie", "done")));
            Assert.That(deed.Time, Is.GreaterThanOrEqualTo(LifeWorld.Day + 8 * LifeWorld.Hour), "from the hour it was planned for");
            Assert.That(deed.Place, Is.EqualTo("smithy"), "where the two met");
            Assert.That(deed.Amount, Is.EqualTo(2));
            Assert.That(world.Debts.All(d => d.Amount == 0), Is.True, "paid against what he owed");
            Assert.That(world.StateOf("boy").Plans.Any(p => p.Kind == "deed"), Is.False, "done, so no longer meant");
            Assert.That(LifeLog.Describe(deed, world), Does.StartWith("阿海还老铁两文"));
            Assert.That(minds.Minds["tie"].Memories.Any(m => m.Text.Contains("阿海还老铁两文")), Is.True);
            Assert.That(world.StateOf("tie").Heard.Any(h => h.News.Text == "阿海把两文钱塞到老铁手里"), Is.True, "news that can go round");
            Assert.That(minds.Diary(1), Does.Contain("要做：还老铁两文（对老铁）"));
            // The referee was told what it needs, and the rules it judges by.
            var asked = model.Asked.Single(a => a.Kind == "referee");
            Assert.That(asked.User, Does.Contain("做事的人：阿海（boy）").And.Contain("对方：老铁（tie）").And.Contain("阿海 欠 老铁 2 文").And.Contain("他要做的事：还老铁两文"));
            Assert.That(asked.System, Does.Contain("得当面谈").And.Contain("money"));
        }

        [Test]
        public async Task WhatNeedsTheOthersYesIsNotTheReferees()
        {
            var world = World();
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind == "night" ? Night(ask, "boy", "{\"what\":\"向老铁借十文\",\"who\":\"tie\",\"from\":\"8:00\"}")
                    : ask.Kind == "referee" ? "{\"ok\":false,\"why\":\"得当面谈\",\"ops\":[]}" : "{}",
            };
            var minds = new MindTown(world, model);
            await minds.LiveAsync(LifeWorld.Day + 12 * LifeWorld.Hour);
            var deed = world.Talks.Single(t => t.Kind == "deed");
            Assert.That(deed.Outcome, Is.EqualTo("failed"));
            Assert.That(deed.Amount, Is.Zero, "nothing moved");
            Assert.That(world.Debts.Single().Amount, Is.EqualTo(2));
            Assert.That(LifeLog.Describe(deed, world), Does.StartWith("阿海想向老铁借十文，没成：得当面谈"));
            Assert.That(minds.Minds["boy"].Memories.Any(m => m.Text.Contains("没成：得当面谈")), Is.True, "he knows why, for the night");
        }

        [Test]
        public async Task WhatTheWorldCannotDoIsLeftOutAndTheWorldGoesOn()
        {
            var world = World();
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind == "night" ? Night(ask, "boy", "{\"what\":\"把身上的钱都给老铁\",\"who\":\"tie\",\"from\":\"8:00\"}")
                    : ask.Kind == "referee" ? "{\"ok\":true,\"why\":\"他愿意\",\"ops\":[{\"op\":\"money\",\"who\":\"boy\",\"to\":\"tie\",\"amount\":100},{\"op\":\"goods\",\"who\":\"boy\",\"to\":\"tie\",\"what\":\"gold\",\"amount\":1}," +
                                              "{\"op\":\"money\",\"who\":\"nobody\",\"to\":\"tie\",\"amount\":1},{\"op\":\"fly\",\"who\":\"boy\"}]}" : "{}",
            };
            var minds = new MindTown(world, model);
            await minds.LiveAsync(2 * LifeWorld.Day);
            var deed = world.Talks.Single(t => t.Kind == "deed");
            Assert.That(deed.Outcome, Is.EqualTo("done"));
            Assert.That(world.StateOf("boy").Money, Is.EqualTo(0), "only what he had");
            Assert.That(deed.Amount, Is.EqualTo(3));
            Assert.That(deed.Problems, Has.Count.EqualTo(3), string.Join(" / ", deed.Problems));
            Assert.That(world.Now, Is.EqualTo(2 * LifeWorld.Day), "the world went on");
        }

        [Test]
        public async Task ADeedThatHandsOverWhatIsNotThereDoesNotGoAndNobodySeesIt()
        {
            var world = World();
            world.StateOf("boy").Money = 0;
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind == "night" ? Night(ask, "boy", "{\"what\":\"把欠的两文还给老铁\",\"who\":\"tie\",\"from\":\"8:00\"}")
                    : ask.Kind == "referee" ? Paid
                    : ask.Kind == "react" ? "{\"think\":\"先挣了再说\",\"act\":\"none\"}" : "{}",
            };
            var minds = new MindTown(world, model);
            await minds.LiveAsync(LifeWorld.Day + 12 * LifeWorld.Hour);
            var deed = world.Talks.Single(t => t.Kind == "deed");
            Assert.That((deed.Outcome, deed.Ruling, deed.News), Is.EqualTo(("failed", "阿海身上一文钱也没有", (LifeNews)null)));
            Assert.That(world.StateOf("tie").Heard.Any(h => h.News.Text.Contains("塞到老铁手里")), Is.False, "nobody saw what did not happen");
            Assert.That(model.Asked.First(a => a.Kind == "react" && a.Who == "boy").User, Does.Contain("没成：阿海身上一文钱也没有"));
        }

        [Test]
        public async Task ADeedAtAPlaceIsDoneThereEvenAlone()
        {
            var world = World();
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind == "night" ? Night(ask, "zhou", "{\"what\":\"在广场上把昨天剩的面包边摆出来给人拿\",\"at\":\"square\",\"from\":\"10:00\"}")
                    : ask.Kind == "referee" ? "{\"ok\":true,\"why\":\"自己的东西\",\"minutes\":30,\"ops\":[{\"op\":\"seen\",\"text\":\"老周在广场摆出一筐面包边\"}]}" : "{}",
            };
            var minds = new MindTown(world, model);
            await minds.LiveAsync(LifeWorld.Day + 14 * LifeWorld.Hour);
            var deed = world.Talks.Single(t => t.Kind == "deed");
            Assert.That((deed.A, deed.Place, deed.Outcome), Is.EqualTo(("zhou", "square", "done")));
            Assert.That(deed.Time, Is.InRange(LifeWorld.Day + 10 * LifeWorld.Hour, LifeWorld.Day + 10.5 * LifeWorld.Hour), "when it was meant, with nobody else there");
            Assert.That(deed.Seconds, Is.EqualTo(30 * LifeWorld.Minute));
        }

        const string Said = "{\"think\":\"\",\"say\":\"嗯。\",\"anger\":0.1,\"act\":{\"kind\":\"none\"},\"end\":true}";

        [Test]
        public async Task ADeedThatDidNotGoIsAnsweredAtOnceAndTheTalkIsThatDay()
        {
            var world = World();
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind == "night" ? Night(ask, "boy", "{\"what\":\"向老铁借十文\",\"who\":\"tie\",\"from\":\"8:00\"}")
                    : ask.Kind == "referee" ? "{\"ok\":false,\"why\":\"得当面谈\",\"ops\":[]}"
                    : ask.Kind == "react" && ask.Who == "boy" ? "{\"think\":\"那就当面开口\",\"act\":\"talk\",\"who\":\"tie\",\"about\":\"借十文修船\",\"alone\":false}"
                    : ask.Kind == "react" ? "{\"think\":\"随他\",\"act\":\"none\"}"
                    : ask.Kind == "talk" ? Said : "{}",
            };
            var minds = new MindTown(world, model);
            await minds.LiveAsync(LifeWorld.Day + 14 * LifeWorld.Hour);
            var deed = world.Talks.Single(t => t.Kind == "deed");
            var react = model.Asked.First(a => a.Kind == "react" && a.Who == "boy");
            Assert.That(react.User, Does.Contain("刚才：你想向老铁借十文，没成：得当面谈"));
            Assert.That(minds.Reacted.Single(r => r.Who == "boy").Think, Is.EqualTo("那就当面开口"));
            var talk = world.Talks.Single(t => t.Kind == "talk" && t.A == "boy");
            Assert.That((talk.B, talk.About), Is.EqualTo(("tie", "借十文修船")));
            Assert.That(talk.Time, Is.GreaterThan(deed.Time).And.LessThan(LifeWorld.Day + 14 * LifeWorld.Hour), "the same day, not after a night");
            Assert.That(minds.Diary(1), Does.Contain("当场").And.Contain("去找老铁谈：借十文修船"));
            Assert.That(minds.Minds["boy"].Memories.Any(m => m.Text.Contains("他心里想：那就当面开口")), Is.True);
        }

        [Test]
        public async Task WhoADeedIsDoneToHasSomethingToSayToIt()
        {
            var world = World();
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind == "night" ? Night(ask, "boy", "{\"what\":\"还老铁两文\",\"who\":\"tie\",\"from\":\"8:00\"}")
                    : ask.Kind == "referee" ? Paid
                    : ask.Kind == "react" ? "{\"think\":\"这小子还算有良心\",\"act\":\"none\"}" : "{}",
            };
            var minds = new MindTown(world, model);
            await minds.LiveAsync(LifeWorld.Day + 12 * LifeWorld.Hour);
            var react = model.Asked.Single(a => a.Kind == "react");
            Assert.That(react.Who, Is.EqualTo("tie"));
            Assert.That(react.User, Does.Contain("刚才：阿海还老铁两文（阿海把两文钱塞到老铁手里）").And.Contain("他记得和阿海有关的"));
            Assert.That(world.StateOf("tie").Plans.Any(p => p.Kind == "talk" || p.Kind == "deed"), Is.False, "none: the day goes on");
            Assert.That(minds.Minds["tie"].Memories.Any(m => m.Text.Contains("这小子还算有良心")), Is.True);
        }

        [Test]
        public async Task RulingsAreKeptAndLivedAgainWithoutAsking()
        {
            string Answer(MindAsk ask) => ask.Kind == "night" ? Night(ask, "boy", "{\"what\":\"还老铁两文\",\"who\":\"tie\",\"from\":\"8:00\"}") : ask.Kind == "referee" ? Paid : "{}";
            var first = new ScriptMind { Answer = Answer };
            var w1 = World();
            var m1 = new MindTown(w1, first);
            await m1.LiveAsync(2 * LifeWorld.Day);
            string folder = TestTemp.Folder("deeds");
            m1.Log.Save(folder);
            var again = new ScriptMind { Answer = _ => throw new InvalidOperationException("asked again") };
            var w2 = World();
            await new MindTown(w2, again, MindLog.Load(folder)).LiveAsync(2 * LifeWorld.Day);
            Assert.That(again.Asked, Is.Empty);
            Assert.That(w2.Talks.Where(t => t.Kind == "deed").Select(t => LifeLog.Describe(t, w2)), Is.EqualTo(w1.Talks.Where(t => t.Kind == "deed").Select(t => LifeLog.Describe(t, w1))));
            Assert.That(w2.StateOf("tie").Money, Is.EqualTo(w1.StateOf("tie").Money));
        }
            static string Turn(string say, bool end = false) =>
            "{\"think\":\"\",\"say\":\"" + say + "\",\"anger\":0.1,\"act\":{\"kind\":\"none\"},\"end\":" + (end ? "true" : "false") + "}";

        [Test]
        public async Task TheRefereeHearsWhatTheTwoAgreedInATalk()
        {
            // Night 1: the boy means to ask the smith whether he can work the two off; night 2: he means to do it.
            var world = World();
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind == "night"
                    ? ask.Who == "boy" && ask.Day == 1 ? "{\"self\":\"\",\"talks\":[{\"who\":\"tie\",\"about\":\"拿拉风箱抵那两文\",\"alone\":false}],\"day\":[]}"
                    : ask.Who == "boy" && ask.Day == 2 ? "{\"self\":\"\",\"concerns\":[],\"views\":[],\"day\":[],\"deeds\":[{\"what\":\"替老铁拉一上午风箱，抵那两文\",\"who\":\"tie\",\"at\":\"smithy\",\"from\":\"8:00\"}]}"
                    : Quiet
                    : ask.Kind == "talk" ? (ask.Who == "boy" ? (ask.Turn == 0 ? Turn("铁叔，我替你拉风箱抵那两文，成不？") : Turn("那我明早来。", end: true)) : Turn("成，明早来拉一上午，两文就算了。"))
                    : ask.Kind == "referee" ? "{\"ok\":true,\"why\":\"两人说好了\",\"minutes\":120,\"ops\":[]}" : "{}",
            };
            var minds = new MindTown(world, model);
            await minds.LiveAsync(2 * LifeWorld.Day + 12 * LifeWorld.Hour);
            Assert.That(world.Talks.Any(t => t.Kind == "talk" && t.A == "boy" && t.Spoken), Is.True, "they talked first");
            var asked = model.Asked.Single(a => a.Kind == "referee");
            Assert.That(asked.User, Does.Contain("两人谈过：").And.Contain("阿海找老铁谈“拿拉风箱抵那两文”，老铁应了").And.Contain("老铁：「成，明早来拉一上午，两文就算了。」"));
            Assert.That(asked.System, Does.Contain("两人谈过、对方应了"));
        }

        [Test]
        public async Task AWorldKeptWithADeedAheadGoesOnWithNobodyThinking()
        {
            var world = World();
            var model = new ScriptMind { Answer = ask => ask.Kind == "night" ? Night(ask, "boy", "{\"what\":\"把欠的两文还给老铁\",\"who\":\"tie\",\"from\":\"8:00\"}") : "{}" };
            var minds = new MindTown(world, model);
            await minds.LiveAsync(LifeWorld.Day + 6 * LifeWorld.Hour);
            Assert.That(world.StateOf("boy").Plans.Any(p => p.Kind == "deed"), Is.True);
            var text = new System.IO.StringWriter();
            world.SaveState(text);
            var again = LifeWorld.LoadState(LifeCode.Evaluate(Town, out _), new System.IO.StringReader(text.ToString()));
            again.WithoutMinds();
            again.Advance(4 * LifeWorld.Day);
            Assert.That(again.Now, Is.EqualTo(4 * LifeWorld.Day));
        }
    }
}
