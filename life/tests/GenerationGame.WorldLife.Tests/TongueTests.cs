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
        string _folder;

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
        public void ToThePlayerTheStrangerIsYouAndToThemselvesTheyAreI()
        {
            English();
            Assert.That(Tongue.You("The stranger has paid Ann; the stranger's debt is gone.", "the stranger"), Is.EqualTo("You have paid Ann; your debt is gone."));
            Assert.That(Tongue.Me("Ann quarrelled with Bo about Ann's money.", "Ann"), Is.EqualTo("I quarrelled with Bo about my money."));
        }
    }
}
