using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgentFramework.Model;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using static AgentFramework.Core.Tests.Support;

namespace AgentFramework.Core.Tests
{
    public class SubagentTests
    {
        static AgentDefinition Helper() => new AgentDefinition
        {
            Name = "helper", Description = "Counts things. It starts with only the brief you write.", SystemPrompt = "You count.", Tools = { "echo" },
        };

        static AgentDefinition Lead(params AgentDefinition[] subagents)
        {
            var lead = Agent("lead", "You lead.");
            lead.Subagents = subagents.Length > 0 ? subagents.ToList() : new List<AgentDefinition> { Helper() };
            return lead;
        }

        static readonly object StartHelper = new { description = "count the doors", prompt = "Count the doors.", subagent_type = "helper" };

        static AgentSession Make(AgentDefinition definition, IModelProvider model, Recorder records = null, string id = "", params ITool[] tools)
        {
            var options = Options(model, new[] { Tools.Echo }.Concat(tools).ToArray());
            options.Sink = records == null ? null : (Action<JObject>)records.Sink;
            options.SessionId = id;
            options.NewId = () => "abc123abc123";
            return AgentSession.Create(definition, options);
        }

        [Test]
        public void StartsAFreshSessionFromANamedDefinitionAndAddsItsUsageToTheParent()
        {
            var model = new TestModel(
                r => Reply.Call("Agent", StartHelper, "c1").WithUsage(100, 10, 20),
                r => Reply.Text("Three doors.", 50, 5),
                r => Reply.Text("The helper counted three doors.", 120, 8, 100));
            var records = new Recorder();
            var session = Make(Lead(), model, records, "main");
            var children = new List<string>();
            session.Event += e =>
            {
                if (e.Kind == SessionEventKind.SubagentStarted || e.Kind == SessionEventKind.SubagentFinished)
                    children.Add($"{e.Kind}:{e.Text}:{e.SubagentSessionId}");
            };
            var result = Run(session, "How many doors?");
            Assert.That(result.FinalMessage, Is.EqualTo("The helper counted three doors."));
            const string childId = "main.agent-abc123abc123";
            var handed = ToolResults(session)[0];
            Assert.That((handed.Name, handed.IsError), Is.EqualTo(("Agent", false)));
            Assert.That(Same(handed.Json, J($"{{\"agent\":\"helper\",\"result\":\"Three doors.\",\"session_id\":\"{childId}\",\"input_tokens\":50,\"output_tokens\":5}}")),
                Is.True, handed.ToString());
            // The child knew only its own prompt and its task, and had its own tools.
            Assert.That(model.Requests[1].Messages.Select(m => (m.Role, m.Content)),
                Is.EqualTo(new[] { (MessageRole.System, "You count."), (MessageRole.User, "Count the doors.") }));
            Assert.That(model.Requests[1].Tools.Select(t => t.Name), Is.EqualTo(new[] { "echo" }));
            Assert.That(children, Is.EqualTo(new[] { $"SubagentStarted:helper:{childId}", $"SubagentFinished:helper:{childId}" }));
            // Usage: the parent's two calls and the child's one.
            Assert.That(session.Usage, Is.EqualTo(new AgentUsage { Input = 270, CachedInput = 120, Output = 23, ModelCalls = 3 }));
            Assert.That((result.Usage.Input, result.Usage.Output, result.Usage.ModelCalls), Is.EqualTo((220L, 18L, 2L)));
            var link = records.First("subagent");
            Assert.That((link.Str("session_id"), link.Str("parent_session_id"), link.Str("subagent_session_id"), link.Str("tool_call_id"), link.Str("agent"),
                link.Str("description")), Is.EqualTo(("main", "main", childId, "c1", "helper", "count the doors")));
            var usage = records.First("subagent_usage");
            Assert.That((usage.Str("session_id"), usage.Str("agent"), (long)usage["input_tokens"], (long)usage["output_tokens"], (long)usage["model_calls"]),
                Is.EqualTo(("main", "helper", 50L, 5L, 1L)));
            // The child's records go to the same sink under its own id, and it ended: nothing offers to continue it.
            Assert.That(records.Types(childId), Is.SupersetOf(new[] { "parent", "session", "turn_start", "turn_end", "session_end" }));
            Assert.That(records.First("subagent_end").Str("subagent_session_id"), Is.EqualTo(childId));
        }

