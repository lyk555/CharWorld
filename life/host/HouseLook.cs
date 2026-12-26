using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace CharWorld.Life
{
    /// <summary>
    /// What a house its owner puts up is like: as they said it was to be (LifeSite.What, from the referee's "build": "两层，钢架，外墙刷灰漆，
    /// 屋顶一块晒棚"), and what they said nothing of as the town around it is. The picture (engine/things.mjs house) and the cells
    /// (heat, fire) both go by it.
    /// </summary>
    sealed class HouseLook
    {
        /// <summary>wood, stone, brick or steel.</summary>
        public string Made = "wood";
        public int Floors = 1;
        /// <summary>A canopy on its roof; a shop's front beside its door.</summary>
        public bool Shade, Shop;
        /// <summary>The colour its walls are painted (null: as the town's are, or as what they are of).</summary>
        public double[] Paint;

        static readonly (string Made, string Words)[] Stuffs =
        {
            ("steel", @"钢|铁皮|铁板|金属|合金|铝|集装箱|舱体|舱板|\b(?:steel|(?:sheet|corrugated) iron|tin|metal|alloy|alumini?um|containers?)\b"), ("stone", @"石|\b(?:stones?|granite|limestone|marble)\b"),
            ("brick", @"砖|\bbricks?\b"), ("wood", @"木|竹|茅|草顶|\b(?:wood(?:en)?|timber(?:ed)?|planks?|logs?|bamboo|thatch(?:ed)?|clapboard)\b"),
        };

        static readonly Dictionary<char, double[]> Paints = new Dictionary<char, double[]>
        {
            ['灰'] = new[] { .46, .49, .54 }, ['白'] = new[] { .8, .81, .8 }, ['黑'] = new[] { .15, .16, .19 }, ['红'] = new[] { .62, .17, .15 }, ['蓝'] = new[] { .2, .36, .62 },
            ['绿'] = new[] { .2, .46, .33 }, ['黄'] = new[] { .78, .58, .2 }, ['粉'] = new[] { .8, .45, .55 }, ['紫'] = new[] { .42, .3, .62 }, ['橙'] = new[] { .8, .42, .14 },
        };
        static readonly Dictionary<string, char> Colours = new Dictionary<string, char>(StringComparer.OrdinalIgnoreCase)
        {
            ["grey"] = '灰', ["gray"] = '灰', ["white"] = '白', ["black"] = '黑', ["red"] = '红', ["blue"] = '蓝', ["green"] = '绿', ["yellow"] = '黄', ["pink"] = '粉', ["purple"] = '紫', ["orange"] = '橙',
        };

        /// <summary>As the words have it; lit: whether the town is one of steel and neon (Lit).</summary>
        public static HouseLook Of(string what, bool lit)
        {
            what = what ?? "";
            var look = new HouseLook { Made = lit ? "steel" : "wood" };
            int first = int.MaxValue;
            foreach (var (made, words) in Stuffs)
                if (Regex.Match(what, words, RegexOptions.IgnoreCase) is Match m && m.Success && m.Index < first)
                    (look.Made, first) = (made, m.Index);
            look.Floors = Has("三层", @"three[- ](?:store?y|storied|storeyed|floors?|storeys|stories)") ? 3 : Has("[两二]层|楼上|阁楼", @"two[- ](?:store?y|storied|storeyed|floors?|storeys|stories)|upstairs|upper (?:floor|store?y)|attic|loft") ? 2 : 1;
            look.Shade = Has("晒棚|凉棚|遮阳|雨棚|棚|露台|天台", "awnings?|canop(?:y|ies)|porch|veranda|terrace|roof deck|lean-to");
            look.Shop = Has("工坊|作坊|工作间|铺|店|摊|诊所|茶室|柜台", "workshops?|shops?|stores?|stalls?|clinic|surgery|tea ?(?:room|house)|counter|bakery|smithy|forge");
            if (Regex.Match(what, "([灰白黑红蓝绿黄粉紫橙])色?(漆|墙|板|的墙)") is Match p && p.Success)
                look.Paint = Paints[p.Groups[1].Value[0]];
            else if (Regex.Match(what, $@"\b({string.Join("|", Colours.Keys)})(?:[- ]painted|[- ]washed|(?: \w+)? (?:walls?|paint|boards?|clapboard|siding|plaster))\b|\bpainted (?:\w+ )?({string.Join("|", Colours.Keys)})\b", RegexOptions.IgnoreCase) is Match q && q.Success)
                look.Paint = Paints[Colours[q.Groups[1].Success ? q.Groups[1].Value : q.Groups[2].Value]];
            return look;

            bool Has(string chinese, string english) => Regex.IsMatch(what, $@"{chinese}|\b(?:{english})\b", RegexOptions.IgnoreCase);
        }

        /// <summary>A town of steel and neon: many of the materials its builder made for it give light of their own.</summary>
        public static bool Lit(string built)
        {
            try
            {
                using var r = new StreamReader(built);
                return JObject.Parse(r.ReadLine() ?? "{}")["MT"] is JObject made && made.Properties().Count(p => p.Value is JObject m && (double?)m["glow"] > 0) >= 6;
            }
            catch (Exception e) when (e is IOException || e is Newtonsoft.Json.JsonException)
            {
                return false;
            }
        }

        /// <summary>What its walls are to the cells.</summary>
        public string Matter => Made == "steel" ? "metal" : Made == "wood" ? "wood" : "stone";

        public string Key => $"{Made}{Floors}{(Shade ? "s" : "")}";

        public JObject Told()
        {
            var o = new JObject { ["made"] = Made, ["floors"] = Floors };
            if (Shade)
                o["shade"] = true;
            if (Shop)
                o["shop"] = true;
            if (Paint != null)
                o["paint"] = new JArray(Paint);
            return o;
        }
    }
}
