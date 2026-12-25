using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Serialization;

namespace AgentFramework.Core
{
    /// <summary>How Run Tools runs the calls of one reply when its node does not say.</summary>
    public enum ToolOrder
    {
        /// <summary>Claude Code's: consecutive calls that may run together (read-only tools, Agent) do; every other call runs alone, in order.</summary>
        ClaudeCode,
        AllInOrder,
        AllTogether,
    }

    /// <summary>A reply that must be JSON matching a schema (Check Output).</summary>
    public sealed class OutputFormat
    {
        public string SchemaJson = "";
        /// <summary>Rewrites asked for before the turn fails; 0 has no limit.</summary>
        public int MaxRetries = 2;
    }

    /// <summary>
    /// An agent as plain data, loadable from JSON: its prompt, the tools it may use (by name), the model and thinking setting it
    /// runs under (references the host resolves), its skills, subagents, context policy and flow graph. The host's tools are
    /// objects handed to the session (SessionOptions.ToolProviders); a definition only names which of them its agent has.
    /// </summary>
    public sealed class AgentDefinition
    {
        public string Name = "";
        /// <summary>As a subagent: what the Agent tool says of it.</summary>
        public string Description = "";
        public string SystemPrompt = "";
        /// <summary>Which model config the agent runs on (an asset's name); the host resolves it (SessionOptions.ResolveModel).</summary>
        public string Model = "";
        /// <summary>Which of the player's thinking settings its requests fall under ("scene", "story"…); SessionOptions.ReasoningEffortFor resolves it.</summary>
        public string ThinkingArea = "";
        /// <summary>The longest reply in tokens; 0 leaves the model config's.</summary>
        public int MaxOutputTokens;
        /// <summary>
        /// The tools it may use: the framework's own by name (Read, Write, Edit, Glob, Grep, TaskCreate, TaskUpdate, TaskList,
        /// TaskGet, SendMessage) and the host's by name; "*" is every host tool. Skill and Agent come with Skills and Subagents.
        /// </summary>
        public List<string> Tools = new List<string>();
        /// <summary>Tools taken off the list again (a subagent that may not use one of the host's tools).</summary>
        public List<string> DisallowedTools = new List<string>();
        /// <summary>A folder of skill files (SkillFolder); relative to SessionOptions.ContentRoot.</summary>
        public string SkillsFolder = "";
        /// <summary>Skills given inline, besides those of the folder.</summary>
        public List<Skill> Skills = new List<Skill>();
        /// <summary>The agents its Agent tool starts, each fresh, knowing only its task.</summary>
        public List<AgentDefinition> Subagents = new List<AgentDefinition>();
        public ContextPolicy Context = new ContextPolicy();
        public PermissionPolicy Permissions = new PermissionPolicy();
        public ToolOutputPolicy ToolOutput = new ToolOutputPolicy();
        /// <summary>How many pictures its requests may carry, and what happens to older ones (ImageBudgets.Fit).</summary>
        public ImageBudget Images = new ImageBudget();
        public ToolOrder ToolOrder = ToolOrder.ClaudeCode;
        /// <summary>Null: the reply is free text.</summary>
        public OutputFormat Output;
        /// <summary>The flow: how its turn runs. Null: the Claude Code loop template.</summary>
        public AgentGraph Graph;
        /// <summary>Files of the project folder whose text opens the conversation (CLAUDE.md).</summary>
        public List<string> WorkspaceInstructions = new List<string>();
        /// <summary>Write and Edit refuse a file the agent has not read (Claude Code's rule).</summary>
        public bool RequireReadBeforeEdit = true;
        /// <summary>Malformed replies handed back in a row before the turn fails; 0 hands them back however many.</summary>
        public int MaxConsecutiveFormatCorrections;
        /// <summary>Blocks in a row after which a check before the end no longer holds; 0 no cap.</summary>
        public int BeforeEndBlockCap = 8;
        /// <summary>On the root agent: how deep subagents nest and how many run at once (default: one level, four at once).</summary>
        public int MaxSubagentDepth = 1;
        public int MaxConcurrentSubagents = 4;
        /// <summary>Subagents that finished and are kept for SendMessage; past it the oldest ends.</summary>
        public int MaxParkedSubagents = 8;
        /// <summary>As a subagent: it answers once and is not kept for SendMessage.</summary>
        public bool OneShot;

        public static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings
        {
            ContractResolver = new DefaultContractResolver { NamingStrategy = new CamelCaseNamingStrategy() },
            Converters = { new StringEnumConverter(new CamelCaseNamingStrategy()) },
            ObjectCreationHandling = ObjectCreationHandling.Replace,
            NullValueHandling = NullValueHandling.Ignore,
            DateParseHandling = DateParseHandling.None,
            Formatting = Formatting.Indented,
        };

        public static AgentDefinition FromJson(string json) =>
            JsonConvert.DeserializeObject<AgentDefinition>(json, JsonSettings) ?? throw new JsonException("The definition is empty.");

        public string ToJson() => JsonConvert.SerializeObject(this, JsonSettings);

        public AgentDefinition Clone() => FromJson(ToJson());
    }

