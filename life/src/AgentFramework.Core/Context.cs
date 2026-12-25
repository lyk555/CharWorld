using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using AgentFramework.Model;
using Newtonsoft.Json.Linq;

namespace AgentFramework.Core
{
    /// <summary>How a session keeps its conversation context (AgentDefinition.Context).</summary>
    public sealed class ContextPolicy
    {
        /// <summary>Claude Code context management: clear older tool results, then summarize. Off, the history is kept whole.</summary>
        public bool Compaction = true;
        /// <summary>The compaction window in tokens (200K by default), capped by the model's input capacity; 0 leaves only that capacity.</summary>
        public long ContextTokenLimit = 200000;
        /// <summary>Compaction keeps the session's first task message (with what precedes it) and the current turn's message word for word.</summary>
        public bool KeepTaskMessage = true;
        /// <summary>Tool results clearing leaves alone: the latest ones, and those of these tools.</summary>
        public int KeepRecentToolResults = 3;
        public List<string> ExcludeToolsFromClearing = new List<string>();
        /// <summary>Tools whose call arguments go with their cleared result.</summary>
        public List<string> ClearToolInputsOf = new List<string>();
        /// <summary>A clearing that saves fewer tokens than this is not done.</summary>
        public long MinClearedTokens;
        /// <summary>Clearing alone is enough only when it brings the context to this fraction of the limit.</summary>
        public double ClearTargetFraction = 0.5;
        /// <summary>Replaces the default instruction the model writes its handoff summary by.</summary>
        public string SummaryInstruction = "";
        /// <summary>After a compaction: how many of the files read or edited last come back, and how long one may be.</summary>
        public int MaxRestoredFiles = 5;
        public int MaxRestoredFileTokens = 5000;

        public ContextPolicy Clone()
        {
            var copy = (ContextPolicy)MemberwiseClone();
            copy.ExcludeToolsFromClearing = new List<string>(ExcludeToolsFromClearing);
            copy.ClearToolInputsOf = new List<string>(ClearToolInputsOf);
            return copy;
        }
    }

    /// <summary>
    /// Keeping a conversation inside the model's window, as Claude Code does: how heavy a prompt is, clearing older tool
    /// results, replacing the history by one checkpoint.
    /// </summary>
    public static class ContextWindow
    {
        /// <summary>A compaction followed by reaching the limit again within this many requests is a refill.</summary>
        public const int ImmediateRefillRequests = 2;
        /// <summary>This many refills in a row stop automatic compaction.</summary>
        public const int ThrashingRefills = 3;
        /// <summary>The weight of one image in a prompt, whatever its size.</summary>
        public const int ImageWeight = 4096;
        /// <summary>
        /// How far the service's count may bring the estimate down: to half. A service that counts fewer tokens than that for a
        /// request (one that leaves the cached ones out of its count, say) is not believed.
        /// </summary>
        public const double LowestCalibration = 0.5;

        /// <summary>Used when the policy gives no summary instruction (after Claude Code's compaction prompt).</summary>
        public const string DefaultSummaryInstruction =
            "The conversation is about to be compacted. Write a handoff summary for yourself, as you will continue from it alone: " +
            "what the user asked for (every request, in order, and the latest one word for word), what has been done and decided, " +
            "the state of the work and anything still failing, and the next steps. Do not call tools.";

        public const string ClearedToolResultText = "[Old tool result cleared to free context. Run the tool again if you need this result.]";
        const string ClearedSavedPrefix = "[Old tool result cleared to free context. Its full text";
        public const string ClearedImageText = "Earlier generated image cleared to free context.";
        public static readonly string ClearedToolArgumentsJson =
            "{\"arguments_cleared\":\"The arguments of this call were cleared to free context; the original is in the transcript.\"}";

        public const string CheckpointHeader =
            "HOST CONTEXT CHECKPOINT: This conversation was compacted. Everything after the task message above was replaced by the state, " +
            "summary and re-attached files below; the full history stays readable. Continue the task from here; do not infer missing code or successful checks.\n";

