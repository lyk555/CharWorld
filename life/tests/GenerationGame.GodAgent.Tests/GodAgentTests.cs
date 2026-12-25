using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgentFramework.Core;
using AgentFramework.Model;
using AgentFramework.Model.Dev;
using GenerationGame.GodAgent;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace GenerationGame.GodAgent.Tests
{
    // The god's agent with a scripted model and stand-in agents: the player's words go on as they were typed, one piece of work ends the
    // turn with the agent's reply, several parts go on in order, what is said meanwhile reaches the agent at work, stopping stops it.
    public class GodAgentTests
    {
        static string ContentRoot
        {
            get
            {
                var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
                while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "content", "LifeAgent")))
                    dir = dir.Parent;
                Assert.That(dir, Is.Not.Null);
                return Path.Combine(dir.FullName, "content", "GodAgent");
            }
        }

        sealed class StandIn : IGodWorker
        {
            public string Tool { get; set; }
            public string About => "stand-in " + Tool;
            public readonly List<string> Messages = new List<string>();
            public readonly List<object> Carried = new List<object>();
            public Func<int, CancellationToken, Task<GodWorkDone>> Does = (n, c) => Task.FromResult(new GodWorkDone { Ok = true, Reply = "做好了。" });
            public bool Stopped;

            public async Task<GodWorkDone> WorkAsync(GodWork work, CancellationToken cancellation)
            {
                lock (Messages)
                {
                    Messages.Add(work.Message());
                    Carried.AddRange(work.Said.Select(s => s.Carried).Where(c => c != null));
                }
                try
                {
                    return await Does(Messages.Count, cancellation);
                }
                catch (OperationCanceledException)
                {
                    Stopped = true;
                    return new GodWorkDone { Stopped = true };
                }
            }

            public Task<GodWorkDone> SayAsync(GodSaid said)
            {
                lock (Messages)
                    Messages.Add("(meanwhile) " + said.Text);
                return Task.FromResult(new GodWorkDone { Ok = true, Reply = "照你说的改了。" });
            }
        }

        static ScriptedReply Say(string text) => new ScriptedReply { Text = text };

        static ScriptedReply Call(params (string Tool, object Args)[] calls) => new ScriptedReply
        {
            ToolCalls = calls.Select(c => new ScriptedToolCall(c.Tool, JObject.FromObject(c.Args).ToString(Newtonsoft.Json.Formatting.None))).ToList(),
        };

        static (GodAgentService God, ScriptedModelProvider Model, StandIn Build, StandIn Residents) With(params ScriptedReply[] replies)
        {
            var model = new ScriptedModelProvider(new ModelScript { Replies = replies.ToList() });
            var build = new StandIn { Tool = "build" };
            var residents = new StandIn { Tool = "residents" };
            return (new GodAgentService(new GodAgentOptions { Model = () => model, ContentRoot = ContentRoot, Language = "zh", Workers = new[] { build, residents } }), model, build, residents);
        }

        static T Wait<T>(Task<T> task)
        {
            Assert.That(task.Wait(30000), Is.True, "it ends");
            return task.Result;
        }

        [Test]
        public void OnePieceOfWorkGoesOnAsTypedAndItsReplyEndsTheTurn()
        {
            var (god, model, build, residents) = With(Call(("build", new { last = true })));
            using (god)
            {
                var carried = new object();
                var result = Wait(god.SubmitAsync(new GodSaid { Text = "盖一间面包房", Pointed = "（选中：酒馆）", Carried = carried }));
                Assert.That(result.Outcome, Is.EqualTo(TurnOutcome.Success));
                Assert.That(result.FinalMessage, Is.EqualTo("做好了。"));
                Assert.That(build.Messages, Is.EqualTo(new[] { "盖一间面包房" }), "nothing added, nothing retold");
                Assert.That(build.Carried, Is.EqualTo(new[] { carried }));
                Assert.That(residents.Messages, Is.Empty);
                Assert.That(model.Requests.Count, Is.EqualTo(1), "one question to the model");
                Assert.That(model.Requests[0].Last().Content, Is.EqualTo("盖一间面包房\n（选中：酒馆）"));
                Assert.That(model.Requests[0][0].Content, Does.EndWith("The player's language is Chinese."));
                Assert.That(model.RequestTools[0].Select(t => t.Name), Is.EquivalentTo(new[] { "build", "residents" }));
            }
        }

        [Test]
        public void TwoPartsGoToTheirAgentsInOrderWithWhatTheFirstMade()
        {
            var (god, model, build, residents) = With(
                Call(("build", new { words = "只有房子归你" })),
                Call(("residents", new { words = "新房子是 house.bake" })),
                Say("面包师住进新房子了。"));
            build.Does = (n, c) => Task.FromResult(new GodWorkDone { Ok = true, Reply = "盖好了。", Changed = JObject.Parse("{\"new\":[{\"name\":\"house.bake\"}]}") });
            using (god)
            {
                var result = Wait(god.SubmitAsync(new GodSaid { Text = "盖个面包房，再让一个面包师住进去" }));
                Assert.That(result.FinalMessage, Is.EqualTo("面包师住进新房子了。"));
                Assert.That(build.Messages.Single(), Is.EqualTo("盖个面包房，再让一个面包师住进去\n（附言：只有房子归你）"));
                Assert.That(residents.Messages.Single(), Is.EqualTo("盖个面包房，再让一个面包师住进去\n（附言：新房子是 house.bake）"));
                var told = JObject.Parse(model.Requests[1].Last().Content);
                Assert.That(((string)told["reply"], (string)told["changed"]["new"][0]["name"]), Is.EqualTo(("盖好了。", "house.bake")));
            }
        }

        [Test]
        public void AnAgentIsNotGivenTheSameWordsTwice()
        {
            var (god, model, build, _) = With(Call(("build", new { })), Call(("build", new { })), Call(("build", new { words = "门朝街" })), Say("好了。"));
            using (god)
            {
                Wait(god.SubmitAsync(new GodSaid { Text = "盖一间房子" }));
                Assert.That(build.Messages, Is.EqualTo(new[] { "盖一间房子", "门朝街" }));
                Assert.That((string)JObject.Parse(model.Requests[2].Last().Content)["error"], Does.Contain("has had the player's words already"));
            }
        }

        [Test]
        public void WhatIsSaidMeanwhileReachesTheAgentAtWorkAndTheTurnGoesOn()
        {
            var (god, model, build, _) = With(Call(("build", new { last = true })), Say("都好了。"));
            var begun = new TaskCompletionSource<bool>();
            var go = new TaskCompletionSource<bool>();
            build.Does = async (n, c) =>
            {
                begun.TrySetResult(true);
                await go.Task;
                return new GodWorkDone { Ok = true, Reply = "盖好了。" };
            };
            using (god)
            {
                var first = god.SubmitAsync(new GodSaid { Text = "盖一间房子" });
                Wait(begun.Task);
                var second = god.SubmitAsync(new GodSaid { Text = "再高一层" });
                Assert.That(SpinWait.SpinUntil(() => { lock (build.Messages) return build.Messages.Count == 2; }, 10000), Is.True);
                go.SetResult(true);
                Assert.That(Wait(first).FinalMessage, Is.EqualTo("都好了。"));
                Assert.That(Wait(second).FinalMessage, Is.EqualTo("都好了。"), "the same request");
                Assert.That(build.Messages, Is.EqualTo(new[] { "盖一间房子", "(meanwhile) 再高一层" }));
                var told = JObject.Parse(model.Requests[1].Last().Content);
                Assert.That(((string)told["reply"], (string)told["said_meanwhile"][0]), Is.EqualTo(("照你说的改了。", "再高一层")));
            }
        }

        [Test]
        public void StoppingStopsTheAgentAtWorkAndTheNextRequestSaysWhatWasTakenBack()
        {
            var (god, model, build, _) = With(Call(("build", new { last = true })), Say("好。"));
            var begun = new TaskCompletionSource<bool>();
            build.Does = async (n, c) =>
            {
                begun.TrySetResult(true);
                await Task.Delay(Timeout.Infinite, c);
                return null;
            };
            using (god)
            {
                var first = god.SubmitAsync(new GodSaid { Text = "盖一间房子" });
                Wait(begun.Task);
                god.Interrupt("undo");
                Assert.That(Wait(first).Outcome, Is.EqualTo(TurnOutcome.Interrupted));
                Assert.That(god.WhenIdleAsync().Wait(10000), Is.True);
                Assert.That(build.Stopped, Is.True);
                god.Undone("盖一间房子");
                Wait(god.SubmitAsync(new GodSaid { Text = "你好" }));
                string told = model.Requests.Last().Last(m => m.Role == MessageRole.User).Content;
                Assert.That(told, Does.Contain("took back their request \"盖一间房子\"").And.EndsWith("你好"));
            }
        }

        [Test]
        public void AnAgentThatFailsIsSaidToTheGodsAgent()
        {
            var (god, model, build, _) = With(Call(("build", new { last = true })), Say("房子没盖成：连不上模型。"));
            build.Does = (n, c) => Task.FromResult(new GodWorkDone { Problem = "no connection" });
            using (god)
            {
                Assert.That(Wait(god.SubmitAsync(new GodSaid { Text = "盖一间房子" })).FinalMessage, Is.EqualTo("房子没盖成：连不上模型。"));
                Assert.That((string)JObject.Parse(model.Requests[1].Last().Content)["error"], Is.EqualTo("no connection"));
            }
        }

        [Test]
        public void AWorldOpenedAgainGoesOnWithTheConversation()
        {
            string kept = TestTemp.Folder("sessions");
            GodAgentService Open(ScriptedModelProvider model) => new GodAgentService(new GodAgentOptions
            {
                Model = () => model, ContentRoot = ContentRoot, SessionsFolder = kept, SessionId = "god", Workers = new[] { new StandIn { Tool = "build" } },
            });
            using (var first = Open(new ScriptedModelProvider(new ModelScript { Replies = { Call(("build", new { last = true })) } })))
            {
                Wait(first.SubmitAsync(new GodSaid { Text = "盖一间房子" }));
                first.Session.End();
            }
            Thread.Sleep(300);
            var again = new ScriptedModelProvider(new ModelScript { Replies = { Say("记得。") } });
            using (var second = Open(again))
                Wait(second.SubmitAsync(new GodSaid { Text = "还记得吗" }));
            Assert.That(again.Requests[0].Select(m => m.Content), Has.Some.EqualTo("盖一间房子"));
        }
    }
}
