using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.WorldLife;
using Newtonsoft.Json.Linq;

namespace CharWorld.Life
{
    /// <summary>
    /// What somebody is seen doing with their hands: reaching for a thing, laying one down, handing it over, striking, being struck, breaking
    /// something, keeping out of sight, going bent low. The ledger has each of these as a line with a time (LifeWrong), a fight as a talk of
    /// a few minutes, and who keeps out of sight until when; here each is given its place in the room and its moments, a second or two of
    /// the picture's own time each. It is what somebody standing by would see, and no more: not whose it was, nor why.
    /// Nothing here is the world's: whether it is shown or not, everything goes the same way.
    /// </summary>
    sealed partial class Bodies
    {
        public sealed partial class Body
        {
            /// <summary>One thing after another once they are there: from when, what ("" as they stand).</summary>
            public List<(double At, string Pose)> Acts;
            /// <summary>When on their way they go bent low, and how: sneak, or clutch (with something held to them).</summary>
            public List<(double From, double To, string Gait)> Low;
            /// <summary>Kept at it until then.</summary>
            internal double Held;
            /// <summary>What they last did behind somebody's back, which they are still to get away from.</summary>
            internal LifeWrong Did;
        }

        /// <summary>World seconds after which something done is no longer shown (the clock was turned on, or they were not looked at).</summary>
        const double Fresh = 120;

        /// <summary>Metres they go bent low before the place and after it: in the night, in the day.</summary>
        const double LowNight = 22, LowDay = 9;

        int _read = -1;
        readonly Dictionary<string, LifeWrong> _done = new Dictionary<string, LifeWrong>(StringComparer.Ordinal);

        // What has come into the ledger since it was last looked at.
        void Reads(LifeWorld world, double now, bool anew)
        {
            var ledger = world.Ledger;
            if (anew || _read > ledger.Count || _read < 0)
                for (_read = ledger.Count; _read > 0 && ledger[_read - 1].Time > now - Fresh;)
                    --_read;
            if (anew)
                _done.Clear();
            else if (_done.Count > 0)
                foreach (string id in _done.Where(d => now - d.Value.Time >= Fresh).Select(d => d.Key).ToList())
                    _done.Remove(id);
            for (; _read < ledger.Count; ++_read)
            {
                var w = ledger[_read];
                if (now - w.Time < Fresh && w.By != w.To && (w.Act == "take" || w.Act == "put" || w.Act == "spoil" || w.Act == "burn" || w.Act == "give" && w.True))
                    _done[w.By] = w;
            }
        }

        static double Toward(double[] from, double[] to) => (Math.Atan2(to[1] - from[1], to[0] - from[0]) * 180 / Math.PI + 360) % 360;

        static bool Hides(LifeState s, double t) => s.Lurks > t || s.Why == LifeWhy.Creep && !s.Walking;

        /// <summary>They are at something with their hands (or have only now done it): it is shown, and the rest waits. False: nothing of the kind.</summary>
        bool Busy(Body b, double now, bool fresh)
        {
            var s = b.State;
            _done.TryGetValue(b.Id, out var w);
            if (s.Walking)
            {
                // (They went at once: it is seen that they have it with them, no more.)
                if (w != null && w.Act != "give")
                    b.Did = w;
                _done.Remove(b.Id);
                return false;
            }
            if (s.Talk != null && s.Talk.Kind == "blow" && s.Talk.On(now) && b.Sign != Blow(s.Talk) && Fights(s.Talk, now))
                return true;
            if (w != null && !fresh && w.Place == s.Place)
            {
                _done.Remove(b.Id);
                Does(b, w, now);
            }
            if (now < b.Held)
                return true;
            if (b.Held > 0)
            {
                b.Held = 0;
                b.Sign = "";
            }
            return false;
        }

        void Holds(Body b, double until)
        {
            b.Held = until;
            b.Turn = until;
            b.TalkOn = false;
            ++b.Version;
        }

        // ── taking, laying down, handing over, breaking ──