        [Test]
        public void DescribesItsAgentsInTheAgentToolAndTheSystemPrompt()
        {
            var compiled = DefinitionCompiler.Compile(Lead(), null);
            var tool = compiled.FindTool("Agent");
            Assert.That(tool.Spec.Description, Does.Contain("Launches a subagent to handle a complex, multi-step task on its own."));
            Assert.That(tool.Spec.Description,
                Does.Contain("\n\nAvailable agents:\n- helper: Counts things. It starts with only the brief you write.\n\nWhen not to use it:"));
            Assert.That(Same(J(tool.Spec.InputSchemaJson), J(
                "{\"type\":\"object\",\"properties\":{\"description\":{\"type\":\"string\",\"description\":\"The task in three to five words.\"}," +
                "\"prompt\":{\"type\":\"string\",\"description\":\"The task for the agent, with everything it needs to know.\"}," +
                "\"subagent_type\":{\"type\":\"string\",\"description\":\"Which agent to start.\",\"enum\":[\"helper\"]}," +
                "\"run_in_background\":{\"type\":\"boolean\",\"description\":\"Answer at once and let the agent work while you go on; its report comes as a message when it is done.\"}}," +
                "\"required\":[\"description\",\"prompt\",\"subagent_type\"]}")), Is.True);
            Assert.That(tool.Spec.Description, Does.Contain("- run_in_background: the call answers at once with the agent's id"));
            Assert.That((tool.Spec.ReadOnly, tool.Spec.RunsTogether), Is.EqualTo((true, true)));
            Assert.That(compiled.SystemPrompt,
                Is.EqualTo("You lead.\n\nAgents: use the Agent tool proactively when a task at hand matches the description of one of its agents."));
            // At the deepest level an agent is not offered the Agent tool.
            Assert.That(DefinitionCompiler.Compile(Lead(), null, false).FindTool("Agent"), Is.Null);
        }

        [Test]
        public void RefusesAnAgentItDoesNotHaveOneTooDeepAndOneTooManyAtOnce()
        {
            var lead = Lead();
            lead.MaxConcurrentSubagents = 1;
            var session = Make(lead, new TestModel());
            Wait(session.ReadAsync(s =>
            {
                Assert.That(s.StartSubagent("stranger", "c0", "", out string error), Is.Null);
                Assert.That(error, Is.EqualTo("There is no agent stranger."));
                var first = s.StartSubagent("helper", "c1", "first", out error);
                Assert.That(first, Is.Not.Null);
                Assert.That(s.StartSubagent("helper", "c2", "second", out error), Is.Null);
                Assert.That(error, Is.EqualTo("1 subagents are already running; wait for one to finish."));
                first.EndOnScheduler();
                Assert.That(s.StartSubagent("helper", "c3", "third", out error), Is.Not.Null);
                return 0;
            }));

            var nested = Helper();
            nested.Subagents.Add(Helper());
            var shallowLead = Lead(nested);
            shallowLead.MaxSubagentDepth = 1;
            var shallow = Make(shallowLead, new TestModel());
            Wait(shallow.ReadAsync(s =>
            {
                var child = s.StartSubagent("helper", "c1", "", out string error);
                Assert.That(child, Is.Not.Null);
                Assert.That(child.Tools.Any(t => t.Spec.Name == "Agent"), Is.False);
                Assert.That(child.StartSubagent("helper", "c2", "", out error), Is.Null);
                Assert.That(error, Is.EqualTo("Subagents may not nest more than 1 deep."));
                return 0;
            }));
        }

