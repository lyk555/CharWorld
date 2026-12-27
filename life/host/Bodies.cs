using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.WorldLife;
using Newtonsoft.Json.Linq;

namespace CharWorld.Life
{
    /// <summary>
    /// Where everyone's body is. The ledger (LifeWorld) says who is at which place doing what, and when they walk; here it is worked out
    /// where in the place they are: on which seat, in which bed, behind which counter, and the way there through the rooms. Each
    /// body has one leg at a time (points and when it is at each, on the world's clock) and what it does at its end; the picture walks
    /// it by itself between two tellings. Nothing here is the world's: a world read back works it out afresh.
    /// </summary>
    sealed partial class Bodies
    {
        /// <summary>Metres a real second, going about a room.</summary>
        const double Stroll = 1.15;

        public sealed partial class Body
        {
            public LifeState State;
            public string Id = "";
            public double[][] Way = { new double[3] };
            public double[] Times = { 0 };
            /// <summary>At the way's end: stand, sit, lie, work (hands busy), look (up at something high), hide (down by a wall); which way they look; where their weight rests when they sit or lie (null: where they stand).</summary>
            public string Pose = "stand";
            public double Face;
            public double[] Rest;
            public Fitting Has;
            public bool Hidden;
            /// <summary>The boat they are out on, the goods they carry ("" none).</summary>
            public string Boat = "", Load = "";
            public int Told = -1, Version;
            internal double Walk = double.NaN, Turn = double.PositiveInfinity;
            internal double[] WalkTo;
            internal string Sign = "";
            internal LifeTalk Talk;
            internal bool TalkOn;
            /// <summary>With a bucket at a fire: on their way to the water, or back from it.</summary>
            internal bool Fetching;

            public double Arrives => Times[Times.Length - 1];

            public double[] At(double t)
            {
                if (t >= Arrives || Way.Length == 1)
                    return Way[Way.Length - 1];
                if (t <= Times[0])
                    return Way[0];
                int i = 1;
                while (i < Times.Length - 1 && Times[i] < t)
                    ++i;
                double k = Times[i] > Times[i - 1] ? (t - Times[i - 1]) / (Times[i] - Times[i - 1]) : 1;
                return new[] { Way[i - 1][0] + (Way[i][0] - Way[i - 1][0]) * k, Way[i - 1][1] + (Way[i][1] - Way[i - 1][1]) * k, Way[i - 1][2] + (Way[i][2] - Way[i - 1][2]) * k };
            }
        }

        readonly BuiltWorld _built;
        readonly double _pace;
        readonly Dictionary<string, Body> _bodies = new Dictionary<string, Body>(StringComparer.Ordinal);
        readonly Dictionary<string, string> _taken = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly Dictionary<string, string> _beds = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly Dictionary<string, double[]> _stands = new Dictionary<string, double[]>(StringComparer.Ordinal);
        LifeWorld _world;

        public Bodies(BuiltWorld built, double pace)
        {
            _built = built;
            _pace = pace;
        }

        /// <summary>Where the player is (null: not known).</summary>
        public double[] You;

        public IEnumerable<Body> All => _bodies.Values;
        public Body Of(string id) => _bodies.TryGetValue(id, out var b) ? b : null;

        /// <summary>Another world (read again): everyone is put where it has them.</summary>
        public void Forget()
        {
            _bodies.Clear();
            _taken.Clear();
            if (_yours != null)
                _taken[_yours.Key] = LifeWorld.PlayerId;
        }

        /// <summary>The floor or the furniture is not what it was: where one stands to use a thing is worked out again.</summary>
        public void Look()
        {
            _stands.Clear();
            _open.Clear();
            _covers.Clear();
            _hides.Clear();
        }

        static uint Hash(string s, uint more = 0)
        {
            uint h = 2166136261 ^ more;
            foreach (char c in s)
                h = (h ^ c) * 16777619;
            return h ^ h >> 15;
        }

        // ── fittings ──

