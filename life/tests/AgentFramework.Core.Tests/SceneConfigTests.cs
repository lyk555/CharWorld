using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AgentFramework.Model;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using static AgentFramework.Core.Tests.Support;

namespace AgentFramework.Core.Tests
{
    // A scene-building agent and its general-purpose subagent written as a definition of this framework: the configuration is
    // data, loadable from JSON. The three scene tools are stand-ins here; the real ones belong to the scene agent assembly.
    public class SceneConfigTests
    {
        static ITool SceneTool(string name, bool readOnly) => Tools.Make(name, (a, c) => Task.FromResult(ToolOutcome.Ok(new JObject { ["ok"] = true })), readOnly,
            schema: "{\"type\":\"object\",\"properties\":{\"code\":{\"type\":\"string\"}}}");

        static readonly IToolProvider SceneTools = new ToolProvider(SceneTool("scene.execute", false), SceneTool("look", true), SceneTool("scene_info", true));

        static readonly string[] AgentTools =
            { "Read", "Write", "Edit", "Glob", "Grep", "TaskCreate", "TaskUpdate", "TaskList", "TaskGet", "scene.execute", "look", "scene_info" };

        static List<Skill> Skills() => new List<Skill>
        {
            new Skill { Name = "geometry", Description = "Blender's bpy, bmesh and mathutils in Lua (metres).", Markdown = "Geometry." },
            new Skill { Name = "shaders", Description = "Node materials in the project's art style.", Markdown = "Shaders." },
            new Skill { Name = "atmosphere", Description = "scene.style and scene.atmosphere: sun, sky, fog, lights, exposure and grading.", Markdown = "World: !{world_atmosphere}" },
        };

        static AgentDefinition LiveSceneAgent(string name, string prompt) => new AgentDefinition
        {
            Name = name,
            SystemPrompt = prompt,
            Model = "SceneAgentModel",
            ThinkingArea = "scene",
            MaxOutputTokens = 256000,
            Tools = AgentTools.ToList(),
            Skills = Skills(),
            RequireReadBeforeEdit = true,
            WorkspaceInstructions = { "CLAUDE.md" },
            ToolOrder = ToolOrder.ClaudeCode,
            Context = new ContextPolicy { Compaction = true, ContextTokenLimit = 200000 },
            BeforeEndBlockCap = 0,
            MaxSubagentDepth = 1,
            MaxConcurrentSubagents = 4,
        };

        static AgentDefinition SceneAgent()
        {
            var generalPurpose = LiveSceneAgent("general-purpose", "You are a subagent working on the scene.");
            generalPurpose.Description = "General-purpose agent for building, checking or measuring part of the scene, or looking up how the API works. " +
                                         "It starts with only the brief you write and works on the same scene and project folder.";
            // acceptance.md is the main agent's conclusion; a subagent reports to it instead.
            generalPurpose.Permissions.Deny.Add(new PermissionRule { Tool = "Write", ArgumentsContain = "acceptance.md" });
            generalPurpose.Permissions.Deny.Add(new PermissionRule { Tool = "Edit", ArgumentsContain = "acceptance.md" });
            var scene = LiveSceneAgent("SceneAgent", "You build scenes.");
            scene.Subagents.Add(generalPurpose);
            // The template plus the task list reminder after tools.
            scene.Graph = Templates.Configure(Templates.ClaudeCodeLoop(), "RunTools",
                new JObject { ["afterToolChecks"] = new JArray(new JObject { ["kind"] = "TaskListReminder" }) });
            scene.Graph.Name = "SceneAgent";
            return scene;
        }

