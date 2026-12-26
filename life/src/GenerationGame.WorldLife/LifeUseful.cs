using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// What goods are good for, at work in the world (Docs/CraftAndInvention_Plan_20261222.md 6; LifeUses): a coat keeps some of the cold
    /// off, a lamp has its owner work on after dark, a tool makes its making go faster and breaks, a cellar keeps the fish longer, a
    /// medicine shortens an illness, another fuel burns in the hearth, a stand-in does for a material, a building material houses go up
    /// with, a cart carries, something fine has its owner thought well of. People buy one when it is of use to them and they can pay; a
    /// general shop stocks what is made here; the ship takes what is over. Nothing here runs in a town none of whose goods say what they do.
    /// </summary>
    public sealed partial class LifeWorld
    {
        // The goods that say what they are good for (kept till the tables change).
        List<LifeGoods> Useful()
        {
            if (_useful == null)
            {
                _useful = _town.Goods.Where(g => g.Does != null && g.Does.Any).ToList();
                _burnables = _useful.Any(g => g.Does.Burns > 0 && g.Id != FuelGoods);
            }
            return _useful;
        }

        bool UsesAny => Useful().Count > 0;

        // Whether they have this thing to use: something kept by them, or a tool of theirs that is not broken.
        bool ToolOf(Resident r, string goods) => r.State.Own.ContainsKey(goods) || r == _player && Have(r.State.Stock, goods) >= 1
            || _madeThings.Any(x => x.Of == goods && x.Used(r.State.Person.Id) && ThingState(x.Id) == "good");

        IEnumerable<Resident> Household(Resident r)
        {
            string home = r.State.Person.Home;
            return home.Length == 0 ? new[] { r } : _people.Where(x => !x.Gone && x.State.Person.Home == home);
        }

        // The most any of what they have does of one use (0: nothing).
        double Most(Resident r, Func<LifeUses, double> of)
        {
            double most = 0;
            foreach (var g in Useful())
                if (of(g.Does) is double v && v > most && ToolOf(r, g.Id))
                    most = v;
            return most;
        }

        double WarmOf(Resident r) => Math.Max(UsesAny ? Most(r, u => u.Warm) : 0, MachineAt(r, "warm") > 300 ? .6 : 0);
        double LightOf(Resident r) => Math.Max(UsesAny ? Household(r).Select(x => Most(x, u => u.Light)).DefaultIfEmpty(0).Max() : 0, MachineAt(r, "light") > 2 ? 4 : 0);

        double FasterOf(Resident r, LifeMake m)
        {
            double best = 1;
            foreach (var g in Useful())
                foreach (string what in new[] { m.Makes, m.Id })
                    if (g.Does.Faster.TryGetValue(what, out double times) && times > best && Outfit(r).Any(x => ToolOf(x, g.Id)))
                        best = times;
            return best;
        }

        // How many times as long these goods keep with this holder (their own things, their household's).
        double KeptBy(string holder, string goods)
        {
            if (!UsesAny)
                return 1;
            string id = holder.Substring(2);
            var who = holder[0] == 'l' ? _people.Where(x => !x.Gone && x.State.Person.Home == id) : Find(id) is Resident r ? Household(r) : Enumerable.Empty<Resident>();
            double best = 1;
            foreach (var g in Useful())
                if (g.Does.Keeps.TryGetValue(goods, out double times) && times > best && who.Any(x => ToolOf(x, g.Id)))
                    best = times;
            return best;
        }

        /// <summary>What someone has of their own to use (a coat, a lamp, a tool), in words ("" nothing).</summary>
        public string OwnWords(string id)
        {
            if (!(Find(id) is Resident r))
                return "";
            return string.Join(Tongue.S("、"), r.State.Own.Keys.Select(g => Goods(g)?.Name ?? g).Concat(_madeThings.Where(x => x.Owner == id).Select(x => (Goods(x.Of)?.Name ?? x.Of) + (ThingState(x.Id) == "good" ? "" : Tongue.S("（坏了）")))));
        }

        /// <summary>
        /// One of these, theirs from now, to use: worn, lit, kept by; a tool a thing with a name (it breaks, and is mended); a cart or a
        /// boat one that stands by their work or their home. (It is not in their stock any more: nobody buys it from them.)
        /// </summary>
        void TakeInUse(Resident r, LifeGoods g, double t)
        {
            var p = r.State.Person;
            if (g.Does.Carries.Length > 0 || g.Does.Tool)
            {
                bool cart = g.Does.Carries.Length > 0;
                string id = (cart ? "cart." : "tool.") + g.Id + "." + p.Id;
                // (The old one, past mending, is done with.)
                _madeThings.RemoveAll(x => x.Id == id);
                _things.Remove(id);
                if (cart)
                {
                    _vehicles.RemoveAll(v => v.Id == id);
                    KindFor(g);
                }
                var thing = new LifeNamedThing
                {
                    Id = id, Kind = cart ? g.Id : "tool", Name = Tongue.F($"{Name(p.Id)}的{g.Name}"), Owner = p.Id, At = p.Work.Length > 0 ? p.Work : p.Home, Vehicle = cart, OfTheWorld = true, Of = g.Id,
                };
                _madeThings.Add(thing);
                LayMade();
                if (cart)
                    AddVehicle(thing, null);
                return;
            }
            r.State.Own[g.Id] = g.Does.Days;
        }

        /// <summary>The kind of vehicle goods that carry are (null: they do not).</summary>
        public LifeVehicleKind VehicleAs(LifeGoods g)
        {
            if (g?.Does == null || g.Does.Carries.Length == 0)
                return null;
            KindFor(g);
            return VehicleKind(g.Id);
        }

        // The kind of vehicle goods that carry are: the one they are like, holding and going so much more.
        void KindFor(LifeGoods g)
        {
            if (_madeVehicles.ContainsKey(g.Id))
                return;
            var like = VehicleKind(g.Does.Carries) ?? LifeVehicleKind.CommonOf("handcart");
            var o = new JObject { ["like"] = like.Id, ["name"] = g.Name, ["holds"] = Math.Round(like.Holds * g.Does.Holds, 2), ["speed"] = Math.Round(like.Speed * g.Does.Speed, 2) };
            if (g.Looks.Length > 0)
                o["who"] = g.Looks;
            _madeVehicles[g.Id] = o.ToString(Newtonsoft.Json.Formatting.None);
            _vehicleKinds = null;
        }

        // ── a day of use (Snap) ──

        void UseDay(int day, double t)
        {
            foreach (var r in _people)
            {
                if (r.Gone)
                    continue;
                var s = r.State;
                // Worn, lit (a lamp only on the evenings it burnt), done with.
                foreach (string g in s.Own.Keys.ToList())
                {
                    if (Goods(g)?.Does is LifeUses u && u.Light > 0 && u.Warm <= 0 && s.LitDay != day)
                        continue;
                    if ((s.Own[g] -= 1) <= 0)
                        s.Own.Remove(g);
                }
                // Thought well of for what they have: by those who know them, a little a day, as far as being on good terms goes.
                double standing = Most(r, u => u.Standing);
                if (standing > 0)
                {
                    s.Mood = Math.Min(1, s.Mood + .08 * standing);
                    foreach (var x in _people)
                        if (x != r && !x.Gone && x.State.Bonds.TryGetValue(s.Person.Id, out var bond) && bond.Close > -.2 && bond.Close < .35)
                            bond.Close = Math.Min(.35, bond.Close + .01 * standing);
                }
                // Whoever makes something of use to themselves keeps one.
                foreach (var g in Useful())
                    if (g.Does.Kept && Have(s.Stock, g.Id) >= 1 && CanDo(r, g.Id) && !ToolOf(r, g.Id) && Worth(r, g, t) >= .2)
                    {
                        Add(s.Stock, g.Id, -1);
                        TakeInUse(r, g, t);
                    }
            }
            // A tool worked with breaks one day or another; a cart, less often.
            foreach (var thing in _madeThings.ToList())
                if (ThingState(thing.Id) == "good" && Goods(thing.Of) is LifeGoods of && Hash(StringHash(thing.Id), day, 0, 141) < 1 / Math.Max(5, of.Does.Lasts > 0 ? of.Does.Lasts : thing.Vehicle ? 240 : 120))
                    Break(thing.Id, Tongue.S("用久了"), t);
            // A shop that sells a bit of everything takes in what is made here, once it has heard of it.
            foreach (var g in _madeGoods)
                foreach (var trade in _town.Trades.ToList())
                    if (!trade.OfTheWorld && !trade.Sells.Contains(g.Id) && _byId.TryGetValue(trade.Who, out var keeper) && !keeper.Gone && _town.Places.Any(p => !p.Gone && p.Keeper == trade.Who && (p.Kind == "shop" || p.Kind == "market"))
                        && _town.Trades.Any(x => x.Who != trade.Who && x.Sells.Contains(g.Id)) && keeper.State.Heard.Any(h => h.News.Goods == g.Id) && keeper.State.Money > g.Price * 3 && Hash(keeper.Index, day, StringHash(g.Id), 142) < .3)
                        Offer(keeper, g.Id, true);
        }

        // A number of a word's own, the same on every machine (for the seeded chances).
        static int StringHash(string s)
        {
            uint h = 2166136261;
            foreach (char c in s)
                h = (h ^ c) * 16777619;
            return (int)(h & 0x7fffffff);
        }

        // ── buying what is of use ──

        /// <summary>How much something would be to someone (0: nothing; .3 worth going for; 1 badly wanted): what it does that what they have does not.</summary>
        double Worth(Resident r, LifeGoods g, double t)
        {
            var u = g.Does;
            var p = r.State.Person;
            double worth = 0;
            void Is(double v) => worth = Math.Max(worth, v);
            if (u.Warm > 0)
            {
                double gain = u.Warm - WarmOf(r), outdoors = SeasonWarmthAt(t);
                if (gain > .03)
                    Is(gain * (r.State.Cold > .3 ? 3 : double.IsNaN(outdoors) || outdoors < 8 ? 2 : outdoors < 15 ? 1 : .4));
            }
            if (u.Light > LightOf(r) + .2)
                Is(CodeRow(p) || r.State.Living ? .35 + .3 * p.Trait("diligent") : .15 + .3 * Math.Max(p.Trait("curious"), p.Trait("proud")));
            if (u.Faster.Count > 0 || u.Hot > 0 && u.Burns <= 0)
                foreach (var m in MakesOf(p))
                {
                    double times = Math.Max(u.Faster.TryGetValue(m.Makes, out double a) ? a : 1, u.Faster.TryGetValue(m.Id, out double b) ? b : 1);
                    if (times > FasterOf(r, m) + .02)
                        Is(.3 + 2 * (times - FasterOf(r, m)));
                    if (u.Hot > 0 && m.Heat > 0 && u.Hot >= m.Heat && HeatAt(_town.Place(p.Work)) < m.Heat)
                        Is(.8);
                }
            foreach (var kv in u.Keeps)
                if (Goods(kv.Key)?.Keeps > 0 && KeptBy("p:" + p.Id, kv.Key) < kv.Value - .05 && (TradeOf(p.Id)?.Sells.Contains(kv.Key) == true || p.Home.Length > 0 && Have2(Larder(p.Home), kv.Key) > 0))
                    Is(TradeOf(p.Id)?.Sells.Contains(kv.Key) == true ? .7 : .3);
            if (u.Heals > 0 && Household(r).Any(x => Sick(x, t) && x.State.Treated != _sickUntil[x.State.Person.Id]))
                Is(1);
            if (u.Standing > Most(r, x => x.Standing) + .02 && p.Trait("proud") >= .55)
                Is(.2 + .4 * u.Standing);
            if (u.Carries.Length > 0 && !_vehicles.Any(v => v.Thing.Used(p.Id)) && (TradeOf(p.Id) is LifeTrade trade && !trade.OfTheWorld || Carries(r, _town.Place(p.Work))))
                Is(.45);
            return worth;
        }

        static double Have2(IReadOnlyDictionary<string, double> stock, string goods) => stock.TryGetValue(goods, out double v) ? v : 0;

        // Whether they know there is such a thing: the town's own goods, everyone does; a new one, who has heard of it, or sees it sold where they are.
        bool KnowsOf(Resident r, LifeGoods g, LifePlace here) =>
            !g.OfTheWorld || r.State.Heard.Any(h => h.News.Goods == g.Id) || here != null && r.Present && SellingAt(here.Id, g.Id);

        // Someone at this place now with one of these to sell: at their shop, or come to the market with it.
        bool SellingAt(string place, string goods) =>
            _present.TryGetValue(place, out var here) && here.Any(x => Awake(x) && Have(x.State.Stock, goods) >= 1 && TradeOf(x.State.Person.Id)?.Sells.Contains(goods) == true);

        /// <summary>What someone would buy to use, of whom: the most worth it that they know of, is to be had, and costs them no more than they can spare.</summary>
        (LifeGoods Goods, Resident Seller)? Wish(Resident r, double t, LifePlace at = null)
        {
            (LifeGoods, Resident)? best = null;
            double most = .3;
            foreach (var g in Useful())
            {
                if (!g.Does.Kept && g.Does.Heals <= 0 && g.Does.Carries.Length == 0 || !KnowsOf(r, g, at ?? (r.Present ? _town.Place(r.State.Place) : null)))
                    continue;
                double worth = Worth(r, g, t);
                if (worth <= most)
                    continue;
                foreach (var trade in _town.Trades)
                {
                    if (trade.Who == r.State.Person.Id || !trade.Sells.Contains(g.Id) || !_byId.TryGetValue(trade.Who, out var seller) || seller.Gone || Have(seller.State.Stock, g.Id) < 1)
                        continue;
                    if (at != null && !(seller.Present && seller.State.Place == at.Id && Awake(seller)))
                        continue;
                    if (PriceOf(trade.Who, g.Id) > r.State.Money * (g.Does.Heals > 0 ? .8 : worth > .6 ? .45 : .3))
                        continue;
                    most = worth;
                    best = (g, seller);
                    break;
                }
            }
            return best;
        }

        /// <summary>
        /// Choices what things do adds (Choose): in free time off to buy something of use; a maker with a light working on after dark;
        /// someone who has made something and has no shop to sell it at, off to one that takes it.
        /// </summary>
        void UsefulChoices(Resident r, double t, List<Choice> options, bool free, bool awake)
        {
            if (!UsesAny || !awake)
                return;
            var s = r.State;
            var p = s.Person;
            double hour = HourOf(t);
            int day = DayOf(t);
            // Made more than anybody has come for: to the market with it for an hour or two of the morning, where people see it.
            if (s.Offers.Count > 0 && s.Employer.Length == 0 && s.Master.Length == 0 && hour >= 8 && hour < 12.5 && !r.Refused.ContainsKey("sell:" + day) && (free || day % 3 == r.Index % 3)
                && s.Offers.Any(g => Goods(g)?.OfTheWorld == true && Goods(g).Does.Carries.Length == 0 && CanDo(r, g) && Have(s.Stock, g) >= 2)
                && (_town.Places.FirstOrDefault(x => x.Kind == "market" && !x.Gone && x.OpenAt(hour)) ?? _town.Places.FirstOrDefault(x => x.Kind == "square" && !x.Gone)) is LifePlace market && market.Id != p.Work)
                options.Add(new Choice { Place = market, Doing = "chat", Why = LifeWhy.Sell, Until = t + 100 * Minute, Score = 1.3 - Far(s.To, market) });
            if (!free)
                return;
            if (hour >= 8 && hour < 19 && !r.Refused.ContainsKey("want:" + day) && (Hash(r.Index, day, 0, 143) < .4 || Household(r).Any(x => Sick(x, t))) && Wish(r, t) is ValueTuple<LifeGoods, Resident> wish)
            {
                var (goods, seller) = wish;
                if (seller.Present && Awake(seller) && _town.Place(seller.State.Place) is LifePlace shop && (shop.Id == seller.State.Person.Work && shop.OpenAt(hour) || seller.State.Why == LifeWhy.Sell))
                    options.Add(new Choice { Place = shop, Doing = "shop", Why = LifeWhy.Useful, Until = t + 25 * Minute, Score = .75 + .5 * Worth(r, goods, t) - Far(s.To, shop) });
            }
            // By a light after dark: a maker short of what they sell works on.
            double light = hour >= 17 && hour < 23 && (p.Work.Length > 0 || s.Try != null) ? LightOf(r) : 0;
            if (light > 0 && hour < 18 + light && LivesByIt(p) && _town.Place(p.Work) is LifePlace work && !work.Gone && MakesOf(p).Any(m => m.Rain >= 1 && Have(s.Stock, m.Makes) < Math.Max(4, Keep(r, m.Makes) * 1.5)))
                options.Add(new Choice { Place = work, Doing = "work", Why = LifeWhy.Lamp, Until = t + 70 * Minute, Score = .75 + .6 * p.Trait("diligent") - Far(s.To, work) });
            // Made, and nowhere of their own to sell it: to a shop that takes it, or the ship.
            if (hour >= 8 && hour < 19 && s.Offers.Count > 0 && !r.Refused.ContainsKey("sell:" + day))
                foreach (string g in s.Offers.Where(g => CanDo(r, g) && Have(s.Stock, g) >= 2))
                {
                    foreach (var trade in _town.Trades.Where(x => x.Who != p.Id && x.Buys.Contains(g) && _byId.ContainsKey(x.Who) && Have(_byId[x.Who].State.Stock, g) < Keep(_byId[x.Who], g) * .5))
                        if (_town.Place(_byId[trade.Who].State.Person.Work) is LifePlace to && to.OpenAt(hour) && to.Id != s.Place)
                            options.Add(new Choice { Place = to, Doing = "shop", Why = LifeWhy.Sell, Until = t + 25 * Minute, Score = .85 - Far(s.To, to) });
                    if (_town.Ship != null && ShipIn(t) && Have(s.Stock, g) > Keep(r, g) && _town.Place(_town.Ship.At) is LifePlace quay && quay.Id != s.Place)
                        options.Add(new Choice { Place = quay, Doing = "shop", Why = LifeWhy.Sell, Until = t + 25 * Minute, Score = .85 - Far(s.To, quay) });
                }
        }

        // Come to buy something of use, or come where it is sold (Arrived): from whoever sells it here.
        void BuyUseful(Resident r, LifePlace place, double t)
        {
            if (r.State.Why == LifeWhy.Useful)
                r.Refused["want:" + DayOf(t)] = t + Day;
            if (!(Wish(r, t, place) is ValueTuple<LifeGoods, Resident> wish))
                return;
            var (g, seller) = wish;
            double price = PriceOf(seller.State.Person.Id, g.Id);
            Deal(seller, r, g.Id, 1, price, place, t);
            if (g.Does.Kept || g.Does.Carries.Length > 0)
            {
                Add(r.State.Stock, g.Id, -1);
                TakeInUse(r, g, t);
            }
            if (g.OfTheWorld)
                CraftNote(t, Tongue.F($"{Name(r.State.Person.Id)}从{Name(seller.State.Person.Id)}那儿买了{g.Name}，{price.ToString("0.#")} 文"));
        }

        // The ship takes what is made here over what its maker likes to hold, at half its price (Market).
        void ShipTakesMade(Resident x, LifePlace place, double t)
        {
            foreach (string g in x.State.Offers)
            {
                double over = Math.Floor(Have(x.State.Stock, g) - Keep(x, g));
                if (over >= 1 && CanDo(x, g) && _town.Ship.Buys.ContainsKey(g) == false && Goods(g) is LifeGoods made)
                    Deal(x, null, g, over, Math.Round(made.Price * 5) / 10, place, t);
            }
        }

        // Ill, with something in the house that heals: taken (once an illness), it is the shorter for it.
        void Treat(Resident r, double t)
        {
            string id = r.State.Person.Id;
            if (!UsesAny || !_sickUntil.TryGetValue(id, out double until) || until <= t || r.State.Treated == until)
                return;
            LifeGoods best = null;
            Resident from = null;
            foreach (var g in Useful())
                if (g.Does.Heals > (best?.Does.Heals ?? 0) && Household(r).FirstOrDefault(x => Have(x.State.Stock, g.Id) >= 1) is Resident has)
                {
                    best = g;
                    from = has;
                }
            if (best == null)
                return;
            Add(from.State.Stock, best.Id, -1);
            _sickUntil[id] = r.State.Treated = t + (until - t) * (1 - best.Does.Heals);
            CraftNote(t, Tongue.F($"{Name(id)}病着，用了{best.Name}，好得快些"));
        }

        // ── fuel ──

        /// <summary>How many bundles of ordinary firewood one of these burns as long as (0: it does not burn in a hearth).</summary>
        public static double BundlesOf(LifeGoods g) => g == null ? 0 : g.Does != null && g.Does.Burns > 0 ? g.Does.Burns : g.Fuel ? 1 : 0;

        // Bundles' worth of everything that burns, in a store.
        double WoodIn(SortedDictionary<string, double> store) => UsesAny && _burnables ? store.Sum(kv => kv.Value * BundlesOf(Goods(kv.Key))) : FuelGoods is string fuel ? Have(store, fuel) : 0;

        // Bundles' worth burnt out of a store: what is not the town's ordinary firewood first.
        void BurnFrom(SortedDictionary<string, double> store, double need)
        {
            string fuel = FuelGoods;
            foreach (string g in store.Keys.Where(k => k != fuel).ToList())
                if (need > 1e-9 && BundlesOf(Goods(g)) is double each && each > 0)
                {
                    double n = Math.Min(store[g], need / each);
                    store[g] = Math.Max(0, store[g] - n);
                    need -= n * each;
                }
            if (need > 1e-9)
                store[fuel] = Math.Max(0, Have(store, fuel) - need);
        }

        // What a seller has to burn, the cheapest for how long it burns; null: nothing.
        string FuelFrom(Resident seller)
        {
            var trade = TradeOf(seller.State.Person.Id);
            if (trade == null)
                return null;
            string fuel = FuelGoods;
            if (!UsesAny || !_burnables)
                return trade.Sells.Contains(fuel) && Have(seller.State.Stock, fuel) >= 1 ? fuel : null;
            return trade.Sells.Where(g => BundlesOf(Goods(g)) > 0 && Have(seller.State.Stock, g) >= 1).OrderBy(g => PriceOf(trade.Who, g) / BundlesOf(Goods(g))).ThenBy(g => g, StringComparer.Ordinal).FirstOrDefault();
        }

        // ── building ──

        /// <summary>What there is to build with here beyond what the ship brings: goods someone sells that are a building material, the fastest first; null: none.</summary>
        (LifeGoods Goods, Resident Seller)? MaterialHere(Resident builder)
        {
            if (!UsesAny)
                return null;
            foreach (var g in Useful().Where(g => g.Does.Builds.Length > 0).OrderByDescending(g => g.Does.BuildsFaster).ThenBy(g => g.Id, StringComparer.Ordinal))
                foreach (var trade in _town.Trades)
                    if (trade.Sells.Contains(g.Id) && _byId.TryGetValue(trade.Who, out var seller) && !seller.Gone && KnowsOf(builder, g, null))
                        return (g, seller);
            return null;
        }

        /// <summary>
        /// What can be had here, for whoever builds a house (Docs/CraftAndInvention_Plan_20261222.md 8.3): the building materials made in
        /// the town, what each is like and how it looks; "" when it has none of its own.
        /// </summary>
        public string BuildingWords() => string.Join(Tongue.S("；"), Useful().Where(g => g.Does.Builds.Length > 0 && Knowers(_town.Makes.FirstOrDefault(m => m.Makes == g.Id)?.Id ?? "").Count > 0)
            .Select(g => Tongue.F($"{g.Name}（像 {g.Does.Builds}{(g.Looks.Length > 0 ? Tongue.F($"，{g.Looks}") : "")}）")));
    }
}
