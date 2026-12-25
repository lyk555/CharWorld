using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>A planned day written as changes to the usual one (the night asks only for what is not as usual).</summary>
    public class LifeOverlayTests
    {
        static LifeHabitStep S(double from, string at, string doing) => new LifeHabitStep { From = from, At = at, Doing = doing };

        static string Day(System.Collections.Generic.IEnumerable<LifeHabitStep> day) => string.Join(" · ", day.Select(s => s.From + " " + s.At + " " + s.Doing));

        static readonly LifeHabitStep[] Usual = { S(5, "work", "work"), S(13, "home", "rest"), S(18, "home", "eat"), S(21, "home", "sleep") };

        [Test]
        public void AChangeFromOneHourToAnotherAndBackToTheUsual()
        {
            var day = LifeWorld.Overlay(Usual, new[] { (S(9.5, "tavern", "chat"), 11.0) });
            Assert.That(Day(day), Is.EqualTo("5 work work · 9.5 tavern chat · 11 work work · 13 home rest · 18 home eat · 21 home sleep"));
        }

        [Test]
        public void AChangeOverAUsualStepTakesItsPlaceAndTheUsualTakesUpAfter()
        {
            var day = LifeWorld.Overlay(Usual, new[] { (S(12, "church", "pray"), 15.0), (S(19, "tavern", "drink"), 23.0) });
            Assert.That(Day(day), Is.EqualTo("5 work work · 12 church pray · 15 home rest · 18 home eat · 19 tavern drink · 23 home sleep"));
        }

        [Test]
        public void WithoutAnEndItGoesOnToTheNextUsualStep()
        {
            var day = LifeWorld.Overlay(Usual, new[] { (S(14, "square", "walk"), double.NaN), (S(5, "home", "rest"), double.NaN) });
            Assert.That(Day(day), Is.EqualTo("5 home rest · 13 home rest · 14 square walk · 18 home eat · 21 home sleep"));
            Assert.That(Day(LifeWorld.Overlay(Usual, new (LifeHabitStep, double)[0])), Is.EqualTo(Day(Usual)), "no change: the usual day");
        }
    }
}
