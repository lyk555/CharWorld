using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace GenerationGame.Text
{
    /// <summary>What the words of an English world say of its people, where the world goes by such words: who is married to whom by the reason of a tie, whose child somebody is, a family's name, a man or a woman. (For Chinese the same is in WorldLife, beside where it is used.)</summary>
    public static class Names
    {
        // Before a family's name (Mrs Reed, Captain Hale); before a given one (Old Tom, Aunt May).
        static readonly HashSet<string> Titles = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "mr", "mrs", "miss", "ms", "dr", "doctor", "doc", "captain", "cap'n", "sheriff", "marshal", "deputy", "judge", "mayor", "professor", "sergeant", "lieutenant", "colonel", "major", "general", "master", "madam", "madame", "widow", "lord", "lady", "sir", "reverend", "pastor", "parson" };
        static readonly HashSet<string> Fond = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "old", "young", "little", "big", "uncle", "aunt", "auntie", "granny", "grandma", "grandpa", "gran", "gramps", "father", "mother", "brother", "sister", "lucky", "one-eyed", "blind", "tall", "fat", "red", "black" };
        static readonly HashSet<string> Women = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "mrs", "miss", "ms", "madam", "madame", "widow", "lady", "aunt", "auntie", "granny", "grandma", "gran", "mother", "sister", "ma" };
        static readonly HashSet<string> Men = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "mr", "sir", "lord", "uncle", "grandpa", "gramps", "father", "brother", "pa" };

        static readonly Dictionary<string, string> Odd = new Dictionary<string, string>
        {
            ["wolf"] = "wolves", ["calf"] = "calves", ["knife"] = "knives", ["loaf"] = "loaves", ["mouse"] = "mice", ["goose"] = "geese", ["ox"] = "oxen", ["child"] = "children", ["man"] = "men", ["woman"] = "women",
            ["sheep"] = "sheep", ["fish"] = "fish", ["deer"] = "deer", ["cod"] = "cod", ["salmon"] = "salmon", ["trout"] = "trout", ["herring"] = "herring", ["elk"] = "elk", ["moose"] = "moose", ["bison"] = "bison",
        };

        /// <summary>More than one of it: wolf, wolves; what is said as many already stays.</summary>
        public static string Many(string one)
        {
            int at = one.LastIndexOf(' ') + 1;
            string first = one.Substring(0, at), last = one.Substring(at), low = last.ToLowerInvariant();
            if (last.Length < 2)
                return one;
            if (Odd.TryGetValue(low, out string odd))
                return first + odd;
            if (low.EndsWith("s", StringComparison.Ordinal) && !low.EndsWith("ss", StringComparison.Ordinal))
                return one;
            if (low.EndsWith("y", StringComparison.Ordinal) && "aeiou".IndexOf(low[low.Length - 2]) < 0)
                return one.Substring(0, one.Length - 1) + "ies";
            return one + (Regex.IsMatch(low, "(ss|x|z|ch|sh)$") ? "es" : "s");
        }

        static string[] Words(string name) => name.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim('.', ',', '"', '“', '”')).Where(w => w.Length > 0).ToArray();

        /// <summary>The name their family goes by ("Tom Reed", "Mrs Reed": Reed; "Tom", "Old Tom": "").</summary>
        public static string Family(string name)
        {
            var words = Words(name);
            if (words.Length < 2 || words.Any(w => w == "of" || w == "the"))
                return "";
            return words.Length == 2 && Fond.Contains(words[0]) || !char.IsUpper(words[words.Length - 1][0]) ? "" : words[words.Length - 1];
        }

        /// <summary>Whether somebody is spoken of in these words, by any one of their names.</summary>
        public static bool Named(string words, string name) =>
            Words(name).Any(w => w.Length > 2 && char.IsUpper(w[0]) && !Titles.Contains(w) && !Fond.Contains(w) && Regex.IsMatch(words, @"(?<!\w)" + Regex.Escape(w) + @"(?!\w)"));

        public static bool Has(string text, string words) => Regex.IsMatch(text, @"\b(?:" + words + @")\b", RegexOptions.IgnoreCase);

        public static bool Married(string why) => Has(why, "husband and wife|wife and husband|man and wife|married(?: couple)?|spouses?|(?:his|her|my|their) (?:wife|husband)") && !Has(why, "(?:not|un|never|once|was|were|used to be) ?married|former|late|ex-(?:wife|husband)");

        /// <summary>Whose parent, whose child, in the two letters the world knows them by (父女: a father and his daughter); null: not said.</summary>
        public static string Parent(string why)
        {
            var m = Regex.Match(why, @"\b(father|mother)\b[^.;]{0,12}\b(daughter|son)\b|\b(daughter|son)\b[^.;]{0,12}\b(father|mother)\b", RegexOptions.IgnoreCase);
            if (!m.Success || Has(why, "in-law|step\\w*|god\\w*|like (?:a|father|mother)|as if"))
                return null;
            bool father = Regex.IsMatch(m.Value, "father", RegexOptions.IgnoreCase), son = Regex.IsMatch(m.Value, @"\bson\b", RegexOptions.IgnoreCase);
            return (father ? "父" : "母") + (son ? "子" : "女");
        }

        public static bool Kin(string why) => Married(why) || Parent(why) != null || Has(why, "brothers?|sisters?|siblings?|cousins?|relatives?|kin|family|(?:grand)(?:father|mother|son|daughter|child|parent)s?|uncles?|aunts?|nephews?|nieces?") && !Has(why, "like (?:a |an )?(?:brothers?|sisters?|family|kin)|as good as family");

        /// <summary>A man or a woman: more than nought, a woman (LifeWorld.SexScore).</summary>
        public static double Sex(string name, string look, string about)
        {
            string first = Words(name).FirstOrDefault() ?? "";
            double score = Women.Contains(first) ? 4 : Men.Contains(first) ? -4 : 0;
            score += 2 * (Has(look, "women|lady|mother|daughter|maid|barmaid|seamstress|waitress|nun|lass") ? 1 : 0) - 2 * (Has(look, "man|men|father|son|lad|monk|priest|cowboy") ? 1 : 0);
            int she = Regex.Matches(about, @"\b(?:she|her|hers|herself)\b", RegexOptions.IgnoreCase).Count, he = Regex.Matches(about, @"\b(?:he|him|his|himself)\b", RegexOptions.IgnoreCase).Count;
            return score + (she > he ? 1 : he > she ? -1 : 0);
        }
    }
}
