using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// A deed the world has handed to the referee (Docs/SocialSim_Architecture_20261204.md 4.3, 29): who does it, to whom (empty: nobody
    /// in particular), what, in their own words (a phrase without its doer: 给老韩敲实船底的缝), where and when, who else is there (awake;
    /// Asleep: those sleeping there), and whether it is done behind somebody's back.
    /// </summary>
    public sealed class LifeDeedAsk
    {
        public string Who = "", With = "", What = "", Place = "";
        public double Time;
        /// <summary>Done step by step: which of the steps would not go, though those before it did ("" none).</summary>
        public string Short = "";
        public List<string> Saw = new List<string>(), Asleep = new List<string>();
        public bool Alone;
    }

    /// <summary>
    /// One of the world's basic operations, as the referee writes the consequences of a deed: money or goods from one to another,
    /// a promise of one to another, someone busy here a while, what those by saw, what someone will find out later.
    /// </summary>
    public sealed class LifeOp
    {
        public string Op = "", Who = "", To = "", What = "", Text = "";
        /// <summary>Said: of whom, and whether it is so as far as they know; put: whose it was before.</summary>
        public string Of = "";
        public bool True = true;
        public double Amount, Days, Minutes;
    }

    /// <summary>The referee's ruling: whether it can be done, why (said either way), how long it took, and its consequences.</summary>
    public sealed class LifeRuling
    {
        public bool Ok;
        public string Why = "";
        /// <summary>Whether those whose things or money it takes had said yes to it (null: the referee does not say).</summary>
        public bool? Agreed;
        public double Minutes;
        public List<LifeOp> Ops = new List<LifeOp>();
    }

    public sealed partial class LifeWorld
    {
        /// <summary>The basic operations a ruling may use.</summary>
        public static readonly IReadOnlyList<string> Ops = new[] { "money", "goods", "promise", "busy", "seen", "notice", "build", "fire", "douse", "break", "mend", "animal", "thing", "put", "say", "hit", "spoil", "hide", "watch", "shut", "help", "look", "buy" };

        /// <summary>Deeds of the minds' are handed to the referee (set by the minds): without, nobody plans any.</summary>
        public bool MindDeeds;

        /// <summary>The deed waiting for the referee, or null.</summary>
        public LifeDeedAsk PendingDeed { get; private set; }

        /// <summary>Something is waiting for the minds (a talk to say, a deed to rule on): Advance stops until it is finished.</summary>
        public bool Waiting => Pending != null || PendingDeed != null || _reactions.Count > 0 || _ideas.Count > 0;

        /// <summary>
        /// Nobody here thinks for themselves from now on: what waits for the minds is let go and nothing is handed to them. For a world
        /// read back from a state that was written while they did, too: with nobody to answer, it would wait for good.
        /// </summary>
        public void WithoutMinds()
        {
            while (Waiting)
                if (PendingIdea != null)
                    FinishIdea(null);
                else if (PendingReaction != null)
                    FinishReaction(null);
                else if (PendingDeed != null)
                    FinishDeed(new LifeRuling { Ok = false, Why = Tongue.S("没判下来") });
                else
                    Finish(new LifeTalkSaid());
            Minded = null;
            Feelings = false;
            MindDeeds = false;
        }

        Resident _deedBy;
        LifePlan _deedPlan;

        /// <summary>The hour after which a deed not done that day is let go.</summary>
        public const double DeedsUntil = 21.5;

        /// <summary>
        /// Someone means to do this (a phrase without its doer), to someone (`with`, or empty), somewhere (`at`: home, work, a place
        /// or a spot; empty: wherever they are, or wherever `with` is), from `after` (game seconds) to the end of that day. The world has
        /// them go there, or find that one, and hands the deed to the referee. False, saying why, when it cannot be planned.
        /// Alone: behind the back of whom it touches: they do not go and find that one, but go there (`at`; empty: that one's house) when
        /// nobody is about, by day, or in the night, when it is from an hour of the night or the day gave them no chance: they get up for it.
        /// </summary>
        public bool PlanDeed(string id, string with, string at, double after, string what, out string problem, string from = "night", bool alone = false, List<LifeAct> steps = null, string cover = "")
        {
            problem = "";
            if (!_byId.TryGetValue(id, out var r) || r.Gone)
                problem = "no one \"" + id + "\"";
            else if (string.IsNullOrWhiteSpace(what))
                problem = "a deed of nothing";
            // To the player, once they are in the town (P4): something given them, taken from them, done where they are.
            else if (with.Length > 0 && (with == id || !(with == PlayerId && _playerLives) && (!_byId.TryGetValue(with, out var w) || w.Gone)))
                problem = "no one \"" + with + "\" to do it to";
            if (problem.Length > 0)
                return false;
            var p = r.State.Person;
            // Step by step: whom to go to, or where, is in the first of them.
            steps = Steps(r, steps);
            // Short of what they say it is, over their own counter: whoever buys of them next.
            if (steps != null && steps[0].Do == "give" && steps[0].Who == "*")
            {
                r.State.Plans.RemoveAll(x => x.Kind == "cheat");
                r.State.Plans.Add(new LifePlan { Kind = "cheat", After = after, Before = after + Day, Why = what.Trim(), From = from });
                return true;
            }
            bool unseen = steps != null && alone;
            if (steps != null)
            {
                (with, at) = FirstOf(steps, with, at);
                if (with == id)
                    with = "";
                // (Behind a back, or before their face, is only one or the other.)
                alone = steps[0].Do == "watch" || steps[0].Do == "hide" || steps[0].Do == "say" && steps[0].Who == "*" ? Night(after) && at.Length > 0 && steps[0].Do != "say" : alone && !ToFace(steps[0]) && steps[0].Do != "buy";
            }
            // A plot: the site on it; bare land is no place to walk to, so the deed is done wherever they are when it falls due (the
            // referee's build names the plot).
            string place = at == "home" ? p.Home : at == "work" ? p.Work : PlaceOnPlot(at ?? "");
            if (_town.Spot(place) is LifeSpot spot)
                place = spot.Place;
            if (place.Length > 0 && _town.Place(place) == null)
            {
                problem = "no place \"" + at + "\"";
                return false;
            }
            if (alone)
            {
                if (place.Length == 0 && with.Length > 0)
                    place = with == PlayerId ? _player.State.Person.Home : _town.Person(with).Home;
                // (The evening is over, people are going to bed: when they are.)
                if (HourOf(after) >= DeedsUntil && !Night(after))
                    after = DayOf(after) * Day + 23 * Hour;
            }
            // With someone: wherever they meet (the place is theirs to choose).
            else if (with.Length > 0)
                place = "";
            // (By day with nobody about; if there was no chance of it, in the night after: UpAtNight.)
            double before = !alone ? DayOf(after) * Day + DeedsUntil * Hour : Night(after) ? after + 2.5 * Hour : (DayOf(after) + 1) * Day + 4.5 * Hour;
            if (before <= after)
                before = after + 2 * Hour;
            // (To their face, late in the evening: if they are not come upon any more that day, the day after.)
            if (with.Length > 0 && !alone && HourOf(after) >= 20)
                before = (DayOf(after) + 1) * Day + DeedsUntil * Hour;
            var plan = new LifePlan { Kind = "deed", Who = with, Place = place, After = after, Before = before, Why = what.Trim(), From = from, Alone = alone, Steps = steps, Unseen = unseen && !alone, Cover = (cover ?? "").Trim() };
            // (The same settled on again, before it was done: it is done once.)
            foreach (var same in r.State.Plans.Where(x => x.Kind == "deed" && x.From.Length > 0 && SameDeed(x, plan)).ToList())
            {
                (plan.Aim, plan.Before) = (Math.Max(plan.Aim, same.Aim), Math.Max(plan.Before, same.Before));
                r.State.Plans.Remove(same);
            }
            // (Set on facing them, they do not keep out of their way.)
            if (with.Length > 0 && !alone)
                r.State.Plans.RemoveAll(x => x.Kind == "avoid" && x.Who == with);
            r.State.Plans.Add(plan);
            // At a place: its turn comes when it is due, even with nobody else there.
            if (place.Length > 0)
                Turn(_town.Place(place), Math.Max(after, Now));
            return true;
        }

        // The same thing done to the same one: by its steps (whatever they mean to say with it), else by its words.
        static bool SameDeed(LifePlan a, LifePlan b)
        {
            if (a.Who != b.Who || a.Alone != b.Alone)
                return false;
            if (a.Steps == null || b.Steps == null)
                return a.Steps == null && b.Steps == null && a.Why == b.Why;
            string Of(LifePlan p)
            {
                var done = p.Steps.Where(x => x.Do != "say").ToList();
                return string.Join("|", (done.Count > 0 ? done : p.Steps).Select(x => $"{x.Do} {x.Who} {x.What} {x.Amount:0} {(ToFace(x) ? "" : x.At)} {(done.Count > 0 ? "" : x.Text)}"));
            }
            return Of(a) == Of(b);
        }

        /// <summary>A deed of someone's here, due now, whose other one (if any) is here and free: handed to the referee.</summary>
        bool HandDeedHere(LifePlace place, List<Resident> awake, double t)
        {
            if (!MindDeeds)
                return false;
            var busy = new HashSet<Resident>(awake.Where(x => x.State.Talk != null && x.State.Talk.Time + x.State.Talk.Seconds > t));
            foreach (var x in awake)
            {
                if (busy.Contains(x))
                    continue;
                foreach (var plan in x.State.Plans)
                {
                    if (plan.Kind != "deed" || t < plan.After || t > plan.Before)
                        continue;
                    if (plan.Alone)
                    {
                        if (plan.Place.Length > 0 && plan.Place != place.Id)
                            continue;
                        // Somebody about: not now, a while later.
                        if (!Waits(plan) && InTheWay(x, plan, place, awake, t))
                        {
                            plan.After = t + 40 * Minute;
                            continue;
                        }
                    }
                    else if (plan.Who.Length > 0 ? !awake.Any(y => y.State.Person.Id == plan.Who && !busy.Contains(y)) : plan.Place.Length > 0 && plan.Place != place.Id)
                        continue;
                    // To be said to whoever is there: when somebody is. To be bought: when somebody is there who has it to sell.
                    if (plan.Steps != null && (plan.Steps[0].Who == "*" && awake.Count < 2 || plan.Steps[0].Do == "buy" && !awake.Any(y => y != x && !busy.Contains(y) && SellsNow(y, plan.Steps[0].What, x))))
                    {
                        plan.After = t + 40 * Minute;
                        continue;
                    }
                    PendingDeed = new LifeDeedAsk { Who = x.State.Person.Id, With = plan.Who, What = plan.Why, Place = place.Id, Time = t, Alone = plan.Alone || plan.Unseen && !ToFace(plan.Steps[0]) && plan.Steps[0].Do != "buy" };
                    PendingDeed.Saw.AddRange(awake.Where(y => y != x && !Lurking(y, t)).Select(y => y.State.Person.Id));
                    if (_present.TryGetValue(place.Id, out var here))
                        PendingDeed.Asleep.AddRange(here.Where(y => !y.State.Walking && y.State.Doing == "sleep").Select(y => y.State.Person.Id));
                    _deedBy = x;
                    _deedPlan = plan;
                    // Thought out step by step: nobody is asked.
                    if (plan.Steps != null)
                        FinishDeed(Judges(PendingDeed, plan, x));
                    return true;
                }
            }
            return false;
        }

        /// <summary>The next moment a deed of someone's here falls due (to give the place a turn then), or infinity.</summary>
        double DeedDueHere(LifePlace place, IEnumerable<Resident> here, double t)
        {
            if (!MindDeeds)
                return double.PositiveInfinity;
            double next = double.PositiveInfinity;
            foreach (var x in here)
                foreach (var plan in x.State.Plans)
                    if (plan.Kind == "deed" && plan.Before > t && (plan.Place == place.Id || plan.Place.Length == 0 && (plan.Who.Length == 0 || plan.Alone)))
                        next = Math.Min(next, Math.Max(plan.After, t));
            return next;
        }

        /// <summary>
        /// The referee's ruling on the pending deed: the world does what the ruling says it can (money and goods only as far as there
        /// are, people only those in the town), keeps the deed in the log and in the minds of whoever was there, and goes on. Money or goods
        /// to hand over that are not there at all: the deed does not go (Cannot). What it could do only in part is kept with the deed (Problems).
        /// What it does to somebody else's goes into the ledger (LifeLedger), and who catches them at it, sees it or finds out is the world's.
        /// </summary>
        public LifeTalk FinishDeed(LifeRuling ruling)
        {
            var ask = PendingDeed ?? throw new InvalidOperationException("no deed is waiting");
            PendingDeed = null;
            var a = _deedBy;
            // Ruled to be bought and brought to somebody: step by step from here, the shop first when it is not here.
            if (ruling.Ok && _deedPlan.Steps == null && ruling.Ops.FirstOrDefault(o => o.Op == "buy") is LifeOp errand)
            {
                if (Errand(a, errand, ask, out ruling) is LifeTalk later)
                    return later;
            }
            var left = _stepsLeft;
            _stepsLeft = null;
            a.State.Plans.Remove(_deedPlan);
            var place = _town.Place(ask.Place);
            double t = ask.Time;
            _turns = (long)Math.Floor(t / Minute) * 1024 + _town.Places.IndexOf(place);
            var talk = new LifeTalk { Kind = "deed", A = ask.Who, B = ask.With, Place = ask.Place, Time = t, About = ask.What, Notable = true, Ruling = ruling.Why ?? "", Origin = _deedPlan.From };
            talk.Saw.AddRange(ask.Saw);
            // What it does to what is somebody else's, and what of that without their yes.
            var touches = ruling.Ok ? ruling.Ops.Select(op => TouchOf(op, a, ask.Place)).Where(x => x != null).ToList() : new List<Touch>();
            foreach (var x in touches)
                x.Yes |= ruling.Agreed != false && SaidYes(x.Of, a, _deedPlan.From, t);
            var theirs = touches.Where(x => !x.Yes).ToList();
            // Judged as can be done, but what it hands over is not there at all (the fish he thinks the church has): it does not go,
            // nothing of it is done and nobody sees it done (a little short, it goes as far as there is).
            string cannot = ruling.Ok ? ruling.Ops.Where(op => !ruling.Ops.Any(x => x.Op == "buy" && x.What == op.What)).Select(op => Cannot(op, a, ask.Place)).Concat(theirs.Select(x => OutOfReach(x, a, ask, ruling))).FirstOrDefault(p => p.Length > 0) ?? "" : "";
            if (cannot.Length > 0)
                talk.Ruling = cannot;
            bool done = ruling.Ok && cannot.Length == 0, caught = false;
            if (done && theirs.Count > 0 && CatchesAt(a, theirs[0], ask, place, t) is Resident by)
            {
                (done, caught) = (false, true);
                var tried = Entered(theirs[0], a, ask, t);
                (tried.Got, tried.What, tried.Amount) = (false, "", tried.Act == "take" ? 0 : 1);
                Caught(a, by, theirs[0].Of, tried, place, t, _deedPlan.Cover);
                talk.B = PersonOf(by);
                talk.Ruling = Tongue.F($"让{Name(talk.B)}逮个正着");
            }
            if (done)
            {
                talk.Outcome = "done";
                talk.Seconds = Math.Max(5, Math.Min(4 * 60, ruling.Minutes > 0 ? ruling.Minutes : 15)) * Minute;
                var wrongs = new List<LifeWrong>();
                string looks = "";
                foreach (var op in ruling.Ops.OrderBy(o => theirs.Any(x => x.Op == o) ? 0 : 1))
                {
                    // (Of what was taken or spoilt, who saw what and who finds out is not the referee's.)
                    if (theirs.Count > 0 && (op.Op == "seen" || op.Op == "notice"))
                    {
                        if (op.Op == "seen" && !string.IsNullOrWhiteSpace(op.Text))
                            looks = op.Text.Trim();
                        continue;
                    }
                    var touch = touches.FirstOrDefault(x => x.Op == op);
                    bool kept = touch != null && !touch.Yes;
                    var from = DeedPerson(op.Who ?? "", a);
                    var to = DeedPerson(op.To ?? "", a);
                    bool hands = (op.Op == "money" || op.Op == "goods") && from != null && to != null && to != from;
                    bool spoils = op.Op == "spoil" && from != null;
                    var store = (hands && op.Op == "goods" || spoils && (op.What ?? "").Length > 0) ? StoreOf(from, a, op.What ?? "", ask.Place) : null;
                    double Had() => !hands && !spoils ? 0 : store != null ? Have(store, op.What ?? "") : from.State.Money;
                    double Owes() => hands && op.Op == "money" ? Debt(PersonOf(from), PersonOf(to))?.Amount ?? 0 : 0;
                    double had = Had(), owed = Owes();
                    string problem = Apply(op, talk, a, t, kept);
                    if (problem.Length > 0)
                        talk.Problems.Add(Tongue.F($"{op.Op}：{problem}"));
                    double much = had - Had();
                    if (hands || spoils ? much <= 0 : problem.Length > 0)
                    {
                        // (Nothing of it done at all: it did not go.)
                        if (ruling.Ops.Count == 1 && _deedPlan.Steps != null && problem.Length > 0)
                            (done, talk.Ruling) = (false, problem);
                        continue;
                    }
                    if (touch != null)
                    {
                        var w = Entered(touch, a, ask, t);
                        if (hands || spoils)
                            w.Amount = much;
                        if (kept)
                            wrongs.Add(w);
                    }
                    else if (hands && from == a)
                        Gives(a, to, op, much, owed - Owes(), ask, t);
                }
                if (ask.Short.Length > 0)
                    talk.Problems.Add(ask.Short);
                if (wrongs.Count > 0)
                    Follows(a, wrongs, looks, place, ask, talk, t);
                else if (theirs.Count > 0 && _deedPlan.Steps == null)
                {
                    done = false;
                    talk.Ruling = Tongue.S("没弄成");
                }
                // Done with nobody by: nobody's to tell but their own.
                else if (ask.Alone && ask.Saw.Count == 0)
                {
                    talk.Secret = true;
                    talk.B = "";
                }
            }
            CameOf(a, ask.What, done ? ask.What : "");
            // (With more of it to come, it is not done yet.)
            if (!done || left == null)
                AimDid(a, _deedPlan.Aim, done ? Tongue.F($"{ask.What}，做成了", "deed") : talk.Ruling.Length > 0 ? Tongue.F($"{ask.What}，没做成（{Bare(talk.Ruling)}）", "deed") : Tongue.F($"{ask.What}，没做成", "deed"), t);
            if (done)
            {
                Remember(a, "deed.done", ask.With, ask.Place, .1, t);
                if (left != null)
                    GoesOn(a, _deedPlan, left, t + talk.Seconds);
                // Done to someone who is there: they have something to say to it, or do.
                if (theirs.Count == 0 && !talk.Secret && ask.With.Length > 0 && _byId.TryGetValue(ask.With, out var to) && to.State.Place == ask.Place && !to.State.Walking)
                    React(ask.With, Tongue.F($"{Name(ask.Who)}{ask.What}{(talk.News != null ? Tongue.F($"（{talk.News.Text}）") : "")}", "deed"), ask.Who, ask.Place, t, _wrongs.LastOrDefault(w => w.By == ask.Who && w.To == ask.With && w.Time == t && w.Kind.Length > 0)?.Id ?? 0);
            }
            else
            {
                talk.Outcome = "failed";
                talk.Seconds = 2 * Minute;
                Remember(a, "deed.failed", ask.With, ask.Place, -.1, t);
                // It did not go: what now (another way, someone to talk to first)?
                React(ask.Who, Tongue.F($"你想{ask.What}，没成：{talk.Ruling}"), ask.With, ask.Place, t, _deedPlan.Wrong);
                // (What they meant to do with nobody by is not known for its not going.)
                if (ask.Alone && !caught && ask.Saw.Count == 0)
                {
                    talk.Secret = true;
                    talk.B = "";
                }
            }
            // The doer (and whoever was kept busy with them) stay to the end of it.
            a.State.Talk = talk;
            if (ask.With.Length > 0 && _byId.TryGetValue(ask.With, out var b) && b.State.Place == ask.Place && talk.Busy.Contains(ask.With))
                b.State.Talk = talk;
            Talks.Add(talk);
            Emit(new LifeEvent { Kind = LifeEvent.Kinds.Talk, Time = t, Seconds = talk.Seconds, Person = talk.A, Other = talk.B, Place = talk.Place, Doing = talk.Kind, Talk = talk });
            if (a.Next < t + talk.Seconds)
                Queue(a, t + talk.Seconds);
            if (place != null)
                Turn(place, t + talk.Seconds);
            return talk;
        }

        /// <summary>Why an operation that hands money or goods over cannot be done at all (in words for the mind), or "".</summary>
        string Cannot(LifeOp op, Resident doer, string place)
        {
            if (op.Op != "money" && op.Op != "goods" && op.Op != "spoil")
                return "";
            Resident Who(string id) => DeedPerson(id, doer);
            var who = Who(op.Who ?? "");
            var to = Who(op.To ?? "");
            if (who == null || to == null || to == who)
                return "";
            if (op.Op == "money" || op.Op == "spoil" && (op.What ?? "").Length == 0)
                return op.Amount > 0 && who.State.Money < .5 ? Tongue.F($"{Name(who.State.Person.Id)}身上一文钱也没有") : "";
            var goods = _town.Goods.FirstOrDefault(g => g.Id == (op.What ?? ""));
            if (goods == null || op.Amount <= 0)
                return "";
            return Have(StoreOf(who, doer, goods.Id, place), goods.Id) <= 0 ? Tongue.F($"{Name(who.State.Person.Id)}手上没有{(goods.Name.Length > 0 ? goods.Name : goods.Id)}") : "";
        }

        /// <summary>Whom an operation names: the doer when none, a resident, or the player once they are in the town (P4).</summary>
        Resident DeedPerson(string id, Resident doer) =>
            id.Length == 0 ? doer : id == PlayerId ? (_playerLives ? _player : null) : _byId.TryGetValue(id, out var r) && !r.Gone ? r : null;

        /// <summary>One basic operation of a ruling, done as far as the world allows; why not, or "" (`kept`: it is done to somebody without their yes, and what it is to them is the ledger's).</summary>
        string Apply(LifeOp op, LifeTalk talk, Resident doer, double t, bool kept = false)
        {
            Resident Who(string id) => DeedPerson(id, doer);
            var who = Who(op.Who ?? "");
            if (who == null)
                return "no one \"" + op.Who + "\"";
            switch (op.Op)
            {
                case "money":
                {
                    var to = Who(op.To ?? "");
                    if (to == null || to == who)
                        return "no one \"" + op.To + "\" to give it to";
                    double amount = Math.Min(Math.Max(0, op.Amount), who.State.Money);
                    if (amount <= 0)
                        return "no money";
                    who.State.Money -= amount;
                    to.State.Money += amount;
                    talk.Amount += amount;
                    // Paid to someone owed: it goes against the debt.
                    var owed = Debt(who.State.Person.Id, to.State.Person.Id);
                    if (owed != null)
                        owed.Amount = Math.Max(0, owed.Amount - amount);
                    return amount < op.Amount - .5 ? $"only {amount:0.#} of {op.Amount:0.#}" : "";
                }
                case "goods":
                {
                    var to = Who(op.To ?? "");
                    if (to == null || to == who)
                        return "no one \"" + op.To + "\" to give it to";
                    string what = op.What ?? "";
                    if (_town.Goods.All(g => g.Id != what))
                        return "no goods \"" + what + "\"";
                    var store = StoreOf(who, doer, what, talk.Place);
                    double have = Have(store, what);
                    double amount = Math.Min(Math.Max(0, op.Amount), have);
                    if (amount <= 0)
                        return "no " + what;
                    store[what] = have - amount;
                    to.State.Stock[what] = (to.State.Stock.TryGetValue(what, out double m) ? m : 0) + amount;
                    // (Whoever is given it knows of it, there or not.)
                    if (talk.B.Length == 0 && who == doer && !_deedPlan.Alone)
                        talk.B = to.State.Person.Id;
                    Handed(to, what);
                    if (Trading)
                        TradeChanged();
                    return amount < op.Amount - .5 ? $"only {amount:0.#} of {op.Amount:0.#}" : "";
                }
                case "promise":
                {
                    var to = Who(op.To ?? "");
                    if (to == null || to == who)
                        return "no one \"" + op.To + "\" to promise";
                    var said = new LifeTalk { A = who.State.Person.Id, B = to.State.Person.Id, About = string.IsNullOrWhiteSpace(op.What) ? talk.About : op.What };
                    Promises(said, new List<LifeTalkAct> { new LifeTalkAct { Who = who.State.Person.Id, Kind = "promise", Amount = op.Amount, Days = op.Days } }, t);
                    return "";
                }
                case "busy":
                    talk.Busy.Add(who.State.Person.Id);
                    if (who != doer && who.State.Place == talk.Place && !who.State.Walking)
                    {
                        double until = t + Math.Max(5, Math.Min(4 * 60, op.Minutes)) * Minute;
                        if (who.Next < until)
                            Queue(who, until);
                    }
                    return "";
                case "seen":
                {
                    // Nothing said of how it looked: nothing to see (not a problem).
                    if (string.IsNullOrWhiteSpace(op.Text))
                        return "";
                    talk.News = NewNews("deed", talk.A, talk.B, talk.Place, t, talk.Amount, .5, false, op.Text.Trim());
                    Witnessed(talk, t);
                    return "";
                }
                case "notice":
                {
                    if (string.IsNullOrWhiteSpace(op.Text))
                        return "nothing to find out";
                    var news = NewNews("deed", talk.A, who.State.Person.Id, talk.Place, t, 0, .4, false, op.Text.Trim());
                    Hear(who, news, "", false, t, "");
                    return "";
                }
                case "build":
                    // A house begun on a free plot (M6): what = the plot's id, text = what is to be built.
                    return Build(who, op.What ?? "", op.Text ?? "", t);
                case "fire":
                case "douse":
                {
                    // Set alight, or water thrown on what burns (Docs/WorldPhysics_Plan_20261210.md 7.5): in the building of the place
                    // named (what), or of where it is done.
                    string at = string.IsNullOrEmpty(op.What) ? talk.Place : op.What;
                    string building = _town.Place(at)?.Building ?? "";
                    if (building.Length == 0)
                        return "no building at \"" + at + "\"";
                    return op.Op == "fire" ? SetAlight(building, "deed", who.State.Person.Id, t) : DouseIn(building, 3 * BucketLitres, t);
                }
                case "break":
                    // A thing with a name broken (what: its id; text: how), or put right (LifeThings).
                    return Break(op.What ?? "", kept ? "" : (op.Text ?? "").Trim(), t);
                case "mend":
                    return MendNow(op.What ?? "", t);
                case "thing":
                    // What is done with a thing of the scene (what: its id or kind; text: take, give, put, return, break; to: whom or where).
                    return ThingDone(op, who, op.Text?.Trim() == "give" ? Who(op.To ?? "") : null, talk.Place, t);
                case "animal":
                    // What is done to an animal (what: its id; text: kill, chase, tie, free, take, slaughter, feed).
                    return DoneToBeast(op.What ?? "", (op.Text ?? "").Trim(), who, op.To ?? "", t, kept);
                case "spoil":
                {
                    string what = op.What ?? "";
                    var store = what.Length > 0 ? StoreOf(who, doer, what, talk.Place) : null;
                    double much = Math.Floor(Math.Min(Math.Max(0, op.Amount), store != null ? Have(store, what) : who.State.Money));
                    if (much < 1)
                        return "no " + (what.Length > 0 ? what : "money");
                    if (store != null)
                        Add(store, what, -much);
                    else
                        who.State.Money -= much;
                    if (Trading)
                        TradeChanged();
                    return "";
                }
                default:
                    return DoesStep(op, talk, doer, _town.Place(talk.Place), t);
            }
        }
    }
}
