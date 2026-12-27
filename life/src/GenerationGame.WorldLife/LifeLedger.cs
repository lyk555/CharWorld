using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// A line of the ledger of what people do to each other: the facts of it as they were when it was done (who, to whom, when, where, what
    /// with their hands or their mouth, over what, with the other's yes or without, who saw), and what has come of it since (who knows, what
    /// they make of it, how it ended). What such a thing is called (Kind) is worked out from the facts, never the other way round, so what
    /// somebody thinks of that has no name is kept just the same. Followed back by Cause, that is how a feud began.
    /// </summary>
    public sealed class LifeWrong
    {
        public int Id;
        public string By = "", To = "", Place = "";
        /// <summary>What was done, as a body does it: take, put (into their house), give, spoil, burn, say, hit, shut (a door to them), help.</summary>
        public string Act = "";
        /// <summary>The goods it was over ("" coins, or What), and how much; What: a thing, an animal or a house, by its name (Amount is then what it is worth).</summary>
        public string Goods = "", What = "";
        public double Amount, Time;
        /// <summary>Whether whose it was had said yes to it; whether whoever did it had something by it.</summary>
        public bool Agreed, Got;
        /// <summary>Done before the eyes of whom it was done to, and meant to be (not: they happened to see it).</summary>
        public bool ToFace;
        /// <summary>Said: of what (need: their own; debt; deed: the one it came of; name: what somebody is like), whether it is true, and to whom when not
        /// to their face ("*": to whoever listens). Given: true when it was as much as they said.</summary>
        public string Of = "", Ear = "";
        public bool True = true;
        /// <summary>Put into their house: whose it was before ("" the doer's own); whether it lies there still, come upon by nobody.</summary>
        public string Whose = "";
        public bool Lies;
        /// <summary>What was taken is back with them, whoever brought it.</summary>
        public bool Back;
        /// <summary>In the doer's own words (a deed of a mind's, a phrase without its doer), and where the thought came from (LifePlan.From); "" one of the rules'.</summary>
        public string Meant = "", Thought = "";
        /// <summary>What they thought to themselves when they settled on it ("": not known, or one of the rules').</summary>
        public string Mind = "";
        /// <summary>Who saw it done, then and there, and what it looked like to them (the referee's words; "" as such things look).</summary>
        public List<string> Saw = new List<string>();
        public string Looks = "";
        /// <summary>
        /// What it is called: theft, damage, swindle, cheat, slander, accused, told, hush, denial, blow, barred, planted (what was taken from
        /// another, put into their house); left (one's own, put there for them: a kindness, not a wrong); "" nothing anybody has to answer
        /// for (something given or given back, taken with leave, within one house).
        /// </summary>
        public string Kind { get; private set; } = "";
        /// <summary>It did them good, and they do not know, or have not thanked for it yet.</summary>
        public bool Good => Kind == "left";
        /// <summary>The wrong this one answers, or came of (0: none, it began here).</summary>
        public int Cause;
        /// <summary>When the wronged will come upon it; when they did; when they knew whose doing it was; when the whole town may know; when
        /// they had it out about it; when it was over (0: not yet, but Found).</summary>
        public double Found, Noticed, Known, Open, Faced, Settled;
        /// <summary>How it ended: answered, confessed, madeup, letgo, faded, gone, returned (given back), thanked, nothing (there was nothing to answer for).</summary>
        public string How = "";
        /// <summary>Whom the wronged take it for while they do not know; whom the doer put it on; who told the wronged.</summary>
        public string Suspect = "", Blamed = "", From = "";
        /// <summary>Who told them it was the one they take it for; the name it cost that one, to be made good when the truth is out.</summary>
        public string Tip = "";
        public double Cost;
        /// <summary>Who else knows whose doing it was; whom the wronged have already asked, for nothing.</summary>
        public List<string> Knowing = new List<string>(), Cleared = new List<string>();
        /// <summary>The news of having seen it (0: nobody saw).</summary>
        public int Seen;

        /// <summary>Its name, from its facts.</summary>
        internal LifeWrong Named()
        {
            Kind = Called();
            return this;
        }

        string Called()
        {
            if (Agreed)
                return "";
            switch (Act)
            {
                case "take": return "theft";
                case "spoil": case "burn": return "damage";
                case "hit": return "blow";
                case "shut": return "barred";
                case "give": return True ? "" : "cheat";
                case "put": return Whose.Length == 0 ? "left" : Whose == To ? "" : "planted";
                case "say":
                    if (Got)
                        return True ? "hush" : "swindle";
                    if (Of == "debt")
                        return True ? "" : "denial";
                    if (Ear.Length == 0)
                        return True ? "" : "accused";
                    return Ear != "*" && True && Of == "deed" ? "told" : "slander";
                default: return "";
            }
        }

        /// <summary>One written before the facts were kept, with its name alone: the facts such a one always had.</summary>
        internal void Older()
        {
            if (Act.Length > 0 || Kind.Length == 0)
                return;
            switch (Kind)
            {
                case "theft": Act = "take"; Got = Amount > 0; break;
                case "damage": Act = "spoil"; break;
                case "blow": Act = "hit"; break;
                case "barred": Act = "shut"; break;
                case "cheat": (Act, True, Got) = ("give", false, true); break;
                case "swindle": (Act, Of, True, Got) = ("say", "need", false, true); break;
                case "hush": (Act, Of, Got) = ("say", "deed", true); break;
                case "denial": (Act, Of, True) = ("say", "debt", false); break;
                case "accused": (Act, Of, True) = ("say", "deed", false); break;
                case "told": (Act, Of, Ear) = ("say", "deed", "?"); break;
                default: (Act, Of, True, Ear) = ("say", "name", false, "*"); break;
            }
        }
    }

    /// <summary>
    /// The ledger: every line of what people did to each other, whoever thought of it: the rules (LifeWrongs), or a mind, whose deed the referee
    /// ruled could be done (LifeDeedHand). A mind settles what somebody does; whether it can be, who sees it, when it is missed and what the
    /// town makes of it is the world's, and the same for both.
    /// </summary>
    public sealed partial class LifeWorld
    {
        // Every line of the ledger, in the order they were done (Id - 1); what nobody has to answer for among them.
        readonly List<LifeWrong> _wrongs = new List<LifeWrong>();
        public IReadOnlyList<LifeWrong> Ledger => _wrongs;
        public IReadOnlyList<LifeWrong> Wrongs => _wrongs.Where(w => w.Kind.Length > 0 && !w.Good).ToList();

        /// <summary>
        /// Something done to somebody, into the ledger: the facts of it (Act: take, put, give, spoil, burn, say, hit, shut, help; the rest as LifeWrong has it).
        /// What it is called follows from them; with nothing to answer for in it, it is over as it is written.
        /// </summary>
        LifeWrong Does(string act, string by, string to, string place, double t, int cause = 0, string of = "", bool isTrue = true, string ear = "", bool got = false, bool agreed = false, string whose = "")
        {
            var w = new LifeWrong { Whose = whose, Id = _wrongs.Count + 1, Act = act, By = by, To = to, Place = place, Time = t, Cause = cause, Found = t, Of = of, True = isTrue, Ear = ear, Got = got, Agreed = agreed }.Named();
            _wrongs.Add(w);
            if (w.Kind.Length == 0)
                Settled(w, "nothing", t);
            else if (Wrong(cause) is LifeWrong before && before.By == to && (act == "hit" || act == "take" || act == "spoil" || act == "burn" || act == "shut" || w.Kind == "slander"))
                Settled(before, "answered", t);
            return w;
        }

        // ── what a mind has somebody do with their own hands ──

        // What an operation of a ruling does to what is somebody else's: whose, what is done to it, over what (Worth: in coins, for what is no
        // goods), and whether they have said yes to it (or it is as good as theirs: one house).
        sealed class Touch
        {
            public LifeOp Op;
            public Resident Of;
            public string Act = "", Goods = "", What = "";
            public double Worth;
            public bool Yes;
        }

        Touch TouchOf(LifeOp op, Resident doer, string place)
        {
            string me = PersonOf(doer);
            Touch Over(string owner, string act, string what, double worth) =>
                owner.Length > 0 && owner != me && _byId.TryGetValue(owner, out var of) && !of.Gone && !Own(doer, owner) ? new Touch { Op = op, Of = of, Act = act, What = what, Worth = Math.Max(1, worth) } : null;
            string verb = (op.Text ?? "").Trim().ToLowerInvariant();
            switch (op.Op)
            {
                case "money":
                case "goods":
                {
                    var who = DeedPerson(op.Who ?? "", doer);
                    var to = DeedPerson(op.To ?? "", doer);
                    return who == null || who == doer || to == null || to == who || op.Amount <= 0 ? null
                        : new Touch { Op = op, Of = who, Act = "take", Goods = op.Op == "goods" ? op.What ?? "" : "", Yes = Own(doer, PersonOf(who)) };
                }
                case "spoil":
                {
                    var who = DeedPerson(op.Who ?? "", doer);
                    return who == null || who == doer || op.Amount <= 0 ? null : new Touch { Op = op, Of = who, Act = "spoil", Goods = op.What ?? "", Yes = Own(doer, PersonOf(who)) };
                }
                case "break":
                    return Thing(op.What) is LifeNamedThing thing && !thing.Used(me) ? Over(thing.Owner, "spoil", thing.Name, MenderOf(thing)?.Price ?? 5) : null;
                case "fire":
                {
                    string at = string.IsNullOrEmpty(op.What) ? place : op.What;
                    return _buildings.TryGetValue(_town.Place(at)?.Building ?? "", out var house) && !Of(doer, house) ? Over(OwnerOf(house), "burn", PlaceName(at), 20) : null;
                }
                case "thing":
                {
                    if (verb != "take" && verb != "give" && verb != "put" && verb != "break" || !(SceneThingOf((op.What ?? "").Trim(), place) is LifeSceneThing one))
                        return null;
                    return Over(CaretakerOf(HomeOf(one.Id)) is Resident keeper ? PersonOf(keeper) : "", verb == "break" ? "spoil" : "take", Town.HandleAs(one.Kind).Name, 2);
                }
                case "animal":
                {
                    if (verb != "kill" && verb != "take" && verb != "give" || !(BeastOf(op.What ?? "", doer) is LifeCreature beast))
                        return null;
                    return Over(beast.Animal.Owner, verb == "kill" ? "spoil" : "take", beast.Animal.Name.Length > 0 ? beast.Animal.Name : Of(beast).Name, 10);
                }
                default:
                    return null;
            }
        }

        /// <summary>
        /// Whether somebody has said yes to this one, as far as the world knows: something promised and still to be done, or a talk between
        /// the two these last days that was not turned down. The referee says what the yes was to; without any of these it was to nothing.
        /// </summary>
        bool SaidYes(Resident of, Resident me, string from, double t)
        {
            string a = PersonOf(of), b = PersonOf(me);
            return of == _player && from == "said" || me.State.Plans.Any(p => p.Kind == "promised" && p.Who == a && p.Before > t)
                   || Talks.Any(x => x.Kind == "talk" && t - x.Time < 3 * Day && x.Outcome != "refused" && x.Outcome != "quarrel" && (x.A == a && x.B == b || x.A == b && x.B == a));
        }

        // Where what is somebody's is had, by whoever reaches for it here: by them, else laid by in their house.
        SortedDictionary<string, double> StoreOf(Resident who, Resident doer, string goods, string place) =>
            who == doer || Have(who.State.Stock, goods) >= 1 || place != who.State.Person.Home || !_larders.TryGetValue(place, out var larder) ? who.State.Stock : larder;

        /// <summary>Why what is somebody else's cannot be got at, or not without a word with them; "" when it can.</summary>
        string OutOfReach(Touch x, Resident doer, LifeDeedAsk ask, LifeRuling ruling)
        {
            string of = Name(PersonOf(x.Of));
            if (ruling.Agreed == true || x.Of == _player)
                return Tongue.F($"{of}没点过头，得当面谈");
            if (x.What.Length == 0 && !KeptAt(x.Of, ask.Place))
                return Tongue.F($"{of}的东西不在这儿");
            if (x.Act == "burn" && !string.IsNullOrEmpty(x.Op.What) && _town.Place(x.Op.What)?.Building != _town.Place(ask.Place)?.Building)
                return Tongue.F($"{x.What}不在这儿");
            return "";
        }

        // Whether what somebody has can be got at in a place: they are there, or live, work or keep shop there.
        bool KeptAt(Resident who, string place) =>
            who.State.Place == place && who.Present || who.State.Person.Home == place || who.State.Person.Work == place || _town.Place(place)?.Keeper == PersonOf(who);

        /// <summary>Whose a place is: its keeper, whoever lives there, whoever works there.</summary>
        public IEnumerable<string> PeopleOf(string place) =>
            _people.Where(x => !x.Gone && x != _player && (x.State.Person.Home == place || x.State.Person.Work == place || _town.Place(place)?.Keeper == PersonOf(x))).OrderByDescending(x => _town.Place(place)?.Keeper == PersonOf(x)).Select(PersonOf);

        // One of those it would be taken from, up and about where it is done: whose it is, or somebody of their house, or whoever keeps the place.
        bool OfTheHouse(Resident x, Resident of, LifePlace place) => x == of || Own(x, PersonOf(of)) || place.Keeper == PersonOf(x);

        /// <summary>Behind somebody's back, and there is somebody about: by day anybody (they wait); by night only who has no business there (whoever is of the house catches them).</summary>
        bool InTheWay(Resident r, LifePlan plan, LifePlace place, List<Resident> awake, double t) =>
            awake.Any(y => y != r && !Lurking(y, t) && (!Night(t) || y == _player || !(_byId.TryGetValue(plan.Who, out var of) ? OfTheHouse(y, of, place) : place.Keeper == PersonOf(y) || y.State.Person.Home == place.Id)));

        /// <summary>Whoever of the house is up, or wakes: they are caught at it, with nothing done (null: nobody).</summary>
        Resident CatchesAt(Resident r, Touch x, LifeDeedAsk ask, LifePlace place, double t)
        {
            if (!_present.TryGetValue(place.Id, out var here))
                return null;
            var others = here.Where(y => y != r && y != _player && !Own(r, PersonOf(y))).ToList();
            if (ask.Alone && others.FirstOrDefault(y => Awake(y) && OfTheHouse(y, x.Of, place)) is Resident up)
                return up;
            return others.FirstOrDefault(y => !Awake(y) && Hash(r.Index, y.Index, (long)(t / Minute), 352) < .1 + .06 * y.State.Person.Trait("tact"));
        }

        // Else the one it was thought of over, if that was over one (LifeReactAsk.Wrong): so every line leads back to where it began.
        int Over(string me, string them, double t) => Began(me, them, t) is int n && n > 0 ? n : Wrong(_deedPlan?.Wrong ?? 0)?.Id ?? 0;

        // The one of theirs it answers: the last thing done to them by whom they do this to, that they know of.
        int Began(string me, string them, double t) => OpenWrongs(t).FirstOrDefault(w => w.By == them && w.To == me && w.Known > 0)?.Id ?? 0;

        LifeWrong Entered(Touch x, Resident doer, LifeDeedAsk ask, double t)
        {
            var w = Does(x.Act, ask.Who, PersonOf(x.Of), ask.Place, t, Over(ask.Who, PersonOf(x.Of), t), got: x.Act == "take", agreed: x.Yes);
            (w.Goods, w.What, w.Amount, w.Meant, w.Thought) = (x.Goods, x.What, x.Worth, ask.What, _deedPlan.From);
            w.Mind = _deedPlan.Think;
            return w;
        }

        /// <summary>Something of one's own given: a line of the ledger too, and what was taken from them before and is given back so is over.</summary>
        void Gives(Resident doer, Resident to, LifeOp op, double much, double owed, LifeDeedAsk ask, double t)
        {
            var w = Does("give", ask.Who, PersonOf(to), ask.Place, t, _deedPlan.Wrong);
            w.Mind = _deedPlan.Think;
            (w.Goods, w.Amount, w.Meant, w.Thought) = (op.Op == "goods" ? op.What ?? "" : "", much, ask.What, _deedPlan.From);
            double worth = (w.Goods.Length > 0 ? much * (Goods(w.Goods)?.Price ?? 1) : much) - owed;
            GivenBack(doer, to, worth, t);
        }

        // So much of one's own given to somebody: what was taken from them before and is made good by it is over.
        void GivenBack(Resident doer, Resident to, double worth, double t)
        {
            foreach (var was in worth <= 0 ? new List<LifeWrong>() : OpenWrongs(t).Where(x => x.Got && x.By == PersonOf(doer) && x.To == PersonOf(to)).ToList())
            {
                double took = was.Goods.Length > 0 ? was.Amount * (Goods(was.Goods)?.Price ?? 1) : was.Amount;
                if (worth < .8 * took)
                    continue;
                worth -= took;
                Settled(was, "returned", t);
                to.State.Plans.RemoveAll(p => p.Wrong == was.Id && (p.Kind == "strike" || p.Kind == "accuse" || p.Kind == "steal" || p.Kind == "spoil"));
                if (was.Known > 0)
                    Nudge(to, PersonOf(doer), .1, null);
            }
        }

        /// <summary>
        /// What was done is done, and nobody had said yes to it. To their face: they know, and so does whoever is by. Else it is nobody's to tell but
        /// of those who saw: whoever was about there, or passes near; whose it was comes upon it later, and not upon whose doing it was.
        /// </summary>
        void Follows(Resident r, List<LifeWrong> done, string looks, LifePlace place, LifeDeedAsk ask, LifeTalk talk, double t)
        {
            r.State.Wronged = t;
            var here = _present.TryGetValue(place.Id, out var all) ? all.Where(x => x != r && x != _player).ToList() : new List<Resident>();
            var up = here.Where(Awake).ToList();
            bool open = false;
            foreach (var w in done)
            {
                // (Words that do not say who it was are no news of anybody.)
                w.Looks = looks.IndexOf(Name(ask.Who), StringComparison.OrdinalIgnoreCase) >= 0 ? looks : "";
                if (_byId.TryGetValue(w.To, out var to) && up.Contains(to))
                {
                    open = w.ToFace = true;
                    w.Saw.AddRange(up.Select(PersonOf));
                    React(w.To, Tongue.F($"{Name(ask.Who)}{ask.What}{(w.Looks.Length > 0 ? Tongue.F($"（{w.Looks.TrimEnd('。', '.')}）") : "")}", "deed"), ask.Who, place.Id, t, w.Id);
                    Learns(to, w, "", t);
                    if (up.Count > 1)
                        talk.News = ComesOut(w, t, place.Id, w.Looks.Length > 0 ? w.Looks : WrongWords(w) + Tongue.S("。")) ?? talk.News;
                    continue;
                }
                foreach (var x in up)
                    Sees(x, w, t);
                Overlooked(r, w, place, here, Night(t), t);
            }
            if (open)
                return;
            // (Nobody is told of it by the log of the day, nor whose it was.)
            talk.Secret = true;
            talk.B = "";
            talk.Saw.Clear();
        }

        // Taken before the eyes of whom it was taken from: no theft, whatever else they call it.
        static bool Openly(LifeWrong w) => w.Act == "take" && w.Amount > 0 && w.ToFace;

        // ── read ──

        string Over(LifeWrong w) => w.What.Length > 0 ? w.What : w.Goods.Length > 0 ? $"{w.Amount:0} {Goods(w.Goods)?.Name ?? w.Goods}" : Tongue.F($"{w.Amount:0} 文");

        // The same with whose it is (a cart may well have its owner's name in its own).
        string Theirs(LifeWrong w) => w.What.Length > 0 && w.What.Contains(Name(w.To)) ? w.What : Tongue.F($"{Name(w.To)}的{Gap(Over(w))}");

        // (A number after a Chinese word stands a little off.)
        static string Gap(string much) => !Tongue.English && much.Length > 0 && char.IsDigit(much[0]) ? " " + much : much;

        /// <summary>A line of the ledger in words: the facts of it, then what has come of it.</summary>
        public string LedgerLine(LifeWrong w)
        {
            string by = Name(w.By), to = Name(w.To), sep = Tongue.S("；");
            string did = w.Act switch
            {
                "take" => w.Amount <= 0 ? Tongue.F($"{by}要拿{to}的东西，没拿成") : Tongue.F($"{by}拿了{Theirs(w)}"),
                "put" => w.Whose.Length == 0 ? Tongue.F($"{by}在{to}家放下了{Over(w)}") : Tongue.F($"{by}在{to}家放下了{Over(w)}，原是{Name(w.Whose)}的"),
                "help" => Tongue.F($"{by}帮{to}干了活"),
                "give" => Tongue.F($"{by}给了{to}{Over(w)}") + (w.True ? "" : Tongue.S("，没给够数")),
                "spoil" => Tongue.F($"{by}毁了{Theirs(w)}"),
                "burn" => Tongue.F($"{by}在{Over(w)}放了火"),
                "hit" => Tongue.F($"{by}打了{to}"),
                "shut" => Tongue.F($"{by}不让{to}进门"),
                _ => (w.Ear.Length > 0 ? Tongue.F($"{by}背着{to}说了他的事") : Tongue.F($"{by}当面跟{to}说了话")) + (w.True ? Tongue.S("，是真话") : Tongue.S("，不是真话")) + (w.Got ? Tongue.F($"，得了{Over(w)}") : ""),
            };
            var parts = new List<string> { Tongue.F($"#{w.Id} 第 {DayOf(w.Time) + 1} 天 {LifeLog.Clock(w.Time)} 在{PlaceName(w.Place)}：{did}") };
            if (w.Act == "take" || w.Act == "spoil" || w.Act == "burn")
                parts.Add(w.Agreed ? Tongue.S("对方点过头") : Tongue.S("没人点头"));
            if (w.Meant.Length > 0)
                parts.Add(Tongue.F($"想的是“{w.Meant}”"));
            if (w.Mind.Length > 0)
                parts.Add(Tongue.F($"当时心里想“{w.Mind.TrimEnd('。', '.')}”"));
            if (w.Cause > 0)
                parts.Add(Tongue.F($"起因是 #{w.Cause}"));
            if (w.Saw.Count > 0)
                parts.Add(Tongue.F($"看见的：{string.Join(Tongue.S("、"), w.Saw.Select(Name))}"));
            if (w.Kind.Length == 0)
                return string.Join(sep, parts);
            if (w.Noticed > 0 && w.Noticed > w.Time)
                parts.Add(Tongue.F($"第 {DayOf(w.Noticed) + 1} 天发现"));
            if (w.Lies)
                parts.Add(Tongue.S("还没人发现"));
            parts.Add(w.Known > 0 ? Tongue.F($"第 {DayOf(w.Known) + 1} 天知道是谁") : Tongue.S("还不知道是谁"));
            if (w.Settled > 0)
                parts.Add(Tongue.F($"第 {DayOf(w.Settled) + 1} 天了结"));
            return string.Join(sep, parts);
        }

        /// <summary>From where it began to this one: each line of the ledger that led to the next.</summary>
        public List<LifeWrong> TracedBack(int id)
        {
            var back = new List<LifeWrong>();
            for (var w = Wrong(id); w != null && back.Count < 40; w = Wrong(w.Cause))
                back.Insert(0, w);
            return back;
        }
    }
}