        [Test]
        public void CompilesToItsToolsPromptAndFlowAndIsDataThroughJson()
        {
            var definition = SceneAgent();
            var compiled = DefinitionCompiler.Compile(definition, new[] { SceneTools });
            Assert.That(compiled.Problems, Is.Empty);
            Assert.That(compiled.Tools.Select(t => t.Spec.Name), Is.EqualTo(AgentTools.Concat(new[] { "Skill", "Agent" })));
            Assert.That(compiled.SystemPrompt, Does.Contain("Skills: when a task fits one, call the Skill tool with its name to load its instructions.\n- geometry: "));
            Assert.That(compiled.SystemPrompt,
                Does.EndWith("Agents: use the Agent tool proactively when a task at hand matches the description of one of its agents."));
            Assert.That(GraphExecutor.Validate(compiled.Graph, AgentNodes.Registry), Is.Empty);
            Assert.That(Same(compiled.Graph.Find("RunTools").Config, J("{\"afterToolChecks\":[{\"kind\":\"TaskListReminder\"}]}")), Is.True);

            // The whole definition is data: it goes through JSON and comes back the same.
            string json = definition.ToJson();
            var back = AgentDefinition.FromJson(json);
            Assert.That(back.ToJson(), Is.EqualTo(json));
            Assert.That(json, Does.Contain("\"toolOrder\": \"claudeCode\""));
            Assert.That((back.Subagents.Single().Permissions.Deny.Count, back.Context.ContextTokenLimit, back.MaxOutputTokens, back.Graph.Name),
                Is.EqualTo((2, 200000L, 256000, "SceneAgent")));
        }

        sealed class SceneHost : SessionHost
        {
            public override string SkillValue(string skill, string key) => key == "world_atmosphere" ? "{\"sun\":\"noon\"}" : null;
        }

        [Test]
        public void RunsTheInstructionsOpenTheConversationTheHostFillsASkillTheSubagentMayNotWriteAcceptance()
        {
            var files = new MemoryProjectFiles(new Dictionary<string, string> { ["CLAUDE.md"] = "This folder is the scene project.\n" });
            var model = new TestModel(
                r => Reply.Call("Skill", new { skill = "atmosphere" }),
                r => Reply.Call("Agent", new { description = "check the roof", prompt = "Check the roof.", subagent_type = "general-purpose" }),
                r => Reply.Calls(("", "Write", new { file_path = "acceptance.md", content = "All good." }), ("", "scene.execute", new { code = "x = 1" })),
                r => Reply.Text("The roof is fine."),
                r => Reply.Call("Write", new { file_path = "acceptance.md", content = "Accepted." }),
                r => Reply.Text("Saved."));
            string resolved = null;
            var options = new SessionOptions
            {
                ResolveModel = name =>
                {
                    resolved = name;
                    return model;
                },
                ReasoningEffortFor = area => area == "scene" ? ReasoningEffort.High : (ReasoningEffort?)null,
                ToolProviders = { SceneTools },
                Files = files,
                SessionId = "scene",
                Host = new SceneHost(),
            };
            var session = AgentSession.Create(SceneAgent(), options);
            List<Result> child = null;
            session.Event += e =>
            {
                if (e.Kind == SessionEventKind.SubagentFinished)
                    child = ToolResults(e.Subagent);
            };
            Assert.That(Run(session, "Build a hut.").FinalMessage, Is.EqualTo("Saved."));
            Assert.That(resolved, Is.EqualTo("SceneAgentModel"));
            Assert.That((session.Conversation[1].Kind, session.Conversation[1].Content),
                Is.EqualTo((HostMessage.Instructions, "Contents of CLAUDE.md (instructions of the workspace):\n\nThis folder is the scene project.")));
            var results = ToolResults(session);
            Assert.That(Same(results[0].Json, J("{\"skill\":\"atmosphere\",\"instructions\":\"World: {\\\"sun\\\":\\\"noon\\\"}\"}")), Is.True);
            Assert.That((results[1].Json.Str("agent"), results[1].Json.Str("result")), Is.EqualTo(("general-purpose", "The roof is fine.")));
            Assert.That(child.Select(r => r.Json.ToString(Newtonsoft.Json.Formatting.None)),
                Is.EqualTo(new[] { "{\"error\":\"A permission rule denies Write with \\\"acceptance.md\\\" in its arguments.\"}", "{\"ok\":true}" }));
            // The subagent is at the deepest level: no Agent tool; it has the same tools otherwise.
            Assert.That(model.Requests[2].Tools.Select(t => t.Name), Is.EqualTo(AgentTools.Concat(new[] { "Skill" })));
            // The main agent writes it.
            Assert.That(Same(results[2].Json, J("{\"file_path\":\"acceptance.md\",\"created\":true}")), Is.True);
            Assert.That(files.ReadText("acceptance.md"), Is.EqualTo("Accepted."));
            // Every request carries the scene's output cap and thinking setting.
            Assert.That(model.Requests.All(r => r.Options.MaxOutputTokens == 256000 && r.Options.ReasoningEffort == ReasoningEffort.High), Is.True);
        }
    }
}
