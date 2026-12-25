using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using AgentFramework.Model;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using static AgentFramework.Core.Tests.Support;

namespace AgentFramework.Core.Tests
{
    // A session kept in a store and taken up again by a fresh session (the game was closed and opened again): after a finished turn,
    // after a turn the process stopped during, after a compaction; the task list, the skills, the long results and the tokens spent;
    // images, and an image that is gone; a format too new; the file store itself.
    public class ResumeTests
    {
        string _root;

        [SetUp]
        public void MakeFolder() => _root = Path.Combine(TestTemp.Folder("store"), "store");

        readonly List<FileSessionStore> _stores = new List<FileSessionStore>();

        FileSessionStore NewStore()
        {
            var store = new FileSessionStore(_root);
            _stores.Add(store);
            return store;
        }

        [TearDown]
        public void RemoveFolder()
        {
            // The last records of a turn are still being written when the test ends.
            foreach (var store in _stores)
                store.FlushAsync().Wait(10000);
            _stores.Clear();
            if (Directory.Exists(_root))
                Directory.Delete(_root, true);
        }

        /// <summary>A tool that shows the model a picture with its result, as look does.</summary>
        static readonly ITool Picture = Tools.Make("picture",
            (a, c) => Task.FromResult(ToolOutcome.Ok(new JObject { ["id"] = "look_1" }, new[] { ContentPart.MakeImageBytes(TinyPng, "image/png") })), true);

        static AgentDefinition Builder(string prompt = "You build things.", params string[] tools)
        {
            var definition = Agent("builder", prompt, tools.Length > 0 ? tools : new[] { "echo", "picture", "big" });
            definition.Skills.Add(new Skill { Name = "geometry", Description = "Shapes.", Markdown = "Work in metres." });
            definition.ToolOutput = new ToolOutputPolicy { MaxInlineChars = 1000, HeadChars = 10, TailChars = 5 };
            return definition;
        }

        static AgentSession Make(AgentDefinition definition, IModelProvider model, ISessionStore store, string id = "", Recorder records = null,
            params ITool[] extra)
        {
            var options = Options(model, new[] { Tools.Echo, Picture, Tools.Big }.Concat(extra).ToArray());
            options.Store = store;
            options.SessionId = id;
            options.Sink = records == null ? null : (Action<JObject>)records.Sink;
            return AgentSession.Create(definition, options);
        }

        static List<string> KeptTypes(ISessionStore store, string id) =>
            (Wait(store.LoadAsync(id)) ?? new List<JObject>()).Select(r => r.Str("type")).ToList();

        /// <summary>A message as the model is sent it: what it says, its calls and its pictures' bytes.</summary>
        static string Describe(AgentMessage message) => Json.Write(new JObject
        {
            ["role"] = MessageNames.Role(message.Role),
            ["kind"] = MessageNames.Host(message.Kind),
            ["content"] = message.Content,
            ["name"] = message.Name,
            ["tool_call_id"] = message.ToolCallId,
            ["tool_calls"] = message.ToolCallsJson,
            ["observed"] = message.ObservedToolCallId,
            ["parts"] = new JArray(message.ContentParts.Select(p =>
                p.Type == ContentPartType.Text ? p.Text : $"{p.Type}:{p.MimeType}:{Convert.ToBase64String(p.Bytes)}")),
        });

        static List<string> Describe(IEnumerable<AgentMessage> messages) => messages.Select(Describe).ToList();

