using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.WorldLife;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>
    /// Crafts and what is worked out (Docs/CraftAndInvention_Plan_20261222.md): knowing, what a making needs, what goods are good for,
    /// an idea through the world and the referee to a thing on sale, and all of it kept in a world's state.
    /// </summary>
    public class LifeCraftTests
    {
        // The trading town (LifeTradeTests) and a few more: a smith with a hot fire, a boy at the baker's, a shop of odds and ends.
        internal const string Town = LifeTradeTests.Town + @"
life.place{ id = 'smithy', name = '铁匠铺', kind = 'smithy', at = {30, -40, 6}, open = {6, 19}, keeper = 'tie' }
life.place{ id = 'market', name = '市场', kind = 'market', at = {5, -20, 8}, open = {6, 18} }
life.place{ id = 'shop', name = '杂货铺', kind = 'shop', at = {10, -30, 6}, open = {7, 20}, keeper = 'qian' }
for i = 4, 7 do life.place{ id = 'h' .. i, kind = 'home', at = {-40 - 10 * i, 10, 15}, inside = true } end
life.person{ id = 'tie', name = '铁叔', code = 'people/tie', home = 'h4', work = 'smithy', money = 60, nature = { diligent = .9, curious = .8 } }
life.habit('tie', { { from = 7, at = 'work', doing = 'work' }, { from = 12, at = 'home', doing = 'eat' }, { from = 13, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'eat' }, { from = 19, at = 'home', doing = 'home' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'qian', name = '钱嫂', code = 'people/qian', home = 'h5', work = 'shop', money = 90, nature = { diligent = .9 } }
life.habit('qian', { { from = 7, at = 'work', doing = 'work' }, { from = 19, at = 'home', doing = 'eat' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'bao', name = '阿宝', code = 'people/bao', home = 'h6', work = 'quay', money = 5, nature = { diligent = .8 } }
life.habit('bao', { { from = 6, at = 'work', doing = 'work' }, { from = 11, at = 'market', doing = 'chat' }, { from = 12, at = 'home', doing = 'eat' }, { from = 13, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'eat' }, { from = 21, at = 'home', doing = 'sleep' } })
life.goods{ id = 'iron', name = '铁', price = 2 }
life.goods{ id = 'nails', name = '铁钉', price = 1 }
life.make{ who = 'tie', makes = 'nails', per_hour = 2, uses = { iron = .2 }, heat = 1000, needs = { 'anvil' } }
life.trade{ who = 'tie', sells = { 'nails' }, keep = { nails = 20, iron = 20 } }
life.trade{ who = 'qian', sells = { 'nails', 'iron' }, buys = { 'nails' }, keep = { nails = 10, iron = 30 } }
life.thing{ id = 'anvil', name = '铁砧', kind = 'tool', owner = 'tie', at = 'smithy' }
life.mend{ kind = 'tool', by = 'tie', days = 3, price = 0 }
";

        internal static LifeWorld World(string code = Town, ulong seed = 1)
        {
            var town = LifeCode.Evaluate(code, out string error);
            Assert.That(error, Is.Empty);
            return new LifeWorld(town, seed, 4 * LifeWorld.Hour);
        }

        internal static LifeState Who(LifeWorld w, string id) => w.People.Single(p => p.Person.Id == id);
        internal static LifeRecipeSaid Said(string json) => LifeRecipeSaid.Read(JObject.Parse(json));
        static string Crafts(LifeWorld w) => string.Join("\n", Enumerable.Range(0, 200).Select(w.Economy).Where(e => e != null).SelectMany(e => e.Split('\n')).Where(l => l.Contains("手艺：")));

        static void Apprentice(LifeWorld w, string who, string master, string work)
        {
            var s = Who(w, who);
            s.Master = master;
            s.Person.Work = work;
        }

        static void Wrong(string code, string said)
        {
            Assert.That(LifeCode.Evaluate(code, out string error), Is.Null, said);
            Assert.That(error, Does.Contain(said));
        }

        [Test]
        public void TheCodeSaysWhatAMakingNeedsAndWhatGoodsAreGoodForAndWhatIsWrongWithIt()
        {
            var w = World(Town + "life.goods{ id = 'lamp', name = '油灯', price = 3, does = { light = 2, lasts = 20 } }\nlife.goods{ id = 'pan', price = 4, does = { faster = { bread = 1.2 } } }\nlife.knows{ who = 'bao', make = 'nails', skill = .5 }");
            var nails = w.Craft("nails");
            Assert.That((nails.Heat, nails.Needs.Single(), nails.Hard), Is.EqualTo((1000, "anvil", 1)));
            Assert.That(w.Goods("lamp").Does.Light, Is.EqualTo(2));
            Assert.That(w.Skill("bao", "nails"), Is.EqualTo(.5));
            Assert.That(w.Skill("tie", "nails"), Is.EqualTo(1), "the code has the smith at it: a good hand");
            Assert.That(w.Skill("zhou", "nails"), Is.EqualTo(0));
            Assert.That(w.HeatAt(w.Town.Place("smithy")), Is.EqualTo(1200));
            Wrong(Town + "life.goods{ id = 'x', price = 1, does = { shines = 2 } }", "no use \"shines\"");
            Wrong(Town + "life.goods{ id = 'x', price = 1, does = { keeps = { moon = 2 } } }", "\"moon\"");
            Wrong(Town.Replace("needs = { 'anvil' }", "needs = { 'bellows' }"), "needs \"bellows\"");
            Wrong(Town.Replace("kind = 'smithy'", "kind = 'yard'"), "asks for a fire of 1000 degrees, and \"smithy\" where \"tie\" works has none");
            Wrong(Town + "life.knows{ who = 'bao', make = 'cake' }", "no way of making \"cake\"");
            Wrong(Town + "life.knows{ who = 'bao', make = 'nails', skill = 3 }", "from 0");
        }

        [Test]
        public void TheSmithMakesNothingWithHisAnvilBrokenOrHisFireTooCool()
        {
            var cool = World();
            cool.Town.Place("smithy").Heat = 800;
            cool.Advance(18 * LifeWorld.Hour);
            var hot = World();
            double had = hot.Stock("tie")["nails"];
            hot.Advance(18 * LifeWorld.Hour);
            Assert.That(hot.Stock("tie")["nails"], Is.GreaterThan(had + 4));
            Assert.That(cool.Stock("tie")["nails"], Is.LessThanOrEqualTo(had));
            Assert.That(cool.TroublesOf("tie"), Has.Some.Contains("1000"));
        }

        [Test]
        public void AnApprenticeLearnsAndMakesForHisMasterAndIsAsGoodAsTheCraftIsHard()
        {
            var w = World();
            Apprentice(w, "bao", "zhou", "bakery");
            w.Advance(30 * LifeWorld.Day);
            double month = w.Skill("bao", "bread");
            Assert.That(month, Is.InRange(.2, .9), "a month at the baker's");
            Assert.That(Who(w, "bao").Knows["bread"].From, Is.EqualTo("zhou"));
            var hard = World(Town.Replace("life.make{ who = 'zhou', makes = 'bread', per_hour = 4,", "life.make{ who = 'zhou', makes = 'bread', per_hour = 4, hard = 3,"));
            Apprentice(hard, "bao", "zhou", "bakery");
            hard.Advance(30 * LifeWorld.Day);
            Assert.That(hard.Skill("bao", "bread"), Is.LessThan(month * .6));
        }

        [Test]
        public void AHandLearnsLittleByWatchingAndNothingOfWhatIsKeptFromHim()
        {
            LifeWorld Hire(bool hide)
            {
                var w = World();
                var s = Who(w, "bao");
                s.Employer = "zhou";
                s.Person.Work = "bakery";
                if (hide)
                    Assert.That(w.TakeIdea("zhou", new LifeIdea { Do = "hide", Of = "bread" }, out string p), Is.True, p);
                w.Advance(60 * LifeWorld.Day);
                return w;
            }
            Assert.That(Hire(false).Skill("bao", "bread"), Is.InRange(.05, .5));
            Assert.That(Hire(true).Skill("bao", "bread"), Is.EqualTo(0));
        }

        [Test]
        public void ACraftLongUnusedGoesToHalfAndNoFurtherAndIsLostWithTheLastWhoKnewIt()
        {
            var w = World();
            Assert.That(w.Teach("old", "nails", .8, w.Now), Is.Empty);
            Who(w, "old").Takes.Clear();
            w.Advance(400 * LifeWorld.Day);
            Assert.That(w.Skill("old", "nails"), Is.EqualTo(.4).Within(1e-6));
            w.Leave("tie");
            Assert.That(w.LostCrafts.Keys, Is.EqualTo(new[] { "mend.tool" }), "the old man still has something of the nails");
            w.Leave("old");
            Assert.That(w.LostCrafts.Keys, Is.EqualTo(new[] { "mend.tool", "nails" }));
            Assert.That(w.Teach("bao", "nails", .6, w.Now), Is.Empty);
            Assert.That(w.LostCrafts.Keys, Does.Not.Contain("nails"));
        }

        // ── ideas ──

        const string Lamp = "{\"can\":true,\"name\":\"防风油灯\",\"like\":\"lantern\",\"looks\":\"铁皮罩着的小灯\",\"does\":{\"light\":9,\"standing\":0.1},\"uses\":{\"iron\":1},\"needs\":[\"anvil\"],\"heat\":900,\"per_hour\":0.5,\"hard\":1,\"days\":4,\"price\":50}";

        static LifeIdea Try(string what, params string[] stuff) => new LifeIdea { Do = "try", What = what, Why = "天黑得早", From = "nails", Stuff = stuff.ToList() };

        [Test]
        public void AnIdeaGoesToTheRefereeOnlyWhenTheyAreFitToTryIt()
        {
            var w = World();
            Assert.That(w.TakeIdea("bao", new LifeIdea { Do = "stop" }, out string p), Is.False);
            var hot = Try("炼一炉好钢", "iron");
            hot.Heat = 1500;
            Assert.That(w.TakeIdea("tie", hot, out p), Is.False);
            Assert.That(p, Does.Contain("1500").And.Contain("1200"));
            w.Teach("bao", "nails", .3, w.Now);
            Assert.That(w.TakeIdea("bao", Try("做个灯", "iron"), out p), Is.False);
            Assert.That(p, Does.Contain("还没到"));
            Assert.That(w.PendingIdea, Is.Null);
            Assert.That(w.TakeIdea("tie", Try("做个不怕风的灯", "iron"), out p), Is.True, p);
            Assert.That((w.PendingIdea.Who, w.PendingIdea.From, w.Waiting), Is.EqualTo(("tie", "nails", true)));
            double now = w.Now;
            w.Advance(now + LifeWorld.Day);
            Assert.That(w.Now, Is.EqualTo(now), "the world waits for the referee");
            Assert.That(w.FinishIdea(Said("{\"can\":false,\"why\":\"没有灯油\"}")), Is.Null);
            Assert.That(w.LastIdea, Is.EqualTo(("tie", "没有灯油")));
            w.Advance(now + LifeWorld.Day);
            Assert.That(w.Now, Is.EqualTo(now + LifeWorld.Day));
        }

        [Test]
        public void WhatTheRefereeSaysIsHeldToAStepPastTheBestThereIs()
        {
            var w = World();
            w.TakeIdea("tie", Try("做个灯", "iron"), out _);
            var x = w.FinishIdea(Said(Lamp));
            Assert.That(x.Goods.Does.Light, Is.EqualTo(1.95).Within(.01), "no light in the town yet: a small one");
            Assert.That(x.Goods.Price, Is.LessThan(12), "the stuff and an afternoon's work, twice over");
            Assert.That(x.Goods.Id, Is.EqualTo("lantern1"));

            // A better way: a third more bread an hour at most, and never more than a step less flour.
            w.TakeIdea("zhou", new LifeIdea { Do = "try", What = "多出些面包", From = "bread" }, out _);
            var better = w.FinishIdea(Said("{\"can\":true,\"better\":\"bread\",\"name\":\"留老面\",\"per_hour\":40,\"uses\":{\"flour\":0.1},\"days\":3}"));
            Assert.That((better.Goods, better.Make.Id, better.Make.Makes), Is.EqualTo(((LifeGoods)null, "bread.2", "bread")));
            Assert.That(better.Make.PerHour, Is.EqualTo(5.2).Within(1e-3));
            Assert.That(better.Make.Uses["flour"], Is.EqualTo(1 / 1.3).Within(1e-3));

            // What names nothing here is left out; nothing left, it cannot be.
            w.TakeIdea("qian", new LifeIdea { Do = "try", What = "做个宝贝", From = "work.shop" }, out string p);
            Assert.That(w.FinishIdea(Said("{\"can\":true,\"name\":\"宝贝\",\"does\":{\"faster\":{\"moon\":2}},\"days\":3}")), Is.Null, p);
        }

        // The smith works at his lamp till it comes off (seeded: some worlds sooner).
        static LifeWorld Lamps(int days, string code = Town, ulong seed = 1, string recipe = Lamp)
        {
            var w = World(code, seed);
            Assert.That(w.TakeIdea("tie", Try("做个不怕风的灯", "iron"), out string p), Is.True, p);
            Assert.That(w.FinishIdea(Said(recipe)), Is.Not.Null);
            for (int d = 0; d < days; ++d)
            {
                w.Advance((d + 1) * LifeWorld.Day);
                while (w.PendingReaction != null)
                    w.FinishReaction(null);
            }
            return w;
        }

        [Test]
        public void WorkedOutDayByDayItComesOffIsSoldBoughtAndUsedAndCanBeCopied()
        {
            var w = Lamps(40);
            Assert.That(w.MadeGoods.Select(g => g.Name), Is.EqualTo(new[] { "防风油灯" }), Crafts(w));
            var made = w.MadeGoods[0];
            Assert.That(w.Skill("tie", made.Id), Is.GreaterThan(.4));
            Assert.That((w.MakerOf(made.Id), w.MakerOf("moon")), Is.EqualTo(("tie", "")));
            Assert.That(w.Town.Trades.Single(t => t.Who == "tie").Sells, Does.Contain(made.Id));
            Assert.That(Crafts(w), Does.Contain("开始琢磨防风油灯").And.Contain("做出了防风油灯"));
            // Somebody has bought one and works by it, or the shop has taken it in.
            Assert.That(Crafts(w), Does.Contain("买了防风油灯"));
            Assert.That(w.People.Count(x => x.Own.ContainsKey(made.Id)), Is.GreaterThan(1));
            // Another takes one apart and makes his own: known to more than one.
            w.Teach("bao", "nails", .7, w.Now);
            Who(w, "bao").Money = 50;
            Assert.That(w.TakeIdea("bao", new LifeIdea { Do = "copy", Of = made.Id }, out string p), Is.True, p);
            Assert.That(w.TryOf("bao").Copy, Is.True);
            // Taken off sale again, it is no longer in his trade.
            Assert.That(w.TakeIdea("tie", new LifeIdea { Do = "unsell", Of = made.Id }, out p), Is.True, p);
            Assert.That(w.Town.Trades.Single(t => t.Who == "tie").Sells, Does.Not.Contain(made.Id));
            TestContext.Out.WriteLine(Crafts(w));
        }

        [Test]
        public void TheSameWorldWorksItOutTheSameAndAnotherSeedOnAnotherDay()
        {
            Assert.That(Crafts(Lamps(25)), Is.EqualTo(Crafts(Lamps(25))));
            Assert.That(Enumerable.Range(1, 6).Select(s => Lamps(25, seed: (ulong)s).MadeGoods.FirstOrDefault()?.Since ?? -1).Distinct().Count(), Is.GreaterThan(2));
        }

        [Test]
        public void ADayCanBeSetAsideForTryingAndTheStuffOfWhatIsSoldIsLaidIn()
        {
            // Planned hours go into it; with nothing to work out they are the work they would have been.
            var w = World();
            Assert.That(w.TakeIdea("tie", Try("做个灯", "iron"), out _), Is.True);
            Assert.That(w.FinishIdea(Said(Lamp)), Is.Not.Null);
            var hours = new[] { new LifeHabitStep { From = 8, At = "work", Doing = "tinker" }, new LifeHabitStep { From = 21, At = "home", Doing = "sleep" } };
            Assert.That(w.SetDay("tie", 1, hours, out var left), Is.True);
            Assert.That(left, Is.Empty);
            Assert.That(w.SetDay("qian", 1, hours, out _), Is.True);
            var seen = new List<string>();
            for (double h = 8.5; h <= 20; h += .5)
            {
                w.Advance(LifeWorld.Day + h * LifeWorld.Hour);
                seen.Add(Who(w, "tie").Doing);
                Assert.That(Who(w, "qian").Doing, Is.Not.EqualTo("tinker"));
            }
            Assert.That(seen.Take(8), Does.Contain("tinker"), string.Join(" ", seen));
            Assert.That(seen, Does.Contain("work"), "and then his work");
            Assert.That(w.TryOf("tie").Today, Is.EqualTo(2.5).Within(.01), "a day's hours of it and no more");

            // On sale: his trade keeps enough of what goes into it, to make more.
            w = Lamps(40);
            string id = w.MadeGoods[0].Id;
            var trade = w.Town.Trades.Single(t => t.Who == "tie");
            foreach (var u in w.Craft(id).Uses)
                Assert.That(trade.Keep[u.Key], Is.GreaterThanOrEqualTo(u.Value * trade.Keep[id]), u.Key);
        }

        [Test]
        public void WhatIsHandedOverInATalkChangesHandsAndAPromiseToPayAddsNothingToADebt()
        {
            var w = Lamps(40);
            string lamp = w.MadeGoods[0].Id;
            LifeTalk Talk(string from, string to, params LifeTalkAct[] acts)
            {
                w.Minded = (k, a, b) => k == "talk" && a == from && b == to;
                Assert.That(w.Intend(from, to, "一件事", false, 4), Is.True);
                for (double end = w.Now + 4 * LifeWorld.Day; w.Pending == null && w.Now < end;)
                    w.Advance(Math.Min(end, w.Now + LifeWorld.Hour));
                Assert.That(w.Pending, Is.Not.Null, "they met");
                var said = new LifeTalkSaid();
                said.Acts.AddRange(acts);
                var talk = w.Finish(said);
                w.Minded = null;
                return talk;
            }
            Who(w, "tie").Stock[lamp] = 3;
            foreach (var trade in w.Town.Trades.Where(t => t.Who == "qian"))
                trade.Sells.Remove(lamp);
            double had = Who(w, "qian").Stock.TryGetValue(lamp, out double n) ? n : 0;
            var talked = Talk("tie", "qian", new LifeTalkAct { Who = "tie", Kind = "credit", What = "防风油灯", Amount = 2, Days = 5 });
            Assert.That(talked.Problems, Is.Empty);
            Assert.That(Who(w, "qian").Stock[lamp], Is.EqualTo(had + 2));
            Assert.That(w.Town.Trades.Single(t => t.Who == "qian").Sells, Does.Contain(lamp), "a shop handed something new sells it");
            double owed = w.Debts.Single(d => d.Debtor == "qian" && d.Creditor == "tie").Amount;
            Assert.That(owed, Is.GreaterThan(0));
            // "I'll pay you one of it first" is not one more.
            Talk("tie", "qian", new LifeTalkAct { Who = "qian", Kind = "promise", What = "先还账一文", Amount = 1, Days = 9 });
            Assert.That(w.Debts.Where(d => d.Debtor == "qian" && d.Creditor == "tie").Sum(d => d.Amount), Is.LessThanOrEqualTo(owed + 1e-6));
            Assert.That(LifeLog.Describe(new LifeTalk { Kind = "trade", Outcome = "ok", A = "tie", B = "ship", Detail = "nails:3", Amount = 2.1 }, w), Is.EqualTo("铁叔卖给船上 3 个铁钉（2.1 文）"));
        }

        [Test]
        public void OthersOfTheTradeHearOfABetterWayAndItGoesToTheirMinds()
        {
            var w = World(Town.Replace("code = 'people/bao', home = 'h6'", "code = 'people/bao', home = 'h1'") + "life.make{ who = 'bao', makes = 'bread', per_hour = 2, uses = { flour = 1 } }\nlife.trade{ who = 'bao', sells = { 'bread' }, keep = { bread = 6, flour = 10 } }");
            Who(w, "bao").Heard.Clear();
            w.PutRecipe("zhou", Said("{\"better\":\"bread\",\"name\":\"留老面\",\"per_hour\":6}"), w.Now, out string p);
            Assert.That(p, Is.Empty);
            Assert.That(w.MadeMakes.Single().PerHour, Is.EqualTo(6), "the god's: not held to a step");
            var told = new List<LifeReactAsk>();
            w.MindDeeds = true;
            for (double t = w.Now; t < 6 * LifeWorld.Day; t += LifeWorld.Hour)
            {
                w.Advance(t);
                while (w.PendingReaction != null)
                {
                    told.Add(w.PendingReaction);
                    w.FinishReaction(null);
                }
            }
            Assert.That(told.Any(r => r.Who == "bao" && r.What.Contains("你也是靠做面包过活的")), Is.True);
        }

        // ── the uses ──

        static LifeWorld With(string goods, string who, string recipe = null, int days = 0, string code = Town)
        {
            var w = World(code);
            string id = w.PutRecipe(who, Said(recipe ?? goods), w.Now, out string p);
            Assert.That(p, Is.Empty);
            Assert.That(id, Is.Not.Null);
            if (days > 0)
                w.Advance(days * LifeWorld.Day);
            return w;
        }

        [Test]
        public void AToolMakesItsMakingFasterAndBreaksAndIsMended()
        {
            string pan = "{\"name\":\"深烤盘\",\"like\":\"pan\",\"does\":{\"faster\":{\"bread\":1.25},\"lasts\":12},\"uses\":{\"iron\":1},\"per_hour\":0.5,\"needs\":[\"anvil\"],\"heat\":1000,\"price\":4}";
            var w = With(pan, "tie");
            var zhou = Who(w, "zhou");
            zhou.Money = 60;
            w.Advance(60 * LifeWorld.Day);
            string log = Crafts(w);
            foreach (var x in w.People) TestContext.Out.WriteLine(x.Person.Id + " heard " + string.Join(",", x.Heard.Select(h => h.News.Goods + "/" + h.News.Text)) + " stock " + string.Join(",", x.Stock.Select(k => k.Key + k.Value.ToString("0.#"))) + " money " + x.Money);
            Assert.That(log, Does.Contain("老周从").And.Contain("买了深烤盘"), log);
            Assert.That(w.Town.Things.Any(x => x.Of == w.MadeGoods[0].Id && x.Owner == "zhou"), Is.True);
            Assert.That(w.OwnWords("zhou"), Does.Contain("深烤盘"));
        }

        [Test]
        public void ACoatKeepsColdOffACellarKeepsFishAMedicineShortensAnIllness()
        {
            // Fish kept in a barrel of salt: twice as long.
            string town = Town.Replace("life.goods{ id = 'fish', name = '鱼', price = 2, food = true }", "life.goods{ id = 'fish', name = '鱼', price = 2, food = true, keeps = 2 }");
            string barrel = "{\"name\":\"盐桶\",\"like\":\"barrel\",\"does\":{\"keeps\":{\"fish\":2.5},\"lasts\":300},\"uses\":{},\"per_hour\":0.5,\"price\":3}";
            var plain = World(town);
            var kept = With(barrel, "hai", days: 0, code: town);
            foreach (var w in new[] { plain, kept })
                w.Advance(20 * LifeWorld.Day);
            double Off(LifeWorld w) => Enumerable.Range(0, 20).Select(w.Economy).SelectMany(e => System.Text.RegularExpressions.Regex.Matches(e, "坏了：.*?鱼 (\\d+)").Cast<System.Text.RegularExpressions.Match>()).Sum(m => double.Parse(m.Groups[1].Value));
            Assert.That(Off(plain), Is.GreaterThan(5));
            Assert.That(Off(kept), Is.LessThan(Off(plain) * .8));

            string herb = "{\"name\":\"药汤\",\"like\":\"bottle\",\"does\":{\"heals\":0.5},\"uses\":{},\"per_hour\":1,\"price\":2}";
            var ill = With(herb, "old");
            var none = World();
            foreach (var w in new[] { ill, none })
            {
                Assert.That(w.Happen("sick", new LifeHappening { Who = "old", Days = 4 }, out string p, 9 * LifeWorld.Hour), Is.True, p);
                w.Advance(2.8 * LifeWorld.Day);
            }
            Assert.That(ill.SickDays("old"), Is.EqualTo(0));
            Assert.That(none.SickDays("old"), Is.GreaterThan(1));
        }

        [Test]
        public void AnotherFuelBurnsAndASubstituteStandsIn()
        {
            string town = Town + "life.goods{ id = 'wood', name = '柴', price = .6, fuel = true }\n";
            string meal = "{\"name\":\"豆粉\",\"like\":\"sack\",\"does\":{\"stuff\":{\"flour\":2}},\"uses\":{},\"per_hour\":2,\"price\":0.4}";
            var w = With(meal, "zhou", code: town);
            Who(w, "zhou").Stock.Remove("flour");
            Who(w, "zhou").Stock["bread"] = 0;
            Who(w, "zhou").Stock[w.MadeGoods[0].Id] = 5;
            w.Advance(9 * LifeWorld.Hour);
            Assert.That(w.Stock("zhou").TryGetValue("bread", out double n) ? n : 0, Is.GreaterThan(3), "ten loaves in five sacks of it");
            string coke = "{\"name\":\"炭饼\",\"like\":\"coal\",\"does\":{\"burns\":3,\"hot\":1400},\"uses\":{},\"per_hour\":3,\"price\":1}";
            var c = With(coke, "tie", code: town);
            Assert.That(c.HeatAt(c.Town.Place("smithy")), Is.EqualTo(1400), "a hotter fuel in the smithy");
            Assert.That(LifeWorld.BundlesOf(c.MadeGoods[0]), Is.EqualTo(3));
        }

        [Test]
        public void ACartOfTheirOwnMakingIsAVehicleOfItsOwnersAndABrickHousesGoUpWith()
        {
            string cart = "{\"name\":\"双轮车\",\"like\":\"cart\",\"does\":{\"carries\":{\"like\":\"handcart\",\"holds\":1.5}},\"uses\":{},\"per_hour\":0.1,\"price\":8}";
            var w = With(cart, "tie", code: Town);
            Who(w, "qian").Money = 200;
            w.Advance(30 * LifeWorld.Day);
            var thing = w.Town.Things.FirstOrDefault(x => x.Of == w.MadeGoods[0].Id);
            Assert.That(thing, Is.Not.Null, Crafts(w));
            Assert.That(thing.Vehicle, Is.True);
            Assert.That(w.VehicleKind(w.MadeGoods[0].Id).Holds, Is.EqualTo(w.VehicleKind("handcart").Holds * 1.5).Within(1e-6));

            string brick = "{\"name\":\"轻砖\",\"like\":\"brick\",\"does\":{\"builds\":{\"like\":\"brick\",\"faster\":1.25}},\"uses\":{},\"per_hour\":4,\"price\":0.5}";
            var b = With(brick, "tie");
            Assert.That(b.BuildingWords(), Does.Contain("轻砖").And.Contain("brick"));
        }

        // ── kept ──

        [Test]
        public void ATownWithCraftsAndTriesReadBackAnywhereLivesOnTheSame()
        {
            var town = LifeCode.Evaluate(Town + "life.goods{ id = 'wood', name = '柴', price = .6, fuel = true }\n", out string error);
            Assert.That(error, Is.Empty);
            LifeWorld Make()
            {
                var w = new LifeWorld(town, 3, 4 * LifeWorld.Hour);
                Apprentice(w, "bao", "zhou", "bakery");
                foreach (string x in new[]
                {
                    "{\"name\":\"深烤盘\",\"like\":\"pan\",\"does\":{\"faster\":{\"bread\":1.25},\"lasts\":6},\"uses\":{\"iron\":1},\"per_hour\":0.5,\"price\":2}",
                    "{\"name\":\"双轮车\",\"like\":\"cart\",\"does\":{\"carries\":{\"like\":\"handcart\",\"holds\":1.5}},\"uses\":{},\"per_hour\":0.3,\"price\":5}",
                    "{\"name\":\"厚袄\",\"like\":\"coat\",\"does\":{\"warm\":0.3,\"standing\":0.3},\"uses\":{},\"per_hour\":0.3,\"price\":3}",
                })
                    Assert.That(w.PutRecipe("tie", Said(x), w.Now, out string p), Is.Not.Null, p);
                Who(w, "zhou").Money = Who(w, "qian").Money = 100;
                Assert.That(w.TakeIdea("tie", Try("做个灯", "iron"), out string q), Is.True, q);
                Assert.That(w.FinishIdea(Said(Lamp)), Is.Not.Null);
                Assert.That(w.TakeIdea("tie", new LifeIdea { Do = "teach", Of = "nails", Who = "old" }, out q), Is.True, q);
                return w;
            }
            LifeSaveTests.Check(town, Make, Enumerable.Range(0, 24).Select(i => (5 + 11.25 * i) * LifeWorld.Hour), 12 * LifeWorld.Day);
        }

        [Test]
        public void TheTownsCodeReadAgainKeepsWhatTheWorldAdded()
        {
            var w = Lamps(40);
            string id = w.MadeGoods[0].Id;
            var code = LifeCode.Evaluate(Town + "life.goods{ id = 'rope', name = '绳子', price = 1 }", out string error);
            Assert.That(error, Is.Empty);
            w.TakeTown(code);
            Assert.That(w.Goods("rope"), Is.Not.Null);
            Assert.That(w.Goods(id), Is.Not.Null);
            Assert.That(w.Town.Trades.Single(t => t.Who == "tie").Sells, Does.Contain(id).And.Contain("nails"));
            Assert.That(code.Goods.Any(g => g.Id == id), Is.False, "the code's own lists are not touched");
            w.Advance(45 * LifeWorld.Day);
        }
    
        [Test]
        public void ThePlayerLearnsAtACraftWorksSomethingOutMakesItAndSellsIt()
        {
            var w = World();
            w.Player.Money = 60;
            w.PlayerAt("smithy", LifeWorld.Day + 8 * LifeWorld.Hour);
            w.Advance(LifeWorld.Day + 8.1 * LifeWorld.Hour);
            Assert.That(w.PlayerIdea("打个带罩子的灯", out string why), Is.Null);
            Assert.That(why, Does.Contain("成"), "knows no craft well enough yet");
            // Taken on as an apprentice: the hours there are learnt from.
            w.Player.Master = "tie";
            w.Player.Person.Work = "smithy";
            Assert.That(w.PlayerCanWork, Is.True);
            w.PlayerDo(LifeWorld.WorkDeed, "", "job");
            w.Advance(LifeWorld.Day + 16 * LifeWorld.Hour);
            w.PlayerDo(LifeWorld.WakeDeed, "");
            double learnt = w.Skill(LifeWorld.PlayerId, "nails");
            Assert.That(learnt, Is.GreaterThan(.01).And.LessThan(.1), "a day of it");
            Assert.That(string.Join("、", w.PlayerSkills()), Does.Contain("做铁钉"));
            w.Teach(LifeWorld.PlayerId, "nails", .8, w.Now);
            var ask = w.PlayerIdea("打个带罩子的灯", out why);
            Assert.That(why, Is.Empty);
            Assert.That((ask.Who, ask.From), Is.EqualTo((LifeWorld.PlayerId, "nails")));
            // The referee's word comes with the deed; one it says cannot be is nothing.
            // Judged to be made, but good for nothing the world knows: said so, not the referee's word that it can be done.
            Assert.That(w.PlayerTries("好看的灯", JObject.Parse("{\"can\":true,\"why\":\"铁和火都有\",\"name\":\"花灯\"}")), Is.Null);
            Assert.That(w.LastIdea.Why, Is.Not.Empty.And.Not.EqualTo("铁和火都有"));
            Assert.That(w.PlayerTries("会飞的灯", JObject.Parse("{\"can\":false,\"why\":\"没有这样的力气\"}")), Is.Null);
            Assert.That(w.LastIdea.Why, Is.EqualTo("没有这样的力气"));
            var x = w.PlayerTries("打个带罩子的灯", JObject.Parse("{\"can\":true,\"name\":\"风灯\",\"does\":{\"light\":2},\"uses\":{\"iron\":1},\"per_hour\":1,\"days\":3,\"price\":4}"));
            Assert.That(x.What, Is.EqualTo("风灯"));
            Assert.That(w.PendingIdea, Is.Null, "the world waits for nobody");
            int day = 1;
            for (; day < 60 && w.TryOf(LifeWorld.PlayerId) != null; ++day)
            {
                w.Advance((day + 1) * LifeWorld.Day + 9 * LifeWorld.Hour);
                w.PlayerDo(LifeWorld.TinkerDeed, "", "");
                Assert.That(w.RestWords, Is.EqualTo("琢磨风灯"));
                w.Advance((day + 1) * LifeWorld.Day + 13 * LifeWorld.Hour);
                Assert.That(w.PlayerWoke, Is.EqualTo("今天就试到这儿"));
                Assert.That(w.PlayerCrafts().First().Lacks, Is.EqualTo("今天试够了"));
                w.Advance((day + 2) * LifeWorld.Day + 1);
            }
            Assert.That(w.MadeGoods.Select(g => g.Name), Is.EqualTo(new[] { "风灯" }), "day " + day);
            Assert.That(Enumerable.Range(0, day + 2).SelectMany(w.PlayerDay).Select(n => n.Text), Has.Some.Contains("做出了风灯"));
            // Made again, of what they carry.
            string lamp = w.MadeGoods.Single().Id;
            Assert.That(w.Player.Stock[lamp], Is.EqualTo(1));
            Assert.That(w.PlayerCrafts().Single(c => c.Craft == lamp).Lacks, Does.StartWith("缺铁"));
            w.Player.Stock["iron"] = 3;
            w.Advance((day + 2) * LifeWorld.Day + 9 * LifeWorld.Hour);
            w.PlayerDo(LifeWorld.TinkerDeed, "", lamp);
            w.Advance((day + 2) * LifeWorld.Day + 11.5 * LifeWorld.Hour);
            Assert.That(w.Player.Stock[lamp], Is.GreaterThan(1.3));
            // The smith has a use for one, and takes it into his own.
            Who(w, "tie").Money = 40;
            var sell = w.PlayerChoices("tie").Single(c => c.Kind == "sell" && c.Detail == lamp);
            double had = w.Player.Money, mine = w.Player.Stock[lamp];
            w.PlayerDo("sell", "tie", lamp);
            Assert.That(w.Player.Money, Is.EqualTo(had + sell.Amount).Within(1e-6));
            Assert.That(w.Player.Stock[lamp], Is.EqualTo(mine - 1).Within(1e-6));
            Assert.That(w.PlayerChoices("tie").Any(c => c.Kind == "sell" && c.Detail == lamp), Is.False, "he has one");
        }

        [Test]
        public void AnIdeaPutToSomeoneInATalkIsTheirsWhenTheyTakeItUp()
        {
            var w = World();
            w.PlayerAt("smithy", LifeWorld.Day + 9 * LifeWorld.Hour);
            w.Advance(LifeWorld.Day + 9.1 * LifeWorld.Hour);
            const string Reply = "{\"say\":\"成，我试试。\",\"me\":[{\"act\":\"idea\",\"what\":\"打个带罩子的灯\"}]}";
            var ask = w.SayAsk("tie", "你试试给灯打个铁罩子？");
            Assert.That(ask.System, Does.Contain("做铁钉（精了）").And.Contain("\"idea\""));
            var talk = w.PlayerSays("tie", "你试试给灯打个铁罩子？", LifeSaid.Read(Reply), ask);
            Assert.That(talk.Agreements.Single(), Does.Contain("说会想想"), "with no minds nobody would judge it");
            Assert.That(w.PendingIdea, Is.Null);
            w.MindDeeds = true;
            talk = w.PlayerSays("tie", "你试试给灯打个铁罩子？", LifeSaid.Read(Reply), ask);
            Assert.That(talk.Agreements.Single(), Does.Contain("打算试着打个带罩子的灯"));
            Assert.That((w.PendingIdea.Who, w.PendingIdea.What), Is.EqualTo(("tie", "打个带罩子的灯")));
        }
    }
}
