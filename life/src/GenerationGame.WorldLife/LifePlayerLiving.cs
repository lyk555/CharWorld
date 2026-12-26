using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>A day of the player's living (P2): what they earned and spent, what they ate, how many loads they carried, where they slept, how hungry and tired they got; their coins at its end.</summary>
    public sealed class LifePlayerDay
    {
        public double Earned, Spent, Money = double.NaN;
        public int Meals, Trips;
        /// <summary>Where they slept that night: 铺位 (a bunk paid for), 露宿 (anywhere else); "" not at all.</summary>
        public string Slept = "";
        public double MostHungry, MostTired;
    }

    /// <summary>
    /// The player living their days (Docs/PlayerInWorld_Plan_20261210.md 6, P2): hungry and tired as anyone is, softly (worn out they
    /// carry slower, cannot run, and look it); a day's living paid as everyone pays it; buying what a shop has, at its price now, on the
    /// tab if they are trusted; a meal or a drink where food is sold; a bunk at the tavern for the night (else sleeping rough, which rests
    /// less); carrying loads off the quay for their owners, paid by the trip, as the dockers are; paying back what they owe and asking for
    /// what is owed to them. It all begins the first time they are somewhere (a world they never come into is as it was).
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>The player's deed of working where they are (detail what at: carry, loads off the quay); ended as a wait is.</summary>
        public const string WorkDeed = "work";

        // Whether the player lives in the town yet (they have been somewhere): their needs, a day's living.
        bool _playerLives;
        // Where they have a bunk, and until when (paid for the night).
        string _playerBed = "";
        double _playerBedUntil = double.NegativeInfinity;
        bool _playerSleepsWell;
        double _playerTripPay, _playerPaidTo;
        readonly SortedDictionary<int, LifePlayerDay> _playerDays = new SortedDictionary<int, LifePlayerDay>();

        /// <summary>The player's days so far (P2), by day.</summary>
        public IReadOnlyDictionary<int, LifePlayerDay> PlayerDays => _playerDays;

        /// <summary>How hungry and how tired the player is now (0 none; about 1 pressing; 1.5 the most).</summary>
        public double PlayerHunger => _playerLives ? Clamp(_player.State.Hunger + Rise(true, Now)) : 0;
        public double PlayerTiredness => _playerLives ? Clamp(_player.State.Tired + Rise(false, Now)) : 0;

        /// <summary>Worn out (very hungry or very tired): they cannot run, carry slower, and people see it on them.</summary>
        public bool PlayerWorn => PlayerHunger > 1 || PlayerTiredness > 1.1;

        /// <summary>Where the player has a bunk tonight ("" none).</summary>
        public string PlayerBed => _playerBedUntil > Now ? _playerBed : "";

        /// <summary>Whether that is in the house they are in (upstairs by the beds is another place, the home over the tavern, but the same house).</summary>
        public bool PlayerByBed => PlayerBed.Length > 0 && PlayerPlace.Length > 0
            && (PlayerBed == PlayerPlace || _town.Place(PlayerBed) is LifePlace bed && bed.Building.Length > 0 && _town.Place(PlayerPlace) is LifePlace here && here.Inside && here.Building == bed.Building);

        /// <summary>While they sleep: whether it is in that bunk (else where they lay down).</summary>
        public bool PlayerSleepsWell => _playerSleepsWell;

        // How much hungrier (or more tired) they have got by `t` since their needs were last brought up to date.
        double Rise(bool hunger, double t)
        {
            double hours = Math.Max(0, t - _player.Since) / Hour;
            var s = _player.State;
            bool sleeping = s.Doing == "sleep";
            if (hunger)
                return hours / 6.5 * (sleeping ? .3 : 1);
            return sleeping ? -hours / (_playerSleepsWell ? 6.5 : 9.5) : hours / 16 * (s.Doing == "work" ? 1.15 : 1);
        }

        /// <summary>The player's needs brought up to this moment (at each thing they do and each thing the world does to them).</summary>
        void PlayerNeedsTo(double t)
        {
            if (!_playerLives)
            {
                _player.Since = t;
                return;
            }
            var s = _player.State;
            double hunger = Rise(true, t), tired = Rise(false, t);
            s.Hunger = Clamp(s.Hunger + hunger);
            s.Tired = Clamp(s.Tired + tired);
            _player.Since = Math.Max(_player.Since, t);
            var day = PlayerDayOf(t);
            day.MostHungry = Math.Max(day.MostHungry, s.Hunger);
            day.MostTired = Math.Max(day.MostTired, s.Tired);
        }

        LifePlayerDay PlayerDayOf(double t)
        {
            int day = DayOf(t);
            if (!_playerDays.TryGetValue(day, out var d))
                _playerDays[day] = d = new LifePlayerDay();
            return d;
        }

        // The first time they are somewhere: they live here from now (a little hungry, a little tired).
        void PlayerBegins(double t)
        {
            if (_playerLives)
                return;
            _playerLives = true;
            _player.Since = t;
            _player.State.Hunger = .3;
            _player.State.Tired = .2;
            ComeOut();
        }

        // A day's living at its end (Snap), as everyone pays it; their coins at the day's end.
        void PlayerUpkeep(int day)
        {
            if (!_playerLives || _last.TryGetValue(PaidKey, out double paid) && day <= paid)
                return;
            PlayerNeedsTo((day + 1) * Day);
            var d = _playerDays.TryGetValue(day, out var had) ? had : _playerDays[day] = new LifePlayerDay();
            if (_town.Upkeep > 0)
            {
                double pay = Math.Min(_player.State.Money, _town.Upkeep);
                _player.State.Money -= pay;
                d.Spent += pay;
            }
            d.Money = _player.State.Money;
        }

        // ── at a shop, a stall, the tavern ──

        /// <summary>What the player can buy, eat or drink from someone who trades here, a bunk from a tavern's keeper, debts to settle with them (PlayerChoices).</summary>
        void PlayerDealings(Resident r, LifePlace place, List<LifeChoice> list)
        {
            string id = r.State.Person.Id;
            var trade = TradeOf(id);
            if (trade != null && (place.Keeper == id || place.Id == r.State.Person.Work))
            {
                foreach (string g in trade.Sells)
                    if (Have(r.State.Stock, g) >= 1 && Goods(g) is LifeGoods goods)
                        list.Add(new LifeChoice { Kind = "buy", Label = Tongue.F($"买{goods.Name}"), Detail = g, Amount = PriceOf(id, g) });
                if ((Feeds(place) || SellsFood(place)) && Wanted(r, "eat") != null)
                    list.Add(new LifeChoice { Kind = "eat", Label = Tongue.S("在这儿吃一顿"), Detail = "eat", Amount = Charge(place, "eat") });
                if (place.Kind == "tavern" && Wanted(r, "drink") != null)
                    list.Add(new LifeChoice { Kind = "drink", Label = Tongue.S("喝一杯", "deal"), Detail = "drink", Amount = Charge(place, "drink") });
                // What they carry that this one buys (wholesale, as from anyone who does not trade in it), while they want it and can pay.
                foreach (string g in Goodsfor(r, trade))
                    if (Have(_player.State.Stock, g) >= 1 && SellPrice(r, g) is double price && price > 0)
                        list.Add(new LifeChoice { Kind = "sell", Label = Tongue.F($"卖{(Goods(g)?.Name ?? g)}"), Detail = g, Amount = price });
            }
            // Something made in this town that they have a use for themselves.
            foreach (string g in _player.State.Stock.Where(kv => kv.Value >= 1).Select(kv => kv.Key))
                if (list.All(c => c.Kind != "sell" || c.Detail != g) && UsefulPrice(r, g) is double worth && worth > 0)
                    list.Add(new LifeChoice { Kind = "sell", Label = Tongue.F($"卖{(Goods(g)?.Name ?? g)}"), Detail = g, Amount = worth });
            if (place.Kind == "tavern" && place.Keeper == id && PlayerBed != place.Id)
                list.Add(new LifeChoice { Kind = "lodge", Label = Tongue.S("租个铺位过夜"), Detail = place.Id, Amount = Lodging(place) });
            var owed = Debt(PlayerId, id);
            if (owed != null && _player.State.Money >= 1)
                list.Add(new LifeChoice { Kind = "repay", Label = Tongue.S("还账"), Detail = id, Amount = Math.Min(owed.Amount, Math.Floor(_player.State.Money)) });
            var theirs = Debt(id, PlayerId);
            if (theirs != null)
                list.Add(new LifeChoice { Kind = "collect", Label = Tongue.S("讨账"), Detail = id, Amount = theirs.Amount });
        }

        /// <summary>What a trader gives the player for one of it: what they pay anyone who does not trade in it (six tenths of their own price), while
        /// they want more of it and have the coins; 0 when they will not buy.</summary>
        double SellPrice(Resident buyer, string goods)
        {
            bool perishes = Goods(goods)?.Keeps > 0;
            double want = Keep(buyer, goods) * (perishes ? 1 : 1.5) - Owned(buyer, goods);
            double price = Math.Round(PriceOf(buyer.State.Person.Id, goods) * .6 * 10) / 10;
            return want >= 1 && buyer.State.Money - 2 >= price ? price : 0;
        }

        /// <summary>A night's bunk at a tavern: what a meal there costs (two coins at the least).</summary>
        double Lodging(LifePlace place) => Math.Max(2, Charge(place, "eat"));

        /// <summary>How far someone would let another run up a tab with them (as for anyone buying on the tab).</summary>
        double CreditLimit(Resident keeper, string buyer) =>
            4 + 26 * keeper.State.Person.Trait("warm") * Math.Max(0, keeper.State.Close(buyer) + .5) - 8 * keeper.State.Short;

        /// <summary>The player's dealing with someone here (PlayerDo): bought, eaten, drunk, a bunk, a debt paid back or asked for; null: not one of these.</summary>
        LifeTalk PlayerDeals(LifeDeed deed, Resident r, double t)
        {
            if (PlayerAsked(deed, r, t) is LifeTalk asked)
                return asked;
            if (!(deed.Kind == "buy" && Trading && Goods(deed.Detail) != null || deed.Kind == "eat" || deed.Kind == "drink" || deed.Kind == "lodge" || deed.Kind == "repay" || deed.Kind == "collect" || deed.Kind == "sell"))
                return null;
            var s = r.State;
            string id = s.Person.Id;
            var place = _town.Place(s.Place);
            var me = _player.State;
            var talk = new LifeTalk { Kind = deed.Kind, A = PlayerId, B = id, Place = s.Place, Time = t, Seconds = 1.5 * Minute, Outcome = "ok", Detail = deed.Detail };
            if (_present.TryGetValue(s.Place, out var here))
                talk.Saw.AddRange(here.Where(x => x != r && x != _player && Awake(x)).Select(x => x.State.Person.Id));
            var day = PlayerDayOf(t);
            switch (deed.Kind)
            {
                case "buy":
                case "eat":
                case "drink":
                {
                    string goods = deed.Kind == "buy" ? deed.Detail : Wanted(r, deed.Kind);
                    double price = deed.Kind == "buy" ? PriceOf(id, goods ?? "") : Charge(place, deed.Kind);
                    talk.Kind = "buy";
                    talk.Detail = deed.Kind + ":" + goods;
                    talk.Amount = price;
                    if (goods == null || Have(s.Stock, goods) < 1)
                    {
                        talk.Outcome = "soldout";
                        break;
                    }
                    if (!PlayerPays(r, price, talk, place, t))
                        break;
                    Add(s.Stock, goods, -1);
                    day.Spent += price;
                    if (deed.Kind == "buy")
                        Add(me.Stock, goods, 1);
                    else
                        PlayerEats(deed.Kind, t);
                    break;
                }
                case "sell":
                {
                    double price = TradeOf(id) != null ? SellPrice(r, deed.Detail) : 0;
                    bool own = price <= 0;
                    if (own)
                        price = UsefulPrice(r, deed.Detail);
                    if (price <= 0 || Have(me.Stock, deed.Detail) < 1)
                        return null;
                    talk.Amount = price;
                    Add(me.Stock, deed.Detail, -1);
                    Add(s.Stock, deed.Detail, 1);
                    s.Money -= price;
                    me.Money += price;
                    if (own && Goods(deed.Detail) is LifeGoods g && (g.Does.Kept || g.Does.Carries.Length > 0))
                    {
                        Add(s.Stock, g.Id, -1);
                        TakeInUse(r, g, t);
                    }
                    day.Earned += price;
                    break;
                }
                case "lodge":
                {
                    double price = Lodging(place);
                    talk.Amount = price;
                    if (!PlayerPays(r, price, talk, place, t))
                        break;
                    day.Spent += price;
                    _playerBed = place.Id;
                    // The night: till ten tomorrow (or tonight's, past midnight).
                    _playerBedUntil = (DayOf(t - 4 * Hour) + 1) * Day + 10 * Hour;
                    break;
                }
                case "repay":
                {
                    var debt = Debt(PlayerId, id);
                    double pay = debt == null ? 0 : Math.Min(debt.Amount, Math.Floor(me.Money));
                    if (pay < 1)
                        return null;
                    Pay(_player, r, debt, pay);
                    day.Spent += pay;
                    talk.Amount = pay;
                    talk.Outcome = debt.Amount <= 1e-9 ? "paid" : "part";
                    Nudge(r, PlayerId, .05, debt.Amount <= 1e-9 ? Tongue.S("账还清了") : null);
                    break;
                }
                case "collect":
                {
                    var debt = Debt(id, PlayerId);
                    if (debt == null)
                        return null;
                    talk.Seconds = 3 * Minute;
                    double can = Math.Floor(Math.Max(0, s.Money - 2));
                    if (can >= debt.Amount)
                    {
                        talk.Amount = debt.Amount;
                        Pay(r, _player, debt, debt.Amount);
                        talk.Outcome = "paid";
                    }
                    else if (can >= 1)
                    {
                        talk.Amount = can;
                        Pay(r, _player, debt, can);
                        talk.Outcome = "part";
                    }
                    else
                    {
                        talk.Amount = debt.Amount;
                        talk.Outcome = "begged";
                        debt.Promised = t + 2 * Day;
                    }
                    debt.Asked = t;
                    day.Earned += talk.Outcome == "begged" ? 0 : talk.Amount;
                    Nudge(r, PlayerId, -.03, null);
                    break;
                }
            }
            Record(talk, _player, r, t);
            return talk;
        }

        /// <summary>The player pays this (or, short of it, has it put on the tab if the seller lets them): false when refused.</summary>
        bool PlayerPays(Resident seller, double price, LifeTalk talk, LifePlace place, double t)
        {
            var me = _player.State;
            if (me.Money >= price)
            {
                me.Money -= price;
                seller.State.Money += price;
                Nudge(seller, PlayerId, .01, null);
                return true;
            }
            var debt = Debt(PlayerId, seller.State.Person.Id);
            double owed = debt?.Amount ?? 0;
            talk.Kind = talk.Kind == "lodge" ? "lodge" : "credit";
            if (owed + price <= CreditLimit(seller, PlayerId))
            {
                if (debt == null)
                    _debts.Add(debt = new LifeDebt { Debtor = PlayerId, Creditor = seller.State.Person.Id, Since = t, Why = talk.Kind == "lodge" ? Tongue.S("赊的铺位钱") : Why(place) });
                debt.Amount += price;
                talk.Notable = owed == 0;
                return true;
            }
            talk.Outcome = "refused";
            talk.Notable = true;
            talk.News = NewNews("refused", seller.State.Person.Id, PlayerId, place.Id, t, owed, .35);
            Witnessed(talk, t);
            return false;
        }

        /// <summary>The player eats (a meal: not hungry after it) or drinks (half as hungry, if they were).</summary>
        void PlayerEats(string kind, double t)
        {
            var s = _player.State;
            if (kind == "drink")
            {
                if (s.Hunger > .5)
                    s.Hunger *= .5;
                return;
            }
            s.Hunger = 0;
            ++PlayerDayOf(t).Meals;
        }

        /// <summary>What the player can eat of what they carry (food bought, a meal each), the first by name; null none.</summary>
        public string PlayerFood => _player.State.Stock.Where(kv => kv.Value >= 1 && Goods(kv.Key)?.Food == true).Select(kv => kv.Key).FirstOrDefault();

        // ── carrying off the quay ──

        /// <summary>Whether the player could carry loads here now for whoever owns them (goods lie here to be carried in, or the ship is in to bring some).</summary>
        public bool PlayerCanCarry
        {
            get
            {
                var here = _town.Place(PlayerPlace);
                if (here == null || !Trading || !CarryHours(Now))
                    return false;
                return _piles.Any(p => p.Place == here.Id && p.Owner != PlayerId && p.Count > 1e-9) || _town.Ship?.At == here.Id && ShipIn(Now);
            }
        }

        bool CarryHours(double t) => HourOf(t) >= 6 && HourOf(t) < 21 && WeatherAt(t).Sky != LifeSky.Storm;

        /// <summary>
        /// A carrier's pay for a trip from here, as the dockers who carry here are paid (their wage, by the hour of the walk there and
        /// back and the taking up and putting down): the player is paid as they are.
        /// </summary>
        double CarryPay(LifePlace here, double walk)
        {
            var carriers = _people.Where(x => !x.Gone && Carries(x, here)).ToList();
            double wage = carriers.Count > 0 ? carriers.Average(x => WageOf(x.State.Person)) : 1;
            return wage * (2 * walk + 4 * Minute) / Hour;
        }

        void PlayerWorks(string what, double t)
        {
            if (what == "job")
            {
                PlayerWorksForHire(t);
                return;
            }
            if (what != "carry" || !PlayerCanCarry)
                return;
            PlayerRest("work", "carry", double.PositiveInfinity, t);
            _playerPaidTo = t;
            if (!PlayerTakesLoad(t))
                PlayerQueue(t + 10 * Minute);
        }

        // A load taken up off a pile here, for an owner who can pay for the trip; its trip's end is the player's next moment.
        bool PlayerTakesLoad(double t)
        {
            var here = _town.Place(PlayerPlace);
            if (here == null || !CarryHours(t))
                return false;
            foreach (var pile in _piles)
            {
                if (pile.Place != here.Id || pile.Count <= 1e-9 || pile.Owner == PlayerId || !(_town.Place(pile.To) is LifePlace dest) || dest.Gone
                    || !_byId.TryGetValue(pile.Owner, out var owner) || owner.Gone)
                    continue;
                // Worn out, slower.
                double walk = _routes.Metres(here.At, dest.At) / 1.3 * Pace * (PlayerWorn ? 1.3 : 1);
                if (owner.State.Money < CarryPay(here, walk))
                    continue;
                double n = Math.Min(pile.Count, Trip(Goods(pile.Goods)));
                pile.Count -= n;
                _player.Load = new LifePile { Place = pile.Place, Owner = pile.Owner, Goods = pile.Goods, To = pile.To, Count = n, Since = t };
                // Paid for the walk as anyone walks it (not for their being slow).
                _playerTripPay = CarryPay(here, _routes.Metres(here.At, dest.At) / 1.3 * Pace);
                _loaded = true;
                if (pile.Count <= 1e-9)
                {
                    _piles.Remove(pile);
                    if (!_piles.Any(x => x.Place == here.Id))
                        GoodsDay(t).Cleared = t;
                }
                PlayerQueue(t + 2 * walk + 4 * Minute);
                return true;
            }
            return false;
        }

        // The load brought in: into its owner's stock, the trip paid (what they cannot pay now, owed).
        void PlayerDelivers(double t)
        {
            var load = _player.Load;
            if (load == null)
                return;
            _player.Load = null;
            _loaded = AnyLoad();
            if (!_byId.TryGetValue(load.Owner, out var owner) || owner.Gone)
            {
                PutDown(_player, PlayerPlace, t, load);
                return;
            }
            Add(owner.State.Stock, load.Goods, load.Count);
            double due = _playerTripPay;
            double pay = Math.Max(0, Math.Min(due, owner.State.Money));
            owner.State.Money -= pay;
            _player.State.Money += pay;
            if (due - pay >= 1)
            {
                var debt = Debt(owner.State.Person.Id, PlayerId);
                if (debt == null)
                    _debts.Add(debt = new LifeDebt { Debtor = owner.State.Person.Id, Creditor = PlayerId, Since = t, Why = Tongue.S("扛货的钱") });
                debt.Amount += due - pay;
            }
            var day = PlayerDayOf(t);
            day.Earned += pay;
            ++day.Trips;
            var goodsDay = GoodsDay(t);
            goodsDay.Trips[PlayerId] = (goodsDay.Trips.TryGetValue(PlayerId, out int trips) ? trips : 0) + 1;
        }

        /// <summary>
        /// Working where the ship ties up while it is in: paid by the hour from the ship, as the dockers are (their wage, less what working
        /// costs them), up to this moment.
        /// </summary>
        void PlayerWage(double t)
        {
            var ship = _town.Ship;
            double from = _playerPaidTo;
            _playerPaidTo = Math.Max(_playerPaidTo, t);
            // Working for someone: by the hour out of their purse, as their hands are (P3).
            if (_player.State.Doing == "work" && _playerWait == "job")
            {
                double had = _player.State.Money;
                PaidByEmployer(_player, Math.Max(0, t - from) / Hour);
                if (_byId.TryGetValue(PlayerBoss, out var boss) && !boss.Gone)
                    WorksFor(_player, boss, Math.Max(0, t - from) / Hour, t, _player.State.Master == PlayerBoss);
                PlayerDayOf(t).Earned += _player.State.Money - had;
                return;
            }
            if (ship == null || _player.State.Doing != "work" || PlayerPlace != ship.At || !(_town.Place(ship.At) is LifePlace quay) || t <= from)
                return;
            int day = DayOf(from);
            if (!ShipDay(day))
                return;
            double hours = Math.Max(0, Math.Min(t, day * Day + ship.To * Hour) - Math.Max(from, day * Day + ship.From * Hour)) / Hour;
            if (hours <= 0)
                return;
            var carriers = _people.Where(x => !x.Gone && Carries(x, quay)).ToList();
            double wage = carriers.Count > 0 ? carriers.Average(x => WageOf(x.State.Person) - x.State.Person.Cost) : 1;
            double pay = Math.Max(0, wage) * hours;
            _player.State.Money += pay;
            PlayerDayOf(t).Earned += pay;
        }

        // At the work's next moment: a load brought in, the next taken up; none to be had, done (or, the ship in, waiting for some).
        string PlayerWorkGoesOn(double t)
        {
            PlayerWage(t);
            PlayerDelivers(t);
            if (PlayerTakesLoad(t))
                return null;
            var here = _town.Place(PlayerPlace);
            if (here != null && CarryHours(t) && _town.Ship?.At == here.Id && ShipIn(t))
            {
                PlayerQueue(t + 10 * Minute);
                return null;
            }
            return !CarryHours(t) ? (WeatherAt(t).Sky == LifeSky.Storm ? Tongue.S("起了风浪，收工") : Tongue.S("天黑了，收工")) : Tongue.S("货扛完了，收工");
        }

        // Stopped in the middle of a trip: the load is put back where they are (not paid).
        void PlayerPutsDown(double t)
        {
            if (_player.Load != null)
                PutDown(_player, PlayerPlace.Length > 0 ? PlayerPlace : _player.Load.Place, t);
        }

        // Goods of theirs landed somewhere the player is working: they take some up now.
        void PlayerSeesLanded(LifePlace place, double t)
        {
            if (_player.State.Doing == "work" && _player.Load == null && PlayerPlace == place.Id && _playerDueAt > t + 2 * Minute)
                PlayerQueue(t + 2 * Minute);
        }
    }
}
