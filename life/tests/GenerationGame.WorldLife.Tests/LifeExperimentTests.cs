using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>
    /// Experiments (Docs/SocialSim_Architecture_20261204.md 9, 10.2, M7): the god's weather, a belief put in someone's head, money given;
    /// two worlds gone two ways from one moment, compared; the numbers exported.
    /// </summary>
    public class LifeExperimentTests
    {
        // A baker, a fisher and his wife, an old man; a ship every other day (the second day's at nine); fair weather.
        internal const string Town = @"
life.town{ about = '小港镇', upkeep = 1 }
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'bakery', name = '面包铺', kind = 'bakery', at = {0, -40, 6}, open = {5, 20}, keeper = 'zhou' }
life.place{ id = 'quay', name = '码头', kind = 'quay', at = {20, -60, 2} }
for i = 1, 3 do life.place{ id = 'h' .. i, kind = 'home', at = {-40 - 10 * i, 10, 15}, inside = true } end
life.person{ id = 'zhou', name = '老周', code = 'people/zhou', home = 'h1', work = 'bakery', money = 20, nature = { diligent = .9 } }
life.habit('zhou', { { from = 5, at = 'work', doing = 'work' }, { from = 13, at = 'home', doing = 'rest' }, { from = 18, at = 'home', doing = 'eat' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'hai', name = '阿海', code = 'people/hai', home = 'h2', work = 'quay', money = 10, nature = { diligent = .9 } }
life.habit('hai', { { from = 4, at = 'work', doing = 'work' }, { from = 12, at = 'home', doing = 'eat' }, { from = 13, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'eat' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'wife', name = '海嫂', code = 'people/wife', home = 'h2', money = 0, nature = { diligent = .9 } }
life.habit('wife', { { from = 7, at = 'home', doing = 'eat' }, { from = 9, at = 'bakery', doing = 'shop' }, { from = 10, at = 'home', doing = 'work' }, { from = 18, at = 'home', doing = 'eat' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'old', name = '老钟', code = 'people/old', home = 'h3', money = 0, nature = { diligent = .9 } }
life.habit('old', { { from = 8, at = 'home', doing = 'eat' }, { from = 10, at = 'square', doing = 'rest' }, { from = 18, at = 'home', doing = 'eat' }, { from = 21, at = 'home', doing = 'sleep' } })
life.bond('zhou', 'old', .5, '老街坊')
life.bond('wife', 'zhou', .3, '买面包')
life.goods{ id = 'fish', name = '鱼', price = 2, food = true }
life.goods{ id = 'bread', name = '面包', price = 1, food = true }
life.goods{ id = 'flour', name = '面粉', price = .5 }
life.make{ who = 'zhou', makes = 'bread', per_hour = 4, uses = { flour = 1 } }
life.make{ who = 'hai', makes = 'fish', per_hour = 1, rain = .5 }
life.trade{ who = 'zhou', sells = { 'bread' }, keep = { bread = 20, flour = 40 } }
life.ship{ at = 'quay', every = 2, from = 9, to = 15, sells = { flour = .5 }, buys = { fish = 1.5 } }
life.larder('h1', { bread = 2 })
life.larder('h2', { fish = 1 })
life.weather{ clear = 1 }
";

        static LifeWorld World(string code = Town)
        {
            var town = LifeCode.Evaluate(code, out string error);
            Assert.That(error, Is.Empty);
            return new LifeWorld(town, 1, 4 * LifeWorld.Hour);
        }

        static bool ShipTraded(LifeWorld w, int day) => w.Talks.Any(t => t.Kind == "trade" && (t.A == "ship" || t.B == "ship") && LifeWorld.DayOf(t.Time) == day);

        [Test]
        public void TheGodsStormKeepsTheShipAwayAndTheTwoWorldsAreOneUntilIt()
        {
            var storm = World();
            var calm = World();
            Assert.That(storm.Happen("weather", new LifeHappening { Who = "storm", Days = .5 }, out string problem, LifeWorld.Day + 4 * LifeWorld.Hour), Is.True, problem);
            storm.Advance(3 * LifeWorld.Day);
            calm.Advance(3 * LifeWorld.Day);

            Assert.That(storm.WeatherAt(LifeWorld.Day + 10 * LifeWorld.Hour).Sky, Is.EqualTo(LifeSky.Storm));
            Assert.That(storm.WeatherAt(LifeWorld.Day + 17 * LifeWorld.Hour).Sky, Is.EqualTo(LifeSky.Clear), "half a day of it");
            Assert.That(ShipTraded(storm, 1), Is.False);
            Assert.That(ShipTraded(calm, 1), Is.True);
            Assert.That((storm.Numbers(1).Ship, calm.Numbers(1).Ship, storm.Numbers(1).Sky, calm.Numbers(1).Sky), Is.EqualTo((false, true, LifeSky.Storm, LifeSky.Clear)));
            foreach (string id in new[] { "zhou", "hai", "wife", "old" })
                Assert.That(LifeLog.Signature(storm, id, 0), Is.EqualTo(LifeLog.Signature(calm, id, 0)), id + " the first day, before it");
            Assert.That(storm.Numbers(0).Money, Is.EqualTo(calm.Numbers(0).Money));

            string compare = LifeNumbers.Compare(storm, "有风浪", calm, "没风浪", 0, 2, 1);
            Assert.That(compare, Does.Contain("两个世界：有风浪 和 没风浪，从第 2 天分开"));
            var lines = compare.Split('\n');
            Assert.That(lines.Single(l => l.StartsWith("  1 ")).TrimEnd(), Does.EndWith(" 0"), "nobody lived the first day otherwise");
            Assert.That(lines.Single(l => l.StartsWith("  2 *")), Does.Contain("风浪/晴").And.Contain("—/来"));

            string csv = LifeNumbers.DaysCsv(storm, 0, 2);
            Assert.That(csv.Split('\n')[0], Does.StartWith("day,sky,ship,trades,"));
            Assert.That(csv.Split('\n')[2], Does.StartWith("2,storm,0,"));
            Assert.That(csv.Trim().Split('\n').Length, Is.EqualTo(4));
            string purses = LifeNumbers.PursesCsv(storm, 0, 2);
            Assert.That(purses.Split('\n')[0], Is.EqualTo("id,name,day1,day2,day3"));
            Assert.That(purses, Does.Contain("old,老钟,"));
        }

        [Test]
        public void TheGodsCalmOverTheTownsOwnStormBringsTheShip()
        {
            var world = World(Town.Replace("life.weather{ clear = 1 }", "life.weather{ clear = 1, spells = { { day = 2, from = 6, to = 20, sky = 'storm' } } }"));
            Assert.That(world.Happen("weather", new LifeHappening { Who = "clear", Days = 1 }, out _, LifeWorld.Day + 4 * LifeWorld.Hour), Is.True);
            world.Advance(3 * LifeWorld.Day);
            Assert.That(ShipTraded(world, 1), Is.True);
            Assert.That(world.WorstSky(1), Is.EqualTo(LifeSky.Clear));
            Assert.That(world.Happen("weather", new LifeHappening { Who = "hail" }, out string problem), Is.False);
            Assert.That(problem, Does.Contain("no sky \"hail\""));
        }

        [Test]
        public void ABeliefPutInSomeonesHeadIsTheirsAlone()
        {
            var world = World();
            world.Advance(8 * LifeWorld.Hour);
            double before = world.StateOf("wife").Close("zhou");
            Assert.That(world.Happen("belief", new LifeHappening { Who = "wife", About = "zhou", Text = "老周的面包缺斤短两" }, out string problem), Is.True, problem);
            world.Advance(9 * LifeWorld.Hour);
            var held = world.StateOf("wife").Heard.Single(h => h.News.Text == "老周的面包缺斤短两");
            Assert.That((held.News.Kind, held.News.A, held.News.B, held.News.Bad, held.Blames, held.From), Is.EqualTo(("rumour", "wife", "zhou", true, "zhou", "")));
            Assert.That(world.StateOf("wife").Close("zhou"), Is.LessThan(before));
            Assert.That(world.StateOf("old").Heard.Any(h => h.News == held.News && h.Time < held.Time + 1), Is.False, "nobody else knew it when it was put in");
            Assert.That(world.Happen("belief", new LifeHappening { Who = "wife", About = "nobody", Text = "x" }, out problem), Is.False);
            Assert.That(problem, Does.Contain("no one \"nobody\""));
            Assert.That(world.Happen("belief", new LifeHappening { Who = "wife" }, out problem), Is.False);
            // The god types a belief in his own words: whoever it names is who it is about (not the one who holds it).
            Assert.That(world.NamedIn("听说老周的面包缺斤短两，老钟也这么说", "wife"), Is.EqualTo("zhou"));
            Assert.That(world.NamedIn("老周的面包缺斤短两", "zhou"), Is.EqualTo(""));
        }

        [Test]
        public void MoneyGivenAndTakenAndAllOfItLivedAgainTheSame()
        {
            var w1 = World();
            w1.Happen("money", new LifeHappening { Who = "old", Amount = 30 }, out _, 8 * LifeWorld.Hour);
            w1.Happen("weather", new LifeHappening { Who = "rain", Days = .25 }, out _, LifeWorld.Day + 6 * LifeWorld.Hour);
            w1.Happen("belief", new LifeHappening { Who = "old", About = "hai", Text = "阿海的鱼是隔夜的" }, out _, LifeWorld.Day + 7 * LifeWorld.Hour);
            w1.Advance(9 * LifeWorld.Hour);
            Assert.That(w1.StateOf("old").Money, Is.GreaterThanOrEqualTo(29), "given thirty (a meal bought at most)");
            w1.Advance(3 * LifeWorld.Day);
            var w2 = World();
            foreach (var d in w1.Deeds)
                w2.PlayerDo(d.Kind, d.Who, d.Detail, d.Time, d.Reply);
            w2.Advance(3 * LifeWorld.Day);
            Assert.That(LifeNumbers.DaysCsv(w2, 0, 2), Is.EqualTo(LifeNumbers.DaysCsv(w1, 0, 2)));
            Assert.That(string.Join("|", w2.Events.Select(e => $"{e.Time} {e.Kind} {e.Person} {e.Place}")), Is.EqualTo(string.Join("|", w1.Events.Select(e => $"{e.Time} {e.Kind} {e.Person} {e.Place}"))));
        }
    }
}
