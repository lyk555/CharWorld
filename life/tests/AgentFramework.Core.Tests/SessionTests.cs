using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgentFramework.Model;
using AgentFramework.Model.Dev;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using static AgentFramework.Core.Tests.Support;

namespace AgentFramework.Core.Tests
{
    public class SessionTests
    {
        [Test]
        public void AnswersAMessageWithAPlainReply()
        {
            var model = new TestModel(r => Reply.Text("Hello."));
            var session = Session(Agent(), model);
            var result = Run(session, "Hi");
            Assert.That(result.Outcome, Is.EqualTo(TurnOutcome.Success));
            Assert.That(result.FinalMessage, Is.EqualTo("Hello."));
            Assert.That(result.SessionId, Is.EqualTo(session.Id));
            Assert.That(session.State, Is.EqualTo(SessionState.Idle));
            Assert.That(Shape(session.Conversation), Is.EqualTo(new[] { "system", "user", "assistant" }));
            Assert.That(model.Requests, Has.Count.EqualTo(1));
            Assert.That(model.Requests[0].Messages.Select(m => (m.Role, m.Content)),
                Is.EqualTo(new[] { (MessageRole.System, "You are a test agent."), (MessageRole.User, "Hi") }));
        }

        [Test]
        public void RunsOnTheScriptedModelProviderOfTheModelLayer()
        {
            var script = new ModelScript();
            script.Replies.Add(new ScriptedReply { ToolCalls = { new ScriptedToolCall("echo", "{\"text\":\"ping\"}") } });
            script.Replies.Add(new ScriptedReply { WhenLastMessageContains = "{\"echo\"", Text = "It said ping." });
            var model = new ScriptedModelProvider(script);
            var session = Session(Agent(tools: "echo"), model, Tools.Echo);
            Assert.That(Run(session, "Echo ping").FinalMessage, Is.EqualTo("It said ping."));
            Assert.That(model.Requests, Has.Count.EqualTo(2));
            Assert.That(ToolResults(session).Single().Json.Str("echo"), Is.EqualTo("ping"));
        }

        [Test]
        public void RunsAToolAndGivesTheModelItsResult()
        {
            var model = new TestModel(r => Reply.Call("echo", new { text = "ping" }), r => Reply.Text("It said ping."));
            var session = Session(Agent(tools: "echo"), model, Tools.Echo);
            var events = new List<SessionEventKind>();
            session.Event += e => events.Add(e.Kind);
            var result = Run(session, "Echo ping");
            Assert.That(result.FinalMessage, Is.EqualTo("It said ping."));
            Assert.That(Shape(session.Conversation), Is.EqualTo(new[] { "system", "user", "assistant", "tool", "assistant" }));
            var results = ToolResults(session);
            Assert.That(results.Single().Name, Is.EqualTo("echo"));
            Assert.That(Same(results.Single().Json, J("{\"echo\":\"ping\"}")), Is.True);
            var offered = model.Requests[0].Tools.Single();
            Assert.That((offered.Name, offered.Description, offered.InputSchemaJson), Is.EqualTo(("echo", "Hands the text back.", Tools.EchoSchema)));
            var last = model.Requests[1].Last;
            Assert.That((last.Role, last.ToolCallId, last.Content), Is.EqualTo((MessageRole.Tool, "call_1_1", "{\"echo\":\"ping\"}")));
            Assert.That(events.Where(k => k != SessionEventKind.Usage), Is.EqualTo(new[]
            {
                SessionEventKind.TurnStarted, SessionEventKind.ToolStarted, SessionEventKind.ToolFinished, SessionEventKind.AssistantDelta,
                SessionEventKind.AssistantMessage, SessionEventKind.TurnEnded,
            }));
            Assert.That(events.Count(k => k == SessionEventKind.Usage), Is.EqualTo(2));
        }

        [Test]
        public void AnswersAnInvalidCallWithWhatIsWrongAndTheTurnGoesOn()
        {
            var model = new TestModel(r => Reply.Calls(("", "echo", new { words = "ping" }), ("", "nothing", new { })),
                r => Reply.Call("echo", new { text = "ping" }), r => Reply.Text("Done."));
            var session = Session(Agent(tools: "echo"), model, Tools.Echo);
            Assert.That(Run(session, "Echo ping").Outcome, Is.EqualTo(TurnOutcome.Success));
            var results = ToolResults(session);
            Assert.That(results[0].IsError, Is.True);
            Assert.That(results[0].Json.Str("error"), Does.Contain("Tool input JSON schema validation failed: $ missing required field 'text'."));
            Assert.That(results[1].Json.Str("error"), Does.Contain("Tool not found: nothing."));
            Assert.That(results[2].IsError, Is.False);
            Assert.That(results[2].Json.Str("echo"), Is.EqualTo("ping"));
        }