        /// <summary>A model shared by parent and children: the requests are told apart by their system prompt.</summary>
        static TestModel ByPrompt(Func<SentRequest, ModelResponse> answer) =>
            new TestModel { Otherwise = (r, c) => Task.FromResult(answer(r)) };

        [Test]
        public void RunsSubagentsStartedInOneReplyAtTheSameTimeUpToFour()
        {
            int running = 0, most = 0;
            var work = Tools.Make("work", async (a, c) =>
            {
                most = Math.Max(most, Interlocked.Increment(ref running));
                await Task.Delay(50);
                Interlocked.Decrement(ref running);
                return ToolOutcome.Ok("{}");
            }, true);
            var model = ByPrompt(r =>
            {
                int turnsSoFar = r.Messages.Count(m => m.Role == MessageRole.Assistant);
                if (r.System.StartsWith("You lead.") && turnsSoFar == 0)
                    return Reply.Calls(Enumerable.Range(1, 5).Select(i => ($"a{i}", "Agent", (object)StartHelper)).ToArray());
                if (r.System == "You work." && turnsSoFar == 0)
                    return Reply.Call("work", new { });
                return Reply.Text("Finished.");
            });
            var worker = new AgentDefinition { Name = "helper", Description = "Works.", SystemPrompt = "You work.", Tools = { "work" } };
            var session = Make(Lead(worker), model, tools: work);
            Assert.That(Run(session, "Go").Outcome, Is.EqualTo(TurnOutcome.Success));
            Assert.That(most, Is.EqualTo(4));
            var results = ToolResults(session);
            Assert.That(results.Take(4).Select(r => r.Json.Str("result")), Is.EqualTo(Enumerable.Repeat("Finished.", 4)));
            Assert.That(results[4].Json.Str("error"), Is.EqualTo("4 subagents are already running; wait for one to finish."));
        }

        static readonly object InTheBackground = new { description = "count the doors", prompt = "Count the doors.", subagent_type = "helper", run_in_background = true };

        [Test]
        public void ASubagentInTheBackgroundLetsTheParentGoOnAndTheTurnWaitsForItsReport()
        {
            // The helper may go on only once the lead has done its own work: the lead is not waiting for it.
            var leadWorked = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            int atWork = -1;
            var own = Tools.Make("own", (a, c) =>
            {
                atWork = c.Session.BackgroundAgentsAtWork;
                leadWorked.TrySetResult(true);
                return Task.FromResult(ToolOutcome.Ok("{\"done\":true}"));
            }, true);
            var gate = Tools.Make("gate", async (a, c) =>
            {
                await leadWorked.Task;
                return ToolOutcome.Ok("{}");
            }, true);
            var model = ByPrompt(r =>
            {
                int replies = r.Messages.Count(m => m.Role == MessageRole.Assistant);
                if (r.System == "You count.")
                    return replies == 0 ? Reply.Call("gate", new { }) : Reply.Text("Three doors.");
                switch (replies)
                {
                    case 0: return Reply.Calls(("a1", "Agent", InTheBackground), ("a2", "Agent", InTheBackground));
                    case 1: return Reply.Call("own", new { }, "o1");
                    case 2: return Reply.Text("My part is done; waiting for the helpers.");
                    default: return Reply.Text("Both helpers counted three doors.");
                }
            });
            var helper = Helper();
            helper.Tools = new List<string> { "gate" };
            var records = new Recorder();
            var lead = Lead(helper);
            lead.Tools.Add("own");
            var session = Make(lead, model, records, "main", own, gate);
            var result = Run(session, "Count the doors twice.");
            Assert.That((result.Outcome, result.FinalMessage), Is.EqualTo((TurnOutcome.Success, "Both helpers counted three doors.")));

            // The Agent calls answered at once, with the agents' ids.
            var results = ToolResults(session);
            Assert.That(results.Take(2).Select(r => r.Json.Str("status")), Is.EqualTo(new[] { "running in the background", "running in the background" }));
            Assert.That(results.Take(2).Select(r => r.Json.Str("agent_id")), Has.All.StartsWith("main.agent-"));
            Assert.That(results[2].Name, Is.EqualTo("own"));

            // Both reports joined the conversation before the lead's last reply; the turn waited at the end for them.
            var conversation = session.Conversation;
            var reports = conversation.Where(m => m.Kind == HostMessage.AgentReport).ToList();
            Assert.That(reports, Has.Count.EqualTo(2));
            Assert.That(reports.Select(m => m.Content), Has.All.Contain("\"result\":\"Three doors.\""));
            Assert.That(reports.Select(m => m.Content), Has.All.StartWith("The agent you started in the background, \"count the doors\""));
            int waited = conversation.ToList().FindIndex(m => m.Role == MessageRole.Assistant && m.Content == "My part is done; waiting for the helpers.");
            Assert.That(conversation.ToList().FindIndex(m => m.Kind == HostMessage.AgentReport), Is.GreaterThan(waited));
            Assert.That(conversation.Last().Content, Is.EqualTo("Both helpers counted three doors."));
            Assert.That(records.All("agent_report"), Has.Count.EqualTo(2));
            // While the lead did its own work both helpers were at work; none is now.
            Assert.That(atWork, Is.EqualTo(2));
            Assert.That(Wait(session.ReadAsync(s => s.BackgroundAgentsAtWork)), Is.EqualTo(0));
            // Waiting for a report is not a check holding the turn.
            Assert.That(Wait(session.ReadAsync(s => s.ConsecutiveStopBlocks)), Is.EqualTo(0));
        }

