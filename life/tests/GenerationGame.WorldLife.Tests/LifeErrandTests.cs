using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>What the first trial with real minds came upon: bought for somebody else, settled on and not done yet, and what there was between two people, as it was.</summary>
    [NonParallelizable]
    public class LifeErrandTests
    {
        const string Town = @"
life.goods{ id = 'fish', name = '鱼', price = 2, food = true }
life.goods{ id = 'soup', name = '鱼汤', price = 2, food = true }
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'stall', name = '汤锅', kind = 'market', at = {40, 0, 5}, open = {7, 19}, keeper = 'cook' }
life.place{ id = 'h_cook', name = '厨子家', kind = 'home', at = {60, 40, 12}, inside = true }
life.place{ id = 'h_boy', name = '阿海家', kind = 'home', at = {-32, 100, 12}, inside = true }
life.place{ id = 'h_old', name = '老人家', kind = 'home', at = {-90, 60, 12}, inside = true }
life.person{ id = 'cook', name = '厨子', code = 'people/cook', home = 'h_cook', work = 'stall', money = 30 }
life.habit('cook', { { from = 7, at = 'work', doing = 'work' }, { from = 19, at = 'home', doing = 'rest' }, { from = 21.5, at = 'home', doing = 'sleep' } })
life.person{ id = 'boy', name = '阿海', code = 'people/boy', home = 'h_boy', money = 40 }
life.habit('boy', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'old', name = '老人', code = 'people/old', home = 'h_old', money = 3 }
life.habit('old', { { from = 6, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'wife', name = '老伴', code = 'people/wife', home = 'h_old', money = 3 }
life.habit('wife', { { from = 6, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
life.trade{ who = 'cook', sells = { 'soup' }, keep = { soup = 20 } }
life.larder('h_boy', { fish = 40 })
life.larder('h_old', { fish = 40 })
life.larder('h_cook', { fish = 40 })
";

        static LifeWorld World(ulong seed = 1)
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            (town.Rules = town.Rules.Copy()).Set(LifeRules.Wrongs, 1e-6);
            return new LifeWorld(town, seed, 4 * LifeWorld.Hour) { MindDeeds = true, Minded = (kind, a, b) => kind == "talk" };
        }

        static double At(int day, double hour) => (day - 1) * LifeWorld.Day + hour * LifeWorld.Hour;

        static List<LifeReactAsk> Live(LifeWorld world, double until, Func<LifeDeedAsk, LifeRuling> ruled = null)
        {
            var asked = new List<LifeReactAsk>();
            while (true)
            {
                world.Advance(until);
                if (!world.Waiting)
                    return asked;
                if (world.Pending != null)
                    world.Finish(new LifeTalkSaid());
                else if (world.PendingDeed != null)
                {
                    Assert.That(ruled, Is.Not.Null, "the world rules on it itself: " + world.PendingDeed.What);
                    world.FinishDeed(ruled(world.PendingDeed));
                }
                else
                {
                    asked.Add(world.PendingReaction);
                    world.FinishReaction(new LifeReaction());
                }
            }
        }

        static LifeAct Soup(string who = "old", double n = 2) => new LifeAct { Do = "give", Who = who, What = "soup", Amount = n };

        static void Brought(LifeWorld world, List<LifeReactAsk> asked)
        {
            var sale = world.Talks.Single(t => t.Kind == "trade" && t.B == "boy" && t.Detail.StartsWith("soup"));
            Assert.That((sale.A, sale.Place, sale.Detail), Is.EqualTo(("cook", "stall", "soup:2")), "at the shop, of whoever sells it");
            Assert.That(sale.Amount, Is.InRange(2, 8), "at the price");
            var given = world.Ledger.Single(w => w.Act == "give");
            Assert.That((given.By, given.To, given.Goods, given.Amount, given.Place), Is.EqualTo(("boy", "old", "soup", 2.0, "h_old")), "brought to him at home, where he is");
            Assert.That(asked.Any(x => x.Who == "old" && x.Other == "boy"), Is.True, "and he has something to say to it");
        }

        [Test]
        public void WhatTheyHaveNotGotIsBoughtFirstAndBroughtToThem()
        {
            var world = World();
            Live(world, At(2, 5));
            Assert.That(world.PlanDeed("boy", "old", "", At(2, 9), "给老人送碗热汤", out string problem, "night", false, new List<LifeAct> { Soup() }), Is.True, problem);
            Assert.That(world.StateOf("boy").Plans.Last().Steps.Select(x => x.Do), Is.EqualTo(new[] { "buy", "give" }));
            Brought(world, Live(world, At(3, 5)));
        }

        [Test]
        public void SaidInWordsTheRefereeHasItBought()
        {
            // Settled on in the square, with nobody he is to bring it to there: ruled on where he comes upon him, and gone about from there.
            var world = World();
            Live(world, At(2, 9));
            Assert.That(world.PlanDeed("boy", "old", "", At(2, 9), "买碗热汤给老人送去", out string problem, "react"), Is.True, problem);
            int rulings = 0;
            var asked = Live(world, At(3, 5), ask =>
            {
                ++rulings;
                return new LifeRuling { Ok = true, Why = "买了送去", Ops = { new LifeOp { Op = "buy", Who = "boy", What = "soup", To = "old", Amount = 2 } } };
            });
            Assert.That(rulings, Is.EqualTo(1));
            Brought(world, asked);
        }

        [Test]
        public void AtTheShopWithThemThereItIsAllDoneOnTheSpot()
        {
            foreach (bool said in new[] { false, true })
            {
                var world = World();
                world.Town.Person("old").Habit[0].At = "stall";
                Live(world, At(2, 5));
                world.PlanDeed("boy", "old", "", At(2, 11), "买碗热汤给老人", out _, "night", false, said ? null : new List<LifeAct> { Soup() });
                var asked = Live(world, At(3, 5), ask => new LifeRuling { Ok = true, Ops = { new LifeOp { Op = "buy", Who = "boy", What = "soup", To = "old", Amount = 2 } } });
                Assert.That(world.Talks.Count(t => t.Kind == "deed"), Is.EqualTo(1), string.Join("\n", world.Talks.Where(t => t.Kind == "deed").Select(t => $"{LifeLog.Clock(t.Time)} {t.Place} {t.About} {t.Outcome} {t.Ruling}")));
                var deed = world.Talks.Single(t => t.Kind == "deed");
                Assert.That((deed.Place, deed.Outcome, deed.B), Is.EqualTo(("stall", "done", "old")), deed.Ruling);
                Assert.That(world.Ledger.Single(w => w.Act == "give").Amount, Is.EqualTo(2));
                Assert.That(asked.Any(x => x.Who == "old" && x.Other == "boy"), Is.True);
            }
        }

        [Test]
        public void WithoutTheMoneyOrTheGoodsItDoesNotGo()
        {
            var world = World();
            Live(world, At(2, 5));
            world.StateOf("boy").Money = 1;
            world.PlanDeed("boy", "old", "", At(2, 9), "给老人送碗热汤", out _, "night", false, new List<LifeAct> { Soup() });
            var asked = Live(world, At(3, 5));
            Assert.That(asked.Single(x => x.Who == "boy").What, Does.Contain("鱼汤要").And.Contain("身上只有 1 文"));
            Assert.That(world.StateOf("boy").Money, Is.EqualTo(1));
            Assert.That(world.Ledger, Is.Empty);
            // Of what nobody sells, nothing is bought: they have it in hand, or not.
            world.PlanDeed("boy", "old", "", At(3, 9), "给老人送条鱼", out _, "night", false, new List<LifeAct> { new LifeAct { Do = "give", Who = "old", What = "fish", Amount = 1 } });
            Assert.That(world.StateOf("boy").Plans.Last().Steps.Single().Do, Is.EqualTo("give"));
        }

        [Test]
        public void LeftAtTheirDoorItIsBoughtToo()
        {
            var world = World();
            Live(world, At(2, 5));
            Assert.That(world.PlanDeed("boy", "old", "", At(2, 9), "悄悄给老人家放碗汤", out string problem, "night", true, new List<LifeAct> { new LifeAct { Do = "put", Who = "old", What = "soup", Amount = 1 } }), Is.True, problem);
            var plan = world.StateOf("boy").Plans.Last();
            Assert.That(plan.Steps.Select(x => x.Do), Is.EqualTo(new[] { "buy", "put" }));
            Assert.That((plan.Place, plan.Alone), Is.EqualTo(("stall", false)), "a shop is no place to go to when nobody is there");
            Live(world, At(4, 5));
            Assert.That(world.Talks.Count(t => t.Kind == "trade" && t.B == "boy" && t.Detail == "soup:1"), Is.EqualTo(1));
        }

        [Test]
        public void SettledOnTwiceItIsDoneOnceAndNobodyKeepsOutOfTheWayOfWhomTheyMeanToFace()
        {
            var world = World();
            Live(world, At(2, 5));
            var boy = world.StateOf("boy");
            boy.Plans.Add(new LifePlan { Kind = "avoid", Who = "old", After = 0, Before = At(20, 0), Why = "骗过他" });
            var pays = new LifeAct { Do = "give", Who = "old", Amount = 4 };
            world.PlanDeed("boy", "old", "", At(2, 9), "把四文钱还给老人", out _, "react", false, new List<LifeAct> { pays });
            world.PlanDeed("boy", "old", "", At(2, 10), "去还老人那四文，说句软话", out _, "night", false, new List<LifeAct> { new LifeAct { Do = "go", At = "h_old" }, pays, new LifeAct { Do = "say", Who = "old", Text = "对不住。" } });
            Assert.That(boy.Plans.Count(p => p.Kind == "deed"), Is.EqualTo(1));
            Assert.That(boy.Plans.Any(p => p.Kind == "avoid"), Is.False);
            Assert.That(world.ToDoWords("boy").Single(), Does.Contain("去还老人那四文").And.Contain("老人（old）").And.Contain("最晚到第 2 天 21:30"));
            // He is at home all day: they go to his door.
            Live(world, At(3, 5));
            var paid = world.Ledger.Single(w => w.Act == "give");
            Assert.That((paid.Amount, paid.Place), Is.EqualTo((4.0, "h_old")));
            Assert.That(world.ToDoWords("boy"), Is.Empty);
        }

        [Test]
        public void SaidToBeKeptItIsBegunAndNotDoneWhileItIsStillToDo()
        {
            var world = World();
            Live(world, At(2, 3));
            // Written in full as something they keep, though they had told of none: it is theirs from tonight.
            Assert.That(world.TakeAim("boy", new LifeAimSaid { Do = "keep", For = "把骗老人的四文还上", Next = "当面还他", Who = "old", Wait = "money", Amount = 4, Until = 9 }, out string problem), Is.True, problem);
            Assert.That(world.AimWords("boy"), Does.Contain("把骗老人的四文还上").And.Contain("身上攒够 4 文"));
            Assert.That(world.TakeAim("cook", new LifeAimSaid { Do = "keep" }, out problem), Is.False, "nothing written, nothing begun");
            // Kept, with the next step written otherwise: that is what comes next; what they wait for stays.
            var boy = world.StateOf("boy");
            boy.Aim.Came = world.Now;
            world.TakeAim("boy", new LifeAimSaid { Do = "keep", For = "把骗老人的四文还上", Next = "明天一早去他家", Who = "old", Wait = "", Until = 9 }, out _);
            Assert.That((boy.Aim.Next, boy.Aim.Wait, boy.Aim.Id), Is.EqualTo(("明天一早去他家", "money", 1)));
            Assert.That(boy.Aim.Came, Is.GreaterThan(0), "they were asked, and it is there still");
            // Settled on, and called done before it was: it is not.
            world.PlanDeed("boy", "old", "", At(2, 9), "把四文钱还给老人", out _, "react", false, new List<LifeAct> { new LifeAct { Do = "give", Who = "old", Amount = 4 } });
            Assert.That(world.TakeAim("boy", new LifeAimSaid { Do = "done" }, out problem), Is.True);
            Assert.That(problem, Does.Contain("not done yet"));
            Assert.That(boy.Aim, Is.Not.Null);
            Live(world, At(3, 3));
            Assert.That(world.TakeAim("boy", new LifeAimSaid { Do = "done" }, out problem), Is.True);
            Assert.That((problem, boy.Aim), Is.EqualTo(("", (LifeAim)null)));
        }

        [Test]
        public void WhatThereWasBetweenThemIsToldAsItWas()
        {
            // Into the old couple's by night, and one of them wakes: nothing is taken.
            for (ulong seed = 1; seed < 40; ++seed)
            {
                var world = World(seed);
                Live(world, At(2, 5));
                world.PlanDeed("boy", "old", "h_old", At(2, 25), "趁黑拿老人几文钱", out _, "night", true, new List<LifeAct> { new LifeAct { Do = "take", Who = "old", Amount = 2, At = "h_old" } });
                Live(world, At(4, 5));
                var w = world.Ledger.SingleOrDefault(x => x.Act == "take");
                if (w == null || w.Amount > 0 || w.Known <= 0)
                    continue;
                string by = world.Name(w.Saw.Last());
                foreach (string who in new[] { "old", "wife" })
                    Assert.That(world.Between(who, "boy").Single(), Does.Contain("阿海摸进老人家想偷东西").And.Contain("第 3 天的事，在老人家").And.Contain("什么也没拿到").And.Contain($"当场让{by}撞见了"), who);
                Assert.That(world.Between("boy", "wife").Single(), Does.Contain("什么也没拿到"), "whoever did it knows it as well");
                Assert.That(world.Between("cook", "boy"), Is.Empty, "no business of theirs");
                Assert.That(world.OnTheirMind("boy").Concat(world.OldScores("boy")).Single(), Does.Contain("什么也没拿到"));
                Assert.That(world.WhyItWas("wife", "boy", "偷过我的东西"), Is.EqualTo("想偷我家的东西，没偷成"));
                Assert.That(world.WhyItWas("wife", "cook", "偷过我的东西"), Is.EqualTo("偷过我的东西"));
                // Made up since: over, and still what it was.
                (w.Settled, w.How) = (world.Now, "madeup");
                Assert.That(world.OnTheirMind("boy"), Is.Empty);
                foreach (string who in new[] { "boy", "old", "wife" })
                    Assert.That(world.OldScores(who).Single(), Does.Contain("什么也没拿到").And.Contain("赔过不是，和好了"), who);
                Assert.That(world.OldScores("cook"), Is.Empty);
                return;
            }
            Assert.Fail("nobody ever woke");
        }
    }
}
