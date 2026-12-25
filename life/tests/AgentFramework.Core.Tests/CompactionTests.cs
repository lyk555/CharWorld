using System;
using System.Collections.Generic;
using System.Linq;
using AgentFramework.Model;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using static AgentFramework.Core.Tests.Support;

namespace AgentFramework.Core.Tests
{
    public class CompactionTests
    {
        static Func<SentRequest, ModelResponse> Grow(int size) => r => Reply.Call("big", new { size });

        static AgentDefinition Compactor(long limit, params string[] tools)
        {
            var definition = Agent("compactor", "You work for a long time.", new[] { "big" }.Concat(tools).ToArray());
            definition.Context = new ContextPolicy { Compaction = true, ContextTokenLimit = limit };
            return definition;
        }

        static AgentSession Make(AgentDefinition definition, TestModel model, Recorder records = null, IProjectFiles files = null, string id = "")
        {
            var options = Options(model, Tools.Big);
            options.Sink = records == null ? null : (Action<JObject>)records.Sink;
            options.Files = files;
            options.SessionId = id;
            return AgentSession.Create(definition, options);
        }

        [Test]
        public void ClearsOlderToolResultsKeepingTheLatestThreeWhenThatAloneFreesEnoughRoom()
        {
            // Two large results, then small ones: when the window fills, clearing the two old ones brings it under half.
            var model = new TestModel(Grow(2400), Grow(2400), Grow(40), Grow(40), Grow(1600), r => Reply.Text("Done."));
            var records = new Recorder();
            var session = Make(Compactor(1500), model, records);
            var compacted = new List<string>();
            session.Event += e =>
            {
                if (e.Kind == SessionEventKind.Compacted)
                    compacted.Add(e.Text);
            };
            Assert.That(Run(session, "Go").Outcome, Is.EqualTo(TurnOutcome.Success));
            // No summary was asked for: one request per scripted reply.
            Assert.That(model.Requests, Has.Count.EqualTo(6));
            var results = session.Conversation.Where(m => m.Role == MessageRole.Tool).Select(m => m.Content).ToList();
            Assert.That(results.Take(2), Is.EqualTo(new[] { ContextWindow.ClearedToolResultText, ContextWindow.ClearedToolResultText }));
            Assert.That(results.Skip(2).Select(c => c.Length), Is.EqualTo(new[] { 40, 40, 1600 }));
            Assert.That((int)records.First("event.tool_results_cleared")["cleared_tool_results"], Is.EqualTo(2));
            // The cleared results stay on record, and the rewritten history goes out as a snapshot.
            Assert.That(records.First("archive").Arr("messages").Select(m => m.Value<string>("content").Length), Is.EqualTo(new[] { 2400, 2400 }));
            Assert.That(records.Types(), Does.Contain("snapshot"));
            Assert.That(model.Requests[5].Messages.Any(m => m.Content.Contains("Old tool result cleared to free context")), Is.True);
            Assert.That(compacted, Is.EqualTo(new[] { "" }));
        }

