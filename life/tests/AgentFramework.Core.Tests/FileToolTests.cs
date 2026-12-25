using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AgentFramework.Model;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using static AgentFramework.Core.Tests.Support;

namespace AgentFramework.Core.Tests
{
    public class FileToolTests
    {
        static readonly string[] FileTools = { "Read", "Write", "Edit", "Glob", "Grep" };

        static Func<SentRequest, ModelResponse> One(string name, object args) => r => Reply.Call(name, args);

        static AgentSession FileSession(IProjectFiles files, TestModel model, AgentDefinition definition = null)
        {
            var options = Options(model);
            options.Files = files;
            return AgentSession.Create(definition ?? Agent("files", "You edit files.", FileTools), options);
        }

        [Test]
        public void ReadsWritesEditsListsAndSearchesAndRefusesToChangeAFileItHasNotRead()
        {
            var files = new MemoryProjectFiles(new Dictionary<string, string>
            {
                ["modules/wall.lua"] = "local h = 3\nprint(h)\n", ["modules/roof.lua"] = "print(\"roof\")\n", ["notes.md"] = "Walls first.\n",
            });
            var model = new TestModel(
                One("Edit", new { file_path = "modules/wall.lua", old_string = "h = 3", new_string = "h = 4" }),
                One("Write", new { file_path = "notes.md", content = "Overwritten." }),
                One("Read", new { file_path = "modules/wall.lua" }),
                One("Edit", new { file_path = "modules/wall.lua", old_string = "h = 3", new_string = "h = 4" }),
                One("Edit", new { file_path = "modules/wall.lua", old_string = "h", new_string = "height" }),
                One("Edit", new { file_path = "modules/wall.lua", old_string = "h", new_string = "height", replace_all = true }),
                One("Write", new { file_path = "modules/door.lua", content = "print(\"door\")\n" }),
                One("Write", new { file_path = "modules/wall.lua", content = "print(\"wall\")\n" }),
                One("Glob", new { pattern = "modules/*.lua" }),
                One("Grep", new { pattern = "PRINT\\(\"(door|roof)\"\\)", glob = "*.lua", case_insensitive = true }),
                One("Read", new { file_path = "missing.lua" }),
                One("Read", new { file_path = "notes.md", offset = 1, limit = 1 }),
                One("Read", new { file_path = "../outside.txt" }),
                r => Reply.Text("Done."));
            var session = FileSession(files, model);
            Assert.That(Run(session, "Go").Outcome, Is.EqualTo(TurnOutcome.Success));
            var results = ToolResults(session).Select(r => r.Json).ToList();
            void Expect(int i, string json) => Assert.That(Same(results[i], J(json)), Is.True, $"result {i}: {results[i]}");
            Expect(0, "{\"error\":\"You have not read modules/wall.lua; read it before changing it.\"}");
            Expect(1, "{\"error\":\"You have not read notes.md; read it before changing it.\"}");
            Expect(2, "{\"file_path\":\"modules/wall.lua\",\"content\":\"     1\\tlocal h = 3\\n     2\\tprint(h)\\n     3\\t\\n\",\"total_lines\":3}");
            Expect(3, "{\"file_path\":\"modules/wall.lua\",\"replacements\":1}");
            Expect(4, "{\"error\":\"The text to replace occurs 2 times in modules/wall.lua; give more surrounding text so it occurs once, or set replace_all.\"}");
            Expect(5, "{\"file_path\":\"modules/wall.lua\",\"replacements\":2}");
            Expect(6, "{\"file_path\":\"modules/door.lua\",\"created\":true}");
            Expect(7, "{\"file_path\":\"modules/wall.lua\",\"created\":false}");
            Expect(8, "{\"files\":[\"modules/door.lua\",\"modules/roof.lua\",\"modules/wall.lua\"]}");
            Expect(9, "{\"matches\":[\"modules/door.lua:1: print(\\\"door\\\")\",\"modules/roof.lua:1: print(\\\"roof\\\")\"],\"truncated\":false}");
            Expect(10, "{\"error\":\"missing.lua does not exist.\"}");
            Expect(11, "{\"file_path\":\"notes.md\",\"content\":\"     1\\tWalls first.\\n\",\"total_lines\":2,\"next_offset\":2}");
            Expect(12, "{\"error\":\"../outside.txt does not exist.\"}");
            Assert.That(files.ReadText("modules/wall.lua"), Is.EqualTo("print(\"wall\")\n"));
            Assert.That(files.ReadText("notes.md"), Is.EqualTo("Walls first.\n"));
            Assert.That(session.FileTracker.RecentlyUsed, Is.EqualTo(new[] { "modules/door.lua", "modules/wall.lua", "notes.md" }));
            Assert.That(session.FileTracker.Edited, Is.EqualTo(new[] { "modules/door.lua", "modules/wall.lua" }));
        }

