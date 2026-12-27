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
    /// <summary>A deed a mind thinks out step by step (LifeSteps): read as it writes it, done with nobody to rule on it, and the same from a reaction and in a talk.</summary>
    [NonParallelizable]
    public class MindStepsTests
    {
        const string Town = @"
life.goods{ id = 'fish', name = '鱼', price = 3, food = true }
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'quay', name = '码头', kind = 'quay', at = {60, 0, 2} }
life.place{ id = 'tavern', name = '酒馆', kind = 'tavern', at = {-60, 0, 12}, inside = true, keeper = 'keeper' }
life.place{ id = 'h_han', name = '老韩家', kind = 'home', at = {-20, 300, 12}, inside = true }
life.place{ id = 'h_boy', name = '阿海家', kind = 'home', at = {-32, 300, 12}, inside = true }
life.place{ id = 'h_keeper', name = '掌柜家', kind = 'home', at = {-170, 10, 12}, inside = true }
life.person{ id = 'han', name = '老韩', code = 'people/han', home = 'h_han', work = 'quay', money = 40 }
life.habit('han', { { from = 6, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'boy', name = '阿海', code = 'people/boy', home = 'h_boy', money = 1 }
life.habit('boy', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'keeper', name = '掌柜', code = 'people/keeper', home = 'h_keeper', work = 'tavern', money = 80 }
life.habit('keeper', { { from = 8, at = 'work', doing = 'work' }, { from = 21, at = 'home', doing = 'sleep' } })
";

        const string Quiet = "{\"self\":\"\",\"concerns\":[],\"views\":[],\"day\":[]}", Nothing = "{\"think\":\"\",\"act\":\"none\"}";
        const string Frames = "{\"what\":\"把老韩的钱栽到掌柜头上\",\"who\":\"han\",\"at\":\"h_han\",\"from\":\"9:00\",\"alone\":true,\"cover\":\"来借东西的\",\"steps\":["
            + "{\"do\":\"go\",\"at\":\"h_han\"},{\"do\":\"take\",\"who\":\"han\",\"what\":\"\",\"amount\":12},{\"do\":\"put\",\"at\":\"h_keeper\",\"who\":\"keeper\",\"amount\":12,\"of\":\"han\"},"
            + "{\"do\":\"say\",\"who\":\"han\",\"of\":\"keeper\",\"what\":\"loss\",\"text\":\"你的钱在掌柜家。\",\"true\":false}]}";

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
            (town.Rules = town.Rules.Copy()).Set(LifeRules.Wrongs, 1e-6);
            return new LifeWorld(town, seed, 4 * LifeWorld.Hour);
        }

        static string Night(string deed) => "{\"self\":\"\",\"concerns\":[],\"views\":[],\"day\":[],\"deeds\":[" + deed + "]}";

        [Test]
        public async Task ThoughtOutStepByStepNobodyRulesOnIt()
        {
            var world = World();
            // (Whether he goes there to look is Han's.)
            var model = new ScriptMind { Answer = ask => ask.Kind == "night" ? ask.Who == "boy" && ask.Day == 1 ? Night(Frames) : Quiet
                : ask.Kind == "react" && ask.Who == "han" && ask.User.Contains("你的钱在掌柜家") ? "{\"think\":\"去看个究竟\",\"act\":\"deed\",\"what\":\"去掌柜家找我的钱\",\"steps\":[{\"do\":\"take\",\"who\":\"keeper\",\"of\":\"han\",\"at\":\"h_keeper\"}]}" : Nothing };
            await new MindTown(world, model).LiveAsync(4 * LifeWorld.Day);
            string all = string.Join("\n", world.Ledger.Select(world.LedgerLine));
            Assert.That(model.Asked.Any(a => a.Kind == "referee"), Is.False, all);
            Assert.That(world.Ledger.Take(3).Select(w => (w.Act, w.Kind, w.To, w.Thought)), Is.EqualTo(new[] { ("take", "theft", "han", "night"), ("put", "planted", "keeper", "night"), ("say", "slander", "keeper", "") }), all);
            // Each of those it touches is asked what they make of it, and is told no more than they know.
            Assert.That(model.Asked.Any(a => a.Kind == "react" && a.Who == "keeper" && a.User.Contains("翻出")), Is.True);
            Assert.That(model.Asked.Any(a => a.Kind == "react" && a.Who == "han" && a.User.Contains("阿海对你说：“你的钱在掌柜家。”")), Is.True);
            Assert.That(model.Asked.Where(a => a.Who == "keeper").Any(a => a.User.Contains("阿海把老韩丢的东西塞进")), Is.False);
            // What a body can do is written out for them, and nothing of what they should make of it.
            var night = model.Asked.First(a => a.Kind == "night").System;
            foreach (string verb in LifeWorld.Verbs.Where(v => v != "fire" && v != "douse"))
                Assert.That(night, Does.Contain(verb + " "), verb);
            Assert.That(night, Does.Not.Contain("栽赃").And.Not.Contain("偷").And.Not.Contain("骗人"));
        }

        [Test]
        public async Task WhatCannotBePutInStepsIsRuledOnAsBefore()
        {
            var world = World();
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind == "night" ? ask.Who == "boy" && ask.Day == 1 ? Night("{\"what\":\"给老韩敲实船底的缝\",\"who\":\"han\",\"from\":\"9:00\",\"steps\":[{\"do\":\"caulk\",\"who\":\"han\"}]}") : Quiet
                    : ask.Kind == "referee" ? "{\"ok\":true,\"why\":\"会\",\"minutes\":30,\"ops\":[{\"op\":\"help\",\"who\":\"boy\",\"to\":\"han\"},{\"op\":\"say\",\"who\":\"boy\",\"to\":\"han\",\"of\":\"keeper\",\"what\":\"good\",\"text\":\"掌柜人不错。\"}]}" : Nothing,
            };
            await new MindTown(world, model).LiveAsync(2 * LifeWorld.Day);
            Assert.That(model.Asked.Count(a => a.Kind == "referee"), Is.EqualTo(1));
            Assert.That(model.Asked.First(a => a.Kind == "referee").System, Does.Contain("help who 帮 to 干活").And.Contain("用不上的不写"));
            Assert.That(world.Ledger.Single().Act, Is.EqualTo("help"), "the referee may use them too");
            Assert.That(world.StateOf("han").Heard.Any(h => h.News.Text == "掌柜人不错。" && !h.News.Bad), Is.True);
        }

        [Test]
        public async Task OnTheSpotToo()
        {
            var world = World();
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind == "night" ? ask.Who == "boy" && ask.Day == 1 ? Night("{\"what\":\"跟老韩说句好话\",\"who\":\"han\",\"from\":\"9:00\",\"steps\":[{\"do\":\"say\",\"who\":\"han\",\"text\":\"今天鱼真大。\"}]}") : Quiet
                    : ask.Kind == "react" && ask.Who == "han" && ask.User.Contains("今天鱼真大") ? "{\"think\":\"这孩子\",\"act\":\"deed\",\"what\":\"给阿海五文\",\"who\":\"boy\",\"steps\":[{\"do\":\"give\",\"who\":\"boy\",\"amount\":5}]}" : Nothing,
            };
            await new MindTown(world, model).LiveAsync(2 * LifeWorld.Day);
            Assert.That(model.Asked.Any(a => a.Kind == "referee"), Is.False);
            var gave = world.Talks.Single(t => t.Kind == "deed" && t.A == "han");
            Assert.That((gave.Outcome, gave.B, gave.Amount), Is.EqualTo(("done", "boy", 5)));
            Assert.That(world.Ledger.Single().Act, Is.EqualTo("give"));
        }

        [Test]
        public async Task WhatIsSaidOfAnotherInATalkIsTrueOrNot()
        {
            var world = World();
            var model = new ScriptMind
            {
                Answer = ask => ask.Kind == "night" ? ask.Who == "boy" && ask.Day == 1 ? "{\"self\":\"\",\"talks\":[{\"who\":\"han\",\"about\":\"掌柜的事\"}]}" : Quiet
                    : ask.Kind == "talk" ? ask.Who == "boy" ? "{\"think\":\"\",\"say\":\"掌柜的酒里掺水。\",\"anger\":0,\"act\":{\"kind\":\"tell\",\"of\":\"keeper\",\"what\":\"bad\",\"true\":false},\"end\":true}"
                        : "{\"think\":\"\",\"say\":\"是吗。\",\"anger\":0,\"act\":{\"kind\":\"none\"},\"end\":true}" : Nothing,
            };
            await new MindTown(world, model).LiveAsync(2 * LifeWorld.Day);
            var talk = world.Talks.Single(t => t.Kind == "talk");
            Assert.That((talk.About, talk.Lines.Count), Is.EqualTo(("掌柜的事", 2)));
            var line = world.Ledger.Single();
            Assert.That((line.Act, line.Kind, line.By, line.To, line.Ear, line.True), Is.EqualTo(("say", "slander", "boy", "keeper", "han", false)));
            Assert.That(world.StateOf("han").Heard.Any(h => h.News.Text == "掌柜的酒里掺水。" && h.Blames == "keeper"), Is.True);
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
                foreach (var (zh, en) in new[] { ("老韩家", "Han's house"), ("阿海家", "the boy's house"), ("掌柜家", "the keeper's house"), ("老韩", "Han"), ("阿海", "Hai"), ("掌柜", "Kemp"), ("广场", "the square"), ("码头", "the quay"), ("酒馆", "the tavern"), ("鱼", "fish") })
                    english = english.Replace("'" + zh + "'", "\"" + en + "\"");
                string Step(string verb, string rest) => "{\"do\":\"" + verb + "\"," + rest + "}";
                var said = new List<string>();
                foreach (var (who, alone, steps) in new[]
                         {
                             ("boy", true, Step("take", "\"who\":\"han\",\"amount\":12,\"at\":\"h_han\"") + "," + Step("put", "\"who\":\"keeper\",\"amount\":12,\"of\":\"han\"") + "," + Step("say", "\"who\":\"han\",\"of\":\"keeper\",\"what\":\"loss\",\"text\":\"Your money is at Kemp's.\",\"true\":false")),
                             ("boy", true, Step("take", "\"who\":\"han\",\"amount\":12,\"at\":\"h_han\"") + "," + Step("put", "\"who\":\"han\",\"amount\":12,\"of\":\"han\",\"at\":\"h_han\"")),
                             ("keeper", true, Step("put", "\"who\":\"boy\",\"amount\":9") + "," + Step("say", "\"who\":\"boy\",\"text\":\"Good day.\"")),
                             ("keeper", false, Step("hit", "\"who\":\"boy\"") + "," + Step("shut", "\"who\":\"boy\"") + "," + Step("say", "\"who\":\"*\",\"of\":\"boy\",\"what\":\"bad\",\"text\":\"The boy steals.\",\"true\":true")),
                             ("boy", false, Step("hide", "\"amount\":1,\"at\":\"home\"") + "," + Step("watch", "\"at\":\"tavern\",\"minutes\":120") + "," + Step("help", "\"who\":\"han\",\"minutes\":30")),
                             ("boy", true, Step("spoil", "\"who\":\"han\",\"amount\":3,\"at\":\"h_han\"") + "," + Step("hide", "\"at\":\"square\",\"minutes\":30")),
                         })
                    for (ulong seed = 1; seed < 4; ++seed)
                    {
                        var world = World(seed, english);
                        var model = new ScriptMind
                        {
                            Answer = ask => ask.Kind == "night" ? ask.Who == who && ask.Day == 1 ? Night("{\"what\":\"do it\",\"from\":\"" + (seed == 3 ? "1:00" : "9:00") + "\",\"alone\":" + (alone ? "true" : "false") + ",\"cover\":\"I lost my way\",\"steps\":[" + steps + "]}") : Quiet : Nothing,
                        };
                        await new MindTown(world, model).LiveAsync(9 * LifeWorld.Day);
                        Assert.That(world.Ledger.Count + world.News.Count + world.Talks.Count(t => t.Kind == "deed"), Is.GreaterThan(0), who + " " + steps);
                        said.AddRange(world.Ledger.Select(world.LedgerLine));
                        said.AddRange(world.Ledger.Select(world.WrongWords));
                        said.AddRange(world.News.Select(n => n.Text));
                        said.AddRange(world.Talks.Select(t => LifeLog.Describe(t, world)));
                        said.AddRange(world.Talks.SelectMany(t => t.Lines.Select(l => l.Text)));
                        said.AddRange(world.Town.People.SelectMany(p => world.OnTheirMind(p.Id)));
                        said.AddRange(model.Asked.SelectMany(a => new[] { a.User, a.System }));
                    }
                TestContext.Out.WriteLine(string.Join("\n", said.Where(x => x != null && x.Length < 300).Distinct().Take(90)));
                Assert.That(said.Where(x => x != null && x.Any(c => c >= '\u4e00' && c <= '\u9fff')).Distinct(), Is.Empty);
            }
            finally
            {
                Tongue.Speak("zh", "");
            }
        }
    }
}
