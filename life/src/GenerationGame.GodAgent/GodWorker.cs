using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgentFramework.Model;
using Newtonsoft.Json.Linq;

namespace GenerationGame.GodAgent
{
    /// <summary>One thing the player said: the words as typed, and what they pointed at while saying them.</summary>
    public sealed class GodSaid
    {
        public string Text = "";
        /// <summary>What was selected, the spot picked, the pictures attached, in a sentence for the god's agent (empty: nothing).</summary>
        public string Pointed = "";
        /// <summary>Pictures the player attached, for the god's agent to see too.</summary>
        public List<ContentPart> Images = new List<ContentPart>();
        /// <summary>The host's own (what it hands the agents that work with the words: the object selected, the spot, the pictures); not read here.</summary>
        public object Carried;
    }

    /// <summary>A piece of work for one of the agents: the player's words, as they are, and what the god's agent adds.</summary>
    public sealed class GodWork
    {
        /// <summary>What the player said in this request that this agent has not been given yet, in order; empty when it has had it all.</summary>
        public IReadOnlyList<GodSaid> Said = new List<GodSaid>();
        /// <summary>What the god's agent adds: which part is this agent's, what another one has just done; empty when the words say it all.</summary>
        public string Words = "";

        /// <summary>The message for the agent: the player's words exactly as typed when nothing is added to them.</summary>
        public string Message()
        {
            string text = string.Join("\n\n", Said.Select(s => s.Text));
            return Words.Length == 0 ? text : text.Length == 0 ? Words : text + "\n（附言：" + Words + "）";
        }
    }

    /// <summary>What a piece of work came to.</summary>
    public sealed class GodWorkDone
    {
        public bool Ok;
        /// <summary>It was stopped (the player stopped it).</summary>
        public bool Stopped;
        /// <summary>The agent's last words (the player has seen them).</summary>
        public string Reply = "";
        /// <summary>Why it did not end; empty when it did.</summary>
        public string Problem = "";
        /// <summary>What the host found changed, for the god's agent to go on with (names and places another agent needs); null: nothing to say.</summary>
        public JObject Changed;
    }

    /// <summary>
    /// An agent the god's agent hands work to (building, the residents), as the host has it: one conversation of its own that goes on
    /// from request to request. The god's agent knows only its tool's name and what it is for. Called on worker threads.
    /// </summary>
    public interface IGodWorker
    {
        /// <summary>The tool's name (build, residents) and its description for the model: what to hand it.</summary>
        string Tool { get; }
        string About { get; }

        /// <summary>Does the work and waits for its end; cancelled, it stops. One at a time.</summary>
        Task<GodWorkDone> WorkAsync(GodWork work, CancellationToken cancellation);

        /// <summary>The player spoke while it works: the words join its work. Ends when that work (and any it starts) has.</summary>
        Task<GodWorkDone> SayAsync(GodSaid said);
    }
}
