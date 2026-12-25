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
    /// <summary>An idea a mind has at night, through the world and the referee to a thing made (Docs/CraftAndInvention_Plan_20261222.md 7).</summary>
    public class MindCraftTests
    {
        const string Town = @"
life.place{ id = 'market', name = '市场', kind = 'market', at = {0, 0, 10} }
life.place{ id = 'smithy', name = '铁匠铺', kind = 'smithy', at = {110, -2, 2}, keeper = 'tie' }
for i = 1, 3 do life.place{ id = 'h' .. i, kind = 'home', at = {-40 - 10 * i, 10, 15}, inside = true } end
life.person{ id = 'zhou', name = '老周', code = 'people/zhou', home = 'h1', work = 'market', money = 40 }
life.habit('zhou', { { from = 7, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'tie', name = '老铁', code = 'people/tie', home = 'h2', work = 'smithy', money = 30 }
life.habit('tie', { { from = 7, at = 'work', doing = 'work' }, { from = 18, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'boy', name = '阿海', code = 'people/boy', home = 'h3', money = 3 }
life.habit('boy', { { from = 7, at = 'market', doing = 'rest' }, { from = 18, at = 'home', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
life.goods{ id = 'iron', name = '铁', price = 1 }
life.goods{ id = 'nails', name = '铁钉', price = 1 }
life.goods{ id = 'bread', name = '面包', price = 1, food = true }
life.make{ who = 'tie', makes = 'nails', per_hour = 2, uses = { iron = .1 }, heat = 900 }
life.make{ who = 'zhou', makes = 'bread', per_hour = 4 }
life.trade{ who = 'tie', sells = { 'nails' }, keep = { nails = 10, iron = 40 } }
life.trade{ who = 'zhou', sells = { 'bread' }, keep = { bread = 20 } }
";
        const string Quiet = "{\"self\":\"照常\",\"concerns\":[\"还想着\"],\"views\":[],\"day\":[],\"craft\":null}";
        const string Lamp = "{\"can\":true,\"name\":\"风灯\",\"like\":\"lantern\",\"looks\":\"铁皮小灯\",\"does\":{\"light\":2},\"uses\":{\"iron\":1},\"per_hour\":0.5,\"days\":3,\"price\":4}";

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

        static LifeTown Read()
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            return town;
        }

        static ScriptMind Script(string craft, string invent, string who = "tie") => new ScriptMind
        {
            Answer = ask => ask.Kind == "night" ? ask.Who == who && ask.Day == 1 ? Quiet.Replace("null", craft) : Quiet : ask.Kind == "invent" ? invent : "{}",
        };

        [Test]
        public async Task AnIdeaOfTheNightIsJudgedTriedMadeAndRemembered()
        {
            var world = new LifeWorld(Read(), 1, 4 * LifeWorld.Hour);
            var model = Script("{\"do\":\"try\",\"what\":\"做个不怕风的灯\",\"why\":\"码头夜里黑\",\"from\":\"nails\",\"stuff\":[\"iron\"],\"heat\":900}", Lamp);
            var minds = new MindTown(world, model);
            await minds.LiveAsync(25 * LifeWorld.Day);
            Assert.That(world.MadeGoods.Select(g => g.Name), Is.EqualTo(new[] { "风灯" }));
            Assert.That(minds.Diary(1), Does.Contain("手艺：try 做个不怕风的灯（码头夜里黑）").And.Contain("→ 开始琢磨风灯"));
            Assert.That(minds.Minds["tie"].Memories.Any(m => m.Text.Contains("做出了风灯")), Is.True);
            // What the referee is told: the town's tables, what he knows, the idea; and its uses are the world's closed list.
            var asked = model.Asked.Single(a => a.Kind == "invent");
            Assert.That(asked.User, Does.Contain("做个不怕风的灯").And.Contain("iron 铁").And.Contain("铁匠铺 1200"));
            foreach (string use in LifeUses.Names)
                Assert.That(asked.System, Does.Contain(use));
            // The night shows what he can do, and names no thing he might make.
            var night = model.Asked.First(a => a.Kind == "night" && a.Who == "tie");
            Assert.That(night.User, Does.Contain("他会的手艺").And.Contain("nails"));
            Assert.That(night.System, Does.Contain("craft"));
        }

        [Test]
        public async Task WhatCannotBeIsRememberedWithWhy()
        {
            var world = new LifeWorld(Read(), 1, 4 * LifeWorld.Hour);
            var minds = new MindTown(world, Script("{\"do\":\"try\",\"what\":\"炼钢\",\"from\":\"nails\",\"stuff\":[],\"heat\":1600}", Lamp));
            await minds.LiveAsync(2 * LifeWorld.Day);
            Assert.That(minds.Diary(1), Does.Contain("1600 度"));
            Assert.That(minds.Minds["tie"].Memories.Any(m => m.Text.Contains("炼钢") && m.Text.Contains("试不了")), Is.True);

            world = new LifeWorld(Read(), 1, 4 * LifeWorld.Hour);
            minds = new MindTown(world, Script("{\"do\":\"try\",\"what\":\"会飞的靴子\",\"from\":\"nails\"}", "{\"can\":false,\"why\":\"没有这样的力气\"}"));
            await minds.LiveAsync(2 * LifeWorld.Day);
            Assert.That(world.TryOf("tie"), Is.Null);
            Assert.That(minds.Minds["tie"].Memories.Any(m => m.Text.Contains("做不成：没有这样的力气")), Is.True);
        }

        [Test]
        public async Task ReadBackWithAnIdeaWaitingTheyGoOnTheSame()
        {
            var town = Read();
            ScriptMind Model() => Script("{\"do\":\"try\",\"what\":\"做个不怕风的灯\",\"from\":\"nails\",\"stuff\":[\"iron\"]}", Lamp);
            var world = new LifeWorld(town, 1, 4 * LifeWorld.Hour);
            var minds = new MindTown(world, Model());
            await minds.LiveAsync(27 * LifeWorld.Hour - 1);
            world.Advance(27 * LifeWorld.Hour);
            await minds.NightAsync(1);
            Assert.That(world.PendingIdea, Is.Not.Null, "had at three, the referee asked when the world goes on");
            var text = new StringWriter();
            var kept = new StringWriter();
            world.SaveState(text);
            minds.SaveState(kept);
            var back = LifeWorld.LoadState(town, new StringReader(text.ToString()));
            var again = MindTown.LoadState(back, new StringReader(kept.ToString()), Model());
            foreach (var m in new[] { minds, again })
                await m.LiveAsync(20 * LifeWorld.Day);
            string State(LifeWorld w)
            {
                var s = new StringWriter();
                w.SaveState(s);
                return s.ToString();
            }
            Assert.That(State(back), Is.EqualTo(State(world)));
            Assert.That(back.MadeGoods.Count, Is.EqualTo(1));
        }

        [Test]
        public void ATownWithoutGoodsIsAskedNothingOfCrafts()
        {
            var town = LifeCode.Evaluate("life.place{ id = 'h', kind = 'home', at = {0, 0, 0} }\nlife.person{ id = 'a', name = '甲', code = 'people/a', home = 'h' }\nlife.habit('a', { { from = 0, at = 'home', doing = 'rest' } })", out string error);
            Assert.That(error, Is.Empty);
            Assert.That(MindAsks.NightSystem(new LifeWorld(town, 1, 0)), Does.Not.Contain("craft"));
        }
    }
}
