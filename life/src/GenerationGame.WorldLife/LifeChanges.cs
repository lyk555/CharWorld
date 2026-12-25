using System;
using System.Collections.Generic;
using System.Linq;

namespace GenerationGame.WorldLife
{
    public sealed partial class LifeWorld
    {
        /// <summary>
        /// The town's code changed while the world lives (Docs/WorldSave_Plan_20261211.md 9): the player put someone in or took them away,
        /// the residents' agent wrote, a way into a building was found. The world takes it from now; its past stays as it was.
        /// What the code says someone or somewhere is (their day, their nature, how they talk; a place's ways in, its hours, where it is)
        /// is the code's; what the world made of them (money, ties, a home moved to by marrying, a shop passed on, who keeps it) is the
        /// world's. Someone new in the code comes to live here now; someone the code no longer has leaves (those the world brought in
        /// itself, a newcomer, stay); a place the code no longer has is shut for good and whoever is there goes elsewhere (what the
        /// world made itself, a house built, stays). The rest of the town (spots, plots, goods, the calendar and the weather it may
        /// have) is the code's from now. A line for each change.
        /// </summary>
        public List<string> TakeTown(LifeTown code)
        {
            var said = new List<string>();
            var fresh = code.ForWorld();
            // (What is new here begins with what the code gives it, as on the first day: food in a new house, goods in a new shop.)
            var newPlaces = new HashSet<string>(StringComparer.Ordinal);
            var newPeople = new HashSet<string>(StringComparer.Ordinal);
            // The rest of the town: the code's.
            _town.Spots = code.Spots;
            _town.Kinds = code.Kinds;
            _town.About = code.About;
            _town.Upkeep = code.Upkeep;
            _town.Bonds = code.Bonds;
            _town.Debts = code.Debts;
            _town.Knows = code.Knows;
            _town.Plans = code.Plans;
            _town.Left = code.Left;
            _town.Climate = code.Climate;
            _town.Calendar = code.Calendar;
            _town.Plots = code.Plots;
            _town.WaysInto = code.WaysInto;
            _town.Streams = code.Streams;
            _built.Clear();
            if (!ReferenceEquals(_town.Rules, code.Rules))
                TakeRules(code.Rules);
            _town.HousePrefix = code.HousePrefix;
            _town.Goods = code.Goods;
            _town.Makes = code.Makes;
            _town.Ship = code.Ship;
            _town.Larders = code.Larders;
            _goodsById = null;
            _fuelLooked = false;
            _restHabits.Clear();

            // Places: new ones come; those gone from the code shut; the rest are as the code says, kept by whom the world says.
            foreach (var place in fresh.Places)
            {
                var mine = _town.Place(place.Id);
                if (mine == null)
                {
                    AddPlace(place);
                    place.OfTheWorld = false;
                    newPlaces.Add(place.Id);
                    said.Add("a place: " + place.Id);
                    continue;
                }
                // Who keeps it: the code's if the code changed it since the world last took it, else the world's (a shop passed on).
                string keeper = Merged(mine.Keeper, mine.CodeKeeper, place.Keeper);
                mine.CodeKeeper = place.Keeper;
                bool changed = mine.Name != place.Name || mine.Kind != place.Kind || !Same(mine.At, place.At) || !Same(mine.Open, place.Open) || mine.Inside != place.Inside
                               || mine.Building != place.Building || mine.Ways.Count != place.Ways.Count || mine.Ways.Zip(place.Ways, (a, b) => !Same(a.Outside, b.Outside) || !Same(a.Inside, b.Inside)).Any(x => x);
                mine.Name = place.Name;
                mine.Kind = place.Kind;
                mine.At = place.At;
                mine.Face = place.Face;
                mine.Open = place.Open;
                mine.Inside = place.Inside;
                mine.Shelter = place.Shelter;
                mine.Heat = place.Heat;
                mine.Building = place.Building;
                mine.HasAt = place.HasAt;
                mine.Given = place.Given;
                mine.Ways = place.Ways;
                mine.Keeper = keeper;
                mine.Gone = false;
                if (changed)
                    said.Add("as the code has it now: " + place.Id);
            }
            var codePlaces = new HashSet<string>(fresh.Places.Select(p => p.Id), StringComparer.Ordinal);
            foreach (var mine in _town.Places.Where(p => !p.OfTheWorld && !p.Gone && !codePlaces.Contains(p.Id)).ToList())
            {
                mine.Gone = true;
                // Whoever is there goes now (they choose again: it is shut).
                if (_present.TryGetValue(mine.Id, out var here))
                    foreach (var r in here.ToList())
                        Queue(r, Now);
                said.Add("shut for good: " + mine.Id);
            }

            // People: new ones come to live here; those gone from the code (not the world's own) leave; the rest are as the code says.
            foreach (var person in fresh.People)
            {
                if (!_byId.TryGetValue(person.Id, out var r) || r.Gone)
                {
                    // Someone who left, in the code again: they come back, as who they were (their ties, what they remember).
                    if (r != null)
                    {
                        // (The dead stay dead, whatever the code says.)
                        if (_died.Any(d => d.Who == person.Id))
                            continue;
                        Return(r, person);
                        Joined?.Invoke(person.Id);
                        said.Add("came back: " + person.Id);
                        continue;
                    }
                    Join(person);
                    newPeople.Add(person.Id);
                    Joined?.Invoke(person.Id);
                    said.Add("came to live here: " + person.Id);
                    continue;
                }
                var mine = r.State.Person;
                bool stood = mine.Habit.Count == 0, moved = !Same(mine.At, person.At) || mine.Face != person.Face;
                bool changed = mine.Name != person.Name || mine.Code != person.Code || !mine.Habit.SequenceEqual(person.Habit, HabitSame.Instance)
                               || !mine.Nature.SequenceEqual(person.Nature) || mine.About != person.About || mine.Voice != person.Voice || mine.Wants != person.Wants
                               || mine.Never != person.Never || !Same(mine.At, person.At);
                mine.Name = person.Name;
                TakeLook(mine, person);
                mine.Nature = person.Nature;
                mine.About = person.About;
                mine.Voice = person.Voice;
                mine.Wants = person.Wants;
                mine.Never = person.Never;
                mine.At = person.At;
                mine.HasAt = person.HasAt;
                mine.Face = person.Face;
                mine.Placed = person.Placed;
                mine.Dress = person.Dress;
                mine.Cost = person.Cost;
                // Home, work and wage: the code's if the code changed them since the world last took it (a house pulled down and
                // its people moved, someone set to other work), else the world's (a wedding moved them, they were hired).
                string home = Merged(mine.Home, mine.CodeHome, person.Home), work = Merged(mine.Work, mine.CodeWork, person.Work);
                double wage = mine.CodeWage.HasValue && mine.CodeWage.Value != person.Wage ? person.Wage : mine.Wage;
                changed |= home != mine.Home || work != mine.Work || wage != mine.Wage;
                mine.Home = home;
                mine.Work = work;
                mine.Wage = wage;
                mine.CodeHome = person.Home;
                mine.CodeWork = person.Work;
                mine.CodeWage = person.Wage;
                if (changed)
                    said.Add("as the code has them now: " + person.Id);
                // Who only stood there and has a day now goes about it from here; who only stands is where they are put.
                if (stood && mine.Habit.Count > 0)
                    Queue(r, Now);
                else if (mine.Habit.Count == 0 && (!stood || moved))
                    Begin(r, Now);
            }
            // Someone the world brought in itself (a newcomer) whose look the god changed.
            foreach (var look in code.Looks)
                if (_byId.TryGetValue(look.Key, out var own) && own.State.Person.OfTheWorld)
                    own.State.Person.Code = look.Value;
            var codePeople = new HashSet<string>(fresh.People.Select(p => p.Id), StringComparer.Ordinal);
            foreach (var r in _people.Where(r => !r.Gone && !r.State.Person.OfTheWorld && !codePeople.Contains(r.State.Person.Id)).ToList())
            {
                Leave(r.State.Person.Id);
                said.Add("left: " + r.State.Person.Id);
            }

            // Whose home or work is gone (shut for good, or no place now): with their spouse if they have one with a home; else at the
            // home the code gives them, if that stands; else for now somewhere one can spend the night (a tavern, a church), until the
            // code gives them a home. No work, until it gives them some.
            foreach (var r in _people.Where(r => !r.Gone && r.State.Person.Habit.Count > 0))
            {
                var p = r.State.Person;
                if (p.Home.Length > 0 && !(_town.Place(p.Home) is LifePlace home && !home.Gone))
                {
                    var spouse = r.State.Spouse.Length > 0 ? StateOf(r.State.Spouse) : null;
                    string with = spouse != null && _town.Place(spouse.Person.Home) is LifePlace theirs && !theirs.Gone ? theirs.Id : null;
                    // (Or the home the code gives them, when the world had moved them elsewhere, that being gone.)
                    string own = p.CodeHome != null && p.CodeHome != p.Home && _town.Place(p.CodeHome) is LifePlace given && !given.Gone ? given.Id : null;
                    string was = p.Home;
                    p.Home = with ?? own ?? Shelter(_town.Place(was)?.At ?? r.State.To)?.Id ?? "";
                    said.Add($"home gone: {p.Id} ({was}) now {(with != null ? "with their spouse at " : own != null ? "at their own home " : "for the night at ")}{p.Home}");
                }
                if (p.Work.Length > 0 && !(_town.Place(p.Work) is LifePlace job && !job.Gone))
                {
                    said.Add($"work gone: {p.Id} ({p.Work})");
                    p.Work = "";
                }
            }

            // Trades: what each sells, buys and keeps as the code says; who keeps the shop, as the world has it.
            foreach (var trade in fresh.Trades)
            {
                var mine = _town.Trades.FirstOrDefault(t => (t.CodeWho ?? t.Who) == trade.Who);
                if (mine == null)
                    _town.Trades.Add(trade);
                else
                {
                    mine.Sells = trade.Sells;
                    mine.Buys = trade.Buys;
                    mine.Keep = trade.Keep;
                    mine.Who = Merged(mine.Who, mine.CodeWho, trade.Who);
                    mine.CodeWho = trade.Who;
                }
            }
            SowGoods(newPlaces, newPeople);
            TradeChanged();
            TakeAnimals(code, said);
            _town.Skills = code.Skills;
            _town.NatureCode = code.NatureCode;
            _town.GroundsSaid = code.GroundsSaid;
            _groundOf = null;
            _built.Clear();
            LayMade();
            _town.Ages = code.Ages;
            _town.IllnessesSaid = code.IllnessesSaid;
            _town.Healers = code.Healers;
            _town.BoysNames = code.BoysNames;
            _town.GirlsNames = code.GirlsNames;
            _illnesses = null;
            LivesBegin(code);
            return said;
        }

