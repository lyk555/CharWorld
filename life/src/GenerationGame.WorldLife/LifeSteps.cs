using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// A deed thought out step by step (LifePlan.Steps): each step one of the things a body can do (Verbs). The world settles such a deed by
    /// itself, with nobody to rule on it: whether the thing is there, whether the one it is done to is, how long it takes; what comes of it is
    /// the ledger's as of any deed. Steps somewhere else, or with somebody who is not there, are gone about after it, each in its turn. What
    /// cannot be put in steps is ruled on as before (LifeDeedHand).
    /// </summary>
    public sealed partial class LifeWorld
    {
        // What is told somebody (LifeAct.What of a step that is said): a loss of theirs is of that one's doing; something bad of them; something good.
        const string OfLoss = "loss", OfBad = "bad", OfGood = "good";

        // The rest of the deed being done, for another place, or for when that one is found.
        List<LifeAct> _stepsLeft;

        // To somebody, face to face: they are gone to and found.
        static bool ToFace(LifeAct x) => x.Do == "say" && x.Who != "*" || x.Do == "give" || x.Do == "hit" || x.Do == "help";

        // For their own, in somebody's house.
        static bool Looks(LifeAct x) => x.Do == "take" && x.Of.Length > 0;

        // Nobody need be out of the way for it.
        static bool Waits(LifePlan plan) => plan.Steps != null && plan.Steps.Count > 0 && (plan.Steps[0].Do == "watch" || plan.Steps[0].Do == "hide" || plan.Steps[0].Do == "say");

        string SomeoneCalled(string who) => who.Length == 0 || who == PlayerId || _byId.ContainsKey(who) ? who : _people.FirstOrDefault(x => !x.Gone && Name(PersonOf(x)) == who) is Resident r ? PersonOf(r) : null;

        /// <summary>The steps as the world can take them (places, people and goods by their ids, in the order they are done), or null when one of them is none it knows.</summary>
        List<LifeAct> Steps(Resident r, List<LifeAct> said)
        {
            if (said == null || said.Count == 0)
                return null;
            var steps = new List<LifeAct>();
            string at = "", me = PersonOf(r);
            foreach (var x in said.Take(4))
            {
                string verb = x.Do.Trim().ToLowerInvariant();
                if (verb != "buy" && !Verbs.Contains(verb))
                    return null;
                string there = x.At.Trim(), who = SomeoneCalled(x.Who.Trim() == "*" ? "" : x.Who.Trim()), of = SomeoneCalled(x.Of.Trim()), what = x.What.Trim();
                if (who == null || of == null)
                    return null;
                if (there.Length > 0)
                {
                    there = there == "home" ? r.State.Person.Home : there == "work" ? r.State.Person.Work : PlaceOnPlot(there);
                    if (_town.Spot(there) is LifeSpot spot)
                        there = spot.Place;
                    if (_town.Place(there) == null)
                        there = _town.Places.FirstOrDefault(p => !p.Gone && p.Name == x.At.Trim())?.Id;
                    if (string.IsNullOrEmpty(there))
                        return null;
                    at = there;
                }
                double n = Math.Floor(x.Amount);
                // Short measure over their own counter, to whoever comes.
                if (verb == "give" && !x.True && x.Who.Trim() is string any && (any == "*" || any.Length == 0) && Sells(me))
                {
                    steps.Add(new LifeAct { Do = "give", Who = "*", Amount = 1, True = false });
                    continue;
                }
                // To get back what is their own: it is looked for where that one lives.
                bool look = verb == "take" && of == me && who.Length > 0 && who != me;
                if (look)
                {
                    if (who == PlayerId || _byId[who].State.Person.Home.Length == 0)
                        return null;
                    steps.Add(new LifeAct { Do = "take", Who = who, Of = me, Amount = 1, At = at = _byId[who].State.Person.Home, Minutes = Math.Max(0, Math.Min(240, x.Minutes)) });
                    continue;
                }
                bool coins = what.Length == 0 || what == "money" || what == "coins" || what == "钱";
                if (verb == "buy")
                {
                    if (!(_town.Goods.FirstOrDefault(g => g.Id == what || g.Name == what) is LifeGoods bought) || !Buys(r, steps, bought.Id, Math.Max(1, n)))
                        return null;
                    at = steps[steps.Count - 1].At;
                    continue;
                }
                if (verb == "go")
                {
                    if (there.Length == 0)
                        return null;
                    continue;
                }
                if (verb == "take" || verb == "put" || verb == "give" || verb == "spoil" || verb == "hide" && (!coins || n > 0))
                {
                    if (coins)
                        what = "";
                    else if (_town.Goods.FirstOrDefault(g => g.Id == what || g.Name == what) is LifeGoods goods)
                        what = goods.Id;
                    // (A thing or an animal: taken, given or spoilt where it stands.)
                    else if (verb == "put" || verb == "hide" || verb == "give" && !_sceneThings.ContainsKey(what) || Thing(what) == null && !_sceneThings.ContainsKey(what) && BeastOf(what, r) == null)
                        return null;
                    if (n < 1)
                    {
                        if (what.Length == 0)
                            return null;
                        n = 1;
                    }
                }
                if ((verb == "give" || verb == "hit" || verb == "shut" || verb == "help") && (who.Length == 0 || who == me) || verb == "say" && string.IsNullOrWhiteSpace(x.Text) || (verb == "fire" || verb == "douse") && !HasFire)
                    return null;
                if (verb == "say" && who.Length == 0)
                    who = "*";
                // To hand over, or to leave with somebody, what they have not got and a shop here sells: bought first, at the going price.
                if ((verb == "give" || verb == "put") && of.Length == 0 && what.Length > 0 && Goods(what) != null)
                {
                    double got = Have(r.State.Stock, what) + steps.Where(s => s.What == what).Sum(s => s.Do == "take" || s.Do == "buy" ? s.Amount : s.Do == "give" || s.Do == "put" ? -s.Amount : 0);
                    if (got < n)
                        Buys(r, steps, what, n - Math.Max(0, Math.Floor(got)), who);
                }
                // Somebody's house, when no place is named for what has to do with it.
                if (at.Length == 0 && who.Length > 0 && who != "*" && who != me && (verb == "put" || verb == "watch"))
                    at = (who == PlayerId ? _player : _byId[who]).State.Person.Home;
                steps.Add(new LifeAct { Do = verb, Who = who, Of = of, What = verb == "say" ? what.ToLowerInvariant() : what, Amount = n, At = at, Text = (x.Text ?? "").Trim(), True = x.True, Minutes = Math.Max(0, Math.Min(4 * 60, x.Minutes)) });
                // Whoever is sought out is where they are.
                if (ToFace(steps[steps.Count - 1]))
                    at = "";
            }
            // Only gone somewhere: to be there.
            if (steps.Count == 0 && at.Length > 0)
                steps.Add(new LifeAct { Do = "watch", At = at, Minutes = 30 });
            return steps.Count > 0 ? steps : null;
        }

        // Somebody who sells it, and has some, to anybody but themselves.
        bool SellsNow(Resident x, string goods, Resident to) =>
            x != to && x != _player && !x.Gone && TradeOf(PersonOf(x))?.Sells.Contains(goods) == true && Have(x.State.Stock, goods) >= 1;

        LifePlace ShopOf(Resident x) => _town.Places.FirstOrDefault(p => !p.Gone && p.Keeper == PersonOf(x)) ?? (x.State.Person.Work.Length > 0 ? _town.Place(x.State.Person.Work) : null);

        // The step of buying it put before the others, at whoever asks least (not of the one it is for); false when nobody here has it to sell.
        bool Buys(Resident r, List<LifeAct> steps, string goods, double n, string but = "")
        {
            if (!Trading)
                return false;
            var seller = _people.Where(x => PersonOf(x) != but && SellsNow(x, goods, r) && ShopOf(x) != null).OrderBy(x => PriceOf(PersonOf(x), goods)).ThenBy(x => x.Index).FirstOrDefault();
            if (seller == null)
                return false;
            steps.Add(new LifeAct { Do = "buy", Who = PersonOf(seller), What = goods, Amount = n, At = ShopOf(seller).Id, Minutes = 5 });
            return true;
        }

        // What the referee ruled is to be bought for somebody, gone about: the plan told in steps. Done here as far as it can be (`ruling`), or
        // gone to the shop for first (then nothing is done here yet, and that is what is given back).
        LifeTalk Errand(Resident a, LifeOp buy, LifeDeedAsk ask, out LifeRuling ruling)
        {
            string goods = _town.Goods.FirstOrDefault(g => g.Id == (buy.What ?? "") || g.Name == (buy.What ?? ""))?.Id ?? "", me = PersonOf(a);
            string to = new[] { buy.To ?? "", ask.With }.FirstOrDefault(x => x.Length > 0 && x != me && DeedPerson(x, a) != null && !(SellsNow(DeedPerson(x, a), goods, a))) ?? "";
            var steps = goods.Length == 0 ? null : Steps(a, new List<LifeAct> { to.Length > 0 ? new LifeAct { Do = "give", Who = to, What = goods, Amount = Math.Max(1, buy.Amount) } : new LifeAct { Do = "buy", What = goods, Amount = Math.Max(1, buy.Amount) } });
            if (steps == null || steps[0].Do == "give" && Have(a.State.Stock, goods) < 1)
            {
                ruling = new LifeRuling { Ok = false, Why = goods.Length == 0 ? Tongue.S("镇上没有这样货") : Tongue.F($"镇上眼下没有卖{Goods(goods).Name}的") };
                return null;
            }
            var plan = _deedPlan;
            if (steps[0].Do != "buy" || ask.Place == steps[0].At || ask.Saw.Any(x => _byId.TryGetValue(x, out var y) && SellsNow(y, goods, a)))
            {
                (plan.Steps, ask.With) = (steps, steps[0].Do == "buy" ? "" : to);
                ruling = Judges(ask, plan, a);
                return null;
            }
            ruling = null;
            a.State.Plans.Remove(plan);
            GoesOn(a, plan, steps, ask.Time);
            Queue(a, ask.Time + Minute);
            Turn(_town.Place(ask.Place), ask.Time + Minute);
            return new LifeTalk { Kind = "deed", A = me, B = "", Place = ask.Place, Time = ask.Time, About = ask.What, Outcome = "later", Origin = plan.From };
        }

        // Whom it is done to and where, taken from the first step, when the deed itself does not say.
        static (string With, string At) FirstOf(List<LifeAct> steps, string with, string at)
        {
            var first = steps[0];
            if (ToFace(first))
                return (first.Who, "");
            if (Looks(first))
                return ("", first.At);
            if (first.Do == "buy")
                return ("", first.At);
            if (first.Do == "take" || first.Do == "spoil")
                return (with.Length > 0 ? with : first.Who, first.At.Length > 0 ? first.At : at);
            return ("", first.At.Length > 0 ? first.At : at);
        }

        /// <summary>
        /// The deed's steps that can be done here and now, as a ruling of the world's own; the rest is left for after. The first of them that
        /// cannot be done ends it there (Ok false when nothing was done before it).
        /// </summary>
        LifeRuling Judges(LifeDeedAsk ask, LifePlan plan, Resident a)
        {
            var ruling = new LifeRuling { Ok = true };
            _stepsLeft = null;
            string me = PersonOf(a);
            for (int i = 0; i < plan.Steps.Count; ++i)
            {
                var x = plan.Steps[i];
                bool here = x.Who.Length == 0 || x.Who == "*" || x.Who == me || ask.Saw.Contains(x.Who);
                if (i > 0 && (x.At.Length > 0 && x.At != ask.Place || ToFace(x) && !here))
                {
                    _stepsLeft = plan.Steps.Skip(i).ToList();
                    break;
                }
                string cannot = OneStep(ruling, x, ask, a, here);
                if (cannot.Length == 0)
                {
                    // (Bought and handed over on the spot: it is that one it was done to.)
                    if (i > 0 && plan.Steps[0].Do == "buy" && ToFace(x) && ask.With.Length == 0)
                        ask.With = x.Who;
                    continue;
                }
                if (ruling.Ops.Count == 0)
                    (ruling.Ok, ruling.Why) = (false, cannot);
                else
                    ask.Short = cannot;
                break;
            }
            // In words of its own when it is only a part of what they meant to do.
            if (_stepsLeft != null || plan.Part)
                ask.What = string.Join(Tongue.S("，"), plan.Steps.Take(plan.Steps.Count - (_stepsLeft?.Count ?? 0)).Select(x => StepWords(x, ask.Place)));
            return ruling;
        }

        string OneStep(LifeRuling ruling, LifeAct x, LifeDeedAsk ask, Resident a, bool here)
        {
            string me = PersonOf(a), who = x.Who;
            void Op(string op, string by, string to, string text = "", double much = 0) =>
                ruling.Ops.Add(new LifeOp { Op = op, Who = by, To = to, What = x.What, Amount = much > 0 ? much : x.Amount, Text = text, Of = x.Of, True = x.True, Minutes = x.Minutes });
            bool thing = x.What.Length > 0 && Goods(x.What) == null;
            ruling.Minutes += x.Minutes > 0 ? x.Minutes : x.Do == "spoil" ? 15 : x.Do == "watch" || x.Do == "help" || x.Do == "hide" && x.Amount < 1 ? 60 : x.Do == "hit" || x.Do == "say" || x.Do == "give" ? 4 : 10;
            switch (x.Do)
            {
                case "take" when Looks(x):
                    Op("look", me, who);
                    return "";
                case "take":
                case "spoil":
                    if (who == me && x.Do == "take")
                    {
                        Op("hide", me, "", "out");
                        return "";
                    }
                    if (thing)
                    {
                        bool named = Thing(x.What) != null, scene = _sceneThings.ContainsKey(x.What);
                        if (named && x.Do == "take")
                            return Tongue.F($"{Thing(x.What).Name}拿不走");
                        Op(named ? "break" : scene ? "thing" : "animal", me, "", x.Do == "take" ? "take" : named ? ask.What : scene ? "break" : "kill");
                        return "";
                    }
                    if (who.Length == 0)
                        who = PeopleOf(ask.Place).FirstOrDefault(id => id != me && _byId.TryGetValue(id, out var o) && (x.What.Length == 0 ? o.State.Money : Have(StoreOf(o, a, x.What, ask.Place), x.What)) >= 1) ?? "";
                    if (who.Length == 0)
                        return Tongue.F($"这儿没有{Much(x)}可拿");
                    Op(x.Do == "spoil" ? "spoil" : x.What.Length > 0 ? "goods" : "money", who, me);
                    return "";
                case "give":
                    if (!here)
                        return Tongue.F($"{Name(who)}不在这儿");
                    Op(thing ? "thing" : x.What.Length > 0 ? "goods" : "money", me, who, thing ? "give" : "");
                    return "";
                case "buy":
                {
                    var from = ask.Saw.Select(id => _byId.TryGetValue(id, out var y) && Awake(y) && SellsNow(y, x.What, a) ? y : null).Where(y => y != null).OrderBy(y => PersonOf(y) != who).FirstOrDefault();
                    if (from == null)
                        return Tongue.F($"这儿眼下没人卖{Goods(x.What).Name}");
                    double price = PriceOf(PersonOf(from), x.What), n = Math.Min(x.Amount, Have(from.State.Stock, x.What));
                    if (price > 0)
                        n = Math.Min(n, Math.Floor(a.State.Money / price + 1e-6));
                    if (n < 1)
                        return Tongue.F($"{Goods(x.What).Name}要 {price:0.#} 文，身上只有 {a.State.Money:0.#} 文");
                    x.Who = PersonOf(from);
                    Op("buy", me, x.Who, much: Math.Floor(n));
                    return "";
                }
                case "put":
                    if (who.Length == 0)
                        who = PeopleOf(ask.Place).FirstOrDefault(id => id != me) ?? "";
                    if (who.Length == 0 || who == me)
                        return Tongue.S("这儿不是谁家");
                    // (In their hands, there before them: given.)
                    Op(ask.Saw.Contains(who) && !ask.Alone && x.Of.Length == 0 ? x.What.Length > 0 ? "goods" : "money" : "put", me, who);
                    return "";
                case "say":
                case "hit":
                case "help":
                    if (!here || who == "*" && ask.Saw.Count == 0)
                        return who == "*" ? Tongue.S("这儿没人在听") : Tongue.F($"{Name(who)}不在这儿");
                    Op(x.Do, me, who, x.Text);
                    return "";
                case "fire":
                case "douse":
                    x.What = "";
                    Op(x.Do, me, "");
                    return "";
                default:
                    Op(x.Do, me, who, x.Text);
                    return "";
            }
        }

        /// <summary>At leisure somewhere, with something they mean to do elsewhere falling due meanwhile: they think again then.</summary>
        double StaysTill(Resident r, double t, double until)
        {
            var s = r.State;
            if (s.Doing == "sleep" || s.Doing == "work" || s.Doing == "eat")
                return until;
            foreach (var plan in s.Plans)
                if ((plan.Kind == "search" || plan.Kind == "deed" && plan.Steps != null && !plan.Alone && plan.Who.Length == 0) && plan.Place.Length > 0 && plan.Place != s.Place && plan.After > t)
                    until = Math.Min(until, plan.After + Minute);
            return until;
        }

        string Much(LifeAct x) => x.What.Length == 0 ? Tongue.F($"{x.Amount:0} 文") : Goods(x.What) is LifeGoods g ? $"{x.Amount:0} {g.Name}" : Thing(x.What)?.Name ?? x.What;

        /// <summary>A step in words, without its doer.</summary>
        public string StepWords(LifeAct x, string place = "")
        {
            string who = x.Who.Length > 0 && x.Who != "*" ? Name(x.Who) : "", at = PlaceName(x.At.Length > 0 ? x.At : place);
            return x.Do switch
            {
                "take" when Looks(x) => Tongue.F($"去{who}家找自己丢的东西", "deed"),
                "take" => who.Length > 0 ? Tongue.F($"拿{who}的{Gap(Much(x))}", "deed") : Tongue.F($"拿{at}的{Gap(Much(x))}", "deed"),
                "buy" => Tongue.F($"买{Gap(Much(x))}", "deed"),
                "put" => who.Length > 0 ? Tongue.F($"把{Gap(Much(x))}放在{who}家", "deed") : Tongue.F($"把{Gap(Much(x))}放在{at}", "deed"),
                "give" => Tongue.F($"给{who}{Gap(Much(x))}", "deed"),
                "say" => who.Length > 0 ? Tongue.F($"跟{who}说：「{x.Text}」", "deed") : Tongue.F($"当众说：「{x.Text}」", "deed"),
                "hit" => Tongue.F($"打{who}", "deed"),
                "spoil" => who.Length > 0 ? Tongue.F($"毁{who}的{Gap(Much(x))}", "deed") : Tongue.F($"毁{at}的{Gap(Much(x))}", "deed"),
                "hide" => x.Amount >= 1 ? Tongue.F($"把{Gap(Much(x))}藏起来", "deed") : Tongue.F($"躲在{at}", "deed"),
                "watch" => who.Length > 0 ? Tongue.F($"守在{at}看着{who}", "deed") : Tongue.F($"守在{at}看着", "deed"),
                "fire" => Tongue.F($"在{at}点火", "deed"),
                "douse" => Tongue.F($"往{at}泼水", "deed"),
                "shut" => Tongue.F($"不再招呼{who}", "deed"),
                _ => Tongue.F($"帮{who}干活", "deed"),
            };
        }

        // What is left of it: gone about when this much is done, by day when it is with somebody.
        void GoesOn(Resident a, LifePlan plan, List<LifeAct> left, double t)
        {
            var first = left[0];
            bool face = ToFace(first) || first.Who == "*" || first.Do == "shut" || first.Do == "buy";
            double after = t + Minute;
            if (face && (Night(after) || HourOf(after) >= DeedsUntil || HourOf(after) < 6))
                after = (DayOf(after) + (HourOf(after) >= 12 ? 1 : 0)) * Day + 8 * Hour;
            if (!PlanDeed(PersonOf(a), "", "", after, plan.Why, out _, plan.From, (plan.Alone || plan.Unseen) && !face, left, plan.Cover))
                return;
            var rest = a.State.Plans[a.State.Plans.Count - 1];
            (rest.Part, rest.Think, rest.Wrong, rest.Aim) = (true, plan.Think, plan.Wrong, plan.Aim);
        }

        // ── what the rest of the twelve do ──

        /// <summary>One step done that is no passing of money or goods; why not, or "".</summary>
        string DoesStep(LifeOp op, LifeTalk talk, Resident a, LifePlace place, double t)
        {
            string me = PersonOf(a);
            var to = op.To == "*" ? null : DeedPerson(op.To ?? "", a);
            if (to == a)
                to = null;
            var here = _present.TryGetValue(place.Id, out var all) ? all.Where(x => x != a).ToList() : new List<Resident>();
            switch (op.Op)
            {
                case "put":
                {
                    string goods = op.What ?? "";
                    if (to == null || to == _player)
                        return Tongue.S("做不成");
                    if (to.State.Person.Home != place.Id && _town.Place(place.Id)?.Keeper != op.To)
                        return Tongue.F($"{Name(op.To)}的家不在这儿");
                    // Whose it was, as they say themselves, if it was: something they took from that one, and have still.
                    var was = op.Of.Length == 0 && !_wrongs.Any(x => x.To == op.To) ? null
                        : _wrongs.LastOrDefault(x => x.Act == "take" && x.By == me && x.Amount > 0 && !x.Back && x.What.Length == 0 && x.Goods == goods && t - x.Time < WrongFades
                                                     && (op.Of.Length > 0 ? x.To == op.Of : Own(to, x.To) && x.Settled <= 0));
                    // (Of what was taken, no more than they did get hold of.)
                    double n = Math.Floor(Math.Min(was != null ? Math.Min(op.Amount, Math.Max(1, was.Amount)) : op.Amount, HasOf(a, goods)));
                    if (n < 1)
                        return goods.Length == 0 ? Tongue.S("身上一文钱也没有") : Tongue.F($"手上没有{Goods(goods)?.Name ?? goods}");
                    var up = here.Where(x => x != _player && Awake(x) && !Lurking(x, t)).ToList();
                    var by = up.FirstOrDefault(x => OfTheHouse(x, to, place));
                    if (by != null)
                    {
                        CaughtLaying(a, by, to, goods, n, was, place, t, _deedPlan?.Cover ?? "");
                        return was != null && !Own(to, was.To) ? Tongue.F($"让{Name(PersonOf(by))}逮个正着") : "";
                    }
                    var w = Lays(a, to, goods, n, was, place, here, t);
                    (w.Meant, w.Thought, w.Mind) = (talk.About, _deedPlan?.From ?? "", _deedPlan?.Think ?? "");
                    foreach (var x in up)
                        Sees(x, w, t);
                    return "";
                }
                case "buy":
                {
                    double n = to == null ? 0 : Math.Floor(Math.Min(op.Amount, Have(to.State.Stock, op.What)));
                    if (n < 1)
                        return Tongue.F($"这儿眼下没人卖{Goods(op.What)?.Name ?? op.What}");
                    Deal(to, a, op.What, n, PriceOf(op.To, op.What), place, t);
                    TradeChanged();
                    return "";
                }
                case "say":
                    return Speaks(a, to, op, talk, here.Where(x => x != _player && !x.State.Walking && x.State.Doing != "sleep").ToList(), t);
                case "hit":
                    if (to == null || to == _player || !here.Contains(to))
                        return to == null || to == _player ? Tongue.S("做不成") : Tongue.F($"{Name(op.To)}不在这儿");
                    Blows(talk, a, to, OpenWrongs(t).FirstOrDefault(x => x.By == op.To && x.To == me && x.Known > 0), place, here.Where(Awake).ToList(), t);
                    return "";
                case "hide":
                    if (op.Text == "out" || op.Amount >= 1)
                        return Stashes(a, op.What ?? "", op.Amount, op.Text != "out") is string no && no.Length > 0 ? Tongue.S("没有这东西") : "";
                    a.State.Lurks = t + talk.Seconds;
                    return "";
                case "watch":
                    // (Until they go: out of sight when nobody is to know of it.)
                    _watches.Add(new LifeWatch { Who = me, Place = place.Id, Of = op.To == "*" ? "" : op.To ?? "", From = t, Until = t + talk.Seconds - 1 });
                    if (_deedPlan?.Alone == true || _deedPlan?.Unseen == true)
                        a.State.Lurks = t + talk.Seconds;
                    return "";
                case "look":
                    if (to == null || to.State.Person.Home != place.Id || OpenWrongs(t).Where(x => x.To == me && x.Act == "take" && x.Noticed > 0 && x.Known <= 0).OrderByDescending(x => x.Suspect == op.To).ThenByDescending(x => x.Id).FirstOrDefault() is not LifeWrong missed)
                        return Tongue.S("没有什么要找的");
                    a.State.Plans.RemoveAll(p => p.Kind == "search");
                    a.State.Plans.Add(new LifePlan { Kind = "search", Who = op.To, Place = place.Id, Wrong = missed.Id, After = t, Before = t + Hour, From = _deedPlan?.From ?? "" });
                    Searches(a, place, here, t);
                    return "";
                case "shut":
                    if (to == null || Shut(a, to) == null)
                        return Tongue.S("没有自己守着、能不让人进的地方");
                    Bars(a, to, OpenWrongs(t).FirstOrDefault(x => x.By == op.To && x.To == me && x.Known > 0), t);
                    return "";
                case "help":
                {
                    if (to == null || to == _player)
                        return Tongue.S("做不成");
                    double hours = talk.Seconds / Hour;
                    var w = Does("help", me, op.To, place.Id, t, _deedPlan?.Wrong ?? 0);
                    (w.Meant, w.Thought, w.Mind) = (talk.About, _deedPlan?.From ?? "", _deedPlan?.Think ?? "");
                    if (SiteAt(place.Id)?.Owner == op.To)
                        Builds(a, hours, t);
                    to.State.Tired = Math.Max(0, to.State.Tired - .04 * hours);
                    to.State.Mood = Math.Min(1, to.State.Mood + .15);
                    Nudge(to, me, Math.Min(.25, .06 + .05 * hours), Tongue.S("帮我干过活"));
                    return "";
                }
                default:
                    return "no such operation";
            }
        }

        // The same in a talk of the minds' (LifeTalkAct tell).
        void Tells(LifeTalk talk, Resident a, Resident b, LifeTalkAct act, double t)
        {
            if (SomeoneCalled((act.Of ?? "").Trim()) is string of && of.Length > 0 && of != PersonOf(b) && !string.IsNullOrWhiteSpace(act.Text))
            {
                string about = talk.About;
                Speaks(a, b, new LifeOp { Op = "say", To = PersonOf(b), Of = of, What = act.What, Text = act.Text, True = act.True }, talk, new List<Resident>(), t);
                talk.About = about;
            }
        }

        /// <summary>
        /// Said, to one, or to whoever is there (`to` null): what it does is by what it says and whether it is so, as the ledger has it, not as
        /// the one who says it has it. That a loss of theirs is that one's doing: if it is, they know now; if not, they go and look there. Else it
        /// goes round as what is said of somebody.
        /// </summary>
        string Speaks(Resident a, Resident to, LifeOp op, LifeTalk talk, List<Resident> here, double t)
        {
            string me = PersonOf(a), of = op.Of ?? "", what = (op.What ?? "").Trim(), text = (op.Text ?? "").Trim();
            var hearers = to != null ? new List<Resident> { to } : here;
            if (hearers.Count == 0)
                return Tongue.S("这儿没人在听");
            if (talk.About.IndexOf(text, StringComparison.Ordinal) < 0)
                talk.About += Tongue.F($"：「{text}」");
            LifeNews told = null;
            foreach (var h in hearers)
            {
                // (In a talk they have had their say to it.)
                if (h != _player && talk.Kind == "deed")
                    React(PersonOf(h), Tongue.F($"{Name(me)}对你说：“{text}”"), me, talk.Place, t);
                if (of.Length == 0 || of == PersonOf(h) || h == _player)
                    continue;
                if (what == OfLoss)
                {
                    string them = PersonOf(h);
                    var w = OpenWrongs(t).Where(x => x.To == them && x.Known <= 0 && (x.Act == "take" || x.Act == "spoil" || x.Act == "burn")).OrderByDescending(x => x.By == of).ThenByDescending(x => x.By == me || x.Knowing.Contains(me)).ThenByDescending(x => x.Noticed > 0).FirstOrDefault();
                    if (w != null && w.By == of)
                    {
                        // So it is, whatever they thought of it.
                        Learns(h, w, me, t);
                        Nudge(h, me, .12, of == me ? Tongue.S("自己来认了错") : Tongue.S("跟我说了实话"), Mended);
                        continue;
                    }
                    if (w != null && of != me)
                    {
                        Acts(a, new LifeAct { Do = "say", Who = of, Of = "deed", True = false, Ear = them }, talk.Place, t, w.Id).Meant = talk.About;
                        PointsAt(h, w, of, me, t);
                        continue;
                    }
                }
                if (of == me || !_byId.TryGetValue(of, out var one) || one.Gone)
                    continue;
                // Whose kindness it was, by one who knows.
                if (what == OfGood && OpenGoods(t).FirstOrDefault(x => x.By == of && x.To == PersonOf(h) && x.Known <= 0 && x.Knowing.Contains(me)) is LifeWrong kind)
                {
                    Grateful(h, kind, me, t);
                    continue;
                }
                if (told == null)
                {
                    bool bad = what != OfGood && (what.Length > 0 || !op.True);
                    told = NewNews("rumour", me, of, "", t, 0, bad ? .8 : .5, bad, text);
                    told.Origin = me;
                    if (bad)
                    {
                        var w = Acts(a, new LifeAct { Do = "say", Who = of, Of = "name", True = op.True, Ear = to == null ? "*" : PersonOf(to) }, talk.Place, t);
                        w.Meant = talk.About;
                        told.Wrong = w.Id;
                    }
                    else if (what == OfGood)
                        Nudge(h, of, .05, null);
                    a.State.Heard.Add(new LifeHeard { News = told, Time = t, Blames = bad ? of : "" });
                }
                Hear(h, told, me, false, t, "");
            }
            return "";
        }
    }
}
