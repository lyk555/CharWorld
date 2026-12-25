using System;
using System.Collections.Generic;
using System.Linq;

namespace GenerationGame.WorldMachines
{
    /// <summary>
    /// A world's nature (Docs/Machines_Plan_20261223.md 4): its kinds of force, its laws, what it gives by itself, its stuffs. It is that
    /// world's own data; the real one (NatureReal) is only what a world gets that says nothing.
    /// </summary>
    public sealed class Nature
    {
        public readonly List<NatureKind> Kinds = new List<NatureKind>();
        public readonly List<NatureLaw> Laws = new List<NatureLaw>();
        public readonly List<NatureGift> Gifts = new List<NatureGift>();
        public readonly List<NatureStuff> Stuffs = new List<NatureStuff>();
        /// <summary>What fire makes of what is put in it.</summary>
        public readonly List<NatureSmelt> Smelts = new List<NatureSmelt>();
        /// <summary>What was put right while it was made, for whoever wrote it.</summary>
        public readonly List<string> Notes = new List<string>();

        public NatureKind Kind(string id) => Kinds.FirstOrDefault(k => k.Id == id);
        public NatureLaw Law(string id) => Laws.FirstOrDefault(l => l.Id == id);
        public NatureGift Gift(string id) => Gifts.FirstOrDefault(g => g.Id == id);
        public NatureSmelt Smelt(string id) => Smelts.FirstOrDefault(s => s.Id == id);
        public NatureStuff Stuff(string id) => Stuffs.FirstOrDefault(s => s.Id == id);

        /// <summary>The share of the time all of these hold together (each by itself, but night is never day).</summary>
        public static double Time(NatureWhen when)
        {
            bool Both(NatureWhen a) => (when & a) == a;
            if (Both(NatureWhen.Night | NatureWhen.Day) || Both(NatureWhen.Rain | NatureWhen.Dry) || Both(NatureWhen.Cold | NatureWhen.Warm))
                return 0;
            double t = 1;
            if ((when & (NatureWhen.Night | NatureWhen.Day)) != 0)
                t *= .5;
            if ((when & NatureWhen.Rain) != 0)
                t *= .25;
            if ((when & NatureWhen.Dry) != 0)
                t *= .75;
            if ((when & NatureWhen.Cold) != 0)
                t *= .3;
            if ((when & NatureWhen.Warm) != 0)
                t *= .4;
            return t;
        }

        /// <summary>
        /// A ring of laws that gives back more than went in (4.5), the laws in order; empty: there is none. What one gets off each law at
        /// its best counts, and of a law that takes two kinds what it gives for both of them together, so a ring said to be one may still
        /// not pay for the parts it takes.
        /// </summary>
        public List<NatureLaw> Ring()
        {
            var ids = Kinds.Where(k => !k.Out).Select(k => k.Id).ToList();
            var best = ids.ToDictionary(k => k, k => 0.0);
            var by = new Dictionary<string, NatureLaw>();
            string turned = null;
            for (int round = 0; round <= ids.Count; ++round)
            {
                turned = null;
                foreach (var law in Laws)
                {
                    double share = BestShare(law);
                    if (share <= 0 || !best.ContainsKey(law.Takes) || !best.ContainsKey(law.Gives) || law.Also.Length > 0)
                        continue;
                    double v = best[law.Takes] + Math.Log(share);
                    if (v > best[law.Gives] + 1e-9)
                    {
                        best[law.Gives] = v;
                        by[law.Gives] = law;
                        turned = law.Gives;
                    }
                }
                if (turned == null)
                    return new List<NatureLaw>();
            }
            // Back far enough to be on the ring itself, then once round.
            string at = turned;
            for (int i = 0; i < ids.Count; ++i)
                at = by[at].Takes;
            var ring = new List<NatureLaw>();
            string from = at;
            do
            {
                ring.Insert(0, by[at]);
                at = by[at].Takes;
            }
            while (at != from && ring.Count <= ids.Count);
            return ring;
        }

        /// <summary>The most of what comes in that ever comes out of a part of this law, made as well as can be.</summary>
        public static double BestShare(NatureLaw law)
        {
            if (law.ShareBy == null)
                return law.Share;
            double best = 0;
            foreach (double level in new[] { .1, .5, 1, 2, 5, 10, 20, 50, 200, 1000, 1500 })
                best = Math.Max(best, law.ShareBy(new NatureAt { Watts = 1000, Level = level, Chosen = level, Fit = 1 }));
            return best;
        }
    }

    /// <summary>One row of what fire does (Docs/Machines_Plan_20261223.md 6.2): these together, so hot, turn into that.</summary>
    public sealed class NatureSmelt
    {
        public string Id = "", Name = "", Gives = "";
        /// <summary>Kilograms of each, to one of the first.</summary>
        public List<KeyValuePair<string, double>> Takes = new List<KeyValuePair<string, double>>();
        public double Heat = 900;
        /// <summary>Kilograms that come out for one of the first; how plainly it is to be seen when it happens by itself.</summary>
        public double Share = .5, Shows = .5;
        /// <summary>A town knows it from before; it is this world's own.</summary>
        public bool Old, Own;

        /// <summary>copper=1 tin=.12</summary>
        public static List<KeyValuePair<string, double>> Weights(string words) => words.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(w => new KeyValuePair<string, double>(w.Split('=')[0], double.Parse(w.Split('=')[1], System.Globalization.CultureInfo.InvariantCulture))).ToList();
    }

    /// <summary>Numbers drawn by a seed, the same on every machine and runtime.</summary>
    public struct NatureDice
    {
        ulong _s;

        public NatureDice(long seed)
        {
            _s = (ulong)seed * 0x9E3779B97F4A7C15UL + 0x632BE59BD9B4E019UL;
        }

        public ulong Next()
        {
            ulong z = _s += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        public double Share() => (Next() >> 11) * (1.0 / (1UL << 53));
        public int Of(int n) => (int)(Share() * n);
        public double Between(double a, double b) => a + (b - a) * Share();
        /// <summary>Between, even in how many times as much.</summary>
        public double Times(double a, double b) => a * Math.Pow(b / a, Share());
        public T Pick<T>(IReadOnlyList<T> of) => of[Of(of.Count)];
    }
}