    /// <summary>What a session runs: the definition with its system prompt complete, its tools as objects and its policies.</summary>
    public sealed class CompiledDefinition
    {
        public AgentDefinition Source;
        public string Name = "";
        public string SystemPrompt = "";
        public List<ITool> Tools = new List<ITool>();
        public List<Skill> Skills = new List<Skill>();
        public List<AgentDefinition> Subagents = new List<AgentDefinition>();
        public AgentGraph Graph;
        /// <summary>What could not be put together (a tool no provider has): the first turn fails and says so.</summary>
        public List<string> Problems = new List<string>();

        public ITool FindTool(string name) => Tools.FirstOrDefault(t => t.Spec.Name == name);
    }

    public static class DefinitionCompiler
    {
        /// <summary>The framework's own tools, in the order an agent offers them.</summary>
        public static readonly string[] BuiltInToolNames =
            { "Read", "Write", "Edit", "Glob", "Grep", "TaskCreate", "TaskUpdate", "TaskList", "TaskGet" };

        static string AppendPart(string prompt, string part)
        {
            string trimmed = (part ?? "").Trim();
            if (trimmed.Length == 0)
                return prompt;
            return prompt.Length == 0 ? trimmed : $"{prompt}\n\n{trimmed}";
        }

        /// <summary>
        /// Puts a definition together. offerAgentTool is false at the deepest level subagents may nest: an agent there is not
        /// offered the Agent tool. contentRoot resolves a relative skills folder.
        /// </summary>
        public static CompiledDefinition Compile(AgentDefinition definition, IEnumerable<IToolProvider> providers, bool offerAgentTool = true,
            string contentRoot = "")
        {
            var compiled = new CompiledDefinition { Source = definition, Name = definition.Name };
            string systemPrompt = (definition.SystemPrompt ?? "").Trim();
            var hostTools = (providers ?? Array.Empty<IToolProvider>()).SelectMany(p => p.Tools ?? Array.Empty<ITool>()).ToList();
            var wanted = definition.Tools ?? new List<string>();
            void Add(ITool tool)
            {
                if (tool != null && compiled.Tools.All(t => t.Spec.Name != tool.Spec.Name))
                    compiled.Tools.Add(tool);
            }
            foreach (string name in BuiltInToolNames)
                if (wanted.Contains(name))
                    Add(BuiltInTools.Get(name));
            if (wanted.Contains("SendMessage"))
                Add(SessionTools.SendMessage);
            foreach (string name in wanted)
            {
                if (BuiltInToolNames.Contains(name) || name == "SendMessage" || name == "Skill" || name == "Agent")
                    continue;
                if (name == "*")
                {
                    hostTools.ForEach(Add);
                    continue;
                }
                var tool = hostTools.FirstOrDefault(t => t.Spec.Name == name);
                if (tool == null)
                    compiled.Problems.Add($"No tool provider has the tool {name}.");
                Add(tool);
            }

            // Claude Code lists each skill's name and description; a skill only the application loads is not listed.
            var skills = new List<Skill>(definition.Skills ?? new List<Skill>());
            if (!string.IsNullOrEmpty(definition.SkillsFolder))
            {
                string folder = Path.IsPathRooted(definition.SkillsFolder) || string.IsNullOrEmpty(contentRoot)
                    ? definition.SkillsFolder
                    : Path.Combine(contentRoot, definition.SkillsFolder);
                if (!Directory.Exists(folder))
                    compiled.Problems.Add($"The skills folder {definition.SkillsFolder} does not exist.");
                foreach (var skill in SkillFolder.Load(folder))
                    if (skills.All(s => s.Name != skill.Name))
                        skills.Add(skill);
            }
            compiled.Skills = skills;
            var listed = skills.Where(s => s.ModelInvocable).ToList();
            if (listed.Count > 0)
            {
                string list = "Skills: when a task fits one, call the Skill tool with its name to load its instructions.";
                foreach (var skill in listed)
                    list += $"\n- {skill.Name}: {skill.Listing()}";
                systemPrompt = AppendPart(systemPrompt, list);
                Add(SessionTools.SkillTool(listed.Where(s => s.Arguments.Count > 0).ToList()));
                // A skill's files are read with Read, offered for them when the agent has no Read of its own.
                if (listed.Any(s => s.Resources.Count > 0))
                    Add(BuiltInTools.Get("Read"));
            }

            compiled.Subagents = definition.Subagents ?? new List<AgentDefinition>();
            if (compiled.Subagents.Count > 0 && offerAgentTool)
            {
                Add(SessionTools.AgentTool(compiled.Subagents));
                systemPrompt = AppendPart(systemPrompt,
                    "Agents: use the Agent tool proactively when a task at hand matches the description of one of its agents.");
            }

            var disallowed = definition.DisallowedTools ?? new List<string>();
            compiled.Tools = compiled.Tools.Where(t => !disallowed.Contains(t.Spec.Name)).ToList();
            compiled.SystemPrompt = systemPrompt;
            compiled.Graph = definition.Graph ?? Templates.ClaudeCodeLoop();
            return compiled;
        }
    }
}