        [Test]
        public void RunsConsecutiveReadOnlyCallsTogetherAndAChangingCallAloneInOrder()
        {
            var log = new List<string>();
            ITool Slow(string name, bool readOnly, int ms) => Tools.Make(name, async (a, c) =>
            {
                log.Add("start " + name);
                await Task.Delay(ms);
                log.Add("end " + name);
                return ToolOutcome.Ok(new JObject());
            }, readOnly);
            var model = new TestModel(r => Reply.Calls(("", "lookA", new { }), ("", "lookB", new { }), ("", "change", new { }), ("", "lookA", new { })),
                r => Reply.Text("Done."));
            var session = Session(Agent(tools: new[] { "lookA", "lookB", "change" }), model, Slow("lookA", true, 30), Slow("lookB", true, 60), Slow("change", false, 10));
            Run(session, "Go");
            Assert.That(log, Is.EqualTo(new[] { "start lookA", "start lookB", "end lookA", "end lookB", "start change", "end change", "start lookA", "end lookA" }));
            Assert.That(ToolResults(session).Select(r => r.Name), Is.EqualTo(new[] { "lookA", "lookB", "change", "lookA" }));
        }

        [Test]
        public void ChangingToolsRunOneAfterAnotherAndAnOrderOfTheNodeOverridesTheDefinition()
        {
            var log = new List<string>();
            int running = 0, most = 0;
            ITool Change(string name) => Tools.Make(name, async (a, c) =>
            {
                most = Math.Max(most, ++running);
                log.Add(name);
                await Task.Delay(10);
                --running;
                return ToolOutcome.Ok("{}");
            });
            var calls = new Func<SentRequest, ModelResponse>(r => Reply.Calls(("", "one", new { }), ("", "two", new { }), ("", "three", new { })));
            var session = Session(Agent(tools: new[] { "one", "two", "three" }), new TestModel(calls, r => Reply.Text("Done.")), Change("one"), Change("two"), Change("three"));
            Run(session, "Go");
            Assert.That(most, Is.EqualTo(1));
            Assert.That(log, Is.EqualTo(new[] { "one", "two", "three" }));

            most = 0;
            var together = Agent(tools: new[] { "one", "two", "three" });
            together.Graph = Templates.Configure(Templates.ClaudeCodeLoop(), "RunTools", new JObject { ["order"] = "AllTogether" });
            Run(Session(together, new TestModel(calls, r => Reply.Text("Done.")), Change("one"), Change("two"), Change("three")), "Go");
            Assert.That(most, Is.EqualTo(3));
        }

        [Test]
        public void FeedsAToolFailureBackAsAnErrorAndStopsTheTurnWhenTheToolIsBroken()
        {
            var flaky = Tools.Make("flaky", (a, c) =>
            {
                bool hard = a["hard"]?.Type == JTokenType.Boolean && (bool)a["hard"];
                return Task.FromResult(ToolOutcome.Fail(hard ? "The device is gone." : "Try another way.", !hard));
            }, true, schema: "{\"type\":\"object\",\"properties\":{\"hard\":{\"type\":\"boolean\"}}}");
            var model = new TestModel(r => Reply.Call("flaky", new { }), r => Reply.Call("flaky", new { hard = true }));
            var session = Session(Agent(tools: "flaky"), model, flaky);
            var result = Run(session, "Go");
            var first = ToolResults(session)[0];
            Assert.That(first.IsError, Is.True);
            Assert.That(Same(first.Json, J("{\"error\":\"Try another way.\"}")), Is.True);
            Assert.That(result.Outcome, Is.EqualTo(TurnOutcome.Failed));
            Assert.That(result.Category, Is.EqualTo(ErrorCategory.ToolInfrastructure));
            Assert.That(result.Message, Does.Contain("Tool 'flaky' cannot be executed and will not be retried: The device is gone."));
        }

        [Test]
        public void KeepsALongResultAsASessionFileTheModelCanReadInParts()
        {
            var longTool = Tools.Make("long", (a, c) => Task.FromResult(ToolOutcome.Ok("START" + new string('-', 5000) + "END")), true);
            var model = new TestModel(r => Reply.Call("long", new { }), r => Reply.Call("Read", new { file_path = "outputs/call_1_1.txt", limit = 1 }),
                r => Reply.Text("Done."));
            var definition = Agent(tools: new[] { "Read", "long" });
            definition.ToolOutput = new ToolOutputPolicy { MaxInlineChars = 1000, HeadChars = 10, TailChars = 5 };
            var session = Session(definition, model, longTool);
            Run(session, "Go");
            var results = ToolResults(session);
            var spilled = results[0].Json;
            Assert.That(spilled.Str("output_saved"), Is.EqualTo("outputs/call_1_1.txt"));
            Assert.That((int)spilled["chars"], Is.EqualTo(5008));
            Assert.That(spilled.Str("head"), Is.EqualTo("START-----"));
            Assert.That(spilled.Str("tail"), Is.EqualTo("--END"));
            Assert.That(spilled.Str("how_to_read"), Does.Contain("Read it with Read (file_path \"outputs/call_1_1.txt\""));
            Assert.That(results[1].Json.Str("content").Length, Is.LessThan(1000));
            Assert.That(results[1].Json.Str("content"), Does.Contain("     1\tSTART"));
        }

