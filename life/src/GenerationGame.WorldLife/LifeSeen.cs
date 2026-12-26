using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;
using GenerationGame.WorldMachines;
using Newtonsoft.Json.Linq;
using Says = GenerationGame.WorldMachines.NatureWords;

namespace GenerationGame.WorldLife
{
    /// <summary>Something of nature someone knows of: since when, how (seen, told, machine, book, tried), from whom, and what they make of it (right or wrong: nobody puts it right).</summary>
    public sealed class LifeSight
    {
        public int Day;
        public string How = "seen", From = "", Guess = "";
    }

    /// <summary>The first of something here: when, and in words.</summary>
    public sealed class LifeFirst
    {
        public double T;
        public string Words = "";
    }

    /// <summary>Something written down (Docs/Machines_Plan_20261223.md 9): the laws and crafts in it, whose, where it is kept.</summary>
    public sealed class LifeBook
    {
        public string Id = "", Title = "", By = "", Place = "";
        public List<string> Laws = new List<string>(), Crafts = new List<string>();
        public double Since;
    }

    public sealed partial class LifeState
    {
        /// <summary>What they know of nature beside what everybody does, by the id of the law ("gift:" and a gift's).</summary>
        public readonly SortedDictionary<string, LifeSight> Seen = new SortedDictionary<string, LifeSight>(StringComparer.Ordinal);
    }

    /// <summary>
    /// Seeing, guessing, trying, joining (Docs/Machines_Plan_20261223.md 7; P3): nobody is told what the laws of their world are. Someone
    /// happens to see one at work, where what it takes is; tells others; tries stuffs to see more; and puts together what they know of.
    /// What comes of it the world works out (MachineWorks): no model judges it, and what does not join is left open, not sent back.
    /// </summary>
    public sealed partial class LifeWorld
    {
        const string GiftKey = "gift:";

        /// <summary>Whether someone knows of a law (what a town knows from before, everybody does).</summary>
        public bool KnowsLaw(string id, NatureLaw law) => law != null && (law.Old || Find(id)?.State.Seen.ContainsKey(law.Id) == true);
        bool KnowsGift(Resident r, NatureGift g) => g != null && (!g.Own || r.State.Seen.ContainsKey(GiftKey + g.Id));

        /// <summary>What there is to be seen of nature here that not everybody knows: the key it is known by, how plain it is, what one sees.</summary>
        IEnumerable<(string Key, double Shows, string Sight, NatureLaw Law, NatureGift Gift)> Sights()
        {
            var n = _town.Nature;
            foreach (var l in n.Laws)
                if (!l.Old)
                    yield return (l.Id, l.Shows, Says.Sight(n, l), l, null);
            foreach (var g in n.Gifts)
                if (g.Own)
                    yield return (GiftKey + g.Id, 1, Says.Sight(n, g), null, g);
        }

        public string SightWords(string key) => Sights().Where(s => s.Key == key).Select(s => s.Sight).FirstOrDefault() ?? "";

        // Someone comes to know of something of nature.
        bool Sees(Resident r, string key, string how, string from, string guess, double t)
        {
            if (r.State.Seen.TryGetValue(key, out var had))
            {
                if (had.Guess.Length == 0)
                    had.Guess = guess;
                return false;
            }
            r.State.Seen[key] = new LifeSight { Day = DayOf(t), How = how, From = from, Guess = guess };
            return true;
        }

        // Seen with one's own eyes: noted when nobody here knew, and told.
        void SeesFirst(Resident r, string key, string how, string where, double t)
        {
            bool known = _people.Any(x => !x.Gone && x.State.Seen.ContainsKey(key));
            if (!Sees(r, key, how, "", "", t))
                return;
            string text = Tongue.F($"{Name(r.State.Person.Id)}{(where.Length > 0 ? Tongue.F($"在{where}") : "")}看见：{SightWords(key)}");
            if (!known)
            {
                CraftNote(t, text);
                First(key, text, t);
            }
            SpreadCraft(r.State.Person.Id, Tongue.F($"{text}。"), "law:" + key, known ? .3 : .55, t);
        }

        // The kinds of force that are ever about here: what everybody has, and what the laws at work in the open give of it.
        HashSet<string> About(HashSet<string> has)
        {
            var n = _town.Nature;
            var about = new HashSet<string>(StringComparer.Ordinal);
            foreach (var g in n.Gifts)
                if (g.Stuff.Length > 0 ? has.Contains(g.Stuff) : g.Id == "coal" ? has.Contains("coal") : g.Id != "stream" || _town.Streams?.Count > 0)
                    about.Add(g.Kind);
            var all = Sights().Select(s => s.Key).Where(k => _people.Any(r => !r.Gone && r.State.Seen.ContainsKey(k))).ToHashSet();
            for (bool more = true; more;)
            {
                more = false;
                foreach (var l in n.Laws)
                    if ((l.Old || all.Contains(l.Id)) && about.Contains(l.Takes) && (l.Also.Length == 0 || about.Contains(l.Also)) && Made(l, has) && about.Add(l.Gives))
                        more = true;
            }
            return about;
        }

        bool Made(NatureLaw l, HashSet<string> has) => l.Of.Any(has.Contains) || _town.Nature.Stuffs.Any(s => s.Like.Length > 0 && has.Contains(s.Id) && Array.IndexOf(l.Of, s.Like) >= 0);

        /// <summary>Who sees what today: a law not everybody knows, where what it takes and is of is about, now and then by someone; a machine at work, by those by it.</summary>
        void SeeDay(int day, double t)
        {
            var sights = Sights().ToList();
            if (sights.Count == 0)
                return;
            var has = Has();
            var about = About(has);
            double rate = .0035 / Math.Max(1, YearDays) * _town.Rules[LifeRules.Reveals];
            var machines = GoodsDay(t).Machines.Where(m => m.Value.Ran > 0).Select(m => Thing(m.Key)).Where(x => x?.Machine != null).ToList();
            foreach (var r in _people)
            {
                if (r.Gone || Small(r))
                    continue;
                var p = r.State.Person;
                bool fire = HeatAt(_town.Place(p.Work)) >= 300;
                foreach (var s in sights)
                {
                    if (r.State.Seen.ContainsKey(s.Key))
                        continue;
                    if (s.Law != null && machines.Any(x => (x.At == p.Work || x.Used(p.Id)) && PartsOf(x.Machine).Contains(s.Law.Id)))
                    {
                        if (Hash(r.Index, day, StringHash(s.Key), 181) < .15)
                            Sees(r, s.Key, "machine", "", "", t);
                        continue;
                    }
                    bool there = s.Law != null ? about.Contains(s.Law.Takes) && (s.Law.Also.Length == 0 || about.Contains(s.Law.Also)) && Made(s.Law, has) : has.Contains(s.Gift.Stuff);
                    if (!there)
                        continue;
                    var when = s.Law?.When ?? s.Gift.When;
                    bool hot = s.Law != null && (s.Law.Takes == "heat" || s.Law.Takes == "steam" || s.Law.Takes == "burning");
                    if (Hash(r.Index, day, StringHash(s.Key), 182) < rate * s.Shows * Nature.Time(when) * (.5 + p.Trait("curious")) * (hot ? fire ? 3 : .5 : 1))
                        SeesFirst(r, s.Key, "seen", _town.Place(p.Work.Length > 0 ? p.Work : p.Home)?.Name ?? "", t);
                }
            }
        }