        [Test]
        public void AFileABackgroundAgentWroteIsItsOwnUntilItReports()
        {
            // The helper writes its part, then waits until the lead has tried to write the same file; the lead waits until it has.
            var helperWrote = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var leadTried = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var gate = Tools.Make("gate", async (a, c) =>
            {
                helperWrote.TrySetResult(true);
                await leadTried.Task;
                return ToolOutcome.Ok("{}");
            }, true);
            var waitForIt = Tools.Make("wait", async (a, c) =>
            {
                await helperWrote.Task;
                return ToolOutcome.Ok("{}");
            }, true);
            var tried = Tools.Make("tried", (a, c) =>
            {
                leadTried.TrySetResult(true);
                return Task.FromResult(ToolOutcome.Ok("{}"));
            }, true);
            var model = ByPrompt(r =>
            {
                int replies = r.Messages.Count(m => m.Role == MessageRole.Assistant);
                if (r.System == "You count.")
                    return replies == 0 ? Reply.Call("Write", new { file_path = "part.lua", content = "helper" })
                        : replies == 1 ? Reply.Call("gate", new { }) : Reply.Text("Built the part.");
                switch (replies)
                {
                    case 0: return Reply.Call("Agent", InTheBackground);
                    case 1: return Reply.Call("wait", new { });
                    case 2: return Reply.Calls(("w1", "Write", (object)new { file_path = "part.lua", content = "lead" }),
                        ("w2", "Write", (object)new { file_path = "mine.lua", content = "lead" }));
                    case 3: return Reply.Call("tried", new { });
                    case 4: return Reply.Text("Waiting for the helper.");
                    case 5: return Reply.Call("Write", new { file_path = "part.lua", content = "lead, after the report" });
                    default: return Reply.Text("Done.");
                }
            });
            var helper = Helper();
            helper.Tools = new List<string> { "Write", "gate" };
            helper.RequireReadBeforeEdit = false;
            var lead = Lead(helper);
            lead.Tools.AddRange(new[] { "Write", "wait", "tried" });
            lead.RequireReadBeforeEdit = false;
            var files = new MemoryProjectFiles();
            var options = Options(model, new[] { Tools.Echo, gate, waitForIt, tried });
            options.Files = files;
            options.SessionId = "main";
            var session = AgentSession.Create(lead, options);
            Assert.That(Run(session, "Build it.").FinalMessage, Is.EqualTo("Done."));
            var writes = ToolResults(session).Where(r => r.Name == "Write").ToList();
            // While the helper was at work its file was refused to the lead; a file of the lead's own was not.
            Assert.That(writes[0].IsError, Is.True);
            Assert.That(writes[0].Json.Str("error"), Does.StartWith("part.lua is being written by the agent started in the background as \"count the doors\""));
            Assert.That(writes[1].IsError, Is.False);
            // Once the report was in, the lead could write it.
            Assert.That(writes[2].IsError, Is.False, writes[2].ToString());
            Assert.That(files.ReadText("part.lua"), Is.EqualTo("lead, after the report"));
        }