        [Test]
        public void AfterAFinishedTurnEverythingComesBackAndTheNextTurnGoesOn()
        {
            var store = NewStore();
            var first = Make(Builder(), new TestModel(
                r => Reply.Calls(("c1", "echo", new { text = "ping" }), ("c2", "picture", new { })).WithUsage(100, 10, 50),
                r => Reply.Call("big", new { size = 3000 }, "c3").WithUsage(120, 8, 100),
                r => Reply.Text("Built.", 150, 5, 120)), store, "session-a");
            Wait(first.ReadAsync(s =>
            {
                s.AddTask("Lay the floor", "");
                s.AddTask("Raise the walls", "Stone.");
                s.FindTask("1").Status = AgentTaskStatus.Completed;
                s.NotifyTasksChanged();
                s.NoteSkillInvoked("geometry");
                return 0;
            }));
            Assert.That(Run(first, "Build a hut.").FinalMessage, Is.EqualTo("Built."));
            Wait(store.FlushAsync().ContinueWith(t => 0));
            // The store has the session's own records, not the transcript's.
            var types = KeptTypes(store, "session-a");
            Assert.That(types, Is.SupersetOf(new[] { "session", "turn_start", "message", "tool_result", "saved_output", "usage", "tasks", "skill", "turn_end" }));
            Assert.That(types.Any(t => t.StartsWith("event.")), Is.False);
            Assert.That(File.Exists(Path.Combine(_root, "session-a.jsonl")), Is.True);
            Assert.That(Directory.GetFiles(Path.Combine(_root, "session-a", "images")), Has.Length.EqualTo(1));

            // A fresh session (the game opened again) with newer instructions takes it up.
            var model = new TestModel(r => Reply.Text("Added a door.", 160, 6, 150));
            var records = new Recorder();
            var second = Make(Builder("You build things. Now with doors."), model, store, records: records);
            Assert.That(Wait(second.ResumeAsync("session-a")), Is.Null);
            Assert.That(second.Id, Is.EqualTo("session-a"));
            Assert.That(second.State, Is.EqualTo(SessionState.Idle));
            Assert.That(Describe(second.Conversation.Skip(1)), Is.EqualTo(Describe(first.Conversation.Skip(1))));
            Assert.That(second.Conversation[0].Content, Does.StartWith("You build things. Now with doors.\n"));
            // The picture came back from the store, as the model saw it.
            var picture = second.Conversation.Single(m => m.ObservedToolCallId == "c2").ContentParts[1];
            Assert.That((picture.Type, picture.Bytes), Is.EqualTo((ContentPartType.ImageBytes, TinyPng)));
            Assert.That(second.Tasks.Select(t => (t.Id, t.Subject, t.Description, t.Status)), Is.EqualTo(first.Tasks.Select(t => (t.Id, t.Subject, t.Description, t.Status))));
            Assert.That(second.InvokedSkills, Is.EqualTo(new[] { "geometry" }));
            Assert.That(second.ReadSavedOutput("outputs/c3.txt"), Has.Length.EqualTo(3000));
            Assert.That(second.Usage, Is.EqualTo(first.Usage));
            Assert.That(second.Usage, Is.EqualTo(new AgentUsage { Input = 370, CachedInput = 270, Output = 23, ModelCalls = 3 }));
            // The restored conversation, with the current instructions, went on record as a snapshot.
            Assert.That(records.Types(), Is.EqualTo(new[] { "snapshot" }));

            Assert.That(Run(second, "Add a door.").FinalMessage, Is.EqualTo("Added a door."));
            // The model is sent the whole conversation so far, then the new message.
            var sent = model.Requests[0].Messages;
            Assert.That(Describe(sent.Skip(1).Take(sent.Count - 2)), Is.EqualTo(Describe(first.Conversation.Skip(1))));
            Assert.That(sent.Last().Content, Is.EqualTo("Add a door."));
            // The turns are numbered on, tasks too, and the tokens add up.
            Assert.That((int)records.First("turn_start")["turn"], Is.EqualTo(2));
            Assert.That(Wait(second.ReadAsync(s => s.AddTask("Hang the door", "").Id)), Is.EqualTo("3"));
            Assert.That(second.Usage.ModelCalls, Is.EqualTo(4));
        }