        [Test]
        public void AsksTheSameModelForASummaryAndReplacesTheHistoryThenGivesBackFilesTasksAndSkills()
        {
            var files = new MemoryProjectFiles(new Dictionary<string, string>
            {
                ["layout.lua"] = "return { width = 12 }\n", ["unread.lua"] = "never opened\n",
            });
            var model = new TestModel(
                r => Reply.Call("Read", new { file_path = "layout.lua" }),
                Grow(4000),
                r => Reply.Text("  The user wants a wall. The layout is read; the wall is not built yet.  ", 900, 30),
                r => Reply.Call("Edit", new { file_path = "layout.lua", old_string = "12", new_string = "14" }),
                r => Reply.Text("Done."));
            var records = new Recorder();
            var definition = Compactor(600, "Read", "Edit");
            definition.Skills.Add(new Skill { Name = "geometry", Description = "Shapes.", Markdown = "Work in metres." });
            var session = Make(definition, model, records, files, "session-7");
            Wait(session.ReadAsync(s =>
            {
                s.AddTask("Build the wall", "");
                s.NoteSkillInvoked("geometry");
                return 0;
            }));
            var compacted = new List<string>();
            session.Event += e =>
            {
                if (e.Kind == SessionEventKind.Compacted)
                    compacted.Add(e.Text);
            };
            Assert.That(Run(session, "Build a wall from the layout.").Outcome, Is.EqualTo(TurnOutcome.Success));

            // The summary request: the same history and tools, then the instruction, for that request only, with tools not callable.
            var summaryRequest = model.Requests[2];
            Assert.That(summaryRequest.Last.Kind, Is.EqualTo(HostMessage.SummaryRequest));
            Assert.That(summaryRequest.Last.Content, Is.EqualTo(ContextWindow.DefaultSummaryInstruction));
            Assert.That(summaryRequest.Last.RequestScoped, Is.True);
            Assert.That(summaryRequest.Options.DisallowToolCalls, Is.True);
            Assert.That(summaryRequest.Tools.Select(t => t.Name), Is.EqualTo(model.Requests[1].Tools.Select(t => t.Name)));
            Assert.That(session.Conversation.Any(m => m.Content == ContextWindow.DefaultSummaryInstruction), Is.False);
            Assert.That(compacted, Is.EqualTo(new[] { "The user wants a wall. The layout is read; the wall is not built yet." }));

            // The task message stays word for word; everything after it became one checkpoint.
            Assert.That(Shape(session.Conversation), Is.EqualTo(new[] { "system", "user", "user:host.context.checkpoint", "assistant", "tool", "assistant" }));
            Assert.That(session.Conversation[1].Content, Is.EqualTo("Build a wall from the layout."));
            string checkpoint = session.Conversation[2].Content;
            Assert.That(checkpoint, Does.StartWith("HOST CONTEXT CHECKPOINT: This conversation was compacted."));
            Assert.That(checkpoint, Does.Contain("SESSION session-7: the conversation so far is summarized below."));
            Assert.That(checkpoint, Does.Contain("YOUR HANDOFF SUMMARY"));
            Assert.That(checkpoint, Does.Contain("The user wants a wall. The layout is read; the wall is not built yet."));
            Assert.That(checkpoint, Does.Contain("You read layout.lua recently; it now reads:\nreturn { width = 12 }\n"));
            Assert.That(checkpoint, Does.Not.Contain("never opened"));
            Assert.That(checkpoint, Does.Contain("Your task list: [{\"id\":\"1\",\"subject\":\"Build the wall\",\"description\":\"\",\"status\":\"pending\"}]"));
            Assert.That(checkpoint, Does.Contain("The skill geometry, which you loaded earlier:\nWork in metres."));
            // A file given back counts as read: the edit after the compaction goes through.
            Assert.That(session.Conversation[4].Content, Is.EqualTo("{\"file_path\":\"layout.lua\",\"replacements\":1}"));
            // What was replaced is archived with the summary; the summary's tokens are counted.
            var archived = records.All("archive").Last().Arr("messages").Cast<JObject>()
                .Select(m => m.Str("kind") ?? m.Str("role")).ToList();
            Assert.That(archived, Is.EqualTo(new[] { "assistant", "tool", "assistant", "tool", "host.context.summary" }));
            Assert.That((bool)records.First("event.compaction_summary")["success"], Is.True);
            var usage = session.Usage;
            Assert.That((usage.Input, usage.Output, usage.ModelCalls), Is.EqualTo((900L, 30L, 5L)));
        }

        [Test]
        public void KeepsNotesOfTheHistoryWhenTheModelWritesNoSummary()
        {
            var model = new TestModel(Grow(4000), r => Reply.Failure(ErrorCategory.ServiceError, "Summary service down."), r => Reply.Text("Done."));
            var session = Make(Compactor(600), model);
            Assert.That(Run(session, "Go").Outcome, Is.EqualTo(TurnOutcome.Success));
            Assert.That(Shape(session.Conversation), Is.EqualTo(new[] { "system", "user", "user:host.context.checkpoint", "assistant" }));
            Assert.That(session.Conversation[2].Content, Does.Contain("RECENT ARCHIVED NOTES"));
        }

        [Test]
        public void StopsTheTurnWhenTheContextRefillsStraightAfterEachCompactionNamingTheLargestMessages()
        {
            Func<SentRequest, ModelResponse> summary = r => Reply.Text("Summary.");
            var model = new TestModel(Grow(2000), summary, Grow(2000), summary, Grow(2000), summary, Grow(2000));
            var session = Make(Compactor(300), model);
            var result = Run(session, "Go");
            Assert.That((result.Outcome, result.Category, result.Retryable), Is.EqualTo((TurnOutcome.Failed, ErrorCategory.ContextThrashing, false)));
            Assert.That(result.Message, Does.Contain(
                "Autocompact is thrashing: the context refilled to its limit (300 tokens) within 2 requests after each of the last 3 compactions."));
            Assert.That(result.Message, Does.Contain("Largest items: tool:big(~500 tokens)"));
            Assert.That(model.Requests, Has.Count.EqualTo(7));
        }

