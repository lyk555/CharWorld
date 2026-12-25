using System;
using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>The weather on the ledger (Docs/LivingWorld_Plan_20261128.md 25).</summary>
    public class LifeWeatherTests
    {
        // A square, a tavern with a building to go into, a smithy out of doors, two homes; a boy who sits on the square in the morning,
        // a smith who works at the forge, a baker who drinks at the tavern in the evening.
        const string Town = @"
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'tavern', name = '酒馆', kind = 'tavern', at = {30, 15, 10}, open = {11, 24}, building = 'tavern' }
life.spot{ id = 'tavern.t1', place = 'tavern', at = {28, 13, 10}, face = 30 }
life.place{ id = 'smithy', name = '铁匠铺', kind = 'yard', at = {110, -2, 2} }
life.place{ id = 'shed', name = '棚子', kind = 'square', at = {-20, 5, 10}, shelter = true }
for i = 1, 3 do life.place{ id = 'h' .. i, kind = 'home', at = {-40 - 10 * i, 10, 15}, inside = true } end
life.person{ id = 'boy', name = '阿海', code = 'people/boy', home = 'h1', nature = { social = .2, curious = 0, diligent = .9 } }
life.habit('boy', { { from = 7, at = 'square', doing = 'rest' }, { from = 13, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'smith', name = '铁匠', code = 'people/smith', home = 'h2', work = 'smithy', wage = 1, nature = { diligent = .9, social = .2 } }
life.habit('smith', { { from = 6, at = 'home', doing = 'eat' }, { from = 7, at = 'work', doing = 'work' }, { from = 19, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'zhou', name = '老周', code = 'people/zhou', home = 'h3', nature = { social = .5, diligent = .9 } }
life.habit('zhou', { { from = 6, at = 'home', doing = 'rest' }, { from = 18, at = 'tavern.t1', doing = 'drink' }, { from = 22, at = 'home', doing = 'sleep' } })
";

        static LifeWorld Run(string weather, ulong seed = 1, double until = 0)
        {
            var town = LifeCode.Evaluate(Town + weather, out string error);
            Assert.That(error, Is.Empty);
            var world = new LifeWorld(town, seed, 4 * LifeWorld.Hour);
            if (until > 0)
                world.Advance(until);
            return world;
        }

        static string Spell(string sky, double from, double to, int day = 1) =>
            $"life.weather{{ clear = 1, spells = {{ {{ day = {day}, from = {from}, to = {to}, sky = '{sky}' }} }} }}";

        [Test]
        public void TheCodeSaysTheWeatherAndWhatIsWrongWithIt()
        {
            var town = LifeCode.Evaluate(Town + "life.weather{ clear = .5, rain = .3, storm = .1, lasts = 6, spells = { { day = 2, from = '6:30', to = 30, sky = 'storm' } } }", out string error);
            Assert.That(error, Is.Empty);
            Assert.That(town.Climate.Clear, Is.EqualTo(.5));
            Assert.That(town.Climate.Cloudy, Is.EqualTo(0));
            Assert.That(town.Climate.Lasts, Is.EqualTo(6));
            var spell = town.Climate.Spells.Single();
            Assert.That((spell.Day, spell.From, spell.To, spell.Sky), Is.EqualTo((1, 6.5, 30.0, LifeSky.Storm)));
            Assert.That(town.Place("shed").Shelter, Is.True);
            foreach (var (code, said) in new[]
            {
                ("life.weather{ }", "needs some of clear, cloudy, rain, storm"),
                ("life.weather{ rain = 2 }", "rain is how much of the time"),
                ("life.weather{ rain = .2, lasts = 100 }", "lasts is about how many hours"),
                ("life.weather{ rain = .2, spells = { { day = 1, from = 6, to = 9, sky = 'hail' } } }", "sky is one of clear, cloudy, rain, storm"),
                ("life.weather{ rain = .2, spells = { { day = 0, from = 6, to = 9, sky = 'rain' } } }", "day is which day, from 1"),
                ("life.weather{ rain = .2, spells = { { day = 1, from = 9, to = 6, sky = 'rain' } } }", "to comes after from"),
                ("life.weather{ rain = .2 } life.weather{ clear = 1 }", "written once"),
            })
            {
                Assert.That(LifeCode.Evaluate(Town + code, out error), Is.Null, code);
                Assert.That(error, Does.Contain(said), code);
                Assert.That(error, Does.Contain("life.lua:"), code);
            }
        }

        [Test]
        public void TheWindMostlyComesFromTheTownsQuarter_AndTheSkiesAreAsTheyWere()
        {
            var plain = Run("life.weather{ clear = .5, cloudy = .3, rain = .2 }");
            var western = Run("life.weather{ clear = .5, cloudy = .3, rain = .2, wind_from = 'w' }");
            int near = 0, all = 0;
            for (double t = 0; t < 30 * LifeWorld.Day; t += 2 * LifeWorld.Hour)
            {
                var a = plain.WeatherAt(t);
                var b = western.WeatherAt(t);
                Assert.That(b.Sky, Is.EqualTo(a.Sky), "the sky as it always was");
                Assert.That(b.Wind, Is.EqualTo(a.Wind));
                double off = Math.Abs(((b.WindFrom - 270) % 360 + 540) % 360 - 180);
                if (off <= 45)
                    ++near;
                ++all;
                Assert.That(b.WindFrom, Is.InRange(0, 360));
            }
            TestContext.Out.WriteLine($"{near} of {all} stretches' wind from within 45 degrees of the west");
            Assert.That(near, Is.GreaterThan(all * .6).And.LessThan(all * .9), "mostly from the west, now and then from anywhere");
            var w = western.WeatherAt(0);
            Assert.That(Math.Sqrt(w.WindX * w.WindX + w.WindY * w.WindY), Is.EqualTo(1).Within(1e-9));
            Assert.That(() => LifeCode.Evaluate(Town + "life.weather{ clear = 1, wind_from = 'up' }", out string e) == null || e.Length > 0 ? throw new Exception(e) : 0,
                Throws.Exception.With.Message.Contains("wind_from"));
        }

        [Test]
        public void TheWeatherIsTheSeedsAndKeepsToTheShares()
        {
            Assert.That(Run("").WeatherAt(10 * LifeWorld.Day).Sky, Is.EqualTo(LifeSky.Clear), "no life.weather: always clear");
            const string climate = "life.weather{ clear = .4, cloudy = .3, rain = .25, storm = .05, lasts = 8 }";
            string Skies(LifeWorld w) => string.Concat(Enumerable.Range(0, 24 * 30).Select(h => (int)w.WeatherAt(h * LifeWorld.Hour + 1).Sky));
            Assert.That(Skies(Run(climate, 3)), Is.EqualTo(Skies(Run(climate, 3))), "the same seed, the same weather");
            Assert.That(Skies(Run(climate, 3)), Is.Not.EqualTo(Skies(Run(climate, 4))), "another seed, other weather");

            // Over half a year each sky has about its share, and a sky goes on for hours, not a stretch at a time.
            var world = Run(climate, 5);
            int hours = 24 * 180, changes = 0;
            var count = new int[4];
            var last = LifeSky.Clear;
            for (int h = 0; h < hours; ++h)
            {
                var sky = world.WeatherAt(h * LifeWorld.Hour + 1).Sky;
                ++count[(int)sky];
                if (h > 0 && sky != last)
                    ++changes;
                last = sky;
            }
            var shares = new[] { .4, .3, .25, .05 };
            for (int i = 0; i < 4; ++i)
                Assert.That(count[i] / (double)hours, Is.EqualTo(shares[i]).Within(.07), ((LifeSky)i).ToString());
            Assert.That(hours / (double)Math.Max(1, changes), Is.GreaterThan(6), "hours a sky lasts");

            // A stretch says when it began and ends, and the hour asked is in it.
            var w = world.WeatherAt(40 * LifeWorld.Hour);
            Assert.That(w.Since, Is.LessThanOrEqualTo(40 * LifeWorld.Hour));
            Assert.That(w.Until, Is.GreaterThan(40 * LifeWorld.Hour));
            Assert.That(world.WeatherAt(w.Until).Sky, Is.Not.EqualTo(w.Sky));
        }

        [Test]
        public void RainSendsPeopleOutOfTheOpenAndTheyComeBackWhenItClears()
        {
            var dry = Run("life.weather{ clear = 1 }", 2, 10 * LifeWorld.Hour);
            Assert.That(dry.StateOf("boy").Place, Is.EqualTo("square"));

            // It begins to rain at nine: by ten he is under a roof, and says why; the rain over at eleven (and a meal at home), he is back
            // on the square.
            var wet = Run(Spell("rain", 9, 11), 2, 10 * LifeWorld.Hour);
            var boy = wet.StateOf("boy");
            Assert.That(boy.Place, Is.Not.EqualTo("square"), LifeLog.Write(wet, 0, 1));
            Assert.That(boy.Why, Is.EqualTo(LifeWhy.Rain));
            Assert.That(LifeWorld.Sheltered(wet.Town.Place(boy.Place)), Is.True, boy.Place);
            wet.Advance(12.75 * LifeWorld.Hour);
            Assert.That(wet.StateOf("boy").Place, Is.EqualTo("square"), LifeLog.Write(wet, 0, 1));
            Assert.That(LifeLog.Write(wet, 0, 1), Does.Contain("天气：").And.Contain("躲雨").And.Contain("下着"));
        }

        [Test]
        public void RainDoesNotStopWorkOutOfDoorsAStormDoes()
        {
            var rain = Run(Spell("rain", 8, 18), 1, 12 * LifeWorld.Hour);
            Assert.That(rain.StateOf("smith").Place, Is.EqualTo("smithy"), "rain: the smith works on");

            var calm = Run("life.weather{ clear = 1 }", 1, 20 * LifeWorld.Hour);
            var storm = Run(Spell("storm", 8, 18), 1, 12 * LifeWorld.Hour);
            var smith = storm.StateOf("smith");
            Assert.That(smith.Place, Is.EqualTo("h2"), LifeLog.Write(storm, 0, 1));
            Assert.That(smith.Why, Is.EqualTo(LifeWhy.Storm));
            Assert.That(storm.StateOf("boy").Place, Is.EqualTo("h1"), "a storm: home, not the shed");
            storm.Advance(20 * LifeWorld.Hour);
            Assert.That(storm.StateOf("smith").Money, Is.LessThan(calm.StateOf("smith").Money - 5), "a day's work lost is a day's wage lost");
        }

        [Test]
        public void InTheWetTheyGoIntoABuildingAndComeOutAfter()
        {
            var dry = Run("life.weather{ clear = 1 }", 1, 19.5 * LifeWorld.Hour);
            Assert.That((dry.StateOf("zhou").Place, dry.StateOf("zhou").Inside), Is.EqualTo(("tavern", false)), "at the table out front");

            // Raining when he gets there: in he goes. It stops at eight: out again to the table, where his spot still is.
            var wet = Run(Spell("rain", 17, 20), 1, 19.5 * LifeWorld.Hour);
            var zhou = wet.StateOf("zhou");
            Assert.That((zhou.Place, zhou.Inside), Is.EqualTo(("tavern", true)), LifeLog.Write(wet, 0, 1));
            wet.Advance(20.25 * LifeWorld.Hour);
            Assert.That((wet.StateOf("zhou").Place, wet.StateOf("zhou").Inside), Is.EqualTo(("tavern", false)), LifeLog.Write(wet, 0, 1));
        }

        [Test]
        public void WhoLivesOverTheTavernGoesDownToItInAStorm()
        {
            // The tavern keeper's room is another place of the same building: nobody gets wet on the stairs, and the house is open.
            var world = Run("life.place{ id = 'over', name = '楼上', kind = 'home', at = {30, 15, 10}, inside = true, building = 'tavern' }\n"
                + "life.place{ id = 'bar', name = '酒馆大堂', kind = 'tavern', at = {30, 15, 10}, inside = true, building = 'tavern' }\n"
                + "life.person{ id = 'keeper', name = '老板娘', code = 'people/keeper', home = 'over', work = 'bar', nature = { diligent = .8, social = .5 } }\n"
                + "life.habit('keeper', { { from = 6, at = 'home', doing = 'rest' }, { from = 10, at = 'work', doing = 'work' }, { from = 23, at = 'home', doing = 'sleep' } })\n"
                + Spell("storm", 7, 22), 1, 12 * LifeWorld.Hour);
            Assert.That((world.StateOf("keeper").Place, world.StateOf("keeper").Doing), Is.EqualTo(("bar", "work")), LifeLog.Write(world, 0, 1));
            Assert.That(world.StateOf("smith").Place, Is.EqualTo("h2"), "over the street it is a storm still");
        }

        [Test]
        public void WhoIsAskedKnowsTheWeather()
        {
            var world = Run(Spell("rain", 8, 18), 1, 10 * LifeWorld.Hour);
            Assert.That(world.SayAsk("smith", "下这么大还干活？").System, Does.Contain("外头下着"));
            Assert.That(Run("", 1, 10 * LifeWorld.Hour).SayAsk("smith", "你好").System, Does.Not.Contain("外头"));
        }

        [Test]
        public void TheSameSeedAndWeatherGiveTheSameDays()
        {
            const string climate = "life.weather{ clear = .4, cloudy = .3, rain = .25, storm = .05, lasts = 6 }";
            string Said(LifeWorld w) => string.Join("\n", w.Events.Select(e => $"{e.Time:0.###} {e.Kind} {e.Person} {e.Place} {e.Doing} {e.Why}"));
            Assert.That(Said(Run(climate, 9, 5 * LifeWorld.Day)), Is.EqualTo(Said(Run(climate, 9, 5 * LifeWorld.Day))));
            Assert.That(Run(climate, 9, 5 * LifeWorld.Day).Events.Any(e => e.Why == LifeWhy.Rain || e.Why == LifeWhy.Storm), Is.True, "five days of that climate have some wet");
        }
    }
}
