using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>Something of a life worth the town's chronicle: someone born, grown, wed, dead, taken over from, moved; an illness going round.</summary>
    public sealed class LifeDatum
    {
        public double Time;
        /// <summary>born, stage, wed, died, shop, work, moved, ill, house.</summary>
        public string Kind = "", Who = "", Other = "", Text = "";
    }

    /// <summary>What someone's mind has said of the year to come (Docs/LifeCycle_Plan_20261222.md 8.2): nothing said, the rules decide.</summary>
    public sealed class LifeWish
    {
        /// <summary>How much they want a child (0 to 1); NaN: not said.</summary>
        public double Child = double.NaN;
        /// <summary>Whom they mean to marry (an id), "none" nobody, "" not said. To whom they mean to leave what they keep ("" not said).</summary>
        public string Marry = "", Heir = "";
        public double Said;
    }

    public sealed partial class LifeState
    {
        // ── a life (LifeAges, LifeHealth, LifeFamily; only in a town whose people have ages) ──
        /// <summary>When they were born (game seconds; before the world began for most); NaN: nobody ages here.</summary>
        public double Born = double.NaN;
        /// <summary>The stage of life they are in (LifeAges: 0 in arms … 4 old); -1 not said.</summary>
        public int Stage = -1;
        /// <summary>"f" or "m"; their parents, by blood (ids; "" not known).</summary>
        public string Sex = "", Mother = "", Father = "";
        /// <summary>Not walking yet: who has them (an id); "" once they walk.</summary>
        public string Held = "";
        /// <summary>What they have of strength, 0 (dead) to 1; at most what their age allows.</summary>
        public double Health = 1;
        /// <summary>What they are ill with (null: nothing); the illnesses they are safe from, and till when.</summary>
        public LifeIll Ill;
        public readonly SortedDictionary<string, double> Safe = new SortedDictionary<string, double>(StringComparer.Ordinal);
        /// <summary>Hours since they last had a meal (a drink with something to it counts half).</summary>
        public double Fasted;
        /// <summary>Hours since the last night's reckoning spent starving (nothing to eat for over a day), chilled through, wet through, worn out; whether they ate what had gone off.</summary>
        public double Starved, Chilled, Wetted, Spent;
        public bool AteFoul;
        /// <summary>With child: when it is due (NaN: not), by whom; when they last bore one.</summary>
        public double Due = double.NaN, Bore = double.NaN;
        public string DueBy = "";
        /// <summary>Whom they lost (a widow's or widower's).</summary>
        public string Lost = "";
        public LifeWish Wish;
        /// <summary>What a trader owes the ship for goods had on credit (a trader without the coins for a sack is trusted with one).</summary>
        public double OwesShip;
        /// <summary>Given up their work for their age.</summary>
        public bool Retired;
    }

    /// <summary>
    /// Ages (Docs/LifeCycle_Plan_20261222.md 4): everyone has a birthday and ages by the town's calendar; the stage of their life says what
    /// their day is, what work they do and how fast they walk. All of it is only in a town whose code gives ages (LifeTown.Ages): any other
    /// lives as before, to the word.
    /// </summary>
    public sealed partial class LifeWorld
    {
        const int LivesDue = -99995;
        /// <summary>The hour of the night lives are reckoned: who is born, falls ill, dies.</summary>
        public const double LivesHour = 2;

        /// <summary>Whether people age, fall ill, are born and die here.</summary>
        public bool Aging => _town.Ages != null;

        readonly List<LifeDatum> _chronicle = new List<LifeDatum>();
        bool _livesQueued;
        int _born;

        /// <summary>Everything of the lives lived here worth keeping, in order (births, weddings, deaths, shops passed on): kept for good.</summary>
        public IReadOnlyList<LifeDatum> Chronicle => _chronicle;

        /// <summary>Someone entered another stage of life (their look is made again): their id.</summary>
        public event Action<string> GrewUp;

        /// <summary>The days of a year here.</summary>
        public double DaysInYear => YearDays;

        /// <summary>The year a moment is in, 0 the first (from the day the world began at).</summary>
        public int YearOf(double t) => (int)Math.Floor((t - Math.Floor(Start / Day) * Day) / (YearDays * Day));

        double AgeOf(Resident r, double t) => (t - r.State.Born) / (YearDays * Day);

        /// <summary>How old someone is, in years (the dead: when they died); NaN: nobody ages here.</summary>
        public double AgeOf(string id)
        {
            var r = id == PlayerId ? _player : _byId.TryGetValue(id ?? "", out var x) ? x : null;
            if (r == null || double.IsNaN(r.State.Born))
                return double.NaN;
            double at = Now;
            if (r.Gone && _died.Any(d => d.Who == id))
                at = _died.Last(d => d.Who == id).Time;
            return AgeOf(r, at);
        }

        /// <summary>The stage of life someone is in (LifeAges); -1: nobody ages here.</summary>
        public int StageOf(string id) => StateOf(id)?.Stage ?? (id == PlayerId && Aging ? _town.Ages.StageAt(AgeOf(PlayerId)) : -1);

        /// <summary>Whether someone is old enough to have a mind that is asked: half-grown and up (everyone, where nobody ages).</summary>
        public bool Thinks(string id) => !Aging || StageOf(id) >= LifeAges.HalfGrown || StageOf(id) < 0;

        bool Small(Resident r) => Aging && r != _player && r.State.Stage >= 0 && r.State.Stage < LifeAges.HalfGrown;
        bool AdultNow(Resident r) => !Aging || r == _player || r.State.Stage >= LifeAges.Grown;

        void Chronicled(string kind, string who, string other, string text, double t) => _chronicle.Add(new LifeDatum { Time = t, Kind = kind, Who = who, Other = other, Text = text });

        // ── the start, and whoever comes later ──

        // Everyone their age, whose they are and whom they are married to; the first night's reckoning queued.
        void SowLives(double t)
        {
            foreach (var r in _people)
                Lives(r, t);
            FitAges(t);
            _player.State.Born = t - _town.Ages.Player * YearDays * Day;
            foreach (var r in _people)
                Enters(r, t);
            QueueLives(t);
        }

        // A world whose people had no ages till now (its code has given them, or an older state is read): from here on. An age the code has changed is taken.
        void LivesBegin(LifeTown code)
        {
            if (!Aging)
                return;
            foreach (var said in code.People)
                if (_byId.TryGetValue(said.Id, out var r) && !r.Gone)
                {
                    var p = r.State.Person;
                    bool other = said.Age.HasValue && said.Age != p.Age;
                    p.Age = said.Age;
                    p.Sex = said.Sex;
                    p.Parents = said.Parents;
                    if (other && !double.IsNaN(r.State.Born))
                    {
                        r.State.Born = Now - (said.Age.Value + Hash(r.Index, 0, 0, 301)) * YearDays * Day;
                        r.State.Health = Math.Min(r.State.Health, CapOf(r, Now));
                        if (r.State.Stage != _town.Ages.StageAt(AgeOf(r, Now)))
                            Enters(r, Now);
                    }
                }
            if (!_livesQueued)
                SowLives(Now);
        }

        void QueueLives(double t)
        {
            if (_livesQueued)
                return;
            double at = Math.Floor(t / Day) * Day + LivesHour * Hour;
            _queue.Add((at > t ? at : at + Day, LivesDue));
            _livesQueued = true;
        }

        static readonly string[] SpouseWords = { "两口子", "夫妻", "夫妇" };
        static readonly string[] ParentWords = { "父女", "母女", "父子", "母子" };

        static bool SpouseTie(string why) => SpouseWords.Any(w => why.Contains(w)) || Tongue.English && Names.Married(why);
        // Whose parent, whose child, as one of ParentWords; null: no such tie.
        static string ParentTie(string why) => ParentWords.FirstOrDefault(w => why.Contains(w)) ?? (Tongue.English ? Names.Parent(why) : null);

        // Their birthday, sex, strength: as the code says, else by their kind, else somewhere in the middle of life.
        void Lives(Resident r, double t)
        {
            var s = r.State;
            if (!double.IsNaN(s.Born))
                return;
            var p = s.Person;
            var kind = p.Kind.Length > 0 ? _town.Kind(p.Kind) : null;
            double age = p.Age ?? (kind?.Ages != null ? kind.Ages[0] + (kind.Ages[1] - kind.Ages[0]) * Hash(r.Index, 0, 0, 300) : 20 + 28 * Hash(r.Index, 0, 0, 300));
            // (A whole age said: their birthday some time in the year past.)
            if (p.Age.HasValue && Math.Abs(age - Math.Round(age)) < 1e-9)
                age += Hash(r.Index, 0, 0, 301);
            s.Born = t - age * YearDays * Day;
            s.Sex = p.Sex.Length > 0 ? p.Sex : SexOf(r);
            if (p.Parents != null)
                foreach (string id in p.Parents)
                    if (_byId.TryGetValue(id, out var parent))
                    {
                        if (SexOf(parent) == "f")
                            s.Mother = id;
                        else
                            s.Father = id;
                    }
            foreach (var b in _town.Bonds)
                if (b.From == p.Id && _byId.TryGetValue(b.To, out var other))
                {
                    if (s.Spouse.Length == 0 && other.State.Spouse.Length == 0 && SpouseTie(b.Why))
                    {
                        s.Spouse = b.To;
                        other.State.Spouse = p.Id;
                    }
                }
            s.Health = CapOf(r, t) * (.88 + .12 * Hash(r.Index, 0, 0, 302));
        }

        // Ages nobody said, fitted to those they belong with: a couple near each other, a parent old enough; who is whose child by the words of a tie.
        void FitAges(double t)
        {
            double year = YearDays * Day;
            bool Said(Resident r) => r.State.Person.Age.HasValue;
            foreach (var b in _town.Bonds.Where(b => string.CompareOrdinal(b.From, b.To) < 0))
            {
                if (!_byId.TryGetValue(b.From, out var x) || !_byId.TryGetValue(b.To, out var y))
                    continue;
                if (SpouseTie(b.Why))
                {
                    var (fits, to) = Said(x) || !Said(y) && x.Index < y.Index ? (y, x) : (x, y);
                    if (!Said(fits))
                        fits.State.Born = to.State.Born + (fits.State.Sex == "f" ? 2 : -2) * year + (Hash(fits.Index, 0, 0, 303) - .5) * 6 * year;
                    if (x.State.Sex == y.State.Sex && x.State.Person.Sex.Length == 0 && y.State.Person.Sex.Length == 0)
                        (x.State.Sex, y.State.Sex) = SexScore(x) >= SexScore(y) ? ("f", "m") : ("m", "f");
                }
                string word = ParentTie(b.Why);
                if (word != null)
                {
                    // (The parent: the one of the sex the word says, else the elder.)
                    string sex = word[0] == '母' ? "f" : "m", child = word[1] == '女' ? "f" : "m";
                    var parent = Said(x) && Said(y) || x.State.Sex == y.State.Sex ? x.State.Born <= y.State.Born ? x : y : x.State.Sex == sex && y.State.Sex == child ? x : y;
                    var young = parent == x ? y : x;
                    if (!Said(young) && young.State.Born < parent.State.Born + 17 * year)
                        young.State.Born = Math.Min(t - year, parent.State.Born + (18 + 8 * Hash(young.Index, 0, 0, 304)) * year);
                    if (sex == "f")
                        young.State.Mother = parent.State.Person.Id;
                    else
                        young.State.Father = parent.State.Person.Id;
                }
            }
            foreach (var r in _people)
                r.State.Health = CapOf(r, t) * (.88 + .12 * Hash(r.Index, 0, 0, 302));
        }

        static readonly string[] WomanEnds = { "嫂", "婶", "婆", "姨", "姑", "妹", "娘", "姐", "奶奶", "夫人" }, ManEnds = { "伯", "叔", "爷", "公", "掌柜", "老板", "先生", "神父", "哥", "父" };
        static readonly string[] WomanWords = { "女人", "女孩", "姑娘", "妇", "女", "妻", "婆", "wife", "woman", "girl", "widow" }, ManWords = { "男人", "男孩", "小伙", "老头", "汉", "男", "fisherman", "fishermen", " man", "boy" };

        // What their name and their looks say: more than nought, a woman.
        double SexScore(Resident r)
        {
            var p = r.State.Person;
            var kind = p.Kind.Length > 0 ? _town.Kind(p.Kind) : null;
            double score = 0;
            if (WomanEnds.Any(w => p.Name.EndsWith(w, StringComparison.Ordinal)))
                score += 4;
            if (ManEnds.Any(w => p.Name.EndsWith(w, StringComparison.Ordinal)))
                score -= 4;
            string look = p.Who + " " + (kind == null ? "" : kind.Id + " " + kind.Name + " " + kind.Who);
            score += 2 * WomanWords.Count(w => look.Contains(w)) - 2 * ManWords.Count(w => look.Contains(w));
            int she = p.About.Count(c => c == '她'), he = p.About.Count(c => c == '他');
            score += she > he ? 1 : he > she ? -1 : 0;
            if (Tongue.English)
                score += Names.Sex(p.Name, look, p.About);
            // (阿某, 小某, 老某, 大某 with nothing else said: more of them men.)
            score -= p.Name.Length > 0 && "老大".IndexOf(p.Name[0]) >= 0 ? .5 : 0;
            return score;
        }

        string SexOf(Resident r)
        {
            var p = r.State.Person;
            if (r.State.Sex.Length > 0)
                return r.State.Sex;
            if (p.Sex.Length > 0)
                return p.Sex;
            string kinds = p.Kind.Length > 0 ? _town.Kind(p.Kind)?.Sex ?? "" : "";
            if (kinds.Length > 0)
                return kinds;
            double score = SexScore(r);
            return score > 0 ? "f" : score < 0 ? "m" : Hash(r.Index, 0, 0, 305) < .5 ? "f" : "m";
        }

        // ── the stages ──

        /// <summary>As the stage of their life has them, when they are first in the world with it: the code's day for them stands if it gives one.</summary>
        void Enters(Resident r, double t)
        {
            var s = r.State;
            s.Stage = _town.Ages.StageAt(AgeOf(r, t));
            var p = s.Person;
            if (s.Stage == LifeAges.InArms)
                InArms(r);
            else if (p.Habit.Count == 0 && p.Home.Length > 0 && !p.HasAt)
                NewDay(r, s.Stage == LifeAges.AChild ? ChildsDay() : s.Stage == LifeAges.AnOld ? OldsDay() : HomesDay());
        }

        void InArms(Resident r)
        {
            var p = r.State.Person;
            NewDay(r, new List<LifeHabitStep>());
            p.At = _town.Place(p.Home)?.At ?? new double[3];
            r.State.Held = CarerOf(r)?.State.Person.Id ?? "";
        }

        /// <summary>Who looks after a small one: the mother, the father, else whoever is grown in the house.</summary>
        Resident CarerOf(Resident r)
        {
            var s = r.State;
            Resident Here(string id) => id.Length > 0 && _byId.TryGetValue(id, out var x) && !x.Gone && x.State.Person.Home == s.Person.Home ? x : null;
            return Here(s.Mother) ?? Here(s.Father) ?? Household(r).Where(x => x != r && AdultNow(x) && !x.Gone).OrderBy(x => x.State.Sex == "f" ? 0 : 1).ThenBy(x => x.Index).FirstOrDefault();
        }

        static List<LifeHabitStep> Steps(params (double From, string At, string Doing)[] steps) => steps.Select(x => new LifeHabitStep { From = x.From, At = x.At, Doing = x.Doing }).ToList();

        static List<LifeHabitStep> ChildsDay() => Steps((6.75, "home", "eat"), (8, "home", "play"), (11.75, "home", "eat"), (13, "home", "play"), (17.75, "home", "eat"), (18.5, "home", "rest"), (20, "home", "sleep"));

        List<LifeHabitStep> OldsDay()
        {
            string square = _town.Places.FirstOrDefault(x => x.Kind == "square" && !x.Gone)?.Id ?? "home", church = _town.Places.FirstOrDefault(x => x.Kind == "church" && !x.Gone)?.Id ?? square;
            return Steps((6.5, "home", "eat"), (8.5, square, "rest"), (11.5, "home", "eat"), (13, "home", "rest"), (14.5, church, church == square ? "rest" : "pray"), (16, square, "chat"), (18, "home", "eat"), (20.5, "home", "sleep"));
        }

        static List<LifeHabitStep> HomesDay() => Steps((6, "home", "eat"), (7.5, "home", "work"), (11.75, "home", "eat"), (13, "home", "rest"), (15, "home", "work"), (18, "home", "eat"), (21, "home", "sleep"));

        // The world gives them another day (what the code gave is kept beside it: a code read again changes it only if it says something else).
        void NewDay(Resident r, List<LifeHabitStep> steps)
        {
            var p = r.State.Person;
            p.CodeHabit = p.CodeHabit ?? p.Habit;
            p.Habit = steps;
            foreach (string key in _restHabits.Keys.Where(k => k == p.Id || k == p.Id + "festival").ToList())
                _restHabits.Remove(key);
        }

        // Another stage of life has come.
        void Grows(Resident r, int stage, double t)
        {
            var s = r.State;
            var p = s.Person;
            int was = s.Stage;
            s.Stage = stage;
            string id = p.Id, name = Name(id);
            int age = (int)Math.Floor(AgeOf(r, t));
            switch (stage)
            {
                case LifeAges.AChild:
                {
                    s.Held = "";
                    NewDay(r, ChildsDay());
                    // (In arms nothing was counted of them: their hours begin now, not the day they were born.)
                    r.Since = t;
                    s.Fasted = s.Starved = s.Chilled = s.Wetted = s.Spent = 0;
                    s.Mood = Math.Max(0, s.Mood);
                    Begin(r, t);
                    Queue(r, Math.Max(t + Minute, Math.Min(s.Until, t + 6 * Hour)));
                    Chronicled("stage", id, "", Tongue.F($"{name}会走会跑了，成天在外头玩。"), t);
                    break;
                }
                case LifeAges.HalfGrown:
                {
                    string how = HelpsAt(r, t);
                    Chronicled("stage", id, "", Tongue.F($"{name} {age} 岁了{(how.Length > 0 ? Tongue.F($"，{how}") : "")}。"), t);
                    break;
                }
                case LifeAges.Grown:
                {
                    string how = ComesOfAge(r, t);
                    Chronicled("stage", id, "", Tongue.F($"{name}长大成人了{(how.Length > 0 ? Tongue.F($"，{how}") : "")}。"), t);
                    break;
                }
                case LifeAges.AnOld:
                    Chronicled("stage", id, "", Tongue.F($"{name} {age} 岁，上了年纪。"), t);
                    break;
            }
            if (was >= 0)
            {
                GrewUp?.Invoke(id);
                Comes("grew", () => new JObject { ["who"] = id, ["stage"] = LifeAges.StageIds[stage], ["age"] = age });
            }
        }

        // ── what the years do to work and walking ──

        /// <summary>How much of a grown hand's work someone does in an hour: by their age and what strength they have (1 where nobody ages).</summary>
        double Works(Resident r, double t)
        {
            if (!Aging || r == _player)
                return 1;
            var s = r.State;
            double share = s.Stage == LifeAges.HalfGrown ? .6 : 1;
            if (s.Stage == LifeAges.AnOld)
            {
                double over = (AgeOf(r, t) - _town.Ages.Old) * _town.Rules[LifeRules.OldFail];
                share = Math.Max(.2, 1 - .015 * over - .025 * Math.Max(0, over - 15));
            }
            if (s.Health < .5)
                share *= .4 + 1.2 * s.Health;
            if (s.Due - t < YearDays * Day * .25)
                share *= .7;
            return share;
        }

        public double WorksOf(string id) => _byId.TryGetValue(id ?? "", out var r) ? Works(r, Now) : 1;

        /// <summary>How fast someone walks against a grown person in their strength (1 where nobody ages).</summary>
        double Walks(Resident r, double t)
        {
            if (!Aging)
                return 1;
            var s = r.State;
            double pace = r == _player ? 1 : s.Stage == LifeAges.AChild ? .75 : s.Stage == LifeAges.AnOld ? Math.Max(.5, 1 - .012 * (AgeOf(r, t) - _town.Ages.Old)) : 1;
            return s.Health < .4 ? pace * (.6 + s.Health) : pace;
        }

        public double WalksOf(string id) => id == PlayerId ? Walks(_player, Now) : _byId.TryGetValue(id ?? "", out var r) ? Walks(r, Now) : 1;

        /// <summary>How much someone eats against a grown person.</summary>
        double Eats(Resident r) => !Aging || r == _player ? 1 : r.State.Stage == LifeAges.AChild ? .5 : r.State.Stage == LifeAges.InArms ? 0 : 1;

        /// <summary>Meals a home likes to have in: two, and more for more mouths (two, where nobody ages).</summary>
        double MealsWanted(string home) => !Aging ? 2 : Math.Max(2, 1.2 * _people.Where(x => !x.Gone && x.State.Person.Home == home).Sum(Eats));

        // ── a child's day: at home, and out playing where there are others or their own people ──

        Choice ChildChoice(Resident r, double t)
        {
            var s = r.State;
            var p = s.Person;
            var habit = HabitChoice(r, t);
            var home = _town.Place(HomeOf(p)) ?? habit.Place;
            double hour = HourOf(t);
            var weather = WeatherAt(t);
            var options = new List<Choice>();
            if (habit.Doing == "sleep" || habit.Doing != "play")
                options.Add(With(habit, 1));
            else
            {
                options.Add(new Choice { Place = home, Doing = "play", Why = LifeWhy.Habit, Until = habit.Until, Score = weather.Wet ? 1.2 : .55 });
                if (!weather.Wet)
                    foreach (var place in _town.Places)
                    {
                        if (!place.OpenAt(hour) || place.Id == home.Id || place.Inside && !(place.Id == ParentsWork(r)))
                            continue;
                        bool open = place.Kind == "square" || place.Kind == "yard" || place.Kind == "view" || place.Kind == "market" || place.Kind == "quay";
                        if (!open && place.Id != ParentsWork(r))
                            continue;
                        int others = _present.TryGetValue(place.Id, out var here) ? here.Count(x => x != r && x.State.Stage == LifeAges.AChild) : 0;
                        bool own = here != null && here.Any(x => x.State.Person.Id == s.Mother || x.State.Person.Id == s.Father);
                        options.Add(new Choice
                        {
                            Place = place, Doing = "play", Why = LifeWhy.Habit, Until = habit.Until,
                            Score = .45 + .25 * Math.Min(3, others) + (own ? .3 : 0) + (place.Kind == "square" ? .15 : 0) + .2 * p.Trait("curious") - Far(s.To, place) - .5 * Far(home.At, place),
                        });
                    }
            }
            if (s.Hunger > .7 && habit.Doing != "sleep" && (!Trading || Meals(home.Id) >= .25))
                options.Add(new Choice { Place = home, Doing = "eat", Why = LifeWhy.Hungry, Until = t + 30 * Minute, Score = (s.Hunger - .4) * 2.5 });
            if (s.Tired > 1.1 && habit.Doing != "sleep")
                options.Add(new Choice { Place = home, Doing = "sleep", Why = LifeWhy.Tired, Until = t + 90 * Minute, Score = (s.Tired - 1) * 4 });
            if (s.Cold > .5 && habit.Doing != "sleep")
                options.Add(new Choice { Place = home, Doing = "rest", Why = LifeWhy.Cold, Until = t + 90 * Minute, Score = (s.Cold - .3) * 2.5 });
            AwayFromFire(r, options, t);
            var best = options[0];
            double top = double.NegativeInfinity;
            for (int i = 0; i < options.Count; ++i)
            {
                double score = options[i].Score + (Noise(r, 100 + i) - .5) * .3;
                if (score > top)
                {
                    top = score;
                    best = options[i];
                }
            }
            if (best.Doing != "sleep" && best.Doing != "eat")
                best.Until = Math.Min(best.Until, t + (40 + 40 * Noise(r, 70)) * Minute);
            if (best.Spot == null && best.Place != null)
                best.Spot = r.Present && best.Place.Id == s.Place ? _town.Spot(s.Spot) : best.Place.Inside ? null : FreeSpot(r, best.Place, s.Spot);
            return best;
        }

        // Where the one of their parents who keeps or works at a place works ("" none).
        string ParentsWork(Resident r)
        {
            foreach (string id in new[] { r.State.Mother, r.State.Father })
                if (id.Length > 0 && _byId.TryGetValue(id, out var x) && !x.Gone && x.State.Person.Work.Length > 0)
                    return x.State.Person.Work;
            return "";
        }

        // ── the night's reckoning ──

        void LivesTurn(double t)
        {
            _livesQueued = false;
            if (!Aging)
                return;
            YearEnds(t);
            foreach (var r in _people.Where(x => !x.Gone).ToList())
                if (!r.Gone)
                    Night(r, t);
            Night(_player, t);
            foreach (var r in _people.Where(x => !x.Gone && !double.IsNaN(x.State.Due) && x.State.Due <= t).ToList())
                GivesBirth(r, t);
            Conceive(t);
            foreach (var r in _people.Where(x => !x.Gone).ToList())
            {
                int stage = _town.Ages.StageAt(AgeOf(r, t));
                if (stage != r.State.Stage)
                    Grows(r, stage, t);
                if (r.State.Stage == LifeAges.InArms)
                {
                    r.State.Held = CarerOf(r)?.State.Person.Id ?? "";
                    r.State.Person.At = _town.Place(HomeOf(r.State.Person))?.At ?? r.State.Person.At;
                    r.State.To = (double[])r.State.Person.At.Clone();
                }
            }
            Generations(t);
            ShamedGo(t);
            Brings(t);
            ShutsEnd(t);
            QueueLives(t);
        }
    }
}
