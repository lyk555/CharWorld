using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GenerationGame.WorldLife;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>A line on its rails (life.line comes, goes, onward): through one land after another, with whoever sits in it.</summary>
    public class LifeRailsTests
    {
        const double Hour = LifeWorld.Hour, Minute = LifeWorld.Minute, Day = LifeWorld.Day;

        // The rails of the land: from the west straight, round a bend of 150 metres over the border at x = 500, and on to the north-east.
        static readonly double[][] Rails = Enumerable.Range(0, 81).Select(i => i * 10.0).Select(d => d < 300 ? new[] { 150 + d, 0.0 } : d < 500 ? Bend((d - 300) / 150) : On(Bend(200 / 150.0), 200 / 150.0, d - 500)).ToArray();
        static double[] Bend(double a) => new[] { 450 + 150 * Math.Sin(a), 150 - 150 * Math.Cos(a) };
        static double[] On(double[] p, double a, double d) => new[] { p[0] + Math.Cos(a) * d, p[1] + Math.Sin(a) * d };

        // Up to where they cross x = 500, and from there; the lands' middles are at x = 0 and 1000.
        static readonly double[] Border = Cross();
        static double[] Cross()
        {
            int i = Array.FindIndex(Rails, p => p[0] > 500);
            double[] a = Rails[i - 1], b = Rails[i];
            double k = (500 - a[0]) / (b[0] - a[0]);
            return new[] { 500, a[1] + (b[1] - a[1]) * k };
        }
        static readonly double[][] West = Rails.Where(p => p[0] < 500).Append(Border).ToArray(), East = Rails.Where(p => p[0] > 500).Prepend(Border).Select(p => new[] { p[0] - 1000, p[1] }).ToArray();
        static double Length(double[][] way) => way.Zip(way.Skip(1), Off).Sum();
        static double Off(double[] a, double[] b) => Math.Sqrt(Math.Pow(a[0] - b[0], 2) + Math.Pow(a[1] - b[1], 2));
        static string Lua(IEnumerable<double[]> way) => "{ " + string.Join(", ", way.Select(p => FormattableString.Invariant($"{{ {p[0]:R}, {p[1]:R} }}"))) + " }";
        static string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);

        // It leaves the one station at 8:20 and comes to the next at 9:00: forty minutes, shared as the way is.
        static readonly double Out = 40 * Length(West) / (Length(West) + Length(East)), In = 40 - Out;

        static string Station(string more) => @"
