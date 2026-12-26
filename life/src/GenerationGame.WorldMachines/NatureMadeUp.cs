using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldMachines
{
    /// <summary>How a nature is to be made up.</summary>
    public sealed class NatureMadeUpOptions
    {
        /// <summary>Kinds of force of its own, and laws of its own (26 for 6: fewer and little grows; Docs/Machines_Plan_20261223.md 15.2).</summary>
        public int Kinds = 6, Laws = 26, Gifts = 3, Smelts = 4;
        /// <summary>The most a law gives of what it takes: 1 and nothing is had for nothing; over 1 there may be rings that give for ever.</summary>
        public double MostShare = 1;
        /// <summary>What fire, steam and engines do holds here as well (else only wheels, cranks and what drives them).</summary>
        public bool Fire = true;
        /// <summary>Of its own ends to be come by from what nature gives, at least so many; a seed that has fewer is made up again.</summary>
        public int Ends = 3;
    }

    /// <summary>
    /// A nature nobody has seen (Docs/Machines_Plan_20261223.md 4.4): out of a seed, some kinds of force of its own and laws that turn
    /// them, and the known ones, into one another, each in some stuff, some only at night or in the rain. The same seed, the same nature.
    /// </summary>
    public static class NatureMadeUp
    {
        static string Names => Tongue.English ? "ABCDEFGHIJKLMNOP" : "甲乙丙丁戊己庚辛壬癸子丑寅卯辰巳";
        static readonly NatureWhen[] Times = { NatureWhen.Night, NatureWhen.Night, NatureWhen.Day, NatureWhen.Rain, NatureWhen.Dry, NatureWhen.Cold, NatureWhen.Warm };
        /// <summary>What a made-up law may end in, besides what the known kinds go on to.</summary>
        static readonly string[] OwnEnds = { "lift", "lift", "light", "sound", "grow", "warm" };

        public static Nature World(long seed, NatureMadeUpOptions options = null)
        {
            options = options ?? new NatureMadeUpOptions();
            Nature last = null;
            for (int again = 0; again < 40; ++again)
            {
                last = Once(seed * 1000 + again, options);
                int ends = EndsOf(last).Count;
                if (ends >= options.Ends)
                {
                    if (again > 0)
                        last.Notes.Add($"made up {again + 1} times: before, too little of it could be come by");
                    return last;
                }
            }
            last.Notes.Add("little of it can be come by");
            return last;
        }

        static Nature Once(long seed, NatureMadeUpOptions o)
        {
            var dice = new NatureDice(seed);
            var n = NatureReal.Bare();
            NatureReal.Gifts(n);
            NatureReal.Handwork(n);
            if (o.Fire)
                NatureReal.Heat(n);
            var own = new List<string>();
            for (int i = 0; i < o.Kinds; ++i)
            {
                string id = "k" + (i + 1);
                own.Add(id);
                n.Kinds.Add(new NatureKind { Id = id, Name = Tongue.F($"{(i < Names.Length ? Names[i].ToString() : Tongue.F($"第{(i + 1)}"))}劲"), Level = Tongue.S("强弱"), Own = true });
            }
            var known = new[] { "push", "turn", "heat", "wind", "stream" };
            var stuffs = NatureStuff.Common().Select(s => s.Id).ToList();
            for (int i = 0; i < o.Gifts; ++i)
            {
                var stuff = n.Stuff(dice.Pick(stuffs));
                double each = dice.Times(.5, 20);
                var gift = new NatureGift
                {
                    Id = "g" + (i + 1), Kind = dice.Pick(own), Stuff = stuff.Id, Stands = 1 / each, Watts = 20000, Own = true, When = dice.Share() < .4 ? NatureWhen.Always : dice.Pick(Times),
                };
                gift.Name = Tongue.F($"放着的{stuff.Name}");
                n.Gifts.Add(gift);
            }
            var had = new HashSet<string>();
            for (int i = 0, tries = 0; i < o.Laws && tries < 1000; ++tries)
            {
                string takes = dice.Share() < .55 ? dice.Pick(own) : dice.Pick(known);
                double end = dice.Share();
                string gives = end < .4 ? dice.Pick(own) : end < .7 ? dice.Pick(new[] { "push", "turn", "heat" }) : dice.Pick(OwnEnds);
                if (takes == gives || !had.Add(takes + ">" + gives))
                    continue;
                ++i;
                var stuff = n.Stuff(dice.Pick(stuffs));
                var law = new NatureLaw
                {
                    Id = "m" + i, Takes = takes, Gives = gives, Of = new[] { stuff.Id }, Own = true,
                    When = dice.Share() < .5 ? NatureWhen.Always : dice.Pick(Times),
                    Share = gives == "lift" ? dice.Times(.5, 20) : dice.Between(.2, o.MostShare), Tight = dice.Between(0, .6), Most = dice.Times(5, 300), Shows = dice.Between(.3, 1),
                    GivesLevel = gives == "turn" ? dice.Times(5, 200) : gives == "push" ? dice.Times(5, 120) : gives == "heat" ? dice.Times(150, 1200) : 1,
                };
                if (takes == "wind")
                {
                    // (Whatever the wind does to it, it must stand in that much wind.)
                    double most = law.Most;
                    law.MassBy = at => Math.Max(at.Watts / most, 5 * at.Watts / (.6 * Math.Pow(Math.Max(1, at.Level), 3)));
                }
                if (dice.Share() < .2)
                {
                    law.Also = dice.Pick(own);
                    if (law.Also == takes || law.Also == gives)
                        law.Also = "";
                }
                law.Name = Tongue.F($"{stuff.Name}做的{n.Kind(takes).Name}变{n.Kind(gives).Name}");
                n.Laws.Add(law);
            }
            Smelts(n, new NatureDice(seed ^ 0x51AB), o);
            return n;
        }

        // What fire makes here as well as everywhere, and some of its own: two stuffs together, out of which comes one nobody knows.
        static void Smelts(Nature n, NatureDice dice, NatureMadeUpOptions o)
        {
            NatureReal.Smelts(n);
            var into = new[] { "stone", "clay", "sand", "copper", "iron", "glass", "ash", "copper_ore", "iron_ore", "coal", "lead", "tin" };
            for (int i = 1; i <= o.Smelts; ++i)
            {
                string a = dice.Pick(into), b = dice.Pick(into);
                var stuff = new NatureStuff
                {
                    Id = "x" + i, Name = Tongue.F($"怪料{i}"), Own = true, Like = dice.Pick(new[] { "iron", "copper", "stone", "wood" }), Density = dice.Times(300, 12000), Strength = dice.Times(5, 400), Gives = dice.Times(300, 2500), Hours = dice.Times(.3, 6),
                };
                n.Stuffs.Add(stuff);
                var takes = new List<KeyValuePair<string, double>> { new KeyValuePair<string, double>(a, 1) };
                if (b != a)
                    takes.Add(new KeyValuePair<string, double>(b, Math.Round(dice.Between(.1, 1), 2)));
                n.Smelts.Add(new NatureSmelt { Id = "s" + i, Name = Tongue.F($"烧出{stuff.Name}"), Takes = takes, Heat = Math.Round(dice.Between(500, 1350)), Gives = stuff.Id, Share = dice.Between(.2, .9), Shows = dice.Between(.2, 1), Own = true });
            }
        }

        /// <summary>The kinds that can be come by, starting from what nature gives.</summary>
        public static HashSet<string> Reached(Nature n)
        {
            var at = new HashSet<string>(n.Gifts.Select(g => g.Kind));
            for (bool more = true; more;)
            {
                more = false;
                foreach (var l in n.Laws)
                    if (at.Contains(l.Takes) && (l.Also.Length == 0 || at.Contains(l.Also)) && at.Add(l.Gives))
                        more = true;
            }
            return at;
        }

        /// <summary>The ends its own laws give that can be come by.</summary>
        public static List<string> EndsOf(Nature n)
        {
            var at = Reached(n);
            return n.Laws.Where(l => l.Own && n.Kind(l.Gives).Out && at.Contains(l.Takes) && (l.Also.Length == 0 || at.Contains(l.Also))).Select(l => l.Gives).Distinct().ToList();
        }

        public static string WhenWords(NatureWhen when) =>
            when == NatureWhen.Night ? Tongue.S("夜里") : when == NatureWhen.Day ? Tongue.S("白天") : when == NatureWhen.Rain ? Tongue.S("下雨时") : when == NatureWhen.Dry ? Tongue.S("晴天") : when == NatureWhen.Cold ? Tongue.S("冷天") : when == NatureWhen.Warm ? Tongue.S("热天") : "";

        /// <summary>A law in plain words (for the player who asks to see them, and for whoever tunes this; no resident is ever told).</summary>
        public static string Words(Nature n, NatureLaw l)
        {
            string of = string.Join(Tongue.S("、"), l.Of.Select(s => n.Stuff(s)?.Name ?? s)), also = l.Also.Length > 0 ? Tongue.F($"和{n.Kind(l.Also).Name}") : "";
            return Tongue.F($"{of}{WhenWords(l.When)}把{n.Kind(l.Takes).Name}{also}变成{n.Kind(l.Gives).Name}{(l.Gives == "lift" ? Tongue.F($"（一瓦托起 {l.Share:0.#} 牛）") : Tongue.F($"（变过去 {l.Share * 10:0.#} 成）"))}");
        }

        public static string Words(Nature n, NatureGift g) => Tongue.F($"{(n.Stuff(g.Stuff)?.Name ?? "")}{WhenWords(g.When)}自己放出{n.Kind(g.Kind).Name}（一公斤 {1 / g.Stands:0.#} 瓦）");
    }
}