        [Test]
        public void ABackgroundSubagentThatFailsIsReportedAndOneStillRunningEndsWithAnInterruptedParent()
        {
            var model = ByPrompt(r =>
            {
                int replies = r.Messages.Count(m => m.Role == MessageRole.Assistant);
                if (r.System == "You count.")
                    return Reply.Failure(ErrorCategory.ServiceError, "The service is down.");
                return replies == 0 ? Reply.Call("Agent", InTheBackground) : replies == 1 ? Reply.Text("Waiting.") : Reply.Text("The helper failed.");
            });
            var session = Make(Lead(), model);
            Assert.That(Run(session, "Go").FinalMessage, Is.EqualTo("The helper failed."));
            var report = session.Conversation.Single(m => m.Kind == HostMessage.AgentReport);
            Assert.That(report.Content, Does.EndWith("did not finish: The subagent failed: The service is down."));

            // A helper still at work when the lead is interrupted ends with it, and its turn says so.
            AgentSession child = null;
            var reached = new TaskCompletionSource<bool>();
            var stall = Tools.Make("stall", (a, c) =>
            {
                child = c.Session;
                reached.TrySetResult(true);
                return new TaskCompletionSource<ToolOutcome>().Task;
            }, true);
            var stalling = Helper();
            stalling.Tools = new List<string> { "stall" };
            var second = Make(Lead(stalling), ByPrompt(r => r.System == "You count." ? Reply.Call("stall", new { }) : Reply.Call("Agent", InTheBackground)),
                tools: stall);
            second.Send("Go");
            Assert.That(reached.Task.Wait(10000), Is.True);
            second.Interrupt();
            Assert.That(Idle(second).Outcome, Is.EqualTo(TurnOutcome.Interrupted));
            Assert.That(child.State, Is.EqualTo(SessionState.Ended));
            Assert.That(Wait(second.ReadAsync(s => s.AwaitsBackgroundAgents)), Is.False);
        }

        [Test]
        public void ContinuesAFinishedSubagentWithSendMessageWithAllItKnew()
        {
            var model = new TestModel(
                r => Reply.Call("Agent", StartHelper),
                r => Reply.Text("Three doors.", 50, 5),
                r => Reply.Call("SendMessage", new { to = "count the doors", message = "And the windows?" }),
                r => Reply.Text("Five windows.", 70, 6),
                r => Reply.Call("SendMessage", new { to = "nobody", message = "Hello?" }),
                r => Reply.Text("Three doors and five windows."));
            var records = new Recorder();
            var lead = Lead();
            lead.Tools.Add("SendMessage");
            var session = Make(lead, model, records, "main");
            Assert.That(Run(session, "Count doors, then windows.").FinalMessage, Is.EqualTo("Three doors and five windows."));
            var results = ToolResults(session);
            Assert.That(Same(results[1].Json, J(
                "{\"agent\":\"helper\",\"result\":\"Five windows.\",\"session_id\":\"main.agent-abc123abc123\",\"input_tokens\":120,\"output_tokens\":11}")),
                Is.True, results[1].ToString());
            Assert.That(results[2].Json.Str("error"), Is.EqualTo("There is no subagent nobody."));
            // The second request of the child carries its first exchange.
            Assert.That(model.Requests[3].Messages.Select(m => m.Role),
                Is.EqualTo(new[] { MessageRole.System, MessageRole.User, MessageRole.Assistant, MessageRole.User }));
            // Each time it finishes, what it spent since the last is added to the parent.
            Assert.That(records.All("subagent_usage").Select(r => (long)r["input_tokens"]), Is.EqualTo(new[] { 50L, 70L }));
            var usage = session.Usage;
            Assert.That((usage.Input, usage.Output, usage.ModelCalls), Is.EqualTo((120L, 11L, 6L)));
            // Kept for another message until the parent ends.
            var kept = Wait(session.ReadAsync(s => s.FindSubagent("main.agent-abc123abc123")));
            Assert.That(kept.State, Is.EqualTo(SessionState.Idle));
            session.End();
            Assert.That(Wait(session.ReadAsync(s => kept.State)), Is.EqualTo(SessionState.Ended));
        }

