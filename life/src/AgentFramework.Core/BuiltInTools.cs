using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using AgentFramework.Model;
using Newtonsoft.Json.Linq;

namespace AgentFramework.Core
{
    /// <summary>What a session has seen of its project folder: for read-before-edit, and for what comes back after a compaction.</summary>
    public sealed class FileTracker
    {
        readonly object _lock = new object();
        readonly Dictionary<string, string> _seen = new Dictionary<string, string>();
        readonly List<string> _recent = new List<string>();
        readonly HashSet<string> _edited = new HashSet<string>();

        public void NoteRead(string path, string version)
        {
            lock (_lock)
            {
                _seen[path] = version;
                _recent.Remove(path);
                _recent.Add(path);
            }
        }

        public void NoteEdit(string path, string version)
        {
            lock (_lock)
            {
                _seen[path] = version;
                _recent.Remove(path);
                _recent.Add(path);
                _edited.Add(path);
            }
        }

        /// <summary>The version of a file as the agent last saw it; null when it has not.</summary>
        public string SeenVersion(string path)
        {
            lock (_lock)
                return _seen.TryGetValue(path, out var v) ? v : null;
        }

        /// <summary>Files read or edited, the most recent last.</summary>
        public IReadOnlyList<string> RecentlyUsed
        {
            get
            {
                lock (_lock)
                    return _recent.ToList();
            }
        }

        public bool WasEdited(string path)
        {
            lock (_lock)
                return _edited.Contains(path);
        }

        public IReadOnlyList<string> Edited
        {
            get
            {
                lock (_lock)
                    return _edited.OrderBy(p => p, StringComparer.Ordinal).ToList();
            }
        }

        /// <summary>Forgets what was seen (after a compaction only the files given back count as read).</summary>
        public void ForgetSeen()
        {
            lock (_lock)
                _seen.Clear();
        }
    }

    /// <summary>
    /// The framework's own file and task tools, whose names, descriptions, schemas and result shapes the prompts and skills
    /// written for them rely on. The file tools work on the session's project folder; Write and Edit follow Claude Code's
    /// rule that a file is changed only as the agent last saw it.
    /// </summary>
    public static class BuiltInTools
    {
        /// <summary>A file's version: changes whenever its text does.</summary>
        public static string VersionOf(string text)
        {
            uint hash = 0x811c9dc5;
            foreach (char c in text ?? "")
            {
                hash ^= c;
                hash = unchecked(hash * 0x01000193);
            }
            return $"{(text ?? "").Length}:{hash:x}";
        }

        /// <summary>Why the agent may not change a file now, or null: it has not read it, or the file changed since.</summary>
        public static string CheckSeen(FileTracker files, bool requireRead, string path, string currentVersion)
        {
            string seen = files.SeenVersion(path);
            if (seen == null && requireRead)
                return $"You have not read {path}; read it before changing it.";
            if (seen != null && seen != currentVersion)
                return $"{path} changed since you read it; read it again before changing it.";
            return null;
        }

        /// <summary>Replaces oldText in content: exactly one match unless all. Null with the error set when it cannot.</summary>
        public static string ReplaceText(string path, string content, string oldText, string newText, bool all, out int replacements,
            out string error)
        {
            replacements = 0;
            error = null;
            if (string.IsNullOrEmpty(oldText))
            {
                error = "The text to replace is empty.";
                return null;
            }
            if (oldText == newText)
            {
                error = "The new text is the same as the old; there is nothing to change.";
                return null;
            }
            int matches = 0;
            for (int at = content.IndexOf(oldText, StringComparison.Ordinal); at >= 0; at = content.IndexOf(oldText, at + oldText.Length, StringComparison.Ordinal))
                ++matches;
            if (matches == 0)
            {
                error = $"{path} does not contain the text to replace; read its current text.";
                return null;
            }
            if (matches > 1 && !all)
            {
                error = $"The text to replace occurs {matches} times in {path}; give more surrounding text so it occurs once, or set replace_all.";
                return null;
            }
            replacements = all ? matches : 1;
            return content.Replace(oldText, newText ?? "");
        }

        /// <summary>The tools' wildcard match: * is any run of characters (slashes too), ? any one; case-sensitive, the whole path.</summary>
        public static bool MatchesWildcard(string path, string pattern)
        {
            string source = Regex.Escape(pattern ?? "").Replace("\\*", ".*").Replace("\\?", ".");
            return Regex.IsMatch(path ?? "", "^" + source + "$", RegexOptions.Singleline);
        }

