using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// Something someone put to the player in a talk, not yet answered: hire, lend, apprentice; Doer is the one who would work, lend or
    /// learn (the player, or the one who put it).
    /// </summary>
    public sealed class LifeOffer
    {
        public string By = "", To = "", What = "", Doer = "";
        public double Amount, Days, Until;
    }

    /// <summary>
    /// What is done in a talk with the player (Docs/PlayerInWorld_Plan_20261210.md 7, P3): the hard things are heard in the player's own
    /// words by the one they talk to (their model: LifeSaid.Acts), and the world does what can be done of it: coins handed over as far as
    /// there are, goods as far as they carry them (on the tab: owed), a promise to pay a debt due on its day, a promise to do something both
    /// remember; what the two agree (one works for the other at a day's wage, one lends the other so much, one learns from the other: the
    /// model says it once both have said yes); what is put to the player and waits for their answer; quitting. What was made of it is the talk's (Agreements), heard by whoever was by. Without a model, the menu has the plain ones
    /// (borrow a little, ask for work, quit) and the other answers by rules. What falls due, the other asks for when they meet.
    /// </summary>
    public sealed partial class LifeWorld
    {
        // What one of the two put to the other and the other has not answered (one at a time).
        LifeOffer _playerOffer;

        /// <summary>What someone put to the player, or the player to them, waiting for an answer (null none).</summary>
        public LifeOffer PlayerOffer => _playerOffer != null && Now <= _playerOffer.Until ? _playerOffer : null;

        /// <summary>The player, or someone of the town, by id (null: neither).</summary>
        Resident Find(string id) => id == PlayerId ? _player : id != null && _byId.TryGetValue(id, out var r) && !r.Gone ? r : null;

        /// <summary>What the one the player talks to knows of what lies between them, for the model (SayAsk).</summary>
        string PlayerTalkContext(Resident r)
        {
            string id = r.State.Person.Id;
            var text = new StringBuilder();
            if (Kept(id) is LifePlace shop)
                text.Append(Tongue.F($"你开着{PlaceName(shop.Id)}，缺人手可以雇人（一天几文由你定）。"));
            var me = _player.State;
            if (me.Employer == id)
                text.Append(Tongue.F($"他在你这儿干活，一天 {me.Person.Wage * WorkingHours:0.#} 文。"));
            else if (me.Employer.Length > 0)
                text.Append(Tongue.F($"他在{Name(me.Employer)}那儿干活。"));
            if (me.Master == id)
                text.Append(Tongue.S("他是你的徒弟。"));
            var promised = r.State.Plans.Where(p => p.Kind == "promised" && p.Who == PlayerId && Now < p.Before).Select(p => p.Why).ToList();
            if (promised.Count > 0)
                text.Append(Tongue.F($"他答应过你：{string.Join(Tongue.S("；"), promised)}。"));
            var promise = r.State.Plans.Where(p => p.Kind == "promise" && p.Who == PlayerId && Now < p.Before).Select(p => p.Why).ToList();
            if (promise.Count > 0)
                text.Append(Tongue.F($"你答应过他：{string.Join(Tongue.S("；"), promise)}。"));
            if (Trading && _town.Makes.Count > 0)
            {
                var crafts = Crafts(id).Where(c => c.Skill >= .2 && c.Craft != HomeCraft).Take(5).Select(c => Tongue.F($"{CraftName(c.Craft)}（{SkillWords(c.Skill)}{(Hides(id, c.Craft) ? Tongue.S("，不外传") : "")}）")).ToList();
                if (crafts.Count > 0)
                    text.Append(Tongue.F($"你会的手艺：{string.Join(Tongue.S("、"), crafts)}。"));
                if (r.State.Try != null)
                    text.Append(Tongue.F($"你这阵子在琢磨{r.State.Try.What}。"));
            }
            if (PlayerOffer is LifeOffer offer && offer.By == id)
                text.Append(Tongue.F($"你先前向他提过：{OfferWords(offer)}，他还没应。"));
            return text.Length > 0 ? text.Append('\n').ToString() : "";
        }

        /// <summary>An offer as the player would say it (they themselves 我, the other by what they call them).</summary>
        public string OfferSaid(LifeOffer o)
        {
            string other = Called(o.By);
            bool mine = o.Doer == PlayerId;
            switch (o.What)
            {
                case "hire": return mine ? Tongue.F($"{other}雇我，一天 {o.Amount:0.#} 文") : Tongue.F($"我雇{other}，一天 {o.Amount:0.#} 文");
                case "lend": return mine ? Tongue.F($"我借给{other} {o.Amount:0} 文") : Tongue.F($"{other}借给我 {o.Amount:0} 文{(o.Days > 0 ? Tongue.F($"，{o.Days:0} 天还") : "")}");
                case "apprentice": return mine ? Tongue.F($"我拜{other}为师") : Tongue.F($"{other}拜我为师");
                default: return o.What;
            }
        }

        // An offer as the one who put it would say it (to the model: 你 they, 他 the player).
        static string OfferWords(LifeOffer o)
        {
            bool his = o.Doer == PlayerId;
            switch (o.What)
            {
                case "hire": return his ? Tongue.F($"雇他，一天 {o.Amount:0.#} 文") : Tongue.F($"给他干活，一天 {o.Amount:0.#} 文");
                case "lend": return his ? Tongue.F($"让他借给你 {o.Amount:0} 文") : Tongue.F($"借给他 {o.Amount:0} 文{(o.Days > 0 ? Tongue.F($"，{o.Days:0} 天还") : "")}");
                case "apprentice": return his ? Tongue.S("收他做徒弟") : Tongue.S("拜他为师");
                default: return o.What;
            }
        }

        /// <summary>The goods of the town named in someone's words (its id or its name), or null.</summary>
        LifeGoods GoodsNamed(string words)
        {
            words = (words ?? "").Trim();
            return words.Length == 0 ? null : _town.Goods.FirstOrDefault(g => g.Id == words || g.Name == words) ?? _town.Goods.FirstOrDefault(g => g.Name.Length > 0 && words.Contains(g.Name));
        }

        /// <summary>Goods handed over in a talk (give), or on the tab (credit: the one who took them owes what they are worth); what came of it on the talk.</summary>
        void GiveGoods(Resident from, Resident to, LifeTalkAct act, LifeTalk talk, double t)
        {
            string who = from.State.Person.Id, other = to.State.Person.Id;
            var goods = GoodsNamed(act.What);
            double have = goods == null ? 0 : Have(from.State.Stock, goods.Id);
            double n = Math.Min(Math.Max(1, Math.Round(act.Amount)), Math.Floor(have));
            if (goods == null || n < 1)
            {
                talk.Problems.Add(Tongue.F($"{Name(who)}手上没有{(goods?.Name ?? act.What)}，没给成"));
                return;
            }
            double worth = Math.Round(PriceOf(who, goods.Id) * n * 10) / 10;
            Add(from.State.Stock, goods.Id, -n);
            Add(to.State.Stock, goods.Id, n);
            Handed(to, goods.Id);
            if (act.Kind != "credit")
            {
                talk.Agreements.Add(Tongue.F($"{Name(who)}给了{Name(other)}{n:0} 个{goods.Name}"));
                return;
            }
            var debt = Debt(other, who);
            if (debt == null)
                _debts.Add(debt = new LifeDebt { Debtor = other, Creditor = who, Since = t, Why = Tongue.F($"赊的{goods.Name}") });
            debt.Amount += worth;
            debt.Promised = Math.Max(debt.Promised, t + Math.Max(1, Math.Min(30, act.Days > 0 ? act.Days : 3)) * Day);
            debt.Asked = debt.Promised - 1.5 * Day;
            talk.Agreements.Add(Tongue.F($"{Name(who)}赊给{Name(other)}{n:0} 个{goods.Name}，记账 {worth:0.#} 文"));
        }

        /// <summary>What was done in a talk with the player, as the other took it (Spoken): done as far as it can be; what came of it on the talk.</summary>
        void PlayerTalkActs(Resident r, LifeTalk talk, LifeSaid said, double t)
        {
            string id = r.State.Person.Id;
            foreach (var act in said.Acts)
            {
                string who = act.Who == PlayerId ? PlayerId : id, other = who == PlayerId ? id : PlayerId;
                var from = Find(who);
                var to = Find(other);
                switch (act.Kind)
                {
                    case "pay":
                    {
                        double n = Math.Floor(Math.Min(act.Amount, from.State.Money) * 10) / 10;
                        if (n <= 0)
                        {
                            talk.Problems.Add(Tongue.F($"{Name(who)}身上没那么多钱，没给成"));
                            break;
                        }
                        from.State.Money -= n;
                        to.State.Money += n;
                        talk.Amount += n;
                        // Paid to someone they owe: it goes against the debt.
                        if (Debt(who, other) is LifeDebt owed)
                            owed.Amount = Math.Max(0, owed.Amount - n);
                        if (who == PlayerId)
                            PlayerDayOf(t).Spent += n;
                        else
                            PlayerDayOf(t).Earned += n;
                        talk.Agreements.Add(Tongue.F($"{Name(who)}给了{Name(other)} {n:0.#} 文"));
                        break;
                    }
                    case "give":
                    case "credit":
                        GiveGoods(from, to, act, talk, t);
                        break;
                    case "promise":
                        PromiseBetween(who, other, act.What, act.Amount, act.Days, talk, t);
                        break;
                    case "agree":
                    {
                        // Doer: who works, lends, learns (the player, or this one); the other is the one hiring, borrowing, teaching.
                        string doer = act.Who == PlayerId ? PlayerId : id, them = doer == PlayerId ? id : PlayerId;
                        if (PlayerOffer is LifeOffer pending && pending.What == act.What)
                            _playerOffer = null;
                        string made = PlayerAgree(act.What, doer, them, act.Amount, act.Days, talk, t);
                        if (made.Length > 0)
                            talk.Agreements.Add(made);
                        else if (!Already(act.What, doer, them))
                            talk.Problems.Add(Tongue.F($"{AgreeWords(act.What, doer, them, act.Amount)}：办不成"));
                        break;
                    }
                    case "offer":
                        _playerOffer = new LifeOffer { By = id, To = PlayerId, What = act.What, Doer = act.Who == PlayerId ? PlayerId : id, Amount = act.Amount, Days = act.Days, Until = t + 2 * Hour };
                        break;
                    case "idea":
                    {
                        // Something to try, put to them by the player, and taken up: an idea of their own from now (LifeInvent).
                        if (who != id || act.What.Length == 0)
                            break;
                        if (!MindDeeds)
                            talk.Agreements.Add(Tongue.F($"{Name(id)}说会想想"));
                        else if (TakeIdea(id, new LifeIdea { Do = "try", What = act.What, Why = Tongue.F($"听了{PlayerName}的主意") }, out string wanting))
                            talk.Agreements.Add(Tongue.F($"{Name(id)}打算试着{Phrase(act.What)}"));
                        else
                            talk.Problems.Add(Tongue.F($"{Name(id)}眼下试不了：{wanting}"));
                        break;
                    }
                    case "do":
                    {
                        // What they made up their mind to do with their own hands while they talked: theirs to go and do, today or on the
                        // morning of the day they said; the referee rules on it then, as on what a night settles.
                        if (who != id || act.What.Length == 0)
                            break;
                        if (!MindDeeds)
                        {
                            talk.Agreements.Add(Tongue.F($"{Name(id)}说会去做"));
                            break;
                        }
                        string at = _town.Places.FirstOrDefault(p => p.Id == act.At || p.Name.Length > 0 && p.Name == act.At)?.Id ?? _town.Plots.FirstOrDefault(p => p.Id == act.At || p.Name.Length > 0 && p.Name == act.At)?.Id ?? "";
                        double due = act.Days < 1 && t < DayOf(t) * Day + (DeedsUntil - 1) * Hour ? t + 5 * Minute : (DayOf(t) + Math.Max(1, Math.Min(7, Math.Round(act.Days)))) * Day + 8 * Hour;
                        // (Said again, it is still the one thing; something else besides stands next to it, three at most.)
                        if (r.State.Plans.FirstOrDefault(p => p.Kind == "deed" && p.From == "said" && p.Why == act.What.Trim() && t <= p.Before) is LifePlan same)
                        {
                            same.After = Math.Min(same.After, due);
                            break;
                        }
                        if (r.State.Plans.Count(p => p.Kind == "deed" && p.From == "said" && t <= p.Before) >= 3)
                            break;
                        if (PlanDeed(id, "", at, due, act.What, out string cannot, "said"))
                            talk.Agreements.Add(Tongue.F($"{Name(id)}拿定了主意{(DayOf(due) > DayOf(t) ? Tongue.F($"，{(DayOf(due) == DayOf(t) + 1 ? Tongue.S("明天") : Tongue.F($"{DayOf(due) - DayOf(t)} 天后"))}") : Tongue.S("，这就"))}去{Phrase(act.What)}"));
                        else
                            talk.Problems.Add(cannot);
                        break;
                    }
                    case "quit":
                    {
                        // Leaving their work, or sending them off it: whichever of the two works for the other.
                        var hand = _player.State.Employer == id || _player.State.Master == id ? _player : r.State.Employer == PlayerId ? r : null;
                        if (hand == null)
                            break;
                        string boss = hand == _player ? id : PlayerId;
                        EndWork(hand);
                        talk.Agreements.Add(Tongue.F($"{Name(hand.State.Person.Id)}不在{Name(boss)}那儿干了"));
                        break;
                    }
                }
            }
            if (talk.Agreements.Count > 0)
            {
                talk.Notable = true;
                // Heard by whoever was by (what was agreed goes round as anything done in front of people does).
                if (talk.News == null && talk.Saw.Count > 0)
                {
                    talk.News = NewNews("ties", PlayerId, id, talk.Place, t, talk.Amount, .4, false, Tongue.F($"{PlayerName}和{Name(id)}：{string.Join(Tongue.S("，"), talk.Agreements)}。"));
                    Witnessed(talk, t);
                }
            }
        }

        /// <summary>
        /// A promise in a talk with the player: to pay so many coins, a debt to the other due in so many days; to do something, a promise
        /// both remember till its day (the other asks about it when they meet then).
        /// </summary>
        void PromiseBetween(string who, string to, string what, double amount, double days, LifeTalk talk, double t)
        {
            var x = Find(who);
            var y = Find(to);
            if (x == null || y == null)
                return;
            days = Math.Max(1, Math.Min(30, days > 0 ? days : 3));
            string about = (what ?? "").Trim().Length > 0 ? what.Trim() : Tongue.S("说定的事");
            if (amount > 0)
            {
                var debt = PromisedDebt(who, to, amount, about, t);
                debt.Promised = t + days * Day;
                // Asked for on its day (not a day and a half after it).
                debt.Asked = debt.Promised - 1.5 * Day;
                talk.Agreements.Add(Tongue.F($"{Name(who)}答应 {days:0} 天里给{Name(to)} {amount:0} 文"));
                return;
            }
            x.State.Plans.RemoveAll(p => p.Kind == "promise" && p.Who == to && p.Why == about);
            y.State.Plans.RemoveAll(p => p.Kind == "promised" && p.Who == who && p.Why == about);
            x.State.Plans.Add(new LifePlan { Kind = "promise", Who = to, Why = about, After = t, Before = t + days * Day });
            y.State.Plans.Add(new LifePlan { Kind = "promised", Who = who, Why = about, After = t, Before = t + days * Day });
            talk.Agreements.Add(Tongue.F($"{Name(who)}答应{Name(to)} {days:0} 天里{about}"));
        }

        /// <summary>What can be agreed, in the log's words.</summary>
        string AgreeWords(string what, string doer, string other, double amount) =>
            what == "hire" ? Tongue.F($"{Name(other)}雇{Name(doer)}，一天 {amount:0.#} 文") : what == "lend" ? Tongue.F($"{Name(doer)}借给{Name(other)} {amount:0} 文") : Tongue.F($"{Name(doer)}拜{Name(other)}为师");

        // Already so (the same said agreed again): nothing to do and nothing wrong.
        bool Already(string what, string doer, string other) =>
            what == "hire" && Find(doer)?.State.Employer == other || what == "apprentice" && Find(doer)?.State.Master == other
            || what == "lend" && _playerLoan.Key == doer + ">" + other && Now - _playerLoan.Value < 2 * Hour;

        // The last loan between the player and someone (lender>borrower, when): the same agreed again a little after is the same loan.
        KeyValuePair<string, double> _playerLoan;

        /// <summary>
        /// Something agreed between the player and someone, done (a hire, an apprenticeship, a loan), or why not (""). Doer works, lends
        /// or learns; the other hires, borrows, teaches.
        /// </summary>
        string PlayerAgree(string what, string doer, string other, double amount, double days, LifeTalk talk, double t)
        {
            switch (what)
            {
                case "hire":
                case "apprentice":
                    return Already(what, doer, other) ? "" : Agree(what, other, doer, amount, talk, t);
                case "lend":
                {
                    if (Already(what, doer, other))
                        return "";
                    var l = Find(doer);
                    var b = Find(other);
                    if (l == null || b == null)
                        return "";
                    double n = Math.Floor(Math.Min(amount, l.State.Money - (doer == PlayerId ? 0 : 1)));
                    if (n < 1)
                        return "";
                    l.State.Money -= n;
                    b.State.Money += n;
                    days = Math.Max(1, Math.Min(30, days > 0 ? days : 7));
                    var debt = Debt(other, doer);
                    if (debt == null)
                        _debts.Add(debt = new LifeDebt { Debtor = other, Creditor = doer, Since = t, Why = Tongue.S("借的钱") });
                    debt.Amount += n;
                    debt.Promised = t + days * Day;
                    debt.Asked = debt.Promised - 1.5 * Day;
                    talk.Amount += n;
                    _playerLoan = new KeyValuePair<string, double>(doer + ">" + other, t);
                    return Tongue.F($"{Name(other)}向{Name(doer)}借了 {n:0} 文，{days:0} 天还");
                }
            }
            return "";
        }

        // ── without a model: the menu's plain dealings, answered by rules ──

        /// <summary>The plain things the player can put to someone without a model (PlayerChoices): borrow a little, ask for work, quit.</summary>
        void PlayerAsks(Resident r, List<LifeChoice> list)
        {
            string id = r.State.Person.Id;
            list.Add(new LifeChoice { Kind = "borrow", Label = Tongue.S("借点钱"), Detail = id, Amount = Math.Min(10, Math.Floor(Math.Max(0, r.State.Money) / 4)) });
            if (Kept(id) != null && _player.State.Employer.Length == 0 && _player.State.Master.Length == 0)
                list.Add(new LifeChoice { Kind = "askwork", Label = Tongue.S("问有没有活"), Detail = id, Amount = DailyFor(r) });
            if (_player.State.Employer == id || _player.State.Master == id)
                list.Add(new LifeChoice { Kind = "quit", Label = Tongue.S("不在这儿干了"), Detail = id });
        }

        /// <summary>What someone keeping a shop would give the player a day: half what a day of their own work is worth (two coins at least).</summary>
        double DailyFor(Resident boss) => Math.Round(Math.Max(2, WageOf(boss.State.Person) * WorkingHours * .5));

        /// <summary>The menu's plain dealings, answered by rules (PlayerDeals): null when it is not one of them.</summary>
        LifeTalk PlayerAsked(LifeDeed deed, Resident r, double t)
        {
            if (deed.Kind != "borrow" && deed.Kind != "askwork" && deed.Kind != "quit")
                return null;
            string id = r.State.Person.Id;
            var talk = new LifeTalk { Kind = deed.Kind, A = PlayerId, B = id, Place = r.State.Place, Time = t, Seconds = 2 * Minute, Outcome = "ok" };
            if (_present.TryGetValue(r.State.Place, out var here))
                talk.Saw.AddRange(here.Where(x => x != r && x != _player && Awake(x)).Select(x => x.State.Person.Id));
            double close = r.State.Close(PlayerId);
            switch (deed.Kind)
            {
                case "borrow":
                {
                    // A little, to someone they do not hold anything against, out of what they can spare; not while it is owed already.
                    double n = Math.Min(10, Math.Floor(Math.Max(0, r.State.Money) / 4));
                    if (close < -.1 || n < 1 || Debt(PlayerId, id) != null || r.State.Short > .5)
                    {
                        talk.Outcome = "refused";
                        break;
                    }
                    string made = PlayerAgree("lend", id, PlayerId, n, 7, talk, t);
                    if (made.Length > 0)
                        talk.Agreements.Add(made);
                    else
                        talk.Outcome = "refused";
                    break;
                }
                case "askwork":
                {
                    // A keeper with coins to spare and nobody working for them takes them on.
                    if (Kept(id) == null || r.State.Money < 20 || HandsOf(id).Any() || close < -.2)
                    {
                        talk.Outcome = "refused";
                        break;
                    }
                    string made = Agree("hire", id, PlayerId, DailyFor(r), talk, t);
                    if (made.Length > 0)
                        talk.Agreements.Add(made);
                    else
                        talk.Outcome = "refused";
                    break;
                }
                case "quit":
                    if (_player.State.Employer == id || _player.State.Master == id)
                    {
                        EndWork(_player);
                        talk.Agreements.Add(Tongue.F($"{PlayerName}不在{Name(id)}那儿干了"));
                    }
                    break;
            }
            talk.Notable = talk.Agreements.Count > 0;
            talk.Amount = talk.Amount > 0 ? talk.Amount : deed.Kind == "askwork" ? DailyFor(r) : 0;
            Record(talk, _player, r, t);
            return talk;
        }

        // ── what falls due, asked for when they meet ──

        /// <summary>
        /// At a place's turn with the player there and awake: someone the player owes, the day it was to be paid come (and not asked in a
        /// day and a half), or someone the player promised something, its day come (asked once), says so. Only asked: whether they pay, or do
        /// it, is the player's. True when someone did.
        /// </summary>
        bool PlayerReminded(LifePlace place, List<Resident> awake, HashSet<Resident> busy, double t)
        {
            if (!awake.Contains(_player) || busy.Contains(_player) || PlayerResting && _player.State.Doing != "wait")
                return false;
            foreach (var x in awake)
            {
                if (x == _player || busy.Contains(x))
                    continue;
                string id = x.State.Person.Id;
                var debt = Debt(PlayerId, id);
                bool due = debt != null && debt.Amount >= 1 && t >= debt.Promised && t - debt.Asked >= 1.5 * Day;
                var plan = due ? null : x.State.Plans.FirstOrDefault(p => p.Kind == "promised" && p.Who == PlayerId && p.Tries == 0 && t >= p.Before - 12 * Hour);
                if (!due && plan == null)
                    continue;
                var talk = new LifeTalk { Kind = due ? "collect" : "remind", A = id, B = PlayerId, Place = place.Id, Time = t, Seconds = Minute, Outcome = "asked", Notable = true };
                talk.Saw.AddRange(awake.Where(y => y != x && y != _player).Select(y => y.State.Person.Id));
                if (due)
                {
                    debt.Asked = t;
                    talk.Amount = debt.Amount;
                }
                else
                {
                    plan.Tries = 1;
                    talk.About = plan.Why;
                }
                busy.Add(x);
                busy.Add(_player);
                Record(talk, x, _player, t);
                return true;
            }
            return false;
        }

        // ── working for someone ──

        /// <summary>Whoever took the player on: an employer, or a master they learn from ("" nobody).</summary>
        public string PlayerBoss => _player.State.Employer.Length > 0 ? _player.State.Employer : _player.State.Master;

        /// <summary>Whether the player could work here now for whoever took them on (at their work, by day: six in the morning to eight at night).</summary>
        public bool PlayerCanWork => PlayerBoss.Length > 0 && PlayerPlace.Length > 0 && PlayerPlace == _player.State.Person.Work && HourOf(Now) >= 6 && HourOf(Now) < 20;

        /// <summary>The player works at their work: paid by the hour out of the employer's purse (what they owe them worked off first), till evening.</summary>
        void PlayerWorksForHire(double t)
        {
            if (!PlayerCanWork)
                return;
            PlayerRest("work", "job", double.PositiveInfinity, t);
            _playerPaidTo = t;
            PlayerQueue(Math.Min(t + 30 * Minute, DayOf(t) * Day + 20 * Hour));
        }

        // The half hour's wage; on till evening (or the work is gone).
        string PlayerJobGoesOn(double t)
        {
            PlayerWage(t);
            if (PlayerBoss.Length == 0 || PlayerPlace != _player.State.Person.Work)
                return Tongue.S("不干了");
            if (HourOf(t) >= 20 - 1e-6 || HourOf(t) < 6)
                return Tongue.S("收工了");
            PlayerQueue(Math.Min(t + 30 * Minute, DayOf(t) * Day + 20 * Hour));
            return null;
        }
    }
}
