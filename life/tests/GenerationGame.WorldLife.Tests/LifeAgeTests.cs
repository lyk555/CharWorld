using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using GenerationGame.WorldLife;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>
    /// Birth, age, illness and death (Docs/LifeCycle_Plan_20261222.md): ages and stages, what illness takes of one's strength and who
    /// passes it on, dying and what is left to whom, children born and growing up, years gone through at once; and a town whose code
    /// says nothing of ages, as it always was.
    /// </summary>
    public class LifeAgeTests
    {
        // A year of eight days: the trading town (LifeTradeTests), its people given ages, a couple with a child.
        const string Ages = @"
life.calendar{ week = 7, season = 2 }
life.ages{ child = 3, youth = 12, adult = 16, old = 55 }
life.goods{ id = 'egg', name = '鸡蛋', price = 1, food = true }
life.place{ id = 'hx', name = '林家', kind = 'home', at = {-40, 30, 10}, inside = true }
life.person{ id = 'lin', name = '老林', code = 'people/lin', home = 'hx', work = 'quay', age = 30, sex = 'm', money = 200, nature = { warm = .8, diligent = .7 } }
life.habit('lin', { { from = 7, at = 'work', doing = 'work' }, { from = 12, at = 'home', doing = 'eat' }, { from = 13, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'eat' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'mei', name = '阿梅', code = 'people/mei', home = 'hx', age = 26, sex = 'f', money = 200, nature = { warm = .9 } }
life.habit('mei', { { from = 7, at = 'home', doing = 'work' }, { from = 12, at = 'home', doing = 'eat' }, { from = 13, at = 'square', doing = 'chat' }, { from = 18, at = 'home', doing = 'eat' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'dou', name = '豆豆', code = 'people/dou', home = 'hx', age = 6, sex = 'm', parents = { 'lin', 'mei' } }
life.bond('lin', 'mei', .8, '两口子')
life.larder('hx', { egg = 60 })
";

        static LifeTown Town(string more = "", string ages = Ages)
        {
            var town = LifeCode.Evaluate(LifeTradeTests.Town + ages + more, out string error);
            Assert.That(error, Is.Empty);
            return town;
        }

        static LifeWorld World(string more = "", ulong seed = 1) => new LifeWorld(Town(more), seed, 4 * LifeWorld.Hour);
        static LifeState Who(LifeWorld w, string id) => w.People.Single(p => p.Person.Id == id);
        static void Days(LifeWorld w, double days) => w.Advance(w.Now + days * LifeWorld.Day);

        static void Wrong(string code, string said)
        {
            Assert.That(LifeCode.Evaluate(LifeTradeTests.Town + Ages + code, out string error), Is.Null, said);
            Assert.That(error, Does.Contain(said));
        }

        [Test]
        public void TheCodeSaysHowOldEveryoneIsAndWhatIsWrongWithIt()
        {
            var w = World();
            Assert.That(w.Aging);
            Assert.That(w.DaysInYear, Is.EqualTo(8));
            Assert.That(w.AgeOf("lin"), Is.InRange(30, 31));
            Assert.That((w.StageOf("dou"), w.StageOf("mei"), w.Thinks("dou"), w.Thinks("mei")), Is.EqualTo((LifeAges.AChild, LifeAges.Grown, false, true)));
            Assert.That((Who(w, "dou").Father, Who(w, "dou").Mother, Who(w, "lin").Spouse), Is.EqualTo(("lin", "mei", "mei")));
            Assert.That(w.ChildrenOf("mei"), Is.EqualTo(new[] { "dou" }));
            Assert.That(w.StageOf("zhou"), Is.EqualTo(LifeAges.Grown), "one nobody gave an age is somewhere in the middle of life");
            Wrong("life.ages{ child = 9, youth = 5 }", "youth");
            Wrong("life.illness{ id = 'pox', spreads = 1 }", "no such field: spreads");
            Wrong("life.heal{ who = 'nobody' }", "nobody");
        }

        [Test]
        public void ATownWithoutAgesHasNoneAndStaysAsItWas()
        {
            var town = LifeCode.Evaluate(LifeTradeTests.Town, out string error);
            Assert.That(error, Is.Empty);
            var w = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            w.Advance(6 * LifeWorld.Day);
            Assert.That(w.Aging, Is.False);
            Assert.That(w.People.All(s => s.Stage == -1 && double.IsNaN(s.Born) && s.Ill == null));
            Assert.That(w.Chronicle, Is.Empty);
            Assert.That(LifeLog.Write(w, 0, 6), Does.Not.Contain("生老病死"));
            Assert.That(w.Happen("plague", new LifeHappening(), out string problem), Is.False);
            Assert.That(problem, Does.Contain("life.ages"));
        }

        [Test]
        public void AChildGrowsUpAndTakesUpWork()
        {
            var w = World("life.person{ id = 'nan', name = '小楠', code = 'people/nan', home = 'hx', age = 11.6, sex = 'f', parents = { 'lin', 'mei' } }");
            Assert.That(w.StageOf("nan"), Is.EqualTo(LifeAges.AChild));
            var grew = new List<string>();
            w.GrewUp += grew.Add;
            w.LiveYears(w.YearsOn(1.2));
            Assert.That(w.StageOf("nan"), Is.EqualTo(LifeAges.HalfGrown));
            w.LiveYears(w.YearsOn(4.5));
            Assert.That(w.StageOf("nan"), Is.EqualTo(LifeAges.Grown));
            Assert.That(grew.Count(x => x == "nan"), Is.EqualTo(2));
            Assert.That(Who(w, "nan").Person.Habit, Is.Not.Empty);
            Assert.That(w.Chronicle.Any(x => x.Who == "nan" && x.Kind == "stage" && x.Text.Contains("长大成人")));
        }

        [Test]
        public void AChildIsBornIsInArmsAndThenWalksAndEats()
        {
            var w = World("", 3);
            var her = Who(w, "mei");
            her.Due = w.Now + LifeWorld.Day;
            her.DueBy = "lin";
            string born = null;
            for (int i = 0; i < 3 && born == null; ++i)
            {
                Days(w, 1);
                born = w.Chronicle.FirstOrDefault(x => x.Kind == "born")?.Who;
            }
            Assert.That(born, Is.Not.Null);
            var baby = Who(w, born);
            Assert.That((baby.Stage, baby.Mother, baby.Father, baby.Person.Home, baby.Held), Is.EqualTo((LifeAges.InArms, "mei", "lin", "hx", "mei")));
            Assert.That(baby.Person.Name, Is.Not.Empty);
            Assert.That(w.KinWord(born, "dou"), Is.Not.Empty);
            // Three years on: they walk, and go on by the clock like anyone (their hours are not those since they were born).
            baby.Born = w.Now - 2.95 * w.DaysInYear * LifeWorld.Day;
            Days(w, 2);
            Assert.That((baby.Stage, baby.Held), Is.EqualTo((LifeAges.AChild, "")));
            Days(w, 3);
            Assert.That(w.StateOf(born), Is.Not.Null, "alive");
            Assert.That(baby.Fasted, Is.LessThan(24));
            Assert.That(baby.Health, Is.GreaterThan(.5));
            Assert.That(baby.Until, Is.GreaterThan(w.Now - LifeWorld.Day), "their day goes on");
        }

        [Test]
        public void TheOldDieAndWhatWasTheirsGoesToTheirOwn()
        {
            var w = World("life.person{ id = 'ye', name = '林爷爷', code = 'people/ye', home = 'hx', age = 70, sex = 'm', money = 90 }\nlife.bond('ye', 'lin', .8, '父子')");
            Assert.That(Who(w, "lin").Father, Is.EqualTo("ye"));
            double theirs = Who(w, "lin").Money + Who(w, "mei").Money;
            Who(w, "ye").Health = -1;
            Days(w, 1.2);
            Assert.That(w.StateOf("ye"), Is.Null);
            var told = w.Chronicle.Single(x => x.Kind == "died" && x.Who == "ye");
            Assert.That(told.Text, Does.Contain("林爷爷"));
            Assert.That(Who(w, "lin").Money + Who(w, "mei").Money, Is.GreaterThan(theirs - 40), "his coins came to them");
            Assert.That(w.LivesWords("lin"), Does.Contain("没了"));
            // The dead do not come back with the code.
            w.TakeTown(Town("life.person{ id = 'ye', name = '林爷爷', code = 'people/ye', home = 'hx', age = 70, sex = 'm', money = 90 }"));
            Assert.That(w.StateOf("ye"), Is.Null);
        }

        [Test]
        public void TheOldGoInTheirSleepOneByOneAndTheYoungDoNot()
        {
            // Fed and warm, no illness anywhere: twelve of seventy, over eight years; and nobody at all where strength does not fail.
            const string old = "for i = 1, 12 do life.person{ id = 'old' .. i, name = '老人' .. i, code = 'people/old', home = 'hx', age = 70, sex = 'm', money = 500 } end life.larder('hx', { egg = 9000 })";
            int Gone(double fails)
            {
                var w = World(old);
                var rules = new LifeRules();
                rules.Set(LifeRules.Catching, 0);
                rules.Set(LifeRules.OldFail, fails);
                w.TakeRules(rules);
                w.LiveYears(w.YearsOn(8));
                Assert.That(w.Chronicle.Where(x => x.Kind == "died" && x.Text.Contains("夜里睡着走的")).All(x => x.Who.StartsWith("old")), Is.True);
                return w.Chronicle.Count(x => x.Kind == "died" && x.Text.Contains("夜里睡着走的"));
            }
            Assert.That(Gone(1), Is.InRange(2, 10));
            Assert.That(Gone(0), Is.Zero);
        }

        [Test]
        public void AnIllnessTakesStrengthPassesOnAndEnds()
        {
            var w = World("life.illness{ id = 'pox', name = '天花', like = 'plague', hidden = .2, days = { 2, 3 }, spread = .5, harm = .05 }");
            Assert.That(w.Happen("sick", new LifeHappening { Who = "mei", Like = "pox" }, out string problem), Is.True, problem);
            Days(w, .3);
            Assert.That(w.IllWith("mei"), Is.EqualTo("pox"));
            Assert.That(w.SickDays("mei"), Is.GreaterThan(0));
            Days(w, 2);
            Assert.That(w.HealthOf("mei"), Is.LessThan(.9));
            Assert.That(w.IllnessCounts().Single(x => x.Id == "pox").Had, Is.GreaterThan(1), "those at home with her took it");
            Days(w, 12);
            Assert.That(w.IllWith("mei"), Is.Empty);
            Assert.That(w.HealthOf("mei"), Is.GreaterThan(.6));
            Assert.That(w.Happen("sick", new LifeHappening { Who = "mei", Like = "moonpox" }, out problem), Is.False);
            Assert.That(problem, Does.Contain("moonpox"));
        }

        [Test]
        public void APlagueWithTheDoorsShutTakesFewer()
        {
            int Had(bool shut)
            {
                int had = 0;
                for (ulong seed = 1; seed <= 4; ++seed)
                {
                    var w = World("life.illness{ id = 'plague', harm = 0, spread = .06 }", seed);
                    Assert.That(w.Happen("plague", new LifeHappening { Amount = 1, Who = "mei" }, out string problem), Is.True, problem);
                    if (shut)
                        foreach (string at in new[] { "square", "bakery" })
                            Assert.That(w.Happen("shut", new LifeHappening { At = at, Days = 14 }, out problem), Is.True, problem);
                    Days(w, 14);
                    had += w.IllnessCounts().Where(x => x.Id == "plague").Sum(x => x.Had);
                }
                return had;
            }
            Assert.That(Had(true), Is.LessThan(Had(false)));
        }

        [Test]
        public void ADoorShutIsOpenedAgain()
        {
            var w = World();
            Assert.That(w.Happen("shut", new LifeHappening { At = "square", Days = 2 }, out string problem), Is.True, problem);
            Assert.That(w.Happen("shut", new LifeHappening { At = "moon" }, out problem), Is.False);
            Days(w, .5);
            Assert.That(w.Town.Place("square").OpenAt(14), Is.False);
            Days(w, 3);
            Assert.That(w.Town.Place("square").OpenAt(14), Is.True);
        }

        [Test]
        public void YearsGoneThroughAtOnceAreTheYearsLivedDayByDay()
        {
            var whole = World("", 5);
            var once = World("", 5);
            double until = whole.YearsOn(2);
            once.LiveYears(until);
            whole.Advance(until);
            Assert.That(once.Now, Is.EqualTo(whole.Now));
            Assert.That(LifeAnnals.Write(once), Is.EqualTo(LifeAnnals.Write(whole)));
            Assert.That(once.People.Select(s => s.Person.Id + s.Money.ToString("R") + s.Health.ToString("R")), Is.EqualTo(whole.People.Select(s => s.Person.Id + s.Money.ToString("R") + s.Health.ToString("R"))));
            Assert.That(once.Years.Count, Is.EqualTo(2));
        }

        [Test]
        public void AWorldThatAgesIsKeptAndGoesOnTheSame()
        {
            var w = World("life.illness{ id = 'chill', spread = .1 }", 7);
            var her = Who(w, "mei");
            her.Due = w.Now + 2 * LifeWorld.Day;
            her.DueBy = "lin";
            w.Happen("sick", new LifeHappening { Who = "lin", Like = "chill" }, out _);
            Days(w, 3.3);
            var text = new StringWriter();
            w.SaveState(text);
            var back = LifeWorld.LoadState(Town("life.illness{ id = 'chill', spread = .1 }"), new StringReader(text.ToString()));
            Days(w, 9);
            Days(back, 9);
            string State(LifeWorld x)
            {
                var s = new StringWriter();
                x.SaveState(s);
                return s.ToString();
            }
            Assert.That(State(back), Is.EqualTo(State(w)));
        }

        [Test]
        public void ATradeComeToSomeoneWithOneOfTheirOwnIsKeptAsItIsLived()
        {
            const string more = @"
life.person{ id = 'zhou2', name = '老周二', code = 'people/z2', home = 'hx', work = 'square', age = 40, sex = 'm', money = 20 }
life.trade{ who = 'zhou2', sells = { 'egg' }, keep = { egg = 20 } }
life.trade{ who = 'lin', sells = { 'egg' }, keep = { egg = 10 } }";
            var w = World(more);
            Days(w, 1);
            object Hand(string id) => typeof(LifeWorld).GetMethod("Find", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(w, new object[] { id });
            void Do(string what, params object[] with) => typeof(LifeWorld).GetMethods(BindingFlags.NonPublic | BindingFlags.Instance).Single(m => m.Name == what && m.GetParameters().Select(p => p.ParameterType).SequenceEqual(with.Select(x => x.GetType()))).Invoke(w, with);
            // What they have put up of their own stands in their own row; the other's comes before it in the town's.
            Do("Offer", Hand("lin"), "bread", true);
            Do("PassShop", Hand("zhou2"), Hand("lin"), w.Town.Place("square"), w.Now);
            var text = new StringWriter();
            w.SaveState(text);
            var again = new StringWriter();
            LifeWorld.LoadState(Town(more), new StringReader(text.ToString())).SaveState(again);
            Assert.That(again.ToString(), Is.EqualTo(text.ToString()));
        }

        [Test]
        public void ABakerWithoutACoinIsTrustedWithFlourAndBakesOn()
        {
            var w = World();
            Days(w, 1);
            var baker = Who(w, "zhou");
            baker.Money = 0;
            baker.Stock.Clear();
            bool trusted = false;
            double baked = 0;
            for (int i = 0; i < 12; ++i)
            {
                Days(w, .5);
                trusted |= baker.OwesShip > 0;
                baked = Math.Max(baked, baker.Stock.TryGetValue("bread", out double n) ? n : 0);
            }
            Assert.That(trusted, "flour on credit from the ship");
            Assert.That(baked, Is.GreaterThan(5));
            Assert.That(baker.OwesShip, Is.LessThanOrEqualTo(80));
        }

        [Test]
        public void AStallGoesToSomeoneElseWhenItsSellerGrowsOldAndTheyWorkIt()
        {
            var w = World(@"
life.place{ id = 'market', name = '市场', kind = 'market', at = {5, -20, 7} }
life.goods{ id = 'veg', name = '菜', price = 1, food = true }
life.place{ id = 'hc', name = '菜婆家', kind = 'home', at = {-45, 25, 10}, inside = true }
life.person{ id = 'cai', name = '菜婆', code = 'people/cai', home = 'hc', work = 'market', age = 69, sex = 'f', money = 8 }
life.habit('cai', { { from = 7, at = 'work', doing = 'work' }, { from = 14, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
life.make{ who = 'cai', makes = 'veg', per_hour = 1.5 }
life.trade{ who = 'cai', sells = { 'veg' }, keep = { veg = 20 } }");
            w.LiveYears(w.YearsOn(4));
            var trade = w.Town.Trades.Single(x => x.Sells.Contains("veg"));
            Assert.That(trade.Who, Is.Not.EqualTo("cai"));
            var now = Who(w, trade.Who);
            Assert.That(now.Person.Habit.Any(h => h.Doing == "work"), "they keep a seller's day, not an old woman's");
            Assert.That(now.Knows["veg"].Skill, Is.GreaterThan(.2), "and learn it by doing");
            Assert.That(w.Town.Place("market").Keeper, Is.Empty, "a stall, not the market itself");
        }

        [Test]
        public void NobodyMarriesAStrangerNorAtOnce()
        {
            const string two = @"
life.place{ id = 'hq', name = '钱家', kind = 'home', at = {-45, 35, 10}, inside = true }
life.place{ id = 'hm', name = '梅家', kind = 'home', at = {-300, 350, 10}, inside = true }
life.person{ id = 'qian', name = '钱生', code = 'people/qian', home = 'hq', age = 24, sex = 'm', money = 40 }
life.person{ id = 'rong', name = '阿蓉', code = 'people/rong', home = 'hm', age = 22, sex = 'f', money = 40 }
life.habit('qian', { { from = 6, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
life.habit('rong', { { from = 6, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
";
            int soon = 0, wed = 0;
            for (ulong seed = 1; seed <= 6; ++seed)
            {
                var strangers = World(two, seed);
                strangers.Advance(40 * LifeWorld.Day);
                Assert.That(strangers.Chronicle.Any(x => x.Text.Contains("钱生和阿蓉定了亲")), Is.False, "never met");
                var known = World(two + "life.bond('qian', 'rong', .6, '一块儿长大')", seed);
                known.Advance(4 * LifeWorld.Day);
                soon += Who(known, "qian").Spouse == "rong" ? 1 : 0;
                known.Advance(120 * LifeWorld.Day);
                wed += known.Chronicle.Any(x => x.Text.Contains("钱生和阿蓉定了亲")) ? 1 : 0;
            }
            Assert.That(soon, Is.LessThanOrEqualTo(1));
            Assert.That(wed, Is.GreaterThanOrEqualTo(4));
        }

        [Test]
        public void TheTownReadAgainLeavesTheDaysTheWorldGaveItsChildren()
        {
            // (As opening a saved scene does: the state is read, then the town's code taken once more.)
            const string family = @"
life.person{ id = 'bao', name = '阿宝', code = 'people/bao', home = 'h2', age = 7, sex = 'm', parents = { 'hai', 'wife' } }
life.person{ id = 'ying', name = '小樱', code = 'people/ying', home = 'h2', age = 1, sex = 'f', parents = { 'hai', 'wife' } }
life.person{ id = 'gu', name = '姑姑', code = 'people/gu', home = 'h2', age = 30, sex = 'f' }";
            var w = World(family);
            foreach (double years in new[] { 0, 2.5, 8 })
            {
                if (years > 0)
                    w.LiveYears(w.YearsOn(years));
                var days = w.People.ToDictionary(p => p.Person.Id, p => string.Join(" ", p.Person.Habit.Select(h => h.From + h.At + h.Doing)));
                Assert.That(days["bao"], Is.Not.Empty);
                Assert.That(days["gu"], Is.Not.Empty);
                w.TakeTown(Town(family));
                foreach (var p in w.People)
                    Assert.That(string.Join(" ", p.Person.Habit.Select(h => h.From + h.At + h.Doing)), Is.EqualTo(days[p.Person.Id]), p.Person.Id + " after " + years);
                Days(w, 2);
            }
        }

        [Test]
        public void WhoHasLongStoppedWorkingKeepsTheDayTheyHad()
        {
            var w = World(@"
life.place{ id = 'hz', name = '张伯家', kind = 'home', at = {-45, 35, 10}, inside = true }
life.person{ id = 'zhang', name = '张伯', code = 'people/zhang', home = 'hz', age = 72, sex = 'm', money = 90 }
life.habit('zhang', { { from = 8, at = 'square', doing = 'rest' }, { from = 18, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })");
            var zhang = Who(w, "zhang");
            for (int day = 0; day < 40 && !zhang.Retired; ++day)
                w.Advance(w.Now + LifeWorld.Day);
            Assert.That(zhang.Retired);
            Assert.That(zhang.Person.Habit[0].At, Is.EqualTo("square"));
            Assert.That(w.Chronicle.Any(x => x.Who == "zhang" && x.Text.Contains("歇了下来")), Is.False);
        }

        [Test]
        public void WhoeverStarvesAtTheirDeskGoesToTheBoats()
        {
            var w = World(@"
life.kind{ id = 'fisher', name = '渔民', who = '渔民', ages = { 25, 30 }, sex = 'm' }
life.make{ kind = 'fisher', makes = 'fish', per_hour = 1 }
life.place{ id = 'hf', name = '渔家', kind = 'home', at = {-45, 25, 10}, inside = true }
life.person{ id = 'f1', name = '阿福', kind = 'fisher', home = 'hf', work = 'quay', money = 100 }
life.habit('f1', { { from = 6, at = 'work', doing = 'work' }, { from = 14, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
life.place{ id = 'hq', name = '钱家', kind = 'home', at = {-45, 35, 10}, inside = true }
life.place{ id = 'office', name = '港务所', kind = 'office', at = {15, -20, 7}, keeper = 'qian' }
life.person{ id = 'qian', name = '钱先生', code = 'people/qian', home = 'hq', work = 'office', age = 30, sex = 'm', money = 0 }
life.habit('qian', { { from = 8, at = 'work', doing = 'work' }, { from = 16, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })");
            var clerk = Who(w, "qian");
            w.TakeWish("qian", 0, "none", "");
            for (int day = 0; day < 60 && clerk.Person.Work == "office"; ++day)
            {
                w.Advance(Math.Floor(w.Now / LifeWorld.Day) * LifeWorld.Day + LifeWorld.Day + LifeWorld.Hour);
                Assert.That(clerk.Person.Work, Is.EqualTo("office"));
                clerk.Money = 0;
                clerk.Fasted = 50;
                clerk.Health = .9;
                w.Advance(w.Now + 2 * LifeWorld.Hour);
            }
            Assert.That((clerk.Person.Work, clerk.Person.Kind), Is.EqualTo(("quay", "fisher")));
            Assert.That(clerk.Knows["fish"].Skill, Is.InRange(.2, .5), "a beginner at it");
            Assert.That(w.Town.Place("office").Keeper, Is.Empty);
            Assert.That(w.Chronicle.Any(x => x.Who == "qian" && x.Text.Contains("改去码头讨生活")));
        }

        [Test]
        public void ATabNobodyWillPayIsStruckOutInTheEnd()
        {
            var w = World("life.owes('hai', 'zhou', 20, '面包账')");
            Who(w, "hai").Money = 0;
            w.LiveYears(w.YearsOn(2.5));
            Assert.That(w.Debts.Where(d => d.Debtor == "hai" && d.Creditor == "zhou").Sum(d => d.Amount), Is.LessThan(20));
        }

        [Test]
        public void SmallNewsOfLastYearIsForgottenAndGreatNewsIsNot()
        {
            var w = World();
            var hai = Who(w, "hai");
            LifeHeard Hears(double weight, string goods = "")
            {
                var heard = new LifeHeard { News = new LifeNews { Kind = "happen", Text = "听来的", Goods = goods, Weight = weight, Time = w.Now }, Time = w.Now };
                hai.Heard.Add(heard);
                return heard;
            }
            LifeHeard small = Hears(.35), great = Hears(.95), of = Hears(.35, "bread");
            // A year here is eight days, and news is still told for fifteen: kept so long.
            w.LiveYears(w.YearsOn(1.5));
            Assert.That(hai.Heard, Does.Contain(small));
            w.LiveYears(w.YearsOn(1));
            Assert.That(hai.Heard, Does.Not.Contain(small));
            Assert.That(hai.Heard, Does.Contain(great));
            Assert.That(hai.Heard, Does.Contain(of), "what is said of something made here is how one knows of it");
        }

        [Test]
        public void TheGodsHandsSeeAndTurnLives()
        {
            var w = World();
            var hands = new LifeHands(() => w) { SetRules = rules => w.TakeRules(rules) };
            JObject Ran(string code)
            {
                var (ok, error, receipt) = hands.Run(code);
                Assert.That(ok, Is.True, error);
                return receipt;
            }
            Assert.That((string)Ran("print(world.now().year, world.now().ages.child)")["printed"], Is.EqualTo("1\t1"));
            Assert.That((string)Ran("local p = world.person('阿梅') print(p.stage, p.children[1], p.sex)")["printed"], Is.EqualTo("adult\tdou\twoman"));
            Assert.That((string)Ran("print(#world.people{ stage = 'child' })")["printed"], Is.EqualTo("1"));
            Assert.That((string)Ran("print(world.illness{ id = 'plague', spread = .2 }.spread)")["printed"], Is.EqualTo("0.2"));
            Assert.That(w.Illness("plague").Spread, Is.EqualTo(.2));
            Ran("world.happen{ kind = 'sick', who = '阿梅', illness = 'flux' }");
            Days(w, .8);
            Assert.That(w.IllWith("mei"), Is.EqualTo("flux"));
            double before = w.Now;
            Ran("world.time{ years = 1 }");
            Assert.That(w.Now, Is.GreaterThan(before + 7 * LifeWorld.Day));
            Assert.That((string)Ran("print(world.lives(1))")["printed"], Does.Contain("生了"));
            Assert.That(hands.Run("world.time{ years = 900 }").Ok, Is.False);
            hands.YearsAsk = _ => "ask first";
            Assert.That(hands.Run("world.time{ years = 1 }").Error, Does.Contain("ask first"));
            Assert.That(hands.Run("world.time{ years = 1, agreed = true }").Ok, Is.True);
        }

        [Test]
        public void ThePlayerFallsIllButDoesNotDieOfIt()
        {
            var w = World();
            w.PlayerDo("dwell", "square", "");
            for (int i = 0; i < 6; ++i)
            {
                Days(w, 1);
                if (w.Aging)
                    w.Player.Health = Math.Min(w.Player.Health, .01);
            }
            Assert.That(w.Player.Health, Is.GreaterThan(0));
        }
    }
}
