using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldEco
{
    /// <summary>
    /// One of a living kind's traits the rules read (Docs/CreaturesAndVehicles_Plan_20261221.md 6.1): its name in a world's table, the
    /// range a value is held to, and what it means. The list is fixed; the kinds and their values are each world's own.
    /// Whatever is by the year is by the town's year; what is by the day is by a day of a year of 28 days (EcoCalendar.Fold), so a world
    /// with longer seasons lives the same year, only slower.
    /// </summary>
    public sealed class EcoTrait
    {
        public readonly string Name;
        public readonly double Least, Most;
        public readonly string About;

        EcoTrait(string name, double least, double most, string about)
        {
            Name = name;
            Least = least;
            Most = most;
            About = about;
        }

        /// <summary>How many (a plant: kilograms) a hectare that suits it holds when it finds all it eats.</summary>
        public static readonly EcoTrait PerHectare = new EcoTrait("per_hectare", 0, 100000, "how many a good hectare holds, well fed (a plant: kilograms)");
        /// <summary>Young grown up a year for each one there, where there is room (a plant: how many times over it grows).</summary>
        public static readonly EcoTrait Young = new EcoTrait("young", 0, 60, "young grown up a year for each one there, while there is room");
        /// <summary>Years one lasts when it wants for nothing (an animal): in the season few young come, they grow fewer.</summary>
        public static readonly EcoTrait Lasts = new EcoTrait("lasts", .05, 200, "years one lasts when it wants for nothing");
        /// <summary>Days those too many for what there is to eat last (a plant: withers in).</summary>
        public static readonly EcoTrait StarvesDays = new EcoTrait("starves_days", .5, 200, "days those too many for the food last");
        /// <summary>Kilograms one is, for what eats it.</summary>
        public static readonly EcoTrait Weight = new EcoTrait("weight", .001, 20000, "kilograms one is, to what eats it");
        /// <summary>Kilograms one eats a day.</summary>
        public static readonly EcoTrait Eats = new EcoTrait("eats", 0, 1000, "kilograms one eats a day");
        /// <summary>Kilograms of its food on a hectare where it finds half of what it wants.</summary>
        public static readonly EcoTrait Searches = new EcoTrait("searches", .001, 1000000, "kilograms of food a hectare where it finds half of what it wants");
        /// <summary>The share of what it eats that is nothing counted here (scraps, worms, what drifts in the sea).</summary>
        public static readonly EcoTrait Finds = new EcoTrait("finds", 0, 1, "share of its food that is nothing counted here (1: all)");
        /// <summary>Metres one strays in a day: how fast they spread to where there is room.</summary>
        public static readonly EcoTrait Strays = new EcoTrait("strays", 0, 100, "metres one strays in a day (0: stays)");
        /// <summary>More than 0: a plant (it grows by water, warmth and season, stands still), and what its roots are worth: the share of its full growth it comes back from when eaten bare.</summary>
        public static readonly EcoTrait Roots = new EcoTrait("roots", 0, 1, "a plant: the share of its full growth its roots are worth (0: an animal)");
        /// <summary>1: neither lives nor goes, it lies where the world puts it, to be eaten (grain in a house, fish on the quay).</summary>
        public static readonly EcoTrait Lies = new EcoTrait("lies", 0, 1, "1: food that lies where it is put");
        /// <summary>How well each ground suits it (0: it is never there).</summary>
        public static readonly EcoTrait OnGrass = new EcoTrait("on_grass", 0, 1, "how well grass suits it (0: never there)");
        public static readonly EcoTrait OnEarth = new EcoTrait("on_earth", 0, 1, "how well bare earth suits it");
        public static readonly EcoTrait OnPaved = new EcoTrait("on_paved", 0, 1, "how well what is paved or built on suits it");
        public static readonly EcoTrait OnWater = new EcoTrait("on_water", 0, 1, "how well water suits it");
        /// <summary>How much of its young (a plant: its growth) comes in each season; 1 is the year's mean.</summary>
        public static readonly EcoTrait Spring = new EcoTrait("spring", 0, 4, "how much of its young come in spring, 1 being the mean");
        public static readonly EcoTrait Summer = new EcoTrait("summer", 0, 4, "the same in summer");
        public static readonly EcoTrait Autumn = new EcoTrait("autumn", 0, 4, "the same in autumn");
        public static readonly EcoTrait Winter = new EcoTrait("winter", 0, 4, "the same in winter");

        public static readonly IReadOnlyList<EcoTrait> All = new[]
        {
            PerHectare, Young, Lasts, StarvesDays, Weight, Eats, Searches, Finds, Strays, Roots, Lies, OnGrass, OnEarth, OnPaved, OnWater,
            Spring, Summer, Autumn, Winter,
        };

        public static EcoTrait Named(string name) => All.FirstOrDefault(p => p.Name == name);

        public double Hold(double value) => double.IsNaN(value) ? Least : Math.Max(Least, Math.Min(Most, value));
    }

    /// <summary>One of the things a kind eats: which, and how readily (1; .5: twice as much of it must be there to find as much).</summary>
    public sealed class EcoFood
    {
        public string Of = "";
        public double Readily = 1;

        public EcoFood()
        {
        }

        public EcoFood(string of, double readily = 1)
        {
            Of = of;
            Readily = readily;
        }
    }

    /// <summary>A living kind that is only counted (so many on each patch), of one world: its id, a name to show, its traits, what it eats.</summary>
    public sealed class EcoKind
    {
        public string Id = "", Name = "";
        readonly double[] _values = new double[EcoTrait.All.Count];
        public readonly List<EcoFood> Foods = new List<EcoFood>();

        public double this[EcoTrait trait]
        {
            get => _values[Index(trait)];
            set => _values[Index(trait)] = trait.Hold(value);
        }

        static int Index(EcoTrait trait)
        {
            for (int i = 0; i < EcoTrait.All.Count; ++i)
                if (ReferenceEquals(EcoTrait.All[i], trait))
                    return i;
            throw new ArgumentException("not a trait", nameof(trait));
        }

        public bool Lies => this[EcoTrait.Lies] >= .5;
        public bool Plant => !Lies && this[EcoTrait.Roots] > 0;

        public EcoKind Copy(string id = null, string name = null)
        {
            var copy = new EcoKind { Id = id ?? Id, Name = name ?? Name };
            Array.Copy(_values, copy._values, _values.Length);
            copy.Foods.AddRange(Foods.Select(f => new EcoFood(f.Of, f.Readily)));
            return copy;
        }

        public override string ToString() => Id;
    }

    /// <summary>
    /// What a world says of one of its kinds: its id, what it is like (one of the common table, or said before it, whose traits it starts
    /// from), the traits it sets, and what it eats. What it leaves out comes from what it is like; values out of range are held to it.
    /// </summary>
    public sealed class EcoKindSaid
    {
        public string Id = "", Name = "", Like = "";
        public readonly Dictionary<string, double> Values = new Dictionary<string, double>(StringComparer.Ordinal);
        /// <summary>Null keeps what the one it is like eats; a list (even empty) replaces it.</summary>
        public List<EcoFood> Foods;
    }

    /// <summary>
    /// A world's living kinds that are only counted. The common table is the start; a world's own adds and changes kinds, and says which
    /// of them there are here.
    /// </summary>
    public sealed class EcoKinds
    {
        readonly List<EcoKind> _list = new List<EcoKind>();
        readonly Dictionary<string, int> _byId = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>What was changed while reading a world's table, said back to whoever wrote it.</summary>
        public readonly List<string> Notes = new List<string>();

        public int Count => _list.Count;
        public EcoKind this[int index] => _list[index];
        public IEnumerable<EcoKind> All => _list;

        public int IndexOf(string id) => id != null && _byId.TryGetValue(id, out int i) ? i : -1;
        public EcoKind Of(string id) => IndexOf(id) is int i && i >= 0 ? _list[i] : null;

        void Put(EcoKind kind)
        {
            if (_byId.TryGetValue(kind.Id, out int at))
                _list[at] = kind;
            else
            {
                _byId[kind.Id] = _list.Count;
                _list.Add(kind);
            }
        }

        static EcoKind Make(string id, string name, double perHectare, double young, double lasts, double starves, double weight, double eats, double searches,
            double finds, double strays, double roots, double[] on, double[] seasons, params EcoFood[] foods)
        {
            var k = new EcoKind { Id = id, Name = name };
            k[EcoTrait.PerHectare] = perHectare;
            k[EcoTrait.Young] = young;
            k[EcoTrait.Lasts] = lasts;
            k[EcoTrait.StarvesDays] = starves;
            k[EcoTrait.Weight] = weight;
            k[EcoTrait.Eats] = eats;
            k[EcoTrait.Searches] = searches;
            k[EcoTrait.Finds] = finds;
            k[EcoTrait.Strays] = strays;
            k[EcoTrait.Roots] = roots;
            k[EcoTrait.OnGrass] = on[0];
            k[EcoTrait.OnEarth] = on[1];
            k[EcoTrait.OnPaved] = on[2];
            k[EcoTrait.OnWater] = on[3];
            k[EcoTrait.Spring] = seasons[0];
            k[EcoTrait.Summer] = seasons[1];
            k[EcoTrait.Autumn] = seasons[2];
            k[EcoTrait.Winter] = seasons[3];
            k.Foods.AddRange(foods);
            return k;
        }

        static EcoKind Lying(string id, string name, double weight)
        {
            var k = new EcoKind { Id = id, Name = name };
            k[EcoTrait.Lies] = 1;
            k[EcoTrait.Weight] = weight;
            return k;
        }

        /// <summary>
        /// The common table, tuned on the eco tool to be steady rather than true (README.md says from what): a town's hectares hold far
        /// more than the wild's do, so that there is something to see on a map a few hundred metres wide.
        /// </summary>
        public static EcoKinds Common()
        {
            var t = new EcoKinds();
            //             id       name    per ha young lasts starves weight eats  searches finds strays roots  grass earth paved water   spring summer autumn winter
            t.Put(Make("grass", Tongue.S("草"), 3000, 17, 1, 20, 1, 0, 1, 0, 0, .05, new[] { 1, .8, 0, 0.0 }, new[] { 1.1, 1, .6, .1 }));
            t.Put(Make("cod", Tongue.S("鳕鱼"), 300, 2.5, 3, 20, 3, 0, 1, 1, 12, 0, new[] { 0, 0, 0, 1.0 }, new[] { 1.6, 1.2, .8, .4 }));
            t.Put(Make("rabbit", Tongue.S("兔"), 70, 6, .8, 6, 1.5, .12, 600, 0, 20, 0, new[] { 1, .8, .03, 0 }, new[] { 1.6, 1.4, .7, .3 }, new EcoFood("grass")));
            t.Put(Make("rat", Tongue.S("鼠"), 12000, 8, .8, 5, .25, .03, 400, .005, 25, 0, new[] { .3, .4, 1, 0 }, new[] { 1.2, 1.2, 1, .6 },
                new EcoFood("grain"), new EcoFood("landed_fish", .5)));
            t.Put(Make("gull", Tongue.S("海鸥"), 6000, 1.5, 6, 10, 1, .25, 1000, .0005, 40, 0, new[] { .2, .3, .6, 1 }, new[] { 2, 1.4, .4, .2 },
                new EcoFood("cod", .05), new EcoFood("landed_fish")));
            t.Put(Make("wolf", Tongue.S("狼"), 1.2, .9, 5, 14, 40, 2, 30, .05, 40, 0, new[] { 1, 1, .02, 0 }, new[] { 2.2, 1.4, .3, .1 }, new EcoFood("rabbit")));
            t.Put(Lying("grain", Tongue.S("粮"), 1));
            t.Put(Lying("landed_fish", Tongue.S("堆着的鱼"), 3));
            return t;
        }

        /// <summary>
        /// A world's own table: the common one, then each kind the world says, in order; then, when `there` is given, only those (what they
        /// eat that is not there they go without). Nothing is refused; what was changed is in Notes.
        /// </summary>
        public static EcoKinds World(IEnumerable<EcoKindSaid> said, IEnumerable<string> there = null)
        {
            var t = Common();
            foreach (var s in said ?? Enumerable.Empty<EcoKindSaid>())
            {
                string id = (s.Id ?? "").Trim();
                if (id.Length == 0)
                {
                    t.Notes.Add("a kind without an id was left out");
                    continue;
                }
                EcoKind start = null;
                if ((s.Like ?? "").Length > 0)
                {
                    start = t.Of(s.Like);
                    if (start == null)
                        t.Notes.Add(id + ": like \"" + s.Like + "\", which there is none of; it starts from " + (t.Of(id) != null ? "the " + id + " there was" : "a rabbit"));
                }
                start = start ?? t.Of(id);
                if (start == null)
                {
                    start = t.Of("rabbit");
                    if ((s.Like ?? "").Length == 0)
                        t.Notes.Add(id + ": it does not say what it is like; it starts from a rabbit");
                }
                var k = start.Copy(id, string.IsNullOrWhiteSpace(s.Name) ? (start.Id == id ? start.Name : id) : s.Name.Trim());
                foreach (var pair in s.Values)
                {
                    var trait = EcoTrait.Named(pair.Key);
                    if (trait == null)
                    {
                        t.Notes.Add(id + ": \"" + pair.Key + "\" is not a trait the rules read (" + string.Join(", ", EcoTrait.All.Select(p => p.Name)) + "); left out");
                        continue;
                    }
                    k[trait] = pair.Value;
                    if (k[trait] != pair.Value)
                        t.Notes.Add(id + ": " + trait.Name + " " + Show(pair.Value) + " is out of " + Show(trait.Least) + ".." + Show(trait.Most) + "; " + Show(k[trait]) + " is used");
                }
                if (s.Foods != null)
                {
                    k.Foods.Clear();
                    k.Foods.AddRange(s.Foods.Select(f => new EcoFood(f.Of, double.IsNaN(f.Readily) ? 0 : Math.Max(0, Math.Min(100, f.Readily)))));
                }
                t.Put(k);
            }
            if (there != null)
            {
                var here = new HashSet<string>(there, StringComparer.Ordinal);
                foreach (string id in here.Where(id => t.IndexOf(id) < 0).OrderBy(id => id, StringComparer.Ordinal))
                    t.Notes.Add("there is no kind \"" + id + "\" to be here");
                var kept = t._list.Where(k => here.Contains(k.Id)).ToList();
                t._list.Clear();
                t._byId.Clear();
                foreach (var k in kept)
                    t.Put(k);
            }
            foreach (var k in t._list)
                foreach (var f in k.Foods.Where(f => t.IndexOf(f.Of) < 0))
                    t.Notes.Add(k.Id + " eats \"" + f.Of + "\", which there is none of here");
            return t;
        }

        static string Show(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
    }
}
