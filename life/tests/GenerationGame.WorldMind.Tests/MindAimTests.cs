using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GenerationGame.WorldLife;
using GenerationGame.WorldMind;
using NUnit.Framework;

namespace GenerationGame.WorldMind.Tests
{
    /// <summary>What somebody has a mind to for longer than a day, thought over again each night (LifeAim, MindAsks.Night): begun, waited for, gone about, let go.</summary>
    [NonParallelizable]
    public class MindAimTests
    {
        const string Town = @"
life.goods{ id = 'fish', name = '鱼', price = 3, food = true }
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'quay', name = '码头', kind = 'quay', at = {60, 0, 2} }
life.place{ id = 'h_han', name = '老韩家', kind = 'home', at = {-20, 300, 12}, inside = true }
life.place{ id = 'h_boy', name = '阿海家', kind = 'home', at = {-32, 300, 12}, inside = true }
life.person{ id = 'han', name = '老韩', code = 'people/han', home = 'h_han', work = 'quay', money = 40 }
life.habit('han', { { from = 6, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'boy', name = '阿海', code = 'people/boy', home = 'h_boy', money = 5 }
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

            public List<MindAsk> Nights(string who) => Asked.Where(a => a.Kind == "night" && a.Who == who).ToList();
        }

        static string Night(string aim, string deeds = "", string talks = "") => "{\"self\":\"\",\"concerns\":[],\"views\":[],\"day\":[],\"aim\":" + aim + ",\"deeds\":[" + deeds + "],\"talks\":[" + talks + "]}";

        static (LifeWorld World, ScriptMind Model, MindTown Minds) Made(Func<MindAsk, string> answer)
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            (town.Rules = town.Rules.Copy()).Set(LifeRules.Wrongs, 1e-6);
            var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            var model = new ScriptMind { Answer = ask => answer(ask) ?? (ask.Kind == "night" ? Quiet : ask.Kind == "talk" ? "{\"think\":\"\",\"say\":\"嗯。\",\"anger\":0,\"act\":{\"kind\":\"none\"},\"end\":true}" : Nothing) };
            return (world, model, new MindTown(world, model));
        }

        const string Knife = "{\"do\":\"new\",\"for\":\"把爹的刀赎回来\",\"next\":\"拿钱去找老韩\",\"who\":\"han\",\"wait\":\"money\",\"amount\":20,\"until\":12}";

