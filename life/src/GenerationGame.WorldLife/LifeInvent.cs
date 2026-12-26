using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// What someone's mind decided about their crafts (Docs/CraftAndInvention_Plan_20261222.md 7.1, 8.1): try to work something out (try:
    /// What, Why; From: which craft of theirs it comes from; Stuff: goods it would take; Heat; Of: goods it would be a better way of
    /// making), make one like someone else's (copy: Of), give it up (stop), go over to a craft for a living (take: Of) or give one up
    /// (drop), sell what they make or not (sell, unsell: Of), keep a craft to themselves or not (hide, show: Of), teach someone (teach: Of, Who).
    /// </summary>
    public sealed class LifeIdea
    {
        public string Do = "", What = "", Why = "", From = "", Of = "", Who = "";
        public List<string> Stuff = new List<string>();
        public double Heat;
        /// <summary>Of nature (LifeSeen): stuffs tried under which force, when (look); what is joined to do which work, where, from what drives it on, and what takes weight off it (join); what it is called.</summary>
        public string Force = "", When = "", Work = "", At = "", Drive = "", Called = "";
        public List<string> Parts = new List<string>(), Lift = new List<string>();

        public static readonly string[] Dos = { "try", "copy", "stop", "take", "drop", "sell", "unsell", "hide", "show", "teach", "look", "join", "guess", "write" };
    }

    /// <summary>An idea the world found them fit to try, waiting for the referee to say what it would be.</summary>
    public sealed class LifeIdeaAsk
    {
        public string Who = "", What = "", Why = "", From = "", Of = "";
        public List<string> Stuff = new List<string>();
        public double Heat, Time;
    }

    /// <summary>
    /// Something someone is working out, or making after another's: what would come of it (Goods null: a better way of making goods there
    /// are; or, copying, the craft there is), the days a good hand would take, the days and hours put in so far.
    /// </summary>
    public sealed class LifeTry
    {
        public string What = "", Why = "", From = "", Craft = "";
        public LifeGoods Goods;
        public LifeMake Make;
        public bool Copy;
        /// <summary>A machine being built (LifeSeen), and where it will stand; null: goods or a way of making them.</summary>
        public LifeMachineMade Machine;
        public string At = "";
        public double Days = 7, Began, Today;
        public int Tried;
        /// <summary>What kept them from it the last day ("" nothing).</summary>
        public string Lacks = "";
    }

    /// <summary>
    /// Working out something new (Docs/CraftAndInvention_Plan_20261222.md 7): the mind has the idea, the world looks whether they are fit
    /// to try it (a craft it comes from, the stuff, a fire hot enough), the referee says what it would be, the world holds that to one step
    /// past the best there is, has them try it day by day (hours, stuff, a seeded chance by their skill), and lays what comes of it over
    /// the town's tables. Nobody works anything out where no mind has ideas and no god puts them in.
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>How far past the best the town has one step goes (1.3: three tenths).</summary>
        public const double Step = 1.3;
        /// <summary>Hours a day someone puts into working something out, at most; and at least, for the day to count.</summary>
        const double TryHours = 2.5, TryLeast = 1;

        readonly List<LifeIdeaAsk> _ideas = new List<LifeIdeaAsk>();

        /// <summary>The ideas waiting for the referee, in the order they were had.</summary>
        public IReadOnlyList<LifeIdeaAsk> Ideas => _ideas;

        /// <summary>The first idea waiting for the referee, or null.</summary>
        public LifeIdeaAsk PendingIdea => _ideas.Count > 0 ? _ideas[0] : null;

        /// <summary>What someone is working out now, or null.</summary>
        public LifeTry TryOf(string id) => Find(id)?.State.Try;

        /// <summary>
        /// Does what a mind decided about its crafts; false, saying why in words for the mind, when the world does not have it so. A thing
        /// to be worked out goes to the referee (PendingIdea) when they are fit to try it.
        /// </summary>
        public bool TakeIdea(string who, LifeIdea idea, out string problem)
        {
            problem = "";
            if (!(Find(who) is Resident r) || idea == null)
                return false;
            var s = r.State;
            double t = Now;
            // The craft (or the goods, for what is sold) meant: by id, or by the goods it makes.
            string Meant(string of) => _town.Makes.Any(m => m.Id == of) ? of : MakesOf(s.Person).FirstOrDefault(m => m.Makes == of)?.Id ?? _town.Makes.FirstOrDefault(m => m.Makes == of)?.Id ?? of;
            switch (idea.Do)
            {
                case "try":
                    return Fit(r, idea, t, out problem);
                case "look":
                case "join":
                case "guess":
                case "write":
                    return TakeNature(r, idea, t, out problem);
                case "copy":
                {
                    var g = Goods(idea.Of);
                    var row = g == null ? null : _town.Makes.FirstOrDefault(m => m.Makes == g.Id && m.OfTheWorld) ?? _town.Makes.FirstOrDefault(m => m.Makes == g.Id);
                    if (row == null)
                        problem = Tongue.S("没有这样东西可照着做");
                    else if (Skill(r, row.Id) >= .2)
                        problem = Tongue.F($"你已经会做{g.Name}了");
                    else if (s.Try != null)
                        problem = Tongue.F($"手上还在琢磨{s.Try.What}，得先放下");
                    if (problem.Length > 0)
                        return false;
                    // One to take apart: theirs, or bought now from whoever sells it.
                    if (!ToolOf(r, g.Id) && Have(s.Stock, g.Id) < 1)
                    {
                        var seller = _town.Trades.Where(x => x.Who != who && x.Sells.Contains(g.Id) && _byId.TryGetValue(x.Who, out var y) && !y.Gone && Have(y.State.Stock, g.Id) >= 1).Select(x => _byId[x.Who]).FirstOrDefault();
                        double price = seller == null ? 0 : PriceOf(seller.State.Person.Id, g.Id);
                        if (seller == null || price > s.Money)
                        {
                            problem = seller == null ? Tongue.F($"手上没有一件{g.Name}，镇上也买不着，没得照") : Tongue.F($"买一件{g.Name}来照着做要 {price.ToString("0.#")} 文，钱不够");
                            return false;
                        }
                        Add(seller.State.Stock, g.Id, -1);
                        seller.State.Money += price;
                        s.Money -= price;
                    }
                    else if (Have(s.Stock, g.Id) >= 1)
                        Add(s.Stock, g.Id, -1);
                    string from = Crafts(who).Select(c => c.Craft).First();
                    s.Try = new LifeTry { What = Tongue.F($"照着做{g.Name}"), Why = idea.Why, From = from, Craft = row.Id, Make = row, Copy = true, Days = Math.Max(2, 4 * row.Hard), Began = t };
                    CraftNote(t, Tongue.F($"{Name(who)}拆了一件{g.Name}，想照着做一个"));
                    return true;
                }
                case "stop":
                    if (s.Try == null)
                    {
                        problem = Tongue.S("没有在琢磨什么");
                        return false;
                    }
                    GiveUp(r, t, Tongue.S("不琢磨了"));
                    return true;
                case "take":
                case "drop":
                {
                    string craft = Meant(idea.Of);
                    if (Craft(craft) == null || Skill(r, craft) < .2)
                    {
                        problem = Tongue.F($"还不会{(Craft(craft) != null ? CraftName(craft) : Tongue.S("这个"))}");
                        return false;
                    }
                    if (idea.Do == "take")
                    {
                        TakeUp(r, craft);
                        s.Living = true;
                        if (!s.Offers.Contains(Craft(craft).Makes) && TradeOf(who)?.Sells.Contains(Craft(craft).Makes) != true)
                            Offer(r, Craft(craft).Makes, true);
                        TradeChanged();
                        string text = Tongue.F($"{Name(who)}往后靠{CraftName(craft)}过活了。");
                        CraftNote(t, Tongue.Bare(text));
                        Spread("craft", who, text, "", t, .4);
                        return true;
                    }
                    s.Takes.Remove(craft);
                    if (_town.Makes.Any(m => m.Id == craft && RowOf(m, s.Person)) && !s.Dropped.Contains(craft))
                        s.Dropped.Add(craft);
                    TradeChanged();
                    if (MakesOf(s.Person).Count == 0)
                        s.Living = false;
                    CraftNote(t, Tongue.F($"{Name(who)}不再{CraftName(craft)}了"));
                    return true;
                }
                case "sell":
                case "unsell":
                {
                    string goods = Goods(idea.Of) != null ? idea.Of : Craft(idea.Of)?.Makes ?? "";
                    if (Goods(goods) == null || !CanDo(r, goods))
                    {
                        problem = Tongue.S("不是自己做得出来的东西");
                        return false;
                    }
                    Offer(r, goods, idea.Do == "sell");
                    return true;
                }
                case "hide":
                case "show":
                {
                    string craft = Meant(idea.Of);
                    if (Skill(r, craft) < .2)
                    {
                        problem = Tongue.S("自己还不会，谈不上外不外传");
                        return false;
                    }
                    KnowOf(r, craft, t).Hidden = idea.Do == "hide";
                    CraftNote(t, Name(who) + (idea.Do == "hide" ? Tongue.F($"打定主意，{CraftName(craft)}不外传") : Tongue.F($"不再藏着{CraftName(craft)}的手艺了")));
                    return true;
                }
                case "teach":
                {
                    string craft = Meant(idea.Of);
                    if (Skill(r, craft) < .4 || !(Find(idea.Who) is Resident pupil) || pupil == r)
                    {
                        problem = Skill(r, craft) < .4 ? Tongue.S("自己还没熟到能教人") : Tongue.S("没有这个人");
                        return false;
                    }
                    string both = idea.Who + "|" + craft;
                    if (!s.Teaches.Contains(both))
                    {
                        s.Teaches.Add(both);
                        CraftNote(t, Tongue.F($"{Name(who)}答应晚上教{Name(idea.Who)}{CraftName(craft)}"));
                        Nudge(pupil, who, .1, Tongue.S("肯教我手艺"));
                    }
                    return true;
                }
            }
            problem = Tongue.S("没有这一种");
            return false;
        }

        // Whether they are fit to try it (7.2): the craft it comes from, the stuff, the fire. Fit: it goes to the referee.
        bool Fit(Resident r, LifeIdea idea, double t, out string problem)
        {
            string who = r.State.Person.Id;
            var ask = Fitting(r, idea, t, out problem);
            if (ask != null)
            {
                _ideas.Add(ask);
                return true;
            }
            // (Wanted, and not to be had here now: that is remembered; said unclearly, or with their hands full, it is nothing.)
            if (r.State.Try == null && !string.IsNullOrWhiteSpace(idea.What) && !_ideas.Any(x => x.Who == who))
            {
                Remember(r, "idea.short", "", "", -.1, t);
                CraftNote(t, Tongue.F($"{Name(who)}想{Phrase(idea.What)}，眼下试不了：{problem}"));
            }
            return false;
        }

        // Their idea as the referee is to be asked about it; null, saying why, when they are not fit to try it.
        LifeIdeaAsk Fitting(Resident r, LifeIdea idea, double t, out string problem)
        {
            var s = r.State;
            string who = s.Person.Id;
            problem = "";
            if (string.IsNullOrWhiteSpace(idea.What))
                problem = Tongue.S("没说清楚要琢磨什么");
            else if (s.Try != null)
                problem = Tongue.F($"手上还在琢磨{s.Try.What}，得先放下");
            else if (_ideas.Any(x => x.Who == who))
                problem = Tongue.S("已经有一个念头了");
            if (problem.Length > 0)
                return null;
            var mine = Crafts(who);
            string from = mine.Any(c => c.Craft == idea.From) ? idea.From : mine.FirstOrDefault(c => Craft(c.Craft)?.Makes == idea.From).Craft ?? mine.First().Craft;
            double skill = Skill(r, from);
            if (skill < .4)
                problem = Tongue.F($"{CraftName(from)}才学了 {Math.Round(skill * 10).ToString("0")} 成，还没到自己能琢磨的时候{(r == _player ? Tongue.S("：先拜个师傅，或者在旁边看人做，学一门") : "")}");
            var stuff = idea.Stuff.Where(g => Goods(g) != null).Distinct().ToList();
            foreach (string g in stuff)
            {
                if (problem.Length > 0)
                    break;
                if (Have(s.Stock, g) >= 1)
                    continue;
                double price = PriceToGet(r, g);
                if (double.IsInfinity(price))
                    problem = Tongue.F($"镇上眼下没处弄到{Goods(g).Name}");
                else if (price > s.Money)
                    problem = Tongue.F($"{Goods(g).Name}买不起（一份 {price.ToString("0.#")} 文）");
            }
            if (problem.Length == 0 && idea.Heat > HottestFire + 1)
                problem = Tongue.F($"要 {idea.Heat.ToString("0")} 度的火，镇上最热的炉子只烧得到 {HottestFire.ToString("0")} 度");
            if (problem.Length > 0)
                return null;
            return new LifeIdeaAsk { Who = who, What = Phrase(idea.What), Why = idea.Why ?? "", From = from, Of = Goods(idea.Of) != null ? idea.Of : Craft(idea.Of ?? "")?.Makes ?? "", Stuff = stuff, Heat = idea.Heat, Time = t };
        }

        static string Phrase(string what)
        {
            what = what.Trim().TrimEnd('。', '！', '，', '.');
            return Tongue.Cut(what, 80);
        }

        // What one of these costs to get now (infinity: not to be had): from a seller here, or a price the ship asks.
        double PriceToGet(Resident r, string goods)
        {
            double best = double.PositiveInfinity;
            foreach (var x in _town.Trades)
                if (x.Who != r.State.Person.Id && _byId.TryGetValue(x.Who, out var seller) && !seller.Gone && Have(seller.State.Stock, goods) >= 1 && (x.Sells.Contains(goods) || MakesOf(seller.State.Person).Any(m => m.Uses.ContainsKey(goods))))
                    best = Math.Min(best, PriceOf(x.Who, goods));
            foreach (var x in _people)
                if (x != r && !x.Gone && double.IsInfinity(best) && Have(x.State.Stock, goods) >= 1 && CanDo(x, goods))
                    best = Goods(goods).Price;
            if (_town.Ship != null && _town.Ship.Sells.TryGetValue(goods, out double ship))
                best = Math.Min(best, ship);
            return best;
        }

        // Some of a material got for a day's trying: out of their own, else bought (of a seller here; else it came off the ship): whether they have it.
        bool Get(Resident r, string goods, double n)
        {
            double mine = Math.Min(n, HaveFor(r.State.Stock, goods));
            double need = n - mine;
            if (need > 1e-9)
            {
                double price = PriceToGet(r, goods);
                if (double.IsInfinity(price) || price * need > r.State.Money)
                    return false;
                var seller = _people.FirstOrDefault(x => x != r && !x.Gone && Have(x.State.Stock, goods) >= need && (TradeOf(x.State.Person.Id)?.Sells.Contains(goods) == true || CanDo(x, goods) || MakesOf(x.State.Person).Any(m => m.Uses.ContainsKey(goods))));
                if (seller != null)
                {
                    Add(seller.State.Stock, goods, -need);
                    seller.State.Money += price * need;
                }
                r.State.Money -= price * need;
            }
            if (mine > 0)
                TakeFor(r.State.Stock, goods, mine);
            return true;
        }

        // ── the referee's word ──

        /// <summary>
        /// The referee's word on the first idea waiting: what it would be in this world (or that it cannot be, and why). Its numbers are
        /// held to a step past the best the town has; they begin to try it.
        /// </summary>
        public LifeTry FinishIdea(LifeRecipeSaid said)
        {
            if (_ideas.Count == 0)
                throw new InvalidOperationException("no idea is waiting");
            var ask = _ideas[0];
            _ideas.RemoveAt(0);
            if (!(Find(ask.Who) is Resident r))
                return null;
            double t = Now;
            string why = said == null ? Tongue.S("说不清是个什么东西") : !said.Can ? said.Why.Length > 0 ? said.Why : Tongue.S("这儿做不成") : "";
            LifeTry made = null;
            if (why.Length == 0 && said.Join != null && Natural)
            {
                said.Join.What = ask.What;
                said.Join.Why = ask.Why;
                if (r.State.Try == null && Join(r, said.Join, t, out why))
                {
                    LastIdea = (ask.Who, "");
                    return r.State.Try;
                }
                why = why.Length > 0 ? why : Tongue.S("手上还有没琢磨完的");
            }
            else if (why.Length == 0)
                made = Recipe(r, said, ask, t, true, out why);
            if (made == null)
            {
                Remember(r, "idea.no", "", "", -.1, t);
                CraftNote(t, Tongue.F($"{Name(ask.Who)}想{ask.What}，琢磨来琢磨去做不成：{why}"));
                LastIdea = (ask.Who, why);
                return null;
            }
            LastIdea = (ask.Who, "");
            r.State.Try = made;
            CraftNote(t, Tongue.F($"{Name(ask.Who)}开始琢磨{made.What}{(ask.Why.Length > 0 ? Tongue.F($"（{Tongue.Bare(ask.Why)}）") : "")}"));
            return made;
        }

        /// <summary>The last idea the referee spoke on: whose, and why it cannot be ("" it can), for their mind to be told.</summary>
        [LifeNotSaved] public (string Who, string Why) LastIdea = ("", "");

        // The best the town has of one use.
        double BestOf(Func<LifeUses, double> of, double least) => Useful().Select(g => of(g.Does)).Concat(new[] { least }).Max();

        /// <summary>
        /// What was said of a new thing or a better way, as this world can have it: what names nothing here is left out, and (when held:
        /// all but the god's) each number is brought back to a step past the best the town has. Null, saying why: nothing of it is left.
        /// </summary>
        LifeTry Recipe(Resident r, LifeRecipeSaid said, LifeIdeaAsk ask, double t, bool held, out string why)
        {
            why = "";
            var notes = said.Notes;
            double Hold(string what, double v, double most)
            {
                if (!held || v <= most + 1e-9)
                    return v;
                notes.Add($"{what} {v:0.##} held to {most:0.##}");
                return most;
            }
            string id = Goods(said.Better) != null ? said.Better : Craft(said.Better)?.Makes ?? "";
            bool better = id.Length > 0;
            var uses = new SortedDictionary<string, double>(StringComparer.Ordinal);
            foreach (var kv in said.Uses)
                if (Goods(kv.Key) != null && kv.Key != id)
                    uses[kv.Key] = kv.Value;
                else
                    notes.Add("no goods \"" + kv.Key + "\"");
            var needs = said.Needs.Where(n => Goods(n) != null || _town.Things.Any(x => x.Id == n || x.Kind == n)).Distinct().ToList();
            string at = _town.Place(said.At) != null || _town.Places.Any(p => p.Kind == said.At) ? said.At : "";
            double heat = held ? Hold("heat", said.Heat, HottestFire) : said.Heat;
            string by = r?.State.Person.Id ?? "";
            string from = ask?.From ?? said.From;
            if (better)
            {
                // The way of making it is measured against: theirs, else the best there is.
                var old = (r != null ? MakesOf(r.State.Person).FirstOrDefault(m => m.Makes == id) : null) ?? _town.Makes.Where(m => m.Makes == id).OrderByDescending(m => m.PerHour).FirstOrDefault();
                if (old == null)
                {
                    why = Tongue.F($"没人会做{Goods(id).Name}，谈不上改良");
                    return null;
                }
                double hour = said.PerHour > 0 ? Hold("per_hour", said.PerHour, old.PerHour * Step) : old.PerHour;
                // Less of what it takes, by no more than a step; what the old way takes and the new one does not say, as before.
                foreach (var kv in old.Uses)
                    if (!uses.ContainsKey(kv.Key))
                    {
                        if (held && !uses.Keys.Any(g => Goods(g)?.Does?.Stuff.ContainsKey(kv.Key) == true))
                            uses[kv.Key] = kv.Value;
                    }
                    else if (held)
                        uses[kv.Key] = Math.Max(uses[kv.Key], kv.Value / Step);
                double fire = held && old.Heat > 0 ? Math.Max(heat, old.Heat / Step) : heat;
                bool gains = hour > old.PerHour * 1.01 || old.Uses.Any(u => uses.TryGetValue(u.Key, out double v) && v < u.Value * .99) || fire < old.Heat - 1;
                if (!gains)
                {
                    why = Tongue.S("和现在的做法比，没有哪样更好");
                    return null;
                }
                string craft = NewCraft(old.Id);
                return new LifeTry
                {
                    What = said.Name.Length > 0 ? said.Name : ask?.What ?? Tongue.S("一种更好的做法"), Why = ask?.Why ?? "", From = from, Craft = craft, Began = t, Days = held ? Math.Max(3, Math.Min(40, said.Days)) : said.Days,
                    Make = new LifeMake
                    {
                        Id = craft, Name = said.Name, Makes = id, PerHour = Math.Round(hour, 3), Uses = uses, Needs = needs.Count > 0 ? needs : old.Needs.ToList(), Heat = fire, At = at.Length > 0 ? at : old.At, Hard = said.Hard,
                        Rain = old.Rain, OfTheWorld = true, By = by, Since = t,
                    },
                };
            }

            // Something new: what it does, each use held to a step past the best of it here.
            var does = said.Does;
            does.Food = Hold("food", does.Food, BestOf(u => u.Food, 1) * Step);
            does.Burns = Hold("burns", does.Burns, BestOf(u => u.Burns, 1) * Step);
            does.Hot = Hold("hot", does.Hot, Math.Max(700, HottestFire) * (Math.Max(700, HottestFire) >= 1000 ? 1.15 : Step));
            does.Warm = Hold("warm", does.Warm, Math.Min(.8, BestOf(u => u.Warm, .23) * Step));
            does.Light = Hold("light", does.Light, Math.Min(5, BestOf(u => u.Light, 1.5) * Step));
            does.Heals = Hold("heals", does.Heals, Math.Min(.8, BestOf(u => u.Heals, .23) * Step));
            does.Standing = Hold("standing", does.Standing, Math.Min(1, BestOf(u => u.Standing, .3) * Step));
            void Each(string what, SortedDictionary<string, double> map, Func<string, bool> known, Func<LifeUses, SortedDictionary<string, double>> of)
            {
                foreach (string k in map.Keys.ToList())
                    if (!known(k) || map[k] <= (what == "stuff" ? .05 : 1.005))
                    {
                        notes.Add(what + " \"" + k + "\" is nothing here");
                        map.Remove(k);
                    }
                    else
                        map[k] = Hold(what + "." + k, map[k], BestOf(u => of(u).TryGetValue(k, out double v) ? v : 0, 1) * Step);
            }
            Each("faster", does.Faster, k => Goods(k) != null && _town.Makes.Any(m => m.Makes == k) || Craft(k) != null, u => u.Faster);
            Each("keeps", does.Keeps, k => Goods(k)?.Keeps > 0, u => u.Keeps);
            Each("stuff", does.Stuff, k => Goods(k) != null, u => u.Stuff);
            if (does.Builds.Length > 0)
                does.BuildsFaster = Math.Max(1, Hold("builds.faster", does.BuildsFaster, BestOf(u => u.Builds.Length > 0 ? u.BuildsFaster : 0, 1) * Step));
            if (does.Carries.Length > 0)
            {
                var like = VehicleKind(does.Carries);
                if (like == null || held && !_vehicles.Any(v => v.Thing.Kind == like.Id) && like.By != "rider")
                {
                    // Not a kind the town has any of: one pushed by hand.
                    notes.Add("carries like \"" + does.Carries + "\": none here to go by; a handcart");
                    does.Carries = "handcart";
                }
                does.Holds = Math.Max(1, Hold("carries.holds", does.Holds, Step));
                does.Speed = Math.Max(1, Hold("carries.speed", does.Speed, Step));
            }
            does.Lasts = Math.Min(does.Lasts, 2000);
            if (!does.Any)
            {
                why = Tongue.S("做出来也没什么用处");
                return null;
            }
            // How many an hour: of what is eaten, no more meals an hour than a step past the best; of anything else, what one hand can.
            double meals = _town.Makes.Select(m => m.PerHour * (Goods(m.Makes)?.Meals ?? 0)).DefaultIfEmpty(1).Max();
            double an = said.PerHour > 0 ? said.PerHour : .2;
            if (held)
                an = Math.Max(.01, does.Food > 0 ? Hold("per_hour", an, Math.Max(1, meals) * Step / does.Food) : Hold("per_hour", an, 6));
            // The price: what goes into it (the stuff, a hand's hour), from about cost to twice that.
            double cost = uses.Sum(u => u.Value * Goods(u.Key).Price) + 1.5 / an;
            double price = said.Price > 0 ? said.Price : cost * 1.3;
            if (held)
                price = Math.Max(cost * .9, Math.Min(cost * 2.2, price));
            double keeps = does.Food > 0 && said.Keeps > 0 ? Hold("keeps_days", said.Keeps, _town.Goods.Where(g => g.Food).Select(g => g.Keeps).DefaultIfEmpty(3).Max() * Step) : 0;
            string name = said.Name.Length > 0 ? said.Name : ask?.What ?? Tongue.S("新东西");
            string goods = NewGoods(said.Like);
            return new LifeTry
            {
                What = name, Why = ask?.Why ?? "", From = from, Craft = goods, Began = t, Days = held ? Math.Max(3, Math.Min(40, said.Days)) : said.Days,
                Goods = new LifeGoods
                {
                    Id = goods, Name = name, Price = Math.Max(.1, Math.Round(price * 10) / 10), Food = does.Food > 0, Does = does, Like = said.Like, Looks = said.Looks, Made = said.Made, Keeps = keeps,
                    Wet = said.Wet == "ruins" ? "ruins" : "", OfTheWorld = true, By = by, Since = t,
                },
                Make = new LifeMake { Id = goods, Name = Tongue.F($"做{name}"), Makes = goods, PerHour = Math.Round(an, 3), Uses = uses, Needs = needs, Heat = heat, At = at, Hard = said.Hard, OfTheWorld = true, By = by, Since = t },
            };
        }

        // An id for a new way of making something: bread.2, bread.3.
        string NewCraft(string old)
        {
            int dot = old.LastIndexOf('.');
            string stem = dot > 0 && int.TryParse(old.Substring(dot + 1), out _) ? old.Substring(0, dot) : old;
            for (int n = 2; ; ++n)
                if (Craft(stem + "." + n) == null && _people.All(x => x.State.Try?.Craft != stem + "." + n))
                    return stem + "." + n;
        }

        // An id for something new: what it is like, when that is a plain word not taken; else new1, new2.
        string NewGoods(string like)
        {
            bool Taken(string id) => Goods(id) != null || VehicleKind(id) != null || Craft(id) != null || _people.Any(x => x.State.Try?.Craft == id);
            string stem = new string((like ?? "").ToLowerInvariant().Where(c => c >= 'a' && c <= 'z' || c >= '0' && c <= '9').Take(20).ToArray());
            if (stem.Length < 2)
                stem = "new";
            for (int n = 1; ; ++n)
                if (!Taken(stem + n))
                    return stem + n;
        }

        // ── trying ──

        // Hours of an evening (or out of a day of their own) at what they are working out; else at the side line they took up (Choose).
        void Tinker(Resident r, double t, List<Choice> options, bool free, bool work, bool awake)
        {
            var s = r.State;
            bool side = s.Takes.Count > 0 && !LivesByIt(s.Person);
            if (s.Try == null && !side || !awake)
                return;
            double hour = HourOf(t);
            bool own = work && s.Employer.Length == 0 && s.Master.Length == 0 && hour >= 14 && s.Try != null && s.Try.Today < TryHours;
            // By daylight, or by a light.
            if (!free && !own || hour < 7 || hour >= 19.5 + LightOf(r))
                return;
            if (s.Try != null && s.Try.Today < TryHours)
            {
                var place = PlaceToMake(r, s.Try.Make, out string lacks) ?? (lacks.Length == 0 ? _town.Place(HomeOf(s.Person)) : null);
                s.Try.Lacks = place == null ? lacks : "";
                if (place != null)
                    options.Add(new Choice { Place = place, Doing = "tinker", Why = LifeWhy.Tinker, Until = t + 80 * Minute, Score = (free ? 1.15 : 1.05) + .2 * (s.Person.Trait("curious") - .5) - Far(s.To, place) });
                return;
            }
            if (!side || !free)
                return;
            foreach (var m in MakesOf(s.Person))
                if (s.Takes.Contains(m.Id) && Have(s.Stock, m.Makes) < Math.Max(2, Keep(r, m.Makes)) && PlaceToMake(r, m, out _) is LifePlace at)
                {
                    options.Add(new Choice { Place = at, Doing = "tinker", Why = LifeWhy.Tinker, Until = t + 80 * Minute, Score = .95 + .3 * (s.Person.Trait("diligent") - .5) - Far(s.To, at) });
                    return;
                }
        }

        // Hours their mind set aside for what they are working out: at it wherever it can be made, till the day's are done; with nothing to
        // work out (or nothing to do it with), at their work, or resting.
        void PlannedTinker(Resident r, double t, ref Choice habit)
        {
            var s = r.State;
            if (s.Try != null && s.Try.Today < TryHours)
            {
                var place = PlaceToMake(r, s.Try.Make, out string lacks) ?? (lacks.Length == 0 ? _town.Place(HomeOf(s.Person)) : null);
                s.Try.Lacks = place == null ? lacks : "";
                if (place != null)
                {
                    habit.Until = Math.Min(habit.Until, t + 80 * Minute);
                    if (habit.Place != place)
                        (habit.Place, habit.Spot) = (place, null);
                    return;
                }
            }
            habit.Doing = habit.Place?.Id == s.Person.Work ? "work" : "rest";
        }

        // Hours spent so (UpdateNeeds): put into what they are working out, till the day's are done; else what they make on the side.
        void Tinkered(Resident r, double hours, double t)
        {
            var s = r.State;
            if (s.Try != null)
            {
                double put = Math.Min(hours, Math.Max(0, TryHours - s.Try.Today));
                s.Try.Today += put;
                hours -= put;
            }
            if (hours <= 0 || LivesByIt(s.Person))
                return;
            var place = _town.Place(s.Place);
            // (What they are shortest of first.)
            foreach (var m in MakesOf(s.Person).Where(m => s.Takes.Contains(m.Id)).OrderBy(m => Have(s.Stock, m.Makes) / Math.Max(2, Keep(r, m.Makes))))
                if (Lacks(r, m, place).Length == 0 && Have(s.Stock, m.Makes) < 1.5 * Math.Max(2, Keep(r, m.Makes)))
                {
                    foreach (var use in m.Uses)
                        if (HaveFor(s.Stock, use.Key) < use.Value * m.PerHour * hours && Get(r, use.Key, Math.Ceiling(use.Value * m.PerHour * hours)))
                            Add(s.Stock, use.Key, Math.Ceiling(use.Value * m.PerHour * hours));
                    Produce(r, m, hours, s.Stock, t);
                    Learn(r, m.Id, hours, t);
                    return;
                }
        }

        /// <summary>The day's trying is over (CraftDay): with hours enough put in and the stuff for it, once a day it comes off or not, by the seed.</summary>
        void TriesDay(int day, double t)
        {
            // (Nobody's mind takes them in: not kept for ever.)
            if (LastTries.Count > 50)
                LastTries.RemoveRange(0, LastTries.Count - 50);
            for (int i = 0; i < _people.Count; ++i)
            {
                var r = _people[i];
                if (!r.Gone && r.State.Try != null)
                    TryDay(r, day, t);
            }
            if (_player.State.Try != null)
                TryDay(_player, day, t);
        }

        void TryDay(Resident r, int day, double t)
        {
            var s = r.State;
            var x = s.Try;
            double hours = x.Today;
            x.Today = 0;
            if (hours >= TryLeast)
            {
                // A day's stuff: what an hour's making of it would take, at least one lot, at most five.
                double lots = Math.Max(1, Math.Min(5, Math.Round(x.Make.PerHour)));
                string missing = x.Make.Uses.Where(u => HaveFor(s.Stock, u.Key) + 1e-9 < u.Value * lots && (double.IsInfinity(PriceToGet(r, u.Key)) || PriceToGet(r, u.Key) * u.Value * lots > s.Money)).Select(u => Goods(u.Key)?.Name ?? u.Key).FirstOrDefault() ?? "";
                if (missing.Length > 0)
                    x.Lacks = Tongue.F($"缺{missing}");
                else
                {
                    x.Lacks = "";
                    foreach (var u in x.Make.Uses)
                        Get(r, u.Key, u.Value * lots);
                    ++x.Tried;
                    double skill = Skill(r, x.From);
                    Learn(r, x.From, hours, t, 1, Math.Max(skill, 1));
                    double chance = Math.Min(.8, (.4 + .6 * skill) / (x.Days * Math.Max(.5, x.Make.Hard)));
                    if (Hash(r.Index, day, StringHash(x.Craft), 151) < chance)
                    {
                        if (x.Machine != null)
                        {
                            s.Try = null;
                            MachineDone(r, x, t);
                            return;
                        }
                        Succeed(r, t);
                        return;
                    }
                }
            }
            // Long at it with nothing to show, or long kept from it: let go.
            double most = 2.5 * x.Days * Math.Max(.5, x.Make.Hard) / (.4 + .6 * Skill(r, x.From));
            if (x.Tried > most || (t - x.Began) / Day > 2 * most + 20)
                GiveUp(r, t, x.Lacks.Length > 0 ? Tongue.F($"{x.Lacks}，拖了些日子，放下了") : Tongue.F($"试了 {x.Tried} 回没成，放下了"));
        }

        void GiveUp(Resident r, double t, string how)
        {
            var x = r.State.Try;
            r.State.Try = null;
            r.State.Mood = Math.Max(-1, r.State.Mood - .15);
            Remember(r, "try.gaveup", "", "", -.2, t);
            CraftNote(t, Tongue.F($"{Name(r.State.Person.Id)}琢磨{x.What}：{how}"));
            if (r == _player)
                PlayerCraftNote(Tongue.F($"琢磨{x.What}：{how}"), t);
            LastTries.Add((r.State.Person.Id, x.What, false, how));
        }

        /// <summary>What came of what people were working out since the minds last asked: whose, what, whether it came off, how it ended.</summary>
        public readonly List<(string Who, string What, bool Done, string How)> LastTries = new List<(string, string, bool, string)>();

        void Succeed(Resident r, double t)
        {
            var s = r.State;
            var x = s.Try;
            string who = s.Person.Id, name = Name(who);
            s.Try = null;
            bool first = !x.Copy;
            if (first)
                Enter(x, t);
            var row = Craft(x.Craft) ?? x.Make;
            var goods = Goods(row.Makes);
            // As well as the craft it comes from carries: a better way of what they do already, most of their skill; something new, four tenths.
            var know = KnowOf(r, row.Id, t);
            double was = x.Goods == null && !x.Copy ? _town.Makes.Where(m => m.Makes == row.Makes && m.Id != row.Id).Select(m => Skill(r, m.Id)).DefaultIfEmpty(0).Max() * .92 : 0;
            know.Skill = Math.Max(know.Skill, Math.Max(.4, was));
            know.Peak = Math.Max(know.Peak, know.Skill);
            TakeUp(r, row.Id);
            Add(s.Stock, row.Makes, 1);
            string days = x.Tried <= 1 ? Tongue.S("一试就成") : Tongue.F($"琢磨了 {Math.Max(1, Math.Round((t - x.Began) / Day)).ToString("0")} 天");
            string text = x.Copy ? Tongue.F($"{name}照着做，也做出{goods.Name}来了") : x.Goods != null ? Tongue.F($"{name}{days}，做出了{goods.Name}{(goods.Looks.Length > 0 ? Tongue.F($"：{Tongue.Bare(goods.Looks)}") : "")}") : Tongue.F($"{name}{days}，{x.What}：做{goods.Name}比原来强了");
            if (r == _player)
                PlayerCraftNote(text, t);
            CraftNote(t, text + (x.Goods != null ? Tongue.F($"（{goods.Does.Words(UseName)}）") : ""));
            if (x.Copy && _lost.Remove(row.Id))
                CraftNote(t, Tongue.F($"失传过的{CraftName(row.Id)}又有人会了"));
            SpreadCraft(who, Tongue.F($"{text}。"), goods.Id, x.Copy ? .35 : .7, t);
            s.Mood = Math.Min(1, s.Mood + .5);
            Remember(r, "try.done", "", "", .6, t);
            LastTries.Add((who, x.What, true, text));
            // Up for sale (their mind may take it off again).
            if ((x.Goods != null || x.Copy) && r != _player)
                Offer(r, goods.Id, true);
            Invented?.Invoke(goods, row);
        }

        /// <summary>Told when something came into this world's tables: the goods and the way of making it (the picture: what it looks like).</summary>
        public event Action<LifeGoods, LifeMake> Invented;

        /// <summary>What a use's goods or craft is called.</summary>
        public string UseName(string id) => Goods(id)?.Name ?? (Craft(id) != null ? CraftName(id) : id);

        void Enter(LifeTry x, double t)
        {
            x.Make.Since = t;
            if (x.Goods != null)
                x.Goods.Since = t;
            if (x.Goods != null)
                _madeGoods.Add(x.Goods);
            _madeMakes.Add(x.Make);
            LayMade();
        }

        void SpreadCraft(string who, string text, string goods, double weight, double t)
        {
            // (What the news is of is on it before anyone hears it: those of the same trade have something to say to it.)
            _newsOf = goods;
            Spread("invent", who, text, "", t, weight);
            _newsOf = "";
        }

        [LifeNotSaved] string _newsOf = "";

        // Heard that somebody makes what they live by a better way, or a thing that does its work: it touches their trade (Hear).
        void HearsOfCraft(Resident h, LifeNews n, double t, string from = "")
        {
            if (n.Goods.StartsWith("law:", StringComparison.Ordinal))
            {
                ToldOf(h, n, from, t);
                return;
            }
            if (n.A == h.State.Person.Id || !LivesByIt(h.State.Person))
                return;
            string goods = n.Goods;
            var g = Goods(goods);
            var mine = MakesOf(h.State.Person);
            bool same = mine.Any(m => m.Makes == goods), touches = g?.Does != null && mine.Any(m => g.Does.Stuff.ContainsKey(m.Makes) || g.Does.Food > 0 && Goods(m.Makes)?.Food == true);
            if (!same && !touches)
                return;
            h.State.Mood = Math.Max(-1, h.State.Mood - (same ? .25 : .1));
            React(h.State.Person.Id, Tongue.F($"你听说{n.Text}{(same ? Tongue.F($"你也是靠做{g?.Name}过活的。") : Tongue.S("这要抢你的生意。"))}"), n.A, h.State.Place, t);
        }

        // ── the god ──

        /// <summary>
        /// A way of making put into the world by the god (world.recipe): not held to a step. `who` knows it well and does it from now (""
        /// nobody yet: a row in the tables for whoever is taught it). Its craft's id, or null and why.
        /// </summary>
        public string PutRecipe(string who, LifeRecipeSaid said, double t, out string problem)
        {
            problem = "";
            var r = who.Length > 0 ? Find(who) : null;
            if (who.Length > 0 && r == null)
            {
                problem = "no one \"" + who + "\"";
                return null;
            }
            var x = Recipe(r, said, null, t, false, out problem);
            if (x == null)
                return null;
            Enter(x, t);
            if (r != null)
            {
                Teach(who, x.Craft, 1, t);
                if (x.Goods != null && r != _player)
                {
                    Add(r.State.Stock, x.Goods.Id, 1);
                    Offer(r, x.Goods.Id, true);
                }
                SpreadCraft(who, Tongue.F($"{Name(who)}会{(x.Goods != null ? Tongue.F($"做{x.Goods.Name}") : x.What)}了。"), x.Make.Makes, .6, t);
            }
            CraftNote(t, Tongue.F($"上帝放进来一种做法：{x.What}{(r != null ? Tongue.F($"，{Name(who)}会") : "")}"));
            Invented?.Invoke(x.Goods ?? Goods(x.Make.Makes), x.Make);
            return x.Craft;
        }

        // ── the troubles that ideas come of (7.1), for the minds ──

        /// <summary>
        /// What has gone against someone of late that a thing better made might mend, from what the world has counted: goods gone off or
        /// ruined, cold and illness, what they work with broken, short of stuff, nothing to work by after dark. Facts only.
        /// </summary>
        public List<string> TroublesOf(string id)
        {
            var list = new List<string>();
            if (!(Find(id) is Resident r))
                return list;
            var s = r.State;
            var p = s.Person;
            int day = DayOf(Now);
            string home = _town.Place(p.Home)?.Name ?? p.Home;
            // (Two days back and today: what a world read back from its state still has.)
            foreach (string kind in new[] { "off", "wet" })
            {
                var lost = new SortedDictionary<string, double>(StringComparer.Ordinal);
                for (int d = day - 2; d <= day; ++d)
                    if (_goodsDays.TryGetValue(d, out var g))
                        foreach (var kv in kind == "off" ? g.Spoiled : g.Ruined)
                        {
                            var parts = kv.Key.Split('|');
                            if (kind == "off" ? parts[0] == Name(id) || p.Home.Length > 0 && parts[0] == home : parts[0] == id)
                                lost[parts[1]] = (lost.TryGetValue(parts[1], out double n) ? n : 0) + kv.Value;
                        }
                foreach (var kv in lost.Where(kv => kv.Value >= 1))
                    list.Add(Tongue.F($"这几天{(kind == "off" ? Tongue.S("放坏了 ") : Tongue.S("淋雨废了 "))}{kv.Value.ToString("0")} 份{UseName(kv.Key)}"));
            }
            if (Sick(r, Now))
                list.Add(Tongue.S("病着"));
            else if (s.Cold > .5)
                list.Add(Tongue.S("屋里冷，冻得睡不好"));
            foreach (var x in _town.Things)
                if (x.Used(id) && _things.TryGetValue(x.Id, out var now))
                    list.Add(Tongue.F($"{x.Name}坏了，{(now.State == "mending" ? Tongue.S("还在修") : MenderOf(x) == null ? Tongue.S("镇上没人会修") : Tongue.S("还没修"))}"));
            foreach (var m in MakesOf(p))
            {
                string lacks = Lacks(r, m, _town.Place(p.Work));
                if (lacks.Length > 0)
                    list.Add(Tongue.F($"{CraftName(m.Id)}：{lacks}"));
                foreach (string use in m.Uses.Keys)
                    if (HaveFor(s.Stock, use) < m.Uses[use] * m.PerHour)
                        list.Add(Tongue.F($"{UseName(use)}快用完了，做不成{UseName(m.Makes)}"));
            }
            if (s.Try != null && s.Try.Lacks.Length > 0)
                list.Add(Tongue.F($"琢磨{s.Try.What}卡住了：{s.Try.Lacks}"));
            return list;
        }

        /// <summary>
        /// What someone could work something out with, in words for their mind (the night's question): their crafts and how well, what they
        /// are at, the stuff to be had, the fires, what of theirs is made elsewhere; null where the world trades in nothing.
        /// </summary>
        public string CraftWords(string id)
        {
            if (!Trading || !(Find(id) is Resident r))
                return null;
            var s = r.State;
            string Tenths(double v) => v >= .995 ? Tongue.S("熟手") : Tongue.F($"{Math.Max(1, Math.Round(v * 10)).ToString("0")} 成");
            var text = new System.Text.StringBuilder();
            text.Append(Tongue.F($"他会的手艺（id）：{string.Join(Tongue.S("；"), Crafts(id).Take(6).Select(c => Tongue.F($"{CraftName(c.Craft)}（{c.Craft}）{Tenths(c.Skill)}{(Hides(id, c.Craft) ? Tongue.S("，藏着不外传") : "")}")))}\n"));
            string own = OwnWords(id);
            if (own.Length > 0)
                text.Append(Tongue.F($"自己有的家什、衣物：{own}\n"));
            var troubles = TroublesOf(id);
            if (troubles.Count > 0)
                text.Append(Tongue.F($"他这阵子碰上的难处：{string.Join(Tongue.S("；"), troubles.Take(5))}\n"));
            double mine = new[] { p(s.Person.Work), p(HomeOf(s.Person)) }.Max();
            double p(string place) => place.Length > 0 ? HeatAt(_town.Place(place)) : 0;
            text.Append(Tongue.F($"他用得上的火最热 {mine.ToString("0")} 度，镇上最热的 {HottestFire.ToString("0")} 度\n"));
            if (s.Try != null)
                text.Append(Tongue.F($"他正琢磨着：{s.Try.What}，试了 {s.Try.Tried} 回，还没成{(s.Try.Lacks.Length > 0 ? Tongue.F($"，{s.Try.Lacks}") : "")}\n"));
            if (s.Offers.Count > 0)
                text.Append(Tongue.F($"他自己做了在卖的：{string.Join(Tongue.S("、"), s.Offers.Select(g => Tongue.F($"{UseName(g)}（{g}）手上 {Math.Floor(Have(s.Stock, g)).ToString("0")}")))}\n"));
            text.Append(NatureWordsOf(id));
            // New things here that others make and he does not.
            var others = _madeGoods.Where(g => !CanDo(r, g.Id) && KnowsOf(r, g, null)).ToList();
            if (others.Count > 0)
                text.Append(Tongue.F($"镇上新有的东西（别人会做，他不会）：{string.Join(Tongue.S("；"), others.Skip(Math.Max(0, others.Count - 5)).Select(g => Tongue.F($"{g.Name}（{g.Id}），{g.Does.Words(UseName)}")))}\n"));
            return text.ToString();
        }

        /// <summary>The town's tables in words, for the referee of an idea: goods (their id, name, price, what they do), ways of making, things worked with, fires.</summary>
        public string TablesWords()
        {
            var text = new System.Text.StringBuilder();
            string N(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            text.Append(Tongue.S("镇上有的货（id 名字，价）："));
            text.Append(string.Join(Tongue.S("；"), _town.Goods.Select(g => Tongue.F($"{g.Id} {g.Name}，{N(g.Price)} 文{(g.Food ? Tongue.S("，吃的") : "")}{(g.Fuel ? Tongue.S("，烧的") : "")}{(g.Keeps > 0 ? Tongue.F($"，放 {N(g.Keeps)} 天") : "")}{(g.Does != null && g.Does.Any ? Tongue.F($"，{g.Does.Words(UseName)}") : "")}")))).Append('\n');
            text.Append(Tongue.S("镇上的做法（id 名字：做什么、一小时几个、用料）："));
            text.Append(string.Join(Tongue.S("；"), _town.Makes.GroupBy(m => m.Id).Select(g => Craft(g.Key)).Select(m => Tongue.F($"{m.Id} {CraftName(m.Id)}：{UseName(m.Makes)}，一小时 {N(m.PerHour)}{(m.Uses.Count > 0 ? Tongue.F($"，每个用{string.Join(Tongue.S("、"), m.Uses.Select(u => Tongue.F($"{UseName(u.Key)}（{u.Key}）{N(u.Value)}")))}") : "")}{(m.Heat > 0 ? Tongue.F($"，要 {N(m.Heat)} 度的火") : "")}{(m.Needs.Count > 0 ? Tongue.F($"，要{string.Join(Tongue.S("、"), m.Needs.Select(UseName))}") : "")}")))).Append('\n');
            var things = _town.Things.Where(x => x.Machine == null || !x.OfTheWorld).Select(x => x.Kind).Distinct().ToList();
            if (things.Count > 0)
                text.Append(Tongue.F($"干活用的东西（种类）：{string.Join(Tongue.S("、"), things)}\n"));
            text.Append(Tongue.F($"各处的火最热几度：{string.Join(Tongue.S("、"), _town.Places.Where(x => x.Kind != "home" && HeatAt(x) > 0).Select(x => (x.Name.Length > 0 ? x.Name : x.Id) + " " + HeatAt(x).ToString("0")))}；有炉灶的人家 700\n"));
            var keeps = _town.Goods.Where(g => g.Keeps > 0).ToList();
            if (_vehicles.Count > 0)
                text.Append(Tongue.F($"镇上有的车船（种类）：{string.Join(Tongue.S("、"), _vehicles.Select(v => v.Thing.Kind).Distinct().Select(k => k + " " + (VehicleKind(k)?.Name ?? k)))}\n"));
            return text.ToString();
        }
    }
}
