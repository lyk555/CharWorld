using System;
using System.IO;
using System.Linq;
using GenerationGame.WorldLife;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace GenerationGame.Tests
{
    /// <summary>Animals in the town (Docs/CreaturesAndVehicles_Plan_20261221.md 5): what they are like, how they live, how their own code decides, who gets bitten.</summary>
    public class LifeAnimalTests
    {
        const string Town = @"
life.town{ about = 'a village' }
life.place{ id = 'h.zhou', name = '老周家', kind = 'home', at = {0, 0, 0}, inside = true }
life.place{ id = 'h.wu', name = '吴婶家', kind = 'home', at = {30, 0, 0}, inside = true }
life.place{ id = 'square', name = '广场', kind = 'square', at = {15, 20, 0} }
life.place{ id = 'shop', name = '首饰铺', kind = 'shop', at = {15, -20, 0}, open = {8, 18}, keeper = 'wu', inside = true }
life.place{ id = 'stable', name = '马棚', kind = 'stable', at = {-15, 0, 0} }
life.place{ id = 'nest', name = '老树', kind = 'view', at = {40, -30, 0} }
life.person{ id = 'zhou', name = '老周', who = 'a baker', home = 'h.zhou', money = 50 }
life.habit('zhou', { { from = 6, at = 'home', doing = 'eat' }, { from = 9, at = 'square', doing = 'walk' }, { from = 13, at = 'home', doing = 'rest' }, { from = 19, at = 'square', doing = 'chat' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'wu', name = '吴婶', who = 'a jeweller', home = 'h.wu', work = 'shop', money = 50 }
life.habit('wu', { { from = 7, at = 'home', doing = 'eat' }, { from = 8, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.goods{ id = 'bread', name = '面包', price = 1, food = true }
life.goods{ id = 'egg', name = '鸡蛋', price = 1, food = true }
life.goods{ id = 'ring', name = '银戒指', price = 20, size = 'handful', shiny = true }
life.trade{ who = 'wu', sells = { 'ring' }, keep = { ring = 10 } }
life.larder('h.zhou', { bread = 200 })
life.larder('h.wu', { bread = 200 })
";

        static LifeTown Read(string more, string without = "")
        {
            var town = LifeCode.Evaluate(Town.Replace(without.Length > 0 ? without : "\0", "") + more, out string error);
            Assert.That(town, Is.Not.Null, error);
            return town;
        }

        static string Why(string more)
        {
            Assert.That(LifeCode.Evaluate(Town + more, out string error), Is.Null);
            return error;
        }

        static double At(int day, double hour) => (day - 1) * LifeWorld.Day + hour * LifeWorld.Hour;

        static string[] Did(LifeWorld w, string kind) => w.Events.Where(e => e.Kind == LifeEvent.Kinds.Beast && e.Other == kind).Select(e => e.Doing).ToArray();

        static LifeHands Hands(LifeWorld w) => new LifeHands(() => w) { SetRules = r => w.TakeRules(r) };

        [Test]
        public void ASpeciesIsTheCommonOneWithWhatIsSaidOfIt()
        {
            var town = Read("life.species{ id = 'cat', eats = { 'person' }, run = 900 } life.species{ id = 'dragon', like = 'hawk', name = '龙', height = 4, gives = { meat = 90 } }");
            var cat = town.SpeciesAs("cat");
            Assert.That(cat.Eats, Is.EqualTo(new[] { "person" }));
            Assert.That(cat.Name, Is.EqualTo("猫"), "what is not said is as it is");
            Assert.That(cat.Run, Is.EqualTo(60), "held to what makes sense");
            var dragon = town.SpeciesAs("dragon");
            Assert.That(dragon.Flies && dragon.Plan == "bird");
            Assert.That(dragon.Strength, Is.EqualTo(LifeSpecies.CommonOf("hawk").Strength * 100).Within(1e-6), "ten times as tall, a hundred times as strong");
            Assert.That(town.SpeciesAs("unicorn"), Is.Null);
            Assert.That(Why("life.species{ id = 'cat', eat = 'fish' }"), Does.Contain("no such field \"eat\"").And.Contain("eats"));
            Assert.That(Why("life.animal{ id = 'a', species = 'unicorn', home = 'stable' }"), Does.Contain("unicorn").And.Contain("horse"));
            Assert.That(Why("life.animal{ id = 'a', species = 'dog' }"), Does.Contain("somewhere to live"));
            Assert.That(Why("life.species{ id = 'cat', decides = 'want{' }"), Does.Contain("decides"));
        }

        [Test]
        public void TheTownWithoutAnimalsIsTheSame()
        {
            // Species alone (nobody of them here) change nothing.
            var a = new LifeWorld(Read(""), 5, At(1, 4));
            var b = new LifeWorld(Read("life.species{ id = 'cat', eats = { 'person' } }"), 5, At(1, 4));
            a.Advance(At(6, 0));
            b.Advance(At(6, 0));
            Assert.That(LifeLog.Write(b, 0, 5), Is.EqualTo(LifeLog.Write(a, 0, 5)));
        }

        [Test]
        public void TheirOwnerFeedsThemAndTakesTheEggs()
        {
            var w = new LifeWorld(Read("life.animal{ id = 'horse', species = 'horse', name = '栗子', owner = 'zhou', home = 'stable' } life.herd{ id = 'hens', species = 'hen', count = 6, owner = 'zhou', home = 'h.zhou' }"), 5, At(1, 4));
            w.Advance(At(9, 0));
            Assert.That(Did(w, "tended").Count(x => x.Contains("喂了栗子")), Is.GreaterThanOrEqualTo(5), string.Join("\n", Did(w, "tended")));
            Assert.That(Did(w, "tended").Any(x => x.Contains("个蛋")));
            Assert.That(w.Creatures.Count(c => c.Animal.Species == "hen"), Is.InRange(6, 9));
            Assert.That(w.Creature("horse").Flesh, Is.GreaterThan(.8), "well kept");
            Assert.That(w.BeastsWords("zhou"), Does.Contain("栗子（马）").And.Contain("只鸡"));
        }

        [Test]
        public void NotFedItRunsOffAndIsLookedFor()
        {
            // Nobody can feed what eats only what the town has none of.
            var w = new LifeWorld(Read("life.species{ id = 'dog', eats = { 'egg' } } life.animal{ id = 'dog', species = 'dog', name = '大黄', owner = 'zhou', home = 'h.zhou' }"), 5, At(1, 4));
            w.Advance(At(7, 0));
            Assert.That(Did(w, "stray"), Is.Not.Empty);
            Assert.That(Did(w, "tended").Any(x => x.Contains("没有够喂狗的")));
        }

        [Test]
        public void ACrowsOwnCodeStealsWhatShines()
        {
            const string code = @"
if me.mouth ~= '' then want{ doing = 'bring', to = me.home, score = 2 } return end
for _, t in ipairs(see.goods{ shiny = true, within = 80, unwatched = true }) do
  want{ doing = 'take', what = t, score = 1.2 + .3 * me.bold }
end
me.keep.looked = (me.keep.looked or 0) + 1";
            var w = new LifeWorld(Read("life.species{ id = 'crow', decides = [[" + code + "]] } life.animal{ id = 'crow', species = 'crow', name = '老鸦', home = 'nest' }"), 5, At(1, 4));
            w.Advance(At(3, 20));
            Assert.That(w.DecidesStopped, Is.Empty, string.Join("; ", w.DecidesStopped));
            Assert.That(Did(w, "took"), Is.Not.Empty);
            Assert.That(w.Creature("crow").Hoard["ring"], Is.GreaterThanOrEqualTo(1), "in its nest");
            Assert.That(w.StateOf("wu").Heard.Any(h => h.News.Kind == "beast" && h.News.Text.Contains("银戒指")), "its owner misses it");
            Assert.That((int)JObject.Parse(w.Creature("crow").Keep)["looked"], Is.GreaterThan(5), "what it keeps is kept");
            // The same again, and the same from a state read back in the middle.
            var again = new LifeWorld(Read("life.species{ id = 'crow', decides = [[" + code + "]] } life.animal{ id = 'crow', species = 'crow', name = '老鸦', home = 'nest' }"), 5, At(1, 4));
            again.Advance(At(2, 11));
            var copy = again.Copy();
            copy.Advance(At(3, 20));
            string Last(LifeWorld x) => string.Join("\n", x.Events.Where(e => e.Kind == LifeEvent.Kinds.Beast && e.Time > At(2, 11)).Select(e => e.Time.ToString("0.000") + " " + e.Doing));
            Assert.That(Last(copy), Is.EqualTo(Last(w)));
        }

        [TestCase("error('no')", "no")]
        [TestCase("while true do end", "steps")]
        [TestCase("want{ doing = 'open the door' }", "no such doing")]
        [TestCase("see.minds{}", "sees")]
        public void CodeThatFailsIsStoppedAndTheTableGoesOn(string code, string why)
        {
            var w = new LifeWorld(Read("life.species{ id = 'dog', decides = [[" + code + "]] } life.animal{ id = 'dog', species = 'dog', name = '大黄', owner = 'zhou', home = 'h.zhou' }"), 5, At(1, 4));
            w.Advance(At(4, 0));
            Assert.That(w.DecidesStopped.Single().Why, Does.Contain(why));
            Assert.That(w.RulesStopped.Single(), Does.Contain("狗").And.Contain("照性子表"), "the god is told");
            Assert.That(Did(w, "tended"), Is.Not.Empty, "it lives on by the table");
            // Written again, it has its chance.
            var said = Hands(w).Run("print(world.species{ id = 'dog', decides = 'drop(\"nuzzle\")' }.decides_stopped)");
            Assert.That(said.Ok, said.Error);
            w.Advance(At(6, 0));
            Assert.That(w.DecidesStopped, Is.Empty);
        }

        [Test]
        public void ACatScratchesOneAsBigAsATigerKills()
        {
            LifeWorld Lived(string say)
            {
                var w = new LifeWorld(Read("life.animal{ id = 'cat', species = 'cat', at = {15, 22, 0} } life.animal{ id = 'cat2', species = 'cat', at = {16, 22, 0} }"), 5, At(1, 4));
                w.Advance(At(2, 8));
                var ran = Hands(w).Run(say);
                Assert.That(ran.Ok, ran.Error);
                w.Advance(At(12, 0));
                return w;
            }
            var small = Lived("world.species{ id = 'cat', eats = { 'person' } }");
            Assert.That(small.Died, Is.Empty);
            Assert.That(Did(small, "bit"), Is.Not.Empty);
            Assert.That(Did(small, "bit").All(x => x.Contains("抓伤")), string.Join("\n", Did(small, "bit")));
            var big = Lived("world.species{ id = 'cat', eats = { 'person' }, height = 1.1 }");
            Assert.That(big.Died.Count + Did(big, "bit").Count(x => x.Contains("狠狠咬伤")), Is.GreaterThan(0), string.Join("\n", Did(big, "bit")));
            Assert.That(big.WaryNow(big.Now) + big.Died.Count, Is.GreaterThan(0));
        }

        [Test]
        public void TheGodSeesAndChangesThem()
        {
            var w = new LifeWorld(Read("life.animal{ id = 'horse', species = 'horse', name = '栗子', owner = 'zhou', home = 'stable' }"), 5, At(1, 4));
            w.Advance(At(1, 10));
            var hands = Hands(w);
            string Said(string lua)
            {
                var ran = hands.Run(lua);
                return ran.Ok ? (string)ran.Receipt["printed"] : ran.Error;
            }
            Assert.That(Said("print(#world.animals{}, world.animals{ owner = '老周' }[1].name, world.animal('栗子').species)"), Is.EqualTo("1\t栗子\thorse"));
            Assert.That(Said("print(world.species('狼').strength)"), Is.EqualTo("0.8"));
            Assert.That(Said("print(world.species{ id = 'horse', fears = {} }.said_by_you[1])"), Is.EqualTo("fears"));
            Assert.That(Said("world.species{ id = 'horse', eat = {} }"), Does.Contain("no such field"));
            Assert.That(Said("world.happen{ kind = 'beasts', like = '狼', amount = 3, at = 'square' }"), Is.EqualTo(""));
            Assert.That(Said("world.happen{ kind = 'spook', who = '栗子' }"), Is.EqualTo(""));
            w.Advance(At(1, 11));
            Assert.That(w.Creatures.Count(c => c.Animal.Species == "wolf"), Is.EqualTo(3));
            Assert.That(w.Creature("horse").Lost, "it bolted");
            Assert.That(LifeRules.Read(w.Town.Rules.Write()).Species["horse"]["fears"], Is.Not.Null, "kept with the rules");
        }

        [Test]
        public void ADogAtTheFireWakesTheSleepers()
        {
            // (The fire's own part is LifeFireTests': here, that a call wakes who sleeps near and is told.)
            var w = new LifeWorld(Read("life.species{ id = 'dog', decides = [[ if me.hour > 1 and me.hour < 3 then want{ doing = 'call', score = 3 } end ]] } life.animal{ id = 'dog', species = 'dog', name = '大黄', owner = 'zhou', home = 'h.zhou' }"), 5, At(1, 4));
            w.Advance(At(3, 4));
            Assert.That(Did(w, "call").Any(x => x.Contains("吵醒了老周")), string.Join("\n", Did(w, "call")));
        }

        [Test]
        public void WhatIsWrittenForTheAgentsIsWhatThereIs()
        {
            string folder = TestContext.CurrentContext.TestDirectory;
            while (!Directory.Exists(Path.Combine(folder, "content", "LifeAgent")))
                folder = Path.GetDirectoryName(folder);
            foreach (string file in new[] { "LifeAgent/skills/animals.md", "GodAgent/world.txt" })
            {
                string text = File.ReadAllText(Path.Combine(folder, "content", file));
                foreach (var (doing, _) in LifeDecide.Doings)
                    Assert.That(text, Does.Match("\\b" + doing + "\\b"), file);
                foreach (string field in LifeSpecies.Fields.Where(f => f != "spreads" && f != "id"))
                    Assert.That(text, Does.Match("\\b" + field + "\\b"), file + " says nothing of " + field);
            }
            foreach (string id in LifeSpecies.CommonIds)
                Assert.That(File.ReadAllText(Path.Combine(folder, "content", "LifeAgent/skills/animals.md")), Does.Contain(id));
        }

        [Test]
        public void ASpeciesIsMadeOnceForAllOfThemHere()
        {
            var town = Read("life.herd{ id = 'hens', species = 'hen', count = 6, owner = 'zhou', home = 'h.zhou' } life.animal{ id = 'horse', species = 'horse', name = '栗子', who = '栗色的老马', owner = 'zhou', home = 'stable' } life.animal{ id = 'h2', species = 'hen', home = 'h.wu' }");
            string life = TestTemp.Folder("beasts");
            var jobs = LifeMaking.Jobs(town, life).Where(j => j.Animal.Length > 0).ToList();
            Assert.That(jobs.Select(j => (j.Folder, j.Count, j.Kind)), Is.EqualTo(new[] { ("kinds/hen", 7, true), ("animals/horse", 1, false) }));
            Assert.That(LifeMaking.Request(jobs[0]), Does.StartWith("An animal").And.Contain("'bird'").And.Contain("character.variant()"));
        }

        [Test]
        public void TheCodeReadAgainIsTakenWithTheAnimalsAsTheyAre()
        {
            var w = new LifeWorld(Read("life.animal{ id = 'horse', species = 'horse', name = '栗子', owner = 'zhou', home = 'stable' } life.animal{ id = 'dog', species = 'dog', owner = 'wu', home = 'h.wu' }"), 5, At(1, 4));
            w.Advance(At(3, 0));
            double born = w.Creature("horse").Body.Hunger;
            w.TakeTown(Read("life.animal{ id = 'horse', species = 'horse', name = '赤兔', owner = 'zhou', home = 'stable' } life.animal{ id = 'cat', species = 'cat', owner = 'wu', home = 'h.wu' }"));
            Assert.That(w.Creature("horse").Animal.Name, Is.EqualTo("赤兔"));
            Assert.That(w.Creature("horse").Body.Hunger, Is.EqualTo(born));
            Assert.That(w.Creature("dog"), Is.Null);
            Assert.That(w.Creature("cat"), Is.Not.Null);
            w.Advance(At(5, 0));
        }
    }
}
