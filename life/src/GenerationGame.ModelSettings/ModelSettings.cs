using System;
using System.IO;
using System.Text;
using AgentFramework.Model;
using GenerationGame.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GenerationGame.ModelSettings
{
    /// <summary>The parts of the game that think on their own setting; each model config names its part (its OverrideGroup).</summary>
    public enum ModelArea
    {
        /// <summary>Building scenes.</summary>
        Scene,
        /// <summary>Writing stories.</summary>
        Story,
        /// <summary>The people of a story talking and deciding, in the game and while it is made.</summary>
        People,
        /// <summary>Making characters.</summary>
        Making,
    }

    /// <summary>How hard a part of the game thinks. Default leaves it to the model config; each service takes the nearest it has.</summary>
    public enum ModelEffort
    {
        Default,
        Off,
        Low,
        Medium,
        High,
        Highest,
    }

    /// <summary>
    /// The player's choices about the AI models, kept in one settings file on this computer (never in an asset): one service for
    /// every agent, each service keeping its own key and model; the character-model and speech services' own keys; how hard each
    /// part of the game thinks. A change takes the next request. Install() puts it in front of every model config that names an
    /// OverrideGroup.
    /// </summary>
    public static class ModelSettings
    {
        // How to reach one service. Checked against each service's documentation on 2026-11-07; only DeepSeek has
        // really been called.
        sealed class Service
        {
            public string Id, Name;
            /// <summary>The model configs are set up for this service: its requests go as the configs say.</summary>
            public bool ConfigConnection;
            /// <summary>The player says where it is; the address's ending tells the protocol.</summary>
            public bool AsksForEndpoint;
            public ModelProtocol Protocol;
            public string Endpoint, Model;
            public ReasoningFormat Format;
            public PromptCacheMarkers Cache;
            public ReasoningReplay Replay;
            /// <summary>thinking.type adaptive where the service requires it (Anthropic Messages only).</summary>
            public bool AdaptiveThinking;
            /// <summary>The largest output the service takes, where a request has to name one; 0: no limit to keep to.</summary>
            public int MaxOutputTokens;
            /// <summary>What "off" and "highest" are here: not every service can stop thinking or goes as high as the others.</summary>
            public ReasoningEffort Off, Highest;
        }

        static readonly Service[] Services =
        {
            // Thinking cannot go without earlier thinking once it is on (400): a turn written with it off takes a placeholder.
            new Service
            {
                Id = "deepseek", Name = GT.Key("DeepSeek"), ConfigConnection = true, Protocol = ModelProtocol.AnthropicMessages, Endpoint = "",
                Model = "deepseek-flash", Format = ReasoningFormat.OutputConfigEffort, Cache = PromptCacheMarkers.Anthropic,
                Replay = ReasoningReplay.Placeholder, AdaptiveThinking = false, Off = ReasoningEffort.None, Highest = ReasoningEffort.Max,
            },
            // gpt-6.1-sol, the balanced one, has no "none"; the models that have it still take "low".
            new Service
            {
                Id = "openai", Name = GT.Key("OpenAI"), Protocol = ModelProtocol.Responses, Endpoint = "https://api.openai.com/v1/responses",
                Model = "gpt-6.1-sol", Format = ReasoningFormat.ReasoningEffort, Cache = PromptCacheMarkers.OpenAIResponses,
                Replay = ReasoningReplay.None, AdaptiveThinking = true, Off = ReasoningEffort.Low, Highest = ReasoningEffort.Max,
            },
            // Current Claude models refuse disabled thinking, budgets and temperature; effort alone sets how hard they think.
            new Service
            {
                Id = "claude", Name = GT.Key("Claude"), Protocol = ModelProtocol.AnthropicMessages, Endpoint = "https://api.anthropic.com/v1/messages",
                Model = "claude-opus-5-5", Format = ReasoningFormat.OutputConfigEffort, Cache = PromptCacheMarkers.Anthropic,
                Replay = ReasoningReplay.None, AdaptiveThinking = true, MaxOutputTokens = 128000, Off = ReasoningEffort.Low,
                Highest = ReasoningEffort.Max,
            },
            // Reasoning cannot be turned off on Gemini 3, and "high" is its top. A step's first tool call must carry a thought signature.
            new Service
            {
                Id = "gemini", Name = GT.Key("Gemini"), Protocol = ModelProtocol.ChatCompletions,
                Endpoint = "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions", Model = "gemini-3.8-flash",
                Format = ReasoningFormat.ReasoningEffort, Cache = PromptCacheMarkers.None, Replay = ReasoningReplay.GeminiSkipSignature,
                AdaptiveThinking = true, Off = ReasoningEffort.Low, Highest = ReasoningEffort.High,
            },
            // doubao-seed-2-1: "minimal" turns thinking off; xhigh and max count as high.
            new Service
            {
                Id = "doubao", Name = GT.Key("豆包"), Protocol = ModelProtocol.ChatCompletions,
                Endpoint = "https://ark.cn-beijing.volces.com/api/v3/chat/completions", Model = "doubao-seed-2-1-pro-260915",
                Format = ReasoningFormat.ReasoningEffort, Cache = PromptCacheMarkers.None, Replay = ReasoningReplay.None, AdaptiveThinking = true,
                Off = ReasoningEffort.Minimal, Highest = ReasoningEffort.Max,
            },
            // Any compatible service. Nothing about thinking is sent until the player asks for a level, since it may not know the field; the
            // Responses interface always has it.
            new Service
            {
                Id = "custom", Name = GT.Key("自定义"), AsksForEndpoint = true, Protocol = ModelProtocol.ChatCompletions, Endpoint = "", Model = "",
                Format = ReasoningFormat.ProviderDefault, Cache = PromptCacheMarkers.None, Replay = ReasoningReplay.None, AdaptiveThinking = true,
                MaxOutputTokens = 64000, Off = ReasoningEffort.None, Highest = ReasoningEffort.Max,
            },
        };

        static readonly string[] AreaFileIds = { "scene", "story", "people", "making" };
        static readonly string[] AreaGroups = { "Scene", "Story", "People", "Making" };
        static readonly string[] EffortFileIds = { "default", "off", "low", "medium", "high", "highest" };

        sealed class Stored
        {
            public string Key = "", Model = "", Endpoint = "";
        }

        static readonly object Lock = new object();
        static string _file = "";
        static bool _writable;
        static int _service;
        static Stored[] _stored = NewStored();
        static string _characterModelKey = "", _speechKey = "";
        static bool _sceneLooks = true;
        static ModelEffort[] _efforts = new ModelEffort[AreaFileIds.Length];

        static Stored[] NewStored()
        {
            var stored = new Stored[Services.Length];
            for (int i = 0; i < stored.Length; ++i)
                stored[i] = new Stored();
            return stored;
        }

        /// <summary>
        /// Reads the choices from a file; writable says whether changes are written back (an unattended run reads but does not
        /// write). A missing file is the defaults.
        /// </summary>
        public static void Configure(string file, bool writable)
        {
            lock (Lock)
            {
                _file = file ?? "";
                _writable = writable && _file.Length > 0;
                _service = 0;
                _stored = NewStored();
                _characterModelKey = _speechKey = "";
                _sceneLooks = true;
                _efforts = new ModelEffort[AreaFileIds.Length];
                Load();
            }
            ModelOverride.Changed();
        }

        static void Load()
        {
            if (_file.Length == 0 || !File.Exists(_file))
                return;
            JObject json;
            try
            {
                using (var reader = new JsonTextReader(new StreamReader(_file, Encoding.UTF8)) { DateParseHandling = DateParseHandling.None })
                    json = JToken.ReadFrom(reader) as JObject;
            }
            catch (Exception e) when (e is IOException || e is JsonException)
            {
                return;
            }
            if (json == null)
                return;
            _characterModelKey = json.Str("character_model_key") ?? _characterModelKey;
            _speechKey = json.Str("speech_key") ?? _speechKey;
            if (json["scene_looks"]?.Type == JTokenType.Boolean)
                _sceneLooks = (bool)json["scene_looks"];
            string id = json.Str("service");
            var services = json.Obj("services");
            for (int i = 0; i < Services.Length; ++i)
            {
                if (id == Services[i].Id)
                    _service = i;
                if (services.Obj(Services[i].Id) is JObject one)
                {
                    _stored[i].Key = one.Str("key") ?? _stored[i].Key;
                    _stored[i].Model = one.Str("model") ?? _stored[i].Model;
                    _stored[i].Endpoint = one.Str("endpoint") ?? _stored[i].Endpoint;
                }
            }
            var thinking = json.Obj("thinking");
            for (int area = 0; area < AreaFileIds.Length; ++area)
            {
                string effort = thinking.Str(AreaFileIds[area]);
                int level = Array.IndexOf(EffortFileIds, effort);
                if (level >= 0)
                    _efforts[area] = (ModelEffort)level;
            }
        }

        // Every choice is kept as it is made, and the next requests take it.
        static void Changed()
        {
            ModelOverride.Changed();
            if (!_writable)
                return;
            var services = new JObject();
            for (int i = 0; i < Services.Length; ++i)
                services[Services[i].Id] = new JObject
                {
                    ["key"] = _stored[i].Key,
                    ["model"] = _stored[i].Model,
                    ["endpoint"] = _stored[i].Endpoint,
                };
            var thinking = new JObject();
            for (int area = 0; area < AreaFileIds.Length; ++area)
                thinking[AreaFileIds[area]] = EffortFileIds[(int)_efforts[area]];
            var json = new JObject
            {
                ["service"] = Services[_service].Id,
                ["character_model_key"] = _characterModelKey,
                ["speech_key"] = _speechKey,
                ["scene_looks"] = _sceneLooks,
                ["services"] = services,
                ["thinking"] = thinking,
            };
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_file)));
            File.WriteAllText(_file, json.ToString(Formatting.Indented), new UTF8Encoding(false));
        }

        static void Change(Action change)
        {
            lock (Lock)
            {
                change();
                Changed();
            }
        }

        public static int NumServices => Services.Length;

        public static int GetService()
        {
            lock (Lock)
                return _service;
        }

        public static void SetService(int service) => Change(() => _service = Math.Max(0, Math.Min(Services.Length - 1, service)));

        /// <summary>A service's name as the screen shows it.</summary>
        public static string ServiceName(int service) => GT.S(Services[Math.Max(0, Math.Min(Services.Length - 1, service))].Name);

        /// <summary>The key of the service in use.</summary>
        public static string GetKey()
        {
            lock (Lock)
                return _stored[_service].Key;
        }

        public static void SetKey(string key) => Change(() => _stored[_service].Key = key ?? "");

        /// <summary>The model the player named for the service in use; empty means the service's default.</summary>
        public static string GetModel()
        {
            lock (Lock)
                return _stored[_service].Model;
        }

        public static void SetModel(string model) => Change(() => _stored[_service].Model = model ?? "");

        /// <summary>What the service in use runs when the player names no model; empty when it has no default.</summary>
        public static string DefaultModel()
        {
            lock (Lock)
                return Services[_service].Model;
        }

        /// <summary>Whether the player says where the service is: the custom one. The address's ending tells its protocol.</summary>
        public static bool AsksForEndpoint()
        {
            lock (Lock)
                return Services[_service].AsksForEndpoint;
        }

        public static string GetEndpoint()
        {
            lock (Lock)
                return _stored[_service].Endpoint;
        }

        public static void SetEndpoint(string endpoint) => Change(() => _stored[_service].Endpoint = endpoint ?? "");

        /// <summary>The character-model service's key (Tripo).</summary>
        public static string GetCharacterModelKey()
        {
            lock (Lock)
                return _characterModelKey;
        }

        public static void SetCharacterModelKey(string key) => Change(() => _characterModelKey = key ?? "");

        /// <summary>The speech service's key (百炼): the companion's voice, its pictures and clips.</summary>
        public static string GetSpeechKey()
        {
            lock (Lock)
                return _speechKey;
        }

        public static void SetSpeechKey(string key) => Change(() => _speechKey = key ?? "");

        /// <summary>
        /// Whether the scene agent looks at what it builds (renders the scene and checks the pictures) or writes the code straight and
        /// checks it by the numbers, which is sooner and costs less. On unless the player turned it off.
        /// </summary>
        public static bool GetSceneLooks()
        {
            lock (Lock)
                return _sceneLooks;
        }

        public static void SetSceneLooks(bool looks) => Change(() => _sceneLooks = looks);

        public static ModelEffort GetEffort(ModelArea area)
        {
            lock (Lock)
                return _efforts[(int)area];
        }

        public static void SetEffort(ModelArea area, ModelEffort effort) => Change(() => _efforts[(int)area] = effort);

        /// <summary>The name a model config gives as its OverrideGroup to belong to this part of the game.</summary>
        public static string AreaGroup(ModelArea area) => AreaGroups[(int)area];

        /// <summary>Puts the player's choices in front of every model config that names a part of the game.</summary>
        public static void Install() => ModelOverride.Set(Apply);

        public static void Uninstall() => ModelOverride.Set(null);

        // The protocol a custom service speaks, from how its address ends.
        static ModelProtocol ProtocolOfEndpoint(string endpoint)
        {
            if (endpoint.EndsWith("/messages", StringComparison.Ordinal))
                return ModelProtocol.AnthropicMessages;
            return endpoint.EndsWith("/responses", StringComparison.Ordinal) ? ModelProtocol.Responses : ModelProtocol.ChatCompletions;
        }

        static ReasoningEffort ThinkingOf(ModelEffort effort, ReasoningEffort configDefault)
        {
            switch (effort)
            {
                case ModelEffort.Off: return ReasoningEffort.None;
                case ModelEffort.Low: return ReasoningEffort.Low;
                case ModelEffort.Medium: return ReasoningEffort.Medium;
                case ModelEffort.High: return ReasoningEffort.High;
                case ModelEffort.Highest: return ReasoningEffort.Max;
                default: return configDefault;
            }
        }

        /// <summary>A model config's request copy, as the player has chosen.</summary>
        public static void Apply(ModelConfig copy)
        {
            lock (Lock)
            {
                var service = Services[_service];
                var stored = _stored[_service];
                int area = Array.IndexOf(AreaGroups, copy.OverrideGroup);
                var chosen = area >= 0 ? _efforts[area] : ModelEffort.Default;
                copy.ApiKey = stored.Key;
                copy.ReasoningReplay = service.Replay;
                copy.AdaptiveThinking = service.AdaptiveThinking;
                if (!service.ConfigConnection)
                {
                    string endpoint = stored.Endpoint.Trim();
                    copy.EndpointUrl = service.AsksForEndpoint ? endpoint : service.Endpoint;
                    copy.Protocol = service.AsksForEndpoint ? ProtocolOfEndpoint(endpoint) : service.Protocol;
                    copy.Model = service.Model;
                    copy.ReasoningFormat = service.Format;
                    if (service.AsksForEndpoint && (chosen != ModelEffort.Default || copy.Protocol == ModelProtocol.Responses))
                        copy.ReasoningFormat = copy.Protocol == ModelProtocol.AnthropicMessages ? ReasoningFormat.OutputConfigEffort
                            : ReasoningFormat.ReasoningEffort;
                    copy.CustomReasoningJson = "";
                    copy.PromptCacheMarkers = service.Cache;
                    // The services' current models refuse a temperature while thinking, or take it only at their default; a
                    // reasoning summary may need the account verified. Neither is needed here.
                    copy.OmitTemperature = true;
                    copy.RequestReasoningSummary = false;
                    if (service.MaxOutputTokens > 0)
                        copy.ContextOutputReserveTokens = Math.Min(copy.ContextOutputReserveTokens, service.MaxOutputTokens);
                }
                string model = stored.Model.Trim();
                if (model.Length > 0)
                    copy.Model = model;
                var thinking = ThinkingOf(chosen, copy.ReasoningEffort);
                if (thinking == ReasoningEffort.None)
                    thinking = service.Off;
                else if (thinking == ReasoningEffort.Max || thinking == ReasoningEffort.XHigh)
                    thinking = service.Highest;
                copy.ReasoningEffort = thinking;
            }
        }
    }
}
