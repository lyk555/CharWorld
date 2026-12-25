using System.IO;
using GenerationGame.WorldLife;
using NUnit.Framework;

namespace GenerationGame.WorldLife.Tests
{
    /// <summary>The town's code kept before a request of the god's and put back when it is taken back (LifeKept).</summary>
    public class LifeKeptTests
    {
        static void Put(string folder, string file, string text)
        {
            string path = Path.Combine(folder, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
        }

        static string Read(string folder, string file) => File.ReadAllText(Path.Combine(folder, file));

        [Test]
        public void TheCodeGoesBackAndWhatHappenedStays()
        {
            string life = TestTemp.Folder("life"), agent = TestTemp.Folder("agent"), kept = TestTemp.Folder("kept");
            Put(life, "life.lua", "before");
            Put(life, "people/zhou/build.lua", "zhou");
            Put(life, "placed.lua", "nobody");
            Put(life, "played.json", "1");
            Put(agent, "life.lua", "before");
            LifeKept.Keep(life, agent, kept);
            Assert.That(LifeKept.Unchanged(life, kept), Is.True);

            Put(life, "played.json", "2");
            Assert.That(LifeKept.Unchanged(life, kept), Is.True, "the world goes on: not the request's doing");
            Put(life, "life.lua", "after");
            Put(life, "people/zhou/build.lua", "zhou in blue");
            Put(life, "people/ding/build.lua", "ding");
            Put(life, "placed.lua", "someone");
            Put(agent, "life.lua", "after");
            Put(agent, "notes.md", "a note");
            LifeMaking.Ask(life, "people/zhou", "a red hat too");
            Assert.That(LifeKept.Unchanged(life, kept), Is.False);

            LifeKept.Restore(life, agent, kept);
            Assert.That((Read(life, "life.lua"), Read(life, "people/zhou/build.lua"), Read(agent, "life.lua")), Is.EqualTo(("before", "zhou", "before")));
            Assert.That((Read(life, "placed.lua"), Read(life, "played.json")), Is.EqualTo(("nobody", "2")), "whom the god put in goes back too; what happened does not");
            Assert.That(File.Exists(Path.Combine(agent, "notes.md")), Is.False);
            Assert.That(File.Exists(Path.Combine(life, "people/zhou", LifeMaking.AskedFile)), Is.False, "the hat is not asked for any more");
            Assert.That(File.Exists(Path.Combine(life, "people/ding/build.lua")), Is.True, "nobody is made from it now");
        }

        [Test]
        public void ATownWrittenByTheRequestIsNoTownAgain()
        {
            string life = TestTemp.Folder("life"), agent = TestTemp.Folder("agent"), kept = TestTemp.Folder("kept");
            LifeKept.Keep(life, agent, kept);
            Put(life, "life.lua", "a town");
            Put(agent, "life.lua", "a town");
            Assert.That(LifeKept.Unchanged(life, kept), Is.False);
            LifeKept.Restore(life, agent, kept);
            Assert.That(File.Exists(Path.Combine(life, "life.lua")) || File.Exists(Path.Combine(agent, "life.lua")), Is.False);
        }
    }
}
