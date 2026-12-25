using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GenerationGame.WorldCells;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>
    /// A world's state written and read back (Docs/WorldSave_Plan_20261211.md 11): read back at any moment and lived on, it is the
    /// world lived on without stopping, to the last line of what happens and the last bit of its state.
    /// </summary>
    public class LifeSaveTests
    {
        /// <summary>What a world wrote (its text, and its heat when it has cells).</summary>
        public sealed class Written
        {
            public string State;
            public byte[] Heat;
        }

        public static Written Write(LifeWorld world)
        {
            var text = new StringWriter();
            var heat = new MemoryStream();
            world.SaveState(text, heat);
            return new Written { State = text.ToString(), Heat = heat.ToArray() };
        }

        public static LifeWorld Read(LifeTown town, Written w, CellGrid cells = null) =>
            LifeWorld.LoadState(town, new StringReader(w.State), null, 1, cells, cells != null ? new MemoryStream(w.Heat) : null);

        static string Line(LifeEvent e) => $"{e.Time:R} {e.Kind} {e.Person} {e.Other} {e.Place} {e.Doing} {e.Why}"
            + (e.Talk != null ? $" | {e.Talk.Kind} {e.Talk.Outcome} {e.Talk.A} {e.Talk.B} {string.Join("/", e.Talk.Lines.Select(l => l.Who + ":" + l.Text))}" : "");

        /// <summary>
        /// Lives `make`'s world to `end`, stopping at each of `moments`: written there (twice the same), read back (and written again,
        /// the same), then the one read back lived to the next moment beside it, to the same events and the same state. The first
        /// difference fails the test with where it is.
        /// </summary>
        public static void Check(LifeTown town, Func<LifeWorld> make, IEnumerable<double> moments, double end, CellGrid cells = null, Action<LifeWorld, double> before = null)
        {
            var world = make();
            var marks = moments.Where(t => t < end).OrderBy(t => t).ToList();
            int compared = 0;
            for (int i = 0; i < marks.Count; ++i)
            {
                double t = marks[i], next = i + 1 < marks.Count ? marks[i + 1] : end;
                before?.Invoke(world, t);
                world.Advance(t);
                var written = Write(world);
                Assert.That(Write(world).State, Is.EqualTo(written.State), $"written twice at {Clock(t)}");
                var back = Read(town, written, cells);
                var again = Write(back);
                Same(written.State, again.State, $"read back at {Clock(t)}");
                Assert.That(again.Heat, Is.EqualTo(written.Heat), $"the heat read back at {Clock(t)}");
                // Lived on side by side to the next moment.
                int from = world.Events.Count, kept = back.Events.Count;
                before?.Invoke(back, t);
                world.Advance(next);
                back.Advance(next);
                var mine = world.Events.Skip(from).Select(Line).ToList();
                var theirs = back.Events.Skip(kept).Select(Line).ToList();
                for (int k = 0; k < Math.Max(mine.Count, theirs.Count); ++k)
                    Assert.That(k < theirs.Count ? theirs[k] : "(nothing)", Is.EqualTo(k < mine.Count ? mine[k] : "(nothing)"),
                        $"read back at {Clock(t)}, the {k + 1}th thing to happen after");
                var a = Write(world);
                Same(a.State, Write(back).State, $"read back at {Clock(t)} and lived to {Clock(next)}");
                Assert.That(Write(back).Heat, Is.EqualTo(a.Heat), $"the heat, read back at {Clock(t)} and lived to {Clock(next)}");
                compared += mine.Count;
            }
            TestContext.Out.WriteLine($"{marks.Count} moments, {compared} things happened after them the same; the state at the end {Write(world).State.Length / 1024} KB");
        }

        static string Clock(double t) => $"day {LifeWorld.DayOf(t) + 1} {LifeLog.Clock(t)}";

        // Two states the same, or the first line where they are not.
        static void Same(string expected, string actual, string what)
        {
            if (expected == actual)
                return;
            var a = expected.Split('\n');
            var b = actual.Split('\n');
            int i = 0;
            while (i < a.Length && i < b.Length && a[i] == b[i])
                ++i;
            string around = string.Join("\n", a.Skip(Math.Max(0, i - 12)).Take(14));
            Assert.Fail($"{what}: line {i + 1} differs:\n  was  {(i < a.Length ? a[i].Trim() : "(end)")}\n  now  {(i < b.Length ? b[i].Trim() : "(end)")}\nbefore it:\n{around}");
        }

        static IEnumerable<double> Every(double from, double to, double step)
        {
            for (double t = from; t < to; t += step)
                yield return t;
        }

        [Test]
        public void ATradingTownReadBackAnywhereLivesOnTheSame()
        {
            // The baker, the fisher and his wife, the old man; a ship every other day; what the god and the player do in the middle.
            var town = LifeCode.Evaluate(LifeExperimentTests.Town, out string error);
            Assert.That(error, Is.Empty);
            LifeWorld Make()
            {
                var w = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
                Assert.That(w.Happen("weather", new LifeHappening { Who = "storm", Days = .5 }, out string p1, LifeWorld.Day + 4 * LifeWorld.Hour), Is.True, p1);
                Assert.That(w.Happen("sick", new LifeHappening { Who = "old", Days = 1 }, out string p2, 2 * LifeWorld.Day + 9 * LifeWorld.Hour), Is.True, p2);
                Assert.That(w.Happen("newcomer", new LifeHappening { Like = "hai", Name = "阿新" }, out string p3, 2 * LifeWorld.Day + 11 * LifeWorld.Hour), Is.True, p3);
                Assert.That(w.Happen("festival", new LifeHappening(), out string p4, 3 * LifeWorld.Day + 8 * LifeWorld.Hour), Is.True, p4);
                Assert.That(w.Happen("money", new LifeHappening { Who = "old", Amount = 12 }, out string p5, 3 * LifeWorld.Day + 15 * LifeWorld.Hour), Is.True, p5);
                w.PlayerDo("payfor", "old", "", 1 * LifeWorld.Day + 18.5 * LifeWorld.Hour);
                return w;
            }
            // Every five hours and a quarter, so the moments fall at every hour of the day over the days.
            Check(town, Make, Every(5 * LifeWorld.Hour, 6 * LifeWorld.Day, 5.25 * LifeWorld.Hour), 6 * LifeWorld.Day);
        }

        [Test]
        public void ATownWithItsPhysicsReadBackAnywhereLivesOnTheSame()
        {
            // The cold town: two stone houses with hearths, firewood to buy, a winter night.
            var town = LifeCode.Evaluate(LifeColdTests.Town, out string error);
            Assert.That(error, Is.Empty);
            var cells = LifeColdTests.Cells();
            LifeWorld Make()
            {
                var w = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
                w.UseCells(cells, LifeColdTests.Hearths);
                return w;
            }
            Check(town, Make, Every(4.75 * LifeWorld.Hour, 3 * LifeWorld.Day, 3.4 * LifeWorld.Hour), 3 * LifeWorld.Day, cells);
        }

        [Test]
        public void HeatKeptByAnotherVersionIsBegunAgainAndTheWorldGoesOn()
        {
            var town = LifeCode.Evaluate(LifeColdTests.Town, out string error);
            Assert.That(error, Is.Empty);
            var cells = LifeColdTests.Cells();
            var w = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            w.UseCells(cells, LifeColdTests.Hearths);
            w.Advance(20 * LifeWorld.Hour);
            var written = Write(w);
            // What the heat of an older version began with: not this one's.
            var old = new MemoryStream();
            using (var bw = new BinaryWriter(old, System.Text.Encoding.UTF8, true))
                bw.Write("GGHEAT2");
            Assert.That(() => LifeWorld.LoadState(town, new StringReader(written.State), null, 1, cells, new MemoryStream(old.ToArray())),
                Throws.TypeOf<InvalidDataException>(), "read with its cells, the heat is part of the state");
            var back = LifeWorld.LoadState(town, new StringReader(written.State));
            Assert.That(back.HadCells, Is.True);
            Assert.That(back.UseCellsAgain(cells, LifeColdTests.Hearths, new MemoryStream(old.ToArray())), Is.False, "the game's way: begun now");
            back.Advance(26 * LifeWorld.Hour);
            Assert.That(back.CellHeat, Is.Not.Null);
            Assert.That(back.UseCellsAgain(cells, LifeColdTests.Hearths, new MemoryStream(written.Heat)), Is.True, "this version's heat goes on as it was");
        }

        [Test]
        public void AStateFromALaterVersionIsRefused()
        {
            var town = LifeCode.Evaluate(LifeColdTests.Town, out string error);
            var w = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            string text = Write(w).State.Replace($"\"Version\": {LifeWorld.StateVersion}", $"\"Version\": {LifeWorld.StateVersion + 1}");
            Assert.That(() => LifeWorld.LoadState(town, new StringReader(text)), Throws.TypeOf<InvalidDataException>());
        }
    }
}
