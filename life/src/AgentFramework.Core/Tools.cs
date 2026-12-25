using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AgentFramework.Model;
using Newtonsoft.Json.Linq;

namespace AgentFramework.Core
{
    // What a tool is, how a call ends, and who may call what.

    /// <summary>A tool as the model and the permission rules see it.</summary>
    public sealed class ToolSpec
    {
        public string Name = "";
        public string Description = "";
        /// <summary>JSON Schema of the arguments; a call that does not fit is answered with what is wrong and never runs.</summary>
        public string InputSchemaJson = "{\"type\":\"object\",\"properties\":{}}";
        /// <summary>Changes nothing outside the agent. Default false: an unmarked tool is treated as one that changes things.</summary>
        public bool ReadOnly;
        /// <summary>
        /// May run together with the calls of the same reply next to it that may too (Claude Code's order). Left null it follows
        /// ReadOnly: read-only tools run together, the others alone and in order.
        /// </summary>
        public bool? ConcurrencySafe;
        /// <summary>A call still running after this long is stopped and reported to the model as timed out; 0 waits however long.</summary>
        public double TimeoutSeconds;
        /// <summary>A longer result is kept as a session file and the model sees its start and end: -1 follows the definition, 0 never.</summary>
        public int MaxInlineChars = -1;
        /// <summary>The result always goes to the model whole.</summary>
        public bool NeverSpill;

        public bool RunsTogether => ConcurrencySafe ?? ReadOnly;

        public ModelTool ToModelTool() => new ModelTool(Name, Description, InputSchemaJson);

        public ToolSpec Clone() => (ToolSpec)MemberwiseClone();
    }

    /// <summary>How a call ended.</summary>
    public sealed class ToolOutcome
    {
        public bool Success;
        /// <summary>JSON text for the model (on failure: what the tool said besides the error, sent as diagnostics).</summary>
        public string Result = "{}";
        public string Error = "";
        /// <summary>A failure the model can fix by changing the call (default); false stops the turn: the tool is broken.</summary>
        public bool Retryable = true;
        /// <summary>Stopped rather than failed.</summary>
        public bool Cancelled;
        /// <summary>A successful call that ends the turn with this message.</summary>
        public string FinalMessage = "";
        /// <summary>Images the model sees with the result (a picture of the scene); they follow the batch's results as an observation.</summary>
        public List<ContentPart> Images = new List<ContentPart>();
        /// <summary>The text before the images; empty: "Generated observation from tool call …".</summary>
        public string ImageNote = "";

        /// <summary>A successful outcome; anything but a string is written as compact JSON.</summary>
        public static ToolOutcome Ok(object result, IEnumerable<ContentPart> images = null, string finalMessage = "") => new ToolOutcome
        {
            Success = true,
            Result = result is string text ? text : result is JToken token ? Json.Write(token) : Json.Write(JToken.FromObject(result ?? new JObject())),
            Images = images?.ToList() ?? new List<ContentPart>(),
            FinalMessage = finalMessage ?? "",
        };

        public static ToolOutcome Fail(string error, bool retryable = true) =>
            new ToolOutcome { Success = false, Error = error ?? "", Retryable = retryable };

        public static ToolOutcome Stopped(string message) => new ToolOutcome { Success = false, Error = message ?? "", Cancelled = true };
    }

    /// <summary>Everything a call may use, handed in explicitly.</summary>
    public sealed class ToolContext
    {
        public ToolInvocation Call;
        public AgentSession Session;
        /// <summary>Cancelled when the turn is interrupted or the call times out.</summary>
        public CancellationToken Cancellation;

        public IProjectFiles Files => Session?.Files;
    }

    public interface ITool
    {
        ToolSpec Spec { get; }
        /// <summary>
        /// Runs a call whose arguments were checked against the schema. Starts on the session's scheduler (one at a time per
        /// session tree): work that takes long or blocks belongs in Task.Run or on the host's own thread.
        /// </summary>
        Task<ToolOutcome> ExecuteAsync(JObject arguments, ToolContext context);
    }