        // Told of something seen (Hear): they know of it, and what the teller makes of it.
        void ToldOf(Resident h, LifeNews n, string from, double t)
        {
            string key = n.Goods.Substring(4);
            string teller = from.Length > 0 ? from : n.A;
            if (h.State.Person.Id != n.A && SightWords(key).Length > 0)
                Sees(h, key, "told", teller, Find(teller)?.State.Seen.TryGetValue(key, out var s) == true ? s.Guess : "", t);
        }

        // ── what a mind does about it ──

        /// <summary>What a mind may decide of nature beside its crafts: try stuffs to see what they do; join parts; say what it makes of something seen; write down what it knows.</summary>
        bool TakeNature(Resident r, LifeIdea idea, double t, out string problem)
        {
            problem = "";
            if (!Natural)
            {
                problem = Tongue.S("没有这一种");
                return false;
            }
            switch (idea.Do)
            {
                case "look": return Look(r, idea, t, out problem);
                case "join": return Join(r, idea, t, out problem);
                case "write": return Write(r, t, out problem);
                default:
                    if (!r.State.Seen.TryGetValue(idea.Of, out var seen) || idea.What.Length == 0)
                    {
                        problem = Tongue.S("没见过这个");
                        return false;
                    }
                    seen.Guess = Tongue.Cut(idea.What, 80);
                    return true;
            }
        }

        static NatureWhen WhenOf(string words)
        {
            var when = NatureWhen.Always;
            foreach (string w in (words ?? "").Split(new[] { ' ', ',', '，', '、' }, StringSplitOptions.RemoveEmptyEntries))
                if (Enum.TryParse(w, true, out NatureWhen one))
                    when |= one;
            return when;
        }

        // Stuffs tried, to see what they do: in a fire so hot, or under some force, at some time. What there is to see the world shows, or nothing.
        bool Look(Resident r, LifeIdea idea, double t, out string problem)
        {
            problem = "";
            var n = _town.Nature;
            var goods = idea.Stuff.Select(Goods).Where(g => g != null).Distinct().ToList();
            var stuffs = goods.Select(StuffOf).Concat(idea.Stuff.Where(s => Goods(s) == null && (s == "stone" || s == "wood" || s == "ash" || s == "cloth"))).Where(s => s.Length > 0).ToHashSet();
            if (stuffs.Count == 0)
                problem = Tongue.S("没说清拿什么料试");
            else if (idea.Heat > HottestFire + 1)
                problem = Tongue.F($"要 {idea.Heat.ToString("0")} 度的火，镇上最热的炉子只烧得到 {HottestFire.ToString("0")} 度");
            string force = idea.Force.Length > 0 ? idea.Force : idea.Heat > 0 ? "heat" : "";
            if (problem.Length == 0 && force.Length > 0 && !About(Has()).Contains(force))
                problem = Tongue.S("手边没有这种劲可用");
            foreach (var g in goods)
                if (problem.Length == 0 && !Get(r, g.Id, 1))
                    problem = Tongue.F($"{g.Name}弄不到");
            if (problem.Length > 0)
                return false;
            var when = WhenOf(idea.When);
            bool Of(string[] of) => of.Any(stuffs.Contains) || n.Stuffs.Any(s => stuffs.Contains(s.Id) && s.Like.Length > 0 && Array.IndexOf(of, s.Like) >= 0);
            int day = DayOf(t);
            string what = Tongue.F($"试{string.Join(Tongue.S("、"), stuffs.Select(StuffName))}{(idea.Heat > 0 ? Tongue.F($"，烧到 {idea.Heat.ToString("0")} 度") : force.Length > 0 ? Tongue.F($"，加上{n.Kind(force)?.Name}") : "")}{(when != 0 ? Tongue.F($"，在{Says.When(when)}", "when") : "")}");
            foreach (var s in n.Smelts)
                if (!s.Old && !_smelted.ContainsKey(s.Id) && idea.Heat >= s.Heat && s.Takes.All(k => stuffs.Contains(k.Key) || k.Key == "charcoal" || k.Key == "ash") && Hash(r.Index, day, StringHash(s.Id), 183) < .35 + .6 * s.Shows)
                {
                    Smelted(r, s, t, Tongue.F($"把{string.Join(Tongue.S("和"), s.Takes.Select(k => StuffName(k.Key)))}放进火里烧，烧出"));
                    return true;
                }
            foreach (var s in Sights().Where(s => !r.State.Seen.ContainsKey(s.Key)))
            {
                bool fits = s.Law != null ? force.Length > 0 && (s.Law.Takes == force || force == "heat" && s.Law.Takes == "burning") && Of(s.Law.Of) && (s.Law.When & ~when) == 0 && (force != "heat" || idea.Heat >= s.Law.Needs)
                    : stuffs.Contains(s.Gift.Stuff) && (s.Gift.When & ~when) == 0;
                if (!fits || Hash(r.Index, day, StringHash(s.Key), 184) >= .35 + .6 * s.Shows)
                    continue;
                SeesFirst(r, s.Key, "tried", "", t);
                LastTries.Add((r.State.Person.Id, what, true, Tongue.F($"{what}，看见：{s.Sight}")));
                return true;
            }
            LastTries.Add((r.State.Person.Id, what, false, Tongue.S("没看出有什么")));
            return true;
        }

        // ── joining ──

