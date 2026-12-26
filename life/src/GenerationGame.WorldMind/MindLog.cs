using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldMind
{
    /// <summary>
    /// One time a mind was asked (Docs/SocialSim_Architecture_20261204.md 9): what kind, whose, which night; the question's key (a hash
    /// of all of it) and the key of its shared text (kept once, not with every thought); the person's own text; the answer, or why
    /// there is none; the model; what it cost. Reused: answered from an earlier record, not asked.
    /// </summary>
    public sealed class MindThought
    {
        public string Kind = "", Who = "", Key = "", SystemKey = "", User = "", Answer = "", Error = "", Model = "";
        public int Day;
        public long In, Cached, Out;
        public double Seconds;
        [JsonIgnore] public bool Reused;
    }

    /// <summary>
    /// Every thought, kept (principle four): a question asked again word for word is answered from the record, so a town lived again
    /// asks nothing it asked before, and lives the same. Written to a folder as thoughts.jsonl (one thought a line) and systems.jsonl
    /// (each shared text once). Also counts what was not asked and why, for the cost table (16, first risk).
    /// </summary>
    public sealed class MindLog
    {
        public const string ThoughtsFile = "thoughts.jsonl", SystemsFile = "systems.jsonl";

        readonly object _lock = new object();
        readonly Dictionary<string, MindThought> _byKey = new Dictionary<string, MindThought>(StringComparer.Ordinal);
        readonly Dictionary<string, string> _systems = new Dictionary<string, string>(StringComparer.Ordinal);
        /// <summary>Every thought of this run, in the order they were taken (asked or reused).</summary>
        public readonly List<MindThought> Thoughts = new List<MindThought>();
        /// <summary>Nights someone was not asked, by why (quiet: nothing happened and nothing on their mind).</summary>
        public readonly SortedDictionary<string, int> Skipped = new SortedDictionary<string, int>(StringComparer.Ordinal);

        /// <summary>Thoughts taken so far (asked or reused; from any thread).</summary>
        public int Count
        {
            get
            {
                lock (_lock)
                    return Thoughts.Count;
            }
        }

        public static string KeyOf(string text)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
                return string.Concat(hash.Take(12).Select(b => b.ToString("x2")));
            }
        }

        public static string KeyOf(MindAsk ask) => KeyOf(ask.Kind + "\u0001" + ask.System + "\u0001" + ask.User);

        /// <summary>An earlier answer to exactly this question, if there is one that worked.</summary>
        public bool TryReuse(MindAsk ask, out MindThought thought)
        {
            lock (_lock)
            {
                if (_byKey.TryGetValue(KeyOf(ask), out var old) && old.Error.Length == 0)
                {
                    thought = new MindThought { Kind = old.Kind, Who = old.Who, Day = old.Day, Key = old.Key, SystemKey = old.SystemKey, User = old.User, Answer = old.Answer, Model = old.Model, Reused = true };
                    Thoughts.Add(thought);
                    return true;
                }
            }
            thought = null;
            return false;
        }

        /// <summary>The answer that worked to exactly this question, if there is one, without counting it as taken.</summary>
        public bool TryFind(MindAsk ask, out MindThought thought)
        {
            lock (_lock)
                return _byKey.TryGetValue(KeyOf(ask), out thought) && thought.Error.Length == 0;
        }

        public MindThought Add(MindAsk ask, MindReply reply)
        {
            var thought = new MindThought
            {
                Kind = ask.Kind, Who = ask.Who, Day = ask.Day, Key = KeyOf(ask), SystemKey = KeyOf(ask.System), User = ask.User,
                Answer = reply.Text, Error = reply.Error, Model = reply.Model, In = reply.InputTokens, Cached = reply.CachedTokens, Out = reply.OutputTokens, Seconds = reply.Seconds,
                Reused = reply.Reused,
            };
            lock (_lock)
            {
                _systems[thought.SystemKey] = ask.System;
                if (thought.Error.Length == 0)
                    _byKey[thought.Key] = thought;
                Thoughts.Add(thought);
            }
            return thought;
        }

        public void Skip(string why)
        {
            lock (_lock)
                Skipped[why] = Skipped.TryGetValue(why, out int n) ? n + 1 : 1;
        }

        /// <summary>The thoughts kept in a folder (none when it has none): what a run there will not ask again.</summary>
        public static MindLog Load(string folder)
        {
            var log = new MindLog();
            string thoughts = Path.Combine(folder, ThoughtsFile), systems = Path.Combine(folder, SystemsFile);
            foreach (var o in Lines<JObject>(systems))
                log._systems[(string)o["key"]] = (string)o["text"];
            foreach (var t in Lines<MindThought>(thoughts))
                if (t.Error.Length == 0 && log._systems.TryGetValue(t.SystemKey, out var system))
                    log._byKey[KeyOf(t.Kind + "\u0001" + system + "\u0001" + t.User)] = t;
            return log;
        }

        // What was cut short with the program, or is nothing but zeros because the computer failed, is passed over: it is asked again.
        static IEnumerable<T> Lines<T>(string file) where T : class
        {
            if (File.Exists(file))
                foreach (string line in File.ReadAllLines(file, Encoding.UTF8).Where(l => l.Trim().Length > 0))
                {
                    T o = null;
                    try
                    {
                        o = JsonConvert.DeserializeObject<T>(line);
                    }
                    catch (JsonException)
                    {
                    }
                    if (o != null)
                        yield return o;
                }
        }

        readonly HashSet<string> _writtenSystems = new HashSet<string>(StringComparer.Ordinal);
        int _written;

        /// <summary>Adds what was asked since the last time to the folder's files (cheap: nothing already there is written again), so an answer
        /// that was paid for is not lost when the program is ended. Not mixed with Save on the same folder.</summary>
        public void Append(string folder)
        {
            List<string> thoughts, systems;
            lock (_lock)
            {
                var fresh = Thoughts.Skip(_written).Where(t => !t.Reused && t.Error.Length == 0).ToList();
                _written = Thoughts.Count;
                if (fresh.Count == 0)
                    return;
                thoughts = fresh.Select(t => JsonConvert.SerializeObject(t, Formatting.None)).ToList();
                systems = fresh.Select(t => t.SystemKey).Distinct().Where(k => _writtenSystems.Add(k)).Select(k => new JObject { ["key"] = k, ["text"] = _systems[k] }.ToString(Formatting.None)).ToList();
            }
            Directory.CreateDirectory(folder);
            File.AppendAllLines(Path.Combine(folder, SystemsFile), systems, new UTF8Encoding(false));
            File.AppendAllLines(Path.Combine(folder, ThoughtsFile), thoughts, new UTF8Encoding(false));
        }

        /// <summary>The newest thoughts kept in a folder, at most so many (older ones are only of days that are over); its files are cut down to them when they had grown well past it.</summary>
        public static MindLog Newest(string folder, int most)
        {
            string thoughts = Path.Combine(folder, ThoughtsFile);
            if (File.Exists(thoughts))
            {
                var lines = File.ReadAllLines(thoughts, Encoding.UTF8);
                // (The last line may have been cut short with the program.)
                bool Whole(string l)
                {
                    try
                    {
                        JObject.Parse(l);
                        return true;
                    }
                    catch (JsonException)
                    {
                        return false;
                    }
                }
                bool cut = lines.Length > 0 && !Whole(lines[lines.Length - 1]);
                if (cut || lines.Length > most * 2)
                    File.WriteAllLines(thoughts, (cut ? lines.Take(lines.Length - 1) : lines).Skip(lines.Length > most * 2 ? lines.Length - most : 0), new UTF8Encoding(false));
            }
            var log = Load(folder);
            foreach (string k in log._systems.Keys)
                log._writtenSystems.Add(k);
            return log;
        }

        /// <summary>Writes every thought this log holds (earlier runs' and this one's, each once) to the folder.</summary>
        public void Save(string folder)
        {
            Directory.CreateDirectory(folder);
            lock (_lock)
            {
                var all = _byKey.Values.Concat(Thoughts.Where(t => !t.Reused && t.Error.Length > 0)).ToList();
                File.WriteAllLines(Path.Combine(folder, ThoughtsFile), all.Select(t => JsonConvert.SerializeObject(t, Formatting.None)), new UTF8Encoding(false));
                File.WriteAllLines(Path.Combine(folder, SystemsFile),
                    _systems.Where(kv => all.Any(t => t.SystemKey == kv.Key)).Select(kv => new JObject { ["key"] = kv.Key, ["text"] = kv.Value }.ToString(Formatting.None)), new UTF8Encoding(false));
            }
        }

        /// <summary>The cost table (16, first risk): by kind, how many asked, reused, failed; tokens in (cached of them) and out; time.</summary>
        public string CostTable()
        {
            var text = new StringBuilder();
            text.Append("问模型（按种类）：\n");
            text.Append("  种类        问了  复用  失败   输入 token（其中缓存）   输出 token   平均秒\n");
            lock (_lock)
            {
                foreach (var kind in Thoughts.Select(t => t.Kind).Distinct().OrderBy(k => k, StringComparer.Ordinal))
                {
                    var asked = Thoughts.Where(t => t.Kind == kind && !t.Reused).ToList();
                    int reused = Thoughts.Count(t => t.Kind == kind && t.Reused);
                    text.AppendFormat(CultureInfo.InvariantCulture, "  {0,-10} {1,5} {2,5} {3,5} {4,10} ({5,10}) {6,12} {7,9:0.0}\n", kind, asked.Count, reused, asked.Count(t => t.Error.Length > 0),
                        asked.Sum(t => t.In), asked.Sum(t => t.Cached), asked.Sum(t => t.Out), asked.Count == 0 ? 0 : asked.Average(t => t.Seconds));
                }
                if (Skipped.Count > 0)
                    text.Append("没问的：").Append(string.Join("，", Skipped.Select(kv => kv.Key + " " + kv.Value + " 次"))).Append('\n');
            }
            return text.ToString();
        }
    }
}
