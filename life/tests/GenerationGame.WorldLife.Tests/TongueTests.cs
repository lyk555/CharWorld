using System;
using System.Collections.Generic;
using System.IO;
using GenerationGame.Text;
using Newtonsoft.Json;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>The language of a world: Chinese as it is written in the code, English by the table (life/content/Tongue/en.json).</summary>
    [NonParallelizable]
    public class TongueTests
    {
        string _folder, _table;

        [SetUp]
        public void Folder() => Directory.CreateDirectory(_folder = Path.Combine(Path.GetTempPath(), "tongue-" + Guid.NewGuid().ToString("N")));

        [TearDown]
        public void Back()
        {
            Tongue.OnMissing = null;
            Tongue.Speak("zh", "");
            Directory.Delete(_folder, true);
        }

        void English(params (string Chinese, string English)[] words)
        {
            var table = new Dictionary<string, string>();
            foreach (var (zh, en) in words)
                table[zh] = en;
            string file = Path.Combine(_folder, "en.json");
            File.WriteAllText(file, JsonConvert.SerializeObject(table));
            _table = file;
            Tongue.Speak("en", file);
        }

        [Test]
        public void AWorldWithoutAChoiceIsChineseWordForWord()
        {
            Assert.That(Tongue.Of(_folder), Is.Empty);
            Tongue.Speak(Tongue.Of(_folder), "there is no such table");
            Assert.That(Tongue.English, Is.False);
            string who = "老周";
            Assert.That(Tongue.F($"{who}欠 {2.5:0} 文"), Is.EqualTo("老周欠 " + 2.5.ToString("0") + " 文"));
            Assert.That(Tongue.S("车", "line"), Is.EqualTo("车"));
            Assert.That(Tongue.Me("老周走了", "老周"), Is.EqualTo("我走了"));
        }

        [Test]
        public void ARegionIsInTheLanguageOfItsWorld()
        {
            string region = Path.Combine(_folder, "regions", "east");
            Directory.CreateDirectory(region);
            File.WriteAllText(Path.Combine(_folder, "language"), "en\n");
            Assert.That(Tongue.Of(_folder), Is.EqualTo("en"));
            Assert.That(Tongue.Of(region), Is.EqualTo("en"));
        }

        [Test]
        public void EnglishPutsTheSameThingsInItsOwnOrderAndForms()
        {
            English(("{0}在{1}", "at {1}, {0}"), ("{0} 文", "{0} {0#coin|coins}"), ("一个{0}", "{0~} here"), ("那个{0}", "with {0=}"), ("{0}们", "the {0+}"), ("{0}个{1}", "{0} {1+0}"),
                ("{0}走了。", "{0} left."), ("车¦line", "service"));
            Assert.That(Tongue.F($"{"Ann"}在{"the inn"}"), Is.EqualTo("at the inn, Ann"));
            Assert.That(Tongue.F($"{1} 文") + ", " + Tongue.F($"{3} 文"), Is.EqualTo("1 coin, 3 coins"));
            Assert.That(Tongue.F($"一个{"apple"}") + ", " + Tongue.F($"一个{"loaf"}"), Is.EqualTo("an apple here, a loaf here"));
            Assert.That(Tongue.F($"那个{"kiln"}") + ", " + Tongue.F($"那个{"Red Kiln"}"), Is.EqualTo("with the kiln, with Red Kiln"), "a name has no article");
            Assert.That(Tongue.F($"{"loaf"}们") + ", " + Tongue.F($"{1}个{"wolf"}") + ", " + Tongue.F($"{2}个{"wolf"}"), Is.EqualTo("the loaves, 1 wolf, 2 wolves"));
            Assert.That(Tongue.F($"{"the stranger"}走了。"), Is.EqualTo("The stranger left."), "a sentence begins with a capital");
            Assert.That(Tongue.S("车", "line"), Is.EqualTo("service"));
        }

        [Test]
        public void WhatHasNoEnglishIsToldOnceAndSaidInChinese()
        {
            English();
            var missing = new List<string>();
            Tongue.OnMissing = missing.Add;
            string word = "没有英文的话" + Guid.NewGuid().ToString("N");
            Assert.That(Tongue.S(word), Is.EqualTo(word));
            Tongue.S(word);
            Assert.That(missing, Is.EqualTo(new[] { word }));
        }

        [Test]
        public void TheInterfaceMayBeInTheOtherLanguageAndOnlyWhatIsShownIsSaidInIt()
        {
            (string, string)[] words = { ("歇着", "resting"), ("{0}在{1}", "at {1}, {0}"), ("杯子", "cup"), ("铁生", "Will"), ("那个{0}", "with {0=}"), ("{0}个{1}", "{0} {1+0}") };
            English(words);
            Tongue.Show("zh", _table);
            Assert.That(Tongue.S("歇着"), Is.EqualTo("resting"), "the world goes on in its own");
            using (Tongue.Shown())
            {
                Assert.That(Tongue.S("歇着"), Is.EqualTo("歇着"));
                Assert.That(Tongue.F($"{"cup"}在{"Will"}"), Is.EqualTo("杯子在 Will"), "the program's own word is said in the interface's language, somebody's name stays");
                using (Tongue.Shown())
                    Assert.That(Tongue.English, Is.False);
                Assert.That(Tongue.English, Is.False, "till the first of them is over");
            }
            Assert.That(Tongue.English, Is.True);

            Tongue.Speak("zh", "");
            Tongue.Show("en", _table);
            Assert.That(Tongue.F($"{"杯子"}在{"老周"}"), Is.EqualTo("杯子在老周"));
            using (Tongue.Shown())
                Assert.That(Tongue.F($"{"杯子"}在{"老周"}"), Is.EqualTo("at 老周, cup"));
            Assert.That(Tongue.F($"那个{"老周"}"), Is.EqualTo("那个老周"));
            using (Tongue.Shown())
                Assert.That(Tongue.F($"那个{"老周"}") + ", " + Tongue.F($"{2}个{"面包"}"), Is.EqualTo("with 老周, 2 面包"), "a Chinese name has no article and no plural");
            Assert.That(Tongue.Own("杯子"), Is.EqualTo("杯子"));
        }

        [Test]
        public void WhatIsReadInTheOtherLanguageLeavesTheWorldAndItsStoryAsTheyWere()
        {
            string table = Path.Combine(TestContext.CurrentContext.TestDirectory.Split(new[] { "tests" }, StringSplitOptions.None)[0], "content", "Tongue", "en.json");
            string Lived(string interfaceIn, List<string> read)
            {
                Tongue.Speak("zh", "");
                Tongue.Show(interfaceIn, table);
                var town = LifeCode.Evaluate(LifeCarryTests.Town, out string error);
                Assert.That(error, Is.Empty);
                var world = new LifeWorld(town, 1, 7 * LifeWorld.Hour);
                world.PlayerAt("bakery", world.Now);
                for (int i = 0; i < 6; ++i)
                {
                    world.Advance(world.Now + LifeWorld.Hour / 2);
                    using (Tongue.Shown())
                    {
                        foreach (var c in world.PlayerChoices("zhou"))
                            read.Add(c.Label);
                        foreach (var s in world.People)
                            read.Add(LifeLog.Doing(s.Doing) + " " + LifeWorld.MoodWords(s.Mood));
                    }
                    world.PlayerDo(i % 2 == 0 ? "greet" : "buy", "zhou", i % 2 == 0 ? "" : "bread");
                }
                return LifeSaveTests.Write(world).State;
            }
            List<string> chinese = new List<string>(), english = new List<string>();
            Assert.That(Lived("en", english), Is.EqualTo(Lived("zh", chinese)));
            Assert.That(english.Count, Is.EqualTo(chinese.Count).And.GreaterThan(20));
            Assert.That(string.Join("", chinese), Does.Match("[\u4e00-\u9fff]"));
            Assert.That(english.FindAll(t => t.StartsWith("Buy ") || t.Contains("resting")), Is.Not.Empty, string.Join("\n", english));
        }

        [Test]
        public void ToThePlayerTheStrangerIsYouAndToThemselvesTheyAreI()
        {
            English();
            Assert.That(Tongue.You("The stranger has paid Ann; the stranger's debt is gone.", "the stranger"), Is.EqualTo("You have paid Ann; your debt is gone."));
            Assert.That(Tongue.Me("Ann quarrelled with Bo about Ann's money.", "Ann"), Is.EqualTo("I quarrelled with Bo about my money."));
        }
    }
}
