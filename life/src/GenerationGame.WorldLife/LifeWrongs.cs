using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    public sealed partial class LifeState
    {
        /// <summary>How bad their name is (0: nothing known against them): grows with every wrong that comes out, and is forgotten over a season or two.</summary>
        public double Shame;
        /// <summary>When they last began something of the kind of their own accord.</summary>
        public double Wronged = double.NegativeInfinity;
    }

    /// <summary>
    /// What people do to each other that is not right, and what comes of it, all by rules and in any town (no model decides it; with one, it
    /// is put into words by it like any other talk of the rules):
    /// <list type="bullet">
    /// <item>Stealing is done with the body: whoever is hard up, holds something against somebody or has little conscience goes there when
    /// nobody is in, or at night, and takes coins, food or wares, or spoils them. They may be caught at it, or seen by whoever is awake near by
    /// (the player too), or neither; it is found out later, and not by whom.</item>
    /// <item>Deceit: a sad story told for money; short measure; a debt denied to one's face; a theft denied, or put on somebody else; a
    /// tale spread behind a back; money asked for keeping quiet.</item>
    /// <item>It comes out: whoever saw it tells the one it was done to, or gossips, or keeps quiet for a friend; the wrong person is
    /// suspected and asked; a bad conscience owns up. What has come out costs a name: credit, work, and in the end a place in the town.</item>
    /// <item>It is answered, each in their own way: asked for to their face, blows, taking it back, spoiling something, talk behind the
    /// back, the door shut on them, or let go. An answer is itself a wrong, with a cause, and may be answered again, each time less readily;
    /// an apology taken, what was taken paid back, or time ends it. A child may take up what was done to a parent who died.</item>
    /// </list>
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>Where the player stands, told by whoever draws the world (null: at the place they are at).</summary>
        [LifeNotSaved] public double[] PlayerStands;

        /// <summary>A wrong is not brought up again after this; metres from which somebody is seen going in where they have no business.</summary>
        const double WrongFades = 60 * Day, WrongSeen = 30;

        LifeWrong Wrong(int id) => id > 0 && id <= _wrongs.Count ? _wrongs[id - 1] : null;

        /// <summary>The wrongs not settled yet, the newest first.</summary>
        IEnumerable<LifeWrong> OpenWrongs(double t)
        {
            for (int i = _wrongs.Count - 1; i >= 0 && t - _wrongs[i].Time <= WrongFades; --i)
                if (_wrongs[i].Settled <= 0 && !_wrongs[i].Good)
                    yield return _wrongs[i];
        }

        double Lawless => _town.Rules[LifeRules.Wrongs];

        /// <summary>How much of a conscience they have, 0 to 1: as the town's code says (nature honest), else by the rest of their nature and by chance.</summary>
        double Honest(Resident r)
        {
            var p = r.State.Person;
            return p.Nature.TryGetValue("honest", out double said) ? said : Math.Max(0, Math.Min(1, .25 * p.Trait("diligent") + .3 * p.Trait("warm") + .45 * Hash(r.Index, 0, 0, 340)));
        }

        /// <summary>One of theirs: under one roof, of one blood, married, or as close as that.</summary>
        bool Own(Resident r, string other) =>
            r.State.Person.Id == other || r.State.Spouse == other || Aging && Blood(r.State.Person.Id, other) || r.State.Person.Home.Length > 0 && _town.Person(other)?.Home == r.State.Person.Home;

        /// <summary>How many wrongs before this one led to it.</summary>
        int Depth(LifeWrong w)
        {
            int n = 0;
            for (var c = Wrong(w.Cause); c != null && n < 40; c = Wrong(c.Cause))
                ++n;
            return n;
        }

        static double Gravely(LifeWrong w)
        {
            if (w.Act == "burn")
                return .9;
            switch (w.Kind)
            {
                case "theft": return .4 + Math.Min(.4, w.Amount / 40);
                case "swindle": return .5 + Math.Min(.3, w.Amount / 40);
                case "blow": return .65;
                case "damage": return .5;
                case "slander": case "accused": case "hush": return .5;
                case "denial": return .45;
                case "planted": return .75;
                case "told": return .35;
                case "barred": return .25;
                default: return .3;
            }
        }

        static double ShameOf(LifeWrong w)
        {
            if (w.Act == "burn")
                return .9;
            switch (w.Kind)
            {
                case "theft": case "swindle": case "planted": return .5;
                case "damage": case "cheat": case "denial": case "hush": return .35;
                case "blow": case "slander": return .2;
                default: return 0;
            }
        }

        static void Settled(LifeWrong w, string how, double t)
        {
            if (w.Settled > 0)
                return;
            w.Settled = t;
            w.How = how;
        }

        /// <summary>What was done, in a sentence without its end (for the news of what came of it, and for whoever has it on their mind).</summary>
        public string WrongWords(LifeWrong w)
        {
            string by = Name(w.By), to = Name(w.To), n = w.Amount.ToString("0"), goods = Goods(w.Goods)?.Name ?? "";
            if (Openly(w))
                return Tongue.F($"{by}当着{to}的面拿走了{Over(w)}");
            if (w.Act == "put")
                return w.Good ? Tongue.F($"{by}悄悄在{to}家放了{Over(w)}") : w.Kind.Length == 0 ? Tongue.F($"{by}把拿走的东西悄悄放回了{to}家") : Tongue.F($"{by}把{Name(w.Whose)}丢的东西塞进了{to}家");
            if (w.What.Length > 0 && w.Amount > 0)
                return w.Act == "burn" ? Tongue.F($"{by}在{w.What}放了火") : w.Act == "take" ? Tongue.F($"{by}偷了{Theirs(w)}") : Tongue.F($"{by}毁了{Theirs(w)}");
            if (w.Act == "burn")
                return Tongue.F($"{by}想在{to}家放火");
            switch (w.Kind)
            {
                case "theft": return w.Amount <= 0 ? Tongue.F($"{by}摸进{to}家想偷东西") : goods.Length > 0 ? Tongue.F($"{by}偷了{to}的{goods}") : Tongue.F($"{by}偷了{to} {n} 文钱");
                case "damage": return goods.Length > 0 ? Tongue.F($"{by}糟蹋了{to}的{goods}") : Tongue.F($"{by}砸了{to}家的东西");
                case "swindle": return Tongue.F($"{by}编了个急事，从{to}那儿骗走 {n} 文");
                case "cheat": return Tongue.F($"{by}卖东西给{to}，短斤少两");
                case "slander": return Tongue.F($"{by}在背后编排{to}");
                case "accused": return Tongue.F($"{by}冤枉了{to}");
                case "told": return Tongue.F($"{by}把{to}的事捅了出去");
                case "hush": return Tongue.F($"{by}捏着{to}的把柄要钱");
                case "denial": return Tongue.F($"{by}欠着{to}的钱不认账");
                case "blow": return Tongue.F($"{by}打了{to}");
                case "barred": return Tongue.F($"{by}不让{to}进门");
                default: return Tongue.F($"{by}对不起{to}");
            }
        }

        /// <summary>The same as the wronged would put it, of the one who did it: why they are not on terms.</summary>
        string WrongWhy(LifeWrong w)
        {
            if (w.Act == "burn")
                return w.What.Length > 0 ? Tongue.S("放火烧过我的房子") : Tongue.S("想放火烧我的房子");
            if (Openly(w))
                return Tongue.S("当面拿走过我的东西");
            switch (w.Kind)
            {
                case "theft": return Tongue.S("偷过我的东西");
                case "damage": return Tongue.S("糟蹋过我的东西");
                case "swindle": return Tongue.S("骗过我的钱");
                case "cheat": return Tongue.S("卖给我东西短斤少两");
                case "slander": return Tongue.S("在背后说我");
                case "accused": return Tongue.S("冤枉过我");
                case "told": return Tongue.S("把我的事捅了出去");
                case "hush": return Tongue.S("拿把柄要过我的钱");
                case "denial": return Tongue.S("欠我的钱不认账");
                case "blow": return Tongue.S("打过我");
                case "planted": return Tongue.S("往我家塞过别人丢的东西");
                default: return Tongue.S("不让我进门");
            }
        }

        /// <summary>
        /// What someone keeps to themselves of all this, for their own mind (what they say and think is coloured by it; the town is not told):
        /// what they did, what they saw, what was done to them. A line each, the latest first.
        /// </summary>
        public List<string> OnTheirMind(string id)
        {
            var lines = new List<string>();
            foreach (var w in OpenWrongs(Now))
            {
                if (lines.Count >= 5)
                    break;
                // (What they thought of themselves, in their own words.)
                string own = w.By == id && w.Meant.Length > 0 && (w.Amount > 0 || w.What.Length > 0) ? Tongue.F($"{Name(id)}{w.Meant}", "deed") : WrongWords(w);
                // (As far as they can tell: who saw it, or who has found out and says nothing, they do not know.)
                string line = w.By == id ? Aware(w) ? Tongue.F($"{own}，{Name(w.To)}已经知道了") : Tongue.F($"{own}，看来没人知道")
                    : w.To == id && w.Noticed > 0 ? w.Known > 0 ? WrongWords(w) : w.Suspect.Length > 0 ? Tongue.F($"{Missing(w)}，疑心是{Name(w.Suspect)}") : Tongue.F($"{Missing(w)}，不知道是谁")
                    : w.Knowing.Contains(id) ? w.Known > 0 ? WrongWords(w) : Tongue.F($"{WrongWords(w)}，{Name(w.To)}还不知道") : "";
                if (line.Length > 0)
                    lines.Add(Tongue.F($"{line}（{Particulars(w, id)}）"));
            }
            foreach (var w in OpenGoods(Now).Take(8 - lines.Count))
                if (w.By == id)
                    lines.Add(Tongue.F($"{(w.Meant.Length > 0 ? Tongue.F($"{Name(id)}{w.Meant}", "deed") : WrongWords(w))}，{(w.How == "thanked" ? Tongue.F($"{Name(w.To)}已经知道了") : Tongue.S("看来没人知道"))}"));
                else if (w.To == id && w.Noticed > 0)
                    lines.Add(w.Known > 0 ? WrongWords(w) : Tongue.F($"{PlaceName(w.Place)}多了 {Over(w)}，不知道是谁放的"));
                else if (w.Knowing.Contains(id))
                    lines.Add(Tongue.F($"{WrongWords(w)}，{Name(w.To)}还不知道"));
            if (StateOf(id)?.Stash is var stash && stash != null && stash.Count > 0)
                lines.Add(Tongue.F($"藏着的东西，别人不知道：{string.Join(Tongue.S("、"), stash.Select(kv => kv.Key.Length == 0 ? Tongue.F($"{kv.Value:0} 文") : $"{Goods(kv.Key)?.Name ?? kv.Key} {kv.Value:0}"))}"));
            return lines;
        }

        // When it was and where, what came of it then and there, and how it ended, as far as this one can know ("" nothing to add).
        string Particulars(LifeWrong w, string id)
        {
            bool did = w.By == id, knows = did || w.Known > 0 || w.Knowing.Contains(id);
            var parts = new List<string> { knows ? Tongue.F($"第 {DayOf(w.Time) + 1} 天的事，在{PlaceName(w.Place)}") : Tongue.F($"第 {DayOf(w.Noticed) + 1} 天发现的") };
            if (knows && w.Act == "take" && w.Amount <= 0)
                parts.Add(Tongue.S("什么也没拿到"));
            // (Come upon at it: they knew that same moment, and so did whoever did it.)
            if (w.Known > 0 && w.Known - w.Time < Minute && !w.ToFace && w.Saw.Count > 0 && (w.Act == "take" || w.Act == "put" || w.Act == "spoil" || w.Act == "burn"))
                parts.Add(Tongue.F($"当场让{Name(w.Saw[w.Saw.Count - 1])}撞见了"));
            if (w.Back && (did || w.Noticed > 0))
                parts.Add(Tongue.S("东西已经还回来了"));
            // (That they let it rest in their own heart, only they know.)
            string over = w.Settled <= 0 ? "" : w.How switch
            {
                "madeup" => Tongue.S("赔过不是，和好了"), "confessed" => Tongue.S("自己认了错"), "answered" => Tongue.S("已经还过手了"), "returned" => Tongue.S("还回来了，这事就了了"),
                "letgo" or "faded" => did ? "" : Tongue.S("不再计较了"), _ => "",
            };
            if (over.Length > 0)
                parts.Add(Tongue.F($"第 {DayOf(w.Settled) + 1} 天{over}"));
            return string.Join(Tongue.S("，"), parts);
        }

        // Whether this one knows whose doing it was: they did it, it was done to them or theirs and that is known, or they saw it or were told.
        bool KnowsOf(LifeWrong w, string id) => w.By == id || w.Known > 0 && (w.To == id || _byId.TryGetValue(id, out var r) && Own(r, w.To)) || w.Knowing.Contains(id);

        /// <summary>What is over between them and somebody, or was theirs and is settled, as it was: a line each, the latest first (what is not over is in OnTheirMind).</summary>
        public List<string> OldScores(string id, int most = 3)
        {
            var lines = new List<string>();
            for (int i = _wrongs.Count - 1; i >= 0 && lines.Count < most && Now - _wrongs[i].Time <= WrongFades; --i)
                if (_wrongs[i] is LifeWrong w && w.Settled > 0 && !w.Good && w.Kind.Length > 0 && w.How != "nothing" && KnowsOf(w, id) && (w.By == id || Own(_byId[id], w.To)))
                    lines.Add(Tongue.F($"{WrongWords(w)}（{Particulars(w, id)}）"));
            return lines;
        }

        /// <summary>What there was between these two and theirs that the first of them knows of, over or not, a line each, the latest first: nothing else was.</summary>
        public List<string> Between(string id, string other, int most = 4)
        {
            var lines = new List<string>();
            if (!_byId.TryGetValue(id, out var me) || !_byId.TryGetValue(other, out var them))
                return lines;
            for (int i = _wrongs.Count - 1; i >= 0 && lines.Count < most && Now - _wrongs[i].Time <= WrongFades; --i)
                if (_wrongs[i] is LifeWrong w && !w.Good && w.Kind.Length > 0 && w.How != "nothing" && KnowsOf(w, id) && w.To.Length > 0
                    && (w.By == id && Own(them, w.To) || w.By == other && Own(me, w.To)))
                    lines.Add(Tongue.F($"{WrongWords(w)}（{Particulars(w, id)}）"));
            return lines;
        }

        /// <summary>Why they are not on terms, as it was: nothing was stolen by whoever only tried to.</summary>
        public string WhyItWas(string id, string other, string why)
        {
            if (why.Length == 0 || why != Tongue.S("偷过我的东西") || !_byId.TryGetValue(id, out var me))
                return why;
            var all = _wrongs.Where(w => w.By == other && w.Kind == "theft" && Own(me, w.To)).ToList();
            return all.Count > 0 && all.All(w => w.Amount <= 0) ? Tongue.S("想偷我家的东西，没偷成") : why;
        }

        string Missing(LifeWrong w)
        {
            string to = Name(w.To), goods = Goods(w.Goods)?.Name ?? "", n = w.Amount.ToString("0");
            if (w.What.Length > 0)
                return w.Act == "burn" ? Tongue.F($"{w.What}的火是有人放的") : w.Act == "take" ? Tongue.F($"{Theirs(w)}不见了") : Tongue.F($"{Theirs(w)}让人毁了");
            return w.Kind == "damage" ? goods.Length > 0 ? Tongue.F($"{to}的{goods}让人糟蹋了") : Tongue.F($"{to}家的东西让人砸了")
                : goods.Length > 0 ? Tongue.F($"{to}那儿少了{goods}") : Tongue.F($"{to}丢了 {n} 文钱");
        }

        // ── thinking it over, once a day ──

        void ThinksOfWrongs(Resident r, double t)
        {
            var s = r.State;
            s.Shame = Math.Max(0, s.Shame * .985 - .0005);
            if (s.Stash.Count > 0)
                Unstash(r, false);
            // With minds: what they do is not thrown for; it only comes to them (LifeCrux).
            if (MindDeeds)
            {
                if (r != _player && AdultNow(r) && s.Person.Habit.Count > 0)
                    Faces(r, t);
                return;
            }
            if (s.Person.Habit.Count > 0)
                Kindly(r, t);
            if (Lawless <= 0 || r == _player || !AdultNow(r) || s.Person.Habit.Count == 0)
                return;
            string me = s.Person.Id;
            foreach (var w in OpenWrongs(t).ToList())
            {
                if (w.By == me)
                    OnTheirConscience(r, w, t);
                else if (w.To == me && w.Known > 0)
                    Answers(r, w, t);
                else if (w.Known > 0 && w.Open > 0 && w.To.Length > 0 && Own(r, w.To) && !Own(r, w.By) && t - w.Known < 12 * Day && (w.Kind == "blow" || w.Kind == "theft" || w.Kind == "swindle" || w.Kind == "accused")
                         && _byId.ContainsKey(w.By) && Hash(r.Index, w.Id, DayOf(t), 341) < .2 * Lawless * Math.Max(0, s.Person.Trait("temper") - .4) * Math.Pow(.8, Depth(w)))
                    // One of theirs was wronged and has not answered it: they do.
                    Means(r, "strike", w.By, w, t, 6);
            }
            Tempted(r, t);
            LeavesInShame(r, t);
        }

        /// <summary>They mean to do this about it (one such thing with one person at a time).</summary>
        LifePlan Means(Resident r, string kind, string who, LifeWrong about, double t, double days, double after = 0)
        {
            if (!_byId.TryGetValue(who, out var other) || other.Gone || other == r || r.State.Plans.Any(p => p.Kind == kind && p.Who == who))
                return null;
            // Not keeping out of the way of someone they are going to see.
            r.State.Plans.RemoveAll(p => p.Kind == "avoid" && p.Who == who);
            var plan = new LifePlan { Kind = kind, Who = who, Wrong = about?.Id ?? 0, After = t + after, Before = t + days * Day, Why = about != null ? WrongWords(about) : "" };
            r.State.Plans.Add(plan);
            return plan;
        }

        // What they did themselves: owning up before it comes out, sorrier when somebody else is taken for it; sorry when it has.
        void OnTheirConscience(Resident r, LifeWrong w, double t)
        {
            var p = r.State.Person;
            if (!_byId.TryGetValue(w.To, out var to) || to.Gone || t - w.Time < .5 * Day)
                return;
            double honest = Honest(r), dice = Hash(r.Index, w.Id, DayOf(t), 342);
            if (w.Known <= 0)
            {
                if (Undoes(r, w, honest, t))
                    return;
                bool other = w.Suspect.Length > 0 && w.Suspect != w.By || w.Blamed.Length > 0 || w.Cleared.Count > 0;
                if (w.Kind != "cheat" && dice < Math.Max(0, honest - .4) * (other ? .3 : .1) * (1 + Math.Max(0, r.State.Close(w.To))))
                    Means(r, "ownup", w.To, w, t, 6, 2 * Hour);
            }
            else if (t - w.Known > Day && dice < Math.Max(0, .5 * p.Trait("warm") + .4 * honest - .35 * p.Trait("proud")) * .22 && !r.State.Plans.Any(x => x.Kind == "apologise" && x.Who == w.To))
                r.State.Plans.Add(new LifePlan { Kind = "apologise", Who = w.To, After = t + 3 * Hour, Before = t + 6 * Day, Wrong = w.Id, Why = WrongWords(w) });
        }

        /// <summary>
        /// What was taken is still there, and it lies on them, or it is asked after: any of the nights after it they put it back where it came
        /// from, too ashamed to own up; or, with little conscience, into the house of whoever is taken for it already, or whom they cannot
        /// stand.
        /// </summary>
        bool Undoes(Resident r, LifeWrong w, double honest, double t)
        {
            string me = PersonOf(r);
            if (w.Act != "take" || w.What.Length > 0 || w.Back || w.Amount < 1 || r.State.Plans.Any(p => p.Wrong == w.Id) || HasOf(r, w.Goods) < w.Amount
                || t - w.Time > 12 * Day)
                return false;
            bool other = w.Suspect.Length > 0 && w.Suspect != me;
            double back = Math.Max(0, honest - .1) * (.3 + .4 * r.State.Person.Trait("proud") + (other ? .3 : 0));
            var foe = r.State.Bonds.Where(b => b.Value.Close <= -.25).OrderBy(b => b.Value.Close).ThenBy(b => b.Key, StringComparer.Ordinal).Select(b => b.Key)
                .Concat(other && r.State.Close(w.Suspect) < .25 ? new[] { w.Suspect } : new string[0]).Select(x => _byId.TryGetValue(x, out var one) ? one : null)
                .FirstOrDefault(x => x != null && x != _player && !x.Gone && AdultNow(x) && x.State.Person.Home.Length > 0 && !Own(r, PersonOf(x)) && !Own(x, w.To));
            double lay = foe == null ? 0 : (1 - honest) * (1 - honest) * (w.Suspect == me ? .3 : .2), dice = Hash(r.Index, w.Id, DayOf(t), 380);
            back /= 8;
            if (dice < lay)
                Creeps(r, foe, "plant", w, t, foe.State.Person.Home);
            else if (dice < lay + back && _byId.TryGetValue(w.To, out var to) && to != _player)
                Creeps(r, to, "putback", w, t, w.Place);
            else
                return false;
            return true;
        }

        /// <summary>
        /// What was done to them and they know by whom: each day they may do something about it, what being a matter of their nature, or let
        /// it go; each answer to an answer comes less readily.
        /// </summary>
        void Answers(Resident r, LifeWrong w, double t)
        {
            var s = r.State;
            var p = s.Person;
            if (t - w.Known < .4 * Day)
                return;
            if (!_byId.TryGetValue(w.By, out var by) || by.Gone)
            {
                if (w.By != PlayerId || t - w.Known > 12 * Day)
                    Settled(w, "gone", t);
                return;
            }
            if (s.Plans.Any(x => x.Wrong == w.Id && t <= x.Before))
                return;
            double temper = p.Trait("temper"), proud = p.Trait("proud"), warm = p.Trait("warm"), tact = p.Trait("tact"), honest = Honest(r), close = s.Close(w.By);
            int day = DayOf(t);
            double will = Math.Max(.02, .2 + .4 * temper + .25 * proud - .35 * warm - .3 * Math.Max(0, close)) * (.6 + Gravely(w)) * Math.Pow(.9, Depth(w)) * Math.Min(3, Lawless);
            // Whoever began it is less aggrieved by what came back.
            if (Wrong(w.Cause) is LifeWrong mine && mine.By == p.Id)
                will *= .7;
            if (Own(r, w.By))
                will *= .4;
            if (Hash(r.Index, w.Id, day, 343) >= will * .55)
            {
                if (Hash(r.Index, w.Id, day, 344) < .01 + .04 * warm + (t - w.Known > 20 * Day ? .1 : 0))
                {
                    Settled(w, t - w.Known > 20 * Day ? "faded" : "letgo", t);
                    if (close < 0)
                        Nudge(r, w.By, .1, null, 0);
                }
                return;
            }
            var ways = new List<(string Kind, double Much)>();
            bool goods = w.Kind == "theft" || w.Kind == "cheat" || w.Kind == "swindle" || w.Kind == "denial" || w.Kind == "damage" || w.Kind == "hush";
            if (w.Faced <= 0 && w.Kind != "blow" && w.Kind != "barred" && w.Kind != "accused")
                ways.Add(("accuse", .7 + .5 * tact + .3 * honest));
            bool able = s.Stage < 0 || s.Stage == LifeAges.Grown;
            if (able)
                ways.Add(("strike", 1.5 * temper * temper * (.5 + proud) * (w.Kind == "blow" || w.Kind == "accused" ? 1.4 : 1)));
            if (goods || w.Kind == "barred")
                ways.Add(("steal", 1.3 * (1 - honest) * (1 - honest) * (.5 + s.Short)));
            ways.Add(("spoil", .8 * temper * (1 - honest)));
            ways.Add(("slander", 1.1 * p.Trait("talkative") * (1 - tact) + .08));
            if (Shut(r, by) != null)
                ways.Add(("bar", .8));
            ways.Add(("shun", .3 + .2 * (1 - temper)));
            double sum = ways.Sum(x => x.Much), at = Hash(r.Index, w.Id, day, 345) * sum;
            string way = ways[ways.Count - 1].Kind;
            foreach (var x in ways)
                if ((at -= x.Much) < 0)
                {
                    way = x.Kind;
                    break;
                }
            switch (way)
            {
                case "accuse":
                case "strike":
                    Means(r, way, w.By, w, t, 8, 2 * Hour);
                    break;
                case "steal":
                case "spoil":
                    Creeps(r, by, way, w, t);
                    break;
                case "slander":
                    Slanders(r, by, w, t);
                    break;
                case "bar":
                    Bars(r, by, w, t);
                    break;
                default:
                    s.Plans.Add(new LifePlan { Kind = "avoid", Who = w.By, After = t, Before = t + (8 + 8 * Hash(r.Index, w.Id, day, 346)) * Day, Why = WrongWhy(w) });
                    Nudge(r, w.By, -.08, WrongWhy(w));
                    Settled(w, "shunned", t);
                    break;
            }
        }

        // ── temptation ──

        /// <summary>Of their own accord, once in a long while: the hard up and those with little conscience, and whom they would do it to.</summary>
        void Tempted(Resident r, double t)
        {
            var s = r.State;
            var p = s.Person;
            if (t - s.Wronged < 14 * Day || Sick(r, t) || s.Plans.Any(x => x.Kind == "steal" || x.Kind == "spoil" || x.Kind == "swindle" || x.Kind == "cheat"))
                return;
            double loose = 1 - Honest(r), hungry = HungerTells ? Math.Min(1, s.Fasted / 24) : 0;
            var foe = s.Bonds.Where(b => b.Value.Close <= -.3 && _byId.TryGetValue(b.Key, out var x) && !x.Gone && AdultNow(x)).OrderBy(b => b.Value.Close).ThenBy(b => b.Key, StringComparer.Ordinal).Select(b => _byId[b.Key]).FirstOrDefault();
            double theft = .35 + .9 * s.Short * s.Short + 1.5 * hungry + (foe != null ? .2 : 0);
            double swindle = .45 * p.Trait("talkative") + .4 * s.Short;
            double cheat = TradeOf(p.Id) != null || _town.Places.Any(x => !x.Gone && x.Keeper == p.Id && Price(x, "eat") + Price(x, "shop") + Price(x, "drink") > 0) ? .9 : 0;
            double slander = foe != null ? 1.6 * p.Trait("talkative") * (1.2 - p.Trait("tact")) : 0;
            double spoil = foe != null ? .8 * p.Trait("temper") : 0;
            double all = theft + swindle + cheat + slander + spoil;
            if (Hash(r.Index, DayOf(t), 0, 347) >= .014 * Lawless * loose * loose * all * (1 + .5 * hungry))
                return;
            double at = Hash(r.Index, DayOf(t), 1, 347) * all;
            s.Wronged = t;
            if ((at -= theft) < 0)
            {
                var whom = foe != null && Hash(r.Index, DayOf(t), 2, 347) < .5 ? foe : Mark(r, t, false);
                if (whom != null)
                    Creeps(r, whom, "steal", null, t);
            }
            else if ((at -= swindle) < 0)
            {
                if (Mark(r, t, true) is Resident soft)
                    Means(r, "swindle", soft.State.Person.Id, null, t, 6, 2 * Hour);
            }
            else if ((at -= cheat) < 0)
                s.Plans.Add(new LifePlan { Kind = "cheat", After = t, Before = t + 4 * Day });
            else if ((at -= slander) < 0)
                Slanders(r, foe, null, t);
            else
                Creeps(r, foe, "spoil", null, t);
        }

        /// <summary>Somebody not theirs with something to be had: near by, not a friend, rather the well off; to be talked round, rather the kind who know them.</summary>
        Resident Mark(Resident r, double t, bool talk)
        {
            Resident best = null;
            double top = double.NegativeInfinity;
            string me = r.State.Person.Id;
            var home = _town.Place(r.State.Person.Home);
            foreach (var x in _people)
            {
                var s = x.State;
                if (x == r || x.Gone || !AdultNow(x) || s.Person.Home.Length == 0 || s.Person.Habit.Count == 0 || Own(r, s.Person.Id) || s.Money < 6 && (talk || Meals(s.Person.Home) < 4))
                    continue;
                var place = _town.Place(s.Person.Home);
                if (place == null || place.Gone)
                    continue;
                double close = r.State.Close(s.Person.Id), far = home != null ? Far(home.At, place) : 0;
                double v = Math.Min(1, s.Money / 60) - .8 * far + .8 * Hash(r.Index, DayOf(t), x.Index, 348)
                    + (talk ? .8 * s.Person.Trait("warm") + .5 * s.Close(me) - .8 * r.State.Shame - Math.Max(0, close - .5) : -.9 * Math.Max(0, close) - .4 * Math.Min(0, close));
                if (v > top)
                {
                    top = v;
                    best = x;
                }
            }
            return best;
        }

        // ── going there to take it, or to spoil it ──

        /// <summary>They mean to go to somebody's home (or the shop they keep) when nobody is in, or by night.</summary>
        void Creeps(Resident r, Resident to, string kind, LifeWrong about, double t, string at = "")
        {
            var p = to.State.Person;
            var shop = _town.Places.FirstOrDefault(x => !x.Gone && x.Keeper == p.Id && x.Id != p.Home);
            double dice = Hash(r.Index, DayOf(t), to.Index, 349);
            string where = at.Length > 0 ? at : shop != null && (p.Home.Length == 0 || dice < .45) && to.State.Stock.Count > 0 ? shop.Id : p.Home;
            var place = _town.Place(where);
            if (place == null || place.Gone || place.Id == r.State.Person.Home || _routes.Metres((_town.Place(r.State.Person.Home) ?? place).At, place.At) * Pace / 1.2 > 2 * Hour)
                return;
            if (Means(r, kind, p.Id, about, t, 4) is LifePlan plan)
            {
                plan.Place = place.Id;
                // By night (an hour of the small hours), or in the day when they find it empty.
                if (Hash(r.Index, DayOf(t), to.Index, 350) < .6)
                {
                    plan.After = (DayOf(t) + 1) * Day + (.5 + 2.5 * Hash(r.Index, DayOf(t), to.Index, 351)) * Hour;
                    plan.Before = plan.After + 1.5 * Hour;
                }
                else
                    plan.After = t + 2 * Hour;
            }
        }

        public static bool Night(double t) => HourOf(t) < 4.5 || HourOf(t) >= 23;

        LifePlan Creeping(Resident r)
        {
            foreach (var p in r.State.Plans)
                if ((p.Kind == "steal" || p.Kind == "spoil" || p.Kind == "putback" || p.Kind == "plant" || p.Kind == "leave") && p.Place.Length > 0)
                    return p;
            return null;
        }

        // A deed a mind means to do behind somebody's back (LifePlan.Alone): gone about in the same way.
        LifePlan Hiding(Resident r) => MindDeeds ? r.State.Plans.FirstOrDefault(p => p.Kind == "deed" && p.Alone && p.Place.Length > 0 && Now <= p.Before) : null;

        void CreepChoice(Resident r, double t, List<Choice> options, bool free)
        {
            CreepChoice(r, Creeping(r), t, options, free);
            CreepChoice(r, Hiding(r), t, options, free);
        }

        void CreepChoice(Resident r, LifePlan plan, double t, List<Choice> options, bool free)
        {
            if (plan == null || t < plan.After || t > plan.Before || !(_town.Place(plan.Place) is LifePlace place) || place.Gone)
                return;
            bool night = Night(t);
            // (What a mind meant for the day is not for the evening's end: they go to bed first.)
            if (night && plan.Kind == "deed" && !Night(plan.After))
                return;
            // In the day: only while there is nobody there, as far as they can know (their people are out).
            if (!night && (!free || place.Id == r.State.Place || _present.TryGetValue(place.Id, out var here) && here.Any(x => !Lurking(x, t))))
                return;
            options.Add(new Choice { Place = place, Doing = "visit", Why = LifeWhy.Creep, Until = t + 6 * Minute, Score = night ? 4 : 1.7 - Far(r.State.To, place) });
        }

        /// <summary>Gone to bed with that in mind: up again when it is time.</summary>
        double UpAtNight(Resident r, double t)
        {
            // Meant for the day, and the day gave them no chance of it: in the night, then, when people sleep.
            if (Hiding(r) is LifePlan plan && t >= plan.After && !Night(plan.After) && (HourOf(t) >= 18 || HourOf(t) < 4.5))
            {
                double morning = Math.Floor((t - 4.5 * Hour) / Day + 1) * Day;
                plan.After = Math.Max(t + 30 * Minute, morning + (.5 + 2 * Hash(r.Index, DayOf(t), StringHash(plan.Why), 1356)) * Hour);
                plan.Before = plan.After + 1.5 * Hour;
            }
            return Math.Min(UpFor(Creeping(r), t), UpFor(Hiding(r), t));
        }

        static double UpFor(LifePlan plan, double t) => plan != null && plan.Before > t && Night(plan.After) ? Math.Max(t + 5 * Minute, plan.After) : double.PositiveInfinity;

        /// <summary>There now, with that in mind: what they find, take or spoil, and who sees it.</summary>
        void AtTheirs(Resident r, LifePlace place, List<Resident> here, double t)
        {
            var s = r.State;
            string me = s.Person.Id;
            if (!(Creeping(r) is LifePlan plan) || plan.Place != place.Id)
                return;
            s.Plans.Remove(plan);
            s.Until = t + 6 * Minute;
            if (!_byId.TryGetValue(plan.Who, out var to) || to.Gone)
                return;
            bool night = Night(t), spoil = plan.Kind == "spoil";
            var about = Wrong(plan.Wrong);
            // (Whoever keeps out of sight there is not seen, and sees: below.)
            var others = here.Where(x => x != r && x != _player).ToList();
            var up = others.FirstOrDefault(x => Awake(x) && !Lurking(x, t));
            if (up != null && !night)
                return; // (Somebody is in after all: they were only passing.)
            // Someone sleeping there wakes, or is up in the night: caught at it, with nothing done.
            var woken = up ?? others.FirstOrDefault(x => Awake(x) && OfTheHouse(x, to, place)) ?? others.FirstOrDefault(x => !Awake(x) && Hash(r.Index, x.Index, (long)(t / Minute), 352) < .1 + .06 * x.State.Person.Trait("tact"));
            if (plan.Kind == "putback" || plan.Kind == "plant" || plan.Kind == "leave")
            {
                PutsThere(r, plan, to, about, place, others, woken, t);
                return;
            }
            if (woken != null)
            {
                var tried = Acts(r, new LifeAct { Do = spoil ? "spoil" : "take", Who = to.State.Person.Id }, place.Id, t, about?.Id ?? 0);
                tried.Amount = spoil ? 1 : 0;
                Caught(r, woken, to, tried, place, t);
                return;
            }
            var w = spoil ? Spoils(r, to, place, about, t) : Takes(r, to, place, about, t);
            if (w == null)
            {
                s.Mood = Math.Max(-1, s.Mood - .1);
                return;
            }
            Overlooked(r, w, place, others, night, t);
        }

        // Come with something, not for something: put back, laid on somebody, or left for them.
        void PutsThere(Resident r, LifePlan plan, Resident to, LifeWrong was, LifePlace place, List<Resident> others, Resident woken, double t)
        {
            var (goods, n) = was != null ? (was.Goods, was.Amount) : Spares(r, to, t);
            if (n < 1 || HasOf(r, goods) < n || was != null && (was.Back || was.Settled > 0) || plan.Kind == "plant" && was.Known > 0)
                return;
            if (woken != null)
            {
                CaughtLaying(r, woken, to, goods, n, was, place, t);
                return;
            }
            Lays(r, to, goods, n, was, place, others, t);
            // It helps to have it looked for there.
            if (plan.Kind == "plant" && Means(r, "tellon", was.To, was, t, 9, (1 + 2 * Hash(r.Index, was.Id, 2, 380)) * Day) is LifePlan word)
                word.Other = PersonOf(to);
        }

        /// <summary>It is done and nobody of the house knows: when they will come upon it, and who saw them at it, near by (`others`: whoever was in there, asleep).</summary>
        void Overlooked(Resident r, LifeWrong w, LifePlace place, List<Resident> others, bool night, double t)
        {
            // Found in the morning, or when they next come in; what little is missing, later.
            w.Found = (night ? (DayOf(t) + (HourOf(t) >= 12 ? 1 : 0)) * Day + 6.5 * Hour : t + Hour) + 8 * Hour * Hash(r.Index, w.Id, 0, 353);
            foreach (var x in _people)
            {
                if (x == r || x.Gone || x.AtSea.Length > 0 || Small(x) || !x.State.Walking && x.State.Doing == "sleep")
                    continue;
                // (There all the time, out of sight.)
                if (others.Contains(x))
                {
                    if (Lurking(x, t))
                        Sees(x, w, t);
                    continue;
                }
                var at = x.State.Where(t);
                double far = Math.Sqrt(Far2(at, place.At));
                if (far > WrongSeen)
                    continue;
                double sees = (night ? .3 : .4) * (1 - .5 * far / WrongSeen) * (x.State.Inside && !x.State.Walking ? .3 : 1) * (Lurking(r, t) ? .35 : 1);
                if (_watches.Count > 0 && _watches.Any(e => e.Who == PersonOf(x) && t <= e.Until && x.State.Place == e.Place))
                    sees *= 2;
                if (Hash(r.Index, w.Id, x.Index, 354) < sees)
                    Sees(x, w, t);
            }
            if (_player.Present && Awake(_player) && Math.Sqrt(Far2(PlayerStands ?? _player.State.To, place.At)) <= WrongSeen)
                Sees(_player, w, t);
        }

        LifeWrong Takes(Resident r, Resident to, LifePlace place, LifeWrong about, double t)
        {
            var s = r.State;
            string them = to.State.Person.Id, home = s.Person.Home;
            double greed = .4 + .6 * Hash(r.Index, DayOf(t), to.Index, 355);
            LifeWrong Take(string goods, double n, SortedDictionary<string, double> from = null, string into = "") =>
                Acts(r, new LifeAct { Do = "take", Who = them, What = goods, Amount = n, Into = into }, place.Id, t, about?.Id ?? 0, from);
            bool hungry = HungerTells && (s.Fasted > 10 || Meals(home) < 2);
            var food = _larders.TryGetValue(place.Id, out var larder) ? larder.Where(kv => kv.Value >= 1 && Goods(kv.Key)?.Food == true).OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key).FirstOrDefault() : null;
            if (hungry && food != null && home.Length > 0)
                return Take(food, Math.Min(Math.Floor(larder[food]), Math.Ceiling(2 + 4 * greed)), larder, "home");
            if (place.Id != to.State.Person.Home)
            {
                // The shop: wares, turned into coins somewhere, or eaten.
                string ware = to.State.Stock.Where(kv => kv.Value >= 1 && Goods(kv.Key) != null).OrderByDescending(kv => Goods(kv.Key).Price * Math.Min(4, kv.Value)).ThenBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key).FirstOrDefault();
                if (ware != null)
                    return Take(ware, Math.Min(Math.Floor(to.State.Stock[ware]), Math.Ceiling(1 + 4 * greed)), to.State.Stock, "sold");
            }
            // The coins of the house: whoever of it has the most.
            var purse = Household(to).Where(x => x.State.Money >= 3).OrderByDescending(x => x.State.Money).ThenBy(x => x.Index).FirstOrDefault();
            if (purse != null)
            {
                double n = Math.Floor(Math.Min(.5 * purse.State.Money, 3 + 14 * greed));
                if (n >= 1)
                {
                    them = purse.State.Person.Id;
                    return Take("", n);
                }
            }
            return food != null && home.Length > 0 ? Take(food, 1, larder, "home") : null;
        }

        LifeWrong Spoils(Resident r, Resident to, LifePlace place, LifeWrong about, double t)
        {
            // (What it is written down as, for its chances.)
            int id = _wrongs.Count + 1;
            var store = place.Id != to.State.Person.Home ? to.State.Stock : _larders.TryGetValue(place.Id, out var larder) ? larder : null;
            string goods = store?.Where(kv => kv.Value >= 2 && Goods(kv.Key) != null).OrderByDescending(kv => kv.Value * Goods(kv.Key).Price).ThenBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key).FirstOrDefault();
            // Goods; else pots, a window, the door: what it costs to put right.
            double n = goods != null ? Math.Ceiling(store[goods] * (.3 + .3 * Hash(r.Index, id, 1, 355))) : Math.Floor(Math.Min(to.State.Money, 2 + 6 * Hash(r.Index, id, 2, 355)));
            return Acts(r, new LifeAct { Do = "spoil", Who = to.State.Person.Id, What = goods ?? "", Amount = n }, place.Id, t, about?.Id ?? 0, store);
        }

        /// <summary>Caught at it by someone of the house: it is out at once.</summary>
        void Caught(Resident r, Resident by, Resident to, LifeWrong w, LifePlace place, double t, string said = "")
        {
            string me = r.State.Person.Id, them = by.State.Person.Id;
            w.Noticed = w.Known = t;
            w.Knowing.Add(them);
            w.Saw.Add(them);
            Comes(t, by, w);
            string text = w.Act == "take" ? Tongue.F($"{Name(me)}摸进{PlaceName(place.Id)}偷东西，让{Name(them)}逮个正着。")
                : w.Act == "put" ? Tongue.F($"{Name(me)}溜进{PlaceName(place.Id)}，要把{Name(w.Whose)}丢的东西塞在那儿，让{Name(them)}逮个正着。")
                : w.Act == "burn" ? Tongue.F($"{Name(me)}溜进{PlaceName(place.Id)}要放火，让{Name(them)}逮个正着。") : Tongue.F($"{Name(me)}溜进{PlaceName(place.Id)}要砸东西，让{Name(them)}逮个正着。");
            // (What they have to say for themselves: whoever hears it makes of it what they will.)
            if (said.Length > 0)
                text += Tongue.F($"问起来，{Name(me)}说：“{said.TrimEnd('。', '.')}”。");
            foreach (var x in new[] { to, by }.Distinct())
            {
                if (x.State.Place == place.Id && !x.State.Walking)
                    React(PersonOf(x), text, me, place.Id, t, w.Id);
                Nudge(x, me, -(.35 + .2 * x.State.Person.Trait("temper")), WrongWhy(w));
                Sour(x, me, 4, WrongWhy(w), t);
                x.State.Mood = Math.Max(-1, x.State.Mood - .4);
                Remember(x, "wronged." + w.Kind, me, place.Id, -.7, t);
            }
            r.State.Mood = Math.Max(-1, r.State.Mood - .4);
            ComesOut(w, t, place.Id, text, by);
            r.Fleeing = true;
        }

        // (Who wakes with a thief in the house is up.)
        void Comes(double t, Resident by, LifeWrong w)
        {
            if (by.State.Doing != "sleep" || by.State.Walking)
                return;
            by.State.Doing = "rest";
            Emit(new LifeEvent { Kind = LifeEvent.Kinds.Do, Time = t, Person = by.State.Person.Id, Place = by.State.Place, Doing = "rest", Why = LifeWhy.Upset });
            Queue(by, t + 40 * Minute);
        }

        // ── who knows ──

        /// <summary>Someone saw who it was: news of it, which they keep to themselves, tell, or make something of.</summary>
        void Sees(Resident x, LifeWrong w, double t)
        {
            var n = w.Seen > 0 ? _news[w.Seen - 1] : null;
            if (n == null)
            {
                string by = Name(w.By), place = PlaceName(w.Place);
                n = NewNews("saw", w.By, w.To, w.Place, t, w.Amount, .85, true, w.Looks.Length > 0 ? w.Looks : w.Act == "put" ? Tongue.F($"{by}趁没人在{place}放下了什么，悄悄走了。") : w.Act == "burn" ? Tongue.F($"{by}从{place}溜出来，后头就着了火。") : w.Kind == "damage" ? Tongue.F($"{by}趁没人溜进{place}，把东西糟蹋了。") : Tongue.F($"{by}趁没人溜进{place}，拿了东西出来。"));
                n.Wrong = w.Id;
                w.Seen = n.Id;
            }
            if (!w.Saw.Contains(PersonOf(x)))
                w.Saw.Add(PersonOf(x));
            Hear(x, n, "", true, t, "");
            if (x == _player)
                PlayerStir(t, Tongue.F($"看见{Called(w.By)}从{PlaceName(w.Place)}溜出来"));
        }

        /// <summary>They know whose doing it was and it was not done to them: loyal, bought, honest or only talkative.</summary>
        void KnowsOf(Resident h, LifeWrong w, LifeHeard heard, double t)
        {
            var s = h.State;
            string me = s.Person.Id;
            if (me == w.By || w.Knowing.Contains(me))
                return;
            w.Knowing.Add(me);
            // A kindness somebody would rather keep to themselves: some tell all the same.
            if (w.Good)
            {
                Nudge(h, w.By, .06 + .1 * s.Person.Trait("warm"), Tongue.S("心善"));
                if (MindDeeds)
                {
                    if (w.Known <= 0 && heard.Saw)
                        Comes(h, "saw", w.By, w, t, 2, 10 * Minute);
                }
                else if (w.Known <= 0 && AdultNow(h) && s.Person.Habit.Count > 0 && Hash(h.Index, w.Id, 0, 356) < .2 + .5 * s.Person.Trait("talkative") + .2 * s.Close(w.To))
                    Means(h, "tellon", w.To, w, t, 7, Hour);
                return;
            }
            if (MindDeeds)
            {
                // Whether they keep it to themselves, sell it or tell is theirs, friend or not.
                heard.Told = Math.Max(heard.Told, 99);
                Nudge(h, w.By, Own(h, w.By) || s.Close(w.By) >= .5 ? -.04 : -.08 - .12 * Honest(h), Tongue.S("手脚不干净"));
                if (w.Known <= 0 && (heard.Saw || Own(h, w.To) || s.Close(w.To) >= .3))
                    Comes(h, "saw", w.By, w, t, 2, 10 * Minute);
                return;
            }
            if (Own(h, w.By) || s.Close(w.By) >= .5)
            {
                // One of theirs: not a word of it.
                heard.Told = 99;
                Nudge(h, w.By, -.04, null);
                return;
            }
            double honest = Honest(h);
            Nudge(h, w.By, -.08 - .12 * honest, Tongue.S("手脚不干净"));
            if (w.Known > 0 || !AdultNow(h) || s.Person.Habit.Count == 0 || !_byId.TryGetValue(w.To, out var to) || to.Gone)
                return;
            double dice = Hash(h.Index, w.Id, 0, 356);
            if (heard.Saw && honest < .42 && dice < .5 && _byId.TryGetValue(w.By, out var by) && !by.Gone && by.State.Money >= 5)
            {
                heard.Told = 99;
                Means(h, "hush", w.By, w, t, 8, 3 * Hour);
            }
            else if (dice < .3 + .5 * honest + .4 * s.Close(w.To) - .15 * Math.Max(0, s.Close(w.By)) || Own(h, w.To))
                Means(h, "tellon", w.To, w, t, 7, Hour);
        }

        /// <summary>Whether they would pass this on to that one: not to the one who did it or theirs, and what they were paid to keep, to nobody.</summary>
        bool WouldTell(Resident a, Resident b, LifeNews n)
        {
            var w = Told(Wrong(n.Wrong));
            return w != null && w.Settled <= 0 && b.State.Person.Id != w.By && !Own(b, w.By) && !Own(a, w.By);
        }

        /// <summary>The one it was done to learns whose doing it was (from: who told them, "" they found out themselves).</summary>
        void Learns(Resident v, LifeWrong w, string from, double t)
        {
            if (w.Known > 0)
                return;
            if (w.Good)
            {
                Grateful(v, w, from, t);
                return;
            }
            var s = v.State;
            w.Known = t;
            w.Noticed = w.Noticed > 0 ? w.Noticed : t;
            w.From = from;
            w.Suspect = "";
            string why = WrongWhy(w);
            Nudge(v, w.By, -(.3 + .3 * Gravely(w)), why);
            Sour(v, w.By, 3 + 3 * s.Person.Trait("temper"), why, t);
            s.Mood = Math.Max(-1, s.Mood - .35);
            Remember(v, "wronged." + w.Kind, w.By, w.Place, -.7, t);
            React(s.Person.Id, Tongue.F($"你知道了：{WrongWords(w)}。"), w.By, s.Place, t, w.Id);
            Clears(w, t);
            TellsWhose(v, w, t);
        }

        // Whoever was taken for it and did not do it: whoever thought so owes them something.
        void Clears(LifeWrong w, double t)
        {
            // (Whose name it cost has it back; and what was found in their house, they know now who put there.)
            foreach (var f in _wrongs.Skip(w.Id).Where(f => f.Cause == w.Id).ToList())
            {
                if (f.Cost > 0 && _byId.TryGetValue(f.To, out var clear))
                {
                    clear.State.Shame = Math.Max(0, clear.State.Shame - f.Cost);
                    f.Cost = 0;
                }
                if (f.Kind == "planted" && f.By == w.By && f.Noticed > 0 && f.Known <= 0 && _byId.TryGetValue(f.To, out var knows) && !knows.Gone)
                    Learns(knows, f, "", t);
            }
            foreach (var f in _wrongs.Skip(w.Id).Where(f => f.Cause == w.Id && f.Kind == "accused" && f.Settled <= 0).ToList())
                if (_byId.TryGetValue(f.By, out var sorry) && !sorry.Gone && sorry.State.Person.Trait("proud") < .85 && !sorry.State.Plans.Any(p => p.Kind == "apologise" && p.Who == f.To))
                {
                    sorry.State.Plans.RemoveAll(p => p.Kind == "avoid" && p.Who == f.To);
                    sorry.State.Plans.Add(new LifePlan { Kind = "apologise", Who = f.To, After = t + 4 * Hour, Before = t + 8 * Day, Wrong = f.Id, Why = WrongWords(f) });
                }
        }

        /// <summary>It is known all over: it goes round as news and costs the one who did it their name, and what hangs on it.</summary>
        LifeNews ComesOut(LifeWrong w, double t, string place, string text, Resident teller = null, LifeNews said = null)
        {
            if (w.Open > 0)
                return null;
            w.Open = t;
            var n = said ?? NewNews("exposed", w.By, w.To, place, t, w.Amount, .85, true, text);
            n.Wrong = w.Id;
            if (teller != null)
                Hear(teller, n, "", true, t, "");
            if (said == null && place.Length > 0 && _present.TryGetValue(place, out var here))
                foreach (var x in here.Where(Awake).ToList())
                    Hear(x, n, "", true, t, "");
            if (!_byId.TryGetValue(w.By, out var by) || by.Gone)
                return n;
            by.State.Shame = Math.Min(4, by.State.Shame + ShameOf(w));
            Hear(by, n, "", true, t, "");
            if (_byId.TryGetValue(w.To, out var to) && !to.Gone)
            {
                Hear(to, n, "", true, t, "");
                foreach (var x in Household(to).Where(x => x != to && !Own(x, w.By)).ToList())
                    Nudge(x, w.By, -.2, WrongWhy(w));
                // Working for the one they robbed: not any more.
                if (ShameOf(w) >= .35 && by.State.Employer.Length > 0 && (by.State.Employer == w.To || Own(to, by.State.Employer)) && !Own(to, w.By))
                {
                    string boss = by.State.Employer;
                    EndWork(by);
                    Nudge(by, boss, -.2, Tongue.S("把我辞了"));
                    var sacked = NewNews("barred", boss, w.By, place, t, 0, .5, false, Tongue.F($"{Name(boss)}把{Name(w.By)}辞了：{WrongWords(w)}。"));
                    sacked.Wrong = w.Id;
                    if (_byId.TryGetValue(boss, out var b0))
                        Hear(b0, sacked, "", true, t, "");
                    Hear(by, sacked, "", true, t, "");
                }
            }
            Clears(w, t);
            return n;
        }

        /// <summary>News of a wrong come to someone's ears; true: what they make of it is settled here.</summary>
        bool HearsOfWrong(Resident h, LifeNews n, string from, double t)
        {
            if (n.Wrong <= 0 || !(Told(Wrong(n.Wrong)) is LifeWrong w))
                return false;
            string me = h.State.Person.Id;
            switch (n.Kind)
            {
                case "saw":
                    if (me == w.To)
                        Learns(h, w, from, t);
                    else
                        KnowsOf(h, w, h.State.Heard[h.State.Heard.Count - 1], t);
                    return true;
                case "theft":
                    if (me != n.A)
                        Nudge(h, n.A, .02, null, Acquainted);
                    if (_wrongs.Count > w.Id)
                        KnowsWhose(h, w.Id, t);
                    return true;
                case "blow":
                case "exposed":
                case "barred":
                    if (me != n.A && me != n.B)
                    {
                        if (n.Kind != "barred" && !w.Knowing.Contains(me))
                            w.Knowing.Add(me);
                        // (A blow over something that was known is thought less ill of.)
                        double much = n.Kind == "barred" ? 0 : n.Kind == "blow" ? Wrong(w.Cause)?.Open > 0 ? .03 : .1 : .06 + .3 * ShameOf(w);
                        if (much > 0 && !Own(h, n.A) && h.State.Close(n.A) < .6)
                            Nudge(h, n.A, -much * (.6 + .8 * Honest(h)), h.State.Close(n.A) < .3 && w.Kind != "blow" ? Tongue.S("手脚不干净") : null);
                    }
                    // (Whoever is close to both who fought may make it up between them: Hear.)
                    return n.Kind != "blow";
                case "accused":
                    // Something of it sticks, true or not.
                    if (me != n.A && me != n.B && h.State.Close(n.B) < .5 && !Own(h, n.B))
                        Nudge(h, n.B, n.Weight >= .9 ? -.18 : -.06, n.Weight >= .9 ? Tongue.S("手脚不干净") : null);
                    return true;
                case "gift":
                case "returned":
                    return true;
                case "kindness":
                    if (me != n.A && me != n.B)
                        Nudge(h, n.A, .06, Tongue.S("心善"));
                    return true;
                default:
                    return false;
            }
        }

        // ── finding out ──

        /// <summary>At home, or where it was done: what is missing is missed, what they were told is seen through.</summary>
        void FindsOut(Resident r, double t)
        {
            if (_wrongs.Count == 0 || r.State.Doing == "sleep" && !r.State.Walking)
                return;
            if (_laid.Count > 0)
                FindsLaid(r, t);
            string me = r.State.Person.Id;
            foreach (var w in OpenWrongs(t).ToList())
            {
                if (w.To != me || w.Noticed > 0 || t < w.Found || w.Kind == "slander" || w.Act == "put")
                    continue;
                bool there = r.State.Place == w.Place || r.State.Place == r.State.Person.Home;
                if (!there && (w.Kind == "theft" || w.Kind == "damage"))
                    continue;
                w.Noticed = t;
                if (w.Kind == "swindle" || w.Kind == "cheat")
                {
                    Learns(r, w, "", t);
                    if (w.Kind == "swindle")
                        ComesOut(w, t, r.State.Place, Tongue.F($"{Name(w.By)}跟{Name(me)}说的急用是编的，{w.Amount:0} 文让他骗走了。"), r);
                    continue;
                }
                r.State.Mood = Math.Max(-1, r.State.Mood - .3);
                var n = NewNews("theft", me, "", w.Place, t, w.Amount, .75, false, Tongue.F($"{Missing(w)}，不知道是谁干的。"));
                n.Wrong = w.Id;
                Hear(r, n, "", true, t, "");
                if (_present.TryGetValue(r.State.Place, out var here) && !r.State.Walking)
                    foreach (var x in here.Where(x => x != r && Awake(x)).ToList())
                        Hear(x, n, me, false, t, "");
                Remember(r, "wronged." + w.Kind, "", w.Place, -.5, t);
                Suspects(r, w, t);
                React(me, Tongue.F($"{Missing(w)}，不知道是谁干的。{(w.Suspect.Length > 0 ? Tongue.F($"你头一个疑心的是{Name(w.Suspect)}，没有凭据。") : "")}"), w.Suspect, r.State.Place, t, w.Id);
            }
        }

        /// <summary>Whom they take it for: whoever they cannot stand, whoever has a name for it, whoever is hard up; right or wrong.</summary>
        void Suspects(Resident r, LifeWrong w, double t)
        {
            var s = r.State;
            string me = s.Person.Id;
            Resident best = null;
            double top = .55;
            foreach (var x in _people)
            {
                string id = x.State.Person.Id;
                if (x == r || x.Gone || !AdultNow(x) || x.State.Person.Habit.Count == 0 || Own(r, id) || w.Cleared.Contains(id))
                    continue;
                double v = -.6 * s.Close(id) + .7 * x.State.Shame + .2 * x.State.Short + .45 * Hash(r.Index, w.Id, x.Index, 357) + (id == w.By ? .15 : 0) + (OpenWrongs(t).Any(o => o.By == id && o.To == me && o.Known > 0) ? .4 : 0) + (w.Blamed == id ? .8 : 0);
                if (v > top)
                {
                    top = v;
                    best = x;
                }
            }
            if (best == null)
                return;
            var p = s.Person;
            string them = best.State.Person.Id;
            w.Suspect = them;
            Nudge(r, them, -.1, Tongue.S("疑心他拿了我的东西"));
            // (Whether they say so is theirs.)
            if (MindDeeds)
                return;
            double dice = Hash(r.Index, w.Id, w.Cleared.Count, 358);
            if (dice < .3 + .5 * p.Trait("temper") - .25 * p.Trait("tact") + (w.Blamed == them ? .4 : 0))
                Means(r, "accuse", them, w, t, 8, 2 * Hour);
            else if (dice > 1 - .5 * p.Trait("talkative") * (1.2 - p.Trait("tact")))
                Slanders(r, best, w, t);
        }

        // ── having it out ──

        /// <summary>
        /// Asked to their face about it. Whoever did it owns up (and gives back what they can), denies it, or puts it on somebody they do not
        /// like; whoever did not, is hurt, and it is a wrong done to them.
        /// </summary>
        void Accuse(LifeTalk talk, Resident a, Resident b, LifePlace place, double t)
        {
            var plan = a.State.Plans.FirstOrDefault(p => p.Kind == "accuse" && p.Who == talk.B);
            a.State.Plans.RemoveAll(p => p.Kind == "accuse" && p.Who == talk.B);
            var w = Wrong(plan?.Wrong ?? 0);
            if (w == null || w.Settled > 0)
            {
                talk.Kind = "chat";
                Chat(talk, a, b, t);
                return;
            }
            var pb = b.State.Person;
            int seen = talk.Saw.Count;
            double dice = Hash(b.Index, w.Id, DayOf(t), 359);
            w.Faced = t;
            talk.Notable = true;
            talk.Seconds = 5 * Minute;
            talk.Amount = w.Amount;
            talk.Detail = w.Goods;
            talk.About = WrongWords(w);
            if (w.By == talk.B)
            {
                bool sure = w.Known > 0;
                double owns = .1 + .6 * Honest(b) + (sure ? .2 : -.1) + .2 * b.State.Close(talk.A) + .15 * pb.Trait("warm") - .3 * pb.Trait("proud") - .03 * Math.Min(5, seen) + .4 * (dice - .5);
                if (owns > .5)
                {
                    Confesses(talk, b, a, w, t);
                    return;
                }
                if (sure)
                {
                    // They know, and it is denied all the same.
                    Tellers(b, w, t);
                    Quarrel(talk, a, b, place, t, null);
                    ComesOut(w, t, place.Id, "", null, talk.News);
                    return;
                }
                talk.Outcome = "denied";
                Nudge(b, talk.A, -.1, Tongue.S("疑心到我头上"));
                w.Cleared.Add(talk.B);
                w.Suspect = "";
                // Put on somebody else: whoever they like least, or whoever has the worst name.
                var other = Honest(b) < .55 && Hash(b.Index, w.Id, 1, 360) < .55
                    ? _people.Where(x => !x.Gone && x != a && x != b && AdultNow(x) && x.State.Person.Habit.Count > 0 && !Own(b, x.State.Person.Id) && !Own(a, x.State.Person.Id) && !w.Cleared.Contains(x.State.Person.Id))
                        .OrderByDescending(x => -b.State.Close(x.State.Person.Id) + .6 * x.State.Shame + .5 * Hash(b.Index, w.Id, x.Index, 361)).FirstOrDefault() : null;
                if (other == null)
                    return;
                talk.Outcome = "blamed";
                w.Blamed = w.Suspect = talk.Detail = other.State.Person.Id;
                Nudge(a, w.Blamed, -.15, Tongue.S("疑心他拿了我的东西"));
                Means(a, "accuse", w.Blamed, w, t, 8, 3 * Hour);
                return;
            }
            // Not their doing.
            w.Cleared.Add(talk.B);
            if (w.Suspect == talk.B)
                w.Suspect = "";
            var f = Acts(a, new LifeAct { Do = "say", Who = talk.B, Of = "deed", True = false }, place.Id, t, w.Id);
            f.Noticed = f.Known = t;
            Nudge(b, talk.A, -(.2 + .15 * pb.Trait("proud")) - .03 * Math.Min(5, seen), WrongWhy(f));
            Sour(b, talk.A, 3, WrongWhy(f), t);
            b.State.Mood = Math.Max(-1, b.State.Mood - .35);
            Remember(b, "wronged.accused", talk.A, place.Id, -.6, t);
            // Whoever knows better says so: a blamed one who saw it, or knows who put it on them.
            if (w.Knowing.Contains(talk.B) && !Own(b, w.By))
            {
                talk.Outcome = "pointed";
                talk.Detail = w.By;
                Settled(f, "madeup", t);
                Learns(a, w, talk.B, t);
                return;
            }
            if (w.Blamed == talk.B && _byId.TryGetValue(w.By, out var liar) && !liar.Gone)
            {
                var lie = Acts(liar, new LifeAct { Do = "say", Who = talk.B, Of = "deed", True = false, Ear = talk.A }, place.Id, t, w.Id);
                Learns(b, lie, talk.A, t);
            }
            if (pb.Trait("temper") + .1 * seen + .4 * (dice - .5) > .72)
            {
                Quarrel(talk, a, b, place, t, null);
                talk.News.Text = Tongue.F($"{Name(talk.A)}一口咬定是{Name(talk.B)}拿了东西");
                return;
            }
            talk.Outcome = "wronged";
            if (seen > 0)
            {
                talk.News = NewNews("accused", talk.A, talk.B, place.Id, t, w.Amount, .7, true, Tongue.F($"{Name(talk.A)}当着人问{Name(talk.B)}是不是拿了东西，{Name(talk.B)}说没有。"));
                talk.News.Wrong = w.Id;
                Witnessed(talk, t);
            }
        }

        /// <summary>They own up, and give back what they have of it; the rest they owe.</summary>
        void Confesses(LifeTalk talk, Resident doer, Resident to, LifeWrong w, double t)
        {
            string me = doer.State.Person.Id, them = to.State.Person.Id;
            bool own = talk.A == me;
            w.Noticed = w.Noticed > 0 ? w.Noticed : t;
            double back = GivesBack(doer, to, w, t);
            talk.Outcome = own && Hash(to.Index, w.Id, 0, 362) < .25 + .5 * to.State.Person.Trait("warm") + .3 * to.State.Close(me) ? "forgiven" : "confessed";
            talk.Notable = talk.Outcome != "forgiven" || talk.Saw.Count > 0;
            talk.Amount = back;
            talk.Seconds = 6 * Minute;
            talk.About = WrongWords(w);
            if (w.Known <= 0)
            {
                w.Known = t;
                Nudge(to, me, own ? -.1 : -.25, WrongWhy(w));
                Clears(w, t);
            }
            Nudge(to, me, own ? .12 : .06, null);
            Remember(to, "wronged.confessed", me, talk.Place, -.2, t);
            doer.State.Mood = Math.Min(1, doer.State.Mood + (own ? .25 : -.1));
            Settled(w, "confessed", t);
            to.State.Plans.RemoveAll(p => p.Wrong == w.Id && (p.Kind == "strike" || p.Kind == "accuse" || p.Kind == "steal" || p.Kind == "spoil" || p.Kind == "search"));
            // Forgiven, it may stay between the two; else it goes round, as something owned up to.
            if (talk.Outcome == "forgiven" && talk.Saw.Count == 0)
                return;
            string text = back > 0 ? Tongue.F($"{WrongWords(w)}，当面认了，赔了 {back:0} 文。") : Tongue.F($"{WrongWords(w)}，当面认了。");
            talk.News = NewNews("exposed", me, them, talk.Place, t, w.Amount, .75, true, text);
            ComesOut(w, t, talk.Place, "", null, talk.News);
            doer.State.Shame = Math.Max(0, doer.State.Shame - .5 * ShameOf(w));
            Witnessed(talk, t);
        }

        double GivesBack(Resident doer, Resident to, LifeWrong w, double t)
        {
            if (w.Kind != "theft" && w.Kind != "swindle" && w.Kind != "damage" && w.Kind != "cheat" && w.Kind != "hush" || w.Amount <= 0 || w.Back)
                return 0;
            double worth = Math.Max(1, Math.Round(w.Goods.Length > 0 ? w.Amount * (Goods(w.Goods)?.Price ?? 1) : w.Amount));
            double pay = Math.Floor(Math.Min(worth, Math.Max(0, doer.State.Money)));
            doer.State.Money -= pay;
            to.State.Money += pay;
            string me = doer.State.Person.Id, them = to.State.Person.Id;
            if (worth - pay >= 2)
            {
                var debt = Debt(me, them);
                if (debt == null)
                    _debts.Add(debt = new LifeDebt { Debtor = me, Creditor = them, Since = t, Why = Tongue.S("赔的钱") });
                debt.Amount += worth - pay;
                debt.Promised = t + 5 * Day;
            }
            return pay;
        }

        /// <summary>Asked by someone who knows, they can tell who it was that told: that is a wrong done to them, as they see it.</summary>
        void Tellers(Resident b, LifeWrong w, double t)
        {
            if (w.From.Length == 0 || w.From == w.To || Hash(b.Index, w.Id, 2, 360) >= .85)
                return;
            if (w.From == PlayerId)
            {
                Nudge(b, PlayerId, -.4, Tongue.S("把我的事捅了出去"));
                return;
            }
            if (!_byId.TryGetValue(w.From, out var teller) || teller.Gone || Own(b, w.From))
                return;
            if (_wrongs.Skip(w.Id).FirstOrDefault(x => x.Act == "say" && x.By == w.From && x.To == PersonOf(b) && x.Cause == w.Id && x.Known <= 0) is LifeWrong said)
            {
                Learns(b, said, "", t);
                return;
            }
            Learns(b, Acts(teller, new LifeAct { Do = "say", Who = b.State.Person.Id, Of = "deed", Ear = w.To }, w.Place, t, w.Id), "", t);
        }

        /// <summary>Come of themselves to say it was they.</summary>
        void OwnsUp(LifeTalk talk, Resident a, Resident b, double t)
        {
            var w = Wrong(a.State.Plans.FirstOrDefault(p => p.Kind == "ownup" && p.Who == talk.B)?.Wrong ?? 0);
            a.State.Plans.RemoveAll(p => p.Kind == "ownup" && p.Who == talk.B);
            if (w != null && w.Settled <= 0)
            {
                Confesses(talk, a, b, w, t);
                return;
            }
            talk.Kind = "chat";
            Chat(talk, a, b, t);
        }

        // (What somebody means to talk of, by the words of the town's code: something asked for, or something told.)
        static readonly string[] AskWords = { "请", "求", "想让", "托", "问", "劝", "约", "借", "商量", "想跟", "想买", "ask", "beg", "want", "could", "lend", "persuade", "permission" };
        static readonly string[] TellWords = { "告诉", "想说", "坦白", "承认", "认错", "瞒", "tell", "confess", "admit", "own up", "truth" };

        static bool Mentions(string why, string[] words) => words.Any(w => why.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>
        /// What someone meant to talk of with someone (life.plan talk), without minds to say it: something told is taken well or hard,
        /// something asked is granted, turned down (asked once more some days on) or blown up over, by who the two are and how they stand.
        /// </summary>
        void SpeaksOf(LifeTalk talk, Resident a, Resident b, LifePlace place, double t)
        {
            var plan = a.State.Plans.FirstOrDefault(p => p.Kind == "talk" && p.Who == talk.B && t >= p.After && t <= p.Before);
            if (plan == null || plan.Why.Length == 0)
            {
                a.State.Plans.RemoveAll(p => p.Kind == "talk" && p.Who == talk.B);
                talk.Kind = "chat";
                Chat(talk, a, b, t);
                return;
            }
            a.State.Plans.Remove(plan);
            var pb = b.State.Person;
            string why = plan.Why;
            bool asks = Mentions(why, AskWords), tells = !asks && Mentions(why, TellWords);
            talk.About = why;
            talk.Notable = true;
            talk.Seconds = (6 + 4 * Hash(a.Index, _turns, b.Index, 375)) * Minute;
            _last[Key("chat", talk.A, talk.B)] = t;
            double yes = .3 + .35 * pb.Trait("warm") + .4 * b.State.Close(talk.A) + .1 * a.State.Person.Trait("tact") - .2 * pb.Trait("proud") + .08 * plan.Tries + .5 * (Hash(b.Index, _turns, a.Index, 376) - .5);
            if (yes < .02 + .1 * pb.Trait("temper"))
            {
                Quarrel(talk, a, b, place, t, null);
                talk.News.Text = Tongue.F($"为的是“{why}”");
                return;
            }
            talk.Outcome = tells || !asks ? "talked" : yes > .4 ? "agreed" : "refused";
            if (talk.Outcome == "refused")
            {
                Nudge(a, talk.B, -.08, Tongue.S("没答应我"));
                a.State.Mood = Math.Max(-1, a.State.Mood - .25);
                Remember(a, "talk.refused", talk.B, place.Id, -.3, t);
                if (plan.Tries < 1)
                    a.State.Plans.Add(new LifePlan { Kind = "talk", Who = talk.B, Why = why, Alone = plan.Alone, After = t + (3 + 4 * Hash(a.Index, _turns, b.Index, 377)) * Day, Before = t + 14 * Day, Tries = plan.Tries + 1 });
            }
            else
            {
                Nudge(a, talk.B, .1, tells ? Tongue.S("听我说了心里话") : talk.Outcome == "agreed" ? Tongue.S("答应过我") : null, Mended);
                Nudge(b, talk.A, .08, tells ? Tongue.S("肯跟我说心里话") : null, Mended);
                a.State.Mood = Math.Min(1, a.State.Mood + .3);
                a.State.Lonely = Math.Max(0, a.State.Lonely - .3);
                Remember(a, "talk." + talk.Outcome, talk.B, place.Id, .3, t);
                Remember(b, "talk." + talk.Outcome, talk.A, place.Id, .2, t);
            }
        }

        /// <summary>Come to say what they saw to the one it was done to.</summary>
        void TellsOn(LifeTalk talk, Resident a, Resident b, double t)
        {
            var plan = a.State.Plans.FirstOrDefault(p => p.Kind == "tellon" && p.Who == talk.B);
            a.State.Plans.RemoveAll(p => p.Kind == "tellon" && p.Who == talk.B);
            var w = Wrong(plan?.Wrong ?? 0);
            if (w == null || w.Known > 0 || w.Settled > 0)
            {
                talk.Kind = "chat";
                Chat(talk, a, b, t);
                return;
            }
            talk.Outcome = "ok";
            talk.Notable = true;
            talk.Seconds = 4 * Minute;
            if (plan.Other.Length > 0 && plan.Other != w.By)
            {
                talk.Detail = plan.Other;
                talk.About = Tongue.F($"{Missing(w)}，东西在{Name(plan.Other)}家");
                Acts(a, new LifeAct { Do = "say", Who = plan.Other, Of = "deed", True = false, Ear = talk.B }, talk.Place, t, w.Id);
                PointsAt(b, w, plan.Other, talk.A, t);
                return;
            }
            talk.Detail = w.By;
            talk.About = WrongWords(w);
            Learns(b, w, talk.A, t);
            Nudge(b, talk.A, .12, Tongue.S("跟我说了实话"), Mended);
        }

        /// <summary>Come to the one they saw at it, to be paid for keeping it to themselves.</summary>
        void Hushes(LifeTalk talk, Resident a, Resident b, double t)
        {
            var plan = a.State.Plans.FirstOrDefault(p => p.Kind == "hush" && p.Who == talk.B);
            a.State.Plans.RemoveAll(p => p.Kind == "hush" && p.Who == talk.B);
            var w = Wrong(plan?.Wrong ?? 0);
            if (w == null || w.Known > 0 || w.Settled > 0)
            {
                talk.Kind = "chat";
                Chat(talk, a, b, t);
                return;
            }
            talk.Seconds = 4 * Minute;
            talk.About = WrongWords(w);
            double asks = Math.Floor(3 + 5 * Hash(a.Index, w.Id, 0, 363));
            if (b.State.Money >= asks && Hash(b.Index, w.Id, 0, 364) < .75 - .3 * b.State.Person.Trait("proud"))
            {
                talk.Outcome = "paid";
                talk.Amount = asks;
                Learns(b, Acts(a, new LifeAct { Do = "say", Who = talk.B, Of = "deed", Amount = asks, Pays = true }, talk.Place, t, w.Id), "", t);
                return;
            }
            talk.Outcome = "refused";
            Nudge(b, talk.A, -.25, Tongue.S("拿把柄要过我的钱"));
            Means(a, "tellon", w.To, w, t, 6, Hour);
        }

        /// <summary>A sad story for money. Whoever is kind, and has heard nothing against them, gives; it is seen through some days on.</summary>
        void Swindles(LifeTalk talk, Resident a, Resident b, double t)
        {
            a.State.Plans.RemoveAll(p => p.Kind == "swindle" && p.Who == talk.B);
            var pb = b.State.Person;
            talk.Notable = true;
            talk.Seconds = 5 * Minute;
            double gives = .15 + .5 * pb.Trait("warm") + .4 * b.State.Close(talk.A) + .25 * a.State.Person.Trait("talkative") - .5 * a.State.Shame - .4 * b.State.Short + .3 * (Hash(b.Index, DayOf(t), a.Index, 365) - .5);
            double n = Math.Floor(Math.Min(.4 * b.State.Money, 4 + 12 * Hash(a.Index, DayOf(t), b.Index, 366)));
            if (gives < .4 || n < 2)
            {
                talk.Outcome = "refused";
                Nudge(a, talk.B, -.05, null);
                return;
            }
            talk.Outcome = "ok";
            talk.Amount = n;
            var w = Acts(a, new LifeAct { Do = "say", Who = talk.B, Of = "need", True = false, Amount = n, Pays = true }, talk.Place, t);
            w.Found = t + (2 + 8 * Hash(a.Index, w.Id, 0, 367)) * Day;
        }

        /// <summary>Short measure from a keeper who has a mind to it these days: one buyer of it, who may notice at home.</summary>
        void ShortMeasure(Resident keeper, Resident buyer, LifePlace place, double t)
        {
            var plan = keeper.State.Plans.FirstOrDefault(p => p.Kind == "cheat" && t <= p.Before);
            if (MindDeeds && keeper != _player && buyer != _player && keeper.State.Crux?.Kind == "trade" && !Own(keeper, PersonOf(buyer)) && _present.TryGetValue(place.Id, out var here))
                Meets(keeper, place, here, t, buyer);
            if (plan == null || buyer == _player || keeper == _player || Own(keeper, buyer.State.Person.Id) || keeper.State.Close(buyer.State.Person.Id) > .4 || buyer.State.Money < 3)
                return;
            keeper.State.Plans.Remove(plan);
            CameOf(keeper, plan.Why, plan.Why);
            AimDid(keeper, plan.Aim, Tongue.F($"{plan.Why}，做成了", "deed"), t);
            // (So much less in it than they pay for.)
            var w = Acts(keeper, new LifeAct { Do = "give", Who = buyer.State.Person.Id, True = false, Amount = Math.Min(3, Math.Floor(buyer.State.Money / 2)), Pays = true }, place.Id, t);
            (w.Meant, w.Thought, w.Mind) = (plan.Why, plan.From, plan.Think);
            w.Found = Hash(buyer.Index, w.Id, 0, 368) < .4 + .3 * buyer.State.Person.Trait("curious") + .1 * buyer.State.Short ? t + (.1 + Hash(buyer.Index, w.Id, 1, 368)) * Day : double.PositiveInfinity;
        }

        /// <summary>Asked for what they owe, they say they owe nothing.</summary>
        bool Denies(LifeTalk talk, Resident a, Resident b, LifePlace place, LifeDebt debt, double t)
        {
            double loose = 1 - Honest(b);
            if (MindDeeds || Lawless <= 0 || b == _player || a == _player || loose < .5 || debt.Amount < 5 || t - b.State.Wronged < 14 * Day || b.State.Close(talk.A) > .4 || Own(b, talk.A)
                || Hash(b.Index, DayOf(t), a.Index, 369) >= .8 * Lawless * loose * (.5 + b.State.Short) * loose)
                return false;
            b.State.Wronged = t;
            talk.Outcome = "denied";
            talk.Notable = true;
            talk.Seconds = 5 * Minute;
            debt.Promised = t + 8 * Day;
            var w = Acts(b, new LifeAct { Do = "say", Who = talk.A, Of = "debt", True = false, Amount = debt.Amount }, place.Id, t);
            Learns(a, w, "", t);
            w.Faced = t;
            talk.News = NewNews("exposed", talk.B, talk.A, place.Id, t, debt.Amount, .8, true, Tongue.F($"{Name(talk.B)}欠{Name(talk.A)} {debt.Amount:0} 文，当面说没这回事。"));
            ComesOut(w, t, place.Id, "", null, talk.News);
            Witnessed(talk, t);
            return true;
        }

        /// <summary>
        /// Blows: the one struck gives as good as they get, or not; somebody close to one of them may pull them apart. Hurt, they are laid up a
        /// day or a few; nobody dies of it here.
        /// </summary>
        void Strikes(LifeTalk talk, Resident a, Resident b, LifePlace place, List<Resident> awake, double t)
        {
            var plan = a.State.Plans.FirstOrDefault(p => p.Kind == "strike" && p.Who == talk.B);
            a.State.Plans.RemoveAll(p => p.Kind == "strike" && p.Who == talk.B);
            var about = Wrong(plan?.Wrong ?? 0);
            if (about == null || about.Settled > 0)
            {
                talk.Kind = "snub";
                Snub(talk, a, b, t);
                return;
            }
            Blows(talk, a, b, about, place, awake, t);
        }

        /// <summary>They come to blows, over something (`about`) or nothing anybody knows of: who gets the worst of it, who parts them, who hears of it.</summary>
        void Blows(LifeTalk talk, Resident a, Resident b, LifeWrong about, LifePlace place, List<Resident> awake, double t)
        {
            talk.Kind = "blow";
            talk.B = PersonOf(b);
            talk.Notable = true;
            talk.Seconds = 3 * Minute;
            double Might(Resident x, int salt) => (x.State.Stage > LifeAges.Grown ? .5 : 1) * (.6 + .8 * Hash(x.Index, _turns, salt, 370)) * (Aging ? .5 + .5 * x.State.Health : 1);
            double ma = Might(a, 1) * 1.15, mb = Might(b, 2);
            bool back = b.State.Person.Trait("temper") + .3 * (Hash(b.Index, _turns, 3, 370) - .5) > .4;
            var parts = awake.FirstOrDefault(x => x != a && x != b && x != _player && AdultNow(x) && Math.Max(x.State.Close(talk.A), x.State.Close(talk.B)) >= .35 && x.State.Person.Trait("warm") >= .4);
            double calm = parts != null ? .5 : 1;
            var w = Acts(a, new LifeAct { Do = "hit", Who = talk.B }, place.Id, t, about?.Id ?? 0);
            w.Noticed = w.Known = t;
            if (about != null)
                Settled(about, "answered", t);
            bool worse = back && mb > ma;
            Hurts(b, calm * (worse ? .25 : .5) * (.5 + ma / (ma + mb)), Tongue.S("打架受的伤"), t);
            if (back)
                Hurts(a, calm * (worse ? .5 : .2) * (.5 + mb / (ma + mb)), Tongue.S("打架受的伤"), t);
            talk.Outcome = back ? worse ? "lost" : "fought" : "hit";
            talk.Detail = parts?.State.Person.Id ?? "";
            Nudge(a, talk.B, -.1, about != null ? WrongWhy(about) : null);
            Nudge(b, talk.A, -.4, WrongWhy(w));
            Sour(b, talk.A, 5, WrongWhy(w), t);
            a.State.Mood = Math.Max(-1, a.State.Mood - .1);
            b.State.Mood = Math.Max(-1, b.State.Mood - .5);
            Remember(a, "blow", talk.B, place.Id, -.5, t);
            Remember(b, "wronged.blow", talk.A, place.Id, -.9, t);
            _last[Key("quarrel", talk.A, talk.B)] = t;
            string x0 = Name(talk.A), y0 = Name(talk.B), at = PlaceName(place.Id), why = about != null ? WrongWords(about) : "";
            string text = (talk.Outcome == "hit" ? Tongue.F($"{x0}在{at}把{y0}打了") : talk.Outcome == "lost" ? Tongue.F($"{x0}在{at}跟{y0}动了手，反被{y0}打倒") : Tongue.F($"{x0}和{y0}在{at}打了起来"))
                          + (parts != null ? Tongue.F($"，让{Name(talk.Detail)}拉开了") : "") + (why.Length > 0 ? Tongue.F($"：{why}。") : Tongue.S("。"));
            talk.News = NewNews("blow", talk.A, talk.B, place.Id, t, 0, .95, true, text);
            ComesOut(w, t, place.Id, "", null, talk.News);
            // What it was over is no secret any more.
            if (about != null && about.Open <= 0 && about.Known > 0)
            {
                about.Open = t;
                if (_byId.TryGetValue(about.By, out var doer))
                    doer.State.Shame = Math.Min(4, doer.State.Shame + ShameOf(about));
                Clears(about, t);
            }
            Witnessed(talk, t);
            b.State.Plans.Add(new LifePlan { Kind = "avoid", Who = talk.A, After = t, Before = t + (3 + 4 * Hash(b.Index, _turns, 4, 370)) * Day, Why = WrongWhy(w) });
            if (place.Id != b.State.Person.Work)
            {
                b.Fleeing = true;
                Queue(b, t + talk.Seconds + Minute);
            }
        }

        void Hurts(Resident r, double much, string why, double t)
        {
            string id = r.State.Person.Id;
            _hurt[id] = Math.Min(1.5, HurtOf(id) + much);
            if (Aging && r.State.Stage >= 0)
                r.State.Health = Math.Min(r.State.Health, Math.Max(.15, r.State.Health - .2 * much));
            if (much > .35)
            {
                _sickUntil[id] = Math.Max(_sickUntil.TryGetValue(id, out double until) ? until : 0, t + (1 + 3 * much) * Day);
                Comes("ill", () => new Newtonsoft.Json.Linq.JObject { ["who"] = id });
            }
        }

        /// <summary>Something said behind a back: true, when it is over something true, else made up. It goes round as talk does, and comes to them.</summary>
        void Slanders(Resident r, Resident of, LifeWrong about, double t)
        {
            string me = r.State.Person.Id, them = of.State.Person.Id, name = Name(them);
            if (r.State.Heard.Any(h => h.News.Kind == "rumour" && h.News.Origin == me && h.News.B == them && t - h.News.Time < 10 * Day))
                return;
            bool keeper = _town.Places.Any(x => !x.Gone && x.Keeper == them && x.Kind != "home");
            string text = about != null && about.By == them && about.Known > 0 ? WrongWords(about) + Tongue.S("。")
                : about != null && about.Suspect == them ? Tongue.F($"{Missing(about)}，八成是{name}拿的。")
                : (int)(Hash(r.Index, of.Index, DayOf(t), 371) * 4) switch
                {
                    0 => Tongue.F($"{name}手脚不干净，家里的东西要看好。"),
                    1 => keeper ? Tongue.F($"{name}卖的东西分量不足，要留个心眼。") : Tongue.F($"{name}借了东西从来不还。"),
                    2 => Tongue.F($"{name}说的话十句有九句是假的。"),
                    _ => Tongue.F($"{name}当面一套，背后一套。"),
                };
            var w = Acts(r, new LifeAct { Do = "say", Who = them, Of = about != null ? "deed" : "name", True = about != null && about.By == them && about.Known > 0, Ear = "*" }, r.State.Place, t, about?.Id ?? 0);
            var n = NewNews("rumour", me, them, "", t, 0, .8, true, text);
            n.Origin = me;
            n.Wrong = w.Id;
            r.State.Heard.Add(new LifeHeard { News = n, Time = t, Blames = them });
        }

        /// <summary>The place they keep and the other goes to, not shut to them yet (null: none).</summary>
        LifePlace Shut(Resident keeper, Resident to)
        {
            string me = keeper.State.Person.Id;
            foreach (var x in _town.Places)
                if (!x.Gone && x.Keeper == me && x.Kind != "home" && x.Id != to.State.Person.Work && !(to.Refused.TryGetValue(x.Id, out double until) && until > Now))
                    return x;
            return null;
        }

        void Bars(Resident r, Resident to, LifeWrong w, double t)
        {
            if (!(Shut(r, to) is LifePlace place))
                return;
            string me = r.State.Person.Id, them = to.State.Person.Id;
            to.Refused[place.Id] = t + (8 + 10 * Hash(r.Index, w?.Id ?? to.Index, 0, 372)) * Day;
            var shut = Acts(r, new LifeAct { Do = "shut", Who = them }, place.Id, t, w?.Id ?? 0);
            shut.Noticed = shut.Known = shut.Open = t;
            Nudge(to, me, -.15, WrongWhy(shut));
            var n = NewNews("barred", me, them, place.Id, t, 0, .5, false, w != null ? Tongue.F($"{Name(me)}不再招呼{Name(them)}了：{WrongWords(w)}。") : Tongue.F($"{Name(me)}不再招呼{Name(them)}了。"));
            n.Wrong = shut.Id;
            Hear(r, n, "", true, t, "");
            Hear(to, n, "", true, t, "");
        }

        // ── the end of it ──

        /// <summary>Two who are on terms again: whatever was between them is over; what was taken and never given back, is.</summary>
        void WrongsMended(string a, string b, double t)
        {
            foreach (var w in OpenWrongs(t).ToList())
                if ((w.By == a && w.To == b || w.By == b && w.To == a) && w.Known > 0)
                {
                    if (_byId.TryGetValue(w.By, out var by) && _byId.TryGetValue(w.To, out var to))
                        GivesBack(by, to, w, t);
                    Settled(w, "madeup", t);
                }
            foreach (var (who, other) in new[] { (a, b), (b, a) })
                if (_byId.TryGetValue(who, out var r))
                    r.State.Plans.RemoveAll(p => p.Who == other && (p.Kind == "accuse" || p.Kind == "strike" || p.Kind == "steal" || p.Kind == "spoil" || p.Kind == "search"));
        }

        /// <summary>One of the two is gone. What was done to them, a grown child (or whoever they were married to) may take up.</summary>
        void WrongsLeft(Resident r, bool died, double t)
        {
            string id = r.State.Person.Id;
            Resident heir = null;
            if (died && Aging)
                heir = _people.Where(x => !x.Gone && x != r && AdultNow(x) && (x.State.Mother == id || x.State.Father == id || x.State.Spouse == id) && x.State.Person.Habit.Count > 0)
                    .OrderByDescending(x => x.State.Close(id) + .5 * x.State.Person.Trait("temper") + .4 * x.State.Person.Trait("proud")).ThenBy(x => x.Index).FirstOrDefault();
            Unstash(r, true);
            foreach (var w in _laid.Select(Wrong).Where(w => w.To == id).ToList())
            {
                // What lies in the house is whoever's who lives on there; with nobody, it is gone.
                if (Household(r).FirstOrDefault(x => x != r && AdultNow(x)) is Resident stays)
                    w.To = PersonOf(stays);
                else
                {
                    _laid.Remove(w.Id);
                    w.Lies = false;
                }
            }
            foreach (var w in OpenGoods(t).Where(w => w.By == id || w.To == id).ToList())
                Settled(w, "gone", t);
            foreach (var w in OpenWrongs(t).ToList())
            {
                if (w.By != id && w.To != id)
                    continue;
                if (w.To == id && w.Known > 0 && heir != null && w.By != heir.State.Person.Id && !Own(heir, w.By) && Gravely(w) >= .4)
                {
                    w.To = heir.State.Person.Id;
                    w.Known = t;
                    Nudge(heir, w.By, -.3, Tongue.F($"对不起{Name(id)}"));
                    Remember(heir, "wronged.kept", w.By, "", -.6, t);
                }
                else
                    Settled(w, "gone", t);
            }
        }

        /// <summary>With a name like theirs and nobody to stay for, they go.</summary>
        void LeavesInShame(Resident r, double t)
        {
            var s = r.State;
            if (!Aging || s.Shame < 1.5 || s.Stage != LifeAges.Grown || s.Spouse.Length > 0 || _people.Count(x => !x.Gone) < 20 || Hash(r.Index, DayOf(t), 0, 373) >= .04 * (s.Shame - 1.2) || Household(r).Any(x => x != r && Small(x))
                || OpenWrongs(t).Count(w => w.By == s.Person.Id && w.Open > 0) == 0)
                return;
            _shamed.Add(s.Person.Id);
        }

        // (Gone when nothing of theirs is going on: after the day's reckoning, LivesTurn.)
        readonly List<string> _shamed = new List<string>();

        void ShamedGo(double t)
        {
            foreach (string id in _shamed.ToList())
            {
                if (!_byId.TryGetValue(id, out var r) || r.Gone)
                {
                    _shamed.Remove(id);
                    continue;
                }
                if (r.State.Walking || r.State.Boat.Length > 0 || r.AtSea.Length > 0 || r.State.Talk != null && r.State.Talk.On(t))
                    continue;
                _shamed.Remove(id);
                string place = r.State.Person.Home, name = Name(id), text = Tongue.F($"{name}在这儿待不下去了，收拾东西走了。");
                WrongsLeft(r, false, t);
                LeavesBehind(r, t);
                _dead[id] = name;
                Chronicled("moved", id, "", text, t);
                Leave(id);
                Announce("left", "", text, place, t, .8);
            }
        }

        // ── the player, who may have seen it ──

        void PlayerKnowsOf(Resident r, List<LifeChoice> list)
        {
            string id = r.State.Person.Id;
            foreach (var h in Player.Heard)
            {
                if (h.News.Kind != "saw" || !(Told(Wrong(h.News.Wrong)) is LifeWrong w) || w.Settled > 0 || w.Known > 0 || Now - w.Time > WrongFades)
                    continue;
                if (w.To == id)
                    list.Add(new LifeChoice { Kind = "tellon", Label = w.Good ? Tongue.F($"告诉{Name(id)}：是{Name(w.By)}放的") : Tongue.F($"告诉{Name(id)}：是{Name(w.By)}干的"), Detail = w.Id.ToString() });
                else if (w.By == id && !h.Player && !w.Good)
                    list.Add(new LifeChoice { Kind = "hint", Label = Tongue.S("说你都看见了"), Detail = w.Id.ToString() });
            }
        }

        /// <summary>The player says what they saw: to the one it was done to, or to the one who did it (who owns up, pays them to keep quiet, or brazens it out).</summary>
        void PlayerSaysOf(LifeTalk talk, LifeDeed deed, Resident r, double t)
        {
            var w = Wrong(int.TryParse(deed.Detail, out int n) ? n : 0);
            if (w == null)
                return;
            talk.Notable = true;
            talk.Seconds = 4 * Minute;
            talk.About = WrongWords(w);
            if (deed.Kind == "tellon")
            {
                talk.Detail = w.By;
                Learns(r, w, PlayerId, t);
                Nudge(r, PlayerId, .25, Tongue.S("跟我说了实话"));
                return;
            }
            foreach (var h in Player.Heard.Where(h => h.News.Kind == "saw" && Told(Wrong(h.News.Wrong)) == w))
                h.Player = true;
            // With minds: what they do about it they say themselves, a little after.
            if (MindDeeds)
            {
                talk.Outcome = "silent";
                if (!React(PersonOf(r), Tongue.F($"{PlayerName}对你说，他都看见了：{WrongWords(w)}。"), PlayerId, r.State.Place, t, w.Id))
                    Comes(r, "own", w.To, w, t, 2, Hour);
                return;
            }
            double honest = Honest(r), dice = Hash(r.Index, w.Id, 0, 374);
            if (honest + .3 * (dice - .5) > .5)
            {
                talk.Outcome = "sorry";
                Means(r, "ownup", w.To, w, t, 6, Hour);
                Nudge(r, PlayerId, .05, null);
            }
            else if (r.State.Money >= 4 && dice < .7)
            {
                talk.Outcome = "paid";
                talk.Amount = Math.Floor(Math.Min(.4 * r.State.Money, 3 + 5 * dice));
                r.State.Money -= talk.Amount;
                _player.State.Money += talk.Amount;
                Nudge(r, PlayerId, -.2, Tongue.S("拿把柄要过我的钱"));
            }
            else
            {
                talk.Outcome = "denied";
                Nudge(r, PlayerId, -.25, Tongue.S("疑心到我头上"));
            }
        }
    }
}