        public static long TextCharacters(IEnumerable<AgentMessage> messages)
        {
            long size = 0;
            foreach (var message in messages)
            {
                size += message.Content.Length + message.ToolCallsJson.Length;
                foreach (var part in message.ContentParts)
                    if (part.Type == ContentPartType.Text)
                        size += part.Text.Length;
            }
            return size;
        }

        /// <summary>Relative prompt weight: characters / 4, and a fixed allowance for each image (not its bytes).</summary>
        public static long PromptWeight(IEnumerable<AgentMessage> messages)
        {
            var list = messages as IReadOnlyCollection<AgentMessage> ?? messages.ToList();
            long weight = (TextCharacters(list) + 3) / 4;
            foreach (var message in list)
                weight += Messages.ImageCount(message) * (long)ImageWeight;
            return weight;
        }

        /// <summary>The weight of a whole request: the messages and the tools offered with them.</summary>
        public static long RequestWeight(IEnumerable<AgentMessage> messages, IEnumerable<ModelTool> tools, string outputSchema = "")
        {
            long characters = (outputSchema ?? "").Length;
            foreach (var tool in tools)
                characters += tool.Name.Length + tool.Description.Length + tool.InputSchemaJson.Length;
            return PromptWeight(messages) + (characters + 3) / 4;
        }

        static string ClearedTextFor(AgentMessage message)
        {
            if (message.Content.StartsWith("{", StringComparison.Ordinal) && Json.ParseObject(message.Content)?.Str("output_saved") is string saved)
                return $"{ClearedSavedPrefix} is saved at {saved}; read it again if you need it.]";
            return ClearedToolResultText;
        }

        static bool IsCleared(string content) =>
            content == ClearedToolResultText || content.StartsWith(ClearedSavedPrefix, StringComparison.Ordinal);

        public sealed class Clearing
        {
            public List<AgentMessage> Messages;
            /// <summary>How many tool results were cleared.</summary>
            public int Cleared;
            /// <summary>The messages as they were, for the archive.</summary>
            public List<AgentMessage> Originals = new List<AgentMessage>();
            public int Images;
        }

        /// <summary>
        /// Replaces the results of all but the latest keepRecent tool calls after the anchor with a placeholder, and the images
        /// those calls showed (their observation messages) with a line of text. Results of excluded tools stay and do not count
        /// among the kept ones; a cleared result of a tool in clearInputsOf takes its call's arguments with it.
        /// </summary>
        public static Clearing ClearOldToolResults(IReadOnlyList<AgentMessage> input, int anchor, int keepRecent,
            IReadOnlyCollection<string> excludeTools = null, IReadOnlyCollection<string> clearInputsOf = null)
        {
            var messages = input.ToList();
            var clearing = new Clearing { Messages = messages };
            excludeTools = excludeTools ?? Array.Empty<string>();
            clearInputsOf = clearInputsOf ?? Array.Empty<string>();
            var results = new List<int>();
            for (int i = Math.Max(0, anchor); i < messages.Count; ++i)
                if (messages[i].Role == MessageRole.Tool && !excludeTools.Contains(messages[i].Name))
                    results.Add(i);
            int clear = results.Count - Math.Max(0, keepRecent);
            if (clear <= 0)
                return clearing;
            var clearedCalls = new HashSet<string>();
            var clearedInputs = new Dictionary<string, string>();
            for (int k = 0; k < clear; ++k)
            {
                int index = results[k];
                var result = messages[index];
                clearedCalls.Add(result.ToolCallId);
                if (clearInputsOf.Contains(result.Name) && !string.IsNullOrEmpty(result.ToolCallId))
                    clearedInputs[result.ToolCallId] = ClearedToolArgumentsJson;
                if (IsCleared(result.Content))
                    continue;
                clearing.Originals.Add(result);
                var copy = result.Clone();
                copy.Content = ClearedTextFor(result);
                copy.ContentParts.Clear();
                messages[index] = copy;
                ++clearing.Cleared;
            }
            for (int i = Math.Max(0, anchor); i < messages.Count; ++i)
            {
                var message = messages[i];
                // The pictures a cleared call showed go with its result.
                if (!string.IsNullOrEmpty(message.ObservedToolCallId) && clearedCalls.Contains(message.ObservedToolCallId) &&
                    Messages.ImageCount(message) > 0)
                {
                    clearing.Originals.Add(message);
                    var copy = message.Clone();
                    clearing.Images += Messages.ImageCount(message);
                    copy.ContentParts = copy.ContentParts.Select(p => p.Type == ContentPartType.Text ? p : ContentPart.MakeText(ClearedImageText)).ToList();
                    messages[i] = copy;
                    continue;
                }
                if (clearedInputs.Count == 0 || message.Role != MessageRole.Assistant)
                    continue;
                var calls = ToolCallsJson.Parse(message);
                if (!calls.Any(c => clearedInputs.ContainsKey(c.Id) && c.ArgumentsJson != ClearedToolArgumentsJson))
                    continue;
                clearing.Originals.Add(message);
                messages[i] = ToolCallsJson.WithArguments(message, clearedInputs);
            }
            return clearing;
        }