        /// <summary>
        /// A follow-up turn (a host's rebuild or space check) does not freeze the history before it: its message is kept on its own and
        /// the first turn's exchanges are compacted with the rest. (When every turn moved the anchor to its own message, a long first
        /// turn stayed whole after a follow-up, compaction freed nothing and stopped as thrashing; 2026-11-15.)
        /// </summary>
        [Test]
        public void ALaterTurnsMessageIsKeptOnItsOwnSoTheHistoryBeforeItCanStillBeCompacted()
        {
            var model = new TestModel(Grow(1600), r => Reply.Text("First done."), Grow(1600), r => Reply.Text("Summary."), r => Reply.Text("Second done."));
            var records = new Recorder();
            var session = Make(Compactor(600), model, records);
            Assert.That(Run(session, "Build it.").Outcome, Is.EqualTo(TurnOutcome.Success));
            Assert.That(session.Anchor, Is.EqualTo(2), "The first task message ends the anchor");
            Assert.That(Run(session, "The rebuild differs: fix it.").Outcome, Is.EqualTo(TurnOutcome.Success));
            Assert.That(session.Anchor, Is.EqualTo(2), "A later turn does not move it");
            // Both turns' messages word for word, then the checkpoint: the first turn's exchanges were compacted too.
            Assert.That(Shape(session.Conversation), Is.EqualTo(new[] { "system", "user", "user", "user:host.context.checkpoint", "assistant" }));
            Assert.That((session.Conversation[1].Content, session.Conversation[2].Content), Is.EqualTo(("Build it.", "The rebuild differs: fix it.")));
            Assert.That(session.Conversation[2].Pinned, Is.True);
            var archived = records.All("archive").Last().Arr("messages").Cast<JObject>().Select(m => m.Str("content") ?? "").ToList();
            Assert.That(archived, Does.Contain("First done."), "The first turn's exchanges are in the archive");
            Assert.That(archived, Does.Not.Contain("The rebuild differs: fix it."), "The pinned message is not archived");
        }

        [Test]
        public void RefillsThatAreNotImmediateDoNotCountTowardTheStop()
        {
            // Two small steps between compactions: each refill comes more than two requests later, so compaction goes on.
            Func<SentRequest, ModelResponse> summary = r => Reply.Text("Summary.");
            var steps = new List<Func<SentRequest, ModelResponse>>();
            for (int round = 0; round < 4; ++round)
                steps.AddRange(new[] { Grow(10), Grow(10), Grow(2000), summary });
            steps.Add(r => Reply.Text("Done."));
            var model = new TestModel(steps.ToArray());
            var session = Make(Compactor(300), model);
            Assert.That(Run(session, "Go").Outcome, Is.EqualTo(TurnOutcome.Success));
        }

        [Test]
        public void TheServicesOwnCountBringsDownAnEstimateThatRunsHighButNotBelowHalf()
        {
            // The service counts a share of what the estimate weighs (text that packs fewer tokens, images under their allowance).
            Func<SentRequest, ModelResponse> Counted(int size, double share) => r =>
                Reply.Call("big", new { size }).WithUsage((long)(ContextWindow.RequestWeight(r.Messages, r.Tools) * share), 10);
            TestModel Script(double share, int steps) =>
                new TestModel(Enumerable.Range(0, steps).Select(_ => Counted(2400, share)).Concat(new Func<SentRequest, ModelResponse>[]
                {
                    r => r.Last.Kind == HostMessage.SummaryRequest ? Reply.Text("Summary.") : Reply.Text("Done."),
                    r => Reply.Text("Done."),
                }).ToArray());

            // By the estimate alone three large results fill a window of 1500; counted at two thirds of it they do not.
            var records = new Recorder();
            Assert.That(Run(Make(Compactor(1500), Script(1, 3), records), "Go").Outcome, Is.EqualTo(TurnOutcome.Success));
            Assert.That(records.Types(), Does.Contain("archive"));
            records = new Recorder();
            Assert.That(Run(Make(Compactor(1500), Script(2.0 / 3, 3), records), "Go").Outcome, Is.EqualTo(TurnOutcome.Success));
            Assert.That(records.Types(), Does.Not.Contain("archive"));

            // A count of a tenth is not believed past half: five large results (3000 by the estimate) still compact.
            records = new Recorder();
            Assert.That(Run(Make(Compactor(1500), Script(0.1, 5), records), "Go").Outcome, Is.EqualTo(TurnOutcome.Success));
            Assert.That(records.Types(), Does.Contain("archive"));
        }

