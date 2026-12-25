using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>
    /// Words that do things (Docs/PlayerInWorld_Plan_20261210.md 7, P3; LifePlayerTalk): what the one the player talks to heard them do
    /// (the model's answer: LifeSaid.Acts) is done as far as it can be: coins handed over, a hire proposed and taken, a loan offered and
    /// accepted in the next words; what falls due is asked for when they meet; without a model, the menu's plain dealings by rules.
    /// </summary>
    public class LifePlayerTalkTests
    {
        const string Town = LifeCarryTests.Town + @"
life.place{ id = 'tavern', name = '酒馆', kind = 'tavern', at = {30, 15, 10}, open = {11, 24}, keeper = 'wang' }
life.place{ id = 'h4', name = '家4', kind = 'home', at = {-90, 10, 15}, inside = true }
life.person{ id = 'wang', name = '王掌柜', code = 'people/wang', home = 'h4', work = 'tavern', money = 50, nature = { diligent = .9 } }
life.habit('wang', { { from = 6, at = 'home', doing = 'rest' }, { from = 11, at = 'work', doing = 'work' }, { from = 23.5, at = 'home', doing = 'sleep' } })
";

        static LifeWorld World()
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            return new LifeWorld(town, 1, 4 * LifeWorld.Hour);
        }

        static double At(int day, double hour) => (day - 1) * LifeWorld.Day + hour * LifeWorld.Hour;

        // The player says this to them, and they answer so (as a model's reply would be).
        static LifeTalk Say(LifeWorld world, string id, string words, string reply)
        {
            var ask = world.SayAsk(id, words);
            Assert.That(ask, Is.Not.Null);
            world.PlayerListens(id);
            return world.PlayerSays(id, words, LifeSaid.Read(reply), ask);
        }

        static LifeWorld AtTheBakery()
        {
            var world = World();
            world.PlayerAt("bakery", At(1, 7));
            world.Advance(At(1, 7.1));
            return world;
        }

        [Test]
        public void TheAskSaysWhatCanBeDoneInWords()
        {
            var world = AtTheBakery();
            var ask = world.SayAsk("zhou", "你这儿缺人手吗？");
            Assert.That(ask.System, Does.Contain("话里能成事").And.Contain("\"player\"").And.Contain("\"agreed\"").And.Contain("tab").And.Contain("你开着面包铺"));
            Assert.That(ask.System, Does.Not.Contain("不会当场跟他走"));
            var said = LifeSaid.Read("{\"say\": \"行。\", \"player\": [{\"act\": \"pay\", \"amount\": 2}], \"me\": [{\"act\": \"give\", \"what\": \"面包\", \"amount\": 2, \"tab\": true}, {\"act\": \"dance\"}], " +
                "\"agreed\": [{\"what\": \"hire\", \"who\": \"he\", \"amount\": 4}], \"offer\": {\"what\": \"lend\", \"who\": \"me\", \"amount\": 5, \"days\": 3}}");
            Assert.That(said.Acts.Select(a => (a.Who, a.Kind, a.What, a.Amount)), Is.EqualTo(new[] { (LifeWorld.PlayerId, "pay", "", 2.0), ("", "credit", "面包", 2.0), (LifeWorld.PlayerId, "agree", "hire", 4.0), ("", "offer", "lend", 5.0) }), "an unknown act is left out");
            var back = LifeSaid.Read(said.ToJson());
            Assert.That(back.Acts.Select(a => (a.Who, a.Kind, a.What, a.Amount)), Is.EqualTo(said.Acts.Select(a => (a.Who, a.Kind, a.What, a.Amount))), "kept with the deed as it was");
        }

        [Test]
        public void CoinsHandedOverInTheirWordsChangeHands()
        {
            var world = AtTheBakery();
            double zhou = world.StateOf("zhou").Money;
            var talk = Say(world, "zhou", "这三文你先拿着。", "{\"say\": \"那我就收下了。\", \"feel\": 1, \"player\": [{\"act\": \"pay\", \"amount\": 3}], \"me\": []}");
            Assert.That(world.Player.Money, Is.EqualTo(27).Within(1e-9));
            Assert.That(world.StateOf("zhou").Money, Is.EqualTo(zhou + 3).Within(1e-9));
            Assert.That(talk.Agreements, Does.Contain("外乡人给了老周 3 文"));
            Assert.That(talk.Notable, Is.True);
            // More than they have: as far as it goes; nothing left, nothing given.
            Say(world, "zhou", "再给你一百文。", "{\"say\": \"你哪来这么多？\", \"player\": [{\"act\": \"pay\", \"amount\": 100}], \"me\": []}");
            Assert.That(world.Player.Money, Is.EqualTo(0).Within(1e-9));
            var none = Say(world, "zhou", "再给你五文。", "{\"say\": \"算了吧。\", \"player\": [{\"act\": \"pay\", \"amount\": 5}], \"me\": []}");
            Assert.That(none.Problems.Single(), Does.Contain("没给成"));
            Assert.That(world.PlayerDay(0).Any(n => n.Text.Contains("我给了老周 3 文")), Is.True, string.Join("\n", world.PlayerDay(0).Select(n => n.Text)));
            // Bread given on the tab: the player has it and owes what it is worth.
            double price = world.PriceOf("zhou", "bread");
            var tab = Say(world, "zhou", "先赊我两个面包吧。", "{\"say\": \"拿去，记你账上。\", \"player\": [], \"me\": [{\"act\": \"give\", \"what\": \"面包\", \"amount\": 2, \"tab\": true}]}");
            Assert.That(world.Player.Stock["bread"], Is.EqualTo(2));
            Assert.That(world.Debts.Single(d => d.Debtor == LifeWorld.PlayerId && d.Creditor == "zhou").Amount, Is.EqualTo(System.Math.Round(price * 2 * 10) / 10).Within(1e-9));
            Assert.That(tab.Agreements.Single(), Does.StartWith("老周赊给外乡人2 个面包"));
        }

        [Test]
        public void AHireProposedAndTakenMakesThemAHandPaidByTheKeeper()
        {
            var world = AtTheBakery();
            var talk = Say(world, "zhou", "你这儿缺人手吗？我什么活都能干，一天给四文就行。",
                "{\"say\": \"那你明天一早来揉面吧。\", \"feel\": 1, \"player\": [], \"me\": [], \"agreed\": [{\"what\": \"hire\", \"who\": \"he\", \"amount\": 4}]}");
            Assert.That(talk.Agreements.Single(), Does.Contain("老周雇了外乡人"), string.Join("；", talk.Agreements.Concat(talk.Problems)));
            Assert.That(world.Player.Employer, Is.EqualTo("zhou"));
            Assert.That(world.Player.Person.Work, Is.EqualTo("bakery"));
            Assert.That(world.Player.Person.Wage * LifeWorld.WorkingHours, Is.EqualTo(4).Within(1e-9));
            // The next morning: at work, paid by the hour out of the baker's purse.
            world.PlayerAt("quay", At(1, 12));
            world.PlayerAt("bakery", At(2, 7.9));
            world.PlayerDo(LifeWorld.WorkDeed, "", "job", At(2, 8));
            world.Advance(At(2, 8.5));
            Assert.That(world.PlayerResting, Is.True, "working");
            double money = world.Player.Money, his = world.StateOf("zhou").Money;
            world.Advance(At(2, 12));
            Assert.That(world.Player.Money - money, Is.EqualTo(4.0 / 8 * 3.5).Within(.3), "three and a half hours at four a day");
            Assert.That(world.StateOf("zhou").Money, Is.LessThan(his + 20), "out of his purse");
            world.Advance(At(2, 21));
            Assert.That(world.PlayerResting, Is.False);
            Assert.That(world.PlayerWoke, Is.EqualTo("收工了"));
        }

        [Test]
        public void AnOfferIsTakenUpInTheNextWords()
        {
            var world = AtTheBakery();
            Say(world, "zhou", "这两天手头紧，饭都吃不上。", "{\"say\": \"我先借你十文，五天里还我。\", \"player\": [], \"me\": [], \"agreed\": [], \"offer\": {\"what\": \"lend\", \"who\": \"me\", \"amount\": 10, \"days\": 5}}");
            Assert.That(world.PlayerOffer?.What, Is.EqualTo("lend"));
            Assert.That(world.OfferSaid(world.PlayerOffer), Is.EqualTo("老周借给我 10 文，5 天还"));
            Assert.That(world.SayAsk("zhou", "好").System, Does.Contain("你先前向他提过：借给他 10 文，5 天还"));
            var talk = Say(world, "zhou", "那太谢谢你了，五天里一定还。", "{\"say\": \"拿着吧。\", \"player\": [], \"me\": [], \"agreed\": [{\"what\": \"lend\", \"who\": \"me\", \"amount\": 10, \"days\": 5}]}");
            // The same said agreed once more a moment later is the same loan.
            Say(world, "zhou", "真是谢谢。", "{\"say\": \"客气啥。\", \"agreed\": [{\"what\": \"lend\", \"who\": \"me\", \"amount\": 10, \"days\": 5}]}");
            Assert.That(world.Player.Money, Is.EqualTo(40).Within(1e-9));
            var debt = world.Debts.Single(d => d.Debtor == LifeWorld.PlayerId && d.Creditor == "zhou");
            Assert.That(debt.Amount, Is.EqualTo(10));
            Assert.That(debt.Promised, Is.EqualTo(talk.Time + 5 * LifeWorld.Day).Within(1));
            Assert.That(world.PlayerOffer, Is.Null);
        }

        [Test]
        public void WhatFallsDueIsAskedForWhenTheyMeet()
        {
            var world = AtTheBakery();
            // A promise to do something by tomorrow, and a promise to pay three coins in a day.
            Say(world, "zhou", "明天我帮你把面粉扛来，再给你三文。",
                "{\"say\": \"好，说定了。\", \"player\": [{\"act\": \"promise\", \"what\": \"帮老周把面粉扛来\", \"amount\": 0, \"days\": 1}, {\"act\": \"promise\", \"what\": \"还钱\", \"amount\": 3, \"days\": 1}], \"me\": []}");
            Assert.That(world.StateOf("zhou").Plans.Any(p => p.Kind == "promised" && p.Who == LifeWorld.PlayerId), Is.True);
            Assert.That(world.Debts.Single(d => d.Debtor == LifeWorld.PlayerId).Amount, Is.EqualTo(3));
            world.PlayerAt("quay", At(1, 9));
            // The next day, at the bakery when it is due: he asks.
            world.PlayerAt("bakery", At(2, 8));
            world.Advance(At(2, 12));
            var asked = world.Talks.Where(t => t.A == "zhou" && t.B == LifeWorld.PlayerId && t.Time > At(2, 8)).Select(t => t.Kind).ToList();
            Assert.That(asked, Does.Contain("remind").And.Contain("collect"), string.Join("\n", world.Talks.Where(t => t.Time > At(2, 8) && (t.A == LifeWorld.PlayerId || t.B == LifeWorld.PlayerId)).Select(t => $"{LifeLog.Clock(t.Time)} {t.Kind} {t.Outcome} {t.A} {t.B}")));
            Assert.That(world.Player.Money, Is.EqualTo(29), "asked, not paid: that is the player's (a coin for the day's living)");
            Assert.That(world.PlayerDay(1).Any(n => n.Text.StartsWith("老周问我答应的事")), Is.True);
        }

        [Test]
        public void WithoutAModelTheMenuBorrowsAndAsksForWork()
        {
            var world = AtTheBakery();
            var menu = world.PlayerChoices("zhou");
            Assert.That(menu.Select(c => c.Kind), Does.Contain("borrow").And.Contain("askwork"));
            var lent = world.PlayerDo("borrow", "zhou");
            Assert.That(lent.Outcome, Is.EqualTo("ok"), lent.Outcome);
            Assert.That(world.Debts.Single(d => d.Debtor == LifeWorld.PlayerId).Amount, Is.GreaterThan(0));
            var hired = world.PlayerDo("askwork", "zhou");
            Assert.That(hired.Outcome, Is.EqualTo("ok"));
            Assert.That(world.Player.Employer, Is.EqualTo("zhou"));
            Assert.That(world.PlayerChoices("zhou").Any(c => c.Kind == "quit"), Is.True);
            world.PlayerDo("quit", "zhou");
            Assert.That(world.Player.Employer, Is.Empty);
        }

        [Test]
        public void WordsThatDidThingsAreReadBackTheSame()
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            LifeWorld Make()
            {
                var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
                world.PlayerAt("bakery", At(1, 7));
                world.PlayerDo("listen", "zhou", "", At(1, 7.1));
                world.PlayerDo("say", "zhou", "你这儿缺人手吗？", At(1, 7.2),
                    "{\"say\": \"来吧。\", \"agreed\": [{\"what\": \"hire\", \"who\": \"he\", \"amount\": 4}]}");
                world.PlayerDo(LifeWorld.WorkDeed, "", "job", At(1, 8));
                world.PlayerDo("say", "zhou", "明天还你两文。", At(1, 11),
                    "{\"say\": \"好。\", \"player\": [{\"act\": \"promise\", \"what\": \"还钱\", \"amount\": 2, \"days\": 1}], \"me\": []}");
                return world;
            }
            LifeSaveTests.Check(town, Make, new[] { At(1, 7.15), At(1, 9), At(1, 11.1), At(2, 9) }, At(2, 14));
        }
    }
}