        /// <summary>What a machine's work is worth (LifeWorld.Join): watts of it one man does by hand, and how many men's worth of it there is to do where it stands.</summary>
        (double Each, double Wants) WorkAt(string work, LifePlace place)
        {
            double each = work == "grind" || work == "pound" || work == "hoist" ? 60 : work == "saw" ? 52 : work == "blast" ? 45 : work == "pump" ? 40 : work == "go" ? 90 : work == "light" || work == "sound" ? 2 : work == "grow" ? 300 : work == "brew" ? 10000 : work == "warm" ? 3000 : 60;
            double men;
            switch (work)
            {
                case "pump": case "hoist":
                {
                    men = work == "pump" ? 1 : 0;
                    foreach (var g in GroundsNow().Values)
                        if (g.Grows <= 0 && NowOf(g).Found && PlaceOf(g) == place)
                        {
                            // (Some ten metres further down it will be wanted for longer than the day after.)
                            double depth = DepthOf(g) + 5, sold = _people.Count(r => !r.Gone && MakesOf(r.State.Person).Any(m => m.Ground == g.Id)) * 8 * g.PerHour;
                            men += (work == "pump" ? g.Wet * depth * 1000 : 2 * sold * KilogramsEach(Goods(g.Goods))) * Weight * depth / (Lifting * 86400) * 3;
                        }
                    break;
                }
                case "blast": men = HeatAt(place) >= 1000 ? 6 : 0; break;
                case "go": men = 2 + .5 * _town.Goods.Count(g => g.Size.Length > 0) + _people.Count(r => !r.Gone) * .1; break;
                case "light": men = 2; break;
                case "sound": men = .5; break;
                case "warm": men = 1; break;
                default: men = _people.Where(r => !r.Gone && r.State.Person.Work == place.Id).Sum(r => MakesOf(r.State.Person).Count(m => m.Work == work)) * 6; break;
            }
            return (each, men * each);
        }

        // Coins a kilogram of a stuff costs here: by goods of it, else about what it comes to off a ship.
        double PriceOfStuff(string stuff)
        {
            var g = GoodsOf(stuff).Where(x => x.Price > 0).OrderBy(x => x.Price / KilogramsEach(x)).FirstOrDefault();
            double usual = stuff == "wood" ? .03 : stuff == "stone" ? .003 : stuff == "iron" ? .5 : stuff == "castiron" ? .25 : stuff == "ceramic" || stuff == "brick" ? .05 : stuff == "copper" || stuff == "bronze" ? 1 : .6;
            return g == null || stuff == "wood" ? usual : Math.Min(usual * 4, g.Price / KilogramsEach(g));
        }

        // What it takes in coins, over what they have of the stuffs themselves (a woodcutter's wood) and the hours they put in.
        double CoinsFor(Resident r, MachineSum sum) => StuffsOf(sum).Sum(s => Math.Max(0, s.Kilograms - OwnOf(r, s.Stuff)) * PriceOfStuff(s.Stuff)) + Math.Max(0, sum.Built - OwnHours) * HourPay;

        static IEnumerable<(string Stuff, double Kilograms)> StuffsOf(MachineSum sum) => sum.Parts.Where(p => p.Of != null && p.Part.Law != null).GroupBy(p => p.Of.Id).Select(g => (g.Key, g.Sum(p => p.Kilograms)));

        double OwnOf(Resident r, string stuff) => GoodsOf(stuff).Sum(g => Have(r.State.Stock, g.Id) * KilogramsEach(g));

        /// <summary>Hours of building someone puts in themselves; what an hour of another's costs.</summary>
        const double OwnHours = 200, HourPay = .6;

        // What could drive something there, as it is there over the year; how true they work; what stuffs there are.
        MachinePlace MachineSite(Resident r, LifePlace place, HashSet<string> has)
        {
            var n = _town.Nature;
            var site = new MachinePlace { Fit = FitOf(r, has), Has = has, Gravity = _town.Rules[LifeRules.Gravity], IronEasier = _town.Things.Any(x => x.Machine?.Work == "blast") || has.Contains("castiron") ? .6 : 1 };
            void Is(string id, double watts, double level)
            {
                if (n.Gift(id) is NatureGift g)
                    site.Gifts[id] = g.At(watts, level > 0 ? level : g.Level);
            }
            Is("wind", HasWeather ? .6 * Math.Pow(5.5, 3) * Math.PI / 4 * 20 * 20 : 0, 5.5);
            var stream = _town.Streams?.Where(s => s.Off(place.At[0], place.At[1]) <= 30).OrderByDescending(s => s.Flow * s.Head).FirstOrDefault();
            Is("stream", stream == null ? 0 : Math.Min(10000, 1000 * MachineWorks.G * .7 * stream.Flow * stream.Head), stream?.Head ?? 1);
            Is("hand", 75 * Math.Max(1, Math.Min(6, _people.Count(x => !x.Gone && x.State.Person.Work == place.Id))), 0);
            Is("horse", BeastsOf(r).Sum(c => 200 * (Species(c.Animal.Species)?.Strength ?? 0)), 0);
            foreach (var g in n.Gifts)
                if (g.Kind == "burning")
                    Is(g.Id, FuelFor(g.Id) != null ? g.Watts : 0, 0);
                else if (g.Own)
                    Is(g.Id, has.Contains(g.Stuff) ? g.Watts : 0, 0);
            return site;
        }

        IEnumerable<LifeCreature> BeastsOf(Resident r) => _creatures.Where(c => !c.Gone && !c.Lost && c.Animal.Owner == r.State.Person.Id && Species(c.Animal.Species)?.Pulls == true);

        // The goods a fire of this stuff burns ("coal", "wood"); null: none to be had.
        LifeGoods FuelFor(string stuff) => _town.Goods.Where(g => StuffOf(g) == stuff && (g.Fuel || stuff != "wood" || StuffOf(g) == "wood")).OrderBy(g => g.Price / KilogramsEach(g)).FirstOrDefault();

        // How true someone makes parts: by their hand, by the machines they and the town have made, by steel to cut with.
        double FitOf(Resident r, HashSet<string> has) => Math.Min(.92, .22 + .2 * Crafts(r.State.Person.Id).Select(c => c.Skill).DefaultIfEmpty(0).Max() + .05 * Math.Min(5, r.State.Built) + .012 * Math.Min(15, _machinesMade) + (has.Contains("steel") ? .1 : 0));

        /// <summary>Machines this world's people have made, in all.</summary>
        int _machinesMade;

        static IEnumerable<string> PartsOf(LifeMachineMade m) => m.Parts.Concat(m.Lift.Skip(1)).SelectMany(w => w.Split('+', '/'));

