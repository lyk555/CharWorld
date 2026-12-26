using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldCells
{
    /// <summary>
    /// One of a material's properties the rules read (Docs/WorldPhysics_Plan_20261210.md 7.2): its name in a world's table, the
    /// range a value is held to, and what it means. The list is fixed; the materials and their values are each world's own.
    /// </summary>
    public sealed class CellProperty
    {
        public readonly string Name;
        public readonly double Least, Most;
        public readonly string About;

        CellProperty(string name, double least, double most, string about)
        {
            Name = name;
            Least = least;
            Most = most;
            About = about;
        }

        /// <summary>Kilograms a cubic metre: whether it floats (water is 1000), how hard it is to push.</summary>
        public static readonly CellProperty Density = new CellProperty("density", 1, 22000, "kilograms a cubic metre");
        /// <summary>How much heat a cell of it holds against a cell of open air (1): stone and earth hold heat long.</summary>
        public static readonly CellProperty HeatCapacity = new CellProperty("heat_capacity", .5, 4000, "heat a cell of it holds, a cell of air being 1");
        /// <summary>How much heat passes through it where it stands between two cells, against open air (1).</summary>
        public static readonly CellProperty PassesHeat = new CellProperty("passes_heat", 0, 1, "heat through it, open air being 1");
        /// <summary>The temperature it catches fire at, degrees; above 5000 it does not burn.</summary>
        public static readonly CellProperty Ignites = new CellProperty("ignites", 100, 5001, "catches fire at, degrees (5001: never)");
        /// <summary>How much of it can burn, against dry wood (1).</summary>
        public static readonly CellProperty Fuel = new CellProperty("fuel", 0, 10, "how much of it burns, dry wood being 1");
        /// <summary>How fast it burns, against dry wood (1).</summary>
        public static readonly CellProperty BurnRate = new CellProperty("burn_rate", 0, 50, "how fast it burns, dry wood being 1");
        /// <summary>Heat given off burning, against dry wood (1).</summary>
        public static readonly CellProperty BurnHeat = new CellProperty("burn_heat", 0, 10, "heat given off burning, dry wood being 1");
        /// <summary>Smoke given off burning, against dry wood (1).</summary>
        public static readonly CellProperty BurnSmoke = new CellProperty("burn_smoke", 0, 10, "smoke given off burning, dry wood being 1");
        /// <summary>How much water it soaks up, against wood (1); 0 stays dry.</summary>
        public static readonly CellProperty Soaks = new CellProperty("soaks", 0, 10, "water it takes up, wood being 1");
        /// <summary>How wet it may be and still catch fire (0..1 of what it soaks up).</summary>
        public static readonly CellProperty BurnsWet = new CellProperty("burns_wet", 0, 1, "wettest it still catches fire at (0..1)");
        /// <summary>Hours it takes to dry from soaked in still air at a mild temperature.</summary>
        public static readonly CellProperty DriesHours = new CellProperty("dries_hours", .05, 2000, "hours to dry from soaked");
        /// <summary>How much air and smoke get through it where it stands between two cells (0..1): a curtain, a hedge, a tree's crown.</summary>
        public static readonly CellProperty PassesAir = new CellProperty("passes_air", 0, 1, "air and smoke through it (0..1)");
        /// <summary>The wind (metres a second) it starts to sway in; above 200 it stands still.</summary>
        public static readonly CellProperty SwaysFrom = new CellProperty("sways_from", 0, 201, "wind it starts to sway in, m/s (201: never)");
        /// <summary>The blow (metres a second of a fall or a throw) it breaks at; above 200 it does not break.</summary>
        public static readonly CellProperty BreaksAt = new CellProperty("breaks_at", 0, 201, "breaks at a blow of, m/s (201: never)");

        public static readonly IReadOnlyList<CellProperty> All = new[]
        {
            Density, HeatCapacity, PassesHeat, Ignites, Fuel, BurnRate, BurnHeat, BurnSmoke, Soaks, BurnsWet, DriesHours, PassesAir,
            SwaysFrom, BreaksAt,
        };

        public static CellProperty Named(string name) => All.FirstOrDefault(p => p.Name == name);

        public double Hold(double value) => double.IsNaN(value) ? Least : Math.Max(Least, Math.Min(Most, value));
    }

    /// <summary>When a material turns into another (7.2 “会变成什么”): the rules do not know wood leaves charcoal; wood says so.</summary>
    public enum CellChange
    {
        /// <summary>It has burnt through.</summary>
        Burnt,
        /// <summary>It has been hotter than the threshold (degrees).</summary>
        Above,
        /// <summary>It has been colder than the threshold (degrees).</summary>
        Below,
        /// <summary>It has been soaked for longer than the threshold (hours).</summary>
        Soaked,
        /// <summary>It has been there longer than the threshold (days).</summary>
        Aged,
        /// <summary>It is night (from eight in the evening to six in the morning).</summary>
        Night,
        /// <summary>It is day.</summary>
        Day,
        /// <summary>A material (CellBecomes.Beside) stands in its cell or one beside it.</summary>
        Beside,
        /// <summary>One of the world's own drifts (CellBecomes.Beside: its id) is about it, at least as thick as the threshold.</summary>
        In,
    }

    public sealed class CellBecomes
    {
        public CellChange When;
        public double Threshold;
        /// <summary>Beside what (a material's id), for CellChange.Beside.</summary>
        public string Beside = "";
        /// <summary>The material it becomes ("" for nothing: it is gone).</summary>
        public string Into = "";
        /// <summary>
        /// This world said so of its material: it happens to what is made of it wherever it stands (CellFire.Turn). What the common table says
        /// of water, snow and food is done where those are kept (the water on the town's surface, the larders).
        /// </summary>
        public bool Said;

        public CellBecomes Copy() => new CellBecomes { When = When, Threshold = Threshold, Beside = Beside, Into = Into, Said = Said };
    }

    /// <summary>A material of one world: its id, a name to show, its properties (every one in CellProperty.All) and what it turns into.</summary>
    public sealed class CellMaterial
    {
        public string Id = "", Name = "";
        readonly double[] _values = new double[CellProperty.All.Count];
        public readonly List<CellBecomes> Becomes = new List<CellBecomes>();

        public double this[CellProperty property]
        {
            get => _values[Index(property)];
            set => _values[Index(property)] = property.Hold(value);
        }

        static int Index(CellProperty property)
        {
            for (int i = 0; i < CellProperty.All.Count; ++i)
                if (ReferenceEquals(CellProperty.All[i], property))
                    return i;
            throw new ArgumentException("not a material property", nameof(property));
        }

        public bool Burns => this[CellProperty.Ignites] <= 5000 && this[CellProperty.Fuel] > 0;

        /// <summary>Whether what is made of it is cut into parts: there is something in it to burn (though this world's fire may not take it), or it turns into something else.</summary>
        public bool Parts => this[CellProperty.Fuel] > 0 || Turns;

        /// <summary>Whether it turns into something else by itself here, other than by burning (this world said so): it is cut into parts as what burns is.</summary>
        public bool Turns => Becomes.Any(b => b.Said && b.When != CellChange.Burnt);

        public CellMaterial Copy(string id = null, string name = null)
        {
            var copy = new CellMaterial { Id = id ?? Id, Name = name ?? Name };
            Array.Copy(_values, copy._values, _values.Length);
            copy.Becomes.AddRange(Becomes.Select(b => b.Copy()));
            return copy;
        }

        public override string ToString() => Id;
    }

    /// <summary>
    /// What a world says of one of its materials (Docs/WorldPhysics_Plan_20261210.md 7.2): its id, what it is like (a material of the
    /// common table, or of this world's, whose values it starts from), the values it sets, and what it turns into. Whoever made the
    /// material fills it in; what it leaves out comes from what it is like, and values out of range are held to the range.
    /// </summary>
    public sealed class CellMaterialSaid
    {
        public string Id = "", Name = "", Like = "", About = "";
        public readonly Dictionary<string, double> Values = new Dictionary<string, double>(StringComparer.Ordinal);
        /// <summary>Null keeps what it is like turns into; a list (even empty) replaces it.</summary>
        public List<CellBecomes> Becomes;
    }

    /// <summary>
    /// A world's materials (Docs/WorldPhysics_Plan_20261210.md 7.2). The common table is what a world gets when it says nothing; a
    /// world's own table starts from it and adds or changes materials. Material 0 is always open air.
    /// </summary>
    public sealed class CellMaterials
    {
        public const string Air = "air";
        readonly List<CellMaterial> _list = new List<CellMaterial>();
        readonly Dictionary<string, int> _byId = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>What cells are cut by in this table beyond the usual (CutKey), where a world's rules say something of its materials; "" else.</summary>
        public string CutBy = "";

        /// <summary>What was changed while reading a world's table, said back to whoever wrote it (held to a range, left out, unknown).</summary>
        public readonly List<string> Notes = new List<string>();

        public int Count => _list.Count;
        public CellMaterial this[int index] => _list[index];
        public IEnumerable<CellMaterial> All => _list;

        public int IndexOf(string id) => id != null && _byId.TryGetValue(id, out int i) ? i : -1;
        public CellMaterial Of(string id) => IndexOf(id) is int i && i >= 0 ? _list[i] : null;

        void Put(CellMaterial material)
        {
            if (_byId.TryGetValue(material.Id, out int at))
                _list[at] = material;
            else
            {
                _byId[material.Id] = _list.Count;
                _list.Add(material);
            }
        }

        static CellMaterial Make(string id, string name, double density, double capacity, double passesHeat, double ignites, double fuel,
            double burnRate, double burnHeat, double burnSmoke, double soaks, double burnsWet, double driesHours, double passesAir,
            double swaysFrom, double breaksAt, params CellBecomes[] becomes)
        {
            var m = new CellMaterial { Id = id, Name = name };
            m[CellProperty.Density] = density;
            m[CellProperty.HeatCapacity] = capacity;
            m[CellProperty.PassesHeat] = passesHeat;
            m[CellProperty.Ignites] = ignites;
            m[CellProperty.Fuel] = fuel;
            m[CellProperty.BurnRate] = burnRate;
            m[CellProperty.BurnHeat] = burnHeat;
            m[CellProperty.BurnSmoke] = burnSmoke;
            m[CellProperty.Soaks] = soaks;
            m[CellProperty.BurnsWet] = burnsWet;
            m[CellProperty.DriesHours] = driesHours;
            m[CellProperty.PassesAir] = passesAir;
            m[CellProperty.SwaysFrom] = swaysFrom;
            m[CellProperty.BreaksAt] = breaksAt;
            m.Becomes.AddRange(becomes);
            return m;
        }

        static CellBecomes Turns(CellChange when, double threshold, string into) => new CellBecomes { When = when, Threshold = threshold, Into = into };

        /// <summary>
        /// The common table (Docs/WorldPhysics_Plan_20261210.md 7.2): for a world that says nothing of its materials, and the start a
        /// world's own materials are written from. The numbers are a first guess, to be tuned on the cell tool; heat capacity is per
        /// cell (a metre cube of the stuff against a metre cube of air), heat through a wall of it against open air.
        /// </summary>
        public static CellMaterials Common()
        {
            var t = new CellMaterials();
            const double Never = 5001, Still = 201;
            //            id         name    density cap   heat   ignites fuel  rate  bheat smoke soaks wet  dries  air  sways breaks
            t.Put(Make(Air, Tongue.S("空气"), 1.2, 1, 1, Never, 0, 0, 0, 0, 0, 0, 1, 1, Still, Still));
            t.Put(Make("wood", Tongue.S("木"), 600, 1400, .05, 300, 1, 1, 1, 1, 1, .3, 48, 0, Still, Still, Turns(CellChange.Burnt, 0, "charcoal")));
            t.Put(Make("plant", Tongue.S("草叶"), 300, 600, .3, 250, .6, 6, .8, 1.5, 1.5, .15, 6, .5, 1.5, Still, Turns(CellChange.Burnt, 0, "ash")));
            t.Put(Make("plant_dead", Tongue.S("枯草"), 200, 400, .3, 220, .6, 8, .8, 1.5, 1.5, .2, 3, .6, 1.5, Still,
                Turns(CellChange.Burnt, 0, "ash"), Turns(CellChange.Aged, 120, "plant")));
            t.Put(Make("cloth", Tongue.S("布"), 300, 500, .3, 260, .5, 3, .7, 1.2, 2, .2, 4, .2, 2, Still, Turns(CellChange.Burnt, 0, "")));
            t.Put(Make("stone", Tongue.S("石"), 2500, 2100, .02, Never, 0, 0, 0, 0, .1, 0, 72, 0, Still, Still));
            t.Put(Make("plaster", Tongue.S("灰泥"), 1600, 1500, .03, Never, 0, 0, 0, 0, .4, 0, 72, 0, Still, Still));
            t.Put(Make("ceramic", Tongue.S("陶"), 2000, 1800, .04, Never, 0, 0, 0, 0, .05, 0, 24, 0, Still, 12));
            t.Put(Make("earth", Tongue.S("土"), 1500, 2000, .03, Never, 0, 0, 0, 0, .8, 0, 96, 0, Still, Still));
            t.Put(Make("metal", Tongue.S("金属"), 7800, 3000, .5, Never, 0, 0, 0, 0, 0, 0, 1, 0, Still, Still));
            t.Put(Make("glass", Tongue.S("玻璃"), 2500, 1600, .15, Never, 0, 0, 0, 0, 0, 0, 1, 0, Still, 6));
            t.Put(Make("water", Tongue.S("水"), 1000, 3500, .3, Never, 0, 0, 0, 0, 0, 0, 1, 0, Still, Still, Turns(CellChange.Below, 0, "ice")));
            t.Put(Make("ice", Tongue.S("冰"), 920, 1700, .2, Never, 0, 0, 0, 0, 0, 0, 1, 0, Still, 20, Turns(CellChange.Above, 0, "water")));
            t.Put(Make("snow", Tongue.S("雪"), 300, 600, .05, Never, 0, 0, 0, 0, 0, 0, 1, .3, Still, Still, Turns(CellChange.Above, 0, "water")));
            t.Put(Make("oil", Tongue.S("油"), 900, 1500, .1, 210, 3, 4, 2.5, 2, 0, 1, 1, 0, Still, Still, Turns(CellChange.Burnt, 0, "")));
            t.Put(Make("food", Tongue.S("吃的"), 900, 2500, .1, 350, .3, .5, .5, 1, 1, .1, 24, 0, Still, Still,
                Turns(CellChange.Burnt, 0, ""), Turns(CellChange.Above, 160, "food_cooked")));
            t.Put(Make("food_cooked", Tongue.S("熟的"), 900, 2500, .1, 350, .3, .5, .5, 1, 1, .1, 24, 0, Still, Still, Turns(CellChange.Burnt, 0, "")));
            t.Put(Make("charcoal", Tongue.S("焦木"), 300, 700, .1, 400, .4, .6, 1.2, .3, .5, .2, 24, 0, Still, 8, Turns(CellChange.Burnt, 0, "ash")));
            t.Put(Make("ash", Tongue.S("灰"), 500, 600, .1, Never, 0, 0, 0, 0, .8, 0, 24, .6, 6, Still, Turns(CellChange.Aged, 90, "plant")));
            return t;
        }

        /// <summary>
        /// A world's own table: the common one, then each material the world says, in order (a material may be like one said before
        /// it). Nothing is refused: a value out of range is held to it, a property the table does not know is left out, a material
        /// like none known starts from air; each is in Notes, to be said back to whoever wrote it.
        /// </summary>
        public static CellMaterials World(IEnumerable<CellMaterialSaid> said)
        {
            var t = Common();
            foreach (var s in said ?? Enumerable.Empty<CellMaterialSaid>())
            {
                string id = (s.Id ?? "").Trim();
                if (id.Length == 0)
                {
                    t.Notes.Add("a material without an id was left out");
                    continue;
                }
                if (id == Air)
                {
                    t.Notes.Add("air is the same in every world; what was said of it was left out");
                    continue;
                }
                CellMaterial start = null;
                if ((s.Like ?? "").Length > 0)
                {
                    start = t.Of(s.Like);
                    if (start == null)
                        t.Notes.Add(id + ": like \"" + s.Like + "\", which there is none of; it starts from " + (t.Of(id) != null ? "the " + id + " there was" : "air"));
                }
                start = start ?? t.Of(id) ?? t[0];
                var m = start.Copy(id, string.IsNullOrWhiteSpace(s.Name) ? (start.Id == id ? start.Name : id) : s.Name.Trim());
                if (start.Id != id && s.Becomes == null)
                    m.Becomes.RemoveAll(b => b.Into == start.Id);
                foreach (var pair in s.Values)
                {
                    var property = CellProperty.Named(pair.Key);
                    if (property == null)
                    {
                        t.Notes.Add(id + ": \"" + pair.Key + "\" is not a property the rules read (" + string.Join(", ", CellProperty.All.Select(p => p.Name)) + "); left out");
                        continue;
                    }
                    m[property] = pair.Value;
                    if (m[property] != pair.Value)
                        t.Notes.Add(id + ": " + property.Name + " " + Show(pair.Value) + " is out of " + Show(property.Least) + ".." + Show(property.Most) + "; " + Show(m[property]) + " is used");
                }
                if (s.Becomes != null)
                {
                    m.Becomes.Clear();
                    m.Becomes.AddRange(s.Becomes.Select(b => b.Copy()));
                    foreach (var b in m.Becomes)
                        b.Said = true;
                }
                t.Put(m);
            }
            // What turns into a material there is none of turns into nothing (it is gone); said back.
            foreach (var m in t._list)
                foreach (var b in m.Becomes)
                {
                    if (b.Into.Length > 0 && t.IndexOf(b.Into) < 0)
                    {
                        t.Notes.Add(m.Id + " becomes \"" + b.Into + "\", which there is none of; it is gone instead");
                        b.Into = "";
                    }
                    if (b.When == CellChange.Beside && t.IndexOf(b.Beside) < 0)
                        t.Notes.Add(m.Id + " turns beside \"" + b.Beside + "\", which there is none of; it never does");
                }
            return t;
        }

        static string Show(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

        /// <summary>What of the materials a town's cells are cut by, in a word: which of them make parts, let rain and air through, how heavy they are. Cells cut by others are cut again.</summary>
        public string CutKey() => string.Join(";", _list.Select(m => m.Id + (m.Parts ? "*" : "") + " " + Show(m[CellProperty.PassesAir]) + " " + Show(m[CellProperty.Density])));
    }
}