        [Test]
        public void TellsTheParentWhenASubagentFailsAndTheParentGoesOn()
        {
            var model = new TestModel(r => Reply.Call("Agent", StartHelper), r => Reply.Failure(ErrorCategory.ServiceError, "The service is down."),
                r => Reply.Text("The helper could not count."));
            var session = Make(Lead(), model);
            Assert.That(Run(session, "Go").Outcome, Is.EqualTo(TurnOutcome.Success));
            var handed = ToolResults(session)[0];
            Assert.That(handed.IsError, Is.True);
            Assert.That(handed.Json.Str("error"), Is.EqualTo("The subagent failed: The service is down."));
        }

        [Test]
        public void EndsARunningSubagentWhenTheParentIsInterrupted()
        {
            AgentSession child = null;
            var reached = new TaskCompletionSource<bool>();
            var stall = Tools.Make("stall", (a, c) =>
            {
                child = c.Session;
                reached.TrySetResult(true);
                return new TaskCompletionSource<ToolOutcome>().Task;
            }, true);
            var model = new TestModel(r => Reply.Call("Agent", StartHelper), r => Reply.Call("stall", new { }));
            var helper = Helper();
            helper.Tools = new List<string> { "stall" };
            var session = Make(Lead(helper), model, tools: stall);
            session.Send("Go");
            Assert.That(reached.Task.Wait(10000), Is.True);
            session.Interrupt();
            Assert.That(Idle(session).Outcome, Is.EqualTo(TurnOutcome.Interrupted));
            Assert.That(child.State, Is.EqualTo(SessionState.Ended));
            Assert.That(child.LastResult.Outcome, Is.EqualTo(TurnOutcome.Interrupted));
        }

        [Test]
        public void ASubagentHasOnlyTheToolsItsDefinitionNamesOverTheSameProviders()
        {
            var files = new MemoryProjectFiles();
            AgentSession seen = null;
            var touch = Tools.Make("touch", (a, c) =>
            {
                seen = c.Session;
                c.Files.WriteText("touched.txt", c.Session.Id, out _);
                return Task.FromResult(ToolOutcome.Ok("{}"));
            });
            var model = ByPrompt(r =>
            {
                int turns = r.Messages.Count(m => m.Role == MessageRole.Assistant);
                if (r.System.StartsWith("You lead.") && turns == 0)
                    return Reply.Call("Agent", StartHelper);
                if (r.System == "You count." && turns == 0)
                    return Reply.Calls(("", "touch", new { }), ("", "echo", new { text = "x" }));
                return Reply.Text("Done.");
            });
            var helper = Helper();
            helper.Tools = new List<string> { "touch" };
            var lead = Lead(helper);
            lead.Tools.Add("touch");
            var options = Options(model, Tools.Echo, touch);
            options.Files = files;
            var session = AgentSession.Create(lead, options);
            Run(session, "Go");
            // The subagent used the host's live resource (the same project folder) through the same provider.
            Assert.That(seen.Parent, Is.SameAs(session));
            Assert.That(files.ReadText("touched.txt"), Is.EqualTo(seen.Id));
            // echo is the host's, but the subagent's definition does not name it.
            var childResults = seen.Conversation.Where(m => m.Role == MessageRole.Tool).ToList();
            Assert.That(childResults[1].Content, Does.Contain("Tool not found: echo."));
        }
    }