        /// <summary>The anchors followed by one checkpoint message; everything else goes.</summary>
        public static List<AgentMessage> ReplaceWithCheckpoint(IReadOnlyList<AgentMessage> messages, int anchor, string checkpoint)
        {
            var kept = messages.Take(Math.Min(anchor, messages.Count)).ToList();
            // The current turn's message, pinned, stays word for word before the checkpoint.
            kept.AddRange(messages.Skip(Math.Min(anchor, messages.Count)).Where(m => m.Pinned));
            kept.Add(AgentMessage.Host(HostMessage.ContextCheckpoint, CheckpointHeader + checkpoint));
            return kept;
        }

        /// <summary>The largest messages after the anchor, "role:name(~N tokens)", for a thrashing report.</summary>
        public static string LargestMessages(IReadOnlyList<AgentMessage> messages, int anchor, int count)
        {
            var sizes = new List<(long Weight, string Label)>();
            for (int i = Math.Max(0, anchor); i < messages.Count; ++i)
            {
                var message = messages[i];
                string role = MessageNames.Role(message.Role);
                sizes.Add((PromptWeight(new[] { message }), string.IsNullOrEmpty(message.Name) ? role : $"{role}:{message.Name}"));
            }
            return string.Join(", ", sizes.OrderByDescending(s => s.Weight).Take(count).Select(s => $"{s.Label}(~{s.Weight} tokens)"));
        }

        static long First(string text, string pattern, int group)
        {
            var match = Regex.Match(text ?? "", pattern, RegexOptions.IgnoreCase);
            return match.Success && long.TryParse(match.Groups[group].Value, out long n) ? n : 0;
        }

        /// <summary>The service's figures in a context-length error: the model's limit and the request's tokens, 0 when not given.</summary>
        public static (long Limit, long Used) ParseOverflowTokens(string error)
        {
            long limit = First(error, @"maximum context length is (\d+)", 1);
            long used = First(error, @"(?:resulted in|requested) (\d+) tokens", 1);
            if (limit == 0 && used == 0)
            {
                used = First(error, @"(\d+) tokens > (\d+) maximum", 1);
                limit = First(error, @"(\d+) tokens > (\d+) maximum", 2);
            }
            return (limit, used);
        }

        /// <summary>Whether a reply cut off at the output limit was only repeating itself (it is then not continued).</summary>
        public static bool LooksRepetitive(string text)
        {
            const int window = 400;
            text = text ?? "";
            if (text.Length >= window * 4)
            {
                string tail = text.Substring(text.Length - window);
                int seen = 0;
                for (int at = text.IndexOf(tail, StringComparison.Ordinal); at != -1 && seen < 4; at = text.IndexOf(tail, at + 1, StringComparison.Ordinal))
                    ++seen;
                if (seen >= 4)
                    return true;
            }
            var lines = Regex.Split(text, "\r?\n").Where(l => l.Length > 0).ToList();
            return lines.Count >= 40 && new HashSet<string>(lines).Count * 4 < lines.Count;
        }
    }
}
