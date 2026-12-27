using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    public sealed partial class LifeState
    {
        /// <summary>What they have hidden away (goods by id, "" coins): theirs to take out again; nobody who comes for their things finds it.</summary>
        public SortedDictionary<string, double> Stash = new SortedDictionary<string, double>(StringComparer.Ordinal);
        /// <summary>Until when they keep out of sight where they are (game seconds; 0: they do not).</summary>
        public double Lurks;
        /// <summary>When they last left something for somebody of their own accord.</summary>
        public double Left = double.NegativeInfinity;
    }

    /// <summary>Somebody keeping an eye on a place, or on whoever is there: from when until when, and what they saw.</summary>
    public sealed class LifeWatch
    {
        public string Who = "", Place = "", Of = "";
        public double From, Until;
        public List<string> Seen = new List<string>();
    }

    /// <summary>
    /// What is put into somebody's house with nobody to see it, and what comes of that, by rules and in any town, whoever thought of it:
    /// <list type="bullet">
    /// <item>What was taken from them, put back: they find it again, and nobody knows who it was; what was never missed never was.</item>
    /// <item>What was taken from one, put into the house of another: it lies there until the one who lives there comes upon it (and brings it
    /// back, or keeps it and says nothing), or the one it was taken from comes looking, sent there by a word in their ear, and finds it. The
    /// name lost by that is the wrong one's, until the truth is out.</item>
    /// <item>One's own, left for somebody who has nothing: they find it, and do not know whom to thank, unless whoever saw it tells them.</item>
    /// </list>
    /// </summary>
    public sealed partial class LifeWorld
    {
        // The lines of the ledger (their ids) of what lies in a house and has not been come upon yet: it is nobody's for now.
        readonly List<int> _laid = new List<int>();
        readonly List<LifeWatch> _watches = new List<LifeWatch>();

        /// <summary>The good done to people and not thanked for yet, the newest first.</summary>
        IEnumerable<LifeWrong> OpenGoods(double t)
        {
            for (int i = _wrongs.Count - 1; i >= 0 && t - _wrongs[i].Time <= WrongFades; --i)
                if (_wrongs[i].Good && _wrongs[i].Settled <= 0)
                    yield return _wrongs[i];
        }

        /// <summary>What it is that was seen, or is told of: of something given back in secret, that they had it to give back.</summary>
        LifeWrong Told(LifeWrong w) => w != null && w.Act == "put" && w.Kind.Length == 0 ? Wrong(w.Cause) ?? w : w;

        // ── having it, handing it on ──

        /// <summary>How much of it they can lay hands on: on them, or laid by at home (what they have hidden is not in it).</summary>
        double HasOf(Resident r, string goods) => goods.Length == 0 ? r.State.Money
            : Have(r.State.Stock, goods) + (r.State.Person.Home.Length > 0 && _larders.TryGetValue(r.State.Person.Home, out var larder) ? Have(larder, goods) : 0);

        void LetsGo(Resident r, string goods, double n)
        {
            if (goods.Length == 0)
            {
                r.State.Money -= n;
                return;
            }
            double hand = Math.Min(n, Have(r.State.Stock, goods));
            if (hand > 0)
                Add(r.State.Stock, goods, -hand);
            if (n - hand > 0)
                Add(LarderOf(r.State.Person.Home), goods, hand - n);
        }

        void Gets(Resident r, string goods, double n)
        {
            if (goods.Length == 0)
                r.State.Money += n;
            else
                Add(Goods(goods)?.Food == true && r.State.Person.Home.Length > 0 ? LarderOf(r.State.Person.Home) : r.State.Stock, goods, n);
        }

        // ── putting it there ──

        /// <summary>
        /// Put down in somebody's house, nobody of it awake: their own, or what was taken before (`was`). When it will be come upon, and who saw
        /// them about there.
        /// </summary>
        LifeWrong Lays(Resident r, Resident to, string goods, double n, LifeWrong was, LifePlace place, List<Resident> others, double t, int cause = 0)
        {
            // (Taken from one of the house and put back there: back is back, whoever of them it was.)
            string whose = was == null ? "" : Own(to, was.To) ? PersonOf(to) : was.To;
            var w = Acts(r, new LifeAct { Do = "put", Who = PersonOf(to), What = goods, Amount = n, Of = whose }, place.Id, t, was?.Id ?? cause);
            Overlooked(r, w, place, others, Night(t), t);
            // Laid on somebody it is put where they do not look every day.
            if (w.Kind == "planted")
                w.Found += (1 + 3 * Hash(r.Index, w.Id, 0, 382)) * Day;
            return w;
        }

        /// <summary>There with it, and somebody of the house is awake: what they were about is plain.</summary>
        void CaughtLaying(Resident r, Resident by, Resident to, string goods, double n, LifeWrong was, LifePlace place, double t, string said = "")
        {
            string me = PersonOf(r);
            if (was != null && !Own(to, was.To))
            {
                var tried = Acts(r, new LifeAct { Do = "put", Who = PersonOf(to), What = goods, Of = was.To }, place.Id, t, was.Id);
                Caught(r, by, to, tried, place, t, said);
                TellsWhose(by, tried, t);
                return;
            }
            var w = Acts(r, new LifeAct { Do = "put", Who = PersonOf(to), What = goods, Amount = n, Of = was == null ? "" : PersonOf(to) }, place.Id, t, was?.Id ?? 0);
            _laid.Remove(w.Id);
            w.Lies = false;
            w.Noticed = t;
            w.Saw.Add(PersonOf(by));
            Gets(to, goods, n);
            Comes(t, by, w);
            if (was == null)
            {
                Learns(to, w, "", t);
                return;
            }
            // Brought back, and met at it: whose doing it was is known, and that they could not live with it.
            was.Back = true;
            if (was.Settled <= 0 && _byId.TryGetValue(was.To, out var robbed) && !robbed.Gone)
            {
                Learns(robbed, was, "", t);
                Nudge(robbed, me, .2, null);
                Settled(was, "returned", t);
                Dropped(was);
            }
        }

        // What they meant to do about it is over.
        void Dropped(LifeWrong w)
        {
            if (_byId.TryGetValue(w.To, out var to))
                to.State.Plans.RemoveAll(p => p.Wrong == w.Id && (p.Kind == "strike" || p.Kind == "accuse" || p.Kind == "steal" || p.Kind == "spoil" || p.Kind == "search"));
        }

        // ── coming upon it ──

        /// <summary>At home, up and about: what was put there is come upon.</summary>
        void FindsLaid(Resident r, double t)
        {
            if (r == _player || r.State.Walking || !AdultNow(r))
                return;
            foreach (int id in _laid.ToList())
                if (Wrong(id) is LifeWrong w && t >= w.Found && w.Place == r.State.Place && (w.To == PersonOf(r) || r.State.Person.Home == w.Place))
                    ComesUpon(r, w, t);
        }

        void ComesUpon(Resident r, LifeWrong w, double t)
        {
            _laid.Remove(w.Id);
            w.Lies = false;
            w.Noticed = t;
            var s = r.State;
            string me = PersonOf(r), place = PlaceName(w.Place), what = Over(w);
            var was = Wrong(w.Cause);
            Gets(r, w.Goods, w.Amount);
            if (w.Good)
            {
                s.Mood = Math.Min(1, s.Mood + .35);
                Remember(r, "found.left", "", w.Place, .5, t);
                GoesRound(r, "gift", w, Tongue.F($"{place}多了 {what}，不知道是谁放的。"), t);
                return;
            }
            if (w.Kind.Length == 0)
            {
                if (was == null)
                    return;
                was.Back = true;
                bool missed = was.Noticed > 0, open = was.Settled <= 0;
                Settled(was, "returned", t);
                Dropped(was);
                // (Never missed, never gone.)
                if (!missed || !open)
                    return;
                s.Mood = Math.Min(1, s.Mood + .25);
                if (was.Known > 0)
                    Nudge(r, was.By, .15, null);
                Remember(r, "found.back", "", w.Place, .3, t);
                GoesRound(r, "returned", was, was.Known > 0 ? Tongue.F($"{Name(was.To)}丢的 {what}又回来了。") : Tongue.F($"{Name(was.To)}丢的 {what}又回来了，不知道是谁放回来的。"), t);
                return;
            }
            // Somebody else's, in one's own house.
            s.Mood = Math.Max(-1, s.Mood - .15);
            Remember(r, "found.strange", "", w.Place, -.3, t);
            bool knows = KnowsMissing(r, was);
            React(me, Tongue.F($"你在{place}翻出了不是自己家的东西：{what}。") + (knows ? Tongue.F($"{Name(was.To)}前些日子丢的就是这个。") : ""), knows ? was.To : "", w.Place, t, w.Id);
            if (knows)
                TakesBack(r, w, t);
        }

        // It is talked of: by whoever it happened to, and whoever is there.
        void GoesRound(Resident r, string kind, LifeWrong of, string text, double t)
        {
            var n = NewNews(kind, PersonOf(r), "", r.State.Place, t, of.Amount, .6, false, text);
            n.Wrong = of.Id;
            Hear(r, n, "", true, t, "");
            if (_present.TryGetValue(r.State.Place, out var here))
                foreach (var x in here.Where(x => x != r && Awake(x)).ToList())
                    Hear(x, n, PersonOf(r), false, t, "");
            React(PersonOf(r), text, "", r.State.Place, t);
        }

        bool KnowsMissing(Resident r, LifeWrong was) => was != null && r.State.Heard.Any(h => h.News.Kind == "theft" && h.News.Wrong == was.Id);

        /// <summary>They have what is somebody's and know whose: brought back by whoever has the conscience for it; the rest keep it, and say nothing. (A mind's own to settle.)</summary>
        void TakesBack(Resident r, LifeWrong w, double t)
        {
            if (MindDeeds)
                return;
            if (Wrong(w.Cause) is LifeWrong was && !was.Back && Hash(r.Index, w.Id, 0, 383) < .1 + .9 * Honest(r))
                Means(r, "bring", was.To, w, t, 6, Hour);
        }

        // Word of what is missing, come to somebody who has it at home and did not know whose it was.
        void KnowsWhose(Resident h, int missing, double t)
        {
            foreach (var w in OpenWrongs(t).Where(x => x.Kind == "planted" && x.Cause == missing && x.To == PersonOf(h) && x.Noticed > 0).ToList())
                if (!MindDeeds)
                    TakesBack(h, w, t);
                else if (Wrong(missing) is LifeWrong was && !was.Back)
                    ComesToHear(h, Tongue.F($"你听说{Name(was.To)}丢了{Over(w)}。你在自己家翻出来的，看来就是这个。"), was.To, w, t);
        }

        /// <summary>Come to give back what was found at home: believed, or taken for the one who had it.</summary>
        void Brings(LifeTalk talk, Resident a, Resident b, double t)
        {
            var w = Wrong(a.State.Plans.FirstOrDefault(p => p.Kind == "bring" && p.Who == talk.B)?.Wrong ?? 0);
            a.State.Plans.RemoveAll(p => p.Kind == "bring" && p.Who == talk.B);
            var was = Wrong(w?.Cause ?? 0);
            double n = w == null ? 0 : Math.Floor(Math.Min(w.Amount, HasOf(a, w.Goods)));
            if (was == null || was.Back || n < 1)
            {
                talk.Kind = "chat";
                Chat(talk, a, b, t);
                return;
            }
            Acts(a, new LifeAct { Do = "give", Who = talk.B, What = w.Goods, Amount = n }, talk.Place, t, w.Id);
            was.Back = true;
            was.Noticed = was.Noticed > 0 ? was.Noticed : t;
            talk.Notable = true;
            talk.Seconds = 5 * Minute;
            talk.Amount = n;
            talk.Detail = w.Goods;
            talk.About = Tongue.F($"在自己家翻出了{Theirs(was)}，拿来还");
            var pb = b.State.Person;
            if (.45 + .3 * pb.Trait("warm") + .5 * b.State.Close(talk.A) - .4 * a.State.Shame - (was.Suspect == talk.A ? .35 : 0) - .2 * pb.Trait("temper") + .4 * (Hash(b.Index, w.Id, a.Index, 384) - .5) > .3)
            {
                talk.Outcome = "cleared";
                was.Cleared.Add(talk.A);
                Forgets(was, talk.A);
                Nudge(b, talk.A, .18, Tongue.S("把我丢的东西送了回来"), Mended);
                b.State.Mood = Math.Min(1, b.State.Mood + .25);
                return;
            }
            talk.Outcome = "doubted";
            was.Suspect = talk.A;
            Wronged(b, a, was, talk.Place, t);
            Nudge(b, talk.A, -.15, Tongue.S("疑心他拿了我的东西"));
        }

        // Not they, after all.
        static void Forgets(LifeWrong was, string who)
        {
            if (was.Suspect == who)
                was.Suspect = "";
            if (was.Blamed == who)
                was.Blamed = "";
        }

        /// <summary>Somebody is taken for it who did not do it, and knows it.</summary>
        LifeWrong Wronged(Resident by, Resident who, LifeWrong was, string place, double t)
        {
            var f = Acts(by, new LifeAct { Do = "say", Who = PersonOf(who), Of = "deed", True = false }, place, t, was.Id);
            f.Noticed = f.Known = t;
            Nudge(who, PersonOf(by), -(.2 + .15 * who.State.Person.Trait("proud")), WrongWhy(f));
            Sour(who, PersonOf(by), 3, WrongWhy(f), t);
            who.State.Mood = Math.Max(-1, who.State.Mood - .35);
            Remember(who, "wronged.accused", PersonOf(by), place, -.6, t);
            return f;
        }

        // ── a word in their ear, and looking for it ──

        /// <summary>Told who has it, true or not: they go and look at that one's house.</summary>
        void PointsAt(Resident b, LifeWrong w, string who, string teller, double t)
        {
            w.Noticed = w.Noticed > 0 ? w.Noticed : t;
            if (!_byId.TryGetValue(who, out var of) || of.Gone || who == PersonOf(b))
                return;
            // (Not of one of theirs.)
            if (Own(b, who) || b.State.Close(who) - b.State.Close(teller) > .8)
            {
                Nudge(b, teller, -.15, Tongue.S("跟我说过没影的话"));
                return;
            }
            (w.Suspect, w.Blamed, w.Tip) = (who, who, teller);
            Nudge(b, who, -.2, Tongue.S("疑心他拿了我的东西"));
            b.State.Plans.RemoveAll(p => p.Kind == "accuse" && p.Who == who && p.Wrong == w.Id);
            // (Whether they go and look there is theirs.)
            if (MindDeeds)
            {
                ComesToHear(b, Tongue.F($"{Name(teller)}跟你说，{Missing(w)}，东西在{Name(who)}家。"), who, w, t);
                return;
            }
            if (of.State.Person.Home.Length > 0 && Means(b, "search", who, w, t, 5, Hour) is LifePlan plan)
                plan.Place = of.State.Person.Home;
        }

        /// <summary>Come to somebody's house to look for what was taken from them.</summary>
        void Searches(Resident r, LifePlace place, List<Resident> here, double t)
        {
            var plan = r.State.Plans.FirstOrDefault(p => p.Kind == "search" && p.Place == place.Id);
            if (plan == null)
                return;
            r.State.Plans.Remove(plan);
            var w = Wrong(plan.Wrong);
            if (w == null || w.Settled > 0 || w.Known > 0 || !_byId.TryGetValue(plan.Who, out var of) || of.Gone)
                return;
            string me = PersonOf(r), them = plan.Who;
            r.State.Until = t + 15 * Minute;
            w.Faced = t;
            var home = here.Where(x => x != r && Awake(x) && Own(x, them)).ToList();
            var lies = _laid.Select(Wrong).FirstOrDefault(x => x.Cause == w.Id && x.Place == place.Id && x.Kind == "planted");
            if (lies == null)
            {
                // Nothing of theirs there: it was not they, and whoever said so was wrong, or lied.
                w.Cleared.Add(them);
                Forgets(w, them);
                if (w.Tip.Length > 0)
                    Nudge(r, w.Tip, -.2, Tongue.S("跟我说过没影的话"));
                foreach (var x in home)
                    Nudge(x, me, -.12, Tongue.S("疑心到我头上"));
                return;
            }
            _laid.Remove(lies.Id);
            lies.Lies = false;
            lies.Noticed = t;
            w.Back = true;
            Gets(r, lies.Goods, lies.Amount);
            w.Suspect = w.Blamed = them;
            Nudge(r, them, -.4, WrongWhy(w));
            Sour(r, them, 4, WrongWhy(w), t);
            Remember(r, "found.there", them, place.Id, -.5, t);
            var f = Wronged(r, of, w, place.Id, t);
            // Whatever they say to it: it lay in their house.
            f.Cost = .45;
            of.State.Shame = Math.Min(4, of.State.Shame + f.Cost);
            string text = Tongue.F($"{Name(me)}在{PlaceName(place.Id)}翻出了自己丢的{Over(lies)}。");
            var n = NewNews("accused", me, them, place.Id, t, w.Amount, .9, true, text);
            n.Wrong = w.Id;
            Hear(r, n, "", true, t, "");
            Hear(of, n, "", home.Contains(of), t, "");
            foreach (var x in home.Where(x => x != of))
                Hear(x, n, "", true, t, "");
            React(them, Tongue.F($"{text}你没拿过，不知道是谁放在你家的。"), me, of.State.Place, t, f.Id);
            // Asked how they came to look there, they may say who sent them.
            if (w.Tip.Length > 0 && Hash(r.Index, w.Id, of.Index, 385) < .45
                && _wrongs.Skip(w.Id).FirstOrDefault(x => x.Act == "say" && x.By == w.Tip && x.To == them && x.Cause == w.Id && x.Known <= 0) is LifeWrong lie)
                Learns(of, lie, me, t);
        }

        /// <summary>Whoever knows that something was put into their house tells the one it was taken from.</summary>
        void TellsWhose(Resident v, LifeWrong w, double t)
        {
            if (!MindDeeds && w.Kind == "planted" && Wrong(w.Cause) is LifeWrong was && was.Known <= 0 && was.Settled <= 0 && was.To != PersonOf(v))
                Means(v, "tellon", was.To, was, t, 7, Hour);
        }

        // ── kindness ──

        /// <summary>Now and then, by those with a warm heart and enough: somebody they know has next to nothing, and would not ask.</summary>
        void Kindly(Resident r, double t)
        {
            var s = r.State;
            double warm = s.Person.Trait("warm");
            if (r == _player || warm < .55 || s.Money < 30 || t - s.Left < 25 * Day || !AdultNow(r) || Sick(r, t) || s.Plans.Any(p => p.Kind == "leave")
                || Hash(r.Index, DayOf(t), 0, 386) >= .008 * (warm - .3))
                return;
            var to = s.Bonds.Where(b => b.Value.Close > .02 && !Own(r, b.Key)).Select(b => _byId.TryGetValue(b.Key, out var x) ? x : null)
                .Where(x => x != null && x != _player && !x.Gone && AdultNow(x) && x.State.Person.Home.Length > 0 && x.State.Person.Habit.Count > 0 && (x.State.Money < 4 || HungerTells && x.State.Fasted > 10))
                // (Whoever once did as much for them first.)
                .OrderByDescending(x => s.Close(PersonOf(x)) + (_wrongs.Any(w => w.Good && w.By == PersonOf(x) && w.To == PersonOf(r) && w.Known > 0) ? .6 : 0)).ThenBy(x => x.Index).FirstOrDefault();
            if (to == null)
                return;
            s.Left = t;
            Creeps(r, to, "leave", null, t, to.State.Person.Home);
        }

        // What they leave: something to eat where there is hunger and they have plenty, else coins.
        (string Goods, double Much) Spares(Resident r, Resident to, double t)
        {
            if (HungerTells && to.State.Fasted > 10 && r.State.Person.Home.Length > 0 && _larders.TryGetValue(r.State.Person.Home, out var larder)
                && larder.Where(kv => kv.Value >= 8 && Goods(kv.Key)?.Food == true).OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key).FirstOrDefault() is string food)
                return (food, 3);
            return ("", Math.Floor(Math.Min(.2 * r.State.Money, 4 + 8 * Hash(r.Index, DayOf(t), to.Index, 387))));
        }

        /// <summary>They know now who did them good.</summary>
        void Grateful(Resident v, LifeWrong w, string from, double t)
        {
            w.Known = t;
            w.Noticed = w.Noticed > 0 ? w.Noticed : t;
            w.From = from;
            Nudge(v, w.By, .35, Tongue.S("悄悄帮过我"));
            v.State.Mood = Math.Min(1, v.State.Mood + .3);
            Remember(v, "kindness", w.By, w.Place, .8, t);
            // (What there was between them weighs less.)
            foreach (var old in OpenWrongs(t).Where(x => x.By == w.By && x.To == PersonOf(v) && x.Known > 0).ToList())
                Settled(old, "letgo", t);
            React(PersonOf(v), Tongue.F($"你知道了：{WrongWords(w)}。"), w.By, v.State.Place, t, w.Id);
            if (!MindDeeds && _byId.TryGetValue(w.By, out var by) && !by.Gone)
                Means(v, "thank", w.By, w, t, 8, Hour);
        }

        void Thanks(LifeTalk talk, Resident a, Resident b, double t)
        {
            var w = Wrong(a.State.Plans.FirstOrDefault(p => p.Kind == "thank" && p.Who == talk.B)?.Wrong ?? 0);
            a.State.Plans.RemoveAll(p => p.Kind == "thank" && p.Who == talk.B);
            if (w == null || w.Settled > 0)
            {
                talk.Kind = "chat";
                Chat(talk, a, b, t);
                return;
            }
            Settled(w, "thanked", t);
            talk.Outcome = "ok";
            talk.Notable = true;
            talk.Seconds = 4 * Minute;
            talk.About = WrongWords(w);
            Nudge(a, talk.B, .1, null, Mended);
            Nudge(b, talk.A, .15, Tongue.S("记着我的好"), Mended);
            b.State.Mood = Math.Min(1, b.State.Mood + .25);
            // Out now, before whoever is by: they are thought the better of for it.
            if (talk.Saw.Count == 0)
                return;
            talk.News = NewNews("kindness", talk.B, talk.A, talk.Place, t, w.Amount, .55, false, WrongWords(w) + Tongue.S("。"));
            Witnessed(talk, t);
        }

        // ── keeping an eye on a place; keeping out of sight; keeping things out of sight ──

        bool Lurking(Resident r, double t) => r.State.Lurks > t;

        void WatchSees(Resident r, string place, double t, string bound)
        {
            foreach (var w in _watches)
                if (w.Place == place && w.Who != PersonOf(r) && t >= w.From && t <= w.Until && w.Seen.Count < 8)
                    w.Seen.Add($"{LifeLog.Clock(t)} " + (bound == null ? Tongue.F($"{Name(PersonOf(r))}来了") : Tongue.F($"{Name(PersonOf(r))}往{PlaceName(bound)}去了")));
        }

        /// <summary>Whoever watched long enough: what they saw is theirs to know.</summary>
        void WatchesEnd(double t)
        {
            foreach (var w in _watches.Where(w => t >= w.Until).ToList())
            {
                _watches.Remove(w);
                if (!_byId.TryGetValue(w.Who, out var r) || r.Gone)
                    continue;
                string text = Tongue.F($"守在{PlaceName(w.Place)}，") + (w.Seen.Count > 0 ? Tongue.F($"看见：{string.Join(Tongue.S("；"), w.Seen)}。") : Tongue.S("什么也没看见。"));
                Hear(r, NewNews("saw", w.Who, w.Of, w.Place, t, 0, .3, false, text), "", true, t, "");
                React(w.Who, text, w.Of, w.Place, t);
            }
        }

        /// <summary>Put away where nobody finds it (coins or goods of theirs), or taken out again.</summary>
        string Stashes(Resident r, string goods, double n, bool away)
        {
            n = Math.Floor(Math.Min(n > 0 ? n : double.MaxValue, away ? HasOf(r, goods) : Have(r.State.Stash, goods)));
            if (n < 1)
                return "nothing of it";
            if (away)
            {
                LetsGo(r, goods, n);
                Add(r.State.Stash, goods, n);
            }
            else
            {
                Add(r.State.Stash, goods, -n);
                Gets(r, goods, n);
            }
            return "";
        }

        // Down to the last coins, or gone from the world: what was put away comes out.
        void Unstash(Resident r, bool all)
        {
            foreach (var kv in r.State.Stash.ToList())
                if (all || kv.Key.Length == 0 && r.State.Money < 3)
                    Stashes(r, kv.Key, 0, false);
        }
    }
}
