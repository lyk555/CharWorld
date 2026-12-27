using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>
    /// Something somebody has a mind to for longer than a day (LifeAim): it changes nothing in the world by itself; the world tells them when what
    /// they wait for is there, keeps what they did about it, and it can be kept, changed, let go or run out.
    /// </summary>
    [NonParallelizable]
    public class LifeAimTests
    {
        const string Town = @"
life.goods{ id = 'fish', name = '鱼', price = 3, food = true }
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'quay', name = '码头', kind = 'quay', at = {60, 0, 2} }
life.place{ id = 'h_han', name = '老韩家', kind = 'home', at = {-20, 300, 12}, inside = true }
life.place{ id = 'h_boy', name = '阿海家', kind = 'home', at = {-32, 300, 12}, inside = true }
life.place{ id = 'h_widow', name = '寡妇家', kind = 'home', at = {90, 160, 12}, inside = true }
life.person{ id = 'han', name = '老韩', code = 'people/han', home = 'h_han', work = 'quay', money = 40 }
life.habit('han', { { from = 6, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'boy', name = '阿海', code = 'people/boy', home = 'h_boy', money = 5 }
life.habit('boy', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'widow', name = '寡妇', code = 'people/widow', home = 'h_widow', money = 30 }
life.habit('widow', { { from = 9, at = 'square', doing = 'rest' }, { from = 18, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
life.larder('h_han', { fish = 6 })
";

        static LifeWorld World()
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            (town.Rules = town.Rules.Copy()).Set(LifeRules.Wrongs, 1e-6);
            return new LifeWorld(town, 1, 4 * LifeWorld.Hour) { MindDeeds = true };
        }

        static double At(int day, double hour) => (day - 1) * LifeWorld.Day + hour * LifeWorld.Hour;

        static List<LifeReactAsk> Live(LifeWorld world, double until, Func<LifeReactAsk, LifeReaction> answer = null)
        {
            var asked = new List<LifeReactAsk>();
            while (true)
            {
                world.Advance(until);
                if (!world.Waiting)
                    return asked;
                asked.Add(world.PendingReaction);
                world.FinishReaction(answer == null ? new LifeReaction() : answer(world.PendingReaction));
            }
        }

        static void Takes(LifeWorld world, LifeAimSaid said, string who = "boy")
        {
            Assert.That(world.TakeAim(who, said, out string problem), Is.True, problem);
            Assert.That(problem, Is.Empty);
        }

        static LifeAimSaid Saves(double much = 20, double until = 12) =>
            new LifeAimSaid { Do = "new", For = "把爹的刀赎回来。", Next = "拿钱去找老韩", Who = "han", Wait = "money", Amount = much, Until = until };

        [Test]
        public void WhatTheySavedForIsThereDaysLaterAndTheyGoOnWithIt()
        {
            var world = World();
            Live(world, At(2, 3));
            Takes(world, Saves());
            Assert.That(Live(world, At(5, 3)), Is.Empty, "not there yet: nobody asks");
            Assert.That(world.AimWords("boy"), Does.Contain("从第 2 天起，图的是把爹的刀赎回来").And.Contain("身上攒够 20 文").And.Contain("开始等的时候 5 文，现在 5 文").And.Contain("最多等到第 12 天"));
            world.StateOf("boy").Money = 22;
            var asked = Live(world, At(9, 3), x => x.Crux != "aim" ? new LifeReaction() : new LifeReaction { Act = "deed", Think = "总算够了。", What = "把钱交给老韩", Who = "han", Steps = new List<LifeAct> { new LifeAct { Do = "give", Who = "han", Amount = 20 } } });
            var came = asked.Single(x => x.Crux == "aim");
            Assert.That(LifeWorld.DayOf(came.Time) + 1, Is.EqualTo(5));
            Assert.That((came.Who, came.Other), Is.EqualTo(("boy", "han")));
            Assert.That(came.What, Does.Contain("从第 2 天起").And.Contain("把爹的刀赎回来").And.Contain("拿钱去找老韩").And.Contain("要攒的 20 文够了，身上有 22 文"));
            // Done, kept with it, and what came of it leads back to the day it was first thought of.
            var given = world.Ledger.Single(w => w.Act == "give");
            Assert.That(given.Mind, Does.Contain("总算够了").And.Contain("从第 2 天起就打算着：把爹的刀赎回来"));
            Assert.That(world.StateOf("boy").Aim.Did.Single().Text, Is.EqualTo("把钱交给老韩，做成了"));
            Assert.That(world.AimWords("boy"), Does.Contain("第 5 天等到了").And.Contain("把钱交给老韩，做成了"));
        }

        [Test]
        public void ItChangesNothingByItself()
        {
            var with = World();
            var without = World();
            Live(with, At(2, 3));
            Live(without, At(2, 3));
            Takes(with, Saves());
            Live(with, At(6, 3));
            Live(without, At(6, 3));
            string Shape(LifeWorld w) => string.Join("\n", w.People.Select(p => $"{p.Person.Id} {p.Money} {p.Place} {p.Doing} {p.Mood}")) + "\n" + string.Join("\n", w.Talks.Select(t => $"{t.Time} {t.Kind} {t.Outcome} {t.A} {t.B}"));
            Assert.That(Shape(with), Is.EqualTo(Shape(without)));
        }

        [Test]
        public void HeldBackItStaysAndMeetingAgainIsAskedAgainOnlyOnceThoughtOver()
        {
            var world = World();
            Live(world, At(2, 3));
            Takes(world, new LifeAimSaid { Do = "new", For = "问清楚那晚的事", Next = "当面问寡妇", Who = "widow", Wait = "meet", Until = 9 });
            var asked = Live(world, At(4, 3), x => new LifeReaction { Think = "话到嘴边又咽回去了。" });
            Assert.That(asked.Count(x => x.Crux == "aim"), Is.EqualTo(1), "once, though they are there together every day");
            Assert.That(asked.Single(x => x.Crux == "aim").What, Does.Contain("碰见寡妇，眼下就在跟前"));
            Assert.That(world.AimWords("boy"), Does.Contain("等到了，没动，当时想：话到嘴边又咽回去了"));
            Takes(world, new LifeAimSaid { Do = "keep" });
            asked = Live(world, At(5, 3), x => new LifeReaction { Think = "算了，问了又能怎样。", Over = true });
            Assert.That(asked.Count(x => x.Crux == "aim"), Is.EqualTo(1));
            Assert.That(world.StateOf("boy").Aim, Is.Null);
            Assert.That(world.AimsBefore("boy").Single(), Does.Contain("问清楚那晚的事").And.Contain("放下了：算了，问了又能怎样"));
        }

        [Test]
        public void AloneIsWithNobodyElseBy()
        {
            var world = World();
            Live(world, At(2, 3));
            Takes(world, new LifeAimSaid { Do = "new", For = "跟寡妇说句话", Who = "widow", Wait = "alone", Until = 9 });
            var asked = Live(world, At(4, 3));
            Assert.That(asked.Where(x => x.Crux == "aim").All(x => x.What.Contains("旁边没别人")), Is.True);
            Assert.That(asked.Count(x => x.Crux == "aim"), Is.EqualTo(1));
        }

        [Test]
        public void NobodyInIsSeenOnTheWayPast()
        {
            var world = World();
            Live(world, At(2, 3));
            Takes(world, new LifeAimSaid { Do = "new", For = "把借的网还回去", Who = "han", Wait = "out", Until = 9 });
            var came = Live(world, At(3, 3)).Single(x => x.Crux == "aim");
            Assert.That(came.What, Does.Contain("老韩家里没人").And.Contain("路上经过"));
            // (Han is at the quay by then.)
            Assert.That(LifeWorld.HourOf(came.Time), Is.GreaterThan(6));
        }

        [Test]
        public void ADayComesAndATermRunsOut()
        {
            var world = World();
            Live(world, At(2, 3));
            Takes(world, new LifeAimSaid { Do = "new", For = "过了爹的忌日就走", Wait = "day", Amount = 4 });
            Takes(world, new LifeAimSaid { Do = "new", For = "攒够船钱", Wait = "money", Amount = 500, Until = 3 }, "widow");
            var asked = Live(world, At(4, 3));
            Assert.That(asked.Where(x => x.Crux == "aim"), Is.Empty);
            Assert.That(world.AimWords("widow"), Does.Contain("最多等到第 3 天，已经过了"));
            Takes(world, new LifeAimSaid { Do = "keep" }, "widow");
            Assert.That(world.StateOf("widow").Aim, Is.Null);
            Assert.That(world.AimsBefore("widow").Single(), Does.EndWith("没等到，过去了"));
            asked = Live(world, At(5, 3));
            Assert.That(LifeWorld.DayOf(asked.Single(x => x.Crux == "aim").Time) + 1, Is.EqualTo(4));
            // Nobody thinks of it again (no night of theirs): it is over by itself.
            Live(world, At(16, 3));
            Assert.That(world.StateOf("boy").Aim, Is.Null);
        }

        [Test]
        public void ChangedItIsTheSameOneAndANewOnePutsTheOldAway()
        {
            var world = World();
            Live(world, At(2, 3));
            Takes(world, Saves(until: 4));
            Live(world, At(4, 3));
            Takes(world, new LifeAimSaid { Do = "change", Next = "先去码头多干几天活", Until = 9 });
            var aim = world.StateOf("boy").Aim;
            Assert.That((aim.Id, aim.For, aim.Next, aim.Wait, aim.Amount, aim.Until), Is.EqualTo((1, "把爹的刀赎回来", "先去码头多干几天活", "money", 20.0, 9 * LifeWorld.Day)));
            // (A small number: so many days from now.)
            Takes(world, new LifeAimSaid { Do = "change", Until = 2 });
            Assert.That(world.StateOf("boy").Aim.Until, Is.EqualTo(5 * LifeWorld.Day));
            Takes(world, new LifeAimSaid { Do = "new", For = "学打铁" });
            Assert.That((world.StateOf("boy").Aim.Id, world.StateOf("boy").Aim.For, world.StateOf("boy").Aims.Single().End), Is.EqualTo((2, "学打铁", "dropped")));
            Takes(world, new LifeAimSaid { Do = "done" });
            Assert.That(world.AimsBefore("boy").Last(), Does.EndWith("办成了"));
        }

        [Test]
        public void WhatTheWorldCannotTellIsNotWaitedFor()
        {
            var world = World();
            Live(world, At(2, 3));
            foreach (var said in new[] { new LifeAimSaid { Wait = "ship" }, new LifeAimSaid { Wait = "goods", What = "gold", Amount = 1 }, new LifeAimSaid { Wait = "meet" }, new LifeAimSaid { Wait = "meet", Who = "nobody" }, new LifeAimSaid { Wait = "他回心转意" } })
            {
                (said.Do, said.For) = ("new", "等着看");
                Assert.That(world.TakeAim("boy", said, out string problem), Is.True);
                Assert.That(problem, Is.Not.Empty);
                Assert.That(world.StateOf("boy").Aim.Wait, Is.Empty);
            }
            Assert.That(world.TakeAim("widow", new LifeAimSaid { Do = "keep" }, out _), Is.False);
            Assert.That(world.TakeAim("widow", new LifeAimSaid { Do = "new" }, out _), Is.False);
        }

        [Test]
        public void AStepThatFoundNoChanceIsRemembered()
        {
            var world = World();
            Live(world, At(2, 3));
            Takes(world, new LifeAimSaid { Do = "new", For = "把网还给老韩" });
            // (Nothing of the kind is on them: it does not come off.)
            Assert.That(world.PlanDeed("boy", "han", "", At(2, 9), "把鱼还给老韩", out string problem, "night", false, new List<LifeAct> { new LifeAct { Do = "give", Who = "han", What = "fish", Amount = 4 } }), Is.True, problem);
            world.ForTheAim("boy");
            Live(world, At(4, 3));
            Assert.That(world.StateOf("boy").Aim.Did.Single().Text, Does.StartWith("把鱼还给老韩，没做成").Or.Contain("没碰上机会"));
        }

        [Test]
        public void KeptInTheSaveAndQuietWithoutMinds()
        {
            var world = World();
            Live(world, At(2, 3));
            Takes(world, Saves());
            var text = new StringWriter();
            world.SaveState(text);
            var again = LifeWorld.LoadState(LifeCode.Evaluate(Town, out _), new StringReader(text.ToString()));
            Assert.That(again.AimWords("boy"), Is.EqualTo(world.AimWords("boy")).And.Not.Empty);
            // Without minds nobody is asked, and nobody does it for them.
            again.WithoutMinds();
            again.StateOf("boy").Money = 50;
            again.Advance(At(6, 3));
            Assert.That(again.Waiting, Is.False);
            Assert.That(again.StateOf("boy").Aim.Came, Is.Zero);
        }
    }
}
