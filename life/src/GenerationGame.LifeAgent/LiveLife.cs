using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AgentFramework.Core;
using GenerationGame.Lua;
using GenerationGame.WorldLife;
using Newtonsoft.Json.Linq;

namespace GenerationGame.LifeAgent
{
    /// <summary>What an execute did.</summary>
    public sealed class LifeStep
    {
        public bool Ok;
        public string Error;
        public JObject Receipt = new JObject();
    }

    /// <summary>
    /// The town being written (Docs/LivingWorld_Plan_20261128.md 4, 8): the project folder's life.lua is the town (one file), run with
    /// the game's own life code (WorldLife's LifeCode) and, after it, the player's placed.lua from the scene's life folder, as the game
    /// runs them. An execute runs that and then the agent's piece of code in the same sandbox, with the scene and the town to ask
    /// (scene.things, scene.read, scene.ground, town.people, ...); nothing an execute adds is kept: the town is what life.lua makes.
    /// life.save() in an execute keeps life.lua as it is now in the scene's life folder, where the game reads it; the host is told
    /// (Saved), shows the people again and has the character agent make those whose look is still to be made (LifeMaking). One call at
    /// a time.
    /// </summary>
    public sealed class LiveLife : IDisposable
    {
        public const string CodeFile = LifeCode.FileName;
        /// <summary>The game's seed and the hour its ledger's day begins (as WorldPeople lives the town).</summary>
        public const ulong Seed = 1;
        public const double DayBegins = 4;
        /// <summary>Game seconds per real second in the game (walking takes this many times as long on the ledger).</summary>
        public const double Pace = 6;
        public const double ExecuteSeconds = 30;
        public const int MostThings = 300, MostLogCharacters = 60000;

        readonly DiskProjectFiles _project;
        readonly string _lifeFolder;
        readonly ILifeScene _scene;
        readonly ILifeFrame _frame;
        readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);

        public LiveLife(DiskProjectFiles project, string lifeFolder, ILifeScene scene)
        {
            _project = project ?? throw new ArgumentNullException(nameof(project));
            _lifeFolder = lifeFolder ?? throw new ArgumentNullException(nameof(lifeFolder));
            _scene = scene;
            _frame = scene as ILifeFrame;
        }

        public void Dispose() => _gate.Dispose();

        /// <summary>How many times the town was saved since it opened.</summary>
        public int Saves { get; private set; }

        /// <summary>The scene's life folder (where the game reads the town).</summary>
        public string LifeFolder => _lifeFolder;

        /// <summary>
        /// After a save, on the worker that saved, with the town as life.lua makes it: the host shows the people again and makes those
        /// still to be made. A listener must not throw.
        /// </summary>
        public event Action<LifeTown> Saved;

        /// <summary>What the host is making now (who, who waits, what failed), for character_info; null: nothing to tell.</summary>
        public Func<JObject> Making;

        /// <summary>
        /// Opens the town: a project with no life.lua yet starts from the one the scene has (a town written before, by hand or by this
        /// agent), so a request changes what is there.
        /// </summary>
        public void Start()
        {
            string there = Path.Combine(_lifeFolder, CodeFile);
            if (_project.ReadText(CodeFile) == null && File.Exists(there))
                _project.WriteText(CodeFile, File.ReadAllText(there, Encoding.UTF8), out _);
        }

        string Placed()
        {
            string file = Path.Combine(_lifeFolder, LifeCode.PlacedName);
            return File.Exists(file) ? File.ReadAllText(file, Encoding.UTF8) : null;
        }

        /// <summary>The town as the game has it: life.lua, then placed.lua; null and why when they do not make one.</summary>
        LifeTown Town(out string error)
        {
            string code = _project.ReadText(CodeFile);
            if (code == null)
            {
                error = $"there is no {CodeFile} yet";
                return null;
            }
            var files = new List<(string, string)> { (CodeFile, code) };
            string placed = Placed();
            if (placed != null)
                files.Add((LifeCode.PlacedName, placed));
            var town = LifeCode.Evaluate(files, out error);
            if (town == null && placed != null)
            {
                // The player's placed code may name someone life.lua no longer has: the town without it.
                string withPlaced = error;
                town = LifeCode.Evaluate(code, out error);
                if (town != null)
                    error = "placed.lua (the player's, not yours) does not run with this life.lua, so the player's placed people are left out: " + withPlaced;
            }
            // The days it tries go by the world's own rules.
            if (town != null)
                town.Rules = LifeRules.Of(_lifeFolder);
            return town;
        }

