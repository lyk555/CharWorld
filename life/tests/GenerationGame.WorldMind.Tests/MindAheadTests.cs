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
    /// <summary>Watching a town whose minds are a model: a lead world thinks ahead, the shown one takes its answers (Docs/SocialSim_Architecture_20261204.md 27).</summary>
    public class MindAheadTests
    {
        // The baker is owed by the smith; the boy hangs about the smithy by day; all three go to the tavern in the evening.
        const string Town = @"
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'tavern', name = '酒馆', kind = 'tavern', at = {30, 15, 10}, open = {11, 24} }
life.place{ id = 'smithy', name = '铁匠铺', kind = 'yard', at = {110, -2, 2} }
for i = 1, 3 do life.place{ id = 'h' .. i, kind = 'home', at = {-40 - 10 * i, 10, 15}, inside = true } end
life.person{ id = 'zhou', name = '老周', code = 'people/zhou', home = 'h1', money = 5, nature = { tact = 0, social = .6 } }
life.habit('zhou', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'tavern', doing = 'drink' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'tie', name = '老铁', code = 'people/tie', home = 'h2', work = 'smithy', money = 2, nature = { temper = .9, proud = .9 } }
life.habit('tie', { { from = 7, at = 'work', doing = 'work' }, { from = 18, at = 'tavern', doing = 'drink' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'boy', name = '阿海', code = 'people/boy', home = 'h3', nature = { social = .5 } }
life.habit('boy', { { from = 7, at = 'smithy', doing = 'rest' }, { from = 18, at = 'tavern', doing = 'drink' }, { from = 22, at = 'home', doing = 'sleep' } })
life.owes('tie', 'zhou', 28, '面包账')
life.bond('zhou', 'tie', .4, '老邻居')
life.bond('boy', 'zhou', .4, '常见')
life.bond('boy', 'tie', .4, '常见')
life.plan('zhou', { kind = 'collect', who = 'tie', why = '面包账' })
";

        const double Morning = 4 * LifeWorld.Hour;

        /// <summary>Answers by a script, counting what it was asked (from any thread); slow when told to.</summary>
        sealed class ScriptMind : IMindModel
        {
            public int DelayMs;
            public readonly List<MindAsk> Asked = new List<MindAsk>();
            public string Name => "script";

            public async Task<MindReply> AskAsync(MindAsk ask, CancellationToken cancel)
            {
                lock (Asked)
                    Asked.Add(ask);
                if (DelayMs > 0)
                    await Task.Delay(DelayMs, cancel).ConfigureAwait(false);
                return new MindReply { Text = Answer(ask), Model = Name };
            }

            static string Answer(MindAsk ask) => ask.Kind switch
            {
                "talk" => ask.Who == "zhou" ? "{\"think\":\"\",\"say\":\"老铁，那笔面包账。\",\"anger\":0.3,\"act\":{\"kind\":\"none\"},\"end\":false}"
                    : "{\"think\":\"\",\"say\":\"过三天给你。\",\"anger\":0.2,\"act\":{\"kind\":\"promise\",\"amount\":0,\"days\":3},\"end\":true}",
                "interview" => "我欠老周的。",
                "voice" => "{\"answers\":[\"嗯\"]}",
                _ => "{\"self\":\"照常\",\"concerns\":[],\"views\":[],\"day\":[]}",
            };
        }

        static LifeWorld World(IReadOnlyList<LifeDeed> deeds)
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            var world = new LifeWorld(town, 1, Morning);
            foreach (var d in deeds)
                world.PlayerDo(d.Kind, d.Who, d.Detail, d.Time, d.Reply);
            return world;
        }

        static string Said(LifeWorld w, double until) => string.Join("\n", w.Events.Where(e => e.Time <= until).Select(e => $"{e.Time:0.###} {e.Kind} {e.Person} {e.Other} {e.Place} {e.Doing} {e.Why}"));

        /// <summary>Frames of the game: a real `frame` seconds each at `pace`, until the shown world reaches `until` (or a real minute passes).</summary>
        static void Watch(MindAhead ahead, double until, double pace, double frame = .5, Action<MindAhead> each = null)
        {
            var clock = Stopwatch.StartNew();
            while (ahead.Shown.Now < until && clock.Elapsed.TotalSeconds < 60)
            {
                ahead.Step(frame, Math.Min(pace, (until - ahead.Shown.Now) / frame), true);
                each?.Invoke(ahead);
                Thread.Sleep(1);
            }
            Assert.That(ahead.Shown.Now, Is.GreaterThanOrEqualTo(until - 1e-6), "the shown world got there");
        }

        [Test]
        public void TheShownWorldLivesAsOneWorldWouldAndEachQuestionIsAskedOnce()
        {
            var model = new ScriptMind();
            using var ahead = new MindAhead(World(Array.Empty<LifeDeed>()), null, model, new MindLog(), Morning, Morning);
            string problems = "";
            ahead.Problem += p => problems += p + "\n";
            double until = LifeWorld.Day + 6 * LifeWorld.Hour;
            Watch(ahead, until, 600);
            Assert.That(problems, Is.Empty);
            Assert.That(ahead.Stats.Diverged, Is.Zero, "the two worlds never went apart");
            Assert.That(ahead.Stats.AskedHere, Is.Zero, "the shown world asked nothing itself");
            // Nothing asked twice: the shown world took everything from the record.
            var keys = model.Asked.Select(MindLog.KeyOf).ToList();
            Assert.That(keys.Distinct().Count(), Is.EqualTo(keys.Count));
            Assert.That(model.Asked.Any(a => a.Kind == "talk"), Is.True);
            Assert.That(model.Asked.Any(a => a.Kind == "night" && a.Day == 1), Is.True);
            // The same days as one world living them with the same answers.
            var one = World(Array.Empty<LifeDeed>());
            var oneMinds = new MindTown(one, new ScriptMind());
            oneMinds.VoicesAsync().GetAwaiter().GetResult();
            oneMinds.LiveAsync(ahead.Shown.Now).GetAwaiter().GetResult();
            Assert.That(Said(ahead.Shown, ahead.Shown.Now), Is.EqualTo(Said(one, ahead.Shown.Now)));
            Assert.That(ahead.Shown.Talks.Single(t => t.Kind == "collect").Lines.Select(l => l.Text), Is.EqualTo(new[] { "老铁，那笔面包账。", "过三天给你。" }));
        }

        // The same three in a hard winter, in two stone houses and a tavern with hearths, firewood for sale (the world's physics, W5).
        const string Winter = @"
life.calendar{ week = 7, rest = 7, season = 9, starts = 'winter' }
life.weather{ clear = 1, warmth = { winter = -6 }, swing = 4 }
life.place{ id = 'square', name = '广场', kind = 'square', at = {22, 24, 2} }
life.place{ id = 'tavern', name = '酒馆', kind = 'tavern', at = {12, 22, 2}, open = {11, 24}, inside = true, building = 'b3', keeper = 'wang' }
life.place{ id = 'h1', name = '周家', kind = 'home', at = {12, 12, 2}, inside = true, building = 'b1' }
life.place{ id = 'h2', name = '铁家', kind = 'home', at = {32, 12, 2}, inside = true, building = 'b2' }
life.person{ id = 'zhou', name = '老周', code = 'people/zhou', home = 'h1', money = 5, nature = { tact = 0, social = .6 } }
life.habit('zhou', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'tavern', doing = 'drink' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'tie', name = '老铁', code = 'people/tie', home = 'h2', money = 2, nature = { temper = .9, proud = .9 } }
life.habit('tie', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'tavern', doing = 'drink' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'wang', name = '王掌柜', code = 'people/wang', home = 'h1', work = 'tavern', money = 30 }
life.habit('wang', { { from = 10, at = 'work', doing = 'work' }, { from = 23, at = 'home', doing = 'sleep' } })
life.goods{ id = 'wood', name = '柴', price = .5, fuel = true }
life.goods{ id = 'ale', name = '酒', price = 1 }
life.trade{ who = 'wang', sells = { 'ale', 'wood' }, keep = { ale = 40, wood = 60 } }
life.larder('h1', { wood = 6 })
life.larder('h2', { wood = 2 })
life.owes('tie', 'zhou', 28, '面包账')
life.bond('zhou', 'tie', .4, '老邻居')
life.plan('zhou', { kind = 'collect', who = 'tie', why = '面包账' })
";

        static GenerationGame.WorldCells.CellGrid WinterCells()
        {
            var grid = new GenerationGame.WorldCells.CellGrid(GenerationGame.WorldCells.CellMaterials.Common(), 0, 0, 0, 48, 32, 16);
            grid.GroundUnder((x, y) => 2);
            int stone = grid.Materials.IndexOf("stone");
            foreach (var (x, y) in new[] { (10, 10), (30, 10), (10, 20) })
                for (int k = 2; k < 5; ++k)
                {
                    for (int j = y; j < y + 5; ++j)
                    {
                        grid.SetFace(x - 1, j, k, GenerationGame.WorldCells.CellFace.East, 0, stone);
                        grid.SetFace(x + 4, j, k, GenerationGame.WorldCells.CellFace.East, 0, stone);
                    }
                    for (int i = x; i < x + 5; ++i)
                    {
                        grid.SetFace(i, y - 1, k, GenerationGame.WorldCells.CellFace.North, 0, stone);
                        grid.SetFace(i, y + 4, k, GenerationGame.WorldCells.CellFace.North, 0, stone);
                        if (k == 4)
                            for (int j = y; j < y + 5; ++j)
                                grid.SetFace(i, j, k, GenerationGame.WorldCells.CellFace.Up, 0, stone);
                    }
                }
            grid.Settle();
            return grid;
        }

        static readonly GenerationGame.WorldCells.CellGrid WinterGrid = WinterCells();

        static LifeWorld WinterWorld(IReadOnlyList<LifeDeed> deeds)
        {
            var town = LifeCode.Evaluate(Winter, out string error);
            Assert.That(error, Is.Empty);
            var world = new LifeWorld(town, 1, Morning);
            world.UseCells(WinterGrid, new List<LifeHearth>
            {
                new LifeHearth { Building = "b1", X = 10.5, Y = 13.5, Z = 2.1 }, new LifeHearth { Building = "b2", X = 30.5, Y = 13.5, Z = 2.1 },
                new LifeHearth { Building = "b3", X = 10.5, Y = 23.5, Z = 2.1 },
            });
            foreach (var d in deeds)
                world.PlayerDo(d.Kind, d.Who, d.Detail, d.Time, d.Reply);
            return world;
        }

        [Test]
        public void WithTheWorldsPhysicsTheShownWorldStillLivesAsOneWorldWould()
        {
            // The lead world and the shown one each keep their own heat over the one grid: they must not go apart (every question after
            // a parting would be asked again, and paid for).
            var model = new ScriptMind();
            using var ahead = new MindAhead(WinterWorld(Array.Empty<LifeDeed>()), null, model, new MindLog(), Morning, Morning);
            string problems = "";
            ahead.Problem += p => problems += p + "\n";
            double until = LifeWorld.Day + 6 * LifeWorld.Hour;
            Watch(ahead, until, 600);
            Assert.That(problems, Is.Empty);
            Assert.That(ahead.Stats.Diverged, Is.Zero, "the two worlds never went apart");
            Assert.That(ahead.Stats.AskedHere, Is.Zero, "the shown world asked nothing itself");
            var one = WinterWorld(Array.Empty<LifeDeed>());
            var oneMinds = new MindTown(one, new ScriptMind());
            oneMinds.VoicesAsync().GetAwaiter().GetResult();
            oneMinds.LiveAsync(ahead.Shown.Now).GetAwaiter().GetResult();
            Assert.That(Said(ahead.Shown, ahead.Shown.Now), Is.EqualTo(Said(one, ahead.Shown.Now)));
            var tie = ahead.Shown.StateOf("tie");
            TestContext.Out.WriteLine($"day 2 06:00: hearths {ahead.Shown.Hearths}; 老铁 cold {tie.Cold:0.00}; wood at 周家 {ahead.Shown.WoodAt("h1"):0.0}, 铁家 {ahead.Shown.WoodAt("h2"):0.0}");
            Assert.That(ahead.Shown.CellHeat.Held, Is.GreaterThan(0), "the hearths warmed the cells");
            Assert.That(one.CellHeat.ExcessAt(12, 12, 3), Is.EqualTo(ahead.Shown.CellHeat.ExcessAt(12, 12, 3)), "the same heat in both");
        }

        [Test]
        public void WhatThePlayerDidBeginsTheLeadAgainAndWhatItDidNotTouchIsTakenFromTheRecord()
        {
            var model = new ScriptMind();
            // A lead a day ahead: it has thought the first night through before the player does anything.
            using var ahead = new MindAhead(World(Array.Empty<LifeDeed>()), null, model, new MindLog(), Morning, Morning, new MindAheadOptions { Ahead = LifeWorld.Day });
            Watch(ahead, 12 * LifeWorld.Hour, 600);
            var clock = Stopwatch.StartNew();
            while (ahead.Lead < LifeWorld.Day + 5 * LifeWorld.Hour && clock.Elapsed.TotalSeconds < 30)
            {
                ahead.Step(.05, 0, false);
                Thread.Sleep(5);
            }
            Assert.That(model.Asked.Count(a => a.Kind == "night" && a.Day == 1), Is.EqualTo(3), "the first night asked of all three");
            // The player bumps into the boy: only he has it on his mind.
            ahead.Shown.PlayerDo("bump", "boy");
            ahead.Replan();
            Watch(ahead, LifeWorld.Day + 6 * LifeWorld.Hour, 600);
            Assert.That(ahead.Stats.Replans, Is.EqualTo(1));
            Assert.That(ahead.Stats.Diverged, Is.Zero);
            var lead = ahead.LeadMinds;
            Assert.That(lead.Reused, Is.GreaterThan(0), "questions that came out the same were not asked again");
            Assert.That(lead.Asked, Is.GreaterThan(0), "the boy's were");
            // The boy's night is asked again (he has it on his mind); in a town of three the news reaches the others too.
            Assert.That(model.Asked.Count(a => a.Kind == "night" && a.Who == "boy" && a.Day == 1), Is.EqualTo(2));
        }

        [Test]
        public void ThePersonPanelShowsWhoTheyAreWhatTheyOweAndWhatTheyThought()
        {
            using var ahead = new MindAhead(World(Array.Empty<LifeDeed>()), null, new ScriptMind(), new MindLog(), Morning, Morning);
            Watch(ahead, LifeWorld.Day + 10 * LifeWorld.Hour, 600);
            var card = ahead.ShownMinds.Card("tie");
            Assert.That(card.Name, Is.EqualTo("老铁"));
            Assert.That(card.Where, Is.Not.Empty);
            Assert.That(card.Debts, Has.Some.Contains("老周"), string.Join(" / ", card.Debts));
            Assert.That(card.Night, Is.EqualTo("照常"), "last night's thinking");
            Assert.That(card.Memories, Has.Some.Contains("讨"), "the debt asked for yesterday");
            Assert.That(ahead.ShownMinds.Card("nobody"), Is.Null);
        }

        [Test]
        public void WhatThePlayerDoesIsDoneOnceInTheShownWorld()
        {
            using var ahead = new MindAhead(World(Array.Empty<LifeDeed>()), null, new ScriptMind(), new MindLog(), Morning, Morning);
            Watch(ahead, 9 * LifeWorld.Hour, 600);
            var talk = ahead.Shown.PlayerDo("chat", "boy");
            Assert.That(talk, Is.Not.Null);
            int heard = 0;
            ahead.Shown.Happened += e => { if (e.Kind == LifeEvent.Kinds.Talk && e.Talk.A == LifeWorld.PlayerId) ++heard; };
            for (int i = 0; i < 3; ++i)
            {
                ahead.Step(.5, 0, false);
                Thread.Sleep(20);
            }
            ahead.Replan();
            Watch(ahead, 11 * LifeWorld.Hour, 600);
            Assert.That(ahead.Shown.Talks.Count(t => t.A == LifeWorld.PlayerId && t.Kind == "chat"), Is.EqualTo(1));
            Assert.That(heard, Is.Zero, "not done again after");
        }

        [Test]
        public void AnInterviewIsAskedByTheShownWorldItself()
        {
            var model = new ScriptMind();
            using var ahead = new MindAhead(World(Array.Empty<LifeDeed>()), null, model, new MindLog(), Morning, Morning);
            Watch(ahead, 9 * LifeWorld.Hour, 600);
            var answer = ahead.ShownMinds.InterviewAsync("tie", "你欠谁的钱？");
            var clock = Stopwatch.StartNew();
            while (!answer.IsCompleted && clock.Elapsed.TotalSeconds < 10)
            {
                ahead.Step(.05, 0, false);
                Thread.Sleep(5);
            }
            Assert.That(answer.Result, Does.Contain("老周"));
            Assert.That(ahead.Stats.AskedHere, Is.EqualTo(1));
            Assert.That(ahead.Stats.Diverged, Is.Zero);
        }

        [Test]
        public void WithASlowModelTheClockStopsRatherThanGoPastTheLead()
        {
            var model = new ScriptMind { DelayMs = 40 };
            using var ahead = new MindAhead(World(Array.Empty<LifeDeed>()), null, model, new MindLog(), Morning, Morning, new MindAheadOptions { Parallel = 1, Wait = .5 });
            // A game hour a real second: the first night (three questions, one at a time) and the talk keep the lead short.
            Watch(ahead, LifeWorld.Day + 5 * LifeWorld.Hour, 3600, each: a =>
            {
                if (!double.IsNegativeInfinity(a.Lead))
                    Assert.That(a.Shown.Now, Is.LessThanOrEqualTo(a.Lead + 1e-6), "never past the lead");
            });
            Assert.That(ahead.Stats.Stopped, Is.GreaterThan(0));
            Assert.That(ahead.Stats.AskedHere, Is.Zero, "a lead getting answers is waited for, however slow");
            Assert.That(ahead.Stats.StoppedSeconds, Is.GreaterThan(0));
            Assert.That(ahead.Stats.Diverged, Is.Zero);
        }
    }
}
