using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GenerationGame.WorldCells;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>One number the world runs by (Docs/GodChat_Plan_20261218.md 6.1): its name, what it is when nothing is said, the range that makes sense, what it governs.</summary>
    public sealed class LifeLaw
    {
        public readonly string Name, Group, About;
        public readonly double Usual, Least, Most;
        internal readonly int Index;

        internal LifeLaw(int index, string group, string name, double usual, double least, double most, string about)
        {
            Index = index;
            Group = group;
            Name = name;
            Usual = usual;
            Least = least;
            Most = most;
            About = about;
        }

        public double Hold(double value) => double.IsNaN(value) ? Usual : Math.Max(Least, Math.Min(Most, value));
    }

    /// <summary>
    /// What the god has said of the light and the seasons (world.time), over what the scene and the town's calendar have: nothing said,
    /// both are as they were made. Part of the rules (rules.json, "time"), so it is kept, and taken back, with them.
    /// </summary>
    public sealed class LifeTimeSaid
    {
        /// <summary>Day and night go by the clock, whatever the scene was built with.</summary>
        public bool LightRuns;
        /// <summary>The hour the light stands at whatever the clock says (0 to 24); NaN: it does not stand. (The people keep their hours.)</summary>
        public double LightAt = double.NaN;
        /// <summary>The season it was made (0 spring .. 3 winter) from day SeasonFrom on (0 the first); -1: the calendar's.</summary>
        public int Season = -1;
        public long SeasonFrom;
        /// <summary>It stays that season; else the year goes on from it.</summary>
        public bool SeasonStays;
        /// <summary>How many days a season has from there; 0: as the calendar says, seven without one.</summary>
        public int SeasonDays;

        public bool Light => LightRuns || !double.IsNaN(LightAt);
        public bool Any => Light || Season >= 0;

        internal JObject Json()
        {
            var o = new JObject();
            if (LightRuns)
                o["light"] = "runs";
            else if (!double.IsNaN(LightAt))
                o["light"] = LightAt;
            if (Season >= 0)
            {
                o["season"] = LifeWorld.SeasonIds[Season];
                o["season_from"] = SeasonFrom;
                if (SeasonStays)
                    o["season_stays"] = true;
                if (SeasonDays > 0)
                    o["season_days"] = SeasonDays;
            }
            return o;
        }

        internal static LifeTimeSaid Of(JObject o)
        {
            double Number(string key, double otherwise) => o[key]?.Type == JTokenType.Integer || o[key]?.Type == JTokenType.Float ? (double)o[key] : otherwise;
            double at = Number("light", double.NaN);
            return new LifeTimeSaid
            {
                LightRuns = o["light"]?.Type == JTokenType.String && (string)o["light"] == "runs", LightAt = double.IsNaN(at) ? at : (at % 24 + 24) % 24,
                Season = Array.IndexOf(LifeWorld.SeasonIds, o["season"]?.Type == JTokenType.String ? (string)o["season"] : ""), SeasonFrom = (long)Number("season_from", 0),
                SeasonStays = o["season_stays"]?.Type == JTokenType.Boolean && (bool)o["season_stays"], SeasonDays = (int)Math.Max(0, Math.Min(365, Number("season_days", 0))),
            };
        }
    }

    /// <summary>
    /// A world's own rules as far as they are numbers (Docs/GodChat_Plan_20261218.md 6.1, 6.2): the laws the program runs by, each its
    /// usual one unless this world says otherwise, and what this world says of its materials (what burns and how, what turns into what).
    /// They are code, not state: life/rules.json, only what differs. Nothing is refused: a number out of range is held to it, and the notes say
    /// so. Part of the town's code (LifeTown.Rules), so every world made of a town runs by them.
    /// </summary>
    public sealed class LifeRules
    {
        public const string FileName = "rules.json", CodeName = "rules.lua";

        /// <summary>The rules the god has made up himself, with a when and a then (rules.lua, LifeRuleRun); "" for none.</summary>
        public string Code = "";

        static readonly List<LifeLaw> Table = new List<LifeLaw>();

        static LifeLaw Law(string group, string name, double usual, double least, double most, string about)
        {
            var law = new LifeLaw(Table.Count, group, name, usual, least, most, about);
            Table.Add(law);
            return law;
        }

        // Fire.
        public static readonly LifeLaw WoodMinutes = Law("fire", "wood_minutes", 25, 1, 5000, "minutes a dry piece of wood burns before it is gone (everything else in proportion), as hot meanwhile; how fast a fire spreads from piece to piece is fire_grows");
        public static readonly LifeLaw Flame = Law("fire", "flame", 900, 40, 3000, "how hot a flame is, degrees; under what a thing catches at, fire no longer spreads to it");
        public static readonly LifeLaw FireHeat = Law("fire", "fire_heat", 1, 0, 10, "how much heat burning gives, times the usual");
        public static readonly LifeLaw FireGrows = Law("fire", "fire_grows", 4, .1, 2000, "minutes a fire takes to grow from where it caught over a whole piece of wood");
        public static readonly LifeLaw Sparks = Law("fire", "sparks", 6, 0, 200, "sparks a kilogram burning throws in a wind (0: none fly)");
        public static readonly LifeLaw RainWets = Law("fire", "rain_wets", 2, 0, 50, "how fast rain soaks what stands out in it");
        // Warmth.
        public static readonly LifeLaw Warmer = Law("warmth", "warmer", 0, -80, 80, "degrees the whole world is warmer than its seasons (less than 0: colder)");
        public static readonly LifeLaw HeatSpreads = Law("warmth", "heat_spreads", 1, .05, 10, "how fast warmth spreads through still air and walls, times the usual");
        public static readonly LifeLaw HeatRises = Law("warmth", "heat_rises", 1, -3, 3, "how strongly warm air rises, times the usual (0: not at all; less than 0: it sinks)");
        public static readonly LifeLaw SkyTakes = Law("warmth", "sky_takes", 1, 0, 20, "how fast what is under the open sky gives its warmth up, times the usual");
        public static readonly LifeLaw Draught = Law("warmth", "draught", 1, 0, 5, "how much warmth a wind through open doors carries out, times the usual");
        // Smoke.
        public static readonly LifeLaw SmokeAmount = Law("smoke", "smoke_amount", 1, 0, 20, "how much smoke burning gives, times the usual");
        public static readonly LifeLaw SmokeThins = Law("smoke", "smoke_thins", 1, .02, 20, "how fast smoke thins out and is gone, times the usual");
        public static readonly LifeLaw SmokeRises = Law("smoke", "smoke_rises", 1, -3, 3, "how fast smoke goes up, times the usual (0: it stays at its height; less than 0: it sinks)");
        // Water.
        public static readonly LifeLaw RainMm = Law("water", "rain_mm", 4, 0, 200, "millimetres of water an hour of steady rain brings");
        public static readonly LifeLaw GroundDrinks = Law("water", "ground_drinks", 1, 0, 20, "how much water the ground and roofs take up and let sink away, times the usual (0: it all stands)");
        public static readonly LifeLaw Dries = Law("water", "dries", 1, 0, 50, "how fast wet things and puddles dry, times the usual");
        public static readonly LifeLaw SnowMm = Law("water", "snow_mm", 1.5, 0, 100, "millimetres of water an hour of steady snow lays (as snow about ten times as deep)");
        public static readonly LifeLaw SnowMelts = Law("water", "snow_melts", 1, 0, 50, "how fast snow melts when it is warm enough, times the usual (0: never)");
        public static readonly LifeLaw WaterRuns = Law("water", "water_runs", 1, -2, 2, "which way and how readily water runs: 1 downhill as usual, 0 it stays where it fell, less than 0 uphill");
        // People.
        public static readonly LifeLaw HearthFire = Law("people", "hearth_fire", .4, 0, 5, "how big a fire people keep in a hearth");
        public static readonly LifeLaw WoodAnHour = Law("people", "wood_an_hour", .5, 0, 20, "bundles of firewood a hearth burns an hour");
        public static readonly LifeLaw ColdBelow = Law("people", "cold_below", 10, -60, 40, "people in summer clothes get cold below this, degrees (they dress warmer in a colder season)");
        public static readonly LifeLaw WetChills = Law("people", "wet_chills", 7, 0, 40, "degrees colder someone wet through feels");
        public static readonly LifeLaw Hungers = Law("people", "hungers", 1, 0, 10, "how fast people get hungry, times the usual (0: never)");
        public static readonly LifeLaw Tires = Law("people", "tires", 1, 0, 10, "how fast people get tired, times the usual (0: never)");
        public static readonly LifeLaw Lonely = Law("people", "lonely", 1, 0, 10, "how fast people get lonely, times the usual");
        public static readonly LifeLaw TempersCool = Law("people", "tempers_cool", 1, 0, 20, "how fast a mood, good or bad, passes off, times the usual (0: never)");
        public static readonly LifeLaw Wrongs = Law("people", "wrongs", 1, 0, 20, "how readily people steal, cheat, tell tales and pay each other back, times the usual (0: nobody does)");
        public static readonly LifeLaw Bucket = Law("people", "bucket_litres", 12, 0, 2000, "litres in a bucket thrown on a fire");
        public static readonly LifeLaw ShoutReach = Law("people", "shout_reach", 40, 0, 2000, "metres off that shouting about a fire wakes a sleeper");
        public static readonly LifeLaw WatchReach = Law("people", "watch_reach", 60, 0, 2000, "metres off that people come from to watch a fire");
        public static readonly LifeLaw WatchShare = Law("people", "watch_share", .6, 0, 1, "the share of people near a fire who come to watch");

        // Life.
        // Being born, ageing, falling ill (in a town whose people have ages: LifeAges).
        public static readonly LifeLaw Fertile = Law("lives", "fertile", 1, 0, 20, "how readily couples have children, times the usual (0: none are born)");
        public static readonly LifeLaw Catching = Law("lives", "catching", 1, 0, 50, "how readily illness comes and passes from one to another, times the usual (0: nobody falls ill)");
        public static readonly LifeLaw IllnessHarm = Law("lives", "illness_harm", 1, 0, 20, "how much of one's strength an illness takes, times the usual (0: nobody dies of one)");
        public static readonly LifeLaw OldFail = Law("lives", "old_fail", 1, 0, 20, "how fast strength fails with age, times the usual (0: nobody dies of old age)");
        public static readonly LifeLaw GrassGrows = Law("life", "grass_grows", 1, 0, 50, "how fast grass grows, times the usual (0: it does not)");
        public static readonly LifeLaw WildBreeds = Law("life", "wild_breeds", 1, 0, 50, "how many young what is wild and only counted has (fish, rabbits, rats), times the usual");
        public static readonly LifeLaw WildMuch = Law("life", "wild_much", 1, 0, 20, "how many of the wild ones the land and the sea hold, times the usual");

        // Nature (LifeNature, LifeSeen).
        public static readonly LifeLaw Gravity = Law("nature", "gravity", 1, 0, 5, "how heavy everything is, times the usual: how far one jumps, how fast things fall, what a machine has to lift and carry");
        public static readonly LifeLaw Reveals = Law("nature", "reveals", 1, 0, 1000, "how readily nature shows people what they do not know of it, times the usual (0: nobody comes upon anything new by chance)");

        /// <summary>Every law there is, in groups.</summary>
        public static IReadOnlyList<LifeLaw> Laws => Table;

        public static LifeLaw Named(string name) => Table.FirstOrDefault(l => l.Name == name);

        /// <summary>The rules of a world that says nothing.</summary>
        public static readonly LifeRules Usual = new LifeRules();

        readonly double[] _values = Table.Select(l => l.Usual).ToArray();

        /// <summary>What this world says of its materials, in the order said (CellMaterials.World): over the common ones and those its scene has made.</summary>
        public readonly List<CellMaterialSaid> Matters = new List<CellMaterialSaid>();

        /// <summary>What drifts in this world's air besides smoke (Docs/GodChat_Plan_20261218.md 6.4), at most MostDrifts.</summary>
        public readonly List<CellDriftSaid> Drifts = new List<CellDriftSaid>();
        public const int MostDrifts = 3;

        /// <summary>What this world says of its kinds of animals, over the common ones and the town's code (LifeSpecies.With), by id: only what is said.</summary>
        public readonly SortedDictionary<string, JObject> Species = new SortedDictionary<string, JObject>(StringComparer.Ordinal);

        /// <summary>The same of its kinds of vehicles (LifeVehicleKind.With), by id.</summary>
        public readonly SortedDictionary<string, JObject> Vehicles = new SortedDictionary<string, JObject>(StringComparer.Ordinal);
        /// <summary>What this world says of illnesses, over the common ones and the town's code (LifeIllness.Made), by id: only what is said.</summary>
        public readonly SortedDictionary<string, JObject> Illnesses = new SortedDictionary<string, JObject>(StringComparer.Ordinal);

        /// <summary>The same of its kinds of things one could pick up (LifeHandleKind.With), by id.</summary>
        public readonly SortedDictionary<string, JObject> Handles = new SortedDictionary<string, JObject>(StringComparer.Ordinal);

        /// <summary>What the god says of this world's nature, over what the town's code says (NatureSaid; null: nothing); and of its grounds (LifeDeposit.Made), by id.</summary>
        public JObject Nature;
        public readonly SortedDictionary<string, JObject> Grounds = new SortedDictionary<string, JObject>(StringComparer.Ordinal);

        /// <summary>What the god has said of the light and the seasons (never null).</summary>
        public LifeTimeSaid Time = new LifeTimeSaid();

        /// <summary>What was changed while reading it, said back to whoever wrote it.</summary>
        public readonly List<string> Notes = new List<string>();

        public double this[LifeLaw law] => _values[law.Index];

        /// <summary>Whether this law is other than usual here.</summary>
        public bool Changed(LifeLaw law) => _values[law.Index] != law.Usual;

        /// <summary>Whether its numbers and materials are as usual (its light and seasons, and the rules in its code, apart).</summary>
        public bool Same => Matters.Count == 0 && Drifts.Count == 0 && Table.All(l => !Changed(l));

        /// <summary>Whether there is anything to keep in its file (rules.json).</summary>
        public bool Says => !Same || Time.Any || Species.Count > 0 || Vehicles.Count > 0 || Handles.Count > 0 || Illnesses.Count > 0 || Nature != null || Grounds.Count > 0;

        /// <summary>Sets a law, held to its range; the value used.</summary>
        public double Set(LifeLaw law, double value) => _values[law.Index] = law.Hold(value);

        public LifeRules Copy()
        {
            var copy = Read(Write());
            copy.Code = Code;
            return copy;
        }

        // ---- what they mean to the physics ----

        /// <summary>The heat's numbers as these rules have them, into `o` (the way it is worked out stays as it is).</summary>
        public CellHeatOptions Into(CellHeatOptions o)
        {
            var usual = new CellHeatOptions();
            o.Mixing = usual.Mixing * this[HeatSpreads];
            // (At 0 warm air goes up as down: the same through a face either way.)
            double rises = this[HeatRises];
            o.Rise = 1 + (usual.Rise - 1) * Math.Abs(rises);
            o.Lift = usual.Lift * Math.Abs(rises);
            o.Sinks = rises < 0;
            o.SkyLoss = usual.SkyLoss * this[SkyTakes];
            o.Draught = usual.Draught * this[Draught];
            return o;
        }

        public CellFireOptions Into(CellFireOptions o)
        {
            var usual = new CellFireOptions();
            o.WoodMinutes = this[WoodMinutes];
            o.Flame = this[Flame];
            // (Burning longer it burns as hot: how long and how fiercely are two things. The smoke too.)
            o.HeatPerKilogram = usual.HeatPerKilogram * this[FireHeat] * (this[WoodMinutes] / usual.WoodMinutes);
            o.Grows = this[FireGrows];
            o.SparksPerKilogram = this[Sparks];
            o.RainWets = this[RainWets];
            o.Dries = this[Dries];
            o.Drifts = Drifts.Select(d => d.Copy()).ToList();
            if (Drifts.Count > 0)
                o.RuleOf = code => new LifeDriftRule(code);
            return o;
        }

        public CellSmokeOptions Into(CellSmokeOptions o)
        {
            var usual = new CellSmokeOptions();
            double rises = Math.Abs(this[SmokeRises]), thins = this[SmokeThins];
            o.PerKilogram = usual.PerKilogram * this[SmokeAmount] * (this[WoodMinutes] / new CellFireOptions().WoodMinutes);
            o.Rise = usual.Rise * rises;
            o.RiseInTheOpen = usual.RiseInTheOpen * rises;
            o.Sinks = this[SmokeRises] < 0;
            o.SkyLoss = usual.SkyLoss * thins;
            o.IndoorLoss = usual.IndoorLoss * thins;
            o.WindMixes = usual.WindMixes * thins;
            return o;
        }

        public CellWaterOptions Into(CellWaterOptions o)
        {
            var usual = new CellWaterOptions();
            double drinks = this[GroundDrinks], dries = this[Dries];
            o.RainMm = this[RainMm];
            o.HoldMm = usual.HoldMm * drinks;
            o.SeepMm = usual.SeepMm * drinks;
            o.SinksMm = usual.SinksMm * drinks;
            o.DrainMm = usual.DrainMm * Math.Min(1, drinks);
            o.DryMm = usual.DryMm * dries;
            o.SnowMm = this[SnowMm];
            o.MeltMm = usual.MeltMm * this[SnowMelts];
            o.Flow = usual.Flow * Math.Abs(this[WaterRuns]);
            o.Uphill = this[WaterRuns] < 0;
            return o;
        }

        /// <summary>
        /// The materials of a scene: the common ones, those its building made (its matters.json: each only what it is like), then what
        /// the world's rules say of any of them.
        /// </summary>
        public CellMaterials Materials(string mattersJson)
        {
            var table = CellMaterials.World(MadeBy(mattersJson).Concat(Matters));
            // Cells cut by what these rules say are not those cut without them (SceneCells.Print).
            if (Matters.Count > 0)
                table.CutBy = table.CutKey();
            return table;
        }

        /// <summary>The rules kept in a life folder; the usual ones when it has none. (A file that does not read: the usual ones, and why in the notes.)</summary>
        public static LifeRules Of(string lifeFolder)
        {
            string file = System.IO.Path.Combine(lifeFolder, FileName), code = System.IO.Path.Combine(lifeFolder, CodeName);
            string own = System.IO.File.Exists(code) ? System.IO.File.ReadAllText(code, System.Text.Encoding.UTF8).Replace("\r\n", "\n") : "";
            if (!System.IO.File.Exists(file) && own.Trim().Length == 0)
                return Usual;
            LifeRules rules;
            try
            {
                rules = Read(System.IO.File.Exists(file) ? System.IO.File.ReadAllText(file, System.Text.Encoding.UTF8) : "");
            }
            catch (Exception e) when (e is Newtonsoft.Json.JsonException || e is FormatException)
            {
                rules = new LifeRules();
                rules.Notes.Add(FileName + " does not read: " + e.Message);
            }
            rules.Code = own.Trim().Length == 0 ? "" : own;
            return rules;
        }

        /// <summary>
        /// The materials a scene's builder made, as its matters.json names them: a list of { id, name, like, about }. What they do in
        /// the world (what they catch at, what they turn into) is the world's rules', not the builder's.
        /// </summary>
        public static List<CellMaterialSaid> MadeBy(string json) => Items(json).Select(item => new CellMaterialSaid
        {
            Id = Word(item["id"]), Name = Word(item["name"]), Like = Word(item["like"]), About = Word(item["about"]),
        }).ToList();

        static IEnumerable<JObject> Items(string json) => (JToken.Parse(string.IsNullOrWhiteSpace(json) ? "[]" : json) as JArray ?? new JArray()).OfType<JObject>();
        static string Word(JToken t) => t != null && t.Type == JTokenType.String ? ((string)t).Trim() : "";

        // ---- written and read ----

        public string Write() => Written(true);

        /// <summary>The rules its physics goes by, written: without what is said of the light and the seasons, which changes nothing it is cut or worked out with.</summary>
        public string Physics() => Written(false);

        string Written(bool time)
        {
            var o = new JObject();
            var laws = new JObject();
            foreach (var law in Table.Where(Changed))
                laws[law.Name] = this[law];
            if (laws.Count > 0)
                o["laws"] = laws;
            if (Matters.Count > 0)
                o["matters"] = new JArray(Matters.Select(m => (JToken)MatterJson(m)));
            if (Drifts.Count > 0)
                o["drifts"] = new JArray(Drifts.Select(d => (JToken)DriftJson(d)));
            if (time && Species.Count > 0)
                o["species"] = new JObject(Species.Select(x => new JProperty(x.Key, x.Value.DeepClone())));
            if (time && Vehicles.Count > 0)
                o["vehicles"] = new JObject(Vehicles.Select(x => new JProperty(x.Key, x.Value.DeepClone())));
            if (time && Handles.Count > 0)
                o["handles"] = new JObject(Handles.Select(x => new JProperty(x.Key, x.Value.DeepClone())));
            if (time && Illnesses.Count > 0)
                o["illnesses"] = new JObject(Illnesses.Select(x => new JProperty(x.Key, x.Value.DeepClone())));
            if (time && Nature != null)
                o["nature"] = Nature.DeepClone();
            if (time && Grounds.Count > 0)
                o["grounds"] = new JObject(Grounds.Select(x => new JProperty(x.Key, x.Value.DeepClone())));
            if (time && Time.Any)
                o["time"] = Time.Json();
            return o.ToString(Newtonsoft.Json.Formatting.Indented) + "\n";
        }

        /// <summary>The rules a file says; unusual words in it are passed over, and said in the notes.</summary>
        public static LifeRules Read(string json)
        {
            var rules = new LifeRules();
            if (string.IsNullOrWhiteSpace(json))
                return rules;
            if (!(JToken.Parse(json) is JObject o))
                throw new FormatException("rules.json is { laws = {…}, matters = […] }");
            if (o["laws"] is JObject laws)
                foreach (var p in laws.Properties())
                    rules.SetLaw(p.Name, p.Value);
            if (o["matters"] is JArray matters)
                foreach (var item in matters.OfType<JObject>())
                    rules.SetMatter(item);
            if (o["drifts"] is JArray drifts)
                foreach (var item in drifts.OfType<JObject>())
                    rules.SetDrift(item);
            if (o["species"] is JObject species)
                foreach (var p in species.Properties())
                    if (p.Value is JObject of)
                        rules.SetSpecies(p.Name, of);
            if (o["vehicles"] is JObject vehicles)
                foreach (var p in vehicles.Properties())
                    if (p.Value is JObject of)
                        rules.SetVehicle(p.Name, of);
            if (o["handles"] is JObject handles)
                foreach (var p in handles.Properties())
                    if (p.Value is JObject of)
                        rules.SetHandle(p.Name, of);
            if (o["illnesses"] is JObject illnesses)
                foreach (var p in illnesses.Properties())
                    if (p.Value is JObject of)
                        rules.SetIllness(p.Name, of);
            if (o["nature"] is JObject nature)
                rules.Nature = nature;
            if (o["grounds"] is JObject grounds)
                foreach (var p in grounds.Properties())
                    if (p.Value is JObject of)
                        rules.Grounds[p.Name] = of;
            if (o["time"] is JObject said)
                rules.Time = LifeTimeSaid.Of(said);
            return rules;
        }

        /// <summary>
        /// What is said of a kind of animal, over what was said of it before (a field said "usual" or nothing: as the town's code or the
        /// program has it; no fields: all of it). What is wrong with it, or "" (then it is kept).
        /// </summary>
        public string SetSpecies(string id, JObject said)
        {
            if (string.IsNullOrWhiteSpace(id))
                return "which species? an id is wanted: { id = \"cat\", ... }";
            var now = Species.TryGetValue(id, out var was) ? (JObject)was.DeepClone() : new JObject();
            foreach (var p in said.Properties().Where(p => p.Name != "id"))
                if (p.Value.Type == JTokenType.Null || p.Value.Type == JTokenType.String && Word(p.Value) == "usual")
                    now.Remove(p.Name);
                else
                    now[p.Name] = p.Value.DeepClone();
            try
            {
                // (Like another that only the town's code knows: taken on trust here, looked up when it is used.)
                var notes = new List<string>();
                LifeSpecies.Made(id, new[] { now }, other => LifeSpecies.CommonOf(other) ?? new LifeSpecies { Id = other }, notes);
                foreach (string note in notes)
                    Notes.Add(note);
            }
            catch (FormatException e)
            {
                return e.Message;
            }
            string decides = now["decides"]?.Type == JTokenType.String ? (string)now["decides"] : "";
            if (decides.Length > 0 && LifeDecide.Problem(decides) is string problem && problem.Length > 0)
                return "decides: " + problem;
            string spreads = now["spreads"]?.Type == JTokenType.String ? (string)now["spreads"] : "";
            if (spreads.Length > 0 && LifeSpreadRule.Problem(spreads) is string wrong && wrong.Length > 0)
                return "spreads: " + wrong;
            if (now.Count == 0)
                Species.Remove(id);
            else
                Species[id] = now;
            return "";
        }

        /// <summary>What is said of a kind of vehicle, over what was said before (as SetSpecies). What is wrong with it, or "".</summary>
        public string SetVehicle(string id, JObject said)
        {
            if (string.IsNullOrWhiteSpace(id))
                return "which vehicle? an id is wanted: { id = \"bicycle\", speed = 9 }";
            var now = Vehicles.TryGetValue(id, out var was) ? (JObject)was.DeepClone() : new JObject();
            foreach (var p in said.Properties().Where(p => p.Name != "id"))
                if (p.Value.Type == JTokenType.Null || p.Value.Type == JTokenType.String && Word(p.Value) == "usual")
                    now.Remove(p.Name);
                else
                    now[p.Name] = p.Value.DeepClone();
            try
            {
                var notes = new List<string>();
                LifeVehicleKind.Made(id, new[] { now }, other => LifeVehicleKind.CommonOf(other) ?? new LifeVehicleKind { Id = other }, notes);
                foreach (string note in notes)
                    Notes.Add(note);
            }
            catch (FormatException e)
            {
                return e.Message;
            }
            if (now.Count == 0)
                Vehicles.Remove(id);
            else
                Vehicles[id] = now;
            return "";
        }

        /// <summary>What is said of nature, over what was said before (NatureSaid.Over; an empty table: nothing of it is said any more). What is wrong with it, or "".</summary>
        public string SetNature(JObject said, JObject code)
        {
            var now = said.HasValues ? GenerationGame.WorldMachines.NatureSaid.Over(Nature, said) : null;
            try
            {
                foreach (string note in GenerationGame.WorldMachines.NatureSaid.Made(GenerationGame.WorldMachines.NatureSaid.Over(code, now), LifeNatureCode.Rule).Notes)
                    Notes.Add(note);
            }
            catch (FormatException e)
            {
                return e.Message;
            }
            Nature = now;
            return "";
        }

        /// <summary>What is said of a piece of ground, over what was said before. What is wrong with it, or "".</summary>
        public string SetGround(string id, JObject said, LifeTown town)
        {
            if (string.IsNullOrWhiteSpace(id))
                return "which ground? an id is wanted: { id = \"seam\", goods = \"coal\", point = {x, y, z} }";
            var now = Grounds.TryGetValue(id, out var was) ? (JObject)was.DeepClone() : new JObject();
            foreach (var p in said.Properties().Where(p => p.Name != "id"))
                now[p.Name] = p.Value.DeepClone();
            try
            {
                LifeDeposit.Made(id, new[] { town.GroundsSaid.TryGetValue(id, out var code) ? code : null, now }, town);
            }
            catch (FormatException e)
            {
                return e.Message;
            }
            Grounds[id] = now;
            return "";
        }

        /// <summary>What is said of an illness, over what was said before (as SetVehicle). What is wrong with it, or "".</summary>
        public string SetIllness(string id, JObject said)
        {
            if (string.IsNullOrWhiteSpace(id))
                return "which illness? an id is wanted: { id = \"pox\", spread = .03, days = { 6, 10 }, harm = .1 }";
            var now = Illnesses.TryGetValue(id, out var was) ? (JObject)was.DeepClone() : new JObject();
            foreach (var p in said.Properties().Where(p => p.Name != "id"))
                if (p.Value.Type == JTokenType.Null || p.Value.Type == JTokenType.String && Word(p.Value) == "usual")
                    now.Remove(p.Name);
                else
                    now[p.Name] = p.Value.DeepClone();
            try
            {
                LifeIllness.Made(id, new[] { now }, other => LifeIllness.CommonOf(other) ?? new LifeIllness { Id = other });
            }
            catch (FormatException e)
            {
                return e.Message;
            }
            if (now.Count == 0)
                Illnesses.Remove(id);
            else
                Illnesses[id] = now;
            return "";
        }

        /// <summary>What is said of a kind of thing one could pick up, over what was said before (as SetVehicle). What is wrong with it, or "".</summary>
        public string SetHandle(string id, JObject said)
        {
            if (string.IsNullOrWhiteSpace(id))
                return "which thing? an id is wanted: { id = \"mug\", uses = { \"take\", \"drink\", \"smash\" } }";
            var now = Handles.TryGetValue(id, out var was) ? (JObject)was.DeepClone() : new JObject();
            foreach (var p in said.Properties().Where(p => p.Name != "id"))
                if (p.Value.Type == JTokenType.Null || p.Value.Type == JTokenType.String && Word(p.Value) == "usual")
                    now.Remove(p.Name);
                else
                    now[p.Name] = p.Value.DeepClone();
            try
            {
                var notes = new List<string>();
                LifeHandleKind.Made(id, new[] { now }, other => LifeHandleKind.CommonOf(other) ?? new LifeHandleKind { Id = other }, notes);
                foreach (string note in notes)
                    Notes.Add(note);
            }
            catch (FormatException e)
            {
                return e.Message;
            }
            if (now.Count == 0)
                Handles.Remove(id);
            else
                Handles[id] = now;
            return "";
        }

        static string Show(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

        /// <summary>Sets a law by its name ("usual" or nothing puts it back); false when there is none of it. What is out of its range is in the notes.</summary>
        public bool SetLaw(string name, JToken value)
        {
            var law = Named(name);
            if (law == null)
            {
                Notes.Add("no law \"" + name + "\"; left out");
                return false;
            }
            double v = value == null || value.Type == JTokenType.Null || value.Type == JTokenType.String && Word(value) == "usual" ? law.Usual
                : value.Type == JTokenType.Integer || value.Type == JTokenType.Float ? (double)value : double.NaN;
            if (double.IsNaN(v))
            {
                Notes.Add(name + " is a number (or \"usual\"); left as it was");
                return true;
            }
            if (Set(law, v) != v)
                Notes.Add($"{name} {Show(v)} is out of {Show(law.Least)}..{Show(law.Most)}; {Show(this[law])} is used");
            return true;
        }

        /// <summary>
        /// What is said of a material, over what was said of it before (by its id): { id, name, like, about, any of its properties by
        /// name, becomes = [ { when, threshold, beside, into } ] }.
        /// </summary>
        public CellMaterialSaid SetMatter(JObject item)
        {
            string id = Word(item["id"]);
            if (id.Length == 0)
            {
                Notes.Add("a material without an id was left out");
                return null;
            }
            var m = Matters.FirstOrDefault(x => x.Id == id);
            if (m == null)
                Matters.Add(m = new CellMaterialSaid { Id = id });
            foreach (var p in item.Properties())
                switch (p.Name)
                {
                    case "id": break;
                    case "name": m.Name = Word(p.Value); break;
                    case "like": m.Like = Word(p.Value); break;
                    case "about": m.About = Word(p.Value); break;
                    case "becomes":
                        m.Becomes = new List<CellBecomes>();
                        foreach (var b in (p.Value is JArray list ? list : new JArray(p.Value)).OfType<JObject>())
                        {
                            string when = Word(b["when"]);
                            if (!Enum.TryParse(when, true, out CellChange change) || !Enum.IsDefined(typeof(CellChange), change) || int.TryParse(when, out _))
                            {
                                Notes.Add($"{id} becomes: when is one of {string.Join(", ", Enum.GetNames(typeof(CellChange)).Select(n => n.ToLowerInvariant()))}, not \"{when}\"; left out");
                                continue;
                            }
                            m.Becomes.Add(new CellBecomes
                            {
                                When = change, Threshold = b["threshold"]?.Type == JTokenType.Integer || b["threshold"]?.Type == JTokenType.Float ? (double)b["threshold"] : 0,
                                Beside = Word(b["beside"]), Into = Word(b["into"]),
                            });
                        }
                        break;
                    default:
                        if (CellProperty.Named(p.Name) == null)
                            Notes.Add($"{id}: \"{p.Name}\" is not a property ({string.Join(", ", CellProperty.All.Select(q => q.Name))}); left out");
                        else if (p.Value.Type == JTokenType.Integer || p.Value.Type == JTokenType.Float)
                            m.Values[p.Name] = (double)p.Value;
                        else if (p.Value.Type == JTokenType.String && Word(p.Value) == "usual" || p.Value.Type == JTokenType.Null)
                            m.Values.Remove(p.Name);
                        break;
                }
            return m;
        }

        static double Num(JToken t, double otherwise) => t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) ? (double)t : otherwise;

        /// <summary>
        /// Something of the world's own that drifts in its air, over what was said of it before (by its id): { id, name, colour = {r, g, b},
        /// from = materials, at = points, when, much, rises, spreads, carried, hours, degrees }; { id, gone = true } takes it away. "" or why it is not taken.
        /// </summary>
        public string SetDrift(JObject item)
        {
            string id = Word(item["id"]);
            if (id.Length == 0)
                return "id: what to call it by";
            var d = Drifts.FirstOrDefault(x => x.Id == id);
            if (item["gone"]?.Type == JTokenType.Boolean && (bool)item["gone"])
            {
                if (d != null)
                    Drifts.Remove(d);
                return "";
            }
            if (d == null)
            {
                if (Drifts.Count >= MostDrifts)
                    return $"a world has at most {MostDrifts} of its own ({string.Join(", ", Drifts.Select(x => x.Id))}); one has to go first (gone = true)";
                Drifts.Add(d = new CellDriftSaid { Id = id, Name = id });
            }
            double Held(string key, double now, double least, double most)
            {
                double v = Num(item[key], now), held = Math.Max(least, Math.Min(most, v));
                if (held != v)
                    Notes.Add($"{id}: {key} {Show(v)} is out of {Show(least)}..{Show(most)}; {Show(held)} is used");
                return held;
            }
            if (Word(item["name"]).Length > 0)
                d.Name = Word(item["name"]);
            if (item["colour"] is JArray c && c.Count == 3)
            {
                d.R = Math.Max(0, Math.Min(1, Num(c[0], .8)));
                d.G = Math.Max(0, Math.Min(1, Num(c[1], .85)));
                d.B = Math.Max(0, Math.Min(1, Num(c[2], .9)));
            }
            if (item["from"] != null)
                d.From = (item["from"] is JArray many ? many : new JArray(item["from"])).Select(Word).Where(w => w.Length > 0).ToList();
            if (item["at"] is JArray at && at.Count > 0)
                d.At = (at[0] is JArray ? at.OfType<JArray>() : new[] { at }).Where(p => p.Count >= 3).Select(p => p.Take(3).Select(v => Num(v, 0)).ToArray()).ToList();
            if (item["when"] != null)
            {
                string when = Word(item["when"]);
                if (Enum.TryParse(when, true, out CellDriftWhen w) && Enum.IsDefined(typeof(CellDriftWhen), w) && !int.TryParse(when, out _))
                    d.When = w;
                else
                    Notes.Add($"{id}: when is one of {string.Join(", ", Enum.GetNames(typeof(CellDriftWhen)).Select(n => n.ToLowerInvariant()))}, not \"{when}\"; left as it was");
            }
            if (item["rule"] != null)
            {
                string rule = Word(item["rule"]), problem = rule.Length == 0 ? "" : LifeDriftRule.Problem(rule);
                if (problem.Length > 0)
                    return "its rule: " + problem;
                d.Rule = rule;
            }
            d.Much = Held("much", d.Much, .02, 1);
            d.Rises = Held("rises", d.Rises, -3, 3);
            d.Spreads = Held("spreads", d.Spreads, 0, 5);
            d.Reach = Held("reach", d.Reach, 0, 80);
            d.Carried = Held("carried", d.Carried, 0, 1);
            d.Hours = Held("hours", d.Hours, .1, 48);
            d.Degrees = Held("degrees", d.Degrees, -150, 500);
            return "";
        }

        public static JObject DriftJson(CellDriftSaid d)
        {
            var o = new JObject { ["id"] = d.Id, ["name"] = d.Name, ["colour"] = new JArray(d.R, d.G, d.B) };
            if (d.From.Count > 0)
                o["from"] = new JArray(d.From);
            if (d.At.Count > 0)
                o["at"] = new JArray(d.At.Select(p => (JToken)new JArray(p)));
            o["when"] = d.When.ToString().ToLowerInvariant();
            o["much"] = d.Much;
            o["rises"] = d.Rises;
            o["spreads"] = d.Spreads;
            o["reach"] = d.Reach;
            o["carried"] = d.Carried;
            o["hours"] = d.Hours;
            o["degrees"] = d.Degrees;
            if (d.Rule.Length > 0)
                o["rule"] = d.Rule;
            return o;
        }

        public static JObject MatterJson(CellMaterialSaid m)
        {
            var o = new JObject { ["id"] = m.Id };
            if (m.Name.Length > 0)
                o["name"] = m.Name;
            if (m.Like.Length > 0)
                o["like"] = m.Like;
            if (m.About.Length > 0)
                o["about"] = m.About;
            foreach (var v in m.Values)
                o[v.Key] = v.Value;
            if (m.Becomes != null)
                o["becomes"] = new JArray(m.Becomes.Select(b => (JToken)BecomesJson(b)));
            return o;
        }

        public static JObject BecomesJson(CellBecomes b)
        {
            var o = new JObject { ["when"] = b.When.ToString().ToLowerInvariant() };
            if (b.Threshold != 0)
                o["threshold"] = b.Threshold;
            if (b.Beside.Length > 0)
                o["beside"] = b.Beside;
            o["into"] = b.Into;
            return o;
        }
    }
}
