using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AgentFramework.Core;
using AgentFramework.Model;
using Newtonsoft.Json.Linq;

namespace CharWorld
{
    /// <summary>What a saying may cost, held at every request: a reply is never allowed to be longer than what is left pays for.</summary>
    public sealed class Purse : IModelProvider
    {
        readonly IModelProvider inner;
        public readonly double In, Cached, Written, Reply;
        public double Most;
        public double Spent;
        double before;

        public Purse(IModelProvider inner, double[] price, double most) => (this.inner, In, Cached, Written, Reply, Most) = (inner, price[0], price[1], price[2], price[3], most);

        public ModelConfig Config => inner.Config;
        public bool TryGetContextInputTokenLimit(out long limit, out string error) => inner.TryGetContextInputTokenLimit(out limit, out error);
        /// <summary>What is left of what this saying may cost.</summary>
        public double Left => Most - (Spent - before);
        public void Refill() => before = Spent;
        public double Of(AgentUsage u) => ((u.Input - u.CachedInput - u.CacheWrite) * In + u.CachedInput * Cached + u.CacheWrite * Written + u.Output * Reply) / 1e6;

        // As dear as the input can be: nothing of it cached; a character of Chinese or code is at most a token, a picture some two thousand.
        static double Size(IReadOnlyList<AgentMessage> messages) =>
            messages.Sum(m => (m.Content ?? "").Length * .6 + m.ContentParts.Sum(p => p.Type == ContentPartType.Text ? (p.Text ?? "").Length * .6 : 2000) + ((m.ToolCallsJson ?? "").Length + (m.ResponsesOutputJson ?? "").Length * .5 + (m.AnthropicContentJson ?? "").Length) * .6);

        public ModelCall Start(IReadOnlyList<AgentMessage> messages, IReadOnlyList<ModelTool> tools, ModelRequestOptions options = null, ModelStreamHandlers stream = null)
        {
            options ??= new ModelRequestOptions();
            double left = Most - (Spent - before) - Size(messages) * Math.Max(In, Written) / 1e6;
            int longest = (int)Math.Min(100000, left / Reply * 1e6);
            if (longest < 1500)
                return new ModelCall(Task.FromResult(new ModelResponse { ErrorCategory = ErrorCategory.InvalidRequest, FinishReason = "budget", ErrorMessage = "budget" }), null);
            options.MaxOutputTokens = options.MaxOutputTokens > 0 ? Math.Min(options.MaxOutputTokens, longest) : longest;
            return inner.Start(messages, tools, options, stream);
        }

        // USD a million tokens: input, cached, written to the cache, output. (The dearest for one that is not known.)
        public static double[] Price(string root, string model)
        {
            var all = JObject.Parse(File.ReadAllText(Path.Combine(root, "agent", "prices.json")));
            var found = all.Properties().Where(p => model.StartsWith(p.Name, StringComparison.OrdinalIgnoreCase)).OrderByDescending(p => p.Name.Length).FirstOrDefault() ?? all.Property("*");
            return found.Value.Select(v => (double)v).ToArray();
        }
    }
}