        [Test]
        public void AfterATurnTheProcessStoppedDuringAToolCallTheTurnIsClosedAndTheConversationIsValid()
        {
            var store = NewStore();
            var started = new TaskCompletionSource<bool>();
            var hang = Tools.Make("hang", (a, c) =>
            {
                started.TrySetResult(true);
                return new TaskCompletionSource<ToolOutcome>().Task;
            }, true);
            var first = Make(Builder("You build things.", "echo", "hang"),
                new TestModel(r => Reply.Calls("Working.", ("c1", "echo", new { text = "ping" }), ("c2", "hang", new { }))), store, "session-b", null, hang);
            first.Send("Go.");
            Assert.That(started.Task.Wait(10000), Is.True);
            // The game goes away here: what was handed to the store is all there is.
            Wait(store.FlushAsync().ContinueWith(t => 0));
            Assert.That(KeptTypes(store, "session-b").Last(), Is.EqualTo("tool_result"));

            var model = new TestModel(r => Reply.Text("Picked up again."));
            var records = new Recorder();
            var second = Make(Builder("You build things.", "echo", "hang"), model, store, records: records, extra: hang);
            Assert.That(Wait(second.ResumeAsync("session-b")), Is.Null);
            Assert.That(Shape(second.Conversation), Is.EqualTo(new[] { "system", "user", "assistant", "tool", "tool" }));
            // The result that came back before the stop is kept; the call that never finished says so.
            var kept = second.Conversation[3];
            Assert.That((kept.ToolCallId, kept.Name, kept.Content), Is.EqualTo(("c1", "echo", "{\"echo\":\"ping\"}")));
            var closed = second.Conversation[4];
            Assert.That((closed.ToolCallId, closed.Name), Is.EqualTo(("c2", "hang")));
            Assert.That(Json.ParseObject(closed.Content).Str("error"), Is.EqualTo(AgentSession.ProcessStoppedText));
            Assert.That(AgentSession.ProcessStoppedText,
                Is.EqualTo("The process stopped before this call finished; there is no result. Call it again if you still need it."));
            // The turn goes on record as interrupted, after the snapshot of the closed conversation.
            Assert.That(records.Types(), Is.EqualTo(new[] { "snapshot", "turn_end" }));
            Assert.That(records.Records.Last().Str("outcome"), Is.EqualTo("interrupted"));

            Assert.That(Run(second, "Go on.").FinalMessage, Is.EqualTo("Picked up again."));
            // Every call in what the model is sent has its result, right after the reply that asked for it.
            var sent = model.Requests[0].Messages;
            Assert.That(sent.Select(m => m.Role), Is.EqualTo(new[]
            {
                MessageRole.System, MessageRole.User, MessageRole.Assistant, MessageRole.Tool, MessageRole.Tool, MessageRole.User,
            }));
            Assert.That(sent.Skip(3).Take(2).Select(m => m.ToolCallId), Is.EqualTo(new[] { "c1", "c2" }));

            // Taken up once more, the stored turn is no longer open: nothing is closed twice.
            Wait(store.FlushAsync().ContinueWith(t => 0));
            var third = Make(Builder("You build things.", "echo", "hang"), new TestModel(), store, extra: hang);
            Assert.That(Wait(third.ResumeAsync("session-b")), Is.Null);
            Assert.That(Shape(third.Conversation), Is.EqualTo(new[] { "system", "user", "assistant", "tool", "tool", "user", "assistant" }));
        }

        // A turn that ended (cancelled) between a reply and its results: the call is answered when the session is taken up, so the next
        // request is a valid exchange (a scene agent's model refused every later request: "tool_use ids were found without tool_result").
        [Test]
        public void ACallAnEndedTurnLeftWithoutAResultIsAnsweredWhenTakenUp()
        {
            var store = new MemorySessionStore();
            var started = new TaskCompletionSource<bool>();
            var hang = Tools.Make("hang", (a, c) =>
            {
                started.TrySetResult(true);
                return new TaskCompletionSource<ToolOutcome>().Task;
            }, true);
            var first = Make(Builder("You build things.", "hang"), new TestModel(r => Reply.Calls("Working.", ("c1", "hang", new { }))), store, "session-c", null, hang);
            first.Send("Go.");
            Assert.That(started.Task.Wait(10000), Is.True);
            store.Append("session-c", new JObject { ["type"] = "turn_end", ["outcome"] = "cancelled" });

            var model = new TestModel(r => Reply.Text("Picked up again."));
            var second = Make(Builder("You build things.", "hang"), model, store, extra: hang);
            Assert.That(Wait(second.ResumeAsync("session-c")), Is.Null);
            Assert.That(Shape(second.Conversation), Is.EqualTo(new[] { "system", "user", "assistant", "tool" }));
            Assert.That(Run(second, "Go on.").FinalMessage, Is.EqualTo("Picked up again."));
            Assert.That(model.Requests[0].Messages.Select(m => m.Role), Is.EqualTo(new[]
            {
                MessageRole.System, MessageRole.User, MessageRole.Assistant, MessageRole.Tool, MessageRole.User,
            }));
        }

        [Test]
        public void AfterATurnTheProcessStoppedBeforeTheReplyWasKeptTheUserMessageStays()
        {
            var store = new MemorySessionStore();
            var waiting = new TaskCompletionSource<bool>();
            var never = new TestModel().ThenAsync(async (r, cancel) =>
            {
                waiting.TrySetResult(true);
                await Task.Delay(System.Threading.Timeout.Infinite, cancel);
                return Reply.Text("never");
            });
            var first = Make(Builder(), never, store, "session-c");
            first.Send("Go.");
            Assert.That(waiting.Task.Wait(10000), Is.True);
            var second = Make(Builder(), new TestModel(r => Reply.Text("Here.")), store);
            Assert.That(Wait(second.ResumeAsync("session-c")), Is.Null);
            Assert.That(Shape(second.Conversation), Is.EqualTo(new[] { "system", "user" }));
            Assert.That(Run(second, "Go on.").Outcome, Is.EqualTo(TurnOutcome.Success));
        }

