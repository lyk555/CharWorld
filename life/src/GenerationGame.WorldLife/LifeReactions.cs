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
    }

    /// <summary>
    /// What they do about it: nothing new (none: the day goes on as planned), go and talk to someone now (talk: who, about, alone), or do
    /// something now with their own hands (deed: what, to whom, where; the referee rules as for a deed planned at night).
    /// </summary>
    public sealed class LifeReaction
    {
        public string Act = "none", Who = "", About = "", What = "", At = "";
        public bool Alone;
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
        void React(string id, string what, string other, string place, double t)
        {
            if (!MindDeeds || id == PlayerId || !_byId.TryGetValue(id, out var r) || r.Gone || r.State.Doing == "sleep" || _reactions.Any(x => x.Who == id))
                return;
            var key = (id, DayOf(t));
            int n = _reacted.TryGetValue(key, out int done) ? done : 0;
            if (n >= ReactionsADay)
                return;
            _reacted[key] = n + 1;
            _reactions.Add(new LifeReactAsk { Who = id, What = what, Other = other == id ? "" : other ?? "", Place = place ?? "", Time = t });
        }

        /// <summary>The mind's answer to the first reaction waiting: a talk sought now, or a deed planned from now; nothing for none.</summary>
        public void FinishReaction(LifeReaction answer)
        {
            if (_reactions.Count == 0)
                throw new InvalidOperationException("no reaction is waiting");
            var ask = _reactions[0];
            _reactions.RemoveAt(0);
            if (!_byId.TryGetValue(ask.Who, out var r) || r.Gone)
                return;
            bool acted = false;
            switch (answer?.Act)
            {
                case "talk":
                    acted = Intend(ask.Who, answer.Who.Length > 0 ? answer.Who : ask.Other, answer.About, answer.Alone, .5, "react");
                    break;
                case "deed":
                    // (What would not go twice today is let be: on its failing they would think of the same again, and again.)
                    if (Talks.Count(x => x.Kind == "deed" && x.A == ask.Who && x.Origin == "react" && x.Outcome == "failed" && x.Time > Now - 12 * Hour) >= 2)
                        break;
                    acted = PlanDeed(ask.Who, answer.Who, answer.At, Now, answer.What, out _, "react");
                    break;
            }
            // Going about it now: they choose again in a minute (unless in the middle of something).
            if (acted && r.Present && !r.State.Walking && (r.State.Talk == null || !r.State.Talk.On(Now)) && r.Next > Now + Minute)
                Queue(r, Now + Minute);
        }
    }
}
