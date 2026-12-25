using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AgentFramework.Model;
using Newtonsoft.Json.Linq;

namespace AgentFramework.Core
{
    /// <summary>
    /// Keeps the records of sessions, each session's in the order they came, and the images their messages show, so that a
    /// session can be taken up again (AgentSession.ResumeAsync). The session calls Append and PutImage as things happen and never
    /// waits for them: a store writes when it can, and a record it cannot keep is lost rather than allowed to stop the agent. An
    /// image is handed over before the first record that names it. Safe to call from any thread.
    /// </summary>
    public interface ISessionStore
    {
        void Append(string sessionId, JObject record);
        void PutImage(string sessionId, string imageId, byte[] bytes, string mimeType);
        /// <summary>Every record kept for the session, in order; null when there are none.</summary>
        Task<IReadOnlyList<JObject>> LoadAsync(string sessionId);
        /// <summary>An image a record named; null when it is no longer there.</summary>
        Task<byte[]> GetImageAsync(string sessionId, string imageId, string mimeType);
        /// <summary>Completes once everything handed over so far is written.</summary>
        Task FlushAsync();
    }

    /// <summary>Sessions kept in this process only (tests, a host that does not resume).</summary>
    public sealed class MemorySessionStore : ISessionStore
    {
        readonly object _lock = new object();
        readonly Dictionary<string, List<string>> _records = new Dictionary<string, List<string>>();
        readonly Dictionary<string, byte[]> _images = new Dictionary<string, byte[]>();

        public void Append(string sessionId, JObject record)
        {
            string line = Json.Write(record);
            lock (_lock)
            {
                if (!_records.TryGetValue(sessionId, out var list))
                    _records[sessionId] = list = new List<string>();
                list.Add(line);
            }
        }

        public void PutImage(string sessionId, string imageId, byte[] bytes, string mimeType)
        {
            lock (_lock)
                _images[sessionId + "/" + imageId] = bytes?.ToArray() ?? Array.Empty<byte>();
        }

        public bool RemoveImage(string sessionId, string imageId)
        {
            lock (_lock)
                return _images.Remove(sessionId + "/" + imageId);
        }

        public Task<IReadOnlyList<JObject>> LoadAsync(string sessionId)
        {
            lock (_lock)
                return Task.FromResult<IReadOnlyList<JObject>>(_records.TryGetValue(sessionId, out var list) && list.Count > 0
                    ? list.Select(Json.ParseObject).Where(r => r != null).ToList()
                    : null);
        }

        public Task<byte[]> GetImageAsync(string sessionId, string imageId, string mimeType)
        {
            lock (_lock)
                return Task.FromResult(_images.TryGetValue(sessionId + "/" + imageId, out var bytes) ? bytes : null);
        }

        public Task FlushAsync() => Task.CompletedTask;
    }

    /// <summary>
    /// Sessions kept in a folder:
    ///
    ///     &lt;root&gt;/&lt;session id&gt;.jsonl                    the records, one JSON object per line, appended
    ///     &lt;root&gt;/&lt;session id&gt;/images/&lt;image id&gt;.png    the images the records name
    ///
    /// Writes go through one ordered background queue, so serializing and writing never hold up the caller; LoadAsync and
    /// GetImageAsync wait for the writes before them. A line cut short (the process stopped while writing it) is skipped.
    /// </summary>
    public sealed class FileSessionStore : ISessionStore
    {
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        readonly object _lock = new object();
        Task _tail = Task.CompletedTask;

        public FileSessionStore(string root)
        {
            Root = Path.GetFullPath(root ?? throw new ArgumentNullException(nameof(root)));
        }

        public string Root { get; }

        /// <summary>A session id as a file name: characters a file system refuses become '_'.</summary>
        public static string FileName(string sessionId)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var name = new StringBuilder();
            foreach (char c in sessionId ?? "")
                name.Append(invalid.Contains(c) || c == '/' || c == '\\' ? '_' : c);
            return name.Length == 0 ? "_" : name.ToString();
        }

        public string RecordsPath(string sessionId) => Path.Combine(Root, FileName(sessionId) + ".jsonl");

        public string ImagePath(string sessionId, string imageId, string mimeType) =>
            Path.Combine(Root, FileName(sessionId), "images", FileName(imageId) + "." + Extension(mimeType));

        static string Extension(string mimeType)
        {
            switch (mimeType)
            {
                case "image/jpeg":
                    return "jpg";
                case "image/webp":
                    return "webp";
                case "image/gif":
                    return "gif";
                case "image/png":
                case "":
                case null:
                    return "png";
                default:
                    return "bin";
            }
        }

        void Enqueue(Action write)
        {
            lock (_lock)
                _tail = _tail.ContinueWith(_ =>
                {
                    try
                    {
                        write();
                    }
                    catch (Exception e)
                    {
                        AgentLog.Warning($"Could not keep a session record: {e.Message}");
                    }
                }, TaskScheduler.Default);
        }

        public void Append(string sessionId, JObject record)
        {
            string line = Json.Write(record) + "\n";
            string path = RecordsPath(sessionId);
            Enqueue(() =>
            {
                Directory.CreateDirectory(Root);
                File.AppendAllText(path, line, Utf8);
            });
        }

        public void PutImage(string sessionId, string imageId, byte[] bytes, string mimeType)
        {
            string path = ImagePath(sessionId, imageId, mimeType);
            byte[] copy = bytes?.ToArray() ?? Array.Empty<byte>();
            Enqueue(() =>
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, copy);
            });
        }

        public Task FlushAsync()
        {
            lock (_lock)
                return _tail;
        }

        public async Task<IReadOnlyList<JObject>> LoadAsync(string sessionId)
        {
            await FlushAsync().ConfigureAwait(false);
            string path = RecordsPath(sessionId);
            if (!File.Exists(path))
                return null;
            var records = new List<JObject>();
            foreach (string line in File.ReadAllLines(path, Utf8))
                if (line.Trim().Length > 0 && Json.ParseObject(line) is JObject record && record.Str("type") != null)
                    records.Add(record);
            return records.Count > 0 ? records : null;
        }

        public async Task<byte[]> GetImageAsync(string sessionId, string imageId, string mimeType)
        {
            await FlushAsync().ConfigureAwait(false);
            string path = ImagePath(sessionId, imageId, mimeType);
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }
    }

    public static class AgentLog
    {
        public static Action<string> OnError;
        public static Action<string> OnWarning;

        public static void Error(string message) => OnError?.Invoke("[AgentFramework.Core] " + message);
        public static void Warning(string message) => OnWarning?.Invoke("[AgentFramework.Core] " + message);
    }
}