        void Does(Body b, LifeWrong w, double now)
        {
            var s = b.State;
            string building = _world.Town.Place(s.Place)?.Building ?? "";
            var at = b.At(now);
            if (w.Act == "give")
            {
                var to = Of(w.To);
                if (to == null || to.Hidden || to.State.Walking || to.State.Place != s.Place || w.Amount <= 0)
                    return;
                Hands(b, to, now);
                return;
            }
            // (Caught at it before anything was done: where they stand, once.)
            bool caught = w.Act != "burn" && w.Amount <= 0 || w.Act == "take" && !w.Got;
            Fitting f = null;
            if (!caught && building.Length > 0 && _built.In.TryGetValue(building, out var near))
            {
                var rooms = near.Where(x => !x.Outside && x.Kind != "seat" && x.Kind != "bed" && x.Kind != "hearth" && Free(x, b.Id) && Stand(x) != null).ToList();
                var good = rooms.Where(x => x.Kind == "store" || x.Kind == "shelf" || x.Kind == "chest" || x.Kind == "larder").ToList();
                f = (good.Count > 0 ? good : rooms).OrderBy(x => Far(Stand(x), at) + 3 * Math.Abs(x.At[2] - at[2]) + Hash(b.Id + x.Key, (uint)w.Id) % 100 * .03).FirstOrDefault();
            }
            bool openly = w.Agreed || w.Kind.Length == 0;
            var goal = f != null ? At(f, "stand") : new Goal { Stand = at, Face = b.Face, Has = b.Has };
            Go(b, goal, now, openly ? Slow : Slow * .9);
            if (f != null && !openly && b.Way.Length > 1)
                b.Low = new List<(double, double, string)> { (now, b.Arrives, "sneak") };
            double t = b.Arrives + .3 * _pace;
            b.Acts = new List<(double, string)>();
            void Then(string pose, double seconds)
            {
                b.Acts.Add((t, pose));
                t += seconds * _pace;
            }
            switch (w.Act)
            {
                case "take":
                    Then("take", caught ? 1.4 : 2.7);
                    if (!caught)
                        Then("take", 2.7);
                    break;
                case "spoil":
                    Then("smash", caught ? 1.3 : 1.3 * (6 + Hash(b.Id, (uint)w.Id) % 3));
                    break;
                default:
                    Then("put", caught ? 1.4 : 2.8);
                    break;
            }
            b.Acts.Add((t, ""));
            if (!openly)
                b.Did = w;
            b.Sign = "";
            Holds(b, t + .4 * _pace);
        }

        void Hands(Body a, Body b, double now)
        {
            var p = b.At(now);
            var me = a.At(now);
            var spot = Beside(p, me, .95, a, b);
            Go(a, new Goal { Stand = spot, Face = Toward(spot, p), Has = null }, now, Slow * 1.2);
            double t = a.Arrives + .3 * _pace;
            a.Acts = new List<(double, string)> { (t, "give"), (t + 2.3 * _pace, "") };
            a.Sign = "";
            Holds(a, t + 2.6 * _pace);
            if (now < b.Arrives || b.Pose == "sit" || b.Pose == "lie" || now < b.Held)
                return;
            Go(b, new Goal { Stand = p, Face = Toward(p, spot), Has = b.Has }, now, Slow);
            b.Acts = new List<(double, string)> { (t + .5 * _pace, "take"), (t + 3.1 * _pace, "") };
            b.Sign = "";
            Holds(b, t + 3.3 * _pace);
        }

        /// <summary>A free spot so far from `p`, on the side `from` lies if it can be: where they stand when there is none.</summary>
        double[] Beside(double[] p, double[] from, double far, params Body[] but)
        {
            double a = Far(p, from) > .05 ? Math.Atan2(from[1] - p[1], from[0] - p[0]) : 0;
            for (int k = 0; k < 12; ++k)
            {
                double b = a + (k + 1) / 2 * (k % 2 == 0 ? 1 : -1) * Math.PI / 6;
                var q = new[] { p[0] + far * Math.Cos(b), p[1] + far * Math.Sin(b), p[2] };
                var on = _built.Ways.OnFloor(q, .3);
                if (on == null || Math.Abs(on[2] - p[2]) > .3 || !_built.Ways.Clear(p, on) || _bodies.Values.Any(o => !but.Contains(o) && !o.Hidden && Far(o.Way[o.Way.Length - 1], on) < .45 && Math.Abs(o.Way[o.Way.Length - 1][2] - on[2]) < 1))
                    continue;
                return new[] { q[0], q[1], on[2] };
            }
            return from;
        }

        // ── blows ──

        static string Blow(LifeTalk talk) => FormattableString.Invariant($"blow|{talk.A}|{talk.Time:0}");

