using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgentFramework.Model;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace AgentFramework.Core.Tests
{
    public class GraphTests
    {
        sealed class Bag
        {
            public readonly List<string> Log = new List<string>();
        }

        static readonly INodeKind<Bag> Say = new NodeKind<Bag>("Say", new[] { NodeResult.Done }, c =>
        {
            string text = c.ResolveTemplate(c.ConfigString("text", "{last_output}"));
            lock (c.Services.Log)
                c.Services.Log.Add($"{c.Name}:{text}");
            return NodeResult.Finish(text);
        });

        static readonly INodeKind<Bag> Breaks = new NodeKind<Bag>("Break", new[] { NodeResult.Done }, c => NodeResult.Fail("it broke", ErrorCategory.Configuration));
        static readonly INodeKind<Bag> Throws = new NodeKind<Bag>("Throw", new[] { NodeResult.Done }, c => throw new System.InvalidOperationException("boom"));

        /// <summary>Takes "Again" until it has run "times" times, then "Enough".</summary>
        static readonly INodeKind<Bag> Count = new NodeKind<Bag>("Count", new[] { "Again", "Enough" }, true, async c =>
        {
            await Task.Yield();
            int seen = int.Parse(c.GetVariable("seen") ?? "0") + 1;
            c.SetVariable("seen", seen.ToString());
            return NodeResult.Take(seen < c.ConfigNumber("times", 1) ? "Again" : "Enough", seen.ToString());
        });

        static readonly NodeRegistry<Bag> Registry = new NodeRegistry<Bag>(new[] { GraphExecutor.StartNode<Bag>(), Say, Breaks, Throws, Count });

        static GraphNode Node(string id, string kind, string name = "", JObject config = null, string outputVariable = "") =>
            new GraphNode { Id = id, Kind = kind, Name = name, Config = config ?? new JObject(), OutputVariable = outputVariable };

        static AgentGraph Graph(IEnumerable<GraphNode> nodes, IEnumerable<(string, string, string)> links, IEnumerable<GraphVariable> variables = null) =>
            new AgentGraph
            {
                Name = "test",
                Nodes = nodes.ToList(),
                Links = links.Select(l => new GraphLink(l.Item1, l.Item2, l.Item3)).ToList(),
                Variables = variables?.ToList() ?? new List<GraphVariable>(),
            };

        static GraphRunResult Run(AgentGraph graph, Bag bag, GraphRunOptions options = null, NodeRegistry<Bag> registry = null) =>
            Support.Wait(GraphExecutor.RunAsync(graph, registry ?? Registry, bag, options));

        [Test]
        public void FollowsLinksFromStartAndGivesEachNodeThePreviousOutput()
        {
            var bag = new Bag();
            var result = Run(Graph(new[]
                {
                    Node("s", "Start"),
                    Node("a", "Say", "A", new JObject { ["text"] = "got {input}" }),
                    Node("b", "Say", "B", new JObject { ["text"] = "{last_output}, then {node:A} and {greeting}" }, "said"),
                }, new[] { ("s", "Done", "a"), ("a", "Done", "b") },
                new[] { new GraphVariable { Name = "greeting", Default = "hello" }, new GraphVariable { Name = "said" } }), bag,
                new GraphRunOptions { Input = "the input" });
            Assert.That(result.Status, Is.EqualTo(GraphRunStatus.Completed));
            Assert.That(result.Output, Is.EqualTo("got the input, then got the input and hello"));
            Assert.That(result.Variables["said"], Is.EqualTo(result.Output));
            Assert.That(bag.Log, Is.EqualTo(new[] { "A:got the input", "B:got the input, then got the input and hello" }));
        }

        [Test]
        public void EndsALineAtAnUnlinkedOutletAndTheRunWhenNoLineIsLeft()
        {
            var result = Run(Graph(new[] { Node("s", "Start"), Node("a", "Say", config: new JObject { ["text"] = "only" }) }, new[] { ("s", "Done", "a") }),
                new Bag());
            Assert.That(result.Status, Is.EqualTo(GraphRunStatus.Completed));
            Assert.That(result.Output, Is.EqualTo("only"));
        }

        [Test]
        public void FailsTheRunOnAnUnlinkedFailedWithTheNodeAndItsCategory()
        {
            var result = Run(Graph(new[] { Node("s", "Start"), Node("x", "Break", "Fragile") }, new[] { ("s", "Done", "x") }), new Bag());
            Assert.That(result.Status, Is.EqualTo(GraphRunStatus.Failed));
            Assert.That(result.Error, Is.EqualTo("Node 'Fragile' failed: it broke"));
            Assert.That(result.Category, Is.EqualTo(ErrorCategory.Configuration));
        }

        [Test]
        public void FollowsALinkedFailedAndANodeThatThrowsFailsTheSameWay()
        {
            var bag = new Bag();
            var result = Run(Graph(new[] { Node("s", "Start"), Node("x", "Throw"), Node("r", "Say", "Recover", new JObject { ["text"] = "recovered" }) },
                new[] { ("s", "Done", "x"), ("x", "Failed", "r") }), bag);
            Assert.That(result.Status, Is.EqualTo(GraphRunStatus.Completed));
            Assert.That(result.Output, Is.EqualTo("recovered"));
            Assert.That(bag.Log, Is.EqualTo(new[] { "Recover:recovered" }));
        }

        [Test]
        public void RunsALoopThatIsOnlyLinksWithATypedVariableCountingThePasses()
        {
            var bag = new Bag();
            var result = Run(Graph(new[]
                {
                    Node("s", "Start"), Node("c", "Count", config: new JObject { ["times"] = 3 }),
                    Node("a", "Say", "Pass", new JObject { ["text"] = "pass {seen}" }), Node("e", "Say", "End", new JObject { ["text"] = "after {var:seen}" }),
                }, new[] { ("s", "Done", "c"), ("c", "Again", "a"), ("a", "Done", "c"), ("c", "Enough", "e") },
                new[] { new GraphVariable { Name = "seen", Type = GraphValueType.Integer } }), bag);
            Assert.That(bag.Log, Is.EqualTo(new[] { "Pass:pass 1", "Pass:pass 2", "End:after 3" }));
            Assert.That(result.Variables["seen"], Is.EqualTo("3"));
        }

        [Test]
        public void RunsSeveralLinksFromOneOutletAsLinesOfTheirOwn()
        {
            var bag = new Bag();
            var result = Run(Graph(new[]
                {
                    Node("s", "Start"), Node("a", "Say", "Left", new JObject { ["text"] = "left" }), Node("b", "Say", "Right", new JObject { ["text"] = "right" }),
                }, new[] { ("s", "Done", "a"), ("s", "Done", "b") }), bag);
            Assert.That(result.Status, Is.EqualTo(GraphRunStatus.Completed));
            Assert.That(bag.Log.OrderBy(x => x), Is.EqualTo(new[] { "Left:left", "Right:right" }));
        }

        [Test]
        public void RefusesAValueItsVariableTypeDoesNotTake()
        {
            var result = Run(Graph(new[] { Node("s", "Start"), Node("a", "Say", "A", new JObject { ["text"] = "not a number" }, "n") },
                new[] { ("s", "Done", "a") }, new[] { new GraphVariable { Name = "n", Type = GraphValueType.Integer } }), new Bag());
            Assert.That(result.Status, Is.EqualTo(GraphRunStatus.Failed));
            Assert.That(result.Error, Does.Contain("Variable n is integer"));
        }

        [Test]
        public void StopsWhenItsCancellationIsSignalled()
        {
            var stop = new CancellationTokenSource();
            var waits = new NodeKind<Bag>("Wait", new[] { NodeResult.Done }, true, async c =>
            {
                var done = new TaskCompletionSource<bool>();
                using (c.Cancellation.Register(() => done.TrySetResult(true)))
                    await done.Task;
                return NodeResult.Finish("late");
            });
            var bag = new Bag();
            var running = GraphExecutor.RunAsync(Graph(new[] { Node("s", "Start"), Node("w", "Wait"), Node("a", "Say", config: new JObject { ["text"] = "never" }) },
                new[] { ("s", "Done", "w"), ("w", "Done", "a") }), Registry.With(waits), bag, new GraphRunOptions { Cancellation = stop.Token });
            Thread.Sleep(20);
            stop.Cancel();
            Assert.That(Support.Wait(running).Status, Is.EqualTo(GraphRunStatus.Cancelled));
            Assert.That(bag.Log, Is.Empty);
        }

        [Test]
        public void NamesWhatIsWrongWithAGraphBeforeItRuns()
        {
            var errors = GraphExecutor.Validate(Graph(new[] { Node("s", "Start"), Node("a", "Say"), Node("b", "Say"), Node("u", "Unheard") },
                new[] { ("s", "Done", "a"), ("a", "Done", "b"), ("b", "Done", "a"), ("a", "Sideways", "missing") }), Registry);
            Assert.That(errors.Any(e => e.Contains("unknown kind: Unheard")), Is.True);
            Assert.That(errors.Any(e => e.Contains("does not exist: missing")), Is.True);
            Assert.That(errors.Any(e => e.Contains("has no outlet Sideways")), Is.True);
            Assert.That(errors.Any(e => e.Contains("no node waits")), Is.True);
        }

        [Test]
        public void ShipsTheClaudeCodeLoopAsAGraphThatPassesItsOwnCheck()
        {
            var loop = Templates.ClaudeCodeLoop();
            Assert.That(GraphExecutor.Validate(loop, AgentNodes.Registry), Is.Empty);
            Assert.That(loop.Links.Take(4).Select(l => $"{l.From}.{l.Outlet}>{l.To}"),
                Is.EqualTo(new[] { "Start.Done>AddMessage", "AddMessage.Done>ManageContext", "ManageContext.Done>CallModel", "ManageContext.Compacted>CallModel" }));
            var overflow = loop.Find("CompactAfterOverflow");
            Assert.That(overflow.Kind, Is.EqualTo("ManageContext"));
            Assert.That((bool)overflow.Config["force"], Is.True);
            // A graph is data: it goes through JSON and comes back the same.
            var definition = new AgentDefinition { Name = "a", Graph = Templates.Configure(loop, "RunTools", new JObject { ["order"] = "AllInOrder" }) };
            var back = AgentDefinition.FromJson(definition.ToJson());
            Assert.That(back.Graph.Nodes.Count, Is.EqualTo(loop.Nodes.Count));
            Assert.That(back.Graph.Links.Count, Is.EqualTo(loop.Links.Count));
            Assert.That((string)back.Graph.Find("RunTools").Config["order"], Is.EqualTo("AllInOrder"));
            Assert.That(loop.Find("RunTools").Config.ContainsKey("order"), Is.False, "Configure leaves the original as it was");
        }
    }
}
