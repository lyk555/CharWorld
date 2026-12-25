using System;
using System.Collections.Generic;
using System.Linq;

namespace GenerationGame.WorldMachines
{
    /// <summary>Nature and machines in words, and machines out of words: parts by their ids, from what drives them to the work.</summary>
    public static class NatureWords
    {
        /// <summary>What a stuff nothing is built of is called (what is built of has its name in its row; what is known by no name, its id).</summary>
        public static string Plain(string stuff)
        {
            switch (stuff)
            {
                case "coke": return "焦炭";
                case "charcoal": return "木炭";
                case "coal": return "煤";
                case "lime": return "石灰";
                case "limestone": return "石灰石";
                case "salt": return "盐";
                case "brine": return "盐水";
                case "ash": return "灰";
                case "sand": return "沙子";
                case "clay": return "黏土";
                case "glass": return "玻璃";
                case "ceramic": return "陶";
                case "brick": return "砖";
                default: return stuff;
            }
        }

        public static string When(NatureWhen when)
        {
            var words = new List<string>();
            foreach (NatureWhen one in new[] { NatureWhen.Night, NatureWhen.Day, NatureWhen.Rain, NatureWhen.Dry, NatureWhen.Cold, NatureWhen.Warm })
                if ((when & one) != 0)
                    words.Add(NatureMadeUp.WhenWords(one));
            return string.Join("、", words);
        }

        /// <summary>What someone sees who sees a law happen: the thing itself, no numbers and no reasons.</summary>
        public static string Sight(Nature n, NatureLaw l)
        {
            if (l.Sight.Length > 0)
                return l.Sight;
            string of = string.Join("或", l.Of.Select(s => n.Stuff(s)?.Name ?? s)), much = l.Gives == "lift" ? l.Share > 5 ? "，轻得很明显" : "，轻了一点" : l.Share > .7 ? "，差不多全变过去" : l.Share > .4 ? "，变过去一半上下" : "，只变过去一点";
            return of + When(l.When) + "碰着" + n.Kind(l.Takes).Name + (l.Also.Length > 0 ? "，再加上" + n.Kind(l.Also).Name : "") + "，就" + Into(n, l.Gives) + much;
        }

        static string Into(Nature n, string kind)
        {
            switch (kind)
            {
                case "push": return "往外顶";
                case "turn": return "自己转起来";
                case "heat": return "发烫";
                case "lift": return "变轻、往上浮";
                case "light": return "发亮";
                case "sound": return "响";
                case "grow": return "催得旁边的草木长得快";
                case "warm": return "把一屋子烘暖";
                default: return "冒出一种" + n.Kind(kind).Name;
            }
        }

        public static string Sight(Nature n, NatureGift g) => (n.Stuff(g.Stuff)?.Name ?? g.Name) + When(g.When) + "放着不动，自己就冒出一种" + n.Kind(g.Kind).Name;

        /// <summary>
        /// A chain of parts out of words: what drives it, then a law's id for each part on from there; a law that takes a second kind has
        /// what brings that after a plus, its own parts parted by slashes: "m5+g2/m3". Null, saying why, where it does not go together.
        /// </summary>
        public static MachinePart Chain(Nature n, string drive, IEnumerable<string> parts, out string why)
        {
            why = "";
            var gift = n.Gift(drive);
            if (gift == null)
            {
                why = $"nothing here is driven by \"{drive}\"; there are {string.Join(", ", n.Gifts.Select(g => g.Id + " " + g.Name))}";
                return null;
            }
            var part = new MachinePart(gift);
            foreach (string word in parts)
            {
                int plus = word.IndexOf('+');
                string id = plus < 0 ? word : word.Substring(0, plus);
                var law = n.Law(id);
                if (law == null)
                    why = $"no part \"{id}\"";
                else if (law.Takes != part.Gives)
                    why = $"\"{id}\" is driven by {law.Takes}, and what comes to it is {part.Gives}";
                if (why.Length > 0)
                {
                    why += $"; what {part.Gives} drives: " + string.Join(", ", n.Laws.Where(l => l.Takes == part.Gives && !l.Own).Select(l => $"{l.Id} (gives {l.Gives})"));
                    return null;
                }
                MachinePart also = null;
                if (plus >= 0)
                {
                    var words = word.Substring(plus + 1).Split('/');
                    also = Chain(n, words[0], words.Skip(1), out why);
                    if (also == null)
                        return null;
                }
                if (law.Also.Length > 0 != (also != null) || also != null && also.Gives != law.Also)
                {
                    why = law.Also.Length > 0 ? $"\"{id}\" takes {law.Also} as well: write \"{id}+\" and what brings it, its parts parted by /" : $"\"{id}\" takes nothing more";
                    return null;
                }
                part = new MachinePart(law, part, also);
            }
            return part;
        }

        /// <summary>The words Chain reads: what drives it, and its parts.</summary>
        public static List<string> Words(MachinePart part)
        {
            var list = new List<string>();
            for (; part != null; part = part.From)
                list.Insert(0, part.Gift != null ? part.Gift.Id : part.Law.Id + (part.Also == null ? "" : "+" + string.Join("/", Words(part.Also))));
            return list;
        }
    }
}
