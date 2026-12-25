using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>Houses of their own, begun by the rules: nobody has a mind to decide it.</summary>
    public class LifeBuildTests
    {
        const string Town = @"
life.weather{ clear = 1 }
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'yard', name = '船坞', kind = 'work', at = {20, 0, 10} }
life.plot{ id = 'plot.east', name = '东头空地', at = {30, 20, 10}, size = {8, 6} }
life.plot{ id = 'plot.west', name = '西头空地', at = {-30, 20, 10}, size = {8, 6} }
life.place{ id = 'h1', name = '王家', kind = 'home', at = {-50, 10, 15}, inside = true }
life.person{ id = 'wang', name = '老王', code = 'people/wang', home = 'h1', money = 200 }
life.habit('wang', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'shi', name = '小石', code = 'people/shi', home = 'h1', work = 'yard', money = 70 }
life.habit('shi', { { from = 7, at = 'yard', doing = 'work' }, { from = 17, at = 'square', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'lan', name = '阿兰', code = 'people/lan', home = 'h1', money = 5 }
life.habit('lan', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
";

        static LifeWorld World()
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            return new LifeWorld(town, 1, 4 * LifeWorld.Hour);
        }

        [Test]
        public void ALodgerWithTheMeansBuildsAHouseOfTheirOwn()
        {
            var world = World();
            world.Advance(40 * LifeWorld.Day);
            var site = world.Sites.Single();
            Assert.That(site.Owner, Is.EqualTo("shi"), "whose house it is stays, whoever has nothing does not begin");
            Assert.That(site.Finished, Is.True, "they work at it, every other working day too");
            Assert.That(world.Town.Person("shi").Home, Is.EqualTo(site.Place));
            Assert.That(world.Town.Person("wang").Home, Is.EqualTo("h1"));
            Assert.That(world.Events.Any(e => e.Person == "shi" && e.Place == "yard"), Is.True, "and went on with their own work");
        }

        [Test]
        public void WithMindsItIsForThemToDecide()
        {
            var world = World();
            world.Minded = (kind, a, b) => false;
            world.Advance(12 * LifeWorld.Day);
            Assert.That(world.Sites, Is.Empty);
        }

        [Test]
        public void AnEmptyHouseIsMovedIntoFirst()
        {
            var town = LifeCode.Evaluate(Town + "life.place{ id = 'h2', name = '空屋', kind = 'home', at = {-60, 10, 15}, inside = true }", out string error);
            Assert.That(error, Is.Empty);
            var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            world.Advance(30 * LifeWorld.Day);
            Assert.That(world.Sites, Is.Empty);
            Assert.That(world.Town.Person("shi").Home, Is.EqualTo("h2"));
        }
    }
}
