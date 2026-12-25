using System.Collections.Generic;
using System.IO;
using System.Linq;
using AgentFramework.Model.Dev;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using static AgentFramework.Model.Tests.TestSupport;

namespace AgentFramework.Model.Tests
{
    // The model layer alone, without a session: the turn a session whose agent keeps a task list (TaskCreate) would run is
    // driven here by hand: request, run the tool calls (a TaskCreate adds a task), send the results,
    // request again until a reply has no calls.
    public class DevTests
    {
        static readonly ModelTool TaskCreate = new ModelTool("TaskCreate", "Create a task.",
            """{"type":"object","properties":{"subject":{"type":"string"}},"required":["subject"]}""");

        static ModelScript Script() => new ModelScript
        {
            Replies =
            {
                new ScriptedReply { ToolCalls = { new ScriptedToolCall("TaskCreate", """{"subject":"Raise the walls"}""") } },
                new ScriptedReply { Text = "The walls are planned." },
            },
        };

        sealed class Turn
        {
            public readonly List<string> Tasks = new List<string>();
            public ModelResponse Last;
        }

        // One turn as the session runs it: the system prompt and the history, then the model until it stops calling tools.
        static Turn Run(IModelProvider model, List<AgentMessage> history, string prompt, ModelStreamHandlers stream = null)
        {
            var turn = new Turn();
            history.Add(AgentMessage.User(prompt));
            while (true)
            {
                var response = Await(model.RequestAsync(history, new[] { TaskCreate }, null, stream));
                turn.Last = response;
                if (!response.Succeeded || response.ToolCalls.Count == 0)
                {
                    if (response.Succeeded)
                        history.Add(AgentMessage.Assistant(response.AssistantMessage));
                    return turn;
                }
                var calls = new JArray(response.ToolCalls.Select(c => new JObject
                {
                    ["id"] = c.Id,
                    ["type"] = "function",
                    ["function"] = new JObject { ["name"] = c.Name, ["arguments"] = c.ArgumentsJson },
                }));
                var assistant = AgentMessage.Assistant(response.AssistantMessage);
                assistant.ToolCallsJson = Json.Write(calls);
                history.Add(assistant);
                foreach (var call in response.ToolCalls)
                {
                    string subject = Json.ParseObject(call.ArgumentsJson).Str("subject") ?? "";
                    turn.Tasks.Add(subject);
                    var result = AgentMessage.Make(MessageRole.Tool, $"Task #{turn.Tasks.Count} created: {subject}");
                    result.ToolCallId = call.Id;
                    history.Add(result);
                }
            }
        }

        static List<AgentMessage> NewHistory() => new List<AgentMessage> { AgentMessage.System("rules") };

        // A scripted model answers later, streams its text, and calls the tools its script names.
        [Test]
        public void ScriptedModel()
        {
            var model = new ScriptedModelProvider(Script());
            string streamed = "";
            var stream = new ModelStreamHandlers { OnText = text => streamed += text };
            var history = NewHistory();
            history.Add(AgentMessage.User("Plan the hall."));
            var first = model.Start(history, new[] { TaskCreate }, null, stream);
            Assert.That(first.Completion.IsCompleted, Is.False, "Not answered in the same frame");
            first.Cancel();
            Assert.That(Await(first.Completion).Cancelled, Is.True, "A request not yet answered can be cancelled");

            model = new ScriptedModelProvider(Script());
            history = NewHistory();
            var turn = Run(model, history, "Plan the hall.", stream);
            Assert.That(turn.Tasks.Count, Is.EqualTo(1), "The scripted tool call ran");
            Assert.That(turn.Last.AssistantMessage, Is.EqualTo("The walls are planned."), "Then the scripted answer ended the turn");
            Assert.That(streamed, Is.EqualTo("The walls are planned."), "Its text was streamed");
            turn = Run(model, history, "And now?");
            Assert.That(turn.Last.Succeeded, Is.False, "A used-up script fails the request");
            Assert.That(turn.Last.ErrorMessage, Does.Contain("no reply for request"));
        }

        // Asked to, a scripted model writes its calls' input over time, as a model writing code does: in growing pieces, each
        // with the call's id and tool, the last the whole input.
        [Test]
        public void ScriptedCallsStreamTheirInput()
        {
            string code = "{\"code\":\"" + string.Join("\\n", Enumerable.Range(1, 20).Select(i => "local a" + i + " = " + i)) + "\"}";
            var script = new ModelScript { Replies = { new ScriptedReply { Text = "Writing.", ToolSeconds = .3, ToolCalls = { new ScriptedToolCall("scene_execute", code) } } } };
            var model = new ScriptedModelProvider(script);
            var inputs = new List<ToolInputSoFar>();
            var history = NewHistory();
            history.Add(AgentMessage.User("Build."));
            var reply = Await(model.Start(history, new ModelTool[0], null, new ModelStreamHandlers { OnToolInput = i => { lock (inputs) inputs.Add(i); } }).Completion);
            Assert.That(inputs.Count, Is.GreaterThan(3), "In several pieces");
            Assert.That(inputs.Zip(inputs.Skip(1), (a, b) => b.Json.StartsWith(a.Json, System.StringComparison.Ordinal) && b.Json.Length > a.Json.Length).All(x => x), Is.True, "Each piece longer than the last");
            Assert.That(inputs.Last().Json, Is.EqualTo(code), "The last is the whole input");
            Assert.That(inputs.All(i => i.Id == reply.ToolCalls[0].Id && i.Name == "scene_execute"), Is.True, "With the call's id and tool");
        }
    }
}