        [Test]
        public void RefusesToWriteOrEditAFileThatChangedSinceTheAgentReadIt()
        {
            var files = new MemoryProjectFiles(new Dictionary<string, string> { ["a.lua"] = "one" });
            var change = Tools.Make("someoneElse", (a, c) =>
            {
                c.Files.WriteText("a.lua", "two", out _);
                return System.Threading.Tasks.Task.FromResult(ToolOutcome.Ok("{}"));
            });
            var model = new TestModel(One("Read", new { file_path = "a.lua" }), One("someoneElse", new { }),
                One("Edit", new { file_path = "a.lua", old_string = "two", new_string = "three" }),
                One("Write", new { file_path = "a.lua", content = "three" }),
                One("Read", new { file_path = "a.lua" }),
                One("Write", new { file_path = "a.lua", content = "three" }),
                r => Reply.Text("Done."));
            var options = Options(model, change);
            options.Files = files;
            var session = AgentSession.Create(Agent("files", "You edit files.", "Read", "Write", "Edit", "someoneElse"), options);
            Run(session, "Go");
            var results = ToolResults(session).Select(r => r.Json).ToList();
            Assert.That(results[2].Str("error"), Is.EqualTo("a.lua changed since you read it; read it again before changing it."));
            Assert.That(results[3].Str("error"), Is.EqualTo("a.lua changed since you read it; read it again before changing it."));
            Assert.That(results[5].Str("error"), Is.Null);
            Assert.That(files.ReadText("a.lua"), Is.EqualTo("three"));

            // Without the rule, a new file and an unread one may be written; a changed one still may not.
            var tracker = new FileTracker();
            Assert.That(BuiltInTools.CheckSeen(tracker, false, "a.lua", BuiltInTools.VersionOf("one")), Is.Null);
            tracker.NoteRead("a.lua", BuiltInTools.VersionOf("one"));
            Assert.That(BuiltInTools.CheckSeen(tracker, true, "a.lua", BuiltInTools.VersionOf("one")), Is.Null);
            Assert.That(BuiltInTools.CheckSeen(tracker, false, "a.lua", BuiltInTools.VersionOf("two")),
                Is.EqualTo("a.lua changed since you read it; read it again before changing it."));
        }

        [Test]
        public void ReplacesTextOnlyWhereItCannotLandInTheWrongPlace()
        {
            string Replace(string content, string old, string next, bool all, out int count, out string error) =>
                BuiltInTools.ReplaceText("a", content, old, next, all, out count, out error);
            Assert.That(Replace("x y x", "y", "z", false, out int n, out _), Is.EqualTo("x z x"));
            Assert.That(n, Is.EqualTo(1));
            Assert.That(Replace("x y x", "x", "z", true, out n, out _), Is.EqualTo("z y z"));
            Assert.That(n, Is.EqualTo(2));
            Assert.That(Replace("x y x", "q", "z", false, out _, out string error), Is.Null);
            Assert.That(error, Is.EqualTo("a does not contain the text to replace; read its current text."));
            Replace("x y x", "", "z", false, out _, out error);
            Assert.That(error, Is.EqualTo("The text to replace is empty."));
            Replace("x y x", "y", "y", false, out _, out error);
            Assert.That(error, Is.EqualTo("The new text is the same as the old; there is nothing to change."));
            Replace("aaa", "aa", "b", false, out _, out error);
            Assert.That(error, Is.Null, "matches do not overlap: aa occurs once in aaa");
        }

        [Test]
        public void MatchesPathsByWildcard()
        {
            Assert.That(BuiltInTools.MatchesWildcard("modules/wall.lua", "modules/*.lua"), Is.True);
            Assert.That(BuiltInTools.MatchesWildcard("modules/deep/wall.lua", "*.lua"), Is.True);
            Assert.That(BuiltInTools.MatchesWildcard("modules/wall.lua", "wall.lua"), Is.False);
            Assert.That(BuiltInTools.MatchesWildcard("a.b", "a?b"), Is.True);
            Assert.That(BuiltInTools.MatchesWildcard("axb", "a.b"), Is.False);
        }

