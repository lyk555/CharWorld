using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using GenerationGame.WorldLife;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CharWorld.Life
{
    /// <summary>Something in the built world that is for somebody to use (a mark of engine/parts.mjs): the hall it is in, the kind, where, in the residents' frame.</summary>
    sealed class Fitting
    {
        public string Building = "", Kind = "", Room = "";
        public int Hall;
        /// <summary>The mark's own point, and the way it is turned (a face).</summary>
        public double[] At;
        public double Face, Width = 1;
        public bool Outside;
        public string Key => $"{Kind}|{At[0]:0.0}|{At[1]:0.0}|{At[2]:0.0}";
        /// <summary>Which way somebody using it looks. (A counter, a seat, what a world's own use() names: the way it is turned; a hearth, a shelf: toward it.)</summary>
        public double UserFace => Kind == "hearth" || Kind == "shelf" || Kind == "store" ? (Face + 180) % 360 : Face;
    }

    sealed class Room
    {
        public string Name = "", Building = "";
        public int Hall;
        public double X, Y, Z, C, S, HalfW, HalfD, High;

        public bool Holds(double x, double y, double z, double more = 0)
        {
            double a = x - X, b = z - Z;
            return Math.Abs(a * C - b * S) < HalfW + more && Math.Abs(a * S + b * C) < HalfD + more && y > Y - .6 && y < Y + Math.Max(1.8, High - .4);
        }
    }

    /// <summary>What a built world says of itself to the town that lives in it: its ways in, its furniture, its words for the town's code.</summary>
    sealed partial class BuiltWorld
    {
        public readonly Ground Ground;
        public readonly Ways Ways;
        public readonly List<Fitting> Fittings = new List<Fitting>();
        public readonly List<Room> Rooms = new List<Room>();
        public readonly Dictionary<string, List<LifeWayIn>> WaysIn = new Dictionary<string, List<LifeWayIn>>(StringComparer.Ordinal);
        /// <summary>The names of the buildings, in the order they were put; the box of each hall (world frame), null for an empty one.</summary>
        public readonly List<string> Buildings = new List<string>();
        public readonly List<(string Name, bool Said, double[] At, double[] Box)> Halls = new List<(string, bool, double[], double[])>();
        public readonly Dictionary<string, List<Fitting>> In = new Dictionary<string, List<Fitting>>(StringComparer.Ordinal);
        readonly Dictionary<string, List<Room>> _roomsIn = new Dictionary<string, List<Room>>(StringComparer.Ordinal);
        /// <summary>A height the town's code has not said: the ground there.</summary>
        const double Unsaid = -9999;

        public string Title => (string)Ground.About["title"] ?? "";
        public string About => (string)Ground.About["about"] ?? "";

        public BuiltWorld(Ground ground)
        {
            Ground = ground;
            Ways = new Ways(ground) { Wides = new Ways(ground, 2) { Wides = new Ways(ground, 3, .16) } };
            // A building nobody named goes by its first room's name (a second of that name: 2, 3 ...).
            var first = new Dictionary<int, string>();
            foreach (var r in ground.About["rooms"])
                if (!first.ContainsKey((int)r["g"]) && ((string)r["name"] ?? "").Length > 0)
                    first[(int)r["g"]] = (string)r["name"];
            var names = new HashSet<string>(ground.About["halls"].Where(h => (bool)h["said"]).Select(h => (string)h["name"]), StringComparer.Ordinal);
            // Houses put up by one name are houses each by itself: the second of them is "name 2", the third "name 3" ...
            var roomy = new HashSet<int>(ground.About["rooms"].Select(r => (int)r["g"]));
            var seen = new HashSet<string>(StringComparer.Ordinal);
            int put = 0;
            foreach (var h in ground.About["halls"])
            {
                ++put;
                if ((bool)h["said"] && roomy.Contains(put) && !seen.Add((string)h["name"]))
                {
                    string name = (string)h["name"];
                    for (int k = 2; !names.Add(name); ++k)
                        name = (string)h["name"] + " " + k;
                    h["name"] = name;
                }
                if (!(bool)h["said"] && first.TryGetValue(put, out string called))
                {
                    string name = called;
                    for (int k = 2; !names.Add(name); ++k)
                        name = called + " " + k;
                    h["name"] = name;
                    h["said"] = true;
                }
                Halls.Add(((string)h["name"], (bool)h["said"], new[] { (double)h["x"], (double)h["y"], (double)h["z"] }, (h["box"] as JArray)?.Select(v => (double)v).ToArray()));
                if ((bool)h["said"] && !Buildings.Contains((string)h["name"]))
                    Buildings.Add((string)h["name"]);
            }
            string Named(int g) => g >= 1 && g <= Halls.Count && Halls[g - 1].Said ? Halls[g - 1].Name : "";
            foreach (var r in ground.About["rooms"])
            {
                var room = new Room
                {
                    Name = (string)r["name"], Hall = (int)r["g"], Building = Named((int)r["g"]), X = (double)r["x"], Y = (double)r["y"], Z = (double)r["z"], C = (double)r["C"], S = (double)r["S"],
                    HalfW = (double)r["hw"], HalfD = (double)r["hd"], High = (double)r["h"],
                };
                Rooms.Add(room);
                if (!_roomsIn.TryGetValue(room.Building, out var list))
                    _roomsIn[room.Building] = list = new List<Room>();
                list.Add(room);
            }
            Housed();
            // (The doors first: a building is spoken of by its door, and by an open way into it when it has none.)
            foreach (var m in ground.About["marks"].OrderBy(m => (string)m["kind"] == "way" ? 1 : 0))
            {
                int g = (int)m["g"];
                string kind = (string)m["kind"], building = Named(g);
                if (kind == "door" || kind == "way")
                {
                    // A door between two rooms of one house is no way into it.
                    var o = m["out"];
                    if (building.Length == 0 || Rooms.Any(r => r.Hall == g && r.Holds((double)o[0], (double)o[1], (double)o[2])))
                        continue;
                    var way = new LifeWayIn { Outside = Frame.ToLife(m["out"]), Inside = Frame.ToLife(m["in"]), Width = (double)m["w"] };
                    // An opening nobody hung a door in is a way in when one can walk through it (not one over the water, not a window to the floor).
                    if (kind == "way" && (Ways.OnFloor(way.Outside, .7) == null || Ways.OnFloor(way.Inside, .7) == null))
                        continue;
                    if (!WaysIn.TryGetValue(building, out var ways))
                        WaysIn[building] = ways = new List<LifeWayIn>();
                    ways.Add(way);
                    continue;
                }
                if (kind == "stairs")
                    continue;
                var p = m["p"];
                double x = (double)p[0], y = (double)p[1], z = (double)p[2];
                var inside = Rooms.FirstOrDefault(r => r.Hall == g && r.Holds(x, y, z)) ?? (building.Length == 0 ? Rooms.FirstOrDefault(r => r.Holds(x, y, z)) : null);
                var f = new Fitting
                {
                    Building = building.Length > 0 ? building : inside?.Building ?? "", Hall = g, Kind = kind, Room = inside?.Name ?? "", At = Frame.ToLife(p), Face = Frame.Face((double)m["turn"]), Width = (double?)m["w"] ?? 1, Outside = inside == null,
                };
                Fittings.Add(f);
                if (!In.TryGetValue(f.Building, out var there))
                    In[f.Building] = there = new List<Fitting>();
                there.Add(f);
            }
        }

        public IReadOnlyList<Room> RoomsOf(string building) => _roomsIn.TryGetValue(building, out var l) ? l : (IReadOnlyList<Room>)Array.Empty<Room>();

        public Room RoomAt(double[] life) => Rooms.FirstOrDefault(r => r.Holds(life[0], life[2], -life[1], .12));

        // Which building a point is inside of, for the ways: by squares of eight metres, as it is asked at every step of one; and of the rooms
        // there are now, for it is asked from other threads too, while a house goes up here.
        void Housed()
        {
            var by = new Dictionary<(int, int), List<Room>>();
            foreach (var r in Rooms)
            {
                double w = Math.Abs(r.C) * r.HalfW + Math.Abs(r.S) * r.HalfD + .2, d = Math.Abs(r.S) * r.HalfW + Math.Abs(r.C) * r.HalfD + .2;
                for (int x = Eight(r.X - w); x <= Eight(r.X + w); ++x)
                    for (int z = Eight(r.Z - d); z <= Eight(r.Z + d); ++z)
                    {
                        if (!by.TryGetValue((x, z), out var here))
                            by[(x, z)] = here = new List<Room>();
                        here.Add(r);
                    }
            }
            Ways.House = at => by.TryGetValue((Eight(at[0]), Eight(-at[1])), out var near) ? near.FirstOrDefault(r => r.Holds(at[0], at[2], -at[1], .12))?.Building : null;
        }

        static int Eight(double v) => (int)Math.Floor(v / 8);

        /// <summary>The floor under a point nothing was said of the height of: the lowest one can stand on there (as nav's floorAt from 0).</summary>
        double FloorAt(double x, double z)
        {
            int cx = (int)Math.Floor((x + Ground.Half) * 4), cz = (int)Math.Floor((z + Ground.Half) * 4);
            if (cx < 0 || cz < 0 || cx >= Ground.Tiles * 64 || cz >= Ground.Tiles * 64)
                return 0;
            var s = Ground.At(cx >> 6, cz >> 6);
            int i = (cz & 63) * 64 + (cx & 63);
            float best = Ground.None;
            foreach (var h in s.Height)
                if (h[i] > best && h[i] <= .5f)
                    best = h[i];
            if (best == Ground.None)
                foreach (var h in s.Height)
                    if (h[i] != Ground.None)
                        return h[i];
            return best == Ground.None ? 0 : best;
        }

        double[] Grounded(double[] at)
        {
            if (at != null && at.Length == 3 && at[2] == Unsaid)
                at[2] = FloorAt(at[0], -at[1]);
            return at;
        }

        // ── rails ──

        /// <summary>
        /// The rails of a line (life.line comes, goes) as they lie on what is built, a point every two metres at the most: from where it
        /// stands outwards, each on the floor nearest in height to the one before it (on a bridge, not the river under it), evened over a
        /// few of them, for what runs on them is long.
        /// </summary>
        public void Lay(LifeRunLine line)
        {
            if (line.Laid || !line.Railed)
                return;
            line.Laid = true;
            var stands = line.Stands;
            double from = stands[2] == Unsaid ? FloorAt(stands[0], -stands[1]) : stands[2];
            if (line.Goes != null)
                line.Goes.By = Laid(line.Goes.By, from);
            if (line.Comes != null)
                line.Comes.By = Enumerable.Reverse(Laid(Enumerable.Reverse(line.Comes.By).ToArray(), from)).ToArray();
        }

        double[][] Laid(double[][] by, double high)
        {
            const double Every = 2, Step = 1.5;
            const int Even = 3;
            var way = new List<double[]> { new[] { by[0][0], by[0][1], high } };
            for (int i = 1; i < by.Length; ++i)
            {
                double dx = by[i][0] - by[i - 1][0], dy = by[i][1] - by[i - 1][1];
                int n = (int)Math.Ceiling(Math.Sqrt(dx * dx + dy * dy) / Every);
                for (int k = 1; k <= n; ++k)
                {
                    double x = by[i - 1][0] + dx * k / n, y = by[i - 1][1] + dy * k / n;
                    high = k == n && by[i][2] != Unsaid ? by[i][2] : FloorBy(x, -y, high, Step) ?? high;
                    way.Add(new[] { x, y, high });
                }
            }
            return way.Select((p, i) => new[] { p[0], p[1], i == 0 ? p[2] : way.Skip(Math.Max(0, i - Even)).Take(Math.Min(i, Even) + 1 + Even).Average(q => q[2]) }).ToArray();
        }

        // The floor nearest to a height, within so much of it (null: none).
        double? FloorBy(double x, double z, double high, double within)
        {
            int cx = (int)Math.Floor((x + Ground.Half) * 4), cz = (int)Math.Floor((z + Ground.Half) * 4);
            if (cx < 0 || cz < 0 || cx >= Ground.Tiles * 64 || cz >= Ground.Tiles * 64)
                return null;
            var s = Ground.At(cx >> 6, cz >> 6);
            int i = (cz & 63) * 64 + (cx & 63);
            double? best = null;
            foreach (var h in s.Height)
                if (h[i] != Ground.None && Math.Abs(h[i] - high) < within)
                    (best, within) = (h[i], Math.Abs(h[i] - high));
            return best;
        }

        // ── the furniture, as the residents' world knows it ──

        static readonly Dictionary<string, (string Kind, double L, double W, double H, double Turn)> Pieces = new Dictionary<string, (string, double, double, double, double)>
        {
            ["counter"] = ("counter", 2.2, .6, 1, 0), ["stall"] = ("stall", 2, .9, .9, 0), ["shelf"] = ("shelf", 1.6, .35, 1.9, 0), ["table"] = ("table", 1.4, .8, .76, 0), ["seat"] = ("seat", .5, .4, .45, 0),
            ["bed"] = ("bed", 2, 1.1, .5, 180), ["store"] = ("crate", .7, .7, .7, 0), ["barrel"] = ("barrel", .6, .6, .9, 0), ["chest"] = ("chest", .9, .5, .6, 0), ["larder"] = ("larder", 1, .5, 1.8, 0),
            ["hearth"] = ("hearth", 1.7, .8, 1.2, 0), ["oven"] = ("hearth", 1.6, 1.4, 1.4, 180), ["forge"] = ("hearth", 1.4, 1.2, 1.1, 180), ["well"] = ("well", 1.4, 1.4, .9, 0), ["boat"] = ("mooring", 4, 1.6, .8, 0), ["mooring"] = ("mooring", 1, 1, 1, 0),
        };

        // Where the piece itself stands (its mark may be where one stands to use it).
        static double[] Foot(Fitting f)
        {
            double a = f.Face * Math.PI / 180, off = f.Kind == "counter" ? .75 : f.Kind == "hearth" ? -.95 : f.Kind == "shelf" ? -.6 : f.Kind == "oven" || f.Kind == "forge" ? 1.1 : f.Kind == "stall" ? .8 : 0;
            double up = f.Kind == "bed" ? -.5 : f.Kind == "seat" ? -.45 : f.Kind == "table" ? -.76 : 0;
            return new[] { f.At[0] + Math.Cos(a) * off, f.At[1] + Math.Sin(a) * off, f.At[2] + up };
        }

        public List<LifeFurniture> Furniture() => Fittings.Where(f => f.Building.Length > 0 && Pieces.ContainsKey(f.Kind)).Select(f =>
        {
            var p = Pieces[f.Kind];
            bool wide = f.Kind == "counter" || f.Kind == "shelf" || f.Kind == "bed";
            return new LifeFurniture
            {
                Building = f.Building, Kind = p.Kind, At = Foot(f), Facing = (f.Face + p.Turn) % 360, Size = new[] { wide && f.Kind != "bed" ? f.Width : p.L, f.Kind == "bed" ? f.Width : p.W, p.H },
                Seats = f.Kind == "seat" ? 1 : 0, Outside = f.Outside,
            };
        }).ToList();

        /// <summary>The hearths that may burn, as the heat of the world wants them (LifeWorld.HearthsOf).</summary>
        public List<LifeFurniture> Hearths() => Furniture().Where(f => f.Kind == "hearth").ToList();

        /// <summary>The kind of a place nobody wrote (Register), and what its id begins with.</summary>
        public const string UnwrittenKind = "building", UnwrittenPrefix = "built.";

        /// <summary>
        /// Every building one can go into is a place of the town, whether or not whoever wrote the town's code knew of it (the builder
        /// goes on building after the residents were written): nobody's, and open at all hours. Written since, it is the code's.
        /// </summary>
        void Register(LifeTown town)
        {
            var written = new HashSet<string>(town.Places.Select(p => p.Building), StringComparer.Ordinal);
            foreach (string name in Buildings)
                if (!written.Contains(name) && !name.StartsWith(HousePrefix, StringComparison.Ordinal) && WaysIn.TryGetValue(name, out var ways) && ways.Count > 0)
                    town.Places.Add(new LifePlace
                    {
                        Id = UnwrittenPrefix + name, Name = name, Kind = UnwrittenKind, Building = name, Inside = true, HasAt = false,
                        At = (double[])ways[0].Outside.Clone(), Open = new double[] { 0, 24 },
                    });
        }

        /// <summary>What a town just read from its code is told of the world it stands in.</summary>
        public void Tell(LifeTown town)
        {
            Register(town);
            foreach (var p in town.Places)
            {
                Grounded(p.At);
                Grounded(p.Given);
            }
            foreach (var s in town.Spots)
                Grounded(s.At);
            foreach (var p in town.People)
                Grounded(p.At);
            foreach (var p in town.Plots)
                Grounded(p.At);
            town.HousePrefix = HousePrefix;
            PlotWays(town);
            town.TakeFurniture(Furniture());
            town.TakeWays(WaysIn);
        }

        // ── the world's words for the town's code (LifeCode.World) ──

        static string N(double v) => Math.Round(v, 2).ToString(CultureInfo.InvariantCulture);
        static string Three(double[] p) => "{" + N(p[0]) + "," + N(p[1]) + "," + N(p[2]) + "}";
        static string Q(string s) => JsonConvert.ToString(s.Replace("\n", " "));

        public string Lua()
        {
            var b = new StringBuilder("local B, L = {}, {}\n");
            foreach (string name in Buildings)
            {
                var hall = Halls.First(h => h.Name == name && h.Said);
                double[] at = WaysIn.TryGetValue(name, out var ways) ? ways[0].Outside : Frame.ToLife(hall.At[0], hall.At[1], hall.At[2]);
                b.Append("B[").Append(Q(name)).Append("]={name=").Append(Q(name)).Append(",at=").Append(Three(at)).Append(",door=").Append(ways != null ? "true" : "false").Append(",rooms={").Append(string.Join(",", RoomsOf(name).Select(r => Q(r.Name)))).Append("},has={}}\n");
            }
            foreach (var f in Fittings)
                b.Append("L[#L+1]={").Append(Q(f.Building)).Append(",").Append(Q(f.Kind)).Append(",").Append(Q(f.Room)).Append(",").Append(Three(f.At)).Append(",").Append(N(f.UserFace)).Append("}\n");
            b.Append(@"
local none = B[''] or { name = '', at = {0,0,0}, rooms = {}, has = {} }
for _, f in ipairs(L) do
  local h = (B[f[1]] or none).has
  h[f[2]] = h[f[2]] or {}
  local l = h[f[2]]
  l[#l + 1] = { at = f[4], face = f[5], room = f[3], kind = f[2] }
end
function at(x, z, y)
  if type(x) ~= 'number' or type(z) ~= 'number' then error('at(x, z) takes the two numbers world.js has a place at', 2) end
  return { x, -z, y or -9999 }
end
function turned(t) return (t - 90) % 360 end
function built(name)
  if name == nil then local l = {} for n in pairs(B) do l[#l + 1] = n end table.sort(l) return l end
  local b = B[name]
  if not b then
    local l = {}
    for n in pairs(B) do l[#l + 1] = n end
    table.sort(l)
    error('no building is called ""' .. tostring(name) .. '"" (there are: ' .. table.concat(l, ', ', 1, math.min(#l, 60)) .. (#l > 60 and ', ...' or '') .. ')', 2)
  end
  return b
end
function thing(name, kind, n, room)
  local b = name == nil and none or name == '' and none or B[name]
  if not b then built(name) end
  local l = {}
  for _, t in ipairs(b.has[kind] or {}) do if room == nil or t.room == room then l[#l + 1] = t end end
  local t = l[n or 1]
  if not t then
    local k = {}
    for w, v in pairs(b.has) do k[#k + 1] = w .. ' ' .. #v end
    table.sort(k)
    error('there is no ' .. tostring(kind) .. ' ' .. tostring(n or 1) .. ' in ""' .. tostring(name) .. '""' .. (room and '/' .. room or '') .. ' (it has: ' .. table.concat(k, ', ') .. ')', 2)
  end
  return t
end
");
            return b.ToString();
        }
    }
}
