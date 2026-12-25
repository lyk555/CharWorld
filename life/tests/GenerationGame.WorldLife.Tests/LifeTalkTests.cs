using System;
using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>L3: people dealing with each other (Docs/LivingWorld_Plan_20261128.md 7.3, 7.4), on a small town with one debt sown in it.</summary>
    public class LifeTalkTests
    {
        // The baker is owed by the smith, who has nothing and earns next to nothing; both drink at the tavern of an evening with a few others. The apprentice is
        // close to both. One drinker is close to the baker, one to the smith.
        internal const string Town = @"
life.place{ id = 'tavern', name = '酒馆', kind = 'tavern', at = {30, 15, 10}, open = {11, 24}, keeper = 'wang' }
life.place{ id = 'bakery', name = '面包铺', kind = 'bakery', at = {0, -40, 6}, open = {6, 14}, keeper = 'zhou' }
life.place{ id = 'smithy', name = '铁匠铺', kind = 'yard', at = {60, -2, 2} }
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
for i = 1, 7 do life.place{ id = 'h' .. i, kind = 'home', at = {-40 - 10 * i, 10, 15}, inside = true } end
local evening = function(id, home, work, nature, money, wage)
  life.person{ id = id, name = id, code = 'people/' .. id, home = home, work = work, nature = nature, money = money, wage = wage }
end
evening('zhou', 'h1', 'bakery', { social = .7, warm = .7, proud = .4, tact = .1, temper = .3, talkative = .5 }, 2)
life.habit('zhou', { { from = 6, at = 'work', doing = 'work' }, { from = 14, at = 'home', doing = 'rest' }, { from = 19, at = 'tavern', doing = 'drink' }, { from = 22, at = 'home', doing = 'sleep' } })
evening('tie', 'h2', 'smithy', { social = .5, warm = .3, proud = 1, temper = 1, tact = .3 }, 0, .05)
life.habit('tie', { { from = 7, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'rest' }, { from = 19, at = 'tavern', doing = 'drink' }, { from = 22, at = 'home', doing = 'sleep' } })
evening('wang', 'h3', 'tavern', { social = .9, warm = .2, talkative = .9 }, 200)
life.habit('wang', { { from = 9, at = 'home', doing = 'rest' }, { from = 11, at = 'tavern', doing = 'work' }, { from = 23.5, at = 'home', doing = 'sleep' } })
evening('a', 'h4', '', { social = .9, talkative = 1, warm = .5 }, 80)
life.habit('a', { { from = 8, at = 'square', doing = 'chat' }, { from = 13, at = 'home', doing = 'rest' }, { from = 19, at = 'tavern', doing = 'drink' }, { from = 22, at = 'home', doing = 'sleep' } })
evening('b', 'h5', '', { social = .9, talkative = 1, warm = .5 }, 80)
life.habit('b', { { from = 8, at = 'square', doing = 'chat' }, { from = 13, at = 'home', doing = 'rest' }, { from = 19, at = 'tavern', doing = 'drink' }, { from = 22, at = 'home', doing = 'sleep' } })
evening('c', 'h6', '', { social = .9, talkative = 1, warm = .4 }, 80)
life.habit('c', { { from = 8, at = 'square', doing = 'chat' }, { from = 13, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
evening('shi', 'h7', 'smithy', { social = .6, warm = .9, proud = .1 }, 60)
life.habit('shi', { { from = 7, at = 'work', doing = 'work' }, { from = 18, at = 'square', doing = 'walk' }, { from = 22, at = 'home', doing = 'sleep' } })
life.bond('zhou', 'tie', .3, '邻居')
life.bond('a', 'zhou', .6, '老朋友')
life.bond('b', 'tie', .6, '老朋友')
life.bond('shi', 'tie', .7, '师徒')
life.bond('shi', 'zhou', .6, '常给他留面包')
life.bond('a', 'b', .5, '常一起喝酒')
life.bond('a', 'c', .5, '邻居')
life.bond('b', 'c', .5, '邻居')
life.owes('tie', 'zhou', 30, '面包账')
life.knows('a', { about = 'tie', text = '铁匠在码头打听去外地的船。' })
life.plan('zhou', { kind = 'collect', who = 'tie', why = '面包账' })
";

        static LifeTown MakeTown()
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            return town;
        }

        static LifeWorld Run(ulong seed, int days, Action<LifeWorld> before = null)
        {
            var world = new LifeWorld(MakeTown(), seed, 4 * LifeWorld.Hour);
            before?.Invoke(world);
            world.Advance(days * LifeWorld.Day);
            return world;
        }

        static string Talked(LifeWorld world) => string.Join("\n", world.Talks.Select(t => $"{t.Time:0.###} {t.Kind} {t.Outcome} {t.A} {t.B} {t.Place} {t.Amount}"));

        static LifeTalk FirstQuarrel(LifeWorld world) => world.Talks.FirstOrDefault(t => t.Outcome == "quarrel" && (t.A == "zhou" && t.B == "tie"));

        [Test]
        public void TheCodeSowsBondsDebtsNewsAndPlans()
        {
            var town = MakeTown();
            Assert.That(town.Bonds.Count(b => b.From == "shi" || b.To == "shi"), Is.EqualTo(4), "a bond is both ways");
            Assert.That(town.Debts.Single().Amount, Is.EqualTo(30));
            Assert.That(town.Knows.Single().About, Is.EqualTo("tie"));
            Assert.That(town.Plans.Single().Kind, Is.EqualTo("collect"));
            var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            Assert.That(world.StateOf("shi").Close("tie"), Is.EqualTo(.7).Within(1e-9));
            Assert.That(world.StateOf("zhou").Money, Is.EqualTo(2));
            Assert.That(world.StateOf("a").Heard.Single().News.Text, Does.Contain("外地的船"));

            Assert.That(LifeCode.Evaluate(Town + "life.bond('zhou', 'nobody', .5)", out string error), Is.Null);
            Assert.That(error, Does.Contain("nobody"));
            Assert.That(LifeCode.Evaluate(Town + "life.owes('tie', 'zhou', 0)", out error), Is.Null);
            Assert.That(error, Does.Contain("more than nothing"));
            Assert.That(LifeCode.Evaluate(Town + "life.plan('zhou', { kind = 'marry', who = 'tie' })", out error), Is.Null);
            Assert.That(error, Does.Contain("collect"));
        }

        [Test]
        public void PressedForADebtTheyFallOut()
        {
            // What the smith means to do the moment after.
            LifePlan[] after = null;
            double close = double.NaN;
            var world = Run(1, 6, w => w.Happened += e =>
            {
                if (e.Kind == LifeEvent.Kinds.Talk && e.Talk.Outcome == "quarrel" && after == null)
                {
                    after = w.StateOf("tie").Plans.ToArray();
                    close = w.StateOf("tie").Close("zhou");
                }
            });
            var quarrel = FirstQuarrel(world);
            Assert.That(quarrel, Is.Not.Null, Talked(world));
            Assert.That(quarrel.Saw, Is.Not.Empty, "someone saw it");
            Assert.That(quarrel.Lines.Select(l => l.Who).Distinct(), Is.EquivalentTo(new[] { "zhou", "tie" }), "both had words");
            Assert.That(quarrel.Lines.Any(l => l.Motion == "talk.angry"), Is.True);
            foreach (string id in quarrel.Saw)
            {
                Assert.That(world.StateOf(id).Heard.Any(h => h.News == quarrel.News && h.Saw), Is.True, id + " saw it");
                Assert.That(world.StateOf(id).Memories.Any(m => m.Kind.StartsWith("saw.", StringComparison.Ordinal)), Is.True, id + " remembers it");
            }
            Assert.That(world.StateOf("zhou").Memories.Any(m => m.Kind == "quarrel" && m.With == "tie"), Is.True);
            Assert.That(after.Any(p => p.Kind == "avoid" && p.Who == "zhou"), Is.True, "he keeps away from the baker");
            Assert.That(close, Is.LessThan(0), "they are not what they were");
        }

        [Test]
        public void ShamedInFrontOfPeopleTheyKeepAwayFromThere()
        {
            // The baker only asks at the tavern (he never goes to find the smith), so it happens in front of people.
            var town = MakeTown();
            town.Plans.Clear();
            town.People.First(p => p.Id == "zhou").Nature["tact"] = 0;
            var tavern = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            tavern.Advance(8 * LifeWorld.Day);
            var quarrel = tavern.Talks.FirstOrDefault(t => t.Outcome == "quarrel" && t.Place == "tavern" && t.B == "tie" && t.Saw.Count >= 2);
            Assert.That(quarrel, Is.Not.Null, Talked(tavern));
            // Until someone makes it up between them.
            double until = tavern.Talks.Where(t => t.Time > quarrel.Time && (t.Kind == "makeup" && t.Outcome == "softened" || t.Kind == "apologise" && t.Outcome == "accepted"))
                .Select(t => t.Time).DefaultIfEmpty(quarrel.Time + 3 * LifeWorld.Day).Min();
            Assert.That(until - quarrel.Time, Is.GreaterThan(12 * LifeWorld.Hour), "half a day at least");
            int back = tavern.Events.Count(e => e.Person == "tie" && e.Kind == LifeEvent.Kinds.Go && e.Place == "tavern" && e.Time > quarrel.Time + LifeWorld.Hour && e.Time < until);
            Assert.That(back, Is.EqualTo(0), "he does not go back to the tavern for a while\n" + string.Join("\n", tavern.Events.Where(e => e.Person == "tie" && e.Time > quarrel.Time && e.Time < quarrel.Time + 3 * LifeWorld.Day && e.Kind != LifeEvent.Kinds.Arrive).Select(e => $"{LifeLog.Clock(e.Time)} d{LifeWorld.DayOf(e.Time) + 1} {e.Kind} {e.Place} {e.Doing} {e.Why} {e.Other}")) + "\n" + Talked(tavern));
        }

        [Test]
        public void NewsGoesRoundEachTellersWay()
        {
            var world = Run(1, 8);
            var quarrel = FirstQuarrel(world);
            Assert.That(quarrel, Is.Not.Null, Talked(world));
            var knew = world.People.Where(p => p.Heard.Any(h => h.News == quarrel.News)).ToList();
            // News goes round by telling (here nearly everyone saw the quarrel; the rumour and the making up are told).
            Assert.That(world.People.Count(p => p.Heard.Any(h => h.From.Length > 0)), Is.GreaterThanOrEqualTo(3), "told, not only seen");
            // Whoever is close to the baker blames the smith, and the other way.
            Assert.That(world.StateOf("a").Heard.First(h => h.News == quarrel.News).Blames, Is.EqualTo("tie"));
            Assert.That(world.StateOf("b").Heard.First(h => h.News == quarrel.News).Blames, Is.EqualTo("zhou"));
            string told = LifeLines.Tell(quarrel.News, world, "a"), other = LifeLines.Tell(quarrel.News, world, "b");
            Assert.That(told, Is.Not.EqualTo(other), "told two ways");
        }

        [Test]
        public void SomeoneCloseToBothMakesItUp()
        {
            var world = Run(1, 14);
            var quarrel = FirstQuarrel(world);
            Assert.That(quarrel, Is.Not.Null, Talked(world));
            var after = world.Talks.Where(t => t.Time > quarrel.Time).ToList();
            var makeup = after.FirstOrDefault(t => t.Kind == "makeup");
            Assert.That(makeup, Is.Not.Null, Talked(world));
            Assert.That(makeup.A, Is.EqualTo("shi").Or.EqualTo("wang"));
            Assert.That(after.Any(t => t.Kind == "apologise" && t.Outcome == "accepted" && (t.A == "tie" || t.A == "zhou")), Is.True, Talked(world));
            Assert.That(world.StateOf("tie").Plans.Any(p => p.Kind == "avoid" && p.Who == "zhou"), Is.False, "no longer avoiding him");
        }

        [Test]
        public void TheSameSeedTheSameTalks()
        {
            Assert.That(Talked(Run(5, 6)), Is.EqualTo(Talked(Run(5, 6))));
            Assert.That(Talked(Run(5, 6)), Is.Not.EqualTo(Talked(Run(6, 6))));
        }

        [Test]
        public void ThePlayerPayingTheDebtChangesTheWay()
        {
            var alone = Run(1, 8);
            Assert.That(FirstQuarrel(alone), Is.Not.Null);
            var helped = Run(1, 8, w => w.PlayerDo("payfor", "tie", "zhou", 8 * LifeWorld.Hour));
            Assert.That(FirstQuarrel(helped), Is.Null, Talked(helped));
            Assert.That(helped.Debts.Where(d => d.Debtor == "tie" && d.Creditor == "zhou").Sum(d => d.Amount), Is.EqualTo(0));
            Assert.That(helped.StateOf("tie").Close(LifeWorld.PlayerId), Is.GreaterThan(.4));
            Assert.That(helped.Player.Money, Is.EqualTo(0));
            // The town hears of it and thinks better of the player.
            Assert.That(helped.People.Count(p => p.Person.Id != "tie" && p.Close(LifeWorld.PlayerId) > 0), Is.GreaterThanOrEqualTo(2), Talked(helped));
        }

        [Test]
        public void WhatThePlayerCanDoWithSomeone()
        {
            var world = new LifeWorld(MakeTown(), 1, 4 * LifeWorld.Hour);
            world.Advance(20 * LifeWorld.Hour);
            var choices = world.PlayerChoices("tie").Select(c => c.Kind).ToList();
            Assert.That(choices, Does.Contain("greet").And.Contain("chat").And.Contain("payfor"));
            Assert.That(world.PlayerChoices("wang").Select(c => c.Kind), Does.Contain("buy"), "the keeper at his tavern sells");
            Assert.That(world.PlayerChoices("tie").Select(c => c.Kind), Does.Not.Contain("buy"));
            var greet = world.PlayerDo("greet", "c");
            Assert.That(greet.Lines, Is.Not.Empty);
            // Running into someone twice: they mind, and turn away when the player stops by them.
            world.PlayerBumped("c");
            world.Advance(world.Now + 10 * LifeWorld.Minute);
            world.PlayerBumped("c");
            world.Advance(world.Now + 10 * LifeWorld.Minute);
            world.PlayerBumped("c");
            Assert.That(world.StateOf("c").Close(LifeWorld.PlayerId), Is.LessThan(-.35));
            Assert.That(world.PlayerChoices("c").Select(c => c.Kind), Does.Contain("apologise"));
            Assert.That(world.PlayerDo("apologise", "c").Outcome, Is.EqualTo("accepted").Or.EqualTo("refused"));
        }

        [Test]
        public void TheDeedsAreLivedAgainTheSameWay()
        {
            var first = Run(2, 5, w => w.PlayerDo("payfor", "tie", "zhou", 30 * LifeWorld.Hour));
            var again = Run(2, 5, w =>
            {
                foreach (var d in first.Deeds)
                    w.PlayerDo(d.Kind, d.Who, d.Detail, d.Time);
            });
            Assert.That(Talked(again), Is.EqualTo(Talked(first)));
        }

        [Test]
        public void ATabTooLongIsRefusedAndTheyEatElsewhere()
        {
            var world = Run(3, 14);
            var refused = world.Talks.FirstOrDefault(t => t.Kind == "credit" && t.Outcome == "refused");
            Assert.That(refused, Is.Not.Null, Talked(world));
            // Refused at a place, they do not come back to buy there the next day.
            Assert.That(world.Talks.Any(t => t.A == refused.A && t.Place == refused.Place && (t.Kind == "credit" || t.Kind == "buy")
                && t.Time > refused.Time && t.Time < refused.Time + LifeWorld.Day * 1.5), Is.False, Talked(world));
        }

        [Test]
        public void EveryTalkHasItsWords()
        {
            var world = Run(1, 6);
            Assert.That(world.Talks.Count, Is.GreaterThan(20));
            foreach (var t in world.Talks)
            {
                Assert.That(t.Lines, Is.Not.Empty, $"{t.Kind} {t.Outcome}");
                Assert.That(t.Lines.All(l => l.Text.Length > 0 && l.Seconds > 0), Is.True, $"{t.Kind} {t.Outcome}");
            }
            string log = LifeLog.Write(world, 0, 6) + LifeLog.Threads(world);
            Assert.That(log, Does.Contain("吵起来了"));
        }
    }
}
