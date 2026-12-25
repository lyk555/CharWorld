using System.Collections.Generic;
using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>
    /// Grudges and the pace of making up, kept by the world (Docs/SocialSim_Architecture_20261204.md 4.1, LifeFeelings), on the town of
    /// LifeTalkTests: the baker presses the smith for a debt in the tavern, they fall out, later someone makes it up and an apology is taken.
    /// </summary>
    public class LifeFeelingsTests
    {
        static LifeWorld World(bool feelings)
        {
            var town = LifeCode.Evaluate(LifeTalkTests.Town, out string error);
            Assert.That(error, Is.Empty);
            return new LifeWorld(town, 1, 4 * LifeWorld.Hour) { Feelings = feelings };
        }

        static string Talked(LifeWorld world) => string.Join("\n", world.Talks.Select(t => $"{LifeLog.Clock(t.Time)} {LifeWorld.DayOf(t.Time) + 1} {t.Kind} {t.Outcome} {t.A} {t.B}"));

        [Test]
        public void AQuarrelLeavesGrudgesThatTakeDaysAndAKindWordOnlyTakesTheEdgeOff()
        {
            var world = World(true);
            // At every talk between the two: how long the smith's grudge has left and how close he feels, as it stands after it.
            var seen = new List<(LifeTalk Talk, double Sore, double Close)>();
            world.Happened += e =>
            {
                if (e.Kind == LifeEvent.Kinds.Talk && (e.Talk.A == "tie" && e.Talk.B == "zhou" || e.Talk.A == "zhou" && e.Talk.B == "tie" || e.Talk.Kind == "makeup" && e.Talk.Detail.Length > 0))
                    seen.Add((e.Talk, world.SoreDays("tie", "zhou"), world.StateOf("tie").Close("zhou")));
            };
            world.Advance(14 * LifeWorld.Day);
            int q = seen.FindIndex(x => x.Talk.Outcome == "quarrel");
            Assert.That(q, Is.GreaterThanOrEqualTo(0), Talked(world));
            Assert.That(seen[q].Sore, Is.GreaterThanOrEqualTo(3), "shamed in front of people, hot-tempered: days");

            // The first kind word after it (an apology taken, or someone making it up) while the grudge was warm: a little closer, the
            // grudge cut short, not on terms outright.
            int k = seen.FindIndex(q + 1, x => x.Talk.Outcome == "accepted" || x.Talk.Outcome == "softened");
            Assert.That(k, Is.GreaterThan(q), Talked(world));
            var before = seen[k - 1];
            double left = before.Sore - (seen[k].Talk.Time - before.Talk.Time) / LifeWorld.Day;
            TestContext.Out.WriteLine($"quarrel {LifeLog.Clock(seen[q].Talk.Time)} sore {seen[q].Sore:0.00}; kind word {seen[k].Talk.Kind} {seen[k].Talk.Outcome} day {LifeWorld.DayOf(seen[k].Talk.Time) + 1}: left {left:0.00} -> {seen[k].Sore:0.00}, close {before.Close:0.00} -> {seen[k].Close:0.00}");
            if (left > 0)
            {
                Assert.That(seen[k].Sore, Is.LessThan(left - 1e-6), "halved");
                Assert.That(seen[k].Close - before.Close, Is.LessThanOrEqualTo(LifeWorld.EdgeOff + .05), "only the edge off");
            }
            else
                Assert.Pass("the grudge had cooled by then: nothing to slow");
        }

        [Test]
        public void LeaningWarmerWhileAGrudgeIsWarmDoesNotMoveThem()
        {
            var first = World(true);
            first.Advance(14 * LifeWorld.Day);
            var quarrel = first.Talks.First(t => t.Outcome == "quarrel" && t.A == "zhou" && t.B == "tie");
            var world = World(true);
            world.Advance(quarrel.Time + quarrel.Seconds + LifeWorld.Minute);
            Assert.That(world.SoreDays("tie", "zhou"), Is.GreaterThan(1));
            double close = world.StateOf("tie").Close("zhou");
            world.Regard("tie", "zhou", 1, "想想也不全怪他");
            Assert.That(world.StateOf("tie").Close("zhou"), Is.EqualTo(close), "not yet");
            Assert.That(world.StateOf("tie").Bonds["zhou"].Why, Is.EqualTo("想想也不全怪他"), "the words are his");
            world.Regard("tie", "zhou", -1, "越想越气");
            Assert.That(world.StateOf("tie").Close("zhou"), Is.EqualTo(close - LifeWorld.RegardStep).Within(1e-9), "colder, a step");
        }

        [Test]
        public void WithoutMindsNoGrudgesAreKeptAndTheTownIsAsItWas()
        {
            var world = World(false);
            world.Advance(14 * LifeWorld.Day);
            Assert.That(world.People.All(p => p.Sore.Count == 0), Is.True);
            Assert.That(world.Talks.Any(t => t.Outcome == "quarrel"), Is.True, Talked(world));
        }
    }
}
