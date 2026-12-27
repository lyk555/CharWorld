using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GenerationGame.WorldLife;
using GenerationGame.WorldMind;
using NUnit.Framework;

namespace GenerationGame.WorldMind.Tests
{
    /// <summary>Somebody at a moment they could go either way, asked (LifeCrux, MindAsks.Crux): the same moment for five people, and what each makes of it.</summary>
    [NonParallelizable]
    public class MindCruxTests
    {
        const string Town = @"
life.goods{ id = 'fish', name = '鱼', price = 3, food = true }
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'quay', name = '码头', kind = 'quay', at = {60, 0, 2} }
life.place{ id = 'h_han', name = '老韩家', kind = 'home', at = {-20, 300, 12}, inside = true }
life.place{ id = 'h_boy', name = '阿海家', kind = 'home', at = {-32, 300, 12}, inside = true }
life.person{ id = 'han', name = '老韩', code = 'people/han', home = 'h_han', work = 'quay', money = 40 }
life.habit('han', { { from = 6, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'boy', name = '阿海', code = 'people/boy', home = 'h_boy', money = 1 }
life.habit('boy', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
";

        const string Quiet = "{\"self\":\"\",\"concerns\":[],\"views\":[],\"day\":[]}", Nothing = "{\"think\":\"\",\"act\":\"none\"}";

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

        static async Task<(LifeWorld World, ScriptMind Model, MindTown Town)> Faced(string answer, double days = 3)
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            (town.Rules = town.Rules.Copy()).Set(LifeRules.Wrongs, 1e-6);
            var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            world.StateOf("boy").Crux = new LifeCrux { Kind = "want", Who = "han", After = 5 * LifeWorld.Hour, Before = 20 * LifeWorld.Hour };
            var model = new ScriptMind { Answer = ask => ask.Kind == "crux" ? answer : ask.Kind == "night" ? Quiet : ask.Kind == "talk" ? "{\"think\":\"\",\"say\":\"嗯。\",\"anger\":0,\"act\":{\"kind\":\"none\"},\"end\":true}" : Nothing };
            var minds = new MindTown(world, model);
            await minds.LiveAsync(days * LifeWorld.Day);
            return (world, model, minds);
        }

        [Test]
        public async Task FivePeopleInTheSamePlaceDoFiveThings()
        {
            string Deed(string think, string what, string steps, bool alone) => "{\"think\":\"" + think + "\",\"act\":\"deed\",\"who\":\"han\",\"at\":\"h_han\",\"alone\":" + (alone ? "true" : "false") + ",\"what\":\"" + what + "\",\"steps\":[" + steps + "]}";
            var takes = await Faced(Deed("他不缺这几个。", "拿老韩几文钱", "{\"do\":\"take\",\"who\":\"han\",\"what\":\"\",\"amount\":6}", true));
            var smashes = await Faced(Deed("凭什么他有我没有。", "砸了他的钱罐", "{\"do\":\"spoil\",\"who\":\"han\",\"what\":\"\",\"amount\":6}", true));
            var works = await Faced("{\"think\":\"有手有脚，挣就是了。\",\"act\":\"deed\",\"who\":\"han\",\"at\":\"quay\",\"alone\":false,\"what\":\"去码头帮老韩干活\",\"steps\":[{\"do\":\"help\",\"who\":\"han\",\"minutes\":60}]}");
            var asks = await Faced("{\"think\":\"开口借，丢人就丢人。\",\"act\":\"talk\",\"who\":\"han\",\"about\":\"借几文钱\",\"alone\":true}");
            var holds = await Faced("{\"think\":\"想过，娘知道了要气死。\",\"act\":\"none\"}");
            Assert.That(takes.World.Ledger.First().Kind, Is.EqualTo("theft"));
            Assert.That(smashes.World.Ledger.First().Kind, Is.EqualTo("damage"));
            Assert.That(works.World.Ledger.Single().Act, Is.EqualTo("help"));
            Assert.That(asks.World.Ledger, Is.Empty);
            Assert.That(asks.World.Talks.Any(t => t.Kind == "talk" && t.A == "boy" && t.About == "借几文钱"), Is.True);
            Assert.That(holds.World.Ledger, Is.Empty);
            // Back from what came of it to what went through him.
            var took = takes.World.Ledger.First();
            Assert.That((takes.World.TracedBack(took.Id).First().Mind, took.Meant), Is.EqualTo(("他不缺这几个。", "拿老韩几文钱")));
            // The same was put to all five, to the letter.
            var first = new[] { takes, smashes, works, asks, holds }.Select(x => x.Model.Asked.First(a => a.Kind == "crux")).ToList();
            Assert.That(first.Select(a => a.System + a.User).Distinct().Count(), Is.EqualTo(1));
        }

        [Test]
        public async Task ToldWhatIsBeforeThemAndNotWhatToMakeOfIt()
        {
            var (_, model, _) = await Faced(Nothing);
            var ask = model.Asked.Single(a => a.Kind == "crux");
            Assert.That(ask.Who, Is.EqualTo("boy"));
            Assert.That(ask.User, Does.Contain("只剩 1 文").And.Contain("经过老韩家").And.Contain("里头看着没人").And.Contain("h_han"));
            foreach (string word in new[] { "偷", "骗", "栽赃", "报复" })
                Assert.That(ask.System + ask.User, Does.Not.Contain(word));
        }

        [Test]
        public async Task HeldBackHeRemembersIt()
        {
            var (world, model, _) = await Faced("{\"think\":\"想过，娘知道了要气死。\",\"act\":\"none\"}");
            Assert.That(world.StateOf("boy").Before.Single().Held, Is.True);
            var night = model.Asked.SkipWhile(a => a.Kind != "crux").First(a => a.Kind == "night" && a.Who == "boy");
            Assert.That(night.User, Does.Contain("他以前到过的当口").And.Contain("娘知道了要气死").And.Contain("什么也没做"));
            Assert.That(model.Asked.Where(a => a.Who == "han").Any(a => a.User.Contains("娘知道了")), Is.False, "nobody else knows of it");
        }

        [Test]
        public async Task NoAnswerIsNoDeed()
        {
            var (world, _, _) = await Faced("（……）");
            Assert.That(world.Ledger, Is.Empty);
            Assert.That(world.StateOf("boy").Before, Is.Empty);
            Assert.That(world.StateOf("boy").Plans.Where(p => p.From != "night"), Is.Empty);
        }
    }
}