        [Test]
        public void CompactsAndSendsTheRequestOnceMoreWhenTheServiceSaysItDoesNotFit()
        {
            Func<SentRequest, ModelResponse> overflow = r =>
                Reply.Failure(ErrorCategory.ContextOverflow, "prompt is too long: 210000 tokens > 200000 maximum");
            var model = new TestModel(Grow(400), overflow, r => Reply.Text("Summary."), r => Reply.Text("Done."));
            var records = new Recorder();
            var session = Make(Compactor(0), model, records);
            Assert.That(Run(session, "Go").Outcome, Is.EqualTo(TurnOutcome.Success));
            Assert.That(Shape(session.Conversation), Is.EqualTo(new[] { "system", "user", "user:host.context.checkpoint", "assistant" }));
            var logged = records.First("event.context_overflow");
            Assert.That(((long)logged["model_limit"], (long)logged["request_tokens"], (bool)logged["after_compaction"]), Is.EqualTo((200000L, 210000L, false)));

            // An agent that keeps its whole history cannot compact: the turn fails and says so.
            var keeper = Agent("keeper", "Keep everything.");
            keeper.Context.Compaction = false;
            var failed = Run(Session(keeper, new TestModel(overflow)), "Go");
            Assert.That((failed.Outcome, failed.Category), Is.EqualTo((TurnOutcome.Failed, ErrorCategory.ContextOverflow)));
            Assert.That(failed.Message, Does.Contain("its Claude Code context management is off"));
        }

        [Test]
        public void FailsATurnThatNoLongerFitsWhenCompactionIsOff()
        {
            var keeper = Agent("keeper", "Keep everything.", "big");
            keeper.Context.Compaction = false;
            var options = Options(new TestModel(Grow(4000)), Tools.Big);
            options.ModelInputLimit = 600;
            var result = Run(AgentSession.Create(keeper, options), "Go");
            Assert.That((result.Outcome, result.Category), Is.EqualTo((TurnOutcome.Failed, ErrorCategory.ContextOverflow)));
            Assert.That(result.Message, Does.Contain("within 600 input tokens"));
        }

        [Test]
        public void TheWindowIs200KCappedByTheModelsInputCapacity()
        {
            var definition = Agent("compactor", "You work.", "big");
            Assert.That((definition.Context.Compaction, definition.Context.ContextTokenLimit), Is.EqualTo((true, 200000L)));
            // A model that takes 600 tokens: the 200K window is cut to it, and the summary comes.
            var model = new TestModel(Grow(4000), r => Reply.Text("Summary."), r => Reply.Text("Done.")) { InputLimit = 600 };
            var session = Session(definition, model, Tools.Big);
            Assert.That(Run(session, "Go").Outcome, Is.EqualTo(TurnOutcome.Success));
            Assert.That(Shape(session.Conversation), Does.Contain("user:host.context.checkpoint"));
            // The same conversation with a large model: nothing is compacted.
            var roomy = new TestModel(Grow(4000), r => Reply.Text("Done.")) { InputLimit = 1000000 };
            var kept = Session(Agent("compactor", "You work.", "big"), roomy, Tools.Big);
            Run(kept, "Go");
            Assert.That(Shape(kept.Conversation), Is.EqualTo(new[] { "system", "user", "assistant", "tool", "assistant" }));
        }
    }

    public class ContextHelperTests
    {
        static AgentMessage Call(string id, string name) => new AgentMessage
        {
            Role = MessageRole.Assistant,
            ToolCallsJson = ToolCallsJson.Make(new[] { new ToolInvocation { Id = id, Name = name, ArgumentsJson = "{\"size\":1}" } }),
        };

        static AgentMessage Result(string id, string name, string content) =>
            new AgentMessage { Role = MessageRole.Tool, Content = content, Name = name, ToolCallId = id };

