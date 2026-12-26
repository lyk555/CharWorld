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

        // ── a while gone through the same way, and its cells after it ──

        /// <summary>Something burns, or is to be lit or doused, or is still being looked at: not to be gone through without its cells.</summary>
        public bool StillAlight => _blazes.Any(b => b.Open) || !double.IsInfinity(_fireAt) || _fireDeeds.Any(d => !d.Mend);

        /// <summary>Its heat is of another time than its clock: it lived on without its cells. (Going on with them it is never that far behind.)</summary>
        public bool HeatIsOld => _cellsOf != null && Now - _heatAt >= HeatStep + QuietLag + 1;

        /// <summary>What burns is gone through with nobody there to see it, without its smoke (CellFire.Smokeless).</summary>
        public bool Unseen
        {
            set
            {
                SettleHeat();
                if (_fire != null)
                    _fire.Smokeless = value;
            }
        }

        /// <summary>The fires are over at this moment: what burns has burnt through, nothing more caught, and what came of each is as ever.</summary>
        public void BurnOut()
        {
            SettleHeat();
            if (_fire == null)
                return;
            if (_flight > 0)
                Land();
            _fireDeeds.RemoveAll(d => !d.Mend);
            _fire.BurnOut();
            foreach (var blaze in _blazes.Where(b => b.Open).ToList())
                EndBlaze(blaze, Now);
            _smoky.Clear();
            if (!double.IsInfinity(_fireAt))
                _queue.Remove((_fireAt, FireDue));
            _fireAt = double.PositiveInfinity;
        }

        /// <summary>Lives on to a moment, hours or days away, with its cells put aside (they are as they were after: GoOnWithCells, afresh, brings them on).</summary>
        public void LiveWithoutCells(double until)
        {
            SettleHeat();
            if (_flight > 0)
                Land();
            var (grid, heat, water, wind, cut, fire, buildings, partOf) = (_cellGrid, _heat, _water, _wind, _cut, _fire, _buildings, _partOf);
            (_cellGrid, _heat, _water, _wind, _cut, _fire, _buildings, _partOf) = (null, null, null, null, null, null, null, null);
            try
            {
                LiveYears(until);
            }
            finally
            {
                (_cellGrid, _heat, _water, _wind, _cut, _fire, _buildings, _partOf) = (grid, heat, water, wind, cut, fire, buildings, partOf);
            }
        }

        /// <summary>The wind it was kept with is not the one that blows now: its flow is not worked out first to be let go (a wide town's takes seconds).</summary>
        public void WindFromNow()
        {
            _windFaces = null;
            _windSpeed = Math.Min(_windSpeed, 0);
        }

        /// <summary>What lives wild stood still meanwhile: it goes on from now, and does not eat all it missed at once.</summary>
        public void EcoFromNow()
        {
            if (!double.IsNaN(_ecoAt))
                _ecoAt = Math.Max(_ecoAt, Math.Ceiling(Now / Hour) * Hour);
        }
    }
}
