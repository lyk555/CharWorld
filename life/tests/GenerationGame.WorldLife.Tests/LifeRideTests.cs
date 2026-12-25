using System;
using System.IO;
using System.Linq;
using GenerationGame.WorldLife;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace GenerationGame.Tests
{
    /// <summary>Going otherwise than on foot (Docs/CreaturesAndVehicles_Plan_20261221.md 7): horses ridden, carts loaded, boats out at sea, lines, engines and what they burn.</summary>
    public class LifeRideTests
    {
        const string Town = @"
life.weather{ clear = 1 }
life.place{ id = 'h.zhou', name = '老周家', kind = 'home', at = {0, 0, 0}, inside = true }
life.place{ id = 'h.liu', name = '大刘家', kind = 'home', at = {380, 10, 0}, inside = true }
life.place{ id = 'stable', name = '马棚', kind = 'stable', at = {-15, 0, 0} }
life.place{ id = 'quay', name = '码头', kind = 'quay', at = {400, 0, 0} }
life.place{ id = 'bakery', name = '面包铺', kind = 'bakery', at = {60, 0, 0}, open = {6, 18}, keeper = 'zhou', inside = true }
life.person{ id = 'zhou', name = '老周', who = 'a baker', home = 'h.zhou', work = 'bakery', money = 200, nature = { diligent = 1 } }
life.habit('zhou', { { from = 6, at = 'quay', doing = 'walk' }, { from = 9, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'liu', name = '大刘', who = 'a carter', home = 'h.liu', work = 'quay', money = 50, wage = 3, nature = { diligent = 1 } }
life.habit('liu', { { from = 6, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.animal{ id = 'horse', species = 'horse', name = '栗子', owner = 'zhou', home = 'stable' }
";

        static LifeTown Read(string more, string town = Town)
        {
            var read = LifeCode.Evaluate(town + more, out string error);
            Assert.That(read, Is.Not.Null, error);
            return read;
        }

        static double At(int day, double hour) => (day - 1) * LifeWorld.Day + hour * LifeWorld.Hour;

        static double Took(LifeWorld w, string who, string place, int day) =>
            w.Events.Where(e => e.Kind == LifeEvent.Kinds.Go && e.Person == who && e.Place == place && LifeWorld.DayOf(e.Time) == day - 1).Select(e => e.Seconds).DefaultIfEmpty(double.NaN).First();

        [Test]
        public void TheBakerRidesToTheQuayAndTheHorseStandsThereTillHeRidesBack()
        {
            var w = new LifeWorld(Read(""), 3, At(1, 4));
            w.Advance(At(1, 6.4));
            double ridden = Took(w, "zhou", "quay", 1), walked = new LifeWorld(Read("life.species{ id = 'horse', carries = 0 }"), 3, At(1, 4)) is LifeWorld on && Advanced(on, At(1, 6.4)) ? Took(on, "zhou", "quay", 1) : 0;
            Assert.That(ridden, Is.LessThan(walked * .8), $"rode {ridden:0} s, on foot {walked:0} s");
            var horse = w.Creature("horse");
            w.Advance(At(1, 8));
            Assert.That(horse.Body.Place, Is.EqualTo("quay"));
            Assert.That(horse.Shut, "tied up there");
            Assert.That(Math.Abs(horse.Body.Where(w.Now)[0] - 400), Is.LessThan(8));
            w.Advance(At(1, 23));
            Assert.That(Math.Abs(horse.Body.Where(w.Now)[0]), Is.LessThan(90), "taken home again");
            Assert.That(horse.Rider, Is.Empty);
        }

        static bool Advanced(LifeWorld w, double to)
        {
            w.Advance(to);
            return true;
        }

        [Test]
        public void WhereTheyAreFollowsTheHorseWhileTheyRide()
        {
            var w = new LifeWorld(Read(""), 3, At(1, 4));
            double at = At(1, 5);
            while (!w.StateOf("zhou").Riding(w.Now) && at < At(1, 8))
                w.Advance(at += 5);
            var s = w.StateOf("zhou");
            var horse = w.Creature("horse").Body;
            Assert.That(s.Riding(w.Now));
            double middle = (s.RideOn + s.RideOff) / 2;
            Assert.That(s.Where(middle)[0], Is.EqualTo(horse.Where(middle)[0]).Within(.5));
            Assert.That(s.Where(s.Arrive)[0], Is.EqualTo(s.To[0]).Within(.01));
            var copy = w.Copy();
            copy.Advance(s.Arrive + 60);
            Assert.That(copy.Creature("horse").Body.Place, Is.EqualTo("quay"), "read back in the middle of the ride, it goes on");
        }

        [Test]
        public void TheHorseWaitsForWhoeverIsStoppedOnTheWayToIt()
        {
            var w = new LifeWorld(Read(""), 3, At(1, 4));
            var s = w.StateOf("zhou");
            for (double at = At(1, 5); s.Ride.Length == 0 && at < At(1, 8); at += 2)
                w.Advance(at);
            Assert.That(s.Walking && !s.Riding(w.Now) && w.Now < s.RideOn);
            w.Advance(w.Now + (s.RideOn - w.Now) / 2);
            double left = s.Arrive - w.Now, till = s.RideOn - w.Now;
            var here = s.Where(w.Now);
            var horse = w.Creature("horse");
            var there = horse.Body.Where(w.Now);
            Assert.That(w.PlayerStays("zhou"), Is.Not.Null);
            w.Advance(w.Now + 12 * LifeWorld.Minute);
            Assert.That(s.Where(w.Now)[0], Is.EqualTo(here[0]).Within(.01));
            Assert.That(horse.Body.Where(w.Now)[0], Is.EqualTo(there[0]).Within(.01), "it does not go without him");
            w.PlayerLeaves("zhou");
            Assert.That(s.Arrive - w.Now, Is.EqualTo(left).Within(1));
            Assert.That(s.RideOn - w.Now, Is.EqualTo(till).Within(1));
            double middle = (s.RideOn + s.RideOff) / 2;
            Assert.That(s.Where(middle)[0], Is.EqualTo(horse.Body.Where(middle)[0]).Within(.5));
            // Riding, nobody stops.
            w.Advance(middle);
            Assert.That(w.PlayerStays("zhou"), Is.Null);
            w.Advance(s.Arrive + 60);
            Assert.That(horse.Body.Place, Is.EqualTo("quay"));
            Assert.That(s.Walking, Is.False);
        }

        const string Trade = @"
life.goods{ id = 'flour', name = '面粉', price = .5, size = 'load', per = 40, pack = '袋' }
life.goods{ id = 'bread', name = '面包', price = 1, food = true }
life.make{ who = 'zhou', makes = 'bread', per_hour = 4, uses = { flour = 1 } }
life.trade{ who = 'zhou', sells = { 'bread' }, keep = { bread = 30, flour = 400 } }
life.ship{ at = 'quay', every = 1, from = 6, to = 12, sells = { flour = .25 }, buys = { bread = 1 } }
life.larder('h.zhou', { bread = 50 })
life.larder('h.liu', { bread = 50 })
";

        [Test]
        public void ACartTakesTenSacksWhereABackTakesOne()
        {
            (int Trips, double Cleared) Day(string more)
            {
                var w = new LifeWorld(Read(Trade + more), 3, At(1, 4));
                w.Advance(At(2, 0));
                string line = LifeLog.Write(w, 0, 1).Split('\n').FirstOrDefault(l => l.Contains("码头上")) ?? "";
                var m = System.Text.RegularExpressions.Regex.Match(line, "扛了 (\\d+) 趟");
                var c = System.Text.RegularExpressions.Regex.Match(line, "；(\\d+):(\\d+) 搬完");
                Assert.That(m.Success, LifeLog.Write(w, 0, 1));
                return (int.Parse(m.Groups[1].Value), c.Success ? int.Parse(c.Groups[1].Value) + int.Parse(c.Groups[2].Value) / 60.0 : 99);
            }
            var backs = Day("");
            var cart = Day("life.animal{ id = 'horse2', species = 'horse', owner = 'liu', home = 'h.liu' } life.thing{ id = 'wagon', kind = 'wagon', name = '大刘的马车', owner = 'liu', at = 'quay' }");
            Assert.That(cart.Trips, Is.LessThan(backs.Trips), $"{backs} -> {cart}");
            Assert.That(cart.Cleared, Is.LessThan(backs.Cleared));
        }

        [Test]
        public void FishingBoatsGoOutInTheMorningAndNotInAStorm()
        {
            const string fish = @"
life.goods{ id = 'fish', name = '鱼', price = 2, food = true }
life.make{ who = 'liu', makes = 'fish', per_hour = 2 }
life.thing{ id = 'boat', kind = 'boat', name = '大刘的船', owner = 'liu', at = 'quay', sails = {700, 60, 0} }
";
            string Sea = Town.Replace("life.habit('liu', { { from = 6, at = 'work', doing = 'work' }, { from = 18,", "life.habit('liu', { { from = 5, at = 'work', doing = 'work' }, { from = 11,");
            var w = new LifeWorld(Read(fish, Sea), 3, At(1, 4));
            w.Advance(At(1, 8));
            var boat = w.Vehicle("boat");
            Assert.That(boat.AtSea(w.Now));
            Assert.That(w.StateOf("liu").Boat, Is.EqualTo("boat"));
            Assert.That(w.BoatAt(boat, w.Now).Value.At[0], Is.GreaterThan(600), "at its ground");
            w.Advance(At(1, 13));
            Assert.That(boat.AtSea(w.Now), Is.False);
            Assert.That(w.StateOf("liu").Boat, Is.Empty);
            Assert.That(w.Stock("liu")["fish"], Is.GreaterThan(5));
            Assert.That(w.Events.Any(e => e.Other == "landed" && e.Doing.Contains("条鱼")));
            var storm = new LifeWorld(Read(fish, Sea.Replace("clear = 1", "storm = 1")), 3, At(1, 4));
            storm.Advance(At(1, 8));
            Assert.That(storm.Vehicle("boat").AtSea(storm.Now), Is.False);
        }

        [Test]
        public void ALineTakesThemRoundTheTownForAFare()
        {
            const string bus = @"
life.place{ id = 'stop.a', name = '东站', kind = 'square', at = {5, 10, 0} }
life.place{ id = 'stop.b', name = '西站', kind = 'square', at = {3000, 10, 0} }
life.place{ id = 'far', name = '工厂', kind = 'work', at = {3010, 0, 0} }
life.line{ id = 'bus', vehicle = 'bus', name = '公共汽车', stops = { 'stop.a', 'stop.b' }, hours = { 5.5, 6, 6.25, 6.5, 7, 8 }, stays = 5, fare = 2 }
life.person{ id = 'gong', name = '小工', who = 'a worker', home = 'h.zhou', work = 'far', money = 40 }
life.habit('gong', { { from = 6, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'sleep' } })
";
            var w = new LifeWorld(Read(bus), 3, At(1, 4));
            w.Advance(At(1, 9));
            Assert.That(Took(w, "gong", "far", 1), Is.LessThan(2800), "on foot it is over fifty minutes");
            Assert.That(w.StateOf("gong").Place, Is.EqualTo("far"));
            Assert.That(w.LineNow(w.Town.Lines[0], At(1, 7) + 60).Value.Stop, Is.EqualTo(0));
            Assert.That(w.LineNow(w.Town.Lines[0], At(1, 15)), Is.Null);
        }

        [Test]
        public void AnEngineBurnsWhatIsBought()
        {
            const string car = @"
life.goods{ id = 'petrol', name = '汽油', price = 2 }
life.place{ id = 'garage', name = '加油站', kind = 'shop', at = {30, 30, 0}, open = {6, 20}, keeper = 'wu' }
life.person{ id = 'wu', name = '吴师傅', who = 'a mechanic', home = 'h.liu', work = 'garage', money = 5 }
life.habit('wu', { { from = 6, at = 'work', doing = 'work' } })
life.trade{ who = 'wu', sells = { 'petrol' }, keep = { petrol = 500 } }
life.vehicle{ id = 'car', burns = 25, tank = 12 }
life.species{ id = 'horse', carries = 0 }
life.thing{ id = 'car.zhou', kind = 'car', name = '老周的车', owner = 'zhou', at = 'h.zhou' }
";
            var w = new LifeWorld(Read(car), 3, At(1, 4));
            var v = w.Vehicle("car.zhou");
            double tank = v.Tank;
            w.Advance(At(1, 6.5));
            Assert.That(v.Tank, Is.LessThan(tank), "driven to the quay");
            w.Advance(At(4, 0));
            Assert.That(w.StateOf("wu").Money, Is.GreaterThan(5), "it was filled");
        }

        [Test]
        public void ThePlayerHiresAHorseRidesItAndRunsSomeoneOver()
        {
            var w = new LifeWorld(Read(""), 3, At(1, 4));
            w.Advance(At(1, 5));
            w.PlayerDo(LifeWorld.AtDeed, "", "stable");
            w.Advance(At(1, 5.05));
            Assert.That(w.PlayerMayRide("horse"), Does.Contain("不是你的"));
            Assert.That(w.HirePrice("horse"), Is.EqualTo(3));
            w.PlayerDo(LifeWorld.HireDeed, "horse", "");
            w.PlayerDo(LifeWorld.MountDeed, "horse", "");
            w.Advance(At(1, 5.1));
            Assert.That(w.PlayerRide, Is.EqualTo("horse"));
            Assert.That(w.PlayerMayRide("horse"), Does.Contain("有人"));
            w.PlayerDo(LifeWorld.RunOverDeed, "liu", "9");
            w.PlayerDo(LifeWorld.GetDownDeed, "", "100,5,0,90,400");
            w.Advance(At(1, 5.3));
            Assert.That(w.PlayerRide, Is.Empty);
            Assert.That(w.Creature("horse").Body.Where(w.Now)[0], Is.EqualTo(100));
            Assert.That(w.SickDays("liu"), Is.GreaterThan(0));
            Assert.That(w.Events.Any(e => e.Other == "ranover" && e.Doing.Contains("骑着栗子把大刘撞伤了")));
        }

        [Test]
        public void WhatStandsInTheSceneAndIsNobodysThePlayerMayTake()
        {
            var w = new LifeWorld(Read("life.goods{ id = 'petrol', name = '汽油', price = 2 }"), 3, At(1, 4));
            w.Advance(At(1, 5));
            Assert.That(w.PlayerMayRide("vehicle.car"), Is.Not.Empty);
            w.PlayerDo(LifeWorld.FoundDeed, "vehicle.car", "car,10,20,0,90");
            Assert.That(w.PlayerMayRide("vehicle.car"), Is.Empty);
            var car = w.Vehicle("vehicle.car");
            Assert.That(car.Body.Where(w.Now), Is.EqualTo(new double[] { 10, 20, 0 }));
            double far = w.RangeOf(car);
            Assert.That(far, Is.EqualTo(car.Tank / .7 * 1000).Within(1));
            w.PlayerDo(LifeWorld.MountDeed, "vehicle.car", "");
            w.PlayerDo(LifeWorld.GetDownDeed, "", "200,20,0,90," + far.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.That(car.Tank, Is.EqualTo(0).Within(1e-6));
            Assert.That(w.PlayerMayRide("vehicle.car"), Is.EqualTo("没油了"));
            w.Player.Stock["petrol"] = 15;
            Assert.That(w.PlayerMayRide("vehicle.car"), Is.Empty, "it is filled from what they carry");
            w.PlayerDo(LifeWorld.MountDeed, "vehicle.car", "");
            Assert.That(car.Tank, Is.EqualTo(15).Within(1e-9));
            Assert.That(w.PlayerRide, Is.EqualTo("vehicle.car"));
            // The town's code taken anew leaves it be, and nobody of the town takes it.
            w.TakeTown(Read(""));
            Assert.That(w.Vehicle("vehicle.car"), Is.Not.Null);
            Assert.That(w.MayUse("zhou", "vehicle.car", w.Now), Is.False);
        }

        [Test]
        public void ATrainComesByTheClockAndTheGoodsWithIt()
        {
            var town = Read("life.goods{ id = 'cloth', name = '布', price = 4 } life.line{ id = 'east', vehicle = 'train', name = '十点的火车', at = 'quay', hours = {10}, stays = 20 } life.ship{ at = 'quay', every = 1, from = 9, to = 12, sells = { cloth = 2 }, vehicle = 'train' }");
            var w = new LifeWorld(town, 3, At(1, 4));
            var line = town.Lines[0];
            Assert.That(w.LineNow(line, At(1, 9.9)).Value.Stop, Is.EqualTo(-1), "coming in");
            Assert.That(w.LineNow(line, At(1, 10.2)).Value.Stop, Is.EqualTo(0), "standing");
            Assert.That(w.LineNow(line, At(1, 10.4)).Value.Stop, Is.EqualTo(1), "going");
            Assert.That(w.LineNow(line, At(1, 11)), Is.Null);
            w.Advance(At(1, 23));
            string log = LifeLog.Write(w, 0, 1);
            Assert.That(log, Does.Contain("班线：10:00 十点的火车到了").And.Contain("10:20 开走").And.Contain("火车来了"));
        }

        [Test]
        public void ANewKindOfVehicleIsNumbersNotProgram()
        {
            var town = Read("life.vehicle{ id = 'barrow', like = 'wheelbarrow', name = '木头独轮车', speed = 400 } life.thing{ id = 'b', kind = 'barrow', name = '老周的独轮车', owner = 'zhou', at = 'h.zhou' }");
            Assert.That(town.VehicleAs("barrow").Speed, Is.EqualTo(120), "held");
            Assert.That(town.VehicleAs("barrow").Road, Is.EqualTo("narrow"));
            Assert.That(LifeCode.Evaluate(Town + "life.vehicle{ id = 'x', goes = 'underground' }", out string error), Is.Null);
            Assert.That(error, Does.Contain("wheels, rail, water, air"));
            var w = new LifeWorld(town, 3, At(1, 4));
            var hands = new LifeHands(() => w) { SetRules = r => w.TakeRules(r) };
            var ran = hands.Run("print(world.vehicle{ id = 'barrow', speed = 1.5 }.speed, #world.vehicles())");
            Assert.That((string)ran.Receipt?["printed"], Is.EqualTo("1.5\t1"), ran.Error);
            Assert.That(LifeRules.Read(w.Town.Rules.Write()).Vehicles["barrow"]["speed"].Value<double>(), Is.EqualTo(1.5));
        }

        /// <summary>Straight ways, on a floor one goes straight along anywhere but where Barred says (LifeParked asks it).</summary>
        sealed class OpenFloor : ILifePaths, ILifeFloor
        {
            public Func<double[], double[], bool> Barred = (a, b) => false;
            public int Asked;

            public double Metres(double[] a, double[] b) => Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]));
            public double[][] Way(double[] a, double[] b) => new[] { a, b };

            public bool Clear(double[] a, double[] b)
            {
                ++Asked;
                return !Barred(a, b);
            }
        }

        const string Street = @"
life.weather{ clear = 1 }
life.place{ id = 'h', name = '老周家', kind = 'home', at = {0, 0, 0}, inside = true }
life.place{ id = 'shop', name = '铺子', kind = 'shop', at = {60, 0, 0}, open = {6, 18}, keeper = 'zhou', inside = true }
life.person{ id = 'zhou', name = '老周', who = 'a baker', home = 'h', work = 'shop', nature = { diligent = 1 } }
life.habit('zhou', { { from = 6, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
";

        // Zhou's way to his shop along the street, with a car left on it (face: degrees from the street's way) or none.
        static double[][] ToTheShop(OpenFloor floor, double? face)
        {
            var w = new LifeWorld(Read("", Street), 3, At(1, 4), floor);
            w.Advance(At(1, 5));
            if (face.HasValue)
                w.PlayerDo(LifeWorld.FoundDeed, "vehicle.car", "car,30,0.4,0," + face.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            double t = At(1, 5);
            while (!w.StateOf("zhou").Walking && t < At(1, 8))
                w.Advance(t += 30);
            Assert.That(w.StateOf("zhou").Walking, "he set off");
            return w.StateOf("zhou").Way;
        }

        // Whether a way keeps this far off the car's middle (30, 0.4) across the street wherever it passes it.
        static double Off(double[][] way)
        {
            double least = double.PositiveInfinity;
            for (int i = 0; i + 1 < way.Length; ++i)
                for (int k = 0; k <= 100; ++k)
                {
                    double x = way[i][0] + (way[i + 1][0] - way[i][0]) * k / 100.0, y = way[i][1] + (way[i + 1][1] - way[i][1]) * k / 100.0;
                    if (Math.Abs(x - 30) < 2.1)
                        least = Math.Min(least, Math.Abs(y - .4));
                }
            return least;
        }

        [Test]
        public void AWayGoesRoundACarLeftInTheStreet()
        {
            var none = ToTheShop(new OpenFloor(), null);
            Assert.That(none.Length, Is.EqualTo(2), "nothing in the way: as the floor gave it");
            var floor = new OpenFloor();
            var way = ToTheShop(floor, 0);
            Assert.That(way.Length, Is.GreaterThan(2));
            Assert.That(Off(way), Is.GreaterThanOrEqualTo(.9 + LifeWorld.FootRound - 1e-6), "round its side, a body off it");
            Assert.That(floor.Asked, Is.GreaterThan(0));
            // (The car stands a little to the north: the south of it is the shorter way.)
            Assert.That(way.Skip(1).Take(way.Length - 2).All(p => p[1] < 0), string.Join(" ", way.Select(p => $"({p[0]:0.#},{p[1]:0.#})")));
            // The south of it walled off: round the north.
            var walled = ToTheShop(new OpenFloor { Barred = (a, b) => a[1] < -.2 || b[1] < -.2 }, 0);
            Assert.That(walled.Skip(1).Take(walled.Length - 2).All(p => p[1] > 0), string.Join(" ", walled.Select(p => $"({p[0]:0.#},{p[1]:0.#})")));
            Assert.That(Off(walled), Is.GreaterThanOrEqualTo(.9 + LifeWorld.FootRound - 1e-6));
            // Across the street, and the street too narrow round it: the way stays as it was.
            var across = ToTheShop(new OpenFloor { Barred = (a, b) => Math.Abs(a[1]) > 1 || Math.Abs(b[1]) > 1 }, 90);
            Assert.That(across.Length, Is.EqualTo(2));
        }

        [Test]
        public void ACartThePlayerTipsOverIsBrokenTillItsOwnerHasItMended()
        {
            var w = new LifeWorld(Read(Trade + "life.animal{ id = 'horse2', species = 'horse', owner = 'liu', home = 'h.liu' } life.thing{ id = 'wagon', kind = 'wagon', name = '大刘的马车', owner = 'liu', at = 'quay' } life.mend{ kind = 'wagon', by = 'zhou', days = 1, price = 5 }"), 3, At(1, 4));
            w.Advance(At(1, 21));
            var wagon = w.Vehicle("wagon");
            Assert.That(wagon.Driver, Is.Empty, "home for the night");
            var was = wagon.Body.Where(w.Now);
            double close = w.StateOf("liu").Close(LifeWorld.PlayerId);
            // Shoved two metres along and over on its side.
            string at = string.Join(",", new[] { was[0] + 2, was[1], was[2], 30 }.Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            w.PlayerDo(LifeWorld.ShoveDeed, "wagon", at + ",tipped");
            Assert.That(wagon.Body.Where(w.Now)[0], Is.EqualTo(was[0] + 2).Within(1e-9), "where it came to rest");
            Assert.That(wagon.Body.Face, Is.EqualTo(30));
            Assert.That(w.ThingState("wagon"), Is.EqualTo("broken"));
            Assert.That(w.ThingWhy("wagon"), Is.EqualTo(LifeWorld.Tipped));
            Assert.That(w.StateOf("liu").Close(LifeWorld.PlayerId), Is.LessThan(close), "its owner holds it against the player");
            // Shoved, not tipped: only where it stands.
            w.PlayerDo(LifeWorld.ShoveDeed, "wagon", at.Replace(",30", ",40") + ",");
            Assert.That(wagon.Body.Face, Is.EqualTo(40));
            // The next day its owner has it mended on the way to work, and it is good again.
            w.Advance(At(3, 12));
            Assert.That(w.ThingState("wagon"), Is.EqualTo("good"), LifeLog.Write(w, 0, 3));
        }
    }
}
