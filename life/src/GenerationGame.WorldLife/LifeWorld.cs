using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>How far one walks from one point to another (metres). The game measures it on the walking mesh; tests and the town log
    /// without a scene take the straight line, a little longer for the turns of the streets.</summary>
    public interface ILifeRoutes
    {
        double Metres(double[] from, double[] to);
    }

    /// <summary>Routes that also know the way: the corners walked through, both ends included (the ledger then has people walk
    /// along the streets, not through the houses). Null when there is no way; the ledger then takes the straight line.</summary>
    public interface ILifePaths : ILifeRoutes
    {
        double[][] Way(double[] from, double[] to);
    }

    /// <summary>
    /// Paths that also say whether one may go straight from one point to another on the floor they are measured on (LifeParked: a way
    /// round a cart that stands in the street). The same two points give the same answer on the same floor.
    /// </summary>
    public interface ILifeFloor
    {
        bool Clear(double[] from, double[] to);
    }

    public sealed class StraightRoutes : ILifeRoutes
    {
        public double Bend = 1.3;

        public double Metres(double[] a, double[] b)
        {
            double x = a[0] - b[0], y = a[1] - b[1], z = a[2] - b[2];
            return Math.Sqrt(x * x + y * y + z * z) * Bend;
        }
    }

    /// <summary>Why someone does what they do next (the town log says it). Avoid: someone (or a place) they keep away from;
    /// Upset: wants to be alone after something; Seek: goes to find someone they mean to deal with; Broke: too hard up to eat out;
    /// Rain: in out of the rain; Storm: a storm keeps them from going out, from work out of doors too; Larder: nothing to eat at home
    /// (eating out, or buying food to take home); Restock: a trader short of what they sell or make it from, going to buy it.</summary>
    public enum LifeWhy
    {
        Habit, Hungry, Tired, Lonely, Wander, Closed, Late, Placed, Avoid, Upset, Seek, Broke, Rain, Storm, Larder, Restock, Cold, Fuel,
        /// <summary>Fire: with a bucket at a building on fire. Mend: repairing their burnt house.</summary>
        Fire, Mend,
        /// <summary>Carry: taking goods in, a trip at a time (LifeCarry). Repair: what they work with is broken (LifeThings).</summary>
        Carry, Repair,
        /// <summary>The god, or a rule of the god's, sends them (LifeRuleBook).</summary>
        Sent,
        /// <summary>Tend: to their animals, or looking for one that is lost (LifeAnimals).</summary>
        Tend,
        /// <summary>Useful: buying something of use to them. Tinker: working something out, or at a side line of their own. Lamp: working on after dark by a light. Sell: taking what they made to a shop (LifeCraft).</summary>
        Useful, Tinker, Lamp, Sell,
        /// <summary>Nurse: looking after someone ill, or a healer gone to see one (LifeHealth). Mourn: burying someone.</summary>
        Nurse, Mourn,
        /// <summary>Look: gone to see what has come to stand there, or stands there no more (LifeStands).</summary>
        Look,
        /// <summary>Creep: where they have no business, when nobody is in (LifeWrongs).</summary>
        Creep,
    }

    /// <summary>Something that happened: someone set off for a place (Go: Time is when they leave, Seconds how long the walk is),
    /// arrived, began doing something else where they are (Do), or two people were in one place together for a while (Met: Seconds
    /// is how long, logged when the first one leaves), or two dealt with each other (Talk: what went on is in Talk).</summary>
    public sealed class LifeEvent
    {
        public enum Kinds
        {
            Go, Arrive, Do, Met, Talk,
            /// <summary>Something of an animal's (Person: its id; Other: what kind of thing; Doing: it in words; LifeAnimals).</summary>
            Beast,
        }

        public LifeTalk Talk;
        public Kinds Kind;
        public double Time, Seconds;
        public string Person = "", Other = "", Place = "", Doing = "";
        public LifeWhy Why;
    }

    /// <summary>Where someone is and what they are doing, as the ledger has it: walking from one point to another between two times,
    /// or staying at a place (inside it, out of sight, or at a point of it) until the next fork.</summary>
    public sealed partial class LifeState
    {
        public LifePerson Person;
        public string Place = "", Spot = "", Doing = "";
        public LifeWhy Why;
        public bool Walking, Inside;
        public double[] From = new double[3], To = new double[3];
        /// <summary>While walking: the way's corners from From to To (null: straight), and how far along each corner is (metres).</summary>
        public double[][] Way;
        public double[] Along;
        public double Leave, Arrive, Until;
        public double Face;
        /// <summary>Needs, 0 (none) to about 1 (pressing); they grow with time and fall when met (Docs/LivingWorld_Plan_20261128.md 7.1).</summary>
        public double Hunger, Tired, Lonely;
        /// <summary>How cold they are (0 warm; 1 cold through), in a world with its physics (LifeElements); 0 in one without.</summary>
        public double Cold;
        /// <summary>How wet their clothes are (0 dry; 1 wet through), in a world with its physics: out in the rain, carrying water; they
        /// dry indoors and in the warm.</summary>
        public double Soaked;
        /// <summary>Coins on them; their mood (-1, wretched or furious, to 1), which goes back to 0 in about a day.</summary>
        public double Money, Mood;
        /// <summary>How hard up they are (0: not; 1: nothing left).</summary>
        public double Short => System.Math.Max(0, System.Math.Min(1, (15 - Money) / 15));
        /// <summary>How they stand with the people they know (and the player, "player"); what they have heard and seen; what they
        /// remember; what they mean to do.</summary>
        public readonly SortedDictionary<string, LifeBond> Bonds = new SortedDictionary<string, LifeBond>(System.StringComparer.Ordinal);
        public readonly List<LifeHeard> Heard = new List<LifeHeard>();
        public readonly List<LifeMemory> Memories = new List<LifeMemory>();
        public readonly List<LifePlan> Plans = new List<LifePlan>();
        /// <summary>What they have in hand (their catch, their shop's goods; LifeTrade), by goods.</summary>
        public readonly SortedDictionary<string, double> Stock = new SortedDictionary<string, double>(System.StringComparer.Ordinal);
        /// <summary>The ties agreed in talks (M5): spouse, employer, master (empty: none); whether the apprenticeship is over; the work and
        /// wage they had before they were hired or apprenticed (null: not changed).</summary>
        public string Spouse = "", Employer = "", Master = "";
        public bool Graduated;
        public string WasWork;
        public double WasWage;
        /// <summary>
        /// The crafts they know and how well (LifeCraft; one the town's code has them at and never touched here is known full); crafts they
        /// took up themselves, and gave up; whether they live by what they took up (else it is a side line); what they put up for sale;
        /// whom they teach of an evening what ("who|craft"); what they are working out (null: nothing).
        /// </summary>
        public readonly SortedDictionary<string, LifeKnow> Knows = new SortedDictionary<string, LifeKnow>(System.StringComparer.Ordinal);
        public readonly List<string> Takes = new List<string>(), Dropped = new List<string>(), Offers = new List<string>(), Teaches = new List<string>();
        public bool Living;
        /// <summary>Machines they have built.</summary>
        public int Built;
        public LifeTry Try;
        /// <summary>What they have to use (a coat, a lamp), by goods: days of use left; the last day they worked on by a light; the illness they took something for (its end).</summary>
        public readonly SortedDictionary<string, double> Own = new SortedDictionary<string, double>(System.StringComparer.Ordinal);
        public int LitDay = -1;
        public double Treated = double.NaN;
        /// <summary>Grudges they hold, by whom against (LifeFeelings; kept only with minds).</summary>
        public readonly SortedDictionary<string, LifeSore> Sore = new SortedDictionary<string, LifeSore>(System.StringComparer.Ordinal);
        /// <summary>On this way they ride or drive (an animal's, a vehicle's id, "line:" and a line's; "" on foot): from when to when, and from where to where along the way (metres).</summary>
        public string Ride = "";
        public double RideOn, RideOff, RideFrom, RideTo;
        /// <summary>The boat they are out in ("" ashore).</summary>
        public string Boat = "";

        /// <summary>Whether they are on what they ride at this moment.</summary>
        public bool Riding(double t) => Walking && Ride.Length > 0 && t >= RideOn && t < RideOff;

        /// <summary>The last talk they were in (it is going on while Talk.On(now)).</summary>
        public LifeTalk Talk;

        public double Close(string other) => Bonds.TryGetValue(other, out var b) ? b.Close : 0;

        public double[] Where(double t)
        {
            if (!Walking || t >= Arrive)
                return To;
            double k = Arrive > Leave ? Math.Max(0, (t - Leave) / (Arrive - Leave)) : 1;
            if (Way == null || Way.Length < 2)
                return Lerp(From, To, k);
            double d = Gone(t);
            int i = 1;
            while (i < Along.Length - 1 && Along[i] < d)
                ++i;
            double span = Along[i] - Along[i - 1];
            return Lerp(Way[i - 1], Way[i], span > 0 ? (d - Along[i - 1]) / span : 1);
        }

        /// <summary>How far along their way they are at this moment (metres).</summary>
        public double Gone(double t)
        {
            double k = Arrive > Leave ? Math.Max(0, (t - Leave) / (Arrive - Leave)) : 1;
            double d = k * Along[Along.Length - 1];
            // By horse or cart part of it: that part at its pace, on foot to it and from it.
            if (RideOff > RideOn)
                d = t < RideOn ? RideFrom * Math.Max(0, Math.Min(1, (t - Leave) / Math.Max(1e-6, RideOn - Leave))) : t < RideOff ? RideFrom + (RideTo - RideFrom) * (t - RideOn) / (RideOff - RideOn)
                    : RideTo + (Along[Along.Length - 1] - RideTo) * Math.Min(1, (t - RideOff) / Math.Max(1e-6, Arrive - RideOff));
            return d;
        }

        /// <summary>Which way they are going at this moment (degrees counter-clockwise from +X), while walking.</summary>
        public double Heading(double t)
        {
            var a = Where(t);
            var b = Where(Math.Min(Arrive, t + 1));
            return Math.Abs(b[0] - a[0]) + Math.Abs(b[1] - a[1]) < 1e-6 ? Face : Math.Atan2(b[1] - a[1], b[0] - a[0]) * 180 / Math.PI;
        }

        static double[] Lerp(double[] a, double[] b, double k) => new[] { a[0] + (b[0] - a[0]) * k, a[1] + (b[1] - a[1]) * k, a[2] + (b[2] - a[2]) * k };
    }

    /// <summary>
    /// The ledger (Docs/LivingWorld_Plan_20261128.md 6.1, 7.2): everyone in the town living their days, as numbers, without bodies.
    /// Time is game seconds from midnight of day 0. Each person has one next moment (arriving, or the end of what they are doing);
    /// at the end of each thing is a fork, where the program chooses the next by rules: the habit for this time of day (its hours
    /// shifted a little each day), unless a need presses (hungry: eat at home or somewhere open; tired: home to sleep; lonely: where
    /// people are), the place is shut, the company at the tavern keeps them, or curiosity takes them somewhere. The choice is scored
    /// and a little seeded noise is added, so a day looks like their day but not the same as yesterday; the same code, seed and
    /// routes give the same days every time (the noise is a hash of the seed, the person and how many forks they have passed).
    /// </summary>
    public sealed partial class LifeWorld
    {
        public const double Day = 86400, Hour = 3600, Minute = 60;
        /// <summary>Being in one place together at least this long is meeting (logged).</summary>
        public const double MeetSeconds = 10 * Minute;

        sealed class Resident
        {
            public int Index;
            public LifeState State;
            public long Forks;
            public double Speed;
            /// <summary>Since when the needs were last brought up to date, and seconds spent with others since.</summary>
            public double Since, Company;
            public double Arrived;
            public bool Present;
            public double Next;
            public bool Gone;
            /// <summary>A purchase to settle at this place once its keeper is there; places refused to them until when.</summary>
            public string ToPay = "";
            public readonly Dictionary<string, double> Refused = new Dictionary<string, double>(StringComparer.Ordinal);
            /// <summary>Leaving because someone they avoid came: the next choice is made for that.</summary>
            public bool Fleeing;
            /// <summary>They have had what they sat down to eat or drink here (LifeTrade: there was something; always without trade).</summary>
            public bool Served;
            /// <summary>The day they last thought things over.</summary>
            public int Thought = int.MinValue;
            /// <summary>Days planned for them (their mind's plan for that day, SetDay) in place of their habit.</summary>
            public readonly Dictionary<long, List<LifeHabitStep>> Days = new Dictionary<long, List<LifeHabitStep>>();
            /// <summary>The building on fire they have gone to with a bucket ("" none), and when their next bucket is thrown (NaN: not yet fetched).</summary>
            public string FireDuty = "";
            public double Bucket = double.NaN;
            /// <summary>The building on fire they have come to watch ("" none), and till when they stay to.</summary>
            public string Watching = "";
            public double WatchUntil;
            /// <summary>Where they stand to look at something newly built or gone (LifeStands; null: nowhere), and till when.</summary>
            public LifeSpot Looking;
            public double LookUntil;
            /// <summary>What they have in hand on a trip, taking goods in (LifeCarry); null: nothing.</summary>
            public LifePile Load;
            /// <summary>Where the god or a rule of his has sent them ("" nowhere), what they do there, till when.</summary>
            public string Sent = "", SentDoing = "";
            public double SentUntil;
            /// <summary>The cart their load goes on ("" their back); the boat they are out at sea in ("" ashore).</summary>
            public string Hauling = "", AtSea = "";
        }

        struct Choice
        {
            public LifePlace Place;
            public LifeSpot Spot;
            public string Doing;
            public LifeWhy Why;
            public double Until;
            public double Score;
        }

        // The town's code, with the world's own copy of its people, places and trades (saved apart: LifeSaving), and what it walks on.
        [LifeNotSaved] readonly LifeTown _town;
        readonly ulong _seed;
        [LifeNotSaved] ILifeRoutes _routes;
        readonly List<Resident> _people = new List<Resident>();
        readonly Dictionary<string, Resident> _byId = new Dictionary<string, Resident>(StringComparer.Ordinal);
        readonly SortedSet<(double Time, int Index)> _queue = new SortedSet<(double, int)>();
        readonly Dictionary<string, List<Resident>> _present = new Dictionary<string, List<Resident>>(StringComparer.Ordinal);
        readonly HashSet<string> _spotsTaken = new HashSet<string>(StringComparer.Ordinal);

        public double Now { get; private set; }
        /// <summary>When the ledger began (everyone was already where their habit had them).</summary>
        public readonly double Start;
        /// <summary>What happened (the town log's; a state keeps the last two days' of it, which the minds are told: LifeSaving).</summary>
        [LifeNotSaved] public readonly List<LifeEvent> Events = new List<LifeEvent>();
        public event Action<LifeEvent> Happened;
        public LifeTown Town => _town;
        public IEnumerable<LifeState> People => _people.Where(r => !r.Gone).Select(r => r.State);

        /// <summary>
        /// Game seconds a second of walking takes: the world's clock runs this many times as fast as the walker's (a body walks at a
        /// walking pace while the clock runs on, Docs/LivingWorld_Plan_20261128.md 18), so a walk on the ledger lasts as long as the
        /// body's on the screen. 1 for a world whose clock is real time.
        /// </summary>
        [LifeNotSaved] public readonly double Pace;

        public LifeWorld(LifeTown town, ulong seed, double start, ILifeRoutes routes = null, double pace = 1)
        {
            // Its own people and places (what it changes in them is its own).
            _town = town.ForWorld();
            town = _town;
            _seed = seed;
            _routes = routes ?? new StraightRoutes();
            Pace = pace;
            Now = Start = start;
            _placeNext = Enumerable.Repeat(double.PositiveInfinity, town.Places.Count).ToArray();
            foreach (var person in town.People.ToList())
                Add(person, start);
            _player = new Resident { Index = 9999, State = new LifeState { Person = new LifePerson { Id = PlayerId, Name = PlayerName } }, Next = double.PositiveInfinity };
            _player.State.Money = 30;
            foreach (var said in town.Skills)
                if (Find(said.Who) is Resident knows)
                {
                    knows.State.Knows[said.Make] = new LifeKnow { Skill = said.Skill, Peak = said.Skill, Day = DayOf(start) };
                    if (said.Skill >= .2 && Craft(said.Make) != null)
                        TakeUp(knows, said.Make);
                }
            Sow(start);
            if (Aging)
                SowLives(start);
            SowGoods();
            SowFresh(start);
            foreach (var r in _people.ToList())
                Begin(r, start);
            WeatherTurns(start);
            if (_town.Animals.Count > 0)
                SowCreatures(start);
            if (_town.Things.Count > 0)
                SowVehicles();
        }

        Resident Add(LifePerson person, double t)
        {
            var r = new Resident { Index = _people.Count, State = new LifeState { Person = person }, Since = t, Next = double.PositiveInfinity };
            r.Speed = 1.15 + .3 * Noise(r, 1);
            r.State.Money = person.Money;
            _people.Add(r);
            _byId[person.Id] = r;
            return r;
        }

        /// <summary>Someone comes to live here now (put in by the player): they begin where their habit or their spot has them.</summary>
        public LifeState Join(LifePerson person)
        {
            if (_byId.ContainsKey(person.Id))
                throw new ArgumentException("already here: " + person.Id);
            if (!_town.People.Contains(person))
                _town.People.Add(person);
            var r = Add(person, Now);
            if (Aging)
            {
                Lives(r, Now);
                Enters(r, Now);
                Chronicled("came", person.Id, "", Tongue.F($"{Name(person.Id)}搬来了镇上。"), Now);
            }
            TradeChanged();
            Begin(r, Now);
            return r.State;
        }

        /// <summary>Someone leaves the town for good (taken away by the player).</summary>
        public void Leave(string id)
        {
            if (!_byId.TryGetValue(id, out var r) || r.Gone)
                return;
            Leave(r, Now);
            if (r.State.Spot.Length > 0)
                _spotsTaken.Remove(r.State.Spot);
            Queue(r, double.PositiveInfinity);
            r.Gone = true;
            TradeChanged();
            CraftsLeft(r, Now);
            _town.People.Remove(r.State.Person);
        }

        /// <summary>
        /// The ways are measured on this from now (the walking mesh came): who is on their way goes on as they set off; the next walk
        /// is by these.
        /// </summary>
        public void UseRoutes(ILifeRoutes routes) => _routes = routes ?? new StraightRoutes();

        public ILifeRoutes Routes => _routes;

        public LifeState StateOf(string id) => _byId.TryGetValue(id, out var r) && !r.Gone ? r.State : null;

        /// <summary>Who is at a place now (arrived, not yet gone).</summary>
        public IEnumerable<LifeState> At(string place) =>
            _present.TryGetValue(place, out var here) ? here.Select(r => r.State) : Enumerable.Empty<LifeState>();

        /// <summary>Lives everyone's life up to this moment, in the order things happen (ties: in the order of the people).</summary>
        public void Advance(double to)
        {
            if (Pending != null)
                throw new InvalidOperationException("a talk is waiting for the minds (Finish it first)");
            if (MindDeeds && _touched.Count > 0)
                Touched();
            // Someone to react first (the minds' FinishReaction): nothing goes on until they have.
            if (_reactions.Count > 0 || _ideas.Count > 0)
                return;
            if (PendingDeed != null)
                throw new InvalidOperationException("a deed is waiting for the referee (FinishDeed it first)");
            // The rules of the god's own ready, and waiting for their hours.
            if (_town.Rules.Code.Length > 0)
                Rules();
            while (_queue.Count > 0)
            {
                var next = _queue.Min;
                if (next.Time > to)
                    break;
                _queue.Remove(next);
                HeatUpTo(next.Time);
                Weather(next.Time);
                MachinesUpTo(next.Time);
                MendUpTo(next.Time);
                TidyUpTo(next.Time);
                EcoUpTo(next.Time);
                Snap(next.Time);
                Now = next.Time;
                if (next.Index < 0)
                {
                    Due(next.Index, Now);
                    // A talk handed to the minds, a deed to the referee: nothing goes on until it is finished (Finish, FinishDeed).
                    if (Waiting)
                        return;
                    continue;
                }
                if (next.Index >= CreaturesFrom)
                {
                    var beast = _creatures[next.Index - CreaturesFrom];
                    beast.Next = double.PositiveInfinity;
                    if (!beast.Gone)
                        CreatureFork(beast, Now);
                    if (Waiting)
                        return;
                    continue;
                }
                var r = _people[next.Index];
                if (r.State.Walking && Now >= r.State.Arrive && !r.Present)
                    ArriveAt(r, Now);
                // In the middle of a talk: they finish it first.
                else if (r.State.Talk != null && r.State.Talk.On(Now) && !r.State.Walking)
                {
                    r.State.Talk.Overdue = r.State.Talk.Stays > 0;
                    Queue(r, r.State.Talk.Time + r.State.Talk.Seconds);
                }
                else
                    Fork(r, Now);
                if (Waiting)
                    return;
            }
            // The days ended on the way are reckoned up even when nothing happened after midnight (trade: a family's purse, a day's living).
            HeatUpTo(to);
            EcoUpTo(to);
            Snap(to);
            Now = Math.Max(Now, to);
        }

        // ── the start ──

        void Begin(Resident r, double t)
        {
            var s = r.State;
            var p = s.Person;
            if (p.Habit.Count == 0)
            {
                // Put somewhere by the player: they stand where they were put.
                s.To = (double[])p.At.Clone();
                s.Face = p.Face;
                s.Doing = "stand";
                s.Why = LifeWhy.Placed;
                s.Until = double.PositiveInfinity;
                return;
            }
            double hour = HourOf(t);
            s.Hunger = .2 + .25 * Noise(r, 2);
            s.Lonely = .2 + .2 * Noise(r, 4);
            var c = HabitChoice(r, t);
            // Asleep: as tired as the rest of the night will mend; awake: by the hours since six.
            s.Tired = c.Doing == "sleep" ? Math.Min(1, (c.Until - t) / Hour / 7.5) : Math.Max(0, Math.Min(.9, (hour - 6) / 16)) + .1 * Noise(r, 3);
            if (c.Spot == null && !c.Place.Inside)
                c.Spot = FreeSpot(r, c.Place, "");
            Settle(r, c, t);
            s.To = Point(r, c);
            s.Face = c.Spot?.Face ?? c.Place.Face;
            s.Walking = false;
            ArriveAt(r, t);
        }

        // ── forks ──

        void Fork(Resident r, double t)
        {
            var s = r.State;
            if (r.AtSea.Length > 0 && StillAtSea(r, t))
                return;
            if (_calls.Count > 0)
                PlayerCallsAt(r, t);
            UpdateNeeds(r, t);
            ++r.Forks;
            var c = Choose(r, t);
            if (r.Fleeing)
            {
                r.Fleeing = false;
                if (c.Place.Id != s.Place)
                    c.Why = LifeWhy.Avoid;
            }
            bool same = r.Present && c.Place.Id == s.Place && (c.Spot?.Id ?? "") == s.Spot;
            if (same)
            {
                // Stays where they are: only what they do and until when changes.
                if (c.Doing != s.Doing || c.Why != s.Why)
                    Emit(new LifeEvent { Kind = LifeEvent.Kinds.Do, Time = t, Person = s.Person.Id, Place = s.Place, Doing = c.Doing, Why = c.Why });
                if (c.Doing != s.Doing)
                    r.Served = false;
                // With a bucket for a fire here, or come to watch it: out of the door.
                if (c.Doing == "water" || c.Doing == "watch")
                    s.Inside = false;
                s.Doing = c.Doing;
                s.Why = c.Why;
                s.Until = Math.Max(c.Until, t + 5 * Minute);
                // Up in the night for what they mean to do in this very house.
                if (c.Why == LifeWhy.Creep && MindDeeds)
                    Turn(_town.Place(s.Place), t + Minute);
                Serve(r, t);
                BringToMend(r, t);
                if (_vehicles.Count > 0 && c.Doing == "work")
                    PutsToSea(r, t);
                if (_creatures.Count > 0 && c.Doing == "feed")
                    Tends(r, _town.Place(s.Place), t);
                // To pay here (not where they were just refused: they do without).
                if (Trading && Charge(_town.Place(s.Place), s.Doing) > 0 && !r.Served && s.Place != s.Person.Home && s.Place != HomeOf(s.Person) && s.Place != s.Person.Work && _town.Place(s.Place)?.Keeper != s.Person.Id
                    && !(r.Refused.TryGetValue(s.Place, out double refused) && refused > t))
                    r.ToPay = s.Place;
                Queue(r, StaysTill(r, t, s.Until));
                return;
            }
            Leave(r, t);
            var from = s.To;
            if (_watches.Count > 0 && r.Present && s.Place != c.Place.Id)
                WatchSees(r, s.Place, t, c.Place.Id);
            Settle(r, c, t);
            var to = Point(r, c);
            var paths = _routes as ILifePaths;
            var way = RoundParked(paths?.Way(from, to), FootRound, paths);
            s.Way = way;
            s.Along = way == null ? null : Lengths(way);
            double walk = (way != null ? s.Along[s.Along.Length - 1] : _routes.Metres(from, to)) / (r.Speed * Walks(r, t) * (HasWeather ? Hurries(r, WeatherAt(t), c.Why) : 1)) * Pace;
            s.Walking = true;
            s.From = from;
            s.To = to;
            s.Leave = t;
            if (HasRides && TakeRide(r, from, to, t, walk, c.Doing, c.Place) is RideWay by)
            {
                walk = by.Arrive - t;
                way = by.Way;
                SetsOffBy(r, by, t);
            }
            s.Arrive = t + walk;
            s.Until = Math.Max(c.Until, s.Arrive + 5 * Minute);
            s.Inside = false;
            var last = way != null && way.Length >= 2 ? way[way.Length - 2] : from;
            s.Face = c.Spot?.Face ?? Math.Atan2(to[1] - last[1], to[0] - last[0]) * 180 / Math.PI;
            Emit(new LifeEvent { Kind = LifeEvent.Kinds.Go, Time = t, Seconds = walk, Person = s.Person.Id, Place = c.Place.Id, Doing = c.Doing, Why = c.Why });
            Queue(r, s.Arrive);
            if (_creatures.Count > 0)
                CreaturesWith(r, t);
        }

        void Settle(Resident r, Choice c, double t)
        {
            var s = r.State;
            if (s.Spot.Length > 0)
                _spotsTaken.Remove(s.Spot);
            s.Place = c.Place.Id;
            s.Spot = c.Spot?.Id ?? "";
            if (s.Spot.Length > 0)
                _spotsTaken.Add(s.Spot);
            s.Doing = c.Doing;
            s.Why = c.Why;
        }

        void ArriveAt(Resident r, double t)
        {
            var s = r.State;
            if (s.Ride.Length > 0)
                GetsDown(r, t);
            s.Walking = false;
            var place = _town.Place(s.Place);
            s.Inside = GoesIn(place, s.Spot, WeatherAt(t), s.Doing);
            r.Present = true;
            r.Arrived = t;
            if (!_present.TryGetValue(s.Place, out var here))
                _present[s.Place] = here = new List<Resident>();
            here.Add(r);
            Emit(new LifeEvent { Kind = LifeEvent.Kinds.Arrive, Time = t, Person = s.Person.Id, Place = s.Place, Doing = s.Doing, Why = s.Why });
            if (_player.Present)
                PlayerSees(r, t);
            Home(r);
            if (_creatures.Count > 0)
            {
                CreaturesNotice(r, t);
                Tends(r, place, t);
            }
            if (_vehicles.Count > 0)
            {
                if (s.Doing == "work")
                    PutsToSea(r, t);
                else if (s.Doing == "refuel")
                    Refuels(r, place, t);
            }
            Serve(r, t);
            BringToMend(r, t);
            // Come out of doors into weather that turned while they walked: they think again in a few minutes.
            double stay = Math.Max(s.Until, t + Minute);
            if (r.Forks > 0 && Exposed(place, s.Doing, WeatherAt(t)) > 0)
                stay = Math.Min(stay, t + 3 * Minute);
            if (r.Load != null || _piles.Count > 0)
                stay = CarryStay(r, place, t, stay);
            Queue(r, StaysTill(r, t, stay));
            Arrived(r, here, t);
        }

        /// <summary>Leaves the place they were at: everyone still there met them for as long as both were there.</summary>
        void Leave(Resident r, double t)
        {
            if (!r.Present)
                return;
            r.Present = false;
            r.Served = false;
            var here = _present[r.State.Place];
            here.Remove(r);
            foreach (var other in here)
            {
                double together = t - Math.Max(r.Arrived, other.Arrived);
                if (together <= 0)
                    continue;
                r.Company += together;
                other.Company += together;
                PassesOn(r, other, r.State.Place, together, t);
                if (together >= MeetSeconds && !(r.State.Doing == "sleep" && other.State.Doing == "sleep"))
                    Emit(new LifeEvent { Kind = LifeEvent.Kinds.Met, Time = t, Seconds = together, Person = r.State.Person.Id, Other = other.State.Person.Id, Place = r.State.Place });
            }
        }

        void UpdateNeeds(Resident r, double t)
        {
            var s = r.State;
            if (DayOf(t - 3 * Hour) != r.Thought)
            {
                if (r.Thought != int.MinValue)
                {
                    Reflect(r, t);
                    ThinksOfWrongs(r, t);
                    MaybeRepair(r, t);
                    MaybeBuild(r, t);
                }
                r.Thought = DayOf(t - 3 * Hour);
            }
            FindsOut(r, t);
            double hours = Math.Max(0, t - r.Since) / Hour;
            bool sleeping = s.Doing == "sleep" && !s.Walking;
            double social = s.Person.Trait("social");
            var rules = _town.Rules;
            s.Hunger += hours / 6.5 * (sleeping ? .3 : 1) * rules[LifeRules.Hungers];
            if (!s.Walking && (s.Doing == "eat" || s.Doing == "drink" && s.Hunger > .5) && t - r.Arrived >= 20 * Minute && (r.Served || !Trading))
            {
                s.Hunger = s.Doing == "eat" ? 0 : s.Hunger * .5;
                s.Fasted *= s.Doing == "eat" ? 0 : .5;
            }
            // Going hungry (nothing to eat, nothing to buy it with): it tells on the temper.
            if (Trading && s.Hunger > 1 && !sleeping)
                s.Mood = Math.Max(-1, s.Mood - hours * .08);
            s.Tired = sleeping ? s.Tired - hours / 6.5 : s.Tired + hours / 16 * (s.Doing == "work" ? 1.15 : 1) * rules[LifeRules.Tires];
            if (!sleeping)
                s.Lonely += hours / 9 * (.5 + social) * rules[LifeRules.Lonely];
            s.Lonely -= r.Company / Hour * 1.2;
            r.Company = 0;
            Chill(r, t, hours, sleeping);
            Mending(r, hours);
            // What tells on their strength, reckoned at night (LifeHealth); an hour of theirs is as much work as their age and strength let it be.
            double full = hours;
            if (Aging)
            {
                s.Fasted += hours;
                s.Starved += Math.Min(hours, Math.Max(0, s.Fasted - StarvesAfter));
                s.Chilled += s.Cold > 1 ? hours : 0;
                s.Wetted += s.Soaked > .6 ? hours : 0;
                s.Spent += s.Tired > 1.2 && !sleeping ? hours : 0;
                hours *= Works(r, t);
                if (s.Doing == "forage" && !s.Walking)
                    Forages(r, full, t);
                if (s.Doing == "heal" && !s.Walking && full > .3)
                    Treats(r, t);
            }
            // Working at a building site (theirs, or hired for it): the house goes up (M6).
            if (s.Doing == "work" && !s.Walking && _sites.Count > 0)
                Builds(r, hours, t);
            if (s.Doing == "work" && !s.Walking && s.Place == s.Person.Work && (_things.Count == 0 || Idle(r) == null))
            {
                // A hired hand by the hour out of the employer's purse; an apprentice learns, unpaid; who makes and sells earns by
                // selling; anyone else by the hour, as before.
                if (s.Employer.Length > 0)
                {
                    PaidByEmployer(r, hours);
                    if (_byId.TryGetValue(s.Employer, out var boss) && !boss.Gone)
                        WorksFor(r, boss, hours, t, false);
                }
                else if (s.Master.Length > 0)
                {
                    if (_byId.TryGetValue(s.Master, out var master) && !master.Gone)
                        WorksFor(r, master, hours, t, true);
                }
                else if (Trades(s.Person))
                    Make(r, hours, t);
                else if (Paid(s.Person, t) && !PaidByKeeper(r, (WageOf(s.Person) - s.Person.Cost) * hours))
                    s.Money = Math.Max(0, s.Money + (WageOf(s.Person) - s.Person.Cost) * hours);
            }
            hours = full;
            if (s.Doing == "tinker" && !s.Walking)
                Tinkered(r, hours, t);
            if (s.Why == LifeWhy.Lamp && !s.Walking)
                s.LitDay = DayOf(t);
            double cools = hours * .06 * rules[LifeRules.TempersCool];
            s.Mood = s.Mood > 0 ? Math.Max(0, s.Mood - cools) : Math.Min(0, s.Mood + cools);
            s.Hunger = Clamp(s.Hunger);
            s.Tired = Clamp(s.Tired);
            s.Lonely = Clamp(s.Lonely);
            r.Since = t;
        }

        static double[] Lengths(double[][] way)
        {
            var along = new double[way.Length];
            for (int i = 1; i < way.Length; ++i)
            {
                double x = way[i][0] - way[i - 1][0], y = way[i][1] - way[i - 1][1], z = way[i][2] - way[i - 1][2];
                along[i] = along[i - 1] + Math.Sqrt(x * x + y * y + z * z);
            }
            return along;
        }

        static double Clamp(double v) => Math.Max(0, Math.Min(1.5, v));

        // ── choosing ──

        Choice Choose(Resident r, double t)
        {
            var s = r.State;
            var p = s.Person;
            // At a fire with a bucket, while it burns; else watching it a while, as near as is safe.
            if (FireDuty(r, t) is Choice duty)
                return duty;
            if (FireWatch(r, t) is Choice watch)
                return watch;
            if (LookChoice(r, t) is Choice look)
                return look;
            // Sent somewhere by the god or a rule of his: there, till the time is up.
            if (r.Sent.Length > 0)
            {
                if (t < r.SentUntil && _town.Place(r.Sent) is LifePlace sent && !sent.Gone)
                    return new Choice { Place = sent, Doing = r.SentDoing, Why = LifeWhy.Sent, Until = r.SentUntil };
                r.Sent = "";
            }
            // Ill: at home (or where they stay while theirs is not fit to live in), resting or asleep, until well (M6).
            if (UsesAny)
                Treat(r, t);
            if (Sick(r, t) && p.Home.Length > 0 && _town.Place(HomeOf(p)) is LifePlace sickbed)
                return SickMeal(r, sickbed, t, out var inBed) ? inBed : new Choice { Place = sickbed, Doing = HourOf(t) >= 21 || HourOf(t) < 6 ? "sleep" : "rest", Why = LifeWhy.Habit, Until = Math.Min(_sickUntil[p.Id], t + 2 * Hour) };
            // A child's day is its own (LifeAges); burying someone they were close to goes before the day's work.
            if (Small(r))
                return ChildChoice(r, t);
            var burial = FuneralOf(r, t);
            if (burial != null && t >= burial.From - 25 * Minute && _town.Place(burial.Place) is LifePlace grave)
                return new Choice { Place = grave, Doing = "mourn", Why = LifeWhy.Mourn, Until = burial.Until };
            // Goods to take in: on with a load, or one taken up (LifeCarry).
            if ((r.Load != null || _piles.Count > 0) && CarryChoice(r, t) is Choice carry)
                return carry;
            var habit = HabitChoice(r, t);
            if (NurseChoice(r, t, habit, out var nurse))
                return nurse;
            if (habit.Doing == "tinker")
                PlannedTinker(r, t, ref habit);
            // A meal in the habit eaten not long after another: they sit a while there instead.
            if (habit.Doing == "eat" && s.Hunger < .35)
                habit.Doing = "rest";
            // What they work with broken: off to have it mended, or no work (LifeThings).
            if (habit.Doing == "work" && _things.Count > 0 && Unable(r, t, ref habit) is Choice mend)
                return mend;
            var options = new List<Choice>();
            string doing = habit.Doing;
            bool free = doing == "" || doing == "rest" || doing == "free" || doing == "walk" || doing == "chat" || doing == "home";
            bool work = doing == "work";
            bool sleep = doing == "sleep";
            double hour = HourOf(t);
            bool awake = hour >= 6.5 && hour < 23;
            var weather = WeatherAt(t);

            // The habit, unless the place is shut to them (opening within half an hour is open: by the time they are there it is).
            if (habit.Place.OpenAt(hour) || habit.Place.OpenAt((hour + .5) % 24) || !habit.Place.Gone && (habit.Place.Keeper == p.Id || habit.Place.Id == p.Home || habit.Place.Id == p.Work))
                options.Add(With(habit, 1));
            else if (p.Home.Length > 0)
            {
                var home = _town.Place(p.Home);
                options.Add(new Choice { Place = home, Doing = "rest", Why = LifeWhy.Closed, Until = habit.Until, Score = .9 });
                free = true;
            }

            // Too hard up for the habit's meal or drink out, with a tab there already: eats at home, or just rests.
            if ((doing == "eat" || doing == "drink") && options.Count > 0 && options[0].Why == LifeWhy.Habit && s.Short > .6 && habit.Place.Keeper.Length > 0 && habit.Place.Keeper != p.Id && habit.Place.Id != p.Work && p.Home.Length > 0
                && Owes(p.Id, habit.Place.Keeper) >= 10)
            {
                options[0] = With(options[0], options[0].Score - .6 * s.Short);
                options.Add(new Choice { Place = _town.Place(p.Home), Doing = doing == "eat" ? "eat" : "rest", Why = LifeWhy.Broke, Until = habit.Until, Score = .75 });
            }

            // Hungry: eat at home or somewhere that feeds people and is open now.
            if (s.Hunger > .7 && doing != "eat" && !sleep)
            {
                double score = (s.Hunger - .55) * 2.5 * (work ? .5 : 1);
                // Whoever keeps or works at a place that feeds people eats there when they are there.
                var here = r.Present ? _town.Place(s.Place) : null;
                bool ownFood = here != null && Feeds(here) && (here.Keeper == p.Id || here.Id == p.Work);
                foreach (var place in ownFood ? new[] { here } : Feeding(p, hour))
                {
                    bool own = place.Id == p.Home;
                    double minutes = own ? 35 : 50;
                    options.Add(new Choice
                    {
                        Place = place, Doing = "eat", Why = LifeWhy.Hungry, Until = t + (minutes + 20 * Noise(r, 10)) * Minute,
                        // Eating out costs: the hard up eat at home.
                        Score = score - Far(s.To, place) + (own ? 0 : .08 * Math.Min(5, Here(place.Id)) - .6 * s.Short),
                    });
                }
            }

            if (Trading)
                Provide(r, t, options, habit, free, awake, sleep);
            Forage(r, t, options, awake, sleep);

            Warm(r, t, options, free, awake);
            Fetch(r, t, options, free, awake);
            Mend(r, t, options, free, work, awake);
            Tend(r, t, options, free, awake);
            Refuel(r, t, options, free);
            UsefulChoices(r, t, options, free, awake);
            Tinker(r, t, options, free, work, awake);

            // Tired: home to sleep, for as long as it takes.
            if (s.Tired > 1.1 && !sleep && p.Home.Length > 0)
                options.Add(new Choice
                {
                    Place = _town.Place(HomeOf(p)), Doing = "sleep", Why = LifeWhy.Tired, Until = t + Math.Min(2.5, Math.Max(1, (s.Tired - .6) * 6.5)) * Hour,
                    Score = (s.Tired - 1) * 4,
                });

            // Lonely in free time: where people are.
            if (s.Lonely > .55 && free && awake)
            {
                double social = p.Trait("social");
                foreach (var place in _town.Places.Where(pl => Social(pl) && pl.OpenAt(hour)))
                    options.Add(new Choice
                    {
                        Place = place, Doing = place.Kind == "tavern" && s.Short < .4 ? "drink" : "chat", Why = LifeWhy.Lonely,
                        Until = t + (30 + 50 * Noise(r, 20)) * Minute,
                        Score = (s.Lonely - .45) * 2 * (.5 + social) + .12 * Math.Min(5, Here(place.Id)) - Far(s.To, place),
                    });
            }

            // Curious in free time: somewhere for a while, just to see (not in the wet).
            if (free && awake && hour < 21.5 && !weather.Wet && Noise(r, 30) < .35 * p.Trait("curious"))
            {
                var open = _town.Places.Where(pl => Public(pl) && pl.OpenAt(hour) && pl.Id != s.Place).ToList();
                if (open.Count > 0)
                {
                    var place = open[(int)(Noise(r, 31) * open.Count) % open.Count];
                    options.Add(new Choice { Place = place, Doing = "walk", Why = LifeWhy.Wander, Until = t + (20 + 25 * Noise(r, 32)) * Minute, Score = .85 + .4 * p.Trait("curious") });
                }
            }

            // Bedtime with company at the tavern: the sociable stay a little longer.
            if (sleep && r.Present && _town.Place(s.Place)?.Kind == "tavern" && Here(s.Place) >= 3 && s.Tired < .85)
                options.Add(new Choice
                {
                    Place = _town.Place(s.Place), Spot = _town.Spot(s.Spot), Doing = "drink", Why = LifeWhy.Late,
                    Until = t + (20 + 40 * Noise(r, 40)) * Minute, Score = .5 + .8 * p.Trait("social"),
                });

            Social(r, t, options, habit, free && !sleep, awake);
            CreepChoice(r, t, options, free && !sleep);
            Shelter(r, t, options, habit, weather);
            if (options.Count == 0)
                options.Add(With(habit, 1));
            AwayFromFire(r, options, t);
            for (int i = 0; i < options.Count; ++i)
            {
                var o = options[i];
                o.Score -= Kept(r, o.Place, t) + Exposed(o.Place, o.Doing, weather, r, p.Home) + DarkFear(o.Place, t, r);
                options[i] = o;
            }
            Choice best = default;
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
            // Time out of the habit is short: company and curiosity fill free time up to the habit's next step; a meal is eaten
            // whole (its own length), whatever the habit says next.
            if (best.Why == LifeWhy.Lonely || best.Why == LifeWhy.Wander || best.Why == LifeWhy.Late || best.Why == LifeWhy.Upset)
                best.Until = Math.Min(best.Until, Math.Max(habit.Until, t + 10 * Minute) + (best.Why == LifeWhy.Late ? Hour : 0));
            // A long stretch of the same thing has forks in it too, so a need can come up in the middle of it: about every hour of
            // free time, every two of work; sleep is not broken.
            else if (best.Why != LifeWhy.Hungry && best.Doing != "sleep")
                best.Until = Math.Min(best.Until, t + (free ? 45 + 30 * Noise(r, 70) : 110 + 20 * Noise(r, 70)) * Minute);
            if (best.Doing == "sleep")
                best.Until = Math.Min(best.Until, UpAtNight(r, t));
            if (burial != null && t < burial.From - 25 * Minute)
                best.Until = Math.Min(best.Until, burial.From - 25 * Minute);
            // Somewhere new: a free spot there, if it has any. Staying on in the same place: where they already stand.
            if (best.Spot == null && best.Place != null)
                best.Spot = r.Present && best.Place.Id == s.Place ? _town.Spot(s.Spot) : best.Place.Inside ? null : FreeSpot(r, best.Place, s.Spot);
            return best;
        }

        static Choice With(Choice c, double score)
        {
            c.Score = score;
            return c;
        }

        /// <summary>The habit's step for this moment and when it ends: each step starts at its hour shifted by up to about 20 minutes
        /// (less for the diligent), differently each day.</summary>
        Choice HabitChoice(Resident r, double t)
        {
            var p = r.State.Person;
            long day = (long)Math.Floor(t / Day);
            double sigma = 20 * Minute * (1.2 - p.Trait("diligent"));
            double start = double.NegativeInfinity, next = double.PositiveInfinity;
            var step = p.Habit[p.Habit.Count - 1];
            for (long d = day - 1; d <= day + 1; ++d)
            {
                // A day their mind planned goes by that plan; any other by their habit (on a day of rest, its day of rest).
                var steps = r.Days.TryGetValue(d, out var planned) ? planned : HabitOn(p, d);
                for (int i = 0; i < steps.Count; ++i)
                {
                    double at = d * Day + steps[i].From * Hour + (Hash(r.Index, d, i, 7) * 2 - 1) * sigma;
                    if (at <= t && at > start)
                    {
                        start = at;
                        step = steps[i];
                    }
                    else if (at > t && at < next)
                        next = at;
                }
            }
            var c = new Choice { Doing = step.Doing, Why = LifeWhy.Habit, Until = next };
            string at2 = step.At == "home" ? HomeOf(p) : step.At == "work" ? p.Work : step.At;
            var spot = _town.Spot(at2);
            c.Spot = spot;
            c.Place = spot != null ? _town.Place(spot.Place) : _town.Place(at2);
            if (spot != null && _spotsTaken.Contains(spot.Id) && r.State.Spot != spot.Id)
                c.Spot = null;
            // A step at a work they no longer have (or anywhere there is no longer): at home, resting, or somewhere they can be.
            if (c.Place == null)
            {
                c.Place = _town.Place(HomeOf(p)) ?? Shelter(r.State.To) ?? _town.Places.First();
                c.Spot = null;
                if (c.Doing == "work")
                    c.Doing = "rest";
            }
            return c;
        }

        IEnumerable<LifePlace> Feeding(LifePerson p, double hour)
        {
            if (p.Home.Length > 0 && (!Trading || Meals(p.Home) >= 1))
                yield return _town.Place(p.Home);
            var r = _byId[p.Id];
            foreach (var place in _town.Places)
                if ((Feeds(place) || Trading && SellsFood(place)) && place.OpenAt(hour) && place.Id != p.Home && !(r.Refused.TryGetValue(place.Id, out double until) && until > Now) && HasFor(place, "eat"))
                    yield return place;
        }

        static bool Feeds(LifePlace p) => p.Kind == "tavern" || p.Kind == "food" || p.Kind == "bakery";

        static bool Social(LifePlace p) => p.Kind == "tavern" || p.Kind == "square" || p.Kind == "market" || p.Kind == "quay";
        static bool Public(LifePlace p) => Social(p) || p.Kind == "church" || p.Kind == "shop" || p.Kind == "view" || p.Kind == "yard";

        /// <summary>How much farther is worse, as score: a kilometre is 1.</summary>
        double Far(double[] from, LifePlace place) => _routes.Metres(from, place.At) / 1000;

        int Here(string place) => _present.TryGetValue(place, out var here) ? here.Count : 0;

        LifeSpot FreeSpot(Resident r, LifePlace place, string mine)
        {
            var free = _town.Spots.Where(s => s.Place == place.Id && (!_spotsTaken.Contains(s.Id) || s.Id == mine)).ToList();
            if (free.Count == 0)
                return null;
            if (free.Any(s => s.Id == mine))
                return free.First(s => s.Id == mine);
            return free[(int)(Noise(r, 50) * free.Count) % free.Count];
        }

        /// <summary>Where they will stand: the spot, or for a place without a free spot, around its point (inside: the door).</summary>
        double[] Point(Resident r, Choice c)
        {
            if (c.Spot != null)
                return (double[])c.Spot.At.Clone();
            var at = (double[])c.Place.At.Clone();
            if (c.Place.Inside)
                return at;
            double angle = Hash(r.Index, (long)r.Forks, 0, 60) * Math.PI * 2, reach = .8 + 1.2 * Hash(r.Index, (long)r.Forks, 0, 61);
            at[0] += Math.Cos(angle) * reach;
            at[1] += Math.Sin(angle) * reach;
            return at;
        }

        void Queue(Resident r, double time)
        {
            // The player's next thing is the player's (LifePlayer).
            if (r == _player)
                return;
            if (!double.IsInfinity(r.Next))
                _queue.Remove((r.Next, r.Index));
            r.Next = time;
            if (!double.IsInfinity(time))
                _queue.Add((time, r.Index));
        }

        void Emit(LifeEvent e)
        {
            Events.Add(e);
            // What the player was in, saw, or was woken by (LifePlayer).
            if (e.Kind == LifeEvent.Kinds.Talk && e.Talk != null && (_player.Present || e.Talk.A == PlayerId || e.Talk.B == PlayerId))
                PlayerSaw(e.Talk);
            ComesOf(e);
            Happened?.Invoke(e);
        }

        public static double HourOf(double t) => (t % Day + Day) % Day / Hour;
        public static int DayOf(double t) => (int)Math.Floor(t / Day);

        // ── seeded noise: the same seed, person and fork always give the same number ──

        double Noise(Resident r, int salt) => Hash(r.Index, r.Forks, salt, 0);

        double Hash(int person, long a, long b, int salt)
        {
            ulong x = _seed ^ 0x9E3779B97F4A7C15UL;
            x = Mix(x + (ulong)person * 0xBF58476D1CE4E5B9UL);
            x = Mix(x + (ulong)a * 0x94D049BB133111EBUL);
            x = Mix(x + (ulong)b * 0x2545F4914F6CDD1DUL);
            x = Mix(x + (ulong)salt);
            return (x >> 11) * (1.0 / (1UL << 53));
        }

        static ulong Mix(ulong z)
        {
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }
}
