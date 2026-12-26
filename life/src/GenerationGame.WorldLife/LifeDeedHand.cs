using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// A deed the world has handed to the referee (Docs/SocialSim_Architecture_20261204.md 4.3, 29): who does it, to whom (empty: nobody
    /// in particular), what, in their own words (a phrase without its doer: 给老韩敲实船底的缝), where and when, and who else is there.
    /// </summary>
    public sealed class LifeDeedAsk
    {
        public string Who = "", With = "", What = "", Place = "";
        public double Time;
        public List<string> Saw = new List<string>();
    }

    /// <summary>
    /// One of the world's basic operations, as the referee writes the consequences of a deed: money or goods from one to another,
    /// a promise of one to another, someone busy here a while, what those by saw, what someone will find out later.
    /// </summary>
    public sealed class LifeOp
    {
        public string Op = "", Who = "", To = "", What = "", Text = "";
        public double Amount, Days, Minutes;
    }

    /// <summary>The referee's ruling: whether it can be done, why (said either way), how long it took, and its consequences.</summary>
    public sealed class LifeRuling
    {
        public bool Ok;
        public string Why = "";
        public double Minutes;
        public List<LifeOp> Ops = new List<LifeOp>();
    }

    public sealed partial class LifeWorld
    {
        /// <summary>The basic operations a ruling may use.</summary>
        public static readonly IReadOnlyList<string> Ops = new[] { "money", "goods", "promise", "busy", "seen", "notice", "build", "fire", "douse", "break", "mend", "animal", "thing" };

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
                    FinishReaction(new LifeReaction());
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
        /// </summary>
        public bool PlanDeed(string id, string with, string at, double after, string what, out string problem, string from = "night")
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
            // With someone: wherever they meet (the place is theirs to choose).
            if (with.Length > 0)
                place = "";
            double before = DayOf(after) * Day + DeedsUntil * Hour;
            if (before <= after)
                before = after + 2 * Hour;
            r.State.Plans.Add(new LifePlan { Kind = "deed", Who = with, Place = place, After = after, Before = before, Why = what.Trim(), From = from });
            // At a place: its turn comes when it is due, even with nobody else there.
            if (place.Length > 0)
                Turn(_town.Place(place), Math.Max(after, Now));
            return true;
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
                    if (plan.Who.Length > 0 ? !awake.Any(y => y.State.Person.Id == plan.Who && !busy.Contains(y)) : plan.Place.Length > 0 && plan.Place != place.Id)
                        continue;
                    PendingDeed = new LifeDeedAsk { Who = x.State.Person.Id, With = plan.Who, What = plan.Why, Place = place.Id, Time = t };
                    PendingDeed.Saw.AddRange(awake.Where(y => y != x).Select(y => y.State.Person.Id));
                    _deedBy = x;
                    _deedPlan = plan;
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
                    if (plan.Kind == "deed" && plan.Before > t && (plan.Place == place.Id || plan.Place.Length == 0 && plan.Who.Length == 0))
                        next = Math.Min(next, Math.Max(plan.After, t));
            return next;
        }

        /// <summary>
        /// The referee's ruling on the pending deed: the world does what the ruling says it can (money and goods only as far as there
        /// are, people only those in the town), keeps the deed in the log and in the minds of whoever was there, and goes on. Money or goods
        /// to hand over that are not there at all: the deed does not go (Cannot). What it could do only in part is kept with the deed (Problems).
        /// </summary>
        public LifeTalk FinishDeed(LifeRuling ruling)
        {
            var ask = PendingDeed ?? throw new InvalidOperationException("no deed is waiting");
            PendingDeed = null;
            var a = _deedBy;
            a.State.Plans.Remove(_deedPlan);
            var place = _town.Place(ask.Place);
            double t = ask.Time;
            _turns = (long)Math.Floor(t / Minute) * 1024 + _town.Places.IndexOf(place);
            var talk = new LifeTalk { Kind = "deed", A = ask.Who, B = ask.With, Place = ask.Place, Time = t, About = ask.What, Notable = true, Ruling = ruling.Why ?? "", Origin = _deedPlan.From };
            talk.Saw.AddRange(ask.Saw);
            // Judged as can be done, but what it hands over is not there at all (the fish he thinks the church has): it does not go,
            // nothing of it is done and nobody sees it done (a little short, it goes as far as there is).
            string cannot = ruling.Ok ? ruling.Ops.Select(op => Cannot(op, a)).FirstOrDefault(p => p.Length > 0) ?? "" : "";
            if (cannot.Length > 0)
                talk.Ruling = cannot;
            if (!ruling.Ok || cannot.Length > 0)
            {
                talk.Outcome = "failed";
                talk.Seconds = 2 * Minute;
                Remember(a, "deed.failed", ask.With, ask.Place, -.1, t);
                // It did not go: what now (another way, someone to talk to first)?
                React(ask.Who, Tongue.F($"你想{ask.What}，没成：{talk.Ruling}"), ask.With, ask.Place, t);
            }
            else
            {
                talk.Outcome = "done";
                talk.Seconds = Math.Max(5, Math.Min(4 * 60, ruling.Minutes > 0 ? ruling.Minutes : 15)) * Minute;
                foreach (var op in ruling.Ops)
                {
                    string problem = Apply(op, talk, a, t);
                    if (problem.Length > 0)
                        talk.Problems.Add(Tongue.F($"{op.Op}：{problem}"));
                }
                Remember(a, "deed.done", ask.With, ask.Place, .1, t);
                // Done to someone who is there: they have something to say to it, or do.
                if (ask.With.Length > 0 && _byId.TryGetValue(ask.With, out var to) && to.State.Place == ask.Place && !to.State.Walking)
                    React(ask.With, Tongue.F($"{Name(ask.Who)}{ask.What}{(talk.News != null ? Tongue.F($"（{talk.News.Text}）") : "")}", "deed"), ask.Who, ask.Place, t);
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
        string Cannot(LifeOp op, Resident doer)
        {
            if (op.Op != "money" && op.Op != "goods")
                return "";
            Resident Who(string id) => DeedPerson(id, doer);
            var who = Who(op.Who ?? "");
            var to = Who(op.To ?? "");
            if (who == null || to == null || to == who)
                return "";
            if (op.Op == "money")
                return op.Amount > 0 && who.State.Money < .5 ? Tongue.F($"{Name(who.State.Person.Id)}身上一文钱也没有") : "";
            var goods = _town.Goods.FirstOrDefault(g => g.Id == (op.What ?? ""));
            if (goods == null || op.Amount <= 0)
                return "";
            return (who.State.Stock.TryGetValue(goods.Id, out double n) ? n : 0) <= 0 ? Tongue.F($"{Name(who.State.Person.Id)}手上没有{(goods.Name.Length > 0 ? goods.Name : goods.Id)}") : "";
        }

        /// <summary>Whom an operation names: the doer when none, a resident, or the player once they are in the town (P4).</summary>
        Resident DeedPerson(string id, Resident doer) =>
            id.Length == 0 ? doer : id == PlayerId ? (_playerLives ? _player : null) : _byId.TryGetValue(id, out var r) && !r.Gone ? r : null;

        /// <summary>One basic operation of a ruling, done as far as the world allows; why not, or "".</summary>
        string Apply(LifeOp op, LifeTalk talk, Resident doer, double t)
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
                    double have = who.State.Stock.TryGetValue(what, out double n) ? n : 0;
                    double amount = Math.Min(Math.Max(0, op.Amount), have);
                    if (amount <= 0)
                        return "no " + what;
                    who.State.Stock[what] = have - amount;
                    to.State.Stock[what] = (to.State.Stock.TryGetValue(what, out double m) ? m : 0) + amount;
                    // (Whoever is given it knows of it, there or not.)
                    if (talk.B.Length == 0 && who == doer)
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
                    return Break(op.What ?? "", (op.Text ?? "").Trim(), t);
                case "mend":
                    return MendNow(op.What ?? "", t);
                case "thing":
                    // What is done with a thing of the scene (what: its id or kind; text: take, give, put, return, break; to: whom or where).
                    return ThingDone(op, who, op.Text?.Trim() == "give" ? Who(op.To ?? "") : null, talk.Place, t);
                case "animal":
                    // What is done to an animal (what: its id; text: kill, chase, tie, free, take, slaughter, feed).
                    return DoneToBeast(op.What ?? "", (op.Text ?? "").Trim(), who, op.To ?? "", t);
                default:
                    return "no such operation";
            }
        }
    }
}