        [Test]
        public void KeepsTheSchemasThePromptsWereWrittenFor()
        {
            Assert.That(Same(J(BuiltInTools.Get("Read").Spec.InputSchemaJson), J(
                "{\"type\":\"object\",\"properties\":{\"file_path\":{\"type\":\"string\",\"description\":\"The file to read.\"}," +
                "\"offset\":{\"type\":\"integer\",\"description\":\"The line to start from (1-based).\"}," +
                "\"limit\":{\"type\":\"integer\",\"description\":\"How many lines to read (default 2000).\"}},\"required\":[\"file_path\"]}")), Is.True);
            Assert.That(BuiltInTools.Get("Edit").Spec.Description, Is.EqualTo(
                "Replaces exact text in a file of the workspace. old_string must match exactly one place unless replace_all is set. The file must be read first."));
            Assert.That(DefinitionCompiler.BuiltInToolNames, Is.EqualTo(new[] { "Read", "Write", "Edit", "Glob", "Grep", "TaskCreate", "TaskUpdate", "TaskList", "TaskGet" }));
            Assert.That((BuiltInTools.Get("Read").Spec.ReadOnly, BuiltInTools.Get("Read").Spec.RunsTogether), Is.EqualTo((true, true)));
            Assert.That((BuiltInTools.Get("Write").Spec.ReadOnly, BuiltInTools.Get("Write").Spec.RunsTogether), Is.EqualTo((false, false)));
            Assert.That((BuiltInTools.Get("TaskCreate").Spec.ReadOnly, BuiltInTools.Get("TaskCreate").Spec.RunsTogether), Is.EqualTo((true, false)));
        }

        [Test]
        public void OpensTheConversationWithTheInstructionFilesOfTheProjectFolder()
        {
            var files = new MemoryProjectFiles(new Dictionary<string, string> { ["CLAUDE.md"] = "Use metres.\n" });
            var definition = Agent("files", "You edit files.", FileTools);
            definition.WorkspaceInstructions = new List<string> { "CLAUDE.md", "absent.md" };
            var session = FileSession(files, new TestModel(r => Reply.Text("Understood.")), definition);
            Run(session, "Go");
            Assert.That(Shape(session.Conversation), Is.EqualTo(new[] { "system", "user:host.instructions", "user", "assistant" }));
            Assert.That(session.Conversation[1].Content, Is.EqualTo("Contents of CLAUDE.md (instructions of the workspace):\n\nUse metres."));
        }

