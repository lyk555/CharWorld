using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// Something that comes to the town from outside (Docs/SocialSim_Architecture_20261204.md 10.2, 32; M6): put in by the god (the
    /// player above the town) or the residents' agent. Kinds: newcomer (someone like `Like` comes to live here: `Name`, `Text` who they
    /// are, `At` where they live), sick (`Who` is ill for `Days`), festival (that day nobody works and the town gathers on its square),
    /// news (`Text` reaches the town by `Who`, or by whoever is at the quay), ship (a ship comes in that day besides the usual); and for
    /// experiments (M7): weather (`Who` the sky, storm, rain, cloudy or clear, from now for `Days`), belief (`Who` comes to hold `Text` as
    /// true, about `About` if it is about someone: a bad word of them, unless `Bad` is false; he may pass it on), money (`Who` is given
    /// `Amount` coins, or loses them when it is less than nought); fire (in a world with its fire: something in the building of place
    /// `At`, or of `Who`'s home, catches; Docs/WorldPhysics_Plan_20261210.md 7.5 “上帝的失火”).
    /// </summary>
    public sealed class LifeHappening
    {
        public string Who = "", Like = "", Name = "", Text = "", At = "", About = "";
        public double Days, Amount;
        public bool Bad = true;
        /// <summary>A newcomer: the crafts they bring, how well they know each (LifeCraft); null: those of whom they are like.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public SortedDictionary<string, double> Knows;
    }

    public sealed partial class LifeWorld
    {
        /// <summary>What can happen from outside.</summary>
        public static readonly IReadOnlyList<string> HappeningKinds = new[] { "newcomer", "sick", "festival", "news", "ship", "plot", "weather", "belief", "money", "fire", "break", "mend",
            // Of animals (LifeAnimals): some come (Like: the species, Amount: how many, At: a place or "x,y,z", Who: whose, Name, Text: how it looks), one takes
            // fright or all of a species do, a murrain, one goes away, one is killed, one is given to someone (Like: to whom).
            "beasts", "spook", "murrain", "beastgone", "killbeast", "givebeast",
            // Of lives (LifeHealth; an illness only where people age): one going round (Like: which; Amount: how many fall ill first; Who: one of them), doors shut and opened
            // again (At: a place, a kind of place or "all" where people gather; Days).
            "plague", "shut", "open" };

        /// <summary>The prefix of a god's deed (a happening is kept, saved and lived again like the player's deeds).</summary>
        public const string HappenPrefix = "happen.";

        readonly HashSet<int> _festivals = new HashSet<int>(), _extraShips = new HashSet<int>();
        readonly Dictionary<string, double> _sickUntil = new Dictionary<string, double>(StringComparer.Ordinal);

        /// <summary>Someone came to live here (a newcomer): their id (the minds give them a mind).</summary>
        public event Action<string> Joined;

        /// <summary>
        /// Something happens from outside, now or at `at` (game seconds): kept as a deed of the god's, so the world lived again does it
        /// again at the same moment. False, saying why, when it cannot happen (no such kind, nobody like that, nobody of that id).
        /// </summary>
        public bool Happen(string kind, LifeHappening h, out string problem, double? at = null)
        {
            problem = WhyNot(kind, h);
            if (problem.Length > 0)
                return false;
            PlayerDo(HappenPrefix + kind, h.Who ?? "", JsonConvert.SerializeObject(h), at);
            return true;
        }

        // Someone to be like: who lives here, or did (dead, gone away).
        LifePerson LikeOf(string id) => _town.Person(id ?? "") ?? (_byId.TryGetValue(id ?? "", out var r) ? r.State.Person : null);

        /// <summary>Someone who lived here and does no more (dead, gone away), by id or name: their id; null when there was nobody.</summary>
        public string Knew(string who) => _people.LastOrDefault(r => r.Gone && (r.State.Person.Id == who || who.Length > 0 && r.State.Person.Name == who))?.State.Person.Id is string id && StateOf(id) == null ? id : null;

        string WhyNot(string kind, LifeHappening h) => !HappeningKinds.Contains(kind) ? "no such happening \"" + kind + "\""
                : (kind == "plague" || kind == "sick" && !string.IsNullOrEmpty(h.Like)) && !Aging ? "nobody ages here: life.ages gives a town ages, illness and children"
                : (kind == "plague" || kind == "sick" && !string.IsNullOrEmpty(h.Like)) && Illness(string.IsNullOrEmpty(h.Like) ? "plague" : h.Like) == null ? "no illness \"" + h.Like + "\"; there are " + string.Join(", ", _town.KnownIllnesses())
                : kind == "plague" && !string.IsNullOrEmpty(h.Who) && !_byId.ContainsKey(h.Who) ? "no one \"" + h.Who + "\""
                : (kind == "shut" || kind == "open") && !Shuttable(h.At).Any() ? "nothing to shut at \"" + h.At + "\": a place, a kind of place (" + string.Join(", ", _town.Places.Where(x => x.Kind != "home").Select(x => x.Kind).Distinct()) + ") or \"all\""
                : (kind == "sick" || kind == "belief" || kind == "money") && !_byId.ContainsKey(h.Who ?? "") ? "no one \"" + h.Who + "\""
                : kind == "belief" && string.IsNullOrWhiteSpace(h.Text) ? "a belief in nothing"
                : kind == "belief" && !string.IsNullOrEmpty(h.About) && !_byId.ContainsKey(h.About) ? "no one \"" + h.About + "\""
                : kind == "weather" && SkyNamed(h.Who) == null ? "no sky \"" + h.Who + "\" (storm, rain, snow, snowstorm, cloudy, clear)"
                : kind == "newcomer" && LikeOf(h.Like) == null ? "no one \"" + h.Like + "\" to be like"
                : kind == "news" && string.IsNullOrWhiteSpace(h.Text) ? "news of nothing"
                : kind == "plot" && _town.Plots.All(p => p.Id != h.Who) ? "no plot \"" + h.Who + "\""
                : kind == "fire" && !HasFire ? "this world has no fire (no cells and parts)"
                : kind == "fire" && BuildingFor(h).Length == 0 ? "no building at \"" + (h.At.Length > 0 ? h.At : h.Who) + "\""
                : kind == "fire" && !Burns(BuildingFor(h)) ? "nothing in " + BuildingFor(h) + " burns"
                : kind == "beasts" && Species(h.Like) == null ? "no animal \"" + h.Like + "\"; there are " + string.Join(", ", KnownSpecies())
                : kind == "beasts" && !string.IsNullOrEmpty(h.Who) && !_byId.ContainsKey(h.Who) ? "no one \"" + h.Who + "\" for it to belong to"
                : (kind == "spook" || kind == "murrain" || kind == "beastgone" || kind == "killbeast" || kind == "givebeast") && !BeastsOf(h.Who).Any() ? "no animal \"" + h.Who + "\" here"
                : kind == "givebeast" && !_byId.ContainsKey(h.Like ?? "") ? "no one \"" + h.Like + "\" to give it to"
                : (kind == "break" || kind == "mend") && Thing(h.Who ?? "") == null ? "no thing \"" + h.Who + "\" (" + string.Join(", ", _town.Things.Select(x => x.Id)) + ")" : "";

        /// <summary>
        /// Who a line is about: the resident (other than `except`) whose name is in it, the longest name first (老周 before 周), or "".
        /// For a belief the god types in his own words.
        /// </summary>
        public string NamedIn(string text, string except = "")
        {
            if (string.IsNullOrEmpty(text))
                return "";
            return _people.Where(x => !x.Gone && x.State.Person.Id != except && x.State.Person.Name.Length > 0 && text.Contains(x.State.Person.Name))
                .OrderByDescending(x => x.State.Person.Name.Length).ThenBy(x => text.IndexOf(x.State.Person.Name, StringComparison.Ordinal))
                .Select(x => x.State.Person.Id).FirstOrDefault() ?? "";
        }

        /// <summary>Whether this day (0 the first) is a festival put in by the god.</summary>
        public bool Festival(long day) => _festivals.Contains((int)day);

        /// <summary>Days of illness someone has left (0: well).</summary>
        public double SickDays(string id) => _sickUntil.TryGetValue(id, out double until) ? Math.Max(0, (until - Now) / Day) : 0;

        bool Sick(Resident r, double t) => _sickUntil.TryGetValue(r.State.Person.Id, out double until) && until > t;

        /// <summary>A god's deed, done at its moment.</summary>
        void HappenNow(LifeDeed deed, double t)
        {
            string kind = deed.Kind.Substring(HappenPrefix.Length);
            var h = kind == MachineHappens || kind == ShownHappens ? new LifeHappening() : JsonConvert.DeserializeObject<LifeHappening>(deed.Detail) ?? new LifeHappening();
            int day = DayOf(t);
            switch (kind)
            {
                case MachineHappens:
                    if (_byId.TryGetValue(deed.Who, out var builds) && !builds.Gone)
                        LayMachine(builds, JsonConvert.DeserializeObject<LifeIdea>(deed.Detail), t, out _);
                    break;
                case ShownHappens:
                    if (_byId.TryGetValue(deed.Who, out var sees) && !sees.Gone)
                        SeesFirst(sees, deed.Detail, "seen", "", t);
                    break;
                case "festival":
                    _festivals.Add(day + (HourOf(t) >= 14 ? 1 : 0));
                    _restHabits.Clear();
                    Spread("festival", "", Tongue.F($"镇上{(HourOf(t) >= 14 ? Tongue.S("明天") : Tongue.S("今天"))}过节，都歇工，下午到广场上去。"), "", t, .5);
                    break;
                case "ship":
                    _extraShips.Add(day + (_town.Ship != null && HourOf(t) >= _town.Ship.To ? 1 : 0));
                    Spread("ship", "", (string.IsNullOrWhiteSpace(h.Text) ? Tongue.S("有条外地的船要进港。") : h.Text.Trim()), "", t, .4);
                    break;
                case "sick":
                    if (Aging)
                    {
                        // An illness of the table; so many days of it, when it is said how many.
                        if (_byId.TryGetValue(h.Who, out var falls) && !falls.Gone)
                        {
                            if (falls.State.Ill != null)
                                Recovers(falls, falls.State.Ill, t);
                            FallIll(falls, string.IsNullOrEmpty(h.Like) ? "chill" : h.Like, t, "", true);
                            if (h.Days > 0 && falls.State.Ill != null)
                            {
                                falls.State.Ill.Until = t + Math.Min(200, h.Days) * Day;
                                if (_sickUntil.ContainsKey(h.Who))
                                    _sickUntil[h.Who] = falls.State.Ill.Until;
                            }
                            Spread("sick", h.Who, Tongue.F($"{Name(h.Who)}病倒了，{(string.IsNullOrWhiteSpace(h.Text) ? Tongue.S("得在家躺几天。") : h.Text.Trim())}"), falls.State.Person.Home, t, .6);
                        }
                        break;
                    }
                    if (_byId.TryGetValue(h.Who, out var ill) && !ill.Gone)
                    {
                        _sickUntil[h.Who] = t + Math.Max(.5, Math.Min(30, h.Days > 0 ? h.Days : 3)) * Day;
                        ill.State.Mood = Math.Max(-1, ill.State.Mood - .3);
                        Comes("ill", () => new JObject { ["who"] = h.Who });
                        // Home now.
                        if (ill.Present && !ill.State.Walking && ill.Next > t + Minute)
                            Queue(ill, t + Minute);
                        Spread("sick", h.Who, Tongue.F($"{Name(h.Who)}病倒了，{(string.IsNullOrWhiteSpace(h.Text) ? Tongue.S("得在家躺几天。") : h.Text.Trim())}"), ill.State.Person.Home, t, .6);
                    }
                    break;
                case "plague":
                {
                    // The first few come down with it one after another, wherever they took it; the rest is up to who they meet.
                    var first = _people.Where(x => !x.Gone && x.State.Ill == null && x.State.Stage >= LifeAges.AChild && !SafeFrom(x, string.IsNullOrEmpty(h.Like) ? "plague" : h.Like, t))
                        .OrderBy(x => x.State.Person.Id == h.Who ? -1 : Hash(x.Index, day, 0, 340)).Take((int)Math.Max(1, Math.Min(20, h.Amount))).ToList();
                    foreach (var x in first)
                        FallIll(x, string.IsNullOrEmpty(h.Like) ? "plague" : h.Like, t);
                    if (!string.IsNullOrWhiteSpace(h.Text))
                        Spread("news", "", h.Text.Trim(), "", t, .6);
                    break;
                }
                case "shut":
                    ShutPlaces(h.At, t + (h.Days > 0 ? h.Days : 7) * Day);
                    Spread("shut", "", string.IsNullOrWhiteSpace(h.Text) ? Tongue.F($"{string.Join(Tongue.S("、"), Shuttable(h.At).Take(4).Select(x => PlaceName(x.Id)))}关了门，这些天谁也不许去。") : h.Text.Trim(), "", t, .6);
                    break;
                case "open":
                    foreach (var place in Shuttable(h.At))
                        if (_shutTill.ContainsKey(place.Id))
                            _shutTill[place.Id] = t;
                    ShutsEnd(t);
                    break;
                case "news":
                    Spread("news", h.Who ?? "", h.Text.Trim(), "", t, .6);
                    break;
                case "newcomer":
                    Newcomer(h, t);
                    break;
                case "plot":
                    PlotTaken(h.Who, h.Text ?? "", t);
                    break;
                case "weather":
                    SetSky(SkyNamed(h.Who).Value, SnowNamed(h.Who), t, h.Days > 0 ? h.Days : 1);
                    break;
                case "belief":
                    if (_byId.TryGetValue(h.Who, out var holder) && !holder.Gone)
                    {
                        // As a thing they knew from the start (life.knows): theirs, from nobody; it goes round only as they tell it.
                        bool about = !string.IsNullOrEmpty(h.About);
                        var held = NewNews("rumour", h.Who, about ? h.About : "", "", t, 0, .7, about && h.Bad, h.Text.Trim());
                        held.Origin = h.Who;
                        holder.State.Heard.Add(new LifeHeard { News = held, From = "", Time = t, Blames = about && h.Bad ? h.About : "" });
                        if (about && h.Bad)
                            Nudge(holder, h.About, -.08, null);
                    }
                    break;
                case "money":
                    if (_byId.TryGetValue(h.Who, out var given) && !given.Gone)
                        given.State.Money = Math.Max(0, given.State.Money + h.Amount);
                    break;
                case "fire":
                    SetAlight(BuildingFor(h), "god", "", t);
                    break;
                case "break":
                    // Who: the thing's id; Text: how it broke (LifeThings).
                    Break(h.Who, (h.Text ?? "").Trim(), t);
                    break;
                case "mend":
                    MendNow(h.Who, t);
                    break;
                default:
                    BeastsHappen(kind, h, t);
                    break;
            }
        }

        // The building a fire is put in: of the place `At` (or the building of that name), else of `Who`'s home; "" when none.
        string BuildingFor(LifeHappening h)
        {
            if (_buildings == null)
                return "";
            if (!string.IsNullOrEmpty(h.At))
            {
                string at = _town.Place(h.At) is LifePlace place && _buildings.ContainsKey(place.Building) ? place.Building : _buildings.ContainsKey(h.At) ? h.At : "";
                if (at.Length > 0)
                    return at;
            }
            return _byId.TryGetValue(h.Who ?? "", out var r) && _town.Place(r.State.Person.Home) is LifePlace home && _buildings.ContainsKey(home.Building) ? home.Building : "";
        }

        /// <summary>
        /// News of a happening, to whoever is about where it starts (`from`'s place, the home given, else the quay, else the square),
        /// from where it goes round the town as news does.
        /// </summary>
        void Spread(string kind, string from, string text, string place, double t, double weight)
        {
            string at = place.Length > 0 ? place
                : from.Length > 0 && _byId.TryGetValue(from, out var f) ? f.State.Place
                : _town.Places.FirstOrDefault(p => p.Kind == "quay")?.Id ?? _town.Places.FirstOrDefault(p => p.Kind == "square")?.Id ?? "";
            var n = NewNews("happen", from, "", at, t, 0, weight, false, text);
            if (from.Length > 0 && _byId.TryGetValue(from, out var teller))
                Hear(teller, n, "", true, t, "");
            if (_present.TryGetValue(at, out var here))
                foreach (var x in here.Where(Awake).ToList())
                    Hear(x, n, "", true, t, "");
        }

        /// <summary>Someone like an existing resident comes to live here: their look one more of that kind, their day like theirs.</summary>
        void Newcomer(LifeHappening h, double t)
        {
            var like = LikeOf(h.Like);
            if (like == null)
                return;
            int n = 1;
            string id;
            do
                id = "new" + n++;
            while (_town.Person(id) != null);
            string home = h.At.Length > 0 && _town.Place(h.At)?.Kind == "home" ? h.At : like.Home;
            var person = new LifePerson
            {
                Id = id, Name = string.IsNullOrWhiteSpace(h.Name) ? Tongue.F($"外乡人{(n - 1)}") : h.Name.Trim(), Kind = like.Kind, Code = like.Code,
                Variant = like.Variant + 37 * n, Home = home, Work = like.Work, Habit = like.Habit, Nature = new SortedDictionary<string, double>(like.Nature, StringComparer.Ordinal),
                Money = 10, Wage = like.Wage, Cost = like.Cost, Who = like.Who, Dress = like.Dress, About = (h.Text ?? "").Trim(), OfTheWorld = true,
            };
            Join(person);
            if (h.Knows != null)
                foreach (var kv in h.Knows)
                    Teach(id, kv.Key, kv.Value, t);
            Joined?.Invoke(id);
            Comes("came", () => new JObject { ["who"] = id, ["name"] = person.Name });
            Spread("newcomer", id, Tongue.F($"镇上来了个新面孔：{person.Name}{(person.About.Length > 0 ? Tongue.F($"，{person.About}") : "")}，住在{PlaceName(home)}。"), "", t, .6);
        }
    }
}
