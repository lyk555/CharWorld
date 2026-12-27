using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// Someone the player has come across (Docs/PlayerInWorld_Plan_20261210.md 4): whether they know their name (talked with them, or
    /// heard someone call them by it to their face), when they first and last saw them, how many times they dealt with them, and the
    /// last thing they said to the player.
    /// </summary>
    public sealed class LifeKnown
    {
        public bool Named;
        public double First, Last;
        public int Dealt;
        public string Said = "";
        public double SaidAt;
    }

    /// <summary>A line of the player's day as they know it: when, what kind (went, left, slept, waited, up, with, saw, heard), in words, and the talk it was.</summary>
    public sealed class LifeNote
    {
        public double Time;
        public string Kind = "", Text = "";
        public LifeTalk Talk;
    }

    /// <summary>
    /// The player living in the town (Docs/PlayerInWorld_Plan_20261210.md, P1): where they are, as the game says it (the body stayed in a
    /// place a while, or did something there): in the place's company, so they see and hear what goes on there and count as someone
    /// looking on, as anyone there does; a talk meant to be had alone, a debt someone would rather not ask for in front of people, waits
    /// for them to go. What the world chooses for its people is never chosen for them: nobody pairs with them in a place's turn (people
    /// coming to them is P4); their next thing is the player's. They sleep (to the morning, unless woken) and wait (to an hour, for
    /// someone to come, a place to open, the ship), and the world wakes them: what they waited for came, or something happened by them.
    /// All of it is kept as their deeds, so the world lived again does it again. With the player nowhere (no body walking), the world is
    /// as it was to the last digit.
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>The player's deeds of being somewhere ("at", detail the place: empty, on the way), sleeping, waiting (detail what for:
        /// until:&lt;seconds&gt;, who:&lt;id&gt;, open:&lt;place&gt;, ship, line: till what they sit in comes to its stop) and getting up of their own accord.</summary>
        public const string AtDeed = "at", SleepDeed = "sleep", WaitDeed = "wait", WakeDeed = "wake";

        /// <summary>Whether a deed is one of the player being somewhere, sleeping or waiting (not something done with someone).</summary>
        public static bool OwnDeed(string kind) => kind == AtDeed || kind == SleepDeed || kind == WaitDeed || kind == WakeDeed || kind == WorkDeed || kind == TryDeed || kind == TinkerDeed || kind == LetGoDeed || kind == EatDeed || kind == KnockDeed || kind == MountDeed || kind == GetDownDeed || kind == HireDeed || kind == RunOverDeed || kind == PatDeed || kind == FoundDeed || kind == ShoveDeed || kind == StandDeed || LineDeed(kind) || OutsideDeed(kind) || HandDeed(kind);

        /// <summary>The player eats of what they carry (no one else in it).</summary>
        public const string EatDeed = "eatown";

        const int PlayerDue = -99998;
        /// <summary>The longest wait: given up after it.</summary>
        const double LongestWait = 16 * Hour;

        readonly SortedDictionary<string, LifeKnown> _known = new SortedDictionary<string, LifeKnown>(StringComparer.Ordinal);
        string _playerWait = "";
        double _playerUntil = double.PositiveInfinity, _playerDueAt = double.PositiveInfinity;
        string _playerWoke = "";
        double _playerWokeAt = double.NegativeInfinity;

        /// <summary>The place the player is at ("" on the way, or nowhere).</summary>
        public string PlayerPlace => _player.Present ? _player.State.Place : "";
        /// <summary>Asleep or waiting: the game runs the clock fast until the world wakes them (PlayerWoke says why).</summary>
        public bool PlayerResting => PlayerAway || _player.State.Doing == "sleep" || _player.State.Doing == "wait" || _player.State.Doing == "work" || _player.State.Doing == "tinker";
        /// <summary>Why the player last got up or stopped waiting (empty: of their own accord), and when.</summary>
        public string PlayerWoke => _playerWoke;
        public double PlayerWokeAt => _playerWokeAt;
        /// <summary>What the player waits for (the wait deed's detail), while waiting.</summary>
        public string PlayerWaitsFor => _player.State.Doing == "wait" ? _playerWait : "";
        /// <summary>What the player is doing while they rest, in words: asleep, or waiting for what ("" when neither).</summary>
        public string RestWords => PlayerAway ? Tongue.F($"在镇外，坐下一班{LineName(_playerLine)}回来") : _player.State.Doing == "sleep" ? (_playerSleepsWell ? Tongue.S("在铺位上睡着") : Tongue.S("睡着（没有铺位）"))
            : _player.State.Doing == "wait" ? Tongue.F($"等{Awaited(_playerWait)}")
            : _player.State.Doing == "tinker" ? (_playerWait.Length > 0 ? CraftName(_playerWait) : Tongue.F($"琢磨{(_player.State.Try?.What ?? "")}"))
            : _player.State.Doing == "work" ? Tongue.F($"{(_player.Load != null ? Tongue.S("扛货") : Tongue.S("等着扛货"))}，今天扛了 {PlayerDayOf(Now).Trips} 趟")
            : "";
        /// <summary>The people the player has come across, by id.</summary>
        public IReadOnlyDictionary<string, LifeKnown> Known => _known;

        /// <summary>The player is at this place from now ("": they left it), or at a moment already lived (done when the world gets there).</summary>
        public void PlayerAt(string place, double? at = null) => PlayerDo(AtDeed, "", place ?? "", at);

        /// <summary>What the player calls someone: their name once they know it, else what they can see of them (a fisherman, the bakery's); themselves, 我.</summary>
        public string Called(string id)
        {
            if (id == PlayerId)
                return Tongue.English ? PlayerName : "我";
            if (id.Length == 0)
                return Name(id);
            if (_known.TryGetValue(id, out var k) && k.Named)
                return Name(id);
            var p = _town.Person(id);
            if (p == null)
                return Name(id);
            if (p.Kind.Length > 0 && _town.Kind(p.Kind) is LifeKind kind && kind.Name.Length > 0)
                return Tongue.F($"一个{kind.Name}");
            if (p.Work.Length > 0 && _town.Place(p.Work) is LifePlace work)
                return Tongue.F($"{(work.Name.Length > 0 ? work.Name : work.Id)}的人");
            return Tongue.S("一个镇上的人");
        }

        // ── the player's own deeds ──

        bool PlayerSelf(LifeDeed deed, double t)
        {
            if (!OwnDeed(deed.Kind))
                return false;
            PlayerNeedsTo(t);
            if (PlayerOutside(deed, t) || PlayerRides(deed, t) || PlayerLines(deed, t) || PlayerHandles(deed, t) || PlayerCraftDeed(deed, t))
                return true;
            switch (deed.Kind)
            {
                case AtDeed:
                    PlayerArrive(deed.Detail, t);
                    return true;
                case SleepDeed:
                    PlayerSleeps(t);
                    return true;
                case WaitDeed:
                    PlayerWaits(deed.Detail, t);
                    return true;
                case WakeDeed:
                    PlayerStir(t, "");
                    return true;
                case WorkDeed:
                    PlayerWorks(deed.Detail, t);
                    return true;
                case EatDeed:
                    PlayerEatsHisOwn(t);
                    return true;
                case KnockDeed:
                    PlayerKnocks(deed.Detail, t);
                    return true;
            }
            return false;
        }

        /// <summary>The player eats of what they carry (food bought): a meal.</summary>
        void PlayerEatsHisOwn(double t)
        {
            // (Working, a bite between two loads: they go on.)
            if (_player.State.Doing != "work")
                PlayerStir(t, "");
            string food = PlayerFood;
            if (food == null)
                return;
            Add(_player.State.Stock, food, -1);
            PlayerEats("eat", t);
            Emit(new LifeEvent { Kind = LifeEvent.Kinds.Do, Time = t, Person = PlayerId, Place = PlayerPlace, Doing = "eat", Other = food });
        }

        void PlayerArrive(string id, double t)
        {
            var r = _player;
            var s = r.State;
            var place = id.Length > 0 ? _town.Place(id) : null;
            if (r.Present && place != null && s.Place == place.Id)
                return;
            PlayerStir(t, "");
            if (r.Present)
            {
                string was = s.Place;
                // Walking off from whoever came up to them.
                if (_calls.Count > 0)
                    PlayerCallsEnd(t, true);
                Leave(r, t);
                Emit(new LifeEvent { Kind = LifeEvent.Kinds.Go, Time = t, Person = PlayerId, Place = "", Other = was });
            }
            s.Place = "";
            s.Doing = "";
            if (place == null || place.Gone)
                return;
            PlayerBegins(t);
            s.Place = place.Id;
            s.Spot = "";
            s.Walking = false;
            s.Inside = place.Inside;
            s.To = (double[])place.At.Clone();
            s.Leave = s.Arrive = t;
            r.Present = true;
            r.Arrived = t;
            if (!_present.TryGetValue(place.Id, out var here))
                _present[place.Id] = here = new List<Resident>();
            here.Add(r);
            Emit(new LifeEvent { Kind = LifeEvent.Kinds.Arrive, Time = t, Person = PlayerId, Place = place.Id });
            foreach (var x in here)
                if (x != r)
                    Know(x.State.Person.Id, t, false);
            // In at a door opened to them: that was what they came for.
            foreach (var c in _calls.Where(c => c.Kind == "door" && !c.Answered && here.Any(x => x.State.Person.Id == c.Who)).ToList())
                PlayerAnswers(c.Who, t);
            Arrived(r, here, t);
        }

        void PlayerSleeps(double t)
        {
            // To the morning (half past six) if that is not far off; a sleep in the day, a few hours.
            double morning = DayOf(t) * Day + 6.5 * Hour;
            if (morning <= t + 10 * Minute)
                morning += Day;
            // In a bunk paid for here: a night's rest; anywhere else, sleeping rough rests less.
            _playerSleepsWell = PlayerByBed;
            if (_playerLives)
            {
                var night = PlayerDayOf(t - 4 * Hour);
                night.Slept = _playerSleepsWell ? Tongue.S("铺位") : night.Slept.Length > 0 ? night.Slept : Tongue.S("露宿");
            }
            PlayerRest("sleep", "", morning - t <= 14 * Hour ? morning : t + 8 * Hour, t);
        }

        void PlayerWaits(string what, double t)
        {
            what ??= "";
            double until = t + LongestWait;
            if (what.StartsWith("until:", StringComparison.Ordinal) && double.TryParse(what.Substring(6), NumberStyles.Float, CultureInfo.InvariantCulture, out double at))
            {
                if (at <= t)
                    return;
                // To the hour named (two days at the most).
                until = Math.Min(at, t + 2 * Day);
            }
            else if (what.StartsWith("who:", StringComparison.Ordinal))
            {
                string who = what.Substring(4);
                if (!_byId.TryGetValue(who, out var them) || them.Gone || _player.Present && them.Present && them.State.Place == _player.State.Place && !them.State.Walking)
                    return;
            }
            else if (what.StartsWith("open:", StringComparison.Ordinal))
            {
                var place = _town.Place(what.Substring(5));
                if (place == null || place.Gone || place.OpenAt(HourOf(t)))
                    return;
                double next = t;
                while (next < t + 2 * Day && !place.OpenAt(HourOf(next)))
                    next += 5 * Minute;
                until = Math.Min(until, next);
            }
            else if (what == "ship")
            {
                if (_town.Ship == null || ShipIn(t))
                    return;
                until = Math.Min(t + 3 * Day, NextShip(t));
            }
            else if (what == LineWaits)
            {
                if (!(LineOf(_playerLine) is LifeRunLine line))
                    return;
                // (Off to the border: when it comes to its stop there is known in the next town, PlayerSits.)
                until = PlayerNext != null && LineNow(line, t) is (int stop, double _, double _) && stop >= 0 ? PlayerOver + Hour : Math.Min(t + 2 * Day, NextOf(line, t));
            }
            else
                what = "";
            PlayerRest("wait", what, until, t);
        }

        void PlayerRest(string doing, string what, double until, double t)
        {
            PlayerNeedsTo(t);
            var s = _player.State;
            s.Doing = doing;
            _playerWait = what;
            _playerUntil = until;
            PlayerQueue(until);
            Emit(new LifeEvent { Kind = LifeEvent.Kinds.Do, Time = t, Person = PlayerId, Place = PlayerPlace, Doing = doing, Other = what });
        }

        void PlayerQueue(double at)
        {
            if (!double.IsInfinity(_playerDueAt))
                _queue.Remove((_playerDueAt, PlayerDue));
            _playerDueAt = at;
            if (!double.IsInfinity(at))
                _queue.Add((at, PlayerDue));
        }

        /// <summary>The player gets up, or stops waiting (why: what woke them; empty, of their own accord).</summary>
        void PlayerStir(double t, string why)
        {
            // (Out of town nothing here wakes them.)
            if (!PlayerResting || PlayerAway)
                return;
            PlayerNeedsTo(t);
            if (_player.State.Doing == "tinker")
                PlayerTinkered(t);
            PlayerWage(t);
            PlayerPutsDown(t);
            var s = _player.State;
            string was = s.Doing;
            // Of their own accord: up, or done waiting.
            string said = why.Length > 0 ? why : was == "sleep" ? Tongue.S("起来了") : was == "work" ? Tongue.S("不干了") : was == "tinker" ? Tongue.S("放下手里的活") : Tongue.S("不等了");
            s.Doing = "";
            _playerWait = "";
            _playerUntil = double.PositiveInfinity;
            PlayerQueue(double.PositiveInfinity);
            _playerWoke = why;
            _playerWokeAt = t;
            Emit(new LifeEvent { Kind = LifeEvent.Kinds.Do, Time = t, Person = PlayerId, Place = PlayerPlace, Doing = "up", Other = said });
            // Up: they see who is there.
            if (_player.Present && _present.TryGetValue(s.Place, out var here))
                foreach (var x in here)
                    if (x != _player)
                        Know(x.State.Person.Id, t, false);
        }

        // The end of the player's sleep or wait came.
        void PlayerDueNow(double t)
        {
            _playerDueAt = double.PositiveInfinity;
            PlayerNeedsTo(t);
            // Working: the trip's end (or another look for a load).
            if (_player.State.Doing == "work")
            {
                if ((_playerWait == "job" ? PlayerJobGoesOn(t) : PlayerWorkGoesOn(t)) is string done)
                    PlayerStir(t, done);
                return;
            }
            if (!PlayerResting || t < _playerUntil)
                return;
            if (PlayerAway)
            {
                PlayerBack(t);
                return;
            }
            string what = _playerWait;
            string why = _player.State.Doing == "tinker" ? (what.Length == 0 ? Tongue.S("今天就试到这儿") : Tongue.S("料用完了，或者手酸了，歇一歇")) : _player.State.Doing == "sleep" ? (HourOf(t) >= 5 && HourOf(t) < 9 ? Tongue.S("天亮了") : Tongue.S("睡醒了"))
                : what.StartsWith("until:", StringComparison.Ordinal) ? Tongue.S("到点了")
                : what.StartsWith("open:", StringComparison.Ordinal) ? Tongue.F($"{PlaceName(what.Substring(5))}开门了")
                : what == "ship" ? (ShipIn(t) ? Tongue.F($"{ShipWord}到了") : Tongue.F($"没等到{ShipWord}"))
                : what == LineWaits ? Tongue.S("到站了")
                : what.StartsWith("who:", StringComparison.Ordinal) ? Tongue.F($"没等到{Called(what.Substring(4))}")
                : Tongue.S("等够了");
            PlayerStir(t, why);
        }

        // Someone came to where the player is: seen; the one they wait for.
        void PlayerSees(Resident r, double t)
        {
            var s = _player.State;
            if (!_player.Present || r.State.Place != s.Place)
                return;
            if (s.Doing == "wait" && _playerWait == "who:" + r.State.Person.Id)
            {
                PlayerStir(t, Tongue.F($"{Called(r.State.Person.Id)}来了"));
                return;
            }
            if (Awake(_player))
                Know(r.State.Person.Id, t, false);
        }

        // A fire the player is near enough to see (or, asleep, near enough to be woken by: the noise, the shouting), as anyone is.
        void PlayerAlarm(List<LifeBlaze> open, HashSet<LifeBlaze> plumes, HashSet<LifeBlaze> shouted, SortedDictionary<string, List<GenerationGame.WorldCells.CellPart>> burning, double t)
        {
            if (!_player.Present)
                return;
            var s = _player.State;
            bool asleep = s.Doing == "sleep";
            foreach (var blaze in open)
            {
                if (_playerFires.Contains(blaze.News))
                    continue;
                double far = double.PositiveInfinity;
                foreach (var p in burning[blaze.Building])
                    far = Math.Min(far, (p.Mx - s.To[0]) * (p.Mx - s.To[0]) + (p.My - s.To[1]) * (p.My - s.To[1]) + (p.Mz - s.To[2]) * (p.Mz - s.To[2]));
                far = Math.Sqrt(far);
                bool sees = !asleep && (far <= (s.Inside ? 25 : 60) || !s.Inside && far <= PlumeReach && plumes.Contains(blaze))
                            || asleep && (far <= 20 && t - blaze.Began >= 10 * Minute || far <= ShoutReach && shouted.Contains(blaze));
                if (!sees)
                    continue;
                _playerFires.Add(blaze.News);
                var news = _news.FirstOrDefault(n => n.Id == blaze.News);
                if (news != null)
                    Hear(_player, news, "", true, t, "");
                PlayerStir(t, Tongue.S("失火了"));
            }
        }

        readonly HashSet<int> _playerFires = new HashSet<int>();

        /// <summary>The player comes across someone (named: they heard their name, or dealt with them).</summary>
        void Know(string id, double t, bool named)
        {
            if (id.Length == 0 || id == PlayerId || _town.Person(id) == null)
                return;
            if (!_known.TryGetValue(id, out var k))
                _known[id] = k = new LifeKnown { First = t };
            k.Last = Math.Max(k.Last, t);
            k.Named |= named;
        }

        // A talk the player was in, saw, or (asleep or waiting where it was) was woken by.
        void PlayerSaw(LifeTalk talk)
        {
            double t = talk.Time;
            if (talk.A == PlayerId || talk.B == PlayerId)
            {
                string other = talk.Partner(PlayerId);
                Know(other, t, true);
                // Someone came to them (asking for what is due): a wait ends.
                if (talk.A != PlayerId && PlayerResting)
                    PlayerStir(t, talk.Kind == "deed" ? PlayerWords(talk) : Tongue.F($"{Called(talk.A)}找你说话"));
                if (_known.TryGetValue(other, out var k))
                {
                    ++k.Dealt;
                    LastSaid(k, talk, t);
                }
                return;
            }
            if (talk.Saw.Contains(PlayerId))
            {
                // Called by their name to their face, they are known by it.
                foreach (string id in new[] { talk.A, talk.B })
                    Know(id, t, Named(talk, id));
                if (PlayerResting && Loud(talk))
                    PlayerStir(t, PlayerWords(talk));
                return;
            }
            // Asleep where something loud goes on: woken by it.
            if (PlayerResting && _player.Present && talk.Place == _player.State.Place && Loud(talk) && !talk.Secret)
                PlayerStir(t, Tongue.F($"被吵醒了：{PlayerWords(talk)}"));
        }

        // What came of a talk of the player's (agreed, done, or not done), as they would tell it.
        string Agreed(LifeTalk x) =>
            Self((x.Agreements.Count > 0 ? Tongue.F($"：{string.Join(Tongue.S("，"), x.Agreements)}") : "") + (x.Problems.Count > 0 ? Tongue.F($"（{string.Join(Tongue.S("；"), x.Problems)}）") : ""));

        // (In English the whole of it is turned to "I" at the end: PlayerWords.)
        static string Self(string text) => Tongue.English ? text : text.Replace(PlayerName, "我");

        // Something going on by them that stops a wait or wakes a sleeper: a quarrel, a debt asked for, a deed done, someone run into.
        static bool Loud(LifeTalk talk) =>
            talk.Outcome == "quarrel" || talk.Kind == "collect" || talk.Kind == "confront" || talk.Kind == "deed" || talk.Kind == "bump" && talk.Notable;

        /// <summary>A talk as the player would tell it: people as they call them (themselves 我); what they did, from their side.</summary>
        public string PlayerWords(LifeTalk x) => Tongue.English ? Tongue.Line(Tongue.Me(PlayerTells(x), PlayerName)) : PlayerTells(x);

        string PlayerTells(LifeTalk x)
        {
            string a = Called(x.A), b = Called(x.B), n = x.Amount.ToString("0");
            switch (x.Kind)
            {
                case "greet":
                    return x.Outcome == "cold" ? Tongue.F($"{a}跟{b}打招呼，{b}爱理不理") : Tongue.F($"{a}跟{b}打了个招呼");
                case "snub":
                    return Tongue.F($"{a}不理{b}");
                case "chat":
                    return x.Outcome == "told" && x.News != null ? (x.A == PlayerId ? Tongue.F($"跟{b}闲聊，{b}说起一件事") : Tongue.F($"{a}跟{b}说起：{LifeLines.Tell(x.News, this, x.A, b)}"))
                        : x.A == PlayerId ? Tongue.F($"跟{b}闲聊了几句") : Tongue.F($"{a}和{b}聊了几句");
                case "buy":
                case "credit":
                {
                    if (x.A != PlayerId)
                        return x.Kind == "credit" ? LifeLog.Describe(x, this, Called, false) : Tongue.F($"{a}在{b}那儿买东西");
                    var parts = (x.Detail ?? "").Split(':');
                    string what = parts[0] == "eat" ? Tongue.S("吃了一顿") : parts[0] == "drink" ? Tongue.S("喝了一杯") : Tongue.F($"买了{(parts.Length > 1 ? Goods(parts[1])?.Name ?? parts[1] : Tongue.S("东西"))}");
                    return x.Outcome == "soldout" ? Tongue.F($"想在{b}那儿{(parts[0] == "eat" ? Tongue.S("吃一顿") : parts[0] == "drink" ? Tongue.S("喝一杯", "to") : Tongue.S("买东西", "to"))}，卖完了")
                        : x.Outcome == "refused" ? Tongue.F($"想在{b}那儿赊，{b}不肯")
                        : x.Kind == "credit" ? Tongue.F($"在{b}那儿{what}，赊着，{n} 文") : Tongue.F($"在{b}那儿{what}，{n} 文");
                }
                case "lodge":
                    return x.Outcome == "refused" ? Tongue.F($"想在{b}那儿赊个铺位，{b}不肯") : Tongue.F($"在{b}那儿租了个铺位，{n} 文");
                case "sell":
                    return Tongue.F($"把{Goods(x.Detail)?.Name ?? x.Detail}卖给{b}，{n} 文");
                case "collect" when x.B == PlayerId:
                    return Tongue.F($"{a}来讨账：{n} 文，说好的日子到了");
                case "repay" when x.B == PlayerId:
                    return Tongue.F($"{a}还了我 {n} 文{(x.Outcome == "paid" ? Tongue.S("，还清了") : "")}");
                case "message":
                    return Tongue.F($"{a}给我带话：{Called(x.Detail)}{x.About}");
                case KnockDeed:
                    return Tongue.F($"敲了{DoorOf(x)}的门，没人应");
                case "door":
                    return x.Outcome == "refused" ? Tongue.F($"敲了{DoorOf(x)}的门，{a}隔着门说{(x.About.Length > 0 ? x.About : Tongue.S("不方便"))}，没开")
                        : x.Outcome == "ignored" ? Tongue.F($"{a}开了门，我没说话，{a}又关上了")
                        : x.Outcome == "woke" ? Tongue.F($"敲了{DoorOf(x)}的门，把{a}吵醒了，{a}来开了门")
                        : Tongue.F($"敲了{DoorOf(x)}的门，{a}来开了门");
                case "approach":
                    return x.Outcome == "ignored" ? Tongue.F($"{a}来找我说话，我没理") : x.Outcome == "left" ? Tongue.F($"{a}来找我说话，我走开了") : Tongue.F($"{a}来找我，有话说：{x.About}");
                case "remind":
                    return Tongue.F($"{a}问我答应的事：{x.About}");
                case "borrow":
                    return x.Outcome == "refused" ? Tongue.F($"想向{b}借点钱，{b}不肯") : Tongue.F($"向{b}借了钱{Agreed(x)}");
                case "askwork":
                    return x.Outcome == "refused" ? Tongue.F($"问{b}有没有活，{b}说不缺人") : Tongue.F($"问{b}有没有活{Agreed(x)}");
                case "quit":
                    return Tongue.F($"不在{b}那儿干了");
                case "repay":
                    return x.A == PlayerId ? Tongue.F($"还了{b} {n} 文{(x.Outcome == "paid" ? Tongue.S("，还清了") : "")}") : LifeLog.Describe(x, this, Called, false);
                case "collect":
                    return x.A == PlayerId ? (x.Outcome == "begged" ? Tongue.F($"向{b}讨 {n} 文，{b}求再宽限几天") : Tongue.F($"向{b}讨账，{b}还了 {n} 文{(x.Outcome == "paid" ? Tongue.S("，清了") : "")}")) : LifeLog.Describe(x, this, Called, false);
                case "tell":
                    return Tongue.F($"{a}跟{b}说了件听来的事");
                case "listen":
                    return Tongue.F($"{b}站住听{a}说话");
                case "say":
                    return Tongue.F($"{a}跟{b}说了几句{Agreed(x)}");
                case "bump":
                    return Tongue.F($"{a}{(x.Outcome == "again" ? Tongue.S("又") : "")}撞了{b}");
                case "payfor":
                    return Tongue.F($"{a}替{b}还了欠{Called(x.News?.Origin ?? "")}的 {n} 文");
                case "apologise":
                    return x.Outcome == "accepted" ? Tongue.F($"{a}给{b}赔不是，{b}接受了") : x.Outcome == "refused" ? Tongue.F($"{a}给{b}赔不是，{b}不领情") : Tongue.F($"{a}给{b}赔不是");
                case "deed":
                    // What a mind meant and the world did (P4): in its own words, the player in them as 我.
                    return (x.Outcome == "failed" ? Tongue.F($"{a}想{x.About}，没成") : Tongue.F($"{a}{x.About}", "deed")) is var done && Tongue.English ? done : done.Replace(PlayerName, "我");
                default:
                    return LifeLog.Describe(x, this, Called, false);
            }
        }

        // ── the player's day, as they know it ──

        /// <summary>
        /// The player's day as they know it (Docs/PlayerInWorld_Plan_20261210.md 4, "today"), in order: where they went, slept and waited,
        /// what they did with whom and was done with them, what they saw going on where they were (not greetings and purchases), what
        /// they were told; people as the player calls them. From what the world keeps (its last days).
        /// </summary>
        public List<LifeNote> PlayerDay(int day)
        {
            var notes = new List<LifeNote>();
            foreach (var e in Events)
            {
                if (e.Person != PlayerId || DayOf(e.Time) != day || e.Kind == LifeEvent.Kinds.Talk || e.Kind == LifeEvent.Kinds.Met)
                    continue;
                string text = e.Kind == LifeEvent.Kinds.Arrive ? Tongue.F($"到了{PlaceName(e.Place)}")
                    : e.Kind == LifeEvent.Kinds.Go ? Tongue.F($"离开{PlaceName(e.Other)}")
                    : e.Doing == "sleep" ? Tongue.F($"{(e.Place.Length > 0 ? Tongue.F($"在{PlaceName(e.Place)}") : Tongue.S("在路边"))}睡下")
                    : e.Doing == "wait" ? Tongue.F($"等{Awaited(e.Other)}")
                    : e.Doing == "work" ? Tongue.F($"在{PlaceName(e.Place)}{(e.Other == "job" ? Tongue.S("干活") : Tongue.S("扛货"))}", "then")
                    : e.Doing == "tinker" ? Tongue.F($"在{PlaceName(e.Place)}{(e.Other.Length > 0 ? CraftName(e.Other) : Tongue.S("琢磨东西"))}", "craft")
                    : e.Doing == "craft" ? e.Other
                    : e.Doing == "eat" ? Tongue.F($"吃了带着的{(Goods(e.Other)?.Name ?? e.Other)}")
                    : e.Doing == "up" ? (e.Other.Length > 0 ? e.Other : Tongue.S("起来了"))
                    : "";
                if (text.Length > 0)
                    notes.Add(new LifeNote { Time = e.Time, Kind = e.Kind == LifeEvent.Kinds.Arrive ? "went" : e.Kind == LifeEvent.Kinds.Go ? "left" : e.Doing, Text = text });
            }
            // What was told them in a talk of their own is in that talk's words.
            var toldThem = new HashSet<(double, string)>();
            foreach (var x in Talks)
            {
                if (DayOf(x.Time) != day)
                    continue;
                bool mine = x.A == PlayerId || x.B == PlayerId;
                // Not every greeting, purchase and word passed between others: what went on of note, and news told.
                if (!mine && (!x.Saw.Contains(PlayerId) || x.Kind == "greet" || x.Kind == "snub" || x.Kind == "buy" || x.Kind == "chat" && x.Outcome != "told"))
                    continue;
                if (mine)
                    toldThem.Add((x.Time, x.Partner(PlayerId)));
                notes.Add(new LifeNote { Time = x.Time, Kind = mine ? "with" : "saw", Text = PlayerWords(x), Talk = x });
            }
            foreach (var h in Player.Heard)
            {
                if (DayOf(h.Time) != day || h.From.Length == 0 && h.Saw && h.News.Kind != "fire" && h.News.Kind != "happen" || toldThem.Contains((h.Time, h.From)))
                    continue;
                string said = LifeLines.Tell(h.News, this, h.From, PlayerName);
                notes.Add(new LifeNote { Time = h.Time, Kind = "heard", Text = h.From.Length > 0 ? Tongue.F($"听{Called(h.From)}说：{said}") : said });
            }
            return notes.OrderBy(n => n.Time).ToList();
        }

        string Awaited(string what) =>
            what.StartsWith("until:", StringComparison.Ordinal) && double.TryParse(what.Substring(6), NumberStyles.Float, CultureInfo.InvariantCulture, out double at) ? Tongue.F($"到 {LifeLog.Clock(at)}")
            : what.StartsWith("who:", StringComparison.Ordinal) ? Tongue.F($"{Called(what.Substring(4))}来")
            : what.StartsWith("open:", StringComparison.Ordinal) ? Tongue.F($"{PlaceName(what.Substring(5))}开门")
            : what == "ship" ? Tongue.F($"{ShipWord}来")
            : what == LineWaits ? Tongue.S("到站")
            : "";
    }
}
