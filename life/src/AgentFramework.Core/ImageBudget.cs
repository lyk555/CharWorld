using System.Collections.Generic;
using AgentFramework.Model;

namespace AgentFramework.Core
{
    /// <summary>
    /// How many pictures one request may carry. Pictures a tool showed (observations) are kept in the conversation and go with every
    /// request after; without a limit a long session's requests grow past what a service takes (a scene agent's 123 pictures made one
    /// over 100 MB, which DeepSeek refused).
    /// </summary>
    public sealed class ImageBudget
    {
        /// <summary>Pictures in one request; 0 has no limit.</summary>
        public int MaxImagesPerRequest = 8;
        /// <summary>Their bytes together (as decoded, before base64); 0 has no limit.</summary>
        public long MaxInlineBytes = 20L * 1024 * 1024;
        /// <summary>
        /// When the pictures no longer fit: the newest earlier observations stay while they fill half the budget, the older ones are
        /// replaced by a line naming them (retiring rewrites history and so loses the service's cached prefix; keeping half makes it
        /// rare). False: every earlier observation goes at once.
        /// </summary>
        public bool RetireOldest = true;

        public ImageBudget Copy() => (ImageBudget)MemberwiseClone();
    }

    /// <summary>Keeps a conversation's pictures within an ImageBudget.</summary>
    public static class ImageBudgets
    {
        static bool IsImage(ContentPart part) => part.Type != ContentPartType.Text;

        static long Size(ContentPart part) => part.Bytes?.Length ?? 0;

        static string Name(AgentMessage message, ContentPart part) =>
            !string.IsNullOrEmpty(part.ArtifactId) ? part.ArtifactId
            : !string.IsNullOrEmpty(message.ObservedToolCallId) ? "the picture of tool call " + message.ObservedToolCallId : "an earlier picture";

        /// <summary>
        /// Fits the conversation's pictures to the budget after the observations from index <paramref name="newFrom"/> on were added:
        /// those new ones stay (past the whole budget they become a line saying they were not attached), the user's own pictures always
        /// stay, and earlier observations are retired oldest first as RetireOldest says. Returns whether anything was replaced (the
        /// caller records the conversation again).
        /// </summary>
        public static bool Fit(List<AgentMessage> conversation, int newFrom, ImageBudget budget)
        {
            if (budget == null || (budget.MaxImagesPerRequest <= 0 && budget.MaxInlineBytes <= 0))
                return false;
            bool Fits(int images, long bytes, int divide = 1) =>
                (budget.MaxImagesPerRequest <= 0 || images <= budget.MaxImagesPerRequest / divide) &&
                (budget.MaxInlineBytes <= 0 || bytes <= budget.MaxInlineBytes / divide);

            int count = 0;
            long total = 0;
            foreach (var message in conversation)
                foreach (var part in message.ContentParts)
                    if (IsImage(part))
                    {
                        ++count;
                        total += Size(part);
                    }
            if (Fits(count, total))
                return false;

            bool changed = false;
            // What must stay: the user's own pictures, then the new observations while the whole budget allows.
            int kept = 0;
            long keptBytes = 0;
            for (int m = 0; m < conversation.Count; ++m)
                foreach (var part in conversation[m].ContentParts)
                    if (IsImage(part) && !part.IsObservation)
                    {
                        ++kept;
                        keptBytes += Size(part);
                    }
            for (int m = System.Math.Max(0, newFrom); m < conversation.Count; ++m)
            {
                var parts = conversation[m].ContentParts;
                for (int p = 0; p < parts.Count; ++p)
                {
                    var part = parts[p];
                    if (!IsImage(part) || !part.IsObservation)
                        continue;
                    if (Fits(kept + 1, keptBytes + Size(part)))
                    {
                        ++kept;
                        keptBytes += Size(part);
                        continue;
                    }
                    parts[p] = ContentPart.MakeText("UNREAD OBSERVATION: " + Name(conversation[m], part) +
                        " was not attached to this request because its picture budget is full. Look again if you need it; this text is not visual evidence.");
                    changed = true;
                }
            }
            // Earlier observations: the newest stay while everything fits half the budget; the rest are retired.
            bool full = !budget.RetireOldest;
            for (int m = System.Math.Min(newFrom, conversation.Count) - 1; m >= 0; --m)
            {
                var parts = conversation[m].ContentParts;
                for (int p = parts.Count - 1; p >= 0; --p)
                {
                    var part = parts[p];
                    if (!IsImage(part) || !part.IsObservation)
                        continue;
                    if (!full && Fits(kept + 1, keptBytes + Size(part), 2))
                    {
                        ++kept;
                        keptBytes += Size(part);
                        continue;
                    }
                    full = true;
                    parts[p] = ContentPart.MakeText("Earlier picture retired to make room for newer observations: " + Name(conversation[m], part));
                    changed = true;
                }
            }
            return changed;
        }
    }
}
