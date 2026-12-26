using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using GenerationGame.Text;
using GenerationGame.WorldLife;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CharWorld.Life
{
    /// <summary>
    /// The world of the residents beside a built world: life.exe &lt;world folder&gt;. One JSON object a line: what it is told on its
    /// input (Session.Told), what it tells on its output (Session). What it has to say of itself goes to its error output.
    ///   life.exe &lt;folder&gt; --words        what the town's code may say of this world (at, turned, built, thing), then ends
    ///   life.exe &lt;folder&gt; --ways         looks for a way between everything somebody may go to, then ends
    ///   life.exe &lt;folder&gt; --at h         tells how the town is h hours after the first midnight (on from where it was left, if that is before), then ends; nothing is kept
    ///            --burn building --since h   with a fire set in a building h hours after that midnight
    ///   life.exe &lt;folder&gt; --agent [--budget USD]   the agent that writes who lives here (Agent.cs)
    ///   life.exe &lt;folder&gt; --god [--budget USD]     the one the player talks to about a world that stands (God.cs)
    ///   life.exe &lt;folder&gt; --days n       lives n days by themselves from where the town is, telling what happened; nothing is kept
    ///   life.exe &lt;folder&gt; --years n      goes through n years on a copy and says how long each day took; nothing is kept
    ///   life.exe &lt;folder&gt; --realm id,x,z   a town of a land of several, its middle at x, z there (Realm); so with --at too
    ///            --now t             beside others whose clock is at t: what it missed is lived first (Lands.cs)
    ///   life.exe &lt;folder&gt; --pass t       lives on to t by itself, keeps it, tells {"lived": when it is there}, then ends
    ///   life.exe &lt;folder&gt; --parcel n     tells what the player has there, for crossing n ({"parcel": …}), then ends; nothing is kept
    ///   life.exe &lt;folder&gt; --cells        cuts the world into cells (heat, fire, rain, wind) and says what each house became, then ends
    /// </summary>
    static class Program
    {
        static int Main(string[] args)
        {
            Console.OutputEncoding = Console.InputEncoding = new UTF8Encoding(false);
            if (args.Length == 0)
            {
                Console.Error.WriteLine("life.exe <world folder> [--words | --ways | --at h | --days n | --years n | --cells | --agent | --god]");
                return 2;
            }
            string folder = Path.GetFullPath(args[0]), root = Root();
            // (Before anything else: the words of the program are picked as they are first touched.)
            Tongue.OnMissing = words => Console.Error.WriteLine($"no English for: {words}");
            Tongue.Speak(Tongue.Of(folder), Session.Table(root));
            // (All of them now, in the world's language: from here on something may be put in the interface's.)
            foreach (var type in new[] { typeof(LifeWorld), typeof(GenerationGame.WorldMind.MindAsks) }.SelectMany(t => t.Assembly.GetTypes()))
                if (!type.ContainsGenericParameters)
                    System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(type.TypeHandle);
            Tongue.Show(Environment.GetEnvironmentVariable("CHARWORLD_UI") is string shown && shown.Length > 0 ? shown : Tongue.English ? "en" : "zh", Session.Table(root));
            LifeMaking.Modelled = false;
            Models.Root = root;
            string How(string name) => Array.IndexOf(args, name) is int i && i > 0 ? i + 1 < args.Length ? args[i + 1] : "" : null;
            try
            {
                if (How("--god") != null)
                    return God.Run(root, folder, double.Parse(How("--budget") ?? "0", System.Globalization.CultureInfo.InvariantCulture));
                using var ground = new Ground(root, Ground.Of(folder));
                var built = new BuiltWorld(ground);
                LifeCode.World = built.Lua();
                if (How("--words") != null)
                {
                    Console.Out.Write(LifeCode.World);
                    return 0;
                }
                if (How("--ways") != null)
                    return Checks.WaysOf(built);
                if (How("--agent") != null)
                    return Residents.Run(root, folder, built, double.Parse(How("--budget") ?? "0", System.Globalization.CultureInfo.InvariantCulture));
                using var session = new Session(folder, built);
                if (How("--realm") is string realm)
                    session.Realm = Realm.Of(realm);
                if ((How("--pass") ?? How("--now")) is string now)
                    (session.To, session.Passes) = (double.Parse(now, System.Globalization.CultureInfo.InvariantCulture), How("--pass") != null);
                if (session.Passes)
                    return session.Pass();
                if (How("--parcel") is string n)
                    return session.Parcel(long.Parse(n, System.Globalization.CultureInfo.InvariantCulture));
                if (How("--at") is string at)
                    {
                    if (How("--burn") is string burn && How("--since") is string since)
                        session.Burn = (burn, double.Parse(since, System.Globalization.CultureInfo.InvariantCulture) * LifeWorld.Hour);
                    return session.ShowAt(double.Parse(at, System.Globalization.CultureInfo.InvariantCulture) * LifeWorld.Hour);
                }
                if (How("--cells") != null)
                    return Checks.CellsOf(built, session);
                if (How("--days") is string days)
                    return Checks.Days(session, double.Parse(days, System.Globalization.CultureInfo.InvariantCulture));
                if (How("--years") is string years)
                    return Checks.Years(session, double.Parse(years, System.Globalization.CultureInfo.InvariantCulture));
                session.Run(Console.In);
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e);
                Console.Out.WriteLine(new JObject { ["failed"] = e.Message }.ToString(Formatting.None));
                return 1;
            }
        }

        /// <summary>Where the engine is: the folder over this one that has engine/ground.mjs.</summary>
        static string Root()
        {
            string named = Environment.GetEnvironmentVariable("CHARWORLD_ROOT");
            if (!string.IsNullOrEmpty(named))
                return named;
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "engine", "ground.mjs")))
                    return d.FullName;
            throw new FileNotFoundException("engine/ground.mjs is in no folder over " + AppContext.BaseDirectory);
        }
    }

    /// <summary>What is tried without a picture.</summary>
    static class Checks
    {
        public static int WaysOf(BuiltWorld built)
        {
            var points = new List<(string Name, double[] At)>();
            foreach (var w in built.WaysIn)
                points.Add((w.Key + " 门外", w.Value[0].Outside));
            foreach (var f in built.Fittings.Where(f => f.Kind != "seat"))
                points.Add(($"{f.Building} {f.Room} {f.Kind}", f.At));
            Console.WriteLine($"{built.Buildings.Count} buildings, {built.WaysIn.Count} with a way in, {built.Rooms.Count} rooms, {built.Fittings.Count} fittings, {points.Count} points");
            var from = points[0].At;
            var clock = Stopwatch.StartNew();
            var none = new List<string>();
            var slow = new List<double>();
            double most = 0;
            foreach (var p in points)
            {
                double began = clock.Elapsed.TotalMilliseconds;
                var way = built.Ways.Way(from, p.At);
                slow.Add(clock.Elapsed.TotalMilliseconds - began);
                if (way == null)
                {
                    none.Add(p.Name + $" ({p.At[0]:0.0}, {-p.At[1]:0.0}, 高 {p.At[2]:0.0})");
                    continue;
                }
                most = Math.Max(most, Bodies.Off(built, way));
            }
            slow.Sort();
            Console.WriteLine($"from {points[0].Name}: {points.Count - none.Count} reached, {none.Count} not; {clock.Elapsed.TotalSeconds:0.00} s, median {slow[slow.Count / 2]:0.0} ms, most {slow[slow.Count - 1]:0} ms; farthest off the floor {most:0.00} m");
            foreach (string n in none)
                Console.WriteLine("  no way: " + n);
            var random = new Random(1);
            clock.Restart();
            int pairs = 300, missing = 0;
            for (int i = 0; i < pairs; ++i)
                if (built.Ways.Way(points[random.Next(points.Count)].At, points[random.Next(points.Count)].At) == null)
                    ++missing;
            Console.WriteLine($"{pairs} pairs: {missing} with no way, {clock.Elapsed.TotalSeconds:0.00} s");
            return 0;
        }

        public static int CellsOf(BuiltWorld built, Session s)
        {
            var town = s.Read();
            if (town == null)
            {
                Console.WriteLine("no town: " + s.Problem);
                return 1;
            }
            var clock = Stopwatch.StartNew();
            var c = Cells.Of(built, town, s.CellsFolder);
            var g = c.Grid;
            Console.WriteLine($"{g.Nx} x {g.Ny} x {g.Nz} from {g.X0}, {g.Y0}, {g.Z0}: {g.KeptBlocks} blocks of {g.Blocks} kept; {c.Parts.Parts.Count} parts, {c.Parts.Rests.Count} rest on them; cut in {c.Took:0.00} s, had in {clock.Elapsed.TotalSeconds:0.00} s");
            foreach (var (material, n, kg) in c.Parts.ByMaterial(g.Materials))
                Console.WriteLine($"  {material} {n} parts, {kg / 1000:0.0} t");
            foreach (string name in built.Buildings)
            {
                double burns = c.Parts.Parts.Where(p => c.Parts.OwnerOf(p) == name).Sum(p => p.Kilograms);
                string ways = "";
                foreach (var w in built.WaysIn.TryGetValue(name, out var l) ? l : new List<LifeWayIn>())
                {
                    int n = g.CellAt(w.Inside[0], w.Inside[1], w.Inside[2] + 1, out int x, out int y, out int z) ? g.Indoors(x, y, z, 24).Count : -1;
                    ways += $" {n}{(n == 0 ? $"(fill {g.FillOf(x, y, z)} sky {g.SkyOver(x, y, z)})" : "")}";
                }
                double floor = built.RoomsOf(name).Sum(r => 4 * r.HalfW * r.HalfD * r.High);
                Console.WriteLine($"  {name}: {burns / 1000:0.0} t burn; cells indoors from each door:{ways}; its rooms {floor:0} m3");
            }
            return 0;
        }

        /// <summary>Years gone through on a copy, day by day: how long each day took, and who lives there after.</summary>
        public static int Years(Session s, double years)
        {
            s.Quiet = true;
            s.Open();
            if (s.World == null)
            {
                Console.WriteLine("no town: " + s.Problem);
                return 1;
            }
            var bare = s.World.Snapshot().Bare();
            bare.WithoutMinds();
            var clock = Stopwatch.StartNew();
            double last = 0;
            bare.LiveYears(bare.YearsOn(years), _ =>
            {
                Console.WriteLine($"day {LifeWorld.DayOf(bare.Now) + 1}: {clock.Elapsed.TotalSeconds - last:0.00} s, {bare.People.Count()} people, {bare.Creatures.Count()} animals{(bare.Waiting ? $"; waits: {bare.Pending != null} {bare.PendingDeed?.What} {bare.Ideas.Count}" : "")}");
                last = clock.Elapsed.TotalSeconds;
            });
            return 0;
        }

        public static int Days(Session s, double days)
        {
            var clock = Stopwatch.StartNew();
            s.Quiet = true;
            s.Open();
            var world = s.World;
            if (world == null)
            {
                Console.WriteLine("no town: " + s.Problem);
                return 1;
            }
            foreach (string p in s.Problems())
                Console.WriteLine("  ! " + p);
            double from = world.Now, to = from + days * LifeWorld.Day;
            Console.WriteLine($"{world.People.Count()} people, from day {LifeWorld.DayOf(from) + 1} {LifeLog.Clock(from)}; opened in {clock.Elapsed.TotalSeconds:0.00} s");
            clock.Restart();
            int put = 0, legs = 0;
            double off = 0;
            var poses = new Dictionary<string, int>();
            while (world.Now < to)
            {
                world.Advance(Math.Min(to, world.Now + 60));
                s.Bodies.Follow(world, world.Now, null);
                foreach (var b in s.Bodies.All.Where(b => b.Told != b.Version))
                {
                    b.Told = b.Version;
                    ++legs;
                    if (b.Way.Length == 1 && !b.Hidden)
                        ++put;
                    off = Math.Max(off, Bodies.Off(s.Built, b.Way));
                    string k = b.State.Doing + "/" + b.Pose;
                    poses[k] = poses.TryGetValue(k, out int n) ? n + 1 : 1;
                }
            }
            Console.WriteLine($"{days} days in {clock.Elapsed.TotalSeconds:0.00} s; {world.Events.Count} events, {world.Talks.Count} talks; ways asked {s.Built.Ways.Asked}, none {s.Built.Ways.Missing}; legs {legs} ({put} without a way), farthest off the floor {off:0.00} m");
            Console.WriteLine("  " + string.Join(", ", poses.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}")));
            foreach (var site in world.Sites.Where(x => x.Repair.Length == 0))
                Console.WriteLine($"  {world.Name(site.Owner)} on {site.Plot}, begun day {LifeWorld.DayOf(site.Began) + 1}: {(site.Cancelled ? "given up" : site.Finished ? "done, lived in by " + string.Join(", ", world.People.Where(x => x.Person.Home == site.Place).Select(x => world.Name(x.Person.Id))) : LifeWorld.SiteStages[site.Stage] + $" {site.Done:0.0} h")}");
            return 0;
        }
    }
}