        // What someone would have, joined: the machine, how big, where; null and why.
        LifeMachineMade PutTogether(Resident r, LifeIdea idea, HashSet<string> has, out MachineSum sum, out double value, out LifePlace place, out string problem, bool god = false)
        {
            var n = _town.Nature;
            sum = null;
            value = 0;
            problem = "";
            string who = r.State.Person.Id, drive = idea.Drive;
            place = _town.Place(idea.At.Length > 0 ? idea.At : "");
            var kind = n.Kind(idea.Work);
            if (kind == null || !kind.Out)
            {
                problem = Tongue.S("没说清要它干哪样活");
                return null;
            }
            if (!god && (place == null || place.Gone || place.Keeper.Length > 0 && place.Keeper != who && place.Id != r.State.Person.Work && place.Id != r.State.Person.Home))
                place = kind.Id == "pump" || kind.Id == "hoist"
                    ? GroundsNow().Values.Where(g => g.Grows <= 0 && NowOf(g).Found).OrderByDescending(g => MakesOf(r.State.Person).Any(m => m.Ground == g.Id)).ThenByDescending(DepthOf).Select(PlaceOf).FirstOrDefault(p => p != null) : null;
            place = place ?? _town.Place(r.State.Person.Work) ?? _town.Place(r.State.Person.Home);
            if (place == null)
            {
                problem = Tongue.S("没有地方放");
                return null;
            }
            // Only what they know of: at the first part they do not, it is left open.
            List<string> Known(IEnumerable<string> words, out bool cut)
            {
                var got = new List<string>();
                cut = false;
                foreach (string word in words)
                {
                    var ids = word.Split('+', '/').Where(x => x.Length > 0).ToList();
                    if (!god && ids.Any(x => !KnowsLaw(who, n.Law(x)) && !KnowsGift(r, n.Gift(x))))
                    {
                        cut = true;
                        break;
                    }
                    got.Add(word);
                }
                return got;
            }
            var parts = idea.Parts.ToList();
            // (Begun from a machine there is: its parts, less the work at its end when other parts follow.)
            if (Thing(drive)?.Machine is LifeMachineMade had)
            {
                var its = had.Parts.ToList();
                if (parts.Count > 0 && n.Law(its.Last().Split('+')[0]) is NatureLaw last && n.Kind(last.Gives)?.Out == true)
                    its.RemoveAt(its.Count - 1);
                parts = its.Concat(parts).ToList();
                drive = had.Drive;
            }
            if (god ? n.Gift(drive) == null : !KnowsGift(r, n.Gift(drive)))
            {
                problem = Tongue.S("拿什么推它，没有着落");
                return null;
            }
            parts = Known(parts, out bool open);
            var main = Says.Chain(n, drive, parts, out string why);
            if (main == null || main.Gives != kind.Id)
            {
                problem = main == null ? Tongue.F($"有两样接不到一块（{Joint(n, drive, parts)}）") : Tongue.F($"{(open ? Tongue.S("接到半截，后头该拿什么接还不知道：到这儿出来的是") : Tongue.S("接起来出来的是"))}{n.Kind(main.Gives)?.Name}，不是{kind.Name}");
                return null;
            }
            MachinePart lifter = null;
            var lift = new List<string>();
            if (idea.Lift.Count > 1 && kind.Id == "go")
            {
                lift = Known(idea.Lift, out _);
                lifter = lift.Count > 1 && (god || KnowsGift(r, n.Gift(lift[0]))) ? Says.Chain(n, lift[0], lift.Skip(1), out _) : null;
                if (lifter == null || lifter.Gives != "lift")
                    (lifter, lift) = (null, new List<string>());
            }
            // (A fire to sit by, a cart one pulls: what everybody has already is no new machine.)
            if (!god && lifter == null && (kind.Id == "warm" || kind.Id == "go") && main.All().All(p => p.Law == null || p.Law.Old) && main.All().All(p => p.Gift == null || !p.Gift.Own))
            {
                problem = kind.Id == "warm" ? Tongue.S("家家的灶就是这样，用不着再做") : Tongue.S("这就是平常的车，镇上有的是");
                return null;
            }
            var machine = new Machine(main, lifter);
            var site = MachineSite(r, place, has);
            var (each, wants) = WorkAt(kind.Id, place);
            double purse = god ? double.PositiveInfinity : Math.Max(1, PurseFor(r)); // (A coin or less is nobody's hindrance.)
            // (Something slower than one walks is of little use, whatever it carries.)
            double Handy(MachineSum s) => s.Goes ? Math.Min(1, s.Speed / 2.5) : 1;
            double Worth(MachineSum s) => Math.Min(s.Gives, wants) * Handy(s) / each * s.Time - (s.Costs - s.Built / 10000) * s.Time - s.Built / 10000;
            sum = MachineWorks.Best(n, machine, site, s => CoinsFor(r, s) > purse ? -1e6 + s.Built * -1 : (god && s.Built > 8000 ? -1e5 - s.Built : god && wants <= 0 ? Math.Min(s.Gives / each, 20) * Handy(s) - s.Costs : Worth(s)), out value);
            if (sum == null)
            {
                problem = MachineWorks.Why(n, machine, site);
                if (problem.Length == 0)
                    problem = Tongue.S("做不出个能动的");
                return null;
            }
            if (value < -1e5 && !god)
            {
                problem = Tongue.F($"最小的一台也要 {CoinsFor(r, sum).ToString("0.#")} 文的料和工，凑不出");
                return null;
            }
            // (Best knows no more of the load wanted than that it is wanted.)
            if (value <= .15 && !god)
            {
                problem = wants <= 0 ? Tongue.S("这儿没有这样活儿要它干") : Tongue.F($"算下来不值当：做出来顶 {(sum.Gives / each).ToString("0.#")} 个人，倒要搭进去 {sum.Costs.ToString("0.#")} 个人");
                return null;
            }
            var made = new LifeMachineMade
            {
                Drive = drive, Parts = parts, Lift = lift, Work = kind.Id, Fit = site.Fit, Watts = sum.Parts.Where(p => p.Part.Gift != null).Select(p => p.In).Max(), Burns = sum.Burns, Kilograms = sum.Kilograms,
                Bar = sum.Parts.Where(p => p.Part.Law?.Stands != null).Select(p => p.Level).DefaultIfEmpty(1).Max(), Strain = sum.Parts.Select(p => p.Strain).DefaultIfEmpty(0).Max(), Load = sum.Holds, Speed = sum.Speed, Floats = sum.Floats,
                Has = has.OrderBy(x => x, StringComparer.Ordinal).ToList(),
            };
            made.Fuel = machine.All().Where(p => p.Gift != null && p.Gift.Weighs > 0).Select(p => p.Gift.Id).FirstOrDefault() ?? "";
            if (drive == "wind")
                made.Wide = Math.Max(1.5, Math.Min(30, Math.Sqrt(made.Watts / (.6 * Math.Pow(5.5, 3)) * 4 / Math.PI)));
            if (drive == "horse")
                made.Animals = BeastsOf(r).Select(c => c.Animal.Id).Take((int)Math.Max(1, Math.Round(made.Watts / 600))).ToList();
            string at = place.Id;
            var there = kind.Id == "go" ? null : _town.Things.Where(x => x.Machine != null && x.At == at && x.Machine.Work == kind.Id).OrderByDescending(x => x.Machine.Usual).FirstOrDefault();
            made.Usual = sum.Gives;
            if (!god && there != null && there.Machine.Usual * 1.25 > sum.Gives)
            {
                problem = Tongue.F($"不比那儿的{there.Name}强");
                return null;
            }
            if (!god && kind.Id == "go" && _town.Things.Any(x => x.Machine != null && x.Owner == who && x.Vehicle && x.Machine.Usual * 1.25 > made.Usual))
            {
                problem = Tongue.S("不比自己有的那辆强");
                return null;
            }
            return made;
        }

        // Where a chain does not go together, in words.
        string Joint(Nature n, string drive, List<string> parts)
        {
            string gives = n.Gift(drive)?.Kind ?? "";
            foreach (string word in parts)
            {
                var law = n.Law(word.Split('+')[0]);
                if (law == null || law.Takes != gives || law.Also.Length > 0 != word.Contains("+"))
                    return law == null ? word : Tongue.F($"{law.Name}要的是{n.Kind(law.Takes)?.Name}{(law.Also.Length > 0 ? Tongue.F($"和{n.Kind(law.Also)?.Name}") : "")}，来的是{n.Kind(gives)?.Name}");
                gives = law.Gives;
            }
            return "";
        }

        // What someone can put into it: most of their own, and what those close to them lend.
        double PurseFor(Resident r) => r.State.Money * .8 + Lenders(r).Sum(x => x.Most);

        List<(Resident Who, double Most)> Lenders(Resident r) => _people.Where(x => x != r && !x.Gone && AdultNow(x) && x.State.Close(r.State.Person.Id) >= .4 && x.State.Money > 25)
            .OrderByDescending(x => x.State.Close(r.State.Person.Id)).ThenBy(x => x.Index).Take(3).Select(x => (x, (x.State.Money - 15) * .4)).ToList();

        // Parts put together: worked out by the world; it goes, and is worth it: they set about building it, and pay for it.
        bool Join(Resident r, LifeIdea idea, double t, out string problem)
        {
            string who = r.State.Person.Id;
            if (r.State.Try != null)
            {
                problem = Tongue.F($"手上还在琢磨{r.State.Try.What}，得先放下");
                return false;
            }
            if (r == _player || AdultNow(r))
                ++Joins;
            var made = PutTogether(r, idea, Has(), out var sum, out _, out var place, out problem);
            string what = idea.What.Length > 0 ? Phrase(idea.What) : Tongue.F($"{_town.Nature.Kind(idea.Work)?.Name}的机器");
            if (made == null)
            {
                CraftNote(t, Tongue.F($"{Name(who)}想做{what}：{problem}"));
                return false;
            }
            ++JoinsDone;
            Pays(r, sum, t);
            string name = idea.Called.Length > 0 ? idea.Called : what;
            r.State.Try = new LifeTry
            {
                What = name, Why = idea.Why, From = Crafts(who).Select(c => c.Craft).FirstOrDefault() ?? "", Craft = "machine." + idea.Work, Began = t, Days = Math.Max(4, Math.Min(60, 3 + sum.Built / 32)), Machine = made, At = place.Id,
                Make = new LifeMake { Id = "machine." + idea.Work, Name = Tongue.F($"做{name}"), Makes = "", PerHour = 1, OfTheWorld = true },
            };
            CraftNote(t, Tongue.F($"{Name(who)}动手做{name}（{MadeWords(made)}），算下来{GivesWords(made, sum)}"));
            return true;
        }

        /// <summary>How many times parts were put together, and how many of those went and were worth building.</summary>
        public int Joins, JoinsDone;

        string GivesWords(LifeMachineMade m, MachineSum s) => m.Work == "go" ? Tongue.F($"载 {s.Holds:0} 公斤，一小时走 {s.Speed * 3.6:0.#} 公里{(s.Floats ? Tongue.S("，离地") : "")}") : Tongue.F($"顶 {s.Gives / WorkAt(m.Work, _town.Places[0]).Each:0.#} 个人{(s.Burns > 0 ? Tongue.F($"，一小时烧 {s.Burns:0.#} 公斤") : "")}");

        /// <summary>A machine's parts in words, from what drives it: 风、风帆、齿轮、磨盘.</summary>
        public string MadeWords(LifeMachineMade m)
        {
            var n = _town.Nature;
            string One(string w) => string.Join(Tongue.S("配"), w.Split('+').Select(x => string.Join(Tongue.S("接"), x.Split('/').Select(y => n.Law(y)?.Name ?? n.Gift(y)?.Name ?? y))));
            return string.Join(Tongue.S("、"), new[] { n.Gift(m.Drive)?.Name ?? m.Drive }.Concat(m.Parts.Select(One))) + (m.Lift.Count > 0 ? Tongue.F($"；{string.Join(Tongue.S("、"), m.Lift.Select(One))}") : "");
        }

        void Pays(Resident r, MachineSum sum, double t)
        {
            double coins = CoinsFor(r, sum), own = Math.Min(coins, r.State.Money * .8), rest = coins - own;
            r.State.Money -= own;
            var lenders = Lenders(r);
            double could = lenders.Sum(x => x.Most);
            foreach (var (who, most) in lenders)
            {
                double lends = could <= 0 ? 0 : rest * most / could;
                if (lends < .5)
                    continue;
                who.State.Money -= lends;
                var debt = Debt(r.State.Person.Id, who.State.Person.Id);
                if (debt == null)
                    _debts.Add(debt = new LifeDebt { Debtor = r.State.Person.Id, Creditor = who.State.Person.Id, Since = t, Why = Tongue.S("凑钱做机器") });
                debt.Amount += lends;
            }
            // The stuff to whoever sells it here, else out of the town; the hours to those with least who have hands.
            foreach (var (stuff, kilograms) in StuffsOf(sum).ToList())
            {
                // (Their own first.)
                double wanted = kilograms;
                foreach (var g in GoodsOf(stuff).ToList())
                {
                    double uses = Math.Min(Have(r.State.Stock, g.Id), wanted / KilogramsEach(g));
                    if (uses <= 0)
                        continue;
                    r.State.Stock[g.Id] -= uses;
                    wanted -= uses * KilogramsEach(g);
                }
                double price = Math.Max(0, wanted) * PriceOfStuff(stuff);
                var goods = GoodsOf(stuff).Select(g => g.Id).ToHashSet();
                var seller = _people.Where(x => x != r && !x.Gone && TradeOf(x.State.Person.Id)?.Sells.Any(goods.Contains) == true).OrderBy(x => x.Index).FirstOrDefault()
                             ?? (stuff == "iron" ? _people.FirstOrDefault(x => x != r && !x.Gone && LifeTradeCode.ForgeHeat(_town.Place(x.State.Person.Work)?.Kind ?? "") >= 1000) : null);
                if (seller != null)
                    seller.State.Money += price;
            }
            double wages = Math.Max(0, sum.Built - OwnHours) * HourPay;
            var hands = _people.Where(x => x != r && !x.Gone && AdultNow(x) && x.State.Person.Habit.Count > 0).OrderBy(x => x.State.Money).ThenBy(x => x.Index).Take(4).ToList();
            foreach (var h in hands)
                h.State.Money += wages / hands.Count;
        }

        /// <summary>The god puts a machine there, someone's from now (world.machine): of any parts there are in this nature. Its id; or null and why it does not go.</summary>
        public string PutMachine(string who, LifeIdea idea, out string problem)
        {
            if (!(Find(who) is Resident r))
            {
                problem = "no one \"" + who + "\"";
                return null;
            }
            if (MachineOf(r, idea, out _, out problem) == null)
                return null;
            // (Kept as something that happened: a world lived again from its start has it built again.)
            // (Its id said now: what happened at one moment may come in another order then.)
            int before = _machinesMade;
            idea.Of = NewMachine(before + 1);
            PlayerDo(HappenPrefix + MachineHappens, who, Newtonsoft.Json.JsonConvert.SerializeObject(idea));
            return _machinesMade > before ? _madeThings[_madeThings.Count - 1].Id : null;
        }

        const string MachineHappens = "machine", ShownHappens = "shown";

        LifeMachineMade MachineOf(Resident r, LifeIdea idea, out LifePlace place, out string problem)
        {
            var has = Has();
            has.UnionWith(_town.Nature.Stuffs.Select(s => s.Id));
            return PutTogether(r, idea, has, out _, out _, out place, out problem, true);
        }

        string LayMachine(Resident r, LifeIdea idea, double t, out string problem)
        {
            var made = MachineOf(r, idea, out var place, out problem);
            if (made == null)
                return null;
            string name = idea.Called.Length > 0 ? idea.Called : Tongue.F($"{_town.Nature.Kind(idea.Work).Name}的机器");
            return MachineDone(r, new LifeTry { What = name, Machine = made, At = place.Id }, t, idea.Of);
        }

        string NewMachine(int n)
        {
            string id = "machine.made" + n;
            while (Thing(id) != null)
                id += "b";
            return id;
        }

        /// <summary>Someone sees something of nature now (world.shown): "" or why not.</summary>
        public string ShowLaw(string who, string law)
        {
            if (!(Find(who) is Resident r))
                return "no one \"" + who + "\"";
            string key = Sights().Select(s => s.Key).FirstOrDefault(k => k == law || k == GiftKey + law);
            if (key == null)
                return $"\"{law}\" is nothing people here could come to see; there are {string.Join(", ", Sights().Select(s => s.Key.Replace(GiftKey, "")))}";
            PlayerDo(HappenPrefix + ShownHappens, r.State.Person.Id, key);
            return "";
        }

        // It is built: it stands there, theirs; those by it see its parts at work; it can be made into something more.
        string MachineDone(Resident r, LifeTry x, double t, string called = "")
        {
            string who = r.State.Person.Id;
            r.State.Built++;
            ++_machinesMade;
            string id = called.Length > 0 && Thing(called) == null ? called : NewMachine(_machinesMade);
            var thing = new LifeNamedThing { Id = id, Kind = LifeNamedThing.MachineKind, Name = x.What, Owner = who, At = x.At, OfTheWorld = true, Machine = x.Machine, Maker = who };
            if (x.Machine.Work == "go")
            {
                thing.Kind = id;
                thing.Vehicle = true;
                _madeVehicles[id] = VehicleRow(x.Machine, x.What).ToString(Newtonsoft.Json.Formatting.None);
                _vehicleKinds = null;
            }
            _madeThings.Add(thing);
            LayMade();
            if (thing.Vehicle)
                AddVehicle(thing, null);
            if (_stood.TryGetValue(id, out var spot))
            {
                _stood.Remove(id);
                StandsAt(thing, spot);
            }
            foreach (string law in PartsOf(x.Machine))
                if (_town.Nature.Law(law)?.Old == false)
                    Sees(r, law, "tried", "", "", t);
            Learn(r, "mend.machine", 60, t);
            string text = Tongue.F($"{Name(who)}做出了{x.What}（{MadeWords(x.Machine)}）");
            r.State.Mood = Math.Min(1, r.State.Mood + .5);
            Remember(r, "try.done", "", "", .6, t);
            LastTries.Add((who, x.What, true, text));
            CraftNote(t, text);
            First("machine:" + x.Machine.Work + ":" + x.Machine.Drive + " " + string.Join(" ", x.Machine.Parts), text, t);
            SpreadCraft(who, Tongue.F($"{text}。"), "", .7, t);
            if (r == _player)
                PlayerCraftNote(text, t);
            MachineMade?.Invoke(thing);
            return id;
        }

        /// <summary>Told when somebody here has built a machine (the picture: what it looks like).</summary>
        public event Action<LifeNamedThing> MachineMade;

        // Something that goes about, as a kind of vehicle: its numbers are the machine's.
        JObject VehicleRow(LifeMachineMade m, string name)
        {
            var goods = m.Fuel.Length > 0 ? FuelFor(m.Fuel) : null;
            double size = Math.Max(.7, Math.Min(4, Math.Pow((m.Kilograms + m.Load * .3) / 500, 1.0 / 3))), speed = Math.Max(.3, m.Speed);
            bool wind = m.Drive == "wind", drawn = m.Drive == "horse", by = m.Drive == "hand" || m.Drive == "hauler";
            var o = new JObject
            {
                ["name"] = name, ["goes"] = m.Floats ? "air" : "wheels", ["by"] = wind ? "wind" : drawn && !m.Floats ? "draught" : by ? "rider" : "engine", ["seats"] = Math.Max(1, Math.Min(12, (int)(m.Load / 200))), ["holds"] = Math.Round(m.Load / 40, 1),
                ["speed"] = Math.Round(speed, 2), ["quickens"] = by || drawn ? .8 : .4, ["turns"] = Math.Round(3 * size, 1), ["long"] = Math.Round(2.2 * size, 1), ["wide"] = Math.Round(1.2 * size, 1), ["high"] = Math.Round(1.5 * size, 1), ["loud"] = m.Bar > 0 && m.Fuel.Length > 0 ? 150 : 25,
            };
            if (m.Floats)
                o["lifts"] = "straight";
            if (o["by"].ToString() == "draught")
                o["needs"] = new JObject { [_creatures.Where(c => m.Animals.Contains(c.Animal.Id)).Select(c => c.Animal.Species).FirstOrDefault() ?? "horse"] = Math.Max(1, m.Animals.Count) };
            if (goods != null)
            {
                double hour = m.Burns / KilogramsEach(goods);
                (o["fuel"], o["burns"], o["tank"]) = (goods.Id, Math.Round(Math.Min(100, hour / (speed * 3.6)), 3), Math.Round(Math.Max(1, hour * 4), 1));
            }
            return o;
        }

        // ── written down ──

        readonly List<LifeBook> _books = new List<LifeBook>();
        public IReadOnlyList<LifeBook> Books => _books;

        bool Write(Resident r, double t, out string problem)
        {
            problem = "";
            string who = r.State.Person.Id;
            var laws = r.State.Seen.Keys.Where(k => !_books.Any(b => b.By == who && b.Laws.Contains(k))).ToList();
            var crafts = Crafts(who).Where(c => c.Skill >= .7 && Craft(c.Craft) != null && !_books.Any(b => b.By == who && b.Crafts.Contains(c.Craft))).Select(c => c.Craft).ToList();
            if (laws.Count + crafts.Count == 0)
                problem = Tongue.S("会的、见过的都写过了，或者还没有值得写的");
            string place = r.State.Person.Work.Length > 0 ? r.State.Person.Work : r.State.Person.Home;
            if (problem.Length > 0 || place.Length == 0)
                return false;
            var book = new LifeBook { Id = "book" + (_books.Count + 1), By = who, Place = place, Laws = laws, Crafts = crafts, Since = t, Title = Tongue.F($"{Name(who)}记的{(crafts.Count > 0 ? CraftName(crafts[0]) : Tongue.S("怪事"))}") };
            _books.Add(book);
            CraftNote(t, Tongue.F($"{Name(who)}把自己会的、见过的写成了一本：{book.Title}"));
            return true;
        }

        // Read by whoever works or lives where it is kept and cares to; gone when the place burns down.
        void BooksDay(int day, double t)
        {
            for (int i = _books.Count - 1; i >= 0; --i)
            {
                var b = _books[i];
                var place = _town.Place(b.Place);
                if (b.Place.Length == 0)
                    continue;
                if (place == null || place.Gone || place.Building.Length > 0 && Unlivable(place.Building))
                {
                    CraftNote(t, Tongue.F($"{b.Title}烧没了"));
                    b.Place = "";
                    continue;
                }
                foreach (var r in _people)
                {
                    var p = r.State.Person;
                    if (r.Gone || Small(r) || p.Work != b.Place && p.Home != b.Place || Hash(r.Index, day, i, 185) >= .03 * p.Trait("curious"))
                        continue;
                    foreach (string law in b.Laws)
                        Sees(r, law, "book", b.By, "", t);
                    foreach (string craft in b.Crafts)
                    {
                        bool lost = _lost.ContainsKey(craft);
                        Learn(r, craft, 20, t, 1, Math.Max(Skill(r, craft), .3), b.By);
                        if (lost && Skill(r, craft) >= .2)
                            TakeUp(r, craft);
                    }
                }
            }
        }

        // ── ideas with nobody thinking (P6) ──

        /// <summary>
        /// Ideas a day in the whole town with no model asked (0: none): somebody joins, as it comes, what they know of. A floor under what
        /// minds would do, to go through generations with.
        /// </summary>
        public double Wonder;

        void WonderDay(int day, double t)
        {
            if (Wonder <= 0 || Hash(0x51, day, 0, 191) >= Wonder)
                return;
            var able = _people.Where(r => !r.Gone && AdultNow(r) && r.State.Try == null && r.State.Person.Habit.Count > 0).ToList();
            if (able.Count == 0)
                return;
            // (The curious oftener than the rest.)
            var r1 = able[(int)(Hash(0x52, day, 0, 192) * able.Count)];
            var r2 = able[(int)(Hash(0x53, day, 0, 193) * able.Count)];
            var who = r1.State.Person.Trait("curious") >= r2.State.Person.Trait("curious") ? r1 : r2;
            var n = _town.Nature;
            var has = Has();
            if (Hash(0x54, day, 0, 194) < .1 && Write(who, t, out _))
                return;
            // Now and then stuffs into the fire, to see (one or two of what is about, at some heat the town has).
            if (Hash(0x56, day, 0, 196) < .3)
            {
                var about = _town.Goods.Where(g => StuffOf(g).Length > 0 && !g.Food && _people.Any(p => !p.Gone && Have(p.State.Stock, g.Id) >= 1)).ToList();
                if (about.Count > 0)
                {
                    LifeGoods Any(int salt) => about[(int)(Hash(0x57, day, 0, salt) * about.Count)];
                    Look(who, new LifeIdea { Do = "look", Stuff = new[] { Any(197).Id, Any(198).Id }.Distinct().ToList(), Heat = Math.Floor(HottestFire * (.6 + .4 * Hash(0x58, day, 0, 199))) }, t, out _);
                }
                return;
            }
            var dice = new NatureDice((long)(Hash(0x55, day, who.Index, 195) * 1e15));
            var kinds = n.Laws.Where(l => KnowsLaw(who.State.Person.Id, l)).ToList();
            var gifts = n.Gifts.Where(g => KnowsGift(who, g)).ToList();
            var ends = kinds.Select(l => l.Gives).Distinct().Where(k => n.Kind(k)?.Out == true && k != "lift").ToList();
            if (ends.Count == 0)
                return;
            LifeIdea best = null;
            double top = 0;
            for (int i = 0; i < 16; ++i)
            {
                var idea = new LifeIdea { Do = "join", Work = dice.Pick(ends) };
                var words = Random(idea.Work, 7);
                if (words == null)
                    continue;
                (idea.Drive, idea.Parts) = (words[0], words.Skip(1).ToList());
                if (idea.Work == "go" && kinds.Any(l => l.Gives == "lift") && dice.Share() < .5)
                    idea.Lift = Random("lift", 4) ?? idea.Lift;
                if (PutTogether(who, idea, has, out _, out double value, out _, out _) != null && value > top)
                    (best, top) = (idea, value);
            }
            if (best == null)
            {
                ++Joins;
                return;
            }
            var made = n.Law(best.Parts.Last().Split('+')[0]);
            best.What = Tongue.F($"{(n.Gift(best.Drive)?.Name ?? "")}带的{(best.Work == "go" ? Tongue.S("车", "made") : Tongue.F($"{n.Kind(best.Work).Name}机"))}");
            Join(who, best, t, out _);

            List<string> Random(string kind, int deep)
            {
                var from = kinds.Where(l => l.Gives == kind).ToList();
                var given = gifts.Where(g => g.Kind == kind).ToList();
                if (deep <= 0 && given.Count == 0 || from.Count + given.Count == 0)
                    return null;
                int k = deep <= 0 ? from.Count + dice.Of(given.Count) : dice.Of(from.Count + 2 * given.Count);
                if (k >= from.Count)
                    return new List<string> { given[(k - from.Count) % given.Count].Id };
                var words = Random(from[k].Takes, deep - 1);
                if (words == null)
                    return null;
                string word = from[k].Id;
                if (from[k].Also.Length > 0)
                {
                    var also = Random(from[k].Also, 1);
                    if (also == null || also.Any(w => w.Contains("+")))
                        return null;
                    word += "+" + string.Join("/", also);
                }
                words.Add(word);
                return words;
            }
        }

        /// <summary>What came of nature here, in words: when each thing was first seen, by whom, how many know of it; smelted; the machines; the grounds; what was joined.</summary>
        public string NatureReport()
        {
            var text = new System.Text.StringBuilder();
            text.AppendLine(Tongue.F($"接过 {Joins} 回，接得成又值得做的 {JoinsDone} 回，做出来 {_machinesMade} 台；写下来的 {_books.Count} 本（烧没了 {_books.Count(b => b.Place.Length == 0)} 本）"));
            foreach (var x in _firsts.OrderBy(k => k.Value.T))
                text.AppendLine(Tongue.F($"第 {DayOf(x.Value.T) + 1} 天　{x.Value.Words}{(Sights().Any(s => s.Key == x.Key) ? Tongue.F($"（{x.Key}，如今 {_people.Count(p => !p.Gone && p.State.Seen.ContainsKey(x.Key))} 个人知道）") : "")}"));
            foreach (var x in Machines)
                text.AppendLine(Tongue.F($"{x.Id} {x.Name}（{Name(x.Owner)}，{PlaceName(x.At)}）：{MadeWords(x.Machine)}；{MachineWords(x)}"));
            foreach (var g in Grounds)
                text.AppendLine(Tongue.F($"{g.Ground.Name}：{(g.Now.Found ? Tongue.F($"出了 {g.Now.Taken:0}，剩 {g.Ground.Holds - g.Now.Taken:0}，深 {DepthOf(g.Ground):0.#} 米，水 {g.Now.Water:0.#} 方，难了 {HarderNow(g.Ground.Goods):0.##} 倍") : Tongue.S("还没人知道"))}"));
            foreach (var g in _town.Goods.Where(g => StuffOf(g).Length > 0))
                text.AppendLine(Tongue.F($"{g.Name}：眼下 {g.Price * HarderNow(g.Id):0.##} 文（原先 {g.Price:0.##}），镇上有 {_people.Where(p => !p.Gone).Sum(p => Have(p.State.Stock, g.Id)):0}"));
            return text.ToString();
        }

        /// <summary>What was first of its kind here: a law seen, a stuff smelted, a machine of such parts: when, and in words.</summary>
        readonly SortedDictionary<string, LifeFirst> _firsts = new SortedDictionary<string, LifeFirst>(StringComparer.Ordinal);
        public IReadOnlyDictionary<string, LifeFirst> Firsts => _firsts;

        void First(string key, string words, double t)
        {
            if (!_firsts.ContainsKey(key))
                _firsts[key] = new LifeFirst { T = t, Words = words };
        }

        // ── for the minds ──

        /// <summary>What someone knows of nature that not everybody does, and the machines they have seen at work, for their mind ("" nothing). No reasons and no numbers.</summary>
        public string NatureWordsOf(string id)
        {
            if (!Natural || !(Find(id) is Resident r))
                return "";
            var n = _town.Nature;
            var text = new System.Text.StringBuilder();
            string How(LifeSight s) => s.How == "told" ? Tongue.F($"听{Name(s.From)}说的") : s.How == "book" ? Tongue.S("书上看的") : s.How == "machine" ? Tongue.S("在机器上看见的") : Tongue.S("亲眼见的");
            var seen = new List<string>();
            foreach (var s in Sights().Where(s => r.State.Seen.ContainsKey(s.Key)))
            {
                var mine = r.State.Seen[s.Key];
                string takes = s.Law != null ? Tongue.F($"，吃 {s.Law.Takes}{(s.Law.Also.Length > 0 ? Tongue.F($" 和 {s.Law.Also}") : "")}，出 {s.Law.Gives}") : Tongue.F($"，自己出 {s.Gift.Kind}");
                seen.Add(Tongue.F($"{(s.Law != null ? s.Law.Id : s.Gift.Id)}：{s.Sight}{takes}（{How(mine)}{(mine.Guess.Length > 0 ? Tongue.F($"；他觉得：{mine.Guess}") : "")}）"));
            }
            if (seen.Count > 0)
                text.Append(Tongue.F($"他见过、听过的怪事（id：看见什么，吃哪种劲，出哪种劲）：{string.Join(Tongue.S("；"), seen)}\n"));
            var machines = Machines.Where(x => PartsOf(x.Machine).All(l => KnowsLaw(id, n.Law(l)) || n.Gift(l) != null)).Take(8).ToList();
            if (machines.Count > 0)
                text.Append(Tongue.F($"镇上的机器，怎么接的他看得明白（id 名字，在哪：从推它的往后）：{string.Join(Tongue.S("；"), machines.Select(x => Tongue.F($"{x.Id} {x.Name}，{PlaceName(x.At)}：{x.Machine.Drive} {string.Join(" ", x.Machine.Parts)}，{MachineWords(x)}")))}\n"));
            var grounds = Grounds.Where(g => g.Now.Found).Select(g => Tongue.F($"{g.Ground.Name}（{(PlaceOf(g.Ground)?.Id ?? "")}）{(g.Ground.Grows > 0 ? Tongue.F($"还剩 {Math.Round(10 * (1 - g.Now.Taken / g.Ground.Holds))} 成") : Tongue.F($"挖到 {DepthOf(g.Ground).ToString("0")} 米{(g.Now.Water > .5 ? Tongue.F($"，积水 {g.Now.Water.ToString("0")} 方") : "")}"))}，出{UseName(g.Ground.Goods)}")).ToList();
            if (grounds.Count > 0)
                text.Append(Tongue.F($"地里的：{string.Join(Tongue.S("；"), grounds)}\n"));
            var broken = Machines.Where(x => x.Used(id) && MachineGives(x, Now, out _) <= Man).Select(x => Tongue.F($"{x.Name}{MachineWords(x)}", "machine")).ToList();
            if (broken.Count > 0)
                text.Append(Tongue.F($"他的机器眼下：{string.Join(Tongue.S("；"), broken)}\n"));
            return text.ToString();
        }

        /// <summary>What everybody here knows from before of what drives what, for every mind alike: ids, what each takes and gives.</summary>
        public string KnownParts()
        {
            var n = _town.Nature;
            return Tongue.F($"人人都会的件（id 名字：吃哪种劲→出哪种劲）：{string.Join(Tongue.S("；"), n.Laws.Where(l => l.Old).Select(l => Tongue.F($"{l.Id} {l.Name}：{l.Takes}→{l.Gives}")))}。能推它的（id 名字：出哪种劲）：{string.Join(Tongue.S("；"), n.Gifts.Where(g => !g.Own && (g.Id != "stream" || _town.Streams?.Count > 0) && (g.Kind != "burning" || FuelFor(g.Id) != null)).Select(g => Tongue.F($"{g.Id} {g.Name}：{g.Kind}")))}。劲有这几种：{string.Join(Tongue.S("、"), n.Kinds.Where(k => !k.Out && !k.Own).Select(k => k.Id + " " + k.Name))}。能派的活（work）：{string.Join(Tongue.S("、"), n.Kinds.Where(k => k.Out && k.Id != "lift").Select(k => k.Id + " " + k.Name))}。");
        }
    }
}
