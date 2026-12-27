using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GenerationGame.Text;
using GenerationGame.WorldLife;
using GenerationGame.WorldMind;
using NUnit.Framework;

namespace GenerationGame.WorldMind.Tests
{
    /// <summary>What a mind has somebody do to somebody else, in the ledger of what people do to each other: found out, suspected and answered as what the rules do is.</summary>
    public class MindLedgerTests
    {
        // Han lives alone and fishes from the quay all day; the boy has nothing and lives next door; the keeper has the tavern.
        const string Town = @"
life.goods{ id = 'fish', name = '鱼', price = 3, food = true }
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'quay', name = '码头', kind = 'quay', at = {60, 0, 2} }
life.place{ id = 'tavern', name = '酒馆', kind = 'tavern', at = {-60, 0, 12}, inside = true, keeper = 'keeper' }
life.place{ id = 'h_han', name = '老韩家', kind = 'home', at = {-20, 30, 12}, inside = true }
life.place{ id = 'h_boy', name = '阿海家', kind = 'home', at = {-32, 30, 12}, inside = true }
life.place{ id = 'h_keeper', name = '掌柜家', kind = 'home', at = {-70, 10, 12}, inside = true }
life.person{ id = 'han', name = '老韩', code = 'people/han', home = 'h_han', work = 'quay', money = 40 }
life.habit('han', { { from = 6, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'boy', name = '阿海', code = 'people/boy', home = 'h_boy', money = 1 }
life.habit('boy', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'keeper', name = '掌柜', code = 'people/keeper', home = 'h_keeper', work = 'tavern', money = 80 }
life.habit('keeper', { { from = 8, at = 'work', doing = 'work' }, { from = 21, at = 'home', doing = 'sleep' } })
life.bond('boy', 'han', .3, '邻居')
life.larder('h_han', { fish = 6 })
life.thing{ id = 'net', name = '旧网', kind = 'tool', owner = 'han', at = 'h_han' }
";

        const string Quiet = "{\"self\":\"\",\"concerns\":[],\"views\":[],\"day\":[]}";
        const string Takes = "{\"ok\":true,\"why\":\"够得着\",\"agreed\":false,\"minutes\":10,\"ops\":[{\"op\":\"money\",\"who\":\"han\",\"to\":\"boy\",\"amount\":12},{\"op\":\"seen\",\"text\":\"阿海从老韩家摸出来\"},{\"op\":\"notice\",\"who\":\"han\",\"text\":\"老韩会发现是阿海拿了钱\"}]}";

        sealed class ScriptMind : IMindModel
        {
            public Func<MindAsk, string> Answer;
            public readonly List<MindAsk> Asked = new List<MindAsk>();
            public string Name => "script";

            public Task<MindReply> AskAsync(MindAsk ask, CancellationToken cancel)
            {
                lock (Asked)
                    Asked.Add(ask);
                return Task.FromResult(new MindReply { Text = Answer(ask), Model = Name });
            }
        }

        static LifeWorld World(ulong seed = 1, string code = Town)
        {
            var town = LifeCode.Evaluate(code, out string error);
            Assert.That(error, Is.Empty);
            return new LifeWorld(town, seed, 4 * LifeWorld.Hour);
        }

        // The first night the boy means to do this; nobody has anything in mind on any other.
        static ScriptMind Script(string deed, string ruling, Func<MindAsk, string> react = null) => new ScriptMind
        {
            Answer = ask => ask.Kind == "night" ? ask.Who == "boy" && ask.Day == 1 ? "{\"self\":\"\",\"concerns\":[],\"views\":[],\"day\":[],\"deeds\":[" + deed + "]}" : Quiet
                : ask.Kind == "referee" ? ruling : ask.Kind == "react" ? react?.Invoke(ask) ?? "{\"think\":\"\",\"act\":\"none\"}" : "{}",
        };

        const string AtNight = "{\"what\":\"趁老韩睡着拿他十二文\",\"who\":\"han\",\"at\":\"h_han\",\"from\":\"1:00\",\"alone\":true}";
        const string ByDay = "{\"what\":\"趁老韩出门拿他十二文\",\"who\":\"han\",\"at\":\"h_han\",\"from\":\"9:00\",\"alone\":true}";

        [Test]
        public async Task WhatIsMeantForTheNightIsGotUpForAndKeptInTheLedger()
        {
            // (Han sleeps there: one seed in some wakes him, so the first of them where he does not.)
            for (ulong seed = 1; seed < 12; ++seed)
            {
                var world = World(seed);
                var model = Script(AtNight, Takes);
                var minds = new MindTown(world, model);
                await minds.LiveAsync(2 * LifeWorld.Day + 4 * LifeWorld.Hour);
                var deed = world.Talks.Single(t => t.Kind == "deed");
                Assert.That(LifeWorld.HourOf(deed.Time), Is.InRange(1, 3.6), "up in the night for it");
                Assert.That(deed.Place, Is.EqualTo("h_han"), "at his house, not wherever he is met");
                var asked = model.Asked.First(a => a.Kind == "referee");
                Assert.That(asked.User, Does.Contain("睡着的有 老韩（han）").And.Contain("背着人做").And.Contain("这个地方是老韩（han）的"));
                Assert.That(asked.System, Does.Contain("不用谁点头").And.Contain("agreed").And.Contain("得当面谈"));
                var line = world.Ledger.Single(w => w.By == "boy");
                Assert.That((line.Act, line.Kind, line.To, line.Thought), Is.EqualTo(("take", "theft", "han", "night")));
                Assert.That(line.Meant, Is.EqualTo("趁老韩睡着拿他十二文"));
                if (deed.Outcome == "failed")
                {
                    Assert.That(line.Known, Is.GreaterThan(0), "caught at it");
                    Assert.That(line.Amount, Is.Zero, "with nothing done");
                    Assert.That(world.StateOf("han").Money, Is.EqualTo(40));
                    continue;
                }
                Assert.That(line.Amount, Is.EqualTo(12));
                Assert.That(world.StateOf("boy").Money, Is.EqualTo(13));
                // Nobody is told: not the log, not him, by the referee's words or any other.
                Assert.That((deed.Secret, deed.B), Is.EqualTo((true, "")));
                Assert.That(line.Known, Is.Zero);
                Assert.That(world.StateOf("han").Heard.Any(h => h.News.Text.Contains("阿海")), Is.False);
                Assert.That(minds.Minds["han"].Memories.Any(m => m.Text.Contains("阿海")), Is.False, "he does not dream it");
                Assert.That(minds.Minds["boy"].Memories.Any(m => m.Text.Contains("趁老韩睡着拿他十二文")), Is.True, "the boy knows what he did");
                Assert.That(world.OnTheirMind("boy").Any(x => x.Contains("趁老韩睡着拿他十二文")), Is.True);
                return;
            }
            Assert.Fail("he woke every time");
        }

        [Test]
        public async Task ItIsMissedAndHasToBeAnsweredFor()
        {
            int noticed = 0, known = 0, ended = 0;
            for (ulong seed = 1; seed <= 6; ++seed)
            {
                var world = World(seed);
                (world.Town.Rules = world.Town.Rules.Copy()).Set(LifeRules.Wrongs, 3);
                // (Whether he owns up, once it comes to him, is the boy's to say: this one does.)
                var model = Script(ByDay, Takes);
                var others = model.Answer;
                model.Answer = ask => ask.Kind == "crux" && ask.Who == "boy" ? "{\"think\":\"睡不着觉。\",\"act\":\"deed\",\"what\":\"去跟老韩认了\",\"who\":\"han\",\"steps\":[{\"do\":\"say\",\"who\":\"han\",\"of\":\"boy\",\"what\":\"loss\",\"text\":\"钱是我拿的。\"}]}" : others(ask);
                await new MindTown(world, model).LiveAsync(20 * LifeWorld.Day);
                var line = world.Ledger.First(w => w.By == "boy" && w.To == "han" && w.Act == "take");
                var deed = world.Talks.First(t => t.Kind == "deed");
                Assert.That(LifeWorld.HourOf(deed.Time), Is.InRange(9, 17.9), "while he is out");
                Assert.That(world.PlaceName(deed.Place), Is.EqualTo("老韩家"));
                noticed += line.Noticed > 0 ? 1 : 0;
                known += line.Known > 0 ? 1 : 0;
                ended += line.Settled > 0 ? 1 : 0;
            }
            Assert.That(noticed, Is.EqualTo(6), "his money is gone: he sees it");
            Assert.That(known + ended, Is.GreaterThan(0), "and it does not always stay there");
        }

        [Test]
        public async Task WithoutTheFlagTheyGoAndFindThatOne()
        {
            var world = World();
            await new MindTown(world, Script("{\"what\":\"给老韩一文\",\"who\":\"han\",\"at\":\"h_han\",\"from\":\"9:00\"}",
                "{\"ok\":true,\"why\":\"有钱\",\"agreed\":true,\"minutes\":5,\"ops\":[{\"op\":\"money\",\"who\":\"boy\",\"to\":\"han\",\"amount\":1}]}")).LiveAsync(LifeWorld.Day + 20 * LifeWorld.Hour);
            var deed = world.Talks.Single(t => t.Kind == "deed");
            Assert.That((deed.Place, deed.Outcome, deed.Secret), Is.EqualTo(("quay", "done", false)));
            var line = world.Ledger.Single();
            Assert.That((line.Act, line.Kind, line.Amount), Is.EqualTo(("give", "", 1)), "a fact as well, and nothing to answer for");
            Assert.That(world.Wrongs, Is.Empty);
        }

        [Test]
        public async Task WithNoChanceOfItByDayItIsDoneInTheNight()
        {
            // From eight in the evening: Han is at home by then.
            var world = World(2);
            await new MindTown(world, Script(ByDay.Replace("9:00", "20:00"), Takes)).LiveAsync(2 * LifeWorld.Day + 6 * LifeWorld.Hour);
            var deed = world.Talks.Single(t => t.Kind == "deed");
            Assert.That(deed.Place, Is.EqualTo("h_han"));
            Assert.That(deed.Time, Is.GreaterThan(2 * LifeWorld.Day), "not while he was up");
            Assert.That(LifeWorld.Night(deed.Time), Is.True);
        }

        [Test]
        public async Task TakenBeforeHisEyesItIsKnownAtOnce()
        {
            var world = World();
            var model = Script("{\"what\":\"当着老韩的面把他的钱拿走\",\"who\":\"han\",\"from\":\"9:00\"}", Takes);
            await new MindTown(world, model).LiveAsync(LifeWorld.Day + 12 * LifeWorld.Hour);
            var line = world.Ledger.First();
            Assert.That((line.Act, line.To, line.Known > 0), Is.EqualTo(("take", "han", true)));
            Assert.That(line.Known, Is.EqualTo(line.Time));
            Assert.That(model.Asked.Any(a => a.Kind == "react" && a.Who == "han"), Is.True, "he has something to say to it");
        }

        [Test]
        public async Task ASaidYesHasToHaveBeenSaid()
        {
            var world = World();
            var model = Script("{\"what\":\"把老韩答应的十二文拿来\",\"who\":\"han\",\"from\":\"9:00\"}", Takes.Replace("\"agreed\":false", "\"agreed\":true"));
            await new MindTown(world, model).LiveAsync(LifeWorld.Day + 12 * LifeWorld.Hour);
            var deed = world.Talks.Single(t => t.Kind == "deed");
            Assert.That((deed.Outcome, deed.Ruling), Is.EqualTo(("failed", "老韩没点过头，得当面谈")), "he has promised nothing");
            Assert.That(deed.Amount, Is.Zero);
            Assert.That(world.Ledger, Is.Empty);
        }

        [Test]
        public async Task WhatIsNotThereCannotBeTakenThere()
        {
            var world = World();
            var model = Script("{\"what\":\"从酒馆摸走老韩的钱\",\"who\":\"han\",\"at\":\"square\",\"from\":\"1:00\",\"alone\":true}", Takes);
            await new MindTown(world, model).LiveAsync(2 * LifeWorld.Day + 4 * LifeWorld.Hour);
            var deed = world.Talks.Single(t => t.Kind == "deed");
            Assert.That((deed.Place, deed.Outcome, deed.Ruling), Is.EqualTo(("square", "failed", "老韩的东西不在这儿")));
            Assert.That(world.Ledger, Is.Empty);
        }

        [Test]
        public async Task FoodIsTakenOutOfTheHouseAndAThingIsBrokenThere()
        {
            var world = World(2);
            await new MindTown(world, Script("{\"what\":\"趁老韩出门端走两条鱼，把他的网剪了\",\"who\":\"han\",\"from\":\"9:00\",\"alone\":true}",
                "{\"ok\":true,\"why\":\"屋里没人\",\"agreed\":false,\"minutes\":10,\"ops\":[{\"op\":\"goods\",\"who\":\"han\",\"to\":\"boy\",\"what\":\"fish\",\"amount\":2},{\"op\":\"break\",\"what\":\"net\",\"text\":\"阿海剪断的\"}]}")).LiveAsync(LifeWorld.Day + 12 * LifeWorld.Hour);
            var deed = world.Talks.Single(t => t.Kind == "deed");
            Assert.That((deed.Outcome, deed.Place, deed.Problems.Count), Is.EqualTo(("done", "h_han", 0)), "no place said: at his house");
            Assert.That(world.Ledger.Select(w => (w.Act, w.Kind, w.Goods, w.What)), Is.EqualTo(new[] { ("take", "theft", "fish", ""), ("spoil", "damage", "", "旧网") }));
            Assert.That(world.Ledger[0].Amount, Is.EqualTo(2));
            Assert.That(world.ThingState("net"), Is.EqualTo("broken"));
            Assert.That(world.StateOf("boy").Stock["fish"], Is.EqualTo(2));
            Assert.That(world.ThingsWords("han"), Does.Not.Contain("阿海"), "what broke it does not say whose doing it was");
            Assert.That(world.WrongWords(world.Ledger[1]), Is.EqualTo("阿海毁了老韩的旧网"));
        }

        [Test]
        public async Task InAnEnglishWorldAllOfItIsEnglish()
        {
            string folder = TestContext.CurrentContext.TestDirectory;
            while (folder != null && !File.Exists(Path.Combine(folder, "content", "Tongue", "en.json")))
                folder = Path.GetDirectoryName(folder);
            try
            {
                Tongue.Speak("en", Path.Combine(folder, "content", "Tongue", "en.json"));
                string english = Town;
                foreach (var (zh, en) in new[] { ("老韩家", "Han's house"), ("阿海家", "the boy's house"), ("掌柜家", "the keeper's house"), ("老韩", "Han"), ("阿海", "Hai"), ("掌柜", "Kemp"), ("旧网", "old net"), ("鱼", "fish"), ("广场", "the square"), ("码头", "the quay"), ("酒馆", "the tavern"), ("邻居", "neighbours") })
                    english = english.Replace("'" + zh + "'", "\"" + en + "\"");
                var said = new List<string>();
                foreach (var (deed, ops) in new[]
                         {
                             ("\"what\":\"take twelve coins from Han while he is out\",\"who\":\"han\",\"from\":\"9:00\",\"alone\":true", "{\"op\":\"money\",\"who\":\"han\",\"to\":\"boy\",\"amount\":12},{\"op\":\"break\",\"what\":\"net\"}"),
                             ("\"what\":\"take Han's money from under his nose\",\"who\":\"han\",\"from\":\"9:00\"", "{\"op\":\"money\",\"who\":\"han\",\"to\":\"boy\",\"amount\":12}"),
                             ("\"what\":\"take Han's money while he sleeps\",\"who\":\"han\",\"at\":\"h_han\",\"from\":\"1:00\",\"alone\":true", "{\"op\":\"money\",\"who\":\"han\",\"to\":\"boy\",\"amount\":12}"),
                             ("\"what\":\"give Han a coin\",\"who\":\"han\",\"from\":\"9:00\"", "{\"op\":\"money\",\"who\":\"boy\",\"to\":\"han\",\"amount\":1}"),
                         })
                    for (ulong seed = 1; seed < 5; ++seed)
                    {
                        var world = World(seed, english);
                        var model = Script("{" + deed + "}", "{\"ok\":true,\"why\":\"within reach\",\"agreed\":false,\"minutes\":10,\"ops\":[" + ops + "]}");
                        await new MindTown(world, model).LiveAsync(8 * LifeWorld.Day);
                        said.AddRange(world.Ledger.Select(world.LedgerLine));
                        said.AddRange(world.Ledger.Select(world.WrongWords));
                        said.AddRange(world.News.Select(n => n.Text));
                        said.AddRange(world.Talks.Select(t => LifeLog.Describe(t, world)));
                        said.AddRange(world.Town.People.SelectMany(p => world.OnTheirMind(p.Id)));
                        said.AddRange(model.Asked.Where(a => a.Kind == "referee" || a.Kind == "react").SelectMany(a => new[] { a.User, a.System }));
                    }
                Assert.That(said.Where(x => x.Any(c => c >= '\u4e00' && c <= '\u9fff')).Distinct(), Is.Empty);
                TestContext.Out.WriteLine(string.Join("\n", said.Where(x => x.Length < 300).Distinct().Take(60)));
            }
            finally
            {
                Tongue.Speak("zh", "");
            }
        }

        [Test]
        public async Task GivenBackItIsOver()
        {
            for (ulong seed = 1; seed < 12; ++seed)
            {
                var world = World(seed);
                var model = Script(ByDay, Takes);
                var first = model.Answer;
                model.Answer = ask => ask.Kind == "night" && ask.Who == "boy" && ask.Day == 2 ? "{\"self\":\"\",\"day\":[],\"deeds\":[{\"what\":\"把十二文还给老韩\",\"who\":\"han\",\"from\":\"8:00\"}]}"
                    : ask.Kind == "referee" && ask.Day == 2 ? "{\"ok\":true,\"why\":\"有钱\",\"agreed\":true,\"minutes\":5,\"ops\":[{\"op\":\"money\",\"who\":\"boy\",\"to\":\"han\",\"amount\":12}]}" : first(ask);
                await new MindTown(world, model).LiveAsync(2 * LifeWorld.Day + 20 * LifeWorld.Hour);
                var took = world.Ledger.First(w => w.Act == "take");
                if (took.Amount <= 0 || took.Settled > 0 && took.How != "returned")
                    continue;
                Assert.That(took.How, Is.EqualTo("returned"));
                return;
            }
            Assert.Fail("never came to it");
        }

        [Test]
        public async Task TheLedgerIsReadBackAndTracedToTheFirstThought()
        {
            var world = World(3);
            await new MindTown(world, Script(ByDay, Takes)).LiveAsync(12 * LifeWorld.Day);
            var text = new StringWriter();
            world.SaveState(text);
            var again = LifeWorld.LoadState(LifeCode.Evaluate(Town, out _), new StringReader(text.ToString()));
            Assert.That(again.Ledger.Select(again.LedgerLine), Is.EqualTo(world.Ledger.Select(world.LedgerLine)));
            foreach (var w in world.Ledger)
            {
                var back = world.TracedBack(w.Id);
                Assert.That(back.Last().Id, Is.EqualTo(w.Id));
                Assert.That(back.First().Cause, Is.Zero);
            }
            Assert.That(world.LedgerLine(world.Ledger[0]), Does.Contain("阿海拿了老韩的 12 文").And.Contain("想的是“趁老韩出门拿他十二文”").And.Contain("没人点头"));
            // One kept with its name alone, as they were before: the facts of it are filled in.
            string old = text.ToString().Replace("\"Act\"", "\"Act0\"");
            var before = LifeWorld.LoadState(LifeCode.Evaluate(Town, out _), new StringReader(old));
            Assert.That(before.Ledger.Where(w => w.Kind == "theft").All(w => w.Act == "take"), Is.True);
        }
    }
}