        [Test]
        public void TimesACallOutAndLetsTheTurnGoOn()
        {
            var stuck = Tools.Make("stuck", (a, c) => new TaskCompletionSource<ToolOutcome>().Task, true, timeoutSeconds: 0.05);
            var model = new TestModel(r => Reply.Call("stuck", new { }), r => Reply.Text("Gave up."));
            var session = Session(Agent(tools: "stuck"), model, stuck);
            Assert.That(Run(session, "Go").Outcome, Is.EqualTo(TurnOutcome.Success));
            Assert.That(ToolResults(session)[0].Json.Str("error"), Is.EqualTo("The tool did not finish within 0.05 seconds and was stopped."));
        }

        [Test]
        public void ShowsTheModelTheImagesAToolReturnsAfterTheBatchsResults()
        {
            var look = Tools.Make("look", (a, c) => Task.FromResult(ToolOutcome.Ok(new JObject { ["view"] = "front" },
                new[] { ContentPart.MakeImageBytes(TinyPng, "image/png") })), true);
            var model = new TestModel(r => Reply.Calls(("", "look", new { }), ("", "echo", new { text = "x" })), r => Reply.Text("I see it."));
            var records = new Recorder();
            var options = Options(model, look, Tools.Echo);
            options.Sink = records.Sink;
            var session = AgentSession.Create(Agent(tools: new[] { "look", "echo" }), options);
            Run(session, "Look");
            Assert.That(Shape(session.Conversation), Is.EqualTo(new[] { "system", "user", "assistant", "tool", "tool", "user:observation", "assistant" }));
            var sent = model.Requests[1].Messages;
            var observation = sent[5];
            Assert.That(observation.Role, Is.EqualTo(MessageRole.User));
            Assert.That(observation.ObservedToolCallId, Is.EqualTo("call_1_1"));
            Assert.That(observation.ContentParts[0].Text, Is.EqualTo("Generated observation from tool call call_1_1. Its details are in that tool result."));
            Assert.That(observation.ContentParts[1].Type, Is.EqualTo(ContentPartType.ImageBytes));
            Assert.That(observation.ContentParts[1].Bytes, Is.EqualTo(TinyPng));
            Assert.That(observation.ContentParts[1].IsObservation, Is.True);
            // Without a store the record keeps the image's bytes.
            var stored = records.All("message").Select(r => r.Obj("message")).First(m => m.Str("observed_tool_call") == "call_1_1");
            Assert.That(stored.Arr("parts")[1].Value<string>("type"), Is.EqualTo("image_bytes"));
        }

        [Test]
        public void FailsTheTurnOfAGraphThatCannotRunAndSaysWhy()
        {
            var definition = Agent();
            definition.Graph = new AgentGraph
            {
                Name = "Broken",
                Nodes = { new GraphNode { Id = "start", Kind = "Start" }, new GraphNode { Id = "x", Kind = "Teleport" } },
                Links = { new GraphLink("start", "Done", "x") },
            };
            var session = Session(definition, new TestModel());
            var result = Run(session, "Go");
            Assert.That(result.Outcome, Is.EqualTo(TurnOutcome.Failed));
            Assert.That(result.Category, Is.EqualTo(ErrorCategory.Configuration));
            Assert.That(result.Message, Does.Contain("The agent's flow graph cannot run: Node x is of an unknown kind: Teleport."));
            Assert.That(session.State, Is.EqualTo(SessionState.Idle));

            // A tool the definition names that no provider has is a configuration problem too.
            var missing = Run(Session(Agent(tools: "ghost"), new TestModel()), "Go");
            Assert.That(missing.Message, Does.Contain("No tool provider has the tool ghost."));
        }

        [Test]
        public void PermissionsAreDontAskDenyRulesAndTheHostsHook()
        {
            var change = Tools.Make("change", (a, c) => Task.FromResult(ToolOutcome.Ok(new JObject { ["changed"] = true })),
                schema: "{\"type\":\"object\",\"properties\":{\"what\":{\"type\":\"string\"}}}");
            JObject Once(Action<AgentDefinition> edit = null, PermissionHook hook = null, string toolName = "change")
            {
                var model = new TestModel(r => Reply.Call(toolName, new { what = "the door" }), r => Reply.Text("Done."));
                var definition = Agent(tools: "change");
                edit?.Invoke(definition);
                var options = Options(model, change);
                options.PermissionHook = hook;
                var session = AgentSession.Create(definition, options);
                Run(session, "Go");
                return ToolResults(session)[0].Json;
            }
            // Everything the definition gives its agent runs, nothing asks.
            Assert.That(Same(Once(), J("{\"changed\":true}")), Is.True);
            Assert.That(Once(d => d.Permissions.Deny.Add(new PermissionRule { Tool = "change", ArgumentsContain = "door" })).Str("error"),
                Is.EqualTo("A permission rule denies change with \"door\" in its arguments."));
            Assert.That(Same(Once(d => d.Permissions.Deny.Add(new PermissionRule { Tool = "change", ArgumentsContain = "window" })), J("{\"changed\":true}")), Is.True);
            Assert.That(Once(d => d.Permissions.Deny.Add(new PermissionRule { Tool = "ch*" })).Str("error"), Is.EqualTo("A permission rule denies ch*."));
            Assert.That(Once(hook: (s, call) => call.Name == "change" ? "Not today." : null).Str("error"), Is.EqualTo("Not today."));
            // A tool the definition does not give it is not there at all, whoever provides it.
            Assert.That(Once(d => d.DisallowedTools.Add("change")).Str("error"), Does.StartWith("Tool not found: change."));
        }

