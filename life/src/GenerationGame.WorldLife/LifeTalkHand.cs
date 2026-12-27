using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// A talk the world has handed to the two minds (Docs/SocialSim_Architecture_20261204.md 5): who began it, with whom, what kind
    /// (collect, confront, apologise, makeup, talk), where, who else is there; the debt it is about, if any; for a talk someone meant to
    /// have, what about; for making up, for whom.
    /// </summary>
    public sealed class LifeTalkAsk
    {
        public string Kind = "", A = "", B = "", Place = "", About = "", Other = "";
        /// <summary>A talk someone meant to have: where the meaning came from (LifePlan.From).</summary>
        public string Origin = "";
        /// <summary>And the line of the ledger it was over (0 none), and what they thought to themselves when they meant to.</summary>
        public int Wrong, Aim;
        public string Think = "";
        public double Time, Owed;
        public List<string> Saw = new List<string>();
    }

    /// <summary>
    /// Something done in the middle of a talk, by one of the two: pay (Amount coins to the other: what is owed, or for another's debt in
    /// making up), promise (to pay, or do what was asked, within Days), accept (the request, the apology, the word spoken for someone),
    /// refuse, flare (it turned into a row: the world's to say, by Flared, not the minds'), sour (it went round in circles, heated, and they
    /// left it on bad terms: the world's too, by Soured), leave (walks off).
    /// </summary>
    public sealed class LifeTalkAct
    {
        /// <summary>propose: what (LifeWorld.Proposals); Amount the wage of a hire.</summary>
        public string Who = "", Kind = "", What = "";
        public double Amount, Days;
        /// <summary>do: where it is to be done, as they named it ("" where they are).</summary>
        public string At = "";
        /// <summary>tell: of whom, in what words, and whether it is so as far as the one who says it knows (What: loss, bad, good; LifeSteps).</summary>
        public string Of = "", Text = "";
        public bool True = true;
    }

    /// <summary>What the two said (lines, in order, by whom) and did; what the world makes of it is the world's.</summary>
    public sealed class LifeTalkSaid
    {
        public List<LifeLine> Lines = new List<LifeLine>();
        public List<LifeTalkAct> Acts = new List<LifeTalkAct>();
    }

    public sealed partial class LifeWorld
    {
        /// <summary>The kinds of talk the minds say (5): the rest stay the program's (greetings, chats, purchases).</summary>
        public static readonly IReadOnlyList<string> SpokenKinds = new[] { "collect", "confront", "apologise", "makeup", "talk" };

        /// <summary>
        /// Whether a talk of this kind between these two is the minds' to say (null: none is). When it is, the world stops there
        /// (Advance returns at that moment with Pending set) until Finish is given what they said and did.
        /// </summary>
        public Func<string, string, string, bool> Minded;

        /// <summary>The talk waiting for the minds, or null.</summary>
        public LifeTalkAsk Pending { get; private set; }

        Resident _pendingA, _pendingB;
        List<Resident> _pendingHere;

        void Hand(string kind, Resident a, Resident b, LifePlace place, List<Resident> awake, double t)
        {
            var ask = new LifeTalkAsk { Kind = kind, A = a.State.Person.Id, B = b.State.Person.Id, Place = place.Id, Time = t };
            ask.Saw.AddRange(awake.Where(x => x != a && x != b).Select(x => x.State.Person.Id));
            switch (kind)
            {
                case "collect":
                    ask.Owed = Debt(ask.B, ask.A)?.Amount ?? 0;
                    break;
                case "makeup":
                    var plan = a.State.Plans.First(p => p.Kind == "makeup" && p.Who == ask.B);
                    ask.Other = plan.Other;
                    ask.Owed = Debt(plan.Other, ask.B)?.Amount ?? 0;
                    break;
                case "talk":
                    var meant = a.State.Plans.First(p => p.Kind == "talk" && p.Who == ask.B);
                    ask.About = meant.Why;
                    (ask.Origin, ask.Wrong, ask.Think, ask.Aim) = (meant.From, meant.Wrong, meant.Think, meant.Aim);
                    break;
                case "confront":
                    ask.About = a.State.Plans.FirstOrDefault(p => p.Kind == "confront" && p.Who == ask.B)?.Why ?? "";
                    break;
            }
            Pending = ask;
            _pendingA = a;
            _pendingB = b;
            _pendingHere = awake;
        }

        /// <summary>
        /// What the two said and did in the pending talk: the world takes the acts (what can be done: coins one does not have are not
        /// paid) and makes of them what its rules make of that outcome (the debt, the news, who saw it, who keeps away from whom).
        /// </summary>
        public LifeTalk Finish(LifeTalkSaid said)
        {
            var ask = Pending ?? throw new InvalidOperationException("no talk is waiting");
            Pending = null;
            var a = _pendingA;
            var b = _pendingB;
            var place = _town.Place(ask.Place);
            double t = ask.Time;
            _turns = (long)Math.Floor(t / Minute) * 1024 + _town.Places.IndexOf(place);
            var talk = new LifeTalk { Kind = ask.Kind, A = ask.A, B = ask.B, Place = ask.Place, Time = t, Spoken = true, About = ask.About, Origin = ask.Origin };
            talk.Saw.AddRange(ask.Saw);
            bool flare = said.Acts.Any(x => x.Kind == "flare");
            bool sour = !flare && said.Acts.Any(x => x.Kind == "sour");
            bool Did(string who, string kind) => said.Acts.Any(x => x.Who == who && x.Kind == kind);
            double Paid(string who) => said.Acts.Where(x => x.Who == who && x.Kind == "pay").Sum(x => Math.Max(0, x.Amount));
            double Promised(string who) => said.Acts.Where(x => x.Who == who && x.Kind == "promise").Select(x => x.Days).DefaultIfEmpty(0).Max();
            switch (ask.Kind)
            {
                case "collect":
                    _last[Key("chat", talk.A, talk.B)] = t;
                    var debt = Debt(talk.B, talk.A);
                    if (debt == null)
                    {
                        talk.Outcome = "settled";
                        talk.Seconds = 2 * Minute;
                        break;
                    }
                    talk.Amount = debt.Amount;
                    talk.Notable = true;
                    debt.Asked = t;
                    double days = Promised(talk.B);
                    Collected(talk, a, b, place, t, Paid(talk.B), days > 0 ? days : 2, flare);
                    if (talk.Outcome == "begged")
                    {
                        Remember(a, "collect.begged", talk.B, talk.Place, -.2, t);
                        Remember(b, "collect.begged", talk.A, talk.Place, -.3, t);
                        b.State.Mood -= .15 + .1 * talk.Saw.Count;
                    }
                    break;
                case "apologise":
                    if (flare)
                        Quarrel(talk, a, b, place, t, null);
                    else
                        Apologised(talk, a, b, t, Did(talk.B, "accept") && !Did(talk.B, "refuse"));
                    break;
                case "makeup":
                    if (!a.State.Plans.Any(p => p.Kind == "makeup" && p.Who == talk.B))
                        a.State.Plans.Add(new LifePlan { Kind = "makeup", Who = talk.B, Other = ask.Other, Tries = 1 });
                    MadeUp(talk, a, b, t, Paid(talk.A), !flare && Did(talk.B, "accept") && !Did(talk.B, "refuse"));
                    break;
                case "confront":
                    if (flare || Did(talk.A, "leave") || Did(talk.B, "leave"))
                        Quarrel(talk, a, b, place, t, null);
                    else if (Did(talk.A, "accept"))
                    {
                        // It was talked out: on terms again.
                        talk.Outcome = "mended";
                        talk.Notable = true;
                        talk.Seconds = 5 * Minute;
                        Reconcile(a, b, Tongue.S("当面说开了"), t);
                    }
                    else
                    {
                        talk.Outcome = "talked";
                        talk.Notable = true;
                        talk.Seconds = 5 * Minute;
                        a.State.Plans.RemoveAll(p => p.Kind == "confront" && p.Who == talk.B);
                    }
                    break;
                default:
                    // A talk someone meant to have: whatever it was about, the world keeps what was done in it.
                    a.State.Plans.RemoveAll(p => p.Kind == "talk" && p.Who == talk.B);
                    talk.Notable = true;
                    talk.Seconds = 5 * Minute;
                    _last[Key("chat", talk.A, talk.B)] = t;
                    if (flare)
                    {
                        Quarrel(talk, a, b, place, t, null);
                        break;
                    }
                    foreach (var (from, to) in new[] { (a, b), (b, a) })
                    {
                        double give = Math.Min(Paid(from.State.Person.Id), from.State.Money);
                        if (give > 0)
                        {
                            from.State.Money -= give;
                            to.State.Money += give;
                            talk.Amount += give;
                            // Paid to someone they owe: it goes against the debt.
                            var owed = Debt(from.State.Person.Id, to.State.Person.Id);
                            if (owed != null)
                                owed.Amount = Math.Max(0, owed.Amount - give);
                        }
                    }
                    // Had by a story that was not so: seen through some days on, as any such story.
                    foreach (var (x, y) in new[] { (a, b), (b, a) })
                        if (said.Acts.FirstOrDefault(q => q.Kind == "tell" && q.What == "need" && !q.True && q.Who == PersonOf(x)) is LifeTalkAct tale && Math.Floor(Paid(PersonOf(y))) is double had && had >= 1
                            && talk.Amount >= had && y != _player && !Own(x, PersonOf(y)))
                        {
                            var lie = Does("say", PersonOf(x), PersonOf(y), talk.Place, t, ask.Wrong, "need", false, got: true);
                            (lie.Mind, lie.Amount, lie.Meant, lie.Thought) = (PersonOf(x) == ask.A ? ask.Think : "", had, Tongue.F($"跟{Name(PersonOf(y))}说：「{tale.Text}」", "deed"), ask.Origin);
                            lie.Found = t + (2 + 8 * Hash(x.Index, lie.Id, 0, 367)) * Day;
                        }
                    foreach (var act in said.Acts)
                        if ((act.Kind == "give" || act.Kind == "credit") && (act.Who == talk.A || act.Who == talk.B))
                            GiveGoods(act.Who == talk.A ? a : b, act.Who == talk.A ? b : a, act, talk, t);
                    Promises(talk, said.Acts, t);
                    talk.Outcome = Did(talk.B, "refuse") ? "refused" : Did(talk.B, "accept") || Did(talk.B, "promise") || Did(talk.B, "give") || Did(talk.B, "credit") ? "agreed" : "talked";
                    Nudge(a, talk.B, talk.Outcome == "refused" ? -.04 : .03, null, Acquainted);
                    Nudge(b, talk.A, talk.Outcome == "refused" ? -.02 : .03, null, Acquainted);
                    break;
            }
            if (sour && talk.Outcome != "quarrel")
                PartedSour(talk, a, b, t);
            // Ties agreed in it (M5): marriage, hire, apprenticeship, handing over a shop; quitting or dismissing.
            if (talk.Outcome != "quarrel")
                Ties(talk, said.Acts, t);
            // What was said of somebody else in it is said, true or not, and does what such words do.
            foreach (var act in said.Acts.Where(x => x.Kind == "tell" && (x.Who == talk.A || x.Who == talk.B)).Take(3).ToList())
            {
                int before = _wrongs.Count;
                Tells(talk, act.Who == talk.A ? a : b, act.Who == talk.A ? b : a, act, t);
                if (act.Who == ask.A)
                    foreach (var w in _wrongs.Skip(before).Where(x => x.By == ask.A))
                        (w.Thought, w.Mind, w.Cause) = (ask.Origin, ask.Think, w.Cause > 0 ? w.Cause : ask.Wrong);
            }
            if (ask.Kind == "talk")
            {
                CameOf(a, ask.About, Tongue.F($"找{Name(ask.B)}谈过：{ask.About}"));
                AimDid(a, ask.Aim, Tongue.F($"找{Name(ask.B)}谈过：{Bare(ask.About)}") + (talk.Outcome == "quarrel" ? Tongue.S("，吵了一架") : talk.Agreements.Count > 0 ? Tongue.F($"，说定了：{string.Join(Tongue.S("，"), talk.Agreements)}") : ""), t);
            }
            if (ask.Kind == "talk" && talk.Outcome != "quarrel")
            {
                // Paid back to their face what was taken; sought out to be thanked for what they had done unasked.
                foreach (var (x, y) in new[] { (a, b), (b, a) })
                    GivenBack(x, y, Math.Min(Paid(PersonOf(x)), talk.Amount), t);
                if (Wrong(ask.Wrong) is LifeWrong good && good.Good && good.To == ask.A && good.By == ask.B)
                    Settled(good, "thanked", t);
            }
            // Walked off: they leave the place soon.
            foreach (var x in new[] { a, b })
                if (Did(x.State.Person.Id, "leave") && x.State.Place != x.State.Person.Work)
                {
                    x.Fleeing = true;
                    Queue(x, t + Minute);
                }
            // Their lines, spread over the talk (at least half a minute each).
            talk.Seconds = Math.Max(talk.Seconds, said.Lines.Count * .5 * Minute);
            double each = said.Lines.Count == 0 ? 0 : talk.Seconds / said.Lines.Count;
            for (int i = 0; i < said.Lines.Count; ++i)
                talk.Lines.Add(new LifeLine { Who = said.Lines[i].Who, Text = said.Lines[i].Text, Motion = said.Lines[i].Motion, At = i * each, Seconds = each });
            Record(talk, a, b, t);
            // The two stay to the end of it.
            foreach (var x in new[] { a, b })
                if (x.Next < t + talk.Seconds)
                    Queue(x, t + talk.Seconds);
            _pendingA = _pendingB = null;
            _pendingHere = null;
            return talk;
        }

        /// <summary>
        /// What was promised in a talk someone meant to have becomes the world's (4.1, agreements): a promise to pay so many coins is a
        /// debt to the other, due in so many days (they may come asking for it then); a promise to do something is a promise both
        /// carry until it is due (plans "promise" and "promised": shown to their minds, gone when the day has passed).
        /// </summary>
        void Promises(LifeTalk talk, List<LifeTalkAct> acts, double t)
        {
            foreach (var act in acts.Where(x => x.Kind == "promise"))
            {
                string to = act.Who == talk.A ? talk.B : talk.A;
                if (!_byId.TryGetValue(act.Who, out var x) || !_byId.TryGetValue(to, out var y))
                    continue;
                double days = Math.Max(1, Math.Min(30, act.Days > 0 ? act.Days : 3));
                string about = act.What?.Length > 0 ? act.What : talk.About.Length > 0 ? talk.About : Tongue.S("说定的事");
                if (act.Amount > 0)
                {
                    var debt = PromisedDebt(act.Who, to, act.Amount, act.What ?? "", t);
                    debt.Promised = t + days * Day;
                    debt.Asked = t;
                }
                else
                {
                    x.State.Plans.RemoveAll(p => p.Kind == "promise" && p.Who == to);
                    y.State.Plans.RemoveAll(p => p.Kind == "promised" && p.Who == act.Who);
                    x.State.Plans.Add(new LifePlan { Kind = "promise", Who = to, Why = about, After = t, Before = t + days * Day });
                    y.State.Plans.Add(new LifePlan { Kind = "promised", Who = act.Who, Why = about, After = t, Before = t + days * Day });
                }
            }
        }

        // The debt a promise to pay is: said to be 还账 (the word the questions ask for), what they owe already (when some of it comes back;
        // a bigger sum agreed on is what it comes to); else so much more.
        LifeDebt PromisedDebt(string who, string to, double amount, string about, double t)
        {
            var debt = Debt(who, to);
            if (debt == null)
                _debts.Add(debt = new LifeDebt { Debtor = who, Creditor = to, Since = t, Why = Tongue.F($"答应给的（{(about.Length > 0 ? about : Tongue.S("说定的事"))}）") });
            amount = Math.Min(amount, 1000);
            debt.Amount = (about.Contains("还账") || Names.Has(about, "pay (?:back |off )?(?:the|their|his|her|my|your|a)? ?debts?|settle up")) ? Math.Max(debt.Amount, amount) : debt.Amount + amount;
            return debt;
        }

        /// <summary>
        /// Someone means to go and talk to another about something (their mind decided it): they look for them over the next days and,
        /// when they find them (alone: with few people by), the two have it out (kind "talk", the minds' to say).
        /// </summary>
        public bool Intend(string id, string who, string about, bool alone, double days = 2, string from = "night")
        {
            // (The player too, once they live here: P4.)
            if (id == who || !_byId.TryGetValue(id, out var r) || r.Gone || !(_byId.ContainsKey(who) || who == PlayerId && _playerLives) || string.IsNullOrWhiteSpace(about))
                return false;
            r.State.Plans.RemoveAll(p => p.Kind == "talk" && p.Who == who);
            // (Set on facing them, they do not keep out of their way.)
            r.State.Plans.RemoveAll(p => p.Kind == "avoid" && p.Who == who);
            r.State.Plans.Add(new LifePlan { Kind = "talk", Who = who, Why = about.Trim(), Alone = alone, After = Now, Before = Now + days * Day, From = from });
            return true;
        }
    }
}