        // The code's value if the code changed it since the world last took it (`was`; null: not known, the world's stays), else the world's.
        static string Merged(string world, string was, string code) => was != null && code != was ? code : world;

        /// <summary>
        /// Somewhere one can spend the night without a home: a tavern, else a church, else any place indoors open to people, the
        /// nearest to `near`; null when the town has none.
        /// </summary>
        LifePlace Shelter(double[] near)
        {
            double Far(LifePlace p) => near == null ? 0 : (p.At[0] - near[0]) * (p.At[0] - near[0]) + (p.At[1] - near[1]) * (p.At[1] - near[1]);
            int Rank(LifePlace p) => p.Kind == "tavern" ? 0 : p.Kind == "church" ? 1 : 2;
            return _town.Places.Where(p => !p.Gone && (p.Kind == "tavern" || p.Kind == "church" || p.Inside && Public(p)))
                .OrderBy(Rank).ThenBy(Far).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault();
        }

        // How someone looks and spends their days: the code's, but where the world has changed it (they grew up, took a shop over) and the code has not since.
        static void TakeLook(LifePerson mine, LifePerson person)
        {
            if (mine.CodeLook == null || mine.CodeLook != person.Code)
            {
                mine.Code = person.Code;
                mine.Kind = person.Kind;
                mine.Variant = person.Variant;
                mine.Who = person.Who;
                mine.CodeLook = null;
            }
            if (mine.CodeHabit == null || !mine.CodeHabit.SequenceEqual(person.Habit, HabitSame.Instance))
            {
                mine.Habit = person.Habit;
                mine.CodeHabit = null;
            }
        }

