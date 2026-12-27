using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using GenerationGame.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// What to ask a model so that someone answers the player in their own words (Docs/LivingWorld_Plan_20261128.md 7.5, "主角自由搭话"):
    /// the system text (who they are, where, what they know and think of the player, how to answer), the talk so far between the two
    /// (Player: the player's words, else theirs), and what the player said now.
    /// </summary>
    public sealed class LifeAsk
    {
        public string Person = "", System = "", User = "";
        /// <summary>The talk so far: the player's words, and their answers as they gave them (the whole JSON: what they said and what was done).</summary>
        public List<(bool Player, string Text)> Turns = new List<(bool, string)>();
        /// <summary>The news offered to tell, by number from 1 (LifeNews.Id): the clock goes on while the model answers.</summary>
        public List<int> Offered = new List<int>();
    }

    /// <summary>
    /// Someone's answer to the player: what they say, the mood they say it in (a talk motion), how it left them thinking of the player
    /// (1 better, 0 the same, -1 worse) and why, and which of the things they know they told (its number in the ask, 0 none).
    /// </summary>
    public sealed class LifeSaid
    {
        public string Say = "", Mood = "", Why = "";
        public int Feel, Tell;
        /// <summary>The news told (LifeNews.Id; -1 none): Tell read against the ask's offer (LifeWorld.PlayerSays).</summary>
        public int News = -1;
        /// <summary>
        /// What was done in it (Docs/PlayerInWorld_Plan_20261210.md 7, P3), as this one took the player's words: what each of the two
        /// did (Who LifeWorld.PlayerId the player, "" this one; do, only theirs: what they made up their mind to do with their own hands, At where, Days from now): pay (Amount coins), give (What the goods, Amount how many), credit (given on
        /// the tab: the player owes what it is worth), promise (What, Amount coins or 0, Days), quit; what the two have just agreed (agree:
        /// What hire, lend or apprentice, Who the one who works, lends or learns, Amount a day's wage or the sum, Days to pay back); what
        /// this one put to the player and waits to hear on (offer, as agree). The world does what can be done.
        /// </summary>
        public List<LifeTalkAct> Acts = new List<LifeTalkAct>();

        /// <summary>The kinds of thing either of the two can do in a talk with the player (and what can be agreed between them).</summary>
        public static readonly string[] ActKinds = { "pay", "give", "promise", "quit", "idea", "do" };
        public static readonly string[] Agreements = { "hire", "lend", "apprentice" };

        /// <summary>The moods an answer may be said in, and the motion each is (LifeLine.Motion).</summary>
        public static readonly string[] Moods = { "plain", "happy", "angry", "sad", "embarrassed", "bored" };

        public string Motion => Mood == "plain" || Array.IndexOf(Moods, Mood) < 0 ? "talk" : "talk." + Mood;

        /// <summary>As kept with the deed (played.json): the same answer read back gives the same talk.</summary>
        public string ToJson()
        {
            var o = new JObject { ["say"] = Say, ["mood"] = Mood, ["feel"] = Feel, ["why"] = Why, ["tell"] = Tell, ["news"] = News };
            JObject Act(LifeTalkAct a) => new JObject { ["act"] = a.Kind == "credit" ? "give" : a.Kind, ["what"] = a.What, ["amount"] = a.Amount, ["days"] = a.Days, ["at"] = a.At, ["tab"] = a.Kind == "credit" };
            JObject Deal(LifeTalkAct a) => new JObject { ["what"] = a.What, ["who"] = a.Who == LifeWorld.PlayerId ? "he" : "me", ["amount"] = a.Amount, ["days"] = a.Days };
            // (With nothing done, too: read again as what they said before, an answer without them teaches the model to leave them out.)
            o["player"] = new JArray(Acts.Where(a => a.Who == LifeWorld.PlayerId && a.Kind != "agree" && a.Kind != "offer").Select(Act));
            o["me"] = new JArray(Acts.Where(a => a.Who != LifeWorld.PlayerId && a.Kind != "agree" && a.Kind != "offer").Select(Act));
            o["agreed"] = new JArray(Acts.Where(a => a.Kind == "agree").Select(Deal));
            var offer = Acts.FirstOrDefault(a => a.Kind == "offer");
            o["offer"] = offer != null ? Deal(offer) : null;
            return o.ToString(Formatting.None);
        }

        /// <summary>
        /// The answer in a model's reply (the JSON object in it; lenient about numbers given as words or strings); a reply with no
        /// such object is all said, plainly. Null when there is nothing said at all.
        /// </summary>
        public static LifeSaid Read(string reply)
        {
            reply = (reply ?? "").Trim();
            if (reply.Length == 0)
                return null;
            JObject o = null;
            int open = reply.IndexOf('{'), close = reply.LastIndexOf('}');
            if (open >= 0 && close > open)
            {
                try
                {
                    o = JObject.Parse(reply.Substring(open, close - open + 1));
                }
                catch (JsonException)
                {
                }
            }
            if (o == null)
                return new LifeSaid { Say = Clean(reply), Mood = "plain" };
            var said = new LifeSaid
            {
                Say = Clean((string)(o["say"] as JValue) ?? ""),
                Mood = ((string)(o["mood"] as JValue) ?? "plain").Trim().ToLowerInvariant(),
                Why = ((string)(o["why"] as JValue) ?? "").Trim(),
                Feel = Math.Sign(Number(o["feel"])),
                Tell = Math.Max(0, (int)Math.Round(Number(o["tell"]))),
                News = o["news"] == null ? -1 : (int)Math.Round(Number(o["news"])),
            };
            if (Array.IndexOf(Moods, said.Mood) < 0)
                said.Mood = "plain";
            // What was done: the player's first, then theirs; then what the two agreed; then what is put to the player.
            foreach (var (key, who) in new[] { ("player", LifeWorld.PlayerId), ("me", "") })
                if (o[key] is JArray acts)
                    foreach (var a in acts.OfType<JObject>())
                    {
                        string kind = ((string)(a["act"] as JValue) ?? "").Trim().ToLowerInvariant();
                        if (Array.IndexOf(ActKinds, kind) < 0)
                            continue;
                        bool tab = a["tab"] is JValue t && (t.Type == JTokenType.Boolean ? (bool)t : Number(t) > 0);
                        said.Acts.Add(new LifeTalkAct
                        {
                            Who = who, Kind = kind == "give" && tab ? "credit" : kind,
                            What = ((string)(a["what"] as JValue) ?? (string)(a["goods"] as JValue) ?? "").Trim(),
                            Amount = Math.Max(0, Number(a["amount"])), Days = Math.Max(0, Number(a["days"])), At = ((string)(a["at"] as JValue) ?? "").Trim(),
                        });
                    }
            LifeTalkAct Deal(JObject a, string kind)
            {
                string what = ((string)(a["what"] as JValue) ?? "").Trim().ToLowerInvariant();
                if (Array.IndexOf(Agreements, what) < 0)
                    return null;
                string who = ((string)(a["who"] as JValue) ?? "").Trim().ToLowerInvariant();
                return new LifeTalkAct { Kind = kind, What = what, Who = who == "he" || who == "他" || who == "player" ? LifeWorld.PlayerId : "", Amount = Math.Max(0, Number(a["amount"])), Days = Math.Max(0, Number(a["days"])) };
            }
            if (o["agreed"] is JArray agreed)
                foreach (var a in agreed.OfType<JObject>())
                    if (Deal(a, "agree") is LifeTalkAct deal)
                        said.Acts.Add(deal);
            if (o["offer"] is JObject offered && Deal(offered, "offer") is LifeTalkAct offer)
                said.Acts.Add(offer);
            return said.Say.Length == 0 ? null : said;
        }

        static double Number(JToken t)
        {
            if (t == null)
                return 0;
            if (t.Type == JTokenType.Integer || t.Type == JTokenType.Float)
                return (double)t;
            if (t.Type == JTokenType.Boolean)
                return (bool)t ? 1 : 0;
            return double.TryParse(((string)t ?? "").Trim().TrimStart('+'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 0;
        }

        // One line, without what the model put round it (quotes, a name and a colon in front).
        static string Clean(string text)
        {
            text = string.Join(" ", text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim())).Trim();
            text = text.Trim('"', '“', '”', '「', '」');
            return text.Trim();
        }
    }

    public sealed partial class LifeWorld
    {
        /// <summary>How many of the last exchanges with someone are told to the model again.</summary>
        const int TalkTurns = 6;
        /// <summary>How many of the things someone knows are offered for them to tell.</summary>
        const int Offered = 4;
        /// <summary>How long someone stands and listens to the player (game seconds; the player may say it again).</summary>
        public const double ListenSeconds = 3 * Minute;

        /// <summary>
        /// The player stops by someone to say something (the box to type in opens): they stand and listen a few minutes (a deed, so
        /// the ledger lived again does the same). The talk (no lines), or null when they are not about.
        /// </summary>
        public LifeTalk PlayerListens(string id) => PlayerDo("listen", id);

        /// <summary>How long someone stays by the player while the box is open to them (game seconds; whoever holds it open says it again in time).</summary>
        public const double StaySeconds = 30 * Minute;
        /// <summary>The player is done talking with someone (nothing said: they go on with what they were at).</summary>
        public const string ByeDeed = "bye";
        const string Staying = "stay";

        /// <summary>
        /// The player opens the box to someone: they stay where they are, on their way somewhere too, through all that is said and done
        /// with them, until PlayerLeaves (or StaySeconds). The talk, or null when they cannot (asleep, gone, riding).
        /// </summary>
        public LifeTalk PlayerStays(string id) => PlayerDo("listen", id, Staying);

        /// <summary>The player goes from whoever stayed by them: they go on, on the way they were on.</summary>
        public void PlayerLeaves(string id)
        {
            if (StaysTill(id) > Now)
                PlayerDo(ByeDeed, id);
        }

        /// <summary>Until when someone stays by the player (0: they do not).</summary>
        public double StaysTill(string id) => _byId.TryGetValue(id ?? "", out var r) && r.State.Talk != null && r.State.Talk.On(Now) ? r.State.Talk.Stays : 0;

        void GoesOn(Resident r, double t)
        {
            var talk = r.State.Talk;
            if (talk == null || !talk.On(t) || talk.Stays <= 0)
                return;
            talk.Stays = 0;
            talk.Seconds = Math.Max(0, t - talk.Time);
            if (r.State.Walking)
                Pause(r, t, t);
            // (What they were at ended while they stood there: on to the next.)
            else if (talk.Overdue)
                Queue(r, t + 1);
        }

        /// <summary>
        /// Someone on their way stands where they are until then, and goes the rest of the way after; what they were walking to ride waits
        /// for them, a carriage of a line does not (they walk). False when they are riding.
        /// </summary>
        bool Pause(Resident r, double t, double until)
        {
            var s = r.State;
            if (!s.Walking || t >= s.Arrive)
                return true;
            if (s.Riding(t))
                return false;
            bool toRide = s.Ride.Length > 0 && s.RideOff > s.RideOn && t < s.RideOn, line = toRide && s.Ride.StartsWith("line:", StringComparison.Ordinal);
            double[] at = (double[])s.Where(t).Clone();
            // (Paused already: none of the way is gone since.)
            double shift = until - Math.Max(t, s.Leave), left = s.Arrive - Math.Max(t, s.Leave), gone = 0;
            if (s.Way != null && s.Way.Length >= 2)
            {
                gone = s.Gone(t);
                var way = new List<double[]> { at };
                for (int i = 0; i < s.Way.Length; ++i)
                    if (s.Along[i] > gone + 1e-6)
                        way.Add(s.Way[i]);
                if (way.Count < 2)
                    way.Add(s.To);
                s.Way = way.ToArray();
                s.Along = Lengths(s.Way);
            }
            s.From = at;
            if (line)
            {
                s.Ride = "";
                left = (s.Along != null ? s.Along[s.Along.Length - 1] : _routes.Metres(at, s.To)) / (r.Speed * Walks(r, t)) * Pace;
            }
            if (toRide && !line)
            {
                double on = s.RideOn;
                (s.RideOn, s.RideOff, s.RideFrom, s.RideTo) = (s.RideOn + shift, s.RideOff + shift, s.RideFrom - gone, s.RideTo - gone);
                void Later(LifeState body)
                {
                    if (body.Walking && Math.Abs(body.Leave - on) < .01)
                        (body.Leave, body.Arrive, body.Until) = (body.Leave + shift, body.Arrive + shift, body.Until + shift);
                }
                if (Vehicle(s.Ride) is LifeVehicle v)
                    Later(v.Body);
                foreach (var c in _creatures.Where(c => !c.Gone && c.Rider == s.Person.Id).ToList())
                {
                    Later(c.Body);
                    QueueCreature(c, c.Body.Arrive + 5 * Minute);
                }
            }
            else
                s.RideOn = s.RideOff = s.RideFrom = s.RideTo = 0;
            s.Leave = until;
            s.Arrive = until + left;
            s.Until = Math.Max(s.Until, s.Arrive + 5 * Minute);
            Queue(r, s.Arrive);
            return true;
        }

        /// <summary>
        /// The player said `words` to someone and they answered (`said`, LifeSaid.Read of the model's reply): the answer said, what they
        /// think of the player moved, the thing they told heard. Kept as a deed with the answer, so living the ledger again needs no model.
        /// </summary>
        public LifeTalk PlayerSays(string id, string words, LifeSaid said, LifeAsk ask)
        {
            if (said == null)
                return null;
            said.News = said.Tell >= 1 && said.Tell <= ask.Offered.Count ? ask.Offered[said.Tell - 1] : -1;
            return PlayerDo("say", id, words.Trim(), reply: said.ToJson());
        }

        /// <summary>
        /// What to ask a model for someone's answer to the player saying `words` now; null when they are not about. `inside`: what they have
        /// on their mind, when the residents have minds (WorldMind's MindAsks.Inside), so that they know in a talk what they thought at night.
        /// </summary>
        public LifeAsk SayAsk(string id, string words, string inside = "")
        {
            // Asleep, nobody answers.
            if (!_byId.TryGetValue(id, out var r) || r.Gone || r.State.Doing == "sleep" && !r.State.Walking)
                return null;
            var s = r.State;
            var p = s.Person;
            var kind = p.Kind.Length > 0 ? _town.Kind(p.Kind) : null;
            string name = Name(id);
            var ask = new LifeAsk { Person = id, User = words.Trim() };
            var text = new StringBuilder();
            text.Append(Tongue.F($"这是一个模拟小镇生活的游戏。{(_town.About.Length > 0 ? Tongue.F($"镇子：{_town.About}。") : "")}\n"));
            text.Append(Tongue.F($"你扮演镇上的{name}。"));
            string about = p.About.Length > 0 ? p.About : kind?.Who ?? "";
            if (about.Length > 0)
                text.Append(Tongue.F($"{Tongue.Bare(about)}。"));
            if (p.Work.Length > 0 && _town.Place(p.Work) != null)
                text.Append(Tongue.F($"平时在{PlaceName(p.Work)}干活。"));
            string nature = NatureWords(p);
            if (nature.Length > 0)
                text.Append(Tongue.F($"性子：{nature}。"));
            string voice = p.Voice.Length > 0 ? p.Voice : kind?.Voice ?? "";
            string wants = p.Wants.Length > 0 ? p.Wants : kind?.Wants ?? "";
            string never = p.Never.Length > 0 ? p.Never : kind?.Never ?? "";
            if (voice.Length > 0)
                text.Append(Tongue.F($"说话的样子：{Tongue.Bare(voice)}。"));
            if (wants.Length > 0)
                text.Append(Tongue.F($"想要：{Tongue.Bare(wants)}。"));
            if (never.Length > 0)
                text.Append(Tongue.F($"绝不：{Tongue.Bare(never)}。"));
            text.Append('\n');

            text.Append(Tongue.F($"现在是第 {DayOf(Now) + 1} 天 {LifeLog.Clock(Now)}{(HasWeather ? Tongue.F($"，外头{(Tongue.English ? WeatherAt(Now).Words : WeatherAt(Now).Words.Replace("晴", "晴着").Replace("阴", "阴着"))}") : "")}，你在{PlaceName(s.Place)}，{DoingWords(s.Doing)}。"));
            text.Append(Tongue.F($"心情{MoodWords(s.Mood)}；身上有 {s.Money:0} 文{(s.Short > .5 ? Tongue.S("，手头很紧") : s.Short > .2 ? Tongue.S("，手头有点紧") : "")}。\n"));
            text.Append(FireWords(r));

            var people = s.Bonds.Where(b => b.Key != PlayerId && _byId.ContainsKey(b.Key) && Math.Abs(b.Value.Close) >= .2)
                .OrderByDescending(b => Math.Abs(b.Value.Close)).Take(6).ToList();
            if (people.Count > 0)
                text.Append(Tongue.F($"你和镇上的人：{string.Join(Tongue.S("；"), people.Select(b => Tongue.F($"{Name(b.Key)}，{CloseWords(b.Value.Close)}{(b.Value.Why.Length > 0 ? Tongue.F($"（{b.Value.Why}）") : "")}")))}。\n"));
            // What they have in hand to sell or give (P3: words can give it).
            var goods = s.Stock.Where(kv => kv.Value >= 1 && Goods(kv.Key) != null).Select(kv => $"{Goods(kv.Key).Name} {Math.Floor(kv.Value):0}").ToList();
            if (TradeOf(id) is LifeTrade trade)
                goods.AddRange(trade.Sells.Where(g => Have(s.Stock, g) < 1 && Goods(g) != null).Select(g => Tongue.F($"{Goods(g).Name} 卖完了")));
            if (goods.Count > 0)
                text.Append(Tongue.F($"你手上的货：{string.Join(Tongue.S("、"), goods)}。\n"));
            var debts = _debts.Where(d => d.Amount > 0 && (d.Debtor == id || d.Creditor == id)).ToList();
            if (debts.Count > 0)
                text.Append(Tongue.F($"账：{string.Join(Tongue.S("；"), debts.Select(d => d.Debtor == id ? Tongue.F($"你欠{Name(d.Creditor)} {d.Amount:0} 文") : Tongue.F($"{Name(d.Debtor)}欠你 {d.Amount:0} 文")))}。\n"));
            var plans = s.Plans.Where(x => Now < x.Before).Select(PlanWords).Where(x => x.Length > 0).ToList();
            if (plans.Count > 0)
                text.Append(Tongue.F($"你心里打算：{string.Join(Tongue.S("；"), plans)}。\n"));
            var minded = OnTheirMind(id);
            if (minded.Count > 0)
                text.Append(Tongue.F($"你心里搁着、不随便跟人说的事：{string.Join(Tongue.S("；"), minded)}。\n"));

            text.Append(Tongue.F($"跟你说话的是一个外乡人，镇上的人叫他{PlayerName}。"));
            if (s.Bonds.TryGetValue(PlayerId, out var bond))
                text.Append(Tongue.F($"你对他：{CloseWords(bond.Close)}{(bond.Why.Length > 0 ? Tongue.F($"（{bond.Why}）") : "")}。"));
            else
                text.Append(Tongue.S("你以前没跟他打过交道。"));
            var met = s.Memories.Where(m => m.With == PlayerId).OrderByDescending(m => m.Time).Take(5).Select(MemoryWords).Where(x => x.Length > 0).ToList();
            if (met.Count > 0)
                text.Append(Tongue.F($"你记得：{string.Join(Tongue.S("；"), met)}。"));
            var heardOfHim = s.Heard.Where(h => h.News.A == PlayerId).OrderByDescending(h => h.Time).Take(2).Select(h => LifeLines.Tell(h.News, this, id)).ToList();
            if (heardOfHim.Count > 0)
                text.Append(Tongue.F($"你听人说过他：{string.Join(Tongue.English ? " " : "", heardOfHim)}"));
            text.Append('\n');

            var told = Offer(r);
            if (told.Count > 0)
            {
                text.Append(Tongue.S("你知道的事（愿意的话可以讲给他一件，讲了就在 tell 里写它的编号，不讲写 0）：\n"));
                for (int i = 0; i < told.Count; ++i)
                    text.Append($"{i + 1}. {LifeLines.Tell(told[i].News, this, id, PlayerName)}\n");
                ask.Offered.AddRange(told.Select(h => h.News.Id));
            }

            text.Append(PlayerTalkContext(r));
            text.Append(inside);
            // Come to them with something to say (P4): that is what this is about.
            string calledAbout = CalledAbout(id);
            if (calledAbout.Length > 0)
                text.Append(Tongue.F($"你刚才去找他，是想跟他说：{calledAbout}。\n"));
            // Come to the door they knocked at (W4).
            string opened = OpenedTo(id);
            if (opened.Length > 0)
                text.Append(opened + "\n");
            text.Append(Tongue.S("照你的性子和此刻的心情回他的话：一到三句口语，按你对他的态度称呼他。不写动作和旁白；只说这镇上有的人和事，不编造设定里没有的人、物和往事。他说的不一定是真的。\n"));
            text.Append(Tongue.S("话里能成事，世界会照你听到的记下来，所以只写明明白白的：只是问问、说说、还在商量的不算；钱和东西真给出去才算给。\n"));
            text.Append(Tongue.S("只回一个 JSON，先想清楚这一句里做了什么、说定了什么，再说话：{\"agreed\": [你们俩这一句刚刚说定的事], \"player\": [他这句话里真做了的事], \"me\": [你这回真做了的事], "));
            text.Append(Tongue.S("\"offer\": 你这一句向他提出、等他回话的事或 null, \"say\": \"你说的话\", \"mood\": \"plain、happy、angry、sad、embarrassed 或 bored，你说这话时的神情\", "));
            text.Append(Tongue.S("\"feel\": 1 或 0 或 -1（他这番话让你对他更好、不变、更差）, \"why\": \"一句理由\", \"tell\": 编号或 0}。\n"));
            text.Append(Tongue.S("做的事：{\"act\": \"pay\", \"amount\": 文数}（给钱，还账也是）、{\"act\": \"give\", \"what\": \"东西\", \"amount\": 几个, \"tab\": true 或 false}（给东西；tab 为 true 是赊给他，记在他账上）、"));
            text.Append(Tongue.F($"{{\"act\": \"promise\", \"what\": \"答应的事\", \"amount\": 答应给的文数或 0, \"days\": 几天内}}（是还已经欠着的账，what 写“还账”，不另加一笔）、{{\"act\": \"quit\"}}（不在你这儿干了，或不让他干了）{(Trading && _town.Makes.Count > 0 ? Tongue.S("、{\"act\": \"idea\", \"what\": \"试着做什么，一句\"}（只写在 me 里：他出了个主意，你真打算自己动手试着做）") : "")}{(MindDeeds ? Tongue.S("、{\"act\": \"do\", \"what\": \"要亲手去做的事，一句，不带主语\", \"at\": \"在哪儿做，地名，就在眼前写空\", \"days\": 0 今天、1 明天}（只写在 me 里：你自己拿定了主意、这就要去做的事，写了到时候你就真去做；还在问、还在想、要等别人一句话的不写）") : "")}。\n"));
            // (Free land: what a house of one's own costs, for whoever they talk of it with; as the night's ask has it.)
            if (MindDeeds && FreePlots.ToList() is List<LifePlot> plots && plots.Count > 0)
                text.Append(Tongue.F($"镇上能盖房的空地：{string.Join(Tongue.S("、"), plots.Select(x => x.Name.Length > 0 ? x.Name : x.Id))}。没有主，谁先动工归谁；付料钱 {BuildCost:0} 文就动工（料随船运来，不用找谁买、不用谁点头），之后自己和家里人去工地上干活，雨天停工，盖好了一家搬进去。\n"));
            text.Append(Tongue.S("说定的事（两边都应下了才算，先前已经说定的不再写）和提出的事：{\"what\": \"hire\", \"who\": \"he 或 me，谁干活\", \"amount\": 一天几文}、"));
            text.Append(Tongue.S("{\"what\": \"lend\", \"who\": \"he 或 me，谁借出钱\", \"amount\": 多少文, \"days\": 几天还}、{\"what\": \"apprentice\", \"who\": \"he 或 me，谁拜师学艺\"}。"));
            text.Append(Tongue.S("比如他说“我给你干活，一天三文”，你回“行，明天来”，这一句就是说定了：\"agreed\": [{\"what\": \"hire\", \"who\": \"he\", \"amount\": 3}]；"));
            text.Append(Tongue.S("你说“我先借你五文，三天还”，还等他点头，就是 \"offer\": {\"what\": \"lend\", \"who\": \"me\", \"amount\": 5, \"days\": 3}，他下一句说“好”就写进 agreed；"));
            text.Append(Tongue.F($"你把两个面包赊给他，就是 \"me\": [{{\"act\": \"give\", \"what\": \"面包\", \"amount\": 2, \"tab\": true}}]。手上没有的东西给不了。{(MindDeeds ? Tongue.S("你说“成，我今晚就去把地占下动工”，这就是自己拿定了主意，要写 \"me\": [{\"act\": \"do\", \"what\": \"付料钱，在那块空地上动工盖房\", \"at\": \"那块空地的名字\", \"days\": 0}]：嘴上说了要去做而 me 里不写，这件事就不会发生。料钱是动工时付给货船的，到时候自己会扣，不是给他，别写成 pay。") : "")}没有的写 [] 或 null。"));

            ask.System = text.ToString();
            foreach (var d in _deeds.Where(d => d.Kind == "say" && d.Who == id && d.Time <= Now && d.Reply.Length > 0).Skip(Math.Max(0, _deeds.Count(d => d.Kind == "say" && d.Who == id && d.Time <= Now && d.Reply.Length > 0) - TalkTurns)))
            {
                var before = LifeSaid.Read(d.Reply);
                if (before == null)
                    continue;
                ask.Turns.Add((true, d.Detail));
                ask.Turns.Add((false, before.ToJson()));
            }
            return ask;
        }

        /// <summary>The things someone could tell the player now, the most worth telling first (what they would bring up in a chat).</summary>
        List<LifeHeard> Offer(Resident r)
        {
            var s = r.State;
            if (s.Close(PlayerId) <= -.35)
                return new List<LifeHeard>();
            return s.Heard.Where(h => h.Told < 8 && !_player.State.Heard.Any(x => x.News == h.News) && h.News.A != PlayerId
                    && !((h.News.Kind == "quarrel" || h.News.Kind == "apology.refused" || h.News.Kind == "refused") && s.Heard.Any(x => x.News.Time > h.News.Time && Mends(x.News, h.News.A, h.News.B))))
                .OrderByDescending(h => h.News.Weight * Math.Exp(-(Now - h.News.Time) / (5 * Day)))
                .Take(Offered).ToList();
        }

        /// <summary>The player listening or saying something to someone (Perform's own, as the menu has neither).</summary>
        LifeTalk Spoken(Resident r, LifeDeed deed, double t)
        {
            var s = r.State;
            // (On their way to bed they are up.)
            if (s.Doing == "sleep" && !s.Walking)
                return null;
            string id = s.Person.Id;
            var talk = new LifeTalk { Kind = deed.Kind, A = PlayerId, B = id, Place = s.Place, Time = t, Seconds = ListenSeconds, Outcome = "ok" };
            if (deed.Kind == "listen" && deed.Detail == Staying)
            {
                if (!Pause(r, t, t + StaySeconds))
                    return null;
                talk.Stays = t + StaySeconds;
                talk.Seconds = StaySeconds;
            }
            if (_present.TryGetValue(s.Place, out var here))
                talk.Saw.AddRange(here.Where(x => x != r && x != _player && Awake(x)).Select(x => x.State.Person.Id));
            if (deed.Kind == "say")
            {
                var said = LifeSaid.Read(deed.Reply);
                if (said == null)
                    return null;
                talk.Outcome = said.Feel > 0 ? "warm" : said.Feel < 0 ? "cold" : "ok";
                // What the player said (for whoever remembers the talk).
                talk.About = deed.Detail;
                // A quarter of a real second a character, at the game's pace (six to one): long enough to read over their head.
                talk.Seconds = Math.Max(Minute, Math.Min(3 * Minute, 1.5 * said.Say.Length));
                talk.Lines.Add(new LifeLine { Who = id, Text = said.Say, Motion = said.Motion, At = 0, Seconds = talk.Seconds });
                Nudge(r, PlayerId, .06 * said.Feel, said.Feel != 0 && said.Why.Length > 0 ? said.Why : null, Acquainted);
                s.Mood = Math.Max(-1, Math.Min(1, s.Mood + .1 * said.Feel));
                s.Lonely = Math.Max(0, s.Lonely - .1);
                Remember(r, "say", PlayerId, s.Place, .3 * said.Feel, t);
                var tell = said.News >= 0 ? s.Heard.FirstOrDefault(h => h.News.Id == said.News && !_player.State.Heard.Any(x => x.News == h.News)) : null;
                if (tell != null)
                {
                    ++tell.Told;
                    talk.News = tell.News;
                    Hear(_player, tell.News, id, false, t, tell.Blames);
                }
                _last[Key("talk", PlayerId, id)] = t;
                // What was done in it, as they heard it (P3).
                if (said.Acts.Count > 0)
                    PlayerTalkActs(r, talk, said, t);
            }
            r.State.Talk = talk;
            Talks.Add(talk);
            Emit(new LifeEvent { Kind = LifeEvent.Kinds.Talk, Time = t, Seconds = talk.Seconds, Person = PlayerId, Other = id, Place = talk.Place, Doing = talk.Kind, Talk = talk });
            return talk;
        }

        static string NatureWords(LifePerson p)
        {
            var words = new List<string>();
            void Of(string trait, string high, string low)
            {
                if (!p.Nature.TryGetValue(trait, out double v))
                    return;
                if (v >= .7)
                    words.Add(high);
                else if (v <= .3)
                    words.Add(low);
            }
            Of("social", Tongue.S("爱跟人打交道"), Tongue.S("不爱跟人来往"));
            Of("talkative", Tongue.S("话多"), Tongue.S("话少"));
            Of("warm", Tongue.S("热心肠"), Tongue.S("待人冷淡"));
            Of("proud", Tongue.S("要面子"), Tongue.S("不怎么要面子"));
            Of("tact", Tongue.S("说话有分寸"), Tongue.S("说话直，不给人留情面"));
            Of("temper", Tongue.S("脾气急"), Tongue.S("脾气好"));
            Of("curious", Tongue.S("好打听事"), Tongue.S("不爱管闲事"));
            Of("diligent", Tongue.S("干活勤快"), Tongue.S("有点懒散"));
            return string.Join(Tongue.S("，"), words);
        }

        static string DoingWords(string doing)
        {
            switch (doing)
            {
                case "work": return Tongue.S("正在干活");
                case "eat": return Tongue.S("正在吃东西");
                case "drink": return Tongue.S("正在喝酒");
                case "rest": return Tongue.S("歇着");
                case "chat": return Tongue.S("跟人闲聊");
                case "walk": return Tongue.S("随便走走");
                case "pray": return Tongue.S("在做祷告");
                case "water": return Tongue.S("正提水救火");
                case "watch": return Tongue.S("正看着火");
                case "look": return Tongue.S("正看热闹");
                default: return Tongue.S("站着");
            }
        }

        public static string MoodWords(double mood) => mood >= .5 ? Tongue.S("很好") : mood >= .15 ? Tongue.S("不错") : mood > -.15 ? Tongue.S("平常") : mood > -.5 ? Tongue.S("不太好") : Tongue.S("很坏");

        public static string CloseWords(double close) =>
            close >= .6 ? Tongue.S("很亲近") : close >= .3 ? Tongue.S("处得不错") : close >= .1 ? Tongue.S("还算熟") : close > -.1 ? Tongue.S("不远不近") : close > -.35 ? Tongue.S("有点看不惯") : close > -.65 ? Tongue.S("合不来") : Tongue.S("恨透了");

        string PlanWords(LifePlan plan)
        {
            string who = plan.Who.Length > 0 ? Name(plan.Who) : "";
            switch (plan.Kind)
            {
                case "collect": return Tongue.F($"找{who}把账要回来");
                case "avoid": return Tongue.F($"躲着{who}");
                case "apologise": return Tongue.F($"去给{who}赔个不是");
                case "makeup": return Tongue.F($"去{who}那儿替{Name(plan.Other)}说和");
                case "confront": return Tongue.F($"找{who}把话说清楚{(plan.Why.Length > 0 ? Tongue.F($"（{plan.Why}）") : "")}");
                case "talk": return plan.Why.Length > 0 ? Tongue.F($"找{who}谈“{plan.Why}”") : "";
                case "accuse": return Tongue.F($"当面去问{who}（{plan.Why}）");
                case "strike": return Tongue.F($"找{who}打一架（{plan.Why}）");
                case "steal": return Tongue.F($"趁没人去拿{who}的东西，不能让人知道");
                case "spoil": return Tongue.F($"趁没人去糟蹋{who}的东西，不能让人知道");
                case "putback": return Tongue.F($"把从{who}那儿拿的悄悄放回去，不能让人知道");
                case "plant": return Tongue.F($"把拿来的东西塞进{who}家，不能让人知道");
                case "leave": return Tongue.F($"悄悄给{who}家送点东西，不让人知道");
                case "search": return Tongue.F($"去{who}家找找丢的东西（{plan.Why}）");
                case "bring": return Tongue.F($"把在家里翻出来的东西送还{who}");
                case "thank": return Tongue.F($"去谢谢{who}（{plan.Why}）");
                case "tellon": return plan.Other.Length > 0 ? Tongue.F($"去跟{who}说，丢的东西在{Name(plan.Other)}家") : Tongue.F($"把看见的告诉{who}（{plan.Why}）");
                case "hush": return Tongue.F($"找{who}要点封口的钱（{plan.Why}）");
                case "swindle": return Tongue.F($"编个急事，从{who}那儿弄点钱");
                case "ownup": return Tongue.F($"去跟{who}认错（{plan.Why}）");
                case "deed": return plan.Why.Length > 0 ? (plan.After > Now + Hour ? DayOf(plan.After) > DayOf(Now) ? Tongue.F($"明天{Phrase(plan.Why)}") : Tongue.F($"晚些{Phrase(plan.Why)}") : Tongue.F($"这就{Phrase(plan.Why)}")) + (plan.Alone ? Tongue.S("，不能让人知道") : "") : "";
                default: return "";
            }
        }

        string MemoryWords(LifeMemory m)
        {
            string when = DayOf(m.Time) == DayOf(Now) ? Tongue.S("今天") : DayOf(Now) - DayOf(m.Time) == 1 ? Tongue.S("昨天") : Tongue.F($"{DayOf(Now) - DayOf(m.Time)} 天前");
            string at = m.Place.Length > 0 ? Tongue.F($"在{PlaceName(m.Place)}") : "";
            switch (m.Kind)
            {
                case "bump": return Tongue.F($"{when}他{at}撞了你");
                case "payfor": return Tongue.F($"{when}他{at}替你还过账");
                case "say": return m.Feel > 0 ? Tongue.F($"{when}他{at}跟你说过话，说得你爱听") : m.Feel < 0 ? Tongue.F($"{when}他{at}跟你说过话，说得你不爱听") : Tongue.F($"{when}他{at}跟你说过话");
                default: return "";
            }
        }
    }
}