        // The one who began goes up to the other, and it goes to and fro as it went by the ledger: struck and not struck back, both, or the one who began it on the ground.
        bool Fights(LifeTalk talk, double now)
        {
            Body a = Of(talk.A), b = Of(talk.B);
            if (a == null || b == null || a.Hidden || b.Hidden || a.State.Walking || b.State.Walking || a.Version == 0 || b.Version == 0)
                return false;
            double end = talk.Time + talk.Seconds, r = _pace;
            var p = b.At(now);
            // (Up from where they sat.)
            if (now >= b.Arrives)
                p = b.Way[b.Way.Length - 1];
            var spot = Far(a.At(now), p) > 60 ? a.At(now) : Beside(p, a.At(now), .8, a, b);
            Go(b, new Goal { Stand = p, Face = Toward(p, spot) }, now, Slow * 2, Far(b.At(now), p) < .06);
            Go(a, new Goal { Stand = spot, Face = Toward(spot, p) }, now, Slow * 2.7);
            // (However far it was, the blows are struck in the time there is.)
            double t = Math.Min(a.Arrives, Math.Max(now, end - 14 * r)) + .25 * r;
            if (a.Arrives > t)
            {
                a.Way = new[] { spot };
                a.Times = new[] { now };
            }
            bool one = talk.Outcome == "hit", lost = talk.Outcome == "lost";
            int n = one ? 3 : lost ? 7 : 8;
            n = Math.Max(1, Math.Min(n, (int)((end - t - 8 * r) / (1.7 * r))));
            a.Acts = new List<(double, string)>();
            b.Acts = new List<(double, string)>();
            for (int k = 0; k < n; ++k)
            {
                uint h = Hash(talk.A + talk.B, (uint)(talk.Time / 60) * 31 + (uint)k);
                bool last = k == n - 1;
                // (The last blow is the winner's.)
                bool his = one || (last ? !lost : (k + (h % 5 == 0 ? 1 : 0)) % 2 == 0);
                var (x, y) = his ? (a, b) : (b, a);
                x.Acts.Add((t, last || h % 3 != 0 ? "punch" : "jab"));
                y.Acts.Add((t + (last || h % 3 != 0 ? .28 : .13) * r, last && (one || lost) ? "fall" : "reel"));
                t += (1.35 + h % 90 / 100.0) * r;
            }
            var down = one ? b : lost ? a : null;
            double up = Math.Max(t + 3 * r, Math.Min(end - 3 * r, t + 9 * r));
            foreach (var x in new[] { a, b })
            {
                if (x == down)
                {
                    x.Acts.Add((up, "rise"));
                    x.Acts.Add((up + 2 * r, ""));
                }
                else
                {
                    x.Acts.Add((t + .2 * r, "guard"));
                    x.Acts.Add((t + 2.4 * r, ""));
                }
                x.Sign = Blow(talk);
                Holds(x, Math.Max(end, x == down ? up + 2.2 * r : 0));
            }
            // Whoever parts them: between them as the last of it falls.
            if (talk.Detail.Length > 0 && Of(talk.Detail) is Body c && !c.Hidden && !c.State.Walking && c.Version > 0 && c != a && c != b && Far(c.At(now), p) < 40)
            {
                var middle = new[] { (p[0] + spot[0]) / 2, (p[1] + spot[1]) / 2, p[2] };
                double side = Math.Atan2(spot[1] - p[1], spot[0] - p[0]) + Math.PI / 2, near = Math.Cos(side) * (c.At(now)[0] - middle[0]) + Math.Sin(side) * (c.At(now)[1] - middle[1]) < 0 ? -1 : 1;
                var to = Beside(middle, new[] { middle[0] + near * Math.Cos(side), middle[1] + near * Math.Sin(side), middle[2] }, .7, a, b, c);
                double speed = Slow * 2.4, off = Math.Max(now, t - .8 * r - Far(c.At(now), to) * 1.2 / speed);
                Go(c, new Goal { Stand = to, Face = Toward(to, middle) }, off, speed);
                c.Acts = new List<(double, string)> { (Math.Max(c.Arrives, t - .3 * r), "part"), (Math.Max(c.Arrives, t) + 4 * r, "") };
                c.Sign = "";
                Holds(c, Math.Max(c.Arrives, t) + 4.5 * r);
            }
            return true;
        }

        // ── bent low ──

        /// <summary>On their way: bent low for the last of it when nobody is to know they come, and for the first of it when they come from such a thing.</summary>
        void Stoops(Body b, double now)
        {
            var low = new List<(double, double, string)>();
            double far = LifeWorld.Night(b.Arrives) ? LowNight : LowDay;
            if (b.Did != null)
            {
                if (b.Times[0] - b.Did.Time < 20 * LifeWorld.Minute)
                    low.Add((b.Times[0], When(b, far), b.Did.Act == "take" && b.Did.Got ? "clutch" : "sneak"));
                b.Did = null;
            }
            if (b.State.Why == LifeWhy.Creep)
                low.Add((When(b, Ways.Length(b.Way) - far), b.Arrives, "sneak"));
            if (low.Count == 0)
                return;
            b.Low = low;
            ++b.Version;
        }