        [Test]
        public void LeavesExcludedToolsAloneAndTakesAClearedCallsArgumentsWhenAskedTo()
        {
            var messages = new List<AgentMessage>
            {
                Call("1", "look"), Result("1", "look", "a picture"), Call("2", "write"), Result("2", "write", "written"), Call("3", "write"),
                Result("3", "write", "written again"),
            };
            var clearing = ContextWindow.ClearOldToolResults(messages, 0, 1, new[] { "look" }, new[] { "write" });
            Assert.That(clearing.Cleared, Is.EqualTo(1));
            Assert.That(clearing.Messages.Select(m => m.Content), Is.EqualTo(new[] { "", "a picture", "", ContextWindow.ClearedToolResultText, "", "written again" }));
            Assert.That(ToolCallsJson.Parse(clearing.Messages[2])[0].ArgumentsJson, Is.EqualTo(ContextWindow.ClearedToolArgumentsJson));
            Assert.That(ToolCallsJson.Parse(clearing.Messages[4])[0].ArgumentsJson, Is.EqualTo("{\"size\":1}"));
            Assert.That(clearing.Originals, Has.Count.EqualTo(2));
            Assert.That(messages[3].Content, Is.EqualTo("written"), "the input is left as it was");
            // A second pass finds nothing new to clear.
            Assert.That(ContextWindow.ClearOldToolResults(clearing.Messages, 0, 1, new[] { "look" }).Cleared, Is.EqualTo(0));
        }

        [Test]
        public void ClearsThePicturesACallShowedWithItsResult()
        {
            var observation = new AgentMessage { Role = MessageRole.User, ObservedToolCallId = "1" };
            observation.ContentParts.Add(ContentPart.MakeText("Generated observation from tool call 1."));
            observation.ContentParts.Add(ContentPart.MakeImageBytes(TinyPng, "image/png"));
            var messages = new List<AgentMessage> { Call("1", "look"), Result("1", "look", "{\"view\":1}"), observation, Call("2", "echo"), Result("2", "echo", "{}") };
            Assert.That(ContextWindow.PromptWeight(messages), Is.GreaterThanOrEqualTo(ContextWindow.ImageWeight));
            var clearing = ContextWindow.ClearOldToolResults(messages, 0, 1);
            Assert.That((clearing.Cleared, clearing.Images), Is.EqualTo((1, 1)));
            Assert.That(clearing.Messages[2].ContentParts.All(p => p.Type == ContentPartType.Text), Is.True);
            Assert.That(clearing.Messages[2].ContentParts[1].Text, Is.EqualTo(ContextWindow.ClearedImageText));
            Assert.That(ContextWindow.PromptWeight(clearing.Messages), Is.LessThan(ContextWindow.ImageWeight));
        }

        [Test]
        public void ClearsAToolsInputsInTheNativeReplyFormsToo()
        {
            var reply = Call("toolu_1", "write");
            reply.AnthropicContentJson = "[{\"type\":\"text\",\"text\":\"Writing.\"},{\"type\":\"tool_use\",\"id\":\"toolu_1\",\"name\":\"write\",\"input\":{\"size\":1}}]";
            var cleared = ToolCallsJson.WithArguments(reply, new Dictionary<string, string> { ["toolu_1"] = ContextWindow.ClearedToolArgumentsJson });
            var blocks = Json.ParseArray(cleared.AnthropicContentJson);
            Assert.That(blocks[1]["input"].Value<string>("arguments_cleared"), Does.StartWith("The arguments of this call were cleared"));
            Assert.That(blocks[0].Value<string>("text"), Is.EqualTo("Writing."));
        }

        [Test]
        public void WeighsAPromptByItsCharactersAndAFixedAllowanceForEachImage()
        {
            Assert.That(ContextWindow.PromptWeight(new[] { AgentMessage.User(new string('x', 400)) }), Is.EqualTo(100));
            var image = new AgentMessage { Role = MessageRole.User };
            image.ContentParts.Add(ContentPart.MakeImageBytes(new byte[] { 1, 2, 3 }, "image/png"));
            Assert.That(ContextWindow.PromptWeight(new[] { image }), Is.EqualTo(4096));
        }

        [Test]
        public void ReadsTheLimitsOutOfAContextLengthError()
        {
            Assert.That(ContextWindow.ParseOverflowTokens("This model's maximum context length is 65536 tokens. However, you requested 70000 tokens"),
                Is.EqualTo((65536L, 70000L)));
            Assert.That(ContextWindow.ParseOverflowTokens("prompt is too long: 210000 tokens > 200000 maximum"), Is.EqualTo((200000L, 210000L)));
            Assert.That(ContextWindow.ParseOverflowTokens("something else"), Is.EqualTo((0L, 0L)));
        }

        [Test]
        public void TellsTextThatOnlyRepeatsItself()
        {
            Assert.That(ContextWindow.LooksRepetitive(string.Concat(Enumerable.Repeat("the same line\n", 50))), Is.True);
            Assert.That(ContextWindow.LooksRepetitive(string.Join("\n", Enumerable.Range(0, 50).Select(i => $"line {i}"))), Is.False);
        }
    }
}
