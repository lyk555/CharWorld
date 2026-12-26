using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>
    /// The player living their days (Docs/PlayerInWorld_Plan_20261210.md 6, P2; LifePlayerLiving): hungry and tired, a meal seeing to
    /// it; bread bought off the baker's shelf at his price, on the tab while he trusts them, refused past it; a bunk at the tavern resting
    /// them better than sleeping rough; loads carried off the quay for their owners, paid by the trip and by the hour while the ship is
    /// in, as the docker is; a day's living paid once they live here; all of it read back from a state the same.
    /// </summary>
    public class LifePlayerLivingTests
    {
        // LifeCarryTests' small port (a baker who bakes from flour the ship brings every other day, a docker), with a tavern.
        const string Town = LifeCarryTests.Town + @"
life.place{ id = 'tavern', name = '酒馆', kind = 'tavern', at = {30, 15, 10}, open = {11, 24}, keeper = 'wang' }
life.place{ id = 'h4', name = '家4', kind = 'home', at = {-90, 10, 15}, inside = true }
life.person{ id = 'wang', name = '王掌柜', code = 'people/wang', home = 'h4', work = 'tavern', money = 50, nature = { diligent = .9 } }
life.habit('wang', { { from = 6, at = 'home', doing = 'rest' }, { from = 11, at = 'work', doing = 'work' }, { from = 23.5, at = 'home', doing = 'sleep' } })
";

        static LifeWorld World(string code = Town)
        {
            var town = LifeCode.Evaluate(code, out string error);
            Assert.That(error, Is.Empty);
            return new LifeWorld(town, 1, 4 * LifeWorld.Hour);
        }

        static double At(int day, double hour) => (day - 1) * LifeWorld.Day + hour * LifeWorld.Hour;

        static double Bread(System.Collections.Generic.IReadOnlyDictionary<string, double> stock) => stock.TryGetValue("bread", out double n) ? n : 0;

        static string Talked(LifeWorld world) => string.Join("\n", world.Talks.Where(t => t.A == LifeWorld.PlayerId || t.B == LifeWorld.PlayerId)
            .Select(t => $"day {LifeWorld.DayOf(t.Time) + 1} {LifeLog.Clock(t.Time)} {t.Kind} {t.Outcome} {t.B} {t.Detail} {t.Amount:0.0}"));

        [Test]
        public void TheyGetHungryAndTiredAndAMealSeesToIt()
        {
            var world = World();
            world.PlayerAt("bakery", At(1, 7));
            world.Advance(At(1, 7.05));
            double shelf = Bread(world.Stock("zhou")), price = world.PriceOf("zhou", "bread");
            Assert.That(world.PlayerChoices("zhou").Any(c => c.Kind == "buy" && c.Detail == "bread"), Is.True, "the baker sells bread to them");
            var bought = world.PlayerDo("buy", "zhou", "bread");
            Assert.That(bought?.Outcome, Is.EqualTo("ok"), Talked(world));
            Assert.That(Bread(world.Stock("zhou")), Is.EqualTo(shelf - 1).Within(1e-9), "off his shelf");
            Assert.That(Bread(world.Player.Stock), Is.EqualTo(1));
            Assert.That(world.Player.Money, Is.EqualTo(30 - price).Within(1e-9), "at his price now");
            world.Advance(At(1, 14));
            Assert.That(world.PlayerHunger, Is.GreaterThan(1), "seven hours on");
            Assert.That(world.PlayerWorn, Is.True);
            Assert.That(world.PlayerTiredness, Is.GreaterThan(.4));
            world.PlayerDo(LifeWorld.EatDeed, "", "");
            Assert.That(world.PlayerHunger, Is.EqualTo(0));
            Assert.That(Bread(world.Player.Stock), Is.EqualTo(0));
            Assert.That(world.PlayerDays[0].Meals, Is.EqualTo(1));
            Assert.That(world.PlayerDay(0).Any(n => n.Text.StartsWith("吃了带着的面包")), Is.True);
        }

        [Test]
        public void ShortOfMoneyTheyAreTrustedSoFarAndNoFurther()
        {
            // Dear bread: a few loaves and their coins are gone.
            var world = World(Town.Replace("life.goods{ id = 'bread', name = '面包', price = 1, food = true }", "life.goods{ id = 'bread', name = '面包', price = 6, food = true }"));
            world.PlayerAt("bakery", At(1, 7));
            world.Advance(At(1, 7.05));
            LifeTalk last = null;
            for (int i = 0; i < 8 && (last == null || last.Outcome != "refused"); ++i)
                last = world.PlayerDo("buy", "zhou", "bread");
            var talks = world.Talks.Where(t => t.A == LifeWorld.PlayerId).ToList();
            Assert.That(talks.Any(t => t.Kind == "buy" && t.Outcome == "ok"), Is.True, Talked(world));
            Assert.That(talks.Any(t => t.Kind == "credit" && t.Outcome == "ok"), Is.True, "trusted for a little\n" + Talked(world));
            Assert.That(last.Outcome, Is.EqualTo("refused"), "and no further\n" + Talked(world));
            Assert.That(world.Player.Money, Is.GreaterThanOrEqualTo(0));
            var debt = world.Debts.Single(d => d.Debtor == LifeWorld.PlayerId && d.Creditor == "zhou");
            Assert.That(debt.Amount, Is.GreaterThan(0));
            Assert.That(world.PlayerDay(0).Any(n => n.Text.Contains("赊着")), Is.True);
            // Paying it back once they have it (as much as they have).
            Assert.That(world.PlayerChoices("zhou").Any(c => c.Kind == "repay"), Is.EqualTo(world.Player.Money >= 1));
        }

        [Test]
        public void ABunkRestsThemBetterThanSleepingRough()
        {
            double Night(bool bunk, out LifeWorld world)
            {
                // Up since six, to bed at two: a short night.
                world = World();
                world.PlayerAt("tavern", At(1, 6));
                if (bunk)
                    world.PlayerDo("lodge", "wang", "tavern", At(1, 21));
                world.PlayerDo(LifeWorld.SleepDeed, "", "", At(2, 2));
                world.Advance(At(2, 7));
                return world.PlayerTiredness;
            }
            double rested = Night(true, out var lodged), rough = Night(false, out var outside);
            Assert.That(rested, Is.LessThan(rough - .15), $"a bunk {rested:0.00}, rough {rough:0.00}");
            Assert.That(lodged.PlayerDays[0].Slept, Is.EqualTo("铺位"));
            Assert.That(outside.PlayerDays[0].Slept, Is.EqualTo("露宿"));
            Assert.That(lodged.Player.Money, Is.LessThan(outside.Player.Money), "the bunk was paid for");
            Assert.That(lodged.Talks.Any(t => t.Kind == "lodge" && t.Outcome == "ok" && t.B == "wang"), Is.True);
        }

        [Test]
        public void UpstairsByTheBedsItIsTheBunkTheyPaidForAnotherHouseIsNot()
        {
            // (The keeper lives over his tavern: up there one is at his home, in the same house.)
            var town = LifeCode.Evaluate(Town + "life.place{ id = 'over', name = '楼上', kind = 'home', building = '酒楼', at = {40, 0, 3}, inside = true }", out string error);
            Assert.That(error, Is.Empty);
            town.Place("tavern").Building = "酒楼";
            foreach (var (place, well) in new[] { ("tavern", true), ("over", true), ("bakery", false) })
            {
                var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
                world.PlayerAt("tavern", At(1, 20));
                world.PlayerDo("lodge", "wang", "tavern", At(1, 21));
                world.PlayerAt(place, At(1, 22));
                world.PlayerDo(LifeWorld.SleepDeed, "", "", At(1, 23));
                world.Advance(At(1, 23.5));
                Assert.That(world.Player.Doing, Is.EqualTo("sleep"));
                Assert.That((world.PlayerByBed, world.PlayerSleepsWell), Is.EqualTo((well, well)), place);
            }
        }

        [Test]
        public void OnTheQuayTheyCarryForPayAsTheDockersDo()
        {
            var world = World();
            // The ship comes every other day: the second.
            world.PlayerAt("quay", At(2, 8.8));
            world.PlayerDo(LifeWorld.WorkDeed, "", "carry", At(2, 9.05));
            world.Advance(At(2, 9.5));
            Assert.That(world.Player.Doing, Is.EqualTo("work"), "working, or waiting for loads while the ship is in");
            double flour = world.Stock("zhou").TryGetValue("flour", out double f) ? f : 0;
            world.Advance(At(2, 16));
            var day = world.PlayerDays[1];
            Assert.That(day.Trips, Is.GreaterThanOrEqualTo(1), string.Join("\n", world.PlayerDay(1).Select(n => LifeLog.Clock(n.Time) + " " + n.Text)));
            Assert.That(day.Earned, Is.GreaterThan(5), "the hours while the ship was in, and the trips");
            Assert.That(world.Economy(1), Does.Contain("外乡人"), "counted among who carried");
            Assert.That(world.PlayerResting, Is.False, "done when the goods were in and the ship gone");
            Assert.That(world.PlayerWoke, Does.Contain("收工"));
            Assert.That(world.Player.Money, Is.GreaterThan(30));
        }

        [Test]
        public void TheySellWhatTheyCarryToWhoeverBuysIt()
        {
            // The tavern keeper takes bread in (and sells it at his tables).
            var world = World(Town + "life.trade{ who = 'wang', sells = { 'bread' }, buys = { 'bread' }, keep = { bread = 10 } }\n");
            world.PlayerAt("bakery", At(1, 7));
            world.PlayerDo("buy", "zhou", "bread", At(1, 7.1));
            world.PlayerAt("tavern", At(1, 12));
            world.Advance(At(1, 12.2));
            var sell = world.PlayerChoices("wang").FirstOrDefault(c => c.Kind == "sell" && c.Detail == "bread");
            Assert.That(sell, Is.Not.Null, string.Join(", ", world.PlayerChoices("wang").Select(c => c.Kind + " " + c.Detail)) + " | carrying " + Bread(world.Player.Stock) + " | " + string.Join(",", world.Town.Trades.Where(x => x.Who == "wang").SelectMany(x => x.Buys)) + " | " + Talked(world));
            double money = world.Player.Money, his = Bread(world.Stock("wang"));
            var talk = world.PlayerDo("sell", "wang", "bread");
            Assert.That(talk?.Outcome, Is.EqualTo("ok"));
            Assert.That(world.Player.Money, Is.EqualTo(money + sell.Amount).Within(1e-9));
            Assert.That(Bread(world.Stock("wang")), Is.EqualTo(his + 1).Within(1e-9));
            Assert.That(Bread(world.Player.Stock), Is.EqualTo(0));
            Assert.That(sell.Amount, Is.LessThan(world.PriceOf("wang", "bread")), "wholesale");
        }

        [Test]
        public void ADaysLivingIsPaidOnceTheyLiveHere()
        {
            var never = World();
            never.Advance(At(4, 0));
            Assert.That(never.Player.Money, Is.EqualTo(30), "nowhere: nothing paid");
            Assert.That(never.PlayerDays, Is.Empty);
            var here = World();
            here.PlayerAt("quay", At(1, 6));
            here.Advance(At(4, 0));
            Assert.That(here.Player.Money, Is.EqualTo(27).Within(1e-9), "a coin a day, three days");
            Assert.That(here.PlayerDays[2].Money, Is.EqualTo(27).Within(1e-9));
        }

        [Test]
        public void ThePlayerLivingIsReadBackTheSame()
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            LifeWorld Make()
            {
                var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
                world.PlayerAt("bakery", At(1, 7));
                world.PlayerDo("buy", "zhou", "bread", At(1, 7.1));
                world.PlayerAt("tavern", At(1, 20));
                world.PlayerDo("lodge", "wang", "tavern", At(1, 21));
                world.PlayerDo(LifeWorld.SleepDeed, "", "", At(1, 21.1));
                world.PlayerAt("quay", At(2, 8.8));
                world.PlayerDo(LifeWorld.WorkDeed, "", "carry", At(2, 9.05));
                world.PlayerDo(LifeWorld.EatDeed, "", "", At(2, 12));
                return world;
            }
            LifeSaveTests.Check(town, Make, new[] { At(1, 12), At(1, 23), At(2, 9.3), At(2, 10.1), At(2, 12.5), At(2, 14.9) }, At(3, 2));
        }
    }
}
