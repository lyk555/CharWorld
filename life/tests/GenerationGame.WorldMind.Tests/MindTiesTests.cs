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
    /// <summary>The calendar and the ties agreed in talks: marriage, hire, apprenticeship, handing over a shop (Docs/SocialSim_Architecture_20261204.md 31).</summary>
    public class MindTiesTests
    {
        // The baker keeps the bakery; the innkeeper and his daughter share a home; the lad lives alone. A week of seven, the seventh to rest.
        const string Town = @"
life.calendar{ week = 7, rest = 7 }
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'bakery', name = '面包铺', kind = 'bakery', at = {20, 0, 10}, open = {6, 18}, keeper = 'zhou' }
life.place{ id = 'church', name = '教堂', kind = 'church', at = {-20, 0, 10} }
for i = 1, 3 do life.place{ id = 'h' .. i, kind = 'home', at = {-40 - 10 * i, 10, 15}, inside = true } end
life.person{ id = 'zhou', name = '老周', code = 'people/zhou', home = 'h1', work = 'bakery', money = 50 }
life.habit('zhou', { { from = 6, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'wang', name = '王掌柜', code = 'people/wang', home = 'h2', money = 20 }
life.habit('wang', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'lan', name = '阿兰', code = 'people/lan', home = 'h2', money = 10 }
life.habit('lan', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'shi', name = '小石', code = 'people/shi', home = 'h3', money = 3 }
life.habit('shi', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.bond('wang', 'lan', .8, '父女')
life.bond('shi', 'zhou', .3, '常见')
life.bond('shi', 'lan', .4, '常见')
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

        static LifeWorld World(string code = Town)
        {
            var town = LifeCode.Evaluate(code, out string error);
            Assert.That(error, Is.Empty);
            return new LifeWorld(town, 1, 4 * LifeWorld.Hour);
        }

        static string Turn(string say, string act = "none", string what = "", double amount = 0, bool end = false) =>
            "{\"think\":\"\",\"say\":\"" + say + "\",\"anger\":0.1,\"act\":{\"kind\":\"" + act + "\",\"what\":\"" + what + "\",\"amount\":" + amount + ",\"days\":0},\"end\":" + (end ? "true" : "false") + "}";

        static string Seeks(string to) => "{\"self\":\"\",\"talks\":[{\"who\":\"" + to + "\",\"about\":\"有件事要说定\",\"alone\":false}],\"day\":[]}";

        const string Calm = "{\"think\":\"嗯\",\"act\":\"none\"}";

        static string Talks(LifeWorld w) => string.Join("\n", w.Talks.Where(t => t.Kind == "talk").Select(t => "day " + LifeWorld.DayOf(t.Time) + " " + LifeLog.Clock(t.Time) + " " + LifeLog.Describe(t, w) + " | " + string.Join(" / ", t.Lines.Select(l => l.Who + ":" + l.Text)) + " | " + t.Outcome));

        [Test]
        public async Task AHireAgreedInATalkPutsTheHandToWorkAndTheEmployerPays()
        {
            var world = World();
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind == "night" ? (ask.Who == "shi" && ask.Day == 1 ? Seeks("zhou") : Quiet)
                    : ask.Kind == "talk" ? (ask.Who == "shi" ? (ask.Turn == 0 ? Turn("周叔，铺子里缺人手吗？") : Turn("我干！", "accept", end: true)) : Turn("缺，一天三文，你来不来？", "propose", "hire", 3))
                    : Calm,
            };
            var minds = new MindTown(world, model);
            await minds.LiveAsync(LifeWorld.Day + 20 * LifeWorld.Hour);
            var talk = world.Talks.Single(t => t.Kind == "talk" && t.A == "shi");
            Assert.That(talk.Agreements, Is.EqualTo(new[] { "老周雇了小石（一天 3 文）" }));
            Assert.That(LifeLog.Describe(talk, world), Does.Contain("；老周雇了小石（一天 3 文）"));
            Assert.That(world.EmployerOf("shi"), Is.EqualTo("zhou"));
            Assert.That(world.Town.Person("shi").Work, Is.EqualTo("bakery"));
            Assert.That(world.HandsOf("zhou"), Is.EqualTo(new[] { "shi" }));
            // A day at the bakery: his wage out of the baker's purse (the baker earning his own as he works).
            var day = new[] { new LifeHabitStep { From = 7, At = "work", Doing = "work" }, new LifeHabitStep { From = 17, At = "home", Doing = "rest" }, new LifeHabitStep { From = 22, At = "home", Doing = "sleep" } };
            world.SetDay("shi", 2, day, out _);
            world.SetDay("zhou", 2, day, out _);
            double before = world.StateOf("shi").Money, boss = world.StateOf("zhou").Money;
            await minds.LiveAsync(2 * LifeWorld.Day + 18 * LifeWorld.Hour);
            double earned = world.StateOf("shi").Money - before;
            Assert.That(earned, Is.InRange(2.5, 4.5), "three a day, said by the day, paid by the hour of work");
            Assert.That(world.StateOf("zhou").Money, Is.LessThan(boss - earned + .6 * 12 + 1e-6), "out of the baker's purse");
            // The minds are told.
            Assert.That(model.Asked.Last(a => a.Kind == "night" && a.Who == "shi").User, Does.Contain("眼下：在老周手下干活，一天 3 文"));
            Assert.That(model.Asked.Last(a => a.Kind == "night" && a.Who == "zhou").User, Does.Contain("手下有 小石"));
            Assert.That(model.Asked.First(a => a.Kind == "talk").System, Does.Contain("propose").And.Contain("hire"));
        }

        [Test]
        public async Task OfferingToWorkOffADebtMakesTheShopkeeperTheEmployerAndTheHoursPayItOff()
        {
            // The lad owes the baker and offers to work it off: he asks, the baker has the shop.
            var world = World(Town + "life.owes('shi', 'zhou', 6, '赊的面包')\n");
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind == "night" ? (ask.Who == "shi" && ask.Day == 1 ? Seeks("zhou") : Quiet)
                    : ask.Kind == "talk" ? (ask.Who == "shi" ? (ask.Turn == 0 ? Turn("周叔，那六文我给你干活抵了吧。", "propose", "hire", 0) : Turn("说定了。", end: true)) : Turn("成。", "accept"))
                    : Calm,
            };
            var minds = new MindTown(world, model);
            await minds.LiveAsync(LifeWorld.Day + 20 * LifeWorld.Hour);
            Assert.That(world.EmployerOf("shi"), Is.EqualTo("zhou"), "the one with the shop takes him on");
            Assert.That(world.Talks.Single(t => t.Kind == "talk").Agreements, Is.EqualTo(new[] { "老周雇了小石（一天 0 文）" }));
            var day = new[] { new LifeHabitStep { From = 7, At = "work", Doing = "work" }, new LifeHabitStep { From = 17, At = "home", Doing = "rest" }, new LifeHabitStep { From = 22, At = "home", Doing = "sleep" } };
            world.SetDay("shi", 2, day, out _);
            double boss = world.StateOf("zhou").Money;
            await minds.LiveAsync(2 * LifeWorld.Day + 18 * LifeWorld.Hour);
            Assert.That(world.Debts.Where(d => d.Debtor == "shi").Sum(d => d.Amount), Is.Zero, "ten hours at the ordinary rate work off six coins");
            Assert.That(world.StateOf("zhou").Money, Is.GreaterThanOrEqualTo(boss - 1e-6), "no wage named: nothing out of the purse beyond the debt");
        }

        [Test]
        public async Task WithoutAShopOrASiteNobodyIsTakenOn()
        {
            // The innkeeper keeps no shop in this town: going out together is not a hire.
            var world = World();
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind == "night" ? (ask.Who == "wang" && ask.Day == 1 ? Seeks("shi") : Quiet)
                    : ask.Kind == "talk" ? (ask.Who == "wang" ? (ask.Turn == 0 ? Turn("明天搭个伴？", "propose", "hire", 0) : Turn("好。", end: true)) : Turn("成。", "accept"))
                    : Calm,
            };
            await new MindTown(world, model).LiveAsync(LifeWorld.Day + 20 * LifeWorld.Hour);
            Assert.That(world.EmployerOf("shi"), Is.Empty);
            Assert.That(world.EmployerOf("wang"), Is.Empty);
            Assert.That(world.Talks.Single(t => t.Kind == "talk").Agreements, Is.Empty);
        }

        [Test]
        public async Task QuittingPutsThingsBack()
        {
            var world = World();
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind == "night" ? (ask.Who == "shi" && (ask.Day == 1 || ask.Day == 2) ? Seeks("zhou") : Quiet)
                    : ask.Kind == "talk" ? (LifeWorld.DayOf(ask.Talk.Time) == 1
                        ? (ask.Who == "shi" ? (ask.Turn == 0 ? Turn("周叔，缺人手吗？") : Turn("成。", "accept", end: true)) : Turn("一天三文。", "propose", "hire", 3))
                        : (ask.Who == "shi" ? Turn("周叔，我不干了。", "quit") : Turn("随你。", end: true)))
                    : Calm,
            };
            await new MindTown(world, model).LiveAsync(2 * LifeWorld.Day + 20 * LifeWorld.Hour);
            Assert.That(world.Talks.Count(t => t.Kind == "talk" && t.A == "shi"), Is.EqualTo(2), Talks(world));
            Assert.That(world.EmployerOf("shi"), Is.Empty);
            Assert.That(world.Town.Person("shi").Work, Is.Empty, "back to no work");
            Assert.That(world.Talks.Last(t => t.Kind == "talk").Agreements, Is.EqualTo(new[] { "小石不在老周那儿干了" }));
        }

        [Test]
        public async Task AMarriageMovesTheSmallerHouseholdAndTheFamilyHearsOfIt()
        {
            var world = World();
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind == "night" ? (ask.Who == "shi" && ask.Day == 1 ? Seeks("lan") : Quiet)
                    : ask.Kind == "talk" ? (ask.Who == "shi" ? (ask.Turn == 0 ? Turn("阿兰，你愿意跟我过吗？", "propose", "marry") : Turn("那就说定了。", end: true)) : Turn("我愿意。", "accept"))
                    : Calm,
            };
            var minds = new MindTown(world, model);
            await minds.LiveAsync(2 * LifeWorld.Day + 4 * LifeWorld.Hour);
            Assert.That(world.SpouseOf("shi"), Is.EqualTo("lan"));
            Assert.That(world.SpouseOf("lan"), Is.EqualTo("shi"));
            Assert.That(world.Town.Person("shi").Home, Is.EqualTo("h2"), "the lad alone moves in with the innkeeper and his daughter");
            Assert.That(world.StateOf("shi").Bonds["lan"].Why, Is.EqualTo("两口子"));
            var react = model.Asked.Single(a => a.Kind == "react" && a.Who == "wang");
            Assert.That(react.User, Does.Contain("刚才：小石和阿兰定了亲，小石搬到阿兰家去了。"));
            Assert.That(model.Asked.Last(a => a.Kind == "night" && a.Who == "lan").User, Does.Contain("和小石是两口子"));
        }

        [Test]
        public async Task FamilyDoNotMarry()
        {
            var world = World();
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind == "night" ? (ask.Who == "wang" && ask.Day == 1 ? Seeks("lan") : Quiet)
                    : ask.Kind == "talk" ? (ask.Who == "wang" ? (ask.Turn == 0 ? Turn("……", "propose", "marry") : Turn("嗯", end: true)) : Turn("嗯", "accept"))
                    : Calm,
            };
            await new MindTown(world, model).LiveAsync(LifeWorld.Day + 20 * LifeWorld.Hour);
            Assert.That(world.SpouseOf("wang"), Is.Empty);
            Assert.That(world.Talks.Single(t => t.Kind == "talk").Agreements, Is.Empty);
        }

        [Test]
        public async Task AShopGoesToAnApprenticeOnlyOnceHeHasFinished()
        {
            var world = World();
            // Four days the lad seeks the baker: taken on; offered the shop too soon; finished; handed the shop.
            string[] offers = { "apprentice", "handover", "graduate", "handover" };
            int said = 0;
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind == "night" ? (ask.Who == "shi" && ask.Day >= 1 && ask.Day <= 6 && said < offers.Length ? Seeks("zhou") : Quiet)
                    : ask.Kind == "talk" ? (ask.Who == "shi" ? (ask.Turn == 0 ? Turn("周叔……") : Turn("好。", "accept", end: true))
                        : Turn("这么着吧。", "propose", offers[Math.Min(offers.Length - 1, said++)]))
                    : Calm,
            };
            var minds = new MindTown(world, model);
            while (said < 2 && world.Now < 6 * LifeWorld.Day)
                await minds.LiveAsync(world.Now + 2 * LifeWorld.Hour);
            Assert.That(world.MasterOf("shi"), Is.EqualTo("zhou"), Talks(world));
            Assert.That(world.Town.Place("bakery").Keeper, Is.EqualTo("zhou"), "not finished: the shop stays");
            while (said < 4 && world.Now < 9 * LifeWorld.Day)
                await minds.LiveAsync(world.Now + 2 * LifeWorld.Hour);
            await minds.LiveAsync(world.Now + LifeWorld.Hour);
            Assert.That(world.StateOf("shi").Graduated, Is.True, Talks(world));
            Assert.That(world.Town.Place("bakery").Keeper, Is.EqualTo("shi"), "finished: handed over");
            Assert.That(world.Talks.Last(t => t.Kind == "talk").Agreements, Is.EqualTo(new[] { "老周把面包铺交给了小石" }));
        }

        [Test]
        public void OnTheDayOfRestNobodyWorksButWhoFeedsPeopleAndTheyGoToChurch()
        {
            var world = World();
            Assert.That(world.DayName(0), Is.EqualTo("礼拜一"));
            Assert.That(world.DayName(6), Is.EqualTo("礼拜日"));
            Assert.That(world.RestDay(6), Is.True);
            Assert.That(world.RestDay(5), Is.False);
            world.Advance(6 * LifeWorld.Day + 9.6 * LifeWorld.Hour);
            Assert.That(world.StateOf("lan").Place, Is.EqualTo("church"));
            Assert.That(world.StateOf("lan").Doing, Is.EqualTo("pray"));
            Assert.That(world.StateOf("zhou").Place, Is.EqualTo("bakery"), "the bakery feeds people: open");
            world.Advance(6 * LifeWorld.Day + 13 * LifeWorld.Hour);
            Assert.That(world.StateOf("lan").Place, Is.EqualTo("h2"), "home after the service");
            Assert.That(world.DayPlan("lan", 6).Any(s => s.At == "church"), Is.True);
            Assert.That(world.DayPlan("lan", 5).Any(s => s.At == "church"), Is.False);
        }
    }
}