        [Test]
        public async Task ThoughtOverEveryNightTillWhatTheyWaitForIsThere()
        {
            var (world, model, minds) = Made(ask => ask.Who != "boy" ? null
                : ask.Kind == "night" && ask.Day == 1 ? Night(Knife)
                : ask.Kind == "night" && ask.User.Contains("做成了") ? Night("{\"do\":\"done\",\"why\":\"刀回来了\"}")
                : ask.Kind == "crux" ? "{\"think\":\"总算够了。\",\"act\":\"deed\",\"who\":\"han\",\"what\":\"把钱交给老韩\",\"steps\":[{\"do\":\"give\",\"who\":\"han\",\"amount\":20}]}" : null);
            await minds.LiveAsync(3.5 * LifeWorld.Day);
            // Nothing else is on their mind, and yet they are asked each night, and see what they have in mind.
            Assert.That(model.Nights("boy").Select(a => a.Day), Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(model.Nights("boy")[1].User, Does.Contain("从第 2 天起，图的是把爹的刀赎回来").And.Contain("身上攒够 20 文").And.Contain("开始等的时候 5 文"));
            Assert.That(model.Nights("han").Count, Is.LessThan(3), "a quiet night is still nobody's to pay for");
            Assert.That(model.Asked.Any(a => a.Kind == "crux"), Is.False);
            world.StateOf("boy").Money = 25;
            await minds.LiveAsync(8 * LifeWorld.Day);
            var came = model.Asked.Single(a => a.Kind == "crux");
            Assert.That(came.User, Does.Contain("眼前：你从第 2 天起就有个打算，图的是把爹的刀赎回来").And.Contain("要攒的 20 文够了"));
            Assert.That(world.Ledger.Single(w => w.Act == "give").Mind, Does.Contain("从第 2 天起就打算着"));
            Assert.That(world.StateOf("boy").Aim, Is.Null);
            Assert.That(world.AimsBefore("boy").Single(), Does.Contain("把钱交给老韩，做成了").And.Contain("办成了：刀回来了"));
        }

        [Test]
        public async Task AStepSetAtNightIsKeptWithIt()
        {
            var (world, model, minds) = Made(ask => ask.Who != "boy" || ask.Kind != "night" ? null
                : ask.Day == 1 ? Night("{\"do\":\"new\",\"for\":\"让老韩肯教我打鱼\",\"next\":\"先帮他干活\",\"who\":\"han\",\"until\":9}", "{\"what\":\"帮老韩理网\",\"who\":\"han\",\"at\":\"quay\",\"from\":\"9:00\",\"steps\":[{\"do\":\"help\",\"who\":\"han\",\"minutes\":60}],\"aim\":true}")
                : ask.Day == 2 ? Night("{\"do\":\"change\",\"next\":\"开口跟他说\"}", "", "{\"who\":\"han\",\"about\":\"学打鱼\",\"alone\":false,\"aim\":true}")
                : ask.Day == 4 ? Night("{\"do\":\"drop\",\"why\":\"他不松口\"}") : null);
            await minds.LiveAsync(3.5 * LifeWorld.Day);
            Assert.That(world.Ledger.Single(w => w.Act == "help").Mind, Does.Contain("让老韩肯教我打鱼"));
            Assert.That(world.AimWords("boy"), Does.Contain("帮老韩理网，做成了").And.Contain("找老韩谈过：学打鱼").And.Contain("下一步：开口跟他说"));
            // In a talk too they know what they are about; the other one is told nothing of it.
            var said = model.Asked.Where(a => a.Kind == "talk").ToList();
            Assert.That(said.Where(a => a.Who == "boy").All(a => a.User.Contains("让老韩肯教我打鱼")), Is.True);
            Assert.That(said.Where(a => a.Who == "han").Any(a => a.User.Contains("让老韩肯教我打鱼")), Is.False);
            Assert.That(said.Select(a => a.Who).Distinct().Count(), Is.EqualTo(2));
            await minds.LiveAsync(5.5 * LifeWorld.Day);
            Assert.That(world.StateOf("boy").Aim, Is.Null);
            Assert.That(world.AimsBefore("boy").Single(), Does.Contain("找老韩谈过").And.EndWith("放下了：他不松口"));
            // Nothing on their mind any more: a quiet night again, not asked.
            Assert.That(model.Nights("boy").Last().Day, Is.EqualTo(4));
        }

        [Test]
        public async Task AnAnswerThatCannotBeReadLeavesItAsItIs()
        {
            var (world, _, minds) = Made(ask => ask.Who != "boy" || ask.Kind != "night" ? null : ask.Day == 1 ? Night(Knife) : ask.Day == 2 ? "嗯……" : Night("null"));
            await minds.LiveAsync(4.5 * LifeWorld.Day);
            Assert.That(world.StateOf("boy").Aim?.For, Is.EqualTo("把爹的刀赎回来"));
        }

        [Test]
        public async Task TheQuestionGivesNoExampleOfOne()
        {
            var (_, model, minds) = Made(_ => null);
            await minds.LiveAsync(1.5 * LifeWorld.Day);
            string system = model.Asked.First(a => a.Kind == "night").System;
            Assert.That(system, Does.Contain("aim 是他心里搁着的一个打算").And.Contain("\"aim\":{\"do\":\"new|keep|change|drop|done\""));
            Assert.That(system, Does.Not.Contain("ship 外头"), "no ship comes here");
            foreach (string word in new[] { "偷", "骗", "栽赃", "报复" })
                Assert.That(system, Does.Not.Contain(word));
        }

        [Test]
        public async Task WokenAndPutToSleepItIsStillTheirs()
        {
            var (world, model, minds) = Made(ask => ask.Who == "boy" && ask.Kind == "night" && ask.Day == 1 ? Night(Knife) : null);
            await minds.LiveAsync(1.5 * LifeWorld.Day);
            string before = world.AimWords("boy");
            Assert.That(before, Is.Not.Empty);
            minds.Sleep();
            world.StateOf("boy").Money = 30;
            world.Advance(3.5 * LifeWorld.Day);
            Assert.That(model.Asked.Any(a => a.Kind == "crux"), Is.False);
            await minds.LiveAsync(5.5 * LifeWorld.Day);
            Assert.That(model.Asked.Count(a => a.Kind == "crux" && a.Who == "boy"), Is.EqualTo(1));
        }
    }
}
