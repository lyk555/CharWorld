using System.IO;
using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>
    /// The town log kept a day to a file (Docs/WorldSave_Plan_20261211.md 14): written as the game would, across a save and a reading
    /// back, then read back in front of what the world has in memory, it is the town log of a world that never stopped.
    /// </summary>
    public class LifeJournalTests
    {
        [Test]
        public void TheDaysWrittenAndReadBackAreTheTownLogKeptAllAlong()
        {
            var town = LifeCode.Evaluate(LifeExperimentTests.Town, out string error);
            Assert.That(error, Is.Empty);
            LifeWorld Make()
            {
                var w = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
                Assert.That(w.Happen("sick", new LifeHappening { Who = "old", Days = 1 }, out string p, 2 * LifeWorld.Day + 9 * LifeWorld.Hour), Is.True, p);
                w.PlayerDo("payfor", "old", "", 1 * LifeWorld.Day + 18.5 * LifeWorld.Hour);
                return w;
            }
            double end = 6 * LifeWorld.Day, saved = 4.3 * LifeWorld.Day;
            string folder = TestTemp.Folder("journal");

            // Never stopped: the log as it is in memory.
            var whole = Make();
            whole.Advance(end);
            string expected = LifeLog.Write(whole, 0, 6) + LifeLog.Threads(whole);

            // The game's way: the days written now and then (each morning, say), the world saved, the game closed; read back and lived on,
            // its days written on.
            var first = Make();
            for (double t = LifeWorld.Day; t < saved; t += 1.37 * LifeWorld.Day)
            {
                first.Advance(t);
                LifeJournal.Write(folder, LifeJournal.Due(first, folder));
            }
            first.Advance(saved);
            LifeJournal.Write(folder, LifeJournal.Due(first, folder));
            var text = new StringWriter();
            first.SaveState(text);
            var back = LifeWorld.LoadState(town, new StringReader(text.ToString()));
            Assert.That(LifeWorld.DayOf(back.Events[0].Time), Is.GreaterThan(0), "the state keeps only its last days of what happened");
            for (double t = saved + .6 * LifeWorld.Day; t < end; t += .6 * LifeWorld.Day)
            {
                back.Advance(t);
                LifeJournal.Write(folder, LifeJournal.Due(back, folder));
            }
            back.Advance(end);
            LifeJournal.Write(folder, LifeJournal.Due(back, folder));

            Assert.That(LifeJournal.Days(folder), Is.EqualTo(Enumerable.Range(0, 6)));
            int read = LifeJournal.Into(back, folder);
            TestContext.Out.WriteLine($"{read} things of the days before read back; files {string.Join(", ", LifeJournal.Days(folder).Select(d => new FileInfo(LifeJournal.FileOf(folder, d)).Length / 1024 + " KB"))}");
            Assert.That(read, Is.GreaterThan(0));
            Assert.That(LifeLog.Write(back, 0, 6) + LifeLog.Threads(back), Is.EqualTo(expected));
        }
    }
}
