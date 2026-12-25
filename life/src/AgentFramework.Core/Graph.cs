using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AgentFramework.Model;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AgentFramework.Core
{
    // The flow graph: how an agent works is data. A graph is nodes, links and variables; a node's kind comes from a registry;
    // the executor runs a line of execution from Start, each node finishing through a named outlet that picks the link to
    // follow. An unlinked outlet ends that line; an unlinked failure ends the run as failed. Several links from one outlet run
    // at the same time.

    public enum GraphValueType
    {
        Text,
        Integer,
        Number,
        Boolean,
        Json,
    }

    /// <summary>One variable of a graph's blackboard. Values travel as text; the type decides which text it takes.</summary>
    public sealed class GraphVariable
    {
        public string Name = "";
        public GraphValueType Type = GraphValueType.Text;
        /// <summary>What a run starts with; empty: the type's own empty value ("", 0, 0, false, null).</summary>
        public string Default = "";
        public string Description = "";

        public GraphVariable Clone() => (GraphVariable)MemberwiseClone();
    }

    public sealed class GraphNode
    {
        /// <summary>Unique within the graph; links name nodes by it.</summary>
        public string Id = "";
        /// <summary>Which entry of the registry runs it.</summary>
        public string Kind = "";
        /// <summary>For templates ({node:Name}) and traces; the id when empty.</summary>
        public string Name = "";
        /// <summary>The kind's settings, check slots included.</summary>
        public JObject Config = new JObject();
        /// <summary>Also writes the node's output to this variable.</summary>
        public string OutputVariable = "";

        [JsonIgnore]
        public string DisplayName => string.IsNullOrEmpty(Name) ? Id : Name;

        public GraphNode Clone()
        {
            var copy = (GraphNode)MemberwiseClone();
            copy.Config = (JObject)(Config ?? new JObject()).DeepClone();
            return copy;
        }
    }

    /// <summary>A line from one outlet of a node to the node that runs next.</summary>
    public sealed class GraphLink
    {
        public string From = "";
        public string Outlet = "";
        public string To = "";

        public GraphLink() { }

        public GraphLink(string from, string outlet, string to)
        {
            From = from;
            Outlet = outlet;
            To = to;
        }
    }

    public sealed class AgentGraph
    {
        public string Name = "";
        public List<GraphNode> Nodes = new List<GraphNode>();
        public List<GraphLink> Links = new List<GraphLink>();
        public List<GraphVariable> Variables = new List<GraphVariable>();

        public GraphNode Find(string id) => Nodes.FirstOrDefault(n => n.Id == id);

        public AgentGraph Clone() => new AgentGraph
        {
            Name = Name,
            Nodes = Nodes.Select(n => n.Clone()).ToList(),
            Links = Links.Select(l => new GraphLink(l.From, l.Outlet, l.To)).ToList(),
            Variables = Variables.Select(v => v.Clone()).ToList(),
        };
    }

    /// <summary>How a node finished: the outlet it takes and what it gives the next node.</summary>
    public sealed class NodeResult
    {
        public const string Done = "Done";
        public const string Failed = "Failed";

        public string Outlet = Done;
        public string Output = "";
        /// <summary>With outlet Failed.</summary>
        public string Error = "";
        public ErrorCategory Category = ErrorCategory.None;

        public static NodeResult Finish(string output = "") => new NodeResult { Outlet = Done, Output = output ?? "" };
        public static NodeResult Take(string outlet, string output = "") => new NodeResult { Outlet = outlet, Output = output ?? "" };

        public static NodeResult Fail(string error, ErrorCategory category = ErrorCategory.Unknown) =>
            new NodeResult { Outlet = Failed, Error = error ?? "", Category = category };
    }

    /// <summary>What a running node sees. Services is whatever the run was started with (a session, for the turn-step nodes).</summary>
    public sealed class NodeContext<TServices>
    {
        internal Func<string, bool> Linked;
        internal Func<string, string> Get;
        internal Func<string, string, string> Set;
        internal Func<string, string> Output;
        internal Func<string, string> Resolve;

        public GraphNode Node { get; internal set; }
        public string Name { get; internal set; }
        public JObject Config { get; internal set; }
        public AgentGraph Graph { get; internal set; }
        public TServices Services { get; internal set; }
        /// <summary>Cancelled when the run stops; a node that waits must stop waiting.</summary>
        public CancellationToken Cancellation { get; internal set; }
        /// <summary>The graph's input ({input}).</summary>
        public string Input { get; internal set; }
        /// <summary>What the previous node on this line gave ({last_output}), whether it succeeded, and why not.</summary>
        public string LastOutput { get; internal set; }
        public bool LastSucceeded { get; internal set; }
        public string LastError { get; internal set; }
        public ErrorCategory LastErrorCategory { get; internal set; }
        /// <summary>How many times this node ran before, in this run.</summary>
        public int ExecutionIndex { get; internal set; }

        public bool IsLinked(string outlet) => Linked(outlet);
        public string GetVariable(string name) => Get(name);
        /// <summary>Null when set; otherwise why the declared type refuses the value.</summary>
        public string SetVariable(string name, string value) => Set(name, value);
        public string NodeOutput(string name) => Output(name);
        /// <summary>The template with {input}, {last_output}, {variable}, {var:x} and {node:Name} filled in.</summary>
        public string ResolveTemplate(string template) => Resolve(template ?? "");

        public string ConfigString(string key, string otherwise = "") =>
            Config != null && Config.TryGetValue(key, out var v) && v.Type == JTokenType.String ? (string)v : otherwise;

        public bool ConfigBool(string key, bool otherwise = false) =>
            Config != null && Config.TryGetValue(key, out var v) && v.Type == JTokenType.Boolean ? (bool)v : otherwise;

        public double ConfigNumber(string key, double otherwise) =>
            Config != null && Config.TryGetValue(key, out var v) && (v.Type == JTokenType.Integer || v.Type == JTokenType.Float)
                ? (double)v
                : otherwise;
    }

    public interface INodeKind<TServices>
    {
        string Kind { get; }
        /// <summary>Every outlet the node may finish with, for the graph check. Failed is always possible.</summary>
        IReadOnlyList<string> Outlets { get; }
        /// <summary>May wait for something outside the graph (a model, a tool, a message). Every loop of a graph needs one.</summary>
        bool CanWait { get; }
        Task<NodeResult> ExecuteAsync(NodeContext<TServices> context);
    }

    /// <summary>A node kind made of a function: the shortest way for a host to add one.</summary>
    public sealed class NodeKind<TServices> : INodeKind<TServices>
    {
        readonly Func<NodeContext<TServices>, Task<NodeResult>> _execute;

        public NodeKind(string kind, IReadOnlyList<string> outlets, bool canWait, Func<NodeContext<TServices>, Task<NodeResult>> execute)
        {
            Kind = kind;
            Outlets = outlets;
            CanWait = canWait;
            _execute = execute;
        }

        public NodeKind(string kind, IReadOnlyList<string> outlets, Func<NodeContext<TServices>, NodeResult> execute)
            : this(kind, outlets, false, c => Task.FromResult(execute(c)))
        {
        }

        public string Kind { get; }
        public IReadOnlyList<string> Outlets { get; }
        public bool CanWait { get; }
        public Task<NodeResult> ExecuteAsync(NodeContext<TServices> context) => _execute(context);
    }

    public sealed class NodeRegistry<TServices>
    {
        readonly Dictionary<string, INodeKind<TServices>> _kinds = new Dictionary<string, INodeKind<TServices>>();

        public NodeRegistry(IEnumerable<INodeKind<TServices>> kinds = null)
        {
            foreach (var kind in kinds ?? Array.Empty<INodeKind<TServices>>())
                _kinds[kind.Kind] = kind;
        }

        public NodeRegistry<TServices> Register(INodeKind<TServices> kind)
        {
            _kinds[kind.Kind] = kind;
            return this;
        }

        public INodeKind<TServices> Get(string kind) => kind != null && _kinds.TryGetValue(kind, out var found) ? found : null;

        /// <summary>A copy with more kinds, leaving this one as it is.</summary>
        public NodeRegistry<TServices> With(params INodeKind<TServices>[] kinds) => new NodeRegistry<TServices>(_kinds.Values.Concat(kinds));

        public IEnumerable<string> Kinds => _kinds.Keys;
    }

    public sealed class GraphRunOptions
    {
        public string Input = "";
        public CancellationToken Cancellation;
        /// <summary>Values for variables, over their defaults.</summary>
        public IReadOnlyDictionary<string, string> Variables;
        public Action<TraceEvent> OnTrace;
    }

    public enum GraphRunStatus
    {
        Completed,
        Failed,
        Cancelled,
    }

    public sealed class GraphRunResult
    {
        public GraphRunStatus Status;
        /// <summary>The output of the last node that ran.</summary>
        public string Output = "";
        public string Error = "";
        public ErrorCategory Category = ErrorCategory.None;
        public Dictionary<string, string> Variables = new Dictionary<string, string>();
    }

    public static class GraphExecutor
    {
        public const string StartKind = "Start";

        /// <summary>The node every graph begins at.</summary>
        public static INodeKind<TServices> StartNode<TServices>() =>
            new NodeKind<TServices>(StartKind, new[] { NodeResult.Done }, c => NodeResult.Finish(c.Input));

        static string EmptyValue(GraphValueType type)
        {
            switch (type)
            {
                case GraphValueType.Integer:
                case GraphValueType.Number:
                    return "0";
                case GraphValueType.Boolean:
                    return "false";
                case GraphValueType.Json:
                    return "null";
                default:
                    return "";
            }
        }

        /// <summary>The text a variable of the type keeps for the value, or why the value is not one (error set, null returned).</summary>
        public static string NormalizeValue(GraphValueType type, string value, out string error)
        {
            error = null;
            value = value ?? "";
            string trimmed = value.Trim();
            switch (type)
            {
                case GraphValueType.Text:
                    return value;
                case GraphValueType.Integer:
                    if (Regex.IsMatch(trimmed, @"^[+-]?\d+$") && long.TryParse(trimmed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long l))
                        return l.ToString(CultureInfo.InvariantCulture);
                    error = $"\"{value}\" is not an integer.";
                    return null;
                case GraphValueType.Number:
                    if (trimmed.Length > 0 && double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) &&
                        !double.IsNaN(d) && !double.IsInfinity(d))
                        return d.ToString("R", CultureInfo.InvariantCulture);
                    error = $"\"{value}\" is not a number.";
                    return null;
                case GraphValueType.Boolean:
                    if (trimmed == "true" || trimmed == "false")
                        return trimmed;
                    error = $"\"{value}\" is not true or false.";
                    return null;
                default:
                {
                    var token = Json.Parse(trimmed);
                    if (token != null)
                        return Json.Write(token);
                    error = $"\"{(value.Length > 80 ? value.Substring(0, 80) : value)}\" is not JSON.";
                    return null;
                }
            }
        }

        /// <summary>What is wrong with a graph before it runs: unknown kinds and nodes, outlets a kind does not have, loops that never wait.</summary>
        public static List<string> Validate<TServices>(AgentGraph graph, NodeRegistry<TServices> registry)
        {
            var errors = new List<string>();
            var byId = new Dictionary<string, GraphNode>();
            foreach (var node in graph.Nodes)
            {
                if (byId.ContainsKey(node.Id))
                    errors.Add($"Two nodes have the id {node.Id}.");
                byId[node.Id] = node;
                if (registry.Get(node.Kind) == null)
                    errors.Add($"Node {node.DisplayName} is of an unknown kind: {node.Kind}.");
            }
            int starts = graph.Nodes.Count(n => n.Kind == StartKind);
            if (starts != 1)
                errors.Add($"A graph has exactly one Start node; this one has {starts}.");
            foreach (var link in graph.Links)
            {
                byId.TryGetValue(link.From, out var from);
                if (from == null)
                    errors.Add($"A link leaves a node that does not exist: {link.From}.");
                if (!byId.ContainsKey(link.To))
                    errors.Add($"A link goes to a node that does not exist: {link.To}.");
                var kind = from != null ? registry.Get(from.Kind) : null;
                if (kind != null && link.Outlet != NodeResult.Failed && !kind.Outlets.Contains(link.Outlet))
                    errors.Add($"Node {from.DisplayName} ({from.Kind}) has no outlet {link.Outlet}.");
            }
            // A loop made only of nodes that never wait would spin without end.
            bool Instant(string id) => byId.TryGetValue(id, out var n) && registry.Get(n.Kind) is INodeKind<TServices> k && !k.CanWait;
            var state = new Dictionary<string, int>();
            bool Visit(string id)
            {
                state.TryGetValue(id, out int s);
                if (s == 1)
                    return true;
                if (s == 2)
                    return false;
                state[id] = 1;
                foreach (var link in graph.Links)
                    if (link.From == id && Instant(link.To) && Visit(link.To))
                        return true;
                state[id] = 2;
                return false;
            }
            foreach (var node in graph.Nodes)
                if (Instant(node.Id) && Visit(node.Id))
                {
                    errors.Add($"The graph has a loop through {node.DisplayName} in which no node waits for anything; it would never end.");
                    break;
                }
            return errors;
        }

        sealed class Line
        {
            public string LastOutput = "";
            public bool LastSucceeded = true;
            public string LastFailedNode = "";
            public string LastError = "";
            public ErrorCategory LastErrorCategory = ErrorCategory.None;

            public Line Copy() => (Line)MemberwiseClone();
        }

        // Not a limit: after this many nodes in a row a line lets other work run, so a burst of nodes that finish at once does
        // not hold up everything else.
        const int StepsBeforeYield = 64;
        static readonly Regex TemplateKey = new Regex(@"\{([^{}\s]+)\}");

        /// <summary>Runs a graph to its end. Never throws for a node that fails or throws: that is a failed run.</summary>
        public static async Task<GraphRunResult> RunAsync<TServices>(AgentGraph graph, NodeRegistry<TServices> registry, TServices services,
            GraphRunOptions options = null)
        {
            options = options ?? new GraphRunOptions();
            string input = options.Input ?? "";
            var nodes = new Dictionary<string, GraphNode>();
            foreach (var node in graph.Nodes)
                nodes[node.Id] = node;
            var variables = new Dictionary<string, string>();
            var types = new Dictionary<string, GraphValueType>();
            var nodeOutputs = new Dictionary<string, string>();
            var counts = new Dictionary<string, int>();
            using (var stop = CancellationTokenSource.CreateLinkedTokenSource(options.Cancellation))
            {
                string failure = null;
                ErrorCategory failureCategory = ErrorCategory.None;
                string lastOutput = "";

                void Fail(string error, ErrorCategory category)
                {
                    if (failure == null)
                    {
                        failure = error;
                        failureCategory = category == ErrorCategory.None ? ErrorCategory.Unknown : category;
                    }
                    try
                    {
                        stop.Cancel();
                    }
                    catch (ObjectDisposedException)
                    {
                    }
                }

                foreach (var variable in graph.Variables)
                {
                    types[variable.Name] = variable.Type;
                    string given = options.Variables != null && options.Variables.TryGetValue(variable.Name, out var v) ? v : variable.Default;
                    if (string.IsNullOrEmpty(given))
                    {
                        variables[variable.Name] = EmptyValue(variable.Type);
                        continue;
                    }
                    string normal = NormalizeValue(variable.Type, given, out string error);
                    if (normal == null)
                        Fail($"Variable {variable.Name} is {variable.Type.ToString().ToLowerInvariant()}: {error}", ErrorCategory.Configuration);
                    else
                        variables[variable.Name] = normal;
                }

                string SetVariable(string name, string value)
                {
                    var type = types.TryGetValue(name, out var t) ? t : GraphValueType.Text;
                    string normal = NormalizeValue(type, value, out string error);
                    if (normal == null)
                        return $"Variable {name} is {type.ToString().ToLowerInvariant()}: {error}";
                    variables[name] = normal;
                    return null;
                }

                string Resolve(string template, Line line) =>
                    TemplateKey.Replace(template, match =>
                    {
                        string key = match.Groups[1].Value;
                        if (key == "input")
                            return input;
                        if (key == "last_output")
                            return line.LastOutput;
                        if (key.StartsWith("var:", StringComparison.Ordinal))
                            return variables.TryGetValue(key.Substring(4), out var x) ? x : match.Value;
                        if (key.StartsWith("node:", StringComparison.Ordinal))
                            return nodeOutputs.TryGetValue(key.Substring(5), out var o) ? o : match.Value;
                        return variables.TryGetValue(key, out var y) ? y : match.Value;
                    });

                async Task Run(string startId, Line line)
                {
                    string nodeId = startId;
                    for (int steps = 1;; ++steps)
                    {
                        if (stop.IsCancellationRequested)
                            return;
                        if (!nodes.TryGetValue(nodeId, out var node))
                        {
                            Fail($"Workflow node not found: {nodeId}", ErrorCategory.Configuration);
                            return;
                        }
                        string name = node.DisplayName;
                        var kind = registry.Get(node.Kind);
                        if (kind == null)
                        {
                            Fail($"Node '{name}' is of an unknown kind: {node.Kind}", ErrorCategory.Configuration);
                            return;
                        }
                        counts.TryGetValue(node.Id, out int executionIndex);
                        counts[node.Id] = executionIndex + 1;
                        options.OnTrace?.Invoke(new TraceEvent { Type = "node_started", Node = name });
                        var current = node;
                        var context = new NodeContext<TServices>
                        {
                            Node = node,
                            Name = name,
                            Config = node.Config ?? new JObject(),
                            Graph = graph,
                            Services = services,
                            Cancellation = stop.Token,
                            Input = input,
                            LastOutput = line.LastOutput,
                            LastSucceeded = line.LastSucceeded,
                            LastError = line.LastError,
                            LastErrorCategory = line.LastErrorCategory,
                            ExecutionIndex = executionIndex,
                            Linked = outlet => graph.Links.Any(l => l.From == current.Id && l.Outlet == outlet),
                            Get = n => variables.TryGetValue(n, out var x) ? x : null,
                            Set = SetVariable,
                            Output = n => nodeOutputs.TryGetValue(n, out var x) ? x : null,
                            Resolve = t => Resolve(t, line),
                        };
                        NodeResult result;
                        try
                        {
                            result = await kind.ExecuteAsync(context) ?? NodeResult.Fail("The node gave no result.");
                        }
                        catch (Exception e)
                        {
                            result = NodeResult.Fail(e.Message);
                        }
                        // The run stopped while the node worked: what it hands back late is not recorded.
                        if (stop.IsCancellationRequested)
                            return;

                        string output = result.Output ?? "";
                        bool success = result.Outlet != NodeResult.Failed;
                        string outlet = result.Outlet;
                        string error = result.Error ?? "";
                        var category = result.Category;
                        if (success && !string.IsNullOrEmpty(node.OutputVariable))
                        {
                            string refused = SetVariable(node.OutputVariable, output);
                            if (refused != null)
                            {
                                success = false;
                                outlet = NodeResult.Failed;
                                error = refused;
                                category = ErrorCategory.Configuration;
                            }
                        }
                        // A failure without an error of its own passes the previous node's on.
                        if (!success && (error.Length > 0 || line.LastFailedNode.Length == 0))
                        {
                            line.LastFailedNode = name;
                            line.LastError = error;
                            line.LastErrorCategory = category == ErrorCategory.None ? ErrorCategory.Unknown : category;
                        }
                        line.LastOutput = output;
                        line.LastSucceeded = success;
                        if (success)
                        {
                            line.LastFailedNode = "";
                            line.LastError = "";
                            line.LastErrorCategory = ErrorCategory.None;
                        }
                        lastOutput = output;
                        nodeOutputs[name] = output;
                        options.OnTrace?.Invoke(new TraceEvent
                        {
                            Type = success ? "node_succeeded" : "node_failed", Node = name, Outlet = outlet, Output = output,
                            Error = success ? "" : line.LastError,
                        });

                        var targets = graph.Links.Where(l => l.From == node.Id && l.Outlet == outlet).Select(l => l.To).ToList();
                        if (targets.Count == 0)
                        {
                            // An unlinked outlet ends the line; a failure nothing handles ends the graph.
                            if (!success)
                                Fail(line.LastError.Length == 0
                                        ? $"Node failed and no failure edge matched: {line.LastFailedNode}"
                                        : $"Node '{line.LastFailedNode}' failed: {line.LastError}",
                                    line.LastErrorCategory);
                            return;
                        }
                        if (targets.Count > 1)
                        {
                            options.OnTrace?.Invoke(new TraceEvent { Type = "fork", Node = name, Outlet = outlet });
                            await Task.WhenAll(targets.Select(target => Run(target, line.Copy())));
                            return;
                        }
                        nodeId = targets[0];
                        if (steps % StepsBeforeYield == 0)
                            await Task.Yield();
                    }
                }

                var start = graph.Nodes.FirstOrDefault(n => n.Kind == StartKind);
                if (failure == null)
                {
                    if (start == null)
                        Fail("The graph has no Start node.", ErrorCategory.Configuration);
                    else
                        await Run(start.Id, new Line());
                }
                var snapshot = new Dictionary<string, string>(variables);
                if (failure != null)
                    return new GraphRunResult { Status = GraphRunStatus.Failed, Error = failure, Category = failureCategory, Variables = snapshot };
                if (options.Cancellation.IsCancellationRequested)
                    return new GraphRunResult { Status = GraphRunStatus.Cancelled, Output = lastOutput, Variables = snapshot };
                return new GraphRunResult { Status = GraphRunStatus.Completed, Output = lastOutput, Variables = snapshot };
            }
        }
    }
}