        // ---- execute ----------------------------------------------------------------------------------------------------------

        const string Prelude = @"
local function T(s) return load('return ' .. s)() end
scene = {}
function scene.things(pattern) return T(__scene_things(pattern)) end
function scene.files() return T(__scene_files()) end
function scene.read(path) return __scene_read(path) end
function scene.ground(x, y, z)
  local r = __scene_ground(x, y, z)
  if r == nil then return nil end
  local h, what = r:match('^([^|]*)|(.*)$')
  return tonumber(h), what
end
town = {}
function town.people() return T(__town_people()) end
function town.places() return T(__town_places()) end
function town.spots() return T(__town_spots()) end
function town.kinds() return T(__town_kinds()) end
function life.save() __life_save() end
";

        public async Task<LifeStep> ExecuteAsync(string code, CancellationToken cancellation)
        {
            await _gate.WaitAsync(cancellation).ConfigureAwait(false);
            try
            {
                return await Task.Run(() => Execute(code, cancellation), cancellation).ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }
        }

        LifeStep Execute(string code, CancellationToken cancellation)
        {
            var step = new LifeStep();
            var receipt = step.Receipt;
            bool save = false;
            using (var run = new LifeCodeRun(64L * 1024 * 1024))
            {
                Install(run, () => save = true, cancellation);
                string file = _project.ReadText(CodeFile);
                bool fileRan = false;
                if (file == null)
                    receipt["life_lua"] = "there is no life.lua yet: the town is empty";
                else
                {
                    var ran = run.Run(file, CodeFile);
                    fileRan = ran.Ok;
                    receipt["life_lua"] = ran.Ok ? "ran" : "failed: " + ran.Error;
                    if (ran.Output.Length > 0)
                        receipt["life_lua_printed"] = ran.Output;
                    string placed = Placed();
                    if (ran.Ok && placed != null)
                    {
                        var placedRan = run.Run(placed, LifeCode.PlacedName);
                        if (!placedRan.Ok)
                            receipt["placed_lua"] = "the player's placed.lua failed after it: " + placedRan.Error;
                    }
                }
                var mine = run.Run(code ?? "", "execute", ExecuteSeconds);
                receipt["printed"] = mine.Output;
                if (mine.Value.Length > 0)
                    receipt["returned"] = mine.Value;
                receipt["town"] = Counts(run.Town);
                if (!mine.Ok)
                {
                    step.Ok = false;
                    step.Error = mine.Error + (save ? " (life.save() was called before the error: nothing was saved)" : "");
                    return step;
                }
                string problem = run.Check();
                if (problem.Length > 0)
                    receipt["problem"] = problem;
                step.Ok = true;
                if (save)
                {
                    if (!fileRan)
                        receipt["saved"] = "not saved: life.lua " + (file == null ? "does not exist" : "fails") + " (fix it, then save)";
                    else
                        receipt["saved"] = Save(file);
                }
            }
            return step;
        }

        // Beside it and down on the disk, and only then in its place: written straight over the old one, both are gone when the computer fails within the next seconds, and without its life.lua a town is not there.
        // (Where that cannot be done for two seconds, as something reads it all the time, it is written over it after all.)
        static void Put(string file, string text)
        {
            var bytes = new UTF8Encoding(false).GetBytes(text);
            string part = file + ".part";
            using (var to = File.Create(part))
            {
                to.Write(bytes, 0, bytes.Length);
                to.Flush(true);
            }
            for (int tries = 0; ; ++tries, Thread.Sleep(100))
                try
                {
                    if (File.Exists(file))
                        File.Replace(part, file, null);
                    else
                        File.Move(part, file);
                    return;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    if (tries < 20)
                        continue;
                    File.WriteAllBytes(file, bytes);
                    File.Delete(part);
                    return;
                }
        }

