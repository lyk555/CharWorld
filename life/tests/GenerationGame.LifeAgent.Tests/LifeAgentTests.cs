using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgentFramework.Core;
using AgentFramework.Model;
using AgentFramework.Model.Dev;
using GenerationGame.LifeAgent;
using GenerationGame.WorldLife;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace GenerationGame.LifeAgent.Tests
{
    // The residents' agent as a whole with a scripted model: what it is given; a whole turn that reads the scene, writes the town,
    // saves it (the game is told, and who is still to be made) and looks at it; failures named with their line; a town written
    // before is where the work starts; which looks are still to be made.
    public class LifeAgentTests
    {
        const string Execute = LifeTools.Execute, Look = LifeTools.Look, Info = LifeTools.Info;

        static string Root
        {
            get
            {
                var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
                while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "content", "LifeAgent")))
                    dir = dir.Parent;
                Assert.That(dir, Is.Not.Null);
                return dir.FullName;
            }
        }

        static string ContentRoot => Path.Combine(Root, "content", "LifeAgent");

        static readonly byte[] TinyPng = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

        /// <summary>A small scene: two houses, a shop and a square on ground at 11 metres; water south of y = -20.</summary>
        sealed class FakeScene : ILifeScene
        {
            public readonly List<LifeMapRequest> Maps = new List<LifeMapRequest>();

            public IReadOnlyList<LifeThing> Things() => new[]
            {
                new LifeThing { Name = "house.a", Min = new[] { -10.0, 0, 11 }, Max = new[] { -4.0, 6, 17 } },
                new LifeThing { Name = "house.b", Min = new[] { 4.0, 0, 11 }, Max = new[] { 10.0, 6, 17 } },
                new LifeThing { Name = "shop.bakery", Min = new[] { -3.0, 10, 11 }, Max = new[] { 3.0, 16, 16 } },
                new LifeThing { Name = "fountain", Min = new[] { -1.0, -1, 11 }, Max = new[] { 1.0, 1, 12.5 } },
            };

            public IReadOnlyList<string> CodeFiles() => new[] { "layout.lua" };

            public string ReadCode(string path) => path == "layout.lua" ? "-- two houses either side of a square, the bakery north of it" : null;

            public Task<LifeGround> GroundAsync(double x, double y, double z, CancellationToken cancellation) =>
                Task.FromResult(y < -20 ? null : new LifeGround { Height = 11, Thing = "street" });

            public Task<LifeImage> MapAsync(LifeMapRequest request, CancellationToken cancellation)
            {
                lock (Maps)
                    Maps.Add(request);
                return Task.FromResult(new LifeImage { Bytes = TinyPng, MediaType = "image/png", Width = 1, Height = 1 });
            }

            public ILifeRoutes Routes => null;
        }

        static ScriptedReply Say(string text) => new ScriptedReply { Text = text };

        static ScriptedReply Call(params (string Tool, object Args)[] calls) => new ScriptedReply
        {
            ToolCalls = calls.Select(c => new ScriptedToolCall(c.Tool, JObject.FromObject(c.Args).ToString(Newtonsoft.Json.Formatting.None))).ToList(),
        };

        sealed class Agent : IDisposable
        {
            public LifeAgentService Service;
            public ScriptedModelProvider Model;
            public FakeScene Scene = new FakeScene();
            public string Project, LifeFolder;
            public readonly List<LifeTown> Saved = new List<LifeTown>();

            public TurnResult Submit(string text)
            {
                var task = Service.SubmitAsync(text);
                Assert.That(task.Wait(120000), Is.True, "the turn ends");
                return task.Result;
            }

            public void Dispose() => Service.Dispose();
        }

        static Agent AgentWith(IEnumerable<ScriptedReply> replies, string lifeFolder = null, string language = "zh")
        {
            var agent = new Agent
            {
                Model = new ScriptedModelProvider(new ModelScript { Replies = replies.ToList() }),
                Project = TestTemp.Folder("project"), LifeFolder = lifeFolder ?? TestTemp.Folder("life"),
            };
            agent.Service = new LifeAgentService(new LifeAgentOptions
            {
                Model = () => agent.Model, ContentRoot = ContentRoot, ProjectFolder = agent.Project, LifeFolder = agent.LifeFolder,
                Scene = agent.Scene, Language = language, SessionId = "life",
            });
            agent.Service.Life.Saved += town => agent.Saved.Add(town);
            return agent;
        }

        static List<(string Name, bool IsError, JObject Json, int Images)> ToolResults(AgentSession session)
        {
            var conversation = session.Conversation;
            return conversation.Where(m => m.Role == MessageRole.Tool).Select(m =>
            {
                int images = conversation.Where(o => o.ObservedToolCallId == m.ToolCallId && !string.IsNullOrEmpty(m.ToolCallId))
                    .Sum(o => o.ContentParts.Count(p => p.Type == ContentPartType.ImageBytes));
                return (m.Name, Messages.IsError(m), AgentFramework.Model.Json.ParseObject(m.Content) ?? new JObject { ["text"] = m.Content }, images);
            }).ToList();
        }

        const string Town = @"life.place{ id = 'h.a', kind = 'home', at = {-7, -1, 11}, inside = true }
