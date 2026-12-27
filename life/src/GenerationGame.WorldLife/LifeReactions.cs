using System;
using System.Collections.Generic;
using System.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// Something just happened that someone's mind should answer now, not at night (Docs/SocialSim_Architecture_20261204.md 3.2,
    /// "反应"; M3 step two): what, in the world's words as it touches them, with whom it has to do, where, when.
    /// </summary>
    public sealed class LifeReactAsk
    {
        public string Who = "", What = "", Other = "", Place = "";
        public double Time;
        /// <summary>One of those moments they could go either way (LifeCrux.Kind; aim: what they have waited for is there, LifeAim; "" something just happened), and the line of the ledger it is over (0 none).</summary>
        public string Crux = "";
        public int Wrong;
    }

    /// <summary>
    /// What they do about it: nothing new (none: the day goes on as planned), go and talk to someone now (talk: who, about, alone), or do
    /// something now with their own hands (deed: what, to whom, where; the referee rules as for a deed planned at night).
    /// </summary>
    public sealed class LifeReaction
    {
        public string Act = "none", Who = "", About = "", What = "", At = "";
        /// <summary>A talk with nobody by; a deed behind the back of whom it touches.</summary>
        public bool Alone;
        /// <summary>The deed step by step, and what they would say if they were come upon at it (LifePlan).</summary>
        public List<LifeAct> Steps;
        public string Cover = "";
        /// <summary>What they think to themselves; with it they are done with what it was over, and hold it against nobody any more.</summary>
        public string Think = "";
        public bool Over;
    }

    public sealed partial class LifeWorld
    {
        /// <summary>How many times a day someone is asked to react (the rest goes into the night).</summary>
        public const int ReactionsADay = 2;

        readonly List<LifeReactAsk> _reactions = new List<LifeReactAsk>();
        readonly Dictionary<(string, int), int> _reacted = new Dictionary<(string, int), int>();

        /// <summary>The first reaction waiting for a mind, or null.</summary>
        public LifeReactAsk PendingReaction => _reactions.Count > 0 ? _reactions[0] : null;

        /// <summary>
        /// Someone is to react to this now (with the minds on): awake, in the town, not already waiting to react, not past today's
        /// number. The world stops at the next moment it can until the mind has answered (FinishReaction).
        /// </summary>
        bool React(string id, string what, string other, string place, double t, int wrong = 0)
        {
            if (!MindDeeds || id == PlayerId || !_byId.TryGetValue(id, out var r) || r.Gone || r.State.Doing == "sleep" || _reactions.Any(x => x.Who == id))
                return false;
            var key = (id, DayOf(t));
            int n = _reacted.TryGetValue(key, out int done) ? done : 0;
            if (n >= ReactionsADay)
                return false;
            _reacted[key] = n + 1;
            _reactions.Add(new LifeReactAsk { Who = id, What = what, Other = other == id ? "" : other ?? "", Place = place ?? "", Time = t, Wrong = wrong });
            return true;
        }

        /// <summary>The mind's answer to the first reaction waiting: a talk sought now, or a deed planned from now; nothing for none (null: it did not answer, and nobody answers for it).</summary>
        public void FinishReaction(LifeReaction answer)
        {
            if (_reactions.Count == 0)
                throw new InvalidOperationException("no reaction is waiting");
            var ask = _reactions[0];
            _reactions.RemoveAt(0);
            if (!_byId.TryGetValue(ask.Who, out var r) || r.Gone)
                return;
            if (answer == null)
                return;
            bool acted = false;
            switch (answer.Act)
            {
                case "leave":
                    // (With the whole town against them, and nobody to stay for.)
                    if (acted = ask.Crux == "shame" && !_shamed.Contains(ask.Who))
                        _shamed.Add(ask.Who);
                    break;
                case "talk":
                    acted = Intend(ask.Who, answer.Who.Length > 0 ? answer.Who : ask.Other, answer.About, answer.Alone, ask.Crux.Length > 0 ? 2 : .5, "react");
                    break;
                case "deed":
                    // (What would not go twice today is let be: on its failing they would think of the same again, and again.)
                    if (Talks.Count(x => x.Kind == "deed" && x.A == ask.Who && x.Origin == "react" && x.Outcome == "failed" && x.Time > Now - 12 * Hour) >= 2)
                        break;
                    acted = PlanDeed(ask.Who, answer.Who, answer.At, Now, answer.What, out _, "react", answer.Alone, answer.Steps, answer.Cover);
                    break;
            }
            if (acted && answer.Act != "leave")
                foreach (var plan in r.State.Plans.Where(p => p.From == "react" && p.After >= Now && p.Think.Length == 0))
                {
                    (plan.Think, plan.Wrong) = (answer.Think, ask.Wrong);
                    // (What they settled on at such a moment, to somebody's face, keeps for a day or two: till they meet.)
                    if (ask.Crux.Length > 0 && plan.Kind == "deed" && plan.Who.Length > 0 && !plan.Alone)
                        plan.Before = Math.Max(plan.Before, Now + 2 * Day);
                }
            if (answer.Over && Wrong(ask.Wrong) is LifeWrong over && over.To == ask.Who && over.Known > 0)
                Settled(over, "letgo", Now);
            if (ask.Crux == "aim")
                AimAnswered(r, ask, answer, acted);
            else if (ask.Crux.Length > 0)
                KeepsIt(r, ask, answer, acted);
            // Going about it now: they choose again in a minute (unless in the middle of something).
            if (acted && r.Present && !r.State.Walking && (r.State.Talk == null || !r.State.Talk.On(Now)) && r.Next > Now + Minute)
                Queue(r, Now + Minute);
        }
    }
}
