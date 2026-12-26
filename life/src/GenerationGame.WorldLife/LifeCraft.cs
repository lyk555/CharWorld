using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// How well someone knows a craft (Docs/CraftAndInvention_Plan_20261222.md 4): 0 to 1 (a good hand by the town's lights), the best
    /// they ever were at it, the day they last did it, whether they keep it to themselves, whom they had it from.
    /// </summary>
    public sealed class LifeKnow
    {
        public double Skill, Peak;
        public int Day;
        public bool Hidden;
        public string From = "";
    }

    /// <summary>What the town's code says someone knows of a craft (life.knows{ who, make, skill }).</summary>
    public sealed class LifeSkillCode
    {
        public string Who = "", Make = "";
        public double Skill = 1;
    }

    /// <summary>
    /// Knowing and making (Docs/CraftAndInvention_Plan_20261222.md 4 to 6): what each person can do and how well, how it grows (by doing,
    /// by being taught, by watching) and goes (unused), what a way of making needs (things, a fire hot enough, a place), and what goods are
    /// good for beyond being eaten and burnt (LifeUses), each tied to what the world already works out. What the world adds to the town's
    /// tables itself (goods, ways of making, things, kinds of vehicles) is its own state, laid over the code's again whenever that is read.
    /// A town whose code says nothing of it, with nobody taught anything, is as it was.
    /// </summary>
    public sealed partial class LifeWorld
    {
        // ── the tables: the code's, with what this world added ──

        readonly List<LifeGoods> _madeGoods = new List<LifeGoods>();
        readonly List<LifeMake> _madeMakes = new List<LifeMake>();
        readonly List<LifeNamedThing> _madeThings = new List<LifeNamedThing>();
        /// <summary>Kinds of vehicles that came to be here (their row as JSON), by id.</summary>
        readonly SortedDictionary<string, string> _madeVehicles = new SortedDictionary<string, string>(StringComparer.Ordinal);
        /// <summary>Crafts nobody here can do any more: since when.</summary>
        readonly SortedDictionary<string, double> _lost = new SortedDictionary<string, double>(StringComparer.Ordinal);

        [LifeNotSaved] List<LifeGoods> _useful;
        [LifeNotSaved] bool _burnables;

        /// <summary>What this world has added to the town's goods and ways of making by itself.</summary>
        public IReadOnlyList<LifeGoods> MadeGoods => _madeGoods;
        public IReadOnlyList<LifeMake> MadeMakes => _madeMakes;

        /// <summary>Crafts nobody here can do any more, and since when (game seconds).</summary>
        public IReadOnlyDictionary<string, double> LostCrafts => _lost;

        /// <summary>
        /// Lays what this world added over the town's tables (new lists: the code's are shared), and what each has put up for sale over
        /// their trade. Done again after the code is read again, and in a world read back from its state.
        /// </summary>
        void LayMade()
        {
            if (_madeGoods.Count > 0)
                _town.Goods = _town.Goods.Where(g => !g.OfTheWorld).Concat(_madeGoods).ToList();
            if (_madeMakes.Count > 0)
                _town.Makes = _town.Makes.Where(m => !m.OfTheWorld).Concat(_madeMakes).ToList();
            if (_madeThings.Count > 0)
                _town.Things = _town.Things.Where(x => x.Of.Length == 0 && !_madeThings.Any(y => y.Id == x.Id)).Concat(_madeThings).ToList();
            LayPassed();
            if (_madeVehicles.Count > 0)
            {
                var said = new SortedDictionary<string, Newtonsoft.Json.Linq.JObject>(_town.VehiclesSaid, StringComparer.Ordinal);
                foreach (var kv in _madeVehicles)
                    said[kv.Key] = Newtonsoft.Json.Linq.JObject.Parse(kv.Value);
                _town.VehiclesSaid = said;
                _vehicleKinds = null;
            }
            foreach (var r in _people)
                if (r.State.Offers.Count > 0)
                    OnSale(r);
            TablesChanged();
        }

        void TablesChanged()
        {
            _goodsById = null;
            _fuelLooked = false;
            _useful = null;
            TradeChanged();
        }

        // What someone has put up for sale, in their trade (one of their own, when the code gives them none).
        void OnSale(Resident r)
        {
            string id = r.State.Person.Id;
            var trade = _town.Trades.FirstOrDefault(x => x.Who == id);
            if (trade == null)
                _town.Trades.Add(trade = new LifeTrade { Who = id, OfTheWorld = true });
            foreach (string g in r.State.Offers)
            {
                if (!trade.Sells.Contains(g))
                    trade.Sells.Add(g);
                if (!trade.Keep.ContainsKey(g))
                    trade.Keep[g] = OfferKeep(r, g);
                // (Whoever sells what others make buys it from them.)
                if (!CanDo(r, g) && !trade.Buys.Contains(g))
                    trade.Buys.Add(g);
                // What goes into what they make themselves: enough by them for two days of it (else nothing is laid in, and they make one and no more).
                if (CanDo(r, g))
                    foreach (var m in _town.Makes.Where(m => m.Makes == g && m.OfTheWorld))
                        foreach (var u in m.Uses)
                            trade.Keep[u.Key] = Math.Max(trade.Keep.TryGetValue(u.Key, out double had) ? had : 0, Math.Ceiling(u.Value * trade.Keep[g]));
            }
        }

        // Someone handed over goods of this world's own making to a keeper of a shop: from then on the shop sells them.
        void Handed(Resident to, string goods)
        {
            if (Goods(goods) is LifeGoods g && g.OfTheWorld && to != _player && _town.Trades.Any(x => x.Who == to.State.Person.Id && !x.OfTheWorld && !x.Sells.Contains(goods))
                && _town.Places.Any(p => !p.Gone && p.Keeper == to.State.Person.Id && (p.Kind == "shop" || p.Kind == "market")))
                Offer(to, goods, true);
        }

        // How many of something a maker likes to have by them: two days' work of it, at least two; whoever only sells it, a few.
        double OfferKeep(Resident r, string goods)
        {
            var g = Goods(goods) ?? _madeGoods.FirstOrDefault(x => x.Id == goods);
            double hour = _town.Makes.Where(m => m.Makes == goods).Select(m => m.PerHour).DefaultIfEmpty(.2).Max();
            double most = g != null && g.Meals > 0 ? 30 : g?.Does?.Carries.Length > 0 ? 1 : 12;
            double keep = Math.Max(g?.Does?.Carries.Length > 0 ? 1 : 2, Math.Min(most, Math.Round(hour * WorkingHours * 2)));
            return CanDo(r, goods) ? keep : Math.Max(1, Math.Round(keep * .5));
        }

        bool CanDo(Resident r, string goods) => _town.Makes.Any(m => m.Makes == goods && Skill(r, m.Id) >= .2);

        /// <summary>Puts something up for sale (they make it, or keep a shop), or takes it off.</summary>
        void Offer(Resident r, string goods, bool sell)
        {
            var offers = r.State.Offers;
            if (sell == offers.Contains(goods))
                return;
            if (sell)
            {
                offers.Add(goods);
                offers.Sort(StringComparer.Ordinal);
                OnSale(r);
            }
            else
            {
                offers.Remove(goods);
                var trade = _town.Trades.FirstOrDefault(x => x.Who == r.State.Person.Id);
                if (trade != null)
                {
                    trade.Sells.Remove(goods);
                    trade.Buys.Remove(goods);
                    trade.Keep.Remove(goods);
                    if (trade.OfTheWorld && trade.Sells.Count == 0)
                        _town.Trades.Remove(trade);
                }
            }
            TradeChanged();
        }

        // ── what someone knows ──

        /// <summary>The town's row of a craft: the way of making of this id (the best of them, when several people have their own row); null: not a way of making.</summary>
        public LifeMake Craft(string id)
        {
            LifeMake best = null;
            foreach (var m in _town.Makes)
                if (m.Id == id && (best == null || m.PerHour > best.PerHour))
                    best = m;
            return best;
        }

        /// <summary>What a craft is called: 做面包; 修船; 打鱼 when the code names it so.</summary>
        public string CraftName(string id)
        {
            var m = Craft(id);
            if (m != null)
                return m.Name.Length > 0 ? m.Name : Tongue.F($"做{(Goods(m.Makes)?.Name ?? m.Makes)}");
            if (id.StartsWith("mend.", StringComparison.Ordinal))
            {
                string kind = id.Substring(5);
                return Tongue.F($"修{(kind == "boat" ? Tongue.S("船", "mended") : kind == "tool" ? Tongue.S("家什") : kind == LifeNamedThing.MachineKind ? Tongue.S("机器") : VehicleKind(kind)?.Name ?? kind)}");
            }
            if (id.StartsWith("work.", StringComparison.Ordinal))
                return Tongue.F($"在{(_town.Places.FirstOrDefault(p => p.Kind == id.Substring(5))?.Name ?? id.Substring(5))}干活的手艺");
            if (id == HealCraft)
                return Tongue.S("看病");
            return id == HomeCraft ? Tongue.S("过日子的手艺（做饭、缝补、腌晒、修修补补）") : id;
        }

        public const string HomeCraft = "home";

        bool RowOf(LifeMake m, LifePerson p) => m.Who == p.Id || m.Who.Length == 0 && m.Kind.Length > 0 && m.Kind == p.Kind;

        /// <summary>How well someone knows a craft (0 to 1): as the world has it, else full when the town's code has them at it.</summary>
        public double Skill(string id, string craft) => Find(id) is Resident r ? Skill(r, craft) : 0;

        double Skill(Resident r, string craft)
        {
            if (r.State.Knows.TryGetValue(craft, out var know))
                return know.Skill;
            var p = r.State.Person;
            foreach (var m in _town.Makes)
                if (m.Id == craft && RowOf(m, p))
                    return 1;
            if (craft.StartsWith("mend.", StringComparison.Ordinal))
                return _town.Mends.Any(m => m.By == p.Id && "mend." + m.Kind == craft) ? 1 : 0;
            if (craft.StartsWith("work.", StringComparison.Ordinal))
                return p.Work.Length > 0 && _town.Place(p.Work)?.Kind == craft.Substring(5) ? .8 : 0;
            if (craft == HealCraft)
                return HealSkill(r);
            return craft == HomeCraft ? r == _player ? .3 : .6 : 0;
        }

        /// <summary>The crafts someone has something of, the best first: their makings, what they mend, the work they do, keeping a house.</summary>
        public List<(string Craft, double Skill)> Crafts(string id)
        {
            var list = new List<(string Craft, double Skill)>();
            if (!(Find(id) is Resident r))
                return list;
            var p = r.State.Person;
            var ids = _town.Makes.Where(m => RowOf(m, p)).Select(m => m.Id).Concat(r.State.Knows.Keys).Concat(_town.Mends.Where(m => m.By == p.Id).Select(m => "mend." + m.Kind)).ToList();
            if (ids.Count == 0 && p.Work.Length > 0 && _town.Place(p.Work) is LifePlace work && work.Kind.Length > 0)
                ids.Add("work." + work.Kind);
            ids.Add(HomeCraft);
            foreach (string craft in ids.Distinct())
            {
                double s = Skill(r, craft);
                if (s >= .05)
                    list.Add((craft, s));
            }
            return list.OrderByDescending(x => x.Skill).ThenBy(x => x.Craft, StringComparer.Ordinal).ToList();
        }

        /// <summary>Whether someone keeps a craft to themselves.</summary>
        public bool Hides(string id, string craft) => Find(id) is Resident r && r.State.Knows.TryGetValue(craft, out var know) && know.Hidden;

        /// <summary>Who makes these goods best of those living here ("" nobody any more).</summary>
        public string MakerOf(string goods) => _town.Makes.Where(m => m.Makes == goods).SelectMany(m => Knowers(m.Id)).Where(k => k.Who != PlayerId).OrderByDescending(k => k.Skill).Select(k => k.Who).FirstOrDefault() ?? "";

        /// <summary>Who can do a craft (at least a fifth of it), the best first.</summary>
        public List<(string Who, double Skill)> Knowers(string craft) =>
            _people.Where(r => !r.Gone).Select(r => (r.State.Person.Id, Skill(r, craft))).Where(x => x.Item2 >= .2).OrderByDescending(x => x.Item2).ThenBy(x => x.Item1, StringComparer.Ordinal).ToList();

        LifeKnow KnowOf(Resident r, string craft, double t)
        {
            if (!r.State.Knows.TryGetValue(craft, out var know))
            {
                double s = Skill(r, craft);
                r.State.Knows[craft] = know = new LifeKnow { Skill = s, Peak = s, Day = DayOf(t) };
            }
            return know;
        }

        /// <summary>Hours of a hand's work it takes to learn a craft of ordinary difficulty by doing it (to about two thirds of a good hand).</summary>
        public const double LearnHours = 800;
        /// <summary>How well an apprentice must know the craft before the master can say he is done.</summary>
        public const double GraduatesAt = .7;
        /// <summary>Watching alone teaches no further than this.</summary>
        const double WatchedMost = .5;

        // Hours at a craft: the better, the slower it grows. `times`: how much faster than by oneself; `most`: no further than this.
        void Learn(Resident r, string craft, double hours, double t, double times = 1, double most = 1, string from = "")
        {
            if (hours <= 0)
                return;
            var know = KnowOf(r, craft, t);
            know.Day = DayOf(t);
            if (know.Skill < most)
            {
                double hard = Math.Max(.25, Craft(craft)?.Hard ?? 1);
                know.Skill = Math.Min(most, 1 - (1 - know.Skill) * Math.Exp(-hours * times / (LearnHours * hard)));
                if (know.Skill > .995)
                    know.Skill = 1;
                if (from.Length > 0 && know.From.Length == 0)
                    know.From = from;
            }
            know.Peak = Math.Max(know.Peak, know.Skill);
            if (_lost.Count > 0 && know.Skill >= .2 && _lost.Remove(craft))
                CraftNote(t, Tongue.F($"{Name(r.State.Person.Id)}又会{CraftName(craft)}了，这手艺在镇上失传过"));
        }

        /// <summary>Someone knows a craft this well from now (the god teaches, a newcomer brings it) and does it.</summary>
        public string Teach(string who, string craft, double skill, double t)
        {
            if (!(Find(who) is Resident r))
                return "no one \"" + who + "\"";
            var row = Craft(craft) ?? _town.Makes.FirstOrDefault(m => m.Makes == craft);
            if (row == null && !craft.StartsWith("mend.", StringComparison.Ordinal))
                return "no way of making \"" + craft + "\"; there are " + string.Join(", ", _town.Makes.Select(m => m.Id).Distinct());
            craft = row?.Id ?? craft;
            var know = KnowOf(r, craft, t);
            know.Skill = Math.Max(0, Math.Min(1, skill));
            know.Peak = Math.Max(know.Peak, know.Skill);
            know.Day = DayOf(t);
            if (know.Skill >= .2)
                _lost.Remove(craft);
            if (row != null && know.Skill >= .2)
                TakeUp(r, craft);
            TradeChanged();
            return "";
        }

        // They do this craft from now (a side line, till they live by it).
        void TakeUp(Resident r, string craft)
        {
            r.State.Dropped.Remove(craft);
            var p = r.State.Person;
            if (!_town.Makes.Any(m => m.Id == craft && RowOf(m, p)))
            {
                r.State.Takes.Remove(craft);
                r.State.Takes.Add(craft);
            }
            TradeChanged();
        }

        // ── the rows someone makes by ──

        // Theirs by the code but those they gave up; those they took up themselves, each in place of an older way of making the same.
        List<LifeMake> RowsFor(LifePerson p)
        {
            var rows = _town.Makes.Where(m => RowOf(m, p)).ToList();
            var s = Find(p.Id)?.State;
            if (s == null || s.Takes.Count == 0 && s.Dropped.Count == 0)
                return rows;
            rows.RemoveAll(m => s.Dropped.Contains(m.Id));
            foreach (string craft in s.Takes)
                if (!s.Dropped.Contains(craft) && Craft(craft) is LifeMake row)
                {
                    rows.RemoveAll(m => m.Makes == row.Makes);
                    rows.Add(row);
                }
            return rows;
        }

        bool CodeRow(LifePerson p) => _town.Makes.Any(m => RowOf(m, p)) && MakesOf(p).Any(m => RowOf(m, p));

        /// <summary>Whether they live by what they make and sell: the town's code has them at it, or they went over to it.</summary>
        bool LivesByIt(LifePerson p)
        {
            var trade = TradeOf(p.Id);
            if (trade != null && !trade.OfTheWorld)
                return true;
            var s = Find(p.Id)?.State;
            return s != null && s.Takes.Count > 0 ? s.Living || CodeRow(p) : MakesOf(p).Count > 0;
        }

        // ── what a way of making needs ──

        /// <summary>How hot a fire there is at a place (degrees; 0 none): what the code says of it, else by what it is; raised by a hotter fuel or a furnace its people have there.</summary>
        public double HeatAt(LifePlace place)
        {
            if (place == null || place.Gone)
                return 0;
            double heat = place.Heat > 0 ? place.Heat : LifeTradeCode.ForgeHeat(place.Kind);
            // An open wood fire, where its building has a hearth (asked of the scene), or, nobody having asked, where one lives, cooks or bakes.
            if (heat <= 0 && (_fires.Count > 0 && !_hearthsUnknown ? _fires.Any(f => f.Places.Contains(place.Id)) : place.Inside && (place.Kind == "home" || place.Kind == "tavern" || place.Kind == "bakery")))
                heat = 700;
            if (heat <= 0 || !UsesAny)
                return Blown(place, heat);
            foreach (var r in _people)
                if (!r.Gone && (r.State.Person.Id == place.Keeper || r.State.Person.Work == place.Id || r.State.Person.Home == place.Id))
                    foreach (var g in Useful())
                        if (g.Does.Hot > heat && (g.Does.Kept ? ToolOf(r, g.Id) : Have(r.State.Stock, g.Id) >= 1))
                            heat = g.Does.Hot;
            return Blown(place, heat);
        }

        /// <summary>The hottest fire in the town (degrees).</summary>
        public double HottestFire => _town.Places.Select(HeatAt).DefaultIfEmpty(0).Max();

        // Whose things a hand works with besides their own: whoever they work for or learn from, and the keeper of the place they work at.
        IEnumerable<Resident> Outfit(Resident r)
        {
            yield return r;
            foreach (string id in new[] { r.State.Employer, r.State.Master, _town.Place(r.State.Person.Work)?.Keeper ?? "" }.Distinct())
                if (id.Length > 0 && id != r.State.Person.Id && _byId.TryGetValue(id, out var x) && !x.Gone)
                    yield return x;
        }

        /// <summary>What keeps someone from making this now ("" nothing): the place, a fire not hot enough, what it needs not there.</summary>
        string Lacks(Resident r, LifeMake m, LifePlace place)
        {
            if (m.Ground.Length > 0 && (place == null || GroundOf(m) == null || PlaceOf(GroundOf(m)) != place))
                return Tongue.F($"得到{(GroundOf(m)?.Name ?? Tongue.S("那儿"))}才弄得着");
            if (m.At.Length > 0 && (place == null || place.Id != m.At && place.Kind != m.At))
                return Tongue.F($"得在{(_town.Place(m.At)?.Name ?? _town.Places.FirstOrDefault(p => p.Kind == m.At)?.Name ?? m.At)}才做得了");
            if (m.Heat > 0 && HeatAt(place) < m.Heat)
                return Tongue.F($"得有烧到 {m.Heat.ToString("0")} 度的火");
            foreach (string need in m.Needs)
            {
                bool there = _town.Things.Any(x => (x.Id == need || x.Kind == need || x.Of == need) && ThingState(x.Id) == "good" && (Outfit(r).Any(o => x.Used(o.State.Person.Id)) || place != null && x.At == place.Id))
                             || Goods(need) != null && Outfit(r).Any(o => Have(o.State.Stock, need) >= 1 || o.State.Own.ContainsKey(need));
                if (!there)
                    return Tongue.F($"缺{(Goods(need)?.Name ?? _town.Things.FirstOrDefault(x => x.Id == need || x.Kind == need)?.Name ?? need)}");
            }
            return "";
        }

        // Where someone can make this: their work, their home, else a place with what it needs whose keeper lets them (someone close); null: nowhere.
        LifePlace PlaceToMake(Resident r, LifeMake m, out string lacks)
        {
            lacks = "";
            var p = r.State.Person;
            foreach (string id in new[] { p.Work, HomeOf(p) })
                if (id.Length > 0 && _town.Place(id) is LifePlace own && !own.Gone)
                {
                    string why = Lacks(r, m, own);
                    if (why.Length == 0)
                        return own;
                    if (lacks.Length == 0)
                        lacks = why;
                }
            if (m.Ground.Length > 0)
                return GroundOf(m) is LifeDeposit ground && NowOf(ground).Found ? PlaceOf(ground) : null;
            foreach (var place in _town.Places)
                if (!place.Gone && place.Kind != "home" && place.Keeper.Length > 0 && r.State.Close(place.Keeper) >= .25 && Lacks(r, m, place).Length == 0)
                    return place;
            return null;
        }

        // ── making ──

        /// <summary>
        /// Hours at one way of making, into (and out of) this stock: as many as the hours, the hand's skill and the tools give, as far as
        /// what it uses goes; a hand not yet good spoils some.
        /// </summary>
        double Produce(Resident r, LifeMake m, double hours, SortedDictionary<string, double> stock, double t)
        {
            var w = WeatherAt(t);
            double n = m.PerHour * hours * (w.Sky == LifeSky.Storm ? 0 : w.Wet ? m.Rain : 1);
            double skill = Skill(r, m.Id);
            if (skill < 1)
                n *= skill;
            if (UsesAny)
                n *= FasterOf(r, m);
            // (As long as there is something to work on: hours by hand that what it uses goes for.)
            if (m.Work.Length > 0 && n > 0)
                n *= MachineTimes(r, m, hours, t, m.Uses.Where(u => u.Value > 0).Select(u => HaveFor(stock, u.Key) / u.Value / (n / hours)).DefaultIfEmpty(double.PositiveInfinity).Min());
            if (m.Heat > 0)
                Blows(r, hours, t);
            if (GroundOf(m) is LifeDeposit dug)
                n = Dig(r, dug, n, hours, t);
            foreach (var use in m.Uses)
                if (use.Value > 0)
                    n = Math.Min(n, HaveFor(stock, use.Key) / use.Value);
            if (n <= 0)
                return 0;
            foreach (var use in m.Uses)
                TakeFor(stock, use.Key, n * use.Value);
            if (skill < 1)
                n *= 1 - .15 * (1 - skill);
            if (_eco != null)
                n = Catches(r, m.Makes, n);
            Add(stock, m.Makes, n);
            return n;
        }

        // How much of a material there is, with what does instead of it.
        double HaveFor(SortedDictionary<string, double> stock, string goods)
        {
            double n = Have(stock, goods);
            if (UsesAny)
                foreach (var g in Useful())
                    if (g.Does.Stuff.TryGetValue(goods, out double each))
                        n += Have(stock, g.Id) * each;
            return n;
        }

        void TakeFor(SortedDictionary<string, double> stock, string goods, double n)
        {
            double own = Have(stock, goods);
            if (!UsesAny || own >= n)
            {
                Add(stock, goods, -n);
                return;
            }
            Add(stock, goods, -own);
            n -= own;
            foreach (var g in Useful())
                if (n > 1e-9 && g.Does.Stuff.TryGetValue(goods, out double each))
                {
                    double take = Math.Min(Have(stock, g.Id), n / each);
                    Add(stock, g.Id, -take);
                    n -= take * each;
                }
        }

        /// <summary>
        /// How someone's hours go over what they make: by the code's rows as before (each all of them); what they took up themselves gets
        /// half while they are short of it and hardly any once they have enough, the rest the less for it.
        /// </summary>
        IEnumerable<(LifeMake Row, double Share)> Shares(Resident r, List<LifeMake> rows)
        {
            var s = r.State;
            if (s.Takes.Count == 0 || rows.Count < 2)
            {
                foreach (var m in rows)
                    yield return (m, s.Takes.Contains(m.Id) && Have(s.Stock, m.Makes) >= 2 * Math.Max(2, Keep(r, m.Makes)) ? .05 : 1);
                yield break;
            }
            double left = 1;
            var given = new Dictionary<LifeMake, double>();
            // (A better way of making what the code has them at is their work as before, not a side line.)
            bool Side(LifeMake m) => s.Takes.Contains(m.Id) && !_town.Makes.Any(x => x.Makes == m.Makes && RowOf(x, s.Person));
            foreach (var m in rows.Where(Side))
            {
                double share = Math.Min(left, Have(s.Stock, m.Makes) < Math.Max(2, Keep(r, m.Makes)) ? .5 : .05);
                given[m] = share;
                left -= share;
            }
            bool main = rows.Any(m => !given.ContainsKey(m));
            foreach (var m in rows)
                yield return (m, given.TryGetValue(m, out double share) ? main ? share : share / Math.Max(.05, 1 - left) : left);
        }

        /// <summary>Hours of work at a master's or an employer's: who can do something of their craft makes for them, and learns.</summary>
        void WorksFor(Resident r, Resident boss, double hours, double t, bool taught)
        {
            if (!Trading || hours <= 0)
                return;
            var place = _town.Place(r.State.Place);
            bool there = boss.Present && boss.State.Place == r.State.Place;
            foreach (var m in MakesOf(boss.State.Person))
            {
                double theirs = Skill(boss, m.Id);
                bool hidden = !taught && Hides(boss.State.Person.Id, m.Id) && r.State.Person.Home != boss.State.Person.Home;
                double mine = Skill(r, m.Id);
                // Taught, as much faster as the master is good, and half that with him away; a hand picks up a little by watching.
                if (taught)
                    Learn(r, m.Id, hours, t, there ? 1 + 2 * theirs : 1 + theirs, Math.Max(mine, theirs), boss.State.Person.Id);
                else if (!hidden && there)
                    Learn(r, m.Id, hours, t, .5, Math.Max(mine, Math.Min(WatchedMost, theirs)), boss.State.Person.Id);
                if (mine < .2 || Lacks(r, m, place).Length > 0 || Have(boss.State.Stock, m.Makes) >= 2 * Math.Max(4, Keep(boss, m.Makes)))
                    continue;
                Produce(r, m, hours, boss.State.Stock, t);
            }
            // What has no goods to show for it (mending) is learnt too.
            foreach (var mend in _town.Mends)
                if (taught && mend.By == boss.State.Person.Id)
                    Learn(r, "mend." + mend.Kind, hours, t, there ? 3 : 1.5, 1, boss.State.Person.Id);
            if (taught && Aging && HealSkill(boss) > 0)
                Learn(r, HealCraft, hours, t, there ? 3 : 1.5, HealSkill(boss), boss.State.Person.Id);
        }

        // ── a day of it (Snap) ──

        /// <summary>
        /// A day's end for the crafts: what is long unused goes a little (to half of what it was, no further); those who work side by side
        /// pick up a little of each other's; whoever teaches someone of an evening; what is worn wears.
        /// </summary>
        void CraftDay(int day)
        {
            double t = (day + 1) * Day - Minute;
            if (Trading && _town.Makes.Count > 0)
            {
                foreach (var r in _people)
                {
                    if (r.Gone)
                        continue;
                    var p = r.State.Person;
                    foreach (var kv in r.State.Knows)
                        if (day - kv.Value.Day > 60 && kv.Value.Skill > kv.Value.Peak * .5)
                            kv.Value.Skill = Math.Max(kv.Value.Peak * .5, kv.Value.Skill - kv.Value.Peak * .002);
                    foreach (string taught in r.State.Teaches)
                    {
                        int bar = taught.IndexOf('|');
                        if (_byId.TryGetValue(taught.Substring(0, bar), out var pupil) && !pupil.Gone)
                        {
                            string craft = taught.Substring(bar + 1);
                            bool knew = Skill(pupil, craft) >= .2;
                            Learn(pupil, craft, 1.5, t, 1 + 2 * Skill(r, craft), Math.Max(Skill(pupil, craft), Skill(r, craft)), p.Id);
                            if (!knew && Skill(pupil, craft) >= .2 && Craft(craft) != null)
                            {
                                TakeUp(pupil, craft);
                                CraftNote(t, Tongue.F($"{Name(pupil.State.Person.Id)}跟{Name(p.Id)}学会了{CraftName(craft)}"));
                            }
                        }
                    }
                    // Side by side all day with someone at their craft, in no tie to them.
                    if (p.Work.Length == 0 || r.State.Master.Length > 0 || r.State.Employer.Length > 0)
                        continue;
                    foreach (var x in _people)
                    {
                        if (x == r || x.Gone || x.State.Person.Work != p.Work)
                            continue;
                        bool home = x.State.Person.Home == p.Home && p.Home.Length > 0;
                        foreach (var m in MakesOf(x.State.Person))
                            if (Skill(r, m.Id) < Math.Min(WatchedMost, Skill(x, m.Id)) && (home || !Hides(x.State.Person.Id, m.Id)))
                                Learn(r, m.Id, 3, t, .5, Math.Min(WatchedMost, Skill(x, m.Id)), x.State.Person.Id);
                    }
                }
            }
            if (UsesAny)
                UseDay(day, t);
            TriesDay(day, t);
            if (Natural)
                NatureDay(day, t);
        }

        /// <summary>Someone went (left the town, died): the crafts nobody here can do any more are noted.</summary>
        void CraftsLeft(Resident r, double t)
        {
            if (!Trading)
                return;
            var p = r.State.Person;
            foreach (string craft in _town.Makes.Where(m => RowOf(m, p)).Select(m => m.Id).Concat(r.State.Knows.Keys).Concat(_town.Mends.Where(m => m.By == p.Id).Select(m => "mend." + m.Kind)).Distinct().OrderBy(x => x, StringComparer.Ordinal))
                if (Skill(r, craft) >= .2 && !_lost.ContainsKey(craft) && !_people.Any(x => x != r && !x.Gone && Skill(x, craft) >= .2))
                {
                    _lost[craft] = t;
                    CraftNote(t, Tongue.F($"镇上没人会{CraftName(craft)}了：{Name(p.Id)}是最后一个会的"));
                }
        }

        // A line of the day's crafts in the town log.
        void CraftNote(double t, string text) => GoodsDay(t).Crafts.Add(LifeLog.Clock(t) + " " + text);

        /// <summary>Who mends a kind of thing: as the code says; that one gone, whoever knows it best; something the world's own people made, whoever makes it best. Null: nobody can.</summary>
        LifeMend MenderOf(LifeNamedThing thing)
        {
            if (thing == null)
                return null;
            if (thing.Of.Length > 0)
            {
                var row = _town.Makes.FirstOrDefault(m => m.Makes == thing.Of);
                var best = row == null ? null : Knowers(row.Id).Select(k => k.Who).FirstOrDefault();
                return best == null ? null : new LifeMend { Kind = thing.Kind, By = best, Days = 1, Price = Math.Max(1, Math.Round((Goods(thing.Of)?.Price ?? 4) * .25)) };
            }
            var rule = _town.Mends.FirstOrDefault(m => m.Kind == thing.Kind);
            // (A machine somebody here made, and what goes by one: whoever made it, else whoever knows most of such.)
            if (rule == null && thing.Machine != null && thing.OfTheWorld)
            {
                var hand = Find(thing.Maker) is Resident maker && !maker.Gone ? maker : _people.Where(x => !x.Gone && Skill(x, "mend.machine") > 0).OrderByDescending(x => Skill(x, "mend.machine")).ThenBy(x => x.Index).FirstOrDefault();
                return hand == null ? ByOwner(thing) : new LifeMend { Kind = thing.Kind, By = hand.State.Person.Id, Days = 3, Price = Math.Max(2, Math.Round(Math.Sqrt(thing.Machine.Kilograms) * .5)) };
            }
            if (rule == null || !_byId.TryGetValue(rule.By, out var by) || !by.Gone)
                return rule;
            var next = _people.Where(x => !x.Gone && x.State.Knows.ContainsKey("mend." + thing.Kind) && Skill(x, "mend." + thing.Kind) >= .3)
                .OrderByDescending(x => Skill(x, "mend." + thing.Kind)).ThenBy(x => x.Index).FirstOrDefault();
            return next == null ? ByOwner(thing) ?? rule : new LifeMend { Kind = rule.Kind, By = next.State.Person.Id, Days = Math.Round(rule.Days / Math.Max(.3, Skill(next, "mend." + thing.Kind)) * 2) / 2, Price = rule.Price };
        }

        // Nobody left who knows such: whose it is takes it apart themself and puts it together again, slowly, and knows some of it after.
        LifeMend ByOwner(LifeNamedThing thing) => thing.Machine != null && thing.OfTheWorld && Find(thing.Owner) is Resident own && !own.Gone && AdultNow(own)
            ? new LifeMend { Kind = thing.Kind, By = thing.Owner, Days = 14, Price = 0 } : null;

        /// <summary>What the town can do, for its log and the god: each craft, who knows it and how well; what is lost.</summary>
        public List<(string Craft, string Name, List<(string Who, double Skill)> Who)> TownCrafts() =>
            _town.Makes.Select(m => m.Id).Distinct().Select(id => (id, CraftName(id), Knowers(id))).ToList();
    }
}
