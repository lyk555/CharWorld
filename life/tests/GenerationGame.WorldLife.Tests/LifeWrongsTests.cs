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
    /// What people do to each other that is not right, and what comes of it (LifeWrongs): taken by night and missed in the morning, not
    /// known by whom; told by whoever saw it, the player too; owned up to, denied, put on another; answered, and answered again; over.
    /// </summary>
    [NonParallelizable]
    public class LifeWrongsTests
    {
        // Six houses in a ring about a square and a tavern: one well off, one with nothing and no conscience, a hot head, a kind one, two who talk.
        const string Town = @"
life.place{ id = 'tavern', name = '酒馆', kind = 'tavern', at = {30, 15, 10}, open = {11, 24}, keeper = 'wang' }
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
for i = 1, 6 do life.place{ id = 'h' .. i, name = '家' .. i, kind = 'home', at = {-40 - 25 * i, 10, 6}, inside = true } end
local one = function(id, name, home, nature, money, work)
  life.person{ id = id, name = name, code = 'people/' .. id, home = home, work = work or '', nature = nature, money = money }
  if work then return end
  life.habit(id, { { from = 7, at = 'square', doing = 'chat' }, { from = 12, at = 'home', doing = 'eat' }, { from = 14, at = 'square', doing = 'walk' }, { from = 19, at = 'tavern', doing = 'drink' }, { from = 22, at = 'home', doing = 'sleep' } })
end
one('fu', '富叔', 'h1', { social = .5, warm = .5, temper = .9, proud = .8, honest = .7, tact = .2 }, 200)
one('zei', '阿贼', 'h2', { social = .5, warm = .1, honest = 0, talkative = .9, proud = .6, temper = .6 }, 2)
one('huo', '火嫂', 'h3', { social = .7, warm = .2, honest = .5, temper = 1, proud = .9, talkative = .8, tact = .1 }, 60)
one('shan', '善姨', 'h4', { social = .8, warm = 1, honest = .9, temper = .1, proud = .1, tact = .5 }, 80)
one('zui', '碎嘴', 'h5', { social = .9, talkative = 1, honest = .3, warm = .4, tact = .1 }, 40)
one('wang', '王掌柜', 'h6', { social = .9, warm = .3, talkative = .7, honest = .4 }, 150, 'tavern')
life.habit('wang', { { from = 9, at = 'home', doing = 'rest' }, { from = 11, at = 'tavern', doing = 'work' }, { from = 23.5, at = 'home', doing = 'sleep' } })
";

        /// <summary>The town where people do each other wrong so many times as readily as usual.</summary>
        static LifeTown MakeTown(double much, string more = "")
        {
            var town = LifeCode.Evaluate(Town + more, out string error);
            Assert.That(error, Is.Empty);
            (town.Rules = town.Rules.Copy()).Set(LifeRules.Wrongs, much);
            return town;
        }

        static LifeWorld World(double much, ulong seed = 1) => new LifeWorld(MakeTown(much), seed, 4 * LifeWorld.Hour);

        static double At(int day, double hour) => (day - 1) * LifeWorld.Day + hour * LifeWorld.Hour;

        /// <summary>Nobody is tempted (all but never); the thief means to go to the rich one's home at one in the night.</summary>
        static LifeWorld Robbed(ulong seed = 1, string kind = "steal")
        {
            var world = World(1e-6, seed);
            world.Advance(At(1, 20));
            world.StateOf("zei").Plans.Add(new LifePlan { Kind = kind, Who = "fu", Place = "h1", After = At(2, 1), Before = At(2, 2.5) });
            return world;
        }

        /// <summary>A night when nobody woke: the coins are gone.</summary>
        static LifeWorld Taken(Action<LifeWorld> before = null)
        {
            for (ulong seed = 1; seed < 20; ++seed)
            {
                var world = Robbed(seed);
                before?.Invoke(world);
                world.Advance(At(2, 4));
                if (world.Wrongs.Count == 1 && world.Wrongs[0].Known <= 0)
                    return world;
            }
            Assert.Fail("caught every time");
            return null;
        }

        static string Told(LifeWorld world) => string.Join("\n", world.Wrongs.Select(w => $"{w.Id} d{LifeWorld.DayOf(w.Time) + 1} {w.Kind} {w.By}>{w.To} {w.Goods}{w.Amount} cause {w.Cause} known {w.Known / LifeWorld.Day:0.0} open {w.Open / LifeWorld.Day:0.0} {w.How}"))
            + "\n" + string.Join("\n", world.News.Where(n => n.Wrong > 0).Select(n => $"{LifeLog.Clock(n.Time)} d{LifeWorld.DayOf(n.Time) + 1} {n.Kind}: {n.Text}"));

        [Test]
        public void TakenByNightItIsMissedInTheMorningAndNotKnownByWhom()
        {
            var world = Taken();
            var w = world.Wrongs.Single();
            Assert.That((w.Kind, w.By, w.To, w.Place), Is.EqualTo(("theft", "zei", "fu", "h1")));
            Assert.That(w.Amount, Is.GreaterThanOrEqualTo(1));
            Assert.That(world.StateOf("zei").Money, Is.GreaterThanOrEqualTo(w.Amount), "they have the coins");
            Assert.That(w.Noticed, Is.EqualTo(0), "asleep, nobody knows yet");
            Assert.That(world.News.Any(n => n.Kind == "theft"), Is.False);
            world.Advance(At(2, 23));
            Assert.That(w.Noticed, Is.GreaterThan(At(2, 6)), Told(world));
            var missed = world.News.Single(n => n.Kind == "theft");
            Assert.That(missed.Text, Does.Contain("富叔").And.Not.Contain("阿贼"), "what is missing, not by whom");
            Assert.That(world.OnTheirMind("zei").Single(), Does.Contain("阿贼偷了富叔"), "the thief knows");
            if (w.Known <= 0)
                Assert.That(world.OnTheirMind("fu").Single(), Does.Not.Contain("阿贼偷了"), "the one robbed does not");
        }

        [Test]
        public void ThePlayerNearBySeesItAndMayTell()
        {
            var world = Taken(w =>
            {
                w.PlayerAt("square", At(1, 20));
                w.PlayerStands = new double[] { -62, 14 };
            });
            var wrong = world.Wrongs.Single();
            var saw = world.Player.Heard.Single(h => h.News.Kind == "saw");
            Assert.That(saw.News.Wrong, Is.EqualTo(wrong.Id));
            world.Advance(At(2, 10));
            Assert.That(wrong.Known, Is.EqualTo(0), Told(world));
            Assert.That(world.PlayerChoices("zei").Any(c => c.Kind == "hint"), Is.True, "the thief may be told they were seen");
            var tell = world.PlayerChoices("fu").Single(c => c.Kind == "tellon");
            Assert.That(tell.Label, Does.Contain("富叔").And.Contain("阿贼"));
            double close = world.StateOf("fu").Close(LifeWorld.PlayerId), thief = world.StateOf("fu").Close("zei");
            Assert.That(world.PlayerDo("tellon", "fu", tell.Detail), Is.Not.Null);
            Assert.That(wrong.Known, Is.EqualTo(world.Now));
            Assert.That(wrong.From, Is.EqualTo(LifeWorld.PlayerId));
            Assert.That(world.StateOf("fu").Close(LifeWorld.PlayerId), Is.GreaterThan(close), "thankful for it");
            Assert.That(world.StateOf("fu").Close("zei"), Is.LessThan(thief - .2));
            Assert.That(world.PlayerChoices("fu").Any(c => c.Kind == "tellon"), Is.False, "said once");
        }

        [Test]
        public void ToldTheyWereSeenTheyOwnUpPayOrBrazenItOut()
        {
            var world = Taken(w =>
            {
                w.PlayerAt("square", At(1, 20));
                w.PlayerStands = new double[] { -62, 14 };
            });
            world.Advance(At(2, 10));
            double had = world.Player.Money + world.StateOf("zei").Money;
            var talk = world.PlayerDo("hint", "zei");
            Assert.That(talk.Outcome, Is.AnyOf("sorry", "paid", "denied"));
            Assert.That(world.Player.Money + world.StateOf("zei").Money, Is.EqualTo(had).Within(1e-9), "what one pays the other has");
            Assert.That(world.PlayerChoices("zei").Any(c => c.Kind == "hint"), Is.False, "once");
        }

        [Test]
        public void SomebodyWhoWakesCatchesThemWithNothingTaken()
        {
            for (ulong seed = 1; seed < 60; ++seed)
            {
                var world = Robbed(seed);
                double had = world.StateOf("fu").Money;
                world.Advance(At(2, 4));
                if (world.Wrongs.Count == 0 || world.Wrongs[0].Known <= 0)
                    continue;
                var w = world.Wrongs[0];
                Assert.That(w.Amount, Is.EqualTo(0));
                Assert.That(world.StateOf("fu").Money, Is.EqualTo(had).Within(1e-9));
                Assert.That(world.News.Single(n => n.Kind == "exposed").Text, Does.Contain("阿贼").And.Contain("逮个正着"));
                Assert.That(world.StateOf("zei").Shame, Is.GreaterThan(.3), "it costs them their name");
                return;
            }
            Assert.Fail("never caught in sixty nights");
        }

        [Test]
        public void AStoryForMoneyIsSeenThroughSomeDaysOn()
        {
            var world = World(1e-6);
            world.Advance(At(1, 6));
            world.StateOf("zei").Plans.Add(new LifePlan { Kind = "swindle", Who = "shan", After = At(1, 7), Before = At(4, 0) });
            world.Advance(At(4, 0));
            var w = world.Wrongs.Single(x => x.Kind == "swindle");
            Assert.That((w.By, w.To, w.Known), Is.EqualTo(("zei", "shan", 0.0)), Told(world));
            Assert.That(w.Amount, Is.GreaterThanOrEqualTo(2));
            world.Advance(At(13, 0));
            Assert.That(w.Known, Is.GreaterThan(w.Time + 1.9 * LifeWorld.Day), Told(world));
            Assert.That(world.News.Any(n => n.Kind == "exposed" && n.Text.Contains("骗走")), Is.True);
        }

        [Test]
        public void OneThingLeadsToAnotherAndEnds()
        {
            int deep = 0;
            var kinds = new HashSet<string>();
            var ends = new HashSet<string>();
            for (ulong seed = 1; seed <= 3; ++seed)
            {
                var world = World(6, seed);
                world.Advance(80 * LifeWorld.Day);
                foreach (var w in world.Wrongs)
                {
                    kinds.Add(w.Kind);
                    ends.Add(w.How);
                    Assert.That(w.By, Is.Not.EqualTo(w.To), Told(world));
                    Assert.That(w.Known <= 0 || w.Known >= w.Time, Is.True);
                    Assert.That(w.Amount, Is.GreaterThanOrEqualTo(0));
                    int depth = 1;
                    for (var c = w; c.Cause > 0; c = world.Ledger[c.Cause - 1], ++depth)
                    {
                        var before = world.Ledger[c.Cause - 1];
                        Assert.That(before.Id, Is.LessThan(c.Id), "a cause comes before");
                        Assert.That(before.Time, Is.LessThanOrEqualTo(c.Time));
                    }
                    deep = Math.Max(deep, depth);
                }
                // What is only missed never says by whom, as long as the one it was done to does not know.
                foreach (var n in world.News.Where(n => n.Kind == "theft"))
                    Assert.That(n.Text, Does.Not.Contain(world.Town.Person(world.Ledger[n.Wrong - 1].By).Name));
                foreach (var p in world.Town.People)
                    Assert.That(world.StateOf(p.Id).Money, Is.GreaterThanOrEqualTo(-1e-9), p.Name);
                Assert.That(world.Wrongs.Count(w => w.Settled <= 0 && world.Now - w.Time > 65 * LifeWorld.Day && w.Known > 0), Is.LessThan(world.Wrongs.Count / 4 + 1), "most of it ends");
            }
            Assert.That(kinds, Is.SupersetOf(new[] { "theft", "swindle", "accused", "slander", "blow" }));
            Assert.That(ends.Count(e => e.Length > 0), Is.GreaterThanOrEqualTo(4), string.Join(" ", ends));
            Assert.That(deep, Is.GreaterThanOrEqualTo(4), "a feud: one thing led to another and another");
        }

        [Test]
        public void WhereItIsNotDoneNobodyDoes()
        {
            var world = World(0);
            world.Advance(60 * LifeWorld.Day);
            Assert.That(world.Wrongs, Is.Empty);
        }

        [Test]
        public void SavedInTheMiddleOfAFeudItGoesOnTheSame()
        {
            LifeSaveTests.Check(MakeTown(8), () => World(8, 2), new[] { At(9, 1.5), At(20, 13), At(31, 22) }, At(40, 0));
        }

        [Test]
        public void InAnEnglishWorldAllOfItIsSaidInEnglish()
        {
            string folder = TestContext.CurrentContext.TestDirectory;
            while (folder != null && !File.Exists(Path.Combine(folder, "content", "Tongue", "en.json")))
                folder = Path.GetDirectoryName(folder);
            Assert.That(folder, Is.Not.Null, "the table of English words");
            try
            {
                Tongue.Speak("en", Path.Combine(folder, "content", "Tongue", "en.json"));
                string english = Town;
                foreach (var (zh, en) in new[] { ("酒馆", "the tavern"), ("广场", "the square"), ("家'", "House '"), ("富叔", "Ford"), ("阿贼", "Zed"), ("火嫂", "Blaze"), ("善姨", "Sharon"), ("碎嘴", "Zoe"), ("王掌柜", "Wang") })
                    english = english.Replace(zh, en);
                var town = LifeCode.Evaluate(english, out string error);
                Assert.That(error, Is.Empty);
                (town.Rules = town.Rules.Copy()).Set(LifeRules.Wrongs, 8);
                var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
                world.Advance(60 * LifeWorld.Day);
                Assert.That(world.Wrongs.Select(w => w.Kind).Distinct().Count(), Is.GreaterThanOrEqualTo(5));
                var said = world.News.Where(n => n.Wrong > 0).Select(n => n.Text)
                    .Concat(world.Wrongs.Select(world.WrongWords))
                    .Concat(world.Talks.SelectMany(t => t.Lines.Select(l => l.Text).Append(LifeLog.Describe(t, world))))
                    .Concat(world.Town.People.SelectMany(p => world.OnTheirMind(p.Id))).ToList();
                Assert.That(said.Where(x => x.Any(c => c >= '\u4e00' && c <= '\u9fff')).Distinct(), Is.Empty);
                TestContext.Out.WriteLine(string.Join("\n", said.Distinct().Take(400)));
            }
            finally
            {
                Tongue.Speak("zh", "");
            }
        }

        [Test]
        public void WhatIsMeantToBeSaidIsSaidOnceAndAnswered()
        {
            var world = new LifeWorld(MakeTown(0, @"
life.bond('shan', 'fu', .5, '老邻居')
life.plan('shan', { kind = 'talk', who = 'fu', why = '想告诉他屋顶漏了' })
life.plan('huo', { kind = 'talk', who = 'wang', why = '想求他把酒钱缓一缓' })"), 1, 4 * LifeWorld.Hour);
            world.Advance(3 * LifeWorld.Day);
            var talks = world.Talks.Where(t => t.Kind == "talk").ToList();
            var told = talks.Single(t => t.A == "shan");
            Assert.That(told.Outcome, Is.AnyOf("talked", "quarrel"));
            Assert.That(told.About, Is.EqualTo("想告诉他屋顶漏了"));
            Assert.That(talks.First(t => t.A == "huo").Outcome, Is.AnyOf("agreed", "refused", "quarrel"));
        }
    }
}