        /// <summary>Keeps life.lua in the scene's life folder when it makes a town by itself; what was kept and who is still to be made.</summary>
        JToken Save(string file)
        {
            var town = LifeCode.Evaluate(file, out string error);
            if (town == null)
                return "not saved: " + error;
            // The player's placed code runs after it in the game: whether it still fits (else the game leaves it out).
            string placed = Placed(), placedProblem = null;
            if (placed != null && LifeCode.Evaluate(new[] { (CodeFile, file), (LifeCode.PlacedName, placed) }, out string withPlaced) == null)
                placedProblem = "the player's placed.lua does not run after this life.lua, so the game leaves the people the player placed (and those they asked to leave) out: " +
                                withPlaced + " (keep the ids of people the player met; do not take the id of a placed person)";
            Directory.CreateDirectory(_lifeFolder);
            Put(Path.Combine(_lifeFolder, CodeFile), file);
            Saves++;
            var jobs = LifeMaking.Jobs(town, _lifeFolder);
            try
            {
                Saved?.Invoke(town);
            }
            catch (Exception)
            {
                // Showing the town is not part of saving it.
            }
            var saved = new JObject
            {
                ["save"] = Saves, ["people"] = town.People.Count,
                ["to_make"] = new JArray(jobs.Select(j => j.Kind ? $"{j.Id} (a kind, {j.Count} of them{(j.Again ? ", new words" : "")})" : j.Id + (j.Again ? " (new words)" : ""))),
                ["note"] = jobs.Count == 0 ? "everyone's look is made" : "the game has the character agent make these, one at a time (minutes each); they appear when made",
            };
            if (placedProblem != null)
                saved["placed_problem"] = placedProblem;
            return saved;
        }

        static JObject Counts(LifeTown town) => new JObject
        {
            ["people"] = town.People.Count, ["kinds"] = town.Kinds.Count, ["places"] = town.Places.Count, ["spots"] = town.Spots.Count,
            ["bonds"] = town.Bonds.Count / 2, ["debts"] = town.Debts.Count, ["knows"] = town.Knows.Count, ["plans"] = town.Plans.Count,
        };

