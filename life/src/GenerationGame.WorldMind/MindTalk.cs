using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GenerationGame.Text;
using GenerationGame.WorldLife;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldMind
{
    /// <summary>One turn of a talk as read: what they think (kept, not said), what they say, what they do, whether they are done.</summary>
    public sealed class TalkTurn
    {
        public string Think = "", Say = "", Act = "none", What = "";
        /// <summary>tell: of whom, and whether it is so as far as they know (LifeTalkAct).</summary>
        public string Of = "";
        public bool True = true;
        public double Amount, Days;
        /// <summary>How angry they are saying it, 0 to 1 (whether it makes a row is the world's: LifeWorld.Flared).</summary>
        public double Anger;
        public bool End;
    }

    /// <summary>
    /// A talk said by the two minds (Docs/SocialSim_Architecture_20261204.md 5): each turn is asked of the one whose turn it is, with
    /// who they are, what this talk is to them, who is by, and the talk so far; they answer what they think, what they say, how angry they
    /// are saying it, and what they do (pay, promise, accept, refuse, leave). Whether the anger makes a row is the world's (LifeWorld.Flared,
    /// after every line); the world takes the acts when the talk is over.
    /// </summary>
    public static class MindTalk
    {
        public static readonly IReadOnlyList<string> Acts = new[] { "none", "pay", "give", "credit", "promise", "accept", "refuse", "leave", "propose", "quit", "dismiss", "tell" };

        public static string System(LifeWorld world) =>
            Tongue.S("这是一个社会模拟。镇上每个人各由一个人来写；现在镇上两个人正当面说话，你写的是其中一个人这一句：他心里怎么想，嘴上说什么，手上做什么。只写这一个人，另一个人怎么回不归你写。\n") +
                Tongue.S("规矩：\n") +
                Tongue.S("- 他身上有多少钱、欠谁的、谁欠他的，以给你的为准，不改不添。他付不出没有的钱。\n") +
                Tongue.S("- 镇上的人只有名单里这些，不添人；没给你的往事不编：没写欠的就是不欠，没写丢了的就是没丢，写了没拿到的就是没拿到。他心里的盘算、感受、猜疑可以写。\n") +
                Tongue.S("- 照他的性子、想要的、绝不做的来写。他会记仇、会算计、会怕丢脸、会嘴硬、会撒谎，也会心软；不用替他讲道理，不用让事情圆满，也不用一次说完。\n") +
                Tongue.S("- 答不答应照他的处境和性子来：自己手头紧的、被对方欠着的、看不上对方的、觉得不划算的，回绝是常事；他没有义务让对方满意。\n") +
                Tongue.S("- 这是他和对面那个人两个人之间的话：他对着对面那人说，不转去跟旁边的人搭话、找人、问别的人在不在。旁边有人的时候，他知道有人在听。\n") +
                Tongue.S("- 说的是口语，一两句，不写动作和旁白。\n\n") +
                $"{MindAsks.TownText(world)}\n" +
                Tongue.S("他能做的（act）：none 只是说话；pay 当场给对方钱（amount 文）；give 当场把自己手上的货给对方（what 写货名，amount 几个），credit 同样给货但记账，对方几天内（days 天）照价还钱；promise 答应几天内（days 天）办到，答应给钱、还钱的写上多少（amount 文），世界会记下这笔，到日子对方会来要；是还已经欠着的账，what 写“还账”，不另加一笔；accept 答应、接受（对方的要求、赔不是、说和、提的事）；refuse 回绝；leave 掉头走开；propose 提一件要两边说定的事，what 写哪件：marry 提亲（要跟对方成一家）、hire 雇对方在自己干活的地方干活（amount 一天几文）、apprentice 收对方做徒弟、graduate 让自己的徒弟出师、handover 把自己的铺子交给对方，对方在这场话里 accept 才算数；quit 不在对方那儿干了；dismiss 辞了对方（他在自己手下干活或学手艺的）；tell 这句话说的是另一个人的事（of 写那个人的 id；what 写 loss 是说对方丢了、坏了的东西是 of 干的，bad 是说 of 别的坏话，good 是说 of 的好话，都不是就空；true 是据他自己知道，这话真不真），或者说的是自己要用钱的缘由（what 写 need，of 空，true 写这缘由真不真）。往后长做的事（给谁干活、拿活抵账、收徒、亲事、交铺子）光嘴上说好不算数，要一方 propose、另一方 accept，世界才记下；谁提都行，谁是东家世界照谁有铺子、工地定。\n") +
                Tongue.S("anger 是他说这句时心里的火气：0 心平气和，0.3 不痛快，0.6 动了真气，0.9 以上气得发抖。照他此刻真有的火写，憋着没说出口的火也算；不用替他压下去，也不用往大里写。会不会吵起来，看两个人的火、各人的脾气和旁边的情形，由世界来定。\n") +
                Tongue.S("回一个 JSON，不要别的字：\n") +
                Tongue.S("{\"think\":\"他心里想的，一两句，不说出来\",\"say\":\"他说出口的话\",\"anger\":0.2,\"act\":{\"kind\":\"none\",\"what\":\"\",\"amount\":0,\"days\":0,\"of\":\"\",\"true\":true},\"end\":false}\n") +
                Tongue.S("end 是他觉得这场话到这儿就完了：该说的说了、对方已经答应或回绝了，就 end；不要把前面说过的意思换个说法再说一遍。");

        /// <summary>What this talk is, as the one speaking sees it.</summary>
        static string Situation(LifeWorld world, LifeTalkAsk t, string me)
        {
            bool began = me == t.A;
            string other = world.Name(began ? t.B : t.A);
            string owed = t.Owed.ToString("0", CultureInfo.InvariantCulture);
            switch (t.Kind)
            {
                case "collect":
                    return began ? Tongue.F($"他来找{other}，讨{other}欠他的 {owed} 文。") : Tongue.F($"{other}来找他，讨他欠{other}的 {owed} 文。");
                case "apologise":
                    return began ? Tongue.F($"他来找{other}赔不是。") : Tongue.F($"{other}来找他，像是来赔不是的。");
                case "makeup":
                    return began ? Tongue.F($"他来找{other}，替{world.Name(t.Other)}说和{(t.Owed > 0 ? Tongue.F($"（{world.Name(t.Other)}欠{other} {owed} 文）。") : Tongue.S("。"))}")
                        : Tongue.F($"{other}来找他，替{world.Name(t.Other)}说和。");
                case "confront":
                    return began ? Tongue.F($"他来找{other}算账：{world.WhyItWas(t.A, t.B, t.About)}。") : Tongue.F($"{other}找上门来，脸色不好。");
                default:
                    return began ? Tongue.F($"他来找{other}，想谈的是：{t.About}。") : Tongue.F($"{other}来找他，说有话要说。");
            }
        }

        /// <summary>How a line was said, as the other sees it (from the anger the speaker gave it).</summary>
        static string Showed(double anger) => anger >= .85 ? Tongue.S("（气急了）") : anger >= .5 ? Tongue.S("（动了气）") : "";

        public static MindAsk Ask(MindTown town, Mind mind, LifeTalkAsk t, IReadOnlyList<(string Who, string Say, double Anger)> said, bool row = false)
        {
            var world = town.World;
            var f = town.Facts(mind, LifeWorld.DayOf(world.Now) + 1);
            var text = new StringBuilder();
            MindAsks.PersonText(text, world, mind, f);
            var recent = mind.Memories.Where(m => m.With.Contains(t.A) && m.With.Contains(t.B) || m.With.Contains(mind.Id == t.A ? t.B : t.A))
                .OrderByDescending(m => m.Time).Take(5).OrderBy(m => m.Time).ToList();
            if (recent.Count > 0)
            {
                text.Append(Tongue.S("他记得和这人有关的：\n"));
                foreach (var m in recent)
                    text.Append(Tongue.F($"- {MindAsks.Ago(m.Time, t.Time)}：{m.Text}\n"));
            }
            text.Append(Tongue.F($"\n现在是第 {LifeWorld.DayOf(t.Time) + 1} 天 {LifeLog.Clock(t.Time)}，在{world.PlaceName(t.Place)}"));
            if (t.Saw.Count > 0)
                text.Append(Tongue.F($"，旁边有 {string.Join(Tongue.S("、"), t.Saw.Take(6).Select(world.Name))}{(t.Saw.Count > 6 ? Tongue.F($" 等 {t.Saw.Count} 人") : "")}"));
            else
                text.Append(Tongue.S("，旁边没别人"));
            text.Append(Tongue.S("。\n"))
                .Append($"{Situation(world, t, mind.Id)}\n");
            string toward = mind.Id == t.A ? t.B : t.A;
            MindAsks.With(text, world, mind.Id, toward);
            if (world.Tipsy(mind.Id))
                text.Append(Tongue.S("他已经喝了几杯，酒劲上来了。\n"));
            // The one pressed, in front of people: how it sits with him (the world's reading of who he is).
            bool pressed = mind.Id == t.B && (t.Kind == "collect" || t.Kind == "confront");
            if (pressed && t.Saw.Count >= 2)
            {
                var me = world.Town.Person(mind.Id);
                text.Append(Tongue.F($"这是当着 {t.Saw.Count} 个人的面{(me.Trait("proud") >= .6 ? Tongue.S("，他最要面子，脸上挂不住") : me.Trait("proud") <= .35 ? Tongue.S("，他倒不大在乎脸面") : Tongue.S("，他脸上有点挂不住"))}。\n"));
            }
            double sore = world.SoreDays(mind.Id, toward);
            if (sore > 0)
                text.Append(Tongue.F($"他对{world.Name(toward)}的气还没消（{world.WhyItWas(mind.Id, toward, world.StateOf(mind.Id).Sore[toward].Why)}，还得 {(sore < 1 ? Tongue.S("大半天") : Tongue.F($"{Math.Round(sore).ToString("0", CultureInfo.InvariantCulture)} 天"))}才消得了）。\n"));
            if (said.Count > 0)
            {
                text.Append(Tongue.S("说到这儿了：\n"));
                foreach (var (who, say, anger) in said)
                    text.Append(Tongue.F($"{world.Name(who)}{Showed(anger)}：{(say.Length > 0 ? say : Tongue.S("（没说话）"))}\n"));
            }
            if (row)
                text.Append(Tongue.S("两人已经吵起来了，这是他最后一句。\n"));
            // Who the words are for: the other one, standing right there (not whoever else is by).
            string other = world.Name(mind.Id == t.A ? t.B : t.A);
            text.Append(Tongue.F($"{other}就在他跟前，两人当面说话；他这句是对{other}说的，不是对旁边的人。"));
            text.Append(Tongue.F($"轮到{world.Name(mind.Id)}{(said.Count == 0 ? Tongue.S("开口。") : Tongue.S("说。"))}"));
            return new MindAsk { Kind = "talk", Who = mind.Id, Day = LifeWorld.DayOf(t.Time), System = System(world), User = text.ToString(), Facts = f, Talk = t, Turn = said.Count, MaxTokens = 4000 };
        }

        public static TalkTurn Read(string text)
        {
            var o = MindAnswers.Object(text);
            if (o == null)
                return null;
            var turn = new TalkTurn
            {
                Think = MindAnswers.Words(o["think"]), Say = MindAnswers.Words(o["say"]), End = o["end"]?.Type == JTokenType.Boolean && (bool)o["end"],
                Anger = Math.Max(0, Math.Min(1, MindAnswers.Number(o["anger"], 0))),
            };
            string kind = o["act"] is JObject act ? MindAnswers.Words(act["kind"]).ToLowerInvariant()
                : o["act"]?.Type == JTokenType.String ? MindAnswers.Words(o["act"]).ToLowerInvariant() : "none";
            if (o["act"] is JObject a)
            {
                turn.Amount = MindAnswers.Number(a["amount"], 0);
                turn.What = MindAnswers.Words(a["what"]).ToLowerInvariant();
                turn.Days = MindAnswers.Number(a["days"], 0);
                turn.Of = MindAnswers.Words(a["of"]);
                turn.True = !(a["true"]?.Type == JTokenType.Boolean) || (bool)a["true"];
            }
            // An old answer that flares up: as angry as can be (the row is still the world's to say).
            if (kind == "flare")
                turn.Anger = 1;
            turn.Act = Acts.Contains(kind) ? kind : "none";
            return turn;
        }
    }

    public sealed partial class MindTown
    {
        /// <summary>The longest a talk goes on, in lines (both together).</summary>
        public int TalkLines = 8;

        /// <summary>
        /// The pending talk, said: turn about, from the one who began, until one of them is done, walks off, or the lines run out (and,
        /// after a row, one line more for the other). After each line the world says whether the anger in it made a row, or whether it has
        /// gone round in circles, heated, and ends there on bad terms. What each thought goes into their own mind only.
        /// </summary>
        public async Task<LifeTalkSaid> TalkAsync(LifeTalkAsk t, CancellationToken cancel = default)
        {
            var said = new LifeTalkSaid();
            var lines = new List<(string Who, string Say, double Anger)>();
            var heat = new List<(string Who, double Anger)>();
            var round = new List<(string Who, double Anger, bool Deal)>();
            var thoughts = new Dictionary<string, List<string>>();
            string speaker = t.A;
            bool flared = false;
            for (int turn = 0; turn < TalkLines; ++turn)
            {
                var ask = MindTalk.Ask(this, Minds[speaker], t, lines, flared);
                var (_, thought) = (await AskAllAsync(new List<MindAsk> { ask }, cancel).ConfigureAwait(false))[0];
                var read = thought.Error.Length == 0 ? MindTalk.Read(thought.Answer) : null;
                if (read == null)
                {
                    // No answer: they say nothing more, and it ends there.
                    TalkFailed++;
                    break;
                }
                lines.Add((speaker, read.Say, read.Anger));
                heat.Add((speaker, read.Anger));
                bool row = !flared && World.Flared(t, heat);
                round.Add((speaker, read.Anger, read.Act == "accept" || read.Act == "promise" || read.Act == "pay" || read.Act == "give" || read.Act == "credit"));
                // Round and round, heated, getting nowhere: the world ends it there, on bad terms.
                bool parted = !row && !flared && World.Soured(t, round);
                if (read.Say.Length > 0)
                    said.Lines.Add(new LifeLine { Who = speaker, Text = read.Say, Motion = row || read.Anger >= .5 ? "talk.angry" : "talk" });
                if (read.Think.Length > 0)
                {
                    if (!thoughts.TryGetValue(speaker, out var mine))
                        thoughts[speaker] = mine = new List<string>();
                    mine.Add(read.Think);
                }
                if (read.Act != "none")
                    said.Acts.Add(new LifeTalkAct { Who = speaker, Kind = read.Act, What = read.What, Amount = read.Amount, Days = read.Days, Of = read.Of, True = read.True, Text = read.Act == "tell" ? read.Say : "" });
                if (row)
                    said.Acts.Add(new LifeTalkAct { Who = speaker, Kind = "flare" });
                if (parted)
                {
                    said.Acts.Add(new LifeTalkAct { Who = speaker, Kind = "sour" });
                    break;
                }
                if (read.Act == "leave" || flared)
                    break;
                flared |= row;
                if (read.End && turn > 0)
                    break;
                speaker = speaker == t.A ? t.B : t.A;
            }
            _talkThoughts = thoughts;
            return said;
        }

        /// <summary>Talks that ended because an answer could not be had.</summary>
        public int TalkFailed;

        /// <summary>Rulings that could not be had (the deed is then not done, "没判下来").</summary>
        public int RefereeFailed;

        /// <summary>Every reaction asked, in the order of the world: when, who, to what, what they thought and did.</summary>
        public readonly List<(double Time, string Who, string What, string Think, LifeReaction Act)> Reacted = new List<(double, string, string, string, LifeReaction)>();

        /// <summary>The first reaction waiting: asked of the mind (M3 step two), its thought kept, what it does handed to the world.</summary>
        async Task ReactAsync(LifeReactAsk react, CancellationToken cancel)
        {
            if (!Minds.TryGetValue(react.Who, out var mind) || World.StateOf(react.Who) == null)
            {
                World.FinishReaction(null);
                return;
            }
            var ask = react.Crux.Length > 0 ? MindAsks.Crux(World, mind, Facts(mind, LifeWorld.DayOf(World.Now) + 1), react) : MindAsks.React(World, mind, Facts(mind, LifeWorld.DayOf(World.Now) + 1), react);
            var (_, thought) = (await AskAllAsync(new List<MindAsk> { ask }, cancel).ConfigureAwait(false))[0];
            var (think, act) = thought.Error.Length == 0 ? MindAnswers.Reaction(thought.Answer) : ("", null);
            if (act != null)
                act.Think = think;
            Reacted.Add((react.Time, react.Who, react.What, think, act ?? new LifeReaction()));
            World.FinishReaction(act);
            // (What they settled on then is kept as that: settled on, not done.)
            string means = act != null ? World.MeansTo(react.Who, think) : "";
            if (think.Length > 0)
                mind.Remember(new MindMemory { Time = react.Time, Kind = "thought", Text = means.Length > 0 ? Tongue.F($"{react.What}（他心里想：{think}；当时定了要做、还没做：{means}）") : Tongue.F($"{react.What}（他心里想：{think}）"), Place = World.PlaceName(react.Place),
                    With = react.Other.Length > 0 ? new List<string> { react.Who, react.Other } : new List<string> { react.Who }, Weight = .6 });
        }

        /// <summary>The pending deed, ruled on by the referee and done by the world as far as it can (M3, 4.3).</summary>
        async Task RuleAsync(LifeDeedAsk deed, CancellationToken cancel)
        {
            var f = Minds.TryGetValue(deed.Who, out var mind) && World.StateOf(deed.Who) != null ? Facts(mind, LifeWorld.DayOf(World.Now) + 1)
                : new MindFacts { Id = deed.Who, Name = World.Name(deed.Who) };
            var ask = MindAsks.Referee(World, deed, f);
            var (_, thought) = (await AskAllAsync(new List<MindAsk> { ask }, cancel).ConfigureAwait(false))[0];
            var ruling = thought.Error.Length == 0 ? MindAnswers.Ruling(thought.Answer) : null;
            if (ruling == null)
            {
                RefereeFailed++;
                ruling = new LifeRuling { Ok = false, Why = Tongue.S("没判下来") };
            }
            World.FinishDeed(ruling);
        }

        /// <summary>Ideas the referee gave no word on (the idea is then let go).</summary>
        public int InventFailed;

        /// <summary>
        /// The ideas waiting (Docs/CraftAndInvention_Plan_20261222.md 7.3): the referee is asked about all of them at once, the world
        /// takes its word on each in turn; whoever had one that cannot be remembers why.
        /// </summary>
        async Task IdeasAsync(CancellationToken cancel)
        {
            var asks = World.Ideas.Select(idea => MindAsks.Invent(World, idea, Minds.TryGetValue(idea.Who, out var mind) && World.StateOf(idea.Who) != null
                ? Facts(mind, LifeWorld.DayOf(World.Now) + 1) : new MindFacts { Id = idea.Who, Name = World.Name(idea.Who) })).ToList();
            foreach (var (ask, thought) in await AskAllAsync(asks, cancel).ConfigureAwait(false))
            {
                var said = thought.Error.Length == 0 ? MindAnswers.Recipe(thought.Answer) : null;
                if (said == null)
                    InventFailed++;
                string what = World.PendingIdea.What;
                var made = World.FinishIdea(said);
                Ideas.Add((World.Now, ask.Who, what, made?.What ?? "", World.LastIdea.Why));
                if (Minds.TryGetValue(ask.Who, out var mind))
                    mind.Remember(new MindMemory { Time = World.Now, Kind = "thought", Text = made != null ? Tongue.F($"打定主意琢磨{made.What}") : Tongue.F($"想{what}，想来想去做不成：{World.LastIdea.Why}"), Weight = .6, With = new List<string> { ask.Who } });
            }
        }

        /// <summary>Every idea the referee spoke on: when, whose, what, what they set about working out ("" it cannot be: why).</summary>
        public readonly List<(double Time, string Who, string What, string Making, string Why)> Ideas = new List<(double, string, string, string, string)>();

        // What came of what they were working out, into the minds of those who were.
        void Tried()
        {
            foreach (var (who, what, done, how) in World.LastTries)
                if (Minds.TryGetValue(who, out var mind))
                    mind.Remember(new MindMemory { Time = World.Now, Kind = "thought", Text = done ? how : Tongue.F($"琢磨{what}：{how}"), Weight = done ? .9 : .6, With = new List<string> { who } });
            World.LastTries.Clear();
        }

        Dictionary<string, List<string>> _talkThoughts;

        /// <summary>A talk the world finished: into the minds of the two (its words, how it went, what each thought) and of those who heard it.</summary>
        void Spoken(LifeTalk talk)
        {
            string quotes = string.Join(" ", talk.Lines.Take(8).Select(l => Tongue.F($"{World.Name(l.Who)}：「{l.Text}」")));
            string text = LifeLog.Describe(talk, World) + (quotes.Length > 0 ? Tongue.F($"。{quotes}") : "");
            var with = new List<string> { talk.A, talk.B };
            foreach (var id in with)
                if (Minds.TryGetValue(id, out var mind))
                {
                    string own = _talkThoughts != null && _talkThoughts.TryGetValue(id, out var mine) ? Tongue.F($"（他心里想：{string.Join(" ", mine)}）") : "";
                    mind.Remember(new MindMemory { Time = talk.Time, Kind = "talk", Text = text + own, Place = World.PlaceName(talk.Place), With = with, Weight = .85 });
                }
            foreach (var id in talk.Saw)
                if (Minds.TryGetValue(id, out var mind))
                    mind.Remember(new MindMemory { Time = talk.Time, Kind = "saw", Text = Tongue.F($"在旁边听见{text}"), Place = World.PlaceName(talk.Place), With = with, Weight = .35 + .4 * Cares(id, with) });
            _talkThoughts = null;
        }

        /// <summary>Lives the world up to `to`, the minds saying every talk handed to them on the way.</summary>
        async Task AdvanceAsync(double to, CancellationToken cancel)
        {
            // What waits for them first (a world read back may be waiting already), then the world on until something waits again.
            while (true)
            {
                if (World.PendingIdea != null)
                    await IdeasAsync(cancel).ConfigureAwait(false);
                else if (World.PendingReaction is LifeReactAsk react)
                    await ReactAsync(react, cancel).ConfigureAwait(false);
                else if (World.PendingDeed is LifeDeedAsk deed)
                    await RuleAsync(deed, cancel).ConfigureAwait(false);
                else if (World.Pending is LifeTalkAsk pending)
                {
                    var said = await TalkAsync(pending, cancel).ConfigureAwait(false);
                    Spoken(World.Finish(said));
                }
                else
                {
                    World.Advance(to);
                    if (!World.Waiting)
                        return;
                }
            }
        }
    }
}
