using System;
using System.Collections.Generic;
using System.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// Goods lying somewhere, someone's, to be carried in (Docs/WorldPhysics_Plan_20261210.md 4.1, 4.2): what came off the ship onto
    /// the quay, waiting for the trips that take it to its owner's shop; or a trip's load, in someone's hands on the way (Place where
    /// it was taken up, Since when).
    /// </summary>
    public sealed class LifePile
    {
        public string Place = "", Owner = "", Goods = "", To = "";
        public double Count;
        /// <summary>When it was put down there (a load: when it was taken up).</summary>
        public double Since;
    }

    /// <summary>
    /// A day's goods for the town log: what came off the ship to be carried in (by owner and goods), the trips each carrier made, when
    /// the last of it was in (NaN: not that day), what was still lying out at the day's end; what went off (by holder and goods); what
    /// the rain ruined (by owner and goods).
    /// </summary>
    public sealed class LifeGoodsDay
    {
        public SortedDictionary<string, double> Landed = new SortedDictionary<string, double>(StringComparer.Ordinal);
        public SortedDictionary<string, int> Trips = new SortedDictionary<string, int>(StringComparer.Ordinal);
        public double Cleared = -1;
        public string Left = "";
        public SortedDictionary<string, double> Spoiled = new SortedDictionary<string, double>(StringComparer.Ordinal);
        public SortedDictionary<string, double> Ruined = new SortedDictionary<string, double>(StringComparer.Ordinal);
        /// <summary>What happened to the things with a name (LifeThings): broken, left to be mended, mended; each with its time.</summary>
        public List<string> Things = new List<string>();
        /// <summary>What came of the town's crafts (LifeCraft): something being worked out, made for the first time, learnt, lost; each with its time.</summary>
        public List<string> Crafts = new List<string>();
        /// <summary>The machines someone was at (LifeMachines), by id.</summary>
        public SortedDictionary<string, LifeMachineDay> Machines = new SortedDictionary<string, LifeMachineDay>(StringComparer.Ordinal);

        public bool Any => Machines.Count > 0 || Crafts.Count > 0 || Landed.Count > 0 || Trips.Count > 0 || Left.Length > 0 || Spoiled.Count > 0 || Ruined.Count > 0 || Things.Count > 0;
    }

    /// <summary>
    /// The goods' places and their own few laws (Docs/WorldPhysics_Plan_20261210.md 4.1, 4.2, 4.5; W1): goods with a size (life.goods
    /// size, per) bought off the ship are put down on the quay, the buyer's, and carried in a trip at a time: by whoever works there and
    /// neither makes nor trades (the dockers), paid by the owner for the time a trip takes, or by the owner, short of them, when nobody
    /// carries; what lies out in the open and is ruined by the wet (wet = "ruins") goes in the rain; what keeps only so long (keeps,
    /// days; longer in the cold) goes off, the oldest first. A town whose goods say none of it is as it was.
    /// </summary>
    public sealed partial class LifeWorld
    {
        readonly List<LifePile> _piles = new List<LifePile>();
        // A state keeps the last few (LifeSaving), as it does the days' ends.
        [LifeNotSaved] readonly SortedDictionary<int, LifeGoodsDay> _goodsDays = new SortedDictionary<int, LifeGoodsDay>();
        // What is held of goods that go off, by holder ("p:" a person's stock, "l:" a home's larder) and goods: how many from each day.
        readonly SortedDictionary<string, SortedDictionary<int, double>> _fresh = new SortedDictionary<string, SortedDictionary<int, double>>(StringComparer.Ordinal);
        // The piles have been out in the weather up to here.
        double _weathered;

        /// <summary>Goods lying somewhere to be carried in, in the order they were put down.</summary>
        public IReadOnlyList<LifePile> Piles => _piles;

        /// <summary>What someone has in hand on a trip (null: nothing).</summary>
        public LifePile LoadOf(string id) => _byId.TryGetValue(id, out var r) ? r.Load : null;

        /// <summary>How many of it someone has: in their stock, lying out to be carried in, in someone's hands on the way.</summary>
        double Owned(Resident r, string goods)
        {
            double n = Have(r.State.Stock, goods);
            if (_piles.Count == 0 && !_loaded)
                return n;
            string id = r.State.Person.Id;
            foreach (var pile in _piles)
                if (pile.Owner == id && pile.Goods == goods)
                    n += pile.Count;
            foreach (var x in _people)
                if (x.Load != null && x.Load.Owner == id && x.Load.Goods == goods)
                    n += x.Load.Count;
            // The player carrying it in (P2).
            if (_player.Load != null && _player.Load.Owner == id && _player.Load.Goods == goods)
                n += _player.Load.Count;
            return n;
        }

        // Whether anyone (the player too) has a load in hand.
        bool AnyLoad() => _player.Load != null || _people.Any(x => x.Load != null);

        // Whether anyone has a load in hand (Owned looks through them only then).
        bool _loaded;

        LifeGoodsDay GoodsDay(double t)
        {
            int day = DayOf(t);
            if (!_goodsDays.TryGetValue(day, out var d))
                _goodsDays[day] = d = new LifeGoodsDay();
            return d;
        }

        /// <summary>Who carries what lies at their work for others: someone who works there and neither makes nor trades (a docker), not hired out.</summary>
        bool Carries(Resident r, LifePlace place) =>
            Trading && place != null && r.State.Person.Work == place.Id && !Trades(r.State.Person) && r.State.Employer.Length == 0 && r.State.Master.Length == 0;

        /// <summary>
        /// Goods of a size just bought off the ship at a place: put down there, the buyer's, to be carried to where they keep their
        /// stock; whoever carries there and is at work is told (they take it up at once).
        /// </summary>
        void Land(LifePlace place, Resident owner, string goods, double n, double t)
        {
            Add(owner.State.Stock, goods, -n);
            string to = owner.State.Person.Work;
            var pile = _piles.FirstOrDefault(x => x.Place == place.Id && x.Owner == owner.State.Person.Id && x.Goods == goods && x.To == to);
            if (pile == null)
                _piles.Add(pile = new LifePile { Place = place.Id, Owner = owner.State.Person.Id, Goods = goods, To = to, Since = t });
            pile.Count += n;
            var day = GoodsDay(t);
            string key = owner.State.Person.Id + "|" + goods;
            day.Landed[key] = (day.Landed.TryGetValue(key, out double was) ? was : 0) + n;
            if (_present.TryGetValue(place.Id, out var here))
                foreach (var x in here)
                    if (x.Load == null && !x.State.Walking && x.State.Doing == "work" && Carries(x, place) && x.Next > t + 2 * Minute)
                        Queue(x, t + 2 * Minute);
            PlayerSeesLanded(place, t);
        }

        /// <summary>How many of it one trip carries: so many of what it is carried in (its size), each holding `per` of it.</summary>
        static double Trip(LifeGoods goods) => goods == null ? 1 : LifeGoods.TripOf(goods.Size) * Math.Max(1e-6, goods.Per);

        /// <summary>A trip's pay: the carrier's wage for the walk there and back and the taking up and putting down.</summary>
        double TripPay(Resident carrier, double seconds) => WageOf(carrier.State.Person) * (2 * seconds + 4 * Minute) / Hour;

        /// <summary>
        /// A trip (Choose): with a load, on to where it goes; at work where goods lie to be carried (and the owner can pay), or by goods of
        /// their own lying where they are with nobody to carry them, a load taken up. Null: nothing to carry.
        /// </summary>
        Choice? CarryChoice(Resident r, double t)
        {
            var s = r.State;
            if (r.Load != null)
            {
                if (_town.Place(r.Load.To) is LifePlace to && !to.Gone)
                    return new Choice { Place = to, Doing = "carry", Why = LifeWhy.Carry, Until = t + 3 * Minute, Score = 2 };
                // Nowhere to take it: put down where they are.
                PutDown(r, s.Place, t);
                return null;
            }
            if (_piles.Count == 0 || !r.Present || s.Walking || !(_town.Place(s.Place) is LifePlace here))
                return null;
            double hour = HourOf(t);
            if (hour < 6 || hour >= 21 || WeatherAt(t).Sky == LifeSky.Storm)
                return null;
            var habit = HabitChoice(r, t);
            bool carrier = Carries(r, here) && habit.Doing == "work" && habit.Place?.Id == here.Id;
            bool othersCarry = _present.TryGetValue(here.Id, out var present) && present.Any(x => x != r && x.Load == null && Carries(x, here) && x.State.Doing == "work");
            foreach (var pile in _piles)
            {
                if (pile.Place != here.Id || pile.Count <= 1e-9 || !(_town.Place(pile.To) is LifePlace dest) || dest.Gone)
                    continue;
                bool own = pile.Owner == s.Person.Id;
                if (!carrier && !(own && !othersCarry))
                    continue;
                if (!own)
                {
                    // Only for an owner who can pay for the trip.
                    if (!_byId.TryGetValue(pile.Owner, out var owner) || owner.Gone)
                        continue;
                    double walk = _routes.Metres(here.At, dest.At) / r.Speed * Pace;
                    if (owner.State.Money < TripPay(r, walk))
                        continue;
                }
                double n = Math.Min(pile.Count, Trip(Goods(pile.Goods)) * (_vehicles.Count > 0 && Goods(pile.Goods)?.Size.Length > 0 ? Hauls(r, here, dest, t) : 1));
                pile.Count -= n;
                r.Load = new LifePile { Place = pile.Place, Owner = pile.Owner, Goods = pile.Goods, To = pile.To, Count = n, Since = t };
                _loaded = true;
                if (pile.Count <= 1e-9)
                {
                    _piles.Remove(pile);
                    if (!_piles.Any(x => x.Place == here.Id))
                        GoodsDay(t).Cleared = t;
                }
                return new Choice { Place = dest, Doing = "carry", Why = LifeWhy.Carry, Until = t + 3 * Minute, Score = 2 };
            }
            return null;
        }

        /// <summary>
        /// Arrived somewhere (ArriveAt): a load brought where it goes is put into its owner's stock and the trip paid; at work where
        /// goods lie to be carried, or come for goods of their own, a load is taken up in a couple of minutes. How long they stay.
        /// </summary>
        double CarryStay(Resident r, LifePlace place, double t, double stay)
        {
            if (r.Load != null && r.State.Doing == "carry" && place != null && place.Id == r.Load.To)
            {
                var load = r.Load;
                r.Load = null;
                r.Hauling = "";
                _loaded = AnyLoad();
                if (_byId.TryGetValue(load.Owner, out var owner) && !owner.Gone)
                {
                    Add(owner.State.Stock, load.Goods, load.Count);
                    if (owner != r)
                    {
                        // (A cart's trip is paid by what is on it too: a tenth of a trip's pay for each load more than one.)
                        double loads = load.Count / Math.Max(1e-6, Trip(Goods(load.Goods)));
                        double pay = Math.Max(0, Math.Min(TripPay(r, t - load.Since) * (loads > 1.01 ? 1 + .1 * (loads - 1) : 1), owner.State.Money));
                        owner.State.Money -= pay;
                        r.State.Money += pay;
                    }
                    var day = GoodsDay(t);
                    day.Trips[r.State.Person.Id] = (day.Trips.TryGetValue(r.State.Person.Id, out int n) ? n : 0) + 1;
                }
                else
                    PutDown(r, place.Id, t, load);
                return t + 2 * Minute;
            }
            if (_piles.Count > 0 && r.Load == null && place != null && _piles.Any(x => x.Place == place.Id && (x.Owner == r.State.Person.Id || Carries(r, place))))
                return Math.Min(stay, t + 2 * Minute);
            return stay;
        }

        // What is in hand put down at a place (theirs no longer to carry: its owner is gone, or it has nowhere to go).
        void PutDown(Resident r, string place, double t, LifePile load = null)
        {
            load = load ?? r.Load;
            r.Load = null;
            _loaded = AnyLoad();
            if (load == null || load.Count <= 1e-9)
                return;
            load.Place = place;
            load.Since = t;
            _piles.Add(load);
        }

        /// <summary>
        /// Goods of their own lying where they landed (Provide), with nobody carrying there now: off to fetch them while they are short,
        /// and the rest when the wet would ruin it or the day is going (in the morning the dockers are back). True when there are some
        /// (the ship or another seller is then not gone to for more).
        /// </summary>
        bool FetchOwn(Resident r, string goods, double have, double keep, bool isShort, double t, List<Choice> options)
        {
            if (_piles.Count == 0)
                return false;
            bool any = false;
            var g = Goods(goods);
            bool spoils = g?.Wet == "ruins" && WeatherAt(t).Wet;
            bool late = HourOf(t) >= 16.5 && HourOf(t) < 21;
            foreach (var pile in _piles.Where(x => x.Owner == r.State.Person.Id && x.Goods == goods && x.Count > 1e-9))
            {
                any = true;
                if (!(_town.Place(pile.Place) is LifePlace there) || r.Present && r.State.Place == there.Id)
                    continue;
                bool carried = _present.TryGetValue(there.Id, out var present) && present.Any(x => Carries(x, there) && x.State.Doing == "work");
                if (carried || !(isShort || spoils || late))
                    continue;
                double score = isShort ? .9 + .5 * (1 - have / keep) : spoils ? 1.2 : 1.05;
                options.Add(new Choice { Place = there, Doing = "fetch", Why = LifeWhy.Restock, Until = t + 30 * Minute, Score = score - Far(r.State.To, there) });
            }
            return any;
        }

        /// <summary>
        /// The piles out in the weather up to a moment (Advance, before each thing that happens), ten minutes at a time: what the wet
        /// ruins goes in the rain where nothing is over it, a tenth of it an hour (a storm: three tenths). Nothing when nothing lies out.
        /// </summary>
        void Weather(double t)
        {
            if (_piles.Count == 0)
            {
                _weathered = t;
                return;
            }
            const double step = 10 * Minute;
            if (_weathered <= 0)
                _weathered = t;
            while (_weathered + step <= t)
            {
                var w = WeatherAt(_weathered + step / 2);
                double rate = w.Sky == LifeSky.Storm ? .3 : w.Wet ? .1 : 0;
                if (rate > 0)
                    foreach (var pile in _piles)
                        if (Goods(pile.Goods)?.Wet == "ruins" && _town.Place(pile.Place) is LifePlace place && !place.Inside && !place.Shelter)
                        {
                            double lost = pile.Count * rate * step / Hour;
                            pile.Count -= lost;
                            var day = GoodsDay(_weathered + step);
                            string key = pile.Owner + "|" + pile.Goods;
                            day.Ruined[key] = (day.Ruined.TryGetValue(key, out double was) ? was : 0) + lost;
                        }
                _weathered += step;
            }
            _piles.RemoveAll(x => x.Count <= 1e-6);
        }

        /// <summary>
        /// The night after a day (Snap): what keeps only so long and has been held that long goes off, the oldest first (what is sold and
        /// eaten is taken from the oldest); longer in the cold (twice as long at 5 degrees or less). What came to a holder since the night
        /// before counts as that day's (bought fish is as fresh as the day it was bought). What is still lying out is noted.
        /// </summary>
        void GoOff(int day)
        {
            if (_piles.Count > 0)
                GoodsDay(day * Day + Hour * 23.99).Left = string.Join("、", _piles.GroupBy(x => (x.Owner, x.Goods)).Select(g =>
                    $"{Goods(g.Key.Goods)?.Name ?? g.Key.Goods} {Packs(g.Key.Goods, g.Sum(x => x.Count))}（{Name(g.Key.Owner)}的）"));
            var perishable = _town.Goods.Where(g => g.Keeps > 0).ToList();
            if (perishable.Count == 0)
                return;
            foreach (var goods in perishable)
            {
                double keeps = KeepsNow(goods, day);
                foreach (var r in _people)
                    if (!r.Gone)
                        Age("p:" + r.State.Person.Id, r.State.Stock, goods, day, keeps, Name(r.State.Person.Id));
                foreach (var kv in _larders.OrderBy(x => x.Key, StringComparer.Ordinal))
                {
                    double had = HungerTells && goods.Food ? Have(kv.Value, goods.Id) : 0;
                    Age("l:" + kv.Key, kv.Value, goods, day, keeps, _town.Place(kv.Key)?.Name ?? kv.Key);
                    if (had > 0)
                        EatsFoul(kv.Key, (had - Have(kv.Value, goods.Id)) * goods.Meals);
                }
            }
        }

        /// <summary>
        /// When the world begins: what goes off and is already held came over the days before, a share each, whole ones (a home's two
        /// fish: one from today, one from yesterday), else it would all go off the same night.
        /// </summary>
        void SowFresh(double t)
        {
            int day = DayOf(t);
            foreach (var goods in _town.Goods.Where(g => g.Keeps > 0))
            {
                int over = Math.Max(1, (int)Math.Ceiling(KeepsNow(goods, day)));
                void Sow(string holder, SortedDictionary<string, double> stock)
                {
                    double have = Have(stock, goods.Id);
                    if (have <= 1e-9)
                        return;
                    var batches = _fresh[holder + "|" + goods.Id] = new SortedDictionary<int, double>();
                    double whole = Math.Floor(have), each = Math.Floor(whole / over);
                    int more = (int)(whole - each * over);
                    for (int d = 0; d < over; ++d)
                    {
                        double n = each + (d < more ? 1 : 0) + (d == 0 ? have - whole : 0);
                        if (n > 0)
                            batches[day - d] = n;
                    }
                }
                foreach (var r in _people)
                    Sow("p:" + r.State.Person.Id, r.State.Stock);
                foreach (var kv in _larders.OrderBy(x => x.Key, StringComparer.Ordinal))
                    Sow("l:" + kv.Key, kv.Value);
            }
        }

        void Age(string holder, SortedDictionary<string, double> stock, LifeGoods goods, int day, double keeps, string name)
        {
            string key = holder + "|" + goods.Id;
            double have = Have(stock, goods.Id);
            if (UsesAny)
                keeps *= KeptBy(holder, goods.Id);
            if (!_fresh.TryGetValue(key, out var batches))
            {
                if (have <= 1e-9)
                    return;
                _fresh[key] = batches = new SortedDictionary<int, double>();
            }
            double held = batches.Values.Sum();
            if (have > held + 1e-9)
                batches[day] = (batches.TryGetValue(day, out double today) ? today : 0) + have - held;
            else
                for (double take = held - have; take > 1e-9 && batches.Count > 0;)
                {
                    int oldest = batches.Keys.First();
                    double n = Math.Min(take, batches[oldest]);
                    batches[oldest] -= n;
                    take -= n;
                    if (batches[oldest] <= 1e-9)
                        batches.Remove(oldest);
                }
            double off = 0;
            foreach (int d in batches.Keys.ToList())
                if (day - d + 1 >= keeps)
                {
                    off += batches[d];
                    batches.Remove(d);
                }
            if (batches.Count == 0)
                _fresh.Remove(key);
            if (off <= 1e-9)
                return;
            Add(stock, goods.Id, -off);
            var notes = GoodsDay(day * Day + Hour * 23.99);
            string who = name + "|" + goods.Id;
            notes.Spoiled[who] = (notes.Spoiled.TryGetValue(who, out double was) ? was : 0) + off;
        }

        /// <summary>How many days goods keep today (longer in the cold: twice as long at 5 degrees or less).</summary>
        double KeepsNow(LifeGoods goods, int day)
        {
            double warmth = SeasonWarmthAt((day + .5) * Day);
            return goods.Keeps * (double.IsNaN(warmth) ? 1 : warmth <= 5 ? 2 : warmth >= 20 ? 1 : 1 + (20 - warmth) / 15);
        }

        /// <summary>
        /// How many of goods that go off someone has that go off tonight: of what they held last night, what has not been sold or eaten
        /// since (that is taken from the oldest) and has been kept long enough. 0 for goods that keep.
        /// </summary>
        double GoingOff(Resident r, string goods, double t)
        {
            var g = Goods(goods);
            if (g == null || g.Keeps <= 0 || !_fresh.TryGetValue("p:" + r.State.Person.Id + "|" + goods, out var batches))
                return 0;
            int day = DayOf(t);
            double keeps = KeepsNow(g, day) * KeptBy("p:" + r.State.Person.Id, goods);
            double gone = Math.Max(0, batches.Values.Sum() - Have(r.State.Stock, goods));
            double off = 0;
            foreach (var kv in batches)
            {
                double left = kv.Value - Math.Min(kv.Value, gone);
                gone -= kv.Value - left;
                if (day - kv.Key + 1 >= keeps)
                    off += left;
            }
            return off;
        }

        /// <summary>So many of it in what it is carried in: "3 袋" (with what is left over as "又 8").</summary>
        string Packs(string goods, double n)
        {
            var g = Goods(goods);
            if (g == null || g.Size.Length == 0 || g.Per <= 1)
                return n.ToString("0");
            double packs = n / g.Per;
            return Math.Abs(packs - Math.Round(packs)) < .05 ? Math.Round(packs).ToString("0") + " " + g.Pack : packs.ToString("0.0") + " " + g.Pack;
        }

        /// <summary>The day's goods in a few lines for the town log ("" when nothing happened to them).</summary>
        string GoodsLines(int day)
        {
            if (!_goodsDays.TryGetValue(day, out var d) || !d.Any)
                return "";
            var text = new System.Text.StringBuilder();
            if (d.Landed.Count > 0 || d.Trips.Count > 0)
            {
                text.Append("  码头上：");
                if (d.Landed.Count > 0)
                    text.Append("卸下 ").Append(string.Join("、", d.Landed.Select(kv =>
                    {
                        var parts = kv.Key.Split('|');
                        return $"{Goods(parts[1])?.Name ?? parts[1]} {Packs(parts[1], kv.Value)}（{Name(parts[0])}的）";
                    })));
                if (d.Trips.Count > 0)
                    text.Append(d.Landed.Count > 0 ? "；" : "").Append("扛了 ").Append(d.Trips.Values.Sum()).Append(" 趟（")
                        .Append(string.Join("、", d.Trips.Select(kv => Name(kv.Key) + " " + kv.Value))).Append('）');
                if (d.Cleared >= 0)
                    text.Append("；").Append(Clock(d.Cleared)).Append(" 搬完");
                text.Append('\n');
            }
            if (d.Left.Length > 0)
                text.Append("  天黑还堆着：").Append(d.Left).Append('\n');
            if (d.Ruined.Count > 0)
                text.Append("  淋了雨废了：").Append(string.Join("、", d.Ruined.Select(kv =>
                {
                    var parts = kv.Key.Split('|');
                    return $"{Goods(parts[1])?.Name ?? parts[1]} {kv.Value:0}（{Name(parts[0])}的）";
                }))).Append('\n');
            if (d.Things.Count > 0)
                text.Append("  东西：").Append(string.Join("；", d.Things)).Append('\n');
            if (d.Machines.Count > 0)
                text.Append(MachineLines(d));
            if (d.Crafts.Count > 0)
                text.Append("  手艺：").Append(string.Join("；", d.Crafts)).Append('\n');
            // What went off, by goods: how many, and who lost one or more.
            var off = d.Spoiled.GroupBy(kv => kv.Key.Split('|')[1]).Where(g => g.Sum(kv => kv.Value) >= .5).ToList();
            if (off.Count > 0)
                text.Append("  坏了：").Append(string.Join("、", off.Select(g =>
                {
                    var who = g.Where(kv => kv.Value >= .5).OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key.Split('|')[0]} {kv.Value:0}").ToList();
                    return $"{Goods(g.Key)?.Name ?? g.Key} {g.Sum(kv => kv.Value):0}" + (who.Count > 0 ? "（" + string.Join("、", who) + "）" : "");
                }))).Append('\n');
            return text.ToString();
        }

        static string Clock(double t)
        {
            double h = HourOf(t);
            int minutes = (int)Math.Floor(h * 60 + 1e-6);
            return $"{minutes / 60:00}:{minutes % 60:00}";
        }
    }
}
