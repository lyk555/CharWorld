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
            ("steel", "钢|铁皮|铁板|金属|合金|铝|集装箱|舱体|舱板"), ("stone", "石"), ("brick", "砖"), ("wood", "木|竹|茅|草顶"),
        };

        static readonly Dictionary<char, double[]> Paints = new Dictionary<char, double[]>
        {
            ['灰'] = new[] { .46, .49, .54 }, ['白'] = new[] { .8, .81, .8 }, ['黑'] = new[] { .15, .16, .19 }, ['红'] = new[] { .62, .17, .15 }, ['蓝'] = new[] { .2, .36, .62 },
            ['绿'] = new[] { .2, .46, .33 }, ['黄'] = new[] { .78, .58, .2 }, ['粉'] = new[] { .8, .45, .55 }, ['紫'] = new[] { .42, .3, .62 }, ['橙'] = new[] { .8, .42, .14 },
        };

        /// <summary>As the words have it; lit: whether the town is one of steel and neon (Lit).</summary>
        public static HouseLook Of(string what, bool lit)
        {
            what = what ?? "";
            var look = new HouseLook { Made = lit ? "steel" : "wood" };
            int first = int.MaxValue;
            foreach (var (made, words) in Stuffs)
                if (Regex.Match(what, words) is Match m && m.Success && m.Index < first)
                    (look.Made, first) = (made, m.Index);
            look.Floors = Regex.IsMatch(what, "三层") ? 3 : Regex.IsMatch(what, "[两二]层|楼上|阁楼") ? 2 : 1;
            look.Shade = Regex.IsMatch(what, "晒棚|凉棚|遮阳|雨棚|棚|露台|天台");
            look.Shop = Regex.IsMatch(what, "工坊|作坊|工作间|铺|店|摊|诊所|茶室|柜台");
            if (Regex.Match(what, "([灰白黑红蓝绿黄粉紫橙])色?(漆|墙|板|的墙)") is Match p && p.Success)
                look.Paint = Paints[p.Groups[1].Value[0]];
            return look;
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
