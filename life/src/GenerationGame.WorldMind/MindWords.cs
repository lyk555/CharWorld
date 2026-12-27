using System;
using System.Collections.Generic;
using System.Diagnostics;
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
    /// <summary>
    /// The words of the talks the world settles by its own rules: greetings, chats, things bought and sold, a loan asked for, a knock at a door. (Those of LifeWorld.SpokenKinds
    /// are said line by line by the two minds, once people think for themselves: MindTalk.) How it goes is settled when it begins; a model is asked, once for the whole of
    /// it, what the two say, told who they are, how they stand with each other, where they are and what comes of it. The world does not wait: the words are there a few
    /// seconds after two people have stopped to talk, or before, where a lead world (MindAhead) came to the same talk earlier and asked for them. Nothing is said when no
    /// answer comes; only to the player, who has to know how it went, the program's own lines are said then (LifeLines).
    /// </summary>
    public sealed class MindWords : IDisposable
    {
        sealed class Words
        {
            public string Key, A, B, Turns;
            public MindAsk Ask;
            public double Time;
            /// <summary>Somebody stands there and waits for them: before what a lead asks ahead.</summary>
            public bool Now;
            /// <summary>What they said (null: not known yet; none: no answer came).</summary>
            public volatile List<(string Who, string Text)> Said;
        }

        /// <summary>How many are asked for at once, and how many talks are remembered (a lead and the world behind it come to the same ones).</summary>
        const int Parallel = 6, Kept = 4000;

        readonly IMindModel _model;
        readonly MindLog _log;
        readonly CancellationTokenSource _stop = new CancellationTokenSource();
        readonly object _lock = new object();
        readonly Dictionary<string, Words> _all = new Dictionary<string, Words>(StringComparer.Ordinal);
        readonly List<Words> _queue = new List<Words>();
        readonly Dictionary<string, List<string>> _lately = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        int _running;
        // The shown world's, on its thread.
        readonly List<(LifeWorld World, LifeTalk Talk, Words Words, double Since)> _awaited = new List<(LifeWorld, LifeTalk, Words, double)>();
        readonly Stopwatch _clock = Stopwatch.StartNew();

        public MindWords(IMindModel model, MindLog log)
        {
            _model = model;
            _log = log;
        }

        /// <summary>How many real seconds the player is kept waiting for a word; after that they get the program's own.</summary>
        public double Patience = 15;

        /// <summary>Talks asked about, and those no answer came for.</summary>
        public int Asked, Failed;

        /// <summary>What went wrong the last time ("" nothing yet).</summary>
        public string Problem { get; private set; } = "";

        static string KeyOf(LifeTalk t) => string.Join("|", t.A, t.B, t.Kind, t.Outcome, t.Detail, t.Time.ToString("0", CultureInfo.InvariantCulture), t.Amount.ToString("0", CultureInfo.InvariantCulture));

        /// <summary>This talk is going to be heard, by those who are in it or by the player: its words are asked for. From the thread of the world it is of.</summary>
        public void Prepare(LifeWorld world, LifeTalk talk, IReadOnlyDictionary<string, Mind> minds) => Of(world, talk, minds, false);

        Words Of(LifeWorld world, LifeTalk talk, IReadOnlyDictionary<string, Mind> minds, bool now)
        {
            string key = KeyOf(talk);
            lock (_lock)
                if (_all.TryGetValue(key, out var there))
                {
                    there.Now |= now;
                    return there;
                }
            var words = new Words { Key = key, A = talk.A, B = talk.B, Time = talk.Time, Now = now };
            (words.Ask, words.Turns) = Ask(world, talk, minds);
            lock (_lock)
            {
                // (Meanwhile the other world, on its thread, may have come to it too.)
                if (_all.TryGetValue(key, out var other))
                {
                    other.Now |= now;
                    return other;
                }
                if (_all.Count >= Kept)
                    foreach (string old in _all.Values.Where(w => w.Said != null).OrderBy(w => w.Time).Take(Kept / 4).Select(w => w.Key).ToList())
                        _all.Remove(old);
                _all[key] = words;
                if (_log.TryFind(words.Ask, out var kept))
                    words.Said = Read(kept.Answer, words) ?? new List<(string, string)>();
                else
                    _queue.Add(words);
            }
            Next();
            return words;
        }

        void Next()
        {
            while (true)
            {
                Words next;
                lock (_lock)
                {
                    if (_running >= Parallel || _queue.Count == 0 || _stop.IsCancellationRequested)
                        return;
                    // (Of those somebody waits for the newest: an old one may be over by now.)
                    next = _queue.Where(w => w.Now).OrderByDescending(w => w.Time).FirstOrDefault() ?? _queue.OrderBy(w => w.Time).First();
                    _queue.Remove(next);
                    ++_running;
                }
                Task.Run(() => AskAsync(next));
            }
        }

        async Task AskAsync(Words words)
        {
            List<(string, string)> said = null;
            try
            {
                var reply = await _model.AskAsync(words.Ask, _stop.Token).ConfigureAwait(false);
                Interlocked.Increment(ref Asked);
                said = reply.Error.Length == 0 ? Read(reply.Text, words) : null;
                if (said != null)
                    _log.Add(words.Ask, reply);
                else
                    Problem = reply.Error.Length > 0 ? reply.Error : "the words of a talk could not be read";
            }
            catch (Exception e)
            {
                Problem = e.Message;
            }
            if (said == null)
                Interlocked.Increment(ref Failed);
            lock (_lock)
            {
                foreach (var (who, text) in said ?? new List<(string, string)>())
                {
                    if (!_lately.TryGetValue(who, out var lines))
                        _lately[who] = lines = new List<string>();
                    lines.Add(text);
                    if (lines.Count > 4)
                        lines.RemoveAt(0);
                }
                --_running;
            }
            words.Said = said ?? new List<(string, string)>();
            Next();
        }

        /// <summary>The world that is shown has come to this talk: its words, now or as soon as they are there (Pump gives them to it).</summary>
        public void Take(LifeWorld world, LifeTalk talk, IReadOnlyDictionary<string, Mind> minds) => _awaited.Add((world, talk, Of(world, talk, minds, true), _clock.Elapsed.TotalSeconds));

        /// <summary>On the shown world's thread, again and again: the talks whose words have come get them; told: each of these.</summary>
        public void Pump(Action<LifeTalk> told)
        {
            for (int i = 0; i < _awaited.Count; ++i)
            {
                var (world, talk, words, since) = _awaited[i];
                bool mine = talk.A == LifeWorld.PlayerId || talk.B == LifeWorld.PlayerId;
                var said = words.Said;
                if (said == null && !(mine && _clock.Elapsed.TotalSeconds - since > Patience))
                    continue;
                _awaited.RemoveAt(i--);
                if (said?.Count > 0)
                    world.Word(talk, said);
                else if (mine)
                {
                    LifeLines.Write(talk, world);
                    world.Word(talk, talk.Lines.Select(l => (l.Who, l.Text)).ToList());
                }
                // (Who plays is told either way: they were waiting.)
                if (mine || talk.Lines.Count > 0)
                    told(talk);
            }
        }

        /// <summary>Nobody is asked any more; what the player still waits for is said in the program's own lines.</summary>
        public void Stop(Action<LifeTalk> told)
        {
            _stop.Cancel();
            foreach (var (_, _, words, _) in _awaited)
                words.Said ??= new List<(string, string)>();
            Pump(told);
        }

        public void Dispose() => _stop.Cancel();

        // ── the question ──

        /// <summary>What everybody's words are asked with: the same for the whole town.</summary>
        public static string System(LifeWorld world)
        {
            var town = world.Town;
            var people = town.People.Where(p => world.StateOf(p.Id) != null).Take(120).Select(p => town.Place(p.Work) is LifePlace work ? Tongue.F($"{p.Name}（{work.Name}）", "work") : p.Name).ToList();
            return Tongue.S("这是一个社会模拟。镇上两个人碰到了一块儿，这一回是怎么一回事已经定了；你把他们当面说的话写出来。\n") +
                Tongue.S("规矩：\n") +
                Tongue.S("- 只写说出口的话：口语，一句一二十个字，几个字也行。不写动作、神态、旁白。\n") +
                Tongue.S("- 怎么一回事、成没成、多少钱、什么货，照给你的来，不改不添。没答应的事不答应；没给你的新闻不说。\n") +
                Tongue.S("- 镇上的人只有名单里这些，不添人；没给你的往事不编。\n") +
                Tongue.S("- 照各人的年纪、行当、性子、此刻的心情，和两人的交情来说，各有各的口气：熟人不客套，生人客气些，不对付的话里带刺，孩子说孩子话。\n") +
                Tongue.S("- 说得具体：手上正干的活、眼前的地方、天气、时辰、家里的人、两人之间的事，都能顺口带一句。不说放在谁嘴里都行的套话；他这几天说过的话，不再说一遍。\n") +
                Tongue.F($"- {LifeWorld.PlayerName}是外头来的那个人。他的话写得平常、简短，不替他编来历，也不替他答应什么。\n\n") +
                (town.About.Length > 0 ? Tongue.F($"这座镇子：{town.About}\n") : "") +
                Tongue.F($"镇上的人：{string.Join(Tongue.S("、"), people)}\n\n") +
                Tongue.S("回一个 JSON，不要别的字：\n") +
                Tongue.S("{\"lines\":[{\"who\":\"a\",\"say\":\"他说出口的话\"},{\"who\":\"b\",\"say\":\"另一个说的话\"}]}");
        }

        (MindAsk Ask, string Turns) Ask(LifeWorld world, LifeTalk talk, IReadOnlyDictionary<string, Mind> minds)
        {
            var text = new StringBuilder();
            string weather = world.HasWeather ? world.WeatherAt(talk.Time).Words : "";
            text.Append(Tongue.F($"第 {LifeWorld.DayOf(talk.Time) + 1} 天 {LifeLog.Clock(talk.Time)}，在{world.PlaceName(talk.Place)}{(weather.Length > 0 ? Tongue.F($"，天气：{weather}") : "")}{(talk.Saw.Count > 0 ? Tongue.F($"，旁边还有 {talk.Saw.Count} 个人") : "")}。\n"));
            foreach (var (word, id) in new[] { ("a", talk.A), ("b", talk.B) })
                if (id.Length > 0)
                    Person(text, world, minds, word, id, talk);
            if (talk.A != LifeWorld.PlayerId && talk.B.Length > 0)
                Between(text, world, minds, talk.A, talk.B);
            if (talk.B != LifeWorld.PlayerId && talk.B.Length > 0)
                Between(text, world, minds, talk.B, talk.A);
            var (what, turns) = Situation(world, talk);
            text.Append(Tongue.F($"\n这一回：{what}\n"));
            if (talk.A == LifeWorld.PlayerId && (talk.Kind == "greet" || talk.Kind == "chat") && world.PlayerWorn)
                text.Append(world.PlayerHunger > 1 ? Tongue.S("b 看得出 a 饿坏了，会带到一句。\n") : Tongue.S("b 看得出 a 累坏了，会带到一句。\n"));
            text.Append(turns == "a" ? Tongue.S("只有 a 说话，一句。") : turns == "b" ? Tongue.S("只有 b 说话，一句。") : turns == "ab" ? Tongue.S("a 先说，b 应一句，一人一句。") : Tongue.S("a 先开口，两人轮着说，一共两到四句。"));
            return (new MindAsk { Kind = "words", Who = talk.A == LifeWorld.PlayerId ? talk.B : talk.A, Day = LifeWorld.DayOf(talk.Time), System = System(world), User = text.ToString(), MaxTokens = 2000, Quick = true }, turns);
        }

        void Person(StringBuilder text, LifeWorld world, IReadOnlyDictionary<string, Mind> minds, string word, string id, LifeTalk talk)
        {
            if (id == LifeWorld.PlayerId)
            {
                text.Append(Tongue.F($"{word} 是{world.PlayerAbout().Replace($"（{LifeWorld.PlayerId}）", "").Replace($" ({LifeWorld.PlayerId})", "")}。\n"));
                return;
            }
            var p = world.Town.Person(id);
            var s = world.StateOf(id);
            if (p == null || s == null)
                return;
            var kind = p.Kind.Length > 0 ? world.Town.Kind(p.Kind) : null;
            string lives = world.LivesWords(id, false), about = p.About.Length > 0 ? p.About : p.Who.Length > 0 ? p.Who : kind?.Who ?? "", voice = p.Voice.Length > 0 ? p.Voice : kind?.Voice ?? "";
            string nature = MindAsks.Nature(p), mood = MindAsks.Mood(world, p), cold = MindAsks.Cold(world, p);
            text.Append(Tongue.F($"{word} 是{p.Name}"));
            void Add(string label, string what)
            {
                if (what.Length > 0)
                    text.Append(Tongue.F($"；{label}：{Tongue.Bare(what.Trim())}"));
            }
            Add(Tongue.S("年纪和家里"), lives);
            Add(Tongue.S("是谁"), about);
            Add(Tongue.S("干活的地方"), world.PlaceName(p.Work));
            Add(Tongue.S("说话"), voice);
            Add(Tongue.S("性子"), nature);
            if (minds != null && minds.TryGetValue(id, out var mind))
            {
                Add(Tongue.S("近况"), mind.Self);
                Add(Tongue.S("心里搁着的事"), string.Join(Tongue.S("、"), mind.Concerns.Take(2).Select(Tongue.Bare)));
            }
            Add(Tongue.S("此刻心里"), mood);
            Add(Tongue.S("身上"), cold);
            if (s.Doing.Length > 0 && talk.Kind != "door")
                Add(Tongue.S("正在"), LifeLog.Doing(s.Doing));
            string[] said;
            lock (_lock)
                said = _lately.TryGetValue(id, out var lines) ? lines.ToArray() : Array.Empty<string>();
            if (said.Length > 0)
                Add(Tongue.S("这几天说过"), string.Join(" ", said.Select(l => Tongue.F($"“{l}”"))));
            text.Append(Tongue.S("。\n"));
        }

        static void Between(StringBuilder text, LifeWorld world, IReadOnlyDictionary<string, Mind> minds, string who, string whom)
        {
            var s = world.StateOf(who);
            if (s == null)
                return;
            string why = minds != null && minds.TryGetValue(who, out var mind) && mind.Views.TryGetValue(whom, out var view) ? view : s.Bonds.TryGetValue(whom, out var bond) ? bond.Why : "";
            text.Append(Tongue.F($"{world.Name(who)}对{world.Name(whom)}：{MindAsks.Closeness(s.Close(whom))}{(why.Length > 0 ? Tongue.F($"，{Tongue.Bare(why)}") : "")}。\n"));
        }

        /// <summary>What this talk is and what comes of it, and who speaks: "a", "b", "ab" (one line each), "abab" (some).</summary>
        static (string What, string Turns) Situation(LifeWorld world, LifeTalk x)
        {
            string a = world.Name(x.A), b = world.Name(x.B), n = x.Amount.ToString("0", CultureInfo.InvariantCulture);
            bool player = x.A == LifeWorld.PlayerId;
            string Goods()
            {
                var parts = (x.Detail ?? "").Split(':');
                return parts[0] == "eat" ? Tongue.S("一顿饭") : parts[0] == "drink" ? Tongue.S("一杯喝的") : parts.Length > 1 && world.Goods(parts[1]) is LifeGoods g ? g.Name
                    : world.StateOf(x.A)?.Doing == "drink" ? Tongue.S("一杯喝的") : world.StateOf(x.A)?.Doing == "eat" ? Tongue.S("点吃的") : Tongue.S("点东西");
            }
            switch (x.Kind + "." + x.Outcome)
            {
                case "greet.ok":
                    return (Tongue.F($"{a}碰见{b}，打个招呼。"), x.B == LifeWorld.PlayerId ? "a" : "ab");
                case "greet.met":
                    return (Tongue.F($"{a}和{b}头一回见面，打个招呼，互相认识一下。"), "ab");
                case "greet.cold":
                    return (Tongue.F($"{a}跟{b}打招呼，{b}爱搭不理。"), "ab");
                case "snub.snub":
                    return (Tongue.F($"{a}看见{b}，扭过头去不想理，至多嘟囔半句。"), "a");
                case "chat.ok":
                    if (player)
                        return (Tongue.F($"{a}问{b}镇上近来怎么样，{b}没什么新鲜事可说，随口应了一句。"), "ab");
                    if (world.StateOf(x.A)?.Doing == "look" && world.StateOf(x.B)?.Doing == "look" && world.StateOf(x.A).Heard.LastOrDefault(h => h.News.Kind == "happen") is LifeHeard seen)
                        return (Tongue.F($"{a}和{b}都是来看热闹的，站在一块儿说几句。看的是：{seen.News.Text}"), "abab");
                    return (Tongue.F($"{a}和{b}停下来闲聊几句，没什么要紧事，也没说起别人的新闻。"), "abab");
                case "chat.told":
                {
                    string teller = player ? x.B : x.A, hearer = player ? x.A : x.B;
                    bool own = x.News.Kind != "rumour" && (x.News.A == teller || x.News.B == teller), heard = world.StateOf(teller)?.Heard.LastOrDefault(h => h.News == x.News) is LifeHeard h0 && h0.From.Length > 0;
                    string news = LifeLines.Tell(x.News, world, own ? "" : teller, world.Name(hearer));
                    return ((player ? Tongue.F($"{a}问{b}镇上有什么新鲜事，{b}说起这件事：{news}") : Tongue.F($"{a}跟{b}说起这件事：{news}")) + (own ? Tongue.F($"（是{world.Name(teller)}自己的事）") : heard ? Tongue.S("（听来的）") : ""), player ? "ab" : "abab");
                }
                case "tell.ok":
                    return (Tongue.F($"{a}告诉{b}一件事，{b}头一回听说：{LifeLines.Tell(x.News, world, x.A, b)}"), "ab");
                case "buy.ok":
                    return (Tongue.F($"{a}在{b}这儿买了{Goods()}，{n} 文，当场给了钱。"), "ab");
                case "buy.soldout":
                    return (Tongue.F($"{a}想在{b}这儿买{Goods()}，今天已经卖完了。"), "ab");
                case "credit.ok":
                    return (Tongue.F($"{a}在{b}这儿要了{Goods()}，手头没钱，先赊着，{b}记上了 {n} 文。"), "ab");
                case "credit.refused":
                    return (Tongue.F($"{a}想在{b}这儿赊{Goods()}，前头的账还没还，{b}不肯再赊。"), "abab");
                case "bump.ok":
                    return (Tongue.F($"{a}走路没看路，撞了{b}一下。"), "b");
                case "bump.again":
                    return (Tongue.F($"{a}走路没看路，今天又撞了{b}一下。"), "b");
                case "borrow.ok":
                    return (Tongue.F($"{a}向{b}借钱，{b}借了 {n} 文，七天里还。"), "ab");
                case "tellon.ok":
                    return (Tongue.F($"{a}避开旁人，把看见的事告诉{b}：{x.About}。{b}头一回知道是谁干的。"), "abab");
                case "hush.paid":
                    return (Tongue.F($"{a}看见了{b}做的事（{x.About}），拿这个要钱才肯不说，{b}给了 {n} 文。话都不说破，压着声音。"), "abab");
                case "hush.refused":
                    return (Tongue.F($"{a}看见了{b}做的事（{x.About}），拿这个要钱才肯不说，{b}不给。"), "abab");
                case "accuse.denied":
                    return (Tongue.F($"{a}疑心是{b}干的，当面问；其实真是{b}干的（{x.About}），{b}一口否认。"), "abab");
                case "accuse.blamed":
                    return (Tongue.F($"{a}疑心是{b}干的，当面问；其实真是{b}干的（{x.About}），{b}不认，推说是{world.Name(x.Detail)}。"), "abab");
                case "accuse.wronged":
                    return (Tongue.F($"{a}丢了东西，疑心是{b}，当面问；不是{b}干的，{b}又冤又气。"), "abab");
                case "accuse.pointed":
                    return (Tongue.F($"{a}丢了东西，疑心是{b}，当面问；不是{b}干的，{b}说亲眼看见是{world.Name(x.Detail)}。"), "abab");
                case "accuse.confessed":
                    return (Tongue.F($"{a}当面问{b}，{b}认了：{x.About}{(x.Amount > 0 ? Tongue.F($"，当场赔了 {n} 文") : "")}。"), "abab");
                case "accuse.quarrel":
                    return (Tongue.F($"{a}当面质问{b}（{x.About}），两人吵了起来。"), "abab");
                case "ownup.confessed":
                    return (Tongue.F($"{a}自己来找{b}认错：{x.About}{(x.Amount > 0 ? Tongue.F($"，当场赔了 {n} 文") : "")}。{b}听了心里不好受，没说原谅。"), "abab");
                case "ownup.forgiven":
                    return (Tongue.F($"{a}自己来找{b}认错：{x.About}{(x.Amount > 0 ? Tongue.F($"，当场赔了 {n} 文") : "")}。{b}听完，原谅了。"), "abab");
                case "swindle.ok":
                    return (Tongue.F($"{a}编了件家里的急事来跟{b}要钱，{b}信了，给了 {n} 文。{a}要说得像真的。"), "abab");
                case "swindle.refused":
                    return (Tongue.F($"{a}编了件家里的急事来跟{b}要钱，{b}没给。"), "abab");
                case "blow.hit":
                case "blow.lost":
                case "blow.fought":
                    return (x.News != null ? x.News.Text : LifeLog.Describe(x, world, null, false) + Tongue.S("。"), "ab");
                case "hint.sorry":
                case "hint.paid":
                case "hint.silent":
                case "hint.denied":
                    return (Tongue.F($"{LifeLog.Describe(x, world, null, false)}（{x.About}）。"), "ab");
                case "askwork.ok":
                    return (Tongue.F($"{a}问{b}这儿有没有活干，{b}雇了，一天 {n} 文。"), "ab");
                case "approach.waiting":
                    return (x.Detail == "apologise" ? Tongue.F($"{a}来找{b}赔不是，刚开口，等{b}搭话。") : Tongue.F($"{a}来找{b}，有话想说（{(x.About.Length > 0 ? x.About : Tongue.S("一点小事"))}），刚开口，等{b}搭话。"), "a");
                // (Who comes to their own door: b, who knocked, has not said anything yet.)
                case "door.opened":
                case "door.woke":
                case "door.refused":
                case "door.ignored":
                case "knock.nobody":
                case "approach.ignored":
                case "approach.left":
                case "message.told":
                case "remind.asked":
                case "collect.asked":
                    return (LifeLog.Describe(x, world, null, false) + Tongue.S("。"), "a");
                case "sell.ok":
                case "lodge.ok":
                case "lodge.refused":
                case "borrow.refused":
                case "askwork.refused":
                case "quit.ok":
                case "payfor.ok":
                case "repay.paid":
                case "repay.part":
                    return (LifeLog.Describe(x, world, null, false) + Tongue.S("。"), "ab");
                default:
                    return (LifeLog.Describe(x, world, null, false) + Tongue.S("。"), "abab");
            }
        }

        /// <summary>The lines of an answer, of those who are to speak (null: it cannot be read).</summary>
        static List<(string Who, string Text)> Read(string text, Words words)
        {
            if (!(MindAnswers.Object(text)?["lines"] is JArray lines))
                return null;
            var said = new List<(string, string)>();
            foreach (var l in lines.OfType<JObject>())
            {
                string who = MindAnswers.Words(l["who"]).ToLowerInvariant(), say = MindAnswers.Words(l["say"]).Trim('"', '“', '”', '「', '」').Trim();
                if (who.Length == 1 && words.Turns.Contains(who) && say.Length > 0 && said.Count < (words.Turns.Length > 2 ? 5 : words.Turns.Length))
                    said.Add((who == "a" ? words.A : words.B, say));
            }
            return said.Count > 0 ? said : null;
        }
    }
}
