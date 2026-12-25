using System;
using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>The player as a passenger of what comes by the clock, and what comes down out of the air.</summary>
    public class LifeLineRideTests
    {
        const string Town = @"
life.weather{ clear = 1 }
life.place{ id = 'a', name = '东站', kind = 'square', at = {0, 0, 0} }
life.place{ id = 'b', name = '西站', kind = 'square', at = {300, 0, 0} }
life.place{ id = 'h1', name = '王家', kind = 'home', at = {10, 20, 0}, inside = true }
life.person{ id = 'wang', name = '老王', code = 'people/wang', home = 'h1' }
life.habit('wang', { { from = 7, at = 'home', doing = 'home' }, { from = 22, at = 'home', doing = 'sleep' } })
life.line{ id = 'tram', vehicle = 'tram', name = '电车', stops = {'a', 'b'}, hours = {8}, stays = 5, fare = 1 }
life.line{ id = 'train', vehicle = 'train', name = '火车', at = 'a', every = 2, hours = {10}, stays = 20, fare = 3 }
life.line{ id = 'late', vehicle = 'train', name = '夜车', at = 'a', hours = {23.9}, stays = 20 }
life.thing{ id = 'plane', kind = 'aeroplane', name = '飞机', owner = 'wang', at = 'a' }
";
        const double Hour = LifeWorld.Hour, Minute = LifeWorld.Minute, Day = LifeWorld.Day;

        static LifeWorld At(double from)
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            var w = new LifeWorld(town, 3, from);
            w.PlayerAt("a");
            w.Advance(from + 1);
            return w;
        }

        static void Do(LifeWorld w, string kind, string who = "", string detail = "")
        {
            w.PlayerDo(kind, who, detail);
            w.Advance(w.Now + 1);
        }

        [Test]
        public void ATicketAlongTheTownIsPaidAndEndsWhenTheyGetOff()
        {
            var w = At(8 * Hour + Minute);
            var ticket = w.Ticket("line:tram");
            Assert.That(ticket.HasValue && !ticket.Value.Outward && ticket.Value.To == "西站", Is.True);
            double had = w.Player.Money;
            Do(w, LifeWorld.BoardDeed, "line:tram");
            Assert.That(w.PlayerLine, Is.EqualTo("line:tram"));
            Assert.That(had - w.Player.Money, Is.EqualTo(1).Within(1e-9));
            double leaves = w.LineTill("line:tram", w.Now);
            Assert.That(leaves, Is.EqualTo(8 * Hour + 5 * Minute).Within(5));
            w.Advance(leaves + 10);
            Assert.That(w.Ticket("line:tram"), Is.Null, "it is under way");
            w.Advance(w.LineTill("line:tram", w.Now) + 1);
            Assert.That(w.LineIs("line:tram", w.Now).Value.Stop, Is.EqualTo(1));
            Do(w, LifeWorld.AlightDeed);
            Assert.That(w.PlayerLine, Is.Empty);
        }

        [Test]
        public void OutOfTownAndBackWithTheNext()
        {
            var w = At(Day + 10 * Hour + Minute);
            Assert.That(w.Ticket("line:train").Value.Outward, Is.True);
            Do(w, LifeWorld.BoardDeed, "line:train");
            w.Advance(Day + 10 * Hour + 28 * Minute);
            Do(w, LifeWorld.AwayDeed);
            Assert.That(w.PlayerAway && w.PlayerResting, Is.True);
            Do(w, LifeWorld.WakeDeed);
            Assert.That(w.PlayerAway, Is.True, "nobody comes back before it does");
            w.Advance(3 * Day + 9.5 * Hour);
            Assert.That(w.PlayerAway, Is.True);
            w.Advance(3 * Day + 10 * Hour - 3 * Minute);
            Assert.That(w.PlayerAway, Is.False);
            Assert.That(w.PlayerLine, Is.EqualTo("line:train"));
            Assert.That(w.PlayerOutward, Is.False);
            Assert.That(w.LineIs("line:train", w.Now).Value.Stop, Is.EqualTo(-1), "it is coming in, with them");
        }

        [Test]
        public void NobodyRidesWithoutTheMoney()
        {
            var w = At(8 * Hour + Minute);
            w.Player.Money = .5;
            Do(w, LifeWorld.BoardDeed, "line:tram");
            Assert.That(w.PlayerLine, Is.Empty);
            Assert.That(w.Player.Money, Is.EqualTo(.5));
        }

        [Test]
        public void ALineUnderWayAtMidnightGoesOn()
        {
            var w = At(8 * Hour);
            Assert.That(w.LineIs("line:late", Day + 5 * Minute)?.Stop, Is.EqualTo(0));
            Assert.That(w.LineIs("line:late", Day + 20 * Minute)?.Stop, Is.EqualTo(1));
        }

        [Test]
        public void DownOutOfTheAirItIsBrokenAndTheyAreHurt()
        {
            var w = At(8 * Hour);
            w.Lend("plane", LifeWorld.PlayerId, Day);
            Do(w, LifeWorld.MountDeed, "plane");
            Assert.That(w.PlayerRide, Is.EqualTo("plane"));
            Do(w, LifeWorld.ShoveDeed, "plane", "30,5,0,90,crashed,14");
            Do(w, LifeWorld.GetDownDeed, "", "30,5,0,90,400");
            Assert.That(w.ThingWhy("plane"), Is.EqualTo(LifeWorld.Crashed));
            Assert.That(w.BittenOf(LifeWorld.PlayerId), Is.GreaterThan(.5));
            Assert.That(w.PlayerMayRide("plane"), Is.Not.Empty);
            Assert.That(w.Vehicle("plane").Body.To[0], Is.EqualTo(30).Within(.01));
        }
    }
}
