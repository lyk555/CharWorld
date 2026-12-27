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
    /// <summary>What the first trial with real minds came upon, in what they are told: which it was, what is not done yet, what there was between two people.</summary>
    [NonParallelizable]
    public class MindTrialTests
    {
        const string Town = @"
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'h_inge', name = '英格家', kind = 'home', at = {-20, 100, 12}, inside = true }
life.place{ id = 'h_marta', name = '玛尔塔家', kind = 'home', at = {-60, 100, 12}, inside = true }
life.place{ id = 'h_ingrid', name = '英格丽家', kind = 'home', at = {90, 160, 12}, inside = true }
life.person{ id = 'inge', name = '英格', code = 'people/inge', home = 'h_inge', money = 40 }
life.habit('inge', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'marta', name = '玛尔塔', code = 'people/marta', home = 'h_marta', money = 5 }
life.habit('marta', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
life.person{ id = 'ingrid', name = '英格丽', code = 'people/ingrid', home = 'h_ingrid', money = 30 }
life.habit('ingrid', { { from = 9, at = 'square', doing = 'rest' }, { from = 18, at = 'home', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
life.owes('ingrid', 'marta', 3, '赊的东西')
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

        static (LifeWorld World, ScriptMind Model, MindTown Minds) Made(Func<MindAsk, string> answer)
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            (town.Rules = town.Rules.Copy()).Set(LifeRules.Wrongs, 1e-6);
            var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            var model = new ScriptMind { Answer = ask => answer(ask) ?? (ask.Kind == "night" ? Quiet : ask.Kind == "talk" ? "{\"think\":\"\",\"say\":\"嗯。\",\"anger\":0,\"act\":{\"kind\":\"none\"},\"end\":true}" : Nothing) };
            return (world, model, new MindTown(world, model));
        }

        const string Gives = "{\"self\":\"\",\"concerns\":[],\"views\":[],\"day\":[],\"deeds\":[{\"what\":\"给玛尔塔两文钱\",\"who\":\"marta\",\"from\":\"9:00\",\"steps\":[{\"do\":\"give\",\"who\":\"marta\",\"amount\":2}]}]}";

        [Test]
        public async Task WhoeverItWasIsNamedByTheirId()
        {
            var (_, model, minds) = Made(ask => ask.Kind == "night" && ask.Who == "inge" && ask.Day == 1 ? Gives : null);
            await minds.LiveAsync(2.5 * LifeWorld.Day);
            string told = model.Asked.Single(a => a.Kind == "react" && a.Who == "marta").User;
            Assert.That(told, Does.Contain("英格的 id 是 inge，家是英格家（h_inge）").And.Contain("两人之间的账：谁也不欠谁").And.Contain("两家之间没有过谁对不起谁"));
        }

        [Test]
        public async Task SettledOnIsNotDoneAndTheyAreToldSo()
        {
            // To be given at an hour when she has gone home to bed, the first day; and then she is at home, by day.
            var (world, model, minds) = Made(ask => ask.Kind == "night" && ask.Who == "inge" && ask.Day == 1
                ? "{\"self\":\"\",\"concerns\":[],\"views\":[],\"day\":[],\"aim\":{\"do\":\"keep\",\"for\":\"把欠玛尔塔的两文还上\",\"next\":\"当面给她\",\"who\":\"marta\",\"until\":9}}" : null);
            await minds.LiveAsync(LifeWorld.Day + 23 * LifeWorld.Hour);
            Assert.That(world.AimWords("inge"), Does.Contain("把欠玛尔塔的两文还上"), "kept, never told of before: begun");
            Assert.That(world.PlanDeed("inge", "marta", "", world.Now, "把两文钱给她", out _, "react", false, new List<LifeAct> { new LifeAct { Do = "give", Who = "marta", Amount = 2 } }), Is.True);
            world.StateOf("inge").Plans.Last().Before = 3 * LifeWorld.Day;
            world.ForTheAim("inge");
            model.Answer = ask => ask.Kind == "night" ? ask.Who == "inge" ? "{\"self\":\"\",\"concerns\":[],\"views\":[],\"day\":[],\"aim\":{\"do\":\"done\",\"for\":\"把欠玛尔塔的两文还上\"}}" : Quiet : Nothing;
            await minds.LiveAsync(2 * LifeWorld.Day + 5 * LifeWorld.Hour);
            string night = model.Asked.Last(a => a.Kind == "night" && a.Who == "inge").User;
            Assert.That(night, Does.Contain("到现在还没做的").And.Contain("- 把两文钱给她（得碰上玛尔塔（marta）当面做），最晚到第 4 天"));
            Assert.That(world.StateOf("inge").Aim, Is.Not.Null, "it is not done for being said to be");
            await minds.LiveAsync(3 * LifeWorld.Day + 5 * LifeWorld.Hour);
            Assert.That(world.Ledger.Count(w => w.Act == "give" && w.Amount == 2), Is.EqualTo(1));
            Assert.That(world.StateOf("inge").Aim, Is.Null, "now it is");
            Assert.That(world.AimsBefore("inge").Single(), Does.Contain("把两文钱给她，做成了").And.Contain("办成了"));
        }

        [Test]
        public async Task WhatTheySettledOnOnTheSpotIsRememberedAsThat()
        {
            var (_, _, minds) = Made(ask => ask.Kind == "night" && ask.Who == "inge" && ask.Day == 1 ? Gives
                : ask.Kind == "react" && ask.Who == "marta" ? "{\"think\":\"这钱来得蹊跷。\",\"act\":\"talk\",\"who\":\"ingrid\",\"about\":\"她欠的三文\"}" : null);
            await minds.LiveAsync(2.5 * LifeWorld.Day);
            Assert.That(minds.Minds["marta"].Memories.Single(m => m.Text.Contains("蹊跷")).Text, Does.Contain("当时定了要做、还没做：找英格丽谈：她欠的三文"));
        }

        [Test]
        public async Task InATalkBothAreToldWhatIsOwedAndWhatThereWasBetweenThem()
        {
            var (_, model, minds) = Made(ask => ask.Kind == "night" && ask.Who == "marta" && ask.Day == 1 ? "{\"self\":\"\",\"concerns\":[],\"views\":[],\"day\":[],\"talks\":[{\"who\":\"ingrid\",\"about\":\"那三文\",\"alone\":false}]}" : null);
            await minds.LiveAsync(2.5 * LifeWorld.Day);
            var said = model.Asked.Where(a => a.Kind == "talk" && a.Talk.About == "那三文").ToList();
            Assert.That(said.Select(a => a.Who).Distinct().OrderBy(x => x), Is.EqualTo(new[] { "ingrid", "marta" }));
            Assert.That(said.All(a => a.User.Contains("两人之间的账：英格丽欠玛尔塔 3 文")), Is.True);
        }
    }
}