        // Someone who left comes back to live here now (the code has them again): the one they were, as the code says they are now.
        void Return(Resident r, LifePerson person)
        {
            var mine = r.State.Person;
            mine.Name = person.Name;
            TakeLook(mine, person);
            mine.Nature = person.Nature;
            mine.About = person.About;
            mine.Voice = person.Voice;
            mine.Wants = person.Wants;
            mine.Never = person.Never;
            mine.At = person.At;
            mine.HasAt = person.HasAt;
            mine.Face = person.Face;
            mine.Placed = person.Placed;
            mine.Dress = person.Dress;
            mine.Cost = person.Cost;
            mine.Home = person.Home;
            mine.Work = person.Work;
            mine.Wage = person.Wage;
            mine.CodeHome = person.Home;
            mine.CodeWork = person.Work;
            mine.CodeWage = person.Wage;
            if (!_town.People.Contains(mine))
                _town.People.Add(mine);
            r.Gone = false;
            r.Present = false;
            r.Since = Now;
            r.Company = 0;
            TradeChanged();
            Begin(r, Now);
        }

        // (To the millimetre: the code writes where someone was put rounded so.)
        static bool Same(double[] a, double[] b) => a == null ? b == null : b != null && a.Length == b.Length && a.Zip(b, (x, y) => Math.Abs(x - y) < 1e-3).All(x => x);

        sealed class HabitSame : IEqualityComparer<LifeHabitStep>
        {
            public static readonly HabitSame Instance = new HabitSame();
            public bool Equals(LifeHabitStep a, LifeHabitStep b) => a.From == b.From && a.At == b.At && a.Doing == b.Doing;
            public int GetHashCode(LifeHabitStep s) => s.From.GetHashCode();
        }
    }
}
