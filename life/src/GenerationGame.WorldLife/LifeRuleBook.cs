using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GenerationGame.Lua;
using GenerationGame.Text;
using GenerationGame.WorldCells;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>What the god's rules remember and have coming (Docs/GodChat_Plan_20261218.md 6.3): part of the world's state.</summary>
    public sealed class LifeRuleState
    {
        /// <summary>rule.keep, as JSON.</summary>
        public string Keep = "{}";
        /// <summary>How often each rule has run, by its place in the file (1 the first), and why those stopped were.</summary>
        public SortedDictionary<int, int> Ran = new SortedDictionary<int, int>();
        public SortedDictionary<int, string> Stopped = new SortedDictionary<int, string>();
        /// <summary>What has happened that rules wait for, not yet come to them; what a rule makes happen later.</summary>
        public List<LifeRuleEvent> Coming = new List<LifeRuleEvent>();
        /// <summary>How many numbers were drawn (the next one's place in the world's own).</summary>
        public long Drawn;
        /// <summary>The code all this is of: another one begins to count afresh (what it kept stays).</summary>
        public string Of = "";
        /// <summary>The season of the last morning looked at (-2: none yet).</summary>
        public int Season = -2;
        /// <summary>Places heated or cooled for a while.</summary>
        public List<LifeRuleHeat> Heats = new List<LifeRuleHeat>();
        public int Heated;
        /// <summary>What was written in the town's log (world.note), the last two thousand lines.</summary>
        public List<LifeRuleEvent> Notes = new List<LifeRuleEvent>();
    }

    public sealed class LifeRuleEvent
    {
        public double Time;
        public string What = "", Json = "{}";
        /// <summary>How many rules led to it one after another (0: the world's own).</summary>
        public int Depth;
    }

    public sealed class LifeRuleHeat
    {
        public string Id = "";
        public double X, Y, Z, Toward, Until;
    }

    /// <summary>
    /// The god's own rules as code (rules.lua): each `rule.when(what, function(w, e) … end)`, run in a sandbox of its own when the world
    /// comes to such a moment. What they see and do are the world's hands (LifeHands). A run has only so many steps; what fails or takes
    /// more is stopped, the others and the world go on.
    /// </summary>
    public sealed class LifeRuleRun : IDisposable
    {
        /// <summary>Lua steps one run of a rule may take (counted, not timed: the same on every machine).</summary>
        public const int MostSteps = 2000000;

        /// <summary>What a rule can wait for, and what is in `e` then.</summary>
        public static readonly (string What, string About)[] Moments =
        {
            ("hour", "every full hour: e.hour"), ("dawn", "six every morning: e.day, e.rest_day"), ("dusk", "eight every evening: e.day"),
            ("season", "a new season begins: e.season"), ("weather", "the weather turns: e.sky, e.weather"),
            ("arrives", "someone comes to a place: e.who, e.place, e.doing"), ("bought", "someone bought: e.who, e.from, e.goods, e.amount"),
            ("quarrel", "two quarrelled: e.who, e.other, e.place"), ("madeup", "two made it up: e.who, e.other, e.place"),
            ("talk", "two dealt with each other in any other way worth telling: e.who, e.other, e.place, e.kind, e.outcome"),
            ("ill", "someone fell ill: e.who"), ("died", "someone died: e.who (id), e.name, e.home, e.place, e.why"), ("came", "someone came to live here: e.who"),
            ("birth", "a child was born: e.who, e.name, e.mother, e.father"), ("grew", "someone came to the next stage of life: e.who, e.stage (child, youth, adult, old), e.age"),
            ("fire", "a building caught fire: e.building, e.place, e.by"), ("fireout", "a fire ended: e.building, e.place, e.burnt (0 to 1)"),
            ("broke", "a thing broke: e.thing, e.who (whose)"),
            ("born", "an animal had young: e.animal, e.species, e.how_many, e.owner"), ("killed", "an animal died: e.animal, e.species, e.owner, e.by, e.why"),
            ("stray", "an animal ran off: e.animal, e.species, e.owner"), ("mauled", "an animal went for someone or another animal: e.who, e.by, e.species, e.how_bad (1 laid up), e.place"),
            ("eaten", "someone or an animal was eaten: e.who, e.by, e.species"),
        };

        const string Prelude = @"
local json, whens = __json, {}
__json = nil
rule = { keep = {} }
function rule.when(what, f)
  if type(what) ~= 'string' or not __moments[what] then
    local names = {}
    for k in pairs(__moments) do names[#names + 1] = k end
    table.sort(names)
    error('rule.when: no moment ' .. tostring(what) .. '; there are ' .. table.concat(names, ', '), 2)
  end
  if type(f) ~= 'function' then error('rule.when(""' .. what .. '"", function(w, e) ... end)', 2) end
  whens[#whens + 1] = { what = what, f = f }
end
local draw, floor = __draw, math.floor
__draw = nil
math.randomseed = function() end
math.random = function(a, b)
  local x = draw()
  if a == nil then return x end
  if b == nil then a, b = 1, a end
  return floor(a + x * (b - a + 1))
end
function __whens() local o = {} for i, w in ipairs(whens) do o[i] = w.what end return table.concat(o, '\n') end
function __fire(i, e) whens[i].f(world, e) return json(rule.keep) end
";

        readonly LuaSandbox _lua;
        public readonly List<string> Whens = new List<string>();

        /// <param name="world">Null: the code is only read (what it waits for, whether it makes sense).</param>
        public LifeRuleRun(string code, LifeWorld world, string keep)
        {
            _lua = new LuaSandbox(new LuaLimits { MemoryBytes = 32L * 1024 * 1024, Steps = MostSteps });
            try
            {
                var hands = new LifeHands(() => world ?? throw new LuaSandbox.HostError("the world is there inside a rule, when it runs"), true);
                hands.Install(_lua);
                _lua.Register("__draw", _ => world?.DrawForRules() ?? .5);
                Check(_lua.Run("__moments = {" + string.Join(",", Moments.Select(m => m.What + "=true")) + "}\n" + Prelude, "rules", 0));
                Check(_lua.Run(code, LifeRules.CodeName, 0));
                string whens = Check(_lua.Run("return __whens()", "rules", 0)).Value;
                if (whens.Length > 0)
                    Whens.AddRange(whens.Split('\n'));
                if (!string.IsNullOrEmpty(keep) && keep != "{}" && keep != "[]")
                    Check(_lua.Run("rule.keep = " + LifeHands.ToLua(JToken.Parse(keep)), "rules", 0));
            }
            catch (Exception)
            {
                _lua.Dispose();
                throw;
            }
        }

        static LuaResult Check(LuaResult ran)
        {
            if (!ran.Ok)
                throw new FormatException(ran.Error);
            return ran;
        }

        /// <summary>Runs one (its place from 1) for what happened; what rule.keep holds after, or why it failed.</summary>
        public (string Keep, string Error) Fire(int rule, JObject e)
        {
            var ran = _lua.Run("return __fire(" + rule.ToString(CultureInfo.InvariantCulture) + ", " + LifeHands.ToLua(e) + ")", "rules", 0);
            return ran.Ok ? (ran.Value, null) : (null, ran.Error.Split('\n')[0]);
        }

        public void Dispose() => _lua.Dispose();

        /// <summary>Why rules written so do not read; "" when they do.</summary>
        public static string Problem(string code)
        {
            try
            {
                using (var run = new LifeRuleRun(code, null, "{}"))
                    return run.Whens.Count == 0 && code.Trim().Length > 0 ? "there is no rule.when in it: nothing would ever run" : "";
            }
            catch (FormatException e)
            {
                return e.Message;
            }
        }
    }

    /// <summary>
    /// How one of the world's own drifts goes about, cell by cell, in Lua (ICellDriftRule): the body of a function of v (how thick it is
    /// here), up, down, around (above, below, the mean of the four beside), degrees, hour, rain, giving how thick it is five minutes on.
    /// </summary>
    public sealed class LifeDriftRule : ICellDriftRule
    {
        readonly string _code;
        LuaSandbox _lua;

        public LifeDriftRule(string code) => _code = code;

        static LuaSandbox Made(string code)
        {
            var lua = new LuaSandbox(new LuaLimits { MemoryBytes = 256L * 1024 * 1024, Steps = 200L * 1000 * 1000 });
            var ran = lua.Run("math.random, math.randomseed = nil, nil", "rule", 0);
            ran = ran.Ok ? lua.Run("function __cell(v, up, down, around, degrees, hour, rain) " + code + "\nend", "rule", 0) : ran;
            if (ran.Ok)
                ran = lua.Run(@"function __work(n, hour, rain)
  local cell, v, up, down, around, degrees = __cell, __v, __up, __down, __around, __degrees
  __next = __next or {}
  local next = __next
  for i = 1, n do
    local x = cell(v[i], up[i], down[i], around[i], degrees[i], hour, rain)
    if type(x) ~= 'number' then error('it gives ' .. type(x) .. ', not how thick it is (a number 0 to 1): return one', 0) end
    next[i] = x
  end
end", "rule", 0);
            if (ran.Ok)
                return lua;
            lua.Dispose();
            throw new FormatException(ran.Error.Split('\n')[0]);
        }

        public string Work(int count, float[] here, float[] above, float[] below, float[] around, float[] degrees, double hour, double rain, float[] next)
        {
            try
            {
                _lua = _lua ?? Made(_code);
            }
            catch (FormatException e)
            {
                return e.Message;
            }
            _lua.SetNumbers("__v", here, count);
            _lua.SetNumbers("__up", above, count);
            _lua.SetNumbers("__down", below, count);
            _lua.SetNumbers("__around", around, count);
            _lua.SetNumbers("__degrees", degrees, count);
            var ran = _lua.Run($"__work({count}, {hour.ToString("R", CultureInfo.InvariantCulture)}, {rain.ToString("R", CultureInfo.InvariantCulture)})", "rule", 0);
            if (!ran.Ok)
                return ran.Error.Split('\n')[0];
            _lua.GetNumbers("__next", next, count);
            return "";
        }

        /// <summary>Why a rule does not work (tried on a few cells); "" when it does.</summary>
        public static string Problem(string code)
        {
            var some = new float[] { 0, .5f, 1 };
            return new LifeDriftRule(code).Work(3, some, some, some, some, new float[] { -5, 10, 30 }, 12, .5, new float[3]);
        }
    }

    public sealed partial class LifeWorld
    {
        /// <summary>The due index of the rules' moments on the queue, and of the full hours.</summary>
        const int RulesDue = -99996, RuleHourDue = -99997;
        /// <summary>How long a chain of rules setting off rules may be, and how often one may run in a world minute.</summary>
        const int MostDepth = 6, MostAMinute = 200;

        LifeRuleState _ruled = new LifeRuleState();
        [LifeNotSaved] LifeRuleRun _ruleRun;
        [LifeNotSaved] HashSet<string> _ruleMoments;
        [LifeNotSaved] int _ruleDepth;
        [LifeNotSaved] double _ruleMinute = double.NaN;
        [LifeNotSaved] readonly Dictionary<int, int> _ruleMinuteRuns = new Dictionary<int, int>();

        internal double DrawForRules() => Hash(0x7A1E, _ruled.Drawn++, 0, 601);

        /// <summary>The god's rules, as they stand: each one's moment, how often it ran, why it was stopped ("" while it goes).</summary>
        public List<(int Rule, string When, int Ran, string Stopped)> RulesNow()
        {
            var run = Rules();
            return run == null ? new List<(int, string, int, string)>() : run.Whens.Select((w, i) =>
                (i + 1, w, _ruled.Ran.TryGetValue(i + 1, out int n) ? n : 0, _ruled.Stopped.TryGetValue(i + 1, out string why) ? why : "")).ToList();
        }

        // The rules ready to run (made the first time, and when their code changed); null when this world has none.
        LifeRuleRun Rules()
        {
            string code = _town.Rules.Code;
            if (_ruleRun != null && _ruled.Of == code)
                return _ruleRun;
            _ruleRun?.Dispose();
            _ruleRun = null;
            _ruleMoments = null;
            if (code.Length == 0)
                return null;
            if (_ruled.Of != code)
            {
                _ruled.Of = code;
                _ruled.Ran.Clear();
                _ruled.Stopped.Clear();
                _ruled.Season = -2;
            }
            try
            {
                _ruleRun = new LifeRuleRun(code, this, _ruled.Keep);
            }
            catch (FormatException e)
            {
                // (Code that does not read is not taken by the hands; kept by hand, it is as if there were none.)
                _ruled.Stopped[0] = e.Message;
                _town.Rules = _town.Rules.Copy();
                _town.Rules.Code = "";
                return null;
            }
            _ruleMoments = new HashSet<string>(_ruleRun.Whens, StringComparer.Ordinal);
            if (_ruleMoments.Overlaps(new[] { "hour", "dawn", "dusk", "season" }))
                _queue.Add(((Math.Floor(Now / Hour) + 1) * Hour, RuleHourDue));
            return _ruleRun;
        }

        /// <summary>Which of the god's rules were stopped and why, a line each (his own rules by their place in the file; a drift's by its name).</summary>
        public IEnumerable<string> RulesStopped => _ruled.Stopped.Select(r => Tongue.F($"第 {r.Key} 条（{r.Value}）"))
            .Concat(_fire == null ? Enumerable.Empty<string>() : _fire.Drifts.Where(d => d.Stopped.Length > 0).Select(d => Tongue.F($"{d.Said.Name}（{d.Said.Id}）的走法（{d.Stopped}）")))
            .Concat(_decidesStopped.Count == 0 ? Enumerable.Empty<string>() : DecidesStopped.Select(d => Tongue.F($"{Species(d.Species)?.Name}（{d.Species}）自己的习性（{d.Why}），现在照性子表过")))
            .Concat(_eco == null ? Enumerable.Empty<string>() : _town.Wild.Where(w => _eco.StoppedOf(w.Species).Length > 0).Select(w => Tongue.F($"{Species(w.Species)?.Name}（{w.Species}）增减的式子（{_eco.StoppedOf(w.Species)}）")));

        // Something happened that a rule may wait for: it runs once the world is between two things (the same moment).
        void Comes(string what, Func<JObject> e)
        {
            if (_town.Rules.Code.Length == 0 || Rules() == null || !_ruleMoments.Contains(what) || _ruleDepth >= MostDepth)
                return;
            _ruled.Coming.Add(new LifeRuleEvent { Time = Now, What = what, Json = e().ToString(Formatting.None), Depth = _ruleDepth });
            _queue.Add((Now, RulesDue));
        }

        // The log's event as the rules' (Emit).
        void ComesOf(LifeEvent e)
        {
            if (_town.Rules.Code.Length == 0)
                return;
            if (e.Kind == LifeEvent.Kinds.Arrive)
                Comes("arrives", () => new JObject { ["who"] = e.Person, ["place"] = e.Place, ["doing"] = e.Doing });
            else if (e.Kind == LifeEvent.Kinds.Talk && e.Talk is LifeTalk x)
            {
                if (x.Kind == "buy")
                    Comes("bought", () => new JObject { ["who"] = x.A, ["from"] = x.B, ["goods"] = x.Detail, ["amount"] = Math.Round(x.Amount, 1), ["place"] = x.Place });
                else if (x.Kind == "quarrel" || x.Outcome == "quarrel")
                    Comes("quarrel", () => new JObject { ["who"] = x.A, ["other"] = x.B, ["place"] = x.Place });
                else if (x.Kind == "apologise" && x.Outcome == "forgiven" || x.Kind == "makeup")
                    Comes("madeup", () => new JObject { ["who"] = x.A, ["other"] = x.B, ["place"] = x.Place });
                else if (x.Notable)
                    Comes("talk", () => new JObject { ["who"] = x.A, ["other"] = x.B, ["place"] = x.Place, ["kind"] = x.Kind, ["outcome"] = x.Outcome });
            }
        }

        void RuleHour(double t)
        {
            if (Rules() == null)
                return;
            int hour = (int)Math.Round(HourOf(t)) % 24, day = DayOf(t);
            Comes("hour", () => new JObject { ["hour"] = hour, ["day"] = day + 1 });
            if (hour == 6)
            {
                Comes("dawn", () => new JObject { ["day"] = day + 1, ["rest_day"] = RestDay(day) });
                int season = SeasonOf(day);
                if (season >= 0 && _ruled.Season >= 0 && season != _ruled.Season)
                    Comes("season", () => new JObject { ["season"] = SeasonIds[season], ["day"] = day + 1 });
                _ruled.Season = season;
            }
            if (hour == 20)
                Comes("dusk", () => new JObject { ["day"] = day + 1 });
            _queue.Add((t + Hour, RuleHourDue));
        }

        // The rules whose moment has come, in the order things happened, each in the order they are written.
        void RulesNowDue(double t)
        {
            var run = Rules();
            for (int i = 0; i < _ruled.Coming.Count; ++i)
            {
                var e = _ruled.Coming[i];
                if (e.Time > t)
                    continue;
                _ruled.Coming.RemoveAt(i--);
                if (e.What == LaterHappening)
                {
                    HappenNow(JsonConvert.DeserializeObject<LifeDeed>(e.Json), t);
                    continue;
                }
                for (int rule = 1; run != null && rule <= run.Whens.Count; ++rule)
                    if (run.Whens[rule - 1] == e.What && !_ruled.Stopped.ContainsKey(rule))
                        RunRule(run, rule, e, t);
            }
        }

        void RunRule(LifeRuleRun run, int rule, LifeRuleEvent e, double t)
        {
            double minute = Math.Floor(t / Minute);
            if (minute != _ruleMinute)
            {
                _ruleMinute = minute;
                _ruleMinuteRuns.Clear();
            }
            _ruleMinuteRuns.TryGetValue(rule, out int runs);
            _ruleMinuteRuns[rule] = runs + 1;
            string error = runs >= MostAMinute ? $"it ran {MostAMinute} times in one minute (it sets itself off)" : null, keep = null;
            if (error == null)
            {
                _ruleDepth = e.Depth + 1;
                try
                {
                    (keep, error) = run.Fire(rule, JObject.Parse(e.Json));
                }
                finally
                {
                    _ruleDepth = 0;
                }
            }
            _ruled.Ran[rule] = (_ruled.Ran.TryGetValue(rule, out int n) ? n : 0) + 1;
            if (error == null)
                _ruled.Keep = keep;
            else
            {
                _ruled.Stopped[rule] = error;
                RuleNote(t, Tongue.F($"（第 {rule} 条自己订的规矩出了错，停了：{error}）"));
            }
        }

        // ── what the hands do directly, for the god and for rules alike ──

        const string LaterHappening = "@happens";

        /// <summary>
        /// Something happens by a rule's doing, now or later (not a deed of the god's: a world lived again has the rule do it again).
        /// </summary>
        internal string HappensByRule(string kind, LifeHappening h, double? at)
        {
            string problem = WhyNot(kind, h);
            if (problem.Length > 0)
                return problem;
            var deed = new LifeDeed { Time = at ?? Now, Kind = HappenPrefix + kind, Who = h.Who ?? "", Detail = JsonConvert.SerializeObject(h) };
            if (at.HasValue && at.Value > Now)
            {
                _ruled.Coming.Add(new LifeRuleEvent { Time = at.Value, What = LaterHappening, Json = JsonConvert.SerializeObject(deed) });
                _queue.Add((at.Value, RulesDue));
            }
            else
                HappenNow(deed, Now);
            return "";
        }

        void RuleNote(double t, string text)
        {
            if (_ruled.Notes.Count >= 2000)
                _ruled.Notes.RemoveRange(0, 500);
            _ruled.Notes.Add(new LifeRuleEvent { Time = t, What = text });
        }

        /// <summary>What the god and his rules wrote in the town's log on a day.</summary>
        public IEnumerable<(double Time, string Text)> RuleNotes(int day) => _ruled.Notes.Where(n => DayOf(n.Time) == day).Select(n => (n.Time, n.What));

        Resident Someone(JToken who) => _byId[LifeHands.PersonId(this, LifeHands.Text(who))];

        /// <summary>The hands that act on the world directly (LifeHands): what each takes is in its errors.</summary>
        internal static readonly string[] RuleDoings = { "note", "go", "need", "feel", "dies", "leaves", "at", "change", "heat", "wet", "light" };

        internal JToken Do(string name, JArray a)
        {
            var first = a.Count > 0 ? a[0] : null;
            var o = first as JObject;
            JObject Table(string like) => o ?? throw new LuaSandbox.HostError("takes a table: world." + name + like);
            switch (name)
            {
                case "note":
                {
                    string text = LifeHands.Text(first);
                    if (text.Length == 0)
                        throw new LuaSandbox.HostError("what to write in the town's log, in words");
                    RuleNote(Now, text);
                    return null;
                }
                case "go":
                {
                    Table("{ who = ..., to = a place, doing = \"rest\", hours = 2 }");
                    LifeHands.Fields(o, "who", "to", "doing", "hours");
                    var r = Someone(o["who"]);
                    if (r.State.Person.Habit.Count == 0)
                        throw new LuaSandbox.HostError($"{Name(r.State.Person.Id)} only stands there: no day of their own to send them about in (world.place moves them)");
                    string to = LifeHands.Text(o["to"]);
                    r.Sent = to == "home" ? HomeOf(r.State.Person) : LifeHands.PlaceId(this, to);
                    r.SentDoing = LifeHands.Text(o["doing"]);
                    if (r.SentDoing.Length == 0)
                        r.SentDoing = "stand";
                    r.SentUntil = Now + Math.Max(.1, Math.Min(48, LifeHands.Number(o, "hours", 1))) * Hour;
                    if (!r.State.Walking)
                        Queue(r, Now);
                    return new JObject { ["who"] = r.State.Person.Id, ["to"] = r.Sent };
                }
                case "need":
                {
                    Table("{ who = ..., hungry = 1 }");
                    LifeHands.Fields(o, "who", "hungry", "tired", "lonely", "cold", "soaked", "mood");
                    var s = Someone(o["who"]).State;
                    double Held(string key, double now, double least = 0, double most = 1) => Math.Max(least, Math.Min(most, LifeHands.Number(o, key, now)));
                    s.Hunger = Held("hungry", s.Hunger);
                    s.Tired = Held("tired", s.Tired);
                    s.Lonely = Held("lonely", s.Lonely);
                    s.Cold = Held("cold", s.Cold, 0, 1.5);
                    s.Soaked = Held("soaked", s.Soaked);
                    s.Mood = Held("mood", s.Mood, -1);
                    return null;
                }
                case "feel":
                {
                    Table("{ who = ..., about = ..., by = -.3, why = \"...\" }");
                    LifeHands.Fields(o, "who", "about", "by", "why");
                    var r = Someone(o["who"]);
                    var about = Someone(o["about"]);
                    if (r == about)
                        throw new LuaSandbox.HostError("who and about are the same person");
                    string why = LifeHands.Text(o["why"]);
                    Nudge(r, about.State.Person.Id, Math.Max(-2, Math.Min(2, LifeHands.Number(o, "by", 0))), why.Length > 0 ? why : null);
                    return Math.Round(r.State.Close(about.State.Person.Id), 2);
                }
                case "dies":
                {
                    Table("{ who = ..., why = \"...\" }");
                    LifeHands.Fields(o, "who", "why");
                    string why = LifeHands.Text(o["why"]);
                    Die(Someone(o["who"]), why.Length > 0 ? why : Tongue.S("忽然倒下"), Now);
                    return null;
                }
                case "leaves":
                    Leave(Someone(first).State.Person.Id);
                    return null;
                case "at": return Here(first);
                case "change":
                {
                    Table("{ at = {x, y, z}, within = 2, from = \"wood\", into = \"ice\" }");
                    LifeHands.Fields(o, "at", "within", "from", "into");
                    Physics();
                    string from = LifeHands.Text(o["from"]), into = LifeHands.Text(o["into"]);
                    int f = from.Length == 0 ? -1 : MaterialOf(from), i = into.Length == 0 ? -1 : MaterialOf(into);
                    if (f >= 0 && !_cellGrid.Materials[f].Parts)
                        throw new LuaSandbox.HostError($"what is made of {from} is not taken apart here, so it cannot be changed bit by bit; it is once the world says it turns into something (world.matter{{ id = \"{from}\", becomes = … }})");
                    var p = PointOf(o["at"]);
                    _fireDeeds.Add(new LifeFireDeed { Time = Now, Change = true, X = p[0], Y = p[1], Z = p[2], Within = Math.Max(.5, Math.Min(60, LifeHands.Number(o, "within", 2))), From = f, Into = i });
                    FireAt(Now);
                    return null;
                }
                case "light":
                {
                    Physics();
                    var p = PointOf(o?["at"] ?? first);
                    _fireDeeds.Add(new LifeFireDeed { Time = Now, Light = true, X = p[0], Y = p[1], Z = p[2], Within = 3 });
                    FireAt(Now + FireTurn);
                    return null;
                }
                case "wet":
                {
                    Table("{ at = {x, y, z}, litres = 50 }");
                    LifeHands.Fields(o, "at", "litres");
                    Physics();
                    var p = PointOf(o["at"]);
                    _fireDeeds.Add(new LifeFireDeed { Time = Now, Douse = true, Point = true, X = p[0], Y = p[1], Z = p[2], Litres = Math.Max(0, Math.Min(100000, LifeHands.Number(o, "litres", 50))) });
                    FireAt(Now);
                    return null;
                }
                case "heat":
                {
                    Table("{ at = {x, y, z}, degrees = 200, hours = 1 }");
                    LifeHands.Fields(o, "at", "degrees", "hours");
                    Physics();
                    var p = PointOf(o["at"]);
                    if (o["degrees"] == null)
                        throw new LuaSandbox.HostError("degrees: how hot (or cold) it is kept there");
                    // (One point has one: a later one takes its place.)
                    _ruled.Heats.RemoveAll(h => Math.Abs(h.X - p[0]) < .5 && Math.Abs(h.Y - p[1]) < .5 && Math.Abs(h.Z - p[2]) < .5);
                    if (_ruled.Heats.Count >= 200)
                        throw new LuaSandbox.HostError("two hundred places are heated or cooled already");
                    _ruled.Heats.Add(new LifeRuleHeat
                    {
                        Id = "rule." + _ruled.Heated++, X = p[0], Y = p[1], Z = p[2], Toward = Math.Max(-200, Math.Min(3000, LifeHands.Number(o, "degrees", 0))),
                        Until = Now + Math.Max(.1, Math.Min(24 * 365, LifeHands.Number(o, "hours", 1))) * Hour,
                    });
                    return null;
                }
                default: throw new LuaSandbox.HostError("no such function");
            }
        }

        /// <summary>How thick one of the world's own drifts is about someone (at chest height where they are; 0: none).</summary>
        public double DriftOn(LifeState s, string id)
        {
            SettleHeat();
            if (_fire == null)
                return 0;
            var at = s.Where(Now);
            return _cellGrid.CellAt(at[0], at[1], at[2] + 1.2, out int x, out int y, out int z) ? _fire.DriftAt(id, x, y, z) : 0;
        }

        void Physics()
        {
            if (_fire == null)
                throw new LuaSandbox.HostError("this world has no physics yet (its scene is still being gone over)");
        }

        int MaterialOf(string name)
        {
            var table = _cellGrid.Materials;
            int i = table.IndexOf(name);
            if (i < 0 && table.All.FirstOrDefault(m => m.Name == name) is CellMaterial named)
                i = table.IndexOf(named.Id);
            return i > 0 ? i : throw new LuaSandbox.HostError($"no material \"{name}\"; there are {string.Join(", ", table.All.Skip(1).Select(m => m.Id))}");
        }

        // A point: {x, y, z}, where someone is, or a place.
        double[] PointOf(JToken at)
        {
            if (at is JArray p && p.Count >= 2)
                return new[] { (double)p[0], (double)p[1], p.Count > 2 ? (double)p[2] : 0 };
            string name = LifeHands.Text(at);
            if (name.Length == 0)
                throw new LuaSandbox.HostError("at = {x, y, z}, a place or a person");
            if (StateOf(name) is LifeState s || (s = People.FirstOrDefault(x => x.Person.Name == name)) != null)
                return s.Where(Now);
            return _town.Place(LifeHands.PlaceId(this, name)).At;
        }

        // What it is like at a point (at head height over it): degrees, smoke, wind, wet ground, what stands there.
        JObject Here(JToken at)
        {
            var p = PointOf(at is JObject o ? o["at"] ?? at : at);
            var here = new JObject { ["at"] = new JArray(p.Select(v => Math.Round(v, 1))) };
            double outdoors = OutdoorsAt(Now);
            if (_heat == null || !_cellGrid.CellAt(p[0], p[1], p[2] + 1, out int x, out int y, out int z))
            {
                if (!double.IsNaN(outdoors))
                    here["degrees"] = Math.Round(outdoors, 1);
                return here;
            }
            SettleHeat();
            here["degrees"] = Math.Round((double.IsNaN(outdoors) ? Mild : outdoors) + HeatRead(x, y, z), 1);
            here["open_sky"] = _cellGrid.SkyOver(x, y, z);
            if (_fire != null)
            {
                here["smoke"] = Math.Round(_fire.Smoke.At(x, y, z), 2);
                var parts = _fire.In(x, y, z).Concat(z > 0 ? _fire.In(x, y, z - 1) : new CellPart[0]).Where(q => q.Left > 0).ToList();
                if (parts.Count > 0)
                    here["made_of"] = new JArray(parts.Select(q => _cellGrid.Materials[q.Material].Id).Distinct());
                if (parts.Any(q => q.Burning))
                    here["burning"] = true;
                foreach (var d in _fire.Drifts)
                    here[d.Said.Id] = Math.Round(d.At(x, y, z), 2);
            }
            if (_wind != null)
                here["wind"] = Math.Round(_wind.SpeedAt(x, y, z), 1);
            if (_water != null)
            {
                here["puddle_mm"] = Math.Round(_water.StandingAt(x, y), 1);
                here["snow_mm"] = Math.Round(_water.SnowAt(x, y), 1);
            }
            return here;
        }

        // What was done to a point of the physics at this minute (FireDeedsDue).
        void PointDeed(LifeFireDeed d)
        {
            if (!_cellGrid.CellAt(d.X, d.Y, d.Z + .3, out int x, out int y, out int z))
                return;
            if (d.Douse)
            {
                double left = _fire.Douse(x, y, z, d.Litres);
                _water?.Pour(x, y, left / (_cellGrid.Size * _cellGrid.Size));
                return;
            }
            double r = d.Within / _cellGrid.Size;
            IEnumerable<CellPart> Around()
            {
                int n = (int)Math.Ceiling(r);
                var seen = new HashSet<int>();
                for (int k = z - n; k <= z + n; ++k)
                    for (int j = y - n; j <= y + n; ++j)
                        for (int i = x - n; i <= x + n; ++i)
                            if ((i - x) * (i - x) + (j - y) * (j - y) + (k - z) * (k - z) <= r * r + .5)
                                foreach (var p in _fire.In(i, j, k))
                                    if (p.Left > 0 && seen.Add(p.Id))
                                        yield return p;
            }
            if (d.Light)
            {
                var near = Around().Where(p => !p.Burning && _cellGrid.Materials[p.Material].Burns)
                    .OrderBy(p => (p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y) + (p.Z - z) * (p.Z - z)).ThenBy(p => p.Id).FirstOrDefault();
                if (near != null)
                    _fire.Light(near.Id);
                return;
            }
            foreach (var p in Around().Where(p => d.From < 0 || p.Material == d.From).OrderBy(p => p.Id).ToList())
                if (p.Material != d.Into)
                    _fire.Become(p, d.Into);
        }

        // The places the rules keep hot or cold, set on the heat before a step of it; those whose time is up let go.
        void RuleHeats(double t)
        {
            if (_ruled.Heats.Count == 0 || _heat == null)
                return;
            double outdoors = OutdoorsAt(t);
            if (double.IsNaN(outdoors))
                outdoors = Mild;
            for (int i = 0; i < _ruled.Heats.Count; ++i)
            {
                var h = _ruled.Heats[i];
                if (!_cellGrid.CellAt(h.X, h.Y, h.Z + .3, out int x, out int y, out int z))
                    continue;
                if (h.Until <= t)
                {
                    _heat.SetFlame(h.Id, x, y, z, 0, 0);
                    _ruled.Heats.RemoveAt(i--);
                }
                else
                    _heat.SetFlame(h.Id, x, y, z, .05, h.Toward - outdoors);
            }
        }
    }
}
