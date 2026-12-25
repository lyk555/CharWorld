using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgentFramework.Model;
using GenerationGame.ModelSettings;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Settings = GenerationGame.ModelSettings.ModelSettings;

namespace CharWorld.Life
{
    /// <summary>
    /// A model answered by somebody outside, through files, with no service asked: each request is written as ask-&lt;n&gt;.md (what every
    /// request of its kind begins with once, in system-&lt;kind&gt;.md, again when it changes; the tools offered in tools-&lt;kind&gt;.json), its
    /// answer read from reply-&lt;n&gt;.txt (the words alone) or reply-&lt;n&gt;.json ({ "thinking": "...", "text": "...", "calls": [{ "tool": "...", "with": { } }] }).
    /// </summary>
    sealed class RelayModel : IModelProvider
    {
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        static readonly object Lock = new object();
        static readonly Dictionary<string, string> Shared = new Dictionary<string, string>();
        readonly string _folder;

        public RelayModel(string folder)
        {
            _folder = folder;
            Directory.CreateDirectory(folder);
        }

        public ModelConfig Config { get; } = new ModelConfig { Name = "relay", Model = "relay", EndpointUrl = "relay://files", ContextWindowTokens = 200000 };

        public bool TryGetContextInputTokenLimit(out long limit, out string error) => Config.ResolveContextInputTokenLimit(out limit, out error);

        static string Words(AgentMessage m) => (m.Content ?? "") + string.Concat(m.ContentParts.Select(p => p.Type == ContentPartType.Text ? p.Text : "[a picture]"));

        public ModelCall Start(IReadOnlyList<AgentMessage> messages, IReadOnlyList<ModelTool> tools, ModelRequestOptions options = null, ModelStreamHandlers stream = null)
        {
            options ??= new ModelRequestOptions();
            string kind = string.IsNullOrEmpty(options.AgentName) ? "model" : string.Concat(options.AgentName.Select(c => char.IsLetterOrDigit(c) || c == '.' || c == '-' ? c : '_'));
            string system = string.Join("\n\n", messages.Where(m => m.Role == MessageRole.System).Select(Words)), offered = tools == null || tools.Count == 0 ? "" :
                new JArray(tools.Select(t => new JObject { ["name"] = t.Name, ["description"] = t.Description, ["input"] = JToken.Parse(t.InputSchemaJson) })).ToString();
            var text = new StringBuilder($"[{kind}]\n");
            foreach (var m in messages.Where(m => m.Role != MessageRole.System))
                text.Append($"\n--- {m.Role}\n{Words(m)}{(string.IsNullOrEmpty(m.ToolCallsJson) || m.ToolCallsJson == "[]" ? "" : "\n(calls) " + m.ToolCallsJson)}\n");
            int n = 1;
            lock (Lock)
            {
                while (File.Exists(Path.Combine(_folder, $"ask-{n}.md")))
                    ++n;
                foreach (var (name, now) in new[] { ($"system-{kind}.md", system), ($"tools-{kind}.json", offered) })
                    if (now.Length > 0 && (!Shared.TryGetValue(name, out string was) || was != now))
                    {
                        File.WriteAllText(Path.Combine(_folder, name), now, Utf8);
                        Shared[name] = now;
                    }
                File.WriteAllText(Path.Combine(_folder, $"ask-{n}.md"), text.ToString(), Utf8);
            }
            var cancel = CancellationTokenSource.CreateLinkedTokenSource(options.CancellationToken);
            return new ModelCall(Answer(n, options, stream, cancel.Token), cancel);
        }

        async Task<ModelResponse> Answer(int n, ModelRequestOptions options, ModelStreamHandlers stream, CancellationToken cancel)
        {
            string json = Path.Combine(_folder, $"reply-{n}.json"), plain = Path.Combine(_folder, $"reply-{n}.txt");
            var response = new ModelResponse { Succeeded = true, FinishReason = "stop", ServedBy = Config.EndpointUrl };
            response.Usage.ModelCalls = 1;
            try
            {
                while (!File.Exists(json) && !File.Exists(plain))
                    await Task.Delay(150, cancel).ConfigureAwait(false);
                await Task.Delay(100, cancel).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return ModelProviderExtensions.CancelledResponse(options.CancellationMessage);
            }
            if (File.Exists(plain))
                response.AssistantMessage = File.ReadAllText(plain, Encoding.UTF8);
            else
                try
                {
                    var o = JObject.Parse(File.ReadAllText(json, Encoding.UTF8));
                    // what it thought comes a few letters at a time, as from a service
                    string thought = (string)o["thinking"] ?? "";
                    for (int i = 0; i < thought.Length; i += 6)
                    {
                        stream?.OnThinking?.Invoke(thought.Substring(i, Math.Min(6, thought.Length - i)));
                        await Task.Delay(40, cancel).ConfigureAwait(false);
                    }
                    response.AssistantMessage = (string)o["text"] ?? "";
                    foreach (var c in o["calls"] as JArray ?? new JArray())
                        response.ToolCalls.Add(new ToolCall { Id = $"relay_{n}_{response.ToolCalls.Count}", Name = (string)c["tool"], ArgumentsJson = (c["with"] ?? new JObject()).ToString(Formatting.None) });
                    if (response.ToolCalls.Count > 0)
                        response.FinishReason = "tool_calls";
                }
                catch (OperationCanceledException)
                {
                    return ModelProviderExtensions.CancelledResponse(options.CancellationMessage);
                }
                catch (JsonException e)
                {
                    return new ModelResponse { ErrorCategory = ErrorCategory.InvalidRequest, FinishReason = "relay", ErrorMessage = $"reply-{n}.json: {e.Message}" };
                }
            if (response.AssistantMessage.Length > 0)
                stream?.OnText?.Invoke(response.AssistantMessage);
            return response;
        }
    }

