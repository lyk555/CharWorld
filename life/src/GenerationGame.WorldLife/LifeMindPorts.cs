using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// What a resident's mind may change in the world (Docs/SocialSim_Architecture_20261204.md 3, 4): the plan of a day in place of
    /// their habit, and which way they lean toward someone. The world keeps the rest: how far a leaning moves them (a little a night),
    /// where they can go, what they can do. Nothing here asks a model; WorldMind does that and hands the answers in.
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>
        /// A day made of the usual one and some changes to it, each from an hour to another (`To`; NaN: until the next step): between
        /// them the change, after its end the usual step in force then, the rest of the day as usual.
        /// </summary>
        public static List<LifeHabitStep> Overlay(IReadOnlyList<LifeHabitStep> usual, IEnumerable<(LifeHabitStep Step, double To)> changes)
        {
            var list = changes.Where(c => !double.IsNaN(c.Step.From)).OrderBy(c => c.Step.From).ToList();
            var day = usual.Select(s => new LifeHabitStep { From = s.From, At = s.At, Doing = s.Doing }).ToList();
            foreach (var (step, to) in list)
            {
                double from = step.From, until = double.IsNaN(to) || to <= from ? from + 1e-6 : to;
                // What the usual day would be doing when the change ends: it takes up again there.
                var after = usual.LastOrDefault(s => s.From <= until);
                day.RemoveAll(s => s.From >= from - 1e-6 && s.From < until);
                day.Add(new LifeHabitStep { From = from, At = step.At, Doing = step.Doing });
                if (!double.IsNaN(to) && to > from && to < 24 && after != null && !list.Any(c => Math.Abs(c.Step.From - to) < 1e-6) && !day.Any(s => Math.Abs(s.From - to) < 1e-6))
                    day.Add(new LifeHabitStep { From = to, At = after.At, Doing = after.Doing });
            }
            return day.OrderBy(s => s.From).ToList();
        }

        /// <summary>What a habit or a planned day may have someone doing.</summary>
        public static readonly IReadOnlyList<string> Doings = new[] { "work", "rest", "eat", "drink", "sleep", "chat", "walk", "pray", "shop", "tinker" };

        /// <summary>How far one night's leaning moves how close someone feels to another (the world's, not the mind's: 4.1).</summary>
        public const double RegardStep = .05;

        /// <summary>
        /// Someone's day (0 the first) goes by these steps instead of their habit. Each step's place is "home", "work", a place or a spot;
        /// what they do is one of Doings; hours from 0 to 24. A step that names nothing is left out, and said in `left`. The steps are
        /// taken in the order of their hours; a plan that starts more than an hour after the habit's first step is begun by the habit, and one that does not end in sleep is finished by it from where it stops. Nothing is set (and false) for someone without a habit (put somewhere, standing), or when
        /// no step is left. Asleep through the change: they wake when the new day says.
        /// </summary>
        public bool SetDay(string id, int day, IEnumerable<LifeHabitStep> steps, out List<string> left)
        {
            left = new List<string>();
            if (!_byId.TryGetValue(id, out var r) || r.Gone || r.State.Person.Habit.Count == 0)
            {
                left.Add("no one with a day of their own: " + id);
                return false;
            }
            var kept = new List<LifeHabitStep>();
            foreach (var given in steps)
            {
                // A plot named for a place: the site on it (bare land is left out, as any place that is not there).
                var step = IsPlot(given.At) ? new LifeHabitStep { From = given.From, At = PlaceOnPlot(given.At) is string on && on.Length > 0 ? on : given.At, Doing = given.Doing } : given;
                string problem = StepProblem(id, step);
                if (problem.Length > 0)
                    left.Add(problem);
                else
                    kept.Add(new LifeHabitStep { From = step.From, At = step.At, Doing = step.Doing });
            }
            if (kept.Count == 0)
                return false;
            kept = kept.OrderBy(s => s.From).ToList();
            var usual = HabitOn(r.State.Person, day);
            // A day planned from later on (written from when the shop shuts, the morning's work taken as read): the hours before it
            // go by the habit, so nobody sleeps on until the first step. Only a habit step more than an hour ahead of it: a plan that
            // gets up a little after the habit does is theirs.
            double begins = kept[0].From;
            kept.InsertRange(0, usual.Where(h => h.From < begins - 1).Select(h => new LifeHabitStep { From = h.From, At = h.At, Doing = h.Doing }));
            // A day planned only so far (the morning, say): the rest of it goes by the habit from the hour the plan stops, so nobody
            // stays where the last step left them until the next morning. A plan that ends in sleep is the whole day.
            if (kept[kept.Count - 1].Doing != "sleep")
            {
                double last = kept[kept.Count - 1].From;
                var rest = usual.Where(h => h.From > last).ToList();
                if (rest.Count == 0)
                    rest = usual.Where(h => h.Doing == "sleep").Take(1).Select(h => new LifeHabitStep { From = Math.Min(24, last + 1), At = h.At, Doing = h.Doing }).ToList();
                kept.AddRange(rest.Select(h => new LifeHabitStep { From = h.From, At = h.At, Doing = h.Doing }));
            }
            r.Days[day] = kept;
            // A stretch chosen by the old day (sleep above all, which has no forks in it) ends when the new day's first step begins.
            if (!r.State.Walking && r.Present)
            {
                double first = day * Day + r.Days[day][0].From * Hour - 20 * Minute;
                if (first > Now && first < r.Next)
                    Queue(r, first);
            }
            return true;
        }

        /// <summary>Why this step cannot be in someone's day (an hour out of the day, a place that is not there, a doing the world does not
        /// know), or "" when it can.</summary>
        public string StepProblem(string id, LifeHabitStep step)
        {
            var p = _town.Person(id);
            if (p == null)
                return "no one \"" + id + "\"";
            string at = step.At == "home" ? p.Home : step.At == "work" ? p.Work : step.At ?? "";
            if (double.IsNaN(step.From) || step.From < 0 || step.From > 24)
                return $"{step.At}: the hour {step.From}";
            if (at.Length == 0 || _town.Place(at) == null && _town.Spot(at) == null)
                return $"no place \"{step.At}\"";
            if (!Doings.Contains(step.Doing))
                return $"{step.At}: doing \"{step.Doing}\"";
            return "";
        }

        /// <summary>Whether someone has had a few by now (drinking a while where they are): it loosens the tongue (the rules count it too).</summary>
        public bool Tipsy(string id) =>
            _byId.TryGetValue(id, out var r) && !r.Gone && r.Present && r.State.Doing == "drink" && Now - r.Arrived > 40 * Minute;

        /// <summary>The steps someone's day goes by: the planned day, else their habit.</summary>
        public IReadOnlyList<LifeHabitStep> DayPlan(string id, int day) =>
            _byId.TryGetValue(id, out var r) ? (r.Days.TryGetValue(day, out var planned) ? planned : HabitOn(r.State.Person, day)) : Array.Empty<LifeHabitStep>();

        // ── the calendar (M5) ──

        /// <summary>Whether this day (0 the first) is the town's day of rest.</summary>
        public bool RestDay(long day) => _town.Calendar is LifeCalendar c && day % c.Week == c.Rest - 1;

        /// <summary>This day's name in the week, said as the town says it (礼拜一 … 礼拜日, the day of rest being 礼拜日); "" without a calendar.</summary>
        public string DayName(long day)
        {
            if (!(_town.Calendar is LifeCalendar c))
                return "";
            long k = ((day - (c.Rest - 1)) % c.Week + c.Week) % c.Week;
            if (Tongue.English)
                return c.Week == 7 ? System.Globalization.CultureInfo.InvariantCulture.DateTimeFormat.GetDayName((DayOfWeek)k) : k == 0 ? "the day of rest" : $"day {k + 1} of the week";
            const string names = "日一二三四五六七八九十";
            return k == 0 ? "礼拜日" : c.Week == 7 ? "礼拜" + names[(int)k] : "一礼拜里的第 " + (k + 1) + " 天";
        }

        readonly Dictionary<string, List<LifeHabitStep>> _restHabits = new Dictionary<string, List<LifeHabitStep>>(StringComparer.Ordinal);

        /// <summary>
        /// The steps of someone's habit on this day: as written, or on the day of rest no work (unless they keep a place that feeds
        /// people: the tavern, the bakery stay open), and, the town having a church, the morning service.
        /// </summary>
        public List<LifeHabitStep> HabitOn(LifePerson p, long day)
        {
            bool festival = Festival(day);
            if (!RestDay(day) && !festival || p.Habit.Count == 0)
                return p.Habit;
            string key = p.Id + (festival ? "festival" : "");
            if (_restHabits.TryGetValue(key, out var kept))
                return kept;
            var work = _town.Place(p.Work);
            bool feeds = work != null && (Feeds(work) || work.Kind == "tavern" || work.Kind == "bakery");
            var steps = p.Habit.Select(s => s.Doing == "work" && !feeds ? new LifeHabitStep { From = s.From, At = "home", Doing = "rest" } : s).ToList();
            var church = _town.Places.FirstOrDefault(pl => pl.Kind == "church");
            if (church != null && !feeds)
            {
                // Awake at nine (by the habit): to the service, then home.
                var at9 = steps.LastOrDefault(s => s.From <= 9) ?? steps[steps.Count - 1];
                if (at9.Doing != "sleep")
                {
                    steps.RemoveAll(s => s.From >= 9 && s.From < 10.5);
                    steps.Add(new LifeHabitStep { From = 9, At = church.Id, Doing = "pray" });
                    steps.Add(new LifeHabitStep { From = 10.5, At = "home", Doing = "rest" });
                    steps = steps.OrderBy(s => s.From).ToList();
                }
            }
            // A festival: the afternoon on the square with everyone (who is not keeping a place that feeds them).
            var square = _town.Places.FirstOrDefault(pl => pl.Kind == "square");
            if (festival && square != null && !feeds)
            {
                steps.RemoveAll(s => s.From >= 14 && s.From < 18);
                steps.Add(new LifeHabitStep { From = 14, At = square.Id, Doing = "chat" });
                steps.Add(new LifeHabitStep { From = 18, At = "home", Doing = "rest" });
                steps = steps.OrderBy(s => s.From).ToList();
            }
            _restHabits[key] = steps;
            return steps;
        }

        /// <summary>
        /// Someone leans toward another (toward &gt; 0) or away (&lt; 0), from -1 to 1, for a reason in their own words: how close they feel
        /// moves by at most RegardStep, and the reason becomes the bond's. Nothing for someone not here or for themselves.
        /// </summary>
        public void Regard(string id, string other, double toward, string why)
        {
            if (id == other || !_byId.TryGetValue(id, out var r) || r.Gone || !(_byId.ContainsKey(other) || other == PlayerId))
                return;
            toward = Math.Max(-1, Math.Min(1, double.IsNaN(toward) ? 0 : toward));
            // Warmer while a grudge is still warm: not yet (the words are kept, the number waits).
            if (toward > 0 && SoreLeft(r, other, Now) > 0)
                toward = 0;
            Nudge(r, other, RegardStep * toward, string.IsNullOrWhiteSpace(why) ? null : why.Trim());
        }
    }
}