    public class SkillTests
    {
        static List<Skill> Skills() => new List<Skill>
        {
            new Skill
            {
                Name = "atmosphere", Description = "Sun, sky, fog and lights.", WhenToUse = "Use it before touching the light.",
                Markdown = "\nThe world now: !{world_atmosphere}. Unknown stays: !{nothing}.\n",
                Resources = { new SkillResource { Path = "presets.md", Text = "dawn\ndusk\n" } },
            },
            new Skill
            {
                Name = "greeting", Description = "Greets someone.",
                Arguments =
                {
                    new SkillArgument { Name = "who", Description = "whom to greet", Required = true }, new SkillArgument { Name = "tone", Description = "how" },
                },
                Markdown = "Greet $who in a $tone tone.\n$ARGUMENTS",
            },
            new Skill { Name = "hidden", Description = "Only the application loads it.", ModelInvocable = false, Markdown = "Secret." },
        };

        static AgentDefinition Skilled() => new AgentDefinition { Name = "skilled", SystemPrompt = "You have skills.", Skills = Skills() };

        [Test]
        public void ListsTheSkillsInTheSystemPromptAndOffersTheSkillTool()
        {
            var compiled = DefinitionCompiler.Compile(Skilled(), null);
            Assert.That(compiled.SystemPrompt, Is.EqualTo(
                "You have skills.\n\nSkills: when a task fits one, call the Skill tool with its name to load its instructions." +
                "\n- atmosphere: Sun, sky, fog and lights. Use it before touching the light.\n- greeting: Greets someone."));
            var tool = compiled.FindTool("Skill");
            Assert.That(tool.Spec.Description, Is.EqualTo(
                "Loads the instructions of one of the skills listed in your instructions. Use it when a skill fits the task.\nArguments of greeting: who (whom to greet), tone? (how)"));
            Assert.That(Same(J(tool.Spec.InputSchemaJson), J(
                "{\"type\":\"object\",\"properties\":{\"skill\":{\"type\":\"string\",\"description\":\"The skill's name.\"}," +
                "\"args\":{\"type\":\"object\",\"description\":\"The skill's arguments by name, for a skill that takes them.\"}},\"required\":[\"skill\"]}")), Is.True);
            // A skill with files brings Read with it.
            Assert.That(compiled.Tools.Select(t => t.Spec.Name), Is.EqualTo(new[] { "Skill", "Read" }));
            var hiddenOnly = Skilled();
            hiddenOnly.Skills = new List<Skill> { Skills()[2] };
            Assert.That(DefinitionCompiler.Compile(hiddenOnly, null).Tools, Is.Empty);
        }

        sealed class Host : SessionHost
        {
            public readonly List<string> Asked = new List<string>();

            public override string SkillValue(string skill, string key)
            {
                Asked.Add($"{skill}/{key}");
                return key == "world_atmosphere" ? "{\"sun\":\"low\"}" : null;
            }
        }