        [Test]
        public void AfterACompactionTheSummaryAndTheAnchorComeBack()
        {
            var store = new MemorySessionStore();
            var compacting = Builder("You build things.", "big");
            compacting.ToolOutput = new ToolOutputPolicy();
            compacting.Context = new ContextPolicy { Compaction = true, ContextTokenLimit = 600 };
            var first = Make(compacting, new TestModel(r => Reply.Call("big", new { size = 4000 }), r => Reply.Text("The user wants a wall; nothing is built yet."),
                r => Reply.Text("Done.")), store, "session-d");
            Assert.That(Run(first, "Build a wall.").Outcome, Is.EqualTo(TurnOutcome.Success));
            Assert.That(Shape(first.Conversation), Is.EqualTo(new[] { "system", "user", "user:host.context.checkpoint", "assistant" }));
            Assert.That(KeptTypes(store, "session-d"), Is.SupersetOf(new[] { "archive", "snapshot" }));

            var model = new TestModel(r => Reply.Text("Still a wall."));
            var second = Make(compacting, model, store);
            Assert.That(Wait(second.ResumeAsync("session-d")), Is.Null);
            Assert.That(Describe(second.Conversation), Is.EqualTo(Describe(first.Conversation)));
            Assert.That((second.Anchor, first.Anchor), Is.EqualTo((2, 2)));
            Assert.That(Run(second, "And now?").FinalMessage, Is.EqualTo("Still a wall."));
            Assert.That(model.Requests[0].Messages.Select(m => m.Role),
                Is.EqualTo(new[] { MessageRole.System, MessageRole.User, MessageRole.User, MessageRole.Assistant, MessageRole.User }));
        }

        [Test]
        public void AnImageNoLongerInTheStoreBecomesALineOfText()
        {
            var store = NewStore();
            var first = Make(Builder(), new TestModel(r => Reply.Call("picture", new { }), r => Reply.Text("Seen.")), store, "session-e");
            Run(first, "Look.");
            Wait(store.FlushAsync().ContinueWith(t => 0));
            Directory.Delete(Path.Combine(_root, "session-e", "images"), true);

            var second = Make(Builder(), new TestModel(r => Reply.Text("Fine.")), store);
            Assert.That(Wait(second.ResumeAsync("session-e")), Is.Null);
            var shown = second.Conversation.Single(m => !string.IsNullOrEmpty(m.ObservedToolCallId));
            Assert.That(shown.ContentParts.All(p => p.Type == ContentPartType.Text), Is.True);
            Assert.That(shown.ContentParts[1].Text, Does.Match(@"^\[Image no longer available: image_id=img-[0-9a-f]{12}\]$"));
            Assert.That(Run(second, "Again.").Outcome, Is.EqualTo(TurnOutcome.Success));
        }

        [Test]
        public void AFormatNewerThanThisOneIsRefusedAndTheSessionGoesOnFresh()
        {
            var store = new MemorySessionStore();
            store.Append("session-f", new JObject
            {
                ["type"] = "session", ["session_id"] = "session-f", ["timestamp"] = "t", ["version"] = AgentSession.SessionFormatVersion + 1, ["agent"] = "builder",
            });
            store.Append("session-f", new JObject
            {
                ["type"] = "message", ["session_id"] = "session-f", ["timestamp"] = "t", ["message"] = new JObject { ["role"] = "user", ["content"] = "From the future." },
            });
            var session = Make(Builder(), new TestModel(r => Reply.Text("Fresh.")), store, "session-g");
            Assert.That(Wait(session.ResumeAsync("session-f")), Is.EqualTo(
                $"Session session-f was written by a newer version of the framework (record format {AgentSession.SessionFormatVersion + 1}; this one reads up to {AgentSession.SessionFormatVersion})."));
            Assert.That(session.Id, Is.EqualTo("session-g"));
            Assert.That(Shape(session.Conversation), Is.EqualTo(new[] { "system" }));
            Assert.That(Wait(session.ResumeAsync("session-none")), Is.EqualTo("No stored session session-none."));
            Assert.That(Run(session, "Hello.").FinalMessage, Is.EqualTo("Fresh."));
            // A session that has run a turn takes up no other.
            Assert.That(Wait(session.ResumeAsync("session-f")), Is.EqualTo("Only a session that has not run a turn or written anything can take up a stored one."));
            Assert.That(Wait(Make(Builder(), new TestModel(), null).ResumeAsync("session-f")), Is.EqualTo("The session has no store."));
        }

