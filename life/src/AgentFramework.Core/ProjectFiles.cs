using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AgentFramework.Core
{
    /// <summary>
    /// The project folder the file tools work on. Paths are relative, with forward slashes ("modules/wall.lua"); a path that
    /// would leave the folder is refused. Implementations must be safe to call from any thread.
    /// </summary>
    public interface IProjectFiles
    {
        /// <summary>The text of a file; null when there is none.</summary>
        string ReadText(string path);

        /// <summary>Writes the whole file, making its folders; false (with why) when it cannot.</summary>
        bool WriteText(string path, string text, out string error);

        /// <summary>Every file of the folder, relative paths, sorted.</summary>
        IReadOnlyList<string> ListFiles();
    }

    public static class ProjectPaths
    {
        /// <summary>The path as the project folder names it ("a/b.txt"), or null when it is not one (empty, rooted, or leaving the folder).</summary>
        public static string Normalize(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;
            string p = path.Trim().Replace('\\', '/');
            if (p.StartsWith("/", StringComparison.Ordinal) || p.Contains(":") || p.Contains("\0"))
                return null;
            var parts = new List<string>();
            foreach (string segment in p.Split('/'))
            {
                if (segment.Length == 0 || segment == ".")
                    continue;
                if (segment == "..")
                {
                    if (parts.Count == 0)
                        return null;
                    parts.RemoveAt(parts.Count - 1);
                    continue;
                }
                parts.Add(segment);
            }
            return parts.Count == 0 ? null : string.Join("/", parts);
        }
    }

    /// <summary>A project folder on disk. Text is read and written as UTF-8 without a byte order mark.</summary>
    public sealed class DiskProjectFiles : IProjectFiles
    {
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        public DiskProjectFiles(string root)
        {
            Root = Path.GetFullPath(root ?? throw new ArgumentNullException(nameof(root)));
        }

        public string Root { get; }

        /// <summary>The file on disk for a project path; null when the path is not one of the folder.</summary>
        public string FullPath(string path)
        {
            string normal = ProjectPaths.Normalize(path);
            if (normal == null)
                return null;
            string full = Path.GetFullPath(Path.Combine(Root, normal.Replace('/', Path.DirectorySeparatorChar)));
            string rootWithSeparator = Root.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                ? Root
                : Root + Path.DirectorySeparatorChar;
            return full.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase) ? full : null;
        }

        public string ReadText(string path)
        {
            string full = FullPath(path);
            try
            {
                return full != null && File.Exists(full) ? File.ReadAllText(full, Utf8) : null;
            }
            catch (IOException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }

        public bool WriteText(string path, string text, out string error)
        {
            error = "";
            string full = FullPath(path);
            if (full == null)
            {
                error = $"{path} is not a file of the workspace.";
                return false;
            }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                File.WriteAllText(full, text ?? "", Utf8);
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                error = e.Message;
                return false;
            }
        }

        public IReadOnlyList<string> ListFiles()
        {
            if (!Directory.Exists(Root))
                return Array.Empty<string>();
            return Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories)
                .Select(f => f.Substring(Root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Replace('\\', '/'))
                .OrderBy(f => f, StringComparer.Ordinal)
                .ToList();
        }
    }

    /// <summary>A project folder in memory (tests, previews).</summary>
    public sealed class MemoryProjectFiles : IProjectFiles
    {
        readonly object _lock = new object();
        readonly SortedDictionary<string, string> _files = new SortedDictionary<string, string>(StringComparer.Ordinal);

        public MemoryProjectFiles(IDictionary<string, string> files = null)
        {
            foreach (var pair in files ?? new Dictionary<string, string>())
                WriteText(pair.Key, pair.Value, out _);
        }

        public string ReadText(string path)
        {
            string normal = ProjectPaths.Normalize(path);
            lock (_lock)
                return normal != null && _files.TryGetValue(normal, out var text) ? text : null;
        }

        public bool WriteText(string path, string text, out string error)
        {
            error = "";
            string normal = ProjectPaths.Normalize(path);
            if (normal == null)
            {
                error = $"{path} is not a file of the workspace.";
                return false;
            }
            lock (_lock)
                _files[normal] = text ?? "";
            return true;
        }

        public bool Remove(string path)
        {
            string normal = ProjectPaths.Normalize(path);
            lock (_lock)
                return normal != null && _files.Remove(normal);
        }

        public IReadOnlyList<string> ListFiles()
        {
            lock (_lock)
                return _files.Keys.ToList();
        }
    }
}
