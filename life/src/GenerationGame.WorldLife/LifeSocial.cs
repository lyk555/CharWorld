using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// The ledger's people dealing with each other (Docs/LivingWorld_Plan_20261128.md 7.3, 7.4, L3), all by rules, no model:
    /// <list type="bullet">
    /// <item>While two or more are awake in one place, every few minutes the place has a turn: a purchase owed is settled first (paid,
    /// put on the tab, or refused), then the pair with the best-scored talk deals with each other, if it scores enough. The talks:
    /// greet (or snub someone they can't stand), chat (and pass on something heard), collect a debt, repay one, apologise, make it up
    /// between two others (paying part of a debt for one of them), or have it out with someone.</item>
    /// <item>A talk changes the two (how close they are, their mood, money, debts, what they mean to do) and everyone else there saw it:
    /// each remembers it and knows it as news, blaming whoever they are less close to. News goes round in chats, each teller's way.</item>
    /// <item>What people mean to do (plans) moves them: they go to find whom they mean to deal with, keep away from whom (and where)
    /// they avoid, leave when that person comes, go off alone when upset.</item>
    /// <item>The player is one more person in it (PlayerChoices, PlayerDo, PlayerBumped): the same talks, the same consequences, kept as
    /// deeds so the ledger can be lived again the same way.</item>
    /// </list>
    /// </summary>
    public sealed partial class LifeWorld
    {
        public const string PlayerId = "player";
        public static string PlayerName => Tongue.S("外乡人");

        double[] _placeNext;
        readonly List<LifeDebt> _debts = new List<LifeDebt>();
        readonly List<LifeNews> _news = new List<LifeNews>();
        readonly Dictionary<string, double> _last = new Dictionary<string, double>(StringComparer.Ordinal);
        readonly List<LifeDeed> _deeds = new List<LifeDeed>();
        readonly Resident _player;
        long _turns;

        /// <summary>Who owes whom now; what has gone round; every talk so far; what the player did.</summary>
        public IReadOnlyList<LifeDebt> Debts => _debts;
        public IReadOnlyList<LifeNews> News => _news;
        /// <summary>The talks (a state keeps the last few days' of them: LifeSaving).</summary>
        [LifeNotSaved] public readonly List<LifeTalk> Talks = new List<LifeTalk>();
        public IReadOnlyList<LifeDeed> Deeds => _deeds;
        /// <summary>The player as the town knows them: their coins, what they have heard.</summary>
        public LifeState Player => _player.State;

        /// <summary>Coins an hour of work brings: what the code says (wage, less cost), else, for someone with work, a little (a keeper's
        /// trade is mostly with people who are not in the town: sailors, carters).</summary>
        double WageOf(LifePerson p) => p.Wage > 0 || p.Cost > 0 || p.Work.Length == 0 ? p.Wage : .6;

        // ── what the code sowed ──

        void Sow(double t)
        {
            foreach (var b in _town.Bonds)
                if (_byId.TryGetValue(b.From, out var from) && _byId.ContainsKey(b.To))
                    from.State.Bonds[b.To] = new LifeBond { Close = b.Close, Base = b.Close, Why = b.Why };
            foreach (var d in _town.Debts)
                if (_byId.ContainsKey(d.Debtor) && _byId.ContainsKey(d.Creditor))
                    _debts.Add(new LifeDebt { Debtor = d.Debtor, Creditor = d.Creditor, Amount = d.Amount, Why = d.Why, Since = t - 10 * Day });
            foreach (var k in _town.Knows)
                if (_byId.TryGetValue(k.Who, out var who) && _byId.ContainsKey(k.About))
                {
                    var news = NewNews("rumour", k.Who, k.About, "", t, 0, .7, k.Bad, k.Text);
                    news.Origin = k.Who;
                    who.State.Heard.Add(new LifeHeard { News = news, From = "", Time = t, Blames = k.Bad ? k.About : "" });
                }
            foreach (var p in _town.Plans)
                if (_byId.TryGetValue(p.Who, out var who))
                    who.State.Plans.Add(new LifePlan { Kind = p.Kind, Who = p.Target, Other = p.Other, Why = p.Why, After = t });
        }

        // ── arriving: purchases, the avoided, the place's turns ──

        void Arrived(Resident r, List<Resident> here, double t)
        {
            var s = r.State;
            var place = _town.Place(s.Place);
            if (place == null)
                return;
            if (_watches.Count > 0)
                WatchSees(r, place.Id, t, null);
            Crosses(r, place, here, t);
            if (s.Why == LifeWhy.Seek && s.Plans.Any(p => p.Kind == "search" && p.Place == place.Id))
                Searches(r, place, here, t);
            if (s.Why == LifeWhy.Creep)
            {
                AtTheirs(r, place, here, t);
                // (Come for a deed of their mind's: there for it, however long the way was.)
                if (Hiding(r)?.Place == place.Id && r.Next < t + 6 * Minute)
                    Queue(r, t + 6 * Minute);
            }
            if (s.Doing == "fuel")
                BuyWood(r, place, here, t);
            else if (s.Why == LifeWhy.Useful)
                BuyUseful(r, place, t);
            else if (s.Why == LifeWhy.Sell)
                r.Refused["sell:" + DayOf(t)] = t + Day;
            else if (UsesAny && _madeGoods.Count > 0 && Awake(r))
                BuyUseful(r, place, t);
            if (!r.Served && s.Why != LifeWhy.Useful && s.Why != LifeWhy.Sell && Charge(place, s.Doing) > 0 && !(r.Refused.TryGetValue(place.Id, out double refused) && refused > t) && place.Keeper != s.Person.Id && place.Id != s.Person.Work && place.Id != s.Person.Home && place.Id != HomeOf(s.Person))
                r.ToPay = place.Id;
            // Whoever avoids the one who just came, and is not at home or at work, goes.
            foreach (var x in here)
                if (x != r && Avoids(x, s.Person.Id, t) && x.State.Place != x.State.Person.Home && x.State.Place != x.State.Person.Work && !x.State.Walking)
                {
                    x.Fleeing = true;
                    Queue(x, t + (1 + 2 * Hash(x.Index, _turns, r.Index, 80)) * Minute);
                }
            if (here.Count(Awake) >= 2 || Trading && _town.Ship?.At == place.Id && ShipIn(t))
                Turn(place, t + (1 + 2 * Noise(r, 81)) * Minute);
            // Come to do something here (a deed of their mind's): the place's turn comes for it, alone or not.
            else if (Awake(r) && DeedDueHere(place, new[] { r }, t) is double due && !double.IsInfinity(due))
                Turn(place, Math.Max(due, t + Minute));
        }

        static bool Awake(Resident r) => !r.State.Walking && r.State.Doing != "sleep" && r.AtSea.Length == 0;

        void Turn(LifePlace place, double at)
        {
            int i = _town.Places.IndexOf(place);
            if (i < 0 || _placeNext[i] <= at)
                return;
            if (!double.IsInfinity(_placeNext[i]))
                _queue.Remove((_placeNext[i], -1 - i));
            _placeNext[i] = at;
            _queue.Add((at, -1 - i));
        }

        /// <summary>Something else due at this time: a place's turn (-1 - place), the weather turning (WeatherDue), or a deed of the
        /// player's (-100001 - deed).</summary>
        void Due(int index, double t)
        {
            if (index == WeatherDue)
            {
                WeatherTurns(t);
                return;
            }
            if (index == FireDue)
            {
                FireTurnWatch.Start();
                FireTurnNow(t);
                FireTurnWatch.Stop();
                return;
            }
            if (index <= -100001)
            {
                var deed = _deeds[-100001 - index];
                Perform(deed, t);
                return;
            }
            if (index == LivesDue)
            {
                LivesTurn(t);
                return;
            }
            if (index == RulesDue)
            {
                RulesNowDue(t);
                return;
            }
            if (index == RuleHourDue)
            {
                RuleHour(t);
                return;
            }
            if (index == PlayerDue)
            {
                PlayerDueNow(t);
                return;
            }
            if (_watches.Count > 0)
                WatchesEnd(t);
            int i = -1 - index;
            _placeNext[i] = double.PositiveInfinity;
            var place = _town.Places[i];
            if (!_present.TryGetValue(place.Id, out var here))
                return;
            // Those with buckets at a fire here have no time to talk or trade.
            var awake = here.Where(x => Awake(x) && x.State.Doing != "water").ToList();
            // A deed someone came here to do: the referee rules on it first (the world waits: FinishDeed gives the place its next turn).
            if (HandDeedHere(place, awake, t))
                return;
            if (awake.Count < 2)
            {
                // Alone, with a deed to do here later: the place's turn then.
                double due = DeedDueHere(place, awake, t + Minute);
                if (!double.IsInfinity(due))
                    Turn(place, due);
                // Alone at the quay with the ship in: still selling to it.
                if (Trading && awake.Count == 1)
                {
                    Market(place, awake, new HashSet<Resident>(), t);
                    if (_town.Ship?.At == place.Id && ShipIn(t))
                        Turn(place, t + 20 * Minute);
                }
                return;
            }
            // The noise of this turn: of this place at this minute, so what happens elsewhere (or a deed of the player's somewhere else)
            // does not shift it.
            _turns = (long)Math.Floor(t / Minute) * 1024 + i;
            var busy = new HashSet<Resident>(awake.Where(x => x.State.Talk != null && x.State.Talk.Time + x.State.Talk.Seconds > t || WaitsOnPlayer(x, t)));
            // Goods change hands first (the ship, catches sold, traders restocking), then purchases: with the keeper (or, trading, someone
            // who sells it here) there, paid or put on the tab; without, paid if they can.
            Market(place, awake, busy, t);
            // Someone come to the player (P4: paying back, word left, something to say), or what the player owes or promised, its day
            // come, asked for (P3).
            if (!PlayerApproached(place, awake, busy, t))
                PlayerReminded(place, awake, busy, t);
            var keeper = awake.FirstOrDefault(x => x.State.Person.Id == place.Keeper);
            foreach (var buyer in awake.Where(x => x.ToPay == place.Id && !busy.Contains(x)).ToList())
            {
                var seller = Trading ? SellerAt(place, awake, buyer.State.Doing, busy) ?? (keeper != null && !busy.Contains(keeper) ? keeper : null) : keeper;
                if (Trading && seller == null)
                {
                    buyer.ToPay = "";
                    continue;
                }
                if (seller != null && !busy.Contains(seller))
                {
                    Buy(buyer, seller, place, t);
                    busy.Add(buyer);
                    busy.Add(seller);
                }
                else if (keeper != null && !busy.Contains(keeper))
                {
                    Buy(buyer, keeper, place, t);
                    busy.Add(buyer);
                    busy.Add(keeper);
                }
                else if (keeper == null)
                {
                    double price = Price(place, buyer.State.Doing);
                    if (buyer.State.Money >= price && _byId.TryGetValue(place.Keeper, out var owner))
                    {
                        buyer.State.Money -= price;
                        owner.State.Money += price;
                    }
                    buyer.ToPay = "";
                }
            }
            // Then the best talks, a pair at a time; nothing else starts while two are having it out here.
            for (int round = 0; round < 3; ++round)
            {
                if (awake.Any(x => x.State.Talk != null && x.State.Talk.On(t) && x.State.Talk.Outcome == "quarrel"))
                    break;
                string kind = null;
                Resident a = null, b = null;
                double top = .55;
                for (int i1 = 0; i1 < awake.Count; ++i1)
                    for (int i2 = 0; i2 < awake.Count; ++i2)
                    {
                        var x = awake[i1];
                        var y = awake[i2];
                        // The player looks on (counted among those who see it), but is not paired by the world: what they do is theirs.
                        if (x == y || busy.Contains(x) || busy.Contains(y) || x == _player || y == _player)
                            continue;
                        int seen = awake.Count - 2;
                        foreach (var (k, score) in Options(x, y, place, seen, t))
                        {
                            double v = score + (Hash(x.Index, _turns, y.Index * 31 + k.Length, 82) - .5) * .3;
                            if (v > top)
                            {
                                top = v;
                                kind = k;
                                a = x;
                                b = y;
                            }
                        }
                    }
                if (kind == null)
                    break;
                busy.Add(a);
                busy.Add(b);
                // Theirs to say: the world stops here until the minds have spoken (Finish).
                if (Minded != null && SpokenKinds.Contains(kind) && Minded(kind, a.State.Person.Id, b.State.Person.Id))
                {
                    Hand(kind, a, b, place, awake, t);
                    break;
                }
                Deal(kind, a, b, place, awake, t);
                if (a.State.Talk.Outcome == "quarrel")
                    break;
            }
            Turn(place, t + (6 + 10 * Hash(awake[0].Index, _turns, 0, 83)) * Minute);
        }

        // ── what one could do with another now, and how much they would ──

        IEnumerable<(string Kind, double Score)> Options(Resident a, Resident b, LifePlace place, int seen, double t)
        {
            var sa = a.State;
            string me = sa.Person.Id, you = b.State.Person.Id;
            var p = sa.Person;
            double close = sa.Close(you);
            bool knows = sa.Bonds.ContainsKey(you);
            bool greeted = Since("greet", me, you, t) < 8 * Hour;
            bool together = Since("talk", me, you, t) < 25 * Minute;

            foreach (var plan in sa.Plans)
            {
                if (plan.Who != you || t < plan.After || t > plan.Before)
                    continue;
                if (plan.Kind == "apologise")
                    yield return ("apologise", 1.1 - .12 * seen);
                else if (plan.Kind == "makeup")
                    yield return ("makeup", 1.15);
                else if (plan.Kind == "confront")
                    yield return ("confront", .55 + .5 * p.Trait("temper") - .35 * p.Trait("tact") + .1 * seen + (sa.Doing == "drink" ? .2 : 0));
                else if (plan.Kind == "talk")
                    // Rather alone: a crowd holds it back a while, but not for ever (a keeper is never without one).
                    yield return ("talk", 1.05 - (plan.Alone ? Math.Min(.3, .1 * seen) : 0));
                // What was done to them, or by them, or what they saw (LifeWrongs).
                else if (plan.Kind == "accuse")
                    yield return ("accuse", 1.05 + .2 * p.Trait("temper") - .1 * p.Trait("tact") * Math.Min(4, seen));
                else if (plan.Kind == "strike")
                    yield return ("strike", .85 + .35 * p.Trait("temper") + (sa.Doing == "drink" ? .2 : 0));
                else if (plan.Kind == "tellon" || plan.Kind == "ownup" || plan.Kind == "swindle" || plan.Kind == "bring" || plan.Kind == "thank")
                    yield return (plan.Kind, 1.1 - .08 * Math.Min(4, seen));
                else if (plan.Kind == "hush" && seen <= 2)
                    yield return ("hush", 1.1 - .15 * seen);
            }
            if (together)
                yield break;

            if (!greeted)
            {
                if (close <= -.35)
                    yield return ("snub", .6 + .3 * -close);
                else if (knows)
                    yield return ("greet", .45 + .35 * p.Trait("social") + .2 * close - (b.State.Mood < -.4 ? .5 : 0));
                else
                    yield return ("greet", .15 + .45 * p.Trait("social") * p.Trait("warm"));
                yield break;
            }

            // Collecting: how much they need it against how much they mind doing it in front of people (less with a few drinks).
            var debt = Debt(you, me);
            if (debt != null && debt.Amount >= 3 && t >= debt.Promised && t - debt.Asked >= 1.5 * Day && !Avoids(a, you, t))
            {
                double tact = p.Trait("tact");
                if (sa.Doing == "drink" && t - a.Arrived > 40 * Minute)
                    tact *= .4;
                double shame = seen == 0 ? 0 : tact * (.55 + .2 * Math.Min(seen, 4));
                yield return ("collect", Urgency(a, debt, t) - shame);
            }
            var owed = Debt(me, you);
            if (owed != null && sa.Money >= Math.Min(owed.Amount, 3) + 2 && close > -.45 && (sa.Money >= owed.Amount + 2 || owed.Promised > t - 2 * Day))
                yield return ("repay", 1.0);

            // At work they talk only with whoever works there too, or with customers where serving is the work.
            bool working = sa.Doing == "work" && !(place.Kind == "tavern" || place.Kind == "market" || place.Kind == "bakery" || place.Kind == "shop")
                && b.State.Person.Work != sa.Person.Work;
            if (!working && close > -.25 && Since("chat", me, you, t) > 45 * Minute)
            {
                double tell = Tellable(a, b) != null ? .15 * p.Trait("talkative") : 0;
                yield return ("chat", .8 * sa.Lonely + .25 * p.Trait("social") + .45 * close + .2 * p.Trait("talkative") - .3 + tell - (sa.Mood < -.3 ? .3 : 0));
            }
        }

        double Urgency(Resident a, LifeDebt debt, double t) =>
            .2 + .6 * a.State.Short + .35 * Math.Min(1.5, (t - Math.Max(debt.Since, debt.Asked)) / (10 * Day)) + Math.Min(.3, debt.Amount / 60) + .15 * Plan(a, "collect", debt.Debtor);

        double Since(string kind, string a, string b, double t) =>
            _last.TryGetValue(Key(kind, a, b), out double at) ? t - at : double.PositiveInfinity;

        static string Key(string kind, string a, string b) => string.CompareOrdinal(a, b) < 0 ? kind + "|" + a + "|" + b : kind + "|" + b + "|" + a;

        double Plan(Resident r, string kind, string who) => r.State.Plans.Any(p => p.Kind == kind && p.Who == who) ? 1 : 0;

        double Owes(string debtor, string creditor) => Debt(debtor, creditor)?.Amount ?? 0;

        LifeDebt Debt(string debtor, string creditor) => _debts.FirstOrDefault(d => d.Debtor == debtor && d.Creditor == creditor && d.Amount > 0);

        bool Avoids(Resident r, string who, double t) => r.State.Plans.Any(p => p.Kind == "avoid" && p.Who == who && t < p.Before);

        // ── dealing ──

        void Deal(string kind, Resident a, Resident b, LifePlace place, List<Resident> awake, double t)
        {
            var talk = new LifeTalk { Kind = kind, A = a.State.Person.Id, B = b.State.Person.Id, Place = place.Id, Time = t };
            talk.Saw.AddRange(awake.Where(x => x != a && x != b).Select(x => x.State.Person.Id));
            switch (kind)
            {
                case "greet": Greet(talk, a, b, t); break;
                case "snub": Snub(talk, a, b, t); break;
                case "chat": Chat(talk, a, b, t); break;
                case "collect": Collect(talk, a, b, place, t); break;
                case "repay": Repay(talk, a, b, t); break;
                case "apologise": Apologise(talk, a, b, t); break;
                case "makeup": Makeup(talk, a, b, t); break;
                case "confront": Quarrel(talk, a, b, place, t, null); break;
                case "talk": SpeaksOf(talk, a, b, place, t); break;
                case "accuse": Accuse(talk, a, b, place, t); break;
                case "strike": Strikes(talk, a, b, place, awake, t); break;
                case "tellon": TellsOn(talk, a, b, t); break;
                case "hush": Hushes(talk, a, b, t); break;
                case "swindle": Swindles(talk, a, b, t); break;
                case "ownup": OwnsUp(talk, a, b, t); break;
                case "bring": Brings(talk, a, b, t); break;
                case "thank": Thanks(talk, a, b, t); break;
            }
            Record(talk, a, b, t);
        }

        void Record(LifeTalk talk, Resident a, Resident b, double t)
        {
            _last[Key("talk", talk.A, talk.B)] = t;
            a.State.Talk = talk;
            if (b != null)
                b.State.Talk = talk;
            // Said by the minds: their own words stand.
            if (!talk.Spoken)
                Lines(talk);
            Talks.Add(talk);
            Emit(new LifeEvent { Kind = LifeEvent.Kinds.Talk, Time = t, Seconds = talk.Seconds, Person = talk.A, Other = talk.B, Place = talk.Place, Doing = talk.Kind, Talk = talk });
        }

        void Greet(LifeTalk talk, Resident a, Resident b, double t)
        {
            talk.Seconds = Minute;
            talk.Outcome = b.State.Close(a.State.Person.Id) <= -.35 ? "cold" : "ok";
            _last[Key("greet", talk.A, talk.B)] = t;
            if (!a.State.Bonds.ContainsKey(talk.B))
                talk.Outcome = "met";
            Nudge(a, talk.B, .02, null, Acquainted);
            if (talk.Outcome != "cold")
                Nudge(b, talk.A, .02, null, Acquainted);
        }

        void Snub(LifeTalk talk, Resident a, Resident b, double t)
        {
            talk.Seconds = .5 * Minute;
            talk.Outcome = "snub";
            // The first in a while is worth a line; after that it is how things are between them.
            talk.Notable = Since("snub", talk.A, talk.B, t) > 3 * Day;
            _last[Key("snub", talk.A, talk.B)] = t;
            _last[Key("greet", talk.A, talk.B)] = t;
            Nudge(b, talk.A, -.05, null);
            b.State.Mood -= .1;
            Sour(b, talk.A, 1, Tongue.S("见了不理"), t);
        }

        void Chat(LifeTalk talk, Resident a, Resident b, double t)
        {
            talk.Seconds = (4 + 5 * Hash(a.Index, _turns, b.Index, 84)) * Minute;
            talk.Outcome = "ok";
            _last[Key("chat", talk.A, talk.B)] = t;
            foreach (var (x, y) in new[] { (a, b), (b, a) })
            {
                Nudge(x, y.State.Person.Id, .025 + .03 * x.State.Person.Trait("warm"), null, Acquainted);
                x.State.Lonely = Math.Max(0, x.State.Lonely - .25);
                x.State.Mood = Math.Min(1, x.State.Mood + .05);
            }
            // Something heard, passed on (by the more talkative more often).
            var tell = Tellable(a, b);
            if (tell != null && Hash(a.Index, _turns, b.Index, 85) < .35 + .55 * a.State.Person.Trait("talkative"))
            {
                ++tell.Told;
                talk.News = tell.News;
                talk.Outcome = "told";
                talk.Notable = tell.News.Weight >= .6;
                Hear(b, tell.News, a.State.Person.Id, false, t, tell.Blames);
            }
        }

        /// <summary>News heard longer ago than this is not told any more (its worth, weight by five days' decay, is below what is told).</summary>
        const double Stale = 15 * Day;

        /// <summary>Whether someone has heard this news: looked for among what they heard since it happened (they cannot have heard it before).</summary>
        static bool HasHeard(LifeState s, LifeNews n)
        {
            for (int i = s.Heard.Count - 1; i >= 0; --i)
            {
                var x = s.Heard[i];
                if (x.News == n)
                    return true;
                if (x.Time < n.Time)
                    return false;
            }
            return false;
        }

        /// <summary>Whether this news is of two people making up (an apology taken, someone making it up between them).</summary>
        static bool Mends(LifeNews n, string x, string y) =>
            n.Kind == "apology" && (n.A == x && n.B == y || n.A == y && n.B == x)
            || n.Kind == "makeup" && (n.B == x && n.Origin == y || n.B == y && n.Origin == x);

        /// <summary>The thing most worth telling `b` that `a` knows and `b` does not; not of `b` themselves, unless `a` is close enough to warn them.</summary>
        LifeHeard Tellable(Resident a, Resident b)
        {
            string you = b.State.Person.Id;
            LifeHeard best = null;
            double top = .12;
            // Newest first, and nothing older than Stale (it is not worth telling by then: below). How much it is worth is reckoned
            // first (cheap); only what would be told is looked for among what b has heard, and among what a has heard since.
            for (int i = a.State.Heard.Count - 1; i >= 0; --i)
            {
                var h = a.State.Heard[i];
                var n = h.News;
                if (Now - h.Time > Stale)
                    break;
                if (h.Told >= 8 || n.Kind == "saw" && (b == _player || !WouldTell(a, b, n)))
                    continue;
                bool about = n.Kind != "saw" && (n.A == you || n.B == you || n.Origin == you);
                if (about && !(n.Bad && n.B == you && a.State.Close(you) >= .3 && n.Origin != you))
                    continue;
                double v = n.Weight * Math.Exp(-(Now - n.Time) / (5 * Day)) * (about ? 1.2 : 1);
                // Newest first: of two worth the same, the older (as when it went oldest first).
                if (!(v > top || v == top && best != null))
                    continue;
                if (HasHeard(b.State, n))
                    continue;
                // Settled since, as far as the teller knows (they heard the two made up): old news, not told.
                if ((n.Kind == "quarrel" || n.Kind == "apology.refused" || n.Kind == "refused") && a.State.Heard.Any(x => x.News.Time > n.Time && Mends(x.News, n.A, n.B)))
                    continue;
                top = v;
                best = h;
            }
            return best;
        }

        void Collect(LifeTalk talk, Resident a, Resident b, LifePlace place, double t)
        {
            var debt = Debt(talk.B, talk.A);
            talk.Amount = debt.Amount;
            talk.Notable = true;
            debt.Asked = t;
            _last[Key("chat", talk.A, talk.B)] = t;
            if (Denies(talk, a, b, place, debt, t))
                return;
            var sb = b.State;
            int seen = talk.Saw.Count;
            if (sb.Money >= debt.Amount)
            {
                Collected(talk, a, b, place, t, debt.Amount, 0, false);
                return;
            }
            if (sb.Money >= 4)
            {
                Collected(talk, a, b, place, t, Math.Floor(sb.Money - 2), 3, false);
                return;
            }
            // Nothing to pay with: they beg time, or, pressed in front of people, flare up.
            double anger = .6 * sb.Person.Trait("temper") + .4 * sb.Person.Trait("proud") + .14 * seen - .3 * sb.Mood - .3 * sb.Close(talk.A) + .1 * (talk.Amount / 20)
                + .5 * (Hash(b.Index, _turns, a.Index, 86) - .5);
            Collected(talk, a, b, place, t, 0, 2 + 2 * Hash(b.Index, _turns, a.Index, 87), anger > .8);
        }

        /// <summary>
        /// How a debt asked for went, however it was decided (the rules, or the two minds): paid in full, part of it (the rest promised in
        /// `days`), nothing (time begged, `days` of it), or it flared into a quarrel.
        /// </summary>
        void Collected(LifeTalk talk, Resident a, Resident b, LifePlace place, double t, double paid, double days, bool flare)
        {
            var debt = Debt(talk.B, talk.A);
            int seen = talk.Saw.Count;
            if (flare)
            {
                Quarrel(talk, a, b, place, t, debt);
                return;
            }
            paid = Math.Max(0, Math.Min(Math.Min(paid, b.State.Money), debt.Amount));
            if (paid >= debt.Amount - 1e-9)
            {
                Pay(b, a, debt, debt.Amount);
                talk.Outcome = "paid";
                talk.Seconds = 3 * Minute;
                Nudge(a, talk.B, .08, Tongue.S("把账还清了"));
                talk.News = NewNews("paid", talk.B, talk.A, talk.Place, t, talk.Amount, .4);
                Witnessed(talk, t);
                return;
            }
            if (paid > 0)
            {
                Pay(b, a, debt, paid);
                talk.Outcome = "part";
                talk.Amount = paid;
                talk.Seconds = 4 * Minute;
                debt.Promised = t + Math.Max(1, days) * Day;
                return;
            }
            talk.Outcome = "begged";
            talk.Seconds = 4 * Minute;
            debt.Promised = t + Math.Max(1, days) * Day;
            if (seen > 0)
                Sour(b, talk.A, 1 + .5 * Math.Min(seen, 6), Tongue.S("当着人上门讨账"), t);
            Nudge(a, talk.B, -.06, Tongue.S("欠账不还"));
            Nudge(b, talk.A, -.03 - .05 * seen, Tongue.S("上门讨账"));
            b.State.Mood -= .15 + .1 * seen;
            Remember(a, "collect.begged", talk.B, talk.Place, -.2, t);
            Remember(b, "collect.begged", talk.A, talk.Place, -.3, t);
        }

        /// <summary>
        /// Having it out (over a debt, or with someone they hold something against): both fall out, everyone there saw it; whoever
        /// was shamed in front of people keeps away from that one, and the place, for days; the warmer of them may come to apologise
        /// later; whoever is close to both may try to make it up between them.
        /// </summary>
        void Quarrel(LifeTalk talk, Resident a, Resident b, LifePlace place, double t, LifeDebt debt)
        {
            // Whoever saw it and is close to (or set against) one of the two has something to make of it, now (with minds).
            foreach (string id in talk.Saw)
                if (_byId.TryGetValue(id, out var w) && Math.Max(Math.Abs(w.State.Close(talk.A)), Math.Abs(w.State.Close(talk.B))) >= .4)
                    React(id, Tongue.F($"看见{Name(talk.A)}和{Name(talk.B)}在{PlaceName(talk.Place)}吵起来了"), Math.Abs(w.State.Close(talk.A)) >= Math.Abs(w.State.Close(talk.B)) ? talk.A : talk.B, talk.Place, t);
            talk.Outcome = "quarrel";
            talk.Notable = true;
            talk.Seconds = (6 + 4 * Hash(a.Index, _turns, b.Index, 88)) * Minute;
            int seen = talk.Saw.Count;
            string why = debt != null ? Tongue.S("为欠账吵过") : Tongue.S("当面吵过");
            Nudge(a, talk.B, -(.3 + .2 * a.State.Person.Trait("temper")), why);
            Nudge(b, talk.A, -(.3 + .2 * b.State.Person.Trait("temper")) - .05 * seen, why);
            Sour(a, talk.B, 2 + 3 * a.State.Person.Trait("temper"), why, t);
            Sour(b, talk.A, 3 + 3 * b.State.Person.Trait("temper") + .5 * Math.Min(seen, 6), why, t);
            a.State.Mood = Math.Max(-1, a.State.Mood - .5);
            b.State.Mood = Math.Max(-1, b.State.Mood - .6 - .05 * seen);
            a.State.Plans.RemoveAll(p => p.Kind == "confront" && p.Who == talk.B);
            if (debt != null)
                debt.Promised = t + 4 * Day;
            talk.News = NewNews("quarrel", talk.A, talk.B, talk.Place, t, debt?.Amount ?? 0, .95);
            // What it was over, if something was done to one of them that both know of: it is no secret after this.
            if (debt == null && OpenWrongs(t).FirstOrDefault(x => x.Known > 0 && (x.To == talk.A && x.By == talk.B || x.To == talk.B && x.By == talk.A)) is LifeWrong over)
            {
                over.Faced = t;
                talk.News.Wrong = over.Id;
                talk.News.Text = WrongWords(over);
                ComesOut(over, t, place.Id, "", null, talk.News);
            }
            _last[Key("quarrel", talk.A, talk.B)] = t;
            Remember(a, "quarrel", talk.B, talk.Place, -.7, t);
            Remember(b, "quarrel", talk.A, talk.Place, -.8, t);
            // Shamed in front of people: keeps away from them, and from here, for days.
            double days = 4 + 4 * Hash(b.Index, _turns, a.Index, 89);
            b.State.Plans.Add(new LifePlan { Kind = "avoid", Who = talk.A, Place = seen >= 2 && place.Id != b.State.Person.Work ? place.Id : "", After = t, Before = t + days * Day, Why = why });
            if (debt == null)
                a.State.Plans.Add(new LifePlan { Kind = "avoid", Who = talk.B, After = t, Before = t + (days - 1.5) * Day, Why = why });
            // The warmer and less proud may come round, in a day or two.
            foreach (var (x, y) in new[] { (a, b), (b, a) })
            {
                var px = x.State.Person;
                // The one owed, who only asked for what was theirs, is less minded to (but may: it was in front of people).
                double will = (px.Trait("warm") - .7 * px.Trait("proud") + .15) * (debt != null && x == a ? .4 : 1);
                if (Hash(x.Index, _turns, y.Index, 90) < will)
                    x.State.Plans.Add(new LifePlan { Kind = "apologise", Who = y.State.Person.Id, After = t + (1 + 1.5 * Hash(x.Index, _turns, y.Index, 91)) * Day, Before = t + 8 * Day, Why = Tongue.S("那天吵过") });
            }
            Witnessed(talk, t);
            // The one shamed leaves soon after.
            if (seen >= 2 && b.State.Place != b.State.Person.Work)
            {
                b.Fleeing = true;
                Queue(b, t + talk.Seconds + Minute);
            }
        }

        void Repay(LifeTalk talk, Resident a, Resident b, double t)
        {
            var debt = Debt(talk.A, talk.B);
            double amount = Math.Min(debt.Amount, Math.Floor(a.State.Money - 2));
            Pay(a, b, debt, amount);
            talk.Amount = amount;
            talk.Seconds = 3 * Minute;
            talk.Notable = true;
            talk.Outcome = debt.Amount <= 0 ? "paid" : "part";
            Nudge(b, talk.A, debt.Amount <= 0 ? .15 : .06, debt.Amount <= 0 ? Tongue.S("把账还清了") : null);
            Nudge(a, talk.B, .04, null);
            if (debt.Amount <= 0)
            {
                talk.News = NewNews("paid", talk.A, talk.B, talk.Place, t, amount, .45);
                Witnessed(talk, t);
                Remember(b, "paid", talk.A, talk.Place, .4, t);
            }
            else
                debt.Promised = t + 3 * Day;
        }

        void Apologise(LifeTalk talk, Resident a, Resident b, double t)
        {
            var pb = b.State.Person;
            double since = Last("quarrel", talk.A, talk.B, t);
            double yes = .25 + .4 * pb.Trait("warm") + .35 * b.State.Close(talk.A) + .15 * Math.Min(3, since / Day) - .3 * pb.Trait("proud") + .3 * (Hash(b.Index, _turns, a.Index, 92) - .5);
            Apologised(talk, a, b, t, yes > .3);
        }

        /// <summary>An apology taken or not, however it was decided.</summary>
        void Apologised(LifeTalk talk, Resident a, Resident b, double t, bool taken)
        {
            var plan = a.State.Plans.FirstOrDefault(p => p.Kind == "apologise" && p.Who == talk.B) ?? new LifePlan { Kind = "apologise", Who = talk.B, Tries = 1 };
            talk.Seconds = 4 * Minute;
            talk.Notable = true;
            if (taken)
            {
                talk.Outcome = "accepted";
                Reconcile(a, b, Tongue.S("赔过不是"), t);
                talk.News = NewNews("apology", talk.A, talk.B, talk.Place, t, 0, .6);
                Witnessed(talk, t);
                Remember(a, "apologise.accepted", talk.B, talk.Place, .5, t);
                Remember(b, "apologise.accepted", talk.A, talk.Place, .4, t);
            }
            else
            {
                talk.Outcome = "refused";
                Nudge(a, talk.B, -.05, null);
                a.State.Mood -= .25;
                Sour(a, talk.B, 1, Tongue.S("赔不是被顶回来"), t);
                a.State.Plans.Remove(plan);
                if (plan.Tries < 1)
                    a.State.Plans.Add(new LifePlan { Kind = "apologise", Who = talk.B, After = t + 2 * Day, Before = t + 8 * Day, Tries = plan.Tries + 1, Why = plan.Why });
                talk.News = NewNews("apology.refused", talk.A, talk.B, talk.Place, t, 0, .6);
                Witnessed(talk, t);
                Remember(a, "apologise.refused", talk.B, talk.Place, -.5, t);
            }
        }

        double Last(string kind, string a, string b, double t)
        {
            for (int i = Talks.Count - 1; i >= 0; --i)
            {
                var x = Talks[i];
                if ((x.Outcome == kind || x.Kind == kind) && (x.A == a && x.B == b || x.A == b && x.B == a))
                    return t - x.Time;
            }
            return 3 * Day;
        }

        /// <summary>Two who fell out are on terms again: closer, no longer avoiding each other, no more apologising due.</summary>
        void Reconcile(Resident a, Resident b, string why, double t)
        {
            string x = a.State.Person.Id, y = b.State.Person.Id;
            WrongsMended(x, y, t);
            if (EdgeOnly(a, b, why, t))
                return;
            _last[Key("mended", x, y)] = t;
            // On speaking terms again at least, whatever it was before.
            foreach (var (r, other) in new[] { (a, y), (b, x) })
            {
                double close = r.State.Close(other);
                Nudge(r, other, Math.Max(.35, .1 - close), why, Mended);
            }
            a.State.Mood = Math.Min(1, a.State.Mood + .3);
            b.State.Mood = Math.Min(1, b.State.Mood + .3);
            a.State.Plans.RemoveAll(p => (p.Kind == "avoid" || p.Kind == "apologise" || p.Kind == "confront") && p.Who == y);
            b.State.Plans.RemoveAll(p => (p.Kind == "avoid" || p.Kind == "apologise" || p.Kind == "confront") && p.Who == x);
            foreach (var r in _people)
                r.State.Plans.RemoveAll(p => p.Kind == "makeup" && (p.Who == x && p.Other == y || p.Who == y && p.Other == x));
        }

        /// <summary>
        /// Someone close to both of two who fell out goes to one of them (the one owed, if it was a debt) and speaks for the other; if
        /// they are warm and have the coins, they pay part of the debt for them. It softens the one spoken to; the other may then come
        /// to apologise, or they are on terms again outright.
        /// </summary>
        void Makeup(LifeTalk talk, Resident c, Resident target, double t)
        {
            var plan = c.State.Plans.First(p => p.Kind == "makeup" && p.Who == talk.B);
            var debt = Debt(plan.Other, talk.B);
            double part = debt != null && c.State.Money >= 4 && c.State.Person.Trait("warm") >= .6 ? Math.Min(debt.Amount, Math.Floor(c.State.Money - 2)) : 0;
            var o = _byId[plan.Other];
            double pay = part;
            var pt0 = target.State.Person;
            double yes = .35 + .35 * pt0.Trait("warm") + .3 * target.State.Close(c.State.Person.Id) + .1 * Math.Min(3, Last("quarrel", talk.B, plan.Other, t) / Day)
                - .25 * pt0.Trait("proud") + (pay > 0 ? .2 : 0) + .3 * (Hash(target.Index, _turns, c.Index, 93) - .5);
            MadeUp(talk, c, target, t, pay, yes > .45);
        }

        /// <summary>Someone speaking for another: what they paid of the other's debt, and whether the one spoken to softened.</summary>
        void MadeUp(LifeTalk talk, Resident c, Resident target, double t, double pay, bool softened)
        {
            var plan = c.State.Plans.First(p => p.Kind == "makeup" && p.Who == talk.B);
            string other = plan.Other;
            var o = _byId[other];
            talk.Seconds = 6 * Minute;
            talk.Notable = true;
            c.State.Plans.Remove(plan);
            var debt = Debt(other, talk.B);
            if (debt != null && pay > 0)
            {
                double part = Math.Max(0, Math.Min(Math.Min(debt.Amount, pay), c.State.Money));
                c.State.Money -= part;
                target.State.Money += part;
                debt.Amount -= part;
                talk.Amount = part;
                Nudge(target, other, .12, null);
                Nudge(o, c.State.Person.Id, .2, Tongue.S("替我还过账"));
            }
            var pt = target.State.Person;
            talk.Detail = other;
            if (softened)
            {
                talk.Outcome = "softened";
                if (!EdgeOnly(target, o, Tongue.S("有人说和过"), t))
                {
                    Nudge(target, other, .25, Tongue.S("有人说和过"), Mended);
                    Nudge(o, talk.B, .12, null, Mended);
                }
                target.State.Plans.RemoveAll(p => p.Kind == "avoid" && p.Who == other);
                foreach (var p in o.State.Plans.Where(p => p.Kind == "avoid" && p.Who == talk.B))
                    p.Before = Math.Min(p.Before, t + .5 * Day);
                // Whoever was not the one owed (or the less proud) goes to make it right, soon.
                var (sorry, to) = debt != null ? (o, target) : pt.Trait("proud") < o.State.Person.Trait("proud") ? (target, o) : (o, target);
                // Whoever was spoken to and softened owes no apology now.
                to.State.Plans.RemoveAll(p => p.Kind == "apologise" && p.Who == sorry.State.Person.Id);
                if (!sorry.State.Plans.Any(p => p.Kind == "apologise" && p.Who == to.State.Person.Id))
                    sorry.State.Plans.Add(new LifePlan { Kind = "apologise", Who = to.State.Person.Id, After = t + .2 * Day, Before = t + 6 * Day, Why = Tongue.S("有人说和") });
                talk.News = NewNews("makeup", c.State.Person.Id, talk.B, talk.Place, t, talk.Amount, .55);
                talk.News.Origin = other;
                Witnessed(talk, t);
                Remember(c, "makeup.softened", talk.B, talk.Place, .3, t);
            }
            else
            {
                talk.Outcome = "refused";
                Nudge(target, c.State.Person.Id, -.04, null);
                if (plan.Tries < 1)
                    c.State.Plans.Add(new LifePlan { Kind = "makeup", Who = talk.B, Other = other, After = t + 1.5 * Day, Before = t + 7 * Day, Tries = 1, Why = plan.Why });
                Remember(c, "makeup.refused", talk.B, talk.Place, -.2, t);
            }
        }

        void Buy(Resident buyer, Resident keeper, LifePlace place, double t)
        {
            buyer.ToPay = "";
            string doing = buyer.State.Doing;
            bool goodsSold = Trading && TradeOf(keeper.State.Person.Id) != null;
            // Shopping for the larder: a few meals' worth, paid (no tab for that).
            if (goodsSold && doing == "shop")
            {
                StockUp(buyer, keeper, place, t);
                return;
            }
            string goods = goodsSold ? Wanted(keeper, doing) : null;
            double price = goodsSold ? Charge(place, doing) : Price(place, doing);
            var talk = new LifeTalk { Kind = "buy", A = buyer.State.Person.Id, B = keeper.State.Person.Id, Place = place.Id, Time = t, Seconds = 1.5 * Minute, Amount = price };
            if (_present.TryGetValue(place.Id, out var here))
                talk.Saw.AddRange(here.Where(x => x != buyer && x != keeper && Awake(x)).Select(x => x.State.Person.Id));
            if (goodsSold && goods == null)
            {
                // Sold out: nothing to be had here today.
                talk.Outcome = "soldout";
                talk.Notable = doing == "eat";
                buyer.State.Mood = Math.Max(-1, buyer.State.Mood - .1);
                buyer.Refused[place.Id] = t + .4 * Day;
                Queue(buyer, t + 2 * Minute);
                Record(talk, buyer, keeper, t);
                return;
            }
            if (buyer.State.Money >= price)
            {
                buyer.State.Money -= price;
                keeper.State.Money += price;
                talk.Outcome = "ok";
                ShortMeasure(keeper, buyer, place, t);
                Nudge(keeper, talk.A, .01, null);
                if (goods != null)
                {
                    Add(keeper.State.Stock, goods, -1);
                    buyer.Served = true;
                    HomeForSmall(buyer, keeper, place, t);
                }
            }
            else
            {
                // On the tab: if the keeper trusts them and the tab is not already too long.
                talk.Kind = "credit";
                var debt = Debt(talk.A, talk.B);
                double owed = debt?.Amount ?? 0;
                double limit = 4 + 26 * keeper.State.Person.Trait("warm") * Math.Max(0, keeper.State.Close(talk.A) + .5) - 8 * keeper.State.Short - 10 * buyer.State.Shame;
                if (owed + price <= limit)
                {
                    talk.Outcome = "ok";
                    if (debt == null)
                        _debts.Add(debt = new LifeDebt { Debtor = talk.A, Creditor = talk.B, Since = t, Why = Why(place) });
                    debt.Amount += price;
                    talk.Notable = owed == 0;
                    if (goods != null)
                    {
                        Add(keeper.State.Stock, goods, -1);
                        buyer.Served = true;
                        TabForSmall(buyer, keeper, debt, limit);
                    }
                }
                else
                {
                    talk.Outcome = "refused";
                    talk.Notable = true;
                    buyer.Refused[place.Id] = t + (2 + Hash(buyer.Index, _turns, keeper.Index, 99)) * Day;
                    buyer.State.Mood -= .3 + .05 * talk.Saw.Count;
                    Nudge(buyer, talk.B, -.1, Tongue.S("不肯再赊"));
                    Sour(buyer, talk.B, 1.5, Tongue.S("不肯再赊"), t);
                    talk.News = NewNews("refused", talk.B, talk.A, place.Id, t, owed, .35);
                    Witnessed(talk, t);
                    Remember(buyer, "credit.refused", talk.B, place.Id, -.5, t);
                    if (buyer.State.Place != buyer.State.Person.Work)
                    {
                        buyer.Fleeing = true;
                        Queue(buyer, t + talk.Seconds + Minute);
                    }
                }
            }
            Record(talk, buyer, keeper, t);
        }

        static string Why(LifePlace place) => place.Kind == "bakery" ? Tongue.S("赊的面包") : place.Kind == "tavern" ? Tongue.S("赊的酒饭") : Tongue.S("赊的东西");

        /// <summary>What it costs (coins) to do this at a place that sells it; 0: nothing is sold for it.</summary>
        static double Price(LifePlace place, string doing)
        {
            if (place.Keeper.Length == 0)
                return 0;
            switch (place.Kind)
            {
                case "bakery": return doing == "eat" || doing == "shop" ? 1 : 0;
                case "tavern": return doing == "eat" ? 3 : doing == "drink" ? 2 : 0;
                case "food": return doing == "eat" ? 2 : 0;
                case "shop": case "market": return doing == "shop" ? 2 : 0;
                default: return 0;
            }
        }

        void Pay(Resident from, Resident to, LifeDebt debt, double amount)
        {
            from.State.Money -= amount;
            to.State.Money += amount;
            debt.Amount -= amount;
        }

        // ── news, memories, bonds ──

        LifeNews NewNews(string kind, string a, string b, string place, double t, double amount, double weight, bool bad = false, string text = "")
        {
            var n = new LifeNews { Id = _news.Count + 1, Kind = kind, A = a, B = b, Place = place, Time = t, Amount = amount, Weight = weight, Bad = bad, Text = text, Goods = _newsOf };
            _news.Add(n);
            return n;
        }

        /// <summary>The two in it know it as having been there; everyone else there saw it and remembers it.</summary>
        void Witnessed(LifeTalk talk, double t)
        {
            var n = talk.News;
            foreach (string id in new[] { talk.A, talk.B })
                if (_byId.TryGetValue(id, out var x) && !HasHeard(x.State, n))
                    x.State.Heard.Add(new LifeHeard { News = n, Time = t, Saw = true, Blames = id == n.A ? n.B : n.A });
            foreach (string id in talk.Saw)
                if ((id == PlayerId ? _player : _byId.TryGetValue(id, out var y) ? y : null) is Resident w)
                {
                    Hear(w, n, "", true, t, "");
                    Remember(w, "saw." + talk.Kind + "." + talk.Outcome, talk.A + "," + talk.B, talk.Place, -.1, t);
                }
        }

        /// <summary>
        /// Someone comes to know a piece of news (saw it, or was told it by `from`, who blamed `told`): whom they blame is whoever they
        /// are clearly less close to, else the teller's way of telling it; they think less of whoever they blame. Hearing something bad
        /// said of themselves, they hold it against whoever said it first and mean to have it out with them. Someone close to both of
        /// two who quarrelled means to make it up between them.
        /// </summary>
        void Hear(Resident h, LifeNews n, string from, bool saw, double t, string told)
        {
            var s = h.State;
            if (HasHeard(s, n))
                return;
            string me = s.Person.Id;
            string blames = "";
            bool two = n.Kind == "quarrel" || n.Kind == "refused" || n.Kind == "apology.refused";
            if (n.Kind == "rumour")
                blames = !n.Bad ? "" : s.Close(n.B) > .45 && n.Origin != "" ? n.Origin : n.B;
            else if (two)
            {
                // Whom they are closer to, and a little for the one in the right: a debt is a debt.
                double bias = s.Close(n.A) - s.Close(n.B) + (n.Kind == "quarrel" && n.Amount > 0 ? .12 : 0) + (Wrong(n.Wrong) is LifeWrong over ? over.By == n.B ? .3 : -.3 : 0);
                if (Math.Abs(bias) > .15)
                    blames = bias > 0 ? n.B : n.A;
                else if (told.Length > 0 && s.Close(from) > -.1)
                    blames = told;
                else
                    blames = Hash(h.Index, n.Id, 0, 94) < .5 ? n.A : n.B;
            }
            s.Heard.Add(new LifeHeard { News = n, From = from, Time = t, Saw = saw, Blames = blames });
            // The player knows it; what they make of it is theirs.
            if (h == _player || HearsOfWrong(h, n, from, t))
                return;
            if (blames.Length > 0 && blames != me)
                Nudge(h, blames, -(n.Kind == "quarrel" ? .08 : .05) * (saw ? 1 : .8), null);
            // The player's name goes round too: paying someone's debt is talked of well, running into people not.
            if (n.Kind == "payfor" && me != n.B)
                Nudge(h, PlayerId, .08 + .1 * Math.Max(0, s.Close(n.B)), Tongue.S("替人还过账"));
            else if (n.Kind == "bump" && me != n.B)
                Nudge(h, PlayerId, -.03 - .05 * Math.Max(0, s.Close(n.B)), null);
            else if (!two && n.Kind != "rumour" && n.Wrong <= 0 && n.A != me && n.A != PlayerId)
                Nudge(h, n.A, .03, null);
            if (n.Goods.Length > 0)
                HearsOfCraft(h, n, t, from);
            // Something bad said of them: they hold it against whoever started it.
            if (n.Kind == "rumour" && n.Bad && n.B == me && n.Origin.Length > 0 && n.Origin != me && _byId.TryGetValue(n.Origin, out var origin))
            {
                Nudge(h, n.Origin, -.4, Tongue.S("在背后说我"));
                Sour(h, n.Origin, 4, Tongue.S("在背后说我"), t);
                s.Mood = Math.Max(-1, s.Mood - .45);
                if (!s.Plans.Any(p => p.Kind == "confront" && p.Who == n.Origin))
                    s.Plans.Add(new LifePlan { Kind = "confront", Who = n.Origin, After = t, Before = t + 5 * Day, Why = Tongue.S("在背后说我") });
                Remember(h, "heard.said", n.Origin, "", -.6, t);
                if (Wrong(n.Wrong) is LifeWrong said && said.Kind == "slander" && said.Known <= 0)
                {
                    said.Noticed = said.Known = t;
                    said.From = from;
                }
                // With minds: what they do about it is theirs to say, now.
                React(me, Tongue.F($"{(from.Length > 0 ? Tongue.F($"听{Name(from)}说，") : Tongue.S("听人说，"))}{Name(n.Origin)}在背后说你：{n.Text}"), n.Origin, s.Place, t);
            }
            // Close to both who fell out: means to make it up between them.
            if ((n.Kind == "quarrel" || n.Kind == "blow") && me != n.A && me != n.B && s.Close(n.A) >= .25 && s.Close(n.B) >= .25 && s.Person.Trait("warm") >= (n.Kind == "blow" ? .65 : .5)
                && Since("mended", n.A, n.B, t) > t - n.Time
                && !_people.Any(r => r.State.Plans.Any(p => p.Kind == "makeup" && (p.Other == n.A || p.Other == n.B) && (p.Who == n.A || p.Who == n.B))))
            {
                var debt = Debt(n.B, n.A) ?? Debt(n.A, n.B);
                string target = debt != null ? debt.Creditor : s.Close(n.A) < s.Close(n.B) ? n.A : n.B;
                string other = target == n.A ? n.B : n.A;
                s.Plans.Add(new LifePlan { Kind = "makeup", Who = target, Other = other, After = t + (.6 + .8 * Hash(h.Index, n.Id, 0, 95)) * Day, Before = t + 8 * Day, Why = Tongue.S("两边都熟") });
            }
        }

        /// <summary>Greetings and chats bring people no closer than this; more takes something done for them (or kin from the start).</summary>
        const double Acquainted = .6;
        /// <summary>Making up brings two who fell out no closer than this.</summary>
        const double Mended = .7;

        /// <summary>
        /// Thinking it over at night, by rules (Docs/LivingWorld_Plan_20261128.md 7.5, without a model): once a day each person's grudges
        /// cool a little (not one from the last two days); someone who fell out with someone some days ago and has calmed down may make up
        /// their mind to go and apologise, the warmer and less proud sooner. Plans run out.
        /// </summary>
        void Reflect(Resident r, double t)
        {
            var s = r.State;
            var p = s.Person;
            // What they meant to say to the player and found no chance to: word left with someone (P4).
            LeaveWord(r, t);
            foreach (var late in s.Plans.Where(x => x.Aim > 0 && t > x.Before))
                AimDid(r, late.Aim, Tongue.F($"想着{(late.Kind == "talk" ? Tongue.F($"找{Name(late.Who)}谈：{Bare(late.Why)}") : late.Why)}，没碰上机会", "deed"), t);
            s.Plans.RemoveAll(x => t > x.Before);
            foreach (var kv in s.Bonds)
                if (kv.Value.Close < Math.Min(0, kv.Value.Base) && Since("quarrel", s.Person.Id, kv.Key, t) > 2 * Day)
                    kv.Value.Close = Math.Min(Math.Min(0, kv.Value.Base), kv.Value.Close + .02 + .02 * p.Trait("warm"));
            foreach (var kv in s.Bonds.ToList())
            {
                double since = Since("quarrel", p.Id, kv.Key, t);
                // Not one already mended since, nor one they are on terms with again.
                if (since < 2 * Day || since > 12 * Day || kv.Value.Close < -.75 || kv.Value.Close > .25 || Since("mended", p.Id, kv.Key, t) < since || s.Mood < -.3 || !_byId.ContainsKey(kv.Key))
                    continue;
                if (s.Plans.Any(x => (x.Kind == "apologise" || x.Kind == "avoid") && x.Who == kv.Key))
                    continue;
                double will = (p.Trait("warm") - .6 * p.Trait("proud") + .1) * (since / (6 * Day));
                if (Hash(r.Index, (long)(t / Day), kv.Key.Length * 131 + kv.Key[0], 101) < will)
                    s.Plans.Add(new LifePlan { Kind = "apologise", Who = kv.Key, After = t + 6 * Hour, Before = t + 4 * Day, Why = Tongue.S("想了几天") });
            }
        }

        void Nudge(Resident x, string other, double by, string why, double cap = 1)
        {
            if (!x.State.Bonds.TryGetValue(other, out var bond))
                x.State.Bonds[other] = bond = new LifeBond();
            if (by > 0 && bond.Close + by > cap)
                by = Math.Max(0, cap - bond.Close);
            bond.Close = Math.Max(-1, Math.Min(1, bond.Close + by));
            if (why != null)
                bond.Why = why;
        }

        const int Remembers = 40;

        void Remember(Resident x, string kind, string with, string place, double feel, double t)
        {
            var list = x.State.Memories;
            list.Add(new LifeMemory { Time = t, Kind = kind, With = with, Place = place, Feel = feel });
            if (list.Count > Remembers)
            {
                // The least of them goes: little felt, long ago.
                int worst = 0;
                double least = double.PositiveInfinity;
                for (int i = 0; i < list.Count; ++i)
                {
                    double v = Math.Abs(list[i].Feel) - (t - list[i].Time) / (20 * Day);
                    if (v < least)
                    {
                        least = v;
                        worst = i;
                    }
                }
                list.RemoveAt(worst);
            }
        }

        // ── plans moving people: finding someone, keeping away, being alone ──

        /// <summary>How much less they want to be at this place now: it is a place they avoid, or someone they avoid is there.</summary>
        double Kept(Resident r, LifePlace place, double t)
        {
            if (place == null || place.Id == r.State.Person.Home || place.Id == r.State.Person.Work)
                return 0;
            double kept = r.Refused.TryGetValue(place.Id, out double refused) && refused > t ? 1.4 : 0;
            foreach (var p in r.State.Plans)
                if (p.Kind == "avoid" && t < p.Before)
                {
                    if (p.Place == place.Id)
                        kept = Math.Max(kept, 1.6);
                    if (_present.TryGetValue(place.Id, out var here) && here.Any(x => x.State.Person.Id == p.Who))
                        kept = Math.Max(kept, 1.6);
                    else if (_town.Place(place.Id)?.Keeper == p.Who)
                        kept = Math.Max(kept, 1.2);
                }
            return kept;
        }

        void Social(Resident r, double t, List<Choice> options, Choice habit, bool free, bool awake)
        {
            var s = r.State;
            var p = s.Person;
            double hour = HourOf(t);
            // The habit's place is one they keep away from now: home, or somewhere else with people.
            if (Kept(r, habit.Place, t) > 0)
            {
                if (p.Home.Length > 0)
                    options.Add(new Choice { Place = _town.Place(p.Home), Doing = "rest", Why = LifeWhy.Avoid, Until = habit.Until, Score = .8 });
                foreach (var place in _town.Places.Where(pl => pl.Kind == habit.Place.Kind && pl.Id != habit.Place.Id && pl.OpenAt(hour)))
                    options.Add(new Choice { Place = place, Doing = habit.Doing, Why = LifeWhy.Avoid, Until = habit.Until, Score = .85 - Far(s.To, place) });
            }
            if (!free || !awake)
                return;
            // Upset: off somewhere quiet for a while.
            if (s.Mood < -.4)
            {
                var quiet = _town.Places.Where(pl => (pl.Kind == "view" || pl.Kind == "quay" || pl.Kind == "church") && pl.OpenAt(hour)).OrderBy(pl => Here(pl.Id)).ThenBy(pl => Far(s.To, pl)).FirstOrDefault();
                if (quiet != null)
                    options.Add(new Choice { Place = quiet, Doing = "rest", Why = LifeWhy.Upset, Until = t + (40 + 40 * Noise(r, 96)) * Minute, Score = .55 - .7 * s.Mood });
            }
            if (hour >= 21.5)
                return;
            // Going where they mean to do something (a deed of their mind's, at a place).
            foreach (var plan in s.Plans)
            {
                if (!(plan.Kind == "deed" && !plan.Alone && plan.Who.Length == 0 || plan.Kind == "search") || t < plan.After || t > plan.Before || plan.Place.Length == 0 || plan.Place == s.Place)
                    continue;
                var place = _town.Place(plan.Place);
                if (place == null || !(place.OpenAt(hour) || place.Id == p.Home || place.Id == p.Work || place.Keeper == p.Id))
                    continue;
                options.Add(new Choice { Place = place, Doing = "visit", Why = LifeWhy.Seek, Until = t + 45 * Minute, Score = (plan.Kind == "search" || plan.Steps != null ? 1.4 : .97) - Far(s.To, place) });
            }
            // Going to find someone they mean to deal with, where they are now.
            foreach (var (who, urge, alone) in Seeking(r, t))
            {
                // (The player too, where they are: P4.)
                var target = who == PlayerId ? (_playerLives ? _player : null) : _byId.TryGetValue(who, out var other) ? other : null;
                if (target == null || target.Gone || target.State.Walking || !target.Present)
                    continue;
                var place = _town.Place(target.State.Place);
                // (To their door only with something a mind has settled on, at an hour one calls on people.)
                if (place == null || place.Kind == "home" && !(MindDeeds && hour >= 8 && hour < 21 && StillToDo(r).Any(p => p.Who == who && !(p.Kind == "deed" && p.Alone) && t >= p.After))
                    || !(place.OpenAt(hour) || place.Keeper == who) || target.State.Doing == "sleep")
                    continue;
                if (alone && Here(place.Id) > (place.Id == s.Place ? 3 : 2))
                    continue;
                options.Add(new Choice { Place = place, Doing = "visit", Why = LifeWhy.Seek, Until = t + (25 + 15 * Noise(r, 97)) * Minute, Score = urge - Far(s.To, place) });
            }
        }

        IEnumerable<(string Who, double Urge, bool Alone)> Seeking(Resident r, double t)
        {
            var s = r.State;
            string me = s.Person.Id;
            foreach (var plan in s.Plans)
                if (t >= plan.After && t <= plan.Before && (plan.Kind == "apologise" || plan.Kind == "makeup" || plan.Kind == "talk" || plan.Kind == "deed" && plan.Who.Length > 0 && !plan.Alone
                    || plan.Kind == "accuse" || plan.Kind == "strike" || plan.Kind == "tellon" || plan.Kind == "hush" || plan.Kind == "swindle" || plan.Kind == "ownup" || plan.Kind == "bring" || plan.Kind == "thank"))
                    // (What a mind has settled on goes before a day like any other: it would never come to it.)
                    yield return (plan.Who, MindDeeds && plan.From.Length > 0 && (plan.Kind == "deed" || plan.Kind == "talk") ? 1.4 : .95, plan.Kind == "apologise" || plan.Kind == "hush" || plan.Kind == "talk" && plan.Alone);
            foreach (var debt in _debts)
            {
                if (debt.Amount <= 0)
                    continue;
                if (debt.Creditor == me && debt.Amount >= 3 && t >= debt.Promised && t - debt.Asked >= 1.5 * Day && !Avoids(r, debt.Debtor, t))
                {
                    double urge = Urgency(r, debt, t);
                    if (urge >= .7)
                        yield return (debt.Debtor, .3 + .5 * urge, s.Person.Trait("tact") > .5);
                }
                // (Owed to the player: when it was to be paid, P4.)
                else if (debt.Debtor == me && s.Money >= debt.Amount + 2 && (debt.Creditor != PlayerId || t >= debt.Promised - 12 * Hour))
                    yield return (debt.Creditor, .9, false);
            }
        }

        // ── the player ──

        /// <summary>What the player can do with this person now (pressing E by them); empty when they are not about.</summary>
        public List<LifeChoice> PlayerChoices(string id)
        {
            var list = new List<LifeChoice>();
            if (!_byId.TryGetValue(id, out var r) || r.Gone || r.State.Doing == "sleep")
                return list;
            var s = r.State;
            string name = Name(id);
            list.Add(new LifeChoice { Kind = "greet", Label = Tongue.S("打招呼") });
            list.Add(new LifeChoice { Kind = "chat", Label = Tongue.S("闲聊") });
            var place = _town.Place(s.Place);
            // Where goods are traded: what they have, at their price now; a meal, a drink, a bunk; debts between them (P2).
            if (place != null && !s.Walking && Trading)
                PlayerDealings(r, place, list);
            else if (place != null && place.Keeper == id && !s.Walking)
            {
                string doing = place.Kind == "tavern" ? "drink" : place.Kind == "bakery" ? "eat" : "shop";
                double price = Price(place, doing);
                if (price > 0 && Player.Money >= price)
                    list.Add(new LifeChoice { Kind = "buy", Label = Tongue.F($"买{(place.Kind == "tavern" ? Tongue.S("一杯酒") : place.Kind == "bakery" ? Tongue.S("个面包") : Tongue.S("点东西"))}（{price:0} 文）"), Detail = doing, Amount = price });
            }
            // The plain things put to someone without a model: borrow a little, ask for work, quit (P3).
            PlayerAsks(r, list);
            foreach (var debt in _debts.Where(d => d.Debtor == id && d.Amount > 0))
                if (Player.Money >= debt.Amount)
                    list.Add(new LifeChoice { Kind = "payfor", Label = Tongue.F($"替{name}还{Name(debt.Creditor)}的账（{debt.Amount:0} 文）"), Detail = debt.Creditor, Amount = debt.Amount });
            if (Player.Heard.Any(h => !s.Heard.Any(x => x.News == h.News) && h.News.A != id && h.News.B != id))
                list.Add(new LifeChoice { Kind = "tell", Label = Tongue.S("说说听来的事") });
            if (s.Close(PlayerId) < -.1)
                list.Add(new LifeChoice { Kind = "apologise", Label = Tongue.S("赔个不是") });
            PlayerKnowsOf(r, list);
            return list;
        }

        /// <summary>
        /// The player does this with this person now (or at a time already lived: it is done when the ledger gets there). Kept as a
        /// deed, so the ledger lived again from the start does it again. The talk, or null when it is not something they can do now.
        /// </summary>
        public LifeTalk PlayerDo(string kind, string id, string detail = "", double? at = null, string reply = "", string onlyIf = "")
        {
            var deed = new LifeDeed { Time = at ?? Now, Kind = kind, Who = id, Detail = detail ?? "", Reply = reply ?? "", If = onlyIf ?? "" };
            _deeds.Add(deed);
            if (deed.Time > Now)
            {
                _queue.Add((deed.Time, -100001 - (_deeds.Count - 1)));
                return null;
            }
            return Perform(deed, Now);
        }

        LifeTalk Perform(LifeDeed deed, double t)
        {
            var with = deed.Who.Length > 0 && _byId.TryGetValue(deed.Who, out var r) ? r.State : null;
            double stays = with?.Talk != null && with.Talk.On(t) ? with.Talk.Stays : 0;
            bool overdue = stays > t && with.Talk.Overdue;
            var talk = Done(deed, t);
            // Whatever was said or done meanwhile, whoever stays by the player goes on staying.
            if (talk != null && stays > t && with.Talk == talk)
            {
                talk.Overdue = overdue;
                if (talk.Stays == 0)
                {
                    talk.Stays = stays;
                    talk.Seconds = Math.Max(talk.Seconds, stays - t);
                }
            }
            return talk;
        }

        LifeTalk Done(LifeDeed deed, double t)
        {
            // A deed of the god's: something from outside (M6).
            if (deed.Kind.StartsWith(HappenPrefix, StringComparison.Ordinal))
            {
                HappenNow(deed, t);
                return null;
            }
            // Only if they are hungry then, or hungry with nothing to eat on them (a script's).
            if (deed.If == "hungry" && PlayerHunger < .6 || deed.If == "nofood" && (PlayerHunger < .6 || PlayerFood != null) || deed.If == "empty" && PlayerFood != null || deed.If == "flush" && _player.State.Money < 8)
                return null;
            // Being somewhere, sleeping, waiting (LifePlayer).
            if (PlayerSelf(deed, t))
                return null;
            if (!_byId.TryGetValue(deed.Who, out var r) || r.Gone)
                return null;
            // Doing something with someone, they are up and about; someone who came up to them has their answer.
            PlayerStir(t, "");
            PlayerAnswers(deed.Who, t);
            if (deed.Kind == "bump")
                return Bumped(r, t);
            if (deed.Kind == ByeDeed)
            {
                GoesOn(r, t);
                return null;
            }
            // Listening to the player and answering what they said freely: not on the menu (LifeSay).
            if (deed.Kind == "listen" || deed.Kind == "say")
                return Spoken(r, deed, t);
            var choice = PlayerChoices(deed.Who).FirstOrDefault(c => c.Kind == deed.Kind && (c.Detail == deed.Detail || deed.Detail.Length == 0));
            if (choice == null)
                return null;
            deed.Detail = choice.Detail;
            PlayerNeedsTo(t);
            if (PlayerDeals(deed, r, t) is LifeTalk dealt)
                return dealt;
            var s = r.State;
            var me = _player;
            _turns = (long)Math.Floor(t / Minute) * 1024 + 1023;
            var talk = new LifeTalk { Kind = deed.Kind, A = PlayerId, B = deed.Who, Place = s.Place, Time = t, Seconds = 2 * Minute, Outcome = "ok" };
            if (_present.TryGetValue(s.Place, out var here))
                talk.Saw.AddRange(here.Where(x => x != r && x != _player && Awake(x)).Select(x => x.State.Person.Id));
            switch (deed.Kind)
            {
                case "greet":
                    talk.Outcome = s.Close(PlayerId) <= -.35 ? "cold" : s.Bonds.ContainsKey(PlayerId) ? "ok" : "met";
                    _last[Key("greet", PlayerId, deed.Who)] = t;
                    Nudge(r, PlayerId, .03, null);
                    talk.Seconds = Minute;
                    break;
                case "chat":
                    talk.Seconds = 3 * Minute;
                    Nudge(r, PlayerId, s.Close(PlayerId) <= -.35 ? .01 : .04, null);
                    s.Lonely = Math.Max(0, s.Lonely - .15);
                    // They tell the player something they heard, if they are on terms enough.
                    var tell = s.Close(PlayerId) > -.2 ? Tellable(r, me) : null;
                    if (tell != null)
                    {
                        ++tell.Told;
                        talk.News = tell.News;
                        talk.Outcome = "told";
                        Hear(me, tell.News, deed.Who, false, t, tell.Blames);
                    }
                    break;
                case "buy":
                    var place = _town.Place(s.Place);
                    double price = Price(place, deed.Detail);
                    me.State.Money -= price;
                    s.Money += price;
                    talk.Amount = price;
                    Nudge(r, PlayerId, .03, null);
                    break;
                case "payfor":
                    var debt = Debt(deed.Who, deed.Detail);
                    talk.Amount = debt.Amount;
                    me.State.Money -= debt.Amount;
                    _byId[deed.Detail].State.Money += debt.Amount;
                    debt.Amount = 0;
                    talk.Notable = true;
                    talk.Seconds = 3 * Minute;
                    Nudge(r, PlayerId, .5, Tongue.S("替我还过账"));
                    Nudge(_byId[deed.Detail], PlayerId, .1, null);
                    Nudge(_byId[deed.Detail], deed.Who, .15, Tongue.S("账清了"));
                    r.State.Mood = Math.Min(1, r.State.Mood + .5);
                    talk.News = NewNews("payfor", PlayerId, deed.Who, s.Place, t, talk.Amount, .75);
                    talk.News.Origin = deed.Detail;
                    Witnessed(talk, t);
                    Hear(_byId[deed.Detail], talk.News, deed.Who, false, t, "");
                    Remember(r, "payfor", PlayerId, s.Place, .8, t);
                    break;
                case "tellon":
                case "hint":
                    PlayerSaysOf(talk, deed, r, t);
                    break;
                case "tell":
                    var heard = me.State.Heard.Where(h => !s.Heard.Any(x => x.News == h.News) && h.News.A != deed.Who && h.News.B != deed.Who)
                        .OrderByDescending(h => h.News.Weight).ThenByDescending(h => h.Time).First();
                    talk.News = heard.News;
                    talk.Seconds = 3 * Minute;
                    Hear(r, heard.News, PlayerId, false, t, heard.Blames);
                    Nudge(r, PlayerId, .03, null);
                    break;
                case "apologise":
                    double yes = .3 + .4 * s.Person.Trait("warm") - .25 * s.Person.Trait("proud") + .3 * (Hash(r.Index, _deeds.Count, 0, 98) - .5);
                    talk.Outcome = yes > .25 ? "accepted" : "refused";
                    talk.Notable = true;
                    talk.Seconds = 3 * Minute;
                    if (talk.Outcome == "accepted")
                    {
                        Nudge(r, PlayerId, .35, Tongue.S("赔过不是"));
                        s.Mood = Math.Min(1, s.Mood + .2);
                    }
                    break;
            }
            _last[Key("talk", PlayerId, deed.Who)] = t;
            r.State.Talk = talk;
            Lines(talk);
            Talks.Add(talk);
            Emit(new LifeEvent { Kind = LifeEvent.Kinds.Talk, Time = t, Seconds = talk.Seconds, Person = PlayerId, Other = deed.Who, Place = talk.Place, Doing = talk.Kind, Talk = talk });
            return talk;
        }

        /// <summary>The player ran into someone (the game says so): they mind, more if it is not the first time, and say so to others.</summary>
        public LifeTalk PlayerBumped(string id)
        {
            if (!_byId.TryGetValue(id, out var r) || Since("bump", PlayerId, id, Now) < 2 * Minute)
                return null;
            return PlayerDo("bump", id);
        }

        LifeTalk Bumped(Resident r, double t)
        {
            var s = r.State;
            string id = s.Person.Id;
            bool again = Since("bump", PlayerId, id, t) < Day;
            _last[Key("bump", PlayerId, id)] = t;
            Nudge(r, PlayerId, again ? -.2 : -.1, Tongue.S("撞了我"));
            s.Mood = Math.Max(-1, s.Mood - .2);
            var talk = new LifeTalk { Kind = "bump", A = PlayerId, B = id, Place = s.Place, Time = t, Seconds = .5 * Minute, Outcome = again ? "again" : "ok", Notable = again };
            if (_present.TryGetValue(s.Place, out var here))
                talk.Saw.AddRange(here.Where(x => x != r && x != _player && Awake(x)).Select(x => x.State.Person.Id));
            talk.News = NewNews("bump", PlayerId, id, s.Place, t, 0, again ? .5 : .3);
            Witnessed(talk, t);
            Remember(r, "bump", PlayerId, s.Place, -.3, t);
            r.State.Talk = talk;
            Lines(talk);
            Talks.Add(talk);
            Emit(new LifeEvent { Kind = LifeEvent.Kinds.Talk, Time = t, Seconds = talk.Seconds, Person = PlayerId, Other = id, Place = talk.Place, Doing = talk.Kind, Talk = talk });
            return talk;
        }

        /// <summary>
        /// The player stopped in front of someone: they greet the player first if they like them and have not today, or turn away if
        /// they can't stand them (once a day); else nothing (null).
        /// </summary>
        public LifeTalk PlayerNear(string id)
        {
            if (!_byId.TryGetValue(id, out var r) || r.Gone || r.State.Doing == "sleep" || Since("greet", PlayerId, id, Now) < 8 * Hour)
                return null;
            double close = r.State.Close(PlayerId);
            if (close > -.35 && close < .25)
                return null;
            _last[Key("greet", PlayerId, id)] = Now;
            var talk = new LifeTalk { Kind = close >= .25 ? "greet" : "snub", A = id, B = PlayerId, Place = r.State.Place, Time = Now, Seconds = Minute, Outcome = close >= .25 ? "ok" : "snub" };
            r.State.Talk = talk;
            Lines(talk);
            Talks.Add(talk);
            Emit(new LifeEvent { Kind = LifeEvent.Kinds.Talk, Time = Now, Seconds = talk.Seconds, Person = id, Other = PlayerId, Place = talk.Place, Doing = talk.Kind, Talk = talk });
            return talk;
        }

        /// <summary>Someone's name (the player's is 外乡人).</summary>
        public string Name(string id) => id == PlayerId ? PlayerName : _town.Person(id) is LifePerson p && p.Name.Length > 0 ? p.Name : _dead.TryGetValue(id ?? "", out string was) ? was : id;
        public string PlaceName(string id) => _town.Place(id) is LifePlace p && p.Name.Length > 0 ? p.Name : id;
    }
}