        [Test]
        public void LoadsASkillThroughTheSkillToolWithTheHostFillingItsPlaceholders()
        {
            var model = new TestModel(
                r => Reply.Call("Skill", new { skill = "atmosphere" }),
                r => Reply.Call("Read", new { file_path = "skills/atmosphere/presets.md" }),
                r => Reply.Call("Skill", new { skill = "greeting", args = new { who = "Ada" } }),
                r => Reply.Calls(("", "Skill", new { skill = "greeting" }), ("", "Skill", new { skill = "hidden" })),
                r => Reply.Text("Done."));
            var records = new Recorder();
            var host = new Host();
            var options = Options(model);
            options.Sink = records.Sink;
            options.Host = host;
            var session = AgentSession.Create(Skilled(), options);
            Run(session, "Go");
            var results = ToolResults(session).Select(r => r.Json).ToList();
            Assert.That(Same(results[0], J(
                "{\"skill\":\"atmosphere\",\"instructions\":\"The world now: {\\\"sun\\\":\\\"low\\\"}. Unknown stays: !{nothing}.\",\"files\":[\"skills/atmosphere/presets.md\"]}")),
                Is.True, results[0].ToString());
            Assert.That(host.Asked, Is.EqualTo(new[] { "atmosphere/world_atmosphere", "atmosphere/nothing" }));
            Assert.That(results[1].Str("content"), Is.EqualTo("     1\tdawn\n     2\tdusk\n     3\t\n"));
            Assert.That(Same(results[2], J("{\"skill\":\"greeting\",\"instructions\":\"Greet Ada in a  tone.\\nwho: Ada\"}")), Is.True, results[2].ToString());
            Assert.That(results[3].Str("error"), Is.EqualTo("The skill greeting needs the argument who."));
            Assert.That(results[4].Str("error"), Is.EqualTo("There is no skill hidden."));
            Assert.That(session.InvokedSkills, Is.EqualTo(new[] { "atmosphere", "greeting" }));
            Assert.That(records.All("skill").Select(r => r.Str("name")), Is.EqualTo(new[] { "atmosphere", "greeting" }));
        }

        [Test]
        public void ReadsSkillsFromAFolderOfMarkdownFilesWithFrontMatter()
        {
            string root = TestTemp.Folder("skills");
            try
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.Combine(root, "shaders"));
                System.IO.File.WriteAllText(System.IO.Path.Combine(root, "atmosphere.md"),
                    "---\nname: atmosphere\ndescription: \"Sun, sky, fog and lights.\"\nwhen_to_use: Before touching the light.\n---\n## Light\nWorld: !{world}\n");
                System.IO.File.WriteAllText(System.IO.Path.Combine(root, "geometry.md"), "## Geometry\nMetres.\n");
                System.IO.File.WriteAllText(System.IO.Path.Combine(root, "shaders", "SKILL.md"),
                    "---\ndescription: Node materials.\narguments:\n  material: which material\n  style?: the finish\n---\nWrite $material.\n");
                System.IO.File.WriteAllText(System.IO.Path.Combine(root, "shaders", "nodes.md"), "Principled BSDF\n");
                var skills = SkillFolder.Load(root);
                Assert.That(skills.Select(s => s.Name), Is.EqualTo(new[] { "atmosphere", "geometry", "shaders" }));
                Assert.That((skills[0].Description, skills[0].WhenToUse, skills[0].Markdown),
                    Is.EqualTo(("Sun, sky, fog and lights.", "Before touching the light.", "## Light\nWorld: !{world}\n")));
                Assert.That(skills[1].Markdown, Is.EqualTo("## Geometry\nMetres.\n"));
                Assert.That(skills[2].Arguments.Select(a => (a.Name, a.Description, a.Required)),
                    Is.EqualTo(new[] { ("material", "which material", true), ("style", "the finish", false) }));
                Assert.That(skills[2].Resources.Select(r => (r.Path, r.Text)), Is.EqualTo(new[] { ("nodes.md", "Principled BSDF\n") }));

                // A definition names the folder, relative to the host's content root.
                var definition = new AgentDefinition { Name = "a", SystemPrompt = "You build.", SkillsFolder = System.IO.Path.GetFileName(root) };
                var compiled = DefinitionCompiler.Compile(definition, null, true, System.IO.Path.GetDirectoryName(root));
                Assert.That(compiled.Problems, Is.Empty);
                Assert.That(compiled.SystemPrompt, Does.Contain("- atmosphere: Sun, sky, fog and lights. Before touching the light."));
                Assert.That(compiled.SystemPrompt, Does.Contain("- geometry: "));
                Assert.That(DefinitionCompiler.Compile(new AgentDefinition { Name = "b", SkillsFolder = "nowhere-" + Guid.NewGuid() }, null).Problems,
                    Has.Count.EqualTo(1));
            }
            finally
            {
                if (System.IO.Directory.Exists(root))
                    System.IO.Directory.Delete(root, true);
            }
        }
    }
}