life.place{ id = 'h.b', kind = 'home', at = {7, -1, 11}, inside = true }
life.place{ id = 'bakery', name = '面包铺', kind = 'bakery', at = {0, 9, 11}, open = {6, 14}, keeper = 'zhou', inside = true }
life.place{ id = 'square', name = '广场', kind = 'square', at = {0, -3, 11} }
life.kind{ id = 'fisher', name = '渔民', who = '渔民：晒黑，粗布短褂' }
local zhou = life.person{ id = 'zhou', name = '老周', who = '五十来岁的面包师，胖', home = 'h.a', work = 'bakery', nature = { warm = .8 } }
life.habit(zhou, { { from = 5, at = 'work', doing = 'work' }, { from = 15, at = 'square', doing = 'rest' }, { from = 21, at = 'home', doing = 'sleep' } })
for i = 1, 2 do
  local f = life.person{ id = 'f' .. i, name = '渔民' .. i, kind = 'fisher', home = 'h.b' }
  life.habit(f, { { from = 6, at = 'bakery', doing = 'eat' }, { from = 8, at = 'square', doing = 'rest' }, { from = 22, at = 'home', doing = 'sleep' } })
end
life.owes('f1', 'zhou', 12, '面包账')
";

        [Test]
        public void InAnEnglishWorldEverythingItWritesIsEnglish()
        {
            Assert.That(LifeAgentContent.LanguageLine(false), Is.EqualTo("The player's language is Chinese."));
            Assert.That(LifeAgentContent.LanguageLine(true), Does.Contain("names of people").And.Contain("never pinyin").And.Contain("life.names"));
        }

        [Test]
        public void TheAgentIsGivenItsToolsItsSkillsAndThePlayersLanguage()
        {
            using (var agent = AgentWith(new ScriptedReply[0]))
            {
                Assert.That(agent.Service.OpenAsync().Wait(30000), Is.True);
                Assert.That(agent.Service.SystemPrompt, Does.StartWith("You are an interactive agent that gives a built place its people"));
                Assert.That(agent.Service.SystemPrompt, Does.EndWith("The player's language is Chinese."));
                Assert.That(agent.Service.Definition.Tools, Does.Contain(Execute).And.Contain(Look).And.Contain(Info).And.Contain("Write"));
                Assert.That(agent.Service.Definition.Skills.Select(s => s.Name), Is.EqualTo(new[] { "life", "town", "animals", "vehicles", "lives" }));
                Assert.That(agent.Service.Content.Skills[0].Markdown, Does.Contain("life.kind{").And.Contain("life.habit(").And.Contain("thing(").And.Contain("life.owes("));
                Assert.That(File.ReadAllText(Path.Combine(agent.Project, "CLAUDE.md")), Does.StartWith("# 居民项目"));
                // It knows no story: whoever asks, it is the player's words.
                Assert.That(agent.Service.SystemPrompt, Does.Not.Match("(?i)\\bstory\\b|author"));
            }
        }

        [Test]
        public void AWholeTurnReadsTheSceneWritesTheTownSavesAndLooks()
        {
            var replies = new List<ScriptedReply>
            {
                Call((Execute, new { code = "print(scene.read('layout.lua'))\nfor _, t in ipairs(scene.things('house*')) do print(t.name, t.centre[1]) end\nlocal h, what = scene.ground(0, 9, 12)\nprint(h, what, scene.ground(0, -30, 2))" })),
                Call(("Write", new { file_path = "life.lua", content = Town })),
                Call((Execute, new { code = "local n = 0\nfor _, p in ipairs(town.people()) do n = n + 1 end\nlife.save()\nreturn n", look = new { map = new { day = 1, time = "9:00" } } })),
                Call((Look, new { log = new { days = 2 } })),
                Call((Info, new { })),
                Say("镇上住上了三个人。"),
            };
            using (var agent = AgentWith(replies))
            {
                const string words = "给这个镇子住上人";
                var result = agent.Submit(words);
                Assert.That(result.Outcome, Is.EqualTo(TurnOutcome.Success), result.Message);
                Assert.That(agent.Service.Session.Conversation.Any(m => m.Role == MessageRole.User && m.Content == words), Is.True, "the words go to the agent as they are");
                var results = ToolResults(agent.Service.Session);
                Assert.That(results.Select(r => r.Name), Is.EqualTo(new[] { Execute, "Write", Execute, Look, Info }));
                Assert.That(results.All(r => !r.IsError), string.Join("\n", results.Select(r => r.Json.ToString())));

                string printed = (string)results[0].Json["printed"];
                Assert.That(printed, Does.Contain("two houses either side").And.Contain("house.a\t-7").And.Contain("house.b\t7"));
                Assert.That(printed, Does.Contain("11\tstreet\tnil"), "the ground where one stands, none on the water");

                var saved = results[2].Json;
                Assert.That((string)saved["returned"], Is.EqualTo("3"));
                Assert.That((int)saved["saved"]["save"], Is.EqualTo(1));
                Assert.That(saved["saved"]["to_make"].Select(t => (string)t), Is.EqualTo(new[] { "fisher (a kind, 2 of them)", "zhou" }));
                Assert.That(File.ReadAllText(Path.Combine(agent.LifeFolder, LifeCode.FileName)), Is.EqualTo(Town), "kept where the game reads it");
                Assert.That(agent.Saved.Single().People.Count, Is.EqualTo(3), "the game is told");
                Assert.That(results[2].Images, Is.EqualTo(1), "the map came back with the save");
                var map = agent.Scene.Maps.Single();
                Assert.That(map.Marks.Count(m => m.Kind == LifeMark.Kinds.Place), Is.EqualTo(4));
                Assert.That(map.Marks.Count(m => m.Kind == LifeMark.Kinds.Person), Is.EqualTo(3), "at nine, everyone is out");
                var legend = saved["look"]["map"]["legend"];
                Assert.That((string)legend["time"], Is.EqualTo("day 1 09:00"));
                Assert.That(legend["people"].Children<JProperty>().Select(p => (string)p.Value), Has.Some.StartsWith("zhou: "));

                string log = (string)results[3].Json["log"];
                Assert.That(log, Does.Contain("老周").And.Contain("渔民1"));

                var info = results[4].Json;
                Assert.That((string)info["saved"], Is.EqualTo("life.lua is saved as it is"));
                Assert.That(info["people"].Select(p => (string)p["id"]), Is.EqualTo(new[] { "zhou", "f1", "f2" }));
                Assert.That(info["people"].All(p => (bool)p["made"] == false), "nobody's look is made yet");
                Assert.That((int)info["kinds"][0]["count"], Is.EqualTo(2));
                Assert.That(info["sown"]["debts"].Single().ToString(), Does.Contain("f1 owes zhou 12"));
            }
        }

        [Test]
        public void AFailureNamesTheLineAndABrokenFileIsNotSaved()
        {
            var replies = new List<ScriptedReply>
            {
                Call((Execute, new { code = "local x = 1\nlife.person{ id = 'a', home = 'nowhere', who = 'x' }" })),
                Call(("Write", new { file_path = "life.lua", content = "life.place{ id = 'h', kind = 'home', at = {0, 0, 0} }\nlife.person{ id = 'a', home = 'h' }" })),
                Call((Execute, new { code = "life.save()" })),
                Say("没存上。"),
            };
            using (var agent = AgentWith(replies))
            {
                var result = agent.Submit("加个人");
                Assert.That(result.Outcome, Is.EqualTo(TurnOutcome.Success), result.Message);
                var results = ToolResults(agent.Service.Session);
                Assert.That(results[0].IsError, Is.False, "a name that names nothing is said after the run");
                Assert.That((string)results[0].Json["problem"], Does.Contain("home \"nowhere\" is not a place"));
                Assert.That((string)results[2].Json["life_lua"], Does.StartWith("failed: life.lua:2:").And.Contain("needs how they look"));
                Assert.That((string)results[2].Json["saved"], Does.StartWith("not saved"));
                Assert.That(File.Exists(Path.Combine(agent.LifeFolder, LifeCode.FileName)), Is.False);
                Assert.That(agent.Saved, Is.Empty);
            }
        }

        [Test]
        public void ATownWrittenBeforeIsWhereTheWorkStarts()
        {
            string life = TestTemp.Folder("life-before");
            File.WriteAllText(Path.Combine(life, LifeCode.FileName), Town, new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(life, LifeCode.PlacedName), "life.person{ id = 'p1', name = '花店姑娘', code = 'people/p1', at = {1, 2, 11}, face = 90 }\nlife.leave('f2')\n", new UTF8Encoding(false));
            var replies = new List<ScriptedReply>
            {
                Call((Execute, new { code = "for _, p in ipairs(town.people()) do print(p.id, p.placed and 'placed' or '') end" })),
                Say("好。"),
            };
            using (var agent = AgentWith(replies, life))
            {
                var result = agent.Submit("镇上都有谁？");
                Assert.That(result.Outcome, Is.EqualTo(TurnOutcome.Success), result.Message);
                Assert.That(File.ReadAllText(Path.Combine(agent.Project, LifeCode.FileName)), Is.EqualTo(Town));
                string printed = (string)ToolResults(agent.Service.Session)[0].Json["printed"];
                Assert.That(printed, Does.Contain("zhou").And.Contain("f1").And.Contain("p1\tplaced").And.Not.Contain("f2"), "the town as the game has it, the player's placed people too");
            }
        }

        [Test]
        public void WhatIsStillToBeMadeAndWhatIsMadeAgain()
        {
            string life = TestTemp.Folder("life-making");
            var town = LifeCode.Evaluate(Town, out string error);
            Assert.That(error, Is.Empty);
            var jobs = LifeMaking.Jobs(town, life);
            Assert.That(jobs.Select(j => j.Id), Is.EqualTo(new[] { "fisher", "zhou" }));
            var fisher = jobs[0];
            Assert.That(fisher.Kind && fisher.Count == 2 && fisher.Folder == "kinds/fisher");
            Assert.That(LifeMaking.Request(fisher), Does.StartWith("渔民：晒黑，粗布短褂").And.Contain("character.variant()").And.Contain("2 of them"));
            Assert.That(LifeMaking.Request(jobs[1]), Is.EqualTo("五十来岁的面包师，胖"), "a person's words go as they are");
            foreach (var job in jobs)
                LifeMaking.Done(life, job, new Dictionary<string, string> { ["build.lua"] = "require 'body'", ["body.lua"] = "-- " + job.Id });
            Assert.That(LifeMaking.Jobs(town, life), Is.Empty, "made once and kept");
            Assert.That(town.People.All(p => LifeMaking.Made(p, life)));
            town.Person("zhou").Who = "六十岁的面包师，瘦了";
            var again = LifeMaking.Jobs(town, life).Single();
            Assert.That(again.Id == "zhou" && again.Again);
            Assert.That(LifeMaking.Request(again), Does.Contain("六十岁的面包师，瘦了"));
        }

        [Test]
        public void WhereAndWhenTheTownIsGoesWithEveryLookToBeMade()
        {
            var town = LifeCode.Evaluate("life.town{ about = '城墙围着的中世纪港城' }\n" + Town, out string error);
            Assert.That(error, Is.Empty);
            Assert.That(town.About, Is.EqualTo("城墙围着的中世纪港城"));
            var jobs = LifeMaking.Jobs(town, TestTemp.Folder("life-about"));
            Assert.That(jobs, Has.Count.EqualTo(2));
            foreach (var job in jobs)
                Assert.That(LifeMaking.Request(job), Does.Contain("城墙围着的中世纪港城"), job.Id);
            Assert.That(LifeCode.Evaluate("life.town{ }", out error), Is.Null);
            Assert.That(error, Does.Contain("life.town needs about"));
        }

        [Test]
        public void ATownOpenedAgainGoesOnWithTheConversation()
        {
            string kept = TestTemp.Folder("sessions"), project = TestTemp.Folder("project"), life = TestTemp.Folder("life");
            LifeAgentService Open(ScriptedModelProvider model) => new LifeAgentService(new LifeAgentOptions
            {
                Model = () => model, ContentRoot = ContentRoot, ProjectFolder = project, LifeFolder = life, SessionsFolder = kept, SessionId = "life", Scene = new FakeScene(),
            });
            using (var first = Open(new ScriptedModelProvider(new ModelScript { Replies = { Say("好。") } })))
                Assert.That(first.SubmitAsync("给镇子住上人").Wait(30000), Is.True);
            Thread.Sleep(300);
            var again = new ScriptedModelProvider(new ModelScript { Replies = { Say("记得。") } });
            using (var second = Open(again))
                Assert.That(second.SubmitAsync("还记得吗").Wait(30000), Is.True);
            Assert.That(again.Requests[0].Select(m => m.Content), Has.Some.EqualTo("给镇子住上人"));
        }
    }
}
