using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>Seasons in the calendar, the weather by season, and the weather and season as the picture shows them.</summary>
    public class LifeSeasonTests
    {
        const string Town = @"
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'h1', kind = 'home', at = {-40, 10, 15}, inside = true }
life.person{ id = 'old', name = '老钟', code = 'people/old', home = 'h1' }
life.habit('old', { { from = 8, at = 'square', doing = 'rest' }, { from = 18, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
";

        static LifeWorld World(string more)
        {
            var town = LifeCode.Evaluate(Town + more, out string error);
            Assert.That(error, Is.Empty);
            return new LifeWorld(town, 1, 4 * LifeWorld.Hour);
        }

        [Test]
        public void ASeasonMayBeLongerThanTheOthers()
        {
            var world = World("life.calendar{ season = { each = 3, winter = 10 }, starts = 'autumn' }");
            Assert.That(Enumerable.Range(0, 21).Select(d => world.SeasonOf(d)), Is.EqualTo(new[] { 2, 2, 2, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 0, 0, 0, 1, 1, 1, 2, 2 }));
            Assert.That((world.DayOfSeason(3), world.DayOfSeason(12), world.DayOfSeason(13)), Is.EqualTo((1, 10, 1)));
            Assert.That(world.SeasonShown(8 * LifeWorld.Day), Is.EqualTo(3).Within(1e-9), "the middle of a long winter");
            LifeCode.Evaluate(Town + "life.calendar{ season = { monsoon = 4 } }", out string error);
            Assert.That(error, Does.Contain("winter = 20"));
        }

        static string Ask(LifeWorld world, string code)
        {
            var (ok, error, receipt) = new LifeHands(() => world) { SetRules = r => world.TakeRules(LifeRules.Read(r.Write())) }.Run(code);
            Assert.That(ok, Is.True, error);
            return (string)receipt["printed"];
        }

        [Test]
        public void TheGodMakesItWinterStopsTheYearAndLetsItGoOn()
        {
            var world = World("life.calendar{ season = 4, starts = 'summer' }");
            world.Advance(LifeWorld.Day + 10 * LifeWorld.Hour);
            double before = world.OutdoorsAt(world.Now);
            // Winter from today, the year going on from it; the days before stay what they were.
            Assert.That(Ask(world, "local t = world.time{ season = 'winter' } print(t.season, t.season_stays)"), Is.EqualTo("冬天\tfalse"));
            Assert.That(Enumerable.Range(0, 10).Select(d => world.SeasonOf(d)), Is.EqualTo(new[] { 1, 3, 3, 3, 3, 0, 0, 0, 0, 1 }));
            Assert.That((world.SeasonShown(world.Now), world.OutdoorsAt(world.Now) < before - 10), Is.EqualTo((3.0, true)));
            // Stopped: it stays the one it is, however long.
            world.Advance(5 * LifeWorld.Day + 10 * LifeWorld.Hour);
            Ask(world, "world.time{ season = 'stop' }");
            Assert.That((world.SeasonOf(5), world.SeasonOf(300), world.DayOfSeason(5)), Is.EqualTo((0, 0, 1)));
            Assert.That(world.SeasonShown(300.9 * LifeWorld.Day), Is.EqualTo(0).Within(1e-9), "never turning");
            // Said while it stands: another, standing too; then on again, longer ones.
            Ask(world, "world.time{ season = 'autumn' }");
            Assert.That(world.SeasonOf(300), Is.EqualTo(2));
            Ask(world, "world.time{ season = 'runs', days = 10 }");
            Assert.That((world.SeasonOf(14), world.SeasonOf(15), world.SeasonOf(25)), Is.EqualTo((2, 3, 0)));
            Ask(world, "world.time{ season = 'usual' }");
            Assert.That(Enumerable.Range(0, 9).Select(d => world.SeasonOf(d)), Is.EqualTo(new[] { 1, 1, 1, 1, 2, 2, 2, 2, 3 }));
            Assert.That(world.Town.Rules.Write().Trim(), Is.EqualTo("{}"), "nothing said, nothing kept");
        }

        [Test]
        public void ATownWithoutSeasonsCanBeGivenThem()
        {
            var world = World("");
            Assert.That(double.IsNaN(world.OutdoorsAt(world.Now)), Is.True);
            Assert.That(new LifeHands(() => world) { SetRules = r => world.TakeRules(r) }.Run("world.time{ season = 'stop' }").Error, Does.Contain("no seasons"));
            Ask(world, "world.time{ season = 'winter' }");
            Assert.That((world.SeasonOf(0), world.SeasonOf(100), world.OutdoorsAt(world.Now) < 8), Is.EqualTo((3, 3, true)), "it stays: nothing turned here");
            Ask(world, "world.time{ season = 'runs' }");
            Assert.That((world.SeasonOf(LifeWorld.UsualSeason - 1), world.SeasonOf(LifeWorld.UsualSeason)), Is.EqualTo((3, 0)));
        }

        [Test]
        public void SnowComesInSummerAndItIsColdEnoughForItWhileItFalls()
        {
            var world = World("life.calendar{ season = 7, starts = 'summer' }");
            world.Advance(10 * LifeWorld.Hour);
            Assert.That(world.OutdoorsAt(world.Now), Is.GreaterThan(15));
            Ask(world, "world.happen{ kind = 'weather', sky = 'snow', days = .5 }");
            world.Advance(13 * LifeWorld.Hour);
            var now = world.WeatherAt(world.Now);
            Assert.That((now.Sky, now.Snow, now.Words.Contains("雪"), world.SkyShown(world.Now)?.Snow), Is.EqualTo((LifeSky.Rain, true, true, true)));
            Assert.That(world.OutdoorsAt(world.Now), Is.LessThanOrEqualTo(LifeWorld.SnowCold));
            Assert.That(world.SkyShown(world.Now)?.Lying, Is.EqualTo(1));
            world.Advance(LifeWorld.Day + 13 * LifeWorld.Hour);
            Assert.That((world.WeatherAt(world.Now).Snow, world.OutdoorsAt(world.Now) > 15), Is.EqualTo((false, true)), "over: summer again");
            // It is kept with the world.
            var kept = World("life.calendar{ season = 7, starts = 'summer' }");
            kept.Advance(10 * LifeWorld.Hour);
            Ask(kept, "world.happen{ kind = 'weather', sky = 'snowstorm' }");
            kept.Advance(11 * LifeWorld.Hour);
            Assert.That((kept.WeatherAt(kept.Now).Sky, kept.WeatherAt(kept.Now).Snow), Is.EqualTo((LifeSky.Storm, true)));
        }

        [Test]
        public void ASkySentInTheMiddleOfAnotherComes()
        {
            var world = World("");
            world.Advance(10 * LifeWorld.Hour);
            Ask(world, "world.happen{ kind = 'weather', sky = 'clear', days = 3 }");
            world.Advance(20 * LifeWorld.Hour);
            Ask(world, "world.happen{ kind = 'weather', sky = 'storm', days = 1 }");
            world.Advance(20.1 * LifeWorld.Hour);
            Assert.That(world.WeatherAt(19 * LifeWorld.Hour).Sky, Is.EqualTo(LifeSky.Clear), "what it was, asked again (the physics looks back)");
            Assert.That(world.WeatherAt(world.Now).Sky, Is.EqualTo(LifeSky.Storm));
            var after = world.WeatherAt(LifeWorld.Day + 21 * LifeWorld.Hour);
            Assert.That((after.Sky, after.Since), Is.EqualTo((LifeSky.Clear, LifeWorld.Day + 20 * LifeWorld.Hour)), "the rest of the fine days");
        }

        [Test]
        public void TheLightIsSaidAndTimeGoesByToAMoment()
        {
            var world = World("");
            world.Advance(10 * LifeWorld.Hour);
            Ask(world, "world.time{ light = 'dusk' }");
            Assert.That(world.Town.Rules.Time.LightAt, Is.EqualTo(18.2).Within(1e-9));
            Ask(world, "world.time{ light = '6:30' }");
            Assert.That(world.Town.Rules.Time.LightAt, Is.EqualTo(6.5).Within(1e-9));
            Assert.That(Ask(world, "local t = world.time{ light = 'runs' } print(t.light, world.now().light)"), Is.EqualTo("runs\truns"));
            Assert.That(world.Town.Rules.Physics().Trim(), Is.EqualTo("{}"), "nothing its physics goes by");
            Assert.That((world.Town.Rules.Same, world.Town.Rules.Says), Is.EqualTo((true, true)), "yet something to keep");
            Assert.That(Ask(world, "local t = world.time{ to = '20:00' } print(t.day, t.time)"), Is.EqualTo("1\t20:00"));
            Assert.That(Ask(world, "local t = world.time{ to = '7:00' } print(t.day, t.time)"), Is.EqualTo("2\t07:00"), "past: tomorrow's");
            double to = 0;
            var hands = new LifeHands(() => world) { Pass = t => to = t };
            Assert.That((string)hands.Run("return world.time{ to = '12:00', day = 3 }.passing").Receipt["printed"], Does.Contain("day 3 12:00"));
            Assert.That((to, world.Now < to), Is.EqualTo((2.5 * LifeWorld.Day, true)), "a game lets it go by itself");
            Assert.That(hands.Run("world.time{ to = '12:00', day = 30 }").Error, Does.Contain("at most 7 days"));
            Assert.That(hands.Run("world.time{ light = 'purple' }").Error, Does.Contain("runs"));
            Ask(world, "world.usual()");
            Assert.That(world.Town.Rules.Time.Any, Is.False);
        }

        [Test]
        public void TheCalendarGoesRoundTheSeasons()
        {
            var world = World("life.calendar{ week = 7, rest = 7, season = 2, starts = 'summer' }");
            Assert.That(Enumerable.Range(0, 9).Select(d => world.SeasonOf(d)), Is.EqualTo(new[] { 1, 1, 2, 2, 3, 3, 0, 0, 1 }));
            Assert.That((world.SeasonName(0), world.SeasonName(4), world.SeasonName(6)), Is.EqualTo(("夏天", "冬天", "春天")));
            Assert.That((world.DayOfSeason(2), world.DayOfSeason(3)), Is.EqualTo((1, 2)));
            var none = World("life.calendar{ week = 7, rest = 7 }");
            Assert.That((none.SeasonOf(3), none.SeasonName(3), double.IsNaN(none.SeasonShown(0))), Is.EqualTo((-1, "", true)));
        }

        [Test]
        public void ThePictureTurnsToTheNextSeasonOverItsLastDays()
        {
            var world = World("life.calendar{ season = 8, starts = 'autumn' }");
            Assert.That(world.SeasonShown(2.5 * LifeWorld.Day), Is.EqualTo(2), "autumn for most of it");
            Assert.That(world.SeasonShown(5 * LifeWorld.Day), Is.EqualTo(2));
            Assert.That(world.SeasonShown(7 * LifeWorld.Day), Is.InRange(2.4, 2.6), "halfway into winter over the last two days");
            Assert.That(world.SeasonShown(8 * LifeWorld.Day), Is.EqualTo(3));
            Assert.That(world.SeasonShown(15.9 * LifeWorld.Day), Is.InRange(3.9, 4).Or.InRange(0, .1), "winter into spring wraps round");
        }

        [Test]
        public void AWarmHarbourHasRainInItsWinterAndAColdOneSnow()
        {
            foreach (var (degrees, snow) in new[] { (12, false), (5, false), (3, true), (-3, true) })
            {
                var world = World("life.calendar{ season = 3, starts = 'winter' }\nlife.weather{ rain = 1, lasts = 2, warmth = { winter = " + degrees + " } }");
                var w = world.WeatherAt(LifeWorld.Day * 1.5);
                Assert.That((w.Sky, w.Snow), Is.EqualTo((LifeSky.Rain, snow)), degrees + " degrees");
            }
        }

        [Test]
        public void EachSeasonHasItsOwnWeatherAndWinterSnows()
        {
            var world = World("life.calendar{ season = 3, starts = 'autumn' }\nlife.weather{ clear = 1, lasts = 2, winter = { storm = 1 }, autumn = { clear = 1 } }");
            for (int day = 0; day < 9; ++day)
            {
                var w = world.WeatherAt(day * LifeWorld.Day + 12 * LifeWorld.Hour);
                bool winter = day >= 3 && day < 6;
                Assert.That((w.Sky, w.Snow), Is.EqualTo(winter ? (LifeSky.Storm, true) : (LifeSky.Clear, false)), "day " + day);
            }
            Assert.That(world.WeatherAt(4 * LifeWorld.Day).Words, Is.EqualTo("起了大风雪"));
            Assert.That(LifeCode.Evaluate(Town + "life.calendar{ starts = 'summer' }", out string error), Is.Null);
            Assert.That(error, Does.Contain("starts needs season"));
            LifeCode.Evaluate(Town + "life.calendar{ season = 7, starts = 'monsoon' }", out error);
            Assert.That(error, Does.Contain("spring, summer, autumn or winter"));
        }

        [Test]
        public void AStormOutOfAClearSkySendsThemInAtARunAndRainComingOnSlowlyDoesNot()
        {
            // How long whoever stands about outside takes to be off in out of it, and how fast they then go (metres a second).
            (double Off, double Pace) After(string code, System.Action<LifeWorld> then)
            {
                var world = World("life.weather{ clear = 1, lasts = 2" + code + " }");
                world.Advance(10 * LifeWorld.Hour);
                var out_ = world.Town.People.Select(p => world.StateOf(p.Id)).Where(s => !s.Walking && s.Doing != "work" && !LifeWorld.Sheltered(world.Town.Place(s.Place))).ToList();
                Assert.That(out_, Is.Not.Empty, "somebody is out");
                then(world);
                double t = world.Now;
                while (world.Now < t + 20 * LifeWorld.Minute && !out_.Any(s => s.Walking))
                    world.Advance(world.Now + 1);
                var first = out_.First(s => s.Walking);
                Assert.That(first.Why, Is.EqualTo(LifeWhy.Storm).Or.EqualTo(LifeWhy.Rain));
                double metres = first.Along != null ? first.Along[first.Along.Length - 1] : System.Math.Sqrt(System.Math.Pow(first.To[0] - first.From[0], 2) + System.Math.Pow(first.To[1] - first.From[1], 2));
                return (world.Now - t, metres / (first.Arrive - first.Leave));
            }

            var sent = After("", world => Ask(world, "world.happen{ kind = 'weather', sky = 'storm', days = 1 }"));
            Assert.That(sent.Off, Is.LessThan(12), "a breath or two");
            Assert.That(sent.Pace, Is.GreaterThan(2.2), "at a run");
            var slow = After(", spells = { { day = 1, from = 10, to = 14, sky = 'rain' } }", world => { });
            Assert.That(slow.Off, Is.GreaterThan(100), "it only begins to spit: they think it over");
            Assert.That(slow.Pace, Is.InRange(1.4, 3.2), "but do not dawdle");
        }

        [Test]
        public void AnAwningKeepsRainOffButNotAStorm()
        {
            LifeWorld Under(string sky)
            {
                var world = World("life.place{ id = 'market', kind = 'market', at = {5, 5, 10}, shelter = true }\nlife.person{ id = 'eater', code = 'people/eater', home = 'h1' }\n"
                    + "life.habit('eater', { { from = 8, at = 'market', doing = 'eat' }, { from = 21, at = 'home', doing = 'sleep' } })\nlife.weather{ clear = 1, lasts = 2 }");
                world.Advance(10 * LifeWorld.Hour);
                Assert.That(world.StateOf("eater").Place, Is.EqualTo("market"));
                Ask(world, "world.happen{ kind = 'weather', sky = '" + sky + "', days = 1 }");
                world.Advance(10 * LifeWorld.Hour + 20 * LifeWorld.Minute);
                return world;
            }
            Assert.That(Under("rain").StateOf("eater").Place, Is.EqualTo("market"), "dry enough there");
            var eater = Under("storm").StateOf("eater");
            Assert.That((eater.Place, eater.Why), Is.EqualTo(("h1", LifeWhy.Storm)));
        }

        [Test]
        public void ASkySentShowsAtOnceThoughTheClockStands()
        {
            var world = World("life.weather{ clear = 0, rain = 1 }");
            world.Advance(10 * LifeWorld.Hour);
            Assert.That(world.SkyShown(world.Now).Value.Rain, Is.GreaterThan(0));
            int sent = world.SkiesSent;
            Ask(world, "world.happen{ kind = 'weather', sky = 'clear', days = 1 }");
            Assert.That((world.SkyShown(world.Now).Value.Rain, world.SkiesSent), Is.EqualTo((0.0, sent + 1)), "it has stopped, the clock still at ten");
            Ask(world, "world.happen{ kind = 'weather', sky = 'snowstorm', days = 1 }");
            var shown = world.SkyShown(world.Now).Value;
            Assert.That((shown.Snow, shown.Rain > .5), Is.EqualTo((true, true)));
        }

        [Test]
        public void TimeGoesOnToAnHourByItsName()
        {
            var world = World("");
            world.Advance(10 * LifeWorld.Hour);
            Ask(world, "world.time{ to = 'night' }");
            Assert.That(world.Now, Is.EqualTo(22 * LifeWorld.Hour).Within(1));
        }

        [Test]
        public void ThePictureDriftsIntoTheRainAndTheGroundDriesAfter()
        {
            var world = World("life.weather{ clear = 1, spells = { { day = 2, from = 6, to = 12, sky = 'rain' } } }");
            double day = LifeWorld.Day;
            var before = world.SkyShown(day + 5 * LifeWorld.Hour).Value;
            var drifting = world.SkyShown(day + 6.5 * LifeWorld.Hour).Value;
            var raining = world.SkyShown(day + 9 * LifeWorld.Hour).Value;
            var after = world.SkyShown(day + 13 * LifeWorld.Hour).Value;
            var dry = world.SkyShown(day + 16 * LifeWorld.Hour).Value;
            Assert.That(before.Rain, Is.EqualTo(0));
            Assert.That(drifting.Rain, Is.GreaterThan(0).And.LessThan(raining.Rain), "half an hour into it, not all at once");
            Assert.That(drifting.Cloud, Is.GreaterThan(before.Cloud).And.LessThan(1));
            Assert.That((raining.Cloud, raining.Wet > 0), Is.EqualTo((1.0, true)));
            Assert.That(after.Rain, Is.LessThan(raining.Rain));
            Assert.That(after.Wet, Is.GreaterThan(0), "still wet an hour after");
            Assert.That(dry.Wet, Is.EqualTo(0));
            Assert.That(World("").SkyShown(day), Is.Null, "a town without weather shows its own sky");
        }
    }
}
