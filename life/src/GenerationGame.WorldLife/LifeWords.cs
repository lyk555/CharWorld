using System;
using System.Collections.Generic;
using System.Linq;

namespace GenerationGame.WorldLife
{
    public sealed partial class LifeWorld
    {
        /// <summary>
        /// The talks the world settles by its rules (a greeting, a chat, something bought, a loan asked for, a knock at a door) are put into words by a model
        /// (WorldMind's MindWords), a moment after they have begun: they come without lines, and Word gives them theirs. Without it they get the few lines the
        /// program has (LifeLines). How a talk goes is the world's either way: nothing here waits for its words, and nothing depends on them.
        /// </summary>
        [LifeNotSaved] public bool Worded;

        void Lines(LifeTalk talk)
        {
            if (!Worded)
                LifeLines.Write(talk, this);
        }

        // (Where nothing is said, or it was said already: the box open to somebody, what the player typed, a deed, a sale off the ship.)
        static readonly HashSet<string> Unsaid = new HashSet<string> { "listen", "say", "deed", "trade" };

        /// <summary>Whether this talk is still to be put into words.</summary>
        public static bool Wordless(LifeTalk talk) => talk != null && !talk.Spoken && talk.Lines.Count == 0 && !Unsaid.Contains(talk.Kind);

        /// <summary>What the two said: said from now on while they still stand together (to the player also a little after: it is they who wait for it), else kept as it would have been.</summary>
        public void Word(LifeTalk talk, IReadOnlyList<(string Who, string Text)> said)
        {
            talk.Lines.Clear();
            if (said.Count == 0)
                return;
            bool mine = talk.A == PlayerId || talk.B == PlayerId;
            double late = Now - talk.Time;
            if (late < 0 || late > talk.Seconds + (mine ? Hour : 0))
                late = 0;
            double each = Math.Max(late > 0 ? 18 : 0, (talk.Seconds - late) / said.Count);
            // (With the box open a talk lasts as long as the player likes: the answer does not.)
            if (mine)
                each = Math.Min(each, 30);
            for (int i = 0; i < said.Count; ++i)
                talk.Lines.Add(new LifeLine { Who = said[i].Who, Text = said[i].Text, Motion = talk.Outcome == "quarrel" ? "talk.angry" : "talk", At = late + i * each, Seconds = each });
            if (mine && _known.TryGetValue(talk.Partner(PlayerId), out var k))
                LastSaid(k, talk, talk.Time);
            else if (!mine && talk.Saw.Contains(PlayerId))
                foreach (string id in new[] { talk.A, talk.B })
                    if (Named(talk, id))
                        Know(id, talk.Time, true);
        }

        void LastSaid(LifeKnown k, LifeTalk talk, double t)
        {
            var said = talk.Lines.LastOrDefault(l => l.Who == talk.Partner(PlayerId));
            if (said == null || said.Text.Length == 0)
                return;
            k.Said = said.Text;
            k.SaidAt = t;
        }

        // Called by their name to their face (a name of one letter is not told from the words round it).
        bool Named(LifeTalk talk, string id) => Name(id).Length > 1 && talk.Lines.Any(l => l.Who != id && l.Text.Contains(Name(id)));
    }
}
