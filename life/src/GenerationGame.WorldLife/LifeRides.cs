using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>Ways that know the wide streets too (LifeRides): where a rider gets through, and of those, again Wide, where a cart does (no steps); null: none are known, and they go as those on foot.</summary>
    public interface ILifeWideRoutes : ILifePaths
    {
        ILifePaths Wide { get; }
    }

    /// <summary>
    /// A vehicle in the world (a life.thing whose kind is one): where it stands or is going (Body, as a person's), who drives it, what
    /// pulls it, what is in its tank, when it is out at sea and back.
    /// </summary>
    public sealed class LifeVehicle
    {
        public LifeNamedThing Thing;
        public LifeState Body;
        public string Driver = "";
        public List<string> Team = new List<string>();
        public double Tank;
        /// <summary>Out at sea fishing: since when, back when, and how far out (NaN: it is not).</summary>
        public double Out = double.NaN, Back = double.NaN;
        /// <summary>It stands where the scene has it built (or has gone from there since).</summary>
        public bool Built;
        public string Id => Thing.Id;
        public bool AtSea(double t) => !double.IsNaN(Out) && t >= Out && t < Back;
    }

    /// <summary>
    /// Going otherwise than on foot (Docs/CreaturesAndVehicles_Plan_20261221.md 7.2). Whoever has a horse or a cart by them, or a line that
    /// stops near, takes it when it gets them there sooner; it goes by the streets wide enough for it, stands where they left it, and has to
    /// be taken home. A cart takes ten sacks where a back takes one. Animals must be fed, engines burn what is bought. A town whose code has
    /// neither rides nor vehicles is as it was, to the letter.
    /// </summary>
    public sealed partial class LifeWorld
    {
        readonly List<LifeVehicle> _vehicles = new List<LifeVehicle>();
        [LifeNotSaved] Dictionary<string, LifeVehicleKind> _vehicleKinds;
        /// <summary>What is lent or hired out: which (an animal's, a vehicle's id), to whom, till when.</summary>
        readonly SortedDictionary<string, (string Who, double Until)> _lent = new SortedDictionary<string, (string, double)>(StringComparer.Ordinal);

        /// <summary>How near something to ride must stand to be taken (metres), and the least way worth it.</summary>
        const double RideNear = 90, RideWorth = 110;

        public IReadOnlyList<LifeVehicle> Vehicles => _vehicles;
        public LifeVehicle Vehicle(string id) => _vehicles.FirstOrDefault(v => v.Id == id);

        /// <summary>A kind of vehicle as this world has it now; null: none of that name.</summary>
        public LifeVehicleKind VehicleKind(string id)
        {
            if (_vehicleKinds == null)
                _vehicleKinds = new Dictionary<string, LifeVehicleKind>(StringComparer.Ordinal);
            if (!_vehicleKinds.TryGetValue(id ?? "", out var k))
            {
                try
                {
                    k = _town.VehicleAs(id);
                }
                catch (FormatException)
                {
                    k = LifeVehicleKind.CommonOf(id);
                }
                _vehicleKinds[id ?? ""] = k;
            }
            return k;
        }

        LifeVehicleKind Of(LifeVehicle v) => VehicleKind(v.Thing.Kind) ?? LifeVehicleKind.CommonOf("handcart");

        public IEnumerable<string> KnownVehicles() => LifeVehicleKind.CommonIds.Concat(_town.VehiclesSaid.Keys).Concat(_town.Rules.Vehicles.Keys).Distinct();

        // The things that are vehicles, as the town's code has them: those new to the world stand where they are kept.
        void SowVehicles()
        {
            foreach (var thing in _town.Things.Where(x => _town.VehicleAs(x.Kind) != null && x.Vehicle))
            {
                var mine = Vehicle(thing.Id);
                if (mine != null)
                {
                    mine.Thing = thing;
                    continue;
                }
                AddVehicle(thing, null);
            }
            _vehicles.RemoveAll(v => !v.Thing.OfTheWorld && _town.Things.All(x => x.Id != v.Id));
        }

        LifeVehicle AddVehicle(LifeNamedThing thing, double[] at)
        {
            var kind = VehicleKind(thing.Kind);
            var place = _town.Spot(thing.At) is LifeSpot spot ? _town.Place(spot.Place) : _town.Place(thing.At);
            var from = at ?? thing.Point ?? _town.Spot(thing.At)?.At ?? place?.At ?? _town.Place(_byId.TryGetValue(thing.Owner, out var o) ? o.State.Person.Home : "")?.At ?? new double[3];
            var v = new LifeVehicle { Thing = thing, Tank = (kind?.Tank ?? 1) * .6 };
            v.Body = new LifeState { Person = new LifePerson { Id = thing.Id, Name = thing.Name }, Place = place?.Id ?? "", To = (double[])from.Clone(), Face = thing.Face };
            _vehicles.Add(v);
            return v;
        }

        bool HasRides => _vehicles.Count > 0 || _town.Lines.Count > 0 || _creatures.Count > 0;

        /// <summary>Whose an animal or a vehicle is to use: its owner, who works with it, whoever it is lent to now.</summary>
        public bool MayUse(string who, string ride, double t)
        {
            if (_lent.TryGetValue(ride, out var lent) && lent.Until > t)
                return lent.Who == who;
            if (Creature(ride) is LifeCreature c)
                return c.Animal.Owner == who;
            return Vehicle(ride) is LifeVehicle v && v.Thing.Used(who);
        }

        // Why it cannot be taken now ("" it can).
        string NotFit(LifeCreature c) => c.Lost ? "lost" : c.Rider.Length > 0 ? "someone is on it" : Of(c).Carries < 1 ? "nobody rides it" : c.Flesh < .35 || c.Body.Hunger > 1.7 ? "too weak" : c.Fright > .8 ? "frightened" : "";

        string NotFit(LifeVehicle v, string who, double t, out List<LifeCreature> team)
        {
            var kind = Of(v);
            team = new List<LifeCreature>();
            if (v.Driver.Length > 0)
                return "someone has it";
            if (ThingState(v.Id) != "good")
                return "broken";
            if (v.AtSea(t))
                return "out at sea";
            if (kind.By == "engine" && kind.Fuel.Length > 0 && Goods(kind.Fuel) != null && v.Tank <= .02)
                return "nothing in its tank";
            if (NotNow(v.Thing, t))
                return "not at this hour";
            if (kind.By == "draught")
                foreach (var need in kind.Needs)
                {
                    double[] at = v.Body.Where(t);
                    var those = _creatures.Where(c => !c.Gone && !c.Lost && c.Rider.Length == 0 && c.Animal.Species == need.Key && c.Flesh > .35 && (MayUse(who, c.Id, t) || c.Animal.Owner == v.Thing.Owner) && Off(c.Body.Where(t), at) < 160)
                        .OrderBy(c => Off(c.Body.Where(t), at)).ThenBy(c => c.Index).Take(need.Value).ToList();
                    if (those.Count < need.Value)
                        return "no " + (Species(need.Key)?.Name ?? need.Key) + " to pull it";
                    team.AddRange(those);
                }
            return "";
        }

        double SpeedOf(LifeVehicle v, double t)
        {
            var kind = Of(v);
            if (kind.By == "wind")
                return kind.Speed * (.35 + .9 * Math.Min(1, WeatherAt(t).WindSpeed / 9));
            return kind.Speed;
        }

        // A way with the last of it on foot, and when each part of it is.
        struct RideWay
        {
            public string Ride;
            public double[][] Way;
            public double On, Off, Arrive, From, To;
            public List<LifeCreature> Team;
            public LifeRunLine Line;
            public double Fare;
        }

        double[][] WayBy(string road, double[] a, double[] b)
        {
            if (road == "water" || road == "air" || road == "rail")
                return new[] { a, b };
            var paths = PathsBy(road);
            // (No mesh to walk on: straight, as those on foot go.)
            return paths == null ? new[] { a, b } : paths.Way(a, b);
        }

        // The mesh the ways of a road are measured on: the people's, the riders' wide one, the carts' (null: none).
        ILifePaths PathsBy(string road)
        {
            var paths = _routes as ILifePaths;
            if (road == "wide" || road == "ride")
                paths = (_routes as ILifeWideRoutes)?.Wide ?? paths;
            if (road == "wide")
                paths = (paths as ILifeWideRoutes)?.Wide ?? paths;
            return paths;
        }

        /// <summary>A way of a road, round what stands parked on it (LifeParked): those on foot keep less off it than a rider or a cart.</summary>
        double[][] RoundedBy(string road, double[][] way) =>
            road == "water" || road == "air" || road == "rail" ? way : RoundParked(way, road == "wide" || road == "ride" ? WideRound : FootRound, PathsBy(road));

        double MetresOf(double[][] way) => _routes is ILifePaths ? Lengths(way).Last() : Lengths(way).Last() * 1.3;

        /// <summary>
        /// Someone sets off (Fork): something to ride or drive that gets them there sooner than walking would (or that is to be taken home,
        /// or that their load goes on), and the way by it; null: on foot.
        /// </summary>
        RideWay? TakeRide(Resident r, double[] from, double[] to, double t, double walk, string doing, LifePlace dest)
        {
            var s = r.State;
            string id = s.Person.Id;
            RideWay? best = null;
            double foot = r.Speed / Pace, least = walk * .82;
            double direct = Off(from, to);
            // On foot to it, by it, on foot from it.
            void Try(string ride, double[] at, double speed, string road, bool must, List<LifeCreature> team, double slow)
            {
                var a = Off(from, at) < 2 ? new[] { from, at } : RoundedBy("narrow", WayBy("narrow", from, at));
                var b = RoundedBy(road, WayBy(road, at, to));
                if (a == null || b == null)
                    return;
                double first = MetresOf(a), second = MetresOf(b), last = Off(b[b.Length - 1], to);
                double on = first / foot + 30 + slow, ridden = second / speed * Pace, all = on + ridden + last / foot + 20;
                if (!must && all >= least || must && best.HasValue && best.Value.Arrive <= t + all)
                    return;
                if (must && second < 4)
                    return;
                least = must ? double.NegativeInfinity : all;
                var way = a.Take(a.Length - 1).Concat(b).Concat(last > .5 ? new[] { to } : new double[0][]).ToArray();
                if (way.Length < 2)
                    return;
                best = new RideWay { Ride = ride, Way = way, On = t + on, Off = t + on + ridden, Arrive = t + all, From = Lengths(a).Last(), To = Lengths(a).Last() + Lengths(b).Last(), Team = team };
            }
            bool haul = r.Hauling.Length > 0;
            foreach (var v in _vehicles)
            {
                if (haul ? v.Id != r.Hauling : !MayUse(id, v.Id, t))
                    continue;
                var kind = Of(v);
                double[] at = v.Body.Where(t);
                if (kind.Goes == "water" || kind.Goes == "rail" || Off(at, from) > RideNear || v.Thing.Sails != null)
                    continue;
                if (NotFit(v, id, t, out var team).Length > 0)
                    continue;
                // Back to where it is kept, when they go there themselves.
                bool away = v.Body.Place != KeptAt(v.Thing), back = away && dest != null && KeptAt(v.Thing) == dest.Id;
                // A cart is not got out for an errand on foot's distance; one that carries goods is for goods.
                if (!haul && !back && (direct < RideWorth || kind.Holds > 4 && kind.Seats < 4))
                    continue;
                Try(v.Id, at, SpeedOf(v, t), kind.Road, haul || back, team, kind.By == "draught" ? 4 * Minute : 0);
            }
            if (!haul)
                foreach (var c in _creatures)
                {
                    if (c.Gone || !MayUse(id, c.Id, t) || Of(c).Carries < 1)
                        continue;
                    double[] at = c.Body.Where(t);
                    if (Off(at, from) > RideNear || NotFit(c).Length > 0)
                        continue;
                    var home = _town.Place(c.Animal.Home);
                    bool away = home != null && Off(at, home.At) > 40;
                    // Home with it when they go home, or near where it lives, and it stands somewhere else.
                    bool back = away && dest != null && (dest.Id == s.Person.Home || dest.Id == c.Animal.Home || Off(dest.At, home.At) < 60);
                    if (!back && direct < RideWorth || doing == "carry")
                        continue;
                    var kind = Of(c);
                    Try(c.Id, at, Math.Max(kind.Walk, kind.Run * .42), kind.Flies ? "air" : "ride", back, null, c.Body.Doing == "sleep" ? 60 : 0);
                }
            if (!haul && !best.HasValue)
                foreach (var line in _town.Lines.Where(l => l.Stops.Count > 1))
                    ByLine(line, r, from, to, t, foot, ref least, ref best);
            return best;
        }

        /// <summary>Where a vehicle is kept (a place's id; "" nowhere in particular).</summary>
        string KeptAt(LifeNamedThing thing) => _town.Spot(thing.At)?.Place ?? (_town.Place(thing.At) != null ? thing.At : "");

        // By a line round the town: on foot to a stop, wait for it, along to the stop nearest where they go, for a fare.
        void ByLine(LifeRunLine line, Resident r, double[] from, double[] to, double t, double foot, ref double least, ref RideWay? best)
        {
            if (r.State.Money < line.Fare + 2 || line.Every > 1 && DayOf(t) % line.Every != line.Every - 1)
                return;
            var kind = VehicleKind(line.Vehicle);
            var stops = line.Stops.Select(id => _town.Place(id)).ToList();
            int a = Nearest(stops, from), b = Nearest(stops, to);
            if (a == b || Off(stops[a].At, from) + Off(stops[b].At, to) > Off(from, to) * .7)
                return;
            var (at, along) = LineTimes(line, kind);
            double reach = t + _routes.Metres(from, stops[a].At) / foot;
            foreach (double hour in line.Hours)
            {
                double leaves = DayOf(t) * Day + hour * Hour + at[a] + line.Stays * Minute * .5;
                if (leaves < reach || b < a)
                    continue;
                double arrives = DayOf(t) * Day + hour * Hour + at[b], all = arrives + Off(stops[b].At, to) * 1.3 / foot - t;
                if (all >= least)
                    return;
                least = all;
                var way = new List<double[]> { from, stops[a].At };
                for (int i = a; i < b; ++i)
                    way.AddRange((WayBy(kind.Road, stops[i].At, stops[i + 1].At) ?? new[] { stops[i].At, stops[i + 1].At }).Skip(1));
                way.Add(to);
                var lengths = Lengths(way.ToArray());
                best = new RideWay { Ride = "line:" + line.Id, Way = way.ToArray(), On = leaves, Off = arrives, Arrive = t + all, From = lengths[1], To = lengths[lengths.Length - 2], Line = line, Fare = line.Fare };
                return;
            }
        }

        static int Nearest(List<LifePlace> stops, double[] at) => Enumerable.Range(0, stops.Count).OrderBy(i => Off(stops[i].At, at)).First();

        /// <summary>When a line comes to each of its stops after it sets off from the first (seconds), and how far along (metres).</summary>
        (double[] At, double[] Along) LineTimes(LifeRunLine line, LifeVehicleKind kind)
        {
            var at = new double[line.Stops.Count];
            var along = new double[line.Stops.Count];
            for (int i = 1; i < line.Stops.Count; ++i)
            {
                var way = WayBy(kind.Road, _town.Place(line.Stops[i - 1]).At, _town.Place(line.Stops[i]).At) ?? new[] { _town.Place(line.Stops[i - 1]).At, _town.Place(line.Stops[i]).At };
                along[i] = along[i - 1] + MetresOf(way);
                at[i] = at[i - 1] + line.Stays * Minute + MetresOf(way) / Math.Max(.2, kind.Speed * .7) * Pace;
            }
            return (at, along);
        }

        // They set off by it: it goes with them, its team too.
        void SetsOffBy(Resident r, RideWay by, double t)
        {
            var s = r.State;
            s.Way = by.Way;
            s.Along = Lengths(by.Way);
            s.Ride = by.Ride;
            (s.RideOn, s.RideOff, s.RideFrom, s.RideTo) = (by.On, by.Off, by.From, by.To);
            if (by.Line != null)
            {
                s.Money -= by.Fare;
                return;
            }
            // The part of the way it goes.
            var part = new List<double[]>();
            for (int i = 0; i < by.Way.Length; ++i)
                if (s.Along[i] >= by.From - 1e-6 && s.Along[i] <= by.To + 1e-6)
                    part.Add(by.Way[i]);
            void Goes(LifeState body)
            {
                body.From = part[0];
                body.To = part[part.Count - 1];
                body.Way = part.Count >= 2 ? part.ToArray() : null;
                body.Along = body.Way == null ? null : Lengths(body.Way);
                (body.Leave, body.Arrive, body.Until) = (by.On, by.Off, by.Off);
                body.Walking = true;
                body.Inside = false;
                body.Place = s.Place;
                body.Doing = "ridden";
            }
            var riders = new List<LifeCreature>();
            if (Vehicle(by.Ride) is LifeVehicle v)
            {
                v.Driver = s.Person.Id;
                v.Team = (by.Team ?? new List<LifeCreature>()).Select(c => c.Id).ToList();
                Goes(v.Body);
                var kind = Of(v);
                if (kind.By == "engine" && kind.Fuel.Length > 0 && Goods(kind.Fuel) != null)
                    v.Tank = Math.Max(0, v.Tank - (by.To - by.From) / 1000 * kind.Burns);
                if (kind.By == "rider")
                    s.Tired = Math.Min(1.5, s.Tired + (by.To - by.From) / 1000 * .02);
                riders.AddRange(by.Team ?? new List<LifeCreature>());
            }
            else if (Creature(by.Ride) is LifeCreature c)
                riders.Add(c);
            foreach (var c in riders)
            {
                c.Rider = s.Person.Id;
                c.Shut = false;
                c.Lost = false;
                Goes(c.Body);
                QueueCreature(c, by.Off + 5 * Minute);
            }
        }

        // They are there (or will go no further): what they came by stands there, tied up where it does not live.
        void GetsDown(Resident r, double t)
        {
            var s = r.State;
            string ride = s.Ride;
            if (ride.Length == 0)
                return;
            s.Ride = "";
            s.RideOn = s.RideOff = s.RideFrom = s.RideTo = 0;
            void Stands(LifeState body)
            {
                double[] at = body.Where(t);
                double heading = body.Heading(Math.Min(t, body.Arrive - 1));
                body.To = (double[])at.Clone();
                body.Walking = false;
                body.Way = null;
                body.Along = null;
                body.Face = heading;
                body.Place = s.Place;
                body.Doing = "stand";
            }
            var beasts = new List<LifeCreature>();
            if (Vehicle(ride) is LifeVehicle v)
            {
                v.Driver = "";
                Stands(v.Body);
                beasts.AddRange(v.Team.Select(Creature).Where(c => c != null));
                // Kept here: its team goes to its own stable; elsewhere it stands in the shafts.
                if (v.Body.Place == KeptAt(v.Thing))
                    v.Team.Clear();
            }
            else if (Creature(ride) is LifeCreature c)
                beasts.Add(c);
            foreach (var c in beasts)
            {
                c.Rider = "";
                Stands(c.Body);
                var home = _town.Place(c.Animal.Home);
                c.Shut = home == null || Off(c.Body.To, home.At) > 60;
                c.Body.Tired = Math.Min(1.5, c.Body.Tired + .05);
                QueueCreature(c, t + (2 + 6 * Hash(500000 + c.Index, c.Forks, 11, 700)) * Minute);
            }
        }

        /// <summary>
        /// A carrier with a cart by them that they may use (CarryChoice): it is what this load goes on, and how many trips' worth it takes
        /// besides their own; 1 when there is none.
        /// </summary>
        double Hauls(Resident r, LifePlace here, LifePlace dest, double t)
        {
            r.Hauling = "";
            if (_vehicles.Count == 0)
                return 1;
            foreach (var v in _vehicles.Where(v => Of(v).Holds >= 1 && MayUse(r.State.Person.Id, v.Id, t)).OrderByDescending(v => Of(v).Holds))
            {
                var kind = Of(v);
                if (kind.Goes != "wheels" || Off(v.Body.Where(t), here.At) > RideNear || NotFit(v, r.State.Person.Id, t, out _).Length > 0)
                    continue;
                // (A street it does not fit through to there: on their back, as before.)
                if (WayBy(kind.Road, v.Body.Where(t), dest.At) == null)
                    continue;
                r.Hauling = v.Id;
                return 1 + kind.Holds;
            }
            return 1;
        }

        // ── out to sea ──

        // Come to work at their boat in the morning (ArriveAt, Fork): out to the fishing ground with whoever works it, back when the habit has them ashore.
        void PutsToSea(Resident r, double t)
        {
            if (_vehicles.Count == 0 || r.State.Doing != "work" || !r.Present || r.AtSea.Length > 0)
                return;
            string id = r.State.Person.Id;
            var v = _vehicles.FirstOrDefault(x => x.Thing.Sails != null && x.Thing.Used(id) && KeptAt(x.Thing) == r.State.Place);
            if (v == null || ThingState(v.Id) != "good" || WeatherAt(t).Sky == LifeSky.Storm)
                return;
            if (!v.AtSea(t))
            {
                // (One who only works on it does not take it out by himself.)
                if (v.Thing.Owner != id && StateOf(v.Thing.Owner) != null)
                    return;
                double until = HabitChoice(r, t).Until;
                if (HourOf(t) >= 11 || until - t < 100 * Minute)
                    return;
                v.Out = t + (6 + 10 * Hash(r.Index, r.Forks, 0, 710)) * Minute;
                v.Back = until - (4 + 8 * Hash(r.Index, r.Forks, 1, 710)) * Minute;
                v.Driver = id;
                Beast(null, "sails", Tongue.F($"{v.Thing.Name}出海了"), v.Out);
            }
            r.AtSea = v.Id;
            r.State.Boat = v.Id;
        }

        // Ashore again, when the boat is (true: still out, and nothing calls them till then).
        bool StillAtSea(Resident r, double t)
        {
            if (r.AtSea.Length == 0)
                return false;
            var v = Vehicle(r.AtSea);
            bool storm = WeatherAt(t).Sky == LifeSky.Storm;
            if (v != null && storm && v.Back > t + 30 * Minute)
                v.Back = t + 25 * Minute;
            if (v != null && t < v.Back - 1)
            {
                UpdateNeeds(r, t);
                Queue(r, Math.Min(v.Back, t + 100 * Minute));
                return true;
            }
            r.AtSea = "";
            r.State.Boat = "";
            if (v != null && v.Driver == r.State.Person.Id)
            {
                v.Driver = "";
                double fish = Have(r.State.Stock, "fish");
                Beast(null, "landed", Tongue.F($"{v.Thing.Name}回来了{(storm ? Tongue.S("，躲风浪") : fish >= 1 ? Tongue.F($"，舱里有 {fish:0} 条鱼") : Tongue.S("，空着舱"))}"), t);
            }
            return false;
        }

        /// <summary>
        /// Where a boat is on its way out to its ground, fishing there or coming back (the scene's metres and which way it heads); null when
        /// it is not out: it lies where it is kept.
        /// </summary>
        public (double[] At, double Heading)? BoatAt(LifeVehicle v, double t)
        {
            if (!v.AtSea(t) || v.Thing.Sails == null)
                return null;
            double[] home = v.Body.To, ground = v.Thing.Sails;
            double metres = Off(home, ground), speed = Math.Max(.4, SpeedOf(v, v.Out)) / Pace, going = Math.Min((v.Back - v.Out) * .4, metres / speed);
            double heading = Math.Atan2(ground[1] - home[1], ground[0] - home[0]) * 180 / Math.PI;
            double[] Along(double k) => new[] { home[0] + (ground[0] - home[0]) * k, home[1] + (ground[1] - home[1]) * k, home[2] };
            double Ease(double k) => k * k * (3 - 2 * k);
            if (t < v.Out + going)
                return (Along(Ease((t - v.Out) / going)), heading);
            if (t > v.Back - going)
                return (Along(Ease((v.Back - t) / going)), heading + 180);
            // On the ground: slowly about it, the nets out.
            double about = (t - v.Out - going) / (25 * Minute) * Math.PI * 2 + (v.Id.Length * 1.7), reach = 12;
            return (new[] { ground[0] + Math.Cos(about) * reach, ground[1] + Math.Sin(about) * reach, home[2] }, about * 180 / Math.PI + 90);
        }

        // ── lines ──

        /// <summary>A vehicle stands where the scene built it (told once, when the scene has said where that is).</summary>
        public void StandsWhereBuilt(LifeVehicle v, double[] at, double face)
        {
            // (Not what someone is on along the streets; a boat out at sea is told its berth all the same: it comes back to it.)
            if (v.Built || v.Driver == PlayerId || v.Driver.Length > 0 && v.Thing.Sails == null)
                return;
            v.Built = true;
            v.Body.To = (double[])at.Clone();
            v.Body.Face = face;
        }

        /// <summary>The ship from outside now, as a line of one stop (LineNow): coming in, lying at the quay, going.</summary>
        public (int Stop, double Toward, double Since)? ShipNow(double t)
        {
            var ship = _town.Ship;
            if (ship == null)
                return null;
            int day = DayOf(t);
            double from = day * Day + ship.From * Hour, to = day * Day + ship.To * Hour, way = (VehicleKind(ship.Vehicle)?.Goes == "water" ? 3 : 1) * LineApproach;
            if (!ShipDay(day) || t < from - way || t > to + way)
                return null;
            return t < from ? (-1, 1 - (from - t) / way, t - from) : t > to ? (1, (t - to) / way, t - from) : (0, 0.0, t - from);
        }

        /// <summary>The way a rider or a cart takes ("narrow", "ride", "wide"), or null when it does not fit through (development, tests).</summary>
        public double[][] WayFor(string road, double[] from, double[] to) => RoundedBy(road, WayBy(road, from, to));

        /// <summary>The way a line goes from one of its stops to the next.</summary>
        public double[][] LineWay(LifeRunLine line, int stop)
        {
            if (stop + 1 >= line.Stops.Count)
                return new[] { _town.Place(line.Stops[stop]).At, _town.Place(line.Stops[stop]).At };
            double[] a = _town.Place(line.Stops[stop]).At, b = _town.Place(line.Stops[stop + 1]).At;
            return WayBy(VehicleKind(line.Vehicle).Road, a, b) ?? new[] { a, b };
        }

        /// <summary>Which of a line's comings is on now, and where the vehicle is (the stop it stands at, or between two): null between times.</summary>
        public (int Stop, double Toward, double Since)? LineNow(LifeRunLine line, double t)
        {
            var kind = VehicleKind(line.Vehicle);
            var (at, _) = LineTimes(line, kind);
            // (One may be under way over midnight.)
            foreach (int day in new[] { DayOf(t), DayOf(t) - 1, DayOf(t) + 1 })
            foreach (double hour in line.Hours)
            {
                if (line.Every > 1 && day % line.Every != line.Every - 1)
                    continue;
                double into = t - day * Day - hour * Hour;
                double end = at[at.Length - 1] + line.Stays * Minute, comes = LineComes(line), goes = LineGoes(line);
                // (Coming in and going off again take it a while each way.)
                if (into < -comes || into > end + goes)
                    continue;
                if (into < 0)
                    return (-1, 1 + into / comes, into);
                if (into > end)
                    return (at.Length, (into - end) / goes, into);
                for (int i = 0; i < at.Length; ++i)
                {
                    if (into <= at[i] + line.Stays * Minute)
                        return (i, 0, into);
                    if (i + 1 < at.Length && into < at[i + 1])
                        return (i, (into - at[i] - line.Stays * Minute) / Math.Max(1, at[i + 1] - at[i] - line.Stays * Minute), into);
                }
            }
            return null;
        }

        /// <summary>Game seconds a line's vehicle takes from the scene's edge to its first stop, and off from its last, where nothing is said of it (LineComes, LineGoes).</summary>
        public const double LineApproach = 12 * Minute;

        /// <summary>When a line comes next from a moment on (game seconds; infinity: never).</summary>
        public double NextOf(LifeRunLine line, double t)
        {
            for (int day = DayOf(t); day < DayOf(t) + 60; ++day)
                if (line.Every <= 1 || day % line.Every == line.Every - 1)
                    foreach (double hour in line.Hours)
                        if (day * Day + hour * Hour >= t)
                            return day * Day + hour * Hour;
            return double.PositiveInfinity;
        }

        // ── given the world by the player ──

        public const string MountDeed = "mount", GetDownDeed = "getdown", HireDeed = "hire", RunOverDeed = "runover", PatDeed = "pat", FoundDeed = "found";

        /// <summary>
        /// The player shoved a vehicle (ran into it with what they drive, Docs/CreaturesAndVehicles_Plan_20261221.md 26): where it came to
        /// rest and how ("x,y,z,face,how"; how: empty, "tipped" over on its side or roof, "wrecked" by the blow); their own wrecked or
        /// tipped too. The engine's bodies move it; the world is told only where it came to rest.
        /// </summary>
        public const string ShoveDeed = "shove";

        /// <summary>A machine the town made stands here now (Who: its id; Detail "x,y,z,face"): the picture found room for it, once.</summary>
        public const string StandDeed = "stands";

        readonly Dictionary<string, double[]> _stood = new Dictionary<string, double[]>(StringComparer.Ordinal);

        void StandsAt(LifeNamedThing stood, double[] spot)
        {
            (stood.Point, stood.Face) = (new[] { spot[0], spot[1], spot[2] }, spot[3]);
            if (Vehicle(stood.Id) is LifeVehicle rolls && rolls.Driver.Length == 0)
            {
                rolls.Body.Walking = false;
                rolls.Body.Way = null;
                rolls.Body.To = (double[])stood.Point.Clone();
                rolls.Body.Face = stood.Face;
            }
        }

        /// <summary>Why a thing is not good now ("" when it is): 翻了 for a vehicle tipped over.</summary>
        public string ThingWhy(string id) => _things.TryGetValue(id ?? "", out var now) ? now.Why : "";

        /// <summary>What a vehicle tipped over is, broken, till it is set right and mended.</summary>
        public static string Tipped => Tongue.S("翻了");

        /// <summary>What came down out of the air is, till it is mended.</summary>
        public static string Crashed => Tongue.S("摔坏了");

        /// <summary>Something is lent to someone till then (an agreement, a test).</summary>
        public void Lend(string ride, string who, double until) => _lent[ride] = (who, until);

        /// <summary>Why the player may not ride or drive this now ("" they may): somebody else's, broken, nothing to pull it.</summary>
        public string PlayerMayRide(string ride)
        {
            double t = Now;
            if (!MayUse(PlayerId, ride, t))
            {
                string owner = Creature(ride)?.Animal.Owner ?? Vehicle(ride)?.Thing.Owner ?? "";
                return owner.Length == 0 && Creature(ride) is LifeCreature wild && Of(wild).Tame ? "" : owner.Length > 0 ? Tongue.F($"{Called(owner)}的，不是你的") : Tongue.S("骑不得");
            }
            if (Creature(ride) is LifeCreature c)
                return NotFit(c) is string why && why.Length > 0 ? why == "too weak" ? Tongue.S("它饿得没力气") : why == "nobody rides it" ? Tongue.S("这个骑不得") : why == "frightened" ? Tongue.S("它正受着惊") : Tongue.S("有人在用") : "";
            if (Vehicle(ride) is LifeVehicle v)
                return Fills(v, false) ? "" : NotFit(v, PlayerId, t, out _) is string no && no.Length > 0 ? no == "broken" ? Tongue.S("坏了") : no == "nothing in its tank" ? Tongue.S("没油了") : no == "not at this hour" ? Tongue.S("眼下动不了，不是时候") : no.StartsWith("no ", StringComparison.Ordinal) ? Tongue.S("没有牲口拉它") : Tongue.S("有人在用") : "";
            return Tongue.S("没有这样东西");
        }

        // The player has what its engine burns with them, and its tank is low: in it goes.
        bool Fills(LifeVehicle v, bool now)
        {
            var kind = Of(v);
            if (kind.By != "engine" || kind.Fuel.Length == 0 || v.Tank > kind.Tank * .3 || _player == null || Have(_player.State.Stock, kind.Fuel) < 1)
                return false;
            if (now)
            {
                double n = Math.Min(Math.Ceiling(kind.Tank - v.Tank), Have(_player.State.Stock, kind.Fuel));
                Add(_player.State.Stock, kind.Fuel, -n);
                v.Tank = Math.Min(kind.Tank, v.Tank + n);
            }
            return true;
        }

        /// <summary>How far a vehicle goes on what is in its tank, metres (what burns nothing, or where its fuel is no good of the town's: as far as one likes).</summary>
        public double RangeOf(LifeVehicle v) => Of(v) is LifeVehicleKind k && k.By == "engine" && k.Fuel.Length > 0 && k.Burns > 0 && Goods(k.Fuel) != null ? v.Tank / k.Burns * 1000 : double.PositiveInfinity;

        /// <summary>What hiring it for a day costs the player, when its owner lets it (NaN: it is not for hire: theirs already, nobody's, or its owner is not about).</summary>
        public double HirePrice(string ride)
        {
            string owner = Creature(ride)?.Animal.Owner ?? Vehicle(ride)?.Thing.Owner ?? "";
            if (owner.Length == 0 || owner == PlayerId || MayUse(PlayerId, ride, Now) || StateOf(owner) == null || Vehicle(ride)?.Thing.Sails != null && Vehicle(ride).AtSea(Now))
                return double.NaN;
            // Someone who cannot stand the player does not lend them their horse.
            if (StateOf(owner).Close(PlayerId) < -.4)
                return double.NaN;
            var kind = Creature(ride) is LifeCreature c ? Of(c).Carries > 0 ? 3 : double.NaN : 2 + .3 * Of(Vehicle(ride)).Holds;
            return Math.Round(kind);
        }

        bool PlayerRides(LifeDeed deed, double t)
        {
            switch (deed.Kind)
            {
                case HireDeed:
                {
                    double price = HirePrice(deed.Who);
                    if (double.IsNaN(price) || _player.State.Money < price)
                        return true;
                    string owner = Creature(deed.Who)?.Animal.Owner ?? Vehicle(deed.Who).Thing.Owner;
                    _player.State.Money -= price;
                    _byId[owner].State.Money += price;
                    _lent[deed.Who] = (PlayerId, t + Day);
                    Beast(Creature(deed.Who), "hired", Tongue.F($"{PlayerName}租了{RideName(deed.Who)}一天，给了{Name(owner)} {price:0} 文"), t);
                    return true;
                }
                case PatDeed:
                    if (Creature(deed.Who) is LifeCreature patted)
                    {
                        patted.Fright = Math.Max(0, patted.Fright - .3);
                        patted.Nuzzled = t;
                        _player.State.Lonely = Math.Max(0, _player.State.Lonely - .05);
                        _player.State.Mood = Math.Min(1, _player.State.Mood + .02);
                        Beast(patted, "nuzzle", Tongue.F($"{PlayerName}摸了摸{CreatureName(patted)}"), t);
                    }
                    return true;
                case FoundDeed:
                {
                    // Something that goes stands in the scene, and the town's code knows of nobody whose it is: whoever takes it, first of
                    // all the player. "kind,x,y,z,face"; its id is its object's name.
                    var said = deed.Detail.Split(',');
                    if (Vehicle(deed.Who) != null || said.Length < 5 || VehicleKind(said[0]) == null)
                        return true;
                    var n = said.Skip(1).Select(p => double.TryParse(p, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double x) ? x : 0).ToArray();
                    var thing = new LifeNamedThing { Id = deed.Who, Kind = said[0], Name = VehicleKind(said[0]).Name, Object = deed.Who, Point = new[] { n[0], n[1], n[2] }, Face = n[3], Vehicle = true, OfTheWorld = true };
                    AddVehicle(thing, thing.Point);
                    _lent[thing.Id] = (PlayerId, double.MaxValue);
                    return true;
                }
                case MountDeed:
                {
                    if (PlayerMayRide(deed.Who).Length > 0)
                        return true;
                    _playerRide = deed.Who;
                    if (Vehicle(deed.Who) is LifeVehicle v)
                    {
                        Fills(v, true);
                        NotFit(v, PlayerId, t, out var team);
                        v.Driver = PlayerId;
                        v.Team = team.Select(c => c.Id).ToList();
                        foreach (var c in team)
                            c.Rider = PlayerId;
                    }
                    else if (Creature(deed.Who) is LifeCreature c)
                    {
                        c.Rider = PlayerId;
                        c.Shut = false;
                    }
                    return true;
                }
                case GetDownDeed:
                {
                    if (_playerRide.Length == 0)
                        return true;
                    // Where it was left, how far it was ridden: x, y, z, face, metres.
                    var parts = deed.Detail.Split(',').Select(p => double.TryParse(p, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double x) ? x : 0).ToArray();
                    var beasts = new List<LifeCreature>();
                    void Stands(LifeState body)
                    {
                        body.Walking = false;
                        body.Way = null;
                        if (parts.Length >= 4)
                        {
                            body.To = new[] { parts[0], parts[1], parts[2] };
                            body.Face = parts[3];
                        }
                        body.Place = _player.Present ? _player.State.Place : "";
                        body.Doing = "stand";
                    }
                    double metres = parts.Length >= 5 ? parts[4] : 0;
                    if (Vehicle(_playerRide) is LifeVehicle v)
                    {
                        v.Driver = "";
                        Stands(v.Body);
                        beasts.AddRange(v.Team.Select(Creature).Where(c => c != null));
                        v.Team.Clear();
                        if (Of(v).By == "engine")
                            v.Tank = Math.Max(0, v.Tank - metres / 1000 * Of(v).Burns);
                    }
                    else if (Creature(_playerRide) is LifeCreature c)
                        beasts.Add(c);
                    foreach (var c in beasts)
                    {
                        c.Rider = "";
                        Stands(c.Body);
                        c.Shut = _town.Place(c.Animal.Home) is LifePlace home && Off(c.Body.To, home.At) > 60;
                        c.Body.Hunger = Math.Min(3, c.Body.Hunger + metres / 1000 * .02);
                        QueueCreature(c, t + 3 * Minute);
                    }
                    _playerRide = "";
                    return true;
                }
                case StandDeed:
                {
                    var spot = deed.Detail.Split(',').Select(p => double.TryParse(p, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double x) ? x : double.NaN).ToArray();
                    if (spot.Length != 4 || spot.Any(double.IsNaN))
                        return true;
                    if (_madeThings.FirstOrDefault(x => x.Id == deed.Who && x.Machine != null) is LifeNamedThing stood)
                        StandsAt(stood, spot);
                    else
                        // (Lived again, what happened at one moment may come the other way round: it stands there when it is built.)
                        _stood[deed.Who] = spot;
                    return true;
                }
                case ShoveDeed:
                {
                    if (!(Vehicle(deed.Who) is LifeVehicle shoved))
                        return true;
                    var said = deed.Detail.Split(',');
                    var n = said.Take(4).Select(p => double.TryParse(p, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double x) ? x : double.NaN).ToArray();
                    string how = said.Length > 4 ? said[4].Trim() : "";
                    bool mine = shoved.Driver == PlayerId;
                    // (Someone of the town is on it: it is where the world has it.)
                    if (shoved.Driver.Length > 0 && !mine)
                        return true;
                    if (!mine && n.Length == 4 && n.All(x => !double.IsNaN(x)))
                    {
                        var b = shoved.Body;
                        b.Walking = false;
                        b.Way = null;
                        b.To = new[] { n[0], n[1], n[2] };
                        b.Face = n[3];
                        shoved.Built = true;
                    }
                    if (how != "tipped" && how != "wrecked" && how != "crashed")
                        return true;
                    string why = how == "tipped" ? Tipped : how == "crashed" ? Crashed : Tongue.S("撞坏了");
                    if (Thing(shoved.Id) != null)
                        Break(shoved.Id, why, t);
                    else if (ThingState(shoved.Id) == "good")
                    {
                        _things[shoved.Id] = new LifeThingNow { State = "broken", Since = t, Why = why };
                        Note(t, Tongue.F($"{shoved.Thing.Name}{why}"));
                    }
                    string owner = shoved.Thing.Owner;
                    Beast(null, "shove", Tongue.F($"{PlayerName}{(mine ? Tongue.F($"把{shoved.Thing.Name}{(how == "tipped" ? Tongue.S("开翻了") : how == "crashed" ? Tongue.S("从天上摔了下来") : Tongue.S("撞坏了", "did"))}") : (how == "tipped" ? Tongue.F($"把{shoved.Thing.Name}撞翻了") : Tongue.F($"把{shoved.Thing.Name}撞坏了")))}"), t);
                    // Down out of the air: hurt, the worse the harder.
                    if (mine && how == "crashed")
                    {
                        double hard = said.Length > 5 && double.TryParse(said[5], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double x) ? x : 8;
                        _bitten[PlayerId] = Math.Min(1.4, BittenOf(PlayerId) + Math.Max(.1, Math.Min(1, hard / 16)));
                        _bittenAt[PlayerId] = t;
                        _player.State.Mood = Math.Max(-1, _player.State.Mood - .3);
                    }
                    if (!mine && owner.Length > 0 && owner != PlayerId && _byId.TryGetValue(owner, out var o) && !o.Gone)
                    {
                        o.State.Mood = Math.Max(-1, o.State.Mood - .2);
                        Nudge(o, PlayerId, -.15, how == "tipped" ? Tongue.S("把我的车撞翻了") : Tongue.S("把我的车撞坏了"));
                        Announce("beast", owner, Tongue.F($"{PlayerName}把{Called(owner)}的{shoved.Thing.Name}{(how == "tipped" ? Tongue.S("撞翻了") : Tongue.S("撞坏了", "did"))}。"), o.State.Place, t, .5);
                        React(owner, Tongue.F($"{PlayerName}把你的{shoved.Thing.Name}{(how == "tipped" ? Tongue.S("撞翻了") : Tongue.S("撞坏了", "did"))}。"), PlayerId, o.State.Place, t);
                    }
                    return true;
                }
                case RunOverDeed:
                {
                    // Ran into someone at so many metres a second.
                    double speed = double.TryParse(deed.Detail, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double x) ? x : 3;
                    if (!_byId.TryGetValue(deed.Who, out var r) || r.Gone)
                        return true;
                    double harm = Math.Max(.03, (speed - 2) * .09);
                    double was = BittenOf(deed.Who);
                    _bitten[deed.Who] = Math.Min(1.6, was + harm);
                    _bittenAt[deed.Who] = t;
                    bool bad = harm >= .3;
                    Beast(Creature(_playerRide), "ranover", Tongue.F($"{PlayerName}{(_playerRide.Length > 0 ? Tongue.F($"骑{(Creature(_playerRide) != null ? Tongue.S("着") : Tongue.S("开着"))}{RideName(_playerRide)}") : "")}{(bad ? Tongue.F($"把{Name(deed.Who)}撞伤了") : Tongue.F($"撞了{Name(deed.Who)}"))}", "ride"), t);
                    if (bad)
                        _sickUntil[deed.Who] = Math.Max(_sickUntil.TryGetValue(deed.Who, out double until) ? until : 0, t + (1 + 2 * Math.Min(1, harm)) * Day);
                    r.State.Mood = Math.Max(-1, r.State.Mood - .2 - harm * .5);
                    Nudge(r, PlayerId, -.12 - harm * .5, bad ? Tongue.S("把我撞伤了") : Tongue.S("骑得横冲直撞，撞了我"));
                    Announce("beast", deed.Who, Tongue.F($"{PlayerName}{(bad ? Tongue.F($"把{Name(deed.Who)}撞伤了，得躺几天") : Tongue.F($"骑得太快，撞了{Name(deed.Who)}"))}。"), r.State.Place, t, bad ? .8 : .4);
                    React(deed.Who, Tongue.F($"{PlayerName}{(bad ? Tongue.S("把你撞伤了") : Tongue.S("撞了你一下"))}。"), PlayerId, r.State.Place, t);
                    return true;
                }
            }
            return false;
        }

        string _playerRide = "";

        /// <summary>What the player rides or drives now ("" nothing).</summary>
        public string PlayerRide => _playerRide;

        public string RideName(string id) => Creature(id) is LifeCreature c ? CreatureName(c) : Vehicle(id)?.Thing.Name ?? id;

        // An engine's tank low, and someone sells what it burns: off to fill it.
        void Refuel(Resident r, double t, List<Choice> options, bool free)
        {
            if (_vehicles.Count == 0 || !free)
                return;
            string id = r.State.Person.Id;
            foreach (var v in _vehicles)
            {
                var kind = Of(v);
                if (v.Thing.Owner != id || kind.By != "engine" || kind.Fuel.Length == 0 || Goods(kind.Fuel) == null || v.Tank > kind.Tank * .3 || v.Driver.Length > 0)
                    continue;
                var trade = _town.Trades.FirstOrDefault(x => x.Sells.Contains(kind.Fuel) && _byId.TryGetValue(x.Who, out var s) && !s.Gone && Have(s.State.Stock, kind.Fuel) >= 1);
                if (trade != null && _town.Place(_byId[trade.Who].State.Person.Work) is LifePlace shop && shop.OpenAt(HourOf(t)) && r.State.Money > PriceOf(trade.Who, kind.Fuel) * 2)
                    options.Add(new Choice { Place = shop, Doing = "refuel", Why = LifeWhy.Fuel, Until = t + 12 * Minute, Score = 1.1 });
                return;
            }
        }

        void Refuels(Resident r, LifePlace place, double t)
        {
            foreach (var v in _vehicles.Where(v => v.Thing.Owner == r.State.Person.Id && Of(v).By == "engine" && Of(v).Fuel.Length > 0))
            {
                var kind = Of(v);
                var trade = _town.Trades.FirstOrDefault(x => x.Sells.Contains(kind.Fuel) && _byId.TryGetValue(x.Who, out var s) && !s.Gone && s.State.Person.Work == place.Id);
                if (trade == null)
                    continue;
                var seller = _byId[trade.Who];
                double price = PriceOf(trade.Who, kind.Fuel), n = Math.Floor(Math.Min(kind.Tank - v.Tank, Math.Min(Have(seller.State.Stock, kind.Fuel), (r.State.Money - 1) / Math.Max(.01, price))));
                if (n < 1)
                    continue;
                Add(seller.State.Stock, kind.Fuel, -n);
                r.State.Money -= n * price;
                seller.State.Money += n * price;
                v.Tank += n;
            }
        }

        /// <summary>A vehicle as the hands show it.</summary>
        public JObject VehicleJson(LifeVehicle v)
        {
            var kind = Of(v);
            var o = new JObject
            {
                ["id"] = v.Id, ["name"] = v.Thing.Name, ["kind"] = v.Thing.Kind, ["owner"] = v.Thing.Owner, ["place"] = v.Body.Place, ["at"] = P(BoatAt(v, Now)?.At ?? v.Body.Where(Now)), ["state"] = v.AtSea(Now) ? "out at sea" : ThingState(v.Id),
            };
            if (v.Driver.Length > 0)
                o["driver"] = v.Driver;
            if (kind.By == "engine" && kind.Fuel.Length > 0)
                o["tank"] = Math.Round(v.Tank / Math.Max(.1, kind.Tank), 2);
            return o;
        }
    }
}