        static readonly (double Back, double Side)[] BySeat = { (.55, 0), (.65, 0), (0, .6), (0, -.6), (.6, .5), (.6, -.5), (-.6, 0), (0, .9), (0, -.9), (.9, 0) };
        static readonly (double Back, double Side)[] ByBed = { (0, .9), (0, -.9), (.5, .9), (.5, -.9), (-.5, .9), (-.5, -.9), (1.4, 0), (0, 1.2), (0, -1.2) };

        /// <summary>Where one stands to use a thing: the floor by it on its own storey, and one gets there from the door; null when one cannot.</summary>
        double[] Stand(Fitting f)
        {
            if (_stands.TryGetValue(f.Key, out var at))
                return at;
            double a = f.Face * Math.PI / 180, ca = Math.Cos(a), sa = Math.Sin(a);
            double[] Beside(double out_, double side, double up) => new[] { f.At[0] + ca * out_ - sa * side, f.At[1] + sa * out_ + ca * side, f.At[2] - up };
            IEnumerable<double[]> tries = f.Kind == "seat" ? BySeat.Select(s => Beside(s.Back, s.Side, .45)) : f.Kind == "bed" ? ByBed.Select(s => Beside(s.Back, s.Side, .5)) : new[] { f.At };
            foreach (var p in tries)
            {
                var floor = _built.Ways.OnFloor(p, f.Kind == "seat" || f.Kind == "bed" ? .3 : 1.3);
                if (floor == null || Math.Abs(floor[2] - p[2]) > .6)
                    continue;
                if (_built.WaysIn.TryGetValue(f.Building, out var ways) && ways.All(w => _built.Ways.Way(w.Outside, floor) == null))
                    continue;
                at = floor;
                break;
            }
            return _stands[f.Key] = at;
        }

        bool Free(Fitting f, string id) => !_taken.TryGetValue(f.Key, out string by) || by == id;

        void Take(Body b, Fitting f)
        {
            if (b.Has == f)
                return;
            if (b.Has != null && _taken.TryGetValue(b.Has.Key, out string by) && by == b.Id)
                _taken.Remove(b.Has.Key);
            b.Has = f;
            if (f != null)
                _taken[f.Key] = b.Id;
        }

