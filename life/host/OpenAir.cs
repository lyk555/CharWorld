using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.WorldLife;

namespace CharWorld.Life
{
    /// <summary>
    /// Where people stand about out of doors. The ledger has everybody who is at the market at the market's point, a couple of metres
    /// about it; on the picture forty people cannot stand there. So a place in the open has its spots: before its stalls (whoever eats
    /// or buys), and in knots of three over the open floor from its middle outward (whoever rests, chats, waits), one person to a spot,
    /// none of them in a building, on a train's rails or where something stands parked. Friends go to stand with friends. When it rains they crowd in under
    /// what is over them there: the awnings, a bridge, an arcade.
    /// </summary>
    sealed partial class Bodies
    {
        const string Stall = "open.stall", Knot = "open.knot", Cover = "open.cover";

        /// <summary>How far from a place's point it is still the place (metres), how far apart knots are, how wide one is.</summary>
        const double OpenWide = 24, KnotApart = 2.5, KnotWide = .62;

        readonly Dictionary<string, List<Fitting>> _open = new Dictionary<string, List<Fitting>>(StringComparer.Ordinal);

        static readonly HashSet<string> Stand_ = new HashSet<string> { "eat", "drink", "rest", "chat", "visit", "wait", "walk", "shop", "work" };

        // Whether a train goes over it (whoever waits for one stands beside the rails, not on them).
        bool OnRails(double[] at) => _world.Town.Lines.Any(l => l.Railed && _world.VehicleKind(l.Vehicle) is LifeVehicleKind kind
            && (Nears(l.Comes?.By, at, kind.Wide / 2 + .5) || Nears(l.Goes?.By, at, kind.Wide / 2 + .5)));

        static bool Nears(double[][] way, double[] at, double within)
        {
            for (int i = 1; i < (way?.Length ?? 0); ++i)
            {
                double dx = way[i][0] - way[i - 1][0], dy = way[i][1] - way[i - 1][1], far = dx * dx + dy * dy, px = at[0] - way[i - 1][0], py = at[1] - way[i - 1][1];
                double k = far > 0 ? Math.Max(0, Math.Min(1, (px * dx + py * dy) / far)) : 0, ox = px - dx * k, oy = py - dy * k;
                if (ox * ox + oy * oy < within * within)
                    return true;
            }
            return false;
        }

        /// <summary>The spots of a place in the open, those nearest its middle first.</summary>
        List<Fitting> Open(LifePlace place)
        {
            if (_open.TryGetValue(place.Id, out var spots))
                return spots;
            _open[place.Id] = spots = new List<Fitting>();
            var middle = _built.Ways.OnFloor(place.At, 3);
            if (middle == null)
                return spots;
            var sellers = _world.Town.Spots.Where(s => s.Place == place.Id && Far(s.At, middle) < OpenWide * 1.5).ToList();
            void Add(string kind, double x, double y, double face)
            {
                var at = _built.Ways.OnFloor(new[] { x, y, middle[2] }, .4);
                if (at == null || Math.Abs(at[2] - middle[2]) > 1.2 || _built.RoomAt(at) != null || OnRails(at) || spots.Any(o => Far(o.At, at) < .5) || sellers.Any(s => Far(s.At, at) < .8))
                    return;
                // (Straight over from one that can be come to is quicker found out than a way.)
                if (!_built.Ways.Clear(middle, at) && !spots.Skip(spots.Count - 6).Any(o => _built.Ways.Clear(o.At, at)) && _built.Ways.Way(middle, at) == null)
                    return;
                spots.Add(new Fitting { Kind = kind, At = at, Face = (face % 360 + 360) % 360, Outside = true });
            }
            foreach (var s in sellers)
            {
                double a = s.Face * Math.PI / 180, ca = Math.Cos(a), sa = Math.Sin(a);
                foreach (var (out_, side) in new[] { (1.75, -.4), (1.75, .4), (1.9, -1.15), (1.9, 1.15), (2.7, 0), (2.8, -.8), (2.8, .8) })
                    Add(Stall, s.At[0] + ca * out_ - sa * side, s.At[1] + sa * out_ + ca * side, s.Face + 180);
            }
            // Out from the middle as seeds lie in a sunflower: evenly, and to no line.
            for (int k = 0; ; ++k)
            {
                double r = KnotApart * .56 * Math.Sqrt(k), a = k * 2.399963;
                if (r > OpenWide)
                    break;
                double x = middle[0] + r * Math.Cos(a), y = middle[1] + r * Math.Sin(a), turn = Hash(place.Id, (uint)k) % 360;
                for (int i = 0; i < 3; ++i)
                {
                    double b = (turn + i * 120 + Hash(place.Id, (uint)(k * 3 + i)) % 40) * Math.PI / 180;
                    Add(Knot, x + KnotWide * Math.Cos(b), y + KnotWide * Math.Sin(b), b * 180 / Math.PI + 180);
                }
            }
            return spots;
        }

        readonly Dictionary<string, List<Fitting>> _covers = new Dictionary<string, List<Fitting>>(StringComparer.Ordinal);

