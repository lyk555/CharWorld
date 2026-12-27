using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// A moment somebody is coming to where they could go either way (节骨眼): what it is about, with whom, over which line of the ledger. The dice
    /// say only that it comes to them; what they do when they stand before it is asked of themselves (LifeWorld.Meets, FinishReaction).
    /// </summary>
    public sealed class LifeCrux
    {
        /// <summary>
        /// wrong: done to them; kin: done to one of theirs; own: what they did themselves; saw: what they saw somebody do; good: done for them
        /// unasked; want: hard up, and something to be had; foe: somebody they cannot stand; trade: a buyer who does not look; poor: somebody
        /// they know has next to nothing; shame: the whole town talks of what they did.
        /// </summary>
        public string Kind = "", Who = "";
        public int Wrong;
        public double After, Before;
    }

    /// <summary>One they came to before: what stood before them, what they thought, what they did about it, or that they let it be.</summary>
    public sealed class LifeHeld
    {
        public string Kind = "", Who = "", What = "", Thought = "", Did = "";
        public int Wrong;
        public double Time;
        /// <summary>What they settled on and have not gone about yet, as their plan has it ("" none, or it is behind them).</summary>
        public string Means = "";
        /// <summary>They did nothing: held back, or let it pass.</summary>
        public bool Held;
    }

    public sealed partial class LifeState
    {
        /// <summary>What they are coming to (null: nothing); what they came to before, the latest last. (Kept only with minds.)</summary>
        public LifeCrux Crux;
        public readonly List<LifeHeld> Before = new List<LifeHeld>();
    }

    /// <summary>
    /// With minds (MindDeeds) no rule settles for anybody whether they steal, tell, own up, hit back or let it go: the places where the rules
    /// alone would throw for it (LifeWrongs, LifeLaid) bring them to the moment instead, and the world stops and asks (docs, step 3). Without
    /// minds, and over years lived at once, the rules think for them as before.
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>How many such moments a town has in a day at most; what does not come to its turn passes, and is thrown for by nobody.</summary>
        public const int CruxesADay = 12;

        /// <summary>Of those who saw one and the same thing, so many come to it in a day: a crowd's would leave no room for whoever it was done to.</summary>
        public const int SawADay = 3;

        // How many there were, by day (only the last is kept).
        int _cruxDay = -1, _cruxes;

        // How near they must pass to see that nobody is in (metres).
        const double PassesBy = 30;

        // What the rules alone would have somebody mean to do: not theirs, once they think for themselves.
        static readonly HashSet<string> RulesMean = new HashSet<string> { "steal", "spoil", "putback", "plant", "leave", "strike", "accuse", "ownup", "swindle", "cheat", "tellon", "hush", "bring", "thank", "search" };

        /// <summary>The minds take over: what the dice had settled for people and is not done yet is let go; they come to it themselves.</summary>
        public void TheirsToSettle()
        {
            foreach (var r in _people)
                foreach (var plan in r.State.Plans.Where(p => p.From.Length == 0 && RulesMean.Contains(p.Kind)).ToList())
                {
                    r.State.Plans.Remove(plan);
                    if (Wrong(plan.Wrong) is LifeWrong w && w.Settled <= 0)
                        Comes(r, w.Good ? w.To == PersonOf(r) ? "good" : "saw" : w.By == PersonOf(r) ? "own" : w.To == PersonOf(r) ? "wrong" : Own(r, w.To) ? "kin" : "saw", w.By == PersonOf(r) ? w.To : w.By, w, Now, 3);
                }
        }

        // It is coming to them (one at a time; what is over something that happened goes before what is over nothing yet).
        void Comes(Resident r, string kind, string who, LifeWrong over, double t, double days, double after = 0)
        {
            var now = r.State.Crux;
            if (r == _player || !AdultNow(r) || now != null && t <= now.Before && (now.Wrong > 0 || over == null))
                return;
            r.State.Crux = new LifeCrux { Kind = kind, Who = who, Wrong = over?.Id ?? 0, After = t + after, Before = t + days * Day };
        }

        int Times(Resident r, LifeWrong w) => r.State.Before.Count(x => x.Wrong == w.Id);

        bool Lately(Resident r, string kind, double t, double days) => r.State.Before.Any(x => x.Kind == kind && t - x.Time < days * Day);

        /// <summary>
        /// Once a day, in place of the rules' throwing for what they do (ThinksOfWrongs): whether it comes to them today, by how things stand and
        /// not by what they are like (that is for them to show). What they came to and let be comes back less and less.
        /// </summary>
        void Faces(Resident r, double t)
        {
            var s = r.State;
            string me = PersonOf(r);
            // (Its last day is well past, and no night of theirs has said a word of it.)
            if (s.Aim != null && t > s.Aim.Until + 2 * Day)
                AimOver(s, "lapsed", "", t);
            if (s.Crux != null && t > s.Crux.Before)
                s.Crux = null;
            // (Never got round to it.)
            foreach (var was in s.Before.Where(x => x.Means.Length > 0 && !s.Plans.Any(p => p.Why == x.Means && t <= p.Before)).ToList())
                CameOf(r, was.Means, "");
            int day = DayOf(t);
            bool Falls(int over, int salt, double chance) => Hash(r.Index, over, day, salt) < chance;
            if (Lawless > 0)
                foreach (var w in OpenWrongs(t).ToList())
                {
                    double much = Math.Min(3, Lawless) * (.6 + Gravely(w)) * Math.Pow(.55, Times(r, w));
                    if (w.To == me && w.Known > 0)
                    {
                        if (!_byId.TryGetValue(w.By, out var by) || by.Gone)
                        {
                            if (w.By != PlayerId || t - w.Known > 12 * Day)
                                Settled(w, "gone", t);
                        }
                        // (Time does that much by itself.)
                        else if (t - w.Known > 20 * Day && Falls(w.Id, 390, .1))
                            Settled(w, "faded", t);
                        else if (t - w.Known > .4 * Day && !About(r, w.By, t) && Falls(w.Id, 391, .35 * much * (Own(r, w.By) ? .4 : 1)))
                            Comes(r, "wrong", w.By, w, t, 1);
                    }
                    else if (w.To == me && w.Noticed > 0 && w.Suspect.Length > 0 && w.Kind != "slander")
                    {
                        if (!About(r, w.Suspect, t) && Falls(w.Id, 392, .25 * much))
                            Comes(r, "wrong", w.Suspect, w, t, 1);
                    }
                    else if (w.By == me && t - w.Time > .5 * Day)
                    {
                        if (_byId.TryGetValue(w.To, out var to) && !to.Gone && !About(r, w.To, t) && Falls(w.Id, 393, (AskedAfter(r, w) ? .3 : .15) * much))
                            Comes(r, "own", w.To, w, t, 1);
                    }
                    else if (w.By != me && w.Known > 0 && w.Open > 0 && w.To.Length > 0 && Own(r, w.To) && !Own(r, w.By) && t - w.Known < 12 * Day && _byId.ContainsKey(w.By)
                             && Gravely(w) >= .4 && Falls(w.Id, 394, .12 * much))
                        Comes(r, "kin", w.By, w, t, 1);
                    else if (w.Known <= 0 && w.By != me && w.To != me && w.Knowing.Contains(me) && !Own(r, w.By) && Falls(w.Id, 395, .08 * much))
                        Comes(r, "saw", w.By, w, t, 1);
                }
            foreach (var w in OpenGoods(t).Where(w => w.To == me && w.Known > 0 && _byId.ContainsKey(w.By)).ToList())
                if (Falls(w.Id, 396, .3 * Math.Pow(.4, Times(r, w))))
                    Comes(r, "good", w.By, w, t, 2);
            if (s.Crux != null || Sick(r, t))
                return;
            // Nothing done yet, by anybody: only how they are placed.
            double hungry = HungerTells ? Math.Min(1, s.Fasted / 24) : 0;
            var foe = s.Bonds.Where(b => b.Value.Close <= -.3 && _byId.TryGetValue(b.Key, out var x) && !x.Gone && AdultNow(x)).OrderBy(b => b.Value.Close).ThenBy(b => b.Key, StringComparer.Ordinal).Select(b => b.Key).FirstOrDefault();
            if (Lawless > 0 && (s.Short > .3 || hungry > .3) && !Lately(r, "want", t, 10) && Falls(0, 397, .02 * Lawless * (s.Short * s.Short + 1.5 * hungry)))
                Comes(r, "want", "", null, t, 1);
            else if (Lawless > 0 && foe != null && !Lately(r, "foe", t, 10) && Falls(0, 398, .02 * Lawless))
                Comes(r, "foe", foe, null, t, 1);
            else if (Lawless > 0 && Sells(me) && !Lately(r, "trade", t, 14) && Falls(0, 399, .012 * Lawless))
                Comes(r, "trade", "", null, t, 1);
            else if (Aging && Lawless > 0 && s.Shame >= 1.5 && s.Stage == LifeAges.Grown && !Lately(r, "shame", t, 20) && _people.Count(x => !x.Gone) >= 20 && !Household(r).Any(x => x != r && Small(x))
                     && OpenWrongs(t).FirstOrDefault(w => w.By == me && w.Open > 0) is LifeWrong talked && Falls(0, 400, .06 * (s.Shame - 1.2)))
                Comes(r, "shame", talked.To, talked, t, 1);
            else if (s.Money >= 30 && !Lately(r, "poor", t, 20) && Falls(0, 401, .012) && Poor(r) is Resident poor)
                Comes(r, "poor", PersonOf(poor), null, t, 1);
        }

        // They are about it already, with that one.
        static bool About(Resident r, string who, double t) => r.State.Plans.Any(p => p.Who == who && (p.Kind == "talk" || p.Kind == "deed") && t <= p.Before);

        bool Sells(string id) => TradeOf(id) != null || _town.Places.Any(x => !x.Gone && x.Keeper == id && Price(x, "eat") + Price(x, "shop") + Price(x, "drink") > 0);

        // Word has come to them that it is asked after.
        static bool AskedAfter(Resident r, LifeWrong w) => r.State.Heard.Any(h => h.News.Wrong == w.Id && (h.News.Kind == "theft" || h.News.Kind == "accused"));

        // Whether whoever did it can tell that it is known for theirs.
        static bool Aware(LifeWrong w) => w.Known > 0 && (w.ToFace || w.Open > 0 || w.Faced > 0 || w.Act == "hit" || w.Act == "shut" || w.Act == "say" && w.Ear.Length == 0);

        // ── the moment ──

        /// <summary>Somebody has come to a place: it may be the moment for them, or for one there who had them on their mind.</summary>
        void Crosses(Resident r, LifePlace place, List<Resident> here, double t)
        {
            if (!MindDeeds)
                return;
            // (What they have waited for for days goes before what only happens to come.)
            AimComes(r, place, here, t);
            foreach (var x in here.ToList())
                if (x != r && x.State.Aim?.Who == PersonOf(r) && (x.State.Aim.Wait == "meet" || x.State.Aim.Wait == "alone"))
                    AimComes(x, place, here, t);
            Meets(r, place, here, t);
            foreach (var x in here.ToList())
                if (x != r && x.State.Crux?.Who == PersonOf(r))
                    Meets(x, place, here, t);
        }

        // Up, standing still, in nothing else, and the town's number for the day not used up.
        bool MayBeAsked(Resident r, double t) =>
            r != _player && Awake(r) && !r.State.Walking && r.State.Why != LifeWhy.Creep && !(r.State.Talk != null && r.State.Talk.On(t)) && !_reactions.Any(x => x.Who == PersonOf(r))
            && !(_cruxDay == DayOf(t) && _cruxes >= CruxesADay);

        void AskedNow(double t)
        {
            if (_cruxDay != DayOf(t))
                (_cruxDay, _cruxes) = (DayOf(t), 0);
            ++_cruxes;
        }

        void Meets(Resident r, LifePlace place, List<Resident> here, double t, Resident buyer = null)
        {
            var s = r.State;
            var c = s.Crux;
            if (c == null || t < c.After || t > c.Before || !MayBeAsked(r, t))
                return;
            var w = Wrong(c.Wrong);
            if (c.Wrong > 0 && (w == null || w.Settled > 0) || c.Who.Length > 0 && !(_byId.TryGetValue(c.Who, out var gone) && !gone.Gone))
            {
                s.Crux = null;
                return;
            }
            if (c.Kind == "saw" && _people.Count(x => x.State.Before.Any(b => b.Kind == "saw" && b.Wrong == c.Wrong && DayOf(b.Time) == DayOf(t))) >= SawADay)
                return;
            // (They are going about it already.)
            if (c.Who.Length > 0 && About(r, c.Who, t))
                return;
            string who = c.Who, scene = Scene(r, c, w, place, here, t, buyer, ref who);
            if (scene == null)
                return;
            s.Crux = null;
            AskedNow(t);
            _reactions.Add(new LifeReactAsk { Who = PersonOf(r), What = scene, Other = who, Place = place.Id, Time = t, Crux = c.Kind, Wrong = c.Wrong });
        }

        /// <summary>What stands before them, in words: what they know of it and what they can see from where they are, and nothing else; null while it is not the moment.</summary>
        string Scene(Resident r, LifeCrux c, LifeWrong w, LifePlace place, List<Resident> here, double t, Resident buyer, ref string who)
        {
            var s = r.State;
            string me = PersonOf(r), other = c.Who;
            var up = here.Where(x => x != r && Awake(x) && !Lurking(x, t)).ToList();
            bool with = up.Any(x => PersonOf(x) == other);
            // (Not met all day: it comes over them by itself.)
            bool late = t - c.After > 9 * Hour;
            var by = up.Where(x => PersonOf(x) != other).Take(5).Select(x => x == _player ? PlayerName : Name(PersonOf(x))).ToList();
            string there = (other.Length == 0 ? "" : with ? Tongue.F($"{Name(other)}就在跟前，") : Tongue.F($"{Name(other)}不在跟前，"))
                           + (by.Count > 0 ? Tongue.F($"旁边有{string.Join(Tongue.S("、"), by)}。") : Tongue.S("旁边没别人。"));
            string Since(double then) => DayOf(t) - DayOf(then) is int n && n > 0 ? Tongue.F($"这是 {n} 天前的事。") : Tongue.S("这是今天的事。");
            switch (c.Kind)
            {
                case "wrong":
                    if (!with && !late)
                        return null;
                    return (w.Known > 0 ? Tongue.F($"{WrongWords(w)}。{Since(w.Time)}") : Tongue.F($"{Missing(w)}，你疑心是{Name(other)}，没有凭据。")) + there;
                case "kin":
                    if (!with && !late)
                        return null;
                    return Tongue.F($"{WrongWords(w)}。{Since(w.Time)}{Name(w.To)}是你家里人。{there}");
                case "own":
                    if (!with && !late)
                        return null;
                    return Tongue.F($"{WrongWords(w)}。{Since(w.Time)}") + (Aware(w) ? Tongue.F($"{Name(w.To)}知道是你。") : AskedAfter(r, w) ? Tongue.S("这事有人在问，没人问到你头上。") : Tongue.S("没听谁说起过。")) + there;
                case "saw":
                    if (with || w.Known > 0)
                        return null;
                    who = w.To;
                    return Tongue.F($"你知道一件事：{WrongWords(w)}。{Since(w.Time)}") + (up.Any(x => PersonOf(x) == w.To) ? Tongue.F($"{Name(w.To)}就在跟前，看样子还不知道。") : Tongue.F($"{Name(w.To)}不在跟前。"))
                           + (by.Count > 0 ? Tongue.F($"旁边有{string.Join(Tongue.S("、"), by)}。") : Tongue.S("旁边没别人。"));
                case "good":
                    return with || late ? Tongue.F($"你知道了：{WrongWords(w)}。{there}") : null;
                case "shame":
                    return Tongue.F($"镇上都传开了：{WrongWords(w)}。{Since(w.Time)}你在这儿没有成家。{(by.Count > 0 ? Tongue.F($"旁边有{string.Join(Tongue.S("、"), by)}。") : Tongue.S("旁边没别人。"))}");
                case "poor":
                    if (!with && !late || !_byId.TryGetValue(other, out var poor) || poor.State.Money >= 6)
                        return null;
                    return Tongue.F($"看得出{Name(other)}这阵子手头很紧。{there}");
                case "trade":
                    if (buyer == null)
                        return null;
                    who = PersonOf(buyer);
                    return Tongue.F($"{Name(who)}刚在你这儿买了东西，付了钱就收下了，没点数也没看秤。{(up.Count(x => x != buyer) > 0 ? Tongue.S("旁边还有人。") : Tongue.S("旁边没别人。"))}");
                case "want":
                case "foe":
                {
                    string purse = c.Kind == "foe" ? "" : s.Money < 1 ? Tongue.S("你身上一文钱也没有。") : s.Money < 15 ? Tongue.F($"你身上只剩 {s.Money:0} 文。") : Tongue.F($"你身上有 {s.Money:0} 文。");
                    if (c.Kind == "want" && HungerTells && s.Fasted > 10)
                        purse += Tongue.S("你好久没正经吃东西了。");
                    if (c.Kind == "foe" && with)
                        return Tongue.F($"你和{Name(other)}一直不对付。{there}");
                    // Somebody's counter with nobody behind it.
                    if (place.Keeper.Length > 0 && place.Keeper != me && (other.Length == 0 || place.Keeper == other) && _byId.TryGetValue(place.Keeper, out var keeper) && keeper != _player && !keeper.Gone && !Own(r, place.Keeper)
                        && !here.Contains(keeper) && up.Count == 0 && here.All(x => x == r) && (keeper.State.Money >= 6 || keeper.State.Stock.Values.Any(n => n >= 2)))
                    {
                        who = place.Keeper;
                        return Tongue.F($"{purse}你在{PlaceName(place.Id)}，{Name(who)}不在，屋里没别人。");
                    }
                    if (PassedEmpty(r, other, t) is Resident out_)
                    {
                        who = PersonOf(out_);
                        return Tongue.F($"{purse}你来的路上经过{Name(who)}家，里头看着没人。{(up.Count > 0 ? Tongue.F($"眼下你在{PlaceName(place.Id)}，旁边有人。") : Tongue.F($"眼下你在{PlaceName(place.Id)}，旁边没别人。"))}");
                    }
                    // Somebody well off who thinks well of them.
                    if (c.Kind == "want" && up.Where(x => x != _player && AdultNow(x) && !Own(r, PersonOf(x)) && x.State.Money >= 20 && x.State.Close(me) >= .2).OrderByDescending(x => x.State.Close(me)).ThenBy(x => x.Index).FirstOrDefault() is Resident soft)
                    {
                        who = PersonOf(soft);
                        return Tongue.F($"{purse}{Name(who)}就在跟前，手头比你宽裕，待你也不错。");
                    }
                    return null;
                }
                default:
                    return null;
            }
        }

        // Somebody's house on the way they came (`only`: that one's), with nobody in and something to be had.
        Resident PassedEmpty(Resident r, string only, double t)
        {
            var s = r.State;
            Resident best = null;
            double top = 0;
            foreach (var x in _people)
            {
                var p = x.State.Person;
                if (x == r || x == _player || x.Gone || p.Home.Length == 0 || only.Length > 0 && p.Id != only || !AdultNow(x) || Own(r, p.Id) || x.State.Money < 6 && Meals(p.Home) < 4)
                    continue;
                var home = _town.Place(p.Home);
                if (home == null || home.Gone || home.Id == s.Place || _present.TryGetValue(home.Id, out var there) && there.Count > 0 || OffTheWay(s.From, s.To, home.At) > PassesBy)
                    continue;
                double v = 1 + Math.Min(1, x.State.Money / 60) + Hash(r.Index, DayOf(t), x.Index, 402);
                if (v > top)
                    (top, best) = (v, x);
            }
            return best;
        }

        static double OffTheWay(double[] a, double[] b, double[] p)
        {
            double dx = b[0] - a[0], dy = b[1] - a[1], l = dx * dx + dy * dy, k = l < 1e-9 ? 0 : Math.Max(0, Math.Min(1, ((p[0] - a[0]) * dx + (p[1] - a[1]) * dy) / l));
            return Math.Sqrt(Math.Pow(a[0] + k * dx - p[0], 2) + Math.Pow(a[1] + k * dy - p[1], 2));
        }

        // Somebody they get on with, not theirs, who has next to nothing.
        Resident Poor(Resident r) =>
            r.State.Bonds.Where(b => b.Value.Close > .02 && !Own(r, b.Key)).Select(b => _byId.TryGetValue(b.Key, out var x) ? x : null)
                .Where(x => x != null && x != _player && !x.Gone && AdultNow(x) && x.State.Person.Home.Length > 0 && x.State.Person.Habit.Count > 0 && (x.State.Money < 4 || HungerTells && x.State.Fasted > 10))
                .OrderByDescending(x => r.State.Close(PersonOf(x))).ThenBy(x => x.Index).FirstOrDefault();

        // ── what they made of it ──

        // Kept with them, done or not done: the next time they remember.
        void KeepsIt(Resident r, LifeReactAsk ask, LifeReaction answer, bool acted)
        {
            var s = r.State;
            string did = !acted ? answer.Act == "deed" && answer.What.Length > 0 ? Tongue.F($"想{answer.What}，没做成", "deed") : answer.Over ? Tongue.S("算了，不再计较") : Tongue.S("什么也没做")
                : answer.Act == "leave" ? Tongue.S("打定主意离开这儿") : answer.Act == "talk" ? Tongue.F($"打算找{Name(answer.Who.Length > 0 ? answer.Who : ask.Other)}谈：{answer.About}") : Tongue.F($"打算{answer.What}", "deed");
            s.Before.Add(new LifeHeld { Kind = ask.Crux, Who = ask.Other, Wrong = ask.Wrong, Time = ask.Time, What = ask.What, Thought = answer.Think, Did = did, Held = !acted, Means = !acted ? "" : answer.Act == "deed" ? answer.What.Trim() : answer.Act == "talk" ? answer.About.Trim() : "" });
            if (s.Before.Count > 24)
                s.Before.RemoveAt(0);
        }

        // What they settled on at such a moment is done now (`did`), or did not come off ("").
        static void CameOf(Resident r, string what, string did)
        {
            if (r.State.Before.LastOrDefault(x => x.Means.Length > 0 && x.Means == what.Trim()) is LifeHeld was)
                (was.Did, was.Means) = (did.Length > 0 ? did.Trim() : was.Did + Tongue.S("；到头来没成"), "");
        }

        /// <summary>What they came to before, a line each, the latest last: with this one first of all (`who`), else whatever it was.</summary>
        public List<string> CameToBefore(string id, string who = "", int most = 4)
        {
            if (!(StateOf(id) is LifeState s))
                return new List<string>();
            return s.Before.OrderByDescending(x => who.Length > 0 && x.Who == who).ThenByDescending(x => x.Time).Take(most).OrderBy(x => x.Time)
                .Select(x => Tongue.F($"第 {DayOf(x.Time) + 1} 天：{x.What}") + (x.Thought.Length > 0 ? Tongue.F($"当时想：{x.Thought.TrimEnd('。', '.')}。") : "") + Tongue.F($"后来：{x.Did.TrimEnd('。', '.')}。")).ToList();
        }

        /// <summary>What somebody told them of where their things are, or word of whose it is that they found: theirs to say what they do about it.</summary>
        void ComesToHear(Resident r, string text, string other, LifeWrong over, double t)
        {
            // (Not asked now: what was put into their house they do not know the rest of, so it waits for the night.)
            if (!React(PersonOf(r), text, other, r.State.Place, t, over.Id) && over.Kind != "planted")
                Comes(r, "wrong", other, over, t, 2, Hour);
        }
    }
}
