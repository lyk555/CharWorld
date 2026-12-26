using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;
using GenerationGame.WorldCells;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>An animal in the world: which it is, where it is and what it does (Body, as a person's), and what it needs.</summary>
    public sealed class LifeCreature
    {
        public LifeAnimal Animal;
        /// <summary>Where it is, on its way or staying, and what it is doing: as a person's, so whatever reads those reads it (Body.Person has its id, name, code, home).</summary>
        public LifeState Body;
        public int Index;
        public long Forks;
        public double Next = double.PositiveInfinity, Since;
        public bool Gone;
        /// <summary>Needs, 0 none: thirst (1: a day without), fright (falls in an hour or so); how well it has been kept (1 well, 0 dead of hunger); how hurt (1: dead).</summary>
        public double Thirst, Fright, Flesh = 1, Hurt;
        /// <summary>Portions put before it, not yet eaten; when it was last tended, and by whom.</summary>
        public double Trough, Tended = double.NegativeInfinity;
        /// <summary>What it has to give by now (eggs under it, milk in it, wool on it), by goods; how far on it is with young (1: born).</summary>
        public readonly SortedDictionary<string, double> Yield = new SortedDictionary<string, double>(StringComparer.Ordinal);
        public double Womb;
        /// <summary>When it was born here (NaN: it was there from the start).</summary>
        public double Born = double.NaN;
        /// <summary>What it is after or with (a person's, an animal's id), and what it does it to (goods, a herd).</summary>
        public string Target = "", What = "";
        /// <summary>Whom or what it is afraid of now ("" nothing), and till when.</summary>
        public string Afraid = "";
        public double AfraidUntil, Called = double.NegativeInfinity, Nuzzled = double.NegativeInfinity;
        /// <summary>What it has in its mouth (goods; whose), and what it has brought home by goods.</summary>
        public string Mouth = "", MouthOf = "";
        public readonly SortedDictionary<string, double> Hoard = new SortedDictionary<string, double>(StringComparer.Ordinal);
        /// <summary>What its own code keeps (me.keep), as JSON.</summary>
        public string Keep = "{}";
        /// <summary>Gone off looking for food, or run away: no longer where it lives, till someone finds it.</summary>
        public bool Lost;
        public double LostSince;
        /// <summary>On the run (faster than its walk) on this way.</summary>
        public bool Running;
        /// <summary>Kept in: goes nowhere of itself (tied up, shut in).</summary>
        public bool Shut;
        /// <summary>When it is due to do what it goes to do, once there.</summary>
        public bool Arriving;
        /// <summary>How many times in a row it wanted to go where it could not walk.</summary>
        public int Stuck;
        /// <summary>Someone rides it or drives it now (their id): it does as they do.</summary>
        public string Rider = "";
        /// <summary>Whom of the animals, people it has bitten and been driven off by lately (their ids), till when it leaves them be.</summary>
        public readonly SortedDictionary<string, double> Beaten = new SortedDictionary<string, double>(StringComparer.Ordinal);

        public string Id => Animal.Id;
        public bool Asleep => Body.Doing == "sleep" && !Body.Walking;
    }

    public sealed partial class LifeTown
    {
        /// <summary>What the town's code says of its species (life.species), by id; its animals, one by one, and the herds they came from.</summary>
        public SortedDictionary<string, JObject> SpeciesSaid = new SortedDictionary<string, JObject>(StringComparer.Ordinal);
        public List<LifeAnimal> Animals = new List<LifeAnimal>();
        public List<LifeHerdCode> Herds = new List<LifeHerdCode>();

        /// <summary>A species as this town has it, with what its rules say of it; null when nobody has heard of it.</summary>
        public LifeSpecies SpeciesAs(string id)
        {
            if (string.IsNullOrEmpty(id))
                return null;
            SpeciesSaid.TryGetValue(id, out var code);
            var rules = Rules.Species.TryGetValue(id, out var said) ? said : null;
            return LifeSpecies.Made(id, new[] { code, rules }, other => other == id ? null : SpeciesAs(other));
        }
    }

    /// <summary>
    /// Animals that live in the town (Docs/CreaturesAndVehicles_Plan_20261221.md 5): each has its next moment on the world's own queue, as
    /// the people have; at each it chooses, by what it is like (LifeSpecies) and what its species' own code adds (LifeDecide), what to do
    /// next: graze, eat what is before it, sleep, go about with its owner, keep out of the rain, run from what it fears, hunt. No model is
    /// asked. Their owners feed them and take what they give as part of their day. A town without animals is as it was, to the letter.
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>The first index on the queue that is an animal's.</summary>
        const int CreaturesFrom = 1000000;
        /// <summary>Metres within which what an animal does is done to whoever (a bite, a nudge).</summary>
        const double BiteReach = 6;

        readonly List<LifeCreature> _creatures = new List<LifeCreature>();
        [LifeNotSaved] Dictionary<string, LifeCreature> _creatureById;
        [LifeNotSaved] Dictionary<string, LifeSpecies> _species;
        /// <summary>Species whose own code was stopped, and why (by the code it was); how many numbers their code has drawn.</summary>
        readonly SortedDictionary<string, string> _decidesStopped = new SortedDictionary<string, string>(StringComparer.Ordinal);
        [LifeNotSaved] readonly Dictionary<string, (string Code, LifeDecide Run)> _decides = new Dictionary<string, (string, LifeDecide)>(StringComparer.Ordinal);
        long _creatureDraws;
        int _creaturesBorn;
        /// <summary>Who is on their way to tend the animals of a place, till when (so a household does not all go).</summary>
        readonly SortedDictionary<string, double> _tending = new SortedDictionary<string, double>(StringComparer.Ordinal);

        /// <summary>The animals here (the dead and the gone are not).</summary>
        public IEnumerable<LifeCreature> Creatures => _creatures.Where(c => !c.Gone);

        public bool HasCreatures => _creatures.Count > 0;

        public LifeCreature Creature(string id)
        {
            if (_creatures.Count == 0 || id == null)
                return null;
            if (_creatureById == null || _creatureById.Count != _creatures.Count)
            {
                _creatureById = new Dictionary<string, LifeCreature>(StringComparer.Ordinal);
                foreach (var c in _creatures)
                    _creatureById[c.Id] = c;
            }
            return _creatureById.TryGetValue(id, out var found) && !found.Gone ? found : null;
        }

        /// <summary>A species as this world has it now (null: none of that id).</summary>
        public LifeSpecies Species(string id)
        {
            if (_species == null)
                _species = new Dictionary<string, LifeSpecies>(StringComparer.Ordinal);
            if (!_species.TryGetValue(id ?? "", out var s))
            {
                try
                {
                    s = _town.SpeciesAs(id);
                }
                catch (FormatException)
                {
                    // (Kept by hand and does not read: as the program knows it.)
                    s = LifeSpecies.CommonOf(id);
                }
                _species[id ?? ""] = s;
            }
            return s;
        }

        static readonly LifeSpecies PlainBeast = LifeSpecies.CommonOf("dog");

        LifeSpecies Of(LifeCreature c) => Species(c.Animal.Species) ?? PlainBeast;

        /// <summary>What an animal is called: its name, else what it is.</summary>
        public string CreatureName(LifeCreature c) => c.Animal.Name.Length > 0 ? c.Animal.Name
            : c.Animal.Owner.Length > 0 && StateOf(c.Animal.Owner) != null ? Tongue.F($"{Name(c.Animal.Owner)}的{Of(c).Name}") : Of(c).Tame ? Of(c).Name : Tongue.F($"一只{Of(c).Name}");

        // The species change (the god's word, the town's code): looked up afresh; a code stopped is given its chance again when it is another.
        void SpeciesChanged()
        {
            _species = null;
            _vehicleKinds = null;
            EcoKindsChanged();
            foreach (var d in _decides.Values)
                d.Run?.Dispose();
            _decides.Clear();
        }

        // ── coming and going ──

        void SowCreatures(double t)
        {
            foreach (var a in _town.Animals)
                AddCreature(a, t);
        }

        LifeCreature AddCreature(LifeAnimal a, double t, double[] at = null)
        {
            var animal = a.Copy();
            var c = new LifeCreature { Animal = animal, Index = _creatures.Count, Since = t };
            c.Body = new LifeState
            {
                Person = new LifePerson { Id = animal.Id, Name = animal.Name, Code = animal.Code, Variant = animal.Variant, Home = animal.Home, HasAt = animal.At != null, At = animal.At ?? new double[3] },
            };
            _creatures.Add(c);
            _creatureById = null;
            var kind = Of(c);
            c.Body.Hunger = .1 + .3 * Draw(c, 1);
            c.Trough = animal.Owner.Length > 0 ? kind.ADay * .5 : 0;
            c.Womb = Draw(c, 2) * .5;
            foreach (var g in kind.Gives.Where(g => g.Value.Every > 0))
                c.Yield[g.Key] = g.Value.Much * Math.Min(1, 1 / g.Value.Every) * Draw(c, 3);
            var home = _town.Place(animal.Home);
            var s = c.Body;
            s.To = at ?? (home != null ? Around(c, home.At, .8 + Math.Min(6, .5 * kind.Height * Math.Sqrt(HerdOf(c)))) : (double[])(animal.At ?? new double[3]).Clone());
            s.Place = home?.Id ?? "";
            s.Face = 360 * Draw(c, 4);
            s.Doing = About(kind, HourOf(t)) ? "about" : "sleep";
            s.Why = LifeWhy.Habit;
            QueueCreature(c, t + (1 + 25 * Draw(c, 5)) * Minute);
            return c;
        }

        int HerdOf(LifeCreature c) => c.Animal.Herd.Length == 0 ? 1 : Math.Max(1, _town.Animals.Count(a => a.Herd == c.Animal.Herd));

        /// <summary>An animal comes to live here now (the god's, or born): where it is put, else at its home.</summary>
        public LifeCreature JoinAnimal(LifeAnimal animal, double[] at = null)
        {
            if (Creature(animal.Id) != null)
                throw new ArgumentException("already here: " + animal.Id);
            _creatures.RemoveAll(c => c.Gone && c.Id == animal.Id && c.Index == _creatures.Count - 1);
            return AddCreature(animal, Now, at);
        }

        /// <summary>An animal is no longer here (sent away, sold out of town).</summary>
        public void LeaveAnimal(string id)
        {
            var c = Creature(id);
            if (c == null)
                return;
            QueueCreature(c, double.PositiveInfinity);
            c.Gone = true;
        }

        /// <summary>An id for a new one of a species: its first letters and a number nobody has had.</summary>
        public string NewAnimalId(string species)
        {
            int n = 1;
            while (_creatures.Any(c => c.Id == species + "." + n) || _town.Animals.Any(a => a.Id == species + "." + n) || _byId.ContainsKey(species + "." + n))
                ++n;
            return species + "." + n;
        }

        void QueueCreature(LifeCreature c, double time)
        {
            if (!double.IsInfinity(c.Next))
                _queue.Remove((c.Next, CreaturesFrom + c.Index));
            c.Next = time;
            if (!double.IsInfinity(time))
                _queue.Add((time, CreaturesFrom + c.Index));
        }

        // Its own numbers: the same seed, animal and fork always give the same.
        double Draw(LifeCreature c, int salt) => Hash(500000 + c.Index, c.Forks, salt, 700);

        /// <summary>A line of the day's animals in the town log (and for whoever shows them): what happened to which, in words.</summary>
        void Beast(LifeCreature c, string kind, string text, double t) =>
            Emit(new LifeEvent { Kind = LifeEvent.Kinds.Beast, Time = t, Person = c?.Id ?? "", Other = kind, Place = c?.Body.Place ?? "", Doing = text });

        // ── when they are about ──

        /// <summary>Whether a species is up and about at this hour.</summary>
        static bool About(LifeSpecies kind, double hour) =>
            kind.Active == "day" ? hour >= 5.5 && hour < 20.5 : kind.Active == "night" ? hour >= 19 || hour < 6.5 : hour >= 5 && hour < 23;

        double[] Around(LifeCreature c, double[] at, double reach)
        {
            double angle = Draw(c, 60) * Math.PI * 2, r = reach * Math.Sqrt(.15 + .85 * Draw(c, 61));
            return new[] { at[0] + Math.Cos(angle) * r, at[1] + Math.Sin(angle) * r, at[2] };
        }

        static double Off(double[] a, double[] b) => Math.Sqrt(Far2(a, b));

        // Everyone an animal may meet: the people, and the player while they are out in the town.
        IEnumerable<Resident> Folk()
        {
            foreach (var r in _people)
                if (!r.Gone)
                    yield return r;
            if (PlayerOut)
                yield return _player;
        }

        Resident FolkOf(string id) => id == PlayerId ? (PlayerOut ? _player : null) : id != null && _byId.TryGetValue(id, out var r) && !r.Gone ? r : null;

        /// <summary>Whether the way in to someone is shut to an animal: they are inside, and the place is not one that stands open.</summary>
        bool ShutIn(LifeState s, double t)
        {
            if (!s.Inside || s.Walking)
                return false;
            var place = _town.Place(s.Place);
            return place == null || place.Kind == "home" || !place.OpenAt(HourOf(t));
        }

        // ── the forks ──

        void CreatureFork(LifeCreature c, double t)
        {
            var s = c.Body;
            var kind = Of(c);
            CreatureNeeds(c, kind, t);
            if (c.Gone)
                return;
            ++c.Forks;
            if (s.Walking && t >= s.Arrive - 1e-6)
            {
                s.Walking = false;
                c.Running = false;
                double stay = CreatureActs(c, kind, t);
                if (!c.Gone)
                    QueueCreature(c, Math.Max(t + .2 * Minute, stay));
                return;
            }
            if (c.Rider.Length > 0)
            {
                QueueCreature(c, t + 10 * Minute);
                return;
            }
            var options = CreatureOptions(c, kind, t);
            KeepsAway(c, kind, options, t);
            Decide(c, kind, options, t);
            var best = new Want { Doing = "rest", Score = double.NegativeInfinity, To = s.To, Place = s.Place, Minutes = 30 };
            for (int i = 0; i < options.Count; ++i)
            {
                double score = options[i].Score + (Hash(500000 + c.Index, c.Forks, 100 + i, 701) - .5) * .12;
                if (score > best.Score)
                {
                    best = options[i];
                    best.Score = score;
                }
            }
            Set(c, kind, best, t);
        }

        // One thing it might do next.
        struct Want
        {
            public string Doing, Place, Target, What, Why, Whose, Kind;
            public double[] To;
            public double Score, Minutes;
            public bool Run;
        }

        // Does it: goes there first when it is not there, else at once.
        void Set(LifeCreature c, LifeSpecies kind, Want w, double t)
        {
            var s = c.Body;
            double[] here = s.Where(t), to = w.To ?? here;
            c.Target = w.Target ?? "";
            c.What = w.What ?? "";
            s.Doing = w.Doing;
            s.Why = LifeWhy.Habit;
            c.Arriving = false;
            double off = Off(here, to);
            if (off < 1.5 || c.Shut && w.Doing != "flee")
            {
                if (s.Walking)
                    s.To = here;
                s.Walking = false;
                c.Running = false;
                if (!string.IsNullOrEmpty(w.Place) && off < 1.5)
                    s.Place = w.Place;
                double until = CreatureActs(c, kind, t, w.Minutes);
                if (!c.Gone)
                    QueueCreature(c, Math.Max(t + .2 * Minute, until));
                return;
            }
            bool run = w.Run || w.Doing == "flee" || w.Doing == "attack";
            double speed = (run ? kind.Run * .8 : kind.Walk) * (.92 + .16 * Hash(500000 + c.Index, 0, 6, 700));
            double[][] way = null;
            double metres;
            if (kind.Flies)
            {
                speed = run ? kind.Run : Math.Max(kind.Walk, kind.Run * .7);
                metres = off;
            }
            else
            {
                way = CreatureWay(c, kind, here, to);
                // Nowhere it can walk to (over a wall, off a quay): it stays where it is, at something quiet. (One that is itself off the
                // ground people walk, or running for its life, goes as it can.)
                if (way == null && _routes is ILifePaths && c.Stuck < 2 && w.Doing != "flee")
                {
                    ++c.Stuck;
                    s.Doing = w.Doing == "sleep" ? "sleep" : kind.Eats.Contains("grass") ? "graze" : "about";
                    s.Walking = false;
                    QueueCreature(c, t + (2 + 4 * Draw(c, 19)) * Minute);
                    return;
                }
                c.Stuck = 0;
                if (way != null && way.Length >= 2)
                    to = way[way.Length - 1];
                metres = way != null ? Lengths(way).Last() : _routes.Metres(here, to);
            }
            s.Way = way;
            s.Along = way == null ? null : Lengths(way);
            s.From = here;
            s.To = to;
            s.Leave = t;
            s.Arrive = t + metres / Math.Max(.05, speed) * Pace;
            s.Until = s.Arrive + Math.Max(1, w.Minutes) * Minute;
            s.Walking = true;
            s.Inside = false;
            s.Place = w.Place ?? "";
            c.Running = run;
            var last = way != null && way.Length >= 2 ? way[way.Length - 2] : here;
            s.Face = Math.Atan2(to[1] - last[1], to[0] - last[0]) * 180 / Math.PI;
            QueueCreature(c, s.Arrive);
        }

        // The way it walks (null: none, or no ways are known). A big one, a horse, a cow, by the streets it fits: not into the gap between two houses.
        double[][] CreatureWay(LifeCreature c, LifeSpecies kind, double[] here, double[] to) =>
            _routes is ILifePaths paths ? kind.Height >= 1.2 ? RoundedBy("ride", WayBy("ride", here, to)) ?? (c.Stuck >= 2 ? RoundParked(paths.Way(here, to), FootRound, paths) : null)
                : RoundParked(paths.Way(here, to), FootRound, paths) : null;

        // ── needs ──

        void CreatureNeeds(LifeCreature c, LifeSpecies kind, double t)
        {
            var s = c.Body;
            double hours = Math.Max(0, t - c.Since) / Hour;
            if (hours <= 0)
                return;
            int day = DayOf(t - 4 * Hour);
            bool newDay = day != DayOf(c.Since - 4 * Hour);
            c.Since = t;
            bool asleep = c.Asleep;
            double days = hours / 24;
            if (kind.ADay > 0 && kind.Eats.Count > 0)
            {
                s.Hunger += days * _town.Rules[LifeRules.Hungers];
                // What is before it, it eats as it needs it (tied up at its trough, it need not go anywhere to).
                if (c.Trough > 0 && s.Hunger > .25 && !s.Walking && AtHome(c, t))
                    Eats(c, kind, ref c.Trough);
                if (s.Hunger > 1)
                    c.Flesh -= days / kind.Lasts * Math.Min(1.5, s.Hunger);
                else if (s.Hunger < .8)
                    c.Flesh = Math.Min(1, c.Flesh + days * .12);
                s.Hunger = Math.Min(3, s.Hunger);
            }
            c.Thirst = Math.Min(2, c.Thirst + days * 1.5);
            s.Tired = asleep ? Math.Max(0, s.Tired - hours / 7) : Math.Min(1.5, s.Tired + hours / 16);
            c.Fright = Math.Max(0, c.Fright - hours / 1.2);
            c.Hurt = Math.Max(0, c.Hurt - days * .2);
            if (_heat != null)
            {
                SoakedBy(s, t, hours, asleep);
                double felt = FeltBy(s, t);
                // A coat of its own: it feels the cold ten degrees later than people do.
                double comfortable = Math.Min(ComfortableAt(t), 10) - 10;
                s.Cold = double.IsNaN(felt) ? 0 : Math.Max(0, Math.Min(1.5, s.Cold + (felt < comfortable ? hours * (comfortable - felt) / 25 : -hours)));
                if (s.Cold > 1.3 && kind.Tame)
                    c.Flesh -= days * .1;
            }
            // What it gives comes on as it is kept.
            if (c.Animal.Owner.Length > 0 && !c.Lost)
                foreach (var g in kind.Gives)
                    if (g.Value.Every > 0)
                    {
                        c.Yield.TryGetValue(g.Key, out double have);
                        c.Yield[g.Key] = Math.Min(g.Value.Much * Math.Max(2, 3 / g.Value.Every), have + days / g.Value.Every * g.Value.Much * Math.Max(0, c.Flesh * 1.25 - .25) * (s.Hunger > 1 ? .3 : 1));
                    }
            if (newDay)
                CreatureDay(c, kind, day, t);
            if (!c.Gone && c.Flesh <= 0)
                CreatureDies(c, Tongue.S("饿死了"), "", t);
        }

        bool AtHome(LifeCreature c, double t) => c.Animal.Home.Length > 0 && !c.Lost && _town.Place(c.Animal.Home) is LifePlace home && Off(c.Body.Where(t), home.At) < 25;

        // It eats what is in front of it (portions there are), as much as it is hungry for.
        void Eats(LifeCreature c, LifeSpecies kind, ref double there)
        {
            double wants = Math.Min(there, Math.Max(0, c.Body.Hunger) * kind.ADay);
            there -= wants;
            c.Body.Hunger = Math.Max(0, c.Body.Hunger - wants / Math.Max(1e-6, kind.ADay));
        }

        /// <summary>The days of the town's year (its calendar's seasons; 28 without one).</summary>
        double YearDays => _town.Calendar?.Days != null ? _town.Calendar.Days.Sum() : _town.Calendar != null && _town.Calendar.Season > 0 ? 4 * _town.Calendar.Season : 28;

        // Once a day: young on the way, too many of them for its keeper, and whether it has been left to itself too long.
        void CreatureDay(LifeCreature c, LifeSpecies kind, int day, double t)
        {
            var a = c.Animal;
            foreach (var gone in c.Beaten.Where(b => b.Value <= t).Select(b => b.Key).ToList())
                c.Beaten.Remove(gone);
            // Not fed by whoever keeps it: off to find something for itself (what is shut in cannot).
            if (!c.Lost && !c.Shut && kind.Tame && a.Owner.Length > 0 && c.Body.Hunger > 1.8 && !kind.Eats.Contains("grass"))
                Strays(c, Tongue.S("饿得跑出去找吃的，没回来"), t);
            if (a.Owner.Length == 0 && (a.Herd.Length == 0 || a.Herd == MetHerd) || kind.Young <= 0 || c.Lost)
                return;
            // (Those of its kind that live with it.)
            var its = _creatures.Where(x => !x.Gone && !x.Lost && x.Animal.Species == a.Species && x.Animal.Home == a.Home).ToList();
            if (its.Count < 2)
                return;
            int season = SeasonOf(day);
            double spring = season < 0 ? 1 : season == 0 ? 2.2 : season == 3 ? .2 : .8;
            int wanted = Math.Max(2, _town.Animals.Count(x => x.Species == a.Species && x.Home == a.Home));
            // Its keeper lets there be as many as they keep and a few over (the eggs are eaten, the ram kept apart).
            if (its.Count < wanted * 1.25)
                c.Womb += kind.Young / 2 / YearDays * spring * c.Flesh;
            if (c.Womb >= 1 && its.Count < wanted * 1.25 && _creatures.Count(x => !x.Gone) < 400)
            {
                c.Womb -= 1;
                int litter = Math.Max(1, Math.Min(Math.Max(1, (int)Math.Ceiling(wanted * 1.25) - its.Count), Math.Min(6, (int)Math.Round(Math.Sqrt(kind.Young)))));
                c.Womb -= litter - 1;
                for (int i = 0; i < litter; ++i)
                {
                    var young = new LifeAnimal
                    {
                        Id = a.Species + ".b" + ++_creaturesBorn, Species = a.Species, Owner = a.Owner, Home = a.Home, Range = a.Range, Herd = a.Herd, OfTheWorld = true,
                        Code = LifeCode.KindsFolder + "/" + a.Species, Variant = a.Variant + 100 + _creaturesBorn,
                    };
                    var born = AddCreature(young, t, (double[])c.Body.Where(t).Clone());
                    born.Born = t;
                    born.Womb = -1;
                }
                string mine = a.Owner.Length > 0 ? Tongue.F($"{Name(a.Owner)}的{kind.Name}") : Tongue.F($"一只{kind.Name}");
                Beast(c, "born", Tongue.F($"{mine}{(kind.Plan == "bird" ? Tongue.S("孵出") : Tongue.S("下了"))} {litter} 只小的"), t);
                Comes("born", () => new JObject { ["animal"] = c.Id, ["species"] = a.Species, ["how_many"] = litter, ["owner"] = a.Owner });
            }
            // More than they set out with: its keeper kills the one that has been there longest, when it gives meat; else it is given away.
            if (its.Count >= wanted * 1.25 && its.OrderBy(x => x.Index).First() == c && c.Forks % 3 == 0 && a.Owner.Length > 0 && a.Name.Length == 0)
                Slaughter(c, "", t);
        }

        void Strays(LifeCreature c, string why, double t)
        {
            c.Lost = true;
            c.LostSince = t;
            c.Body.Place = "";
            Beast(c, "stray", Tongue.F($"{CreatureName(c)}{why}"), t);
            Comes("stray", () => new JObject { ["animal"] = c.Id, ["species"] = c.Animal.Species, ["owner"] = c.Animal.Owner });
            if (c.Animal.Owner.Length > 0 && _byId.TryGetValue(c.Animal.Owner, out var owner) && !owner.Gone)
            {
                owner.State.Mood = Math.Max(-1, owner.State.Mood - .25);
                Spread("beast", c.Animal.Owner, Tongue.F($"{CreatureName(c)}不见了，有谁看见没有。"), "", t, .5);
                React(c.Animal.Owner, Tongue.F($"{CreatureName(c)}不见了。"), "", owner.State.Place, t);
            }
        }

        /// <summary>
        /// An animal is dead (starved, burnt, bitten, killed by someone): gone from the world; its owner takes it to heart, and hears of it.
        /// </summary>
        void CreatureDies(LifeCreature c, string why, string by, double t)
        {
            if (c.Gone)
                return;
            string name = CreatureName(c);
            QueueCreature(c, double.PositiveInfinity);
            c.Gone = true;
            Beast(c, "died", name + why, t);
            Comes("killed", () => new JObject { ["animal"] = c.Id, ["species"] = c.Animal.Species, ["owner"] = c.Animal.Owner, ["by"] = by, ["why"] = why });
            foreach (var x in _creatures)
                if (!x.Gone && x.Target == c.Id && x.Next > t + Minute)
                    QueueCreature(x, t + Minute);
            string whose = c.Animal.Owner;
            if (whose.Length == 0 || !_byId.TryGetValue(whose, out var owner) || owner.Gone)
                return;
            // One with a name is missed; one of a flock is a loss.
            double dear = c.Animal.Name.Length > 0 ? .4 : .1;
            owner.State.Mood = Math.Max(-1, owner.State.Mood - dear);
            var news = NewNews("beast", whose, "", c.Body.Place, t, 0, c.Animal.Name.Length > 0 ? .6 : .3, false, Tongue.F($"{name}{why}。"));
            Hear(owner, news, "", false, t, "");
            Remember(owner, "beast.died", by, c.Body.Place, -dear, t);
            if (c.Animal.Name.Length > 0)
                React(whose, Tongue.F($"{name}{why}。"), by, owner.State.Place, t);
        }

        /// <summary>Its keeper kills it for its meat (who does it: "" its owner): the meat to them, when the town deals in it. Why not, or "".</summary>
        public string Slaughter(LifeCreature c, string who, double t)
        {
            var kind = Of(c);
            var owner = FolkOf(who.Length > 0 ? who : c.Animal.Owner);
            var got = new List<string>();
            foreach (var g in kind.Gives.Where(g => g.Value.Every <= 0))
                if (Goods(g.Key) is LifeGoods goods && owner != null)
                {
                    double much = Math.Round(g.Value.Much * Math.Max(.3, c.Flesh));
                    Gather(owner, g.Key, much);
                    got.Add($"{goods.Name} {much:0}");
                }
            QueueCreature(c, double.PositiveInfinity);
            c.Gone = true;
            Beast(c, "slaughtered", Tongue.F($"{(owner != null ? Name(owner.State.Person.Id) : Tongue.S("有人"))}宰了一只{kind.Name}{(got.Count > 0 ? Tongue.F($"，得了{string.Join(Tongue.S("、"), got)}") : "")}"), t);
            return "";
        }

        // What an animal gave, into its owner's keeping: what they sell, with their goods; food else into the larder at home.
        void Gather(Resident r, string goods, double n)
        {
            var trade = TradeOf(r.State.Person.Id);
            string home = r.State.Person.Home;
            if (Goods(goods)?.Food == true && home.Length > 0 && (trade == null || !trade.Sells.Contains(goods)))
            {
                if (!_larders.TryGetValue(home, out var larder))
                    _larders[home] = larder = new SortedDictionary<string, double>(StringComparer.Ordinal);
                Add(larder, goods, n);
            }
            else
                Add(r.State.Stock, goods, n);
        }

        // ── what the table would have it do ──

        List<Want> CreatureOptions(LifeCreature c, LifeSpecies kind, double t)
        {
            var s = c.Body;
            var a = c.Animal;
            var options = new List<Want>();
            double hour = HourOf(t);
            double[] here = s.Where(t);
            bool up = About(kind, hour);
            var home = c.Lost ? null : _town.Place(a.Home);
            if (home != null && (home.Gone || OnFire(home)))
                home = null;
            double[] den = home?.At ?? (c.Lost ? null : a.At) ?? here;
            double room = .8 + Math.Min(6, .6 * kind.Height * Math.Sqrt(HerdOf(c)));
            var weather = WeatherAt(t);

            // What it is afraid of, near: away from it, home if that is away.
            var fear = Feared(c, kind, here, t);
            if (fear.What.Length > 0)
                options.Add(new Want { Doing = "flee", What = fear.What, Kind = fear.Kind, Target = "", To = Refuge(c, fear.At, here, den, t), Score = 1.4 + fear.How, Minutes = 6 + 8 * Draw(c, 10), Run = true });

            // Asleep at its hours; at any, when it is worn out.
            double sleepy = up ? s.Tired > 1.1 ? .9 : -1 : 1;
            if (kind.Active == "any" && hour >= 12.5 && hour < 15)
                sleepy = Math.Max(sleepy, .55);
            if (sleepy > 0)
                options.Add(new Want { Doing = "sleep", Place = home?.Id, To = c.Asleep && Off(here, den) < room + 4 ? here : Around(c, den, room), Score = sleepy, Minutes = Math.Min(110, Math.Max(20, ToWake(kind, hour) * 60)) });
            else
                options.Add(new Want { Doing = "rest", Place = s.Place, To = here, Score = .35 + (c.Flesh < .5 ? .1 : 0), Minutes = 20 + 25 * Draw(c, 11) });

            Hungers(c, kind, options, here, den, home, up, t);

            // Thirsty: at home there is water; else the nearest there is.
            if (c.Thirst > .5)
            {
                double[] water = home != null ? den : WaterNear(here) ?? den;
                options.Add(new Want { Doing = "drink", Place = home?.Id, To = Off(here, water) < 4 ? here : Around(c, water, 1.5), Score = c.Thirst * .9, Minutes = 4 });
            }

            // Out where it grazes by day, home for the night: with whoever herds it, when they do.
            var range = _town.Place(a.Range);
            var herder = a.Owner.Length > 0 && _byId.TryGetValue(a.Owner, out var o) && !o.Gone ? o : null;
            if (range != null && !c.Lost && !OnFire(range))
            {
                bool herded = herder != null && herder.State.Person.Habit.Any(h => h.Doing == "herd");
                bool out_ = herded ? herder.State.Doing == "herd" && herder.State.Place == a.Range : up && hour >= 7 && hour < 18.5;
                if (out_ && !weather.Sky.Equals(LifeSky.Storm))
                    options.Add(new Want { Doing = kind.Eats.Contains("grass") ? "graze" : "about", Place = range.Id, To = Greenest(c, range.At, 14 + 2 * Math.Sqrt(HerdOf(c)) * kind.Height) ?? (Off(here, range.At) < 14 && Draw(c, 12) < .4 ? here : Around(c, range.At, 5 + 1.3 * Math.Sqrt(HerdOf(c)) * kind.Height * 2)), Score = .85, Minutes = 15 + 25 * Draw(c, 13) });
            }

            // Goes about with someone while they are up.
            var with = a.Follows.Length > 0 ? FolkOf(a.Follows) : null;
            if (with != null && !c.Lost && with.State.Doing != "sleep")
            {
                bool inHome = with.State.Inside && !with.State.Walking;
                var beside = with.State.Walking ? with.State.To : with.State.To;
                options.Add(new Want { Doing = "follow", Target = a.Follows, Place = with.State.Place, To = Around(c, beside, 1.6), Score = up ? .8 : .45, Minutes = inHome ? 40 : 25, Run = with.State.Walking });
            }

            // Watches over home at night, when it is that kind (it lives where people do and is strong enough to matter).
            if (a.Species == "dog" && home != null && (hour >= 21 || hour < 5.5))
                options.Add(new Want { Doing = "guard", What = home.Id, Place = home.Id, To = Off(here, den) < 6 ? here : Around(c, den, 3), Score = 1.02, Minutes = 50 + 30 * Draw(c, 14) });

            // About: near home, a small animal not far, one that hunts by night farther.
            if (up)
            {
                double roam = kind.Flies ? 80 : a.Owner.Length == 0 ? 60 : kind.Active == "night" ? 45 : kind.Tame ? 6 + 10 * kind.Height : 40;
                options.Add(new Want { Doing = "about", Place = home?.Id, To = Around(c, c.Lost ? here : den, roam), Score = .45 + .25 * Draw(c, 15), Minutes = 6 + 16 * Draw(c, 16) });
                // Fond of people: up to one of its household, or to someone who stands about.
                if (kind.Tame && kind.Height < 1 && !kind.Herd && t - c.Nuzzled > 5 * Hour && Draw(c, 17) < .35)
                {
                    var near = Folk().Where(r => !r.State.Walking && !r.State.Inside && r.State.Doing != "sleep" && !c.Beaten.ContainsKey(r.State.Person.Id) && Off(r.State.To, here) < 30)
                        .OrderBy(r => (r.State.Person.Id == a.Owner ? 0 : 10) + Off(r.State.To, here)).FirstOrDefault();
                    if (near != null)
                        options.Add(new Want { Doing = "nuzzle", Target = near.State.Person.Id, Place = near.State.Place, To = Around(c, near.State.To, 1), Score = .75, Minutes = 5 + 8 * Draw(c, 18) });
                }
            }

            // Out of the rain, and in from the cold.
            if ((weather.Sky == LifeSky.Storm || weather.Wet && kind.Tame) && home != null || s.Cold > .6 && home != null)
                options.Add(new Want { Doing = "rest", What = "rain", Place = home.Id, To = Off(here, den) < room + 2 ? here : Around(c, den, room * .7), Score = weather.Sky == LifeSky.Storm ? 1.1 : .8, Minutes = 40 });
            return options;
        }

        static double ToWake(LifeSpecies kind, double hour)
        {
            for (double h = .25; h < 14; h += .25)
                if (About(kind, (hour + h) % 24))
                    return h;
            return 1;
        }

        // Food: what is before it; grass where it is; what lies about; what it hunts.
        void Hungers(LifeCreature c, LifeSpecies kind, List<Want> options, double[] here, double[] den, LifePlace home, bool up, double t)
        {
            var s = c.Body;
            double hunger = s.Hunger;
            if (hunger < .3 || kind.Eats.Count == 0)
                return;
            double score = .4 + hunger * .7;
            if (c.Trough > .02 * kind.ADay && home != null)
                options.Add(new Want { Doing = "eat", What = "trough", Place = home.Id, To = AtHome(c, t) && Off(here, den) < 5 ? here : Around(c, den, 2), Score = score + .25, Minutes = 15 });
            if (!up)
                score -= .5;
            if (kind.Eats.Contains("grass"))
            {
                var range = c.Lost ? null : _town.Place(c.Animal.Range);
                // (On its range it grazes anyway; without one, whatever grows by home: half a living.)
                if (range == null)
                    options.Add(new Want { Doing = "graze", Place = home?.Id, To = Around(c, c.Lost ? here : den, 10), Score = score - .1, Minutes = 25 });
            }
            // Goods lying out, or laid out with nobody awake by them: what it eats of them.
            if (hunger > .5)
                foreach (var g in GoodsSeen(c, kind, here, t).Where(g => g.Food && (g.Unwatched || !kind.Tame) && kind.Eats.Contains(g.Goods)).OrderBy(g => g.Metres).Take(3))
                    options.Add(new Want { Doing = "eat", What = g.Goods, Whose = g.Owner, Place = g.Place, To = Around(c, g.At, 1), Score = score - .1 - g.Metres / 400 - (kind.Tame ? .35 : 0), Minutes = 6 });
            // Leavings: about where people eat and buy and sell.
            if (kind.Eats.Contains("scraps") && hunger > .45)
            {
                var where = _town.Places.Where(p => !p.Gone && (p.Kind == "tavern" || p.Kind == "market" || p.Kind == "quay" || p.Kind == "bakery" || p.Kind == "food") && !OnFire(p))
                    .OrderBy(p => Off(p.At, here)).FirstOrDefault(p => kind.Flies || c.Lost || Off(p.At, den) < 150);
                if (where != null)
                    options.Add(new Want { Doing = "eat", What = "scraps", Place = where.Id, To = Around(c, where.At, 6), Score = score - .15 - Off(where.At, here) / 800, Minutes = 15 });
            }
            // What is only counted: rats for a cat, rabbits for a wolf.
            if (hunger > .4 && WildPrey(c, kind, here) is (string, double[], double) wild)
                options.Add(new Want { Doing = "hunt", What = wild.Item1, To = Around(c, wild.Item2, 2), Score = score + .1 - Off(wild.Item2, here) / 600 + (up ? .5 : 0) * 0, Minutes = 12, Run = false });
            // Its prey: the nearest it sees or smells that it is strong enough to try.
            if (hunger > .55 && !c.Lost | hunger > .8)
            {
                LifeCreature best = null;
                double least = double.PositiveInfinity;
                foreach (var x in _creatures)
                {
                    if (x.Gone || x == c || !kind.Eats.Contains(x.Animal.Species) || x.Animal.Owner.Length > 0 && x.Animal.Owner == c.Animal.Owner || c.Beaten.ContainsKey(x.Id))
                        continue;
                    double[] at = x.Body.Where(t);
                    double off = Off(at, here);
                    if (off < least && off <= Senses(kind, here, at, t))
                    {
                        least = off;
                        best = x;
                    }
                }
                if (best != null)
                    options.Add(new Want { Doing = "attack", Target = best.Id, Kind = best.Animal.Species, Place = best.Body.Place, To = Meet(c, kind, best.Body, here, t), Score = score + .15 - least / 1500, Minutes = 3, Run = true });
                GoesForTheLone(c, kind, options, here, score, t);
                if (kind.Eats.Contains("person"))
                    PreyOnPeople(c, kind, options, here, score, t);
            }
        }

        // People as prey (only a species someone has said eats them): those out of doors or behind no shut door, the lone and the sleeping first.
        void PreyOnPeople(LifeCreature c, LifeSpecies kind, List<Want> options, double[] here, double score, double t)
        {
            Resident best = null;
            double least = double.PositiveInfinity;
            foreach (var r in Folk())
            {
                string id = r.State.Person.Id;
                if (ShutIn(r.State, t) || c.Beaten.ContainsKey(id))
                    continue;
                double[] at = r.State.Where(t);
                double off = Off(at, here);
                if (off > Senses(kind, here, at, t))
                    continue;
                double worth = off + 25 * Company(r, t) - (r.State.Doing == "sleep" ? 30 : 0);
                if (worth < least)
                {
                    least = worth;
                    best = r;
                }
            }
            if (best != null)
                options.Add(new Want { Doing = "attack", Target = best.State.Person.Id, Kind = "person", Place = best.State.Place, To = Meet(c, kind, best.State, here, t), Score = score + .1 - Math.Max(0, least) / 1500, Minutes = 3, Run = true });
        }

        // How many awake people are by someone (not counting them).
        int Company(Resident r, double t)
        {
            double[] at = r.State.Where(t);
            return Folk().Count(x => x != r && x.State.Doing != "sleep" && !ShutIn(x.State, t) && Off(x.State.Where(t), at) < 10);
        }

        /// <summary>How far off it makes something out where that is: by sight, less in the dark for those of the day; by smell, down the wind.</summary>
        double Senses(LifeSpecies kind, double[] here, double[] at, double t)
        {
            double hour = HourOf(t);
            bool dark = hour >= 21 || hour < 5;
            double sees = kind.Sees * (dark && kind.Active == "day" ? .3 : 1);
            var w = WeatherAt(t);
            double dx = at[0] - here[0], dy = at[1] - here[1], d = Math.Sqrt(dx * dx + dy * dy);
            // The wind blows to (WindX, WindY): what is up it smells here.
            double up = d < 1e-6 || w.WindSpeed < .5 ? .5 : .5 - .5 * (dx * w.WindX + dy * w.WindY) / d;
            return Math.Max(sees, kind.Smells * up);
        }

        // Where something on the move will be by the time it gets there.
        double[] Meet(LifeCreature c, LifeSpecies kind, LifeState other, double[] here, double t)
        {
            double[] at = other.Where(t);
            if (!other.Walking)
                return Around(c, at, 1);
            for (int i = 0; i < 3; ++i)
                at = other.Where(t + Off(here, at) * 1.2 / Math.Max(.1, kind.Run * .8) * Pace);
            return (double[])at.Clone();
        }

        // Food goods an animal could get at: what lies in piles out of doors; what is laid out where someone trades, by day.
        IEnumerable<(string Goods, string Name, bool Food, string Owner, string Place, double[] At, double Count, double Metres, bool Unwatched, bool Pile)> GoodsSeen(LifeCreature c, LifeSpecies kind, double[] here, double t)
        {
            foreach (var pile in _piles)
                if (_town.Place(pile.Place) is LifePlace place && Goods(pile.Goods) is LifeGoods g && Off(place.At, here) <= Senses(kind, here, place.At, t))
                    yield return (g.Id, g.Name, g.Food, pile.Owner, place.Id, place.At, pile.Count, Off(place.At, here), !Watched(place), true);
            double hour = HourOf(t);
            foreach (var trade in _town.Trades)
                if (_byId.TryGetValue(trade.Who, out var r) && !r.Gone && _town.Place(r.State.Person.Work) is LifePlace shop && shop.OpenAt(hour) && Off(shop.At, here) <= Senses(kind, here, shop.At, t))
                    foreach (string sold in trade.Sells)
                        if (Goods(sold) is LifeGoods g && Have(r.State.Stock, sold) >= 1)
                            yield return (g.Id, g.Name, g.Food, trade.Who, shop.Id, shop.At, Have(r.State.Stock, sold), Off(shop.At, here), !Watched(shop), false);
        }

        // Whether someone awake is out by it (in the shop with the door between does not count).
        bool Watched(LifePlace place) => _present.TryGetValue(place.Id, out var here) && here.Any(r => Awake(r) && !r.State.Inside);

        double[] WaterNear(double[] at)
        {
            if (_cellGrid != null)
            {
                double least = double.PositiveInfinity;
                double[] best = null;
                foreach (var w in Waters(_cellGrid))
                {
                    double d = (w.X - at[0]) * (w.X - at[0]) + (w.Y - at[1]) * (w.Y - at[1]);
                    if (d < least)
                    {
                        least = d;
                        best = new[] { w.X, w.Y, at[2] };
                    }
                }
                if (best != null)
                    return best;
            }
            return _town.Places.Where(p => !p.Gone && (p.Kind == "square" || p.Kind == "quay")).OrderBy(p => Off(p.At, at)).FirstOrDefault()?.At;
        }

        // ── fear ──

        (string What, string Kind, double[] At, double How) Feared(LifeCreature c, LifeSpecies kind, double[] here, double t)
        {
            // Beaten off by someone, or frightened by something just now: that one still.
            if (c.Afraid.Length > 0 && t < c.AfraidUntil && PositionOf(c.Afraid, t) is double[] at && Off(at, here) < 40)
                return (c.Afraid, "", at, .3 + .4 * c.Fright);
            if (kind.Fears.Count == 0)
                return ("", "", null, 0);
            double near = 12 + 10 * Math.Min(1.5, kind.Height);
            if (kind.Fears.Contains("fire"))
                foreach (var blaze in _blazes.Where(b => b.Open))
                    if (_buildings.TryGetValue(blaze.Building, out var b) && Off(b.Door, here) < 45)
                        return ("fire", "fire", b.Door, .8);
            foreach (var x in _creatures)
            {
                if (x.Gone || x == c || !kind.Fears.Contains(x.Animal.Species))
                    continue;
                // Those that live under one roof have got used to each other, unless one is after the other.
                if (x.Animal.Home.Length > 0 && x.Animal.Home == c.Animal.Home && x.Target != c.Id)
                    continue;
                double[] there = x.Body.Where(t);
                double off = Off(there, here);
                if (off < (x.Target == c.Id && x.Body.Doing == "attack" ? near * 1.8 : near * (x.Asleep ? .3 : .7)))
                    return (x.Id, x.Animal.Species, there, .5 * (1 - off / (near * 2)));
            }
            // (In a house with them it is as near them as in the street.)
            bool among = Intrudes(c, kind, here);
            if (kind.Fears.Contains("person"))
                foreach (var r in Folk())
                    if ((among || !r.State.Inside) && Off(r.State.Where(t), here) < Shies(c, kind))
                        return (r.State.Person.Id, "person", r.State.Where(t), .3);
            return ("", "", null, 0);
        }

        /// <summary>Where someone or an animal is now (null: neither).</summary>
        public double[] PositionOf(string id, double t) => FolkOf(id)?.State.Where(t) ?? Creature(id)?.Body.Where(t);

        // Away from something: home when that is away from it, else the place farthest from it that is not far off.
        double[] Refuge(LifeCreature c, double[] from, double[] here, double[] den, double t)
        {
            if (c.Animal.Herd == MetHerd && IntoTheWild(from, here, c, t) is double[] open)
                return open;
            if (Off(den, from) > 30 && Off(den, from) > Off(den, here) * .7)
                return Off(den, here) < 3 ? here : Around(c, den, 2);
            double best = double.NegativeInfinity;
            double[] to = null;
            foreach (var p in _town.Places)
            {
                if (p.Gone || OnFire(p) || p.Inside)
                    continue;
                double away = Off(p.At, from), go = Off(p.At, here);
                if (go > 160)
                    continue;
                double worth = Math.Min(away, 80) - go * .35;
                if (worth > best && away > Off(here, from))
                {
                    best = worth;
                    to = p.At;
                }
            }
            if (to != null)
                return Around(c, to, 3);
            double dx = here[0] - from[0], dy = here[1] - from[1], d = Math.Max(.1, Math.Sqrt(dx * dx + dy * dy));
            return new[] { here[0] + dx / d * 25, here[1] + dy / d * 25, here[2] };
        }

        /// <summary>Something frightens it now: it runs at once (a horse that has bolted may not be back by itself).</summary>
        void Frighten(LifeCreature c, string by, double how, double t)
        {
            c.Fright = Math.Min(1.5, Math.Max(c.Fright, how));
            c.Afraid = by;
            c.AfraidUntil = t + (20 + 40 * how) * Minute;
            if (!c.Gone && c.Next > t + 3)
                QueueCreature(c, t + 2);
        }

        // ── what it does, once there ──

        // Does it (its Doing, Target, What); till when it is at it.
        double CreatureActs(LifeCreature c, LifeSpecies kind, double t, double minutes = -1)
        {
            var s = c.Body;
            var a = c.Animal;
            double until = minutes >= 0 ? t + minutes * Minute : Math.Max(t + Minute, s.Until);
            double[] here = s.To;
            switch (s.Doing)
            {
                case "eat":
                    if (c.What == "trough" && AtHome(c, t))
                        Eats(c, kind, ref c.Trough);
                    else if (c.What == "trough")
                    {
                    }
                    else if (c.What == "scraps")
                    {
                        // (Leavings are not much: a small animal lives on them, a pig does not.)
                        double leavings = .25;
                        Eats(c, kind, ref leavings);
                    }
                    else if (Goods(c.What) != null)
                        TakesGoods(c, kind, s.Place, true, t);
                    break;
                case "graze":
                {
                    double hours = Math.Max(.1, (until - t) / Hour);
                    double grass = GrassFor(c, kind, here, kind.ADay * hours / 5, t);
                    Eats(c, kind, ref grass);
                    break;
                }
                case "hunt":
                    HuntsWild(c, kind, c.What, t);
                    break;
                case "drink":
                    c.Thirst = 0;
                    break;
                case "sleep":
                case "rest":
                    s.Inside = s.Place.Length > 0 && _town.Place(s.Place) is LifePlace p && p.Inside && p.Id == a.Home && kind.Height < 1 && Off(p.At, here) < 6;
                    break;
                case "call":
                    CreatureCalls(c, kind, c.What, t);
                    break;
                case "take":
                    TakesGoods(c, kind, s.Place, false, t);
                    break;
                case "bring":
                    Brings(c, kind, t);
                    break;
                case "nuzzle":
                    if (FolkOf(c.Target) is Resident friend && Off(friend.State.Where(t), here) < BiteReach)
                    {
                        c.Nuzzled = t;
                        s.Face = Math.Atan2(friend.State.To[1] - here[1], friend.State.To[0] - here[0]) * 180 / Math.PI;
                        friend.State.Mood = Math.Min(1, friend.State.Mood + .05);
                        friend.State.Lonely = Math.Max(0, friend.State.Lonely - .06);
                        if (friend != _player && Draw(c, 30) < .2)
                            Beast(c, "nuzzle", Tongue.F($"{CreatureName(c)}凑到{Name(c.Target)}跟前蹭了蹭"), t);
                    }
                    break;
                case "attack":
                    until = Math.Min(until, t + 3 * Minute);
                    Attacks(c, kind, t);
                    break;
                case "herd":
                    Drives(c, kind, t);
                    break;
                case "guard":
                    foreach (var r in Folk())
                        if (Suspect(c, kind, r, here, t))
                        {
                            CreatureCalls(c, kind, r.State.Person.Id, t);
                            break;
                        }
                    break;
            }
            return until;
        }

        /// <summary>Grass for an animal where it is, of so many portions wanted: as much as grows there (all, in a world whose grass is not counted).</summary>
        double GrassFor(LifeCreature c, LifeSpecies kind, double[] at, double wanted, double t) => GrassThere(kind, at, wanted);

        // Whom a watching dog barks at: a stranger, someone it is afraid of, a wild beast's own business apart.
        bool Suspect(LifeCreature c, LifeSpecies kind, Resident r, double[] here, double t)
        {
            var p = r.State.Person;
            if (p.Id == c.Animal.Owner || p.Id == c.Animal.Follows || p.Home.Length > 0 && p.Home == c.Animal.Home || t - c.Called < 40 * Minute)
                return false;
            // It knows everyone who has always lived here.
            return (r == _player || p.OfTheWorld) && !r.State.Inside && Off(r.State.Where(t), here) < 22;
        }

        /// <summary>
        /// It calls out (about someone, a fire, or nothing in particular): whoever sleeps near enough wakes to it, its household first; what
        /// fears it takes fright.
        /// </summary>
        void CreatureCalls(LifeCreature c, LifeSpecies kind, string about, double t)
        {
            bool again = t - c.Called < 15 * Minute;
            c.Called = t;
            double[] at = c.Body.Where(t);
            var woken = new List<string>();
            foreach (var r in Folk())
            {
                var s = r.State;
                double off = Off(s.Where(t), at);
                if (s.Doing != "sleep" || s.Walking || off > kind.Loud * (s.Inside ? .35 : .8) || again)
                    continue;
                woken.Add(s.Person.Id);
                s.Tired = Math.Min(1.5, s.Tired + .05);
                if (s.Person.Id != c.Animal.Owner)
                    s.Mood = Math.Max(-1, s.Mood - .03);
            }
            foreach (var x in _creatures)
                if (!x.Gone && x != c && x.Afraid.Length == 0 && Of(x).Fears.Contains(c.Animal.Species) && Off(x.Body.Where(t), at) < kind.Loud * .5 && !(x.Animal.Home.Length > 0 && x.Animal.Home == c.Animal.Home))
                    Frighten(x, c.Id, .4, t);
            string of = about.Length == 0 ? "" : about == "fire" ? Tongue.S("（有火）") : FolkOf(about) != null ? about == PlayerId ? Tongue.S("（冲着生人）") : Tongue.F($"（冲着{Name(about)}）") : Creature(about) is LifeCreature x2 ? Tongue.F($"（冲着{CreatureName(x2)}）") : "";
            if (!again)
                Beast(c, "call", Tongue.F($"{CreatureName(c)}叫起来{of}{(woken.Count > 0 ? Tongue.F($"，吵醒了{string.Join(Tongue.S("、"), woken.Take(3).Select(Name))}{(woken.Count > 3 ? Tongue.F($"等 {woken.Count} 个人") : "")}") : "")}"), t);
        }

        // A thing of goods where it is: eaten there, or in its mouth.
        void TakesGoods(LifeCreature c, LifeSpecies kind, string place, bool eat, double t)
        {
            string goods = c.What;
            var g = Goods(goods);
            if (g == null || !eat && !Holds(kind, g))
                return;
            var pile = _piles.FirstOrDefault(x => x.Place == place && x.Goods == goods && x.Count >= 1);
            Resident from = null;
            if (pile == null)
                foreach (var trade in _town.Trades)
                    if (trade.Sells.Contains(goods) && _byId.TryGetValue(trade.Who, out var r) && !r.Gone && r.State.Person.Work == place && Have(r.State.Stock, goods) >= 1)
                    {
                        from = r;
                        break;
                    }
            if (pile == null && from == null)
                return;
            if (_town.Place(place) is LifePlace there && Watched(there) && !kind.Flies)
            {
                // Seen at it: shooed off before it has it.
                Frighten(c, _present[place].First(r => Awake(r) && !r.State.Inside).State.Person.Id, .3, t);
                return;
            }
            string owner = pile != null ? pile.Owner : from.State.Person.Id;
            double n = eat ? Math.Max(1, Math.Round(Math.Min(kind.ADay * c.Body.Hunger, 3))) : 1;
            if (pile != null)
            {
                n = Math.Min(n, pile.Count);
                pile.Count -= n;
                if (pile.Count < 1e-6)
                    _piles.Remove(pile);
            }
            else
            {
                n = Math.Min(n, Have(from.State.Stock, goods));
                Add(from.State.Stock, goods, -n);
            }
            if (eat)
            {
                double before = n;
                Eats(c, kind, ref before);
                Beast(c, "ate", Tongue.F($"{CreatureName(c)}在{PlaceName(place)}吃掉了{Name(owner)}的{g.Name}{(n > 1.5 ? Tongue.F($"（{n:0}）") : "")}"), t);
            }
            else
            {
                c.Mouth = goods;
                c.MouthOf = owner;
                Beast(c, "took", Tongue.F($"{CreatureName(c)}从{PlaceName(place)}叼走了{Name(owner)}的{g.Name}"), t);
            }
            // Its owner misses it when they next look: who took it they do not know, unless someone saw.
            if (_byId.TryGetValue(owner, out var loser) && !loser.Gone && (!eat || n >= 2))
            {
                bool saw = _present.TryGetValue(place, out var by) && by.Any(Awake);
                var news = NewNews("beast", owner, "", place, t, 0, .45, false, saw ? Tongue.F($"{CreatureName(c)}{(eat ? Tongue.S("偷吃了") : Tongue.S("叼走了"))}{Name(owner)}的{g.Name}。") : Tongue.F($"{Name(owner)}放在{PlaceName(place)}的{g.Name}少了，不知道是谁拿的。"));
                Hear(loser, news, "", saw, t, "");
                loser.State.Mood = Math.Max(-1, loser.State.Mood - .06);
            }
        }

        // Whether it can carry one in its mouth: by what it is carried in, and how strong it is.
        static bool Holds(LifeSpecies kind, LifeGoods g) => g.Size == "" || g.Size == "handful" || g.Size == "hand" && kind.Strength >= .02 || g.Size == "armful" && kind.Strength >= .3 || kind.Strength >= 2;

        // Puts down what it carries: at home, for its hoard; before someone, theirs.
        void Brings(LifeCreature c, LifeSpecies kind, double t)
        {
            if (c.Mouth.Length == 0)
                return;
            var to = FolkOf(c.Target);
            string name = Goods(c.Mouth)?.Name ?? c.Mouth;
            if (to != null && Off(to.State.Where(t), c.Body.To) < BiteReach + 4)
            {
                Add(to.State.Stock, c.Mouth, 1);
                to.State.Mood = Math.Min(1, to.State.Mood + .05);
                Beast(c, "brought", Tongue.F($"{CreatureName(c)}把{name}叼到{(to == _player ? PlayerName : Name(c.Target))}跟前放下"), t);
            }
            else
                Add(c.Hoard, c.Mouth, 1);
            c.Mouth = c.MouthOf = "";
        }

        // Drives a flock to a place (its own kind's, or a herd by its id): those near it go.
        void Drives(LifeCreature c, LifeSpecies kind, double t)
        {
            var to = _town.Place(c.Body.Place);
            foreach (var x in _creatures)
                if (!x.Gone && x != c && (x.Animal.Herd == c.What || x.Id == c.What || x.Animal.Species == c.What) && (x.Lost || Off(x.Body.Where(t), c.Body.To) < 40))
                {
                    var home = _town.Place(x.Animal.Home);
                    if (x.Lost && home != null)
                    {
                        x.Lost = false;
                        Beast(x, "found", Tongue.F($"{CreatureName(c)}把走丢的{Of(x).Name}赶了回来"), t);
                    }
                    Set(x, Of(x), new Want { Doing = "herd", Place = to?.Id ?? x.Animal.Home, To = Around(x, (to ?? home)?.At ?? c.Body.To, 5), Minutes = 20 }, t);
                }
        }

        // ── the people about them ──

        // Someone sets off: whoever goes about with them comes along; whom they herd goes where they go.
        void CreaturesWith(Resident r, double t)
        {
            string id = r.State.Person.Id;
            foreach (var c in _creatures)
            {
                if (c.Gone || c.Lost || c.Asleep && r.State.Doing != "herd")
                    continue;
                if (c.Animal.Follows == id && c.Body.Doing != "flee" || c.Animal.Owner == id && c.Animal.Range.Length > 0 && r.State.Doing == "herd")
                    if (c.Next > t + 10)
                        QueueCreature(c, t + 5 + 10 * Hash(500000 + c.Index, 0, 7, 700));
            }
        }

        // Someone comes to a place: what is afraid of people there goes; a dog on watch looks up.
        void CreaturesNotice(Resident r, double t)
        {
            double[] at = r.State.To;
            foreach (var c in _creatures)
            {
                if (c.Gone || c.Next <= t + 10 || c.Body.Walking)
                    continue;
                var kind = Of(c);
                bool watching = c.Body.Doing == "guard" && Suspect(c, kind, r, c.Body.To, t);
                // (A big wild one in the house they come into does not wait to be done with what it is at.)
                bool caught = Off(c.Body.To, at) < 10 && Intrudes(c, kind, c.Body.To);
                if (watching || caught || kind.Fears.Contains("person") && !r.State.Inside && Off(c.Body.To, at) < 10)
                    QueueCreature(c, t + 5);
            }
            HuntedMet(r, t);
        }

        // A fire (a look at it, every two minutes): the animals near know before the sleepers do; a dog wakes them.
        void CreaturesAlarm(List<LifeBlaze> open, double t)
        {
            foreach (var c in _creatures.ToList())
            {
                if (c.Gone)
                    continue;
                var kind = Of(c);
                double[] at = c.Body.Where(t);
                foreach (var blaze in open)
                {
                    if (!_buildings.TryGetValue(blaze.Building, out var b))
                        continue;
                    double off = Off(b.Door, at);
                    bool inIt = !c.Body.Walking && _town.Place(c.Body.Place) is LifePlace p && p.Building == blaze.Building && off < 8;
                    if (inIt && (c.Body.Inside || c.Shut))
                    {
                        double hot = Through(b);
                        c.Hurt += Math.Max(0, hot - 40) / 220 * (FireTurn / Minute);
                        if (c.Hurt >= 1)
                        {
                            CreatureDies(c, Tongue.S("没跑出来，烧死了"), "", t);
                            break;
                        }
                        // It gets out if it can: a door left to it, or a rope it breaks.
                        if (c.Shut && Hash(500000 + c.Index, (long)(t / Minute), 8, 700) < .15)
                            c.Shut = false;
                    }
                    if (off > Math.Max(45, kind.Loud * .4) && !inIt)
                        continue;
                    if (kind.Fears.Contains("fire") && c.Body.Doing != "flee" && !c.Shut && off < 45)
                        Frighten(c, "fire", .8, t);
                    // Heard over the roofs: those asleep within its call wake, and see what it is about.
                    if (kind.Loud < 80 || t - c.Called < 20 * Minute || c.Animal.Species != "dog" && !inIt)
                        continue;
                    CreatureCalls(c, kind, "fire", t);
                    foreach (var r in _people.ToList())
                        if (!r.Gone && r.State.Doing == "sleep" && !r.State.Walking && Off(r.State.To, at) < kind.Loud * .4)
                            Sees(r, blaze, t, Off(r.State.To, b.Door));
                }
            }
        }

        // ── kept by people ──

        // Whether someone looks after an animal: its owner, or one who lives with them.
        bool Keeps(LifePerson p, LifeCreature c) => c.Animal.Owner.Length > 0 && (c.Animal.Owner == p.Id
            || p.Home.Length > 0 && _byId.TryGetValue(c.Animal.Owner, out var o) && !o.Gone && o.State.Person.Home == p.Home);

        /// <summary>
        /// Their animals to tend (Choose): what is before them low, or eggs and milk to take; by day, in free time or as an errand from
        /// work, one of the household. And one that is lost: looked for where it might be.
        /// </summary>
        void Tend(Resident r, double t, List<Choice> options, bool free, bool awake)
        {
            if (_creatures.Count == 0 || !awake)
                return;
            var s = r.State;
            var p = s.Person;
            double hour = HourOf(t);
            if (hour < 4.5 || hour >= 21 || s.Doing == "sleep" && hour < 5)
                return;
            string best = null;
            double need = 0;
            LifeCreature lost = null;
            foreach (var c in _creatures)
            {
                if (c.Gone || !Keeps(p, c))
                    continue;
                if (c.Lost)
                {
                    if (c.Animal.Name.Length > 0 && c.Animal.Owner == p.Id && t - c.LostSince < 4 * Day)
                        lost = lost ?? c;
                    continue;
                }
                var kind = Of(c);
                // What grazes on its range all day wants nothing put before it.
                bool grazes = c.Animal.Range.Length > 0 && kind.Eats.Contains("grass");
                double want = grazes ? 0 : kind.ADay <= 0 ? 0 : Math.Max(0, 1 - c.Trough / kind.ADay) * (t - c.Tended > 9 * Hour ? 1 : 0) + Math.Max(0, c.Body.Hunger - .8);
                if (t - c.Tended > 12 * Hour)
                    foreach (var y in c.Yield)
                        if (y.Value >= 1)
                            want = Math.Max(want, .8);
                if (want > need && !(_tending.TryGetValue(c.Animal.Home, out double taken) && taken > t) && _town.Place(c.Animal.Home) is LifePlace home && !home.Gone)
                {
                    need = want;
                    best = home.Id;
                }
            }
            if (best != null && need > .5)
            {
                var place = _town.Place(best);
                options.Add(new Choice { Place = place, Doing = "feed", Why = LifeWhy.Tend, Until = t + (12 + 8 * Noise(r, 44)) * Minute, Score = (free ? 1.02 : .8) + .25 * Math.Min(2, need) - Far(s.To, place) });
            }
            if (lost != null && free)
            {
                var where = _town.Places.Where(pl => Public(pl) && !pl.Gone && !pl.Inside).ToList();
                if (where.Count > 0)
                    options.Add(new Choice { Place = where[(int)(Noise(r, 45) * where.Count) % where.Count], Doing = "search", Why = LifeWhy.Tend, Until = t + 25 * Minute, Score = 1.15 });
            }
        }

        // Come to tend them: food before each, and what they have to give taken (ArriveAt).
        void Tends(Resident r, LifePlace place, double t)
        {
            var p = r.State.Person;
            if (r.State.Doing == "search" || r.State.Doing == "feed" || r.State.Doing == "herd")
                foreach (var c in _creatures)
                    if (!c.Gone && c.Lost && Keeps(p, c) && Off(c.Body.Where(t), r.State.To) < 60)
                    {
                        c.Lost = false;
                        c.Fright = 0;
                        c.Afraid = "";
                        Beast(c, "found", Tongue.F($"{Name(p.Id)}找回了{CreatureName(c)}"), t);
                        r.State.Mood = Math.Min(1, r.State.Mood + .25);
                        Set(c, Of(c), new Want { Doing = "about", Place = c.Animal.Home, To = _town.Place(c.Animal.Home)?.At ?? r.State.To, Minutes = 10 }, t);
                    }
            if (r.State.Doing != "feed")
                return;
            _tending[place.Id] = t + 2 * Hour;
            var fed = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var short_ = new SortedSet<string>(StringComparer.Ordinal);
            var got = new SortedDictionary<string, double>(StringComparer.Ordinal);
            var named = new List<string>();
            foreach (var c in _creatures)
            {
                if (c.Gone || c.Lost || c.Animal.Home != place.Id || !Keeps(p, c))
                    continue;
                var kind = Of(c);
                bool grazes = c.Animal.Range.Length > 0 && kind.Eats.Contains("grass");
                if (!grazes && kind.ADay > 0)
                {
                    double wants = kind.ADay * 1.4 - c.Trough;
                    if (wants > .1 * kind.ADay)
                    {
                        double put = Fodder(r, c, kind, wants);
                        c.Trough += put;
                        if (put < wants * .4)
                            short_.Add(kind.Name);
                        else if (c.Animal.Name.Length > 0)
                            named.Add(c.Animal.Name);
                        else
                            fed[kind.Name] = (fed.TryGetValue(kind.Name, out int n) ? n : 0) + 1;
                    }
                }
                c.Tended = t;
                foreach (string g in c.Yield.Keys.ToList())
                {
                    double whole = Math.Floor(c.Yield[g] + 1e-9);
                    if (whole < 1)
                        continue;
                    c.Yield[g] -= whole;
                    got[g] = (got.TryGetValue(g, out double had) ? had : 0) + whole;
                }
                if (c.Body.Hunger > .4 && !c.Body.Walking && c.Next > t + 5 * Minute)
                    QueueCreature(c, t + (1 + 3 * Hash(500000 + c.Index, c.Forks, 9, 700)) * Minute);
            }
            var words = new List<string>();
            if (named.Count + fed.Count > 0)
                words.Add(Tongue.F($"喂了{string.Join(Tongue.S("、"), named.Concat(fed.Select(f => f.Value > 1 ? Tongue.F($"{f.Value} 只{f.Key}") : f.Key)))}"));
            foreach (var g in got)
            {
                if (Goods(g.Key) != null)
                    Gather(r, g.Key, g.Value);
                words.Add(Tongue.F($"收了 {g.Value:0} {YieldWord(g.Key)}"));
            }
            if (short_.Count > 0)
                words.Add(Tongue.F($"没有够喂{string.Join(Tongue.S("、"), short_)}的"));
            if (words.Count > 0)
                Beast(_creatures.First(c => !c.Gone && c.Animal.Home == place.Id && Keeps(p, c)), "tended", Tongue.F($"{Name(p.Id)}{string.Join(Tongue.S("，"), words)}"), t);
        }

        string YieldWord(string goods) => goods == "egg" ? Tongue.S("个蛋") : goods == "milk" ? Tongue.S("份奶") : goods == "wool" ? Tongue.S("把羊毛") : Tongue.F($"份{(Goods(goods)?.Name ?? goods)}");

        // Food for an animal out of what its household has: the first of what it eats that the town deals in and they have; grass, hay and
        // leavings where those are no goods of the town cost nothing.
        double Fodder(Resident r, LifeCreature c, LifeSpecies kind, double wants)
        {
            var from = new List<SortedDictionary<string, double>> { r.State.Stock };
            if (_byId.TryGetValue(c.Animal.Owner, out var owner) && owner != r)
                from.Add(owner.State.Stock);
            double put = 0;
            bool free = false;
            foreach (string food in kind.Eats)
            {
                var g = Goods(food);
                if (g == null)
                {
                    free |= food == "grass" || food == "hay" || food == "scraps" || food == "grain";
                    continue;
                }
                foreach (var stock in from)
                {
                    double have = Math.Min(wants - put, Have(stock, food));
                    if (have > 0)
                    {
                        Add(stock, food, -have);
                        put += have;
                    }
                }
                // From the larder what the people can spare.
                if (put < wants && _larders.TryGetValue(r.State.Person.Home, out var larder))
                {
                    double spare = Have(larder, food) - (g.Food ? 2 : 0);
                    if (spare > 0)
                    {
                        double have = Math.Min(wants - put, spare);
                        Add(larder, food, -have);
                        put += have;
                    }
                }
                if (put >= wants - 1e-9)
                    return put;
            }
            // Leavings and what grows by the wall: all of it for what lives on that, some for the rest.
            return free ? wants : put;
        }

        /// <summary>Someone's animals, in words, for the minds ("" none).</summary>
        public string BeastsWords(string id)
        {
            if (_creatures.Count == 0)
                return "";
            var words = new List<string>();
            foreach (var g in _creatures.Where(c => !c.Gone && c.Animal.Owner == id).GroupBy(c => c.Animal.Name.Length > 0 ? c.Id : c.Animal.Species))
            {
                var c = g.First();
                var kind = Of(c);
                string what = c.Animal.Name.Length > 0 ? Tongue.F($"{c.Animal.Name}（{kind.Name}）") : g.Count() > 1 ? Tongue.F($"{g.Count()} 只{kind.Name}") : kind.Name;
                double flesh = g.Average(x => x.Flesh);
                int lost = g.Count(x => x.Lost);
                words.Add(what + (lost > 0 ? lost == g.Count() ? Tongue.S("，走丢了") : Tongue.F($"，走丢了 {lost} 只") : "") + (flesh < .4 ? Tongue.S("，饿得皮包骨") : flesh < .75 ? Tongue.S("，瘦了") : Tongue.S("，好好的")));
            }
            return string.Join(Tongue.S("；"), words);
        }
    }
}
