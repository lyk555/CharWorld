using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GenerationGame.Lua;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// One person who lives in a built world: who (an id, a name), how they look (the folder of their character code, relative to the
    /// world's life folder: "people/p1"), where they stand when nothing else says (the scene's metres and axes, Blender's: Z up) and which
    /// way they face (degrees counter-clockwise from +X seen from above, as the scene's views turn). A resident also has a home, a work,
    /// a nature and a habit: what an ordinary day of theirs is (Docs/LivingWorld_Plan_20261128.md 7.2); someone the player just put
    /// somewhere has none of these and stands where they were put.
    /// </summary>
    public sealed class LifePerson
    {
        /// <summary>A copy for one world to change as its days go (a marriage moves the home, a hire the work): the rest is shared.</summary>
        public LifePerson Copy() => (LifePerson)MemberwiseClone();

        public string Id = "";
        public string Name = "";
        public string Code = "";
        public double[] At = new double[3];
        public bool HasAt;
        public double Face;
        /// <summary>Places (ids) or "" for none.</summary>
        public string Home = "", Work = "";
        /// <summary>
        /// In a world: where the town's code had them live and work, and at what wage, when the world last took it (LifeWorld.TakeTown);
        /// null before. What the code changes since is the code's; what the world changed (a wedding, a hiring) stays the world's.
        /// </summary>
        public string CodeHome, CodeWork;
        public double? CodeWage;
        /// <summary>Their nature: a few numbers from 0 to 1 (social, curious, diligent are the ones the program reads; others are kept).</summary>
        public SortedDictionary<string, double> Nature = new SortedDictionary<string, double>(StringComparer.Ordinal);
        public List<LifeHabitStep> Habit = new List<LifeHabitStep>();
        /// <summary>Put in by the player (written in placed.lua by the program), not by the world's own life code.</summary>
        public bool Placed;
        /// <summary>Brought in by the world itself (a newcomer): not in the town's code, so the code read again does not take them away.</summary>
        public bool OfTheWorld;
        /// <summary>Coins they have at the start; earned for each hour of work and spent on it (a keeper's flour, a smith's iron).</summary>
        public double Money = 20, Wage, Cost;
        /// <summary>
        /// How they look, in words for the character agent (who makes their code into people/&lt;id&gt;), or the kind they are one of
        /// (their code is the kind's, in kinds/&lt;kind&gt;) and which one of it (character.variant(), 1 the first). Code given outright
        /// (a placed person, a hand-written one) has neither.
        /// </summary>
        public string Who = "", Kind = "";
        public int Variant = 1;
        /// <summary>What they wear (life.person{ dress = { ... } }), as JSON; "" not said (then a kind's, or the world's own person of that name).</summary>
        [LifeNotSaved]
        public string Dress = "";
        /// <summary>
        /// Who they are, how they talk, what they want and what they would never do, in words (7.1): what someone speaking as them
        /// goes by (the player talking to them freely, LifeSay). A kind's own, for one of the kind that has none of its own.
        /// </summary>
        public string About = "", Voice = "", Wants = "", Never = "";
        /// <summary>How old they are when the world begins (life.person{ age }; null: not said), "f" or "m" ("" not said), who their parents are (ids).</summary>
        public double? Age;
        public string Sex = "";
        public List<string> Parents;
        /// <summary>In a world: the day the code gave them, once the world has given them another (they grew up, took a shop over, gave up work); null: the code's stands. And the name their family goes by, for one born here.</summary>
        public List<LifeHabitStep> CodeHabit;
        public string Family = "";
        /// <summary>The look the code gave them, once the world has given them another (they grew into another work); null: the code's stands.</summary>
        public string CodeLook;

        public double Trait(string name, double otherwise = .5) => Nature.TryGetValue(name, out double v) ? v : otherwise;
    }

    /// <summary>One step of an ordinary day: from this hour (0 to 24), be at this place or spot doing this.</summary>
    public sealed class LifeHabitStep
    {
        public double From;
        public string At = "";
        public string Doing = "";
    }

    /// <summary>
    /// A place people go to: a house, a shop, the tavern, the square. At is where one arrives (in front of the door, or the middle of a
    /// square); Inside means arriving is going in (the body is not seen until they come out); Open is its hours (null: always open);
    /// the keeper opens it.
    /// </summary>
    /// <summary>A plot of free land (M6): where it is (its middle on the ground), how wide and deep (metres), its name in words.</summary>
    public sealed class LifePlot
    {
        public string Id = "", Name = "";
        public double[] At = new double[3];
        public double Width = 8, Depth = 6;
    }

    /// <summary>The town's week (M5): how many days, and which of them nobody works (1 the first day of the week).</summary>
    public sealed class LifeCalendar
    {
        public int Week = 7, Rest = 7;
        /// <summary>How many days a season has (life.calendar{ season = 7 }); 0: no seasons.</summary>
        public int Season;
        /// <summary>How many days each season has, spring to winter, when they are not all as long (life.calendar{ season = { winter = 20 } }); null: Season each.</summary>
        public int[] Days;
        /// <summary>The first day's season: 0 spring, 1 summer, 2 autumn, 3 winter.</summary>
        public int Starts;
    }

    public sealed class LifePlace
    {
        /// <summary>A copy for one world to change (who keeps it, after a succession).</summary>
        public LifePlace Copy() => (LifePlace)MemberwiseClone();

        public string Id = "", Name = "", Kind = "";
        public double[] At = new double[3];
        public double Face;
        public double[] Open;
        /// <summary>In a world: shut to everyone for now (a plague, nobody to keep it), whatever its hours.</summary>
        public bool Shut;
        public string Keeper = "";
        /// <summary>In a world: who the town's code had keep it when the world last took it (null before; as CodeHome).</summary>
        public string CodeKeeper;
        public bool Inside;
        /// <summary>How hot a fire there is here (degrees; life.place heat); 0: by what the place is (LifeWorld.HeatAt).</summary>
        public double Heat;
        /// <summary>Under a roof though not gone into (a gallery, a shed: life.place{ shelter = true }): rain does not keep people from it.</summary>
        public bool Shelter;
        /// <summary>
        /// The scene object it is in (a house's name in the scene), when it is gone into: where people inside it stand is looked for
        /// in that building (else in the one nearest its point).
        /// </summary>
        public string Building = "";
        /// <summary>
        /// Whether the life code gave its point (at): a place in a building may leave it out, and its door, as the scene's code says
        /// it (Ways), is its point; given, it says which door (the nearest).
        /// </summary>
        public bool HasAt = true;
        /// <summary>The point the life code gave (null when none): which door is the place's, when its building has several.</summary>
        public double[] Given;
        /// <summary>
        /// The ways into its building, as asked of the scene's code (LifeTown.TakeWays): empty when nothing has been asked yet. The
        /// first is the one its point is at.
        /// </summary>
        public List<LifeWayIn> Ways = new List<LifeWayIn>();

        /// <summary>Made by the world itself (a building site, a house built): not in the town's code, so the code read again keeps it.</summary>
        public bool OfTheWorld;
        /// <summary>Gone from the town's code while the world lives: shut for good (it stays in the list: what was said of it still is).</summary>
        public bool Gone;

        public bool OpenAt(double hour) => !Gone && !Shut && (Open == null || (Open[0] <= Open[1] ? hour >= Open[0] && hour < Open[1] : hour >= Open[0] || hour < Open[1]));
    }

    /// <summary>
    /// A way into a building, as the scene's code says it (a question asked of the code, SceneAgent's SceneAsk): a point outside on
    /// the ground before the opening, a point inside on the floor past it, and how wide it is. Metres, the scene's frame.
    /// </summary>
    public sealed class LifeWayIn
    {
        public double[] Outside = new double[3], Inside = new double[3];
        public double Width;
    }

    /// <summary>A spot in a place where one person stands (or later sits, leans): the counter, a place at a table, a bench.</summary>
    public sealed class LifeSpot
    {
        public string Id = "", Place = "", Kind = "stand";
        public double[] At = new double[3];
        public double Face;
    }

    /// <summary>
    /// A kind of people (Docs/LivingWorld_Plan_20261128.md 5): one character code makes each of them a little different (by
    /// character.variant()), made once by the character agent from Who into kinds/&lt;id&gt;; each person of the kind has a life of their own.
    /// </summary>
    public sealed class LifeKind
    {
        /// <summary>What they wear, as JSON (a list of choices in place of one: each of the kind takes the next).</summary>
        [LifeNotSaved]
        public string Dress = "";

        public string Id = "", Name = "", Who = "";
        /// <summary>How the kind talk, what they want and would never do (LifePerson's, for those of them without their own).</summary>
        public string Voice = "", Wants = "", Never = "";
        /// <summary>From how old to how old they are when the world begins (life.kind{ ages }; null: not said); "f" or "m" ("" not said).</summary>
        public double[] Ages;
        public string Sex = "";
        public string Code => LifeCode.KindsFolder + "/" + Id;
    }

    /// <summary>How one person stands with another at the start: close (-1, enemies, to 1), and why.</summary>
    public sealed class LifeBondCode
    {
        public string From = "", To = "", Why = "";
        public double Close;
    }

    /// <summary>A debt at the start: the debtor owes the creditor so many coins, for something.</summary>
    public sealed class LifeDebt
    {
        public string Debtor = "", Creditor = "", Why = "";
        public double Amount;
        /// <summary>Since when (game seconds; the start for a debt in the code) and the last time it was asked for.</summary>
        public double Since, Asked = double.NegativeInfinity;
        /// <summary>Asked and promised: not asked again before this.</summary>
        public double Promised = double.NegativeInfinity;
    }

    /// <summary>Something someone knows at the start, said of someone (about): a rumour to pass on; bad: it does them no credit.</summary>
    public sealed class LifeKnowCode
    {
        public string Who = "", About = "", Text = "";
        public bool Bad;
    }

    /// <summary>Something someone means to do at the start (collect, avoid, apologise, makeup), with whom (and about whom), and why.</summary>
    public sealed class LifePlanCode
    {
        public string Who = "", Kind = "", Target = "", Other = "", Why = "";
    }

    /// <summary>The people of a built world and the places they live in, as its life code makes them.</summary>
    public sealed partial class LifeTown
    {
        public List<LifePerson> People = new List<LifePerson>();
        public List<LifePlace> Places = new List<LifePlace>();
        public List<LifeSpot> Spots = new List<LifeSpot>();
        public List<LifeKind> Kinds = new List<LifeKind>();
        /// <summary>Where and when the town is, in words (life.town{ about }): told to the character agent with every look it makes.</summary>
        public string About = "";
        /// <summary>What living costs each grown-up a day (rent, dues, candles: it leaves the town), with trade; life.town{ upkeep }.</summary>
        public double Upkeep;
        /// <summary>What the code sows: how people stand with each other, who owes whom, what is said, what someone means to do.</summary>
        public List<LifeBondCode> Bonds = new List<LifeBondCode>();
        public List<LifeDebt> Debts = new List<LifeDebt>();
        public List<LifeKnowCode> Knows = new List<LifeKnowCode>();
        public List<LifePlanCode> Plans = new List<LifePlanCode>();
        /// <summary>The world's own rules, the numbers it runs by and what it says of its materials (rules.json); the usual ones when it says nothing.</summary>
        public LifeRules Rules = LifeRules.Usual;
        /// <summary>People the placed code took away (ids from the world's own code).</summary>
        public List<string> Left = new List<string>();
        /// <summary>People whose look the god changed from what the town's code gives them, and the folder of their own code (placed.lua).</summary>
        public SortedDictionary<string, string> Looks = new SortedDictionary<string, string>(StringComparer.Ordinal);
        /// <summary>The character world: what the god dressed somebody in (life.dress in placed.lua), as JSON, by their id ("player" too).</summary>
        public SortedDictionary<string, string> Dressed = new SortedDictionary<string, string>(StringComparer.Ordinal);
        /// <summary>What animals, their species, things and kinds of vehicles are drawn in (dress = { ... } in the town's code), as JSON, by their id.</summary>
        public SortedDictionary<string, string> Colours = new SortedDictionary<string, string>(StringComparer.Ordinal);

        internal void TakeColours(Newtonsoft.Json.Linq.JObject said, string id)
        {
            if (said["dress"] is Newtonsoft.Json.Linq.JObject dress)
                Colours[id] = dress.ToString(Newtonsoft.Json.Formatting.None);
            said.Remove("dress");
        }

        /// <summary>The colours of the first of these ids that has some, the god's word before the code's; "" none.</summary>
        public string ColoursOf(params string[] ids)
        {
            foreach (string id in ids)
                if (Dressed.TryGetValue(id, out string worn) || Colours.TryGetValue(id, out worn))
                    return worn;
            return "";
        }
        /// <summary>The town's weather (life.weather); null: always clear.</summary>
        public LifeClimate Climate;
        /// <summary>The week and its day of rest (life.calendar); null: every day is a working day.</summary>
        public LifeCalendar Calendar;
        /// <summary>Free land a resident may build on (life.plot, M6).</summary>
        public List<LifePlot> Plots = new List<LifePlot>();

        /// <summary>The ways into the buildings the scene's code has said, by the building's name in the scene (TakeWays).</summary>
        public Dictionary<string, List<LifeWayIn>> WaysInto = new Dictionary<string, List<LifeWayIn>>(StringComparer.Ordinal);
        /// <summary>
        /// What a house a resident builds on a plot is called in the scene: this and the plot's id (the host's naming; empty: the
        /// world does not know, and a finished house is gone into by its plot's point).
        /// </summary>
        public string HousePrefix = "";

        /// <summary>
        /// The ways into the buildings, as the scene's code says them (by the building's name in the scene): each place in a building
        /// takes that building's ways, the one nearest the point the life code gave first; a place gone into (inside, or given no point)
        /// is at that door (one kept outside by the building, a tavern's tables, keeps its own point and goes in by the door in the rain).
        /// Places in a building the scene has said nothing of keep their point (none given: the building's name is all there is, and
        /// they are put at the town's middle until it is asked). Returns the buildings named by places that no way leads into.
        /// </summary>
        public List<string> TakeWays(IReadOnlyDictionary<string, List<LifeWayIn>> ways)
        {
            WaysInto = ways == null ? new Dictionary<string, List<LifeWayIn>>(StringComparer.Ordinal)
                : ways.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
            var unknown = new List<string>();
            foreach (var place in Places.Where(p => p.Building.Length > 0))
            {
                if (ways == null || !ways.TryGetValue(place.Building, out var into) || into.Count == 0)
                {
                    place.Ways = new List<LifeWayIn>();
                    if (place.Given != null)
                        place.At = (double[])place.Given.Clone();
                    if (!unknown.Contains(place.Building))
                        unknown.Add(place.Building);
                    continue;
                }
                var given = place.Given;
                double Off(LifeWayIn w) => given == null ? 0 : Math.Pow(w.Outside[0] - given[0], 2) + Math.Pow(w.Outside[1] - given[1], 2);
                place.Ways = into.OrderBy(Off).ToList();
                if (place.Inside || given == null)
                    place.At = (double[])place.Ways[0].Outside.Clone();
            }
            // A place with no point of its own and no way known yet: at the middle of the others, until its building is asked about.
            var known = Places.Where(p => p.HasAt || p.Ways.Count > 0).ToList();
            foreach (var place in Places.Where(p => !p.HasAt && p.Ways.Count == 0))
                place.At = known.Count == 0 ? new double[3]
                    : new[] { known.Average(p => p.At[0]), known.Average(p => p.At[1]), known.Average(p => p.At[2]) };
            return unknown;
        }
        /// <summary>Trade (life.goods, life.make, life.trade, life.ship, life.larder; LifeTrade): none, and the town lives as without it.</summary>
        /// <summary>Things with a name (life.thing) and who mends each kind (life.mend): LifeThings.</summary>
        public List<LifeNamedThing> Things = new List<LifeNamedThing>();
        public List<LifeMend> Mends = new List<LifeMend>();

        /// <summary>The furniture the scene's code has said (TakeFurniture; LifeFurniture), by piece.</summary>
        public List<LifeFurniture> Furniture = new List<LifeFurniture>();
        Dictionary<string, List<LifeFurniture>> _furnitureOf;

        /// <summary>The scene's furniture, as its code says it (a kept question's answer: LifeFurniture.Read); null or none: none.</summary>
        public void TakeFurniture(IEnumerable<LifeFurniture> pieces)
        {
            Furniture = pieces?.ToList() ?? new List<LifeFurniture>();
            _furnitureOf = null;
        }

        /// <summary>
        /// A place's furniture: what is part of its building (in it or by its door, Outside); a place in the open (a market, a quay), the
        /// stalls, wells and moorings within 15 m of its point that are not in a building.
        /// </summary>
        public IReadOnlyList<LifeFurniture> FurnitureOf(LifePlace place)
        {
            if (place == null || Furniture.Count == 0)
                return new List<LifeFurniture>();
            if (_furnitureOf == null)
                _furnitureOf = new Dictionary<string, List<LifeFurniture>>(StringComparer.Ordinal);
            if (!_furnitureOf.TryGetValue(place.Id, out var list))
            {
                if (place.Building.Length > 0)
                    list = Furniture.Where(p => p.Building == place.Building).ToList();
                else
                {
                    var buildings = new HashSet<string>(Places.Select(p => p.Building).Where(b => b.Length > 0), StringComparer.Ordinal);
                    list = Furniture.Where(p => (p.Kind == "stall" || p.Kind == "well" || p.Kind == "mooring" || p.Kind == "pile") && !buildings.Contains(p.Building)
                        && Math.Sqrt((p.At[0] - place.At[0]) * (p.At[0] - place.At[0]) + (p.At[1] - place.At[1]) * (p.At[1] - place.At[1])) <= 15).ToList();
                }
                _furnitureOf[place.Id] = list;
            }
            return list;
        }

        public List<LifeGoods> Goods = new List<LifeGoods>();
        public List<LifeMake> Makes = new List<LifeMake>();
        public List<LifeTrade> Trades = new List<LifeTrade>();
        public LifeShip Ship;
        /// <summary>Who knows a craft how well (life.knows{ who, make, skill }).</summary>
        public List<LifeSkillCode> Skills = new List<LifeSkillCode>();
        public Dictionary<string, SortedDictionary<string, double>> Larders = new Dictionary<string, SortedDictionary<string, double>>(StringComparer.Ordinal);

        /// <summary>
        /// The town as one world lives it (M5, Docs/SocialSim_Architecture_20261204.md 31): its people and places copied, so what the
        /// world changes in them as the days go (a home after a marriage, work after a hire, who keeps a shop) is that world's alone;
        /// two worlds of the same town (the one shown and the one thinking ahead) never touch each other's. The rest is shared as it is.
        /// </summary>
        public LifeTown ForWorld()
        {
            var copy = (LifeTown)MemberwiseClone();
            // Its own lookup (two worlds of a town live on two threads).
            copy._furnitureOf = null;
            copy.People = People.Select(p =>
            {
                var c = p.Copy();
                c.CodeHome = p.Home;
                c.CodeWork = p.Work;
                c.CodeWage = p.Wage;
                return c;
            }).ToList();
            copy.Places = Places.Select(p =>
            {
                var c = p.Copy();
                c.CodeKeeper = p.Keeper;
                return c;
            }).ToList();
            copy.Trades = Trades.Select(x => new LifeTrade { Who = x.Who, CodeWho = x.Who, OfTheWorld = x.OfTheWorld, Sells = new List<string>(x.Sells), Buys = new List<string>(x.Buys), Keep = new SortedDictionary<string, double>(x.Keep, StringComparer.Ordinal) }).ToList();
            return copy;
        }

        /// <summary>An id not yet taken: p1, p2, ...</summary>
        public string NewId()
        {
            for (int n = 1; ; ++n)
                if (People.All(p => p.Id != "p" + n) && Left.All(id => id != "p" + n))
                    return "p" + n;
        }

        public LifePlace Place(string id) => Places.FirstOrDefault(p => p.Id == id);
        public LifeSpot Spot(string id) => Spots.FirstOrDefault(s => s.Id == id);
        public LifePerson Person(string id) => People.FirstOrDefault(p => p.Id == id);
        public LifeKind Kind(string id) => Kinds.FirstOrDefault(k => k.Id == id);
    }

    /// <summary>
    /// A built world's life kept as code (Docs/LivingWorld_Plan_20261128.md 4), in the world's life folder: life.lua is the world's own
    /// (hand-written for now, the residents' agent later), placed.lua is what the program writes when the player puts someone somewhere
    /// or asks someone to leave. Both are run in one Lua sandbox, life.lua first. The code says:
    /// life.place{ id, name, kind, at, face, open = {from, to}, keeper, inside, building, shelter } (a place in a building may leave at out:
    /// its point is then the building's door as the scene's code says it, LifeTown.TakeWays), life.spot{ id, place, at, face, kind },
    /// life.weather{ clear, cloudy, rain, storm, lasts, swing, wind_from, warmth = { spring, summer, autumn, winter }, spring = { clear, cloudy, rain, storm }, summer, autumn, winter,
    /// spells = { { day, from, to, sky } } }, life.calendar{ week, rest, season, starts },
    /// life.person{ id, name, code, at, face, home, work, nature = { social = .7 } } (returns the id), life.habit(id, { { from = 5.5,
    /// at = "bakery", doing = "work" }, ... }), life.leave("id"). A mistake fails the run with the file and line it is on; a name that
    /// is not anything fails after the run, saying which names there are. Nothing is guessed.
    /// </summary>
    public static class LifeCode
    {
        /// <summary>The world's own code, the program's placed people and the folder of the people's own code, all in the life folder.</summary>
        public const string FileName = "life.lua", PlacedName = "placed.lua", PeopleFolder = "people", KindsFolder = "kinds";
        public const double TimeoutSeconds = 5;

        static readonly Regex IdPattern = new Regex("^[A-Za-z0-9_.-]{1,64}$");

        const string Prelude = @"
local pack, unpack, pcall, error, tostring, type, pairs, concat = table.pack, table.unpack, pcall, error, tostring, type, pairs, table.concat
local function call(f, ...)
  local r = pack(pcall(f, ...))
  if not r[1] then error((tostring(r[2]):gsub('^[^:]*prelude:%d+: ', '')), 3) end
  return unpack(r, 2, r.n)
end
local function three(t) if type(t) == 'table' then return t[1], t[2], t[3] end return nil, nil, nil end
local function taken(t, what, example)
  if type(t) ~= 'table' then error(what .. ' takes a table: ' .. example, 3) end
  return t
end
life = {}
function life.person(o)
  taken(o, 'life.person', 'life.person{ id = ..., code = ..., home = ... }')
  local nature = {}
  if type(o.nature) == 'table' then for k, v in pairs(o.nature) do nature[#nature + 1] = tostring(k) .. '=' .. tostring(v) end
  elseif o.nature ~= nil then error('life.person: nature is a table of numbers from 0 to 1: nature = { social = .7 }', 2) end
  local x, y, z = three(o.at)
  if o.at ~= nil and type(o.at) ~= 'table' then error('life.person: at is {x, y, z} in metres', 2) end
  call(__life_person, o.id, o.name, o.code, o.at ~= nil, x, y, z, o.face, o.home, o.work, concat(nature, ';'), o.money, o.wage, o.cost, o.who, o.kind, o.variant, o.about, o.voice, o.wants, o.never)
  if o.dress ~= nil then call(__life_dress, 'person', o.id, __life_json(o.dress, 0)) end
  return o.id
end
function life.kind(o)
  taken(o, 'life.kind', 'life.kind{ id = ""fisher"", who = ""fishermen: sunburnt, ..."" }')
  call(__life_kind, o.id, o.name, o.who, o.voice, o.wants, o.never)
  if o.dress ~= nil then call(__life_dress, 'kind', o.id, __life_json(o.dress, 0)) end
  return o.id
end
function life.plot(o)
  taken(o, 'life.plot', 'life.plot{ id = ""plot.east"", name = ""东头空地"", at = {x, y, z}, size = {w, d} }')
  local x, y, z = three(o.at)
  local w, d = nil, nil
  if type(o.size) == 'table' then w, d = o.size[1], o.size[2] end
  call(__life_plot, o.id, o.name, x, y, z, w, d)
  return o.id
end
function life.calendar(o)
  taken(o, 'life.calendar', 'life.calendar{ week = 7, rest = 7, season = 7, starts = ""summer"" }')
  local s = type(o.season) == 'table' and o.season or {}
  for k in pairs(s) do if k ~= 'spring' and k ~= 'summer' and k ~= 'autumn' and k ~= 'winter' and k ~= 'each' then error('life.calendar: season is days (7), or a table of them: { each = 7, winter = 20 }', 2) end end
  call(__life_calendar, o.week, o.rest, type(o.season) == 'table' and (s.each or 7) or o.season, o.starts, s.spring, s.summer, s.autumn, s.winter)
end
function life.town(o)
  taken(o, 'life.town', 'life.town{ about = ""a walled harbour town of the Middle Ages, ..."" }')
  call(__life_town, o.about, o.upkeep)
end
function life.bond(a, b, close, why, back) call(__life_bond, a, b, close, why, back) end
function life.owes(debtor, creditor, amount, why) call(__life_owes, debtor, creditor, amount, why) end
function life.knows(who, o)
  if type(who) == 'table' then return call(__life_skill, who.who, who.make, who.skill) end
  taken(o, 'life.knows', 'life.knows(""wang"", { about = ""tie"", text = ""..."", bad = true })')
  call(__life_knows, who, o.about, o.text, o.bad)
end
function life.plan(who, o)
  taken(o, 'life.plan', 'life.plan(""zhou"", { kind = ""collect"", who = ""tie"", why = ""..."" })')
  call(__life_plan, who, o.kind, o.who, o.other, o.why)
end
function life.place(o)
  taken(o, 'life.place', 'life.place{ id = ..., kind = ..., at = {x, y, z} }')
  local x, y, z = three(o.at)
  local from, to = nil, nil
  if type(o.open) == 'table' then from, to = o.open[1], o.open[2] elseif o.open ~= nil then error('life.place: open is {from, to} in hours: open = {6, 18}', 2) end
  call(__life_place, o.id, o.name, o.kind, x, y, z, o.face, from, to, o.keeper, o.inside, o.building, o.shelter, o.heat)
  return o.id
end
function life.spot(o)
  taken(o, 'life.spot', 'life.spot{ id = ..., place = ..., at = {x, y, z}, face = ... }')
  local x, y, z = three(o.at)
  call(__life_spot, o.id, o.place, x, y, z, o.face, o.kind)
  return o.id
end
function life.habit(who, steps)
  if type(steps) ~= 'table' then error('life.habit takes the person and a list of steps: life.habit(""baker"", { { from = 5, at = ""bakery"", doing = ""work"" } })', 2) end
  call(__life_habit_begin, who)
  for i, s in ipairs(steps) do
    if type(s) ~= 'table' then error('life.habit: step ' .. i .. ' is a table: { from = 5, at = ""bakery"", doing = ""work"" }', 2) end
    call(__life_habit, who, i, s.from, s.at, s.doing)
  end
end
function life.weather(o)
  taken(o, 'life.weather', 'life.weather{ clear = .5, cloudy = .25, rain = .2, storm = .05, lasts = 8 }')
  if o.spells ~= nil and type(o.spells) ~= 'table' then error('life.weather: spells is a list: spells = { { day = 3, from = 6, to = 20, sky = ""storm"" } }', 2) end
  call(__life_weather, o.clear, o.cloudy, o.rain, o.storm, o.lasts, o.swing, o.wind_from)
  if o.warmth ~= nil then
    if type(o.warmth) ~= 'table' then error('life.weather: warmth is how warm each season is on the whole, degrees: warmth = { spring = 12, summer = 21, autumn = 13, winter = 2 }', 2) end
    for k, v in pairs(o.warmth) do call(__life_season_warmth, tostring(k), v) end
  end
  for _, season in ipairs({ 'spring', 'summer', 'autumn', 'winter' }) do
    local s = o[season]
    if s ~= nil then
      if type(s) ~= 'table' then error('life.weather: ' .. season .. ' is that season\'s shares: ' .. season .. ' = { clear = .3, cloudy = .3, rain = .3, storm = .1 }', 2) end
      call(__life_season_weather, season, s.clear, s.cloudy, s.rain, s.storm)
    end
  end
  for i, w in ipairs(o.spells or {}) do
    if type(w) ~= 'table' then error('life.weather: spell ' .. i .. ' is a table: { day = 3, from = 6, to = 20, sky = ""storm"" }', 2) end
    call(__life_spell, i, w.day, w.from, w.to, w.sky)
  end
end
local function pairs_of(t, what)
  if t == nil then return '' end
  if type(t) ~= 'table' then error(what .. ' is a table of goods and numbers: { flour = 1 }', 3) end
  local out = {}
  for k, v in pairs(t) do out[#out + 1] = tostring(k) .. '=' .. tostring(v) end
  table.sort(out)
  return concat(out, ';')
end
local function list_of(t, what)
  if t == nil then return '' end
  if type(t) ~= 'table' then error(what .. ' is a list of goods: { ""bread"" }', 3) end
  local out = {}
  for _, v in ipairs(t) do out[#out + 1] = tostring(v) end
  return concat(out, ';')
end
function life.goods(o)
  taken(o, 'life.goods', 'life.goods{ id = ""fish"", name = ""鱼"", price = 2, food = true }')
  call(__life_goods, o.id, o.name, o.price, o.food, o.fuel, o.size, o.per, o.pack, o.made, o.keeps, o.wet, o.shiny, o.does ~= nil and __life_json(o.does, 0) or nil, o.stuff, o.kg)
  return o.id
end
function life.make(o)
  taken(o, 'life.make', 'life.make{ who = ""zhou"", makes = ""bread"", per_hour = 5, uses = { flour = 1 } }')
  call(__life_make, o.who, o.kind, o.makes, o.per_hour, pairs_of(o.uses, 'life.make: uses'), o.rain, __life_json({ id = o.id, name = o.name, needs = o.needs, heat = o.heat, at = o.at, hard = o.hard, work = o.work, tend = o.tend, ground = o.ground }, 0))
end
function life.trade(o)
  taken(o, 'life.trade', 'life.trade{ who = ""zhou"", sells = { ""bread"" }, keep = { bread = 20, flour = 30 } }')
  call(__life_trade, o.who, list_of(o.sells, 'life.trade: sells'), list_of(o.buys, 'life.trade: buys'), pairs_of(o.keep, 'life.trade: keep'))
end
function life.ship(o)
  taken(o, 'life.ship', 'life.ship{ at = ""quay"", every = 3, from = 9, to = 15, sells = { flour = 1 }, buys = { fish = 1.4 } }')
  call(__life_ship, o.at, o.every, o.from, o.to, pairs_of(o.sells, 'life.ship: sells'), pairs_of(o.buys, 'life.ship: buys'), o.vehicle)
end
function life.larder(home, t) call(__life_larder, home, pairs_of(t, 'life.larder')) end
function life.thing(o)
  taken(o, 'life.thing', 'life.thing{ id = ""boat.hai"", kind = ""boat"", name = ""阿海的船"", owner = ""hai"", at = ""pier3"", users = { ""he"" } }')
  if o.users ~= nil and type(o.users) ~= 'table' then error('life.thing: users is a list of people: users = { ""he"" }', 2) end
  local users = {}
  for _, v in ipairs(o.users or {}) do users[#users + 1] = tostring(v) end
  local more = { sails = o.sails, point = o.point, object = o.object, face = o.face, dress = o.dress }
  call(__life_thing, o.id, o.kind, o.name, o.owner, o.at, concat(users, ';'), __life_json(more, 0))
  return o.id
end
function life.mend(o)
  taken(o, 'life.mend', 'life.mend{ kind = ""boat"", by = ""mu"", days = 2, price = 20 }')
  call(__life_mend, o.kind, o.by, o.days, o.price)
end
function life.leave(id) call(__life_leave, id) end
-- Only in placed.lua (the program writes it): someone with a look of their own, their code in this folder.
function life.look(id, code) call(__life_look, id, code) end
function life.dress(id, worn) call(__life_dress, 'god', id, worn) end
-- The residents' agent keeps the town with this; in the town's own code, as the game runs it, it does nothing.
function life.save() end
";

        /// <summary>The people and places the world's code makes (no placed.lua), or null and why.</summary>
        public static LifeTown Evaluate(string code, out string error) => Evaluate(new[] { (FileName, code) }, out error);

        /// <summary>The people and places these files make, run in order in one sandbox, or null and why (the file and line, or the name).</summary>
        public static LifeTown Evaluate(IEnumerable<(string Name, string Code)> files, out string error)
        {
            using (var run = new LifeCodeRun())
            {
                foreach (var (name, code) in files)
                {
                    var ran = run.Run(code, name);
                    if (!ran.Ok)
                    {
                        error = ran.Error;
                        return null;
                    }
                }
                error = run.Check();
                return error.Length == 0 ? run.Town : null;
            }
        }

        /// <summary>The life functions on a sandbox, filling the town; current names the file running (placed.lua's people are the player's).</summary>
        internal static void Install(LuaSandbox lua, LifeTown town, Func<string> current)
        {
            lua.Register("__life_person", a => Person(town, a, current() == PlacedName));
            lua.Register("__life_kind", a => Kind(town, a));
            lua.Register("__life_dress", a => Dress(town, a));
            lua.Register("__life_town", a => About(town, a));
            lua.Register("__life_calendar", a => Calendar(town, a));
            lua.Register("__life_season_weather", a => SeasonWeather(town, a));
            lua.Register("__life_plot", a => Plot(town, a));
            lua.Register("__life_place", a => Place(town, a));
            lua.Register("__life_spot", a => Spot(town, a));
            lua.Register("__life_habit_begin", a => HabitBegin(town, a));
            lua.Register("__life_habit", a => Habit(town, a));
            lua.Register("__life_leave", a => Leave(town, a, current() == PlacedName));
            lua.Register("__life_look", a => Look(town, a));
            lua.Register("__life_bond", a => Bond(town, a));
            lua.Register("__life_owes", a => Owes(town, a));
            lua.Register("__life_knows", a => Knows(town, a));
            lua.Register("__life_plan", a => Plan(town, a));
            lua.Register("__life_weather", a => Weather(town, a));
            lua.Register("__life_season_warmth", a => SeasonWarmth(town, a));
            lua.Register("__life_goods", a => LifeTradeCode.Goods(town, a));
            lua.Register("__life_thing", a => LifeThingCode.Thing(town, a));
            lua.Register("__life_mend", a => LifeThingCode.Mend(town, a));
            lua.Register("__life_skill", a => LifeTradeCode.Skill(town, a));
            lua.Register("__life_make", a => LifeTradeCode.Make(town, a));
            lua.Register("__life_trade", a => LifeTradeCode.Trade(town, a));
            lua.Register("__life_ship", a => LifeTradeCode.Ship(town, a));
            lua.Register("__life_larder", a => LifeTradeCode.Larder(town, a));
            lua.Register("__life_spell", a => Spell(town, a));
            LifeAnimalCode.Install(lua, town, Id);
            LifeVehicleCode.Install(lua, town, Id);
            LifeHandleCode.Install(lua, town, Id);
            LifeAgeCode.Install(lua, town);
            LifeMachineCode.Install(lua, town, Id);
            LifeNatureCode.Install(lua, town, Id);
            var prelude = lua.Run(Prelude + LifeAnimalCode.Prelude + LifeVehicleCode.Prelude + LifeHandleCode.Prelude + LifeAgeCode.Prelude + LifeMachineCode.Prelude + LifeNatureCode.Prelude, "life.prelude", TimeoutSeconds);
            if (!prelude.Ok)
                throw new InvalidOperationException("life prelude: " + prelude.Error);
            if (World.Length > 0)
            {
                var world = lua.Run(World, WorldName, TimeoutSeconds);
                if (!world.Ok)
                    throw new InvalidOperationException("the built world's own words: " + world.Error);
            }
        }

        /// <summary>
        /// What the built world says of itself, as Lua, run before the town's code (the character world: where its buildings and the
        /// things in them are, life/host BuiltWorld): "" none. One world to a process.
        /// </summary>
        public static string World = "";
        public const string WorldName = "world";

        // What someone wears, as the character world draws its people (guide.md, folk): kept as it is written.
        static object Dress(LifeTown town, object[] a)
        {
            string id = Arg(a, 1) as string ?? "", dress = Arg(a, 2) as string ?? "";
            if (Arg(a, 0) as string == "god")
            {
                town.Dressed[id] = dress;
                if (town.People.FirstOrDefault(p => p.Id == id) is LifePerson them)
                    them.Dress = dress;
            }
            else if (Arg(a, 0) as string == "kind")
                town.Kind(id).Dress = dress;
            else if (town.People.FirstOrDefault(p => p.Id == id) is LifePerson person)
                person.Dress = dress;
            return null;
        }

        static object Arg(object[] a, int i) => i < a.Length ? a[i] : null;

        static string Id(object value, string what)
        {
            string id = value as string ?? throw new LuaSandbox.HostError($"{what} needs an id (a short name of letters and digits: id = \"p1\")");
            if (!IdPattern.IsMatch(id) || id.Trim('.').Length == 0)
                throw new LuaSandbox.HostError($"{what}: the id \"{id}\" may only have letters, digits, _ . - (at most 64)");
            return id;
        }

        static object Person(LifeTown town, object[] a, bool placed)
        {
            string id = Id(Arg(a, 0), "life.person");
            if (town.People.FirstOrDefault(p => p.Id == id) is LifePerson there)
            {
                // Someone the god put in whom the town's code has taken up since, under the same id: they live there now as it says.
                if (placed && !there.Placed)
                    return null;
                throw new LuaSandbox.HostError($"life.person: the id \"{id}\" is used twice");
            }
            string who = Arg(a, 14) as string ?? "", kindId = Arg(a, 15) as string ?? "";
            if (Arg(a, 14) != null && !(Arg(a, 14) is string) || Arg(a, 15) != null && !(Arg(a, 15) is string))
                throw new LuaSandbox.HostError($"life.person \"{id}\": who is how they look, in words; kind is the id of a life.kind");
            string code = Arg(a, 2) as string;
            var person = new LifePerson { Id = id, Name = Arg(a, 1) as string ?? "", Placed = placed, Who = who.Trim(), Kind = kindId };
            if (code != null)
            {
                if (code.Length == 0 || code.StartsWith("/") || code.Contains("\\") || code.Contains(":") || code.Split('/').Any(part => part == ".." || part.Length == 0))
                    throw new LuaSandbox.HostError($"life.person \"{id}\": code \"{code}\" must be a folder inside the life folder, like \"people/{id}\"");
                person.Code = code;
            }
            else if (kindId.Length > 0)
            {
                var kind = town.Kind(kindId) ?? throw new LuaSandbox.HostError($"life.person \"{id}\": no kind \"{kindId}\" yet (write life.kind first; kinds: {string.Join(", ", town.Kinds.Select(k => k.Id))})");
                if (person.Who.Length > 0)
                    throw new LuaSandbox.HostError($"life.person \"{id}\": one of the kind \"{kindId}\" looks as the kind does; give who or kind, not both");
                person.Code = kind.Code;
                // Which one of the kind: as given, else the next after those written so far.
                person.Variant = Arg(a, 16) == null ? town.People.Count(p => p.Kind == kindId) + 1 : (int)Math.Round(Number(Arg(a, 16), "variant", "life.person", id));
                if (person.Variant < 1 || person.Variant > 999)
                    throw new LuaSandbox.HostError($"life.person \"{id}\": variant is which one of the kind, from 1");
            }
            else if (person.Who.Length > 0)
                person.Code = PeopleFolder + "/" + id;
            else
                throw new LuaSandbox.HostError($"life.person \"{id}\" needs how they look: who (a sentence: \"a stout baker of fifty, flour on his apron\") or kind (one of a life.kind)");
            person.About = Words(Arg(a, 17), "about", "life.person", id);
            person.Voice = Words(Arg(a, 18), "voice", "life.person", id);
            person.Wants = Words(Arg(a, 19), "wants", "life.person", id);
            person.Never = Words(Arg(a, 20), "never", "life.person", id);
            person.HasAt = Arg(a, 3) is bool has && has;
            if (person.HasAt)
                person.At = new[] { Number(Arg(a, 4), "at[1]", "life.person", id), Number(Arg(a, 5), "at[2]", "life.person", id), Number(Arg(a, 6), "at[3]", "life.person", id) };
            person.Face = Arg(a, 7) == null ? 0 : Number(Arg(a, 7), "face", "life.person", id);
            person.Home = Name(Arg(a, 8), "home", id);
            person.Work = Name(Arg(a, 9), "work", id);
            foreach (string pair in (Arg(a, 10) as string ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = pair.IndexOf('=');
                string key = pair.Substring(0, eq);
                if (!double.TryParse(pair.Substring(eq + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || double.IsNaN(v))
                    throw new LuaSandbox.HostError($"life.person \"{id}\": nature.{key} must be a number from 0 to 1");
                person.Nature[key] = Math.Max(0, Math.Min(1, v));
            }
            if (Arg(a, 11) != null)
                person.Money = Math.Max(0, Number(Arg(a, 11), "money", "life.person", id));
            if (Arg(a, 12) != null)
                person.Wage = Math.Max(0, Number(Arg(a, 12), "wage", "life.person", id));
            if (Arg(a, 13) != null)
                person.Cost = Math.Max(0, Number(Arg(a, 13), "cost", "life.person", id));
            if (!person.HasAt && person.Home.Length == 0)
                throw new LuaSandbox.HostError($"life.person \"{id}\" needs somewhere to be: a home (home = \"house.1\") or where they stand (at = {{x, y, z}})");
            town.People.Add(person);
            return null;
        }

        static object Kind(LifeTown town, object[] a)
        {
            string id = Id(Arg(a, 0), "life.kind");
            if (town.Kind(id) != null)
                throw new LuaSandbox.HostError($"life.kind: the id \"{id}\" is used twice");
            string who = (Arg(a, 2) as string ?? "").Trim();
            if (who.Length == 0)
                throw new LuaSandbox.HostError($"life.kind \"{id}\" needs who: how the kind looks, in words (who = \"fishermen: sunburnt, rough short jackets, young and old\")");
            town.Kinds.Add(new LifeKind { Id = id, Name = Arg(a, 1) as string ?? "", Who = who, Voice = Words(Arg(a, 3), "voice", "life.kind", id),
                Wants = Words(Arg(a, 4), "wants", "life.kind", id), Never = Words(Arg(a, 5), "never", "life.kind", id) });
            return null;
        }

        /// <summary>Some words (who someone is, how they talk ...), or "" when not given.</summary>
        static string Words(object value, string what, string call, string id)
        {
            if (value == null)
                return "";
            if (!(value is string text))
                throw new LuaSandbox.HostError($"{call} \"{id}\": {what} is a sentence in words");
            return text.Trim();
        }

        static object Plot(LifeTown town, object[] a)
        {
            string id = Id(Arg(a, 0), "life.plot");
            if (town.Plots.Any(p => p.Id == id) || town.Places.Any(p => p.Id == id) || town.Spots.Any(s => s.Id == id))
                throw new LuaSandbox.HostError($"life.plot: the id \"{id}\" is used twice (plots, places and spots share names)");
            town.Plots.Add(new LifePlot
            {
                Id = id, Name = Arg(a, 1) as string ?? "",
                At = new[] { Number(Arg(a, 2), "at[1]", "life.plot", id), Number(Arg(a, 3), "at[2]", "life.plot", id), Number(Arg(a, 4), "at[3]", "life.plot", id) },
                Width = Arg(a, 5) == null ? 8 : Number(Arg(a, 5), "size[1]", "life.plot", id),
                Depth = Arg(a, 6) == null ? 6 : Number(Arg(a, 6), "size[2]", "life.plot", id),
            });
            return null;
        }

        static object Calendar(LifeTown town, object[] a)
        {
            double week = Arg(a, 0) != null ? Number(Arg(a, 0), "week", "life.calendar", "calendar") : 7;
            double rest = Arg(a, 1) != null ? Number(Arg(a, 1), "rest", "life.calendar", "calendar") : week;
            if (week < 2 || week > 30 || Math.Abs(week - Math.Round(week)) > 1e-9)
                throw new LuaSandbox.HostError("life.calendar: week is how many days a week has (7)");
            if (rest < 1 || rest > week || Math.Abs(rest - Math.Round(rest)) > 1e-9)
                throw new LuaSandbox.HostError("life.calendar: rest is which day of the week nobody works (1 to week; 7, the last)");
            town.Calendar = new LifeCalendar { Week = (int)week, Rest = (int)rest };
            if (Arg(a, 2) != null)
            {
                double season = Number(Arg(a, 2), "season", "life.calendar", "calendar");
                if (season < 1 || season > 365 || Math.Abs(season - Math.Round(season)) > 1e-9)
                    throw new LuaSandbox.HostError("life.calendar: season is how many days a season has (7)");
                town.Calendar.Season = (int)season;
                if (a.Skip(4).Any(x => x != null))
                    town.Calendar.Days = Enumerable.Range(0, 4).Select(i =>
                    {
                        if (Arg(a, 4 + i) == null)
                            return (int)season;
                        double days = Number(Arg(a, 4 + i), LifeWorld.SeasonIds[i], "life.calendar", "season");
                        if (days < 1 || days > 365)
                            throw new LuaSandbox.HostError("life.calendar: " + LifeWorld.SeasonIds[i] + " is how many days it has (1 to 365)");
                        return (int)Math.Round(days);
                    }).ToArray();
            }
            if (Arg(a, 3) != null)
            {
                int starts = Array.IndexOf(LifeWorld.SeasonIds, Arg(a, 3) as string ?? "");
                if (starts < 0)
                    throw new LuaSandbox.HostError("life.calendar: starts is the first day's season: spring, summer, autumn or winter");
                if (town.Calendar.Season == 0)
                    throw new LuaSandbox.HostError("life.calendar: starts needs season (how many days a season has): life.calendar{ season = 7, starts = \"summer\" }");
                town.Calendar.Starts = starts;
            }
            return null;
        }

        static object SeasonWeather(LifeTown town, object[] a)
        {
            int season = Array.IndexOf(LifeWorld.SeasonIds, Arg(a, 0) as string ?? "");
            var climate = town.Climate;
            double Share(int i, string name)
            {
                var v = Arg(a, i);
                if (v == null)
                    return 0;
                double d = v is long l ? l : v is double x ? x : double.NaN;
                if (double.IsNaN(d) || d < 0 || d > 1)
                    throw new LuaSandbox.HostError($"life.weather: {Arg(a, 0)}'s {name} is how much of that season's time the sky is like that, from 0 to 1");
                return d;
            }
            var shares = new LifeShares { Clear = Share(1, "clear"), Cloudy = Share(2, "cloudy"), Rain = Share(3, "rain"), Storm = Share(4, "storm") };
            if (shares.Clear + shares.Cloudy + shares.Rain + shares.Storm <= 0)
                throw new LuaSandbox.HostError($"life.weather: {Arg(a, 0)} needs some of clear, cloudy, rain, storm");
            climate.BySeason[season] = shares;
            return null;
        }

        static object About(LifeTown town, object[] a)
        {
            string about = (Arg(a, 0) as string ?? "").Trim();
            if (about.Length == 0)
                throw new LuaSandbox.HostError("life.town needs about: where and when the town is, in words (about = \"a walled harbour town of the Middle Ages\")");
            town.About = about;
            if (Arg(a, 1) != null)
            {
                double upkeep = Number(Arg(a, 1), "upkeep", "life.town", "town");
                if (upkeep < 0)
                    throw new LuaSandbox.HostError("life.town: upkeep is what living costs a day (coins: rent, dues, candles), 0 or more");
                town.Upkeep = upkeep;
            }
            return null;
        }

        static object Weather(LifeTown town, object[] a)
        {
            if (town.Climate != null)
                throw new LuaSandbox.HostError("life.weather is written once for the town");
            double Share(int i, string name)
            {
                var v = Arg(a, i);
                if (v == null)
                    return 0;
                double d = v is long l ? l : v is double x ? x : double.NaN;
                if (double.IsNaN(d) || d < 0 || d > 1)
                    throw new LuaSandbox.HostError($"life.weather: {name} is how much of the time the sky is like that, from 0 to 1");
                return d;
            }
            var climate = new LifeClimate { Clear = Share(0, "clear"), Cloudy = Share(1, "cloudy"), Rain = Share(2, "rain"), Storm = Share(3, "storm") };
            if (climate.Clear + climate.Cloudy + climate.Rain + climate.Storm <= 0)
                throw new LuaSandbox.HostError("life.weather needs some of clear, cloudy, rain, storm (how much of the time each is, 0 to 1): life.weather{ clear = .5, cloudy = .25, rain = .2, storm = .05 }");
            if (Arg(a, 4) != null)
            {
                double lasts = Arg(a, 4) is long l ? l : Arg(a, 4) is double d ? d : double.NaN;
                if (double.IsNaN(lasts) || lasts < 2 || lasts > 72)
                    throw new LuaSandbox.HostError("life.weather: lasts is about how many hours a sky goes on before the weather may turn, from 2 to 72");
                climate.Lasts = lasts;
            }
            if (Arg(a, 5) != null)
            {
                double swing = Arg(a, 5) is long l ? l : Arg(a, 5) is double d ? d : double.NaN;
                if (double.IsNaN(swing) || swing < 0 || swing > 20)
                    throw new LuaSandbox.HostError("life.weather: swing is how much warmer the afternoon is than the day on the whole (and the small hours colder), degrees, from 0 to 20");
                climate.Swing = swing;
            }
            if (Arg(a, 6) != null)
            {
                string from = (Arg(a, 6) as string ?? "").Trim().ToLowerInvariant();
                int at = Array.IndexOf(LifeClimate.Compass, from);
                if (at < 0)
                    throw new LuaSandbox.HostError("life.weather: wind_from is where the wind mostly blows from: one of " + string.Join(", ", LifeClimate.Compass) + " (wind_from = 'sw')");
                climate.WindFrom = at * 45;
            }
            town.Climate = climate;
            return null;
        }

        static object SeasonWarmth(LifeTown town, object[] a)
        {
            string name = Arg(a, 0) as string ?? "";
            int season = Array.IndexOf(LifeWorld.SeasonIds, name);
            if (season < 0)
                throw new LuaSandbox.HostError($"life.weather: warmth has {name}, which is not a season ({string.Join(", ", LifeWorld.SeasonIds)})");
            double d = Arg(a, 1) is long l ? l : Arg(a, 1) is double x ? x : double.NaN;
            if (double.IsNaN(d) || d < -40 || d > 45)
                throw new LuaSandbox.HostError($"life.weather: warmth's {name} is how warm that season is on the whole, degrees, from -40 to 45");
            town.Climate.Warmth[season] = d;
            return null;
        }

        static object Spell(LifeTown town, object[] a)
        {
            string which = $"life.weather: spell {Arg(a, 0)}";
            var dayValue = Arg(a, 1);
            if (!(dayValue is long day) || day < 1)
                throw new LuaSandbox.HostError($"{which}: day is which day, from 1 (day = 3)");
            double from = Hour(Arg(a, 2), $"{which}: from");
            var toValue = Arg(a, 3);
            double to = toValue is long tl && tl > 24 && tl <= 48 ? tl : toValue is double td && td > 24 && td <= 48 ? td : Hour(toValue, $"{which}: to");
            if (to <= from)
                throw new LuaSandbox.HostError($"{which}: to comes after from (past 24 runs into the next day: from = 20, to = 30)");
            LifeSky sky;
            switch (Arg(a, 4) as string)
            {
                case "clear": sky = LifeSky.Clear; break;
                case "cloudy": sky = LifeSky.Cloudy; break;
                case "rain": sky = LifeSky.Rain; break;
                case "storm": sky = LifeSky.Storm; break;
                default: throw new LuaSandbox.HostError($"{which}: sky is one of clear, cloudy, rain, storm");
            }
            town.Climate.Spells.Add(new LifeSpell { Day = (int)day - 1, From = from, To = to, Sky = sky });
            return null;
        }

        static string Name(object value, string what, string id)
        {
            if (value == null)
                return "";
            return value as string ?? throw new LuaSandbox.HostError($"life.person \"{id}\": {what} is the id of a place (\"house.1\")");
        }

        static object Place(LifeTown town, object[] a)
        {
            string id = Id(Arg(a, 0), "life.place");
            if (town.Places.Any(p => p.Id == id) || town.Spots.Any(s => s.Id == id))
                throw new LuaSandbox.HostError($"life.place: the id \"{id}\" is used twice (places and spots share names)");
            if (id == "home" || id == "work")
                throw new LuaSandbox.HostError($"life.place: \"{id}\" means the person's own {id} in a habit; give the place another id");
            string building = Words(Arg(a, 11), "building", "life.place", id);
            bool hasAt = Arg(a, 3) != null || Arg(a, 4) != null || Arg(a, 5) != null || building.Length == 0;
            var place = new LifePlace
            {
                Id = id, Name = Arg(a, 1) as string ?? "", Kind = Arg(a, 2) as string ?? "", HasAt = hasAt,
                At = hasAt
                    ? new[] { Number(Arg(a, 3), "at[1]", "life.place", id), Number(Arg(a, 4), "at[2]", "life.place", id), Number(Arg(a, 5), "at[3]", "life.place", id) }
                    : new double[3],
                Given = null,
                Face = Arg(a, 6) == null ? 0 : Number(Arg(a, 6), "face", "life.place", id),
                Keeper = Arg(a, 9) as string ?? "",
                Inside = Arg(a, 10) is bool inside && inside,
                Building = building,
                Shelter = Arg(a, 12) is bool shelter && shelter,
                Heat = Arg(a, 13) == null ? 0 : Math.Max(0, Number(Arg(a, 13), "heat", "life.place", id)),
            };
            if (hasAt)
                place.Given = (double[])place.At.Clone();
            if (Arg(a, 7) != null || Arg(a, 8) != null)
                place.Open = new[] { Hour(Arg(a, 7), $"life.place \"{id}\": open[1]"), Hour(Arg(a, 8), $"life.place \"{id}\": open[2]") };
            town.Places.Add(place);
            return null;
        }

        static object Spot(LifeTown town, object[] a)
        {
            string id = Id(Arg(a, 0), "life.spot");
            if (town.Places.Any(p => p.Id == id) || town.Spots.Any(s => s.Id == id))
                throw new LuaSandbox.HostError($"life.spot: the id \"{id}\" is used twice (places and spots share names)");
            string place = Arg(a, 1) as string ?? throw new LuaSandbox.HostError($"life.spot \"{id}\" needs the place it is in (place = \"tavern\")");
            town.Spots.Add(new LifeSpot
            {
                Id = id, Place = place, Kind = Arg(a, 6) as string ?? "stand",
                At = new[] { Number(Arg(a, 2), "at[1]", "life.spot", id), Number(Arg(a, 3), "at[2]", "life.spot", id), Number(Arg(a, 4), "at[3]", "life.spot", id) },
                Face = Arg(a, 5) == null ? 0 : Number(Arg(a, 5), "face", "life.spot", id),
            });
            return null;
        }

        static LifePerson Who(LifeTown town, object value)
        {
            string id = value as string ?? throw new LuaSandbox.HostError("life.habit: the first argument is the person's id (what life.person returns)");
            return town.Person(id) ?? throw new LuaSandbox.HostError($"life.habit: no person \"{id}\" yet (write life.person first)");
        }

        static object HabitBegin(LifeTown town, object[] a)
        {
            var person = Who(town, Arg(a, 0));
            if (person.Habit.Count > 0)
                throw new LuaSandbox.HostError($"life.habit: \"{person.Id}\" has a habit already (one ordinary day per person)");
            return null;
        }

        static object Habit(LifeTown town, object[] a)
        {
            var person = Who(town, Arg(a, 0));
            long i = Arg(a, 1) is long n ? n : 0;
            string where = $"life.habit \"{person.Id}\" step {i}";
            double from = Hour(Arg(a, 2), where + ": from");
            string at = Arg(a, 3) as string ?? throw new LuaSandbox.HostError($"{where} needs at: a place or a spot (at = \"bakery\"), or \"home\", \"work\"");
            string doing = Arg(a, 4) as string ?? "";
            if (person.Habit.Count > 0 && from <= person.Habit[person.Habit.Count - 1].From)
                throw new LuaSandbox.HostError($"{where}: from = {Clock(from)} comes after {Clock(person.Habit[person.Habit.Count - 1].From)}; the steps go in the order of the day");
            person.Habit.Add(new LifeHabitStep { From = from, At = at, Doing = doing });
            return null;
        }

        // (In placed.lua someone the town's code no longer has anyway is nobody to take away: no reason to leave the rest of it out.)
        static object Leave(LifeTown town, object[] a, bool placed)
        {
            string id = Arg(a, 0) as string ?? throw new LuaSandbox.HostError("life.leave takes the id of the person who leaves");
            if (town.People.RemoveAll(p => p.Id == id) == 0 && !placed)
                throw new LuaSandbox.HostError($"life.leave: there is no \"{id}\"");
            town.Left.Add(id);
            return null;
        }

        // Someone's look changed from what the town's code gives them (the god asked for it): code of their own from now on.
        static object Look(LifeTown town, object[] a)
        {
            if (Arg(a, 0) is string id && Arg(a, 1) is string code && code == PeopleFolder + "/" + id)
            {
                town.Looks[id] = code;
                if (town.Person(id) is LifePerson person)
                    person.Code = code;
            }
            return null;
        }

        static string Someone(LifeTown town, object value, string what)
        {
            string id = value as string ?? throw new LuaSandbox.HostError($"{what} is the id of a person (what life.person returns)");
            if (town.Person(id) == null)
                throw new LuaSandbox.HostError($"{what}: no person \"{id}\" yet (write life.person first)");
            return id;
        }

        static object Bond(LifeTown town, object[] a)
        {
            string from = Someone(town, Arg(a, 0), "life.bond: the first"), to = Someone(town, Arg(a, 1), "life.bond: the second");
            if (from == to)
                throw new LuaSandbox.HostError($"life.bond: \"{from}\" with \"{to}\" is the same person");
            double close = Math.Max(-1, Math.Min(1, Number(Arg(a, 2), "close (from -1 to 1)", "life.bond", from)));
            double back = Arg(a, 4) == null ? close : Math.Max(-1, Math.Min(1, Number(Arg(a, 4), "back (how the second stands with the first)", "life.bond", from)));
            string why = Arg(a, 3) as string ?? "";
            town.Bonds.RemoveAll(b => b.From == from && b.To == to || b.From == to && b.To == from);
            town.Bonds.Add(new LifeBondCode { From = from, To = to, Close = close, Why = why });
            town.Bonds.Add(new LifeBondCode { From = to, To = from, Close = back, Why = why });
            return null;
        }

        static object Owes(LifeTown town, object[] a)
        {
            string debtor = Someone(town, Arg(a, 0), "life.owes: the first (who owes)"), creditor = Someone(town, Arg(a, 1), "life.owes: the second (whom)");
            double amount = Number(Arg(a, 2), "the amount (coins)", "life.owes", debtor);
            if (amount <= 0 || debtor == creditor)
                throw new LuaSandbox.HostError($"life.owes \"{debtor}\": owes someone else more than nothing");
            town.Debts.Add(new LifeDebt { Debtor = debtor, Creditor = creditor, Amount = amount, Why = Arg(a, 3) as string ?? "" });
            return null;
        }

        static object Knows(LifeTown town, object[] a)
        {
            string who = Someone(town, Arg(a, 0), "life.knows: the first");
            string about = Someone(town, Arg(a, 1), $"life.knows \"{who}\": about");
            string text = Arg(a, 2) as string ?? throw new LuaSandbox.HostError($"life.knows \"{who}\" needs text: what is said, as one would say it");
            town.Knows.Add(new LifeKnowCode { Who = who, About = about, Text = text, Bad = Arg(a, 3) is bool bad && bad });
            return null;
        }

        static readonly string[] PlanKinds = { "collect", "avoid", "apologise", "makeup", "talk" };

        static object Plan(LifeTown town, object[] a)
        {
            string who = Someone(town, Arg(a, 0), "life.plan: the first");
            string kind = Arg(a, 1) as string ?? "";
            if (Array.IndexOf(PlanKinds, kind) < 0)
                throw new LuaSandbox.HostError($"life.plan \"{who}\": kind is one of {string.Join(", ", PlanKinds)}");
            string target = Someone(town, Arg(a, 2), $"life.plan \"{who}\": who");
            string other = kind == "makeup" ? Someone(town, Arg(a, 3), $"life.plan \"{who}\" makeup: other (the one to make up with)") : "";
            town.Plans.Add(new LifePlanCode { Who = who, Kind = kind, Target = target, Other = other, Why = Arg(a, 4) as string ?? "" });
            return null;
        }

        /// <summary>An hour of the day, as a number (5.5) or a clock ("5:30").</summary>
        static double Hour(object value, string what)
        {
            double h;
            switch (value)
            {
                case long l: h = l; break;
                case double d: h = d; break;
                case string s when Regex.IsMatch(s, @"^\d{1,2}:\d{2}$"):
                    var parts = s.Split(':');
                    h = int.Parse(parts[0], CultureInfo.InvariantCulture) + int.Parse(parts[1], CultureInfo.InvariantCulture) / 60.0;
                    break;
                default: throw new LuaSandbox.HostError($"{what} is an hour of the day: 5.5 or \"5:30\"");
            }
            if (double.IsNaN(h) || h < 0 || h > 24)
                throw new LuaSandbox.HostError($"{what} is an hour from 0 to 24");
            return h == 24 ? 0 : h;
        }

        static string Clock(double hour) => $"{(int)hour}:{(int)Math.Round((hour - (int)hour) * 60):00}";

        static double Number(object value, string what, string call, string id)
        {
            switch (value)
            {
                case double d when !double.IsNaN(d) && !double.IsInfinity(d): return d;
                case long l: return l;
                default: throw new LuaSandbox.HostError($"{call} \"{id}\": {what} must be a number (at = {{x, y, z}} in metres)");
            }
        }

        /// <summary>The names the code uses all name something; "" if so, else what does not and what there is.</summary>
        internal static string Check(LifeTown town)
        {
            string Some(IEnumerable<string> names) => string.Join(", ", names.Take(12)) + (names.Count() > 12 ? ", ..." : "");
            string places = Some(town.Places.Select(p => p.Id));
            foreach (var spot in town.Spots)
                if (town.Place(spot.Place) == null)
                    return $"life.spot \"{spot.Id}\": there is no place \"{spot.Place}\" (places: {places})";
            foreach (var place in town.Places)
                if (place.Keeper.Length > 0 && town.Person(place.Keeper) == null && !town.Left.Contains(place.Keeper))
                    return $"life.place \"{place.Id}\": the keeper \"{place.Keeper}\" is nobody (people: {Some(town.People.Select(p => p.Id))})";
            foreach (var person in town.People)
            {
                if (person.Kind.Length > 0 && town.Kind(person.Kind) == null)
                    return $"life.person \"{person.Id}\": there is no kind \"{person.Kind}\" (kinds: {Some(town.Kinds.Select(k => k.Id))})";
                if (person.Home.Length > 0 && town.Place(person.Home) == null)
                    return $"life.person \"{person.Id}\": home \"{person.Home}\" is not a place (places: {places})";
                if (person.Work.Length > 0 && town.Place(person.Work) == null)
                    return $"life.person \"{person.Id}\": work \"{person.Work}\" is not a place (places: {places})";
                foreach (var step in person.Habit)
                {
                    string where = $"life.habit \"{person.Id}\" at {Clock(step.From)}";
                    if (step.At == "home" && person.Home.Length == 0)
                        return $"{where}: at = \"home\" but \"{person.Id}\" has no home";
                    if (step.At == "work" && person.Work.Length == 0)
                        return $"{where}: at = \"work\" but \"{person.Id}\" has no work";
                    if (step.At != "home" && step.At != "work" && town.Place(step.At) == null && town.Spot(step.At) == null)
                        return $"{where}: \"{step.At}\" is not a place or a spot (places: {places})";
                }
            }
            return LifeTradeCode.Check(town);
        }

        /// <summary>The code that makes the placed people (placed.lua): who the player put in, and who of the world's own they took away.</summary>
        public static string Write(LifeTown town)
        {
            var text = new StringBuilder();
            text.Append(Tongue.S("-- 上帝放进来的人（who 是他说的样子）、请走的人、改过样子的人（life.look，程序写的）。at 是场景里的位置（米，Z 朝上），face 是朝向（度，从 +X 逆时针），code 是这个人的人物代码所在的文件夹。\n"));
            foreach (var p in town.People.Where(p => p.Placed))
                text.Append("life.person{ id = ").Append(Quote(p.Id))
                    .Append(p.Name.Length > 0 ? ", name = " + Quote(p.Name) : "")
                    .Append(p.Who.Length > 0 ? ", who = " + Quote(p.Who) : "")
                    .Append(", code = ").Append(Quote(p.Code))
                    .Append(", at = {").Append(Num(p.At[0])).Append(", ").Append(Num(p.At[1])).Append(", ").Append(Num(p.At[2])).Append('}')
                    .Append(", face = ").Append(Num(p.Face)).Append(" }\n");
            foreach (var worn in town.Dressed)
                text.Append("life.dress(").Append(Quote(worn.Key)).Append(", ").Append(Quote(worn.Value)).Append(")\n");
            foreach (string id in town.Left)
                text.Append("life.leave(").Append(Quote(id)).Append(")\n");
            foreach (var look in town.Looks)
                text.Append("life.look(").Append(Quote(look.Key)).Append(", ").Append(Quote(look.Value)).Append(")\n");
            return text.ToString();
        }

        static string Num(double v) => Math.Round(v, 3).ToString("0.###", CultureInfo.InvariantCulture);

        static string Quote(string s)
        {
            var q = new StringBuilder("\"");
            foreach (char c in s)
                switch (c)
                {
                    case '\\': q.Append("\\\\"); break;
                    case '"': q.Append("\\\""); break;
                    case '\n': q.Append("\\n"); break;
                    case '\r': q.Append("\\r"); break;
                    default: q.Append(c); break;
                }
            return q.Append('"').ToString();
        }
    }

    /// <summary>
    /// Life code run step by step in one sandbox (LifeCode's functions): the town it makes so far, and room for a host's own functions
    /// (the residents' agent adds the scene's and the town's).
    /// </summary>
    public sealed class LifeCodeRun : IDisposable
    {
        readonly LuaSandbox _lua;
        string _current = LifeCode.FileName;

        public LifeCodeRun(long memoryBytes = 32L * 1024 * 1024)
        {
            _lua = new LuaSandbox(new LuaLimits { MemoryBytes = memoryBytes });
            LifeCode.Install(_lua, Town, () => _current);
        }

        public LifeTown Town { get; } = new LifeTown();

        public void Register(string name, LuaSandbox.HostFunction function) => _lua.Register(name, function);

        /// <summary>Runs a file (or a piece of code) by name: life.lua, placed.lua, or anything else.</summary>
        public LuaResult Run(string code, string name, double timeoutSeconds = LifeCode.TimeoutSeconds)
        {
            _current = name;
            return _lua.Run(code ?? "", name, timeoutSeconds);
        }

        /// <summary>Whether every name the code used names something: "" or what does not.</summary>
        public string Check() => LifeCode.Check(Town);

        public void Dispose() => _lua.Dispose();
    }
}
