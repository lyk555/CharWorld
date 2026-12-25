using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>
    /// Things with a name (Docs/WorldPhysics_Plan_20261210.md 4.4; LifeThings): a fisher's boat (his brother works it too) breaks, they
    /// cannot fish, he takes it to the boatwright and pays (and owes the rest), it is mended in two days and they fish again; a smith
    /// mends his own anvil at his work, unpaid.
    /// </summary>
    public class LifeThingsTests
    {
        const string Town = LifeCarryTests.Town + @"
life.place{ id = 'yard', name = '造船厂', kind = 'yard', at = {60, -50, 2} }
life.place{ id = 'smithy', name = '铁匠铺', kind = 'yard', at = {70, -20, 2} }
life.person{ id = 'he', name = '阿河', code = 'people/he', home = 'h3', work = 'quay', money = 5, nature = { diligent = .9 } }
life.habit('he', { { from = 4, at = 'work', doing = 'work' }, { from = 12, at = 'home', doing = 'eat' }, { from = 13, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'eat' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'mu', name = '老木', code = 'people/mu', home = 'h1', work = 'yard', money = 20, wage = 1.6, nature = { diligent = .9 } }
life.habit('mu', { { from = 6, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'eat' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'tie', name = '老铁', code = 'people/tie', home = 'h2', work = 'smithy', money = 5, wage = 1, nature = { diligent = .9 } }
life.habit('tie', { { from = 6, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'eat' }, { from = 21, at = 'home', doing = 'sleep' } })
life.make{ who = 'he', makes = 'fish', per_hour = 1 }
life.thing{ id = 'boat.hai', kind = 'boat', name = '阿海的船', owner = 'hai', at = 'quay', users = { 'he' } }
life.thing{ id = 'anvil', kind = 'tool', name = '老铁的砧子', owner = 'tie', at = 'smithy' }
life.mend{ kind = 'boat', by = 'mu', days = 2, price = 20 }
life.mend{ kind = 'tool', by = 'tie', days = 1 }
";

        static LifeWorld World(string code = Town)
        {
            var town = LifeCode.Evaluate(code, out string error);
            Assert.That(error, Is.Empty);
            return new LifeWorld(town, 1, 4 * LifeWorld.Hour);
        }

        static double Fish(LifeWorld w, string who) => w.Stock(who).TryGetValue("fish", out double n) ? n : 0;

        [Test]
        public void TheCodeSaysTheThingsAndWhatIsWrongWithIt()
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            var boat = town.Things.Single(x => x.Id == "boat.hai");
            Assert.That((boat.Kind, boat.Name, boat.Owner, boat.At, string.Join(",", boat.Users)), Is.EqualTo(("boat", "阿海的船", "hai", "quay", "he")));
            Assert.That(town.Mends.Single(m => m.Kind == "boat").By, Is.EqualTo("mu"));
            Assert.That(town.Mends.Single(m => m.Kind == "tool").Days, Is.EqualTo(1));
            foreach (var (code, said) in new[]
            {
                ("life.thing{ id = 'cart', kind = 'cart', owner = 'hai' }", "kind is what it is"),
                ("life.thing{ id = 'x', kind = 'boat', owner = 'nobody' }", "no person \"nobody\""),
                ("life.thing{ id = 'x', kind = 'boat', owner = 'hai', at = 'moon' }", "no \"moon\""),
                ("life.thing{ id = 'anvil', kind = 'tool', owner = 'tie' }", "written twice"),
                ("life.mend{ kind = 'boat', by = 'mu' }", "written twice"),
                ("life.mend{ kind = 'tool2', by = 'mu' }", "kind is what is mended"),
            })
            {
                Assert.That(LifeCode.Evaluate(Town + code, out error), Is.Null, code);
                Assert.That(error, Does.Contain(said).And.Contain("life.lua:"), code);
            }
        }

        [Test]
        public void ABrokenBoatIsTakenToTheBoatwrightAndTheyFishAgainWhenItIsMended()
        {
            var world = World();
            Assert.That(world.Happen("break", new LifeHappening { Who = "boat.hai", Text = "撞了礁石" }, out string said, LifeWorld.Day + 5 * LifeWorld.Hour), Is.True, said);
            world.Advance(LifeWorld.Day + 5 * LifeWorld.Hour + LifeWorld.Minute);
            Assert.That(world.ThingState("boat.hai"), Is.EqualTo("broken"));
            double hai = Fish(world, "hai"), he = Fish(world, "he");
            world.Advance(LifeWorld.Day + 18 * LifeWorld.Hour);
            // Neither of them fished; the owner took it to the boatwright, paid what he had and owes the rest; it is being mended.
            Assert.That(Fish(world, "he"), Is.LessThanOrEqualTo(he + 1e-6), LifeLog.Write(world, 1, 1));
            Assert.That(world.Events.Any(e => e.Person == "hai" && e.Doing == "mend" && e.Place == "yard"), Is.True, LifeLog.Write(world, 1, 1));
            Assert.That(world.Events.Any(e => e.Person == "he" && e.Why == LifeWhy.Repair), Is.True, "his brother rests too");
            Assert.That(world.ThingState("boat.hai"), Is.EqualTo("mending"));
            Assert.That(world.Economy(1), Does.Contain("阿海的船坏了（撞了礁石）").And.Contain("阿海把船交给老木修").And.Contain("欠"), world.Economy(1));
            Assert.That(world.ThingsWords("hai"), Does.Contain("在老木那儿修"));
            // Two days on, mended: they put out again.
            world.Advance(4 * LifeWorld.Day + 12 * LifeWorld.Hour);
            Assert.That(world.ThingState("boat.hai"), Is.EqualTo("good"));
            Assert.That(world.ThingsWords("hai"), Is.Empty, "nothing to say of a good boat");
            Assert.That(world.ThingsWords("hai", true), Does.Contain("好好的"));
            string all = string.Join("", Enumerable.Range(0, 5).Select(world.Economy));
            Assert.That(all, Does.Contain("阿海的船修好了"), all);
            Assert.That(world.Events.Any(e => e.Person == "he" && e.Doing == "work" && e.Time > 4 * LifeWorld.Day), Is.True, "back at work");
        }

        [Test]
        public void ASmithMendsHisOwnAnvilAtHisWorkUnpaid()
        {
            var world = World();
            world.Advance(LifeWorld.Day + 8 * LifeWorld.Hour);
            double before = world.StateOf("tie").Money;
            Assert.That(world.Happen("break", new LifeHappening { Who = "anvil", Text = "砧面裂了" }, out string said), Is.True, said);
            world.Advance(LifeWorld.Day + 17 * LifeWorld.Hour);
            Assert.That(world.ThingState("anvil"), Is.EqualTo("mending"));
            Assert.That(world.StateOf("tie").Place, Is.EqualTo("smithy"), "at his work, mending it");
            Assert.That(world.StateOf("tie").Money, Is.LessThanOrEqualTo(before + 1e-6), "no wage while it is not good");
            Assert.That(world.Economy(1), Does.Contain("老铁自己修砧子"));
            world.Advance(3 * LifeWorld.Day);
            Assert.That(world.ThingState("anvil"), Is.EqualTo("good"));
            Assert.That(world.Happen("break", new LifeHappening { Who = "cart" }, out said), Is.False);
            Assert.That(said, Does.Contain("no thing \"cart\""));
        }

        [Test]
        public void ATownWithABrokenBoatReadBackAnywhereLivesOnTheSame()
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            LifeSaveTests.Check(town, () =>
            {
                var w = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
                Assert.That(w.Happen("break", new LifeHappening { Who = "boat.hai" }, out string said, LifeWorld.Day + 5 * LifeWorld.Hour), Is.True, said);
                return w;
            }, new[] { LifeWorld.Day + 6 * LifeWorld.Hour, LifeWorld.Day + 9 * LifeWorld.Hour, 2 * LifeWorld.Day + 10 * LifeWorld.Hour }, 4 * LifeWorld.Day);
        }
    }
}
