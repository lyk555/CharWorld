using System.Collections.Generic;
using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    public class LifeCodeTests
    {
        [Test]
        public void APlaceInABuildingIsAtTheDoorTheScenesCodeSays()
        {
            var town = LifeCode.Evaluate(@"
life.place{ id = 'h.a', name = 'a', kind = 'home', inside = true, building = 'house.a' }
life.place{ id = 'shop', name = 'b', kind = 'shop', at = {19, 0, 0}, inside = true, building = 'house.b' }
life.place{ id = 'inn', name = 'c', kind = 'tavern', at = {30, 5, 0}, building = 'house.b' }
life.place{ id = 'far', name = 'd', kind = 'home', inside = true, building = 'house.unknown' }
life.place{ id = 'square', name = 'e', kind = 'square', at = {0, 20, 0} }
", out string error);
            Assert.That(town, Is.Not.Null, error);
            Assert.That(town.Place("h.a").HasAt, Is.False);
            LifeWayIn Way(double x) => new LifeWayIn { Outside = new[] { x, -1.0, 0 }, Inside = new[] { x, 1.0, 0.3 }, Width = 1 };
            var unknown = town.TakeWays(new Dictionary<string, List<LifeWayIn>> { ["house.a"] = new List<LifeWayIn> { Way(1) }, ["house.b"] = new List<LifeWayIn> { Way(10), Way(20) } });
            Assert.That(unknown, Is.EqualTo(new[] { "house.unknown" }));
            Assert.That(town.Place("h.a").At, Is.EqualTo(new[] { 1.0, -1.0, 0 }), "no point given: the door");
            Assert.That(town.Place("shop").At, Is.EqualTo(new[] { 20.0, -1.0, 0 }), "the door nearest the point given");
            Assert.That(town.Place("shop").Ways.Count, Is.EqualTo(2));
            Assert.That(town.Place("inn").At, Is.EqualTo(new[] { 30.0, 5.0, 0 }), "not gone into: its own point; the door is for the rain");
            Assert.That(town.Place("inn").Ways[0].Outside[0], Is.EqualTo(20));
            Assert.That(town.Place("far").Ways, Is.Empty);
            Assert.That(town.Place("far").At[1], Is.EqualTo((-1 + -1 + 5 + 20) / 4.0).Within(1e-9), "nothing known: the middle of the others");
            // Asked again (the code changed), the door moves with it.
            town.TakeWays(new Dictionary<string, List<LifeWayIn>> { ["house.a"] = new List<LifeWayIn> { Way(2) } });
            Assert.That(town.Place("h.a").At[0], Is.EqualTo(2));
            Assert.That(town.Place("shop").At, Is.EqualTo(new[] { 19.0, 0, 0 }), "its building no longer said: its own point again");
        }

        [Test]
        public void WrittenCodeMakesTheSamePeople()
        {
            var town = new LifeTown();
            town.People.Add(new LifePerson { Id = "p1", Name = "老周 \"面包\"\n师", Code = "people/p1", At = new[] { 12.4, -3.1, 2.0 }, HasAt = true, Face = 90, Placed = true });
            town.People.Add(new LifePerson { Id = town.NewId(), Code = "people/p2", At = new[] { 0.0, 0.5, 11.375 }, HasAt = true, Face = -30.25, Placed = true });
            var back = LifeCode.Evaluate(LifeCode.Write(town), out string error);
            Assert.That(error, Is.Empty);
            Assert.That(back.People.Select(p => p.Id), Is.EqualTo(new[] { "p1", "p2" }));
            Assert.That(back.People[0].Name, Is.EqualTo("老周 \"面包\"\n师"));
            Assert.That(back.People[1].Name, Is.Empty);
            Assert.That(back.People[1].At, Is.EqualTo(new[] { 0.0, 0.5, 11.375 }));
            Assert.That(back.People[1].Face, Is.EqualTo(-30.25));
            Assert.That(back.People[0].Code, Is.EqualTo("people/p1"));
        }

        [Test]
        public void CodeCanUseLoopsAndFunctions()
        {
            var town = LifeCode.Evaluate("for i = 1, 3 do life.person{ id = 'f' .. i, code = 'people/fisher', at = {i * 2, 0, 1} } end", out string error);
            Assert.That(error, Is.Empty);
            Assert.That(town.People.Select(p => p.At[0]), Is.EqualTo(new[] { 2.0, 4.0, 6.0 }));
            Assert.That(town.NewId(), Is.EqualTo("p1"));
        }

        [Test]
        public void PeopleOfAKindShareTheKindsCodeEachTheirOwnOne()
        {
            // A kind's people (Docs/LivingWorld_Plan_20261128.md 5): the kind's code, each a variant of their own, in the order written
            // unless given; a person with words of their own has their own folder.
            var town = LifeCode.Evaluate(@"
life.kind{ id = 'fisher', name = '渔民', who = '渔民：晒黑，粗布短褂' }
for i = 1, 3 do life.person{ id = 'f' .. i, kind = 'fisher', at = {i, 0, 0} } end
life.person{ id = 'f9', kind = 'fisher', variant = 7, at = {0, 0, 0} }
life.person{ id = 'zhou', who = '五十来岁的面包师，胖', at = {0, 0, 0} }
", out string error);
            Assert.That(error, Is.Empty);
            Assert.That(town.Kinds.Single().Who, Is.EqualTo("渔民：晒黑，粗布短褂"));
            Assert.That(town.People.Take(4).Select(p => p.Code).Distinct(), Is.EqualTo(new[] { "kinds/fisher" }));
            Assert.That(town.People.Take(4).Select(p => p.Variant), Is.EqualTo(new[] { 1, 2, 3, 7 }));
            Assert.That(town.Person("zhou").Code, Is.EqualTo("people/zhou"));
            Assert.That(town.Person("zhou").Who, Is.EqualTo("五十来岁的面包师，胖"));
        }

        [TestCase("life.person{ id = 'a', kind = 'nobody', at = {0, 0, 0} }", "no kind \"nobody\"")]
        [TestCase("life.kind{ id = 'k', who = 'x' }\nlife.person{ id = 'a', kind = 'k', who = 'y', at = {0, 0, 0} }", "not both")]
        [TestCase("life.kind{ id = 'k' }", "needs who")]
        public void KindMistakesSayWhat(string code, string said)
        {
            Assert.That(LifeCode.Evaluate(code, out string error), Is.Null);
            Assert.That(error, Does.Contain(said));
        }

        [TestCase("life.person{ code = 'people/a', at = {0, 0, 0} }", "needs an id")]
        [TestCase("life.person{ id = 'a b', code = 'people/a', at = {0, 0, 0} }", "letters, digits")]
        [TestCase("life.person{ id = 'a', code = 'people/a', at = {0, 0, 0} }\nlife.person{ id = 'a', code = 'people/a', at = {1, 0, 0} }", "used twice")]
        [TestCase("life.person{ id = 'a', code = '../elsewhere', at = {0, 0, 0} }", "inside the life folder")]
        [TestCase("life.person{ id = 'a', code = 'people/a', at = {0, 'x', 0} }", "must be a number")]
        [TestCase("life.person{ id = 'a', at = {0, 0, 0} }", "needs how they look")]
        [TestCase("life.person('a')", "takes a table")]
        [TestCase("life.person{ id = 'a', code = 'people/a' }", "somewhere to be")]
        [TestCase("life.place{ id = 'x', at = {0, 0, 0}, open = {6, 'noon'} }", "hour of the day")]
        [TestCase("life.place{ id = 'x', at = {0, 0, 0} }\nlife.spot{ id = 'x', place = 'x', at = {0, 0, 0} }", "used twice")]
        [TestCase("life.place{ id = 'home', at = {0, 0, 0} }", "own home")]
        [TestCase("life.place{ id = 'h', at = {0, 0, 0} }\nlife.person{ id = 'a', code = 'people/a', home = 'h' }\nlife.habit('a', { { from = 8, at = 'h' }, { from = 7, at = 'h' } })", "order of the day")]
        [TestCase("life.habit('nobody', { { from = 8, at = 'h' } })", "no person")]
        [TestCase("life.leave('nobody')", "there is no")]
        public void MistakesSayWhatAndWhere(string code, string said)
        {
            var town = LifeCode.Evaluate("\n" + code, out string error);
            Assert.That(town, Is.Null);
            Assert.That(error, Does.Contain(said));
            Assert.That(error, Does.Contain("life.lua:"));
        }

        // A name that names nothing is found after the run: it says which and what there is.
        [TestCase("life.person{ id = 'a', code = 'people/a', home = 'nowhere' }", "home \"nowhere\" is not a place")]
        [TestCase("life.place{ id = 'h', at = {0, 0, 0} }\nlife.person{ id = 'a', code = 'people/a', home = 'h' }\nlife.habit('a', { { from = 8, at = 'bakery' } })", "\"bakery\" is not a place or a spot (places: h)")]
        [TestCase("life.place{ id = 'h', at = {0, 0, 0} }\nlife.person{ id = 'a', code = 'people/a', home = 'h' }\nlife.habit('a', { { from = 8, at = 'work' } })", "has no work")]
        [TestCase("life.place{ id = 'h', at = {0, 0, 0}, keeper = 'zhou' }", "keeper \"zhou\" is nobody")]
        [TestCase("life.spot{ id = 's', place = 'bar', at = {0, 0, 0} }", "no place \"bar\"")]
        public void NamesThatNameNothingAreSaid(string code, string said)
        {
            var town = LifeCode.Evaluate(code, out string error);
            Assert.That(town, Is.Null);
            Assert.That(error, Does.Contain(said));
        }

        [Test]
        public void PlacesSpotsHabitsAndNatureAreRead()
        {
            var town = LifeCode.Evaluate(@"
local bakery = life.place{ id = 'bakery', name = '面包铺', kind = 'bakery', at = {1, -40, 6}, face = 168, open = {'6:30', 14}, keeper = 'zhou', inside = true }
life.spot{ id = 'bakery.counter', place = bakery, at = {1.5, -41, 6.2}, face = 170 }
life.place{ id = 'house.zhou', kind = 'home', at = {-5, 20, 11}, inside = true }
local zhou = life.person{ id = 'zhou', name = '老周', code = 'people/zhou', home = 'house.zhou', work = bakery, nature = { social = .8, diligent = 1.4 } }
life.habit(zhou, { { from = 5, at = 'work', doing = 'work' }, { from = '12:30', at = 'bakery.counter', doing = 'work' }, { from = 22, at = 'home', doing = 'sleep' } })
", out string error);
            Assert.That(error, Is.Empty);
            var place = town.Place("bakery");
            Assert.That(place.Open, Is.EqualTo(new[] { 6.5, 14.0 }));
            Assert.That(place.Inside && place.Keeper == "zhou" && place.Name == "面包铺" && place.Face == 168);
            Assert.That(place.OpenAt(6.4), Is.False);
            Assert.That(place.OpenAt(13.9), Is.True);
            Assert.That(town.Spot("bakery.counter").Place, Is.EqualTo("bakery"));
            var zhou = town.Person("zhou");
            Assert.That(zhou.HasAt, Is.False);
            Assert.That(zhou.Home, Is.EqualTo("house.zhou"));
            Assert.That(zhou.Work, Is.EqualTo("bakery"));
            Assert.That(zhou.Trait("social"), Is.EqualTo(.8));
            Assert.That(zhou.Trait("diligent"), Is.EqualTo(1), "kept within 0 to 1");
            Assert.That(zhou.Habit.Select(h => h.From), Is.EqualTo(new[] { 5, 12.5, 22 }));
            Assert.That(zhou.Habit.Select(h => h.At), Is.EqualTo(new[] { "work", "bakery.counter", "home" }));
            Assert.That(zhou.Placed, Is.False);
        }

        [Test]
        public void PlacedCodeAddsAndTakesAwayWithoutTouchingTheWorldsOwn()
        {
            string own = @"
life.place{ id = 'h', at = {0, 0, 0}, inside = true }
life.person{ id = 'zhou', code = 'people/zhou', home = 'h' }
life.person{ id = 'p1', code = 'people/p1', home = 'h' }";
            var town = LifeCode.Evaluate(new[] { (LifeCode.FileName, own) }, out string error);
            Assert.That(error, Is.Empty);
            town.People.RemoveAll(p => p.Id == "zhou");
            town.Left.Add("zhou");
            town.People.Add(new LifePerson { Id = town.NewId(), Code = "people/p2", At = new[] { 1.0, 2, 3 }, HasAt = true, Placed = true });
            string placed = LifeCode.Write(town);
            Assert.That(placed, Does.Not.Contain("p1"), "the world's own people are not written again");
            var back = LifeCode.Evaluate(new[] { (LifeCode.FileName, own), (LifeCode.PlacedName, placed) }, out error);
            Assert.That(error, Is.Empty);
            Assert.That(back.People.Select(p => p.Id + (p.Placed ? "+" : "")), Is.EqualTo(new[] { "p1", "p2+" }));
            Assert.That(back.Left, Is.EqualTo(new[] { "zhou" }));
            Assert.That(back.NewId(), Is.EqualTo("p3"));
        }
    }
}