        /// <summary>Where one stands dry at a place under awnings: wherever something is over the ground there.</summary>
        List<Fitting> Covers(LifePlace place)
        {
            if (_covers.TryGetValue(place.Id, out var spots))
                return spots;
            _covers[place.Id] = spots = new List<Fitting>();
            var grid = _world.Cells;
            var middle = _built.Ways.OnFloor(place.At, 3);
            if (grid?.Surface == null || middle == null)
                return spots;
            for (double r = 0; r <= OpenWide; r += .8)
                for (int k = 0, n = Math.Max(1, (int)(2 * Math.PI * r / .8)); k < n; ++k)
                {
                    double a = 2 * Math.PI * k / n, x = middle[0] + r * Math.Cos(a), y = middle[1] + r * Math.Sin(a);
                    int cx = (int)Math.Floor((x - grid.X0) / grid.Size), cy = (int)Math.Floor((y - grid.Y0) / grid.Size);
                    if (cx < 0 || cy < 0 || cx >= grid.Nx || cy >= grid.Ny || !(grid.Surface.Height[cy * grid.Nx + cx] > middle[2] + 1.9))
                        continue;
                    var at = _built.Ways.OnFloor(new[] { x, y, middle[2] }, .4);
                    if (at == null || Math.Abs(at[2] - middle[2]) > 1.2 || _built.RoomAt(at) != null || OnRails(at) || spots.Any(o => Far(o.At, at) < .62) || _built.Ways.Way(middle, at) == null)
                        continue;
                    spots.Add(new Fitting { Kind = Cover, At = at, Face = (Hash(place.Id, (uint)spots.Count) % 90 - 45 + a * 180 / Math.PI + 540) % 360, Outside = true });
                }
            return spots;
        }

        // It rains on them where they stand about under awnings (each sees it a moment after another).
        bool InTheWet(Body b, double t)
        {
            var place = _world.Town.Place(b.State.Place);
            return place != null && place.Shelter && !place.Inside && place.Building.Length == 0 && _world.HasWeather && b.State.Doing != "work"
                && _world.WeatherAt(t - Hash(b.Id, 5) % 60) is LifeWeather w && w.Wet && !w.Snow;
        }

        /// <summary>Their spot at a place in the open: the one they have, while they are at the same thing; else the best that is free.</summary>
        Goal About(Body b, LifePlace place, double t)
        {
            var s = b.State;
            if (!Stand_.Contains(s.Doing))
                return null;
            var spots = Open(place);
            if (spots.Count == 0)
                return null;
            if (InTheWet(b, t))
            {
                var under = Covers(place);
                var at = b.At(t);
                var dry = b.Has != null && b.Has.Kind == Cover && under.Contains(b.Has) ? b.Has
                    : under.Where(f => Free(f, b.Id) && !_world.ParkedOver(f.At)).OrderBy(f => Far(f.At, at) + Hash(b.Id + f.Key) % 100 * .02).FirstOrDefault();
                if (dry != null)
                    return new Goal { Stand = dry.At, Has = dry, Pose = "stand", Face = dry.Face };
            }
            bool stall = s.Doing == "eat" || s.Doing == "drink" || s.Doing == "shop";
            Goal At_(Fitting f) => new Goal { Stand = f.At, Has = f, Pose = s.Doing == "work" ? "work" : "stand", Face = f.Face };
            if (b.Has != null && b.Has.Outside && spots.Contains(b.Has) && s.Doing != "walk" && (b.Has.Kind == Stall) == stall && !_world.ParkedOver(b.Has.At))
                return At_(b.Has);
            // Seats out there first, for some.
            if (stall && s.Doing != "shop" || s.Doing == "rest")
                if (Hash(b.Id, 77) % 3 == 0 && _built.In.TryGetValue("", out var loose))
                {
                    var seat = loose.Where(f => f.Kind == "seat" && Far(f.At, place.At) < OpenWide && Free(f, b.Id) && Stand(f) != null).OrderBy(f => Far(f.At, place.At) + Hash(b.Id + f.Key) % 80 * .1).FirstOrDefault();
                    if (seat != null)
                        return At(seat, "sit");
                }
            // Who stands where now, for going to stand with one's own.
            var friends = _bodies.Values.Where(o => o != b && o.Has != null && o.Has.Outside && o.State.Place == place.Id && s.Bonds.TryGetValue(o.Id, out var bond) && bond.Close > .3).Select(o => o.Has.At).ToList();
            Fitting best = null;
            double least = double.PositiveInfinity;
            uint shift = s.Doing == "walk" ? (uint)(t / 1200) : 0;
            foreach (var f in spots)
            {
                if (!Free(f, b.Id) || (f.Kind == Stall) != stall)
                    continue;
                double c = (stall ? .15 : 1) * Far(f.At, place.At) + Hash(b.Id + f.Key, shift) % 100 * (stall ? .12 : .045) - (friends.Any(p => Far(p, f.At) < 1.4) ? 3 : 0);
                if (c < least && !_world.ParkedOver(f.At))
                {
                    least = c;
                    best = f;
                }
            }
            // (More of them than there is room before the stalls: they eat standing about.)
            if (best == null && stall)
                best = spots.Where(f => f.Kind == Knot && Free(f, b.Id) && !_world.ParkedOver(f.At)).OrderBy(f => Far(f.At, place.At) + Hash(b.Id + f.Key) % 100 * .045).FirstOrDefault();
            return best == null ? null : At_(best);
        }
    }
}
