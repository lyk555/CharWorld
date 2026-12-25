using System.Collections.Generic;
using System.IO;
using System.Text;
using AgentFramework.Core;

namespace GenerationGame.LifeAgent
{
    /// <summary>
    /// The texts the residents' agent is made of, read from a content folder (Assets/StreamingAssets/LifeAgent): System.md (the system
    /// prompt), CLAUDE.md (the project's instructions, written into the project folder when it opens), skills/life.md (the life code's
    /// interface) and skills/town.md (how the town lives by it: what the program does with what is written), each with its name and
    /// description as front matter.
    /// </summary>
    public sealed class LifeAgentContent
    {
        public static readonly IReadOnlyList<string> SkillNames = new[] { "life", "town", "animals", "vehicles", "lives" };

        public string Root = "";
        public string SystemPrompt = "";
        public string ClaudeMd = "";
        public List<Skill> Skills = new List<Skill>();

        public static LifeAgentContent Load(string root)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                throw new DirectoryNotFoundException($"The residents' agent's content folder {root} does not exist.");
            string Text(string path)
            {
                string full = Path.Combine(root, path);
                if (!File.Exists(full))
                    throw new FileNotFoundException($"The residents' agent's content has no {path}.", full);
                return File.ReadAllText(full, Encoding.UTF8).Replace("\r\n", "\n");
            }
            var content = new LifeAgentContent { Root = Path.GetFullPath(root), SystemPrompt = Text("System.md"), ClaudeMd = Text("CLAUDE.md") };
            foreach (string name in SkillNames)
                content.Skills.Add(SkillFolder.Parse(Text($"skills/{name}.md"), name));
            return content;
        }

        /// <summary>The line that tells the model the language of the person it works for, at the end of its instructions.</summary>
        public static string LanguageLine(bool english) => $"The player's language is {(english ? "English" : "Chinese")}.";
    }
}
