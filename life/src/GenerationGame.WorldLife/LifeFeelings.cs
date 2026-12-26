using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>A grudge someone holds against another: until when it lasts (game seconds), and what it is over.</summary>
    public sealed class LifeSore
    {
        public double Until;
        public string Why = "";
    }

    /// <summary>
    /// How fast anger and closeness move, kept by the world, not the minds (Docs/SocialSim_Architecture_20261204.md 4.1, decided by the
    /// user 2026-12-05): a quarrel, being shamed in front of people, an apology turned away, credit refused, hearing what was said behind
    /// one's back leave a grudge that takes days to cool. While it lasts a kind word does not undo it: an apology taken, someone making it
    /// up, a talk that clears the air only take the edge off (a little closer, the grudge half as long), and leaning warmer at night does
    /// not move them; only when it has cooled are they on terms again outright. The minds decide which way; the world keeps the pace.
    /// On only with minds (Feelings): a town lived by the rules alone goes as it did.
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>Grudges are kept and slow things down (set by the minds; off, the town is as it was without them).</summary>
        public bool Feelings;

        /// <summary>How close a talk that takes the edge off brings two who still hold a grudge (once a talk).</summary>
        public const double EdgeOff = .1;

        /// <summary>Days left of the grudge `id` holds against `other` (0: none).</summary>
        public double SoreDays(string id, string other)
        {
            if (!_byId.TryGetValue(id, out var r) || !r.State.Sore.TryGetValue(other, out var sore))
                return 0;
            return Math.Max(0, (sore.Until - Now) / Day);
        }

        double SoreLeft(Resident r, string other, double t) => r.State.Sore.TryGetValue(other, out var s) ? Math.Max(0, s.Until - t) : 0;

        /// <summary>A grudge against `other` for `days`, or as long as one already held, whichever is longer.</summary>
        void Sour(Resident r, string other, double days, string why, double t)
        {
            if (!Feelings || r == null || other == r.State.Person.Id || other == PlayerId && r == _player)
                return;
            double until = t + days * Day;
            if (r.State.Sore.TryGetValue(other, out var s))
            {
                if (s.Until < until)
                {
                    s.Until = until;
                    s.Why = why;
                }
            }
            else
                r.State.Sore[other] = new LifeSore { Until = until, Why = why };
        }

        /// <summary>
        /// Two meant to be on terms again (an apology taken, it was talked out): with a grudge still warm on either side, only the edge
        /// comes off. True when it did (Reconcile stops there), false when there is none and they make up outright.
        /// </summary>
        bool EdgeOnly(Resident a, Resident b, string why, double t)
        {
            string x = a.State.Person.Id, y = b.State.Person.Id;
            if (!Feelings || SoreLeft(a, y, t) <= 0 && SoreLeft(b, x, t) <= 0)
                return false;
            foreach (var (r, other) in new[] { (a, y), (b, x) })
            {
                if (r.State.Sore.TryGetValue(other, out var s) && s.Until > t)
                    s.Until = t + (s.Until - t) / 2;
                Nudge(r, other, EdgeOff, why, Mended);
                r.State.Mood = Math.Min(1, r.State.Mood + .15);
            }
            // Come round, so no more apologising due; still apart a while.
            a.State.Plans.RemoveAll(p => p.Kind == "apologise" && p.Who == y);
            b.State.Plans.RemoveAll(p => p.Kind == "apologise" && p.Who == x);
            foreach (var (r, other) in new[] { (a, y), (b, x) })
                foreach (var p in r.State.Plans.Where(p => p.Kind == "avoid" && p.Who == other))
                    p.Before = Math.Min(p.Before, t + Day);
            return true;
        }

        /// <summary>Heat at which a line said back, hot, to a hot line makes a row: both of them, one after the other.</summary>
        public const double Hot = .6;

        /// <summary>Heat at which one of them alone boils over.</summary>
        public const double BoilOver = .95;

        /// <summary>
        /// How hot a line said in a talk runs, from the anger the mind gave it (0 calm to 1 beside himself; Docs/SocialSim_Architecture_20261204.md
        /// 25, decided by the user 2026-12-05: the anger is the mind's, the row is the world's): a hot temper and no tact boil sooner, someone
        /// they are fond of they hold back with; a grudge still warm, drink, a low mood (hungry, down), being pressed in front of people when
        /// proud, all add to it.
        /// </summary>
        public double Heat(LifeTalkAsk talk, string who, double anger)
        {
            anger = Math.Max(0, Math.Min(1, anger));
            if (!_byId.TryGetValue(who, out var r))
                return anger;
            var s = r.State;
            var p = s.Person;
            string other = who == talk.A ? talk.B : talk.A;
            bool pressed = who == talk.B && (talk.Kind == "collect" || talk.Kind == "confront");
            return anger
                + .2 * (p.Trait("temper") - .5) - .15 * (p.Trait("tact") - .5)
                - .15 * Math.Max(0, s.Close(other))
                + (SoreDays(who, other) > 0 ? .1 : 0)
                + (Tipsy(who) ? .15 : 0)
                + (s.Mood < -.4 ? .05 : 0)
                + (pressed ? .15 * p.Trait("proud") * Math.Min(1, talk.Saw.Count / 4.0) : 0);
        }

        /// <summary>
        /// Whether the talk, as said so far (who said each line, with the anger the mind gave it), has just turned into a row: the last
        /// line boiled over, or it was said hot back to a hot line from the other.
        /// </summary>
        public bool Flared(LifeTalkAsk talk, IReadOnlyList<(string Who, double Anger)> lines)
        {
            int n = lines.Count;
            if (n == 0)
                return false;
            double last = Heat(talk, lines[n - 1].Who, lines[n - 1].Anger);
            if (last >= BoilOver)
                return true;
            return n >= 2 && lines[n - 2].Who != lines[n - 1].Who && last >= Hot && Heat(talk, lines[n - 2].Who, lines[n - 2].Anger) >= Hot;
        }

        /// <summary>How many lines (both together) a talk must go round, heated, getting nowhere, before the world ends it on bad terms.</summary>
        public const int Circling = 6;

        /// <summary>
        /// Whether the talk, as said so far, has gone round in circles (Docs/SocialSim_Architecture_20261204.md 26, asked for by the user
        /// 2026-12-05): over the last Circling lines nobody agreed, promised or paid (Deal), none was cool (heat under .2), on the whole
        /// they ran warm (heat .4 on average), and it is not still heating up (the last two lines no hotter than the first two of them: a
        /// talk that is climbing is left to come to a row or not). Then they part on bad terms.
        /// </summary>
        public bool Soured(LifeTalkAsk talk, IReadOnlyList<(string Who, double Anger, bool Deal)> lines)
        {
            int n = lines.Count;
            if (n < Circling)
                return false;
            var heat = new double[Circling];
            for (int i = 0; i < Circling; ++i)
            {
                var l = lines[n - Circling + i];
                if (l.Deal)
                    return false;
                heat[i] = Heat(talk, l.Who, l.Anger);
                if (heat[i] < .2)
                    return false;
            }
            if (heat.Average() < .4)
                return false;
            return (heat[Circling - 2] + heat[Circling - 1]) / 2 < (heat[0] + heat[1]) / 2 + .05;
        }

        /// <summary>
        /// Parted on bad terms (not a row: nothing for the town to talk of, no keeping away): each a little cooler to the other, a grudge
        /// for a day or so (longer for the hot-tempered), a lower mood, and remembered.
        /// </summary>
        void PartedSour(LifeTalk talk, Resident a, Resident b, double t)
        {
            talk.Soured = true;
            talk.Notable = true;
            foreach (var (x, other) in new[] { (a, talk.B), (b, talk.A) })
            {
                Nudge(x, other, -.06, Tongue.S("不欢而散"));
                Sour(x, other, .5 + 1.5 * x.State.Person.Trait("temper"), Tongue.S("不欢而散"), t);
                x.State.Mood = Math.Max(-1, x.State.Mood - .15);
                Remember(x, "soured", other, talk.Place, -.3, t);
            }
        }
    }
}
