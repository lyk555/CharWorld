using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using GenerationGame.Lua;
using GenerationGame.WorldCells;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// The world as Lua sees it and acts on it (Docs/GodChat_Plan_20261218.md 4, 6.3): world.now(), world.people{…}, world.person(who),
    /// world.places{…}, world.debts(), world.log(days), and world.happen{…}, over one LifeWorld. What the god's agent does by hand and
    /// what the god's own rules do go through the same functions. People and places are named by id or by name. A host adds its own
    /// (Extra: the scene's things, making someone), and says on which thread the world may be touched (On).
    /// </summary>
    public sealed class LifeHands
    {
        public const double RunSeconds = 20;
        const int MostLog = 24000;

        /// <summary>A function of the hands: its arguments (Lua tables as objects and lists) to its value.</summary>
        public delegate JToken Function(JArray arguments);

        readonly Func<LifeWorld> _world;

        readonly bool _rule;

        /// <param name="rule">For a rule of the god's, inside the world as it goes on (LifeRuleRun): what it makes happen is the rule's, not the god's.</param>
        public LifeHands(Func<LifeWorld> world, bool rule = false)
        {
            _world = world ?? throw new ArgumentNullException(nameof(world));
            _rule = rule;
        }

        /// <summary>Told when the hands did something to the world directly (the host keeps it, its copies begin again); null: nobody.</summary>
        public Action Did;

        /// <summary>The host's own functions (world.&lt;name&gt;), over those here of the same name.</summary>
        public readonly Dictionary<string, Function> Extra = new Dictionary<string, Function>(StringComparer.Ordinal);

        /// <summary>Runs a call where the world may be touched (the game's main thread); null: here.</summary>
        public Func<Func<JToken>, JToken> On;

        /// <summary>Takes the world's rules changed (kept, and the world runs by them from now); null: the laws are only looked at here.</summary>
        public Action<LifeRules> SetRules;

        /// <summary>A line for the host's log (how long a trial took).</summary>
        public Action<string> Say;

        /// <summary>What the scene's builder made of materials of its own (its matters.json); null: nothing.</summary>
        public Func<string> Made;

        /// <summary>A Lua value as JSON: __to_json(v).</summary>
        internal const string JsonOf = @"local function quote(s)
  return '""' .. s:gsub('[%c""\\]', function(c) return string.format('\\u%04x', c:byte()) end) .. '""'
end
local function json(v, deep)
  local t = type(v)
  if t == 'nil' then return 'null' end
  if t == 'boolean' then return tostring(v) end
  if t == 'number' then
    if v ~= v or v == math.huge or v == -math.huge then return 'null' end
    if math.type(v) == 'integer' then return tostring(v) end
    return string.format('%.17g', v)
  end
  if t == 'string' then return quote(v) end
  if t ~= 'table' then error('a ' .. t .. ' cannot be handed to the world', 0) end
  if deep > 12 then error('a table too deep for the world', 0) end
  local parts = {}
  if #v > 0 or next(v) == nil then
    for i = 1, #v do parts[i] = json(v[i], deep + 1) end
    return '[' .. table.concat(parts, ',') .. ']'
  end
  for k, x in pairs(v) do parts[#parts + 1] = quote(tostring(k)) .. ':' .. json(x, deep + 1) end
  return '{' .. table.concat(parts, ',') .. '}'
end
__to_json = function(v) return json(v, 0) end
";

        /// <summary>The Lua before a script: world, whose every function asks the host; print shows what is in a table.</summary>
        const string Prelude = @"
local ask, load, tojson = __world, load, __to_json
__world = nil
__json = __to_json
__to_json = nil
-- A point ({x, y} or {x, y, z}) read by x, y, z as well.
local axes = { x = 1, y = 2, z = 3 }
local point = { __index = function(t, k) local i = axes[k] return i and rawget(t, i) end }
local function dress(v)
  if type(v) ~= 'table' then return v end
  if (#v == 2 or #v == 3) and math.type(v[1]) and math.type(v[2]) and (v[3] == nil or math.type(v[3])) then return setmetatable(v, point) end
  for _, x in pairs(v) do dress(x) end
  return v
end
world = setmetatable({}, { __index = function(_, name)
  return function(...)
    local args, n = { ... }, select('#', ...)
    local parts = {}
    for i = 1, n do parts[i] = tojson(args[i]) end
    local ok, answer = pcall(ask, name, '[' .. table.concat(parts, ',') .. ']')
    if not ok then error('world.' .. tostring(name) .. ': ' .. tostring(answer), 2) end
    return dress(load('return ' .. answer)())
  end
end })
local plain = print
local function show(v, deep)
  if type(v) == 'string' then return deep > 0 and '""' .. v:gsub('\n', '\\n') .. '""' or v end
  if type(v) ~= 'table' then return tostring(v) end
  if deep > 8 then return '{...}' end
  local parts = {}
  for i = 1, #v do parts[i] = show(v[i], deep + 1) end
  local keys = {}
  for k in pairs(v) do if not (math.type(k) == 'integer' and k >= 1 and k <= #v) then keys[#keys + 1] = k end end
  table.sort(keys, function(a, b) return tostring(a) < tostring(b) end)
  for _, k in ipairs(keys) do parts[#parts + 1] = tostring(k) .. '=' .. show(v[k], deep + 1) end
  return '{' .. table.concat(parts, ', ') .. '}'
end
print = function(...)
  local parts = {}
  for i = 1, select('#', ...) do parts[i] = show((select(i, ...)), 0) end
  plain(table.concat(parts, '\t'))
end
";

        /// <summary>Puts the hands on a sandbox.</summary>
        public void Install(LuaSandbox lua)
        {
            lua.Register("__world", a =>
            {
                string name = a.Length > 0 ? a[0] as string ?? "" : "";
                var arguments = JArray.Parse(a.Length > 1 ? a[1] as string ?? "[]" : "[]");
                if (name == "try")
                {
                    // Days lived ahead on a copy take their time, not the script's, and not the world's thread.
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    var tried = Try(arguments.Count > 0 ? arguments[0] as JObject : null);
                    lua.Later(watch.Elapsed);
                    return ToLua(tried);
                }
                try
                {
                    return ToLua(On != null ? On(() => Call(name, arguments)) : Call(name, arguments));
                }
                catch (Exception e) when (!(e is LuaSandbox.HostError))
                {
                    // (The script is told the words alone: where it broke is for the log.)
                    Say?.Invoke($"world.{name} broke: {e}");
                    throw;
                }
            });
            var ran = lua.Run(JsonOf + Prelude, "world", 5);
            if (!ran.Ok)
                throw new InvalidOperationException("the world's hands: " + ran.Error);
        }

        /// <summary>Runs a piece of Lua with the hands; what it printed and returned, or the error (and what was printed before it).</summary>
        public (bool Ok, string Error, JObject Receipt) Run(string code)
        {
            using (var lua = new LuaSandbox(new LuaLimits { MemoryBytes = 64L * 1024 * 1024 }))
            {
                Install(lua);
                // (What the code returns is shown as what it prints is.)
                var ran = lua.Run("local back = (function() " + (code ?? "") + "\nend)()\nif back ~= nil then print(back) end", "world.lua", RunSeconds);
                return (ran.Ok, ran.Error, new JObject { ["printed"] = ran.Output.TrimEnd('\n') });
            }
        }

        /// <summary>What every world has.</summary>
        public static readonly string[] Names = { "now", "people", "person", "places", "debts", "log", "happen", "laws", "law", "matters", "matter", "usual", "drifts", "drift", "rules", "try", "time", "animals", "animal", "species", "wild", "vehicles", "vehicle", "handle", "moved", "knows", "teach", "recipe", "illness", "lives", "nature", "shown", "ground", "machine", "machines" };

        /// <summary>
        /// Lets the world's time go by fast to a moment (world.time{ to }): a game's, whose clock goes on frame by frame. Null: the
        /// world is lived up to it at once (no picture).
        /// </summary>
        public Action<double> Pass;

        /// <summary>Lets years go by at once (world.time{ years }): a game's, which has them gone through beside the picture. Null: the world is lived through them here.</summary>
        public Action<double> PassYears;

        /// <summary>What the player is to agree to first ("" nothing): a game's, whose minds are asked as the years go by.</summary>
        public Func<double, string> YearsAsk;

        /// <summary>The most years at once.</summary>
        public const double MostYears = 50;

        public JToken Call(string name, JArray a)
        {
            if (Extra.TryGetValue(name, out var own))
                return own(a);
            var world = _world() ?? throw new LuaSandbox.HostError("there is no world yet: nothing stands in it");
            var first = a.Count > 0 ? a[0] : null;
            switch (name)
            {
                case "now": return Now(world);
                case "people": return People(world, first as JObject);
                case "person": return Person(world, Text(first));
                case "places": return Places(world, first as JObject);
                case "debts": return Debts(world);
                case "log": return Log(world, first);
                case "happen": return _rule ? Happen(world, first as JObject, world.HappensByRule) : Happen(world, first as JObject);
                case "rules": return RuleBook(world, a);
                case "laws": return Laws(world.Town.Rules, Text(first));
                case "law": return Law(world, first);
                case "matters": return Matters(world);
                case "matter": return Matter(world, first);
                case "usual":
                    return Change(world, rules =>
                    {
                        foreach (var law in LifeRules.Laws)
                            rules.Set(law, law.Usual);
                        rules.Matters.Clear();
                        rules.Drifts.Clear();
                        rules.Species.Clear();
                        rules.Vehicles.Clear();
                        rules.Handles.Clear();
                        rules.Nature = null;
                        rules.Grounds.Clear();
                        rules.Time = new LifeTimeSaid();
                    });
                case "time": return Time(world, first as JObject);
                case "animals": return Animals(world, first as JObject);
                case "animal": return world.BeastJson(world.Creature(AnimalId(world, Text(first))), true);
                case "species": return SpeciesOf(world, first);
                case "knows": return LifeCraftHands.Knows(world, first);
                case "teach":
                case "recipe":
                {
                    var made = name == "teach" ? LifeCraftHands.Teach(world, first as JObject) : LifeCraftHands.Recipe(world, first as JObject);
                    Did?.Invoke();
                    return made;
                }
                case "vehicles": return new JArray(world.Vehicles.Select(v => (JToken)world.VehicleJson(v)));
                case "handle":
                {
                    // world.handle(): the kinds of things one picks up; world.handle('mug'): one; world.handle{ id = 'mug', uses = {...} }: changed.
                    var known = LifeHandleKind.CommonIds.Concat(world.Town.HandlesSaid.Keys).Concat(world.Town.Rules.Handles.Keys).Distinct().ToList();
                    if (first == null || first.Type == JTokenType.Null)
                        return new JArray(known.Select(id => (JToken)world.Town.HandleAs(id).Json()));
                    string Kind(string what) => known.Contains(what) ? what : known.FirstOrDefault(k => world.Town.HandleAs(k).Name == what && what.Length > 0) ?? what;
                    if (!(first is JObject about))
                        return world.Town.HandleAs(Kind(Text(first))).Json();
                    string of = Kind(Text(about["id"]));
                    about["id"] = of;
                    string problem = "";
                    var done = Change(world, rules => problem = rules.SetHandle(of, about));
                    if (problem.Length > 0)
                        throw new LuaSandbox.HostError(problem);
                    var shown = world.Town.HandleAs(of).Json();
                    if (done["notes"] != null)
                        shown["notes"] = done["notes"];
                    return shown;
                }
                case "moved":
                    // world.moved(): what was moved from where the scene's code built it: who holds it, or where it lies, broken or not.
                    return new JArray(world.Moved.Values.Select(m => (JToken)new JObject
                    {
                        ["id"] = m.Id, ["kind"] = m.Kind, ["name"] = world.Town.HandleAs(m.Kind).Name, ["holder"] = m.Holder.Length > 0 ? world.Name(m.Holder) : null,
                        ["at"] = m.Holder.Length > 0 ? null : new JArray(Math.Round(m.X, 2), Math.Round(m.Y, 2), Math.Round(m.Z, 2)), ["place"] = m.Place, ["broken"] = m.Broken,
                    }));
                case "vehicle":
                {
                    if (first == null || first.Type == JTokenType.Null)
                        return new JArray(world.KnownVehicles().Select(id => (JToken)new JObject { ["id"] = id, ["name"] = world.VehicleKind(id)?.Name, ["here"] = world.Vehicles.Count(v => v.Thing.Kind == id) }));
                    string Kind(string what) => world.VehicleKind(what) != null ? what : world.KnownVehicles().FirstOrDefault(k => world.VehicleKind(k)?.Name == what && what.Length > 0);
                    if (!(first is JObject about))
                        return world.VehicleKind(Kind(Text(first)) ?? throw new LuaSandbox.HostError($"no vehicle \"{Text(first)}\"; there are {string.Join(", ", world.KnownVehicles().Select(k => k + " " + world.VehicleKind(k)?.Name))}")).Json();
                    string of = Kind(Text(about["id"])) ?? Text(about["id"]);
                    about["id"] = of;
                    string problem = "";
                    var done = Change(world, rules => problem = rules.SetVehicle(of, about));
                    if (problem.Length > 0)
                        throw new LuaSandbox.HostError(problem);
                    var shown = world.VehicleKind(of).Json();
                    if (done["notes"] != null)
                        shown["notes"] = done["notes"];
                    return shown;
                }
                case "nature":
                case "shown":
                case "ground":
                case "machine":
                case "machines": return LifeNatureHands.Call(world, name, first, change => Change(world, change), () => _world() ?? world, () => Did?.Invoke());
                case "illness":
                {
                    // world.illness(): the illnesses there are, how many have had each; world.illness("plague"): one; world.illness{ id = "plague", spread = .1 }: changed.
                    if (!world.Aging)
                        throw new LuaSandbox.HostError("nobody ages or falls ill here: life.ages in the town's code gives it (hand that to `residents`)");
                    JObject One(string id)
                    {
                        var o = world.Illness(id).Json();
                        var had = world.IllnessCounts().FirstOrDefault(x => x.Id == id);
                        o["had_it"] = had.Had;
                        o["died_of_it"] = had.Died;
                        o["have_it"] = new JArray(world.People.Where(s => world.IllWith(s.Person.Id) == id).Select(s => s.Person.Id));
                        return o;
                    }
                    if (first == null || first.Type == JTokenType.Null)
                        return new JArray(world.Town.KnownIllnesses().Select(id => (JToken)One(id)));
                    if (!(first is JObject about))
                        return world.Illness(Text(first)) == null ? throw new LuaSandbox.HostError($"no illness \"{Text(first)}\"; there are {string.Join(", ", world.Town.KnownIllnesses())}") : One(Text(first));
                    string of = Text(about["id"]), problem = "";
                    var done = Change(world, rules => problem = rules.SetIllness(of, about));
                    if (problem.Length > 0)
                        throw new LuaSandbox.HostError(problem);
                    world = _world() ?? world;
                    return world.Illness(of) == null ? done : One(of);
                }
                case "lives":
                {
                    if (!world.Aging)
                        throw new LuaSandbox.HostError("nobody ages here: life.ages in the town's code gives it (hand that to `residents`)");
                    // world.lives(): this year's chapter; world.lives(2): the second year's; world.lives("households"): who lives with whom.
                    if (first?.Type == JTokenType.String)
                        return LifeAnnals.Households(world);
                    int year = first?.Type == JTokenType.Integer || first?.Type == JTokenType.Float ? (int)first - 1 : world.YearOf(world.Now);
                    return LifeAnnals.Chapter(world, Math.Max(0, Math.Min(year, world.YearOf(world.Now))));
                }
                case "wild":
                {
                    if (!(first is JObject more))
                        return world.WildJson();
                    Fields(more, "id", "much", "at", "within");
                    double[] at = more["at"] is JArray p && p.Count >= 2 ? new[] { (double)p[0], (double)p[1] } : Text(more["at"]).Length > 0 ? world.Town.Place(PlaceId(world, Text(more["at"]))).At : null;
                    string problem = world.WildTimes(Text(more["id"]) == "grass" ? "grass" : SpeciesId(world, Text(more["id"])), Number(more, "much", 1), at, Number(more, "within", 40));
                    if (problem.Length > 0)
                        throw new LuaSandbox.HostError(problem);
                    Did?.Invoke();
                    return world.WildJson();
                }
                case "drifts": return new JArray(world.Town.Rules.Drifts.Select(d =>
                {
                    var o = LifeRules.DriftJson(d);
                    if (world.TownFire?.Drifts.FirstOrDefault(x => x.Said.Id == d.Id)?.Stopped is string why && why.Length > 0)
                        o["stopped"] = why;
                    return (JToken)o;
                }));
                case "drift":
                {
                    var said = first as JObject ?? throw new LuaSandbox.HostError("takes a table: world.drift{ id = \"mist\", from = \"stone\", when = \"night\" }");
                    Fields(said, "id", "name", "colour", "from", "at", "when", "much", "rises", "spreads", "reach", "carried", "hours", "degrees", "rule", "gone");
                    var table = Table(world);
                    foreach (string of in (said["from"] is JArray from ? from : new JArray(said["from"])).Select(Text).Where(t => t.Length > 0))
                        if (table.Of(of) == null)
                            throw new LuaSandbox.HostError($"no material \"{of}\"; there are {string.Join(", ", table.All.Skip(1).Select(m => m.Id))}");
                    string problem = "";
                    var done = Change(world, rules => problem = rules.SetDrift(said));
                    if (problem.Length > 0)
                        throw new LuaSandbox.HostError(problem);
                    // How many cells it comes off, to tell at once when it is nowhere.
                    var mine = world.Town.Rules.Drifts.FirstOrDefault(d => d.Id == Text(said["id"]));
                    if (mine != null && world.Cells != null)
                    {
                        var off = CellDrift.SourcesOf(world.Cells.With(table) ?? world.Cells, mine);
                        done["comes_off_cells"] = off.Count;
                        done["begins"] = "when the clock next moves on: world.at shows none of it before; a trial does";
                        if (off.Count == 0)
                            done["note"] = "it comes off nothing: no such material stands where air touches it, and no point of at is inside the world";
                        else
                        {
                            world.Cells.Middle(off[0].X, off[0].Y, off[0].Z, out double mx, out double my, out double mz);
                            done["one_at"] = new JArray(Math.Round(mx, 1), Math.Round(my, 1), Math.Round(mz, 1));
                        }
                    }
                    return done;
                }
                default:
                    if (LifeWorld.RuleDoings.Contains(name))
                    {
                        // (world.at(x, y, z) as well as world.at{x, y, z}.)
                        var did = world.Do(name, name == "at" && a.Count > 1 ? new JArray { new JArray(a) } : a);
                        if (name != "at")
                            Did?.Invoke();
                        return did;
                    }
                    throw new LuaSandbox.HostError("there is no such function; there are " + string.Join(", ", Names.Concat(LifeWorld.RuleDoings).Concat(Extra.Keys).Distinct().OrderBy(n => n, StringComparer.Ordinal)));
            }
        }

        // ---- looking ----

        /// <summary>A value as words: a string as it is, a person's or a place's table by its id, nothing as "".</summary>
        public static string Text(JToken t) =>
            t == null || t.Type == JTokenType.Null ? "" : t.Type == JTokenType.String ? ((string)t).Trim() : t is JObject o ? Text(o["id"]) : t.ToString();

        static double R(double v, int digits = 1) => Math.Round(v, digits);
        static JArray Point(double[] at) => new JArray(at.Select(x => R(x)));

        public static double Number(JObject o, string key, double otherwise)
        {
            var v = o?[key];
            if (v == null || v.Type == JTokenType.Null)
                return otherwise;
            if (v.Type == JTokenType.Integer || v.Type == JTokenType.Float)
                return (double)v;
            throw new LuaSandbox.HostError(key + " is a number");
        }

        /// <summary>Fails on a field there is none of, naming those there are: a filter misspelt lets everyone through, and a model takes it at its word.</summary>
        public static void Fields(JObject o, params string[] known)
        {
            // ("name" where "named" is meant is understood.)
            if (o?["name"] != null && o["named"] == null && known.Contains("named") && !known.Contains("name"))
            {
                o["named"] = o["name"];
                o.Remove("name");
            }
            string odd = o == null ? "" : string.Join(", ", o.Properties().Select(p => p.Name).Where(n => !known.Contains(n)));
            if (odd.Length > 0)
                throw new LuaSandbox.HostError($"no such field: {odd}; there are {string.Join(", ", known)}");
        }

        public static JObject Now(LifeWorld w)
        {
            int day = LifeWorld.DayOf(w.Now);
            var weather = w.WeatherAt(w.Now);
            var o = new JObject
            {
                ["day"] = day + 1, ["time"] = LifeLog.Clock(w.Now), ["hour"] = R(LifeWorld.HourOf(w.Now), 2), ["weather"] = weather.Words, ["sky"] = weather.Sky.ToString().ToLowerInvariant(),
            };
            if (w.SeasonName(day).Length > 0)
            {
                o["season"] = w.SeasonName(day);
                o["day_of_season"] = w.DayOfSeason(day);
                if (w.Town.Rules.Time.Season >= 0 && w.Town.Rules.Time.SeasonStays)
                    o["season_stays"] = true;
            }
            if (w.Town.Rules.Time.Light)
                o["light"] = LightWords(w.Town.Rules.Time);
            if (!double.IsNaN(w.OutdoorsAt(w.Now)))
                o["degrees"] = R(w.OutdoorsAt(w.Now));
            if (w.HasWeather)
            {
                o["wind"] = R(weather.WindSpeed);
                o["wind_from"] = Math.Round(weather.WindFrom);
            }
            if (w.Town.Calendar is LifeCalendar week)
            {
                o["week_day"] = day % week.Week + 1;
                o["rest_day"] = w.RestDay(day);
            }
            if (w.Festival(day))
                o["festival"] = true;
            o["people"] = w.People.Count();
            if (w.Aging)
            {
                o["year"] = w.YearOf(w.Now) + 1;
                o["days_in_a_year"] = w.DaysInYear;
                o["ages"] = new JObject(LifeAges.StageIds.Select((id, i) => new JProperty(id, w.People.Count(s => s.Stage == i))));
                int ill = w.People.Count(s => w.IllWith(s.Person.Id).Length > 0);
                if (ill > 0)
                    o["ill"] = ill;
            }
            var burning = w.Blazes.Where(b => b.Open).Select(b => (JToken)(b.Place.Length > 0 ? b.Place : b.Building)).ToList();
            if (burning.Count > 0)
                o["on_fire"] = new JArray(burning);
            return o;
        }

        static JObject Short(LifeWorld w, LifeState s)
        {
            var p = s.Person;
            var o = new JObject { ["id"] = p.Id, ["name"] = p.Name, ["place"] = s.Place, ["doing"] = s.Walking ? "walking there" : s.Doing };
            if (p.Home.Length > 0)
                o["home"] = p.Home;
            if (p.Work.Length > 0)
                o["work"] = p.Work;
            if (p.Kind.Length > 0)
                o["kind"] = p.Kind;
            // (Put there by the god, no day of their own: they go nowhere.)
            if (p.Habit.Count == 0)
                o["only_stands"] = true;
            o["money"] = Math.Round(s.Money);
            o["mood"] = R(s.Mood, 2);
            if (w.SickDays(p.Id) > 0)
                o["sick_days"] = R(w.SickDays(p.Id));
            if (s.Stage >= 0)
            {
                o["age"] = Math.Floor(w.AgeOf(p.Id));
                o["stage"] = LifeAges.StageIds[s.Stage];
                if (w.IllWith(p.Id).Length > 0)
                    o["ill_with"] = w.IllWith(p.Id);
            }
            o["at"] = Point(s.Where(w.Now));
            return o;
        }

        /// <summary>The people, those a filter lets through: named, place, home, work, kind, near {x, y} within metres, poorest or richest n, sick.</summary>
        public static JArray People(LifeWorld w, JObject filter)
        {
            Fields(filter, "named", "place", "home", "work", "kind", "near", "within", "poorest", "richest", "sick", "inside", "stage");
            string inside = Text(filter?["inside"]);
            if (inside.Length > 0 && w.Town.Rules.Drifts.All(d => d.Id != inside))
                throw new LuaSandbox.HostError($"nothing called \"{inside}\" drifts here ({string.Join(", ", w.Town.Rules.Drifts.Select(d => d.Id))})");
            IEnumerable<LifeState> found = w.People;
            string named = Text(filter?["named"]), at = Text(filter?["place"]), home = Text(filter?["home"]), work = Text(filter?["work"]), kind = Text(filter?["kind"]);
            if (named.Length > 0)
                found = found.Where(s => s.Person.Name.Contains(named) || s.Person.Id == named);
            if (at.Length > 0)
            {
                at = PlaceId(w, at);
                found = found.Where(s => s.Place == at && !s.Walking);
            }
            if (home.Length > 0)
            {
                home = PlaceId(w, home);
                found = found.Where(s => s.Person.Home == home);
            }
            if (work.Length > 0)
            {
                work = PlaceId(w, work);
                found = found.Where(s => s.Person.Work == work);
            }
            if (kind.Length > 0)
                found = found.Where(s => s.Person.Kind == kind);
            string stage = Text(filter?["stage"]);
            if (stage.Length > 0)
            {
                int which = Array.IndexOf(LifeAges.StageIds, stage);
                if (which < 0)
                    throw new LuaSandbox.HostError($"no stage of life \"{stage}\"; there are {string.Join(", ", LifeAges.StageIds)}");
                found = found.Where(s => s.Stage == which);
            }
            if (inside.Length > 0)
                found = found.Where(s => w.DriftOn(s, inside) >= .05);
            if (filter?["sick"]?.Type == JTokenType.Boolean && (bool)filter["sick"])
                found = found.Where(s => w.SickDays(s.Person.Id) > 0);
            if (filter?["near"] is JArray near && near.Count >= 2)
            {
                double within = Number(filter, "within", 30);
                found = found.Where(s => Far(s.Where(w.Now), near) <= within).OrderBy(s => Far(s.Where(w.Now), near));
            }
            double poorest = Number(filter, "poorest", 0), richest = Number(filter, "richest", 0);
            if (poorest > 0)
                found = found.Where(s => s.Person.Habit.Count > 0).OrderBy(s => s.Money).ThenBy(s => s.Person.Id, StringComparer.Ordinal).Take((int)poorest);
            else if (richest > 0)
                found = found.OrderByDescending(s => s.Money).ThenBy(s => s.Person.Id, StringComparer.Ordinal).Take((int)richest);
            return new JArray(found.Select(s => (JToken)Short(w, s)));
        }

        static double Far(double[] at, JArray near) => Math.Sqrt(Math.Pow(at[0] - (double)near[0], 2) + Math.Pow(at[1] - (double)near[1], 2));

        /// <summary>Everything the world knows of someone.</summary>
        public static JObject Person(LifeWorld w, string who)
        {
            string id = PersonId(w, who);
            var s = w.StateOf(id);
            var p = s.Person;
            var o = Short(w, s);
            void Put(string key, string words)
            {
                if (words.Length > 0)
                    o[key] = words;
            }
            Put("looks", p.Who);
            Put("about", p.About);
            Put("wants", p.Wants);
            Put("never", p.Never);
            if (p.Nature.Count > 0)
                o["nature"] = new JObject(p.Nature.Select(n => new JProperty(n.Key, R(n.Value, 2))));
            o["hungry"] = R(s.Hunger, 2);
            o["tired"] = R(s.Tired, 2);
            o["lonely"] = R(s.Lonely, 2);
            double here = w.TemperatureOf(s, w.Now);
            if (!double.IsNaN(here))
            {
                o["degrees_here"] = R(here);
                o["cold"] = R(s.Cold, 2);
                o["soaked"] = R(s.Soaked, 2);
            }
            if (w.HurtOf(id) > 0)
                o["hurt"] = true;
            Put("lodging", w.LodgingOf(id));
            Put("spouse", w.SpouseOf(id));
            if (s.Stage >= 0)
            {
                o["sex"] = s.Sex == "f" ? "woman" : "man";
                o["health"] = R(s.Health, 2);
                Put("mother", s.Mother);
                Put("father", s.Father);
                var children = w.ChildrenOf(id).ToList();
                if (children.Count > 0)
                    o["children"] = new JArray(children);
                if (!double.IsNaN(s.Due))
                    o["with_child_due_in_days"] = R((s.Due - w.Now) / LifeWorld.Day);
                Put("held_by", s.Held);
                Put("lives", w.LivesWords(id));
            }
            Put("employer", w.EmployerOf(id));
            Put("master", w.MasterOf(id));
            if (w.Trading)
                o["crafts"] = new JObject(w.Crafts(id).Select(c => new JProperty(c.Craft, R(c.Skill, 2))));
            Put("has_to_use", w.OwnWords(id));
            if (w.TryOf(id) is LifeTry trying)
                o["working_out"] = trying.What + (trying.Lacks.Length > 0 ? "（" + trying.Lacks + "）" : "");
            if (s.Stock.Any(x => x.Value > 0))
                o["has"] = new JObject(s.Stock.Where(x => x.Value > 0).Select(x => new JProperty(x.Key, R(x.Value))));
            var things = w.Town.Things.Where(x => x.Used(id)).ToList();
            if (things.Count > 0)
                o["things"] = new JArray(things.Select(x => (JToken)new JObject { ["id"] = x.Id, ["name"] = x.Name, ["kind"] = x.Kind, ["state"] = w.ThingState(x.Id) }));
            var debts = w.Debts.Where(d => d.Amount > 0 && (d.Debtor == id || d.Creditor == id)).ToList();
            if (debts.Count > 0)
                o["debts"] = new JArray(debts.Select(d => (JToken)DebtOf(w, d)));
            if (s.Bonds.Count > 0)
                o["bonds"] = new JArray(s.Bonds.OrderByDescending(b => Math.Abs(b.Value.Close)).Take(8)
                    .Select(b => (JToken)new JObject { ["who"] = b.Key, ["name"] = w.Name(b.Key), ["close"] = R(b.Value.Close, 2), ["why"] = b.Value.Why }));
            if (s.Heard.Count > 0)
                o["heard"] = new JArray(s.Heard.OrderByDescending(h => h.Time).Take(6).Select(h => (JToken)LifeLines.Tell(h.News, w)));
            if (s.Plans.Count > 0)
                o["means_to"] = new JArray(s.Plans.Take(6).Select(x => (JToken)(x.Kind + " " + w.Name(x.Who) + (x.Why.Length > 0 ? "：" + x.Why : ""))));
            if (p.Habit.Count > 0)
                o["day"] = new JArray(p.Habit.Select(h => (JToken)$"{LifeLog.Clock(h.From * LifeWorld.Hour)} {h.At} {h.Doing}".TrimEnd()));
            return o;
        }

        static JObject DebtOf(LifeWorld w, LifeDebt d) => new JObject
        {
            ["owes"] = d.Debtor, ["owes_name"] = w.Name(d.Debtor), ["to"] = d.Creditor, ["to_name"] = w.Name(d.Creditor), ["amount"] = Math.Round(d.Amount), ["why"] = d.Why,
        };

        public static JArray Debts(LifeWorld w) => new JArray(w.Debts.Where(d => d.Amount > 0).OrderByDescending(d => d.Amount).Select(d => (JToken)DebtOf(w, d)));

        /// <summary>The places, those a filter lets through: named, kind, near {x, y} within metres.</summary>
        public static JArray Places(LifeWorld w, JObject filter)
        {
            Fields(filter, "named", "kind", "near", "within");
            string named = Text(filter?["named"]), kind = Text(filter?["kind"]);
            var found = w.Town.Places.Where(p => !p.Gone && (named.Length == 0 || p.Name.Contains(named) || p.Id == named) && (kind.Length == 0 || p.Kind == kind));
            if (filter?["near"] is JArray at && at.Count >= 2)
            {
                double within = Number(filter, "within", 30);
                found = found.Where(p => Far(p.At, at) <= within).OrderBy(p => Far(p.At, at));
            }
            return new JArray(found.Select(p =>
            {
                var o = new JObject { ["id"] = p.Id, ["name"] = p.Name, ["kind"] = p.Kind, ["at"] = Point(p.At) };
                if (p.Building.Length > 0)
                    o["building"] = p.Building;
                if (p.Keeper.Length > 0)
                    o["keeper"] = p.Keeper;
                if (p.Open != null)
                    o["open"] = new JArray(p.Open[0], p.Open[1]);
                int here = w.At(p.Id).Count();
                if (here > 0)
                    o["people_here"] = here;
                if (w.OnFire(p))
                    o["on_fire"] = true;
                if (w.Unlivable(p.Building))
                    o["burnt"] = true;
                return (JToken)o;
            }));
        }

        /// <summary>The town's log of the last days (today and those before it: 1 to 4), or one person's way through them.</summary>
        public static JToken Log(LifeWorld w, JToken asked)
        {
            var o = asked as JObject;
            Fields(o, "days", "who");
            double wanted = o != null ? Number(o, "days", 1) : asked != null && (asked.Type == JTokenType.Integer || asked.Type == JTokenType.Float) ? (double)asked : 1;
            int days = (int)Math.Max(1, Math.Min(4, wanted));
            int today = LifeWorld.DayOf(w.Now), from = Math.Max(LifeWorld.DayOf(w.Start), today - days + 1);
            var text = new StringBuilder();
            string who = Text(o?["who"]);
            if (who.Length > 0)
            {
                string id = PersonId(w, who);
                for (int day = from; day <= today; ++day)
                {
                    text.Append("第 ").Append(day + 1).Append(" 天\n");
                    foreach (var step in LifeLog.DayOf(w, id, day))
                        text.Append("  ").Append(LifeLog.Clock(step.Time)).Append(' ').Append(w.PlaceName(step.Place)).Append(' ').Append(LifeLog.Doing(step.Doing)).Append('\n');
                    foreach (var x in w.Talks.Where(x => (x.A == id || x.B == id) && x.Notable && LifeWorld.DayOf(x.Time) == day))
                        text.Append("  ").Append(LifeLog.Clock(x.Time)).Append(' ').Append(LifeLog.Describe(x, w)).Append('\n');
                }
            }
            else
            {
                text.Append(LifeLog.Write(w, from, today - from + 1));
                text.Append(LifeLog.Threads(w));
            }
            foreach (var d in w.Died.Where(d => LifeWorld.DayOf(d.Time) >= from))
                text.Append("第 ").Append(LifeWorld.DayOf(d.Time) + 1).Append(" 天 ").Append(LifeLog.Clock(d.Time)).Append(' ').Append(w.Name(d.Who)).Append("死了：").Append(d.Why).Append('\n');
            return text.Length > MostLog ? text.ToString(0, MostLog) + "\n……（太长，截断了：问少几天，或 world.log{ who = … } 只问一个人）" : text.ToString();
        }

        // ---- doing ----

        static string Some(IEnumerable<string> all)
        {
            var list = all.ToList();
            return list.Count == 0 ? "(none)" : string.Join(", ", list.Take(60)) + (list.Count > 60 ? $" … ({list.Count})" : "");
        }

        /// <summary>Someone by id or name (the whole of it, or the only one it is part of); fails naming who there is.</summary>
        public static string PersonId(LifeWorld w, string who)
        {
            if (w.StateOf(who) != null)
                return who;
            var named = w.People.Where(s => s.Person.Name == who && who.Length > 0).Select(s => s.Person.Id).ToList();
            if (named.Count == 0 && who.Length > 0)
                named = w.People.Where(s => s.Person.Name.Contains(who)).Select(s => s.Person.Id).ToList();
            if (named.Count == 1)
                return named[0];
            throw new LuaSandbox.HostError(named.Count > 1 ? $"\"{who}\" is {named.Count} people: {string.Join(", ", named.Select(id => id + " " + w.Name(id)))}"
                : $"nobody \"{who}\" lives here; there are: {Some(w.People.Select(s => s.Person.Id + " " + s.Person.Name))}");
        }

        /// <summary>A place by id, name or building; fails naming the places there are.</summary>
        public static string PlaceId(LifeWorld w, string place)
        {
            var places = w.Town.Places.Where(p => !p.Gone).ToList();
            var found = places.FirstOrDefault(p => p.Id == place) ?? (place.Length == 0 ? null
                : places.FirstOrDefault(p => p.Name == place) ?? places.FirstOrDefault(p => p.Building == place) ?? places.FirstOrDefault(p => p.Name.Contains(place)));
            return found?.Id ?? throw new LuaSandbox.HostError($"no place \"{place}\"; there are: {Some(places.Select(p => p.Id + " " + p.Name))}");
        }

        static readonly string[] HappenFields = { "kind", "who", "like", "name", "text", "at", "about", "days", "amount", "bad", "sky", "thing", "day", "time", "knows", "illness" };

        public static JToken Happen(LifeWorld w, JObject o) => Happen(w, o, null);

        /// <summary>
        /// Something happens (LifeHappening), as the god or a rule says it: { kind, who, … } with people and places by id or name. What it
        /// came to: when it will be. (The world takes it at its next step.)
        /// </summary>
        /// <param name="happen">Who puts it in (a host that keeps it with the game's; "" or why not); null: the world itself.</param>
        /// <param name="note">Something to say with it ("": nothing).</param>
        public static JToken Happen(LifeWorld w, JObject o, Func<string, LifeHappening, double?, string> happen, string note = "")
        {
            if (o == null)
                throw new LuaSandbox.HostError("takes a table: world.happen{ kind = \"festival\" }");
            Fields(o, HappenFields);
            string kind = Text(o["kind"]);
            if (!LifeWorld.HappeningKinds.Contains(kind))
                throw new LuaSandbox.HostError($"no happening \"{kind}\"; there are {string.Join(", ", LifeWorld.HappeningKinds.Where(k => k != "plot"))}");
            var h = new LifeHappening
            {
                Name = Text(o["name"]), Text = Text(o["text"]), Days = Number(o, "days", 0), Amount = Number(o, "amount", 0), Bad = o["bad"]?.Type != JTokenType.Boolean || (bool)o["bad"],
            };
            string who = Text(o["who"]), at = Text(o["at"]), like = Text(o["like"]), about = Text(o["about"]);
            if (kind == "newcomer" && o["knows"] != null)
                h.Knows = LifeCraftHands.NewcomerKnows(w, o["knows"]);
            switch (kind)
            {
                case "weather":
                    h.Who = Text(o["sky"]).Length > 0 ? Text(o["sky"]) : who;
                    break;
                case "shut":
                case "open":
                    h.At = at.Length > 0 ? at : who.Length > 0 ? who : "all";
                    if (w.Town.Places.FirstOrDefault(p => !p.Gone && p.Name == h.At) is LifePlace named)
                        h.At = named.Id;
                    break;
                case "break":
                case "mend":
                    string thing = Text(o["thing"]).Length > 0 ? Text(o["thing"]) : who;
                    if (w.Thing(thing) == null)
                    {
                        string owner = PersonId(w, thing);
                        thing = (w.Town.Things.FirstOrDefault(x => x.Owner == owner) ?? w.Town.Things.FirstOrDefault(x => x.Used(owner)))?.Id
                                ?? throw new LuaSandbox.HostError($"{w.Name(owner)} has nothing of a name of its own that can break; there are: {Some(w.Town.Things.Select(x => $"{x.Id} {x.Name} ({w.Name(x.Owner)})"))}");
                    }
                    h.Who = thing;
                    break;
                case "beasts":
                    // Some animals come: like = the species, amount, at (a place, {x, y}), who = whose they are, name, text = how they look.
                    h.Like = SpeciesId(w, like);
                    like = "";
                    if (who.Length > 0)
                        h.Who = PersonId(w, who);
                    if (o["at"] is JArray p && p.Count >= 2)
                        h.At = string.Join(",", p.Select(x => ((double)x).ToString("0.##", CultureInfo.InvariantCulture)));
                    else if (at.Length > 0)
                        h.At = PlaceId(w, at);
                    break;
                case "spook":
                case "murrain":
                case "beastgone":
                case "killbeast":
                case "givebeast":
                    // Which: an animal by id or name, a herd, or a whole species.
                    h.Who = who;
                    break;
                case "fire":
                    // A building of the scene may be no place of the town's: its own name goes as it is.
                    if (at.Length > 0)
                        h.At = w.Town.Places.Any(p => !p.Gone && (p.Id == at || p.Name == at)) ? PlaceId(w, at) : at;
                    if (who.Length > 0)
                        h.Who = PersonId(w, who);
                    break;
                default:
                    if (who.Length > 0)
                        h.Who = PersonId(w, who);
                    if (at.Length > 0)
                        h.At = PlaceId(w, at);
                    break;
            }
            if (Text(o["illness"]).Length > 0)
                h.Like = Text(o["illness"]);
            else if (kind == "plague" && like.Length > 0)
                h.Like = like;
            else if (like.Length > 0)
                h.Like = w.Knew(like) ?? PersonId(w, like);
            if (about.Length > 0)
                h.About = PersonId(w, about);
            else if (kind == "belief")
                h.About = w.NamedIn(h.Text, h.Who);
            double? when = When(w, o);
            string problem;
            if (happen != null)
                problem = happen(kind, h, when);
            else
                w.Happen(kind, h, out problem, when);
            if (problem.Length > 0)
                throw new LuaSandbox.HostError(problem);
            var done = new JObject { ["happens"] = kind, ["day"] = LifeWorld.DayOf(when ?? w.Now) + 1, ["time"] = LifeLog.Clock(when ?? w.Now) };
            if (note.Length > 0)
                done["note"] = note;
            return done;
        }

        // ---- the animals ----

        static string AnimalId(LifeWorld w, string what)
        {
            if (w.Creature(what) != null)
                return what;
            var named = w.Creatures.Where(c => c.Animal.Name == what && what.Length > 0).Select(c => c.Id).ToList();
            return named.Count == 1 ? named[0] : throw new LuaSandbox.HostError($"no animal \"{what}\"; there are: {Some(w.Creatures.Select(c => c.Id + (c.Animal.Name.Length > 0 ? " " + c.Animal.Name : "")))}");
        }

        static string SpeciesId(LifeWorld w, string what)
        {
            if (w.Species(what) != null)
                return what;
            return w.KnownSpecies().FirstOrDefault(s => w.Species(s)?.Name == what && what.Length > 0)
                   ?? throw new LuaSandbox.HostError($"no species \"{what}\"; there are {string.Join(", ", w.KnownSpecies().Select(s => s + " " + w.Species(s)?.Name))} (a new one: world.species{{ id = …, like = … }} first)");
        }

        /// <summary>The animals, those a filter lets through: named, species, owner, herd, place, near {x, y} within metres, lost.</summary>
        public static JArray Animals(LifeWorld w, JObject filter)
        {
            Fields(filter, "named", "species", "owner", "herd", "place", "near", "within", "lost");
            string named = Text(filter?["named"]), species = Text(filter?["species"]), owner = Text(filter?["owner"]), herd = Text(filter?["herd"]), place = Text(filter?["place"]);
            var found = w.Creatures;
            if (named.Length > 0)
                found = found.Where(c => c.Animal.Name.Contains(named) || c.Id == named);
            if (species.Length > 0)
            {
                species = SpeciesId(w, species);
                found = found.Where(c => c.Animal.Species == species);
            }
            if (owner.Length > 0)
            {
                owner = PersonId(w, owner);
                found = found.Where(c => c.Animal.Owner == owner);
            }
            if (herd.Length > 0)
                found = found.Where(c => c.Animal.Herd == herd);
            if (place.Length > 0)
            {
                place = PlaceId(w, place);
                found = found.Where(c => c.Body.Place == place && !c.Body.Walking);
            }
            if (filter?["lost"]?.Type == JTokenType.Boolean)
                found = found.Where(c => c.Lost == (bool)filter["lost"]);
            if (filter?["near"] is JArray near && near.Count >= 2)
            {
                double within = Number(filter, "within", 30);
                found = found.Where(c => Far(c.Body.Where(w.Now), near) <= within).OrderBy(c => Far(c.Body.Where(w.Now), near));
            }
            return new JArray(found.Select(c => (JToken)w.BeastJson(c)));
        }

        /// <summary>
        /// world.species(): every kind there is; world.species("wolf"): what one is like, and its own way of deciding; world.species{ id, … }:
        /// says so of it from now on (only what is said changes; "usual" puts a field back).
        /// </summary>
        JToken SpeciesOf(LifeWorld world, JToken asked)
        {
            JObject Shown(string id)
            {
                var s = world.Species(id);
                var o = s.Json();
                o["here"] = world.Creatures.Count(c => c.Animal.Species == id);
                if (world.Town.Rules.Species.TryGetValue(id, out var said))
                    o["said_by_you"] = new JArray(said.Properties().Select(p => p.Name));
                var stopped = world.DecidesStopped.FirstOrDefault(d => d.Species == id);
                if (stopped.Why != null)
                    o["decides_stopped"] = stopped.Why;
                return o;
            }
            if (asked == null || asked.Type == JTokenType.Null)
                return new JArray(world.KnownSpecies().Select(id => (JToken)new JObject { ["id"] = id, ["name"] = world.Species(id)?.Name, ["here"] = world.Creatures.Count(c => c.Animal.Species == id) }));
            if (!(asked is JObject say))
                return Shown(SpeciesId(world, Text(asked)));
            string of = Text(say["id"]);
            if (of.Length == 0)
                throw new LuaSandbox.HostError("which? world.species{ id = \"cat\", eats = { \"person\" } }");
            of = world.Species(of) != null ? of : world.KnownSpecies().FirstOrDefault(s => world.Species(s)?.Name == of) ?? of;
            say["id"] = of;
            // (Like one only this town knows.)
            string like = Text(say["like"]);
            if (like.Length > 0)
                say["like"] = SpeciesId(world, like);
            string problem = "";
            var done = Change(world, rules => problem = rules.SetSpecies(of, say)) as JObject;
            if (problem.Length > 0)
                throw new LuaSandbox.HostError(problem);
            var shown = Shown(of);
            if (done?["notes"] != null)
                shown["notes"] = done["notes"];
            return shown;
        }

        // ---- the light, the seasons, the clock ----

        static string LightWords(LifeTimeSaid said) => said.LightRuns ? "runs" : double.IsNaN(said.LightAt) ? "usual" : LifeLog.Clock(said.LightAt * LifeWorld.Hour);

        static readonly Dictionary<string, double> LightHours = new Dictionary<string, double> { ["dawn"] = 6.3, ["morning"] = 9, ["noon"] = 12, ["afternoon"] = 15, ["dusk"] = 18.2, ["evening"] = 18.2, ["night"] = 22 };

        /// <summary>The most days world.time{ to } goes on at once.</summary>
        public const double PassDays = 7;

        /// <summary>
        /// world.time{ light, season, stays, days, to, day }: whether day and night go by the clock or the light stands at an hour, what
        /// season it is and whether it stays, and the time let go by up to a moment. Without a table: how they are.
        /// </summary>
        public JToken Time(LifeWorld world, JObject o)
        {
            Fields(o, "light", "season", "stays", "days", "to", "day", "years", "agreed");
            var done = new JObject();
            if (_rule && o != null)
                throw new LuaSandbox.HostError("the light, the seasons and the clock are the god's, not a rule's");
            if (o?["light"] != null || o?["season"] != null)
            {
                var said = LifeTimeSaid.Of(world.Town.Rules.Time.Json());
                if (o["light"] is JToken light)
                {
                    string word = Text(light).ToLowerInvariant();
                    said.LightRuns = word == "runs";
                    said.LightAt = word == "runs" || word == "usual" ? double.NaN : ClockHour(light, word);
                }
                if (o["season"] is JToken season)
                    Season(world, said, Text(season).ToLowerInvariant(), o);
                foreach (var note in Change(world, rules => rules.Time = said))
                    done[note.Key] = note.Value;
                // (The world made with these rules: what is said below is of it.)
                world = _world() ?? world;
            }
            else if (o?["stays"] != null || o?["days"] != null)
                throw new LuaSandbox.HostError("stays and days go with a season: world.time{ season = \"winter\", stays = true }");
            int today = LifeWorld.DayOf(world.Now);
            done["light"] = LightWords(world.Town.Rules.Time);
            string name = world.SeasonName(today);
            done["season"] = name.Length == 0 ? "none" : name;
            if (name.Length > 0)
                done["season_stays"] = world.Town.Rules.Time.Season >= 0 && world.Town.Rules.Time.SeasonStays;
            if (o?["years"] != null)
            {
                double years = Number(o, "years", 0);
                if (!world.Aging)
                    throw new LuaSandbox.HostError("years go by only where people age: life.ages in the town's code gives it (hand that to `residents`)");
                if (years < .25 || years > MostYears)
                    throw new LuaSandbox.HostError($"years is from .25 to {MostYears:0} at once ({world.DaysInYear:0} days a year)");
                if (YearsAsk?.Invoke(years) is string ask && ask.Length > 0 && !(o["agreed"]?.Type == JTokenType.Boolean && (bool)o["agreed"]))
                    throw new LuaSandbox.HostError(ask);
                if (PassYears != null)
                {
                    PassYears(years);
                    done["passing"] = $"{years:0.##} years are being gone through now, all together, not day by day in the picture; you are told what became of the town with the player's next message; do not wait for it";
                }
                else
                    world.LiveYears(world.YearsOn(years));
            }
            else if (Text(o?["to"]).Length > 0 || o?["day"] != null)
            {
                // (Or an hour by its name, as light has them: "night".)
                var clock = LightHours.TryGetValue(Text(o["to"]).ToLowerInvariant(), out double named) ? LifeLog.Clock(named * LifeWorld.Hour) : o["to"];
                double to = When(world, new JObject { ["time"] = clock, ["day"] = o["day"] }).Value;
                if (to > world.Now + PassDays * LifeWorld.Day)
                    throw new LuaSandbox.HostError($"at most {PassDays:0} days at once");
                if (Pass != null)
                {
                    Pass(to);
                    done["passing"] = "time goes by fast now, the people living it, until " + $"day {LifeWorld.DayOf(to) + 1} {LifeLog.Clock(to)}; do not wait for it";
                }
                else
                    world.Advance(to);
            }
            done["day"] = LifeWorld.DayOf(world.Now) + 1;
            done["time"] = LifeLog.Clock(world.Now);
            return done;
        }

        static double ClockHour(JToken light, string word)
        {
            if (LightHours.TryGetValue(word, out double at))
                return at;
            if (light.Type == JTokenType.Integer || light.Type == JTokenType.Float)
                return ((double)light % 24 + 24) % 24;
            var parts = word.Split(':');
            double minutes = 0;
            if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double hour) || parts.Length > 1 && !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out minutes))
                throw new LuaSandbox.HostError("light is \"runs\" (day and night by the clock), an hour it stands at (\"18:30\", dawn, noon, dusk, night), or \"usual\" (as the place was built)");
            return ((hour + minutes / 60) % 24 + 24) % 24;
        }

        static void Season(LifeWorld world, LifeTimeSaid said, string word, JObject o)
        {
            long today = LifeWorld.DayOf(world.Now);
            int now = world.SeasonOf(today), named = Array.IndexOf(LifeWorld.SeasonIds, word == "fall" ? "autumn" : word);
            bool turning = now >= 0 && !(said.Season >= 0 && said.SeasonStays);
            bool? stays = o["stays"]?.Type == JTokenType.Boolean ? (bool)o["stays"] : (bool?)null;
            switch (word)
            {
                case "usual":
                    said.Season = -1;
                    return;
                case "stop":
                    if (now < 0)
                        throw new LuaSandbox.HostError("this world has no seasons: there is nothing to stop");
                    // (Where it is: the day of the season it has come to goes on counting.)
                    (said.Season, said.SeasonFrom, said.SeasonStays) = (now, today - world.DayOfSeason(today) + 1, true);
                    return;
                case "runs":
                    if (turning && o["days"] == null)
                        return;
                    (said.Season, said.SeasonFrom, said.SeasonStays) = (Math.Max(0, now), today, false);
                    break;
                default:
                    if (named < 0)
                        throw new LuaSandbox.HostError("season is spring, summer, autumn or winter (it is that from today), \"runs\", \"stop\" (it stays the one it is) or \"usual\"");
                    // It goes on turning where it turned; where there were no seasons, or they stood, it stays the one said.
                    (said.Season, said.SeasonFrom, said.SeasonStays) = (named, today, stays ?? !turning);
                    break;
            }
            said.SeasonDays = (int)Math.Max(0, Math.Min(365, Number(o, "days", said.SeasonDays)));
        }

        // day = 4 (1 the first), time = "18:30": that moment (a day alone: eight in the morning; a time alone: today's, else tomorrow's); neither: now.
        static double? When(LifeWorld w, JObject o)
        {
            string clock = Text(o["time"]);
            bool dayGiven = o["day"] != null && o["day"].Type != JTokenType.Null;
            if (clock.Length == 0 && !dayGiven)
                return null;
            double hour = 8;
            if (clock.Length > 0)
            {
                var parts = clock.Split(':');
                double minutes = 0;
                if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out hour) || parts.Length > 1 && !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out minutes))
                    throw new LuaSandbox.HostError("time is like \"18:30\"");
                hour += minutes / 60;
            }
            int today = LifeWorld.DayOf(w.Now);
            double at = (Number(o, "day", today + 1) - 1) * LifeWorld.Day + hour * LifeWorld.Hour;
            if (!dayGiven && at <= w.Now)
                at += LifeWorld.Day;
            if (at <= w.Now)
                throw new LuaSandbox.HostError($"day {LifeWorld.DayOf(at) + 1} {LifeLog.Clock(at)} is past: it is day {today + 1} {LifeLog.Clock(w.Now)} now");
            return at;
        }

        // ---- the world's own rules ----

        static JObject LawJson(LifeRules rules, LifeLaw law)
        {
            var o = new JObject { ["name"] = law.Name, ["value"] = rules[law], ["least"] = law.Least, ["most"] = law.Most, ["about"] = law.About };
            if (rules.Changed(law))
                o["usual"] = law.Usual;
            return o;
        }

        /// <summary>The numbers the world runs by: all of them, or those of a group or whose name has this in it.</summary>
        public static JArray Laws(LifeRules rules, string which) =>
            new JArray(LifeRules.Laws.Where(l => which.Length == 0 || l.Group == which || l.Name.Contains(which)).Select(l => (JToken)LawJson(rules, l)));

        // The rules changed by `change`, taken; what was set and what had to be changed of it.
        JObject Change(LifeWorld world, Action<LifeRules> change)
        {
            if (SetRules == null)
                throw new LuaSandbox.HostError("the world's rules are not to be changed from here");
            var rules = world.Town.Rules.Copy();
            rules.Notes.Clear();
            change(rules);
            var made = rules.Materials(Made?.Invoke() ?? "");
            SetRules(rules);
            var done = new JObject();
            var notes = rules.Notes.Concat(made.Notes).ToList();
            if (notes.Count > 0)
                done["notes"] = new JArray(notes);
            return done;
        }

        /// <summary>The god's own rules: read (their code, what each waits for, how often it ran, why one was stopped), or written whole (a string of Lua).</summary>
        JToken RuleBook(LifeWorld world, JArray a)
        {
            if (a.Count > 0 && a[0].Type != JTokenType.Null)
            {
                // (What world.rules() gave may be given back as it is.)
                var given = a[0] is JObject had && had["code"] != null ? had["code"] : a[0];
                var said = given is JArray many ? many : new JArray { given };
                if (said.Any(t => t.Type != JTokenType.String))
                    throw new LuaSandbox.HostError("world.rules([[ ... ]]): all the rules as one piece of Lua (\"\" for none)");
                string code = string.Join("\n\n", said.Select(t => (string)t)).Replace("\r\n", "\n").Trim('\n');
                string problem = LifeRuleRun.Problem(code);
                if (problem.Length > 0)
                    throw new LuaSandbox.HostError(problem);
                Change(world, rules => rules.Code = code.Trim().Length == 0 ? "" : code + "\n");
            }
            return new JObject { ["code"] = world.Town.Rules.Code, ["rules"] = RulesOf(world) };
        }

        static JArray RulesOf(LifeWorld world)
        {
            return new JArray(world.RulesNow().Select(r =>
            {
                var o = new JObject { ["rule"] = r.Rule, ["when"] = r.When, ["ran"] = r.Ran };
                if (r.Stopped.Length > 0)
                    o["stopped"] = r.Stopped;
                return (JToken)o;
            }));
        }

        /// <summary>A law read by its name, or laws set: { flame = 1200, wood_minutes = "usual" }.</summary>
        JToken Law(LifeWorld world, JToken asked)
        {
            LifeLaw Known(string name) => LifeRules.Named(name) ?? throw new LuaSandbox.HostError($"no law \"{name}\"; there are {string.Join(", ", LifeRules.Laws.Select(l => l.Name))}");
            if (!(asked is JObject set))
                return LawJson(world.Town.Rules, Known(Text(asked)));
            foreach (var p in set.Properties())
                Known(p.Name);
            var done = Change(world, rules =>
            {
                foreach (var p in set.Properties())
                    rules.SetLaw(p.Name, p.Value);
            });
            foreach (var p in set.Properties())
                done[p.Name] = world.Town.Rules[Known(p.Name)];
            return done;
        }

        CellMaterials Table(LifeWorld world) => world.Town.Rules.Materials(Made?.Invoke() ?? "");

        /// <summary>Every material there is here: its id, its name, what it is, whether its builder made it or this world's rules speak of it.</summary>
        JArray Matters(LifeWorld world)
        {
            var made = LifeRules.MadeBy(Made?.Invoke() ?? "").ToDictionary(m => m.Id, m => m);
            var rules = world.Town.Rules;
            return new JArray(Table(world).All.Where(m => m.Id != CellMaterials.Air).Select(m =>
            {
                var o = new JObject { ["id"] = m.Id, ["name"] = m.Name, ["burns"] = m.Burns };
                if (made.TryGetValue(m.Id, out var by))
                {
                    o["like"] = by.Like;
                    if (by.About.Length > 0)
                        o["about"] = by.About;
                }
                if (rules.Matters.Any(x => x.Id == m.Id))
                    o["changed"] = true;
                return (JToken)o;
            }));
        }

        /// <summary>A material read by its id (all its properties), or set: { id = "wood", ignites = 5001, becomes = {…} }.</summary>
        JToken Matter(LifeWorld world, JToken asked)
        {
            string id = Text(asked is JObject given ? given["id"] : asked);
            if (asked is JObject set)
            {
                if (id.Length == 0)
                    throw new LuaSandbox.HostError("id: which material (world.matters() has them)");
                // (By its name as well: "石" is stone, not another material called so.)
                if (Table(world) is var there && there.Of(id) == null && there.All.FirstOrDefault(x => x.Name == id) is CellMaterial named)
                {
                    id = named.Id;
                    set = (JObject)set.DeepClone();
                    set["id"] = id;
                }
                // One nobody has made yet is made here: what stands in the scene is made of it once its builder says so.
                var done = Change(world, rules => rules.SetMatter(set));
                done["matter"] = MatterOf(world, id);
                return done;
            }
            return MatterOf(world, id);
        }

        JObject MatterOf(LifeWorld world, string id)
        {
            var table = Table(world);
            var m = table.Of(id) ?? table.All.FirstOrDefault(x => x.Name == id)
                ?? throw new LuaSandbox.HostError($"no material \"{id}\"; there are {string.Join(", ", table.All.Select(x => x.Id + " " + x.Name))}");
            var o = new JObject { ["id"] = m.Id, ["name"] = m.Name };
            foreach (var property in CellProperty.All)
                o[property.Name] = Math.Round(m[property], 4);
            o["becomes"] = new JArray(m.Becomes.Select(b => (JToken)LifeRules.BecomesJson(b)));
            return o;
        }

        /// <summary>Real seconds a trial may take, and the most days it lives.</summary>
        public const double TrySeconds = 45;
        public const int TryDays = 7;
        /// <summary>Real seconds all the trials of one request may take together: the player waits meanwhile.</summary>
        public const double RequestSeconds = 120;

        double _tried;

        /// <summary>The player asked for something new (their trials are counted from nothing).</summary>
        public void NewRequest() => _tried = 0;

        /// <summary>
        /// Some days tried out on a copy of the world as it is (Docs/GodChat_Plan_20261218.md 6.5), by its rules as they are now: { days = 3,
        /// happen = {…} or a list of them }. What came of it; the world itself is not touched. On any thread but for the copying.
        /// </summary>
        JObject Try(JObject o)
        {
            Fields(o, "days", "happen");
            if (RequestSeconds - _tried < 5)
                throw new LuaSandbox.HostError("the time there is for trials in one request is used up, and the player is waiting: settle on what you have seen, and tell them plainly what it does and what you did not see");
            double most = Math.Min(TrySeconds, RequestSeconds - _tried);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            LifeSnapshot copy = null;
            string made = "";
            void Take()
            {
                copy = (_world() ?? throw new LuaSandbox.HostError("there is no world yet")).Snapshot();
                made = Made?.Invoke() ?? "";
            }
            if (On != null)
                On(() =>
                {
                    Take();
                    return null;
                });
            else
                Take();
            double copied = watch.Elapsed.TotalSeconds;
            Say?.Invoke($"a trial: copied in {copied:0.0} s");
            var world = copy.World();
            // (Nobody is asked anything in a trial: the people live it by the rules.)
            world.WithoutMinds();
            // Its physics by the rules as they are, though the world itself may still be taking them.
            var notes = new List<string>();
            if (world.Cells != null)
            {
                var materials = world.Town.Rules.Materials(made);
                var grid = world.Cells.With(materials);
                if (grid == null || materials.CutKey() != world.Cells.Materials.CutKey())
                    notes.Add("what did not burn or turn before and does now is not in this trial yet (the scene is gone over for it once your turn ends)");
                var fit = world.BeginFit(grid ?? world.Cells, world.HearthsKnown, world.Parts);
                LifeWorld.FitCells(fit);
                world.GoOnWithCells(fit);
            }
            foreach (var h in o?["happen"] is JArray list ? list.OfType<JObject>() : new[] { o?["happen"] as JObject }.Where(x => x != null))
                Happen(world, h);
            var ranBefore = world.RulesNow().Select(r => r.Ran).ToList();
            double began = world.Now, until = began + Math.Max(.05, Math.Min(TryDays, Number(o, "days", 2))) * LifeWorld.Day;
            double ready = watch.Elapsed.TotalSeconds, slowest = 0;
            watch.Restart();
            Say?.Invoke($"a trial: ready after {ready:0.0} s");
            int people = world.People.Count();
            var beasts = world.Creatures.GroupBy(c => c.Animal.Species).ToDictionary(g => g.Key, g => g.Count());
            while (world.Now < until && watch.Elapsed.TotalSeconds < most)
            {
                double at = watch.Elapsed.TotalSeconds;
                world.Advance(Math.Min(until, world.Now + (world.Blazes.Any(b => b.Open) ? 2 : 10) * LifeWorld.Minute));
                slowest = Math.Max(slowest, watch.Elapsed.TotalSeconds - at);
            }
            Say?.Invoke($"tried {(world.Now - began) / LifeWorld.Hour:0.0} hours: copied in {copied:0.0} s, ready after {ready:0.0} s, lived in {watch.Elapsed.TotalSeconds:0.0} s (the slowest step {slowest:0.0} s)");
            if (world.Now < until)
                notes.Add($"it took long: tried only to day {LifeWorld.DayOf(world.Now) + 1} {LifeLog.Clock(world.Now)}");
            _tried += ready + watch.Elapsed.TotalSeconds;
            if (RequestSeconds - _tried < TrySeconds)
                notes.Add($"{Math.Max(0, RequestSeconds - _tried):0} s are left for trials in this request");
            var told = new JObject
            {
                ["from"] = $"day {LifeWorld.DayOf(began) + 1} {LifeLog.Clock(began)}", ["to"] = $"day {LifeWorld.DayOf(world.Now) + 1} {LifeLog.Clock(world.Now)}",
                ["people_before"] = people, ["people_after"] = world.People.Count(),
            };
            var fires = world.Blazes.Where(b => b.Ended > began || b.Open).ToList();
            if (fires.Count > 0)
                told["fires"] = new JArray(fires.Select(b => (JToken)(world.PlaceName(b.Place.Length > 0 ? b.Place : b.Building) + $": from day {LifeWorld.DayOf(b.Began) + 1} {LifeLog.Clock(b.Began)} " +
                    (b.Open ? "still burning" : "to " + LifeLog.Clock(b.Ended)) + $", {Math.Round((b.Open ? world.BurntShare(b.Building) : b.Share) * 100)}% of it burnt" + (b.Unlivable ? ", not fit to live in" : ""))));
            if (world.TownFire != null)
            {
                // What turned into something else by itself, of what into what: how many square metres or so of it.
                var turned = world.TownFire.Parts.Where(p => p.Turned && !CellFire.IsLoose(p)).GroupBy(p => world.Cells.Materials[world.Parts.Parts[p.Id].Material].Id + " into " + (p.Through ? "nothing" : world.Cells.Materials[p.Material].Id))
                    .ToDictionary(g => g.Key, g => g.Count());
                told["turned"] = turned.Count > 0 ? (JToken)JObject.FromObject(turned) : "nothing turned into anything else by itself";
            }
            else
                notes.Add("this world has no physics yet (its scene is still being gone over): no fire, nothing turns into anything");
            if (world.HasCreatures)
            {
                // How many of each there were and are, whom they hurt, whose own way of deciding stopped.
                var now = world.Creatures.GroupBy(c => c.Animal.Species).ToDictionary(g => g.Key, g => g.Count());
                var of = new JObject();
                foreach (string s in beasts.Keys.Concat(now.Keys).Distinct().OrderBy(s => s, StringComparer.Ordinal))
                    of[s] = $"{(beasts.TryGetValue(s, out int a) ? a : 0)} before, {(now.TryGetValue(s, out int b) ? b : 0)} after";
                told["animals"] = of;
                var did = world.Events.Where(e => e.Kind == LifeEvent.Kinds.Beast && e.Time > began && new[] { "bit", "killed", "beaten", "died", "took", "stray", "code" }.Contains(e.Other))
                    .Select(e => $"day {LifeWorld.DayOf(e.Time) + 1} {LifeLog.Clock(e.Time)} {e.Doing}").ToList();
                if (did.Count > 0)
                    told["animals_did"] = new JArray(did.Take(40)) { };
                if (did.Count > 40)
                    notes.Add($"animals did {did.Count} things worth telling; the first 40 are in animals_did");
                var stopped = world.DecidesStopped.Select(d => (JToken)$"{d.Species}: {d.Why}").ToList();
                if (stopped.Count > 0)
                    told["decides_stopped"] = new JArray(stopped);
            }
            var rulesRan = world.RulesNow();
            if (rulesRan.Count > 0)
                told["rules"] = new JArray(rulesRan.Select((r, i) =>
                {
                    var one = new JObject { ["rule"] = r.Rule, ["when"] = r.When, ["ran"] = r.Ran - (i < ranBefore.Count ? ranBefore[i] : 0) };
                    if (r.Stopped.Length > 0)
                        one["stopped"] = r.Stopped;
                    return (JToken)one;
                }));
            if (notes.Count > 0)
                told["notes"] = new JArray(notes);
            told["log"] = Log(world, (world.Now - began) / LifeWorld.Day + 1);
            return told;
        }

        // ---- values ----

        /// <summary>JSON as Lua source (objects are tables with named fields, arrays lists).</summary>
        public static string ToLua(JToken token)
        {
            var o = new StringBuilder();
            void Write(JToken t)
            {
                switch (t?.Type ?? JTokenType.Null)
                {
                    case JTokenType.Object:
                        o.Append('{');
                        foreach (var p in ((JObject)t).Properties())
                        {
                            o.Append('[');
                            Quote(p.Name);
                            o.Append("]=");
                            Write(p.Value);
                            o.Append(',');
                        }
                        o.Append('}');
                        break;
                    case JTokenType.Array:
                        o.Append('{');
                        foreach (var x in (JArray)t)
                        {
                            Write(x);
                            o.Append(',');
                        }
                        o.Append('}');
                        break;
                    // (A null put in as a string is still a string to Json.NET: nobody being made now.)
                    case JTokenType.String when (string)t == null: o.Append("nil"); break;
                    case JTokenType.String: Quote((string)t); break;
                    case JTokenType.Integer: o.Append(((long)t).ToString(CultureInfo.InvariantCulture)); break;
                    case JTokenType.Float:
                        double v = (double)t;
                        o.Append(double.IsNaN(v) || double.IsInfinity(v) ? "nil" : v.ToString("R", CultureInfo.InvariantCulture));
                        break;
                    case JTokenType.Boolean: o.Append((bool)t ? "true" : "false"); break;
                    default: o.Append("nil"); break;
                }
            }
            void Quote(string s)
            {
                o.Append('"');
                foreach (char c in s)
                    switch (c)
                    {
                        case '\\': o.Append("\\\\"); break;
                        case '"': o.Append("\\\""); break;
                        case '\n': o.Append("\\n"); break;
                        case '\r': o.Append("\\r"); break;
                        case '\0': o.Append("\\0"); break;
                        default: o.Append(c); break;
                    }
                o.Append('"');
            }
            Write(token);
            return o.ToString();
        }
    }
}