    /// <summary>A model whose every answered request is told of with what it cost, by the prices of agent/prices.json (one stopped half way tells nothing of its use).</summary>
    sealed class Counted : IModelProvider
    {
        readonly IModelProvider _inner;
        readonly Func<string> _named;
        readonly Action<ModelUsage, string, string> _told;

        public Counted(IModelProvider inner, Func<string> named, Action<ModelUsage, string, string> told) => (_inner, _named, _told) = (inner, named, told);

        public ModelConfig Config => _inner.Config;
        public bool TryGetContextInputTokenLimit(out long limit, out string error) => _inner.TryGetContextInputTokenLimit(out limit, out error);

        public ModelCall Start(IReadOnlyList<AgentMessage> messages, IReadOnlyList<ModelTool> tools, ModelRequestOptions options = null, ModelStreamHandlers stream = null)
        {
            // (The model as it is when it is asked: another may be chosen while this one answers.)
            string kind = options?.AgentName ?? "", named = _named();
            var call = _inner.Start(messages, tools, options, stream);
            call.Completion.ContinueWith(t => _told(t.Result.Usage, kind, named), CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return call;
        }
    }

    /// <summary>
    /// Who answers for the people. CHARWORLD_RELAY (a folder): somebody through files, and no service is ever asked. Else, only when
    /// CHARWORLD_MODELS names the settings file (main.mjs), the player's own service, by its settings: for a town that lives (Session) the one chosen for its people, which may be another
    /// than the builder's. Else nobody: the town goes by its rules.
    /// </summary>
    static class Models
    {
        public static string Relay => Environment.GetEnvironmentVariable("CHARWORLD_RELAY") ?? "";
        static string File_ = Environment.GetEnvironmentVariable("CHARWORLD_MODELS") ?? "";
        public static bool Any => Relay.Length > 0 || File_.Length > 0;
        static bool _set;

        /// <summary>Told of every answer the people were given, with what it cost (Session tells it on). The folder with agent/prices.json.</summary>
        public static Action<JObject> Spent;
        public static string Root = "";
        static readonly Dictionary<string, double[]> Prices = new Dictionary<string, double[]>(StringComparer.Ordinal);

        /// <summary>Whether the people are answered by these settings already (through files, always).</summary>
        public static bool Uses(string file) => Relay.Length > 0 || file == File_;

        /// <summary>The people are answered by another service's settings from now on ("": by nobody).</summary>
        public static void Use(string file)
        {
            File_ = file;
            _set = false;
            if (file.Length > 0)
                Set();
        }

        static string Named() => Settings.GetModel().Trim() is string said && said.Length > 0 ? said : Settings.DefaultModel();

        static void Set()
        {
            if (_set)
                return;
            Settings.Configure(Path.GetFullPath(File_), false);
            Settings.Install();
            _set = true;
        }

        static void Count(ModelUsage u, string kind, string model)
        {
            if (u == null || u.InputTokens <= 0 && u.OutputTokens <= 0 || Spent == null)
                return;
            double[] price;
            lock (Prices)
                if (!Prices.TryGetValue(model, out price))
                    Prices[model] = price = Purse.Price(Root, model);
            long cached = Math.Max(0, u.CachedInputTokens), written = Math.Max(0, u.CacheWriteInputTokens);
            double usd = (Math.Max(0, u.InputTokens - cached - written) * price[0] + cached * price[1] + written * price[2] + u.OutputTokens * price[3]) / 1e6;
            Spent(new JObject { ["kind"] = kind, ["model"] = model, ["usd"] = Math.Round(usd, 7), ["input"] = u.InputTokens, ["cached"] = cached, ["output"] = u.OutputTokens });
        }

        public static IModelProvider For(ModelArea area, string name, int seconds, ReasoningEffort effort, bool stream = false)
        {
            if (Relay.Length > 0)
                return new RelayModel(Relay);
            if (File_.Length == 0)
                return null;
            Set();
            var model = new HttpModelProvider(new ModelConfig
            {
                Name = name, Protocol = ModelProtocol.AnthropicMessages, EndpointUrl = "https://api.deepseek.com/anthropic/v1/messages", Model = "deepseek-flash", PromptCacheMarkers = PromptCacheMarkers.Anthropic,
                ReasoningFormat = ReasoningFormat.OutputConfigEffort, OverrideGroup = Settings.AreaGroup(area), ReasoningEffort = effort, TimeoutSeconds = seconds, ContextWindowTokens = 200000, StreamResponse = stream,
            });
            // (The god and who writes the residents keep their own purse.)
            return area == ModelArea.People ? new Counted(model, Named, Count) : model;
        }
    }
}
