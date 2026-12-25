using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// The town's code kept as it is at a moment, to go back to when a request of the god's is taken back (Docs/GodChat_Plan_20261218.md
    /// 4): life.lua and the people's and kinds' code in the scene's life folder, and the residents' agent's own files (its copy of
    /// life.lua, its notes), and whom the god put in, sent away or changed (placed.lua), and the world's own rules (rules.json, rules.lua). Not what is the world's or the program's
    /// (played.json, the state, the thoughts): what has happened stays. The world takes the code as it is again (LifeWorld.TakeTown).
    /// </summary>
    public static class LifeKept
    {
        const string LifePart = "life", AgentPart = "agent";

        static readonly string[] Files = { LifeCode.FileName, LifeCode.PlacedName, LifeRules.FileName, LifeRules.CodeName };
        static readonly string[] LifeFolders = { LifeCode.PeopleFolder, "kinds", "player" };

        // The code files of a life folder, by their paths in it.
        static IEnumerable<string> CodeOf(string lifeFolder)
        {
            foreach (string file in Files)
                if (File.Exists(Path.Combine(lifeFolder, file)))
                    yield return file;
            foreach (string part in LifeFolders)
                foreach (string file in Under(Path.Combine(lifeFolder, part)))
                    yield return Path.Combine(part, file);
        }

        static IEnumerable<string> Under(string folder) => Directory.Exists(folder)
            ? Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(f => f.Substring(folder.Length).TrimStart('\\', '/')).OrderBy(f => f, StringComparer.Ordinal)
            : Enumerable.Empty<string>();

        static void Copy(string from, string to)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            File.Copy(from, to, true);
        }

        static bool Same(string a, string b) => File.Exists(a) && File.Exists(b) && new FileInfo(a).Length == new FileInfo(b).Length && File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(b));

        /// <summary>Keeps the code as it is now in a folder (made anew).</summary>
        public static void Keep(string lifeFolder, string agentFolder, string to)
        {
            if (Directory.Exists(to))
                Directory.Delete(to, true);
            Directory.CreateDirectory(to);
            foreach (string file in CodeOf(lifeFolder))
                Copy(Path.Combine(lifeFolder, file), Path.Combine(to, LifePart, file));
            foreach (string file in Under(agentFolder))
                Copy(Path.Combine(agentFolder, file), Path.Combine(to, AgentPart, file));
        }

        /// <summary>Whether the town's code is as it was kept (what has been added since counts; the agent's own notes do not).</summary>
        public static bool Unchanged(string lifeFolder, string kept)
        {
            string was = Path.Combine(kept, LifePart);
            return CodeOf(lifeFolder).SequenceEqual(CodeOf(was)) && CodeOf(was).All(file => Same(Path.Combine(lifeFolder, file), Path.Combine(was, file)));
        }

        /// <summary>
        /// Puts the code back as it was kept. The folder of someone made since stays (nobody in life.lua is made from it then: should
        /// they be asked for again in the same words, they are there).
        /// </summary>
        public static void Restore(string lifeFolder, string agentFolder, string kept)
        {
            string was = Path.Combine(kept, LifePart), agent = Path.Combine(kept, AgentPart);
            foreach (string file in CodeOf(was))
                if (!Same(Path.Combine(lifeFolder, file), Path.Combine(was, file)))
                    Copy(Path.Combine(was, file), Path.Combine(lifeFolder, file));
            foreach (string file in Files)
                if (!File.Exists(Path.Combine(was, file)))
                    File.Delete(Path.Combine(lifeFolder, file));
            // A look asked for since and not made yet is not asked for any more.
            foreach (string file in CodeOf(lifeFolder).Where(f => Path.GetFileName(f) == LifeMaking.AskedFile && !File.Exists(Path.Combine(was, f))).ToList())
                File.Delete(Path.Combine(lifeFolder, file));
            if (Directory.Exists(agentFolder))
                foreach (string file in Under(agentFolder).ToList())
                    if (!File.Exists(Path.Combine(agent, file)))
                        File.Delete(Path.Combine(agentFolder, file));
            foreach (string file in Under(agent))
                Copy(Path.Combine(agent, file), Path.Combine(agentFolder, file));
        }
    }
}