        // When they have gone so many metres of their way.
        static double When(Body b, double metres)
        {
            for (int i = 1; i < b.Way.Length; ++i)
            {
                double leg = Ways.Length(new[] { b.Way[i - 1], b.Way[i] });
                if (metres <= leg)
                    return b.Times[i - 1] + (b.Times[i] - b.Times[i - 1]) * Math.Max(0, metres) / Math.Max(.01, leg);
                metres -= leg;
            }
            return b.Arrives;
        }

        readonly Dictionary<string, List<Fitting>> _hides = new Dictionary<string, List<Fitting>>(StringComparer.Ordinal);

        /// <summary>Out of sight: down by a wall of the place, their back to it; inside, by the door they came in at if there is nothing better.</summary>
        Goal Hidden_(Body b, LifePlace place, bool inside)
        {
            if (place == null)
                return null;
            string key = place.Id + (inside ? "|in" : "");
            if (!_hides.TryGetValue(key, out var spots))
            {
                _hides[key] = spots = new List<Fitting>();
                var room = inside && place.Building.Length > 0 ? _built.RoomsOf(place.Building).FirstOrDefault() : null;
                var middle = room != null ? _built.Ways.OnFloor(Frame.ToLife(room.X, room.Y, room.Z), 2) : _built.Ways.OnFloor(place.At, 3);
                double wide = room != null ? Math.Max(room.HalfW, room.HalfD) : 11;
                for (double r = inside ? .8 : 2.5; middle != null && r <= wide && spots.Count < 12; r += .5)
                    for (int k = 0; k < 24 && spots.Count < 12; ++k)
                    {
                        double a = k * Math.PI / 12 + r;
                        var at = _built.Ways.OnFloor(new[] { middle[0] + r * Math.Cos(a), middle[1] + r * Math.Sin(a), middle[2] }, .2);
                        if (at == null || Math.Abs(at[2] - middle[2]) > .8 || (_built.RoomAt(at) != null) != (room != null) || spots.Any(o => Far(o.At, at) < 1.2) || OnRails(at))
                            continue;
                        // What it is by: nothing to stand on half a metre to that side (nor a little beyond).
                        double wx = 0, wy = 0;
                        int walls = 0;
                        for (int i = 0; i < 8; ++i)
                        {
                            double c = Math.Cos(i * Math.PI / 4), d = Math.Sin(i * Math.PI / 4);
                            if (new[] { .6, .95 }.Any(m => _built.Ways.OnFloor(new[] { at[0] + c * m, at[1] + d * m, at[2] }, .15) is double[] q && Math.Abs(q[2] - at[2]) < .5))
                                continue;
                            wx += c;
                            wy += d;
                            ++walls;
                        }
                        if (walls < 2 || walls > 5 || wx * wx + wy * wy < 1 || _built.Ways.Way(middle, at) == null)
                            continue;
                        spots.Add(new Fitting { Kind = "hide", At = at, Face = (Math.Atan2(-wy, -wx) * 180 / Math.PI + 360) % 360, Outside = !inside });
                    }
            }
            var best = b.Has != null && spots.Contains(b.Has) ? b.Has : spots.Where(f => Free(f, b.Id)).OrderBy(f => Hash(b.Id + f.Key) % 100).FirstOrDefault();
            if (best != null)
                return new Goal { Stand = best.At, Has = best, Face = best.Face, Pose = "hide" };
            if (inside && _built.WaysIn.TryGetValue(place.Building, out var ways) && _built.Ways.OnFloor(ways[0].Inside, 1) is double[] sill)
                return new Goal { Stand = sill, Face = Toward(sill, _built.Ways.OnFloor(place.At, 3) ?? place.At), Pose = "hide" };
            return null;
        }

        // ── telling ──

        static void Tells(Body b, JObject o)
        {
            if (b.Acts != null)
                o["acts"] = new JArray(b.Acts.Select(a => new JArray(Math.Round(a.At, 1), a.Pose)));
            if (b.Low != null)
                o["low"] = new JArray(b.Low.Select(l => new JArray(Math.Round(l.From, 1), Math.Round(l.To, 1), l.Gait)));
        }
    }
}