        [Test]
        public void TheDiskFolderKeepsEveryPathInsideIt()
        {
            string root = TestTemp.Folder("files");
            try
            {
                var files = new DiskProjectFiles(root);
                Assert.That(files.WriteText("modules/wall.lua", "print(1)\n", out string error), Is.True, error);
                Assert.That(File.ReadAllText(Path.Combine(root, "modules", "wall.lua")), Is.EqualTo("print(1)\n"));
                Assert.That(files.ReadText("modules\\wall.lua"), Is.EqualTo("print(1)\n"));
                Assert.That(files.ReadText("./modules/../modules/wall.lua"), Is.EqualTo("print(1)\n"));
                Assert.That(files.ListFiles(), Is.EqualTo(new[] { "modules/wall.lua" }));
                foreach (string outside in new[] { "../escape.txt", "modules/../../escape.txt", "/etc/passwd", "C:/Windows/win.ini", "", "  " })
                {
                    Assert.That(files.WriteText(outside, "x", out _), Is.False, outside);
                    Assert.That(files.ReadText(outside), Is.Null, outside);
                }
                Assert.That(File.Exists(Path.Combine(Path.GetDirectoryName(root), "escape.txt")), Is.False);
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, true);
            }
        }
    }

    public class TaskToolTests
    {
        static AgentDefinition TaskAgent(int remindAfter)
        {
            var definition = Agent("tasks", "You keep a task list.", "TaskCreate", "TaskUpdate", "TaskList", "TaskGet", "echo");
            definition.Graph = Templates.Configure(Templates.ClaudeCodeLoop(), "RunTools",
                new JObject { ["afterToolChecks"] = new JArray(new JObject { ["kind"] = "TaskListReminder", ["remindAfter"] = remindAfter }) });
            return definition;
        }

        static Func<SentRequest, ModelResponse> Step(string text) => r => Reply.Call("echo", new { text });
        static Func<SentRequest, ModelResponse> One(string name, object args) => r => Reply.Call(name, args);

        [Test]
        public void KeepsTheListAndRemindsOfItAfterRepliesThatLeftItAlone()
        {
            var model = new TestModel(
                One("TaskCreate", new { subject = "Build the wall", description = "Four metres." }),
                One("TaskCreate", new { subject = "Paint it" }),
                Step("a"),
                r => Reply.Calls(("", "echo", new { text = "b" }), ("", "echo", new { text = "c" })),
                One("TaskUpdate", new { task_id = "1", status = "completed" }),
                One("TaskGet", new { task_id = "2" }),
                One("TaskUpdate", new { task_id = "2", status = "in_progress", subject = "Paint it blue" }),
                One("TaskUpdate", new { task_id = "9", status = "completed" }),
                One("TaskList", new { }),
                r => Reply.Text("Done."));
            var records = new Recorder();
            var options = Options(model, Tools.Echo);
            options.Sink = records.Sink;
            var session = AgentSession.Create(TaskAgent(2), options);
            var changes = 0;
            session.Event += e => changes += e.Kind == SessionEventKind.TasksChanged ? 1 : 0;
            Run(session, "Go");
            var results = ToolResults(session).Select(r => r.Json).ToList();
            void Expect(int i, string json) => Assert.That(Same(results[i], J(json)), Is.True, $"result {i}: {results[i]}");
            Expect(0, "{\"id\":\"1\",\"subject\":\"Build the wall\",\"description\":\"Four metres.\",\"status\":\"pending\"}");
            Expect(1, "{\"id\":\"2\",\"subject\":\"Paint it\",\"description\":\"\",\"status\":\"pending\"}");
            Expect(5, "{\"id\":\"1\",\"subject\":\"Build the wall\",\"description\":\"Four metres.\",\"status\":\"completed\"}");
            Expect(6, "{\"id\":\"2\",\"subject\":\"Paint it\",\"description\":\"\",\"status\":\"pending\"}");
            Expect(7, "{\"id\":\"2\",\"subject\":\"Paint it blue\",\"description\":\"\",\"status\":\"in_progress\"}");
            Expect(8, "{\"error\":\"There is no task 9.\"}");
            Assert.That(results[9].Arr("tasks").Count, Is.EqualTo(2));
            // One reminder: after the second reply that left the list alone, once for that reply though it made two calls.
            var reminders = session.Conversation.Where(m => m.Kind == HostMessage.CheckContext).Select(m => m.Content).ToList();
            Assert.That(reminders, Is.EqualTo(new[]
            {
                "Your task list has not changed for a while. Mark each task completed as soon as it is done and the one " +
                "you are on in_progress, and change the list when the plan changes. Still open:\n- [pending] #1 Build the wall\n- [pending] #2 Paint it",
            }));
            Assert.That(Shape(session.Conversation).Skip(8).Take(5), Is.EqualTo(new[] { "assistant", "tool", "tool", "user:host.hook_context", "assistant" }));
            Assert.That((int)records.All("tasks").Last()["next_id"], Is.EqualTo(3));
            Assert.That(changes, Is.EqualTo(4));
        }

        [Test]
        public void RemindsAnAgentWithAnEmptyListToMakeOneAndLeavesAFinishedListAlone()
        {
            var empty = Session(TaskAgent(2), new TestModel(Step("a"), Step("b"), Step("c"), r => Reply.Text("Done.")), Tools.Echo);
            Run(empty, "Go");
            // Reminded after the second reply; the third counts from that reminder, so it is not reminded again.
            Assert.That(empty.Conversation.Where(m => m.Kind == HostMessage.CheckContext).Select(m => m.Content),
                Is.EqualTo(new[] { TaskListReminder.DefaultEmptyReminder }));

            var finished = Session(TaskAgent(1), new TestModel(Step("a"), r => Reply.Text("Done.")), Tools.Echo);
            Wait(finished.ReadAsync(s =>
            {
                s.AddTask("Everything", "");
                s.FindTask("1").Status = AgentTaskStatus.Completed;
                return 0;
            }));
            Run(finished, "Go");
            Assert.That(finished.Conversation.Any(m => m.Kind == HostMessage.CheckContext), Is.False);

            // remindWhenEmpty false: an empty list is left alone.
            var definition = TaskAgent(1);
            definition.Graph = Templates.Configure(Templates.ClaudeCodeLoop(), "RunTools", new JObject
            {
                ["afterToolChecks"] = new JArray(new JObject { ["kind"] = "TaskListReminder", ["remindAfter"] = 1, ["remindWhenEmpty"] = false }),
            });
            var quiet = Session(definition, new TestModel(Step("a"), Step("b"), r => Reply.Text("Done.")), Tools.Echo);
            Run(quiet, "Go");
            Assert.That(quiet.Conversation.Any(m => m.Kind == HostMessage.CheckContext), Is.False);
        }
    }
}