        [Test]
        public void JoinsAQueuedMessageAfterTheToolResultsOfTheReplyBeingWorkedOn()
        {
            var pause = Tools.Make("pause", (a, c) =>
            {
                c.Session.Send("And make it blue.");
                return Task.FromResult(ToolOutcome.Ok(new JObject { ["paused"] = true }));
            }, true);
            var model = new TestModel(r => Reply.Call("pause", new { }), r => Reply.Text("Blue it is."));
            var session = Session(Agent(tools: "pause"), model, pause);
            var events = new List<SessionEventKind>();
            session.Event += e => events.Add(e.Kind);
            var result = Run(session, "Build a wall");
            Assert.That(result.FinalMessage, Is.EqualTo("Blue it is."));
            Assert.That(Shape(session.Conversation), Is.EqualTo(new[] { "system", "user", "assistant", "tool", "user:host.queued_message", "assistant" }));
            Assert.That(session.Conversation[4].Content, Is.EqualTo("And make it blue."));
            Assert.That(model.Requests[1].Last.Content, Is.EqualTo("And make it blue."));
            Assert.That(events.Count(k => k == SessionEventKind.TurnEnded), Is.EqualTo(1));
            Assert.That(events, Does.Contain(SessionEventKind.MessageQueued));
            Assert.That(events, Does.Contain(SessionEventKind.MessageInjected));
        }

        [Test]
        public void StartsTheNextTurnWithAMessageThatArrivedWhileTheModelOnlyWroteText()
        {
            var model = new TestModel(r => Reply.Text("First."), r => Reply.Text("Second."));
            var session = Session(Agent(), model);
            var finals = new List<string>();
            session.Event += e =>
            {
                if (e.Kind == SessionEventKind.TurnEnded)
                    finals.Add(e.Result.FinalMessage);
            };
            session.Send("one");
            session.Send("two");
            var result = Idle(session);
            Assert.That(finals, Is.EqualTo(new[] { "First.", "Second." }));
            Assert.That(result.FinalMessage, Is.EqualTo("Second."));
            Assert.That(Shape(session.Conversation), Is.EqualTo(new[] { "system", "user", "assistant", "user", "assistant" }));
        }

        [Test]
        public void InterruptGivesEveryUnfinishedCallAResultRecordsItAndTakesTheNextMessage()
        {
            var started = new TaskCompletionSource<bool>();
            var hang = Tools.Make("hang", (a, c) =>
            {
                started.TrySetResult(true);
                return new TaskCompletionSource<ToolOutcome>().Task;
            });
            var model = new TestModel(r => Reply.Calls(("", "echo", new { text = "one" }), ("", "hang", new { }), ("", "echo", new { text = "never" })),
                r => Reply.Text("Back again."));
            var records = new Recorder();
            var options = Options(model, Tools.Echo, hang);
            options.Sink = records.Sink;
            var session = AgentSession.Create(Agent(tools: new[] { "echo", "hang" }), options);
            session.Send("Go");
            Assert.That(started.Task.Wait(10000), Is.True);
            session.Interrupt("The user pressed stop.");
            var interrupted = Idle(session);
            Assert.That(interrupted.Outcome, Is.EqualTo(TurnOutcome.Interrupted));
            Assert.That(interrupted.Message, Is.EqualTo("The user pressed stop."));
            Assert.That(interrupted.Category, Is.EqualTo(ErrorCategory.Cancelled));
            Assert.That(Shape(session.Conversation), Is.EqualTo(new[] { "system", "user", "assistant", "tool", "tool", "tool", "user:host.interrupted" }));
            var results = ToolResults(session);
            Assert.That(results[0].Json.Str("echo"), Is.EqualTo("one"));
            Assert.That(results[1].Json.Str("error"), Is.EqualTo("Not executed: the user interrupted the turn before this call finished."));
            Assert.That(results[2].Json.Str("error"), Is.EqualTo("Not executed: the user interrupted the turn before this call finished."));
            Assert.That(session.Conversation.Last().Content, Is.EqualTo("[Request interrupted by user]"));
            Assert.That(records.First("turn_end").Str("outcome"), Is.EqualTo("interrupted"));

            var next = Run(session, "Are you there?");
            Assert.That(next.Outcome, Is.EqualTo(TurnOutcome.Success));
            Assert.That(next.FinalMessage, Is.EqualTo("Back again."));
            Assert.That(model.Requests, Has.Count.EqualTo(2));
            Assert.That(model.Requests[1].Messages.Select(m => m.Role), Is.EqualTo(new[]
            {
                MessageRole.System, MessageRole.User, MessageRole.Assistant, MessageRole.Tool, MessageRole.Tool, MessageRole.Tool, MessageRole.User,
                MessageRole.User,
            }));
        }

