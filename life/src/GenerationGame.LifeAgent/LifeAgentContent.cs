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

        /// <summary>The line that tells the model what language to write in, at the end of its instructions: the world's. (A Chinese world is spoken of and written in Chinese; the examples of the skills are Chinese too, so an English one has to be said at length.)</summary>
        public static string LanguageLine(bool english) => !english ? "The player's language is Chinese." :
            "This world is in English, whatever language the player writes in. Everything you put into it is in English: names of people (such as fit its place and time, never pinyin), places, trades, goods, animals, boats, machines and illnesses, what people do, want, know and say, what there is between them, and the names of the children to be born (life.names). " +
            "The Chinese in the examples of the skills only shows where words go: write English there, and say who is whose in plain English words, which the town goes by (\"husband and wife\", \"father and son\", \"mother and daughter\", \"brothers\", \"sisters\"). Names that already stand in the built place are kept letter for letter. Answer the player in the language they write in.";
    }
}
