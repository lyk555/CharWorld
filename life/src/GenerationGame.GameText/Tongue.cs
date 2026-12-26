using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GenerationGame.Text
{
    /// <summary>
    /// The language of the world that is open: what happens in it, what people say, think and are asked to think, the names of what the program itself puts there.
    /// Each world has one, chosen when it is begun and kept beside it (the file "language": en or zh); one without the file is Chinese, as all were before there was a choice.
    /// Chinese stays written in the code and is itself the key; the English is in life/content/Tongue/en.json as {"中文": "English"}, so a Chinese world goes on word for word as it was.
    /// (A process has one world open, so there is one such language: Speak comes before anything else is touched.)
    ///
    /// The interface has a language of its own, which the player may change while the world is open (Show). What is only told to be read there and is kept nowhere (what can be done with a thing,
    /// how somebody is, the headings of a page) is put together in that one: using (Tongue.Shown()) { ... }. Whatever goes into the world or its story must not be made in there.
    /// <code>
    ///   Tongue.S("歇着")                        the words
    ///   Tongue.F($"{name}在{place}干活")        with something in them: the key is "{0}在{1}干活", and the English may put them in another order
    /// </code>
    /// In the English: {0} as it is, {0:0.#} in its own format, {0#coin|coins} the one word or the other by the number, {0~} with a or an before it, {0=} with the, {0^} with a capital, {0+} more than one of it, {1+0} as many of {1} as {0} says.
    /// life/words.mjs says what has no English yet.
    /// </summary>
    public static class Tongue
    {
        public const string FileName = "language";
        static readonly object Lock = new object();
        static Dictionary<string, string> _words = new Dictionary<string, string>();
        // The Chinese of the English, for what stands in an English world and is told in Chinese.
        static Dictionary<string, string> _back;
        static readonly HashSet<string> Missed = new HashSet<string>();

        static bool _world, _shown;
        [ThreadStatic] static int _showing;

        /// <summary>Whether what is said now is English: the world's language, or, within Shown, the interface's.</summary>
        public static bool English => _showing > 0 ? _shown : _world;

        /// <summary>What is said till it is disposed of (by this thread) is for the interface.</summary>
        public static Showing Shown() => new Showing(1);

        public struct Showing : IDisposable
        {
            int _n;
            internal Showing(int n) => _showing += _n = n;
            public void Dispose()
            {
                _showing -= _n;
                _n = 0;
            }
        }

        /// <summary>
        /// A name as the interface says it. What the program itself has a word for (a cup, a ship: they were named in the world's language when it was opened) is said in the interface's;
        /// anything else, the names people and places have, stays as it is.
        /// </summary>
        public static string Own(string text)
        {
            if (_showing == 0 || _shown == _world || string.IsNullOrEmpty(text))
                return text;
            return (_shown ? _words : _back ??= Back()).TryGetValue(text, out string said) ? said : text;
        }

        static Dictionary<string, string> Back()
        {
            var back = new Dictionary<string, string>();
            foreach (var p in _words)
                // (Only plain words: Will and Rose are people.)
                if (p.Value.Length > 0 && char.IsLower(p.Value[0]) && p.Value.IndexOf('{') < 0 && !back.ContainsKey(p.Value))
                    back[p.Value] = p.Key.Split('¦')[0];
            return back;
        }

        /// <summary>Told once of each of the words that have no English (they are said in Chinese then).</summary>
        public static Action<string> OnMissing;

        /// <summary>What the world in this folder is written in: "en", "zh", or "" where nobody has chosen. A region is in the language of its world.</summary>
        public static string Of(string world)
        {
            string whole = Path.GetFullPath(world).TrimEnd('/', '\\'), beside = Path.GetDirectoryName(whole);
            if (beside != null && Path.GetFileName(beside) == "regions")
                whole = Path.GetDirectoryName(beside);
            string file = Path.Combine(whole, FileName);
            return File.Exists(file) ? File.ReadAllText(file).Trim().ToLowerInvariant() : "";
        }

        /// <summary>The world, and with it the interface, from now on in this language; table: the English words (life/content/Tongue/en.json).</summary>
        public static void Speak(string language, string table)
        {
            _world = _shown = language == "en";
            _back = null;
            _words = _world ? Read(table) : new Dictionary<string, string>();
        }

        /// <summary>The interface from now on in this language, whatever the world's is.</summary>
        public static void Show(string language, string table)
        {
            if (language == "en" && _words.Count == 0)
                _words = Read(table);
            _shown = language == "en";
        }

        static Dictionary<string, string> Read(string table)
        {
            var words = new Dictionary<string, string>();
            using (var reader = new JsonTextReader(new StreamReader(table, Encoding.UTF8)) { DateParseHandling = DateParseHandling.None })
                foreach (var p in ((JObject)JToken.ReadFrom(reader)).Properties())
                    words[p.Name] = (string)p.Value;
            return words;
        }

        public static string S(string chinese) => English ? Find(chinese) : chinese;

        public static string F(FormattableString chinese) => English ? Put(Find(chinese.Format), With(chinese)) : Plain(chinese);

        /// <summary>The same words meaning two things: with a word for which it is, after them in the table ("车¦line").</summary>
        public static string S(string chinese, string sense) => English ? Find(chinese + "¦" + sense) : chinese;
        public static string F(FormattableString chinese, string sense) => English ? Put(Find(chinese.Format + "¦" + sense), With(chinese)) : Plain(chinese);

        static string Plain(FormattableString chinese) => _showing > 0 && _shown != _world ? Apart(string.Format(chinese.Format, With(chinese))) : chinese.ToString();

        // (An English name in a Chinese sentence stands a little apart: 跟 Mary Pike 说话.)
        static string Apart(string text) => Regex.Replace(text, @"(?<=[\u4e00-\u9fff])(?=[A-Za-z])|(?<=[A-Za-z.'’])(?=[\u4e00-\u9fff])", " ");

        // (The names in it, as the interface says them.)
        static object[] With(FormattableString words)
        {
            var with = words.GetArguments();
            if (_showing > 0 && _shown != _world)
                for (int i = 0; i < with.Length; ++i)
                    if (with[i] is string name)
                        with[i] = Own(name);
            return with;
        }

        /// <summary>Without the full stop at its end, to go on inside another sentence.</summary>
        public static string Bare(string text) => English ? text.EndsWith("..", StringComparison.Ordinal) ? text : text.TrimEnd('.', '。') : text.TrimEnd('。');

        /// <summary>No longer than so many letters of Chinese (three times that in English, and not in the middle of a word).</summary>
        public static string Cut(string text, int most, string end = "")
        {
            if (text.Length <= (English ? most *= 3 : most))
                return text;
            int at = English ? text.LastIndexOf(' ', most) : most;
            return text.Substring(0, at > most / 2 ? at : most) + end;
        }

        /// <summary>A sentence about the player, said to the player: 外乡人 (the stranger) is you.</summary>
        public static string You(string text, string player)
        {
            if (!English)
                return text.Replace("那个" + player, "你").Replace(player, "你");
            string who = @"\b" + Regex.Escape(player);
            text = Regex.Replace(text, who + @"(?:'s|’s)", "your", RegexOptions.IgnoreCase);
            foreach (var (one, many) in new[] { ("was", "were"), ("is", "are"), ("has", "have") })
                text = Regex.Replace(text, who + " " + one + @"\b", "you " + many, RegexOptions.IgnoreCase);
            return Regex.Replace(Regex.Replace(text, who + @"\b", "you", RegexOptions.IgnoreCase), @"(^|[.!?] )you", "$1You");
        }

        /// <summary>A sentence with somebody's name in it, said by that one: 我.</summary>
        public static string Me(string text, string name)
        {
            if (!English)
                return text.Replace(name, "我");
            if (name.Length == 0)
                return text;
            // (A name as it is written, or Will would be in every other sentence; "the stranger" also where a sentence begins.)
            var how = char.IsLower(name[0]) ? RegexOptions.IgnoreCase : RegexOptions.None;
            string who = @"(?<!\w)" + Regex.Escape(name), starts = @"(^|[.!?:;,—(“""] ?|\b(?:and|but|that|so|when|because|if|what|than) )" + Regex.Escape(name);
            text = Regex.Replace(text, who + @"(?:'s|’s)", "my", how);
            text = Regex.Replace(text, starts + @"(?= and \w)", "$1me", how);
            text = Regex.Replace(text, starts + @"(?= \w)", "$1I", how);
            text = Regex.Replace(text, who + @"(?!\w)", "me", how);
            text = Regex.Replace(text, @"\bI (has|is)\b", m => m.Groups[1].Value == "is" ? "I am" : "I have");
            return Regex.Replace(text, @"(^|[.!?] )(me|my)\b", m => m.Groups[1].Value + "M" + m.Groups[2].Value.Substring(1));
        }

        /// <summary>As a line of its own begins: with a capital, where there are any.</summary>
        public static string Line(string text) => English && text.Length > 0 && char.IsLower(text[0]) ? char.ToUpperInvariant(text[0]) + text.Substring(1) : text;

        static string Find(string chinese)
        {
            if (_words.TryGetValue(chinese, out string english))
                return english;
            lock (Lock)
                if (Missed.Add(chinese))
                    OnMissing?.Invoke(chinese);
            return chinese;
        }

        static string Put(string words, object[] with)
        {
            var to = new StringBuilder(words.Length + 32);
            for (int i = 0; i < words.Length; ++i)
            {
                char c = words[i];
                if ((c == '{' || c == '}') && i + 1 < words.Length && words[i + 1] == c)
                    ++i;
                else if (c == '{')
                {
                    int end = words.IndexOf('}', i), digits = i + 1;
                    while (digits < end && char.IsDigit(words[digits]))
                        ++digits;
                    var x = with[int.Parse(words.Substring(i + 1, digits - i - 1), CultureInfo.InvariantCulture)];
                    string how = words.Substring(digits, end - digits);
                    if (how.StartsWith("#", StringComparison.Ordinal))
                        to.Append(how.Substring(1).Split('|')[One(x) ? 0 : 1]);
                    else if (how == "~")
                        to.Append(A(x?.ToString() ?? "", "a"));
                    else if (how == "=")
                        to.Append(A(x?.ToString() ?? "", "the"));
                    else if (how == "^")
                        to.Append(Line(x?.ToString() ?? ""));
                    else if (how == "=^")
                        to.Append(Line(A(x?.ToString() ?? "", "the")));
                    else if (how == "+")
                        to.Append(Many(x));
                    else if (how.StartsWith("+", StringComparison.Ordinal))
                        to.Append(One(with[int.Parse(how.Substring(1), CultureInfo.InvariantCulture)]) ? x : Many(x));
                    else
                        to.AppendFormat(CultureInfo.CurrentCulture, "{0" + how + "}", x);
                    i = end;
                    continue;
                }
                to.Append(c);
            }
            // (A sentence that begins with whoever it is about: the stranger has no capital of their own.)
            return words.StartsWith("{", StringComparison.Ordinal) && !words.StartsWith("{{", StringComparison.Ordinal) && words.EndsWith(".", StringComparison.Ordinal) ? Line(to.ToString()) : to.ToString();
        }

        static bool Chinese(string x) => x.Length > 0 && x[x.Length - 1] >= '\u4e00' && x[x.Length - 1] <= '\u9fff';

        static string Many(object x) => x?.ToString() is string one && !Chinese(one) ? Names.Many(one) : x?.ToString() ?? "";

        static bool One(object x)
        {
            if (x is string s)
                return double.TryParse(s, NumberStyles.Float, CultureInfo.CurrentCulture, out double v) && v == 1;
            return x is IConvertible && Convert.ToDouble(x, CultureInfo.InvariantCulture) is double n && Math.Abs(n - 1) < 1e-9;
        }

        // "bread" stays bread: only what is counted is given with {0~}. A name (a Chinese one too), or what has its own word before it, is left alone.
        static string A(string x, string article) =>
            x.Length == 0 || char.IsUpper(x[0]) || Chinese(x) || Regex.IsMatch(x, @"^((a|an|the|some|my|your|their|\d+) |\S+('s|s') )") ? x : (article == "the" ? "the " : "aeiou".IndexOf(x[0]) >= 0 ? "an " : "a ") + x;
    }
}
