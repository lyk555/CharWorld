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
    /// <summary>
    /// A town whose minds are a model, written and read back (Docs/WorldSave_Plan_20261211.md 8, 11): read back at any moment, even
    /// with the night's thinking or a talk waiting for answers, and lived on, it is the town lived on without stopping.
    /// </summary>
    public class MindSaveTests
    {
        // The baker is owed by the smith and means to collect; the boy hangs about the smithy; all three drink in the evening.
        const string Town = @"
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, 0, 10} }
life.place{ id = 'tavern', name = '酒馆', kind = 'tavern', at = {30, 15, 10}, open = {11, 24} }
life.place{ id = 'smithy', name = '铁匠铺', kind = 'yard', at = {110, -2, 2} }
for i = 1, 3 do life.place{ id = 'h' .. i, kind = 'home', at = {-40 - 10 * i, 10, 15}, inside = true } end
life.person{ id = 'zhou', name = '老周', code = 'people/zhou', home = 'h1', money = 5, nature = { tact = 0, social = .6 } }
life.habit('zhou', { { from = 7, at = 'square', doing = 'rest' }, { from = 18, at = 'tavern', doing = 'drink' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'tie', name = '老铁', code = 'people/tie', home = 'h2', work = 'smithy', money = 2, nature = { temper = .9, proud = .9 } }
life.habit('tie', { { from = 7, at = 'work', doing = 'work' }, { from = 18, at = 'tavern', doing = 'drink' }, { from = 22, at = 'home', doing = 'sleep' } })
life.person{ id = 'boy', name = '阿海', code = 'people/boy', home = 'h3', nature = { social = .5 } }
life.habit('boy', { { from = 7, at = 'smithy', doing = 'rest' }, { from = 18, at = 'tavern', doing = 'drink' }, { from = 22, at = 'home', doing = 'sleep' } })
life.owes('tie', 'zhou', 28, '面包账')
life.bond('zhou', 'tie', .4, '老邻居')
life.bond('boy', 'zhou', .4, '常见')
life.bond('boy', 'tie', .4, '常见')
life.plan('zhou', { kind = 'collect', who = 'tie', why = '面包账' })
";

        const double Morning = 4 * LifeWorld.Hour;

        /// <summary>Answers by a script (the same question, the same answer); held at the first question of one kind until let go.</summary>
        sealed class GateMind : IMindModel
        {
            public string HoldKind = "";
            public readonly SemaphoreSlim Held = new SemaphoreSlim(0), Go = new SemaphoreSlim(0);
            int _held;
            public string Name => "script";

            public async Task<MindReply> AskAsync(MindAsk ask, CancellationToken cancel)
            {
                if (ask.Kind == HoldKind && Interlocked.Exchange(ref _held, 1) == 0)
                {
                    Held.Release();
                    await Go.WaitAsync(cancel).ConfigureAwait(false);
                }
                return new MindReply { Text = Answer(ask), Model = Name };
            }

            static string Answer(MindAsk ask) => ask.Kind switch
            {
                "talk" => ask.Who == "zhou" ? "{\"think\":\"他又想赖\",\"say\":\"老铁，那笔面包账。\",\"anger\":0.4,\"act\":{\"kind\":\"none\"},\"end\":false}"
                    : "{\"think\":\"\",\"say\":\"过三天给你。\",\"anger\":0.2,\"act\":{\"kind\":\"promise\",\"amount\":0,\"days\":3},\"end\":true}",
                "voice" => "{\"answers\":[\"嗯\"]}",
                "night" => ask.Who == "zhou"
                    ? "{\"self\":\"等老铁还钱\",\"concerns\":[\"面包账\"],\"views\":[{\"who\":\"tie\",\"toward\":\"cooler\",\"words\":\"欠钱拖着\"}]," +
                      "\"day\":[{\"from\":8,\"at\":\"smithy\",\"doing\":\"rest\",\"why\":\"去铁匠铺等他\"},{\"from\":12,\"at\":\"square\",\"doing\":\"rest\",\"why\":\"\"}]}"
                    : "{\"self\":\"照常\",\"concerns\":[],\"views\":[],\"day\":[]}",
                _ => "{\"think\":\"\",\"act\":{\"act\":\"none\"}}",
            };
        }

        static LifeTown MakeTown()
        {
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            return town;
        }

        sealed class Both
        {
            public LifeWorld World;
            public MindTown Minds;
        }

        static string Write(Both b)
        {
            var w = new StringWriter();
            b.World.SaveState(w);
            w.Write("\n--- minds ---\n");
            b.Minds.SaveState(w);
            return w.ToString();
        }

        static Both Read(LifeTown town, string text, IMindModel model)
        {
            int cut = text.IndexOf("\n--- minds ---\n", StringComparison.Ordinal);
            var world = LifeWorld.LoadState(town, new StringReader(text.Substring(0, cut)));
            return new Both { World = world, Minds = MindTown.LoadState(world, new StringReader(text.Substring(cut + 15)), model) };
        }

        static string Lived(LifeWorld w, int from = 0) => string.Join("\n", w.Events.Skip(from).Select(e => $"{e.Time:R} {e.Kind} {e.Person} {e.Other} {e.Place} {e.Doing} {e.Why}"
            + (e.Talk != null ? " | " + string.Join("/", e.Talk.Lines.Select(l => l.Who + ":" + l.Text)) : "")));

        static Both Begin(LifeTown town, IMindModel model)
        {
            var world = new LifeWorld(town, 1, Morning);
            var minds = new MindTown(world, model);
            minds.VoicesAsync().GetAwaiter().GetResult();
            return new Both { World = world, Minds = minds };
        }

        [Test]
        public void ReadBackAnywhereTheMindsLiveOnTheSame()
        {
            var town = MakeTown();
            var a = Begin(town, new GateMind());
            double end = 3 * LifeWorld.Day + 2 * LifeWorld.Hour;
            int moments = 0, compared = 0;
            for (double t = 6 * LifeWorld.Hour; t < end; t += 3.7 * LifeWorld.Hour)
            {
                a.Minds.LiveAsync(t).GetAwaiter().GetResult();
                string text = Write(a);
                var b = Read(town, text, new GateMind());
                Assert.That(Write(b), Is.EqualTo(text), $"read back at {t / LifeWorld.Hour:0.0} h");
                double next = Math.Min(end, t + 3.7 * LifeWorld.Hour);
                int from = a.World.Events.Count, kept = b.World.Events.Count;
                a.Minds.LiveAsync(next).GetAwaiter().GetResult();
                b.Minds.LiveAsync(next).GetAwaiter().GetResult();
                Assert.That(Lived(b.World, kept), Is.EqualTo(Lived(a.World, from)), $"what happened after {t / LifeWorld.Hour:0.0} h");
                Assert.That(Write(b), Is.EqualTo(Write(a)), $"read back at {t / LifeWorld.Hour:0.0} h and lived to {next / LifeWorld.Hour:0.0} h");
                ++moments;
                compared += a.World.Events.Count - from;
            }
            Assert.That(a.World.Talks.Any(x => x.Kind == "collect" && x.Lines.Count > 0), Is.True, "the baker asked for his money, in words");
            Assert.That(a.Minds.Minds["zhou"].Days.Any(d => !d.Quiet), Is.True, "he planned a day");
            TestContext.Out.WriteLine($"{moments} moments, {compared} things happened after them the same");
        }

        // Lives one town to `until` with the model holding its first answer of one kind: written while it waits, read back and lived to
        // the same end, the two the same.
        static void HeldAt(string kind)
        {
            var town = MakeTown();
            double until = LifeWorld.Day + 23 * LifeWorld.Hour;
            var plain = Begin(town, new GateMind());
            plain.Minds.LiveAsync(until).GetAwaiter().GetResult();

            var gate = new GateMind { HoldKind = kind };
            var a = Begin(town, gate);
            var living = Task.Run(() => a.Minds.LiveAsync(until));
            Assert.That(gate.Held.Wait(TimeSpan.FromSeconds(30)), Is.True, "the model was asked a " + kind);
            // The world stands while the answer is awaited: written as it stands.
            string text = Write(a);
            TestContext.Out.WriteLine($"written waiting for a {kind} at {a.World.Now / LifeWorld.Hour:0.00} h (a talk waiting: {a.World.Pending != null})");
            gate.Go.Release();
            living.GetAwaiter().GetResult();
            var b = Read(town, text, new GateMind());
            b.Minds.LiveAsync(until).GetAwaiter().GetResult();
            Assert.That(Write(a), Is.EqualTo(Write(plain)), "held and let go, the same as never held");
            Assert.That(Write(b), Is.EqualTo(Write(a)), "read back while it waited, and lived on");
        }

        [Test]
        public void ReadBackWhileTheNightsThinkingWaitsItIsThoughtThen() => HeldAt("night");

        [Test]
        public void ReadBackWhileATalkWaitsTheTalkGoesOn() => HeldAt("talk");
    }
}
