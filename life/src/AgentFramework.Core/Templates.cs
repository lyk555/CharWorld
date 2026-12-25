using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace AgentFramework.Core
{
    /// <summary>
    /// The Claude Code loop as a graph: the template every agent without a graph of its own runs. It is data like any other graph;
    /// an agent that works differently changes the links, adds nodes, or brings a graph of its own.
    /// </summary>
    public static class Templates
    {
        public const string ClaudeCodeLoopName = "ClaudeCodeLoop";

        static GraphNode Node(string id, string kind, JObject config = null) =>
            new GraphNode { Id = id, Kind = kind, Name = id, Config = config ?? new JObject() };

        public static AgentGraph ClaudeCodeLoop()
        {
            var graph = new AgentGraph
            {
                Name = ClaudeCodeLoopName,
                Nodes = new List<GraphNode>
                {
                    Node("Start", GraphExecutor.StartKind),
                    Node("AddMessage", "AddMessage"),
                    Node("ManageContext", "ManageContext"),
                    Node("CallModel", "CallModel"),
                    Node("RunTools", "RunTools"),
                    Node("JoinQueued", "JoinQueued"),
                    Node("CheckOutput", "CheckOutput"),
                    Node("CheckBeforeEnd", "CheckBeforeEnd"),
                    Node("AddReminder", "AddReminder"),
                    Node("EndTurn", "EndTurn"),
                    Node("WaitForMessage", "WaitForMessage"),
                    // Compact now whatever the estimate says: after the service said the request does not fit.
                    Node("CompactAfterOverflow", "ManageContext", new JObject { ["force"] = true }),
                },
            };
            void Link(string from, string outlet, string to) => graph.Links.Add(new GraphLink(from, outlet, to));
            Link("Start", NodeResult.Done, "AddMessage");
            Link("AddMessage", NodeResult.Done, "ManageContext");
            Link("ManageContext", NodeResult.Done, "CallModel");
            Link("ManageContext", "Compacted", "CallModel");
            // The service said the request does not fit: compact whatever the estimate said, and send it once more.
            Link("CallModel", "ContextOverflow", "CompactAfterOverflow");
            Link("CompactAfterOverflow", NodeResult.Done, "CallModel");
            Link("CompactAfterOverflow", "Compacted", "CallModel");
            Link("CallModel", "ToolCalls", "RunTools");
            Link("RunTools", NodeResult.Done, "JoinQueued");
            Link("JoinQueued", "Joined", "ManageContext");
            Link("JoinQueued", "NoneQueued", "ManageContext");
            // The output format is checked before the checks that may keep the turn going.
            Link("CallModel", "Text", "CheckOutput");
            Link("CheckOutput", "Passed", "CheckBeforeEnd");
            Link("CheckOutput", "Rewrite", "AddReminder");
            Link("CheckBeforeEnd", "Blocked", "AddReminder");
            Link("AddReminder", NodeResult.Done, "ManageContext");
            Link("CheckBeforeEnd", "Passed", "EndTurn");
            Link("RunTools", "EndTurn", "EndTurn");
            foreach (string failing in new[]
                     {
                         "AddMessage", "ManageContext", "CallModel", "RunTools", "JoinQueued", "CheckOutput", "CheckBeforeEnd", "AddReminder",
                         "CompactAfterOverflow",
                     })
                Link(failing, NodeResult.Failed, "EndTurn");
            Link("EndTurn", NodeResult.Done, "WaitForMessage");
            Link("WaitForMessage", "Received", "AddMessage");
            return graph;
        }

        /// <summary>A copy of the graph with one node's settings changed (its other settings stay): how an agent turns on a check, say.</summary>
        public static AgentGraph Configure(AgentGraph graph, string nodeId, JObject config)
        {
            var copy = graph.Clone();
            var node = copy.Nodes.FirstOrDefault(n => n.Id == nodeId);
            if (node != null)
                foreach (var property in config.Properties())
                    node.Config[property.Name] = property.Value.DeepClone();
            return copy;
        }
    }
}
