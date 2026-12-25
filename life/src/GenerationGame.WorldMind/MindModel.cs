using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgentFramework.Model;
using GenerationGame.ModelSettings;
using GenerationGame.WorldLife;
using Settings = GenerationGame.ModelSettings.ModelSettings;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldMind
{
    /// <summary>
    /// One thing a mind is asked (Docs/SocialSim_Architecture_20261204.md 3.2): its kind (night, voice, interview), whose it is, the
    /// shared text (the same for the whole town, so it is cached) and this person's. Facts are what the text was made from, for a mind
    /// that does not read (StandInMind).
    /// </summary>
    public sealed class MindAsk
    {
        public string Kind = "", Who = "", System = "", User = "";
        public int Day;
        /// <summary>Room for the answer, reasoning included: a night in a strained town took up to 7700 and 7 of 156 ran out at 8000.</summary>
        public int MaxTokens = 16000;
        /// <summary>Answered straight away, without the model's thinking first (the night: most of what it cost was the thinking);
        /// unless the player has chosen how much the people think, which then holds.</summary>
        public bool Quick;
        public MindFacts Facts;
        /// <summary>For a talk: the talk, and how many lines were said before this one.</summary>
        public LifeTalkAsk Talk;
        public int Turn;
    }

    /// <summary>The answer: its text, or why there is none; what it cost.</summary>
    public sealed class MindReply
    {
        public string Text = "", Error = "", Model = "";
        public long InputTokens, CachedTokens, OutputTokens;
        public double Seconds;
        /// <summary>Not asked: the answer another world asked the same question for (MindAhead's lead), taken from the record.</summary>
        public bool Reused;
    }

    /// <summary>Whatever answers for the residents: a model, or a stand-in that does not ask one.</summary>
    public interface IMindModel
    {
        string Name { get; }
        Task<MindReply> AskAsync(MindAsk ask, CancellationToken cancel);
    }

    /// <summary>A model on the project's model interface: one question, one answer, no tools; the shared text first, so it is cached.</summary>
    public sealed class ModelMind : IMindModel
    {
        readonly IModelProvider _model;

        readonly CancellationTokenSource _stop = new CancellationTokenSource();

        public ModelMind(IModelProvider model) => _model = model;

        /// <summary>
        /// Why asking stopped for good: the account has no balance or the key is refused, so every further question would fail the same
        /// way. Empty while asking works; once set, questions are not sent and Stopping is cancelled.
        /// </summary>
        public string Stopped { get; private set; } = "";

        /// <summary>Cancelled when Stopped is set, for a run that should end rather than go on by habit.</summary>
        public CancellationToken Stopping => _stop.Token;

        public string Name => _model.Config.Model.Length > 0 ? _model.Config.Model : _model.Config.Name;

        public async Task<MindReply> AskAsync(MindAsk ask, CancellationToken cancel)
        {
            var clock = Stopwatch.StartNew();
            var reply = new MindReply { Model = Name };
            if (Stopped.Length > 0)
            {
                reply.Error = Stopped;
                return reply;
            }
            try
            {
                var options = new ModelRequestOptions { CancellationToken = cancel, AgentName = "mind." + ask.Kind, MaxOutputTokens = ask.MaxTokens, CacheConversationPrefix = true };
                if (ask.Quick && Settings.GetEffort(ModelArea.People) == ModelEffort.Default)
                {
                    options.OverrideReasoningEffort = true;
                    options.ReasoningEffort = ReasoningEffort.None;
                }
                var response = await _model.Start(new List<AgentMessage> { AgentMessage.System(ask.System), AgentMessage.User(ask.User) }, Array.Empty<ModelTool>(), options)
                    .Completion.ConfigureAwait(false);
                reply.InputTokens = response.Usage.InputTokens;
                reply.CachedTokens = Math.Max(0, response.Usage.CachedInputTokens);
                reply.OutputTokens = response.Usage.OutputTokens;
                if (response.Succeeded)
                    reply.Text = response.AssistantMessage;
                else
                {
                    reply.Error = response.Cancelled ? "cancelled" : response.ErrorMessage;
                    if (response.ErrorCategory == ErrorCategory.QuotaExhausted || response.ErrorCategory == ErrorCategory.Authentication)
                    {
                        Stopped = reply.Error;
                        _stop.Cancel();
                    }
                }
            }
            catch (Exception e)
            {
                reply.Error = e.Message;
            }
            reply.Seconds = clock.Elapsed.TotalSeconds;
            return reply;
        }

        /// <summary>
        /// The residents' model: the settings' "人物交互" area (the player's service, key, model and thinking for it apply, as for the
        /// people of a story and the walk's free talk). Install ModelSettings first.
        /// </summary>
        public static ModelConfig Config() => new ModelConfig
        {
            Name = "world.mind",
            Protocol = ModelProtocol.AnthropicMessages,
            EndpointUrl = "https://api.deepseek.com/anthropic/v1/messages",
            Model = "deepseek-flash",
            PromptCacheMarkers = PromptCacheMarkers.Anthropic,
            ReasoningFormat = ReasoningFormat.OutputConfigEffort,
            OverrideGroup = Settings.AreaGroup(ModelArea.People),
            ReasoningEffort = ReasoningEffort.Low,
            TimeoutSeconds = 90,
            StreamResponse = false,
        };
    }

    /// <summary>
    /// Answers without a model, from the facts the question was made from: the habit as the plan, the day's weightiest things as what
    /// they keep, cooler toward whoever they quarrelled with. For trying the whole round (the town lived, the minds asked, the answers
    /// taken, the log written) without spending anything; nothing it says is worth reading as a person.
    /// </summary>
    public sealed class StandInMind : IMindModel
    {
        public string Name => "stand-in";

        public Task<MindReply> AskAsync(MindAsk ask, CancellationToken cancel)
        {
            var f = ask.Facts;
            string text;
            switch (ask.Kind)
            {
                case "voice":
                    text = new JObject { ["answers"] = new JArray(MindAsks.VoiceQuestions.Select(q => "（" + f.Name + "照常答）")) }.ToString();
                    break;
                case "talk":
                    var t = ask.Talk;
                    bool began = ask.Who == t.A;
                    var act = new JObject { ["kind"] = "none", ["amount"] = 0, ["days"] = 0 };
                    double anger = began ? .2 : .3;
                    if (!began)
                    {
                        if (t.Kind == "collect")
                        {
                            if (f.Money >= t.Owed) { act["kind"] = "pay"; act["amount"] = t.Owed; }
                            else { act["kind"] = "promise"; act["days"] = 3; }
                        }
                        else
                        {
                            // Called to account, he is beside himself (the world may make a row of it); anything else, he takes it.
                            act["kind"] = t.Kind == "confront" ? "none" : "accept";
                            if (t.Kind == "confront")
                                anger = 1;
                        }
                    }
                    text = new JObject { ["think"] = began ? "得把话说开" : "就这样吧", ["say"] = began ? "（" + f.Name + "开口）" : "（" + f.Name + "回话）", ["anger"] = anger, ["act"] = act, ["end"] = !began }.ToString();
                    break;
                case "react":
                    text = new JObject { ["think"] = "先这样吧", ["act"] = "none" }.ToString();
                    break;
                case "referee":
                    // Done as said, seen by whoever is by.
                    text = new JObject
                    {
                        ["ok"] = true, ["why"] = "照规矩做了", ["minutes"] = 20,
                        ["ops"] = new JArray(new JObject { ["op"] = "seen", ["text"] = f.Name + "做了一件事" }),
                    }.ToString();
                    break;
                case "invent":
                    text = new JObject { ["can"] = false, ["why"] = "眼下还做不来" }.ToString();
                    break;
                case "interview":
                    text = f.Owes.Count > 0 ? "我欠" + string.Join("、", f.Owes.Select(o => o.Name + " " + o.Amount + " 文")) + "。"
                        : f.Owed.Count > 0 ? string.Join("、", f.Owed.Select(o => o.Name)) + "欠我的。" : "没什么。";
                    break;
                default:
                    var keep = f.Today.OrderByDescending(m => m.Weight).Take(2).Select(m => new JObject { ["text"] = m.Text, ["weight"] = m.Weight });
                    var cooler = f.Today.Where(m => m.Text.Contains("吵")).SelectMany(m => m.With).Where(w => w != f.Id).Distinct()
                        .Select(w => new JObject { ["who"] = w, ["toward"] = "cooler", ["words"] = "吵过一架" });
                    var day = f.Habit.Select(s => new JObject { ["from"] = Clock(s.From), ["at"] = s.At, ["doing"] = s.Doing, ["why"] = "照平常" });
                    text = new JObject
                    {
                        ["remember"] = new JArray(keep), ["self"] = f.Name + "照常过日子。", ["concerns"] = new JArray(f.Owes.Select(o => "还欠" + o.Name + "的钱")),
                        ["views"] = new JArray(cooler), ["plan"] = "照平常过。", ["day"] = new JArray(day),
                    }.ToString();
                    break;
            }
            return Task.FromResult(new MindReply { Text = text, Model = Name, InputTokens = (ask.System.Length + ask.User.Length) / 2, OutputTokens = text.Length / 2 });
        }

        static string Clock(double hour) => $"{(int)hour}:{(int)Math.Round(hour % 1 * 60):00}";
    }
}
