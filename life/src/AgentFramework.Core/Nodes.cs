using System.Collections.Generic;
using System.Threading.Tasks;
using AgentFramework.Model;

namespace AgentFramework.Core
{
    /// <summary>
    /// The steps of an agent's turn as graph nodes, run on the session the graph belongs to. Each node does one step of the loop and
    /// finishes through the outlet that says how it went; the links of the graph decide what follows (the Claude Code loop is one such
    /// graph, Templates). A host adds its own kinds with Registry.With(...).
    /// </summary>
    public static class AgentNodes
    {
        /// <summary>The outlet for each way a step may end; unnamed ones finish through Done. A failure keeps its error and category.</summary>
        static NodeResult FinishWith(StepResult result, string toolCalls = null, string text = null, string endTurn = null, string compacted = null,
            string contextOverflow = null)
        {
            switch (result.Outcome)
            {
                case StepOutcome.Failed:
                    return NodeResult.Fail(result.Text, result.Category);
                case StepOutcome.ToolCalls:
                    return NodeResult.Take(toolCalls ?? NodeResult.Done, result.Text);
                case StepOutcome.Text:
                    return NodeResult.Take(text ?? NodeResult.Done, result.Text);
                case StepOutcome.Compacted:
                    return NodeResult.Take(compacted ?? NodeResult.Done, result.Text);
                case StepOutcome.EndTurn:
                    return NodeResult.Take(endTurn ?? NodeResult.Done, result.Text);
                case StepOutcome.ContextOverflow:
                    return contextOverflow != null
                        ? NodeResult.Take(contextOverflow, result.Text)
                        : NodeResult.Fail(result.Text, ErrorCategory.ContextOverflow);
                default:
                    return NodeResult.Finish(result.Text);
            }
        }

        static ToolOrder? OrderOf(string name)
        {
            switch (name)
            {
                case "ClaudeCode":
                    return ToolOrder.ClaudeCode;
                case "AllInOrder":
                    return ToolOrder.AllInOrder;
                case "AllTogether":
                    return ToolOrder.AllTogether;
                default:
                    return null;
            }
        }

        /// <summary>
        /// Starts the turn with the message the session received (or, with none, the graph's input as the user's words).
        /// Settings: messageChecks, asked for every message the session receives (also one sent while the turn runs): a block drops it.
        /// </summary>
        public static readonly INodeKind<AgentSession> AddMessage = new NodeKind<AgentSession>("AddMessage", new[] { NodeResult.Done },
            c => FinishWith(c.Services.StepAddMessage(c.Services.TakeTurnMessage() ?? AgentMessage.User(c.Input))));

        /// <summary>
        /// Keeps the conversation inside the model's window (Compacted: a summary replaced the history; the output is the summary).
        /// Settings: force (compact now whatever the size), summaryInstructions.
        /// </summary>
        public static readonly INodeKind<AgentSession> ManageContext = new NodeKind<AgentSession>("ManageContext",
            new[] { NodeResult.Done, "Compacted" }, true,
            async c => FinishWith(await c.Services.ManageContextAsync(c.ConfigBool("force"), c.ConfigString("summaryInstructions")), compacted: "Compacted"));

        /// <summary>
        /// One model call with the agent's model and tools. ToolCalls: the reply asks for tools. Text: the reply is text only, the
        /// output. ContextOverflow: the service said the request does not fit (the output is its error); unlinked, that is a failure.
        /// </summary>
        public static readonly INodeKind<AgentSession> CallModel = new NodeKind<AgentSession>("CallModel",
            new[] { "ToolCalls", "Text", "ContextOverflow" }, true,
            async c => FinishWith(await c.Services.CallModelAsync(c.IsLinked("ContextOverflow")), "ToolCalls", "Text", "Text",
                contextOverflow: "ContextOverflow"));

        /// <summary>
        /// Runs the tool calls of the last reply. EndTurn: a tool or a check after the batch ended the turn (the output says why).
        /// Settings: order ("Definition", "ClaudeCode", "AllInOrder", "AllTogether"), beforeToolChecks, afterToolChecks, afterToolsChecks.
        /// </summary>
        public static readonly INodeKind<AgentSession> RunTools = new NodeKind<AgentSession>("RunTools", new[] { NodeResult.Done, "EndTurn" }, true,
            async c => FinishWith(await c.Services.RunToolsAsync(new RunToolsOptions
            {
                Order = OrderOf(c.ConfigString("order", "Definition")),
                BeforeToolChecks = Checks.Of(c.Config, "beforeToolChecks"),
                AfterToolChecks = Checks.Of(c.Config, "afterToolChecks"),
                AfterToolsChecks = Checks.Of(c.Config, "afterToolsChecks"),
            }), endTurn: "EndTurn"));

