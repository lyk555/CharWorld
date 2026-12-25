using System;
using System.IO;
using System.Linq;
using System.Threading;

namespace GenerationGame.WorldLife
{
    public sealed partial class LifeSnapshot
    {
        /// <summary>The same world without its physics (its cells and its heat): what the years are gone through in, some forty times as fast; its people's
        /// ways taken straight and a little longer, not measured on the walking mesh (which only the main thread can, one a frame).</summary>
        public LifeWorld Bare() => LifeWorld.LoadState(_town, new StringReader(_text), new StraightRoutes(), _pace);
    }

    /// <summary>
    /// Years gone through at once (Docs/LifeCycle_Plan_20261222.md 8): the same world by the same rules, day after day, only without its
    /// physics in cells and without keeping what happened of an hour (the book of years keeps the lives). A town of fifty lives a year of
    /// 28 days in some seconds, so nothing coarser stands in for it: a year gone through is a year lived.
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>
        /// Lives on to a moment, years away: for a world of its own (LifeSnapshot.Bare), on any thread. After each day `day` is told how
        /// far it has come (0 to 1); at the start of each year `year` (which may ask the minds and take its time). What happened is let go
        /// after a few days.
        /// </summary>
        public void LiveYears(double until, Action<double> day = null, Action<int> year = null, CancellationToken cancel = default)
        {
            double from = Now;
            bool was = YearsRunning;
            YearsRunning = true;
            try
            {
                int last = year == null ? 0 : YearOf(Now) - 1;
                while (Now < until)
                {
                    cancel.ThrowIfCancellationRequested();
                    if (year != null && YearOf(Now) > last)
                        year(last = YearOf(Now));
                    // To four in the morning, the hour a day begins at.
                    double next = Math.Floor((Now - 4 * Hour) / Day + 1e-9) * Day + Day + 4 * Hour;
                    Advance(Math.Min(until, next));
                    LetGo();
                    day?.Invoke(until > from ? Math.Min(1, (Now - from) / (until - from)) : 1);
                }
            }
            finally
            {
                YearsRunning = was;
            }
        }

        // What happened longer ago than a state keeps (SaveState): not kept while the years go by.
        void LetGo()
        {
            double since = Now - KeptDays * Day;
            Events.RemoveAll(e => e.Time < (DayOf(Now) - 2) * Day);
            Talks.RemoveAll(t => t.Time < since);
            foreach (int d in _days.Keys.Where(d => (d + 1) * Day < since).ToList())
                _days.Remove(d);
            foreach (int d in _goodsDays.Keys.Where(d => (d + 1) * Day < since).ToList())
                _goodsDays.Remove(d);
        }

        /// <summary>Whether years can be gone through here (the town's people age), and the moment so many years on, at four in the morning.</summary>
        public double YearsOn(double years) => Math.Floor((Now + years * YearDays * Day - 4 * Hour) / Day) * Day + 4 * Hour;
    }
}