        [Test]
        public void ANewSessionUnderAnIdThatAlreadyHasOneIsWhatALaterResumeReads()
        {
            var store = new MemorySessionStore();
            Run(Make(Builder(), new TestModel(r => Reply.Text("Old.")), store, "session-h"), "Old request.");
            var fresh = Make(Builder(), new TestModel(r => Reply.Text("New.")), store, "session-h");
            Run(fresh, "New request.");
            var later = Make(Builder(), new TestModel(), store);
            Assert.That(Wait(later.ResumeAsync("session-h")), Is.Null);
            Assert.That(Describe(later.Conversation), Is.EqualTo(Describe(fresh.Conversation)));
        }

        [Test]
        public void TheFileStoreAppendsInOrderReadsBackAcrossInstancesAndSkipsALineCutShort()
        {
            JObject Record(int index) => new JObject { ["type"] = "message", ["session_id"] = "s", ["timestamp"] = "t", ["index"] = index };
            var first = NewStore();
            for (int i = 0; i < 10; ++i)
                first.Append("s", Record(i));
            Wait(first.FlushAsync().ContinueWith(t => 0));
            // Another store on the same folder (the game opened again) appends to the same file.
            var second = NewStore();
            second.Append("s", Record(10));
            Assert.That(Wait(second.LoadAsync("s")).Select(r => (int)r["index"]), Is.EqualTo(Enumerable.Range(0, 11)));
            // A line cut short is skipped; the records before it count.
            File.AppendAllText(second.RecordsPath("s"), "{\"type\":\"message\",\"session_id\":\"s\",\"index\":11}\n{\"type\":\"mess");
            Assert.That(Wait(second.LoadAsync("s")).Select(r => (int)r["index"]).Last(), Is.EqualTo(11));
            Assert.That(Wait(second.LoadAsync("nobody")), Is.Null);
            second.PutImage("s", "img-1", TinyPng, "image/png");
            Assert.That(Wait(second.GetImageAsync("s", "img-1", "image/png")), Is.EqualTo(TinyPng));
            Assert.That(Wait(second.GetImageAsync("s", "img-2", "image/png")), Is.Null);
            Assert.That(FileSessionStore.FileName("a/b:c"), Is.EqualTo("a_b_c"));
        }

        [Test]
        public void AMessageGoesThroughTheStoredFormWhole()
        {
            var message = new AgentMessage
            {
                Role = MessageRole.Assistant,
                Kind = HostMessage.ContextSummary,
                Content = "Text.",
                Name = "n",
                ToolCallsJson = "[{\"id\":\"c\",\"type\":\"function\",\"function\":{\"name\":\"echo\",\"arguments\":\"{}\"}}]",
                AnthropicContentJson = "[{\"type\":\"text\",\"text\":\"Text.\"}]",
                ResponsesOutputJson = "[{\"type\":\"message\"}]",
                ServedBy = "https://api.example/v1",
                ObservedToolCallId = "o",
            };
            message.ContentParts.Add(ContentPart.MakeText("part"));
            message.ContentParts.Add(ContentPart.MakeImageUrl("https://example/x.png", "low"));
            var inline = ContentPart.MakeImageBytes(TinyPng, "image/png");
            inline.IsObservation = true;
            message.ContentParts.Add(inline);
            var stored = MessageJson.ToJson(message, p => null);
            Assert.That(stored.Str("kind"), Is.EqualTo("host.context.summary"));
            Assert.That(stored.Arr("parts")[2].Value<string>("type"), Is.EqualTo("image_bytes"));
            var back = MessageJson.FromJson(Json.ParseObject(Json.Write(stored)));
            Assert.That(Describe(back), Is.EqualTo(Describe(message)));
            Assert.That((back.AnthropicContentJson, back.ResponsesOutputJson, back.ServedBy, back.ContentParts[1].Detail, back.ContentParts[2].IsObservation),
                Is.EqualTo((message.AnthropicContentJson, message.ResponsesOutputJson, message.ServedBy, "low", true)));
            // Kept by id: the part names the image the store has.
            var byId = MessageJson.ToJson(message, p => "img-1");
            var artifact = byId.Arr("parts")[2]["artifact"];
            Assert.That((artifact.Value<string>("id"), artifact.Value<string>("mime"), artifact.Value<int>("bytes")), Is.EqualTo(("img-1", "image/png", TinyPng.Length)));
            Assert.That(MessageJson.FromJson(byId).ContentParts[2].Type, Is.EqualTo(ContentPartType.ArtifactId));
            Assert.That(MessageJson.FromJson(new JObject { ["role"] = "nobody" }), Is.Null);
        }
    }
}
