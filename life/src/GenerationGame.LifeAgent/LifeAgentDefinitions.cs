using System.Linq;
using AgentFramework.Core;
using GenerationGame.ModelSettings;
using Newtonsoft.Json.Linq;

namespace GenerationGame.LifeAgent
{
    /// <summary>
    /// The residents' agent's definition for the agent framework: one agent (no subagents), Claude Code's file and task tools on the
    /// town's project folder with CLAUDE.md, the three life tools, the Claude Code loop with the task list reminder.
    /// </summary>
    public static class LifeAgentDefinitions
    {
        public const string MainName = "LifeAgent";
        public const int OutputTokens = 64000;
        public const long ContextTokens = 200000;
        public const int ImagesPerRequest = 48;
        public const long ImageBytesPerRequest = 32L * 1024 * 1024;

        /// <summary>The player's thinking setting its requests fall under: making (as the character agent's).</summary>
        public static string ThinkingArea => GenerationGame.ModelSettings.ModelSettings.AreaGroup(ModelArea.Making);

        public static AgentDefinition Create(LifeAgentContent content)
        {
            var main = new AgentDefinition
            {
                Name = MainName,
                SystemPrompt = content.SystemPrompt,
                ThinkingArea = ThinkingArea,
                MaxOutputTokens = OutputTokens,
                Tools = DefinitionCompiler.BuiltInToolNames.Concat(new[] { LifeTools.Execute, LifeTools.Look, LifeTools.Info }).ToList(),
                Skills = content.Skills.ToList(),
                RequireReadBeforeEdit = true,
                WorkspaceInstructions = new System.Collections.Generic.List<string> { "CLAUDE.md" },
                ToolOrder = ToolOrder.ClaudeCode,
                Context = new ContextPolicy { Compaction = true, ContextTokenLimit = ContextTokens },
                Images = new ImageBudget { MaxImagesPerRequest = ImagesPerRequest, MaxInlineBytes = ImageBytesPerRequest, RetireOldest = true },
                BeforeEndBlockCap = 0,
                MaxSubagentDepth = 0,
            };
            main.Graph = Templates.Configure(Templates.ClaudeCodeLoop(), "RunTools",
                new JObject { ["afterToolChecks"] = new JArray(new JObject { ["kind"] = "TaskListReminder" }) });
            main.Graph.Name = MainName;
            return main;
        }
    }
}
