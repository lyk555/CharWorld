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
    /// What a body can do (LifeWorld.Verbs), whoever thinks of it: done step by step with nobody to rule on it, and what comes of what is put in
    /// somebody's house unseen: laid on them, given back, or left for them (LifeSteps, LifeLaid).
    /// </summary>
    [NonParallelizable]
    public class LifeStepsTests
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

        static LifeWorld World(ulong seed = 1, string code = Town, double much = 1e-6)
        {
            var town = LifeCode.Evaluate(code, out string error);
            Assert.That(error, Is.Empty);
            (town.Rules = town.Rules.Copy()).Set(LifeRules.Wrongs, much);
            return new LifeWorld(town, seed, 4 * LifeWorld.Hour) { MindDeeds = true, Minded = (kind, a, b) => kind == "talk" };
        }

        static double At(int day, double hour) => (day - 1) * LifeWorld.Day + hour * LifeWorld.Hour;

        static LifeAct Act(string verb, string who = "", string what = "", double amount = 0, string at = "", string of = "", string text = "", bool so = true, double minutes = 0) =>
            new LifeAct { Do = verb, Who = who, What = what, Amount = amount, At = at, Of = of, Text = text, True = so, Minutes = minutes };

        /// <summary>Lived on to then, everybody who is asked what they make of it making nothing of it; nobody is to be asked to rule on a deed.</summary>
        static void Live(LifeWorld world, double until, List<string> asked = null, Func<LifeReactAsk, LifeReaction> answer = null)
        {
            while (true)
            {
                world.Advance(until);
                if (!world.Waiting)
                    return;
                if (world.Pending != null)
                {
                    world.Finish(new LifeTalkSaid());
                    continue;
                }
                Assert.That(world.PendingDeed, Is.Null, "the world rules on it itself");
                Assert.That(world.PendingReaction, Is.Not.Null);
                asked?.Add(world.PendingReaction.Who + ": " + world.PendingReaction.What);
                world.FinishReaction(answer?.Invoke(world.PendingReaction) ?? new LifeReaction());
            }
        }

        // Told his money is at the keeper's, Han means to go and see (his to say: the rules send nobody).
        static LifeReaction GoesToLook(LifeReactAsk ask) => ask.Who == "han" && ask.What.Contains("对你说") && ask.What.Contains("掌柜")
            ? new LifeReaction { Act = "deed", What = "去掌柜家找我的钱", Alone = false, Steps = new List<LifeAct> { Act("take", "keeper", of: "han", at: "h_keeper") } } : new LifeReaction();

        static void Means(LifeWorld world, string who, double when, string what, bool alone, string cover, params LifeAct[] steps)
        {
            Assert.That(world.PlanDeed(who, "", "", when, what, out string problem, "night", alone, steps.ToList(), cover), Is.True, problem);
            Assert.That(world.StateOf(who).Plans.Last().Steps, Is.Not.Null, "the world knows each of the steps");
        }

        static string Told(LifeWorld world) => string.Join("\n", world.Ledger.Select(world.LedgerLine)) + "\n" + string.Join("\n", world.Talks.Where(x => x.Notable).Select(x => $"d{LifeWorld.DayOf(x.Time) + 1} {LifeLog.Clock(x.Time)} {LifeLog.Describe(x, world)}"))
            + "\n" + string.Join("\n", world.News.Select(n => $"d{LifeWorld.DayOf(n.Time) + 1} {LifeLog.Clock(n.Time)} {n.Kind}: {n.Text}")) + "\n" + string.Join("\n", world.Town.People.SelectMany(p => world.StateOf(p.Id).Plans.Select(x => $"{p.Id} {x.Kind} {x.Who} {x.Place} {x.Why}")));

        [Test]
        public void TakenHereLaidThereAndAWordInTheirEar()
        {
            var world = World();
            Live(world, At(1, 8));
            Means(world, "boy", At(1, 9), "把老韩的钱栽到掌柜头上", true, "", Act("take", "han", "", 12, "h_han"), Act("put", "keeper", "", 12, "h_keeper", "han"),
                Act("say", "han", "loss", 0, "", "keeper", "我看见掌柜从你家出来，你的钱在他那儿。", false));
            Live(world, At(4, 12), answer: GoesToLook);
            string all = Told(world);
            var took = world.Ledger.First(w => w.Act == "take");
            var laid = world.Ledger.First(w => w.Act == "put");
            var lie = world.Ledger.First(w => w.Act == "say" && w.By == "boy");
            Assert.That((took.Kind, took.By, took.To, took.Amount), Is.EqualTo(("theft", "boy", "han", 12)), all);
            Assert.That((laid.Kind, laid.To, laid.Whose, laid.Cause, laid.Place), Is.EqualTo(("planted", "keeper", "han", took.Id, "h_keeper")), all);
            Assert.That((lie.Kind, lie.To, lie.Ear, lie.True, lie.Cause), Is.EqualTo(("slander", "keeper", "han", false, took.Id)), all);
            // He goes there, and there it lies.
            Assert.That(took.Back, Is.True, all);
            Assert.That(world.StateOf("han").Money, Is.GreaterThan(55), "he has it again, and what he earned\n" + all);
            Assert.That(took.Blamed, Is.EqualTo("keeper"), all);
            var found = world.News.Single(n => n.Kind == "accused" && n.Text.Contains("翻出了"));
            Assert.That((found.A, found.B, found.Bad), Is.EqualTo(("han", "keeper", true)));
            Assert.That(world.StateOf("keeper").Shame, Is.GreaterThan(.2), "his name has gone");
            Assert.That(world.StateOf("han").Close("keeper"), Is.LessThan(-.3), all);
            Assert.That(took.Known, Is.Zero, "nobody knows whose doing it was");
            Assert.That(world.OnTheirMind("han").Any(x => x.Contains("阿海")), Is.False);
            Assert.That(world.Talks.Count(x => x.Kind == "deed" && x.A == "boy" && x.Outcome == "done"), Is.EqualTo(3), all);
        }

        [Test]
        public void TheTruthOutHisNameIsGivenBack()
        {
            var world = World();
            Live(world, At(1, 8));
            Means(world, "boy", At(1, 9), "把老韩的钱栽到掌柜头上", true, "", Act("take", "han", "", 12, "h_han"), Act("put", "keeper", "", 12, "h_keeper", "han"),
                Act("say", "han", "loss", 0, "", "keeper", "你的钱在掌柜家。", false));
            Live(world, At(4, 8), answer: GoesToLook);
            var took = world.Ledger.First(w => w.Act == "take");
            Assert.That(took.Blamed, Is.EqualTo("keeper"), Told(world));
            double shame = world.StateOf("keeper").Shame;
            // The boy owns up to it, of his own accord.
            Means(world, "boy", At(4, 9), "去跟老韩认了", false, "", Act("say", "han", "loss", 0, "", "boy", "钱是我拿的，也是我塞到掌柜家的。"));
            Live(world, At(5, 12));
            string all = Told(world);
            Assert.That(took.Known, Is.GreaterThan(At(4, 9)), all);
            Assert.That(took.Suspect, Is.Empty, all);
            Assert.That(world.StateOf("keeper").Shame, Is.LessThan(shame - .3), all);
            Assert.That(world.Ledger.First(w => w.Act == "put").Known, Is.GreaterThan(0), "the keeper knows now who put it there\n" + all);
        }

        [Test]
        public void PutBackItIsThereAgainAndNobodyKnowsWho()
        {
            var world = World();
            Live(world, At(1, 8));
            Means(world, "boy", At(1, 9), "趁老韩出门拿他十二文", true, "", Act("take", "han", "", 12, "h_han"));
            Live(world, At(3, 6));
            var took = world.Ledger.Single();
            Assert.That(took.Noticed, Is.GreaterThan(0), Told(world));
            Means(world, "boy", At(3, 9), "把钱悄悄放回去", true, "", Act("put", "han", "", 12, "h_han", "han"));
            Live(world, At(4, 20));
            string all = Told(world);
            Assert.That(took.How, Is.EqualTo("returned"), all);
            Assert.That(world.Ledger.Last(w => w.Act == "put").Kind, Is.Empty, "nothing to answer for");
            Assert.That(took.Known, Is.Zero);
            Assert.That(world.StateOf("han").Money, Is.GreaterThan(55), "he has it again, and what he earned\n" + all);
            Assert.That(world.News.Any(n => n.Kind == "returned" && n.Text.Contains("不知道是谁放回来的") && !n.Text.Contains("阿海")), Is.True, all);
        }

        [Test]
        public void LeftForSomebodyItIsFoundAndNobodyKnowsWhomToThank()
        {
            var world = World();
            Live(world, At(1, 8));
            Means(world, "keeper", At(1, 10), "悄悄给寡妇家放十文", true, "", Act("put", "widow", "", 10, "h_widow"));
            Live(world, At(2, 23));
            string all = Told(world);
            var left = world.Ledger.Single(w => w.Act == "put");
            Assert.That((left.Kind, left.Good, left.By, left.To), Is.EqualTo(("left", true, "keeper", "widow")), all);
            Assert.That(world.Wrongs, Is.Empty, "a kindness is no wrong");
            Assert.That(left.Noticed, Is.GreaterThan(left.Time), all);
            Assert.That(world.StateOf("widow").Money, Is.EqualTo(11).Within(3), all);
            Assert.That(world.News.Any(n => n.Kind == "gift" && n.Text.Contains("寡妇家多了 ") && !n.Text.Contains("掌柜")), Is.True, all);
            Assert.That(world.OnTheirMind("widow").Single(), Does.Contain("不知道是谁放的"));
            Assert.That(world.OnTheirMind("keeper").Single(), Does.Contain("没人知道"));
            // Told by somebody who knows of it (here: by himself), she goes and thanks him.
            Means(world, "keeper", At(3, 10), "跟寡妇说是他放的", false, "", Act("say", "widow", "good", 0, "", "keeper", "那十文是我放的。"));
            Live(world, At(3, 23));
            Assert.That(left.Settled, Is.Zero, "his own word is only said");
        }

        [Test]
        public void SeenAtAKindnessItGetsRoundAndIsThankedFor()
        {
            for (ulong seed = 1; seed < 30; ++seed)
            {
                var world = World(seed);
                Live(world, At(1, 8));
                // The boy keeps an eye on her house that night, out of sight.
                Means(world, "boy", At(2, .2), "守着寡妇家", true, "", Act("watch", "", "", 0, "h_widow", minutes: 240));
                Means(world, "keeper", At(1, 10), "悄悄给寡妇家放十文", true, "", Act("put", "widow", "", 10, "h_widow"));
                // Once she knows whose doing it was she goes to see her: hers to think of.
                Live(world, At(12, 12), answer: ask => ask.Who == "boy" && ask.Crux == "saw" ? new LifeReaction { Act = "deed", What = "告诉寡妇是掌柜放的", Who = "widow", Steps = new List<LifeAct> { Act("say", "widow", "good", of: "keeper", text: "那十文是掌柜放的。") } }
                    : ask.Who == "widow" && ask.What.StartsWith("你知道了") && ask.Other == "keeper" ? new LifeReaction { Act = "talk", Who = "keeper", About = "谢她那十文钱" } : new LifeReaction());
                var left = world.Ledger.FirstOrDefault(w => w.Act == "put");
                if (left == null || left.How != "thanked")
                    continue;
                string all = Told(world);
                Assert.That(left.Known, Is.GreaterThan(0), all);
                Assert.That(world.StateOf("widow").Close("keeper"), Is.GreaterThan(.2), all);
                Assert.That(world.Talks.Any(x => x.Kind == "talk" && x.A == "widow" && x.B == "keeper"), Is.True, all);
                return;
            }
            Assert.Fail("nobody was ever thanked");
        }

        [Test]
        public void ComeUponAtItWhatTheySayForThemselvesGoesRound()
        {
            for (ulong seed = 1; seed < 40; ++seed)
            {
                var world = World(seed);
                Live(world, At(1, 8));
                Means(world, "boy", At(2, 1), "趁掌柜睡着去他家拿钱", true, "我走错门了", Act("take", "keeper", "", 12, "h_keeper"));
                Live(world, At(2, 6));
                var line = world.Ledger.FirstOrDefault();
                if (line == null || line.Known <= 0)
                    continue;
                Assert.That(line.Amount, Is.Zero);
                Assert.That(world.News.Any(n => n.Kind == "exposed" && n.Text.Contains("我走错门了")), Is.True, Told(world));
                return;
            }
            Assert.Fail("never caught");
        }

        [Test]
        public void SaidOfSomebodyItIsWhatItIsWhetherItIsSoOrNot()
        {
            var world = World();
            Live(world, At(1, 8));
            Means(world, "boy", At(1, 9), "跟寡妇说掌柜的坏话", false, "", Act("say", "widow", "bad", 0, "", "keeper", "掌柜的酒里掺水。", false));
            Live(world, At(1, 20));
            string all = Told(world);
            var line = world.Ledger.Single();
            Assert.That((line.Kind, line.By, line.To, line.Ear, line.True), Is.EqualTo(("slander", "boy", "keeper", "widow", false)), all);
            Assert.That(world.StateOf("widow").Heard.Any(h => h.News.Text.Contains("掺水") && h.Blames == "keeper"), Is.True, all);
            Assert.That(world.Talks.Single(x => x.Kind == "deed").About, Does.Contain("掌柜的酒里掺水"), "what was said is kept");
        }

        [Test]
        public void HidWhatIsHisNobodyFindsItAndHeHasItAgain()
        {
            var world = World();
            Live(world, At(1, 8));
            Means(world, "boy", At(1, 9), "把钱藏起来", false, "", Act("hide", "", "", 15, "h_boy"));
            Live(world, At(1, 20));
            Assert.That(world.StateOf("boy").Stash.Values.Sum(), Is.EqualTo(15), Told(world));
            Assert.That(world.StateOf("boy").Money, Is.LessThan(8));
            Assert.That(world.OnTheirMind("boy").Any(x => x.Contains("15 文")), Is.True);
            Means(world, "boy", At(2, 9), "把藏的钱取出来", false, "", Act("take", "boy", "", 15, "h_boy"));
            Live(world, At(2, 20));
            Assert.That(world.StateOf("boy").Stash.Values.Sum(), Is.Zero, Told(world));
            Assert.That(world.StateOf("boy").Money, Is.GreaterThan(14));
        }

        [Test]
        public void KeepingAnEyeOnAPlaceTellsWhoCameThere()
        {
            var world = World();
            var asked = new List<string>();
            Live(world, At(1, 8));
            Means(world, "widow", At(1, 16), "守着酒馆看谁来", false, "", Act("watch", "", "", 0, "tavern", minutes: 200));
            Live(world, At(1, 23), asked);
            var saw = world.StateOf("widow").Heard.Where(h => h.News.Kind == "saw").Select(h => h.News.Text).ToList();
            Assert.That(saw.Count(x => x.Contains("守在酒馆")), Is.EqualTo(1), Told(world));
            Assert.That(asked.Any(x => x.StartsWith("widow: 守在酒馆")), Is.True, "and she may do something about it");
            Assert.That(world.Ledger, Is.Empty);
        }

        [Test]
        public void HitShutOutSpoiltAndHelped()
        {
            var world = World();
            Live(world, At(1, 8));
            Means(world, "keeper", At(1, 9), "打寡妇一巴掌，往后不让她进门", false, "", Act("hit", "widow"), Act("shut", "widow"));
            Means(world, "widow", At(1, 9), "帮阿海补衣裳", false, "", Act("help", "boy", minutes: 60));
            Means(world, "boy", At(1, 10.5), "把老韩的鱼毁了", true, "", Act("spoil", "han", "fish", 4, "h_han"));
            Live(world, At(2, 12));
            string all = Told(world);
            Assert.That(world.Ledger.Where(w => w.By == "keeper").Select(w => w.Kind), Is.EqualTo(new[] { "blow", "barred" }), all);
            Assert.That(world.News.Any(n => n.Kind == "blow" && !n.Text.Contains("：。")), Is.True, all);
            Assert.That(world.StateOf("widow").Close("keeper"), Is.LessThan(-.2), all);
            Assert.That(world.Ledger.Any(w => w.Act == "help" && w.By == "widow" && w.Kind == ""), Is.True, all);
            Assert.That(world.StateOf("boy").Close("widow"), Is.GreaterThan(.05), all);
            var spoilt = world.Ledger.Single(w => w.Act == "spoil");
            Assert.That((spoilt.Kind, spoilt.Goods, spoilt.Amount, spoilt.To), Is.EqualTo(("damage", "fish", 4, "han")), all);
            Assert.That(world.Larder("h_han").First(x => x.Key == "fish").Value, Is.LessThanOrEqualTo(2), all);
        }

        [Test]
        public void WhatIsNoStepTheWorldKnowsIsLeftForTheReferee()
        {
            var world = World();
            Live(world, At(1, 8));
            foreach (var steps in new[] { new[] { Act("fly", at: "square") }, new[] { Act("take", "nobody", "", 3) }, new[] { Act("take", "han", "moon", 1) }, new[] { Act("say", "han") } })
            {
                Assert.That(world.PlanDeed("boy", "", "square", At(1, 9), "做件怪事", out _, "night", false, steps.ToList()), Is.True);
                Assert.That(world.StateOf("boy").Plans.Last().Steps, Is.Null);
            }
            world.Advance(At(1, 12));
            Assert.That(world.PendingDeed?.What, Is.EqualTo("做件怪事"));
        }

        [Test]
        public void NothingOfItIsLostInTheSave()
        {
            var world = World();
            Live(world, At(1, 8));
            Means(world, "boy", At(1, 9), "把老韩的钱栽到掌柜头上", true, "走错门了", Act("take", "han", "", 12, "h_han"), Act("put", "keeper", "", 12, "h_keeper", "han"), Act("say", "han", "loss", 0, "", "keeper", "钱在掌柜家。", false));
            Means(world, "widow", At(1, 9), "守着酒馆", false, "", Act("watch", "", "", 0, "tavern", minutes: 200));
            // After each of the steps in turn: read back there, it goes on as it would have.
            foreach (double at in new[] { At(1, 8.5), At(1, 10), At(1, 14), At(2, 7) })
            {
                Live(world, at);
                var text = new StringWriter();
                world.SaveState(text);
                var again = LifeWorld.LoadState(LifeCode.Evaluate(Town, out _), new StringReader(text.ToString()));
                (again.Town.Rules = again.Town.Rules.Copy()).Set(LifeRules.Wrongs, 1e-6);
                again.MindDeeds = true;
                Live(world, at + 3 * LifeWorld.Hour);
                Live(again, at + 3 * LifeWorld.Hour);
                Assert.That(Told(again), Is.EqualTo(Told(world)), $"from {at / LifeWorld.Hour}");
            }
        }

        [Test]
        public void ByTheRulesAloneItComesToAllThree()
        {
            // The rules think of it themselves: over the years, in a town that has more of it than most.
            var acts = new Dictionary<string, int>();
            for (ulong seed = 1; seed <= 6; ++seed)
            {
                var world = World(seed, Town, 5);
                world.MindDeeds = false;
                world.Advance(200 * LifeWorld.Day);
                foreach (var w in world.Ledger.Where(w => w.Act == "put"))
                {
                    string kind = w.Kind.Length > 0 ? w.Kind : "returned";
                    acts[kind] = (acts.TryGetValue(kind, out int n) ? n : 0) + 1;
                }
            }
            TestContext.Out.WriteLine(string.Join(", ", acts.Select(x => x.Key + " " + x.Value)));
            Assert.That(acts.Keys, Is.SupersetOf(new[] { "left", "returned", "planted" }));
        }
    }
}