        static double Far(double[] a, double[] b) => Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]));

        // ── where somebody is to be ──

        sealed class Goal
        {
            public double[] Stand, Rest;
            public string Pose = "stand";
            public double Face;
            public Fitting Has;
        }

        static readonly HashSet<string> NotWork = new HashSet<string> { "bed", "seat", "table", "store", "shelf", "hearth" };

        Goal At(Fitting f, string pose) => new Goal { Stand = Stand(f), Has = f, Pose = pose, Face = pose == "lie" ? f.Face : f.UserFace, Rest = pose == "sit" || pose == "lie" ? f.At : null };

        Goal Choose(Body b, double t)
        {
            var s = b.State;
            var town = _world.Town;
            var place = town.Place(s.Place);
            var spot = s.Spot.Length > 0 ? town.Spots.FirstOrDefault(x => x.Id == s.Spot) : null;
            string building = place?.Building ?? "";
            var near = building.Length > 0 && _built.In.TryGetValue(building, out var there) ? there : new List<Fitting>();
            bool inside = s.Inside || s.Walking && place != null && place.Inside;
            uint pick = Hash(b.Id);
            Goal First(IEnumerable<Fitting> from, string pose, uint turn)
            {
                var l = from.ToList();
                for (int k = 0; k < l.Count; ++k)
                {
                    var f = l[(int)((turn + (uint)k) % (uint)l.Count)];
                    if (Free(f, b.Id) && Stand(f) != null)
                        return At(f, pose);
                }
                return null;
            }
            // Where nobody is to see them: down by a wall.
            if ((s.Lurks > t || s.Why == LifeWhy.Creep) && s.Doing != "sleep" && Hidden_(b, place, inside) is Goal low)
                return low;
            if (s.Doing == "sleep" && building.Length > 0)
            {
                // Their own bed, the same every night.
                var beds = near.Where(f => f.Kind == "bed").ToList();
                string key = building + "|" + b.Id;
                var own = _beds.TryGetValue(key, out string was) ? beds.FirstOrDefault(f => f.Key == was) : null;
                var g = own != null && Free(own, b.Id) ? At(own, "lie") : First(beds.Where(f => !_beds.Any(x => x.Value == f.Key && x.Key != key)), "lie", 0) ?? First(beds, "lie", 0);
                if (g != null && g.Stand != null)
                {
                    _beds[key] = g.Has.Key;
                    return g;
                }
            }
            if (spot != null)
            {
                var stand = _built.Ways.OnFloor(spot.At, 1.5) ?? spot.At;
                var at = near.Where(f => f.Kind != "seat" && f.Kind != "bed" && f.Kind != "table").FirstOrDefault(f => Far(f.At, spot.At) < .5);
                return new Goal { Stand = stand, Face = spot.Face, Has = at != null && Free(at, b.Id) ? at : null, Pose = s.Doing == "work" ? "work" : s.Doing == "look" ? "look" : "stand" };
            }
            if (inside && near.Count > 0)
            {
                if (s.Doing == "eat" || s.Doing == "drink" || s.Doing == "rest" || s.Doing == "chat" || s.Doing == "visit" || s.Doing == "wait" || s.Doing == "sleep")
                {
                    // At a table for a meal, by the fire for a rest, if there is a seat there.
                    string by = s.Doing == "rest" ? "hearth" : "table";
                    var seats = near.Where(f => f.Kind == "seat" && !f.Outside).ToList();
                    var good = seats.Where(f => near.Any(n => n.Kind == by && n.Room == f.Room && Far(n.At, f.At) < 2.2)).ToList();
                    if ((First(good, "sit", pick) ?? First(seats, "sit", pick)) is Goal sit)
                        return sit;
                }
                if (s.Doing == "work" || s.Doing == "tinker" || s.Doing == "shop" || s.Doing == "pray")
                {
                    string[] kinds = s.Doing == "pray" ? new[] { "altar", "seat" } : null;
                    if (s.Doing == "pray" && First(near.Where(f => f.Kind == "seat"), "sit", pick) is Goal pew)
                        return pew;
                    if (s.Doing == "work" || s.Doing == "tinker")
                    {
                        // From one thing to another every little while.
                        uint turn = Hash(b.Id, (uint)(t / 540));
                        var tools = near.Where(f => !NotWork.Contains(f.Kind)).ToList();
                        var more = near.Where(f => f.Kind == "shelf" || f.Kind == "hearth").ToList();
                        if ((turn % 4 == 0 ? First(more, "work", turn) ?? First(tools, "work", turn) : First(tools, "work", turn) ?? First(more, "work", turn)) is Goal work)
                            return work;
                    }
                }
            }
            if (inside && building.Length > 0 && Floor(b, building, Hash(b.Id, (uint)Hash(s.Doing) + (uint)(t / 1500))) is Goal somewhere)
                return somewhere;
            // Out of doors: at the things of the place if it has some, else about its point.
            if (place != null && !place.Inside && s.Doing == "work")
            {
                var about = (building.Length > 0 ? near.Where(f => f.Outside) : _built.In.TryGetValue("", out var loose) ? loose : new List<Fitting>())
                    .Where(f => !NotWork.Contains(f.Kind) && Far(f.At, place.At) < 9).ToList();
                if (First(about, "work", Hash(b.Id, (uint)(t / 900))) is Goal out_)
                    return out_;
            }
            if (place != null && !place.Inside && !inside && About(b, place, t) is Goal about_)
                return about_;
            var to = _built.Ways.OnFloor(s.To, 3) ?? s.To;
            double face = place != null && !place.Inside && s.Doing != "look" && Far(place.At, to) > .4 ? Math.Atan2(place.At[1] - to[1], place.At[0] - to[0]) * 180 / Math.PI : s.Face;
            return new Goal { Stand = to, Face = (face + 360) % 360, Pose = s.Doing == "work" ? "work" : s.Doing == "sleep" ? "lie" : s.Doing == "look" ? "look" : "stand" };
        }

        // Somewhere free on the floor of a building's rooms, looking into the room.
        Goal Floor(Body b, string building, uint pick)
        {
            var rooms = _built.RoomsOf(building);
            for (uint k = 0; k < 10 && rooms.Count > 0; ++k)
            {
                uint h = Hash("floor", pick + k * 7919);
                var r = rooms[(int)(k < 6 ? 0 : h % (uint)rooms.Count)];
                double u = ((h & 1023) / 1023.0 - .5) * 2 * Math.Max(.2, r.HalfW - .7), v = ((h >> 10 & 1023) / 1023.0 - .5) * 2 * Math.Max(.2, r.HalfD - .7);
                var at = Frame.ToLife(r.X + u * r.C + v * r.S, r.Y, r.Z - u * r.S + v * r.C);
                var floor = _built.Ways.OnFloor(at, .5);
                if (floor == null || Math.Abs(floor[2] - r.Y) > .4 || _bodies.Values.Any(o => o != b && Far(o.Way[o.Way.Length - 1], floor) < .7 && Math.Abs(o.Way[o.Way.Length - 1][2] - floor[2]) < 1))
                    continue;
                if (_built.WaysIn.TryGetValue(building, out var ways) && ways.All(w => _built.Ways.Way(w.Outside, floor) == null))
                    continue;
                return new Goal { Stand = floor, Face = (Math.Atan2(-(r.Z) - floor[1], r.X - floor[0]) * 180 / Math.PI + 360) % 360, Pose = b.State.Doing == "work" ? "work" : b.State.Doing == "sleep" ? "lie" : "stand" };
            }
            return null;
        }

        // ── going ──

        /// <summary>Metres a second of the world's clock at a stroll.</summary>
        double Slow => Stroll / _pace;

        void Go(Body b, Goal g, double from, double speed, bool there = false, double[][] by = null)
        {
            // Going on with the same thing where they are: nothing to tell.
            if (!there && b.Acts == null && from >= b.Arrives && b.Version > 0 && g.Has == b.Has && g.Pose == b.Pose && Math.Abs(g.Face - b.Face) < 1 && Far(b.Way[b.Way.Length - 1], g.Stand) < .06)
                return;
            (b.Acts, b.Low) = (null, null);
            Take(b, g.Has);
            var start = b.At(from);
            var way = there ? null : by ?? (Far(start, g.Stand) < .06 && Math.Abs(start[2] - g.Stand[2]) < .1 ? null : _built.Ways.Way(start, g.Stand));
            if (way == null)
            {
                // (Nothing leads there: they are simply there, as the ledger has them.)
                b.Way = new[] { g.Stand };
                b.Times = new[] { from };
            }
            else
            {
                b.Way = way;
                b.Times = new double[way.Length];
                b.Times[0] = from;
                for (int i = 1; i < way.Length; ++i)
                    b.Times[i] = b.Times[i - 1] + Ways.Length(new[] { way[i - 1], way[i] }) / speed;
            }
            b.Pose = g.Pose;
            b.Face = g.Face;
            b.Rest = g.Rest;
            ++b.Version;
        }

        /// <summary>Everybody looked at once: those whose doing changed are given their next leg.</summary>
        public void Follow(LifeWorld world, double now, Func<string, bool> away)
        {
            bool anew = !ReferenceEquals(_world, world);
            if (anew)
            {
                _world = world;
                foreach (var b in _bodies.Values)
                    b.State = world.StateOf(b.Id) ?? b.State;
            }
            Reads(world, now, anew);
            var here = new HashSet<string>(StringComparer.Ordinal);
            foreach (var s in world.People)
            {
                string id = s.Person.Id;
                here.Add(id);
                bool fresh = !_bodies.TryGetValue(id, out var b);
                if (fresh)
                    _bodies[id] = b = new Body { State = s, Id = id };
                b.State = s;
                bool hidden = s.Stage == LifeAges.InArms || s.Boat.Length > 0 || away != null && away(id);
                string load = s.Doing == "water" ? "bucket" : world.LoadOf(id)?.Goods ?? "";
                if (s.Boat != b.Boat || load != b.Load)
                {
                    (b.Boat, b.Load) = (s.Boat, load);
                    ++b.Version;
                }
                if (hidden != b.Hidden)
                {
                    b.Hidden = hidden;
                    ++b.Version;
                }
                // The player talks with them: they stop where they are and look at the player, on their way too (whoever sits stays sitting).
                if (!hidden && s.Talk != null && s.Talk.On(now) && s.Talk.A == LifeWorld.PlayerId && !s.Riding(now))
                {
                    bool seated = now >= b.Arrives && (b.Pose == "sit" || b.Pose == "lie");
                    if (fresh)
                    {
                        b.Way = new[] { s.Where(now) };
                        b.Times = new[] { now };
                        ++b.Version;
                    }
                    var at = b.At(now);
                    double face = You != null && Far(You, at) > .05 ? (Math.Atan2(You[1] - at[1], You[0] - at[0]) * 180 / Math.PI + 360) % 360 : b.Face;
                    if (!seated && (b.Pose != "talk" || now < b.Arrives || Math.Abs((face - b.Face + 540) % 360 - 180) > 8))
                    {
                        Take(b, null);
                        b.Way = new[] { at };
                        b.Times = new[] { now };
                        (b.Acts, b.Low, b.Held) = (null, null, 0);
                        b.Pose = "talk";
                        b.Face = face;
                        b.Rest = null;
                        ++b.Version;
                    }
                    // (After it they are looked at anew: on along their way, or to what they were at.)
                    b.Walk = double.NaN;
                    b.Sign = seated ? b.Sign : "";
                    continue;
                }
                if (hidden)
                {
                    b.Way = new[] { s.Where(now) };
                    b.Times = new[] { now };
                    Take(b, null);
                    (b.Sign, b.Acts, b.Low, b.Held) = ("", null, null, 0);
                    continue;
                }
                if (Busy(b, now, fresh))
                    continue;
                if (s.Walking)
                {
                    b.Held = 0;
                    if (b.Walk == s.Leave && !fresh)
                        continue;
                    // (On the same way still, only faster from here on: it has come on to rain.)
                    bool hastens = !fresh && !double.IsNaN(b.Walk) && ReferenceEquals(b.WalkTo, s.To);
                    b.Walk = s.Leave;
                    b.WalkTo = s.To;
                    b.Sign = "";
                    if (fresh)
                    {
                        b.Way = new[] { s.From };
                        b.Times = new[] { s.Leave };
                    }
                    // As fast as the ledger has them walk, and there when it has them there: from where they are to where they will be.
                    double metres = s.Along != null ? s.Along[s.Along.Length - 1] : _built.Ways.Metres(s.From, s.To), speed = Math.Max(Slow * .5, metres / Math.Max(1, s.Arrive - s.Leave));
                    if (s.Ride.Length > 0 && s.Way != null)
                        Ride(b, s);
                    else
                    {
                        Go(b, Choose(b, s.Arrive), hastens ? now : Math.Max(s.Leave, Math.Min(now, s.Leave + 60)), speed);
                        Stoops(b, now);
                    }
                    continue;
                }
                bool talking = s.Talk != null && s.Talk.On(now) && s.Talk.A != s.Talk.B && s.Talk.B.Length > 0;
                string door = world.AtDoor(id), sign = $"{s.Place}|{s.Spot}|{s.Doing}|{s.Inside}|{door}{(InTheWet(b, now) ? "|wet" : "")}{(Hides(s, now) ? "|low" : "")}";
                if (!talking && s.Doing == "water" && Bucket(b, s, sign, now, fresh))
                    continue;
                if (sign == b.Sign && talking == b.TalkOn && now < b.Turn)
                    continue;
                bool same = sign == b.Sign;
                b.TalkOn = talking;
                b.Sign = sign;
                // At work they go from one thing to the next; whoever stands about shifts now and then.
                b.Turn = now + (s.Doing == "sleep" ? double.PositiveInfinity : s.Doing == "work" ? 420 + Hash(id, (uint)(now / 60)) % 420 : 1200 + Hash(id, (uint)(now / 60)) % 1200);
                if (talking && !s.Inside && Partner(s.Talk, id) is Body other && b.Pose != "sit" && b.Pose != "lie")
                {
                    var p = other.At(now);
                    var me = b.At(now);
                    var to = me;
                    if (s.Talk.A == id && Far(p, me) > 2.4 && Far(p, me) < 40)
                    {
                        double k = 1.15 / Math.Max(.01, Far(p, me));
                        to = _built.Ways.OnFloor(new[] { p[0] + (me[0] - p[0]) * k, p[1] + (me[1] - p[1]) * k, p[2] }, .8) ?? me;
                    }
                    Go(b, new Goal { Stand = to, Has = b.Has, Face = (Math.Atan2(p[1] - to[1], p[0] - to[0]) * 180 / Math.PI + 360) % 360, Pose = "talk" }, now, Slow * 1.3, fresh);
                    continue;
                }
                if (door.Length > 0 && _built.WaysIn.TryGetValue(door, out var ways) && _built.Ways.OnFloor(ways[0].Inside, 1) is double[] sill)
                {
                    Go(b, new Goal { Stand = sill, Face = Math.Atan2(ways[0].Outside[1] - sill[1], ways[0].Outside[0] - sill[0]) * 180 / Math.PI }, now, Slow, fresh);
                    continue;
                }
                var goal = Choose(b, now);
                // Just come in, still on their way to it: they go on.
                if (!same && goal.Has != null && goal.Has == b.Has && goal.Pose == b.Pose && !fresh && Far(goal.Stand, b.Way[b.Way.Length - 1]) < .1)
                    continue;
                if (!same && now < b.Arrives && goal.Has == null && b.Has == null && goal.Pose == b.Pose && _built.RoomAt(b.Way[b.Way.Length - 1])?.Building == _world.Town.Place(s.Place)?.Building)
                    continue;
                Go(b, goal, now, goal.Has?.Kind == Cover && b.Arrives <= now ? Slow * 2.4 : Slow, fresh);
            }
            foreach (string gone in _bodies.Keys.Where(k => !here.Contains(k)).ToList())
            {
                Take(_bodies[gone], null);
                _bodies.Remove(gone);
                Gone.Add(gone);
            }
        }

        /// <summary>Metres to the water beyond which they are not seen going for it (they stand at the door, and the ledger counts their buckets).</summary>
        const double WaterFar = 160;

        // With a bucket at a fire: to the nearest water and back at a run, over and over, and what is in it thrown at the door. False
        // when there is no water to be seen going to.
        bool Bucket(Body b, LifeState s, string sign, double now, bool fresh)
        {
            if (sign == b.Sign && now < b.Turn)
                return true;
            var fire = _world.AtFire(b.Id);
            if (fire == null || !fire.Value.Bucket || fire.Value.Water == null)
                return false;
            var (door, water, burns, _) = fire.Value;
            var throwAt = _built.Ways.OnFloor(s.To, 2) ?? s.To;
            // (Side by side along the water, not all in one spot.)
            double a = Hash(b.Id) % 360 * Math.PI / 180;
            var dip = _built.Ways.OnFloor(new[] { water[0] + 1.6 * Math.Cos(a), water[1] + 1.6 * Math.Sin(a), water[2] }, 2.5) ?? _built.Ways.OnFloor(water, 4);
            if (dip == null || Far(dip, door) > WaterFar || _built.Ways.Way(throwAt, dip) == null)
                return false;
            b.Fetching = sign != b.Sign || !b.Fetching;
            b.Sign = sign;
            b.TalkOn = false;
            Go(b, b.Fetching ? new Goal { Stand = dip, Face = Toward(dip, water), Pose = "work" } : new Goal { Stand = throwAt, Face = Toward(throwAt, burns), Pose = "work" }, now, Slow * 3, fresh);
            b.Turn = b.Arrives + (b.Fetching ? 2 : 3) * _pace;
            return true;
        }

        /// <summary>Who has gone from the world since the last telling.</summary>
        public readonly List<string> Gone = new List<string>();

        Body Partner(LifeTalk talk, string id) => Of(talk.Partner(id));

        // Riding or driving part of the way: by the ledger's own points and hours.
        static void Ride(Body b, LifeState s)
        {
            (b.Way, b.Times) = Timed(s);
            b.Pose = "stand";
            b.Face = s.Face;
            b.Rest = null;
            ++b.Version;
        }

        /// <summary>The points somebody (or something) on their way goes by, and when they are at each.</summary>
        public static (double[][] Way, double[] Times) Timed(LifeState s)
        {
            if (s.Way == null || s.Along == null)
                return (new[] { s.From, s.To }, new[] { s.Leave, s.Arrive });
            var points = new List<double[]>();
            var times = new List<double>();
            double end = s.Along[s.Along.Length - 1];
            double When(double d) => s.RideOff <= s.RideOn ? s.Leave + (s.Arrive - s.Leave) * d / Math.Max(.01, end)
                : d < s.RideFrom ? s.Leave + (s.RideOn - s.Leave) * d / Math.Max(.01, s.RideFrom) : d < s.RideTo ? s.RideOn + (s.RideOff - s.RideOn) * (d - s.RideFrom) / Math.Max(.01, s.RideTo - s.RideFrom)
                : s.RideOff + (s.Arrive - s.RideOff) * (d - s.RideTo) / Math.Max(.01, end - s.RideTo);
            for (int i = 0; i < s.Way.Length; ++i)
            {
                points.Add(s.Way[i]);
                times.Add(When(s.Along[i]));
            }
            foreach (double at in s.RideOff > s.RideOn ? new[] { s.RideOn, s.RideOff } : new double[0])
            {
                int k = times.FindIndex(x => x > at);
                if (k > 0)
                {
                    points.Insert(k, s.Where(at));
                    times.Insert(k, at);
                }
            }
            return (points.ToArray(), times.ToArray());
        }

        /// <summary>How far a way leaves the floor at the worst, metres (checked every quarter metre).</summary>
        public static double Off(BuiltWorld built, double[][] way)
        {
            double most = 0;
            for (int i = 1; i < way.Length; ++i)
            {
                double far = Far(way[i - 1], way[i]);
                for (double d = 0; d < far; d += .25)
                {
                    double k = d / far;
                    var p = new[] { way[i - 1][0] + (way[i][0] - way[i - 1][0]) * k, way[i - 1][1] + (way[i][1] - way[i - 1][1]) * k, way[i - 1][2] + (way[i][2] - way[i - 1][2]) * k };
                    var f = built.Ways.OnFloor(p, 2);
                    most = Math.Max(most, f == null ? 2 : Math.Max(Far(f, p) - .18, Math.Abs(f[2] - p[2])));
                }
            }
            return most;
        }

        // ── telling ──

        public static JArray P(double[] p) => new JArray(Math.Round(p[0], 2), Math.Round(p[2], 2), Math.Round(-p[1], 2));

        /// <summary>One body for the picture, in the world's own frame: way (x,y,z), t (when at each), then what they do there.</summary>
        public JObject Tell(Body b)
        {
            b.Told = b.Version;
            var o = new JObject { ["id"] = b.Id };
            if (b.Hidden)
            {
                o["hidden"] = true;
                if (b.Boat.Length > 0)
                    o["aboard"] = b.Boat;
                return o;
            }
            o["way"] = new JArray(b.Way.Select(P));
            o["t"] = new JArray(b.Times.Select(t => Math.Round(t, 1)));
            o["pose"] = b.Pose;
            o["turn"] = Math.Round(Frame.Turn(b.Face), 0);
            if (b.Rest != null)
                o["rest"] = P(b.Rest);
            Tells(b, o);
            o["doing"] = b.State.Doing;
            if (b.Load.Length > 0)
                o["load"] = b.Load;
            if (b.State.Walking && b.State.Ride.Length > 0)
                o["ride"] = new JArray(b.State.Ride, Math.Round(b.State.RideOn, 1), Math.Round(b.State.RideOff, 1));
            return o;
        }
    }
}