        [Test]
        public void InterruptStopsAModelCallUnderWayAndStartsTheQueuedMessageAsTheNextTurn()
        {
            var asked = new TaskCompletionSource<bool>();
            var model = new TestModel().ThenAsync(async (r, cancel) =>
            {
                asked.TrySetResult(true);
                await Task.Delay(Timeout.Infinite, cancel);
                return Reply.Text("never");
            }).Then(r => Reply.Text("Second answer."));
            var session = Session(Agent(), model);
            session.Send("First question");
            Assert.That(asked.Task.Wait(10000), Is.True);
            session.Send("Second question");
            session.Interrupt();
            var result = Idle(session);
            Assert.That(result.Outcome, Is.EqualTo(TurnOutcome.Success));
            Assert.That(result.FinalMessage, Is.EqualTo("Second answer."));
            Assert.That(Shape(session.Conversation), Is.EqualTo(new[] { "system", "user", "user:host.interrupted", "user", "assistant" }));
        }

        [Test]
        public void TheEventQueueHandsEventsToAnotherThreadInOrder()
        {
            var model = new TestModel(r => Reply.Call("echo", new { text = "ping" }), r => Reply.Text("Done."));
            var session = Session(Agent(tools: "echo"), model, Tools.Echo);
            using (var queue = new SessionEventQueue(session))
            {
                Run(session, "Go");
                var events = new List<SessionEvent>();
                queue.Drain(events);
                Assert.That(events.First().Kind, Is.EqualTo(SessionEventKind.TurnStarted));
                Assert.That(events.Last().Kind, Is.EqualTo(SessionEventKind.TurnEnded));
                var started = events.Single(e => e.Kind == SessionEventKind.ToolStarted);
                var finished = events.Single(e => e.Kind == SessionEventKind.ToolFinished);
                Assert.That((started.ToolName, started.Summary), Is.EqualTo(("echo", "{\"text\":\"ping\"}")));
                Assert.That((finished.Success, finished.Summary), Is.EqualTo((true, "{\"echo\":\"ping\"}")));
                Assert.That(events.All(e => e.SessionId == session.Id && e.Agent == "tester"), Is.True);
                Assert.That(queue.Count, Is.EqualTo(0));
            }
        }
    }

    public class ChecksTests
    {
        static readonly ICheckKind NeedsWord = new FunctionCheck("NeedsWord", c =>
            c.Subject.Text.Contains(c.Config.Str("word")) ? null : CheckAnswer.Block($"Your reply must contain {c.Config.Str("word")}."));

        static AgentSession WithGraph(AgentGraph graph, TestModel model, CheckRegistry checks, params ITool[] tools)
        {
            var definition = Agent(tools: tools.Select(t => t.Spec.Name).ToArray());
            definition.Graph = graph;
            var options = Options(model, tools);
            options.Checks = checks;
            return AgentSession.Create(definition, options);
        }

        static JObject Slot(string slot, params JObject[] checks) => new JObject { [slot] = new JArray(checks) };

        [Test]
        public void KeepsTheTurnGoingWhenACheckBeforeTheEndBlocks()
        {
            var model = new TestModel(r => Reply.Text("Almost."), r => Reply.Text("DONE now."));
            var graph = Templates.Configure(Templates.ClaudeCodeLoop(), "CheckBeforeEnd", Slot("checks", new JObject { ["kind"] = "NeedsWord", ["word"] = "DONE" }));
            var session = WithGraph(graph, model, CheckRegistry.Default.With(NeedsWord));
            Assert.That(Run(session, "Go").FinalMessage, Is.EqualTo("DONE now."));
            Assert.That(Shape(session.Conversation), Is.EqualTo(new[] { "system", "user", "assistant", "user:host.stop_feedback", "assistant" }));
            Assert.That(session.Conversation[3].Content, Is.EqualTo("Your reply must contain DONE."));
        }

        [Test]
        public void LetsTheTurnEndAfterTheCapOfBlocksInARow()
        {
            var model = new TestModel(r => Reply.Text("No."), r => Reply.Text("Still no."));
            var config = Slot("checks", new JObject { ["kind"] = "NeedsWord", ["word"] = "DONE" });
            config["blockCap"] = 1;
            var session = WithGraph(Templates.Configure(Templates.ClaudeCodeLoop(), "CheckBeforeEnd", config), model, CheckRegistry.Default.With(NeedsWord));
            Assert.That(Run(session, "Go").FinalMessage, Is.EqualTo("Still no."));
        }

