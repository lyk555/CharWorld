using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AgentFramework.Model;
using Newtonsoft.Json.Linq;

namespace AgentFramework.Core
{
    // Checks: conditions in the check slots of an agent's turn nodes (hooks, as Claude Code calls them). A check is
    // data in the graph ({"kind": ..., settings}); its kind comes from a registry. It never changes the loop itself: it passes,
    // blocks with a reason, or adds context, and what that does depends on where it was asked.

    /// <summary>
    /// Where a check is asked.
    /// Message: a user message arrives (Add Message's messageChecks); Block drops it, a context goes in with it.
    /// BeforeTool: before a call runs (Run Tools); Deny or Block refuses it with the reason; UpdatedArguments changes what it runs with.
    /// AfterTool: after a call; Block adds the reason to what the model sees next; UpdatedResult replaces the result.
    /// AfterTools: every call of one reply has its result; Block ends the turn with the reason.
    /// BeforeEnd: the model wants to end the turn (Check Before End); Block keeps it going with the reason.
    /// </summary>
    public enum CheckPoint
    {
        Message,
        BeforeTool,
        AfterTool,
        AfterTools,
        BeforeEnd,
    }

    public enum CheckVerdict
    {
        Pass,
        Deny,
        Block,
    }

    public sealed class CheckAnswer
    {
        public CheckVerdict Verdict = CheckVerdict.Pass;
        /// <summary>Why: shown to the model on deny and block.</summary>
        public string Reason = "";
        /// <summary>Text the model sees next.</summary>
        public string Context = "";
        /// <summary>BeforeTool: the complete new arguments.</summary>
        public JObject UpdatedArguments;
        /// <summary>AfterTool: what the model sees instead of the result.</summary>
        public string UpdatedResult;

        public static CheckAnswer Pass() => new CheckAnswer();
        public static CheckAnswer PassWithContext(string context) => new CheckAnswer { Context = context ?? "" };
        public static CheckAnswer Block(string reason) => new CheckAnswer { Verdict = CheckVerdict.Block, Reason = reason ?? "" };
        public static CheckAnswer Deny(string reason) => new CheckAnswer { Verdict = CheckVerdict.Deny, Reason = reason ?? "" };
    }

    /// <summary>What a check looks at.</summary>
    public sealed class CheckSubject
    {
        public CheckPoint Point;
        /// <summary>The message (Message) or the reply (BeforeEnd).</summary>
        public string Text = "";
        public ToolInvocation Call;
        /// <summary>AfterTool: how the call ended and what the model would see.</summary>
        public bool ResultSuccess;
        public string ResultContent = "";
        /// <summary>BeforeEnd: a check already kept this turn going since the last tool call.</summary>
        public bool KeptGoing;
    }

    public sealed class CheckContext
    {
        public CheckSubject Subject;
        public AgentSession Session;
        /// <summary>The check as the graph holds it: its kind and that kind's settings.</summary>
        public JObject Config;
    }

    public interface ICheckKind
    {
        string Kind { get; }
        /// <summary>Returning null passes.</summary>
        Task<CheckAnswer> CheckAsync(CheckContext context);
    }

    /// <summary>A check made of a function.</summary>
    public sealed class FunctionCheck : ICheckKind
    {
        readonly Func<CheckContext, CheckAnswer> _check;

        public FunctionCheck(string kind, Func<CheckContext, CheckAnswer> check)
        {
            Kind = kind;
            _check = check;
        }

        public string Kind { get; }
        public Task<CheckAnswer> CheckAsync(CheckContext context) => Task.FromResult(_check(context));
    }

    public sealed class CheckRegistry
    {
        readonly Dictionary<string, ICheckKind> _kinds = new Dictionary<string, ICheckKind>();

        public CheckRegistry(IEnumerable<ICheckKind> kinds = null)
        {
            foreach (var kind in kinds ?? Array.Empty<ICheckKind>())
                _kinds[kind.Kind] = kind;
        }

        public ICheckKind Get(string kind) => kind != null && _kinds.TryGetValue(kind, out var found) ? found : null;

        public CheckRegistry With(params ICheckKind[] kinds) => new CheckRegistry(_kinds.Values.Concat(kinds));

        /// <summary>The framework's own: the task list reminder.</summary>
        public static CheckRegistry Default => new CheckRegistry(new ICheckKind[] { new TaskListReminder() });
    }

    public sealed class MergedAnswers
    {
        public bool Any;
        public string Reasons = "";
        public string Context = "";
    }

    public static class Checks
    {
        /// <summary>The checks in a slot of a node's settings: objects with a "kind".</summary>
        public static List<JObject> Of(JObject config, string slot)
        {
            if (config == null || !(config[slot] is JArray list))
                return new List<JObject>();
            return list.OfType<JObject>().Where(c => c["kind"]?.Type == JTokenType.String).ToList();
        }