        static ToolSpec Spec(string name, string description, string schema, bool readOnly, bool concurrencySafe) => new ToolSpec
        {
            Name = name,
            Description = description,
            InputSchemaJson = schema,
            ReadOnly = readOnly,
            ConcurrencySafe = concurrencySafe,
        };

        static ToolOutcome NoWorkspace() => ToolOutcome.Fail("This agent has no workspace.", false);

        static string Str(JObject args, string name) => args.Str(name);

        static ToolOutcome WriteThrough(ToolContext context, string path, string content, JObject result)
        {
            string held = context.Session.ClaimForWrite(path);
            if (held != null)
                return ToolOutcome.Fail(held);
            if (!context.Files.WriteText(path, content, out string error))
                return ToolOutcome.Fail("The write failed." + (string.IsNullOrEmpty(error) ? "" : " " + error));
            context.Session.FileTracker.NoteEdit(path, VersionOf(content));
            return ToolOutcome.Ok(result);
        }

        public const string ReadSchema =
            "{\"type\":\"object\",\"properties\":{\"file_path\":{\"type\":\"string\",\"description\":\"The file to read.\"}," +
            "\"offset\":{\"type\":\"integer\",\"description\":\"The line to start from (1-based).\"}," +
            "\"limit\":{\"type\":\"integer\",\"description\":\"How many lines to read (default 2000).\"}},\"required\":[\"file_path\"]}";

        static readonly ITool Read = new FunctionTool(
            Spec("Read", "Reads a file of the workspace, with line numbers. Use offset and limit to read a long file in parts.", ReadSchema, true, true),
            (args, context) =>
            {
                var session = context.Session;
                string filePath = Str(args, "file_path");
                // A skill's file (skills/<skill>/<path>) and a result kept as a session file (outputs/<call>.txt) are read as they
                // are; they are not part of the workspace.
                string content = session.ReadSkillResource(filePath, out string skillError) ?? session.ReadSavedOutput(filePath);
                if (content == null)
                {
                    if (skillError != null)
                        return ToolOutcome.Fail(skillError);
                    string path = ProjectPaths.Normalize(filePath);
                    string text = path != null && context.Files != null ? context.Files.ReadText(path) : null;
                    if (text == null)
                        return ToolOutcome.Fail($"{filePath} does not exist.");
                    content = text;
                    session.FileTracker.NoteRead(path, VersionOf(text));
                }
                string[] lines = content.Split('\n');
                int first = Math.Max(1, args.TryInt("offset", out int offset) ? offset : 0);
                int count = args.TryInt("limit", out int limitArg) && limitArg > 0 ? limitArg : 2000;
                // Read pages within the agent's limit on tool results rather than being kept as a file itself.
                int limit = session.ToolOutputLimit(context.Call.Name);
                int budget = limit > 0 ? Math.Max(limit - 256, 256) : int.MaxValue;
                var numbered = new StringBuilder();
                int last = Math.Min(lines.Length, first - 1 + count);
                for (int line = first; line <= last; ++line)
                {
                    string text = $"{line,6}\t{lines[line - 1].Replace("\r", "")}\n";
                    if (numbered.Length + text.Length > budget)
                    {
                        if (numbered.Length == 0)
                            numbered.Append(text.Substring(0, budget)).Append("[line cut short]\n");
                        last = Math.Max(first, line - 1);
                        break;
                    }
                    numbered.Append(text);
                }
                var result = new JObject { ["file_path"] = filePath, ["content"] = numbered.ToString(), ["total_lines"] = lines.Length };
                if (last < lines.Length)
                    result["next_offset"] = last + 1;
                return ToolOutcome.Ok(result);
            });

        static readonly ITool Write = new FunctionTool(
            Spec("Write", "Writes a whole file of the workspace. An existing file must be read first.",
                "{\"type\":\"object\",\"properties\":{\"file_path\":{\"type\":\"string\",\"description\":\"The file to write.\"}," +
                "\"content\":{\"type\":\"string\",\"description\":\"The complete new content.\"}},\"required\":[\"file_path\",\"content\"]}",
                false, false),
            (args, context) =>
            {
                if (context.Files == null)
                    return NoWorkspace();
                string filePath = Str(args, "file_path");
                string path = ProjectPaths.Normalize(filePath);
                if (path == null)
                    return ToolOutcome.Fail($"{filePath} is not a file of the workspace.");
                string current = context.Files.ReadText(path);
                if (current != null)
                {
                    string refused = CheckSeen(context.Session.FileTracker, context.Session.Definition.Source.RequireReadBeforeEdit, path, VersionOf(current));
                    if (refused != null)
                        return ToolOutcome.Fail(refused);
                }
                return WriteThrough(context, path, Str(args, "content") ?? "", new JObject { ["file_path"] = filePath, ["created"] = current == null });
            });

