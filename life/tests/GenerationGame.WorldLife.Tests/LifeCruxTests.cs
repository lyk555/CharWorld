using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GenerationGame.Text;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>
    /// A moment somebody could go either way (LifeCrux): with minds the dice say only that it comes to them; what they do is asked of themselves,
    /// and where nobody answers nothing is done.
    /// </summary>
    [NonParallelizable]
    public class LifeCruxTests
    {
        // Han fishes from the quay all day; the boy next door has nothing; the keeper has the tavern; the widow sits on the square.
        const string Town = @"
life.goods{ id = 'fish', name = '鱼', price = 3, food = true }
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'quay', name = '码头', kind = 'quay', at = {60, 0, 2} }
life.place{ id = 'tavern', name = '酒馆', kind = 'tavern', at = {-60, 0, 12}, inside = true, keeper = 'keeper' }
life.place{ id = 'h_han', name = '老韩家', kind = 'home', at = {-20, 300, 12}, inside = true }
life.place{ id = 'h_boy', name = '阿海家', kind = 'home', at = {-32, 300, 12}, inside = true }
life.place{ id = 'h_keeper', name = '掌柜家', kind = 'home', at = {-170, 10, 12}, inside = true }
life.place{ id = 'h_widow', name = '寡妇家', kind = 'home', at = {90, 160, 12}, inside = true }
life.person{ id = 'han', name = '老韩', code = 'people/han', home = 'h_han', work = 'quay', money = 40, nature = { honest = .8, warm = .5, temper = .5, tact = .2 } }
life.habit('han', { { from = 6, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'boy', name = '阿海', code = 'people/boy', home = 'h_boy', money = 20, nature = { honest = .2, warm = .4, temper = .4, tact = .2 } }
life.habit('boy', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'keeper', name = '掌柜', code = 'people/keeper', home = 'h_keeper', work = 'tavern', money = 80, nature = { honest = .5, warm = .8, temper = .5, proud = .8, tact = .2 } }
life.habit('keeper', { { from = 8, at = 'work', doing = 'work' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'widow', name = '寡妇', code = 'people/widow', home = 'h_widow', money = 1, nature = { honest = .9, warm = .8, talkative = .9, tact = .2 } }
life.habit('widow', { { from = 9, at = 'square', doing = 'rest' }, { from = 18, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
life.bond('keeper', 'widow', .3, '老街坊')
life.larder('h_han', { fish = 6 })
";

        static LifeWorld World(double much = 1e-6, ulong seed = 1)
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            (town.Rules = town.Rules.Copy()).Set(LifeRules.Wrongs, much);
            return new LifeWorld(town, seed, 4 * LifeWorld.Hour) { MindDeeds = true };
        }

        static double At(int day, double hour) => (day - 1) * LifeWorld.Day + hour * LifeWorld.Hour;

        static readonly HashSet<string> Rules = new HashSet<string> { "steal", "spoil", "putback", "plant", "leave", "strike", "accuse", "ownup", "swindle", "cheat", "tellon", "hush", "bring", "thank", "search" };

        /// <summary>Lived on to then, each asked answering by `answer` (null: nothing at all comes of it).</summary>
        static List<LifeReactAsk> Live(LifeWorld world, double until, Func<LifeReactAsk, LifeReaction> answer = null)
        {
            var asked = new List<LifeReactAsk>();
            while (true)
            {
                world.Advance(until);
                if (!world.Waiting)
                    return asked;
                Assert.That(world.PendingReaction, Is.Not.Null);
                asked.Add(world.PendingReaction);
                world.FinishReaction(answer == null ? new LifeReaction() : answer(world.PendingReaction));
            }
        }

        static string Told(LifeWorld world, IEnumerable<LifeReactAsk> asked) => string.Join("\n", world.Ledger.Select(world.LedgerLine)) + "\n" + string.Join("\n", asked.Select(x => $"d{LifeWorld.DayOf(x.Time) + 1} {LifeLog.Clock(x.Time)} {x.Who} [{x.Crux}] {x.What}"));

        /// <summary>The boy, with next to nothing, comes past Han's house of a morning while Han is at the quay.</summary>
        static LifeWorld Hard(double money = 1)
        {
            var world = World();
            Live(world, At(1, 21.5));
            world.StateOf("boy").Money = money;
            world.StateOf("boy").Crux = new LifeCrux { Kind = "want", Who = "han", After = At(2, 6), Before = At(2, 22) };
            return world;
        }

        [Test]
        public void NoDiceSettleItForAnybody()
        {
            foreach (ulong seed in new ulong[] { 1, 2, 3 })
            {
                var world = World(8, seed);
                world.StateOf("boy").Money = 0;
                var asked = new List<LifeReactAsk>();
                for (int day = 2; day <= 60; ++day)
                {
                    asked.AddRange(Live(world, At(day, 5)));
                    foreach (var p in world.Town.People)
                        Assert.That(world.StateOf(p.Id).Plans.Where(x => x.From.Length == 0 && Rules.Contains(x.Kind)), Is.Empty, Told(world, asked));
                }
                Assert.That(world.Ledger, Is.Empty, Told(world, asked));
                Assert.That(asked.Any(x => x.Crux.Length > 0), Is.True, "the moments come all the same");
                // What is before them, and never what they might do about it.
                foreach (string word in new[] { "偷", "骗", "可以" })
                    Assert.That(asked.Where(x => x.Crux.Length > 0).Any(x => x.What.Contains(word)), Is.False, Told(world, asked));
            }
        }

        [Test]
        public void TheSameMomentAndWhatTheyDoIsTheirs()
        {
            // (Taken; asked for to their face; let be; nothing answered.)
            var world = Hard();
            var asked = Live(world, At(3, 5), x => x.Crux.Length == 0 ? new LifeReaction() : new LifeReaction { Act = "deed", Who = "han", At = "h_han", Alone = true, What = "拿走老韩家的钱", Think = "他不缺这几个。", Steps = new List<LifeAct> { new LifeAct { Do = "take", Who = "han", Amount = 5 } } });
            var crux = asked.Single(x => x.Crux.Length > 0);
            Assert.That((crux.Who, crux.Crux, crux.Other), Is.EqualTo(("boy", "want", "han")), Told(world, asked));
            Assert.That(crux.What, Does.Contain("只剩 1 文").And.Contain("经过老韩家"));
            var took = world.Ledger.First();
            Assert.That((took.Kind, took.By, took.To, took.Mind), Is.EqualTo(("theft", "boy", "han", "他不缺这几个。")), Told(world, asked));
            Assert.That(world.LedgerLine(took), Does.Contain("当时心里想“他不缺这几个”"));
            Assert.That(world.StateOf("boy").Before.Single().Did, Is.EqualTo("拿走老韩家的钱"));

            world = Hard();
            asked = Live(world, At(4, 5), x => x.Crux.Length == 0 ? new LifeReaction() : new LifeReaction { Act = "none", Think = "饿死也不伸这个手。" });
            Assert.That(asked.Count(x => x.Crux == "want"), Is.EqualTo(1), "and does not come to him every day");
            Assert.That(world.Ledger, Is.Empty);
            var held = world.StateOf("boy").Before.Single();
            Assert.That((held.Held, held.Who, held.Thought), Is.EqualTo((true, "han", "饿死也不伸这个手。")));
            Assert.That(world.CameToBefore("boy").Single(), Does.Contain("第 2 天").And.Contain("饿死也不伸这个手").And.Contain("什么也没做"));

            // No answer is no answer: nobody does it for him, and it is no memory of his.
            world = Hard();
            asked = Live(world, At(4, 5), x => null);
            Assert.That(asked.Any(x => x.Crux == "want"), Is.True);
            Assert.That(world.Ledger, Is.Empty);
            Assert.That(world.StateOf("boy").Before, Is.Empty);
        }

        [Test]
        public void WellOffTheHouseIsOnlyAHouse()
        {
            var world = World(20);
            foreach (var p in world.Town.People)
                world.StateOf(p.Id).Money = 28;
            var asked = Live(world, At(12, 5));
            Assert.That(asked.Where(x => x.Crux == "want"), Is.Empty, Told(world, asked));
        }

        [Test]
        public void WhatTheyDoNotKnowIsNotToldThem()
        {
            // The boy takes it; the widow is by the houses that day and sees nothing; Han takes the widow for it.
            var world = Hard();
            var asked = Live(world, At(3, 5), x => x.Crux == "want" ? new LifeReaction { Act = "deed", Alone = true, At = "h_han", What = "拿走老韩家的钱", Steps = new List<LifeAct> { new LifeAct { Do = "take", Who = "han", Amount = 5 } } } : new LifeReaction());
            var took = world.Ledger.Single(w => w.Kind == "theft");
            took.Noticed = took.Noticed > 0 ? took.Noticed : world.Now;
            took.Suspect = "widow";
            took.Known = 0;
            world.StateOf("han").Crux = new LifeCrux { Kind = "wrong", Who = "widow", Wrong = took.Id, After = At(3, 6), Before = At(3, 22) };
            world.StateOf("boy").Crux = new LifeCrux { Kind = "own", Who = "han", Wrong = took.Id, After = At(3, 6), Before = At(3, 22) };
            asked = Live(world, At(4, 5));
            var han = asked.Single(x => x.Who == "han" && x.Crux == "wrong");
            Assert.That(han.What, Does.Contain("你疑心是寡妇，没有凭据").And.Not.Contain("阿海"));
            Assert.That(asked.Single(x => x.Who == "boy" && x.Crux == "own").What, Does.Not.Contain("知道是你").And.Not.Contain("寡妇"));
            Assert.That(world.StateOf("widow").Before, Is.Empty);
        }

        [Test]
        public void LetGoForGoodItIsOver()
        {
            var world = World();
            Live(world, At(2, 5));
            Assert.That(world.PlanDeed("boy", "han", "", At(2, 9), "打老韩", out string problem, "night", false, new List<LifeAct> { new LifeAct { Do = "hit", Who = "han" } }), Is.True, problem);
            var asked = Live(world, At(3, 5), x => x.Who == "han" && x.What.Contains("阿海") ? new LifeReaction { Act = "none", Think = "跟个孩子计较什么。", Over = true } : new LifeReaction());
            var blow = world.Ledger.Single();
            Assert.That((blow.Kind, blow.How), Is.EqualTo(("blow", "letgo")), Told(world, asked));
        }

        [Test]
        public void NoMoreThanSoManyInATown()
        {
            var world = World();
            int most = 0;
            for (int day = 2; day <= 6; ++day)
            {
                Live(world, At(day, 0.5));
                var asked = new List<LifeReactAsk>();
                for (double hour = 7; hour < 24; hour += .5)
                {
                    foreach (string who in new[] { "boy", "han", "keeper", "widow" })
                        world.StateOf(who).Crux = new LifeCrux { Kind = "foe", Who = who == "boy" ? "widow" : "boy", After = At(day, 1), Before = At(day, 23.9) };
                    asked.AddRange(Live(world, At(day, hour)));
                }
                most = Math.Max(most, asked.Count(x => x.Crux.Length > 0));
                foreach (var p in world.Town.People)
                    world.StateOf(p.Id).Crux = null;
            }
            Assert.That(most, Is.GreaterThan(2).And.LessThanOrEqualTo(LifeWorld.CruxesADay));
        }

        [Test]
        public void WhatTheDiceHadSettledIsTheirsOnceTheyThink()
        {
            var world = World();
            Live(world, At(1, 12));
            world.StateOf("boy").Plans.Add(new LifePlan { Kind = "steal", Who = "han", Place = "h_han", After = At(2, 1), Before = At(3, 3) });
            world.TheirsToSettle();
            Live(world, At(4, 5));
            Assert.That(world.Ledger, Is.Empty);
        }

        [Test]
        public void HadByAStoryItIsSeenThrough()
        {
            var world = Hard();
            world.Minded = (kind, a, b) => kind == "talk";
            Assert.That(world.Intend("boy", "han", "娘病了，要抓药", false), Is.True);
            while (world.Now < At(16, 5))
            {
                world.Advance(At(16, 5));
                if (world.Pending != null)
                    world.Finish(new LifeTalkSaid { Acts = { new LifeTalkAct { Who = "boy", Kind = "tell", What = "need", True = false, Text = "我娘病了，要抓药。" }, new LifeTalkAct { Who = "han", Kind = "pay", Amount = 10 } } });
                else if (world.PendingReaction != null)
                    world.FinishReaction(new LifeReaction());
            }
            var lie = world.Ledger.Single();
            Assert.That((lie.Kind, lie.By, lie.To, lie.Amount), Is.EqualTo(("swindle", "boy", "han", 10)), Told(world, new LifeReactAsk[0]));
            Assert.That(lie.Noticed, Is.GreaterThan(lie.Time), "he finds it out, some days on");
        }

        [Test]
        public void ShortOverTheirOwnCounter()
        {
            var town = LifeCode.Evaluate(Town.Replace("{ from = 7, at = 'square', doing = 'rest' }", "{ from = 9, at = 'tavern', doing = 'eat' }, { from = 11, at = 'square', doing = 'rest' }") + "\nlife.trade{ who = 'keeper', sells = { 'fish' }, keep = { fish = 40 } }", out string error);
            Assert.That(error, Is.Empty);
            (town.Rules = town.Rules.Copy()).Set(LifeRules.Wrongs, 1e-6);
            var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour) { MindDeeds = true };
            Assert.That(world.PlanDeed("keeper", "", "", At(1, 6), "往后少舀半勺", out string problem, "react", false, new List<LifeAct> { new LifeAct { Do = "give", Who = "*", True = false } }), Is.True, problem);
            var asked = Live(world, At(2, 20));
            Assert.That(world.Ledger, Is.Not.Empty, string.Join("\n", world.Talks.Select(x => $"{x.Time / 3600:0.0} {x.Kind} {x.A} {x.B} {x.Outcome} {x.Amount}")) + "\n" + string.Join("\n", world.StateOf("keeper").Plans.Select(x => x.Kind + " " + x.After / 3600 + " " + x.Before / 3600)));
            var cheat = world.Ledger.Single();
            Assert.That((cheat.Kind, cheat.By, cheat.Meant), Is.EqualTo(("cheat", "keeper", "往后少舀半勺")), Told(world, asked));
        }

        [Test]
        public void ThoughAskedNobodyIsSentAway()
        {
            var world = Hard();
            Live(world, At(4, 5), x => new LifeReaction { Act = "leave", Think = "不待了。" });
            Assert.That(world.StateOf("boy"), Is.Not.Null, "only who is shamed before the whole town goes for that");
            Assert.That(world.StateOf("boy").Before.Single().Held, Is.True);
        }

        [Test]
        public void ACrowdThatSawItLeavesRoomForTheRest()
        {
            string more = string.Concat(Enumerable.Range(1, 8).Select(i => $"\nlife.person{{ id = 'w{i}', name = '路人{i}', code = 'people/w{i}', home = 'h_widow', money = 20 }}\nlife.habit('w{i}', {{ {{ from = {6 + i * .3:0.0}, at = 'square', doing = 'rest' }}, {{ from = 18, at = 'home', doing = 'sleep' }} }})"));
            var town = LifeCode.Evaluate(Town + more, out string error);
            Assert.That(error, Is.Empty);
            (town.Rules = town.Rules.Copy()).Set(LifeRules.Wrongs, 1e-6);
            var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour) { MindDeeds = true };
            Live(world, At(1, 12));
            Assert.That(world.PlanDeed("boy", "han", "h_han", At(1, 13), "拿老韩的钱", out string problem, "night", true, new List<LifeAct> { new LifeAct { Do = "take", Who = "han", Amount = 5 } }), Is.True, problem);
            Live(world, At(2, 5));
            var took = world.Ledger.Single();
            for (int i = 1; i <= 8; ++i)
            {
                took.Knowing.Add("w" + i);
                world.StateOf("w" + i).Crux = new LifeCrux { Kind = "saw", Who = "boy", Wrong = took.Id, After = At(2, 5), Before = At(3, 23) };
            }
            foreach (int day in new[] { 2, 3 })
                Assert.That(Live(world, At(day + 1, 4)).Count(x => x.Crux == "saw" && LifeWorld.DayOf(x.Time) == day - 1), Is.InRange(1, LifeWorld.SawADay));
        }

        [Test]
        public void TalkedOfByAllTheyMayGoAwayForGood()
        {
            var town = LifeCode.Evaluate(Town + "\nlife.ages{}", out string error);
            Assert.That(error, Is.Empty);
            (town.Rules = town.Rules.Copy()).Set(LifeRules.Wrongs, 1e-6);
            var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour) { MindDeeds = true };
            Live(world, At(2, 5));
            Assert.That(world.PlanDeed("boy", "han", "", At(2, 9), "打老韩", out string problem, "night", false, new List<LifeAct> { new LifeAct { Do = "hit", Who = "han" } }), Is.True, problem);
            Live(world, At(3, 5));
            world.StateOf("boy").Crux = new LifeCrux { Kind = "shame", Who = "han", Wrong = world.Ledger.Single().Id, After = At(3, 6), Before = At(3, 22) };
            var asked = Live(world, At(12, 5), x => x.Crux == "shame" ? new LifeReaction { Act = "leave", Think = "这儿待不下去了。" } : new LifeReaction());
            Assert.That(asked.Single(x => x.Crux == "shame").What, Does.Contain("镇上都传开了").And.Contain("阿海打了老韩"));
            Assert.That(world.People.Any(x => x.Person.Id == "boy"), Is.False, Told(world, asked));
        }

        [Test]
        public void KeptInTheSave()
        {
            var world = Hard();
            Live(world, At(3, 5), x => new LifeReaction { Act = "none", Think = "算了吧。" });
            world.StateOf("han").Crux = new LifeCrux { Kind = "poor", Who = "boy", After = At(3, 6), Before = At(5, 6) };
            var text = new StringWriter();
            world.SaveState(text);
            var again = LifeWorld.LoadState(LifeCode.Evaluate(Town, out _), new StringReader(text.ToString()));
            (again.Town.Rules = again.Town.Rules.Copy()).Set(LifeRules.Wrongs, 1e-6);
            again.MindDeeds = true;
            Assert.That(again.CameToBefore("boy"), Is.EqualTo(world.CameToBefore("boy")).And.Not.Empty);
            Assert.That((again.StateOf("han").Crux.Kind, again.StateOf("han").Crux.Who), Is.EqualTo(("poor", "boy")));
            Assert.That(Live(again, At(4, 5)).Select(x => x.What), Is.EqualTo(Live(world, At(4, 5)).Select(x => x.What)));
        }
    }
}
