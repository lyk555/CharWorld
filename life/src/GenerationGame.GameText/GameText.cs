using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GenerationGame.Text
{
    public enum GameLanguage
    {
        Chinese,
        English,
    }

    /// <summary>
    /// The words the player and the author read, in the language chosen in the settings. Chinese stays written in the code and is
    /// itself the key; the English is in StreamingAssets/GameText/en/&lt;module&gt;.json as {"中文": "English"}, so nothing changes
    /// while the language is Chinese. Words meant for a model (prompts) and the story's own words do not go through here.
    /// <code>
    ///   GT.S("设置")                     the words now
    ///   GT.F("第 %d 章：%s", n, name)     printf; the English may reorder with %2$s
    ///   GT.P("%s个故事", n, amount)       for a count: the English is "%s story|%s stories", picked by n
    ///   GT.S("中", "size")               the same Chinese meaning two things: the table's key is "size|中"
    ///   GT.Key("字号")                   a literal that reaches GT.S later (a table of names)
    /// </code>
    /// What shows words that stay on screen listens to LanguageChanged. Tools/Check-GameText.py holds the code and the tables together.
    /// </summary>
    public static class GT
    {
        const char ContextMark = '|';
        static readonly object Lock = new object();
        static Dictionary<string, string> _english = new Dictionary<string, string>();
        static readonly HashSet<string> Warned = new HashSet<string>();
        static string _languageFile = "";
        static int _language = (int)GameLanguage.Chinese;
        // Async-local, not thread-local: a scope reaches the tasks and Parallel.For workers started inside it (the story checks run
        // in parallel and their problem texts must stay Chinese) and survives an await.
        static readonly AsyncLocal<int> ChineseScopes = new AsyncLocal<int>();

        /// <summary>After the language changed, for what holds words of its own. Called on the thread that changed it.</summary>
        public static event Action LanguageChanged;

        /// <summary>Where problems go (a table that cannot be read, a word with no English); the host sets it.</summary>
        public static Action<string> OnWarning;

        /// <summary>
        /// Reads the English tables in a folder and the language: the one forced (a command line's choice, which is then not
        /// kept), else the one kept in languageFile, else Chinese. An empty languageFile keeps nothing (unattended runs, tests).
        /// </summary>
        public static void Configure(string tablesFolder, string languageFile, GameLanguage? forced = null)
        {
            var english = new Dictionary<string, string>();
            if (!string.IsNullOrEmpty(tablesFolder) && Directory.Exists(tablesFolder))
            {
                var files = Directory.GetFiles(tablesFolder, "*.json");
                Array.Sort(files, StringComparer.Ordinal);
                foreach (string file in files)
                    ReadTable(file, english);
            }
            GameLanguage language = forced ?? GameLanguage.Chinese;
            if (forced == null && !string.IsNullOrEmpty(languageFile) && File.Exists(languageFile))
                language = LanguageFrom(File.ReadAllText(languageFile));
            lock (Lock)
            {
                _english = english;
                Warned.Clear();
                _languageFile = forced == null ? languageFile ?? "" : "";
            }
            Interlocked.Exchange(ref _language, (int)language);
        }

        static GameLanguage LanguageFrom(string name) =>
            string.Equals(name.Trim(), "en", StringComparison.OrdinalIgnoreCase) ? GameLanguage.English : GameLanguage.Chinese;

        static void ReadTable(string path, Dictionary<string, string> english)
        {
            JObject json;
            try
            {
                using (var reader = new JsonTextReader(new StreamReader(path, Encoding.UTF8)) { DateParseHandling = DateParseHandling.None })
                    json = JToken.ReadFrom(reader) as JObject;
            }
            catch (Exception e) when (e is IOException || e is JsonException)
            {
                json = null;
            }
            if (json == null)
            {
                OnWarning?.Invoke($"Cannot read {path}");
                return;
            }
            foreach (var entry in json.Properties())
            {
                if (entry.Value.Type != JTokenType.String)
                    continue;
                string value = (string)entry.Value, source = SourceOf(entry.Name);
                // A translation that takes other arguments than its Chinese could not be printed: it stays Chinese. (A count's
                // English has a form for one and one for more, each with the arguments.)
                bool same = true;
                foreach (string form in value.Split('|'))
                    same &= Printf.Signature(source) == Printf.Signature(form);
                if (!same)
                {
                    OnWarning?.Invoke($"{path}: the arguments differ: {entry.Name} -> {value}");
                    continue;
                }
                english[entry.Name] = value;
            }
        }

        static string SourceOf(string key)
        {
            int mark = key.IndexOf(ContextMark);
            return mark >= 0 ? key.Substring(mark + 1) : key;
        }

        public static GameLanguage Language => ChineseScopes.Value > 0 ? GameLanguage.Chinese : (GameLanguage)Volatile.Read(ref _language);

        public static bool IsEnglish => Language == GameLanguage.English;

        /// <summary>Chosen, kept for the next start (unless Configure was given none or a forced language) and applied at once.</summary>
        public static void SetLanguage(GameLanguage language)
        {
            if ((int)language == Interlocked.Exchange(ref _language, (int)language))
                return;
            string file;
            lock (Lock)
                file = _languageFile;
            if (file.Length > 0)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file)));
                File.WriteAllText(file, language == GameLanguage.English ? "en" : "zh");
            }
            LanguageChanged?.Invoke();
        }

        /// <summary>
        /// While one lives, in this flow of work (and the tasks it starts), the words come out in Chinese whatever the language: for code that says the same
        /// thing to the screen and to a model, whose prompts stay as written.
        /// </summary>
        public struct ChineseScope : IDisposable
        {
            bool _open;

            public static ChineseScope Begin()
            {
                ++ChineseScopes.Value;
                return new ChineseScope { _open = true };
            }

            public void Dispose()
            {
                if (!_open)
                    return;
                _open = false;
                --ChineseScopes.Value;
            }
        }

        /// <summary>How wide words are, in halves of a Chinese character: for a limit that should mean the same in either language.</summary>
        public static int Width(string words)
        {
            int width = 0;
            foreach (char c in words ?? "")
                width += c >= 0x2E80 ? 2 : 1;
            return width;
        }

        /// <summary>A literal that reaches GT.S later; the checker looks for its English.</summary>
        public static string Key(string chinese) => chinese;

        static string KeyOf(string chinese, string context) => context != null ? context + ContextMark + chinese : chinese;

        public static string S(string chinese, string context = null)
        {
            if (!IsEnglish)
                return chinese;
            string key = KeyOf(chinese, context);
            lock (Lock)
            {
                if (_english.TryGetValue(key, out string found))
                    return found;
                if (!Warned.Add(key))
                    return chinese;
            }
            OnWarning?.Invoke("No English for: " + key);
            return chinese;
        }

        /// <summary>printf with the table's words; the arguments are words (strings), whole numbers or reals.</summary>
        public static string F(string chinese, params object[] args) => Format(S(chinese), args);

        /// <summary>Like F, for a count: the English "one|more" form is picked by count.</summary>
        public static string P(string chinese, long count, params object[] args)
        {
            string pattern = S(chinese);
            int bar = pattern.IndexOf('|');
            if (bar < 0)
                return Format(pattern, args);
            return Format(count == 1 ? pattern.Substring(0, bar) : pattern.Substring(bar + 1), args);
        }

        static bool IsWhole(object value) =>
            value is sbyte || value is byte || value is short || value is ushort || value is int || value is uint || value is long ||
            value is ulong || value is Enum || value is char;

        static long WholeOf(object value) => value is char c ? c : value is ulong u ? unchecked((long)u) : Convert.ToInt64(value);

        /// <summary>printf of a format known only now.</summary>
        public static string Format(string pattern, params object[] args)
        {
            args = args ?? Array.Empty<object>();
            var specs = Printf.Specs(pattern);
            var output = new StringBuilder();
            int copied = 0, next = 0;
            // "%%" outside a conversion is one "%".
            void Literal(int from, int to) => output.Append(pattern.Substring(from, to - from).Replace("%%", "%"));
            foreach (var spec in specs)
            {
                Literal(copied, spec.Start);
                copied = spec.End;
                int at = spec.Position >= 0 ? spec.Position : next++;
                if (at < 0 || at >= args.Length)
                    continue;
                object arg = args[at];
                bool real = arg is float || arg is double || arg is decimal;
                bool realConversion = "feEgG".IndexOf(spec.Conversion) >= 0;
                if (real)
                    output.Append(realConversion
                        ? Printf.Real(Convert.ToDouble(arg), spec.Flags, spec.Conversion)
                        : Printf.Plain(Convert.ToDouble(arg)));
                else if (IsWhole(arg))
                {
                    long whole = WholeOf(arg);
                    if (realConversion)
                        output.Append(Printf.Real(whole, spec.Flags, spec.Conversion));
                    else if (spec.Conversion == 's')
                        output.Append(whole.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    else if (spec.Conversion == 'c')
                        output.Append((char)whole);
                    else
                        output.Append(Printf.Whole(whole, spec.Flags, spec.Conversion));
                }
                else
                {
                    string words = arg?.ToString() ?? "";
                    output.Append(spec.Flags.Length == 0 ? words : Printf.Words(words, spec.Flags));
                }
            }
            Literal(copied, pattern.Length);
            return output.ToString();
        }
    }
}
