using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// The ties two make by agreeing in a talk (Docs/SocialSim_Architecture_20261204.md 31, M5): one proposes (marry, hire, apprentice,
    /// graduate, handover), the other accepts in the same talk; or one ends it alone (quit, dismiss). The world changes its own copy of
    /// the people and places (LifeTown.ForWorld): a home, work, a wage, who keeps a shop.
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>The hours of a working day a wage said by the day is paid over.</summary>
        public const double WorkingHours = 8;

        /// <summary>What can be proposed in a talk (accepted by the other there and then).</summary>
        public static readonly IReadOnlyList<string> Proposals = new[] { "marry", "hire", "apprentice", "graduate", "handover" };

        static readonly string[] KinWords = { "两口子", "父女", "母女", "父子", "母子", "兄弟", "姐妹", "兄妹", "姐弟", "亲戚", "祖孙" };

        // Of one family, by the words of a tie: in the language of the world.
        static bool KinTie(string why) => KinWords.Any(w => why.Contains(w)) || Tongue.English && Names.Kin(why);

        /// <summary>Whether the code says these two are family (who cannot marry each other).</summary>
        bool Kin(string a, string b) => Blood(a, b) || _town.Bonds.Any(x => (x.From == a && x.To == b || x.From == b && x.To == a) && KinTie(x.Why));

        /// <summary>Those the code says are family of someone (they have something to say when that one marries).</summary>
        IEnumerable<string> FamilyOf(string id) => _town.Bonds.Where(x => (x.From == id || x.To == id) && KinTie(x.Why))
            .Select(x => x.From == id ? x.To : x.From).Concat(Aging ? _people.Where(x => !x.Gone && Blood(id, x.State.Person.Id)).Select(x => x.State.Person.Id) : Enumerable.Empty<string>()).Distinct().Where(x => x != id);

        /// <summary>Someone's spouse, employer, master (empty: none); whether their apprenticeship is over.</summary>
        public string SpouseOf(string id) => StateOf(id)?.Spouse ?? "";
        public string EmployerOf(string id) => StateOf(id)?.Employer ?? "";
        public string MasterOf(string id) => StateOf(id)?.Master ?? "";

        /// <summary>Who works for someone (hired or apprenticed).</summary>
        public IEnumerable<string> HandsOf(string id) => _people.Where(x => !x.Gone && (x.State.Employer == id || x.State.Master == id)).Select(x => x.State.Person.Id);

        /// <summary>The place someone keeps (a shop, a workshop), or null.</summary>
        LifePlace Kept(string id) => _town.Places.FirstOrDefault(p => p.Keeper == id);

        /// <summary>
        /// The ties agreed in a finished talk: each proposal the other accepted after it, and each quit or dismissal. What was made goes
        /// on the talk (Agreements), in the words of the log.
        /// </summary>
        void Ties(LifeTalk talk, List<LifeTalkAct> acts, double t)
        {
            for (int i = 0; i < acts.Count; ++i)
            {
                var act = acts[i];
                string other = act.Who == talk.A ? talk.B : talk.A;
                if (act.Kind == "quit" || act.Kind == "dismiss")
                {
                    string hand = act.Kind == "quit" ? act.Who : other;
                    string boss = act.Kind == "quit" ? other : act.Who;
                    if (_byId.TryGetValue(hand, out var h) && (h.State.Employer == boss || h.State.Master == boss))
                    {
                        EndWork(h);
                        talk.Agreements.Add(act.Kind == "quit" ? Tongue.F($"{Name(hand)}不在{Name(boss)}那儿干了") : Tongue.F($"{Name(boss)}辞了{Name(hand)}"));
                        Nudge(h, boss, -.1, act.Kind == "quit" ? Tongue.S("辞工不干了") : Tongue.S("辞了我"));
                    }
                    continue;
                }
                if (act.Kind != "propose" || !Proposals.Contains(act.What) || !acts.Skip(i + 1).Any(x => x.Who == other && x.Kind == "accept"))
                    continue;
                string made = Agree(act.What, act.Who, other, act.Amount, talk, t);
                if (made.Length > 0)
                    talk.Agreements.Add(made);
            }
        }

        /// <summary>One proposal accepted: the world does it (in its own copy of the town), or says why not ("" then).</summary>
        string Agree(string what, string by, string to, double amount, LifeTalk talk, double t)
        {
            // (The player too: hired, taken as an apprentice; P3.)
            if (!(Find(by) is Resident a) || !(Find(to) is Resident b))
                return "";
            var pa = a.State.Person;
            var pb = b.State.Person;
            switch (what)
            {
                case "marry":
                {
                    if (!AdultNow(a) || !AdultNow(b))
                        return "";
                    if (a.State.Spouse.Length > 0 || b.State.Spouse.Length > 0 || Kin(by, to) || pa.Home.Length == 0 || pb.Home.Length == 0)
                        return "";
                    // The smaller household moves to the larger (the same: the one asked moves to the one who asked).
                    int Household(string home) => _people.Count(x => !x.Gone && x.State.Person.Home == home);
                    var (mover, stays) = Household(pa.Home) < Household(pb.Home) ? (a, b) : (b, a);
                    // (Their small ones with them.)
                    if (Aging)
                        foreach (var small in _people.Where(x => !x.Gone && x.State.Person.Home == mover.State.Person.Home && x.State.Stage >= 0 && x.State.Stage < LifeAges.Grown && (x.State.Mother == mover.State.Person.Id || x.State.Father == mover.State.Person.Id)).ToList())
                            small.State.Person.Home = stays.State.Person.Home;
                    mover.State.Person.Home = stays.State.Person.Home;
                    a.State.Spouse = to;
                    b.State.Spouse = by;
                    foreach (var (x, y) in new[] { (a, to), (b, by) })
                    {
                        if (!x.State.Bonds.TryGetValue(y, out var bond))
                            x.State.Bonds[y] = bond = new LifeBond();
                        bond.Close = Math.Max(bond.Close, .7);
                        bond.Base = Math.Max(bond.Base, .5);
                        bond.Why = Tongue.S("两口子");
                    }
                    string text = Tongue.F($"{Name(by)}和{Name(to)}定了亲，{Name(mover.State.Person.Id)}搬到{Name(stays.State.Person.Id)}家去了。");
                    talk.News = NewNews("ties", by, to, talk.Place, t, 0, .9, false, text);
                    Witnessed(talk, t);
                    if (Aging)
                        Chronicled("wed", by, to, text, t);
                    foreach (string kin in FamilyOf(by).Concat(FamilyOf(to)).Distinct().Where(k => k != by && k != to))
                        React(kin, text, FamilyOf(by).Contains(kin) ? by : to, talk.Place, t);
                    return Tongue.F($"{Name(by)}和{Name(to)}定了亲");
                }
                case "hire":
                case "apprentice":
                {
                    // Who takes whom on: whoever has the shop or the site (one may offer to work for the other); else the one who asked.
                    bool Has(string id) => SiteOf(id) != null || Kept(id) != null;
                    if (!Has(by) && Has(to))
                    {
                        (by, to) = (to, by);
                        (a, b) = (b, a);
                        (pa, pb) = (pb, pa);
                    }
                    // Building a house: hands are taken on for the site; else for the shop the one hiring keeps. Without either, nobody
                    // takes anybody on (two going out fishing together is not a hire).
                    if (!Has(by))
                        return "";
                    var work = SiteOf(by) is LifeSite building ? _town.Place(building.Place) : Kept(by);
                    if (Small(b))
                        return "";
                    if (work == null || b.State.Employer.Length > 0 || b.State.Master.Length > 0 || by == to)
                        return "";
                    if (b.State.WasWork == null)
                    {
                        b.State.WasWork = pb.Work;
                        b.State.WasWage = pb.Wage;
                    }
                    pb.Work = work.Id;
                    // Said by the day (一天几文); the world pays by the hour of work (a working day of eight).
                    double daily = what == "hire" ? Math.Max(0, Math.Min(40, amount)) : 0;
                    pb.Wage = daily / WorkingHours;
                    if (what == "hire")
                        b.State.Employer = by;
                    else
                    {
                        b.State.Master = by;
                        b.State.Graduated = false;
                    }
                    Nudge(b, by, .1, what == "hire" ? Tongue.S("东家伙计") : Tongue.S("师徒"));
                    Nudge(a, to, .05, what == "hire" ? Tongue.S("东家伙计") : Tongue.S("师徒"));
                    talk.News = NewNews("ties", by, to, talk.Place, t, pb.Wage, .6, false,
                        what == "hire" ? Tongue.F($"{Name(by)}雇了{Name(to)}在{PlaceName(work.Id)}干活，一天 {daily.ToString("0.#")} 文。") : Tongue.F($"{Name(by)}收了{Name(to)}做徒弟。"));
                    Witnessed(talk, t);
                    TradeChanged();
                    return what == "hire" ? Tongue.F($"{Name(by)}雇了{Name(to)}（一天 {daily.ToString("0.#")} 文）") : Tongue.F($"{Name(by)}收了{Name(to)}做徒弟");
                }
                case "graduate":
                {
                    // (He must have learnt it: a master of some making says so only of one who can do it.)
                    if (b.State.Master != by || b.State.Graduated || MakesOf(pa).Count > 0 && Trading && !MakesOf(pa).Any(m => Skill(b, m.Id) >= Math.Min(GraduatesAt, Skill(a, m.Id))))
                        return "";
                    b.State.Graduated = true;
                    foreach (var m in MakesOf(pa).ToList())
                        if (Skill(b, m.Id) >= .5)
                            TakeUp(b, m.Id);
                    Nudge(b, by, .1, Tongue.S("师徒"));
                    talk.News = NewNews("ties", by, to, talk.Place, t, 0, .5, false, Tongue.F($"{Name(to)}跟{Name(by)}学出师了。"));
                    Witnessed(talk, t);
                    return Tongue.F($"{Name(to)}出师了");
                }
                case "handover":
                {
                    var place = Kept(by);
                    if (place == null || b.State.Master == by && !b.State.Graduated)
                        return "";
                    place.Keeper = to;
                    pb.Work = place.Id;
                    // The trade and its goods go with the shop.
                    foreach (var trade in _town.Trades.Where(x => x.Who == by))
                    {
                        trade.Who = to;
                        foreach (string g in trade.Sells.Concat(trade.Buys).Distinct())
                            if (a.State.Stock.TryGetValue(g, out double n) && n > 0)
                            {
                                a.State.Stock[g] = 0;
                                b.State.Stock[g] = (b.State.Stock.TryGetValue(g, out double m) ? m : 0) + n;
                            }
                    }
                    foreach (var hand in _people.Where(x => x.State.Employer == by))
                        hand.State.Employer = to;
                    // The machines that stand there too.
                    if (_town.Things.Any(x => x.Machine != null && x.At == place.Id && x.Owner == by))
                    {
                        foreach (var x in _town.Things.Where(x => x.Machine != null && x.At == place.Id && x.Owner == by).ToList())
                            _thingsPassed[x.Id] = to;
                        LayPassed();
                    }
                    // What was made here and put up for sale goes on being sold; who can do its craft lives by it now.
                    foreach (string g in a.State.Offers.Where(g => !b.State.Offers.Contains(g)))
                        b.State.Offers.Add(g);
                    a.State.Offers.Clear();
                    if (b.State.Knows.Any(k => k.Value.Skill >= .2 && Craft(k.Key) != null))
                    {
                        foreach (string craft in b.State.Knows.Where(k => k.Value.Skill >= .2 && Skill(a, k.Key) >= .2 && Craft(k.Key) != null).Select(k => k.Key).ToList())
                            TakeUp(b, craft);
                        b.State.Living = b.State.Takes.Count > 0;
                    }
                    TradeChanged();
                    talk.News = NewNews("ties", by, to, talk.Place, t, 0, .8, false, Tongue.F($"{Name(by)}把{PlaceName(place.Id)}交给{Name(to)}了。"));
                    Witnessed(talk, t);
                    return Tongue.F($"{Name(by)}把{PlaceName(place.Id)}交给了{Name(to)}");
                }
            }
            return "";
        }

        /// <summary>Back to the work they had before they were hired or apprenticed; no employer, no master.</summary>
        void EndWork(Resident h)
        {
            if (h.State.WasWork != null)
            {
                h.State.Person.Work = h.State.WasWork;
                h.State.Person.Wage = h.State.WasWage;
                h.State.WasWork = null;
            }
            h.State.Employer = "";
            h.State.Master = "";
            TradeChanged();
        }

        /// <summary>
        /// A hired hand's hours of work: owing the employer, they go against the debt first (working it off; no wage named, at the
        /// town's ordinary rate); the rest is the wage out of the employer's purse as far as it goes.
        /// </summary>
        bool PaidByEmployer(Resident r, double hours)
        {
            if (r.State.Employer.Length == 0 || hours <= 0 || !_byId.TryGetValue(r.State.Employer, out var boss))
                return false;
            var owed = Debt(r.State.Person.Id, boss.State.Person.Id);
            double wage = (r.State.Person.Wage > 0 ? r.State.Person.Wage : owed != null && owed.Amount > 0 ? .6 : 0) * hours;
            if (wage <= 0)
                return true;
            if (owed != null && owed.Amount > 0)
            {
                double off = Math.Min(wage, owed.Amount);
                owed.Amount -= off;
                wage -= off;
            }
            double pay = Math.Max(0, Math.Min(wage, boss.State.Money));
            boss.State.Money -= pay;
            r.State.Money += pay;
            return true;
        }
    }
}