        static readonly ITool Edit = new FunctionTool(
            Spec("Edit",
                "Replaces exact text in a file of the workspace. old_string must match exactly one place unless replace_all is set. The file must be read first.",
                "{\"type\":\"object\",\"properties\":{\"file_path\":{\"type\":\"string\",\"description\":\"The file to change.\"}," +
                "\"old_string\":{\"type\":\"string\",\"description\":\"The exact text to replace.\"}," +
                "\"new_string\":{\"type\":\"string\",\"description\":\"The text to put in its place.\"}," +
                "\"replace_all\":{\"type\":\"boolean\",\"description\":\"Replace every occurrence.\"}},\"required\":[\"file_path\",\"old_string\",\"new_string\"]}",
                false, false),
            (args, context) =>
            {
                if (context.Files == null)
                    return NoWorkspace();
                string filePath = Str(args, "file_path");
                string path = ProjectPaths.Normalize(filePath);
                if (path == null)
                    return ToolOutcome.Fail($"{filePath} is not a file of the workspace.");
                string current = context.Files.ReadText(path);
                if (current == null)
                    return ToolOutcome.Fail($"{filePath} does not exist.");
                string refused = CheckSeen(context.Session.FileTracker, context.Session.Definition.Source.RequireReadBeforeEdit, path, VersionOf(current));
                if (refused != null)
                    return ToolOutcome.Fail(refused);
                bool all = args["replace_all"] is JValue v && v.Type == JTokenType.Boolean && (bool)v;
                string replaced = ReplaceText(filePath, current, Str(args, "old_string"), Str(args, "new_string"), all, out int count, out string error);
                if (replaced == null)
                    return ToolOutcome.Fail(error);
                return WriteThrough(context, path, replaced, new JObject { ["file_path"] = filePath, ["replacements"] = count });
            });

        static readonly ITool Glob = new FunctionTool(
            Spec("Glob", "Lists the workspace's files whose path matches a pattern (* and ? wildcards).",
                "{\"type\":\"object\",\"properties\":{\"pattern\":{\"type\":\"string\",\"description\":\"For example modules/*.lua\"}},\"required\":[\"pattern\"]}",
                true, true),
            async (args, context) =>
            {
                if (context.Files == null)
                    return NoWorkspace();
                string pattern = Str(args, "pattern") ?? "";
                var files = context.Files;
                var paths = await Task.Run(() => files.ListFiles().Where(p => pattern.Length == 0 || MatchesWildcard(p, pattern)).ToList());
                return ToolOutcome.Ok(new JObject { ["files"] = new JArray(paths) });
            });

        const int MaxGrepMatches = 200;

        static readonly ITool Grep = new FunctionTool(
            Spec("Grep", "Searches the workspace's files for a regular expression; returns path:line: text for each match.",
                "{\"type\":\"object\",\"properties\":{\"pattern\":{\"type\":\"string\",\"description\":\"The regular expression.\"}," +
                "\"glob\":{\"type\":\"string\",\"description\":\"Only files whose path matches this pattern.\"}," +
                "\"case_insensitive\":{\"type\":\"boolean\"}},\"required\":[\"pattern\"]}",
                true, true),
            async (args, context) =>
            {
                // A glob under outputs/ searches the results kept as session files instead of the workspace.
                string glob = Str(args, "glob") ?? "";
                bool saved = glob.StartsWith("outputs/", StringComparison.Ordinal);
                var files = context.Files;
                if (!saved && files == null)
                    return NoWorkspace();
                Regex pattern;
                try
                {
                    bool insensitive = args["case_insensitive"] is JValue v && v.Type == JTokenType.Boolean && (bool)v;
                    pattern = new Regex(Str(args, "pattern") ?? "", insensitive ? RegexOptions.IgnoreCase : RegexOptions.None);
                }
                catch (ArgumentException e)
                {
                    return ToolOutcome.Fail($"The pattern is not a regular expression: {e.Message}");
                }
                Dictionary<string, string> kept = saved ? context.Session.SavedOutputs() : null;
                var matches = await Task.Run(() =>
                {
                    var found = new List<string>();
                    var paths = (saved ? kept.Keys.ToList() : files.ListFiles().ToList()).OrderBy(p => p, StringComparer.Ordinal);
                    foreach (string path in paths)
                    {
                        if (found.Count >= MaxGrepMatches)
                            break;
                        if (glob.Length > 0 && !MatchesWildcard(path, glob))
                            continue;
                        string content = saved ? kept[path] : files.ReadText(path);
                        if (content == null)
                            continue;
                        string[] lines = content.Split('\n');
                        for (int line = 0; line < lines.Length && found.Count < MaxGrepMatches; ++line)
                            if (pattern.IsMatch(lines[line]))
                                found.Add($"{path}:{line + 1}: {lines[line].TrimEnd()}");
                    }
                    return found;
                });
                return ToolOutcome.Ok(new JObject { ["matches"] = new JArray(matches), ["truncated"] = matches.Count >= MaxGrepMatches });
            });