life.weather{ clear = 1 }
life.place{ id = 'st', name = '车站', kind = 'square', at = {150, 8, 0} }
life.place{ id = 'h1', name = '王家', kind = 'home', at = {10, 20, 0}, inside = true }
life.person{ id = 'wang', name = '老王', code = 'people/wang', home = 'h1' }
life.habit('wang', { { from = 7, at = 'home', doing = 'home' }, { from = 22, at = 'home', doing = 'sleep' } })
life.goods{ id = 'loaf', name = '面包', price = 3, food = true }
" + more;

        static readonly string A = Station($"life.line{{ id = 'up', vehicle = 'train', name = '早班火车', at = 'st', hours = {{ 8 }}, stays = 20, fare = 3, goes = {{ by = {Lua(West)}, takes = {N(Out)} }}, onward = {{ land = 'e1', line = 'on', name = '东站' }} }}");
        static readonly string B = Station($"life.line{{ id = 'on', vehicle = 'train', name = '早班火车', at = 'st', hours = {{ 9 }}, stays = 10, fare = 2, comes = {{ by = {Lua(East)}, takes = {N(In)} }}, goes = {{ by = {Lua(new[] { East[East.Length - 1], new[] { East[East.Length - 1][0] + 40, East[East.Length - 1][1] + 160 } })} }}, onward = {{ land = 'e2', line = 'last', name = '终点' }} }}");
        static readonly string C = Station("life.line{ id = 'last', vehicle = 'train', name = '早班火车', at = 'st', hours = { 10 }, stays = 30, comes = { by = { {-500, 0}, {150, 0} } } }");

        static LifeTown Town(string code)
        {
            var town = LifeCode.Evaluate(code, out string error);
            Assert.That(error, Is.Empty);
            return town;
        }

        static LifeWorld World(string code, double from) => new LifeWorld(Town(code), 1, from);

        static LifeWorld Again(string code, LifeWorld world)
        {
            var text = new StringWriter();
            world.SaveState(text, null);
            var town = Town(code);
            var again = LifeWorld.LoadState(town, new StringReader(text.ToString()));
            again.TakeTown(town);
            return again;
        }

        static void Do(LifeWorld w, string kind, string who = "", string detail = "")
        {
            w.PlayerDo(kind, who, detail);
            w.Advance(w.Now + 1);
        }

        // On by the clock as whoever runs a town goes: no further than the border with somebody aboard, and what becomes of them is done.
        static void To(LifeWorld w, double t, double step = Minute)
        {
            while (w.Now < Math.Min(t, w.PlayerTill) - 1e-6)
            {
                w.Advance(Math.Min(Math.Min(t, w.PlayerTill), w.Now + step));
                if (w.PlayerCarried() is string deed && deed.Length > 0)
                    w.PlayerDo(deed, "", "");
            }
        }

        // Aboard at the first station, at ten past eight.
        static LifeWorld Aboard()
        {
            var w = World(A, 8 * Hour);
            w.PlayerAt("st");
            w.Advance(8 * Hour + 10 * Minute);
            Do(w, LifeWorld.BoardDeed, "line:up");
            Assert.That(w.PlayerLine, Is.EqualTo("line:up"));
            return w;
        }

        // The parcel as the one who carries it hands it on (engine/towns.mjs over).
        static JObject Handed(JObject parcel, bool there = true)
        {
            var o = (JObject)parcel.DeepClone();
            if (o["line"] is JObject l)
                o["line"] = new JObject { ["line"] = there ? l["line"] : l["here"], ["naps"] = l["naps"], ["paid"] = l["paid"], ["back"] = !there };
            return o;
        }

        [Test]
        public void ALineWithoutRailsRunsAsEver()
        {
            var w = World(Station("life.line{ id = 'old', vehicle = 'train', name = '火车', at = 'st', hours = { 8 }, stays = 20, fare = 3 }"), 8 * Hour + Minute);
            var line = w.Town.Lines[0];
            Assert.That((line.Railed, line.Through, w.LineAt(line, 8 * Hour)), Is.EqualTo((false, false, ((double[], double)?)null)));
            Assert.That(w.LineNow(line, 8 * Hour - 12 * Minute - 1), Is.Null);
            Assert.That(w.LineNow(line, 8 * Hour - 3 * Minute).Value.Toward, Is.EqualTo(.75).Within(1e-9));
            Assert.That(w.LineNow(line, 8 * Hour + 26 * Minute), Is.EqualTo(((int, double, double)?)(1, .5, 26 * Minute)));
            Assert.That(w.LineNow(line, 8 * Hour + 32 * Minute + 1), Is.Null);
            w.PlayerAt("st");
            Assert.That(w.Ticket("line:old"), Is.EqualTo(((bool, string, double)?)(true, "", 6)), "out and back");
            Do(w, LifeWorld.BoardDeed, "line:old");
            Assert.That(double.IsInfinity(w.PlayerOver) && w.PlayerNext == null, Is.True);
            To(w, 8 * Hour + 25 * Minute);
            Assert.That(w.PlayerCarried(), Is.Empty);
            Assert.That(w.PlayerBound, Does.Contain("火车"));
            To(w, 8 * Hour + 27 * Minute);
            Assert.That(w.PlayerAway, Is.True);
        }

        [TestCase("comes = { { 0, 0 }, { 9, 0 } }", "comes is a table: comes = { by =")]
        [TestCase("comes = { way = { { 0, 0 }, { 9, 0 } } }", "comes has no such field: way; there are by, takes")]
        [TestCase("goes = { by = { { 0, 0 } } }", "goes.by is two points or more")]
        [TestCase("goes = { by = { { 0, 0 }, { 'x', 0 } } }", "goes.by: point 2 is not at(x, z)")]
        [TestCase("goes = { by = { { 0, 0 }, { 5, 0 }, { 5, 0 } } }", "goes.by: points 2 and 3 are the same, at(5, 0)")]
        [TestCase("goes = { by = { { 0, 0 }, { 5, 0 } }, takes = 0 }", "goes.takes is minutes")]
        [TestCase("comes = { by = { { 0, 0 }, { 50, 0 } } }, goes = { by = { { 60, 7 }, { 90, 0 } } }", "goes begins at at(60, -7), but comes ends at at(50, 0)")]
        [TestCase("point = { 50, 9 }, goes = { by = { { 50, 0 }, { 90, 0 } } }", "stand at at(50, 0), but point is at(50, -9)")]
        [TestCase("onward = { land = 'e1', line = 'on', name = '东站' }", "onward needs goes")]
        [TestCase("goes = { by = { { 0, 0 }, { 5, 0 } } }, onward = { line = 'on', name = '东站' }", "onward.land is the id of the land")]
        [TestCase("goes = { by = { { 0, 0 }, { 5, 0 } } }, onward = { land = '', name = '东站' }", "onward.line is the id of the line there")]
        [TestCase("goes = { by = { { 0, 0 }, { 5, 0 } } }, onward = { land = '../e1', line = 'on', name = '东站' }", "onward.land is the id of a land")]
        [TestCase("goes = { by = { { 0, 0 }, { 5, 0 } } }, onwards = 1", "no such field: onwards; there are id")]
        public void WhatIsWrittenWrongIsSaid(string written, string said)
        {
            Assert.That(LifeCode.Evaluate(Station("life.line{ id = 'up', vehicle = 'train', at = 'st', hours = { 8 }, " + written + " }"), out string error), Is.Null);
            Assert.That(error, Does.Contain(said).And.Contain("life.line"));
            LifeCode.Evaluate(Station("life.line{ id = 'up', vehicle = 'tram', stops = { 'st', 'h1' }, goes = { by = { { 0, 0 }, { 5, 0 } } } }"), out error);
            Assert.That(error, Does.Contain("one stop"));
        }

        [Test]
        public void ItFollowsItsRailsAndPointsTheWayItGoes()
        {
            var w = World(B, 6 * Hour);
            var line = w.Town.Lines[0];
            var way = line.Comes.By.Concat(line.Goes.By.Skip(1)).ToArray();
            double From(double[] p) => way.Zip(way.Skip(1), (a, b) =>
            {
                double l = Off(a, b), k = Math.Max(0, Math.Min(1, ((p[0] - a[0]) * (b[0] - a[0]) + (p[1] - a[1]) * (b[1] - a[1])) / l / l));
                return Off(p, new[] { a[0] + (b[0] - a[0]) * k, a[1] + (b[1] - a[1]) * k });
            }).Min();
            double begins = 9 * Hour - In * Minute, ends = 9 * Hour + 22 * Minute;
            Assert.That(w.LineAt(line, begins - 1), Is.Null);
            Assert.That(w.LineAt(line, ends + 1), Is.Null);
            (double[] At, double Face)? was = null;
            for (double t = begins + .001; t < ends; t += 6)
            {
                var (at, face) = w.LineAt(line, t).Value;
                Assert.That(From(at), Is.LessThan(.8), "on its rails");
                if (was is (double[] before, double turned))
                {
                    double gone = Off(at, before), turns = Math.Abs((face - turned + 540) % 360 - 180);
                    Assert.That(gone, Is.LessThan(6), "no leap");
                    Assert.That(turns, Is.LessThan(2.5), "nor a jerk");
                    if (gone > .5)
                        Assert.That(Math.Abs((Math.Atan2(at[1] - before[1], at[0] - before[0]) * 180 / Math.PI - face + 540) % 360 - 180), Is.LessThan(3), "its front first");
                    if (t > 9 * Hour + 6 && t < 9 * Hour + 10 * Minute)
                        Assert.That((gone, turns), Is.EqualTo((0.0, 0.0)), "it stands still");
                }
                was = (at, face);
            }
            Assert.That(Off(w.LineAt(line, begins + .001).Value.At, way[0]), Is.LessThan(.8), "it comes at the border");
            Assert.That(Off(w.LineAt(line, 9 * Hour).Value.At, East[East.Length - 1]), Is.LessThan(.5), "stands where its rails say");
            Assert.That(Off(was.Value.At, way[way.Length - 1]), Is.LessThan(2), "and is gone at the border");
        }

        [Test]
        public void AtTheBorderItIsTheSameTrain()
        {
            LifeWorld a = World(A, 6 * Hour), b = World(B, 6 * Hour);
            LifeRunLine from = a.Town.Lines[0], to = b.Town.Lines[0];
            double over = 8 * Hour + 20 * Minute + LifeWorld.LineGoes(from);
            Assert.That(9 * Hour - LifeWorld.LineComes(to), Is.EqualTo(over).Within(1e-6), "by the clock");
            var (at, face) = a.LineAt(from, over - .01).Value;
            var (there, turned) = b.LineAt(to, over + .01).Value;
            Assert.That(Off(at, new[] { there[0] + 1000, there[1] }), Is.LessThan(.6), "where it is");
            Assert.That(Math.Abs(face - turned), Is.LessThan(3), "which way it points");
            double Fast(LifeWorld w, LifeRunLine line, double t) => Off(w.LineAt(line, t).Value.At, w.LineAt(line, t + 6).Value.At);
            Assert.That(Fast(a, from, over - 7), Is.EqualTo(Fast(b, to, over + 1)).Within(.03).And.GreaterThan(1), "how fast it goes");
        }

        [Test]
        public void ATicketIsToTheNextStationWhereSomebodyLives()
        {
            var w = World(A, 8 * Hour);
            w.PlayerAt("st");
            w.Advance(8 * Hour + Minute);
            Assert.That(w.Ticket("line:up"), Is.EqualTo(((bool, string, double)?)(false, "东站", 3)));
            w.Town.Lines[0].Onward.Lives = false;
            Assert.That(w.Ticket("line:up"), Is.EqualTo(((bool, string, double)?)(true, "", 6)), "nobody there: out and back, as ever");
            var last = World(C, 10 * Hour);
            last.Advance(10 * Hour + Minute);
            Assert.That(last.LineIs("line:last", last.Now).Value.Stop, Is.EqualTo(0));
            Assert.That(last.Ticket("line:last"), Is.Null, "it goes no further");
        }

        [Test]
        public void OverTheBorderTheySitInItAndAllTheyHaveIsWithThem()
        {
            LifeWorld a = Aboard(), b = World(B, 8 * Hour), alone = Aboard();
            b.PlayerElsewhere();
            double had = a.Player.Money;
            a.Player.Stock["loaf"] = alone.Player.Stock["loaf"] = 2;
            Assert.That(a.PlayerCrosses(1, out string why), Is.Null);
            Assert.That(why, Does.Contain("早班火车"), "not before the border");
            To(a, 12 * Hour);
            Assert.That(a.PlayerAtBorder, Is.True);
            Assert.That(a.Now, Is.EqualTo(8 * Hour + (20 + Out) * Minute).Within(.1), "the clock stands there");
            Assert.That((a.PlayerLine, a.PlayerNext.Land), Is.EqualTo(("line:up", "e1")));
            // (Kept in the middle of it, and opened again: they sit there still.)
            a = Again(A, a);
            Assert.That((a.PlayerAtBorder, a.PlayerLine), Is.EqualTo((true, "line:up")));
            var parcel = a.PlayerCrosses(1, out why);
            Assert.That(why, Is.Empty);
            Assert.That((string)parcel["line"]["line"], Is.EqualTo("on"));
            Assert.That(a.PlayerNowhere && a.PlayerLine.Length == 0, Is.True);
            a.PlayerGone(1);
            b.Advance(a.Now);
            Assert.That(b.PlayerArrives(Handed(parcel)), Is.True);
            Assert.That((b.PlayerLine, b.PlayerOutward, b.PlayerResting), Is.EqualTo(("line:on", false, false)));
            Assert.That((a.Player.Money, b.Player.Money, b.Player.Stock["loaf"]), Is.EqualTo((0.0, had, 2.0)), "once, and all of it");
            Assert.That(b.PlayerArrives(Handed(parcel)), Is.False);
            Assert.That(b.PlayerCarried(), Is.Empty, "it comes in a moment");
            b = Again(B, b);
            To(b, 9 * Hour + Minute);
            Assert.That((b.PlayerLine, b.LineIs("line:on", b.Now).Value.Stop), Is.EqualTo(("line:on", 0)), "it stands at the station, and they may get off");
            // (As hungry and as tired as somebody who has been in one town all the while.)
            alone.Advance(b.Now);
            Assert.That(b.PlayerHunger, Is.EqualTo(alone.PlayerHunger).Within(1e-3));
            Assert.That(b.PlayerTiredness, Is.EqualTo(alone.PlayerTiredness).Within(1e-3));
            Do(b, LifeWorld.AlightDeed);
            Assert.That((b.PlayerLine, b.Player.Money), Is.EqualTo(("", had)));
        }

        [Test]
        public void WhatWasKeptBeforeThereWereRailsIsReadToo()
        {
            // The station as it was, straight in and back out again; somebody has got on, and it is kept without a word of what they paid.
            string before = Station("life.line{ id = 'up', vehicle = 'train', name = '早班火车', at = 'st', hours = { 8 }, stays = 20, fare = 3 }");
            var w = World(before, 8 * Hour);
            w.PlayerAt("st");
            w.Advance(8 * Hour + 10 * Minute);
            Do(w, LifeWorld.BoardDeed, "line:up");
            var text = new StringWriter();
            w.SaveState(text, null);
            var kept = JObject.Parse(text.ToString());
            Assert.That(kept.Descendants().OfType<JProperty>().Where(p => p.Name == "_playerPaid").ToList() is var paid && paid.Count == 1, Is.True);
            paid[0].Remove();
            foreach (string code in new[] { before, A })
            {
                var town = Town(code);
                var again = LifeWorld.LoadState(town, new StringReader(kept.ToString()));
                again.TakeTown(town);
                Assert.That((again.PlayerLine, again.Player.Money, again.Now), Is.EqualTo(("line:up", w.Player.Money, w.Now)));
                To(again, 8 * Hour + 26 * Minute);
                // (Sold as out and back: the line having got its rails meanwhile, it is out and back still.)
                Assert.That((again.PlayerAtBorder, again.PlayerNext), Is.EqualTo((false, (LifeLineOn)null)));
            }
        }

        [Test]
        public void TheyMayStayOnToTheEndOfItsRun()
        {
            LifeWorld b = World(B, 8 * Hour), c = World(C, 8 * Hour);
            b.PlayerElsewhere();
            c.PlayerElsewhere();
            var a = Aboard();
            To(a, 12 * Hour);
            b.Advance(a.Now);
            b.PlayerArrives(Handed(a.PlayerCrosses(1, out _)));
            double had = b.Player.Money;
            To(b, 12 * Hour);
            Assert.That(b.Now, Is.EqualTo(9 * Hour + 22 * Minute).Within(.1), "past the station, on to the next border");
            Assert.That(b.Player.Money, Is.EqualTo(had), "for the one ticket");
            // (Not at the same minute there: it is waited for.)
            c.Advance(9 * Hour + 45 * Minute);
            c.PlayerArrives(Handed(b.PlayerCrosses(2, out _)));
            Assert.That((c.PlayerLine, c.PlayerCarried()), Is.EqualTo(("line:last", "")));
            To(c, 9 * Hour + 59 * Minute);
            Assert.That(c.PlayerLine, Is.EqualTo("line:last"));
            To(c, 10 * Hour + Minute);
            Assert.That(c.PlayerLine, Is.Empty, "it goes no further: they are put off");
            Assert.That(c.Player.Money, Is.EqualTo(had));
        }

        [Test]
        public void WhoNapsIsWokenAtTheNextStation()
        {
            var a = Aboard();
            To(a, 8 * Hour + 21 * Minute);
            Do(a, LifeWorld.WaitDeed, "", LifeWorld.LineWaits);
            Assert.That((a.PlayerResting, a.RestWords), Is.EqualTo((true, "等到站")));
            // (The hours fly: a quarter of an hour at once.)
            To(a, 20 * Hour, 15 * Minute);
            Assert.That(a.PlayerAtBorder && a.PlayerResting, Is.True);
            var b = World(B, 8 * Hour);
            b.PlayerElsewhere();
            b.Advance(a.Now - 5);
            b.PlayerArrives(Handed(a.PlayerCrosses(1, out _)));
            Assert.That(b.PlayerResting, Is.True, "asleep over the border");
            while (b.PlayerResting && b.Now < 20 * Hour)
                b.Advance(Math.Min(b.PlayerTill, b.Now + 15 * Minute));
            Assert.That(b.Now, Is.EqualTo(9 * Hour).Within(1), "to the minute");
            Assert.That((b.PlayerWoke, b.PlayerLine), Is.EqualTo(("到站了", "line:on")));
        }

        [Test]
        public void WhereNobodyTakesThemTheyGetOffAtTheBorderWithTheirMoney()
        {
            var a = World(A, 8 * Hour);
            a.PlayerAt("st");
            double had = a.Player.Money;
            a.Advance(8 * Hour + 10 * Minute);
            Do(a, LifeWorld.BoardDeed, "line:up");
            Do(a, LifeWorld.PutOffDeed);
            Assert.That(a.PlayerLine, Is.EqualTo("line:up"), "at the border only");
            To(a, 12 * Hour);
            a.PlayerDo(LifeWorld.PutOffDeed, "", "");
            Assert.That((a.PlayerLine, a.Player.Money), Is.EqualTo(("", had)));
            Assert.That(double.IsInfinity(a.PlayerOver), Is.True, "the clock goes on");
            // Handed over and come back (the other town ended in the middle of it): in the same train.
            a = Aboard();
            To(a, 12 * Hour);
            a.PlayerArrives(Handed(a.PlayerCrosses(1, out _), false));
            Assert.That((a.PlayerLine, a.PlayerAtBorder), Is.EqualTo(("line:up", true)));
            // Over at a town that has no such line, or hours later: on foot.
            var parcel = Handed(a.PlayerCrosses(2, out _));
            foreach (string code in new[] { Station(""), Station("life.line{ id = 'on', vehicle = 'train', at = 'st', hours = { 9 }, stays = 20 }") })
            {
                var other = World(code, 8 * Hour);
                other.PlayerElsewhere();
                other.PlayerArrives(parcel);
                Assert.That((other.PlayerNowhere, other.PlayerLine), Is.EqualTo((false, "")));
            }
            var late = World(B, 14 * Hour);
            late.PlayerElsewhere();
            late.PlayerArrives(parcel);
            Assert.That(late.PlayerCarried(), Is.EqualTo(LifeWorld.AlightDeed));
        }

        [Test]
        public void TheOtherTownMayBeAheadByMinutes()
        {
            // (Hurrying, the one that follows is told of a clock that has stopped already.)
            var a = Aboard();
            To(a, 8 * Hour + 21 * Minute);
            Do(a, LifeWorld.WaitDeed, "", LifeWorld.LineWaits);
            To(a, 12 * Hour, 15 * Minute);
            var b = World(B, 8 * Hour);
            b.PlayerElsewhere();
            b.Advance(a.Now + 4 * Minute);
            Assert.That(b.LineIs("line:on", b.Now).Value.Stop, Is.EqualTo(-1), "it is over the border there");
            b.PlayerArrives(Handed(a.PlayerCrosses(1, out _)));
            for (int i = 0; i < 100 && b.PlayerResting; ++i)
                b.Advance(Math.Min(b.PlayerTill, b.Now + 15 * Minute));
            Assert.That((b.PlayerWoke, b.PlayerLine), Is.EqualTo(("到站了", "line:on")));
            Assert.That(b.Now, Is.EqualTo(9 * Hour).Within(1), "at the next station all the same");
        }

        [Test]
        public void WhoSetOutAndGotNowhereSitsInItStill()
        {
            var a = Aboard();
            To(a, 12 * Hour);
            a.PlayerCrosses(1, out _);
            Assert.That((string)a.PlayerCrosses(1, out _)["line"]?["line"], Is.EqualTo("on"), "said again, the same parcel again");
            Assert.That(a.PlayerTill, Is.EqualTo(a.Now), "the hours wait till it is known where they are");
            // The window broke off before the parcel was written down: they are here.
            a = Again(A, a);
            a.PlayerStayed();
            Assert.That((a.PlayerLine, a.PlayerAtBorder), Is.EqualTo(("line:up", true)));
            Assert.That((string)a.PlayerCrosses(1, out _)["line"]["line"], Is.EqualTo("on"));
            a.PlayerGone(1);
            Assert.That(a.PlayerTill, Is.GreaterThan(a.Now));
            // Another day they come back on foot.
            a.PlayerArrives(new JObject { ["n"] = 2, ["money"] = 5 });
            Assert.That(a.PlayerLine, Is.Empty);
        }

        [Test]
        public void WhatTheyPaidForAndDidNotGetIsGivenBackOnce()
        {
            double had = World(A, 8 * Hour).Player.Money;
            // Handed over and come back, and then nobody is there after all.
            var a = Aboard();
            To(a, 12 * Hour);
            a.PlayerArrives(Handed(a.PlayerCrosses(1, out _), false));
            a.PlayerDo(LifeWorld.PutOffDeed, "", "");
            Assert.That((a.PlayerLine, a.Player.Money), Is.EqualTo(("", had)));
            // Tired of waiting at the border.
            a = Aboard();
            To(a, 12 * Hour);
            a.PlayerDo(LifeWorld.AlightDeed, "", "");
            Assert.That((a.PlayerLine, a.Player.Money), Is.EqualTo(("", had)));
            a.PlayerDo(LifeWorld.PutOffDeed, "", "");
            Assert.That(a.Player.Money, Is.EqualTo(had));
            // No such line over there; or it has gone on without them.
            a = Aboard();
            To(a, 12 * Hour);
            var parcel = Handed(a.PlayerCrosses(1, out _));
            var other = World(Station(""), 8 * Hour);
            other.PlayerElsewhere();
            other.PlayerArrives(parcel);
            Assert.That((other.PlayerLine, other.Player.Money), Is.EqualTo(("", had)));
            var late = World(B, 14 * Hour);
            late.PlayerElsewhere();
            late.PlayerArrives(parcel);
            late.PlayerDo(late.PlayerCarried(), "", "");
            Assert.That((late.PlayerLine, late.Player.Money), Is.EqualTo(("", had)));
            // Brought to the next station, and put off at the border after it: that they did not pay for.
            var b = World(B, 8 * Hour);
            b.PlayerElsewhere();
            b.Advance(a.Now);
            b.PlayerArrives(parcel);
            To(b, 12 * Hour);
            Assert.That(b.PlayerAtBorder, Is.True);
            b.PlayerDo(LifeWorld.PutOffDeed, "", "");
            Assert.That((b.PlayerLine, b.Player.Money), Is.EqualTo(("", had - 3)));
        }

        [Test]
        public void ItGoesOverMidnight()
        {
            string by = "by = { {0, 0}, {500, 0} }", from = "by = { {-500, 0}, {0, 0} }";
            var a = World(Station("life.line{ id = 'n', vehicle = 'train', at = 'st', hours = { 23.5 }, stays = 20, goes = { " + by + ", takes = 20 }, onward = { land = 'e1', line = 'm', name = '东站' } }"), 23 * Hour);
            var b = World(Station("life.line{ id = 'm', vehicle = 'train', at = 'st', hours = { 0.5 }, stays = 20, comes = { " + from + ", takes = 20 } }"), 23 * Hour);
            b.PlayerElsewhere();
            a.PlayerAt("st");
            a.Advance(23 * Hour + 35 * Minute);
            Do(a, LifeWorld.BoardDeed, "line:n");
            To(a, 2 * Day);
            Assert.That(a.Now, Is.EqualTo(Day + 10 * Minute).Within(.1));
            var (at, _) = a.LineAt(a.Town.Lines[0], a.Now).Value;
            Assert.That(at[0], Is.EqualTo(500).Within(.1));
            b.Advance(a.Now);
            b.PlayerArrives(Handed(a.PlayerCrosses(1, out _)));
            To(b, Day + 29 * Minute);
            Assert.That(b.PlayerLine, Is.EqualTo("line:m"));
            To(b, Day + 31 * Minute);
            Assert.That(b.PlayerLine, Is.Empty, "the end of its run");
            Assert.That(b.PlayerPlace + b.PlayerRide, Is.Empty);
        }
    }
}
