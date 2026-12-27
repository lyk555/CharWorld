using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// Something that is bought and sold (life.goods): its base price (coins), whether it makes a meal, whether it is burnt in a hearth
    /// (a bundle of firewood). Its place in the world (Docs/WorldPhysics_Plan_20261210.md 4.2; LifeCarry): what it is carried in (Size:
    /// "" not carried, it is where it is bought at once; handful, hand, armful, load, cask), how many of it one of those holds (Per), the
    /// word for one (Pack: 袋, 桶); what it is made of (Made, a material of the cells: what burns, floats, gets wet); how many days it
    /// keeps (Keeps, 0: it keeps), and what the wet does to it (Wet: "" nothing, "ruins").
    /// </summary>
    public sealed class LifeGoods
    {
        public string Id = "", Name = "";
        public double Price = 1;
        public bool Food, Fuel;
        /// <summary>It catches the eye (a ring, a glass bead): what some animals carry off.</summary>
        public bool Shiny;
        public string Size = "", Pack = "", Made = "", Wet = "";
        public double Per = 1, Keeps;
        /// <summary>What it is good for beyond that (LifeUses; life.goods does); null: nothing said.</summary>
        public LifeUses Does;
        /// <summary>What it is like (an ordinary word or a kind of thing: what the picture shows in its place), how it looks, in a sentence; for goods that came to be in this world.</summary>
        public string Like = "", Looks = "";
        /// <summary>What stuff of nature's it is ("" as its id or its use says: LifeWorld.StuffOf), and what one weighs (kilograms; 0: by what it is carried in).</summary>
        public string Stuff = "";
        public double Kilograms;
        /// <summary>Came to be in this world (worked out, or put in by the god), of whose making, when: not in the town's code.</summary>
        public bool OfTheWorld;
        public string By = "";
        public double Since;

        /// <summary>Meals one of it makes (0: not eaten).</summary>
        public double Meals => !Food ? 0 : Does != null && Does.Food > 0 ? Does.Food : 1;

        /// <summary>
        /// How much room one of it takes (cubic metres): what it is carried in shared by how many it holds (a handful 2 litres, a hand
        /// 10, an armful 30, a load 60, a cask 120); one not carried, a loaf's or a fish's worth (LooseBulk).
        /// </summary>
        public double Bulk
        {
            get
            {
                double pack;
                switch (Size)
                {
                    case "handful": pack = .002; break;
                    case "hand": pack = .01; break;
                    case "armful": pack = .03; break;
                    case "load": pack = .06; break;
                    case "cask": pack = .12; break;
                    default: return LooseBulk;
                }
                return pack / Math.Max(1e-6, Per);
            }
        }

        public const double LooseBulk = .004;

        /// <summary>The sizes a thing is carried in, from the least.</summary>
        public static readonly string[] Sizes = { "handful", "hand", "armful", "load", "cask" };

        /// <summary>
        /// How many of what it is carried in one person takes on one trip: a handful, a basket of twenty; what one hand holds (two fish),
        /// a basket of six; an armful, two; a load (a sack on the shoulder), one; a cask, one (rolled).
        /// </summary>
        public static double TripOf(string size)
        {
            switch (size)
            {
                case "handful": return 20;
                case "hand": return 6;
                case "armful": return 2;
                default: return 1;
            }
        }

        /// <summary>The word for one of what it is carried in, when the code gives none.</summary>
        public static string PackOf(string size)
        {
            switch (size)
            {
                case "handful": return Tongue.S("把");
                case "hand": return Tongue.S("份");
                case "armful": return Tongue.S("抱");
                case "load": return Tongue.S("扛");
                case "cask": return Tongue.S("桶");
                default: return "";
            }
        }
    }

    /// <summary>
    /// Making (life.make): someone (or everyone of a kind) working at their work makes so many of something an hour, using so many of other
    /// things for each one; in the rain only Rain of it (a storm: nothing, nobody puts out to sea). A craft (Id: what is made, unless the
    /// code names it) one knows more or less well (LifeCraft); it may need things at hand, a fire so hot, a place, and be hard to learn.
    /// </summary>
    public sealed class LifeMake
    {
        public string Who = "", Kind = "", Makes = "";
        public double PerHour, Rain = 1;
        public SortedDictionary<string, double> Uses = new SortedDictionary<string, double>(StringComparer.Ordinal);
        /// <summary>The craft it is, and what that is called ("" 做 and the goods' name).</summary>
        public string Id = "", Name = "";
        /// <summary>What must be at hand (the kind or id of a life.thing, or goods); a fire of so many degrees; where (a place, or a kind of place; "" anywhere); how hard it is to learn (1 ordinary).</summary>
        public List<string> Needs = new List<string>();
        public double Heat, Hard = 1;
        /// <summary>The kind of work it is that a machine may do (grind, saw, pound, pump; "": none does), and the part of the work that stays a hand's however strong the machine (feeding it, carrying away).</summary>
        public string Work = "";
        public double Tend = .1;
        public string At = "";
        /// <summary>The ground it is got out of (life.ground's id; "" none).</summary>
        public string Ground = "";
        /// <summary>Came to be in this world: not in the town's code; of whose making, when.</summary>
        public bool OfTheWorld;
        public string By = "";
        public double Since;
    }

    /// <summary>Someone who trades (life.trade): what they sell at their work, what they buy from whoever has it, how much of each they like to hold.</summary>
    public sealed class LifeTrade
    {
        public string Who = "";
        /// <summary>In a world: who the town's code had trade here when the world last took it (null before; as LifePerson.CodeHome).</summary>
        public string CodeWho;
        /// <summary>Begun in this world by someone the code has no trade for (LifeCraft).</summary>
        public bool OfTheWorld;
        public List<string> Sells = new List<string>(), Buys = new List<string>();
        public SortedDictionary<string, double> Keep = new SortedDictionary<string, double>(StringComparer.Ordinal);
    }

    /// <summary>The ship from outside (life.ship): where it ties up, every how many days, between which hours; what it sells and buys, at what prices.</summary>
    public sealed class LifeShip
    {
        public string At = "";
        public int Every = 3;
        public double From = 9, To = 15;
        /// <summary>What it is (a kind of vehicle): a ship, unless the goods come by a train, a coach.</summary>
        public string Vehicle = "ship";
        public SortedDictionary<string, double> Sells = new SortedDictionary<string, double>(StringComparer.Ordinal);
        public SortedDictionary<string, double> Buys = new SortedDictionary<string, double>(StringComparer.Ordinal);
    }

    /// <summary>
    /// Trade (Docs/SocialSim_Architecture_20261204.md 22): goods as counts in people's hands and homes' larders; making them by working;
    /// selling dearer when short and cheaper when plenty; eating only what there is (at home from the larder, out from what the place has);
    /// people with goods selling to whoever buys them; a ship from outside every few days that buys the town's fish and sells it what it
    /// cannot make, and does not come in a storm. A town whose code says nothing of goods is as it was.
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>Whether this town trades in goods at all (its code says life.goods).</summary>
        public bool Trading => _town.Goods.Count > 0;

        readonly Dictionary<string, SortedDictionary<string, double>> _larders = new Dictionary<string, SortedDictionary<string, double>>(StringComparer.Ordinal);

        /// <summary>What someone has in hand (their catch, their shop's goods), by goods.</summary>
        public IReadOnlyDictionary<string, double> Stock(string id) =>
            _byId.TryGetValue(id, out var r) ? r.State.Stock : (IReadOnlyDictionary<string, double>)new SortedDictionary<string, double>();

        /// <summary>What a home has to eat, by goods.</summary>
        public IReadOnlyDictionary<string, double> Larder(string home) =>
            _larders.TryGetValue(home ?? "", out var l) ? l : (IReadOnlyDictionary<string, double>)new SortedDictionary<string, double>();

        /// <summary>Meals a home has (each food goods counts one a portion).</summary>
        public double Meals(string home) => Larder(home).Where(kv => Goods(kv.Key)?.Food == true).Sum(kv => kv.Value * Goods(kv.Key).Meals);

        // Looked up on every choice and every place's turn: kept, made again when someone comes or goes (not state: worked out again
        // from the town and the people as they are).
        [LifeNotSaved] Dictionary<string, LifeGoods> _goodsById;
        [LifeNotSaved] Dictionary<string, LifeTrade> _tradeByWho;
        [LifeNotSaved] Dictionary<string, List<LifeMake>> _makesByWho;
        [LifeNotSaved] Dictionary<string, List<Resident>> _tradersByPlace;

        /// <summary>Someone came or went: what trades where is looked up afresh.</summary>
        void TradeChanged()
        {
            _tradersByPlace = null;
            _makesByWho = null;
            // Who trades may change hands (a shop handed over, M5).
            _tradeByWho = null;
        }

        public LifeGoods Goods(string id)
        {
            if (_goodsById == null)
            {
                _goodsById = new Dictionary<string, LifeGoods>(StringComparer.Ordinal);
                foreach (var g in _town.Goods)
                    _goodsById[g.Id] = g;
            }
            return id != null && _goodsById.TryGetValue(id, out var goods) ? goods : null;
        }

        LifeTrade TradeOf(string id)
        {
            if (_tradeByWho == null)
            {
                _tradeByWho = new Dictionary<string, LifeTrade>(StringComparer.Ordinal);
                foreach (var x in _town.Trades)
                    _tradeByWho[x.Who] = x;
            }
            return id != null && _tradeByWho.TryGetValue(id, out var trade) ? trade : null;
        }

        /// <summary>What a seller asks for one now: the base price, dearer when they are short (to 1.6 times empty), cheaper when they have
        /// plenty (to 0.75 at half as much again as they like to hold).</summary>
        public double PriceOf(string seller, string goods)
        {
            var g = Goods(goods);
            if (g == null)
                return 0;
            var trade = TradeOf(seller);
            double keep = trade != null && trade.Keep.TryGetValue(goods, out double k) && k > 0 ? k : 10;
            double have = Stock(seller).TryGetValue(goods, out double h) ? h : 0;
            double factor = Math.Max(.75, Math.Min(1.6, 1 + .6 * (1 - have / keep)));
            double price = g.Price * HarderNow(goods);
            // (A hand not yet good makes it less well, and asks less.)
            if (g.Price > 0 && Find(seller) is Resident maker && maker.State.Knows.Count > 0 && MakesOf(maker.State.Person).FirstOrDefault(m => m.Makes == goods) is LifeMake row && Skill(maker, row.Id) is double skill && skill < 1)
                price *= .8 + .2 * skill;
            return Math.Round(price * factor * 10) / 10;
        }

        /// <summary>Whether the ship is in now, and the next time it will be (game seconds; infinity: no ship).</summary>
        public bool ShipIn(double t) => _town.Ship != null && ShipDay(DayOf(t)) && HourOf(t) >= _town.Ship.From && HourOf(t) < _town.Ship.To;

        public double NextShip(double t)
        {
            if (_town.Ship == null)
                return double.PositiveInfinity;
            for (int d = DayOf(t); d < DayOf(t) + 60; ++d)
            {
                double at = d * Day + _town.Ship.From * Hour;
                if (ShipDay(d) && d * Day + _town.Ship.To * Hour > t)
                    return Math.Max(at, t);
            }
            return double.PositiveInfinity;
        }

        /// <summary>A day the ship comes: every so many days from the first, unless a storm is up when it is due.</summary>
        bool ShipDay(int day) => _town.Ship != null && day >= 0 && (day % Math.Max(1, _town.Ship.Every) == _town.Ship.Every - 1 || _extraShips.Contains(day))
            && (WeatherAt(day * Day + _town.Ship.From * Hour).Sky != LifeSky.Storm || VehicleKind(_town.Ship.Vehicle) is LifeVehicleKind by && (by.Goes == "wheels" || by.Goes == "rail"));

        // What the houses and the shops begin with (places, people: only these; null: all of them).
        void SowGoods(ICollection<string> places = null, ICollection<string> people = null)
        {
            foreach (var kv in _town.Larders)
                if (places == null || places.Contains(kv.Key) && !_larders.ContainsKey(kv.Key))
                    _larders[kv.Key] = new SortedDictionary<string, double>(kv.Value, StringComparer.Ordinal);
            foreach (var trade in _town.Trades)
                if ((people == null || people.Contains(trade.Who)) && _byId.TryGetValue(trade.Who, out var r))
                    foreach (var kv in trade.Keep)
                        r.State.Stock[kv.Key] = r.State.Stock.TryGetValue(kv.Key, out double v) ? v : kv.Value * .7;
        }

        static void Add(SortedDictionary<string, double> stock, string goods, double n)
        {
            double v = (stock.TryGetValue(goods, out double have) ? have : 0) + n;
            if (v <= 1e-9)
                stock.Remove(goods);
            else
                stock[goods] = v;
        }

        static double Have(SortedDictionary<string, double> stock, string goods) => stock.TryGetValue(goods, out double v) ? v : 0;

        // ── making ──

        static readonly List<LifeMake> NoMakes = new List<LifeMake>();

        List<LifeMake> MakesOf(LifePerson p)
        {
            if (_town.Makes.Count == 0)
                return NoMakes;
            if (_makesByWho == null)
                _makesByWho = new Dictionary<string, List<LifeMake>>(StringComparer.Ordinal);
            if (!_makesByWho.TryGetValue(p.Id, out var makes))
                _makesByWho[p.Id] = makes = RowsFor(p);
            return makes;
        }

        /// <summary>Whether what they earn is their own making and selling (no wage out of nowhere).</summary>
        bool Trades(LifePerson p) => Trading && LivesByIt(p);

        /// <summary>Whether their wage is paid now: working where the ship ties up (carrying its goods) is paid only while it is in.</summary>
        bool Paid(LifePerson p, double t) => !Trading || _town.Ship == null || p.Work != _town.Ship.At || ShipIn(t);

        /// <summary>Hours of work at their work: what they make, as far as what it uses goes; the weather has its say at sea.</summary>
        void Make(Resident r, double hours, double t)
        {
            foreach (var (m, share) in Shares(r, MakesOf(r.State.Person)))
                if (Lacks(r, m, _town.Place(r.State.Place)).Length == 0)
                {
                    Produce(r, m, hours * share, r.State.Stock, t);
                    Learn(r, m.Id, hours * share, t);
                }
        }

        // ── eating ──

        /// <summary>
        /// Someone sitting down to eat (or drink) where they are: at home from the larder; where they keep or work, from that stock; elsewhere
        /// it is bought (at the place's turn). Served: they ate.
        /// </summary>
        void Serve(Resident r, double t)
        {
            var s = r.State;
            // Without trade nothing is counted: whoever eats has eaten (UpdateNeeds), whoever buys pays as before.
            if (!Trading)
                return;
            if (s.Doing != "eat" && s.Doing != "drink" || r.Served)
                return;
            var p = s.Person;
            var place = _town.Place(s.Place);
            if (place == null)
                return;
            // At home (or where they stay while theirs is not fit to live in: a guest there), from its larder.
            if (s.Place == p.Home || s.Place == HomeOf(p))
            {
                if (s.Doing == "eat" && _larders.TryGetValue(s.Place, out var larder))
                {
                    if (Aging)
                    {
                        r.Served = r.Served || !LeftToSmall(r, s.Place) && Meal(larder, Eats(r));
                        return;
                    }
                    var food = larder.Where(kv => kv.Value >= 1 && Goods(kv.Key)?.Food == true).Select(kv => kv.Key).FirstOrDefault();
                    if (food != null)
                    {
                        Add(larder, food, -1 / Goods(food).Meals);
                        r.Served = true;
                    }
                }
                return;
            }
            var traders = TradersAt(place);
            // Somewhere nobody trades: as before (it feeds by its kind).
            if (traders.Count == 0)
            {
                r.Served = true;
                return;
            }
            // Keeping or working at a place that sells food: the goods there (the keeper's, or their own).
            if (place.Keeper == p.Id || place.Id == p.Work)
            {
                var from = traders.FirstOrDefault(x => x.State.Person.Id == p.Id && Wanted(x, s.Doing) != null) ?? traders.FirstOrDefault(x => Wanted(x, s.Doing) != null);
                if (from != null)
                {
                    string has = Wanted(from, s.Doing);
                    Add(from.State.Stock, has, s.Doing == "eat" ? -1 / Goods(has).Meals : -1);
                    r.Served = true;
                    if (from != r)
                        HomeForSmall(r, from, place, t);
                }
            }
        }

        /// <summary>Who trades at a place: its keeper, if they trade, and whoever trades and works there (the stalls at the market).</summary>
        static readonly List<Resident> NoTraders = new List<Resident>();

        List<Resident> TradersAt(LifePlace place)
        {
            if (_town.Trades.Count == 0)
                return NoTraders;
            if (_tradersByPlace == null)
            {
                _tradersByPlace = new Dictionary<string, List<Resident>>(StringComparer.Ordinal);
                foreach (var pl in _town.Places)
                    _tradersByPlace[pl.Id] = _town.Trades.Where(x => _byId.ContainsKey(x.Who)).Select(x => _byId[x.Who])
                        .Where(x => !x.Gone && (x.State.Person.Id == pl.Keeper || x.State.Person.Work == pl.Id)).OrderBy(x => x.State.Person.Id != pl.Keeper).ThenBy(x => x.Index).ToList();
            }
            return _tradersByPlace.TryGetValue(place.Id, out var list) ? list : NoTraders;
        }

        /// <summary>Whether food is sold at a place (someone trading there sells something that makes a meal).</summary>
        bool SellsFood(LifePlace place) => Trading && TradersAt(place).Any(x => TradeOf(x.State.Person.Id).Sells.Any(g => Goods(g)?.Food == true));

        /// <summary>Who there now sells it: someone trading at the place, awake and free, who has some; or one who has none (to say so).</summary>
        Resident SellerAt(LifePlace place, List<Resident> awake, string doing, HashSet<Resident> busy)
        {
            string want = doing == "shop" ? "eat" : doing;
            var here = TradersAt(place).Where(x => awake.Contains(x) && !busy.Contains(x)).ToList();
            return here.FirstOrDefault(x => Wanted(x, want) != null) ?? here.FirstOrDefault(x => TradeOf(x.State.Person.Id).Sells.Any(g => Goods(g) is LifeGoods goods && (want == "drink" ? !goods.Food : goods.Food)));
        }

        /// <summary>
        /// Choices trade adds (22): nothing at home for the habit's meal, out to eat; the larder running low, a few meals bought to take
        /// home; a trader short of what they sell or make it from, off to the ship (in, or nearly) or to whoever sells it here.
        /// </summary>
        void Provide(Resident r, double t, List<Choice> options, Choice habit, bool free, bool awake, bool sleep)
        {
            var s = r.State;
            var p = s.Person;
            double hour = HourOf(t);
            if (sleep || !awake)
                return;
            if (habit.Doing == "eat" && habit.Place != null && habit.Place.Id == p.Home && p.Home.Length > 0 && Meals(p.Home) < 1)
            {
                for (int i = 0; i < options.Count; ++i)
                    if (options[i].Why == LifeWhy.Habit && options[i].Place?.Id == p.Home)
                        options[i] = With(options[i], options[i].Score - .7);
                foreach (var place in Feeding(p, hour).Where(pl => pl.Id != p.Home))
                    options.Add(new Choice { Place = place, Doing = "eat", Why = LifeWhy.Larder, Until = t + 50 * Minute, Score = .9 - Far(s.To, place) - .4 * s.Short });
            }
            bool bare = !free && GoesForFood(r);
            if ((free || bare) && p.Home.Length > 0 && Meals(p.Home) < MealsWanted(p.Home) && s.Money >= 3 && hour >= 7 && hour < 19)
                foreach (var place in _town.Places.Where(pl => SellsFood(pl) && pl.OpenAt(hour) && HasFor(pl, "eat") && !(r.Refused.TryGetValue(pl.Id, out double until) && until > t)))
                    options.Add(new Choice { Place = place, Doing = "shop", Why = LifeWhy.Larder, Until = t + 30 * Minute, Score = .55 + (bare ? .3 : 0) + .3 * Math.Min(2, MealsWanted(p.Home) - Meals(p.Home)) - Far(s.To, place) });
            var trade = TradeOf(p.Id);
            if (trade == null)
                return;
            var made = new HashSet<string>(MakesOf(p).Select(m => m.Makes));
            foreach (var goods in Goodsfor(r, trade).Concat(trade.Sells).Distinct().Where(g => !made.Contains(g)).OrderBy(g => g, StringComparer.Ordinal))
            {
                double keep = Keep(r, goods);
                double have = Have(s.Stock, goods);
                // Some of it lying where it landed: fetched (or left to whoever carries there), not bought again.
                if (keep > 0 && FetchOwn(r, goods, have, keep, have < keep * .35, t, options))
                    continue;
                if (keep <= 0 || have >= keep * .35)
                    continue;
                var ship = _town.Ship;
                if (ship != null && ship.Sells.ContainsKey(goods) && (ShipIn(t) || NextShip(t) - t < 40 * Minute) && _town.Place(ship.At) is LifePlace quay)
                    options.Add(new Choice { Place = quay, Doing = "shop", Why = LifeWhy.Restock, Until = Math.Min(DayOf(t) * Day + ship.To * Hour, t + 90 * Minute), Score = 1 + .5 * (1 - have / keep) - Far(s.To, quay) });
                else
                    foreach (var other in _town.Trades.Where(x => x.Who != p.Id && x.Sells.Contains(goods) && _byId.ContainsKey(x.Who)))
                        if (_town.Place(_byId[other.Who].State.Person.Work) is LifePlace shop && shop.OpenAt(hour) && Have(_byId[other.Who].State.Stock, goods) >= 1)
                            options.Add(new Choice { Place = shop, Doing = "shop", Why = LifeWhy.Restock, Until = t + 40 * Minute, Score = .8 + .4 * (1 - have / keep) - Far(s.To, shop) });
            }
        }

        /// <summary>What a keeper has for someone eating (food) or drinking (what is not food): the cheapest they sell and have; null when none.</summary>
        string Wanted(Resident keeper, string doing)
        {
            var trade = TradeOf(keeper.State.Person.Id);
            if (trade == null)
                return null;
            return trade.Sells.Where(g => Have(keeper.State.Stock, g) >= 1 && Goods(g) is LifeGoods goods && (doing == "drink" ? !goods.Food : goods.Food))
                .OrderBy(g => PriceOf(keeper.State.Person.Id, g)).ThenBy(g => g, StringComparer.Ordinal).FirstOrDefault();
        }

        /// <summary>Whether a place feeds (or serves a drink) now: its keeper sells it and has some. Without trade: by its kind, as before.</summary>
        bool HasFor(LifePlace place, string doing)
        {
            if (!Trading)
                return true;
            var traders = TradersAt(place);
            return traders.Count == 0 || traders.Any(x => Wanted(x, doing) != null);
        }

        /// <summary>What eating or drinking here costs (the keeper's price now; the tavern cooks: a coin more for a meal); 0: not sold here.</summary>
        double Charge(LifePlace place, string doing)
        {
            if (place == null)
                return 0;
            var traders = Trading ? TradersAt(place) : NoTraders;
            if (traders.Count == 0)
                return Price(place, doing);
            if (doing == "shop")
            {
                var seller = traders.FirstOrDefault(x => Wanted(x, "eat") != null);
                return seller == null ? 0 : PriceOf(seller.State.Person.Id, Wanted(seller, "eat"));
            }
            if (doing != "eat" && doing != "drink")
                return 0;
            var from = traders.FirstOrDefault(x => Wanted(x, doing) != null);
            // Nothing left: still a price (they come to buy, and are told it is gone).
            if (from == null)
                return traders.Any(x => TradeOf(x.State.Person.Id).Sells.Any(g => Goods(g) is LifeGoods goods && (doing == "drink" ? !goods.Food : goods.Food))) ? 1 : 0;
            return PriceOf(from.State.Person.Id, Wanted(from, doing)) + (place.Kind == "tavern" && doing == "eat" ? 1 : 0);
        }

        // ── trading at a place's turn ──

        /// <summary>
        /// The trading at a place now, before anyone talks: with the ship in, everyone there sells it what it buys and the traders buy
        /// what they are short of; whoever has goods sells to a trader there who buys them; a trader short of something buys it from
        /// another who sells it. Each deal is a talk of kind "trade" (not worth a line in the log).
        /// </summary>
        void Market(LifePlace place, List<Resident> awake, HashSet<Resident> busy, double t)
        {
            if (!Trading)
                return;
            // The player buys and sells only as they choose (LifePlayerLiving): not at a place's turn.
            if (awake.Contains(_player))
                awake = awake.Where(x => x != _player).ToList();
            var ship = _town.Ship;
            if (ship != null && ship.At == place.Id && ShipIn(t))
                foreach (var x in awake)
                {
                    var stock = x.State.Stock;
                    foreach (var kv in ship.Buys)
                    {
                        // A trader keeps what they sell; anyone else keeps a couple for home (food) and sells the rest of their catch.
                        double n = Math.Floor(Have(stock, kv.Key) - (TradeOf(x.State.Person.Id)?.Sells.Contains(kv.Key) == true ? Keep(x, kv.Key) : Goods(kv.Key)?.Food == true ? 2 : 0));
                        if (n >= 1)
                            Deal(x, null, kv.Key, n, kv.Value, place, t);
                    }
                    if (x.State.Offers.Count > 0)
                        ShipTakesMade(x, place, t);
                    var trade = TradeOf(x.State.Person.Id);
                    if (trade != null)
                        PaysShip(x, place, t);
                    if (trade != null)
                        foreach (var kv in ship.Sells)
                        {
                            double n = Math.Floor(Math.Min(Keep(x, kv.Key) - Owned(x, kv.Key), (x.State.Money - 3) / kv.Value));
                            // What comes in sacks and casks is bought by the sack and the cask.
                            if (Goods(kv.Key) is LifeGoods packed && packed.Size.Length > 0 && packed.Per > 1)
                                n = Math.Floor(n / packed.Per) * packed.Per;
                            if (n < 1 && (trade.Sells.Contains(kv.Key) || Uses(x.State.Person, kv.Key)) && ShipTrusts(x, kv.Key, kv.Value) is double lent && lent >= 1)
                            {
                                n = lent;
                                double owes = Math.Round(Math.Max(0, n * kv.Value - Math.Max(0, x.State.Money - 3)) * 10) / 10;
                                x.State.OwesShip += owes;
                                x.State.Money += owes;
                            }
                            if (n >= 1 && (trade.Sells.Contains(kv.Key) || Uses(x.State.Person, kv.Key)))
                            {
                                Deal(null, x, kv.Key, n, kv.Value, place, t);
                                // Of a size: put down on the quay, to be carried in (LifeCarry).
                                if (Goods(kv.Key)?.Size.Length > 0)
                                    Land(place, x, kv.Key, n, t);
                            }
                        }
                }
            foreach (var buyer in awake)
            {
                var trade = TradeOf(buyer.State.Person.Id);
                if (trade == null || busy.Contains(buyer))
                    continue;
                foreach (var seller in awake)
                {
                    if (seller == buyer || busy.Contains(seller))
                        continue;
                    var sellerTrade = TradeOf(seller.State.Person.Id);
                    foreach (var goods in Goodsfor(buyer, trade))
                    {
                        // What goes off is bought for what sells (up to what they like to hold, none while some of theirs goes off tonight).
                        bool perishes = Goods(goods)?.Keeps > 0;
                        if (perishes && GoingOff(buyer, goods, t) > 0)
                            continue;
                        double want = Keep(buyer, goods) * (perishes ? 1 : 1.5) - Owned(buyer, goods);
                        // From a trader who sells it (at their price), or from someone who made it and does not sell it (wholesale).
                        bool fromTrader = sellerTrade != null && sellerTrade.Sells.Contains(goods);
                        // (What goes into work a machine may do they do not sell on: two millers would hand one another's grain round all day.)
                        if (!fromTrader && MakesOf(seller.State.Person).Any(m => m.Work.Length > 0 && m.Uses.ContainsKey(goods)))
                            continue;
                        // What goes off goes one way between two who sell it: to the one who holds less of it (the tavern buys the
                        // fishmonger's fish, she does not buy it back to sell again: that left her short and buying dear, LifeCarry).
                        if (perishes && fromTrader && Keep(seller, goods) < Keep(buyer, goods))
                            continue;
                        double spare = Have(seller.State.Stock, goods) - (fromTrader ? Keep(seller, goods) * .5 : 0);
                        double price = fromTrader ? PriceOf(seller.State.Person.Id, goods) : Math.Round(PriceOf(buyer.State.Person.Id, goods) * .6 * 10) / 10;
                        if (fromTrader && Owned(buyer, goods) >= Keep(buyer, goods) * .5)
                            continue;
                        double n = Math.Floor(Math.Min(Math.Min(want, spare), price > 0 ? (buyer.State.Money - 2) / price : 0));
                        if (n >= 1)
                            Deal(seller, buyer, goods, n, price, place, t);
                    }
                }
            }
        }

        /// <summary>What a trader buys: what they say they buy, and what their making uses.</summary>
        IEnumerable<string> Goodsfor(Resident r, LifeTrade trade) =>
            trade.Buys.Concat(MakesOf(r.State.Person).SelectMany(m => m.Uses.Keys)).Distinct().OrderBy(g => g, StringComparer.Ordinal);

        bool Uses(LifePerson p, string goods) => MakesOf(p).Any(m => m.Uses.ContainsKey(goods));

        double Keep(Resident r, string goods) => TradeOf(r.State.Person.Id) is LifeTrade trade && trade.Keep.TryGetValue(goods, out double k) ? k : 0;

        /// <summary>A sale: n of goods from seller (null: the ship) to buyer (null: the ship), at price each.</summary>
        void Deal(Resident seller, Resident buyer, string goods, double n, double price, LifePlace place, double t)
        {
            double coins = Math.Round(n * price * 10) / 10;
            if (seller != null)
            {
                Add(seller.State.Stock, goods, -n);
                seller.State.Money += coins;
            }
            if (buyer != null)
            {
                Add(buyer.State.Stock, goods, n);
                buyer.State.Money -= coins;
            }
            var talk = new LifeTalk
            {
                Kind = "trade", Outcome = "ok", A = seller?.State.Person.Id ?? "ship", B = buyer?.State.Person.Id ?? "ship", Place = place.Id, Time = t,
                Seconds = Minute, Amount = coins, Detail = goods + ":" + n,
            };
            Talks.Add(talk);
            Emit(new LifeEvent { Kind = LifeEvent.Kinds.Talk, Time = t, Seconds = talk.Seconds, Person = talk.A, Other = talk.B, Place = talk.Place, Doing = "trade", Talk = talk });
        }

        /// <summary>A catch carried home: some of it goes into the larder (a fisher's family eats fish), the rest stays to be sold.</summary>
        void Home(Resident r)
        {
            if (!Trading || r.State.Place != r.State.Person.Home || r.State.Person.Home.Length == 0)
                return;
            foreach (var food in r.State.Stock.Keys.Where(g => Goods(g)?.Food == true && TradeOf(r.State.Person.Id)?.Sells.Contains(g) != true).ToList())
            {
                if (!_larders.TryGetValue(r.State.Person.Home, out var larder))
                    _larders[r.State.Person.Home] = larder = new SortedDictionary<string, double>(StringComparer.Ordinal);
                // (What was bought to be brought to somebody is not for their own.)
                double held = MindDeeds ? r.State.Plans.Where(p => p.Steps != null && p.Part && Now <= p.Before).SelectMany(p => p.Steps).Where(x => x.What == food && (x.Do == "give" || x.Do == "put")).Sum(x => x.Amount) : 0;
                double n = Math.Min(Math.Floor(Have(r.State.Stock, food) - held), Math.Max(0, 2 * MealsWanted(r.State.Person.Home) - Meals(r.State.Person.Home)));
                if (n >= 1)
                {
                    Add(r.State.Stock, food, -n);
                    Add(larder, food, n);
                    FeedsSmall(r.State.Person.Home);
                }
            }
        }

        /// <summary>A shopping trip: food for the larder, a few meals' worth, from a keeper who sells food (at the place's turn).</summary>
        bool StockUp(Resident buyer, Resident keeper, LifePlace place, double t)
        {
            var home = buyer.State.Person.Home;
            if (home.Length == 0 || Meals(home) >= 2 * MealsWanted(home))
                return false;
            var food = Wanted(keeper, "eat");
            if (food == null)
                return false;
            double price = PriceOf(keeper.State.Person.Id, food);
            double n = Math.Floor(Math.Min(Math.Min(2 * MealsWanted(home) - Meals(home), Have(keeper.State.Stock, food)), price > 0 ? (buyer.State.Money - 1) / price : 0));
            if (n < 1)
                return false;
            Deal(keeper, buyer, food, n, price, place, t);
            if (!_larders.TryGetValue(home, out var larder))
                _larders[home] = larder = new SortedDictionary<string, double>(StringComparer.Ordinal);
            Add(buyer.State.Stock, food, -n);
            Add(larder, food, n);
            ShortMeasure(keeper, buyer, place, t);
            FeedsSmall(home);
            return true;
        }

        // ── the day's trade, for the log ──

        /// <summary>Each day's end as it stood (sellers' goods and prices, the town's money, the larders), written as the days go by.</summary>
        // (A state keeps the last few: LifeSaving.)
        [LifeNotSaved] readonly Dictionary<int, LifeDayEnd> _days = new Dictionary<int, LifeDayEnd>();
        int _snapped = int.MinValue;

        string Sellers()
        {
            var parts = new List<string>();
            foreach (var trade in _town.Trades)
                if (_byId.TryGetValue(trade.Who, out var r))
                    parts.Add(Tongue.F($"{Name(trade.Who)}：{string.Join(Tongue.S("、"), trade.Sells.Select(g => Tongue.F($"{(Goods(g)?.Name ?? g)} {Have(r.State.Stock, g).ToString("0")}（{PriceOf(trade.Who, g).ToString("0.0")} 文）")))}"));
            return string.Join(Tongue.S("；"), parts);
        }

        double MoneyNow => _people.Where(x => !x.Gone).Sum(x => x.State.Money);
        // In the larders' order (a map whose order a state read back does not keep: with parts of a meal in it, the sum would differ in its last bit).
        double MealsNow => _larders.OrderBy(l => l.Key, StringComparer.Ordinal).Sum(l => l.Value.Where(kv => Goods(kv.Key)?.Food == true).Sum(kv => kv.Value * Goods(kv.Key).Meals));

        /// <summary>Called as the ledger moves on: the days that have ended since, as they stood at their end.</summary>
        void Snap(double t)
        {
            if (!Trading)
                return;
            int day = DayOf(t) - 1;
            if (_snapped == int.MinValue)
                _snapped = DayOf(Start) - 1;
            while (_snapped < day)
            {
                ++_snapped;
                // The player's too, once they live here (and their day's numbers: PlayerDays).
                PlayerUpkeep(_snapped);
                // A day's living paid at its end: whoever has not got it is worried.
                if (Aging)
                    AgedUpkeep();
                else if (_town.Upkeep > 0)
                    foreach (var r in _people.Where(x => !x.Gone && x.State.Person.Habit.Count > 0))
                    {
                        double pay = Math.Min(r.State.Money, _town.Upkeep);
                        r.State.Money -= pay;
                        if (pay < _town.Upkeep)
                            r.State.Mood = Math.Max(-1, r.State.Mood - .1);
                    }
                if (!Aging)
                    Pool();
                GoOff(_snapped);
                CraftDay(_snapped);
                // Settled tabs are gone (each choice and place's turn looks through the debts).
                _debts.RemoveAll(d => d.Amount <= 1e-9);
                _days[_snapped] = new LifeDayEnd
                {
                    Sellers = Sellers(), Money = MoneyNow, Meals = MealsNow, Owed = _debts.Sum(d => d.Amount),
                    Purses = _people.Where(x => !x.Gone && x.State.Person.Habit.Count > 0).ToDictionary(x => x.State.Person.Id, x => x.State.Money, StringComparer.Ordinal),
                    Moods = _people.Where(x => !x.Gone && x.State.Person.Habit.Count > 0).ToDictionary(x => x.State.Person.Id, x => x.State.Mood, StringComparer.Ordinal),
                };
            }
        }

        /// <summary>
        /// One family, one purse (the least of 4.1's households, until they are their own): at a day's end the money of those who share a
        /// home is put together and shared out evenly, so the wife buying the food spends what the husband got for the fish.
        /// </summary>
        void Pool()
        {
            foreach (var home in _people.Where(x => !x.Gone && x.State.Person.Habit.Count > 0 && x.State.Person.Home.Length > 0).GroupBy(x => x.State.Person.Home))
            {
                var family = home.ToList();
                if (family.Count < 2)
                    continue;
                double each = family.Sum(x => x.State.Money) / family.Count;
                foreach (var x in family)
                    x.State.Money = each;
            }
        }

        /// <summary>
        /// A wage earned in someone else's shop (the keeper trades): paid out of the keeper's purse, as far as it goes, not out of nowhere.
        /// True when it is (the caller then does not pay it).
        /// </summary>
        bool PaidByKeeper(Resident r, double wage)
        {
            if (!Trading || wage <= 0)
                return false;
            var place = _town.Place(r.State.Person.Work);
            if (place == null || place.Keeper.Length == 0 || place.Keeper == r.State.Person.Id || TradeOf(place.Keeper) == null || !_byId.TryGetValue(place.Keeper, out var keeper))
                return false;
            double pay = Math.Max(0, Math.Min(wage, keeper.State.Money));
            keeper.State.Money -= pay;
            r.State.Money += pay;
            return true;
        }

        /// <summary>The town's money and the meals in its larders at the end of a day (now, for a day not ended yet).</summary>
        public (double Money, double Meals) Ended(int day) => _days.TryGetValue(day, out var d) ? (d.Money, d.Meals) : (MoneyNow, MealsNow);

        /// <summary>How a day ended (a day the ledger has gone past, in a trading town), or null.</summary>
        public LifeDayEnd DayEnd(int day) => _days.TryGetValue(day, out var d) ? d : null;

        /// <summary>The day's trade in a few lines: what each seller has and asks at its end; the ship; who went hungry; what changed hands.</summary>
        public string Economy(int day)
        {
            if (!Trading)
                return "";
            var text = new System.Text.StringBuilder();
            string sellers = _days.TryGetValue(day, out var ended) ? ended.Sellers : Sellers();
            var (money, meals) = Ended(day);
            text.Append(Tongue.F($"  买卖（这天结束时）：{sellers}\n"));
            int trades = Talks.Count(x => x.Kind == "trade" && DayOf(x.Time) == day);
            int ship = Talks.Count(x => x.Kind == "trade" && DayOf(x.Time) == day && (x.A == "ship" || x.B == "ship"));
            int soldOut = Talks.Count(x => x.Kind == "buy" && x.Outcome == "soldout" && DayOf(x.Time) == day);
            text.Append(Tongue.F($"  这天成交 {trades} 笔（跟船的 {ship} 笔）{(_town.Ship != null ? ShipDay(day) ? _town.Ship.Vehicle == "ship" ? Tongue.S("，船来了") : Tongue.F($"，{VehicleKind(_town.Ship.Vehicle).Name}来了") : day % Math.Max(1, _town.Ship.Every) == _town.Ship.Every - 1 ? Tongue.S("，该来船，起了风浪没来") : "" : "")}，卖完了没吃上的 {soldOut} 回；镇上的钱共 {money.ToString("0")} 文，各家存的吃的共 {meals.ToString("0")} 顿\n"));
            text.Append(GoodsLines(day));
            return text.ToString();
        }
    }
}
