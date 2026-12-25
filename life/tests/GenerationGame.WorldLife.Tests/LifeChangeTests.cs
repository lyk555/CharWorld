using System.IO;
using System.Linq;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>
    /// The town's code changed while the world lives (Docs/WorldSave_Plan_20261211.md 9): the world takes it from now, its past as it
    /// was: who is new comes, who is gone leaves, a place gone shuts and whoever is there goes elsewhere.
    /// </summary>
    public class LifeChangeTests
    {
        const string Town = @"
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'tavern', name = '酒馆', kind = 'tavern', at = {30, 15, 10}, open = {11, 24} }
for i = 1, 3 do life.place{ id = 'h' .. i, kind = 'home', at = {-40 - 10 * i, 10, 15}, inside = true } end
life.person{ id = 'zhou', name = '老周', code = 'people/zhou', home = 'h1', money = 5 }
life.habit('zhou', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'tavern', doing = 'drink' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'tie', name = '老铁', code = 'people/tie', home = 'h2', money = 2 }
life.habit('tie', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'tavern', doing = 'drink' }, { from = 22, at = 'home', doing = 'sleep' } })
";

        const string Boy = @"
life.person{ id = 'boy', name = '阿海', code = 'people/boy', home = 'h3', money = 7 }
life.habit('boy', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'tavern', doing = 'drink' }, { from = 22, at = 'home', doing = 'sleep' } })
";

        static LifeTown Read(string code)
        {
            var town = LifeCode.Evaluate(code, out string error);
            Assert.That(error, Is.Empty);
            return town;
        }

        static LifeWorld World() => new LifeWorld(Read(Town), 1, 4 * LifeWorld.Hour);

        static string Written(LifeWorld w)
        {
            var text = new StringWriter();
            w.SaveState(text);
            return text.ToString();
        }

        [Test]
        public void SomeoneNewInTheCodeComesToLiveHereNowAndTheRestGoOn()
        {
            var world = World();
            world.Advance(LifeWorld.Day + 10 * LifeWorld.Hour);
            string before = string.Join("\n", world.Events.Select(e => e.Time + e.Person + e.Place));
            double zhouMoney = world.StateOf("zhou").Money;
            var said = world.TakeTown(Read(Town + Boy));
            Assert.That(said, Has.Some.Contains("came to live here: boy"));
            var boy = world.StateOf("boy");
            Assert.That(boy, Is.Not.Null);
            Assert.That(boy.Money, Is.EqualTo(7), "he begins with what the code gives him");
            Assert.That(world.StateOf("zhou").Money, Is.EqualTo(zhouMoney), "the others are as they were");
            Assert.That(string.Join("\n", world.Events.Select(e => e.Time + e.Person + e.Place)), Does.StartWith(before), "the past is as it was");
            world.Advance(LifeWorld.Day + 20 * LifeWorld.Hour);
            Assert.That(world.Events.Any(e => e.Person == "boy" && e.Place == "tavern" && e.Kind == LifeEvent.Kinds.Arrive), Is.True, "he lives his day");
            // Written and read back as it is now.
            var town = Read(Town + Boy);
            Assert.That(Written(LifeWorld.LoadState(town, new StringReader(Written(world)))), Is.EqualTo(Written(world)));
        }

        [Test]
        public void ANewHouseAndANewShopBeginWithWhatTheCodeGivesThemAndTheOldOnesGetNoMore()
        {
            const string goods = "life.goods{ id = 'bread', name = '面包', price = 2, food = true }\nlife.larder('h1', { bread = 40 })\n";
            string shop = Boy.Replace("money = 7", "money = 7, work = 'shop'") + @"
life.place{ id = 'shop', name = '面包铺', kind = 'shop', at = {10, 0, 10}, open = {8, 18}, keeper = 'boy' }
life.place{ id = 'h4', kind = 'home', at = {-90, 10, 15}, inside = true }
life.larder('h4', { bread = 6 })
life.larder('h2', { bread = 6 })
life.trade{ who = 'boy', sells = { 'bread' }, keep = { bread = 20 } }
";
            var world = new LifeWorld(Read(Town + goods), 1, 4 * LifeWorld.Hour);
            world.Advance(LifeWorld.Day + 10 * LifeWorld.Hour);
            double had = world.Larder("h1").TryGetValue("bread", out double h1) ? h1 : 0;
            world.TakeTown(Read(Town + goods + shop));
            Assert.That(world.Larder("h4")["bread"], Is.EqualTo(6), "food in the new house");
            Assert.That(world.StateOf("boy").Stock["bread"], Is.EqualTo(14).Within(1e-9), "goods in the new shop, as many as on a first day");
            Assert.That(world.Larder("h1").TryGetValue("bread", out double now) ? now : 0, Is.EqualTo(had), "what the old house has is what it had");
            Assert.That(world.Larder("h2").ContainsKey("bread"), Is.False, "a house that stood there gets nothing out of the air");
            // The same code again: nothing more.
            double stock = world.StateOf("boy").Stock["bread"];
            world.TakeTown(Read(Town + goods + shop));
            Assert.That(world.StateOf("boy").Stock["bread"], Is.EqualTo(stock));
        }

        [Test]
        public void WhoOnlyStoodThereGoesAboutTheDayTheyAreGivenAndStandsWhereTheyArePut()
        {
            const string stands = "life.person{ id = 'boy', name = '阿海', code = 'people/boy', at = {5, 5, 10} }";
            var world = new LifeWorld(Read(Town + stands), 1, 4 * LifeWorld.Hour);
            world.Advance(LifeWorld.Day + 10 * LifeWorld.Hour);
            Assert.That(world.StateOf("boy").To, Is.EqualTo(new double[] { 5, 5, 10 }));
            world.TakeTown(Read(Town + stands.Replace("{5, 5, 10}", "{9, 5, 10}")));
            Assert.That(world.StateOf("boy").To, Is.EqualTo(new double[] { 9, 5, 10 }), "put elsewhere");
            world.TakeTown(Read(Town + Boy));
            world.Advance(LifeWorld.Day + 20 * LifeWorld.Hour);
            Assert.That(world.Events.Any(e => e.Person == "boy" && e.Place == "tavern" && e.Kind == LifeEvent.Kinds.Arrive), Is.True, "they live that day");
        }

        [Test]
        public void SomeoneGoneFromTheCodeLeavesButANewcomerOfTheWorldsStays()
        {
            var world = new LifeWorld(Read(Town + Boy), 1, 4 * LifeWorld.Hour);
            Assert.That(world.Happen("newcomer", new LifeHappening { Like = "tie", Name = "阿新" }, out string problem, LifeWorld.Day + 8 * LifeWorld.Hour), Is.True, problem);
            world.Advance(LifeWorld.Day + 12 * LifeWorld.Hour);
            string newcomer = world.People.Single(p => p.Person.OfTheWorld).Person.Id;
            var said = world.TakeTown(Read(Town));
            Assert.That(said, Has.Some.EqualTo("left: boy"));
            Assert.That(world.StateOf("boy"), Is.Null);
            Assert.That(world.StateOf(newcomer), Is.Not.Null, "the newcomer is the world's own: not in the code, and stays");
            world.Advance(2 * LifeWorld.Day);
            Assert.That(world.Events.Any(e => e.Person == "boy" && e.Time > LifeWorld.Day + 12 * LifeWorld.Hour), Is.False, "he lives no more here");
        }

        [Test]
        public void AHabitChangedInTheCodeIsLivedFromTheNextChoice()
        {
            var world = World();
            world.Advance(LifeWorld.Day + 9 * LifeWorld.Hour);
            // From now 老周 goes to the tavern at noon, not in the evening.
            string changed = Town.Replace("life.habit('zhou', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'tavern', doing = 'drink' }",
                                          "life.habit('zhou', { { from = 7, at = 'square', doing = 'rest' }, { from = 12, at = 'tavern', doing = 'drink' }");
            Assert.That(world.TakeTown(Read(changed)), Has.Some.EqualTo("as the code has them now: zhou"));
            world.Advance(LifeWorld.Day + 15 * LifeWorld.Hour);
            Assert.That(world.Events.Any(e => e.Person == "zhou" && e.Place == "tavern" && e.Kind == LifeEvent.Kinds.Arrive && LifeWorld.HourOf(e.Time) < 14), Is.True);
        }

        [Test]
        public void APlaceGoneFromTheCodeShutsAndWhoeverIsThereGoes()
        {
            var world = World();
            world.Advance(LifeWorld.Day + 19.5 * LifeWorld.Hour);
            Assert.That(world.At("tavern").Count(), Is.GreaterThan(0), "they are at the tavern in the evening");
            // The tavern taken out of the code (and the evenings spent on the square: the code has no habit at a place it has not).
            string noTavern = Town.Replace("life.place{ id = 'tavern', name = '酒馆', kind = 'tavern', at = {30, 15, 10}, open = {11, 24} }", "")
                .Replace("at = 'tavern', doing = 'drink'", "at = 'square', doing = 'chat'");
            Assert.That(world.TakeTown(Read(noTavern)), Has.Some.EqualTo("shut for good: tavern"));
            world.Advance(LifeWorld.Day + 20 * LifeWorld.Hour);
            Assert.That(world.At("tavern").Count(), Is.Zero, "they went");
            // Their evenings are on the square now, every one after.
            world.Advance(3 * LifeWorld.Day);
            Assert.That(world.Events.Any(e => e.Place == "tavern" && e.Kind == LifeEvent.Kinds.Arrive && e.Time > LifeWorld.Day + 19.5 * LifeWorld.Hour), Is.False);
            Assert.That(world.Events.Count(e => e.Time > 2 * LifeWorld.Day), Is.GreaterThan(10));
        }

        // Moves someone's home in the code: the line of their person, the home changed.
        static string Moved(string code, string who, string from, string to) =>
            code.Replace($"life.person{{ id = '{who}', name", "\u0001").Replace($"home = '{from}'", $"home = '{to}'").Replace("\u0001", $"life.person{{ id = '{who}', name");

        [Test]
        public void AHousePulledDownAndItsPeopleMovedInTheCodeTheyLiveWhereTheCodeSays()
        {
            var world = new LifeWorld(Read(Town + Boy), 1, 4 * LifeWorld.Hour);
            world.Advance(LifeWorld.Day + 10 * LifeWorld.Hour);
            // h2 pulled down; 老铁 moved in with 阿海 at h3.
            string code = (Town + Boy).Replace("for i = 1, 3 do life.place{ id = 'h' .. i,", "for _, i in ipairs({1, 3}) do life.place{ id = 'h' .. i,")
                .Replace("life.person{ id = 'tie', name = '老铁', code = 'people/tie', home = 'h2'", "life.person{ id = 'tie', name = '老铁', code = 'people/tie', home = 'h3'");
            var said = world.TakeTown(Read(code));
            Assert.That(said, Has.Some.EqualTo("shut for good: h2"));
            Assert.That(world.StateOf("tie").Person.Home, Is.EqualTo("h3"), "the code moved him");
            world.Advance(2 * LifeWorld.Day + 6 * LifeWorld.Hour);
            Assert.That(world.Events.Any(e => e.Person == "tie" && e.Place == "h3" && e.Doing == "sleep" && e.Time > LifeWorld.Day + 10 * LifeWorld.Hour), Is.True, "he sleeps there");
            Assert.That(world.Events.Any(e => e.Person == "tie" && e.Place == "h2" && e.Time > LifeWorld.Day + 10 * LifeWorld.Hour && e.Kind == LifeEvent.Kinds.Arrive), Is.False);
        }

        [Test]
        public void AHomeTheWorldMovedSomeoneToStaysWhatEverElseTheCodeChanges()
        {
            var world = new LifeWorld(Read(Town + Boy), 1, 4 * LifeWorld.Hour);
            world.Advance(LifeWorld.Day);
            // As a wedding would: 阿海 moves in with 老周.
            world.StateOf("boy").Person.Home = "h1";
            string other = (Town + Boy).Replace("money = 7", "money = 9");
            world.TakeTown(Read(other));
            Assert.That(world.StateOf("boy").Person.Home, Is.EqualTo("h1"), "the code did not move him: the world's home stays");
            // The code moves him now: the code's.
            world.TakeTown(Read(other.Replace("home = 'h3', money = 9", "home = 'h2', money = 9")));
            Assert.That(world.StateOf("boy").Person.Home, Is.EqualTo("h2"));
        }

        [Test]
        public void ANewcomersHousePulledDownTheySpendTheNightAtTheTavern()
        {
            var world = new LifeWorld(Read(Town + Boy), 1, 4 * LifeWorld.Hour);
            Assert.That(world.Happen("newcomer", new LifeHappening { Like = "boy", Name = "阿新" }, out string problem, LifeWorld.Day + 8 * LifeWorld.Hour), Is.True, problem);
            world.Advance(LifeWorld.Day + 12 * LifeWorld.Hour);
            string id = world.People.Single(p => p.Person.OfTheWorld).Person.Id;
            Assert.That(world.StateOf(id).Person.Home, Is.EqualTo("h3"));
            // h3 pulled down, 阿海 moved to h1 in the code: the newcomer is in no code, and has nowhere.
            string code = (Town + Boy).Replace("for i = 1, 3 do life.place{ id = 'h' .. i,", "for _, i in ipairs({1, 2}) do life.place{ id = 'h' .. i,")
                .Replace("home = 'h3', money = 7", "home = 'h1', money = 7");
            var said = world.TakeTown(Read(code));
            Assert.That(said, Has.Some.EqualTo($"home gone: {id} (h3) now for the night at tavern"));
            world.Advance(3 * LifeWorld.Day);
            Assert.That(world.Events.Any(e => e.Person == id && e.Place == "tavern" && e.Doing == "sleep"), Is.True, "they sleep at the tavern");
        }

        [Test]
        public void SomeoneWhoLeftAndIsInTheCodeAgainComesBackAsTheyWere()
        {
            var world = new LifeWorld(Read(Town + Boy), 1, 4 * LifeWorld.Hour);
            world.Advance(LifeWorld.Day + 12 * LifeWorld.Hour);
            var boy = world.StateOf("boy");
            boy.Money = 23;
            double close = boy.Close("zhou");
            world.TakeTown(Read(Town));
            Assert.That(world.StateOf("boy"), Is.Null);
            world.Advance(2 * LifeWorld.Day);
            Assert.That(world.TakeTown(Read(Town + Boy)), Has.Some.EqualTo("came back: boy"));
            var back = world.StateOf("boy");
            Assert.That(back, Is.Not.Null);
            Assert.That(back.Money, Is.EqualTo(23), "who he was: his money");
            Assert.That(back.Close("zhou"), Is.EqualTo(close), "his ties");
            world.Advance(3 * LifeWorld.Day);
            Assert.That(world.Events.Any(e => e.Person == "boy" && e.Time > 2 * LifeWorld.Day && e.Kind == LifeEvent.Kinds.Arrive), Is.True, "he lives here again");
            var text = new StringWriter();
            world.SaveState(text);
            var town = Read(Town + Boy);
            var read = new StringWriter();
            LifeWorld.LoadState(town, new StringReader(text.ToString())).SaveState(read);
            Assert.That(read.ToString(), Is.EqualTo(text.ToString()), "written and read back as it is");
        }

        [Test]
        public void AWayIntoABuildingFoundIsTheWayIn()
        {
            var world = World();
            world.Advance(LifeWorld.Day);
            var code = Read(Town);
            code.Place("h1").Ways.Add(new LifeWayIn { Outside = new double[] { -52, 10, 15 }, Inside = new double[] { -50, 10, 15 } });
            Assert.That(world.TakeTown(code), Has.Some.EqualTo("as the code has it now: h1"));
            Assert.That(world.Town.Place("h1").Ways.Count, Is.EqualTo(1));
            world.Advance(2 * LifeWorld.Day);
        }
    }
}
