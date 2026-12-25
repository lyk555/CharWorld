using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>
    /// Goods have places (Docs/WorldPhysics_Plan_20261210.md 4.1, 4.2, 4.5; W1, LifeCarry): what comes off the ship in sacks is put
    /// down on the quay and carried in a trip at a time, by the docker for the baker's pay or by the baker himself; flour left out
    /// in the rain is ruined; fish goes off after two days, later in the cold.
    /// </summary>
    public class LifeCarryTests
    {
        // A baker who bakes from flour that comes by ship in sacks of ten, a docker at the quay, a fisher whose catch nobody buys.
        internal const string Town = @"
life.town{ about = '小港镇', upkeep = 1 }
life.place{ id = 'bakery', name = '面包铺', kind = 'bakery', at = {0, -40, 6}, open = {5, 20}, keeper = 'zhou' }
life.place{ id = 'quay', name = '码头', kind = 'quay', at = {20, -60, 2} }
for i = 1, 3 do life.place{ id = 'h' .. i, name = '家' .. i, kind = 'home', at = {-40 - 10 * i, 10, 15}, inside = true } end
life.person{ id = 'zhou', name = '老周', code = 'people/zhou', home = 'h1', work = 'bakery', money = 60, nature = { diligent = .9 } }
life.habit('zhou', { { from = 5, at = 'work', doing = 'work' }, { from = 13, at = 'home', doing = 'rest' }, { from = 18, at = 'home', doing = 'eat' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'liu', name = '大刘', code = 'people/liu', home = 'h2', work = 'quay', money = 5, wage = 2, nature = { diligent = .9 } }
life.habit('liu', { { from = 7, at = 'work', doing = 'work' }, { from = 12, at = 'home', doing = 'eat' }, { from = 13, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'eat' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'hai', name = '阿海', code = 'people/hai', home = 'h3', work = 'quay', money = 10, nature = { diligent = .9 } }
life.habit('hai', { { from = 4, at = 'work', doing = 'work' }, { from = 12, at = 'home', doing = 'eat' }, { from = 13, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'eat' }, { from = 21, at = 'home', doing = 'sleep' } })
life.goods{ id = 'bread', name = '面包', price = 1, food = true }
life.goods{ id = 'fish', name = '鱼', price = 2, food = true, keeps = 2 }
life.goods{ id = 'flour', name = '面粉', price = .5, size = 'load', per = 10, pack = '袋', made = 'cloth', wet = 'ruins' }
life.make{ who = 'zhou', makes = 'bread', per_hour = 4, uses = { flour = 1 } }
life.make{ who = 'hai', makes = 'fish', per_hour = 1 }
life.trade{ who = 'zhou', sells = { 'bread' }, keep = { bread = 20, flour = 60 } }
life.ship{ at = 'quay', every = 2, from = 9, to = 15, sells = { flour = .5 } }
life.larder('h1', { bread = 4 })
life.larder('h2', { bread = 4 })
life.larder('h3', { bread = 4 })
";

        static LifeWorld World(string code = Town, ulong seed = 1)
        {
            var town = LifeCode.Evaluate(code, out string error);
            Assert.That(error, Is.Empty);
            return new LifeWorld(town, seed, 4 * LifeWorld.Hour);
        }

        static double Flour(LifeWorld w) => w.Stock("zhou").TryGetValue("flour", out double n) ? n : 0;

        [Test]
        public void TheCodeSaysHowGoodsAreCarriedAndWhatIsWrongWithIt()
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            var flour = town.Goods.Single(g => g.Id == "flour");
            Assert.That((flour.Size, flour.Per, flour.Pack, flour.Made, flour.Wet), Is.EqualTo(("load", 10.0, "袋", "cloth", "ruins")));
            Assert.That(town.Goods.Single(g => g.Id == "fish").Keeps, Is.EqualTo(2));
            Assert.That(town.Goods.Single(g => g.Id == "bread").Size, Is.Empty, "not carried: where it is bought at once");
            foreach (var (code, said) in new[]
            {
                ("life.goods{ id = 'ale', size = 'barrel' }", "size is what one is carried in"),
                ("life.goods{ id = 'ale', per = 40 }", "with a size"),
                ("life.goods{ id = 'ale', size = 'cask', per = 0 }", "per is how many"),
                ("life.goods{ id = 'ale', keeps = 0 }", "keeps is how many days"),
                ("life.goods{ id = 'ale', wet = 'soaks' }", "wet is what the wet does"),
            })
            {
                Assert.That(LifeCode.Evaluate(Town + code, out error), Is.Null, code);
                Assert.That(error, Does.Contain(said).And.Contain("life.lua:"), code);
            }
        }

        [Test]
        public void SacksOffTheShipLieOnTheQuayTillTheDockerCarriesThemInForPay()
        {
            var world = World();
            world.Advance(LifeWorld.Day + 9.5 * LifeWorld.Hour);
            // The baker ran short, went to the ship, bought by the sack: it lies on the quay, his, not yet in the bakery.
            var bought = world.Talks.Where(t => t.Kind == "trade" && t.A == "ship" && t.B == "zhou").ToList();
            Assert.That(bought, Is.Not.Empty, LifeLog.Write(world, 0, 2));
            double sacks = bought.Sum(t => double.Parse(t.Detail.Split(':')[1]));
            Assert.That(sacks % 10, Is.EqualTo(0), "by the sack");
            double money = world.StateOf("liu").Money, purse = world.StateOf("zhou").Money;
            Assert.That(world.Piles.Sum(p => p.Count) + (world.LoadOf("liu")?.Count ?? 0), Is.GreaterThan(0), "lying on the quay, or on the docker's shoulder");
            double before = Flour(world);
            world.Advance(LifeWorld.Day + 13 * LifeWorld.Hour);
            // Carried in, a sack a trip, by the docker; the baker paid him for the trips.
            Assert.That(world.Piles, Is.Empty, world.Economy(1));
            Assert.That(world.Economy(1), Does.Contain("码头上：卸下 面粉").And.Contain("袋（老周的）").And.Contain("扛了").And.Contain("大刘").And.Contain("搬完"));
            int trips = world.Events.Count(e => e.Kind == LifeEvent.Kinds.Go && e.Person == "liu" && e.Doing == "carry");
            Assert.That(trips, Is.EqualTo((int)(sacks / 10)), "a sack a trip");
            Assert.That(world.StateOf("liu").Money, Is.GreaterThan(money), "paid for the trips");
            Assert.That(world.StateOf("zhou").Money, Is.LessThan(purse + 30), "the baker paid them (and sold bread meanwhile)");
            Assert.That(Flour(world), Is.GreaterThan(before - 20), "the flour is in the bakery");
            Assert.That(world.Events.Any(e => e.Person == "zhou" && e.Doing == "carry"), Is.False, "the docker carried it, not the baker");
        }

        [Test]
        public void NobodyToCarryTheBakerFetchesHisOwn()
        {
            // No docker: the baker carries his sacks in himself, a trip at a time, with no pay.
            var world = World(Town.Replace("life.person{ id = 'liu'", "life.person{ id = 'liu0'").Replace("life.habit('liu',", "life.habit('liu0',")
                .Replace("work = 'quay', money = 5, wage = 2", "work = 'bakery', money = 5, wage = 2"));
            world.Advance(2 * LifeWorld.Day);
            int trips = world.Events.Count(e => e.Kind == LifeEvent.Kinds.Go && e.Person == "zhou" && e.Doing == "carry");
            Assert.That(trips, Is.GreaterThan(0), LifeLog.Write(world, 1, 1));
            Assert.That(world.Piles.Sum(p => p.Count), Is.LessThan(10), world.Economy(1));
        }

        [Test]
        public void FlourLeftOutInTheRainIsRuined()
        {
            // The docker sick that day: the sacks lie out on the quay into an afternoon's rain, till the baker comes for them.
            var world = World(Town + "life.weather{ clear = 1, spells = { { day = 2, from = 11, to = 20, sky = 'rain' } } }");
            Assert.That(world.Happen("sick", new LifeHappening { Who = "liu", Days = 1 }, out string said, LifeWorld.Day + 5 * LifeWorld.Hour), Is.True, said);
            world.Advance(LifeWorld.Day + 23 * LifeWorld.Hour);
            Assert.That(world.Economy(1), Does.Contain("淋了雨废了：面粉"), world.Economy(1) + LifeLog.Write(world, 1, 1));
            // Not all of it: he carried it in, in the rain.
            Assert.That(world.Piles, Is.Empty, world.Economy(1));
            Assert.That(world.Events.Any(e => e.Person == "zhou" && e.Doing == "carry"), Is.True);
        }

        [Test]
        public void FishGoesOffAfterTwoDaysTheOldestFirstAndLaterInTheCold()
        {
            // Nobody buys the catch: what the fisher keeps goes off the second night after it was caught.
            var world = World();
            world.Advance(4 * LifeWorld.Day);
            string all = string.Join("", Enumerable.Range(0, 4).Select(world.Economy));
            Assert.That(world.Economy(0), Does.Not.Contain("坏了"), "the first night: still good");
            Assert.That(all, Does.Contain("坏了：鱼"), all);
            Assert.That(all, Does.Contain("阿海"));
            // In winter it keeps twice as long: nothing has gone off by the third night.
            var winter = World(Town + "life.calendar{ week = 7, rest = 7, season = 30, starts = 'winter' }\nlife.weather{ clear = 1, warmth = { spring = 2, summer = 2, autumn = 2, winter = 2 } }");
            winter.Advance(3 * LifeWorld.Day);
            string cold = string.Join("", Enumerable.Range(0, 3).Select(winter.Economy));
            Assert.That(cold, Does.Not.Contain("坏了"), cold);
        }

        [Test]
        public void ATownCarryingReadBackAnywhereLivesOnTheSame()
        {
            // Read back with sacks on the quay, on a shoulder, fish of several days: it goes on the same.
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            LifeSaveTests.Check(town, () => new LifeWorld(town, 1, 4 * LifeWorld.Hour),
                new[] { 1 * LifeWorld.Day + 9.6 * LifeWorld.Hour, 1 * LifeWorld.Day + 10.1 * LifeWorld.Hour, 2 * LifeWorld.Day + 1 * LifeWorld.Hour, 3 * LifeWorld.Day + 9.7 * LifeWorld.Hour },
                4 * LifeWorld.Day);
        }
    }
}
