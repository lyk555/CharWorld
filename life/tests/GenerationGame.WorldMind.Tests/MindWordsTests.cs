using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GenerationGame.WorldLife;
using GenerationGame.WorldMind;
using NUnit.Framework;

namespace GenerationGame.WorldMind.Tests
{
    /// <summary>What people say to each other in the talks the world settles by its rules is a model's (MindWords): the program's own few lines are not heard.</summary>
    public class MindWordsTests
    {
        // Three who sit on the square by day; the innkeeper sells them their drink in the evening.
        const string Town = @"
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'tavern', name = '酒馆', kind = 'tavern', at = {30, 15, 10}, open = {8, 24}, keeper = 'wang' }
for i = 1, 4 do life.place{ id = 'h' .. i, kind = 'home', at = {-40 - 10 * i, 10, 15}, inside = true } end
for i, x in ipairs{ { 'zhou', '老周' }, { 'tie', '老铁' }, { 'boy', '阿海' } } do
  life.person{ id = x[1], name = x[2], code = 'people/' .. x[1], home = 'h' .. i, money = 20, nature = { social = .9 } }
  life.habit(x[1], { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'tavern', doing = 'drink' }, { from = 22, at = 'home', doing = 'sleep' } })
end
life.person{ id = 'wang', name = '王掌柜', code = 'people/wang', home = 'h4', work = 'tavern', money = 30 }
life.habit('wang', { { from = 8, at = 'work', doing = 'work' }, { from = 23, at = 'home', doing = 'sleep' } })
life.bond('boy', 'zhou', .4, '常见')
life.bond('zhou', 'tie', .4, '老邻居')
";
        const double Morning = 4 * LifeWorld.Hour;

        /// <summary>Both speak, always (whoever is not to is left out by the world); or nothing that can be read.</summary>
        sealed class Speaker : IMindModel
        {
            public bool Mute, Slow;
            public readonly List<MindAsk> Asked = new List<MindAsk>();
            public string Name => "speaker";

            public async Task<MindReply> AskAsync(MindAsk ask, CancellationToken cancel)
            {
                if (Slow)
                    await Task.Delay(60000, cancel);
                int n;
                lock (Asked)
                {
                    Asked.Add(ask);
                    n = Asked.Count;
                }
                return new MindReply { Model = Name, Text = ask.Kind != "words" ? "{\"self\":\"照常\"}" : Mute ? "……" : $"{{\"lines\":[{{\"who\":\"a\",\"say\":\"甲{n}\"}},{{\"who\":\"b\",\"say\":\"乙{n}\"}}]}}" };
            }
        }

        static LifeWorld World(bool worded)
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            return new LifeWorld(town, 1, Morning) { Worded = worded };
        }

        static string Said(LifeWorld w) => string.Join("\n", w.Events.Select(e => $"{e.Time:0.###} {e.Kind} {e.Person} {e.Other} {e.Place} {e.Doing} {e.Why}"));

        static void Until(Func<bool> done, Action step)
        {
            var clock = Stopwatch.StartNew();
            while (!done() && clock.Elapsed.TotalSeconds < 20)
            {
                step();
                Thread.Sleep(1);
            }
            Assert.That(done(), Is.True);
        }

        // Lived to that hour, each talk's words asked for as it begins and given to it when they come.
        static List<LifeTalk> Live(LifeWorld world, MindWords words, double until)
        {
            var told = new List<LifeTalk>();
            void Happened(LifeEvent e)
            {
                if (e.Kind == LifeEvent.Kinds.Talk && LifeWorld.Wordless(e.Talk))
                    words.Take(world, e.Talk, null);
            }
            world.Happened += Happened;
            world.Advance(until);
            world.Happened -= Happened;
            int before = words.Asked + words.Failed;
            Until(() => world.Talks.All(t => !LifeWorld.Wordless(t)) || words.Failed > 0 && words.Asked >= world.Talks.Count(t => t.Kind != "trade"), () => words.Pump(told.Add));
            for (int i = 0; i < 20; ++i, Thread.Sleep(1))
                words.Pump(told.Add);
            return told;
        }

        [Test]
        public void WhatTheyHaveAgainstEachOtherIsSaidInAModelsWordsToo()
        {
            LifeWorld Rough(bool worded)
            {
                var town = LifeCode.Evaluate(Town, out string error);
                Assert.That(error, Is.Empty);
                (town.Rules = town.Rules.Copy()).Set(LifeRules.Wrongs, 20);
                foreach (var p in town.People)
                {
                    p.Nature["honest"] = p.Id == "zhou" ? .9 : 0;
                    p.Nature["temper"] = p.Nature["talkative"] = .9;
                    p.Nature["warm"] = p.Id == "boy" ? 1 : .3;
                }
                return new LifeWorld(town, 3, Morning) { Worded = worded };
            }
            var model = new Speaker();
            using var words = new MindWords(model, new MindLog());
            var world = Rough(true);
            var told = Live(world, words, 40 * LifeWorld.Day);
            var rough = told.Where(t => t.Kind == "accuse" || t.Kind == "swindle" || t.Kind == "blow" || t.Kind == "ownup" || t.Kind == "tellon" || t.Kind == "hush").ToList();
            Assert.That(rough.Select(t => t.Kind).Distinct().Count(), Is.GreaterThanOrEqualTo(3), string.Join(" ", told.Select(t => t.Kind + "." + t.Outcome).Distinct()));
            Assert.That(rough.SelectMany(t => t.Lines).Select(l => l.Text), Has.All.Match("^[甲乙]\\d+$"), "not one of the program's lines");
            string all = string.Join("\n", model.Asked.Select(a => a.User));
            Assert.That(all, Does.Contain("当面").Or.Contain("急事"), "the model is told what it is about");
            // What happens is the rules', whoever words it.
            var canned = Rough(false);
            canned.Advance(40 * LifeWorld.Day);
            Assert.That(Said(world), Is.EqualTo(Said(canned)));
            Assert.That(world.Wrongs.Select(w => (w.Kind, w.By, w.To, w.How)), Is.EqualTo(canned.Wrongs.Select(w => (w.Kind, w.By, w.To, w.How))));
        }

        [Test]
        public void EveryTalkIsAModelsAndTheDayIsTheSame()
        {
            var model = new Speaker();
            using var words = new MindWords(model, new MindLog());
            var world = World(true);
            var told = Live(world, words, 22 * LifeWorld.Hour);
            Assert.That(told.Count, Is.GreaterThan(5));
            Assert.That(told.Select(t => t.Kind).Distinct(), Does.Contain("greet").And.Contain("buy"));
            Assert.That(told.SelectMany(t => t.Lines).Select(l => l.Text), Has.All.Match("^[甲乙]\\d+$"), "not one of the program's lines");
            Assert.That(told, Has.All.Matches<LifeTalk>(t => t.Lines.All(l => l.Who == t.A || l.Who == t.B)));
            Assert.That(model.Asked.Count, Is.EqualTo(told.Count), "each asked once");
            Assert.That(model.Asked.Select(a => a.System).Distinct().Count(), Is.EqualTo(1), "what is the same for all comes first, and is the same");
            // Nothing waits for the words and nothing depends on them.
            var canned = World(false);
            canned.Advance(22 * LifeWorld.Hour);
            Assert.That(Said(world), Is.EqualTo(Said(canned)));
            Assert.That(canned.Talks.Where(t => t.Kind != "trade"), Has.All.Matches<LifeTalk>(t => t.Lines.Count > 0));
        }

        [Test]
        public void TheyAreToldWhoTheyAreAndWhatComesOfIt()
        {
            var model = new Speaker();
            using var words = new MindWords(model, new MindLog());
            var world = World(true);
            Live(world, words, 22 * LifeWorld.Hour);
            var ask = model.Asked.First(a => a.User.Contains("老周对老铁") || a.User.Contains("老铁对老周"));
            Assert.That(ask.User, Does.Contain("老邻居").And.Contain("这一回：").And.Contain("性子："));
            Assert.That(ask.System, Does.Contain("王掌柜").And.Contain("JSON"));
            var buy = model.Asked.First(a => a.User.Contains("当场给了钱") && a.User.Contains("一杯喝的"));
            Assert.That(buy.User, Does.Contain("王掌柜").And.Contain("正在：喝一杯").And.Contain(" 文"));
            Assert.That(model.Asked, Has.Some.Matches<MindAsk>(a => a.User.Contains("这几天说过：“")), "what they said before is not to be said again");
        }

        [Test]
        public void WithNoAnswerTheResidentsAreSilentAndThePlayerStillLearnsHowItWent()
        {
            var model = new Speaker { Mute = true };
            using var words = new MindWords(model, new MindLog());
            var world = World(true);
            var told = Live(world, words, 9 * LifeWorld.Hour);
            Assert.That(told, Is.Empty);
            Assert.That(world.Talks.Where(t => t.Kind != "trade"), Is.Not.Empty.And.All.Matches<LifeTalk>(t => t.Lines.Count == 0));
            Assert.That(words.Problem, Is.Not.Empty);
            world.PlayerAt("square");
            string who = world.People.First(p => p.Place == "square").Person.Id;
            LifeTalk mine = null;
            world.Happened += e => { if (e.Kind == LifeEvent.Kinds.Talk && e.Talk.A == LifeWorld.PlayerId) words.Take(world, mine = e.Talk, null); };
            world.PlayerDo("greet", who, "");
            world.Advance(world.Now + LifeWorld.Minute);
            Until(() => told.Count > 0, () => words.Pump(told.Add));
            Assert.That(told, Is.EqualTo(new[] { mine }));
            Assert.That(mine.Lines, Is.Not.Empty);
        }

        [Test]
        public void ThePlayersWordsComeWhileTheyStillStandThereAndAreRemembered()
        {
            var model = new Speaker();
            using var words = new MindWords(model, new MindLog());
            var world = World(true);
            world.Advance(9 * LifeWorld.Hour);
            world.PlayerAt("square");
            string who = world.People.First(p => p.Place == "square").Person.Id;
            LifeTalk mine = null;
            world.Happened += e => { if (e.Kind == LifeEvent.Kinds.Talk && e.Talk.A == LifeWorld.PlayerId) words.Take(world, mine = e.Talk, null); };
            world.PlayerDo("greet", who, "");
            // (Forty seconds go by before the answer is there.)
            world.Advance(world.Now + 40);
            Until(() => mine.Lines.Count > 0, () => words.Pump(_ => { }));
            Assert.That(mine.Lines.Select(l => l.Who), Is.EqualTo(new[] { LifeWorld.PlayerId, who }));
            Assert.That(mine.Time + mine.Lines[0].At, Is.EqualTo(world.Now).Within(1e-6), "said from now on, not in the past");
            Assert.That(world.Known[who].Said, Is.EqualTo(mine.Lines[1].Text));
            // With the box open they stand there as long as the player likes; what they answer does not wait for that.
            mine.Seconds = 1800;
            world.Word(mine, new[] { (LifeWorld.PlayerId, "早"), (who, "早啊") });
            Assert.That(mine.Lines[1].At - mine.Lines[0].At, Is.LessThanOrEqualTo(30));
        }

        [Test]
        public void ThePlayerIsNotKeptWaitingForLong()
        {
            var model = new Speaker { Slow = true };
            using var words = new MindWords(model, new MindLog()) { Patience = .2 };
            var world = World(true);
            world.Advance(9 * LifeWorld.Hour);
            LifeTalk mine = new LifeTalk { Kind = "greet", Outcome = "ok", A = LifeWorld.PlayerId, B = "zhou", Place = "square", Time = world.Now, Seconds = 60 },
                theirs = new LifeTalk { Kind = "greet", Outcome = "ok", A = "tie", B = "zhou", Place = "square", Time = world.Now, Seconds = 60 };
            words.Take(world, mine, null);
            words.Take(world, theirs, null);
            words.Pump(_ => { });
            Assert.That(mine.Lines, Is.Empty);
            Until(() => mine.Lines.Count > 0, () => words.Pump(_ => { }));
            Assert.That(theirs.Lines, Is.Empty, "what others say to each other can wait");
        }

        [Test]
        public void WhoIsNotToSpeakDoesNot()
        {
            var model = new Speaker();
            using var words = new MindWords(model, new MindLog());
            var world = World(true);
            world.Advance(9 * LifeWorld.Hour);
            var talk = new LifeTalk { Kind = "snub", Outcome = "snub", A = "zhou", B = "tie", Place = "square", Time = world.Now, Seconds = 30 };
            words.Take(world, talk, null);
            Until(() => talk.Lines.Count > 0, () => words.Pump(_ => { }));
            Assert.That(talk.Lines.Select(l => l.Who), Is.EqualTo(new[] { "zhou" }));
        }

        [Test]
        public void ALeadWorldAsksAheadAndNothingTwice()
        {
            var model = new Speaker();
            using var words = new MindWords(model, new MindLog());
            using var ahead = new MindAhead(World(true), null, model, new MindLog(), Morning, Morning, new MindAheadOptions { Words = words });
            var told = new List<LifeTalk>();
            ahead.Shown.Happened += e => { if (e.Kind == LifeEvent.Kinds.Talk && LifeWorld.Wordless(e.Talk)) words.Take(ahead.Shown, e.Talk, ahead.ShownMinds.Minds); };
            var clock = Stopwatch.StartNew();
            while (ahead.Shown.Now < 12 * LifeWorld.Hour - 1e-6 && clock.Elapsed.TotalSeconds < 40)
            {
                ahead.Step(.5, Math.Min(600, (12 * LifeWorld.Hour - ahead.Shown.Now) / .5), true);
                words.Pump(told.Add);
                Thread.Sleep(2);
            }
            Assert.That(ahead.Shown.Now, Is.GreaterThanOrEqualTo(12 * LifeWorld.Hour - 1e-6));
            Assert.That(told, Is.Not.Empty);
            Assert.That(told.SelectMany(t => t.Lines).Select(l => l.Text), Has.All.Match("^[甲乙]\\d+$"));
            var asked = model.Asked.Where(a => a.Kind == "words").Select(MindLog.KeyOf).ToList();
            Assert.That(asked.Distinct().Count(), Is.EqualTo(asked.Count));
            Assert.That(words.Asked, Is.GreaterThanOrEqualTo(told.Count));
        }
    }
}
