using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using GenerationGame.WorldCells;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Serialization;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// A field that is not part of a world's state: what is put back from elsewhere when a state is read (the town's code, the
    /// scene's cells, the walking mesh), what is worked out again from the rest (a cache), a log, or a hook to the program around.
    /// Every other field of the world's classes is saved (LifeStateJson), so a field added later is saved without anyone saying so.
    /// </summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class LifeNotSavedAttribute : Attribute
    {
    }

    /// <summary>
    /// The state of a world as text (Docs/WorldSave_Plan_20261211.md 4, 5): every field of the classes of the residents' world and
    /// their minds, public or not, by its name, but those marked LifeNotSaved; objects held in two places written once and referred
    /// to the second time ($id, $ref), so the world read back holds the same object there; sorted maps and lists in their order, so the
    /// same state written twice is the same text. A number is written as the shortest text that reads back to the very same number (on
    /// this machine), else as its bits. A field of a kind that is not state (a stopwatch, a connection to the scene) is refused by name,
    /// so it is marked rather than lost.
    /// </summary>
    public static partial class LifeStateJson
    {
        public static JsonSerializer Serializer(bool indented = true) => JsonSerializer.Create(new JsonSerializerSettings
        {
            ContractResolver = Resolver.Instance,
            PreserveReferencesHandling = PreserveReferencesHandling.Objects,
            ReferenceLoopHandling = ReferenceLoopHandling.Serialize,
            ObjectCreationHandling = ObjectCreationHandling.Auto,
            MissingMemberHandling = MissingMemberHandling.Ignore,
            FloatParseHandling = FloatParseHandling.Double,
            Formatting = indented ? Formatting.Indented : Formatting.None,
            Converters = { new Exact(), new StringEnumConverter(), new Pairs(), new Ordered() },
        });

        /// <summary>Whether a type is one of the world's own (its fields are its state).</summary>
        public static bool Own(Type t) => t.Namespace != null && (t.Namespace.StartsWith("GenerationGame.WorldLife", StringComparison.Ordinal)
                                                                   || t.Namespace.StartsWith("GenerationGame.WorldMind", StringComparison.Ordinal));

        sealed class Resolver : DefaultContractResolver
        {
            public static readonly Resolver Instance = new Resolver();

            protected override List<MemberInfo> GetSerializableMembers(Type t)
            {
                if (!Own(t))
                    return base.GetSerializableMembers(t);
                var fields = new List<MemberInfo>();
                for (var type = t; type != null && type != typeof(object); type = type.BaseType)
                    foreach (var f in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        if (f.IsDefined(typeof(LifeNotSavedAttribute)) || typeof(Delegate).IsAssignableFrom(f.FieldType))
                            continue;
                        if (!Savable(f.FieldType))
                            throw new NotSupportedException($"{t.Name}.{f.Name}: a {f.FieldType.Name} is not state (mark it [LifeNotSaved], or save what it holds)");
                        fields.Add(f);
                    }
                return fields;
            }

            protected override JsonObjectContract CreateObjectContract(Type t)
            {
                var contract = base.CreateObjectContract(t);
                if (Own(t))
                {
                    contract.MemberSerialization = MemberSerialization.Fields;
                    var plain = t.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                    contract.DefaultCreator = plain != null ? () => plain.Invoke(null) : (Func<object>)null;
                    contract.DefaultCreatorNonPublic = plain != null && !plain.IsPublic;
                }
                return contract;
            }

            protected override JsonProperty CreateProperty(MemberInfo member, MemberSerialization memberSerialization)
            {
                var property = base.CreateProperty(member, memberSerialization);
                if (member is FieldInfo f && Own(f.DeclaringType))
                {
                    // A property's hidden field by the property's name; read-only fields too (the state is put back into them).
                    property.PropertyName = f.Name.StartsWith("<", StringComparison.Ordinal) ? f.Name.Substring(1, f.Name.IndexOf('>') - 1) : f.Name;
                    property.Readable = true;
                    property.Writable = true;
                    property.ValueProvider = new Field(f);
                }
                return property;
            }

            static bool Savable(Type t)
            {
                if (t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal) || Own(t))
                    return true;
                if (t.IsArray)
                    return Savable(t.GetElementType());
                if (Nullable.GetUnderlyingType(t) is Type inner)
                    return Savable(inner);
                if (t.IsGenericType)
                {
                    var g = t.GetGenericTypeDefinition();
                    if (g.FullName != null && (g.FullName.StartsWith("System.ValueTuple", StringComparison.Ordinal) || g.FullName.StartsWith("System.Collections.Generic.", StringComparison.Ordinal)))
                        return t.GetGenericArguments().All(Savable);
                }
                // The world's own kinds from the cells (CellFace): plain values.
                return t.IsEnum || t.Namespace == typeof(CellFace).Namespace && t.IsValueType;
            }
        }

        // A field read and written as it is (read-only ones too: the state goes back into them).
        sealed class Field : IValueProvider
        {
            readonly FieldInfo _f;
            public Field(FieldInfo f) => _f = f;
            public object GetValue(object target) => _f.GetValue(target);
            public void SetValue(object target, object value) => _f.SetValue(target, value);
        }

        /// <summary>A number written so it reads back exactly: the shortest text that does, else seventeen digits, else its bits.</summary>
        sealed class Exact : JsonConverter
        {
            public override bool CanConvert(Type t) => t == typeof(double) || t == typeof(float);

            public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
            {
                if (value is float f)
                {
                    WriteDouble(writer, f, true);
                    return;
                }
                WriteDouble(writer, (double)value, false);
            }

            static void WriteDouble(JsonWriter writer, double v, bool single)
            {
                if (double.IsNaN(v) || double.IsInfinity(v))
                {
                    writer.WriteValue(v.ToString(CultureInfo.InvariantCulture));
                    return;
                }
                foreach (string format in single ? new[] { "R", "G9" } : new[] { "R", "G17" })
                {
                    string text = single ? ((float)v).ToString(format, CultureInfo.InvariantCulture) : v.ToString(format, CultureInfo.InvariantCulture);
                    if (single ? float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float back) && BitConverter.SingleToInt32Bits(back) == BitConverter.SingleToInt32Bits((float)v)
                               : double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double backD) && BitConverter.DoubleToInt64Bits(backD) == BitConverter.DoubleToInt64Bits(v))
                    {
                        // A whole number written with ".0", so it is read as a number with a point (never as an integer).
                        writer.WriteRawValue(text.IndexOfAny(new[] { '.', 'E', 'e' }) < 0 ? text + ".0" : text);
                        return;
                    }
                }
                writer.WriteValue("0x" + (single ? BitConverter.SingleToInt32Bits((float)v).ToString("X8") : BitConverter.DoubleToInt64Bits(v).ToString("X16")));
            }

            public override object ReadJson(JsonReader reader, Type t, object existing, JsonSerializer serializer)
            {
                double v;
                if (reader.TokenType == JsonToken.String)
                {
                    string text = (string)reader.Value;
                    v = text.StartsWith("0x", StringComparison.Ordinal)
                        ? t == typeof(float) ? BitConverter.Int32BitsToSingle(int.Parse(text.Substring(2), NumberStyles.HexNumber)) : BitConverter.Int64BitsToDouble(long.Parse(text.Substring(2), NumberStyles.HexNumber))
                        : double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
                }
                else
                    v = Convert.ToDouble(reader.Value, CultureInfo.InvariantCulture);
                return t == typeof(float) ? (object)(float)v : v;
            }
        }

        /// <summary>A map whose keys are not words or numbers (a pair: who and which day): written as a list of key and value.</summary>
        sealed class Pairs : JsonConverter
        {
            public override bool CanConvert(Type t) => Key(t) is Type k && !(k == typeof(string) || k.IsPrimitive || k.IsEnum);

            static Type Key(Type t)
            {
                for (var x = t; x != null && x != typeof(object); x = x.BaseType)
                    if (x.IsGenericType && (x.GetGenericTypeDefinition() == typeof(Dictionary<,>) || x.GetGenericTypeDefinition() == typeof(SortedDictionary<,>)))
                        return x.GetGenericArguments()[0];
                return null;
            }

            public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
            {
                writer.WriteStartArray();
                foreach (var e in Entries((IDictionary)value).OrderBy(e => e.Key, Order))
                {
                    writer.WriteStartArray();
                    serializer.Serialize(writer, e.Key);
                    serializer.Serialize(writer, e.Value);
                    writer.WriteEndArray();
                }
                writer.WriteEndArray();
            }

            public override object ReadJson(JsonReader reader, Type t, object existing, JsonSerializer serializer)
            {
                if (reader.TokenType == JsonToken.Null)
                    return null;
                var map = (IDictionary)(existing ?? Activator.CreateInstance(t));
                var args = t.GetGenericArguments();
                var kv = args.Length == 2 ? args : t.BaseType.GetGenericArguments();
                while (reader.Read() && reader.TokenType != JsonToken.EndArray)
                {
                    reader.Read();
                    var key = serializer.Deserialize(reader, kv[0]);
                    reader.Read();
                    var value = serializer.Deserialize(reader, kv[1]);
                    reader.Read();
                    map[key] = value;
                }
                return map;
            }
        }
    }

    public static partial class LifeStateJson
    {
        // Words by their characters' numbers, numbers by size, kinds by their order: the same everywhere.
        static readonly IComparer<object> Order = Comparer<object>.Create((a, b) => a is string x ? string.CompareOrdinal(x, (string)b) : ((IComparable)a).CompareTo(b));

        static List<DictionaryEntry> Entries(IDictionary map)
        {
            var entries = new List<DictionaryEntry>();
            var e = map.GetEnumerator();
            while (e.MoveNext())
                entries.Add(e.Entry);
            return entries;
        }

        /// <summary>
        /// A set, or a map by words or numbers, that keeps no order of its own: written in the order of its keys, so the same state is
        /// the same text (what it held is all that counts: nothing in the world goes through one of them in its order).
        /// </summary>
        sealed class Ordered : JsonConverter
        {
            static bool Simple(Type k) => k == typeof(string) || k.IsPrimitive || k.IsEnum;

            public override bool CanConvert(Type t) => t.IsGenericType && (t.GetGenericTypeDefinition() == typeof(HashSet<>) && Simple(t.GetGenericArguments()[0])
                                                                           || t.GetGenericTypeDefinition() == typeof(Dictionary<,>) && Simple(t.GetGenericArguments()[0]));

            public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
            {
                if (value is IDictionary map)
                {
                    writer.WriteStartObject();
                    foreach (var e in Entries(map).OrderBy(e => e.Key, Order))
                    {
                        writer.WritePropertyName(e.Key is IFormattable f && !(e.Key is Enum) ? f.ToString(null, CultureInfo.InvariantCulture) : e.Key.ToString());
                        serializer.Serialize(writer, e.Value);
                    }
                    writer.WriteEndObject();
                    return;
                }
                writer.WriteStartArray();
                foreach (var item in ((IEnumerable)value).Cast<object>().OrderBy(x => x, Order))
                    serializer.Serialize(writer, item);
                writer.WriteEndArray();
            }

            public override object ReadJson(JsonReader reader, Type t, object existing, JsonSerializer serializer)
            {
                if (reader.TokenType == JsonToken.Null)
                    return null;
                var args = t.GetGenericArguments();
                var made = existing ?? Activator.CreateInstance(t);
                if (made is IDictionary map)
                {
                    while (reader.Read() && reader.TokenType == JsonToken.PropertyName)
                    {
                        string name = (string)reader.Value;
                        object key = args[0] == typeof(string) ? name : args[0].IsEnum ? Enum.Parse(args[0], name) : Convert.ChangeType(name, args[0], CultureInfo.InvariantCulture);
                        reader.Read();
                        map[key] = serializer.Deserialize(reader, args[1]);
                    }
                    return map;
                }
                var add = t.GetMethod("Add");
                while (reader.Read() && reader.TokenType != JsonToken.EndArray)
                    add.Invoke(made, new[] { serializer.Deserialize(reader, args[0]) });
                return made;
            }
        }
    }

    /// <summary>A world written as it was (LifeWorld.Snapshot): read back as another world, on any thread, as often as wanted.</summary>
    public sealed partial class LifeSnapshot
    {
        readonly string _text;
        readonly byte[] _heat;
        readonly LifeTown _town;
        readonly ILifeRoutes _routes;
        readonly double _pace;
        readonly CellGrid _cells;
        readonly CellHeatOptions _heatOptions;
        readonly CellParts _parts;
        internal List<LifeHearth> Hearths;
        internal List<LifeSceneThing> Things;

        internal LifeSnapshot(string text, byte[] heat, LifeTown town, ILifeRoutes routes, double pace, CellGrid cells, CellHeatOptions heatOptions, CellParts parts)
        {
            _parts = parts;
            _text = text;
            _heat = heat;
            _town = town;
            _routes = routes;
            _pace = pace;
            _cells = cells;
            _heatOptions = heatOptions;
        }

        public LifeWorld World()
        {
            var world = LifeWorld.LoadState(_town, new StringReader(_text), _routes, _pace, _cells, _heat != null ? new MemoryStream(_heat) : null, _heatOptions, _parts);
            world.KnowHearths(Hearths);
            // (What the referee is told is there to pick up: the same in both, or the same deed is asked about twice.)
            if (Things != null)
                world.TakeSceneThings(Things);
            return world;
        }
    }

    public sealed partial class LifeWorld
    {
        /// <summary>Which way of writing a world's state this is (Docs/WorldSave_Plan_20261211.md 5): what a later one adds, an older state does not have, and takes as it begins.</summary>
        public const int StateVersion = 1;

        // What is written: the world, and its own copy of the town's people, places and trades (it changes them: a wedding moves
        // someone's home, a shop passes on, a newcomer arrives, a house is built); the rest of the town is its code's.
        //
        // Of the talks and the days' ends, only the last KeptDays: what the world looks back at (how long since two quarrelled counts
        // up to three days; the minds look back three) and the log's history beside (Docs/WorldSave_Plan_20261211.md 4), so the state
        // is about as large on the hundredth day as on the fifth. Of what happened, from the morning of the day before yesterday: the
        // minds are told how each spent the day (LifeLog.DayOf).
        sealed class Saved
        {
            public int Version;
            public List<LifePerson> People;
            public List<LifePlace> Places;
            public List<LifeTrade> Trades;
            public LifeWorld World;
            public List<LifeTalk> Talks;
            public Dictionary<int, LifeDayEnd> Days;
            public List<LifeEvent> Events;
            public Dictionary<int, LifeGoodsDay> Goods;
        }

        /// <summary>Days of talks (and of the days' ends) a state keeps.</summary>
        public const double KeptDays = 4;

        // A world to read a state into: its town's code, what it walks on, its pace; the rest comes from the state.
        LifeWorld(LifeTown town, ILifeRoutes routes, double pace)
        {
            _town = town.ForWorld();
            _routes = routes ?? new StraightRoutes();
            Pace = pace;
        }

        /// <summary>
        /// Writes the world's state as it is now (Docs/WorldSave_Plan_20261211.md): text, and the heat in its cells to `heat` (when it
        /// has them). Between two things happening, or with a talk, a deed or a reaction waiting for the minds (it is written as waiting).
        /// </summary>
        public void SaveState(TextWriter writer, Stream heat = null, bool indented = true)
        {
            // A minute of the heat on a worker: waited for (written as at its end, with the heat as at its start to read meanwhile).
            SettleHeat();
            // The cells as they are kept now (the scene's code may have changed in what they are not cut from).
            if (_cellGrid != null && _cellsOf != null)
                _cellsOf = _cellGrid.Source ?? "";
            _ecoKept = EcoWritten();
            double since = Now - KeptDays * Day;
            var saved = new Saved
            {
                Version = StateVersion, People = _town.People, Places = _town.Places, Trades = _town.Trades, World = this,
                Talks = Talks.Where(t => t.Time >= since).ToList(),
                Days = _days.Where(d => (d.Key + 1) * Day >= since).ToDictionary(d => d.Key, d => d.Value),
                Goods = _goodsDays.Where(d => (d.Key + 1) * Day >= since).ToDictionary(d => d.Key, d => d.Value),
                Events = Events.Where(e => e.Time >= (DayOf(Now) - 2) * Day).ToList(),
            };
            LifeStateJson.Serializer(indented).Serialize(writer, saved);
            if (_eco != null)
                _ecoKept = null;
            if (heat != null && _heat != null)
            {
                _heat.Save(heat);
                _fire?.Save(heat);
                if (_flight > 0)
                    _frozen.Save(heat);
                _water?.Save(heat);
            }
        }

        /// <summary>
        /// Another world just as this one is now, to go on by itself (the world the minds think ahead in: Docs/WorldSave_Plan_20261211.md
        /// 8): written and read back, on the same town, ways, pace and cells. Without what it has logged (it begins its own log).
        /// </summary>
        public LifeWorld Copy() => Snapshot().World();

        internal void KnowHearths(List<LifeHearth> hearths) => _hearthsGiven = hearths;

        /// <summary>The first half of a copy: the world written as it is, here, on its own thread (the rest, LifeSnapshot.World, anywhere).</summary>
        public LifeSnapshot Snapshot()
        {
            var text = new StringWriter();
            var heat = _heat != null ? new MemoryStream() : null;
            SaveState(text, heat, false);
            return new LifeSnapshot(text.ToString(), heat?.ToArray(), _town, _routes, Pace, _cellGrid, _heat?.Options, _cut) { Hearths = _hearthsGiven, Things = SceneThings };
        }

        /// <summary>
        /// A world read back from its state, going on from where it was: its town's code (what is not the world's own state), what
        /// it walks on and its pace, as a new world is given them; with its physics, the scene's cells (and the heat as SaveState wrote
        /// it; the way it is worked out, as UseCells was given).
        /// </summary>
        public static LifeWorld LoadState(LifeTown town, TextReader reader, ILifeRoutes routes = null, double pace = 1, CellGrid cells = null, Stream heat = null,
            CellHeatOptions heatOptions = null, CellParts parts = null)
        {
            var world = new LifeWorld(town, routes, pace);
            var saved = new Saved { World = world };
            using (var json = new JsonTextReader(reader) { FloatParseHandling = FloatParseHandling.Double, CloseInput = false })
                LifeStateJson.Serializer().Populate(json, saved);
            if (saved.Version > StateVersion)
                throw new InvalidDataException($"a state written by a later version ({saved.Version}; this reads up to {StateVersion})");
            world._town.People = saved.People ?? new List<LifePerson>();
            world._town.Places = saved.Places ?? new List<LifePlace>();
            world._town.Trades = saved.Trades ?? new List<LifeTrade>();
            world.Talks.AddRange(saved.Talks ?? new List<LifeTalk>());
            world.Events.AddRange(saved.Events ?? new List<LifeEvent>());
            foreach (var d in saved.Days ?? new Dictionary<int, LifeDayEnd>())
                world._days[d.Key] = d.Value;
            foreach (var d in saved.Goods ?? new Dictionary<int, LifeGoodsDay>())
                world._goodsDays[d.Key] = d.Value;
            foreach (var w in world._wrongs)
                w.Older();
            world.LayMade();
            world.LivesBegin(town);
            if (cells != null)
                if (!world.TakeCells(cells, heat, heatOptions, parts))
                    throw new InvalidDataException("the heat kept cannot be read (it was kept by another version)");
            return world;
        }
    }
}