        static JObject TaskJson(AgentTask task) => new JObject
        {
            ["id"] = task.Id,
            ["subject"] = task.Subject,
            ["description"] = task.Description,
            ["status"] = AgentTask.StatusName(task.Status),
        };

        static readonly ITool TaskCreate = new FunctionTool(
            Spec("TaskCreate", "Adds a task to your task list. Keep the list current as you work.",
                "{\"type\":\"object\",\"properties\":{\"subject\":{\"type\":\"string\"},\"description\":{\"type\":\"string\"}},\"required\":[\"subject\"]}",
                true, false),
            (args, context) => ToolOutcome.Ok(TaskJson(context.Session.AddTask(Str(args, "subject"), Str(args, "description") ?? ""))));

        static readonly ITool TaskUpdate = new FunctionTool(
            Spec("TaskUpdate", "Changes a task: its status (pending, in_progress, completed), subject or description.",
                "{\"type\":\"object\",\"properties\":{\"task_id\":{\"type\":\"string\"},\"status\":{\"type\":\"string\",\"enum\":[\"pending\",\"in_progress\",\"completed\"]}," +
                "\"subject\":{\"type\":\"string\"},\"description\":{\"type\":\"string\"}},\"required\":[\"task_id\"]}",
                true, false),
            (args, context) =>
            {
                string id = Str(args, "task_id");
                var task = context.Session.FindTask(id);
                if (task == null)
                    return ToolOutcome.Fail($"There is no task {id}.");
                string statusName = Str(args, "status");
                if (!string.IsNullOrEmpty(statusName))
                {
                    if (!AgentTask.TryParseStatus(statusName, out var status))
                        return ToolOutcome.Fail("status is pending, in_progress or completed.");
                    task.Status = status;
                }
                if (!string.IsNullOrEmpty(Str(args, "subject")))
                    task.Subject = Str(args, "subject");
                if (!string.IsNullOrEmpty(Str(args, "description")))
                    task.Description = Str(args, "description");
                context.Session.NotifyTasksChanged();
                return ToolOutcome.Ok(TaskJson(task));
            });

        static readonly ITool TaskList = new FunctionTool(
            Spec("TaskList", "Lists your tasks.", "{\"type\":\"object\",\"properties\":{}}", true, false),
            (args, context) => ToolOutcome.Ok(new JObject { ["tasks"] = new JArray(context.Session.TasksInternal.Select(TaskJson)) }));

        static readonly ITool TaskGet = new FunctionTool(
            Spec("TaskGet", "Reads one task.", "{\"type\":\"object\",\"properties\":{\"task_id\":{\"type\":\"string\"}},\"required\":[\"task_id\"]}", true, false),
            (args, context) =>
            {
                var task = context.Session.FindTask(Str(args, "task_id"));
                return task != null ? ToolOutcome.Ok(TaskJson(task)) : ToolOutcome.Fail($"There is no task {Str(args, "task_id")}.");
            });

        static readonly Dictionary<string, ITool> ByName = new Dictionary<string, ITool>
        {
            ["Read"] = Read,
            ["Write"] = Write,
            ["Edit"] = Edit,
            ["Glob"] = Glob,
            ["Grep"] = Grep,
            ["TaskCreate"] = TaskCreate,
            ["TaskUpdate"] = TaskUpdate,
            ["TaskList"] = TaskList,
            ["TaskGet"] = TaskGet,
        };

        /// <summary>One of the framework's file and task tools by name; null for any other name.</summary>
        public static ITool Get(string name) => name != null && ByName.TryGetValue(name, out var tool) ? tool : null;

        internal static JObject TaskToJson(AgentTask task) => TaskJson(task);
    }
}