        /// <summary>Joins the messages sent while the turn ran: Joined when there were any, NoneQueued otherwise.</summary>
        public static readonly INodeKind<AgentSession> JoinQueued = new NodeKind<AgentSession>("JoinQueued", new[] { "Joined", "NoneQueued" },
            c =>
            {
                int joined = c.Services.StepJoinQueued();
                return NodeResult.Take(joined > 0 ? "Joined" : "NoneQueued", joined.ToString());
            });

        /// <summary>
        /// Checks the reply (the previous output) against the agent's output schema. Passed: it matches, there is no schema, or the
        /// rewrites allowed are used up (the turn then reports the failure). Rewrite: the output is what to tell the model.
        /// </summary>
        public static readonly INodeKind<AgentSession> CheckOutput = new NodeKind<AgentSession>("CheckOutput", new[] { "Passed", "Rewrite" },
            c =>
            {
                string rewrite = c.Services.CheckStructuredOutput(c.LastOutput);
                return rewrite == null ? NodeResult.Take("Passed", c.LastOutput) : NodeResult.Take("Rewrite", rewrite);
            });

        /// <summary>
        /// Asks its checks whether the turn may end with the reply. Passed: the reply passes on. Blocked: the output is their reasons.
        /// Settings: checks; blockCap, blocks in a row after which the next no longer holds (-1 or left out: the definition's; 0: no cap).
        /// </summary>
        public static readonly INodeKind<AgentSession> CheckBeforeEnd = new NodeKind<AgentSession>("CheckBeforeEnd", new[] { "Passed", "Blocked" }, true,
            async c =>
            {
                var session = c.Services;
                int turn = session.TurnSerial;
                // Agents started in the background are part of this turn: it does not end before their reports are in. The wait
                // ends with a report, which joins the conversation, and the turn goes on.
                if (session.AwaitsBackgroundAgents)
                {
                    bool reported = await session.WaitForAgentReport(c.Cancellation);
                    if (session.Stale(turn))
                        return NodeResult.Fail("Agent run cancelled.", ErrorCategory.Cancelled);
                    if (reported)
                    {
                        session.JoinReports();
                        return NodeResult.Take("Blocked", session.ReportReminder());
                    }
                }
                double configured = c.ConfigNumber("blockCap", -1);
                int cap = configured >= 0 ? (int)configured : session.Definition.Source.BeforeEndBlockCap;
                int blocks = session.ConsecutiveStopBlocks;
                var answers = await Checks.RunAsync(session, session.Checks, Checks.Of(c.Config, "checks"),
                    new CheckSubject { Point = CheckPoint.BeforeEnd, Text = c.LastOutput, KeptGoing = blocks > 0 });
                if (session.Stale(turn))
                    return NodeResult.Fail("Agent run cancelled.", ErrorCategory.Cancelled);
                var merged = Checks.Merge(answers, CheckVerdict.Block, CheckVerdict.Deny);
                if (merged.Any && (cap == 0 || blocks < cap))
                    return NodeResult.Take("Blocked", merged.Reasons.Length > 0 ? merged.Reasons : "A check asked to keep going.");
                return NodeResult.Take("Passed", c.LastOutput);
            });

        /// <summary>Tells the model why the turn goes on; counts as a stop kept going. Settings: template, default "{last_output}".</summary>
        public static readonly INodeKind<AgentSession> AddReminder = new NodeKind<AgentSession>("AddReminder", new[] { NodeResult.Done },
            c =>
            {
                string reminder = c.ResolveTemplate(c.ConfigString("template", "{last_output}"));
                c.Services.StepAddReminder(reminder);
                return NodeResult.Finish(reminder);
            });

        /// <summary>
        /// Ends the session's turn: reached from a failed node, with that failure; otherwise as a success whose final message is the
        /// previous output. The turn's result and the TurnEnded event come from here.
        /// </summary>
        public static readonly INodeKind<AgentSession> EndTurn = new NodeKind<AgentSession>("EndTurn", new[] { NodeResult.Done },
            c =>
            {
                c.Services.EndTurnFromGraph(c.LastSucceeded, c.LastOutput, c.LastError, c.LastErrorCategory);
                return NodeResult.Finish(c.LastSucceeded ? c.LastOutput : c.LastError);
            });

        /// <summary>Waits for the session's next message (one that already arrived goes first): Received.</summary>
        public static readonly INodeKind<AgentSession> WaitForMessage = new NodeKind<AgentSession>("WaitForMessage", new[] { "Received" }, true,
            async c => await c.Services.NextTurnMessage(c.Cancellation)
                ? NodeResult.Take("Received")
                : NodeResult.Fail("The flow stopped while waiting for a message.", ErrorCategory.Cancelled));

        /// <summary>The node kinds the framework brings.</summary>
        public static NodeRegistry<AgentSession> Registry => new NodeRegistry<AgentSession>(new List<INodeKind<AgentSession>>
        {
            GraphExecutor.StartNode<AgentSession>(), AddMessage, ManageContext, CallModel, RunTools, JoinQueued, CheckOutput, CheckBeforeEnd,
            AddReminder, EndTurn, WaitForMessage,
        });
    }
}