    /// <summary>A host's set of tools, handed to a session; a definition names which of them its agent has.</summary>
    public interface IToolProvider
    {
        IEnumerable<ITool> Tools { get; }
    }

    public sealed class ToolProvider : IToolProvider
    {
        readonly List<ITool> _tools;

        public ToolProvider(params ITool[] tools) => _tools = tools.ToList();
        public ToolProvider(IEnumerable<ITool> tools) => _tools = tools.ToList();

        public IEnumerable<ITool> Tools => _tools;
    }

    /// <summary>A tool made of a function.</summary>
    public sealed class FunctionTool : ITool
    {
        readonly Func<JObject, ToolContext, Task<ToolOutcome>> _execute;

        public FunctionTool(ToolSpec spec, Func<JObject, ToolContext, Task<ToolOutcome>> execute)
        {
            Spec = spec;
            _execute = execute;
        }

        public FunctionTool(ToolSpec spec, Func<JObject, ToolContext, ToolOutcome> execute)
            : this(spec, (a, c) => Task.FromResult(execute(a, c)))
        {
        }

        public ToolSpec Spec { get; }
        public Task<ToolOutcome> ExecuteAsync(JObject arguments, ToolContext context) => _execute(arguments, context);
    }

    /// <summary>Which calls a rule covers: a tool name, a prefix ending in *, or * alone; and optionally text its arguments contain.</summary>
    public sealed class PermissionRule
    {
        public string Tool = "";
        public string ArgumentsContain = "";

        public bool Matches(ToolInvocation call)
        {
            bool named = Tool.EndsWith("*", StringComparison.Ordinal)
                ? call.Name.StartsWith(Tool.Substring(0, Tool.Length - 1), StringComparison.Ordinal)
                : call.Name == Tool;
            return named && (string.IsNullOrEmpty(ArgumentsContain) || (call.ArgumentsJson ?? "").Contains(ArgumentsContain));
        }
    }

    /// <summary>
    /// Who may call what. The only mode is Claude Code's dontAsk: every tool the definition gives its agent is allowed, except
    /// what a deny rule covers; nothing asks. A host can still refuse a call through SessionOptions.PermissionHook.
    /// </summary>
    public sealed class PermissionPolicy
    {
        public List<PermissionRule> Deny = new List<PermissionRule>();

        /// <summary>Null when the call may run; otherwise why not.</summary>
        public string Decide(ToolInvocation call)
        {
            foreach (var rule in Deny)
                if (rule.Matches(call))
                    return string.IsNullOrEmpty(rule.ArgumentsContain)
                        ? $"A permission rule denies {rule.Tool}."
                        : $"A permission rule denies {rule.Tool} with \"{rule.ArgumentsContain}\" in its arguments.";
            return null;
        }
    }

    /// <summary>Asked before each call that the definition allows; returns null to let it run, or why it may not.</summary>
    public delegate string PermissionHook(AgentSession session, ToolInvocation call);

    /// <summary>Results too long for the conversation (AgentDefinition.ToolOutput).</summary>
    public sealed class ToolOutputPolicy
    {
        /// <summary>0: results always go to the model whole. A tool may set its own (ToolSpec.MaxInlineChars).</summary>
        public int MaxInlineChars;
        public int HeadChars = 1500;
        public int TailChars = 500;
        /// <summary>Also keep long failures as files.</summary>
        public bool SpillFailures;

        /// <summary>The limit past which a tool's result is kept as a file; 0 never.</summary>
        public int LimitFor(ToolSpec spec)
        {
            if (spec.NeverSpill)
                return 0;
            return spec.MaxInlineChars >= 0 ? spec.MaxInlineChars : MaxInlineChars;
        }

        /// <summary>The session file a call's long result is kept as.</summary>
        public static string SavedOutputPath(string callId) => "outputs/" + Regex.Replace(callId ?? "", "[^A-Za-z0-9_-]", "_") + ".txt";
    }
}