        [Test]
        public void DropsAMessageAMessageCheckBlocks()
        {
            var model = new TestModel();
            var graph = Templates.Configure(Templates.ClaudeCodeLoop(), "AddMessage", Slot("messageChecks", new JObject { ["kind"] = "NeedsWord", ["word"] = "please" }));
            var session = WithGraph(graph, model, CheckRegistry.Default.With(NeedsWord));
            var blocked = new List<string>();
            session.Event += e =>
            {
                if (e.Kind == SessionEventKind.MessageBlocked)
                    blocked.Add(e.Text);
            };
            Assert.That(Run(session, "Do it"), Is.Null);
            Assert.That(blocked, Is.EqualTo(new[] { "Your reply must contain please." }));
            Assert.That(model.Requests, Is.Empty);
            Assert.That(session.State, Is.EqualTo(SessionState.Idle));
        }

        [Test]
        public void RefusesACallACheckBeforeTheToolDeniesAndEndsTheTurnWhenACheckAfterTheBatchBlocks()
        {
            var registry = new CheckRegistry(new ICheckKind[]
            {
                new FunctionCheck("NoPing", c => c.Subject.Call.ArgumentsJson.Contains("ping") ? CheckAnswer.Block("No pinging.") : null),
                new FunctionCheck("Enough", c => CheckAnswer.Block("That is enough for one turn.")),
            });
            var config = Slot("beforeToolChecks", new JObject { ["kind"] = "NoPing" });
            config["afterToolsChecks"] = new JArray(new JObject { ["kind"] = "Enough" });
            var model = new TestModel(r => Reply.Calls(("", "echo", new { text = "ping" }), ("", "echo", new { text = "pong" })));
            var session = WithGraph(Templates.Configure(Templates.ClaudeCodeLoop(), "RunTools", config), model, registry, Tools.Echo);
            var result = Run(session, "Go");
            var results = ToolResults(session);
            Assert.That(results[0].Json.Str("error"), Is.EqualTo("No pinging."));
            Assert.That(results[1].Json.Str("echo"), Is.EqualTo("pong"));
            Assert.That(result.Outcome, Is.EqualTo(TurnOutcome.Success));
            Assert.That(result.FinalMessage, Is.EqualTo("That is enough for one turn."));
        }

        [Test]
        public void AsksForARewriteUntilTheReplyIsJsonThatFitsAndHandsTheJsonOver()
        {
            var model = new TestModel(r => Reply.Text("The answer is four."), r => Reply.Text("```json\n{\"answer\": 4}\n```"));
            var definition = Agent();
            definition.Output = new OutputFormat { SchemaJson = "{\"type\":\"object\",\"properties\":{\"answer\":{\"type\":\"integer\"}},\"required\":[\"answer\"]}" };
            var session = Session(definition, model);
            var result = Run(session, "2 + 2?");
            Assert.That(result.Outcome, Is.EqualTo(TurnOutcome.Success));
            Assert.That(result.StructuredOutput, Is.EqualTo("{\"answer\": 4}"));
            Assert.That(session.Conversation[3].Kind, Is.EqualTo(HostMessage.StopFeedback));
            Assert.That(session.Conversation[3].Content,
                Is.EqualTo("Your reply must be JSON that matches the output schema: The reply is not JSON. Reply again with the JSON only."));
            // The schema goes with the request, as its response format.
            Assert.That(model.Requests[0].Options.OutputSchemaJson, Is.EqualTo(definition.Output.SchemaJson));
        }
    }

    public class ModelFailureTests
    {
        [Test]
        public void EndsTheTurnAsFailedWithTheServiceCategory()
        {
            var session = Session(Agent(), new TestModel(r => Reply.Failure(ErrorCategory.RateLimited, "Too many requests.")));
            var errors = new List<string>();
            session.Event += e =>
            {
                if (e.Kind == SessionEventKind.Error)
                    errors.Add(e.Text);
            };
            var result = Run(session, "Hi");
            Assert.That((result.Outcome, result.Message, result.Category, result.Retryable),
                Is.EqualTo((TurnOutcome.Failed, "Too many requests.", ErrorCategory.RateLimited, true)));
            Assert.That(errors, Is.EqualTo(new[] { "Too many requests." }));
            Assert.That(session.State, Is.EqualTo(SessionState.Idle));
        }

        static ModelResponse Broken(string arguments, int index)
        {
            var diagnostic = new JObject
            {
                ["error_type"] = "invalid_tool_call", ["output_index"] = index, ["field"] = "input", ["error"] = "must be one complete JSON object",
                ["rejected_calls"] = new JArray(new JObject { ["output_index"] = index, ["call_id"] = "toolu_9", ["name"] = "echo", ["arguments"] = arguments }),
            };
            var response = Reply.Failure(ErrorCategory.ModelFormat,
                $"Anthropic tool_use content[{index}].input: must be one complete JSON object. No calls from this response were executed.", "invalid_tool_call");
            response.ToolCallFailureJson = Json.Write(diagnostic);
            response.Usage = new ModelUsage { InputTokens = 100, OutputTokens = 20, ModelCalls = 1 };
            return response;
        }

