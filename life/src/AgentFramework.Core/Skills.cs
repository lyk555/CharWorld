using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AgentFramework.Core
{
    public sealed class SkillArgument
    {
        public string Name = "";
        public string Description = "";
        public bool Required;
    }

    /// <summary>A file that comes with a skill; the model reads it with Read at skills/&lt;skill&gt;/&lt;path&gt;.</summary>
    public sealed class SkillResource
    {
        public string Path = "";
        public string Text = "";
    }

    /// <summary>
    /// A skill (Claude Code): the system prompt lists only its name and description; the model loads the instructions with the
    /// Skill tool when it needs them. "!{key}" in the instructions is filled in by ISessionHost.SkillValue at that moment.
    /// </summary>
    public sealed class Skill
    {
        public string Name = "";
        /// <summary>When to use the skill: what the model sees before loading it.</summary>
        public string Description = "";
        /// <summary>More on when to use it, listed after the description (the two cut at 1536 characters together).</summary>
        public string WhenToUse = "";
        /// <summary>Named arguments: $ARGUMENTS in the instructions is all of them, $&lt;name&gt; each.</summary>
        public List<SkillArgument> Arguments = new List<SkillArgument>();
        /// <summary>False: the model is not shown the skill (only the application loads it).</summary>
        public bool ModelInvocable = true;
        /// <summary>The instructions.</summary>
        public string Markdown = "";
        public List<SkillResource> Resources = new List<SkillResource>();

        const int MaxListing = 1536;

        /// <summary>What the skill list says of a skill: the description and when to use it, cut at 1536 characters.</summary>
        public string Listing()
        {
            string when = (WhenToUse ?? "").Trim();
            string text = when.Length == 0 ? Description : $"{Description} {when}";
            return text.Length <= MaxListing ? text : text.Substring(0, MaxListing);
        }
    }

    /// <summary>
    /// Skills kept as markdown files in a folder, as Claude Code keeps them: either &lt;folder&gt;/&lt;name&gt;.md, or
    /// &lt;folder&gt;/&lt;name&gt;/SKILL.md with the skill's other files beside it (its resources). A file may open with front
    /// matter between "---" lines: name, description, when_to_use, model_invocable (true/false), and arguments as
    /// "name: description" lines under "arguments:" (a name ending in "?" is optional). Without a name the file's is used.
    /// </summary>
    public static class SkillFolder
    {
        public static List<Skill> Load(string directory)
        {
            var skills = new List<Skill>();
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
                return skills;
            foreach (string file in Directory.GetFiles(directory, "*.md").OrderBy(f => f, StringComparer.Ordinal))
                skills.Add(Parse(File.ReadAllText(file, Encoding.UTF8), Path.GetFileNameWithoutExtension(file)));
            foreach (string folder in Directory.GetDirectories(directory).OrderBy(f => f, StringComparer.Ordinal))
            {
                string main = Path.Combine(folder, "SKILL.md");
                if (!File.Exists(main))
                    continue;
                var skill = Parse(File.ReadAllText(main, Encoding.UTF8), Path.GetFileName(folder));
                foreach (string resource in Directory.GetFiles(folder, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
                {
                    if (string.Equals(resource, main, StringComparison.OrdinalIgnoreCase))
                        continue;
                    skill.Resources.Add(new SkillResource
                    {
                        Path = resource.Substring(folder.Length).TrimStart('\\', '/').Replace('\\', '/'),
                        Text = File.ReadAllText(resource, Encoding.UTF8),
                    });
                }
                skills.Add(skill);
            }
            return skills;
        }

        /// <summary>A skill from the text of its markdown file; fallbackName when the front matter has no name.</summary>
        public static Skill Parse(string text, string fallbackName)
        {
            var skill = new Skill { Name = fallbackName ?? "" };
            text = (text ?? "").Replace("\r\n", "\n");
            if (text.StartsWith("﻿", StringComparison.Ordinal))
                text = text.Substring(1);
            if (!text.StartsWith("---\n", StringComparison.Ordinal))
            {
                skill.Markdown = text;
                return skill;
            }
            int end = text.IndexOf("\n---", 3, StringComparison.Ordinal);
            if (end < 0)
            {
                skill.Markdown = text;
                return skill;
            }
            string front = text.Substring(4, end - 4);
            int bodyStart = text.IndexOf('\n', end + 4);
            skill.Markdown = bodyStart < 0 ? "" : text.Substring(bodyStart + 1);
            bool inArguments = false;
            foreach (string raw in front.Split('\n'))
            {
                if (raw.Trim().Length == 0)
                    continue;
                bool indented = raw.StartsWith(" ", StringComparison.Ordinal) || raw.StartsWith("\t", StringComparison.Ordinal);
                string line = raw.Trim();
                if (indented && inArguments)
                {
                    if (line.StartsWith("- ", StringComparison.Ordinal))
                        line = line.Substring(2).Trim();
                    int c = line.IndexOf(':');
                    string argName = (c < 0 ? line : line.Substring(0, c)).Trim();
                    bool optional = argName.EndsWith("?", StringComparison.Ordinal);
                    skill.Arguments.Add(new SkillArgument
                    {
                        Name = optional ? argName.TrimEnd('?') : argName,
                        Description = c < 0 ? "" : Unquote(line.Substring(c + 1).Trim()),
                        Required = !optional,
                    });
                    continue;
                }
                inArguments = false;
                int colon = line.IndexOf(':');
                if (colon < 0)
                    continue;
                string key = line.Substring(0, colon).Trim().ToLowerInvariant();
                string value = Unquote(line.Substring(colon + 1).Trim());
                switch (key)
                {
                    case "name":
                        if (value.Length > 0)
                            skill.Name = value;
                        break;
                    case "description":
                        skill.Description = value;
                        break;
                    case "when_to_use":
                    case "when-to-use":
                        skill.WhenToUse = value;
                        break;
                    case "model_invocable":
                    case "model-invocable":
                        skill.ModelInvocable = !string.Equals(value, "false", StringComparison.OrdinalIgnoreCase);
                        break;
                    case "disable-model-invocation":
                        skill.ModelInvocable = !string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
                        break;
                    case "arguments":
                        inArguments = true;
                        break;
                }
            }
            return skill;
        }

        static string Unquote(string value)
        {
            if (value.Length >= 2 && ((value[0] == '"' && value[value.Length - 1] == '"') || (value[0] == '\'' && value[value.Length - 1] == '\'')))
                return value.Substring(1, value.Length - 2);
            return value;
        }
    }
}