        void Install(LifeCodeRun run, Action save, CancellationToken cancellation)
        {
            var town = run.Town;
            run.Register("__life_save", a =>
            {
                save();
                return null;
            });
            run.Register("__scene_things", a =>
            {
                if (_scene == null)
                    return "{}";
                string pattern = a.Length > 0 ? a[0] as string ?? "*" : "*";
                var match = new Regex("^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase);
                var found = _scene.Things().Where(t => match.IsMatch(t.Name)).ToList();
                var list = new JArray(found.Take(MostThings).Select(t => (JToken)new JObject
                {
                    ["name"] = t.Name, ["min"] = Vector(t.Min), ["max"] = Vector(t.Max),
                    ["centre"] = Vector(new[] { (t.Min[0] + t.Max[0]) / 2, (t.Min[1] + t.Max[1]) / 2, (t.Min[2] + t.Max[2]) / 2 }),
                    ["size"] = Vector(new[] { t.Max[0] - t.Min[0], t.Max[1] - t.Min[1], t.Max[2] - t.Min[2] }),
                }));
                if (found.Count > MostThings)
                    throw new LuaSandbox.HostError($"scene.things(\"{pattern}\") names {found.Count} things; narrow the pattern (at most {MostThings})");
                return Lua(list);
            });
            run.Register("__scene_files", a => Lua(new JArray((_scene?.CodeFiles() ?? new string[0]).Select(f => (JToken)f))));
            run.Register("__scene_read", a => _scene?.ReadCode(a.Length > 0 ? a[0] as string ?? "" : ""));
            run.Register("__scene_ground", a =>
            {
                if (_scene == null)
                    return null;
                double x = Number(a, 0, "scene.ground: x"), y = Number(a, 1, "scene.ground: y");
                double z = a.Length > 2 && a[2] != null ? Number(a, 2, "scene.ground: z") : 1000;
                if (_frame != null)
                {
                    var heard = _frame.Hear(x, y, z);
                    (x, y, z) = (heard[0], heard[1], heard[2]);
                }
                var ground = _scene.GroundAsync(x, y, z, cancellation).GetAwaiter().GetResult();
                return ground == null ? null : Math.Round(ground.Height, 3).ToString(CultureInfo.InvariantCulture) + "|" + ground.Thing;
            });
            run.Register("__town_people", a => Lua(new JArray(town.People.Select(p => (JToken)PersonJson(p, false)))));
            run.Register("__town_places", a => Lua(new JArray(town.Places.Select(p => (JToken)PlaceJson(p, town)))));
            run.Register("__town_spots", a => Lua(new JArray(town.Spots.Select(s => (JToken)new JObject
            {
                ["id"] = s.Id, ["place"] = s.Place, ["at"] = Point(s.At), [_frame == null ? "face" : "turn"] = _frame?.TellFace(s.Face) ?? s.Face, ["kind"] = s.Kind,
            }))));
            run.Register("__town_kinds", a => Lua(new JArray(town.Kinds.Select(k => (JToken)new JObject
            {
                ["id"] = k.Id, ["name"] = k.Name, ["who"] = k.Who, ["count"] = town.People.Count(p => p.Kind == k.Id),
            }))));
            var prelude = run.Run(Prelude, "life.agent");
            if (!prelude.Ok)
                throw new InvalidOperationException("life agent prelude: " + prelude.Error);
        }

        static double Number(object[] a, int i, string what)
        {
            switch (i < a.Length ? a[i] : null)
            {
                case double d when !double.IsNaN(d) && !double.IsInfinity(d): return d;
                case long l: return l;
                default: throw new LuaSandbox.HostError(what + " must be a number");
            }
        }

        JObject PersonJson(LifePerson p, bool made)
        {
            var o = new JObject { ["id"] = p.Id, ["name"] = p.Name };
            if (p.Home.Length > 0) o["home"] = p.Home;
            if (p.Work.Length > 0) o["work"] = p.Work;
            if (p.Kind.Length > 0)
            {
                o["kind"] = p.Kind;
                o["variant"] = p.Variant;
            }
            if (p.Who.Length > 0) o["who"] = p.Who;
            if (p.HasAt) o["at"] = Point(p.At);
            if (p.Placed) o["placed"] = true;
            if (p.Habit.Count > 0) o["habit"] = p.Habit.Count + " steps";
            if (made) o["made"] = LifeMaking.Made(p, _lifeFolder);
            return o;
        }

        JObject PlaceJson(LifePlace p, LifeTown town)
        {
            var o = new JObject { ["id"] = p.Id, ["name"] = p.Name, ["kind"] = p.Kind, ["at"] = Point(p.At) };
            if (p.Inside) o["inside"] = true;
            if (p.Building.Length > 0) o["building"] = p.Building;
            if (p.Shelter) o["shelter"] = true;
            if (p.Open != null) o["open"] = new JArray(p.Open[0], p.Open[1]);
            if (p.Keeper.Length > 0) o["keeper"] = p.Keeper;
            int spots = town.Spots.Count(s => s.Place == p.Id);
            if (spots > 0) o["spots"] = spots;
            return o;
        }

        JArray Point(double[] at) => Vector(_frame?.Tell(at) ?? at);

        static JArray Vector(double[] v) => new JArray(v.Select(x => Math.Round(x, 2)));

        static string Lua(JToken token) => LifeHands.ToLua(token);

        // ---- life_info --------------------------------------------------------------------------------------------------------

        public async Task<JObject> InfoAsync(CancellationToken cancellation)
        {
            await _gate.WaitAsync(cancellation).ConfigureAwait(false);
            try
            {
                var town = Town(out string error);
                var o = new JObject();
                string file = _project.ReadText(CodeFile), kept = Path.Combine(_lifeFolder, CodeFile);
                o["saved"] = !File.Exists(kept) ? "never" : File.ReadAllText(kept, Encoding.UTF8) == file ? "life.lua is saved as it is" : "life.lua has changed since it was saved";
                if (error.Length > 0)
                    o["problem"] = error;
                if (town != null)
                {
                    o["people"] = new JArray(town.People.Select(p => (JToken)PersonJson(p, true)));
                    o["kinds"] = new JArray(town.Kinds.Select(k => (JToken)new JObject
                    {
                        ["id"] = k.Id, ["name"] = k.Name, ["who"] = k.Who, ["count"] = town.People.Count(p => p.Kind == k.Id),
                        ["made"] = File.Exists(Path.Combine(_lifeFolder, k.Code, LifeMaking.CodeFile)),
                    }));
                    o["places"] = new JArray(town.Places.Select(p => (JToken)PlaceJson(p, town)));
                    if (town.Climate is LifeClimate c)
                        o["weather"] = $"clear {c.Clear:0.##}, cloudy {c.Cloudy:0.##}, rain {c.Rain:0.##}, storm {c.Storm:0.##}, lasts {c.Lasts:0.#} h"
                            + string.Concat(c.Spells.Select(w => $"; day {w.Day + 1} {w.From:0.##}–{w.To:0.##} {w.Sky.ToString().ToLowerInvariant()}"));
                    o["sown"] = new JObject
                    {
                        ["bonds"] = new JArray(town.Bonds.Where((b, i) => i % 2 == 0).Select(b => $"{b.From}–{b.To} {b.Close:0.##} {b.Why}")),
                        ["debts"] = new JArray(town.Debts.Select(d => $"{d.Debtor} owes {d.Creditor} {d.Amount:0} ({d.Why})")),
                        ["knows"] = new JArray(town.Knows.Select(k => $"{k.Who} says of {k.About}{(k.Bad ? " (bad)" : "")}: {k.Text}")),
                        ["plans"] = new JArray(town.Plans.Select(p => $"{p.Who} means to {p.Kind} {p.Target}{(p.Other.Length > 0 ? " with " + p.Other : "")}: {p.Why}")),
                    };
                    if (town.Left.Count > 0)
                        o["left"] = new JArray(town.Left);
                }
                var making = Making?.Invoke();
                if (making != null)
                    o["making"] = making;
                return o;
            }
            finally
            {
                _gate.Release();
            }
        }

        // ---- look -------------------------------------------------------------------------------------------------------------

        /// <summary>
        /// Looks at the town: map (the ground from above with the places, spots and, at a time, the people on it; an image) or log (the
        /// town's days as the game lives them, from the morning of the first; text).
        /// </summary>
        public async Task<(bool Ok, string Error, JObject Result, IReadOnlyList<LifeImage> Images)> LookAsync(JObject args, CancellationToken cancellation)
        {
            var map = args?["map"] as JObject;
            var log = args?["log"] as JObject;
            if (map == null && log == null)
                return (false, "look takes map {centre, size, day, time} or log {days, from}", null, null);
            LifeTown town;
            string error;
            await _gate.WaitAsync(cancellation).ConfigureAwait(false);
            try
            {
                town = Town(out error);
            }
            finally
            {
                _gate.Release();
            }
            // The map shows the scene before there is a town to put on it.
            if (town == null && log == null && _project.ReadText(CodeFile) == null)
            {
                town = new LifeTown();
                error = "there is no life.lua yet: the map shows the scene alone";
            }
            if (town == null)
                return (false, error, null, null);
            var result = new JObject();
            if (error.Length > 0)
                result["problem"] = error;
            var images = new List<LifeImage>();
            if (log != null)
            {
                int days = Math.Max(1, Math.Min(14, (int?)log["days"] ?? 3)), from = Math.Max(1, Math.Min(14, (int?)log["from"] ?? 1));
                var world = await Task.Run(() =>
                {
                    var w = new LifeWorld(town, Seed, DayBegins * LifeWorld.Hour, _scene?.Routes, Pace);
                    w.Advance((from - 1 + days) * LifeWorld.Day);
                    return w;
                }, cancellation).ConfigureAwait(false);
                string text = LifeLog.Write(world, from - 1, days) + "\nThreads over these days:\n" + LifeLog.Threads(world);
                if (text.Length > MostLogCharacters)
                    text = text.Substring(0, MostLogCharacters) + "\n… (cut: ask for fewer days)";
                result["log"] = text;
            }
            if (map != null)
            {
                if (_scene == null)
                    return (false, "this host draws no map", null, null);
                LifeWorld then = null;
                if (map["time"] != null)
                {
                    int day = Math.Max(1, Math.Min(14, (int?)map["day"] ?? 1));
                    double hour = Hour((string)map["time"]);
                    double at = (day - 1) * LifeWorld.Day + Math.Max(DayBegins, hour == 0 ? 24 : hour) * LifeWorld.Hour;
                    then = await Task.Run(() =>
                    {
                        var w = new LifeWorld(town, Seed, DayBegins * LifeWorld.Hour, _scene.Routes, Pace);
                        w.Advance(at);
                        return w;
                    }, cancellation).ConfigureAwait(false);
                }
                if (_frame != null && map["centre"] is JArray said && said.Count >= 2)
                {
                    var heard = _frame.Hear((double)said[0], (double)said[1], 0);
                    map = (JObject)map.DeepClone();
                    map["centre"] = new JArray(heard[0], heard[1]);
                }
                var request = MapOf(town, then, map, (int?)args["max_size"] ?? 1024, out var legend);
                var image = await _scene.MapAsync(request, cancellation).ConfigureAwait(false);
                images.Add(image);
                var shown = MapResult(request, image, legend);
                if (_frame != null)
                {
                    var centre = _frame.Tell(new[] { request.Centre[0], request.Centre[1], 0 });
                    shown["centre"] = new JArray(Math.Round(centre[0], 1), Math.Round(centre[1], 1));
                    shown["axes"] = _frame.Axes;
                }
                result["map"] = shown;
            }
            return (true, null, result, images);
        }

        /// <summary>
        /// What a look from above asks for (map: {centre, size} in metres; the middle and the whole of the places where left out): the town's
        /// places and spots, and with a world its people where they are at its moment; and the legend, whose each number is.
        /// </summary>
        public static LifeMapRequest MapOf(LifeTown town, LifeWorld world, JObject map, int maxSize, out JObject legend)
        {
            var request = new LifeMapRequest { MaxSize = Math.Max(256, Math.Min(1600, maxSize)) };
            var points = town.Places.Where(p => !p.Gone).Select(p => p.At).ToList();
            if (map["centre"] is JArray c && c.Count >= 2)
                request.Centre = new[] { (double)c[0], (double)c[1] };
            else if (points.Count > 0)
                request.Centre = new[] { (points.Min(p => p[0]) + points.Max(p => p[0])) / 2, (points.Min(p => p[1]) + points.Max(p => p[1])) / 2 };
            request.Size = (double?)map["size"] ?? (points.Count > 0 ? Math.Min(600, 20 + Math.Max(points.Max(p => p[0]) - points.Min(p => p[0]), points.Max(p => p[1]) - points.Min(p => p[1]))) : 120);
            request.Size = Math.Max(10, Math.Min(1000, request.Size));
            bool Within(double[] at) => Math.Abs(at[0] - request.Centre[0]) <= request.Size / 2 && Math.Abs(at[1] - request.Centre[1]) <= request.Size / 2;
            var placeNames = new JObject();
            for (int i = 0; i < town.Places.Count; ++i)
                if (!town.Places[i].Gone && Within(town.Places[i].At))
                {
                    request.Marks.Add(new LifeMark { Kind = LifeMark.Kinds.Place, At = town.Places[i].At, Number = i + 1 });
                    placeNames[(i + 1).ToString(CultureInfo.InvariantCulture)] = town.Places[i].Id;
                }
            foreach (var s in town.Spots.Where(s => Within(s.At)))
                request.Marks.Add(new LifeMark { Kind = LifeMark.Kinds.Spot, At = s.At });
            legend = new JObject
            {
                ["places"] = placeNames,
                ["marks"] = "places are large numbered rings, spots small white dots" + (world != null ? ", people coloured dots with their numbers" : ""),
            };
            if (world == null)
                return request;
            var people = new JObject();
            int n = 0;
            foreach (var state in world.People)
            {
                ++n;
                var where = state.Where(world.Now);
                string doing = state.Walking ? "walking to " + state.Place : (state.Inside ? "inside " : "at ") + state.Place + (state.Doing.Length > 0 ? ", " + state.Doing : "");
                if (!Within(where))
                    continue;
                request.Marks.Add(new LifeMark { Kind = LifeMark.Kinds.Person, At = where, Number = n });
                people[n.ToString(CultureInfo.InvariantCulture)] = $"{state.Person.Id}: {doing}";
            }
            legend["people"] = people;
            legend["time"] = $"day {LifeWorld.DayOf(world.Now) + 1} {LifeLog.Clock(world.Now)}";
            return request;
        }

        /// <summary>The map as its result says it.</summary>
        public static JObject MapResult(LifeMapRequest request, LifeImage image, JObject legend)
        {
            var map = new JObject
            {
                ["centre"] = new JArray(Math.Round(request.Centre[0], 1), Math.Round(request.Centre[1], 1)), ["size"] = Math.Round(request.Size, 1),
                ["width"] = image.Width, ["height"] = image.Height, ["legend"] = legend,
                ["axes"] = "+x right (east), +y up (north), the scene's metres",
            };
            if (!string.IsNullOrEmpty(image.Note))
                map["note"] = image.Note;
            return map;
        }

        static double Hour(string text)
        {
            var m = Regex.Match(text ?? "", @"^(\d{1,2}):(\d{2})$");
            if (!m.Success)
                return 12;
            return Math.Max(0, Math.Min(24, int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) + int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) / 60.0));
        }
    }
}
