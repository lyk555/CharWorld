using System.Collections.Generic;
using System.IO;
using System.Linq;
using GenerationGame.WorldLife;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>The world's hands in Lua (LifeHands), and someone the god has made or changed (LifeMaking, placed.lua).</summary>
    public class LifeHandsTests
    {
        const string Code = @"
life.place{ id = 'h.zhou', name = '老周家', kind = 'home', at = {0, 0, 0}, inside = true }
life.place{ id = 'h.lin', name = '林嫂家', kind = 'home', at = {20, 0, 0}, inside = true }
life.place{ id = 'square', name = '广场', kind = 'square', at = {10, 10, 0} }
life.person{ id = 'zhou', name = '老周', code = 'people/zhou', home = 'h.zhou', work = 'square', money = 5 }
life.habit('zhou', { { from = 7, at = 'square', doing = 'work' }, { from = 18, at = 'h.zhou', doing = 'rest' }, { from = 22, at = 'h.zhou', doing = 'sleep' } })
life.person{ id = 'lin', name = '林嫂', who = 'a woman in grey', home = 'h.lin', money = 50 }
life.habit('lin', { { from = 8, at = 'square', doing = 'chat' }, { from = 18, at = 'h.lin', doing = 'rest' }, { from = 22, at = 'h.lin', doing = 'sleep' } })
life.thing{ id = 'boat', kind = 'boat', name = '小船', owner = 'zhou', at = 'square' }
";

        static LifeTown Town(string placed = null)
        {
            var files = new List<(string, string)> { ("life.lua", Code) };
            if (placed != null)
                files.Add(("placed.lua", placed));
            var town = LifeCode.Evaluate(files, out string error);
            Assert.That(town, Is.Not.Null, error);
            return town;
        }

        static LifeWorld World()
        {
            var world = new LifeWorld(Town(), 1, 4 * LifeWorld.Hour);
            world.Advance(10 * LifeWorld.Hour);
            return world;
        }

        static string Run(LifeWorld world, string code)
        {
            var (ok, error, receipt) = new LifeHands(() => world).Run(code);
            Assert.That(ok, Is.True, error);
            return (string)receipt["printed"];
        }

        [Test]
        public void NothingWrittenAsAStringIsNil()
        {
            // world.now with someone still to be made and nobody being made now.
            Assert.That(LifeHands.ToLua(new JObject { ["making"] = new JObject { ["now"] = (string)null, ["waiting"] = new JArray("fuji") } }),
                Is.EqualTo("{[\"making\"]={[\"now\"]=nil,[\"waiting\"]={\"fuji\",},},}"));
        }

        [Test]
        public void TheWorldIsAskedByNameOrId()
        {
            var world = World();
            Assert.That(Run(world, "local n = world.now() print(n.day, n.time, n.people)"), Is.EqualTo("1\t10:00\t2"));
            Assert.That(Run(world, "return world.people{ poorest = 1 }[1].name"), Is.EqualTo("老周"));
            Assert.That(Run(world, "return #world.people{ place = '广场' }"), Is.EqualTo("2"));
            Assert.That(Run(world, "local p = world.person('老周') print(p.id, p.things[1].name, p.day[1])"), Is.EqualTo("zhou\t小船\t07:00 square work"));
            Assert.That(Run(world, "return world.places{ kind = 'home', near = {19, 0}, within = 5 }"), Does.Contain("name=\"林嫂家\"").And.Not.Contain("老周家"));
            Assert.That(Run(world, "return world.log(1)"), Does.Contain("第 1 天"));
            Assert.That(Run(world, "return world.log{ who = 'lin' }"), Does.Contain("广场"));
        }

        [Test]
        public void ThingsHappenByNameNowOrLater()
        {
            var world = World();
            Run(world, "world.happen{ kind = 'sick', who = '老周', days = 2 } world.happen{ kind = 'money', who = '林嫂', amount = 20 } world.happen{ kind = 'break', who = '老周' } " +
                       "world.happen{ kind = 'weather', sky = 'storm', days = 1 } world.happen{ kind = 'belief', who = '老周', text = '林嫂短斤少两' }");
            world.Advance(world.Now + 5 * LifeWorld.Minute);
            Assert.That(world.SickDays("zhou"), Is.GreaterThan(1.9));
            Assert.That(world.StateOf("lin").Money, Is.EqualTo(70).Within(1));
            Assert.That(world.ThingState("boat"), Is.EqualTo("broken"));
            // A town whose code writes no weather has the god's, and a clear sky again after it.
            Assert.That(world.WeatherAt(world.Now).Sky, Is.EqualTo(LifeSky.Storm));
            Assert.That(world.SkyShown(world.Now + LifeWorld.Hour * 2), Is.Not.Null);
            Assert.That(world.WeatherAt(world.Now + 2 * LifeWorld.Day).Sky, Is.EqualTo(LifeSky.Clear));
            Assert.That(world.SkyShown(world.Now + 2 * LifeWorld.Day), Is.Null);
            Assert.That(world.StateOf("zhou").Heard.Any(h => h.News.B == "lin"), Is.True, "about whom it names");
            Assert.That(Run(world, "return world.happen{ kind = 'festival', time = '9:00' }"), Is.EqualTo("{day=2, happens=\"festival\", time=\"09:00\"}"));
            world.Advance(LifeWorld.Day + 9.5 * LifeWorld.Hour);
            Assert.That(world.Festival(1), Is.True);
        }

        [Test]
        public void WhatCannotBeSaysWhy()
        {
            var world = World();
            string Fails(string code)
            {
                var (ok, error, _) = new LifeHands(() => world).Run(code);
                Assert.That(ok, Is.False);
                return error;
            }
            Assert.That(Fails("world.happen{ kind = 'sick', who = '王五' }"), Does.Contain("老周").And.Contain("林嫂"));
            Assert.That(Fails("world.happen{ kind = 'eclipse' }"), Does.Contain("festival"));
            Assert.That(Fails("world.people{ nmae = '老周' }"), Does.Contain("named"), "a filter misspelt lets nobody through unsaid");
            Assert.That(new LifeHands(() => world).Run("return #world.people{ name = '老周' }").Receipt["printed"].ToString(), Is.EqualTo("1"), "name for named is understood");
            Assert.That(Fails("world.dance()"), Does.Contain("there are").And.Contain("people"));
            Assert.That(Fails("world.happen{ kind = 'news', text = 'x', day = 1, time = '8:00' }"), Does.Contain("past"));
            Assert.That(Fails("local x = 1\nx.y.z = 2"), Does.Contain("world.lua:2"));
        }

        [Test]
        public void SomeonePutInIsWrittenWithTheirWordsAndMadeByThem()
        {
            string life = TestTemp.Folder("life");
            var town = Town();
            town.People.Add(new LifePerson { Id = "p1", Name = "阿花", Who = "a flower girl, \"red\" hair", Code = "people/p1", At = new double[] { 5, 5, 0 }, HasAt = true, Placed = true });
            town.Left.Add("gone");
            town.Looks["zhou"] = "people/zhou";
            string placed = LifeCode.Write(town);
            var again = Town(placed);
            var girl = again.Person("p1");
            Assert.That((girl.Who, girl.Placed, girl.At[0]), Is.EqualTo(("a flower girl, \"red\" hair", true, 5)));
            Assert.That(LifeMaking.Jobs(again, life).Select(j => j.Id), Is.EquivalentTo(new[] { "lin", "p1" }));
            // The town's code takes her up under her id: she lives as it says now, and placed.lua still reads.
            var both = LifeCode.Evaluate(new[] { ("life.lua", Code + "life.person{ id = 'p1', name = '阿花', who = 'a flower girl', home = 'h.lin' }"), ("placed.lua", placed) }, out string error);
            Assert.That(both, Is.Not.Null, error);
            Assert.That((both.People.Count(p => p.Id == "p1"), both.Person("p1").Placed, both.Person("p1").Home), Is.EqualTo((1, false, "h.lin")));
        }

        [Test]
        public void AChangeIsAJobUntilItIsMade()
        {
            string life = TestTemp.Folder("life");
            var town = Town();
            var files = new Dictionary<string, string> { ["build.lua"] = "-- zhou" };
            PutCode(life, "people/zhou");
            PutCode(life, "people/lin");
            File.WriteAllText(Path.Combine(life, "people/lin/who.txt"), "a woman in grey");
            Assert.That(LifeMaking.Jobs(town, life), Is.Empty);

            LifeMaking.Ask(life, "people/zhou", "a blue robe");
            var job = LifeMaking.Jobs(town, life).Single();
            Assert.That((job.Id, job.Change), Is.EqualTo(("zhou", "a blue robe")));
            Assert.That(LifeMaking.Request(job), Does.Contain("a blue robe").And.Contain("stays as it is"));
            // More asked for while it is made is the next job.
            LifeMaking.Ask(life, "people/zhou", "and a hat");
            LifeMaking.Done(life, job, files);
            Assert.That(LifeMaking.Jobs(town, life).Single().Change, Is.EqualTo("and a hat"));
            LifeMaking.Done(life, LifeMaking.Jobs(town, life).Single(), files);
            Assert.That(LifeMaking.Jobs(town, life), Is.Empty);
            Assert.That(File.Exists(Path.Combine(life, "people/zhou/who.txt")), Is.False, "given outright: never made from words");

            // The protagonist: made from the words the first time, changed after.
            LifeMaking.Ask(life, LifeMaking.Player, "a tall young sailor");
            job = LifeMaking.Jobs(town, life).Single();
            Assert.That((job.Folder, job.Who, job.Change), Is.EqualTo(("player", "a tall young sailor", "")));
            LifeMaking.Done(life, job, files);
            Assert.That(LifeMaking.Jobs(town, life), Is.Empty);
            LifeMaking.Ask(life, LifeMaking.Player, "shorter hair");
            Assert.That(LifeMaking.Jobs(town, life).Single().Change, Is.EqualTo("shorter hair"));
        }

        static void PutCode(string life, string folder)
        {
            Directory.CreateDirectory(Path.Combine(life, folder));
            File.WriteAllText(Path.Combine(life, folder, "build.lua"), "-- someone");
        }
    }
}