        /// <summary>Asks each check in order; their answers in order. A check of an unknown kind, or one that throws, blocks and says so.</summary>
        public static async Task<List<CheckAnswer>> RunAsync(AgentSession session, CheckRegistry registry, IReadOnlyList<JObject> checks,
            CheckSubject subject)
        {
            var answers = new List<CheckAnswer>();
            foreach (var config in checks ?? Array.Empty<JObject>())
            {
                string kindName = (string)config["kind"];
                var kind = registry.Get(kindName);
                if (kind == null)
                {
                    answers.Add(CheckAnswer.Block($"The check {kindName} is not registered."));
                    continue;
                }
                try
                {
                    answers.Add(await kind.CheckAsync(new CheckContext { Subject = subject, Session = session, Config = config }) ??
                                CheckAnswer.Pass());
                }
                catch (Exception e)
                {
                    answers.Add(CheckAnswer.Block($"The check {kindName} failed: {e.Message}"));
                }
            }
            return answers;
        }

        /// <summary>Whether any answer has one of the verdicts; the reasons of those answers and every answer's context, joined.</summary>
        public static MergedAnswers Merge(IEnumerable<CheckAnswer> answers, params CheckVerdict[] verdicts)
        {
            var merged = new MergedAnswers();
            foreach (var answer in answers)
            {
                if (verdicts.Contains(answer.Verdict))
                {
                    merged.Any = true;
                    if (!string.IsNullOrEmpty(answer.Reason))
                        merged.Reasons += (merged.Reasons.Length > 0 ? "\n" : "") + answer.Reason;
                }
                if (!string.IsNullOrEmpty(answer.Context))
                    merged.Context += (merged.Context.Length > 0 ? "\n\n" : "") + answer.Context;
            }
            return merged;
        }
    }

    /// <summary>
    /// After Tool: when RemindAfter replies (default 10) have gone by without TaskCreate or TaskUpdate (or since the last
    /// reminder), as Claude Code reminds of its todo list: an unfinished list goes to the model with a reminder to keep it
    /// current; an empty one, with a reminder to make one when the work has several steps (remindWhenEmpty, default
    /// true). A list whose tasks are all done is left alone. Once a reply, with its first call's result; it never blocks.
    /// Settings: remindAfter, reminder ({tasks} is filled in), remindWhenEmpty, emptyReminder.
    /// </summary>
    public sealed class TaskListReminder : ICheckKind
    {
        public const string KindName = "TaskListReminder";

        public const string DefaultReminder =
            "Your task list has not changed for a while. Mark each task completed as soon as it is done and the one " +
            "you are on in_progress, and change the list when the plan changes. Still open:\n{tasks}";

        public const string DefaultEmptyReminder =
            "Your task list is empty. If this work has several steps, make a list with TaskCreate and keep it " +
            "current as you go (in_progress, then completed); if it does not, carry on.";

        public string Kind => KindName;

        static string Left(string s, int n) => s.Length <= n ? s : s.Substring(0, n);

        public Task<CheckAnswer> CheckAsync(CheckContext context)
        {
            var config = context.Config ?? new JObject();
            var session = context.Session;
            int remindAfter = config["remindAfter"] is JValue r && (r.Type == JTokenType.Integer || r.Type == JTokenType.Float) ? (int)(double)r : 10;
            if (context.Subject.Point != CheckPoint.AfterTool || remindAfter < 1)
                return Task.FromResult(CheckAnswer.Pass());
            string reminder = config.Str("reminder") ?? DefaultReminder;
            string emptyReminder = config.Str("emptyReminder") ?? DefaultEmptyReminder;
            bool remindWhenEmpty = !(config["remindWhenEmpty"] is JValue w && w.Type == JTokenType.Boolean && !(bool)w);
            var open = new StringBuilder();
            var tasks = session.TasksInternal;
            foreach (var task in tasks)
                if (task.Status != AgentTaskStatus.Completed)
                    open.Append($"- [{AgentTask.StatusName(task.Status)}] #{task.Id} {task.Subject}\n");
            bool empty = tasks.Count == 0;
            if (empty ? !remindWhenEmpty : open.Length == 0)
                return Task.FromResult(CheckAnswer.Pass());
            // Replies back to the last one that used the task tools, or to the last reminder of either kind (its first words).
            int at = reminder.IndexOf("{tasks}", StringComparison.Ordinal);
            var markers = new[] { at < 0 ? "" : Left(reminder, Math.Min(at, 48)).Trim(), Left(emptyReminder, 48).Trim() }
                .Where(m => m.Length > 0)
                .ToList();
            var messages = session.ConversationInternal;
            int replies = 0;
            for (int i = messages.Count - 1; i >= 0; --i)
            {
                var message = messages[i];
                var calls = ToolCallsJson.Parse(message);
                if (message.Role == MessageRole.Assistant && calls.Count > 0)
                {
                    // Once a reply: with its first call's result.
                    if (replies == 0 && calls[0].Id != context.Subject.Call?.Id)
                        return Task.FromResult(CheckAnswer.Pass());
                    if (calls.Any(c => c.Name == "TaskCreate" || c.Name == "TaskUpdate"))
                        break;
                    ++replies;
                }
                else if (markers.Any(m => message.Content.Contains(m)))
                    break;
            }
            if (replies < remindAfter)
                return Task.FromResult(CheckAnswer.Pass());
            return Task.FromResult(CheckAnswer.PassWithContext(empty ? emptyReminder : reminder.Replace("{tasks}", open.ToString().TrimEnd())));
        }
    }
}
