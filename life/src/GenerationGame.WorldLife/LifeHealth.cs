using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>An illness someone has: which, since when, when it shows, when it is over; how hard it has them (about 1); from whom.</summary>
    public sealed class LifeIll
    {
        public string Id = "", From = "";
        public double Since, Shows, Until, Hard = 1;
        /// <summary>It has shown (they and the house know of it); how much good was done them (0 to 1) by a healer or a remedy.</summary>
        public bool Shown;
        public double Healed;
        /// <summary>Who treated them ("" nobody).</summary>
        public string By = "";
    }

    /// <summary>A burial: of whom, where, from when to when, who goes.</summary>
    public sealed class LifeFuneral
    {
        public string Who = "", Place = "";
        public double From, Until;
        public List<string> Goes = new List<string>();
    }

    /// <summary>
    /// Strength, illness, death and what is left behind (Docs/LifeCycle_Plan_20261222.md 5): everyone has so much strength, at most what
    /// their age allows; hunger, cold, wearing themselves out and illness take of it, food, a bed and warmth give it back; at nothing
    /// they die. An illness comes of being chilled, wet, weak, of what has gone off, of a season, or from someone who has it, by how long
    /// and how close they were; a town shut in passes less of it on.
    /// </summary>
    public sealed partial class LifeWorld
    {
        readonly List<LifeFuneral> _funerals = new List<LifeFuneral>();
        /// <summary>Places shut to everyone, and till when.</summary>
        readonly SortedDictionary<string, double> _shutTill = new SortedDictionary<string, double>(StringComparer.Ordinal);
        /// <summary>How many have the same illness going, when a round of it was last told of (so a plague is one thing in the chronicle, not fifty).</summary>
        readonly SortedDictionary<string, double> _rounds = new SortedDictionary<string, double>(StringComparer.Ordinal);
        /// <summary>Of each illness, how many have had it and how many died of it.</summary>
        readonly SortedDictionary<string, int> _illHad = new SortedDictionary<string, int>(StringComparer.Ordinal), _illDied = new SortedDictionary<string, int>(StringComparer.Ordinal);
        int _ills;
        /// <summary>Hours without a meal after which it begins to tell on someone's strength.</summary>
        const double StarvesAfter = 30;
        [LifeNotSaved] Dictionary<string, LifeIllness> _illnesses;
        [LifeNotSaved] LifeRules _illnessesOf;

        /// <summary>An illness as this world has it (null: none of that name).</summary>
        public LifeIllness Illness(string id)
        {
            if (_illnesses == null || !ReferenceEquals(_illnessesOf, _town.Rules))
            {
                _illnesses = _town.KnownIllnesses().ToDictionary(x => x, x => _town.IllnessAs(x), StringComparer.Ordinal);
                _illnessesOf = _town.Rules;
            }
            return id != null && _illnesses.TryGetValue(id, out var x) ? x : null;
        }

        /// <summary>How many have had each illness here and how many died of it, since the world began.</summary>
        public IEnumerable<(string Id, string Name, int Had, int Died)> IllnessCounts() => _illHad.Select(x => (x.Key, Illness(x.Key)?.Name ?? x.Key, x.Value, _illDied.TryGetValue(x.Key, out int n) ? n : 0));

        public double HealthOf(string id) => id == PlayerId ? _player.State.Health : _byId.TryGetValue(id ?? "", out var r) ? r.State.Health : 0;

        /// <summary>What someone is known to be ill with ("" nothing, or not yet shown).</summary>
        public string IllWith(string id) => (id == PlayerId ? _player.State : StateOf(id))?.Ill is LifeIll ill && ill.Shown ? ill.Id : "";

        // The most strength their age allows: all of it till they are old, less every year after; each a few years sooner or later.
        double CapOf(Resident r, double t)
        {
            if (r == _player)
                return 1;
            double over = YearsOld(r, t);
            return over <= 0 ? 1 : Math.Max(0, 1 - _town.Rules[LifeRules.OldFail] * (.02 * over + .018 * Math.Max(0, over - 18)));
        }

        // How many years into old age, in a life of the usual length; each a few years sooner or later.
        double YearsOld(Resident r, double t) => (AgeOf(r, t) + 10 * (Hash(r.Index, 0, 0, 306) - .5) - _town.Ages.Old) / Math.Max(1, _town.Ages.Old / 55);

        // Whether tonight is the last of an old one's nights, with nothing in particular the matter: one in a hundred in the first year of
        // old age, one in twenty at fifteen years into it, one in six at twenty-five.
        bool OldEnds(Resident r, double t)
        {
            double over = YearsOld(r, t);
            if (over <= 0)
                return false;
            double year = .01 * Math.Exp(.112 * over) * _town.Rules[LifeRules.OldFail];
            return Hash(r.Index, DayOf(t), 0, 313) < 1 - Math.Exp(-year / Math.Max(1, YearDays));
        }

        // ── one person's night ──

        void Night(Resident r, double t)
        {
            var s = r.State;
            string id = s.Person.Id;
            double cap = CapOf(r, t);
            // In arms: they fare as whoever has them does.
            var carer = s.Held.Length > 0 && _byId.TryGetValue(s.Held, out var c) && !c.Gone ? c : null;
            double starved = s.Stage == LifeAges.InArms ? carer == null ? 24 : carer.State.Starved * .5 : s.Starved, chilled = s.Stage == LifeAges.InArms ? carer?.State.Chilled ?? 0 : s.Chilled;
            var ill = s.Ill;
            string took = "";
            double most = 0;
            void Takes(double n, string what)
            {
                if (n <= 0)
                    return;
                s.Health -= n;
                if (n > most)
                {
                    most = n;
                    took = what;
                }
            }
            if (ill != null && ill.Until <= t)
            {
                Recovers(r, ill, t);
                ill = null;
            }
            if (ill != null && !ill.Shown && ill.Shows <= t)
                Shows(r, ill, t);
            s.Health = Math.Min(cap, s.Health + (ill != null && ill.Shown ? .008 : .04) * Math.Max(0, 1 - starved / 8) * Math.Max(0, 1 - chilled / 8));
            Takes(starved / 24 * .08, Tongue.S("饿坏了身子"));
            Takes(chilled / 24 * .08, Tongue.S("冻坏了身子"));
            Takes(s.Spent / 24 * .04, Tongue.S("累坏了身子"));
            if (ill != null && ill.Shown && Illness(ill.Id) is LifeIllness of)
            {
                Medicine(r, ill, of, t);
                bool nursed = CarerFor(r) != null;
                double small = s.Stage == LifeAges.InArms ? 1.3 : s.Stage == LifeAges.AChild ? 1.1 : 1;
                Takes(of.Harm * _town.Rules[LifeRules.IllnessHarm] * ill.Hard * (1.25 - .5 * Math.Max(0, s.Health)) * small * (nursed ? .7 : 1) * (1 - .55 * ill.Healed), Tongue.F($"得了{of.Name}，没熬过去"));
                if (nursed && !of.Lays)
                    s.Health += .004;
            }
            bool foul = s.AteFoul;
            double wet = s.Wetted;
            s.Starved = s.Chilled = s.Wetted = s.Spent = 0;
            s.AteFoul = false;
            if (r == _player)
            {
                // The player falls ill, and is laid low, but does not die of it (the plan's 9).
                s.Health = Math.Max(.08, s.Health);
                if (_player.Present && ill == null)
                    ComesBy(r, t, chilled, wet, foul);
                return;
            }
            bool ends = s.Health > 0 && OldEnds(r, t);
            if (cap <= 0 || s.Health <= 0 || ends)
            {
                if (!ends && ill != null && ill.Shown && Illness(ill.Id) is LifeIllness had && took == Tongue.F($"得了{had.Name}，没熬过去"))
                    _illDied[ill.Id] = (_illDied.TryGetValue(ill.Id, out int n) ? n : 0) + 1;
                int age = (int)Math.Floor(AgeOf(r, t));
                Die(r, cap <= 0 || ends || took.Length == 0 ? Tongue.F($"老了，{age} 岁，夜里睡着走的") : took, t);
                return;
            }
            if (ill == null)
                ComesBy(r, t, chilled, wet, foul);
        }

        // How readily someone takes an illness: more with little strength, the very young and the old.
        double Prone(Resident r) => (.6 + 1.3 * (1 - Math.Max(0, Math.Min(1, r.State.Health)))) * (r.State.Stage == LifeAges.InArms ? 1.5 : r.State.Stage == LifeAges.AChild ? 1.2 : 1);

        bool SafeFrom(Resident r, string illness, double t) => r.State.Safe.TryGetValue(illness, out double till) && till > t;

        // An illness come by of oneself: chilled, wet, weak, of bad food, of the season; and, in arms, from whoever in the house has one.
        void ComesBy(Resident r, double t, double chilled, double wet, bool foul)
        {
            double law = _town.Rules[LifeRules.Catching];
            if (law <= 0)
                return;
            int season = SeasonOf(DayOf(t));
            var s = r.State;
            // Weak: beside what their age allows (old is not the same as worn down by want).
            double weak = Math.Max(0, 1 - s.Health / Math.Max(.05, CapOf(r, t)));
            int i = 0;
            Illness("");
            foreach (var of in _illnesses.Values)
            {
                ++i;
                if (SafeFrom(r, of.Id, t))
                    continue;
                double chance = (of.Cold * Math.Min(1, chilled / 10) + of.Wet * Math.Min(1, wet / 10) + of.Weak * weak * weak + (foul ? of.Foul : 0) + (season >= 0 ? of.Seasons[season] : of.Seasons.Average())) * Prone(r) * law;
                string from = "";
                if (s.Stage == LifeAges.InArms && of.Spread > 0 && Household(r).FirstOrDefault(x => x != r && x.State.Ill?.Id == of.Id) is Resident sick)
                {
                    chance += 1 - Math.Exp(-of.Spread * law * Prone(r) * 10);
                    from = sick.State.Person.Id;
                }
                if (chance > 0 && Hash(r.Index, DayOf(t), i, 310) < chance)
                {
                    FallIll(r, of.Id, t, from);
                    return;
                }
            }
        }

        /// <summary>Someone has an illness from now; it shows when it has been carried its while. Nothing for one they are safe from, or ill already.</summary>
        bool FallIll(Resident r, string illness, double t, string from = "", bool shown = false)
        {
            var of = Illness(illness);
            if (!Aging || of == null || r.Gone || r.State.Ill != null)
                return false;
            double n = _illHad.TryGetValue(illness, out int had) ? had : 0;
            double days = of.From + (of.To - of.From) * Hash(r.Index, (long)n, 1, 311) * (1.3 - .3 * r.State.Health);
            double hidden = shown ? 0 : of.Hidden * (.5 + Hash(r.Index, (long)n, 2, 311));
            _illHad[illness] = had + 1;
            r.State.Ill = new LifeIll { Id = illness, From = from, Since = t, Shows = t + hidden * Day, Until = t + (hidden + days) * Day, Hard = .5 + Hash(r.Index, (long)n, 3, 311) };
            ++_ills;
            if (hidden <= 0)
                Shows(r, r.State.Ill, t);
            return true;
        }

        void Shows(Resident r, LifeIll ill, double t)
        {
            ill.Shown = true;
            var of = Illness(ill.Id);
            if (of == null)
                return;
            var s = r.State;
            string id = s.Person.Id;
            s.Mood = Math.Max(-1, s.Mood - .2);
            if (of.Lays)
            {
                _sickUntil[id] = Math.Max(_sickUntil.TryGetValue(id, out double until) ? until : 0, ill.Until);
                if (r != _player && r.Present && !s.Walking && r.Next > t + Minute)
                    Queue(r, t + Minute);
            }
            Comes("ill", () => new JObject { ["who"] = id, ["illness"] = ill.Id });
            // A grave one is talked of; the first of a round of it goes in the chronicle.
            bool grave = of.Harm * (ill.Until - ill.Shows) / Day > .3;
            if (r == _player || s.Stage == LifeAges.InArms)
                return;
            if (grave)
            {
                Spread("sick", id, Tongue.F($"{Name(id)}得了{of.Name}{(of.Lays ? Tongue.S("，躺下了。") : Tongue.S("，身子一天不如一天。"))}"), s.Person.Home, t, .6);
                foreach (var x in Household(r).Where(x => x != r).ToList())
                    React(x.State.Person.Id, Tongue.F($"{Name(id)}得了{of.Name}。"), id, s.Person.Home, t);
            }
            if (of.Spread > .01 && grave)
            {
                if (!_rounds.TryGetValue(ill.Id, out double last) || t - last > 20 * Day)
                    Chronicled("ill", id, "", Tongue.F($"镇上闹起了{of.Name}，{Name(id)}头一个病倒。"), t);
                _rounds[ill.Id] = t;
            }
        }

        void Recovers(Resident r, LifeIll ill, double t)
        {
            r.State.Ill = null;
            _ills = Math.Max(0, _ills - 1);
            var of = Illness(ill.Id);
            if (of != null && of.Safe != 0)
                r.State.Safe[ill.Id] = of.Safe < 0 ? double.MaxValue : t + of.Safe * Day;
            if (ill.By.Length > 0)
                Nudge(r, ill.By, .1, Tongue.S("看好过我的病"));
        }

        // Two have been together so long: what the one carries the other may take, the closer the quarters the sooner.
        void PassesOn(Resident a, Resident b, string placeId, double together, double t)
        {
            if (_ills == 0)
                return;
            if (a.State.Ill == null == (b.State.Ill == null))
                return;
            var (sick, well) = a.State.Ill != null ? (a, b) : (b, a);
            var of = Illness(sick.State.Ill.Id);
            if (of == null || of.Spread <= 0 || SafeFrom(well, of.Id, t))
                return;
            var place = _town.Place(placeId);
            double near = place == null ? .15 : place.Kind == "home" ? 1 : place.Inside ? .6 : .15;
            double chance = 1 - Math.Exp(-of.Spread * _town.Rules[LifeRules.Catching] * near * Prone(well) * together / Hour);
            if (Hash(well.Index, (long)(t / Minute), sick.Index, 312) < chance)
                FallIll(well, of.Id, t, sick.State.Person.Id);
        }

        // ── those who look after them ──

        /// <summary>Who in the house can look after someone ill (up and about themselves, half-grown at least): their spouse, their mother, whoever earns least by going out; null: nobody.</summary>
        Resident CarerFor(Resident r)
        {
            Resident best = null;
            double least = double.PositiveInfinity;
            string home = r.State.Person.Home;
            if (home.Length == 0)
                return null;
            foreach (var x in _people)
            {
                if (x == r || x.Gone || x.State.Person.Home != home || x.State.Stage >= 0 && x.State.Stage < LifeAges.HalfGrown || Sick(x, Now))
                    continue;
                double cost = (x.State.Person.Work.Length == 0 ? 0 : 1) + (x.State.Person.Id == r.State.Spouse || x.State.Person.Id == r.State.Mother ? -.5 : 0) + x.Index * 1e-4;
                if (cost < least)
                {
                    least = cost;
                    best = x;
                }
            }
            return best;
        }

        /// <summary>Whether someone is laid up badly enough that somebody stays at home for them.</summary>
        bool NeedsCare(Resident r, double t) => r.State.Ill is LifeIll ill && ill.Shown && Sick(r, t) && Illness(ill.Id) is LifeIllness of && (of.Harm >= .05 || r.State.Health < .5 || r.State.Stage == LifeAges.InArms || r.State.Stage == LifeAges.AChild);

        // Someone ill at home who is theirs to look after: not to work that day but at home (or: a healer called to someone's bed).
        bool NurseChoice(Resident r, double t, Choice habit, out Choice choice)
        {
            choice = default;
            if (_ills == 0)
                return false;
            double hour = HourOf(t);
            var p = r.State.Person;
            if (hour >= 7 && hour < 20 && HealSkill(r) >= .3 && habit.Doing != "sleep" && Patient(r, t) is Resident patient && _town.Place(HomeOf(patient.State.Person)) is LifePlace bed)
            {
                choice = new Choice { Place = bed, Doing = "heal", Why = LifeWhy.Nurse, Until = t + 35 * Minute };
                return true;
            }
            if (habit.Doing != "work" || p.Home.Length == 0 || habit.Place?.Id == p.Home)
                return false;
            foreach (var x in _people)
                if (!x.Gone && x != r && x.State.Ill != null && x.State.Person.Home == p.Home && NeedsCare(x, t) && CarerFor(x) == r)
                {
                    choice = new Choice { Place = _town.Place(HomeOf(p)), Doing = "nurse", Why = LifeWhy.Nurse, Until = Math.Min(habit.Until, t + 2 * Hour) };
                    return choice.Place != null;
                }
            return false;
        }

        public const string HealCraft = "heal";

        /// <summary>How well someone treats the ill: whoever the code says does, or who has learnt it.</summary>
        double HealSkill(Resident r) => r.State.Knows.TryGetValue(HealCraft, out var know) ? know.Skill : _town.Healers.Count > 0 && _town.Healers.Any(h => h.Who == r.State.Person.Id) ? 1 : 0;

        LifeHealer HealerOf(Resident r) => _town.Healers.FirstOrDefault(h => h.Who == r.State.Person.Id) ?? _town.Healers.FirstOrDefault() ?? new LifeHealer();

        // Whom a healer goes to see next: laid up, not treated yet, whose house can pay.
        Resident Patient(Resident healer, double t)
        {
            var by = HealerOf(healer);
            foreach (var x in _people)
                if (!x.Gone && x != healer && x.State.Ill is LifeIll ill && ill.Shown && ill.By.Length == 0 && ill.Until > t + 12 * Hour && NeedsCare(x, t) && (by.Ills.Count == 0 || by.Ills.Contains(ill.Id))
                    && (x.State.Person.Home == healer.State.Person.Home || Household(x).Sum(h => h.State.Money) >= by.Price)
                    && !_people.Any(h => h != healer && !h.Gone && h.State.Doing == "heal" && h.State.Place == x.State.Person.Home))
                    return x;
            return null;
        }

        // Done at the bedside: whoever is ill in the house, treated and paid for.
        void Treats(Resident r, double t)
        {
            var by = HealerOf(r);
            double skill = HealSkill(r);
            foreach (var x in _people.Where(x => !x.Gone && x != r && x.State.Ill != null && x.State.Ill.Shown && x.State.Ill.By.Length == 0 && HomeOf(x.State.Person) == r.State.Place).ToList())
            {
                var payer = Household(x).OrderByDescending(h => h.State.Money).First();
                if (x.State.Person.Home != r.State.Person.Home)
                {
                    if (payer.State.Money < by.Price)
                        continue;
                    payer.State.Money -= by.Price;
                    r.State.Money += by.Price;
                }
                var ill = x.State.Ill;
                ill.By = r.State.Person.Id;
                ill.Healed = Math.Max(ill.Healed, by.Helps * skill);
                ill.Until -= Math.Max(0, ill.Until - t) * .4 * by.Helps * skill;
                if (Illness(ill.Id)?.Lays == true)
                    _sickUntil[x.State.Person.Id] = ill.Until;
                Learn(r, HealCraft, 4, t);
                LifeNote(t, Tongue.F($"{Name(r.State.Person.Id)}去给{Name(x.State.Person.Id)}看病（{(Illness(ill.Id)?.Name ?? ill.Id)}），收了 {by.Price.ToString("0.#")} 文"));
            }
        }

        // What helps against it, if there is some in the house: a remedy of its own, or anything that heals.
        void Medicine(Resident r, LifeIll ill, LifeIllness of, double t)
        {
            // (LifeUseful's Treat, for one laid up, has brought the day they are up again nearer.)
            if (of.Lays && _sickUntil.TryGetValue(r.State.Person.Id, out double until) && until < ill.Until)
            {
                ill.Until = Math.Max(t, until);
                ill.Healed = Math.Max(ill.Healed, .4);
            }
            if (of.Cure.Length == 0 || ill.Healed >= .7)
                return;
            var from = Household(r).FirstOrDefault(x => Have(x.State.Stock, of.Cure) >= 1);
            if (from == null)
                return;
            Add(from.State.Stock, of.Cure, -1);
            ill.Healed = .7;
        }

        // ── shut doors ──

        /// <summary>Places shut to everyone till a time: of a kind, one by its id, or "all" those where people gather.</summary>
        IEnumerable<LifePlace> Shuttable(string which) => _town.Places.Where(x => !x.Gone && x.Kind != "home" && !string.IsNullOrEmpty(which)
            && (x.Id == which || x.Kind == which || which == "all" && (x.Kind == "tavern" || x.Kind == "church" || x.Kind == "square")));

        void ShutPlaces(string which, double until)
        {
            foreach (var place in Shuttable(which))
            {
                place.Shut = true;
                _shutTill[place.Id] = Math.Max(until, _shutTill.TryGetValue(place.Id, out double was) ? was : 0);
                if (_present.TryGetValue(place.Id, out var here))
                    foreach (var r in here.ToList())
                        Queue(r, Now + Minute);
            }
        }

        void ShutsEnd(double t)
        {
            if (_shutTill.Count == 0)
                return;
            foreach (string id in _shutTill.Where(x => x.Value <= t).Select(x => x.Key).ToList())
            {
                _shutTill.Remove(id);
                if (_town.Place(id) is LifePlace place)
                    place.Shut = _vacant.ContainsKey(id);
            }
        }

        // ── burying the dead ──

        void Buries(Resident dead, List<Resident> goes, double t)
        {
            var s = dead.State;
            var place = _town.Places.FirstOrDefault(x => !x.Gone && !x.Shut && x.Kind == "funeral") ?? _town.Places.FirstOrDefault(x => !x.Gone && !x.Shut && x.Kind == "church") ?? _town.Place(s.Person.Home);
            if (place == null || goes.Count == 0)
                return;
            double day = Math.Floor(t / Day) * Day + (HourOf(t) < 5 ? 0 : Day);
            var funeral = new LifeFuneral { Who = s.Person.Id, Place = place.Id, From = day + 10 * Hour, Until = day + 11.25 * Hour, Goes = goes.Select(x => x.State.Person.Id).ToList() };
            _funerals.Add(funeral);
            LifeNote(funeral.From, Tongue.F($"{goes.Count} 个人在{PlaceName(place.Id)}送{Name(s.Person.Id)}走"));
        }

        // Going to bury someone they were close to (or on the way to it soon: nothing else is begun that would run over it).
        LifeFuneral FuneralOf(Resident r, double t)
        {
            if (_funerals.Count == 0)
                return null;
            _funerals.RemoveAll(x => x.Until < t - Hour);
            return _funerals.FirstOrDefault(x => t < x.Until - 10 * Minute && x.From - t < Day && x.Goes.Contains(r.State.Person.Id));
        }

        // ── what is left behind ──

        // Everything a dead person had goes on: money and goods (what they owed is paid of it first), things, animals, the shop, what was owed them.
        void LeavesBehind(Resident r, double t)
        {
            var s = r.State;
            string id = s.Person.Id;
            var family = _people.Where(x => !x.Gone && x != r).ToList();
            var spouse = s.Spouse.Length > 0 ? family.FirstOrDefault(x => x.State.Person.Id == s.Spouse) : null;
            var children = family.Where(x => x.State.Mother == id || x.State.Father == id).OrderBy(x => x.State.Born).ToList();
            var grown = children.Where(x => x.State.Stage >= LifeAges.HalfGrown).ToList();
            var parents = family.Where(x => x.State.Person.Id == s.Mother || x.State.Person.Id == s.Father).ToList();
            var house = family.Where(x => s.Person.Home.Length > 0 && x.State.Person.Home == s.Person.Home && AdultNow(x)).ToList();
            var heirs = spouse != null ? new List<Resident> { spouse } : grown.Count > 0 ? grown : house.Count > 0 ? house.Take(1).ToList() : parents.Count > 0 ? parents.Take(1).ToList()
                : family.Where(x => Blood(id, x.State.Person.Id) && AdultNow(x)).Take(1).ToList();
            // Debts of theirs, out of what there is; what is not covered is gone, and the one it was owed to is sore about it.
            foreach (var debt in _debts.Where(d => d.Debtor == id && d.Amount > 0).ToList())
            {
                double pay = Math.Min(s.Money, debt.Amount);
                s.Money -= pay;
                if (_byId.TryGetValue(debt.Creditor, out var to))
                {
                    to.State.Money += pay;
                    if (debt.Amount - pay > 1)
                        to.State.Mood = Math.Max(-1, to.State.Mood - Math.Min(.3, (debt.Amount - pay) / 60));
                }
                debt.Amount = 0;
            }
            _debts.RemoveAll(d => d.Debtor == id);
            foreach (var debt in _debts.Where(d => d.Creditor == id).ToList())
            {
                if (heirs.Count == 0 || debt.Debtor == heirs[0].State.Person.Id)
                    _debts.Remove(debt);
                else
                {
                    debt.Creditor = heirs[0].State.Person.Id;
                    debt.Why = debt.Why.Length > 0 ? Tongue.F($"{debt.Why}（原是欠{Name(id)}的）") : Tongue.F($"原是欠{Name(id)}的");
                }
            }
            ShopsPass(r, spouse, grown, t);
            if (heirs.Count > 0)
            {
                foreach (var h in heirs)
                {
                    h.State.Money += s.Money / heirs.Count;
                    foreach (var kv in s.Stock)
                        Add(h.State.Stock, kv.Key, kv.Value / heirs.Count);
                }
                foreach (var thing in _town.Things.Where(x => x.Owner == id || x.Users.Contains(id)).ToList())
                    _thingsPassed[thing.Id] = thing.Owner == id ? heirs[0].State.Person.Id : thing.Owner;
                if (_town.Things.Any(x => x.Owner == id || x.Users.Contains(id)))
                    LayPassed();
                foreach (var c in _creatures.Where(x => !x.Gone && x.Animal.Owner == id))
                    c.Animal.Owner = heirs[0].State.Person.Id;
            }
            s.Money = 0;
            s.Stock.Clear();
            // Whoever worked for them, or learnt from them, and was not taken on with the shop.
            foreach (var x in family.Where(x => x.State.Employer == id || x.State.Master == id).ToList())
                if (x.State.WasWork != null || x.State.Employer == id)
                    EndWork(x);
                else
                    x.State.Master = "";
            if (spouse != null)
            {
                spouse.State.Spouse = "";
                spouse.State.Lost = id;
            }
            // Children with nobody grown left in the house: to their own people, else to whoever they are closest to.
            if (house.Count == 0)
                foreach (var small in family.Where(x => s.Person.Home.Length > 0 && x.State.Person.Home == s.Person.Home && x.State.Stage >= 0 && x.State.Stage < LifeAges.Grown).ToList())
                {
                    var with = family.Where(x => AdultNow(x) && x.State.Person.Home.Length > 0 && x.State.Person.Home != s.Person.Home)
                        .OrderByDescending(x => (Blood(small.State.Person.Id, x.State.Person.Id) ? 3 : 0) + small.State.Close(x.State.Person.Id) + x.State.Close(id) + .5 * x.State.Person.Trait("warm") - .1 * Household(x).Count())
                        .ThenBy(x => x.Index).FirstOrDefault();
                    if (with == null)
                        continue;
                    small.State.Person.Home = with.State.Person.Home;
                    Nudge(small, with.State.Person.Id, .3, Tongue.S("收养了我"));
                    Nudge(with, small.State.Person.Id, .3, Tongue.S("我收养的孩子"));
                    Chronicled("moved", small.State.Person.Id, with.State.Person.Id, Tongue.F($"{Name(small.State.Person.Id)}没了爹娘，{Name(with.State.Person.Id)}把孩子接到了自己家。"), t);
                }
        }

        /// <summary>Things (by id) that passed to someone other than the code says: over the town's list, which is the code's.</summary>
        readonly SortedDictionary<string, string> _thingsPassed = new SortedDictionary<string, string>(StringComparer.Ordinal);

        void LayPassed()
        {
            if (_thingsPassed.Count == 0)
                return;
            bool Lives(string who) => _byId.TryGetValue(who, out var x) && !x.Gone || who == PlayerId;
            _town.Things = _town.Things.Select(x =>
            {
                if (!_thingsPassed.TryGetValue(x.Id, out string owner) || x.Of.Length > 0)
                {
                    if (x.Of.Length > 0 && owner != null)
                        x.Owner = owner;
                    return x;
                }
                var copy = x.Copy();
                copy.Owner = owner;
                copy.Users = x.Users.Where(Lives).ToList();
                return copy;
            }).ToList();
            if (_vehicles.Count > 0)
                SowVehicles();
        }

        // ── the town's notes of lives, a day's at a time ──

        /// <summary>The day's lines on lives (who fell ill and was seen to, born, buried ...), by day.</summary>
        readonly Dictionary<int, List<string>> _lifeNotes = new Dictionary<int, List<string>>();

        void LifeNote(double t, string text)
        {
            int day = DayOf(t);
            if (!_lifeNotes.TryGetValue(day, out var list))
            {
                _lifeNotes[day] = list = new List<string>();
                foreach (int old in _lifeNotes.Keys.Where(d => d < day - 60).ToList())
                    _lifeNotes.Remove(old);
            }
            list.Add(LifeLog.Clock(t) + " " + text);
        }

        /// <summary>A day's lives in lines: what of it went in the chronicle, and the smaller things.</summary>
        public IEnumerable<string> LivesOn(int day) =>
            _chronicle.Where(x => DayOf(x.Time) == day).Select(x => LifeLog.Clock(x.Time) + " " + x.Text).Concat(_lifeNotes.TryGetValue(day, out var list) ? list : Enumerable.Empty<string>()).OrderBy(x => x.Substring(0, 5), StringComparer.Ordinal);
    }
}
