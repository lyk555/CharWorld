using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GenerationGame.Text;
using GenerationGame.WorldLife;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CharWorld.Life
{
    /// <summary>Something that happened in the town, in a sentence. Level: 0 only for the book, 1 plain, 2 worth looking up for, 3 grave.</summary>
    sealed class Happening
    {
        [JsonProperty("n")] public int N;
        [JsonProperty("t")] public double Time;
        /// <summary>ties (between people), trade (work, crafts, building, goods), beast, sky, town (what befalls all of them).</summary>
        [JsonProperty("group")] public string Group = "";
        [JsonProperty("kind")] public string Kind = "";
        [JsonProperty("level")] public int Level;
        [JsonProperty("text")] public string Text = "";
        [JsonProperty("who")] public List<string> Who = new List<string>();
        [JsonProperty("place")] public string Place = "";
        [JsonProperty("where")] public string Where = "";
        /// <summary>Where, in the picture's frame (null: nowhere in particular).</summary>
        [JsonProperty("at")] public double[] At;
        /// <summary>The player was in it, or it was done to them.</summary>
        [JsonProperty("mine")] public bool Mine;
    }

    /// <summary>
    /// What the player gets to know: what happens in the town, as it happens and to be looked back on (life/journal.jsonl, a line each,
    /// kept when the town is kept), who lives there and what they are at, one of them more closely, and how the player themselves are.
    /// Taken from what the world keeps anyway; nothing here changes it, and what is a secret (rumours, what somebody means to do) is not told.
    /// </summary>
    sealed partial class Session
    {
        const int JournalMost = 6000;
        readonly List<Happening> _journal = new List<Happening>();
        readonly List<Happening> _fresh = new List<Happening>();
        // (A talk or an animal's doing is heard as it happens; the rest is found by looking on from where one had got to.)
        readonly List<Happening> _heard = new List<Happening>();
        int _newsSeen, _livesSeen, _journalKept;
        string _skyWas = "", _selfSaid = "";
        double _ruleSeen;

        string JournalFile => Path.Combine(_folder, "journal.jsonl");

        static double[] Shown(double[] at) => at == null ? null : new[] { Math.Round(at[0], 1), Math.Round(at[2], 1), Math.Round(-at[1], 1) };

        /// <summary>The book as it was left; what the world remembers and the book does not (a town older than its book) is put in.</summary>
        void OpenJournal()
        {
            _journal.Clear();
            _fresh.Clear();
            _heard.Clear();
            _journalKept = 0;
            bool whole = true;
            double last = double.NegativeInfinity;
            try
            {
                if (File.Exists(JournalFile))
                    foreach (string line in File.ReadLines(JournalFile, Encoding.UTF8))
                    {
                        Happening h = null;
                        try
                        {
                            h = JsonConvert.DeserializeObject<Happening>(line);
                        }
                        catch (JsonException)
                        {
                        }
                        // (Torn off, or of a time the town has gone back before.)
                        if (h == null || h.Time > World.Now + 1)
                            whole = false;
                        else
                            _journal.Add(h);
                    }
            }
            catch (IOException e)
            {
                Log("the journal cannot be read: " + e.Message);
            }
            if (_journal.Count > 0)
                last = _journal.Max(h => h.Time);
            if (_journal.Count > JournalMost)
            {
                _journal.RemoveRange(0, _journal.Count - JournalMost);
                whole = false;
            }
            _journalKept = whole ? _journal.Count : -1;
            _newsSeen = _livesSeen = 0;
            foreach (var e in World.Events.Where(e => e.Kind == LifeEvent.Kinds.Beast && e.Time > last))
                Note(e);
            foreach (var t in World.Talks.Where(t => t.Time > last))
                Note(new LifeEvent { Kind = LifeEvent.Kinds.Talk, Talk = t, Time = t.Time });
            _ruleSeen = last;
            _skyWas = World.HasWeather ? World.WeatherAt(World.Now).Words : "";
            Collect(last);
            _fresh.Clear();
        }

        // ── what happens ──

        static readonly HashSet<string> TownKinds = new HashSet<string> { "fire", "death", "born", "sick", "festival", "news", "shut", "newcomer", "happen", "died", "ill", "came", "left" };
        static readonly HashSet<string> TradeKinds = new HashSet<string> { "thing", "craft", "invent", "build", "ship", "found", "shop", "work", "house", "moved", "trade", "credit", "buy", "sell", "lodge", "askwork", "quit", "rule" };

        static string GroupOf(string kind) => kind == "beast" ? "beast" : kind == "sky" ? "sky" : TownKinds.Contains(kind) ? "town" : TradeKinds.Contains(kind) ? "trade" : "ties";

        Happening Make(string kind, int level, string text, double t, string place, params string[] who)
        {
            bool mine = who.Contains(LifeWorld.PlayerId) || text.IndexOf(LifeWorld.PlayerName, StringComparison.OrdinalIgnoreCase) >= 0;
            if (mine)
                text = Tongue.You(text, LifeWorld.PlayerName);
            text = System.Text.RegularExpressions.Regex.Replace(Tongue.Line(Tongue.Bare(text.Trim())), @"(?<=[\u4e00-\u9fff])(?=\d)|(?<=\d)(?=[\u4e00-\u9fff])", " ");
            var folk = who.Where(w => !string.IsNullOrEmpty(w)).Distinct().ToList();
            double[] at = null;
            // (Where it was: where they are while it is fresh, else the place it was at.)
            if (World.Now - t < 5 * LifeWorld.Minute)
                foreach (string id in folk)
                    if (at == null)
                        at = id == LifeWorld.PlayerId ? _me : World.StateOf(id)?.Where(World.Now) ?? World.Creature(id)?.Body.Where(World.Now);
            if (_town.Place(place ?? "") is LifePlace p)
                at ??= p.At;
            return new Happening { Time = Math.Round(t, 1), Kind = kind, Group = GroupOf(kind), Level = mine ? Math.Max(1, level) : level, Text = text, Who = folk, Place = place ?? "", Where = string.IsNullOrEmpty(place) ? "" : World.PlaceName(place), At = Shown(at), Mine = mine };
        }

        static readonly HashSet<string> SmallBeast = new HashSet<string> { "nuzzle", "call", "code", "spooked", "ate", "took", "hired", "shove" };
        static readonly HashSet<string> GraveBeast = new HashSet<string> { "died", "killed", "bit", "ranover", "born", "found", "stray" };

        // An animal's doing, a talk: heard as it happens.
        void Note(LifeEvent e)
        {
            if (World == null)
                return;
            if (e.Kind == LifeEvent.Kinds.Beast && e.Doing.Length > 0 && !SmallBeast.Contains(e.Other))
                _heard.Add(Make("beast", GraveBeast.Contains(e.Other) ? 1 : 0, e.Doing, e.Time, e.Place, e.Person));
            if (e.Kind != LifeEvent.Kinds.Talk || e.Talk == null)
                return;
            var x = e.Talk;
            // (What was news is told as the news; a thing passed on is not a thing that happened.)
            if (x.Secret || !x.Notable || x.Outcome == "told" || x.Kind == "tell" || x.News != null && !x.Soured && x.Agreements.Count == 0)
                return;
            // (Sold out: once a day of each, however many come for it in vain.)
            bool none = x.Kind == "buy" && x.Outcome == "soldout";
            if (none && _heard.Concat(_journal.Skip(Math.Max(0, _journal.Count - 200))).Any(h => h.Kind == "buy" && h.Who.Contains(x.B) && LifeWorld.DayOf(h.Time) == LifeWorld.DayOf(x.Time)))
                return;
            string kind = x.Kind, text = none ? Tongue.F($"{World.Name(x.B)}那儿今天的卖完了，{World.Name(x.A)}没买着") : kind == "approach" && x.B == LifeWorld.PlayerId && x.Outcome != "ignored" && x.Outcome != "left" ? Tongue.F($"{World.Name(x.A)}来找你，想跟你说：{x.About}") : LifeLog.Describe(x, World, null, false);
            int level = x.Outcome == "quarrel" || x.Soured || x.Agreements.Count > 0 || kind == "approach" ? 2
                : kind == "talk" || kind == "deed" && x.Outcome == "done" || kind == "apologise" || kind == "makeup" || kind == "confront" || kind == "borrow" || kind == "accuse" || kind == "ownup" || kind == "tellon" || kind == "swindle" || kind == "bring" || kind == "thank" ? 1 : 0;
            _heard.Add(Make(kind, level, text, x.Time, x.Place, x.A, x.B));
        }

        static int LevelOf(LifeNews n) =>
            (n.Kind == "fire" || n.Kind == "death") && n.Weight >= .85 || n.Kind == "happen" && n.Weight >= .8 ? 3
            : n.Kind == "paid" || n.Kind == "refused" ? 0 : n.Weight >= .6 ? 2 : n.Weight >= .35 ? 1 : 0;

        /// <summary>What has happened since it was last asked, put in the book in order.</summary>
        void Collect(double after = double.NegativeInfinity)
        {
            var found = new List<Happening>(_heard);
            _heard.Clear();
            var news = World.News;
            for (_newsSeen = Math.Min(_newsSeen, news.Count); _newsSeen < news.Count; ++_newsSeen)
            {
                var n = news[_newsSeen];
                // (Who was seen at what is a secret, but for the one who saw it: the player.)
                if (n.Kind == "saw" && n.Time > after && World.Player.Heard.Any(h => h.News == n && h.Saw))
                    found.Add(Make(n.Kind, 2, Tongue.F($"你看见了：{LifeLines.Tell(n, World)}"), n.Time, n.Place, LifeWorld.PlayerId, n.A));
                else if (n.Kind != "rumour" && n.Kind != "saw" && n.Time > after)
                    found.Add(Make(n.Kind, LevelOf(n), LifeLines.Tell(n, World), n.Time, n.Place, n.A, n.B));
            }
            // The town's own annals: births, deaths, who took over what. Mostly told as news already.
            var lives = World.Chronicle;
            for (_livesSeen = Math.Min(_livesSeen, lives.Count); _livesSeen < lives.Count; ++_livesSeen)
            {
                var d = lives[_livesSeen];
                if (d.Time > after && !found.Any(h => Math.Abs(h.Time - d.Time) < 1 && (h.Text == Tongue.Bare(d.Text) || h.Who.Contains(d.Who))))
                    found.Add(Make(d.Kind == "wed" ? "ties" : d.Kind, d.Kind == "died" ? 3 : d.Kind == "stage" ? 0 : d.Kind == "born" || d.Kind == "wed" || d.Kind == "ill" || d.Kind == "came" ? 2 : 1, d.Text, d.Time, World.StateOf(d.Who)?.Person.Home ?? "", d.Who, d.Other));
            }
            for (int day = LifeWorld.DayOf(Math.Max(_ruleSeen, World.Now - 2 * LifeWorld.Day)); day <= LifeWorld.DayOf(World.Now); ++day)
                foreach (var (time, text) in World.RuleNotes(day).Where(n => n.Time > _ruleSeen).ToList())
                    found.Add(Make("rule", 1, text, time, ""));
            _ruleSeen = World.Now;
            if (World.HasWeather)
            {
                var sky = World.WeatherAt(World.Now);
                if (_skyWas.Length > 0 && sky.Words != _skyWas)
                    found.Add(Make("sky", sky.Sky == LifeSky.Storm ? 1 : 0, sky.Sky == LifeSky.Clear ? Tongue.S("天晴了") : sky.Sky == LifeSky.Cloudy ? Tongue.S("天阴了下来") : Tongue.English ? sky.Words + (sky.Words.Contains(" and ") ? " set in" : " sets in") : sky.Sky == LifeSky.Storm ? sky.Words : sky.Words.Replace("下着", "下起了"), World.Now, ""));
                _skyWas = sky.Words;
            }
            foreach (var h in found.OrderBy(h => h.Time))
            {
                // (The same said twice over, as news and as what was seen: once.)
                if (h.Text.Length == 0 || _journal.Skip(Math.Max(0, _journal.Count - 30)).Any(o => o.Text == h.Text && Math.Abs(o.Time - h.Time) < 10 * LifeWorld.Minute))
                    continue;
                h.N = _journal.Count == 0 ? 1 : _journal[_journal.Count - 1].N + 1;
                _journal.Add(h);
                _fresh.Add(h);
            }
        }

        void TellFresh()
        {
            Collect();
            foreach (var h in _fresh)
                Tell("event", JObject.FromObject(h));
            _fresh.Clear();
        }

        /// <summary>What is new in the book written down (all of it, when it was not whole): called with the world as it is being kept.</summary>
        Action JournalToKeep()
        {
            Collect();
            bool all = _journalKept < 0;
            var lines = _journal.Skip(all ? 0 : _journalKept).Select(h => JsonConvert.SerializeObject(h, Formatting.None)).ToList();
            _journalKept = _journal.Count;
            if (lines.Count == 0 && !all)
                return () => { };
            string text = string.Concat(lines.Select(l => l + "\n"));
            return () =>
            {
                if (all)
                    Put(JournalFile, text);
                else
                    File.AppendAllText(JournalFile, text, new UTF8Encoding(false));
            };
        }

        // ── what is asked ──

        /// <summary>The book, the latest last: of one group, or all; those before a number.</summary>
        JObject Journal(JObject ask)
        {
            Collect();
            string group = (string)ask["group"] ?? "";
            int before = (int?)ask["before"] ?? int.MaxValue, most = Math.Min(400, (int?)ask["most"] ?? 200);
            // (What people said to each other, in their own words: the world remembers it a few days, the book does not take it up.)
            if (group == "talks")
            {
                var said = World.Talks.Where(t => t.Time <= World.Now && t.Lines.Count > 0).ToList();
                return new JObject { ["group"] = group, ["count"] = said.Count, ["now"] = Math.Round(World.Now), ["here"] = Present(), ["all"] = new JArray(said.Skip(Math.Max(0, said.Count - most)).Select((t, i) =>
                {
                    var h = Make(t.Kind, 0, Spoken(t, 3), t.Time, t.Place, t.A, t.B);
                    h.N = -1 - i;
                    h.At = Shown(_town.Place(t.Place)?.At) ?? h.At;
                    return (JToken)JObject.FromObject(h);
                })) };
            }
            var some = _journal.Where(h => h.N < before && (group.Length == 0 || group == "grave" && h.Level >= 2 || group == "mine" && h.Mine || h.Group == group)).ToList();
            return new JObject { ["group"] = group, ["count"] = some.Count, ["now"] = Math.Round(World.Now), ["here"] = Present(), ["all"] = JArray.FromObject(some.Skip(Math.Max(0, some.Count - most))) };
        }

        string Spoken(LifeTalk t, int lines) => Tongue.F($"{World.Name(t.A)}和{World.Name(t.B)}：{string.Concat(t.Lines.Where(l => l.Text.Length > 0).Take(lines).Select(l => Tongue.F($"「{l.Text}」")))}{(t.Lines.Count > lines ? Tongue.S("……") : "")}");

        /// <summary>What they are all at just now, in a line, and who is talking with whom.</summary>
        JObject Present()
        {
            using var shown = Tongue.Shown();
            var w = World;
            var all = w.People.Where(s => s.Person.Habit.Count > 0).ToList();
            int walking = all.Count(s => s.Walking);
            var parts = new List<string>();
            foreach (var g in all.Where(s => !s.Walking && s.Doing.Length > 0).GroupBy(s => s.Doing).OrderByDescending(g => g.Count()).Take(5))
                parts.Add(Tongue.F($"{g.Count()} 人{LifeLog.Doing(g.Key)}"));
            if (walking > 0)
                parts.Add(Tongue.F($"{walking} 人在路上"));
            return new JObject
            {
                ["people"] = w.People.Count(), ["doing"] = string.Join(Tongue.S("，"), parts),
                ["talking"] = new JArray(w.Talks.Where(t => t.On(w.Now) && t.Lines.Count > 0).Take(3).Select(t => (JToken)(Tongue.F($"{w.PlaceName(t.Place)}，{Spoken(t, 1)}")))),
            };
        }

        string At(LifeState s)
        {
            string place = World.PlaceName(s.Place);
            if (s.Walking)
                return place.Length > 0 ? Tongue.F($"正往{place}去") : Tongue.S("在路上");
            return place.Length > 0 ? Tongue.F($"在{place}{LifeLog.Doing(s.Doing)}") : LifeLog.Doing(s.Doing);
        }

        JArray Folk()
        {
            using var shown = Tongue.Shown();
            return new JArray(World.People.Select(Known));
        }

        JToken Known(LifeState s) => new JObject
        {
            ["id"] = s.Person.Id, ["name"] = s.Person.Name, ["who"] = WhoIs(s.Person), ["doing"] = At(s), ["at"] = new JArray(Shown(s.Where(World.Now)).Select(v => (JToken)v)),
            ["close"] = s.Bonds.TryGetValue(LifeWorld.PlayerId, out var b) ? LifeWorld.CloseWords(b.Close) : "", ["met"] = World.Known.ContainsKey(s.Person.Id),
        };

        string WhoIs(LifePerson p)
        {
            var kind = p.Kind.Length > 0 ? _town.Kind(p.Kind) : null;
            string work = _town.Place(p.Work)?.Name ?? "";
            return p.About.Length > 0 ? p.About : p.Who.Length > 0 ? p.Who : kind != null && kind.Name.Length > 0 ? kind.Name : work.Length > 0 ? Tongue.F($"在{work}干活") : "";
        }

        static string Join(IEnumerable<string> some) => string.Join(Tongue.S("、"), some.Where(s => !string.IsNullOrEmpty(s)).Select(Tongue.Own));

        /// <summary>One of them more closely: what anybody in the town could know of them, and what lies between them and the player.</summary>
        JObject CardOf(string id)
        {
            using var shown = Tongue.Shown();
            var w = World;
            var s = w.StateOf(id);
            if (s == null)
                return new JObject { ["id"] = id, ["gone"] = true };
            var p = s.Person;
            var rows = new JArray();
            void Row(string label, string text)
            {
                if (!string.IsNullOrEmpty(text))
                    rows.Add(new JArray(label, Tongue.Own(text)));
            }
            Row(Tongue.S("眼下"), At(s));
            Row(Tongue.S("心情"), LifeWorld.MoodWords(s.Mood) + (s.Hunger >= .6 ? Tongue.S("，饿着肚子") : "") + (s.Tired >= .7 ? Tongue.S("，很累") : "") + (w.SickDays(id) > 0 ? Tongue.S("，病着") : "") + (w.HurtOf(id) > 0 ? Tongue.S("，身上有伤") : ""));
            Row(Tongue.S("年纪"), s.Stage >= 0 ? Tongue.F($"{Math.Floor(w.AgeOf(id))} 岁") : "");
            Row(Tongue.S("住处"), p.Home.Length > 0 ? w.PlaceName(p.Home) : "");
            string boss = w.EmployerOf(id), master = w.MasterOf(id);
            Row(Tongue.S("营生"), Join(new[] { p.Work.Length > 0 ? w.PlaceName(p.Work) : "", boss.Length > 0 ? Tongue.F($"给{w.Name(boss)}干活", "row") : "", master.Length > 0 ? Tongue.F($"跟{w.Name(master)}学手艺") : "" }));
            if (w.Trading)
                Row(Tongue.S("手艺"), Join(w.Crafts(id).Where(c => c.Skill >= .2 && c.Craft != LifeWorld.HomeCraft && !w.CraftName(c.Craft).StartsWith(Tongue.S("在", "craft"), StringComparison.Ordinal)).OrderByDescending(c => c.Skill).Take(5).Select(c => Tongue.F($"{w.CraftName(c.Craft)}（{LifeWorld.SkillWords(c.Skill)}）"))));
            Row(Tongue.S("家里", "row"), Join(new[] { w.SpouseOf(id) is string mate && mate.Length > 0 ? Tongue.F($"和{w.Name(mate)}是一家") : "", s.Stage >= 0 && w.ChildrenOf(id).ToList() is var kids && kids.Count > 0 ? Tongue.F($"孩子：{Join(kids.Select(w.Name))}") : "" }));
            Row(Tongue.S("要好的"), Join(s.Bonds.Where(b => b.Key != LifeWorld.PlayerId && b.Value.Close >= .3).OrderByDescending(b => b.Value.Close).Take(5).Select(b => w.Name(b.Key))));
            Row(Tongue.S("合不来", "row"), Join(s.Bonds.Where(b => b.Key != LifeWorld.PlayerId && b.Value.Close <= -.3).OrderBy(b => b.Value.Close).Take(5).Select(b => w.Name(b.Key))));
            double close = s.Bonds.TryGetValue(LifeWorld.PlayerId, out var mine) ? mine.Close : 0;
            Row(Tongue.S("跟你"), w.Known.ContainsKey(id) ? LifeWorld.CloseWords(close) : Tongue.S("还不认识"));
            Row(Tongue.S("账"), Join(w.Debts.Where(d => d.Amount > 0 && (d.Debtor == id && d.Creditor == LifeWorld.PlayerId || d.Creditor == id && d.Debtor == LifeWorld.PlayerId)).Select(d => Tongue.F($"{(d.Debtor == id ? Tongue.S("欠你 ") : Tongue.S("你欠 "))}{d.Amount.ToString("0")} 文"))));
            return new JObject
            {
                ["id"] = id, ["name"] = p.Name, ["who"] = WhoIs(p), ["close"] = w.Known.ContainsKey(id) ? LifeWorld.CloseWords(close) : Tongue.S("还不认识"), ["doing"] = At(s), ["mood"] = LifeWorld.MoodWords(s.Mood),
                ["at"] = new JArray(Shown(s.Where(w.Now)).Select(v => (JToken)v)), ["rows"] = rows,
                ["last"] = JArray.FromObject(_journal.Where(h => h.Who.Contains(id)).Reverse().Take(8)),
            };
        }

        // ── the player ──

        /// <summary>How the player is, in the few words that fit under the picture: told when it changes.</summary>
        void Self(bool all)
        {
            using var shown = Tongue.Shown();
            var w = World;
            var body = new JArray();
            void Feels(double much, string some, string more)
            {
                if (much >= .6)
                    body.Add(new JArray(much >= .85 ? more : some, much >= .85 ? 2 : 1));
            }
            Feels(w.PlayerHunger, Tongue.S("饿了"), Tongue.S("饿得发慌"));
            Feels(w.PlayerTiredness, Tongue.S("累了"), Tongue.S("困得撑不住"));
            Feels(w.Player.Cold, Tongue.S("冷"), Tongue.S("冻坏了"));
            Feels(w.Player.Soaked, Tongue.S("淋湿了"), Tongue.S("湿透了"));
            if (w.HurtOf(LifeWorld.PlayerId) > 0)
                body.Add(new JArray(Tongue.S("有伤"), 2));
            var o = new JObject { ["body"] = body, ["money"] = w.PlayerLives && w.Trading ? (JToken)Math.Floor(w.Player.Money) : null, ["waiting"] = new JArray(w.PlayerCalls.Select(c => (JToken)w.Name(c.Who))) };
            string said = o.ToString(Formatting.None);
            if (!all && said == _selfSaid)
                return;
            _selfSaid = said;
            Tell("self", o);
        }

        JObject MySheet()
        {
            var w = World;
            // (What they did is their story, and in its language; how they are is said in the interface's.)
            int today = LifeWorld.DayOf(w.Now);
            var days = new JArray();
            for (int day = today; day >= Math.Max(0, today - 1); --day)
                if (w.PlayerDay(day) is var notes && notes.Count > 0)
                    days.Add(new JObject { ["day"] = day + 1, ["notes"] = new JArray(notes.Select(n => (JToken)new JArray(LifeLog.Clock(n.Time), n.Text, n.Kind))) });
            using var shown = Tongue.Shown();
            var rows = new JArray();
            void Row(string label, string text) => rows.Add(new JArray(label, text));
            var feels = new List<string>();
            feels.Add(w.PlayerHunger >= .85 ? Tongue.S("饿得发慌") : w.PlayerHunger >= .6 ? Tongue.S("饿了") : w.PlayerHunger >= .3 ? Tongue.S("有点想吃东西") : Tongue.S("不饿"));
            feels.Add(w.PlayerTiredness >= .85 ? Tongue.S("困得撑不住") : w.PlayerTiredness >= .6 ? Tongue.S("累了") : w.PlayerTiredness >= .3 ? Tongue.S("有点乏") : Tongue.S("有精神"));
            if (w.Player.Cold >= .3)
                feels.Add(Tongue.S("身上冷"));
            if (w.Player.Soaked >= .3)
                feels.Add(Tongue.S("衣服湿着"));
            if (w.HurtOf(LifeWorld.PlayerId) > 0)
                feels.Add(Tongue.S("有伤"));
            Row(Tongue.S("身体"), string.Join(Tongue.S("，"), feels));
            if (w.Trading)
                Row(Tongue.S("钱"), Tongue.F($"{Math.Floor(w.Player.Money)} 文"));
            var stock = w.Player.Stock.Where(x => x.Value > 0).Select(x => Tongue.Own(w.Goods(x.Key)?.Name ?? x.Key) + (x.Value > 1 ? " " + x.Value.ToString("0.#") : "")).ToList();
            Row(Tongue.S("带着"), stock.Count > 0 ? Join(stock) : Tongue.S("没带什么"));
            if (w.PlayerSkills() is var skills && skills.Count > 0)
                Row(Tongue.S("会的"), Join(skills));
            if (w.EmployerOf(LifeWorld.PlayerId) is string boss && boss.Length > 0)
                Row(Tongue.S("活计"), Tongue.F($"给{w.Name(boss)}干活", "row"));
            var debts = w.Debts.Where(d => d.Amount > 0 && (d.Debtor == LifeWorld.PlayerId || d.Creditor == LifeWorld.PlayerId))
                .Select(d => d.Debtor == LifeWorld.PlayerId ? Tongue.F($"欠{w.Name(d.Creditor)} {d.Amount:0} 文") : Tongue.F($"{w.Name(d.Debtor)}欠你 {d.Amount:0} 文")).ToList();
            if (debts.Count > 0)
                Row(Tongue.S("账"), Join(debts));
            if (w.PlayerCalls.Any())
                Row(Tongue.S("等你回话"), string.Join(Tongue.S("；"), w.PlayerCalls.Select(c => w.Name(c.Who) + (c.About.Length > 0 ? Tongue.F($"：{c.About}") : ""))));
            var known = w.Known.Keys.Select(k => (k, w.StateOf(k))).Where(k => k.Item2 != null).Select(k => (k.k, close: k.Item2.Bonds.TryGetValue(LifeWorld.PlayerId, out var b) ? b.Close : 0)).ToList();
            Row(Tongue.S("认识的人"), known.Count == 0 ? Tongue.S("还没有") : Tongue.F($"{known.Count} 个{(known.Any(k => k.close >= .1) ? Tongue.F($"，处得来的有{Join(known.Where(k => k.close >= .1).OrderByDescending(k => k.close).Take(6).Select(k => w.Name(k.k)))}") : "")}"));
            return new JObject { ["place"] = w.PlaceName(_place), ["rows"] = rows, ["days"] = days };
        }

        /// <summary>One line asked, of these (Told); false: not one of these.</summary>
        bool Asked(string what, JToken of)
        {
            switch (what)
            {
                case "journal": Tell("journal", Journal(of as JObject ?? new JObject())); return true;
                case "folk": Tell("folk", Folk()); return true;
                case "card": Tell("card", CardOf((string)of ?? "")); return true;
                case "sheet": Tell("sheet", MySheet()); return true;
            }
            return false;
        }
    }
}
