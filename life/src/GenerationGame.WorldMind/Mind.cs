using System.Collections.Generic;
using System.Linq;

namespace GenerationGame.WorldMind
{
    /// <summary>
    /// Something a resident remembers (Docs/SocialSim_Architecture_20261204.md 3.1): when, what kind (a talk they were in, one they
    /// saw, something heard, something they thought), in their words, with whom, where, how much it matters (0 to 1), and who told it.
    /// </summary>
    public sealed class MindMemory
    {
        public double Time;
        public string Kind = "", Text = "", Place = "", From = "";
        public List<string> With = new List<string>();
        public double Weight;
    }

    /// <summary>What a mind made of one night: the plan of the next day with a reason for each step, and how they lean now.</summary>
    public sealed class MindDay
    {
        public int Day;
        /// <summary>Not asked (nothing happened to them and nothing on their mind): the day goes by the habit.</summary>
        public bool Quiet;
        /// <summary>Asked but no answer used (the model failed or said nothing the world could take): the habit too; why.</summary>
        public string Failed = "";
        public string Plan = "", Self = "";
        public List<(double From, string At, string Doing, string Why)> Steps = new List<(double, string, string, string)>();
        public List<(string Who, int Toward, string Words)> Views = new List<(string, int, string)>();
        /// <summary>Whom they mean to go and talk to, about what.</summary>
        public List<(string Who, string About)> Talks = new List<(string, string)>();
        /// <summary>What they mean to do with their own hands (M3: the referee rules on it), to whom, where, from when.</summary>
        public List<(string What, string Who, string At, double From)> Deeds = new List<(string, string, string, double)>();
        /// <summary>What they set about with a craft (LifeIdea): working something out, copying, taking one up ...</summary>
        public List<string> Crafts = new List<string>();
        /// <summary>Steps the world could not take (a place that is not there, a doing it does not know).</summary>
        public List<string> Left = new List<string>();
    }

    /// <summary>
    /// One resident's mind (3.1): what they are like now (self), what is still on their mind (concerns), how they see each person they
    /// know (in words; how close they feel is the world's number), what they remember, and how they talk (their own answers to a few
    /// questions asked when the town was made). The world keeps what is on them: money, home, work, debts.
    /// </summary>
    public sealed class Mind
    {
        public const int MostMemories = 300;

        public string Id = "";
        public string Self = "";
        public List<string> Concerns = new List<string>();
        public readonly SortedDictionary<string, string> Views = new SortedDictionary<string, string>(System.StringComparer.Ordinal);
        public readonly List<MindMemory> Memories = new List<MindMemory>();
        /// <summary>Their own answers to the making interview, question and answer a line each; empty until asked.</summary>
        public string Voice = "";
        public readonly List<MindDay> Days = new List<MindDay>();
        /// <summary>How many nights they thought (were asked and answered).</summary>
        public int Thought;

        public void Remember(MindMemory memory)
        {
            Memories.Add(memory);
            if (Memories.Count <= MostMemories)
                return;
            // The least of them goes: little that mattered, long ago.
            double now = memory.Time;
            var least = Memories.OrderBy(m => m.Weight - (now - m.Time) / (30 * 86400.0)).First();
            Memories.Remove(least);
        }

        public MindDay DayOf(int day) => Days.FirstOrDefault(d => d.Day == day);
    }
}