        [Test]
        public void HandsAReplyWhoseToolCallIsNotACompleteCallBackToTheModel()
        {
            var model = new TestModel(r => Broken("{\"text\": \"pi", 1), r => Reply.Call("echo", new { text = "ping" }), r => Reply.Text("It said ping."));
            var session = Session(Agent(tools: "echo"), model, Tools.Echo);
            Assert.That(Run(session, "Echo ping").FinalMessage, Is.EqualTo("It said ping."));
            Assert.That(Shape(session.Conversation),
                Is.EqualTo(new[] { "system", "user", "user:host.tool_call_error", "assistant", "tool", "assistant" }));
            string feedback = session.Conversation[2].Content;
            Assert.That(feedback, Does.Contain("HOST TOOL-CALL FORMAT ERROR (correction 1)"));
            Assert.That(feedback, Does.Contain("NONE of its tool calls ran"));
            Assert.That(feedback, Does.Contain("\"arguments\":\"{\\\"text\\\": \\\"pi\""));
            Assert.That(session.Usage.ModelCalls, Is.EqualTo(3));
        }

        [Test]
        public void FailsTheTurnOnceMalformedRepliesPassTheAllowanceTheDefinitionGives()
        {
            var definition = Agent(tools: "echo");
            definition.MaxConsecutiveFormatCorrections = 2;
            var session = Session(definition, new TestModel(r => Broken("[1]", 0), r => Broken("[1]", 0), r => Broken("[1]", 0)), Tools.Echo);
            var result = Run(session, "Echo");
            Assert.That(result.Outcome, Is.EqualTo(TurnOutcome.Failed));
            Assert.That(result.Message, Does.StartWith("Model-response correction allowance exhausted (2). Anthropic tool_use content[0]"));
        }

        [Test]
        public void HandsAnEmptyReplyBackOnce()
        {
            var empty = Reply.Failure(ErrorCategory.ModelFormat, "Completed reply contained no usable assistant text or tool calls.", "empty_output");
            empty.EmptyOutputDiagnosticJson = "{\"blocks\":0}";
            var session = Session(Agent(), new TestModel(r => empty, r => Reply.Text("Here.")));
            Assert.That(Run(session, "Go").FinalMessage, Is.EqualTo("Here."));
            Assert.That(session.Conversation[2].Kind, Is.EqualTo(HostMessage.EmptyOutputError));
            Assert.That(session.Conversation[2].Content, Does.StartWith("HOST RESPONSE ERROR empty_output (correction 1)"));
        }

        static ModelResponse CutOff(string text, bool inToolCall = false)
        {
            var response = Reply.Failure(ErrorCategory.ModelFormat, "Model response stopped at the output limit while writing text.", "max_output_tokens");
            response.AssistantMessage = text;
            response.TruncatedInToolCall = inToolCall;
            return response;
        }

        [Test]
        public void GoesOnFromAReplyCutOffAtTheOutputLimit()
        {
            var session = Session(Agent(), new TestModel(r => CutOff("The first half"), r => Reply.Text(" and the second.")));
            Assert.That(Run(session, "Write").FinalMessage, Is.EqualTo(" and the second."));
            Assert.That(Shape(session.Conversation), Is.EqualTo(new[] { "system", "user", "assistant", "user:host.output_limit", "assistant" }));
            Assert.That(session.Conversation[3].Content, Is.EqualTo(AgentSession.ResumeAfterOutputLimit));

            // Nothing written: asked once more; nothing twice, or cut inside a tool call: the turn fails.
            var twice = Session(Agent(), new TestModel(r => CutOff(""), r => CutOff("")));
            Assert.That(Run(twice, "Write").Message, Is.EqualTo("The reply reached the output limit before writing anything, twice."));
            var inCall = Session(Agent(), new TestModel(r => CutOff("", true)));
            Assert.That(Run(inCall, "Write").Category, Is.EqualTo(ErrorCategory.ModelFormat));
        }

        [Test]
        public void SendsTheDefinitionsOutputCapAndThinkingSettingWithEveryRequest()
        {
            var model = new TestModel(r => Reply.Text("Fine."));
            var definition = Agent();
            definition.MaxOutputTokens = 256000;
            definition.ThinkingArea = "scene";
            var options = Options(model);
            options.ReasoningEffortFor = area => area == "scene" ? ReasoningEffort.High : (ReasoningEffort?)null;
            Run(AgentSession.Create(definition, options), "Go");
            var sent = model.Requests[0].Options;
            Assert.That(sent.MaxOutputTokens, Is.EqualTo(256000));
            Assert.That(sent.OverrideReasoningEffort, Is.True);
            Assert.That(sent.ReasoningEffort, Is.EqualTo(ReasoningEffort.High));

            // The HTTP provider puts the cap into the request body without changing its config.
            var config = new ModelConfig { Protocol = ModelProtocol.AnthropicMessages, Model = "m", EndpointUrl = "https://example.invalid/v1/messages", MaxTokens = 8000 };
            var provider = new HttpModelProvider(config);
            Assert.That(provider.BuildRequestPreview(new[] { AgentMessage.User("Hi") }, null, false, new ModelRequestOptions { MaxOutputTokens = 256000 },
                out string body, out string error), Is.True, error);
            Assert.That((int)Json.ParseObject(body)["max_tokens"], Is.EqualTo(256000));
            Assert.That(config.MaxTokens, Is.EqualTo(8000));
        }
    }

