using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>
    /// Machines in the town (Docs/Machines_Plan_20261223.md P1): driven by the wind, running water and animals as those are there, as
    /// strong as the laws of nature make them, feeding a way of making; worn, broken, mended; kept in a world's state.
    /// </summary>
    public class LifeMachineTests
    {
        // The trading town (LifeCraftTests) with a miller, whose place has a mill.
        const string Miller = LifeCraftTests.Town + @"
life.place{ id = 'mill', name = '磨坊', kind = 'shop', at = {60, 40, 20}, open = {6, 19}, keeper = 'mo' }
life.place{ id = 'h9', kind = 'home', at = {60, 60, 20}, inside = true }
life.person{ id = 'mo', name = '老莫', code = 'people/mo', home = 'h9', work = 'mill', money = 200, nature = { diligent = .9 } }
life.habit('mo', { { from = 7, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'eat' }, { from = 21, at = 'home', doing = 'sleep' } })
life.goods{ id = 'grain', name = '麦子', price = .2 }
life.goods{ id = 'meal', name = '粗粉', price = .5 }
life.make{ who = 'mo', makes = 'meal', per_hour = 4, uses = { grain = 1 }, work = 'grind' }
life.trade{ who = 'mo', sells = { 'meal' }, keep = { meal = 5000, grain = 9000 } }
life.mend{ kind = 'machine', by = 'tie', days = 2, price = 10 }
";
        const string Windmill = "life.machine{ id = 'sails', name = '风磨', owner = 'mo', at = 'mill', drive = 'wind', parts = { 'sails', 'gear', 'millstone' }, wide = 14, fit = .5 }\n";
        const string Watermill = "life.machine{ id = 'wheel', name = '水磨', owner = 'mo', at = 'mill', drive = 'stream', parts = { 'waterwheel', 'gear', 'millstone' } }\n";

        static string Sky(string sky) => $"life.weather{{ clear = {(sky == "clear" ? 1 : 0)}, cloudy = {(sky == "cloudy" ? 1 : 0)}, rain = 0, storm = {(sky == "storm" ? 1 : 0)}, lasts = 72 }}\n";

        static LifeWorld World(string code, List<LifeStream> streams = null, ulong seed = 1)
        {
            var town = LifeCode.Evaluate(code, out string error);
            Assert.That(error, Is.Empty);
            town.Streams = streams;
            return new LifeWorld(town, seed, 4 * LifeWorld.Hour);
        }

        static LifeStream Brook(double drop, double falls = 0) => new LifeStream { Name = "brook", From = new[] { 40.0, 45, 20 + drop }, To = new[] { 90.0, 45, 20 }, Width = 1.5, Depth = .3, Falls = falls };

        static double Meal(LifeWorld w) => w.Stock("mo").TryGetValue("meal", out double n) ? n : 0;
        static double Milled(LifeWorld w, double hours = 24)
        {
            double was = Meal(w);
            w.Advance(w.Now + hours * LifeWorld.Hour);
            return Meal(w) - was;
        }

        static void Wrong(string line, string said)
        {
            Assert.That(LifeCode.Evaluate(Miller + line, out string error), Is.Null);
            Assert.That(error, Does.Contain(said));
        }

        [Test]
        public void MillsAsMuchFasterAsTheWindIsStrong()
        {
            double hand = Milled(World(Miller + Sky("cloudy"))), wind = Milled(World(Miller + Sky("cloudy") + Windmill));
            Assert.That(hand, Is.GreaterThan(10));
            // (Never more than ten times: a tenth of the work is feeding it.)
            Assert.That(wind / hand, Is.InRange(2, 10));
        }

        [Test]
        public void StandsWithoutWindAndInAStorm()
        {
            // As by hand: not a grain more, not a grain less. (A seed whose first day blows so all through.)
            foreach (string sky in new[] { "clear", "storm" })
            {
                bool Still(LifeWorld x) => Enumerable.Range(0, 30).Select(h => x.WeatherAt(x.Now + h * LifeWorld.Hour / 2).WindSpeed).All(v => sky == "clear" ? v < 3 : v > 11);
                ulong seed = Enumerable.Range(1, 200).Select(n => (ulong)n).First(n => Still(World(Miller + Sky(sky), null, n)));
                var w = World(Miller + Sky(sky) + Windmill, null, seed);
                Assert.That(w.MachineGives(w.Thing("sails"), w.Now, out string why), Is.Zero);
                Assert.That(why, Does.Contain(sky == "clear" ? "风太小" : "风太大"));
                Assert.That(Milled(w, 14.5), Is.EqualTo(Milled(World(Miller + Sky(sky), null, seed), 14.5)).Within(1e-6));
                if (sky == "clear")
                    Assert.That(w.Economy(0), Does.Contain("风磨没转").And.Contain("风太小"));
            }
        }

        [Test]
        public void WaterDrivesByItsFall()
        {
            var level = World(Miller + Watermill, new List<LifeStream> { Brook(0) });
            Assert.That(level.MachineGives(level.Thing("wheel"), level.Now, out string why), Is.Zero);
            Assert.That(why, Does.Contain("没有落差"));
            var none = World(Miller + Watermill, new List<LifeStream>());
            none.MachineGives(none.Thing("wheel"), none.Now, out why);
            Assert.That(why, Does.Contain("没有溪水"));
            double Gives(LifeStream s)
            {
                var w = World(Miller + Watermill, new List<LifeStream> { s });
                return w.MachineGives(w.Thing("wheel"), w.Now, out _);
            }
            Assert.That(Gives(Brook(.5)), Is.GreaterThan(75));
            Assert.That(Gives(Brook(3, 2.5)), Is.GreaterThan(Gives(Brook(.5))));
            // Half a cubic metre a second down a stony bed of a hundredth's slope: a brook as brooks are.
            Assert.That(Brook(.5).Flow, Is.InRange(.2, .8));
        }

        [Test]
        public void ReadsStreams()
        {
            var all = LifeStream.Read("{ \"answer\": [ { \"stream\": \"溪\", \"from\": [0,0,1], \"to\": [10,0,3], \"width\": 2, \"depth\": 0.4 }, { \"building\": \"x\" } ] }");
            Assert.That(all, Has.Count.EqualTo(1));
            Assert.That(all[0].From[2], Is.EqualTo(3), "down from the higher end");
        }

        [Test]
        public void AnAnimalTurnsItTillItIsTired()
        {
            var w = World(Miller + Sky("clear") + @"
life.animal{ id = 'horse.mo', species = 'horse', owner = 'mo', home = 'h9' }
life.machine{ id = 'gin', name = '马拉磨', owner = 'mo', at = 'mill', drive = 'horse', animals = { 'horse.mo' }, parts = { 'gin', 'gear', 'millstone' } }
");
            double gives = w.MachineGives(w.Thing("gin"), w.Now, out _);
            Assert.That(gives, Is.InRange(150, 450), "a horse, through a gin, a gear and stones");
            w.Advance(17.9 * LifeWorld.Hour);
            Assert.That(w.MachineNow("gin").Pulled, Is.InRange(5, 8.6));
            w.MachineNow("gin").Pulled = 8;
            Assert.That(w.MachineGives(w.Thing("gin"), w.Now, out string why), Is.Zero);
            Assert.That(why, Does.Contain("累"));
            w.Creature("horse.mo").Gone = true;
            w.MachineGives(w.Thing("gin"), w.Now, out why);
            Assert.That(why, Does.Contain("没有牲口"));
        }

        [Test]
        public void BreaksAndIsMendedAndTheyWorkByHandMeanwhile()
        {
            var w = World(Miller + Sky("cloudy") + Windmill);
            w.Advance(LifeWorld.Day + 6 * LifeWorld.Hour);
            w.MachineNow("sails").Worn = 1;
            w.Advance(LifeWorld.Day + 7.5 * LifeWorld.Hour);
            Assert.That(w.ThingState("sails"), Is.Not.EqualTo("good"));
            double was = Meal(w);
            w.Advance(LifeWorld.Day + 18 * LifeWorld.Hour);
            Assert.That(Meal(w) - was, Is.InRange(10, 44), "by hand");
            w.Advance(5 * LifeWorld.Day);
            Assert.That(w.ThingState("sails"), Is.EqualTo("good"));
            string log = string.Join("\n", Enumerable.Range(0, 5).Select(w.Economy));
            Assert.That(log, Does.Contain("坏了").And.Contain("来修").And.Contain("修好了").And.Contain("机器："));
        }

        [Test]
        public void ABellowsMakesTheFireHotter()
        {
            const string bellows = "life.machine{ id = 'blow', name = '大风箱', owner = 'tie', at = 'smithy', drive = 'wind', parts = { 'sails', 'cam', 'bellows' } }\n";
            var plain = World(Miller + Sky("cloudy"));
            var blown = World(Miller + Sky("cloudy") + bellows);
            Assert.That(plain.HeatAt(plain.Town.Place("smithy")), Is.EqualTo(1200));
            Assert.That(blown.HeatAt(blown.Town.Place("smithy")), Is.InRange(1250, 1600));
            Assert.That(blown.HeatAt(blown.Town.Place("mill")), Is.EqualTo(plain.HeatAt(plain.Town.Place("mill"))));
        }

        [Test]
        public void StopsWhenThereIsNothingToGrind()
        {
            var w = World(Miller + Sky("cloudy") + Windmill);
            var stock = (SortedDictionary<string, double>)w.Stock("mo");
            stock["grain"] = 20;
            w.Advance(20 * LifeWorld.Hour);
            Assert.That(w.MachineNow("sails").Ran, Is.LessThan(5));
            Assert.That(stock.ContainsKey("grain"), Is.False);
        }

        [Test]
        public void IsKeptInTheWorldsState()
        {
            string code = Miller + "life.weather{ clear = .3, cloudy = .5, rain = .15, storm = .05, lasts = 6 }\n" + Windmill;
            var w = World(code);
            w.Advance(2.5 * LifeWorld.Day);
            var text = new StringWriter();
            w.SaveState(text);
            var town = LifeCode.Evaluate(code, out _);
            var back = LifeWorld.LoadState(town, new StringReader(text.ToString()));
            Assert.That(back.MachineNow("sails").Ran, Is.EqualTo(w.MachineNow("sails").Ran));
            foreach (var x in new[] { w, back })
                x.Advance(5 * LifeWorld.Day);
            Assert.That(Meal(back), Is.EqualTo(Meal(w)));
            Assert.That(back.MachineNow("sails").Worn, Is.EqualTo(w.MachineNow("sails").Worn));
        }

        [Test]
        public void SaysWhatDoesNotGoTogether()
        {
            Wrong("life.machine{ id = 'x', owner = 'mo', at = 'mill', drive = 'wind', parts = { 'gear' } }", "what wind drives: sails");
            Wrong("life.machine{ id = 'x', owner = 'mo', at = 'mill', drive = 'wind', parts = { 'sails' } }", "no work a machine does here");
            Wrong("life.machine{ id = 'x', owner = 'mo', at = 'mill', drive = 'moon', parts = {} }", "drive is what drives it");
            Wrong("life.machine{ id = 'x', owner = 'mo', at = 'mill', drive = 'horse', parts = { 'gin', 'millstone' } }", "animals");
            Wrong("life.make{ who = 'mo', makes = 'meal', per_hour = 1, work = 'think' }", "work is the kind of work");
        }
    }
}
