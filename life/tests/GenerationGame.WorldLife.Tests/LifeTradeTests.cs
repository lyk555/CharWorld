using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>Trade (Docs/SocialSim_Architecture_20261204.md 22): goods, making, selling, eating what there is, the ship.</summary>
    public class LifeTradeTests
    {
        // A baker who bakes from flour, a fisher and his wife sharing a home, an old man with nothing; a ship every other day.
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
life.goods{ id = 'fish', name = '鱼', price = 2, food = true }
life.goods{ id = 'bread', name = '面包', price = 1, food = true }
life.goods{ id = 'flour', name = '面粉', price = .5 }
life.make{ who = 'zhou', makes = 'bread', per_hour = 4, uses = { flour = 1 } }
life.make{ who = 'hai', makes = 'fish', per_hour = 1, rain = .5 }
life.trade{ who = 'zhou', sells = { 'bread' }, keep = { bread = 20, flour = 40 } }
life.ship{ at = 'quay', every = 2, from = 9, to = 15, sells = { flour = .5 }, buys = { fish = 1.5 } }
life.larder('h1', { bread = 2 })
life.larder('h2', { fish = 1 })
";

        static LifeWorld World(string code = Town, ulong seed = 1)
        {
            var town = LifeCode.Evaluate(code, out string error);
            Assert.That(error, Is.Empty);
            return new LifeWorld(town, seed, 4 * LifeWorld.Hour);
        }

        static string Trades(LifeWorld w) => string.Join("\n", w.Talks.Where(t => t.Kind == "trade" || t.Kind == "buy" || t.Kind == "credit")
            .Select(t => $"{LifeWorld.DayOf(t.Time) + 1} {LifeLog.Clock(t.Time)} {t.Kind} {t.Outcome} {t.A}->{t.B} {t.Detail} {t.Amount}"));

        [Test]
        public void TheCodeSaysTheGoodsAndWhatIsWrongWithIt()
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            Assert.That(town.Goods.Select(g => g.Id), Is.EqualTo(new[] { "fish", "bread", "flour" }));
            Assert.That(town.Goods.Single(g => g.Id == "fish").Food, Is.True);
            Assert.That(town.Makes.Single(m => m.Who == "zhou").Uses["flour"], Is.EqualTo(1));
            Assert.That(town.Trades.Single().Keep["flour"], Is.EqualTo(40));
            Assert.That((town.Ship.At, town.Ship.Every, town.Ship.Buys["fish"]), Is.EqualTo(("quay", 2, 1.5)));
            Assert.That(town.Larders["h2"]["fish"], Is.EqualTo(1));
            Assert.That(town.Upkeep, Is.EqualTo(1));
            foreach (var (code, said) in new[]
            {
                ("life.trade{ who = 'old', sells = { 'bread' } }", "has none"),
                ("life.trade{ who = 'zhou', sells = { 'cake' } }", "no goods \"cake\""),
                ("life.make{ who = 'hai', kind = 'fisher', makes = 'fish', per_hour = 1 }", "one of them"),
                ("life.make{ who = 'hai', makes = 'fish', per_hour = 0 }", "per_hour"),
                ("life.ship{ at = 'moon' }", "no \"moon\""),
                ("life.larder('square', { bread = 1 })", "a home"),
                ("life.goods{ id = 'fish', price = 2 }", "written twice"),
            })
            {
                Assert.That(LifeCode.Evaluate(Town.Replace("life.trade{ who = 'zhou'", "-- ").Replace("life.ship{", "-- ") + code, out error), Is.Null, code);
                Assert.That(error, Does.Contain(said).And.Contain("life.lua:"), code);
            }
        }

        [Test]
        public void WorkMakesGoodsFromWhatItUses()
        {
            var world = World();
            double flour = world.Stock("zhou")["flour"];
            double bread = world.Stock("zhou")["bread"];
            world.Advance(12 * LifeWorld.Hour);
            // Bread made, a flour each; some sold to the wife; none made without flour.
            double made = world.Stock("zhou").TryGetValue("bread", out double b) ? b : 0;
            double left = world.Stock("zhou").TryGetValue("flour", out double f) ? f : 0;
            double sold = world.Talks.Where(t => t.Kind == "trade" && t.A == "zhou" && t.Detail.StartsWith("bread")).Sum(t => double.Parse(t.Detail.Split(':')[1]));
            // (A few more were eaten: the baker's own meal, a loaf on the slate.)
            Assert.That(flour - left, Is.GreaterThanOrEqualTo(made + sold - bread - 1e-6).And.LessThanOrEqualTo(made + sold - bread + 4), Trades(world));
            Assert.That(flour - left, Is.GreaterThan(10));
            Assert.That(world.Stock("hai")["fish"], Is.GreaterThan(1), "the morning's catch");
        }

        [Test]
        public void TheShipBuysTheCatchAndSellsWhatTheTownCannotMakeButNotInAStorm()
        {
            var world = World();
            world.Advance(2 * LifeWorld.Day);
            var ship = world.Talks.Where(t => t.Kind == "trade" && (t.A == "ship" || t.B == "ship")).ToList();
            Assert.That(ship.Any(t => t.A == "hai" && t.B == "ship" && t.Detail.StartsWith("fish")), Is.True, Trades(world));
            Assert.That(ship.All(t => LifeWorld.DayOf(t.Time) == 1), Is.True, "every other day: the second");
            Assert.That(ship.All(t => LifeWorld.HourOf(t.Time) >= 9 && LifeWorld.HourOf(t.Time) < 15), Is.True);

            var storm = World(Town + "life.weather{ clear = 1, spells = { { day = 2, from = 6, to = 20, sky = 'storm' } } }");
            storm.Advance(2 * LifeWorld.Day);
            Assert.That(storm.Talks.Any(t => t.Kind == "trade" && (t.A == "ship" || t.B == "ship")), Is.False, Trades(storm));
            Assert.That(storm.Economy(1), Does.Contain("起了风浪没来"));
            Assert.That(storm.ShipIn(LifeWorld.Day + 10 * LifeWorld.Hour), Is.False);
            Assert.That(storm.NextShip(LifeWorld.Day), Is.EqualTo(3 * LifeWorld.Day + 9 * LifeWorld.Hour), "the next after it");
        }

        [Test]
        public void TheyEatWhatThereIsAtHomeAndBuyWhenThereIsNone()
        {
            var world = World();
            // The old man has nothing at home and no money: he goes to the bakery for his meal, on the slate of an old neighbour.
            world.Advance(LifeWorld.Day);
            Assert.That(world.Events.Any(e => e.Person == "old" && e.Why == LifeWhy.Larder), Is.True, LifeLog.Write(world, 0, 1));
            Assert.That(world.Talks.Any(t => t.A == "old" && t.B == "zhou" && (t.Kind == "credit" || t.Kind == "buy")), Is.True, Trades(world));
            // The wife shops at the bakery for the larder, the next morning, with the money her husband brought home (one purse by evening).
            world.Advance(2 * LifeWorld.Day);
            Assert.That(world.Talks.Any(t => t.Kind == "trade" && t.A == "zhou" && t.B == "wife" && LifeWorld.DayOf(t.Time) == 1), Is.True, Trades(world));
            Assert.That(world.Meals("h2"), Is.GreaterThan(0));
        }

        [Test]
        public void NothingToSellNobodyIsFed()
        {
            // A baker with no flour and no bread: nobody goes there to eat or shop, nothing is bought, the old man stays hungry.
            var world = World(Town.Replace("keep = { bread = 20, flour = 40 }", "keep = { bread = 0, flour = 0 }"));
            world.Advance(LifeWorld.Day);
            Assert.That(world.Talks.Any(t => t.B == "zhou" && (t.Kind == "buy" || t.Kind == "credit" || t.Kind == "trade") && t.Outcome == "ok"), Is.False, Trades(world));
            Assert.That(world.Economy(0), Does.Contain("卖完了没吃上的"));
            Assert.That(world.StateOf("old").Hunger, Is.GreaterThan(.7), "nothing at home, nothing to buy");
            Assert.That(world.PriceOf("zhou", "bread"), Is.EqualTo(1.6), "none left: dearest");
        }

        [Test]
        public void AFamilySharesAPurseAndLivingCostsADay()
        {
            var world = World();
            world.Advance(LifeWorld.Day + LifeWorld.Hour);
            Assert.That(world.StateOf("hai").Money, Is.EqualTo(world.StateOf("wife").Money).Within(.5), "pooled at the day's end, little spent since");
            Assert.That(world.StateOf("old").Money, Is.EqualTo(0));
            Assert.That(world.StateOf("old").Mood, Is.LessThan(0), "could not pay his day's living");
        }

        [Test]
        public void TheSameSeedTradesTheSame()
        {
            Assert.That(Trades(Run()), Is.EqualTo(Trades(Run())));
            LifeWorld Run()
            {
                var w = World();
                w.Advance(4 * LifeWorld.Day);
                return w;
            }
        }
    }
}