    public class LoopIsDataTests
    {
        [Test]
        public void RunsASessionOnAGraphThatIsNotTheTemplateWithANodeKindOfTheHost()
        {
            // Ask the model, then ask it once more to check its answer, then end: no tools, no context management, no waiting.
            var secondLook = new NodeKind<AgentSession>("SecondLook", new[] { "Again", "Enough" }, c =>
            {
                int looks = int.Parse(c.GetVariable("looks") ?? "0") + 1;
                c.SetVariable("looks", looks.ToString());
                return NodeResult.Take(looks < 2 ? "Again" : "Enough", c.LastOutput);
            });
            var graph = new AgentGraph
            {
                Name = "TwoPasses",
                Nodes =
                {
                    new GraphNode { Id = "start", Kind = "Start" }, new GraphNode { Id = "message", Kind = "AddMessage" },
                    new GraphNode { Id = "ask", Kind = "CallModel" }, new GraphNode { Id = "look", Kind = "SecondLook" },
                    new GraphNode { Id = "remind", Kind = "AddReminder", Config = new JObject { ["template"] = "You said: {last_output} Check it once more against \"{asked}\"." } },
                    new GraphNode { Id = "end", Kind = "EndTurn" },
                },
                Links =
                {
                    new GraphLink("start", "Done", "message"), new GraphLink("message", "Done", "ask"), new GraphLink("ask", "Text", "look"),
                    new GraphLink("look", "Again", "remind"), new GraphLink("remind", "Done", "ask"), new GraphLink("look", "Enough", "end"),
                    new GraphLink("ask", "Failed", "end"),
                },
                Variables = { new GraphVariable { Name = "looks", Type = GraphValueType.Integer }, new GraphVariable { Name = "asked", Default = "the question" } },
            };
            var nodes = AgentNodes.Registry.With(secondLook);
            Assert.That(GraphExecutor.Validate(graph, nodes), Is.Empty);
            var model = new TestModel(r => Reply.Text("Five."), r => Reply.Text("Four."), r => Reply.Text("Again four."), r => Reply.Text("Still four."));
            var definition = Agent();
            definition.Graph = graph;
            var options = Options(model);
            options.Nodes = nodes;
            var session = AgentSession.Create(definition, options);
            var first = Run(session, "2 + 2?");
            Assert.That(first.FinalMessage, Is.EqualTo("Four."));
            Assert.That(model.Requests, Has.Count.EqualTo(2));
            Assert.That(Shape(session.Conversation), Is.EqualTo(new[] { "system", "user", "assistant", "user:host.stop_feedback", "assistant" }));
            Assert.That(session.Conversation[3].Content, Is.EqualTo("You said: Five. Check it once more against \"the question\"."));
            // The graph ended with the turn; the next message runs it again from Start.
            Assert.That(Run(session, "Sure?").FinalMessage, Is.EqualTo("Still four."));
            Assert.That(model.Requests, Has.Count.EqualTo(4));
        }
    }

    public class TranscriptTests
    {
        [Test]
        public void WritesTheRecordsOfASimpleTurnThroughTheSinkInOrder()
        {
            var model = new TestModel(r => Reply.Text("Hello.", 40, 6, 10));
            var records = new Recorder();
            var options = Options(model);
            options.Sink = records.Sink;
            options.SessionId = "session-1";
            options.Now = () => new DateTime(2026, 11, 12, 8, 0, 0, DateTimeKind.Utc);
            var session = AgentSession.Create(Agent(), options);
            Run(session, "Hi");
            Assert.That(records.Types(), Is.EqualTo(new[]
            {
                "session", "turn_start", "event.user", "message", "message", "anchor", "usage", "event.assistant", "message", "event.run_end", "turn_end",
            }));
            foreach (var record in records.Records)
            {
                Assert.That(record.Str("session_id"), Is.EqualTo("session-1"));
                Assert.That(record.Str("timestamp"), Is.EqualTo("2026-11-12T08:00:00.000Z"));
            }
            Assert.That(((int)records.First("session")["version"], records.First("session").Str("agent")), Is.EqualTo((2, "tester")));
            Assert.That(records.First("event.user").Str("text"), Is.EqualTo("Hi"));
            var usage = records.First("usage");
            Assert.That(((long)usage["input_tokens"], (long)usage["cached_input_tokens"], (long)usage["output_tokens"], (long)usage["total_tokens"],
                (long)usage["model_calls"]), Is.EqualTo((40L, 10L, 6L, 46L, 1L)));
            Assert.That(records.First("event.assistant").Str("text"), Is.EqualTo("Hello."));
            Assert.That(records.All("message").Select(r => r.Obj("message").Str("role")), Is.EqualTo(new[] { "system", "user", "assistant" }));
            Assert.That(records.First("turn_end").Str("outcome"), Is.EqualTo("success"));
            Assert.That(session.Usage, Is.EqualTo(new AgentUsage { Input = 40, CachedInput = 10, Output = 6, ModelCalls = 1 }));
        }
    }
}
