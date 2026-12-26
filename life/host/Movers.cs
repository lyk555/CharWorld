using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using GenerationGame.WorldLife;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CharWorld.Life
{
    /// <summary>
    /// What else is in the town than people and houses, for the picture: animals, vehicles and the lines that come by the clock, machines,
    /// houses going up, goods lying out. Of each it is told once what it is (thing), and whenever that changes where it is or goes (put:
    /// points and when it is at each, as a body's), and when it is no more (nothing). Where a boat lies and a cart is left is found here,
    /// from what is built: water with room for it, a flat piece of ground out of the doorways.
    /// </summary>
    sealed class Movers
    {
        sealed class Shown
        {
            public string Said = "", Put = "";
            /// <summary>Its way is worked out up to here: it is asked again before.</summary>
            public double Till = double.PositiveInfinity;
            /// <summary>How it stands with it ("" at first): while that is the same, its way holds.</summary>
            public string State = "";
            public JObject At;
        }

        readonly BuiltWorld _built;
        readonly Dictionary<string, Shown> _shown = new Dictionary<string, Shown>(StringComparer.Ordinal);
        readonly Dictionary<string, (double[] At, double Face, double[][] In)> _berths = new Dictionary<string, (double[], double, double[][])>(StringComparer.Ordinal);
        readonly List<(double[] At, double Radius)> _left = new List<(double[], double)>();
        readonly HashSet<string> _here = new HashSet<string>(StringComparer.Ordinal);
        readonly System.Diagnostics.Stopwatch _looked = System.Diagnostics.Stopwatch.StartNew();
        LifeWorld _world;
        Action<string, JToken> _tell;

        public Movers(BuiltWorld built) => _built = built;

        /// <summary>What is new since the last telling; all: everything afresh.</summary>
        public void Tell(Action<string, JToken> tell, LifeWorld world, bool all)
        {
            if (!all && ReferenceEquals(world, _world) && _looked.Elapsed.TotalSeconds < .12)
                return;
            _looked.Restart();
            if (all || !ReferenceEquals(world, _world))
                _shown.Clear();
            if (!ReferenceEquals(world, _world))
            {
                _berths.Clear();
                _left.Clear();
            }
            _world = world;
            _tell = tell;
            _here.Clear();
            double now = world.Now;
            foreach (var c in world.Creatures)
                Beast(c, now);
            foreach (var v in world.Vehicles)
                Vehicle(v, now);
            foreach (var line in world.Town.Lines)
                if (line.Railed)
                    Railed("line:" + line.Id, line, now);
                else
                    Line("line:" + line.Id, line.Vehicle, line.Name, world.LineNow(line, now), LifeWorld.LineApproach, line.Stops, line.Point, line.Face, k => world.LineWay(line, k), now, line.Id);
            if (world.Town.Ship is LifeShip ship)
                Line("ship:", ship.Vehicle, "", world.ShipNow(now), (world.VehicleKind(ship.Vehicle)?.Goes == "water" ? 3 : 1) * LifeWorld.LineApproach, new List<string> { ship.At }, null, double.NaN, null, now, "ship");
            foreach (var m in world.Town.Things.Where(m => m.Machine != null && !m.Vehicle))
                Machine(m);
            foreach (var s in world.Sites.Where(s => !s.Cancelled && s.Repair.Length == 0))
                Site(s);
            foreach (var g in world.Piles.Where(p => p.Count > 0).GroupBy(p => p.Place))
                Pile(g.Key, g.Sum(p => p.Count));
            foreach (var m in world.Moved.Values)
                Good(m);
            foreach (string gone in _shown.Keys.Where(k => !_here.Contains(k)).ToList())
            {
                _shown.Remove(gone);
                _tell("nothing", gone);
            }
        }

        static double Hash(string s)
        {
            uint h = 2166136261;
            foreach (char c in s)
                h = (h ^ c) * 16777619;
            h ^= h >> 15;
            return h * 1664525u % 100000 / 100000.0;
        }

        // What it is, told when it is new or other than it was.
        Shown Is(string id, string sort, Action<JObject> says)
        {
            _here.Add(id);
            if (!_shown.TryGetValue(id, out var s))
                _shown[id] = s = new Shown();
            var o = new JObject { ["id"] = id, ["sort"] = sort, ["seed"] = Math.Round(Hash(id), 4) };
            says(o);
            string text = o.ToString(Formatting.None);
            if (text != s.Said)
            {
                s.Said = text;
                s.Put = "";
                _tell("thing", o);
            }
            return s;
        }

        void Goes(string id, Shown s, double[][] way, double[] times, double face, Action<JObject> more = null)
        {
            var o = new JObject { ["id"] = id, ["way"] = new JArray(way.Select(Bodies.P)), ["t"] = new JArray(times.Select(t => Math.Round(t, 1))), ["turn"] = Math.Round(Frame.Turn(face)) };
            more?.Invoke(o);
            string text = o.ToString(Formatting.None);
            if (text == s.Put)
                return;
            s.Put = text;
            _tell("put", o);
        }

        static void Dress(JObject o, string colours)
        {
            if (colours.Length > 0)
                o["dress"] = JToken.Parse(colours);
        }

        double[] OnGround(double[] p) => _built.Ways.OnFloor(p, 4) is double[] f && Math.Abs(f[0] - p[0]) + Math.Abs(f[1] - p[1]) < 3 ? f : p;

        // ── animals ──

        void Beast(LifeCreature c, double now)
        {
            var kind = _world.Species(c.Animal.Species);
            if (kind == null)
                return;
            var town = _world.Town;
            double age = double.IsNaN(c.Born) || c.Animal.Herd.StartsWith("wild.", StringComparison.Ordinal) ? 1 : Math.Max(.45, Math.Min(1, .45 + .55 * (now - c.Born) / (20 * LifeWorld.Day)));
            var shown = Is(c.Id, "animal", o =>
            {
                o["species"] = kind.Id;
                if (town.SpeciesSaid.TryGetValue(kind.Id, out var said) && said["like"] != null)
                    o["like"] = said["like"];
                o["plan"] = kind.Plan;
                o["high"] = Math.Round(kind.Height * age, 2);
                if (age < .99)
                    o["young"] = true;
                if (kind.Flies)
                    o["flies"] = true;
                o["name"] = _world.CreatureName(c);
                if (!kind.Tame)
                    o["tame"] = false;
                if (kind.Carries > 0 && kind.Plan == "quadruped")
                {
                    o["rides"] = true;
                    o["walk"] = Math.Round(kind.Walk, 2);
                    o["runs"] = Math.Round(kind.Run * .85, 2);
                    o["quickens"] = 2.2;
                    o["turns"] = Math.Round(Math.Max(1.2, kind.Height * 1.4), 2);
                }
                Dress(o, town.ColoursOf(c.Id, c.Animal.Herd, kind.Id));
            });
            var b = c.Body;
            // (Before the cart the player drives it is the cart's; ridden, it is theirs.)
            string rider = c.Rider == LifeWorld.PlayerId && _world.PlayerRide != c.Id ? "" : c.Rider;
            string state = b.Walking ? "w" + b.Leave + "|" + b.Arrive + rider : b.Doing + "|" + b.To[0] + "|" + b.To[1] + "|" + b.Face + rider;
            if (state == shown.State && shown.Put.Length > 0)
                return;
            shown.State = state;
            void More(JObject o)
            {
                o["doing"] = b.Doing;
                if (c.Running)
                    o["run"] = true;
                if (rider.Length > 0)
                    o["rider"] = rider;
            }
            if (b.Walking)
            {
                var (way, times) = Bodies.Timed(b);
                if (b.Way == null)
                    way = new[] { OnGround(way[0]), OnGround(way[1]) };
                Goes(c.Id, shown, way, times, b.Face, More);
            }
            else
                Goes(c.Id, shown, new[] { OnGround(b.To) }, new[] { now }, b.Face, More);
        }

        // ── vehicles ──

        void Kind(JObject o, LifeVehicleKind kind)
        {
            o["kind"] = kind.Id;
            if (_world.Town.VehiclesSaid.TryGetValue(kind.Id, out var said) && said["like"] != null)
                o["like"] = said["like"];
            o["goes"] = kind.Goes;
            o["by"] = kind.By;
            o["long"] = kind.Long;
            o["wide"] = kind.Wide;
            o["high"] = kind.High;
            if (kind.Goes == "air")
                o["lifts"] = kind.Lifts;
        }

        void Vehicle(LifeVehicle v, double now)
        {
            var kind = _world.VehicleKind(v.Thing.Kind);
            if (kind == null)
                return;
            if (!v.Built && v.Driver.Length == 0 && !v.Body.Walking)
            {
                var (at, face, _) = Berth(v.Id, kind, v.Thing.Point ?? v.Body.To, v.Thing.Point != null ? v.Thing.Face : double.NaN, v.Thing.Point != null);
                _world.StandsWhereBuilt(v, at, face);
            }
            var shown = Is(v.Id, "vehicle", o =>
            {
                Kind(o, kind);
                o["name"] = v.Thing.Name;
                if (kind.Goes == "wheels" || kind.Goes == "water" || kind.Goes == "air")
                {
                    double runs = kind.Speed * (kind.By == "draught" ? 1.7 : 1);
                    o["rides"] = true;
                    o["runs"] = Math.Round(runs, 2);
                    o["walk"] = Math.Round(runs * (kind.By == "engine" && kind.Goes == "wheels" ? .5 : .6), 2);
                    o["quickens"] = kind.Quickens;
                    o["turns"] = kind.Turns;
                    if (kind.Lifts == "runway")
                        o["runway"] = kind.Runway;
                    if (kind.Leans)
                        o["leans"] = true;
                    if (v.Driver == LifeWorld.PlayerId && _world.RangeOf(v) is double range && !double.IsInfinity(range))
                        o["range"] = Math.Round(range);
                }
                Dress(o, _world.Town.ColoursOf(v.Id, kind.Id));
            });
            var b = v.Body;
            bool sea = v.AtSea(now) && v.Thing.Sails != null, tipped = _world.ThingState(v.Id) != "good" && (_world.ThingWhy(v.Id) == LifeWorld.Tipped || kind.Lifts == "runway" && _world.ThingWhy(v.Id) == LifeWorld.Crashed);
            string state = (sea ? "s" + v.Out + "|" + v.Back : b.Walking ? "w" + b.Leave + "|" + b.Arrive : b.To[0] + "|" + b.To[1] + "|" + b.Face) + "|" + v.Driver + "|" + string.Join(",", v.Team) + tipped;
            if (state == shown.State && now < shown.Till && shown.Put.Length > 0)
                return;
            shown.State = state;
            shown.Till = double.PositiveInfinity;
            void More(JObject o)
            {
                if (v.Driver.Length > 0)
                    o["driver"] = v.Driver;
                if (v.Team.Count > 0)
                    o["team"] = new JArray(v.Team);
                if (sea)
                    o["out"] = true;
                if (tipped)
                    o["tipped"] = true;
            }
            if (sea)
            {
                // (Out on the water it goes in curves: a stretch of its way at a time.)
                var way = new List<double[]>();
                var times = new List<double>();
                for (double t = now; t <= now + 20 * LifeWorld.Minute; t += 40)
                    if (_world.BoatAt(v, t) is (double[] at, double _))
                    {
                        way.Add(new[] { at[0], at[1], 0 });
                        times.Add(t);
                    }
                shown.Till = now + 15 * LifeWorld.Minute;
                if (way.Count > 0)
                {
                    Goes(v.Id, shown, way.ToArray(), times.ToArray(), _world.BoatAt(v, times[times.Count - 1]).Value.Heading, More);
                    return;
                }
            }
            if (b.Walking)
            {
                var (way, times) = Bodies.Timed(b);
                Goes(v.Id, shown, way, times, b.Face, More);
            }
            else
                Goes(v.Id, shown, new[] { kind.Goes == "wheels" ? OnGround(b.To) : b.To }, new[] { now }, b.Face, More);
        }

        // What comes by the clock: in from outside, from stop to stop, off again.
        void Line(string id, string vehicle, string name, (int Stop, double Toward, double Since)? on, double approach, List<string> stops, double[] point, double face, Func<int, double[][]> between, double now, string dress)
        {
            var kind = _world.VehicleKind(vehicle);
            if (kind == null || !(on is (int stop, double toward, double _)))
                return;
            bool coming = stop < 0, going = stop >= stops.Count, waits = !coming && !going && toward <= 0;
            // (Outside is the land beside, where there is one: it is seen from the edge of that on, and as far as that.)
            double end = 1;
            if (Beside.Count > 0 && (coming || going) && _world.PlayerLine != id)
            {
                var over = Stop().In;
                double far = Ways.Length(over), edge = Edge(over, far);
                if (coming ? (1 - (1 - toward) * (1 - toward)) * far < edge : toward * toward * far > far - edge)
                    return;
                if (going && edge > 0)
                    end = Math.Sqrt((far - edge) / far);
            }
            var shown = Runs(id, kind, name, dress);
            string state = stop + (toward > 0 && toward < 1 || stop < 0 ? "g" : "s");
            if (state == shown.State && shown.Put.Length > 0)
                return;
            shown.State = state;
            (double[] At, double Face, double[][] In) Stop()
            {
                double heading = double.NaN;
                var place = _world.Town.Place(stops[Math.Max(0, Math.Min(stops.Count - 1, stop))]);
                // (A stop on its rails: along them, the way it goes on, or came.)
                if (between != null && stops.Count > 1 && kind.Goes != "wheels")
                {
                    int leg = Math.Max(0, Math.Min(stops.Count - 2, stop));
                    var along = between(leg);
                    int k = stop >= stops.Count - 1 ? along.Length - 1 : 1;
                    heading = Math.Atan2(along[k][1] - along[k - 1][1], along[k][0] - along[k - 1][0]) * 180 / Math.PI;
                }
                return Berth(id + "@" + place.Id, kind, point != null && place.Id == stops[0] ? point : place.At, place.Id == stops[0] && !double.IsNaN(face) ? face : !double.IsNaN(heading) ? heading : kind.Goes == "rail" ? place.Face + 90 : double.NaN, point != null && place.Id == stops[0]);
            }
            var (at, turned, way) = Stop();
            void More(JObject o)
            {
                if (!waits)
                    o["out"] = true;
            }
            if (waits)
            {
                Goes(id, shown, new[] { at }, new[] { now }, turned, More);
                return;
            }
            // How far along by when: slowing in, gathering way out.
            double[][] by = coming ? way : going ? Enumerable.Reverse(way).ToArray() : between(stop);
            double whole = Ways.Length(by), left = (end - toward) * approach;
            if (!coming && !going)
            {
                // (Between two stops at its own even pace: what is left of it, by what is left of the time.)
                double t = now;
                while (_world.LineNow(_world.Town.Lines.First(l => "line:" + l.Id == id), t + 30) is (int s, double to, double _) && s == stop && to > 0 && t < now + LifeWorld.Day)
                    t += 30;
                left = Math.Max(30, t - now);
            }
            var points = new List<double[]>();
            var times = new List<double>();
            const int steps = 24;
            for (int i = 0; i <= steps; ++i)
            {
                double k = toward + (end - toward) * i / steps, d = coming ? 1 - (1 - k) * (1 - k) : going ? k * k : k;
                points.Add(Along(by, d * whole));
                times.Add(now + left * i / steps);
            }
            if (kind.Goes == "air" && (coming || going))
                for (int i = 0; i < points.Count; ++i)
                {
                    double far = Math.Sqrt(Math.Pow(points[i][0] - at[0], 2) + Math.Pow(points[i][1] - at[1], 2));
                    points[i][2] = at[2] + Math.Min(60, Math.Max(0, far - kind.Runway * .5) * .25);
                }
            Goes(id, shown, points.ToArray(), times.ToArray(), coming ? turned : Math.Atan2(by[by.Length - 1][1] - by[by.Length - 2][1], by[by.Length - 1][0] - by[by.Length - 2][0]) * 180 / Math.PI, More);
        }

        // What runs by the clock, as it looks.
        Shown Runs(string id, LifeVehicleKind kind, string name, string dress) => Is(id, "vehicle", o =>
        {
            Kind(o, kind);
            o["name"] = name.Length > 0 ? name : kind.Name;
            // (What pulls it comes from outside with it: nobody's here, so it is told with the coach.)
            if (kind.By == "draught")
                o["pulled"] = new JArray(kind.Needs.SelectMany(n => Enumerable.Repeat(n.Key, n.Value)).Select((species, i) =>
                {
                    var beast = _world.Species(species);
                    return beast == null ? null : new JObject { ["species"] = beast.Id, ["plan"] = beast.Plan, ["high"] = beast.Height, ["seed"] = Math.Round(Hash(id + i), 4) };
                }).Where(b => b != null));
            Dress(o, _world.Town.ColoursOf(dress, kind.Id));
        });

        // How long (game seconds) it is seen going on over the border: the next town, told of the hour a little later, has it by then.
        const double GoesOn = 5;

        // On its rails (LineAt): from the border to where it stands, on to the border, and the next town has it from there. Which way it
        // points is told of every point (faces): it is long, and turns with the rails under it, not from one point to the next.
        void Railed(string id, LifeRunLine line, double now)
        {
            var kind = _world.VehicleKind(line.Vehicle);
            var on = _world.LineNow(line, now);
            double over = line.Onward != null ? GoesOn / LifeWorld.LineGoes(line) : 0;
            if (on == null && over > 0 && _world.LineNow(line, now - GoesOn) is (int gone, double far, double since) && gone > 0)
                on = (gone, far + over, since + GoesOn);
            if (kind == null || !(on is (int stop, double toward, double _)))
                return;
            _built.Lay(line);
            var shown = Runs(id, kind, line.Name, line.Id);
            bool stands = stop == 0;
            if (shown.Put.Length > 0 && shown.State == (stands ? "s" : "g" + stop))
                return;
            shown.State = stands ? "s" : "g" + stop;
            var way = new List<double[]>();
            var times = new List<double>();
            var faces = new JArray();
            // (As it goes it gathers way and slows: so many points that it is straight and even between them.)
            double end = stop > 0 ? 1 + over : 1, left = (end - toward) * (stop < 0 ? LifeWorld.LineComes(line) : LifeWorld.LineGoes(line));
            int steps = stands ? 0 : (int)Math.Ceiling((end - toward) * Math.Max(24, Ways.Length(stop < 0 ? line.Comes.By : line.Goes.By) / 4));
            for (int i = 0; i <= steps; ++i)
            {
                double k = steps == 0 ? 0 : (double)i / steps;
                var (at, face) = _world.LineOn(line, stop, toward + (end - toward) * k);
                way.Add(at);
                times.Add(now + left * k);
                faces.Add(Math.Round(Frame.Turn(face), 1));
            }
            Goes(id, shown, way.ToArray(), times.ToArray(), Frame.Face((double)faces.Last), o =>
            {
                o["faces"] = faces;
                if (!stands)
                    o["out"] = true;
            });
        }

        /// <summary>The towns beside this one, from x, z to x, z.</summary>
        public List<double[]> Beside = new List<double[]>();

        // How far along a way in from outside the last of the land beside is behind it (0: it comes over none).
        double Edge(double[][] way, double far)
        {
            for (double d = far; d > 0; d -= 1)
                if (Along(way, d) is double[] p && Beside.Any(b => p[0] > b[0] && p[0] < b[2] && -p[1] > b[1] && -p[1] < b[3]))
                    return d;
            return 0;
        }

        static double[] Along(double[][] way, double d)
        {
            for (int i = 1; i < way.Length; ++i)
            {
                double dx = way[i][0] - way[i - 1][0], dy = way[i][1] - way[i - 1][1], far = Math.Sqrt(dx * dx + dy * dy);
                if (d <= far || i == way.Length - 1)
                {
                    double k = far > 0 ? Math.Min(1, d / far) : 1;
                    return new[] { way[i - 1][0] + dx * k, way[i - 1][1] + dy * k, way[i - 1][2] + (way[i][2] - way[i - 1][2]) * k };
                }
                d -= far;
            }
            return (double[])way[0].Clone();
        }

        // ── room for it ──

        /// <summary>Where a vehicle stands that is kept at a point, which way, and the way in to there from outside (its last point is where it stands).</summary>
        (double[] At, double Face, double[][] In) Berth(string id, LifeVehicleKind kind, double[] by, double face, bool exact)
        {
            if (_berths.TryGetValue(id, out var had))
                return had;
            (double[] At, double Face, double[][] In) made = kind.Goes == "water" ? OnWater(kind, by, face, exact) : kind.Goes == "wheels" ? OnLand(kind, by, face, exact) : Free(kind, by, face);
            // (With what is put before it, and to get by.)
            _left.Add((made.At, Math.Max(kind.Long, kind.Wide) / 2 + (kind.Goes == "water" ? .3 : kind.By == "draught" ? 2.6 : .7)));
            return _berths[id] = made;
        }

        static double[][] Straight(double[] at, double heading, double far)
        {
            double a = heading * Math.PI / 180;
            return new[] { new[] { at[0] - Math.Cos(a) * far, at[1] - Math.Sin(a) * far, at[2] }, at };
        }

        // On rails, in the air: where it is said, straight in from outside.
        (double[], double, double[][]) Free(LifeVehicleKind kind, double[] by, double face)
        {
            double f = double.IsNaN(face) ? 0 : face;
            var at = OnGround(by);
            return (at, f, Straight(at, f, kind.Goes == "air" ? 420 : 240));
        }

        bool Taken(double x, double y, double radius) => _left.Any(l => Math.Pow(l.At[0] - x, 2) + Math.Pow(l.At[1] - y, 2) < Math.Pow(l.Radius + radius, 2));

        (double[], double, double[][]) OnLand(LifeVehicleKind kind, double[] by, double face, bool exact)
        {
            double[] best = null;
            double turned = double.IsNaN(face) ? 0 : face, least = double.PositiveInfinity, r = Math.Max(kind.Long, kind.Wide) / 2;
            var doors = _built.WaysIn.Values.SelectMany(w => w).Select(w => w.Outside).Where(o => Math.Abs(o[0] - by[0]) + Math.Abs(o[1] - by[1]) < 40).ToList();
            bool Fits(double x, double y, double turn, out double[] middle)
            {
                middle = _built.Ways.OnFloor(new[] { x, y, by[2] }, 2.5);
                if (middle == null || Math.Abs(middle[0] - x) + Math.Abs(middle[1] - y) > .3 || _built.RoomAt(new[] { middle[0], middle[1], middle[2] + .5 }) != null)
                    return false;
                double c = Math.Cos(turn * Math.PI / 180), s = Math.Sin(turn * Math.PI / 180);
                for (double u = -.5; u <= .5; u += .25)
                    foreach (double v in new[] { -.5, 0, .5 })
                    {
                        double px = x + c * u * kind.Long - s * v * kind.Wide, py = y + s * u * kind.Long + c * v * kind.Wide;
                        var f = _built.Ways.OnFloor(new[] { px, py, middle[2] }, .8);
                        if (f == null || Math.Abs(f[0] - px) + Math.Abs(f[1] - py) > .3 || Math.Abs(f[2] - middle[2]) > .45)
                            return false;
                    }
                return true;
            }
            for (double far = 0; far <= 24 && !(best != null && far > least); far += 1)
                for (int k = 0; k < Math.Max(1, (int)(far * 4)); ++k)
                {
                    double a = k * 2 * Math.PI / Math.Max(1, (int)(far * 4)), x = by[0] + Math.Cos(a) * far, y = by[1] + Math.Sin(a) * far;
                    double off = exact ? far : Math.Abs(far - r - 1.5);
                    if (off >= least || !exact && (Taken(x, y, r + (kind.By == "draught" ? 1.5 : 0)) || doors.Any(d => Math.Pow(d[0] - x, 2) + Math.Pow(d[1] - y, 2) < Math.Pow(r + 1.1, 2))))
                        continue;
                    foreach (double turn in double.IsNaN(face) ? new double[] { 0, 90, 45, 135 } : new[] { face })
                        if (Fits(x, y, turn, out var middle))
                        {
                            (best, turned, least) = (middle, turn, off);
                            break;
                        }
                }
            var at = best ?? OnGround(by);
            return (at, turned, Straight(at, turned, 160));
        }

        (double[], double, double[][]) OnWater(LifeVehicleKind kind, double[] by, double face, bool exact)
        {
            int reach = (int)Math.Ceiling(90 + kind.Long), n = reach * 2, x0 = (int)Math.Floor(by[0]) - reach, z0 = (int)Math.Floor(-by[1]) - reach;
            var water = _built.Ground.Ask(new JObject { ["water"] = new JArray(x0, z0, n, n) });
            bool Wet(double x, double y)
            {
                int i = (int)Math.Floor(x) - x0, j = (int)Math.Floor(-y) - z0;
                return i >= 0 && j >= 0 && i < n && j < n && water[j * n + i] != 0;
            }
            bool Room(double x, double y, double turn)
            {
                double c = Math.Cos(turn), s = Math.Sin(turn), hl = kind.Long / 2 + .3, hw = kind.Wide / 2 + .2;
                for (double u = -hl; u <= hl + .01; u += Math.Max(.5, hl / 12))
                    for (double v = -hw; v <= hw + .01; v += hw)
                        if (!Wet(x + c * u - s * v, y + s * u + c * v))
                            return false;
                return true;
            }
            var turns = double.IsNaN(face) ? Enumerable.Range(0, 8).Select(k => k * Math.PI / 8) : new[] { face * Math.PI / 180 };
            double[] at = null;
            double turned = double.IsNaN(face) ? 0 : face;
            for (double far = 0; far <= 85 && at == null; far += .75)
                for (int k = 0; k < Math.Max(1, (int)(far * 4)) && at == null; ++k)
                {
                    double a = k * 2 * Math.PI / Math.Max(1, (int)(far * 4)), x = by[0] + Math.Cos(a) * far, y = by[1] + Math.Sin(a) * far;
                    if (!Wet(x, y) || Taken(x, y, kind.Wide / 2))
                        continue;
                    foreach (double turn in turns)
                        if (Room(x, y, turn))
                        {
                            at = new[] { x, y, 0.0 };
                            turned = turn * 180 / Math.PI;
                            break;
                        }
                }
            if (at == null)
            {
                at = new[] { by[0], by[1], 0.0 };
                return (at, turned, Straight(at, turned, 160));
            }
            // In from where there is the longest open water.
            double best = -1, from = 0;
            for (int k = 0; k < 48; ++k)
            {
                double a = k * Math.PI / 24, d = 0;
                while (d < reach + 40 && (Wet(at[0] + Math.Cos(a) * d, at[1] + Math.Sin(a) * d) || d > reach - Math.Abs(by[0] - at[0]) - Math.Abs(by[1] - at[1])))
                    d += 1;
                if (d > best)
                    (best, from) = (d, a);
            }
            double out_ = best >= reach - 2 ? 260 : Math.Max(1, best);
            return (at, turned, new[] { new[] { at[0] + Math.Cos(from) * out_, at[1] + Math.Sin(from) * out_, 0 }, at });
        }

        // ── what was made ──

        readonly Dictionary<LifeMachineMade, JObject> _looks = new Dictionary<LifeMachineMade, JObject>();
        static readonly Regex Call = new Regex(@"^  (box|rod|wheel|sheet|begin)\((.*)\)$", RegexOptions.Multiline | RegexOptions.CultureInvariant);
        static readonly Regex Matter = new Regex(@"^  mat\('([^']+)', *\{([^}]*)\}, *[-\d.]+, *[-\d.]+(, *\{)?", RegexOptions.Multiline | RegexOptions.CultureInvariant);

        // Its solids out of the code that is its look (LifeMachineLook), as numbers.
        JObject Look(LifeMachineMade made)
        {
            if (_looks.TryGetValue(made, out var o))
                return o;
            var look = LifeMachineLook.Of(made, _world);
            var parts = new JArray();
            JArray solids = null;
            foreach (Match m in Call.Matches(look.Lua.Replace("\r\n", "\n")))
            {
                string what = m.Groups[1].Value, args = m.Groups[2].Value;
                if (what == "begin")
                {
                    string name = args.Trim('\'');
                    var part = new JObject { ["solids"] = solids = new JArray() };
                    if (look.Moves.FirstOrDefault(x => x.Name == name) is LifeMachineLook.Moving move)
                    {
                        part["hub"] = new JArray(move.Hub);
                        part["axis"] = new JArray(move.Axis);
                        part["of"] = move.Part;
                        if (move.Stroke > 0)
                            part["stroke"] = Math.Round(move.Stroke, 3);
                        if (name.StartsWith("glow", StringComparison.Ordinal))
                            part["glow"] = true;
                    }
                    parts.Add(part);
                    continue;
                }
                int comma = args.IndexOf(',');
                if (solids == null || comma < 0)
                    continue;
                try
                {
                    solids.Add(new JObject { ["k"] = what, ["m"] = args.Substring(0, comma).Trim('\'', ' '), ["v"] = JArray.Parse("[" + args.Substring(comma + 1).Replace('{', '[').Replace('}', ']') + "]") });
                }
                catch (JsonException) { }
            }
            var mats = new JObject();
            foreach (Match m in Matter.Matches(look.Lua.Replace("\r\n", "\n")))
            {
                mats[m.Groups[1].Value] = new JObject { ["c"] = new JArray(m.Groups[2].Value.Split(',').Select(v => double.Parse(v, NumberStyles.Float, CultureInfo.InvariantCulture))) };
                if (m.Groups[3].Success)
                    mats[m.Groups[1].Value]["glow"] = true;
            }
            return _looks[made] = new JObject { ["parts"] = parts, ["mats"] = mats, ["long"] = Math.Round(look.Long, 2), ["wide"] = Math.Round(look.Wide, 2), ["high"] = Math.Round(look.High, 2) };
        }

        void Machine(LifeNamedThing m)
        {
            if (!(_world.MachineStands(m) is double[] at))
                return;
            var shown = Is(m.Id, "machine", o =>
            {
                o["name"] = m.Name;
                o.Merge(Look(m.Machine));
            });
            var turns = _world.MachineTurns(m);
            string state = turns == null ? "" : string.Join("|", turns.Select(t => t.Key + ":" + t.Value.ToString("0.#", CultureInfo.InvariantCulture)));
            if (state == shown.State && shown.Put.Length > 0)
                return;
            shown.State = state;
            Goes(m.Id, shown, new[] { OnGround(at) }, new[] { _world.Now }, m.Face, o =>
            {
                if (turns != null)
                    o["turns"] = JObject.FromObject(turns.ToDictionary(t => t.Key, t => Math.Round(t.Value, 1)));
            });
        }

        void Site(LifeSite s)
        {
            var plot = _world.Town.Plots.FirstOrDefault(p => p.Id == s.Plot);
            if (plot == null)
                return;
            string id = "site:" + s.Plot;
            var (raise, face) = _built.HouseOn(plot);
            double hours = LifeWorld.StageHours * (s.Scale > 0 ? s.Scale : 1);
            var shown = Is(id, "site", o =>
            {
                o["name"] = _world.Town.Place(s.Place)?.Name ?? "";
                o["wide"] = plot.Width;
                o["long"] = plot.Depth;
                o["high"] = 5;
                o["stage"] = s.Stage;
                o["done"] = Math.Round(Math.Min(.99, s.Done / hours) * 5) / 5;
                o["finished"] = s.Finished;
                if (s.Repair.Length == 0)
                    o["look"] = _built.LookOf(plot);
                if (raise != null)
                    o["raise"] = raise;
                double burnt = s.Finished ? Math.Round(_world.BurntShare(BuiltWorld.HousePrefix + s.Plot), 1) : 0;
                if (burnt > 0)
                    o["burnt"] = burnt;
            });
            if (shown.Put.Length == 0)
                Goes(id, shown, new[] { raise != null ? new[] { plot.At[0], plot.At[1], (double)raise["y"] } : OnGround(plot.At) }, new[] { _world.Now }, face);
        }

        // A small thing that was taken from where it was built: in whose hands it is, or where it lies.
        void Good(LifeMovedThing m)
        {
            var kind = _world.Town.HandleAs(m.Kind);
            var shown = Is(m.Id, "good", o =>
            {
                o["kind"] = m.Kind;
                o["matter"] = kind.Matter;
                if (m.Holder.Length > 0)
                    o["holder"] = m.Holder;
                if (m.Broken)
                    o["broken"] = true;
                if (kind.Uses.Contains("smash"))
                    o["breaks"] = true;
            });
            if (m.Holder.Length == 0)
                Goes(m.Id, shown, new[] { new[] { m.X, m.Y, m.Z } }, new[] { m.Since }, m.Face);
        }

        void Pile(string place, double count)
        {
            if (!(_world.Town.Place(place)?.At is double[] by))
                return;
            string id = "pile:" + place;
            var shown = Is(id, "pile", o => o["n"] = Math.Max(1, Math.Min(9, (int)Math.Ceiling(count / 6))));
            if (shown.Put.Length > 0)
                return;
            var (at, _, _) = Berth(id, LifeVehicleKind.CommonOf("handcart"), by, double.NaN, false);
            Goes(id, shown, new[] { at }, new[] { _world.Now }, 0);
        }
    }
}
