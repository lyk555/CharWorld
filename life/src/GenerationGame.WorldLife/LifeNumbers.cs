using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>How a day ended in a trading town: the sellers' goods and prices, the town's money and meals, what is owed, each one's purse and mood.</summary>
    public sealed class LifeDayEnd
    {
        public string Sellers = "";
        public double Money, Meals, Owed;
        public Dictionary<string, double> Purses = new Dictionary<string, double>(StringComparer.Ordinal), Moods = new Dictionary<string, double>(StringComparer.Ordinal);
    }

    /// <summary>A day in numbers (Docs/SocialSim_Architecture_20261204.md 10.1 “数”, M7): what an experiment compares and what is exported.</summary>
    public sealed class LifeDayNumbers
    {
        public int Day;
        public LifeSky Sky;
        public bool Ship;
        public int Trades, SoldOut, Talks, Refused, Quarrels, Soured, MadeUp, CreditRefused, Collects, Deeds, Broke;
        public double Money, Meals, Owed, Mood;

        public static readonly string[] Columns =
        {
            "day", "sky", "ship", "trades", "sold_out", "money", "meals", "owed", "broke", "mood", "talks", "refused", "quarrels", "soured", "made_up",
            "credit_refused", "collects", "deeds",
        };

        public string[] Row() => new[]
        {
            (Day + 1).ToString(CultureInfo.InvariantCulture), Sky.ToString().ToLowerInvariant(), Ship ? "1" : "0", N(Trades), N(SoldOut), F(Money), F(Meals), F(Owed), N(Broke),
            Mood.ToString("0.00", CultureInfo.InvariantCulture), N(Talks), N(Refused), N(Quarrels), N(Soured), N(MadeUp), N(CreditRefused), N(Collects), N(Deeds),
        };

        static string N(int n) => n.ToString(CultureInfo.InvariantCulture);
        static string F(double x) => x.ToString("0", CultureInfo.InvariantCulture);
    }

    public sealed partial class LifeWorld
    {
        /// <summary>Whether the ship came in that day (or would, for a day to come): its day, or one the god added, and no storm.</summary>
        public bool ShipCame(int day) => ShipDay(day);

        /// <summary>The worst sky of a day (a storm at any hour makes it a stormy day).</summary>
        public LifeSky WorstSky(int day)
        {
            var worst = LifeSky.Clear;
            for (int h = 0; h < 24; ++h)
            {
                var sky = WeatherAt(day * Day + (h + .5) * Hour).Sky;
                if (sky > worst)
                    worst = sky;
            }
            return worst;
        }

        /// <summary>A day in numbers (0 the first; a day the ledger has gone past).</summary>
        public LifeDayNumbers Numbers(int day)
        {
            var talks = Talks.Where(t => DayOf(t.Time) == day && t.A != PlayerId && t.B != PlayerId).ToList();
            var notable = talks.Where(t => t.Notable).ToList();
            var end = DayEnd(day);
            return new LifeDayNumbers
            {
                Day = day,
                Sky = HasWeather ? WorstSky(day) : LifeSky.Clear,
                Ship = _town.Ship != null && ShipDay(day),
                Trades = talks.Count(x => x.Kind == "trade"),
                SoldOut = talks.Count(x => x.Kind == "buy" && x.Outcome == "soldout"),
                Money = end?.Money ?? 0,
                Meals = end?.Meals ?? 0,
                Owed = end?.Owed ?? 0,
                Broke = end?.Purses.Count(kv => kv.Value < 1) ?? 0,
                Mood = end != null && end.Moods.Count > 0 ? end.Moods.Values.Average() : 0,
                Talks = notable.Count(x => x.Kind == "talk"),
                Refused = notable.Count(x => x.Kind == "talk" && x.Outcome == "refused"),
                Quarrels = notable.Count(x => x.Outcome == "quarrel"),
                Soured = notable.Count(x => x.Soured),
                MadeUp = notable.Count(x => (x.Kind == "makeup" || x.Kind == "apologise") && (x.Outcome == "accepted" || x.Outcome == "mended" || x.Outcome == "softened")),
                CreditRefused = talks.Count(x => x.Kind == "credit" && x.Outcome == "refused"),
                Collects = notable.Count(x => x.Kind == "collect"),
                Deeds = notable.Count(x => x.Kind == "deed"),
            };
        }
    }

    /// <summary>
    /// The numbers exported (Docs/SocialSim_Architecture_20261204.md 10.1 “能导出成表”, M7), and two worlds compared (9 “分叉”): the same
    /// town gone two ways from one moment, set side by side.
    /// </summary>
    public static class LifeNumbers
    {
        /// <summary>Each day from `from` to `to` (0 the first, both included) as a row of comma-separated values, with a header.</summary>
        public static string DaysCsv(LifeWorld world, int from, int to)
        {
            var text = new StringBuilder(string.Join(",", LifeDayNumbers.Columns)).Append('\n');
            for (int day = from; day <= to; ++day)
                text.Append(string.Join(",", world.Numbers(day).Row())).Append('\n');
            return text.ToString();
        }

        /// <summary>Each resident's purse at the end of each day from `from` to `to`: one row a person, one column a day.</summary>
        public static string PursesCsv(LifeWorld world, int from, int to)
        {
            var text = new StringBuilder("id,name");
            for (int day = from; day <= to; ++day)
                text.Append(",day").Append(day + 1);
            text.Append('\n');
            foreach (var p in world.People.Where(p => p.Person.Habit.Count > 0))
            {
                text.Append(p.Person.Id).Append(',').Append(Csv(world.Name(p.Person.Id)));
                for (int day = from; day <= to; ++day)
                    text.Append(',').Append(world.DayEnd(day) is LifeDayEnd end && end.Purses.TryGetValue(p.Person.Id, out double m) ? m.ToString("0", CultureInfo.InvariantCulture) : "");
                text.Append('\n');
            }
            return text.ToString();
        }

        static string Csv(string s) => s.IndexOfAny(new[] { ',', '"', '\n' }) < 0 ? s : "\"" + s.Replace("\"", "\"\"") + "\"";

        static string Sky(LifeSky sky) => sky == LifeSky.Storm ? "风浪" : sky == LifeSky.Rain ? "雨" : sky == LifeSky.Cloudy ? "阴" : "晴";

        /// <summary>
        /// Two worlds side by side over days `from` to `to` (0 the first, both included; the fork is at `fork`): each day's numbers;
        /// how many lived their day otherwise than in the other world; at the end, whose purse, mood and closeness came out most unlike;
        /// the threads between two that only one world has; what went round in one and not the other.
        /// </summary>
        public static string Compare(LifeWorld a, string aName, LifeWorld b, string bName, int from, int to, int fork)
        {
            var text = new StringBuilder();
            text.Append("两个世界：").Append(aName).Append(" 和 ").Append(bName).Append("，从第 ").Append(fork + 1).Append(" 天分开，比第 ").Append(from + 1).Append(" 到 ").Append(to + 1).Append(" 天\n\n");

            // Each day, the two side by side.
            text.Append("每天（左 ").Append(aName).Append("，右 ").Append(bName).Append("）：\n");
            var columns = new[] { ("天", 6), ("天气", 11), ("船", 7), ("成交", 9), ("卖完没吃上", 12), ("镇上的钱", 12), ("欠账", 10), ("一文没有", 10), ("心情", 13),
                                  ("找人谈", 8), ("被回绝", 8), ("吵", 6), ("不欢而散", 10), ("说和", 6), ("讨账", 6), ("亲手做", 8), ("日子不一样的人", 0) };
            text.Append("  ").Append(string.Concat(columns.Select(c => LifeLog.Pad(c.Item1, c.Item2)))).Append('\n');
            var ids = a.People.Where(p => p.Person.Habit.Count > 0).Select(p => p.Person.Id).Where(id => b.StateOf(id) != null).ToList();
            string Num(double v) => v.ToString("0", CultureInfo.InvariantCulture);
            string Mood(double v) => v.ToString("+0.00;-0.00", CultureInfo.InvariantCulture);
            for (int day = from; day <= to; ++day)
            {
                var x = a.Numbers(day);
                var y = b.Numbers(day);
                int unlike = ids.Count(id => LifeLog.Signature(a, id, day) != LifeLog.Signature(b, id, day));
                var cells = new[]
                {
                    (day + 1) + (day == fork ? " *" : ""), Sky(x.Sky) + "/" + Sky(y.Sky), (x.Ship ? "来" : "—") + "/" + (y.Ship ? "来" : "—"), x.Trades + "/" + y.Trades,
                    x.SoldOut + "/" + y.SoldOut, Num(x.Money) + "/" + Num(y.Money), Num(x.Owed) + "/" + Num(y.Owed), x.Broke + "/" + y.Broke, Mood(x.Mood) + "/" + Mood(y.Mood),
                    x.Talks + "/" + y.Talks, x.Refused + "/" + y.Refused, x.Quarrels + "/" + y.Quarrels, x.Soured + "/" + y.Soured, x.MadeUp + "/" + y.MadeUp,
                    x.Collects + "/" + y.Collects, x.Deeds + "/" + y.Deeds, unlike.ToString(CultureInfo.InvariantCulture),
                };
                text.Append("  ").Append(string.Concat(cells.Select((c, i) => LifeLog.Pad(c, columns[i].Item2)))).Append('\n');
            }

            // At the end: who came out most unlike.
            var endA = a.DayEnd(to);
            var endB = b.DayEnd(to);
            if (endA != null && endB != null)
            {
                var purses = ids.Where(id => endA.Purses.ContainsKey(id) && endB.Purses.ContainsKey(id))
                    .Select(id => (Id: id, A: endA.Purses[id], B: endB.Purses[id])).OrderByDescending(p => Math.Abs(p.A - p.B)).Where(p => Math.Abs(p.A - p.B) >= 1).Take(10).ToList();
                if (purses.Count > 0)
                    text.Append("\n到最后钱差得最多的：").Append(string.Join("；", purses.Select(p => $"{a.Name(p.Id)} {p.A:0}/{p.B:0}"))).Append('\n');
                var moods = ids.Where(id => endA.Moods.ContainsKey(id) && endB.Moods.ContainsKey(id))
                    .Select(id => (Id: id, A: endA.Moods[id], B: endB.Moods[id])).OrderByDescending(p => Math.Abs(p.A - p.B)).Where(p => Math.Abs(p.A - p.B) >= .1).Take(10).ToList();
                if (moods.Count > 0)
                    text.Append("心情差得最多的：").Append(string.Join("；", moods.Select(p => $"{a.Name(p.Id)} {p.A:+0.00;-0.00}/{p.B:+0.00;-0.00}"))).Append('\n');
            }
            var bonds = new List<(string X, string Y, double A, double B)>();
            foreach (var p in a.People.Where(p => p.Person.Habit.Count > 0))
            {
                var q = b.StateOf(p.Person.Id);
                if (q == null)
                    continue;
                foreach (string other in p.Bonds.Keys.Union(q.Bonds.Keys).Where(o => o != LifeWorld.PlayerId && string.CompareOrdinal(p.Person.Id, o) < 0))
                    bonds.Add((p.Person.Id, other, p.Close(other), q.Close(other)));
            }
            var moved = bonds.OrderByDescending(x => Math.Abs(x.A - x.B)).Where(x => Math.Abs(x.A - x.B) >= .05).Take(10).ToList();
            if (moved.Count > 0)
                text.Append("交情差得最多的（甲对乙）：").Append(string.Join("；", moved.Select(x => $"{a.Name(x.X)}对{a.Name(x.Y)} {x.A:+0.00;-0.00}/{x.B:+0.00;-0.00}"))).Append('\n');

            // Threads only one world has: two people with things between them in one, nothing in the other.
            Dictionary<string, List<LifeTalk>> Threads(LifeWorld w) => w.Talks
                .Where(t => t.Notable && t.Outcome != "told" && t.Kind != "credit" && t.Kind != "buy" && t.Kind != "repay" && LifeWorld.DayOf(t.Time) >= fork && LifeWorld.DayOf(t.Time) <= to && t.A != LifeWorld.PlayerId && t.B.Length > 0)
                .GroupBy(t => string.CompareOrdinal(t.A, t.B) < 0 ? t.A + "|" + t.B : t.B + "|" + t.A).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
            var ta = Threads(a);
            var tb = Threads(b);
            void Only(LifeWorld w, string name, Dictionary<string, List<LifeTalk>> mine, Dictionary<string, List<LifeTalk>> theirs)
            {
                var only = mine.Where(kv => kv.Value.Count >= 2 && !theirs.ContainsKey(kv.Key)).OrderByDescending(kv => kv.Value.Count).Take(8).ToList();
                if (only.Count == 0)
                    return;
                text.Append("\n只有").Append(name).Append("里有的线：\n");
                foreach (var kv in only)
                {
                    var two = kv.Key.Split('|');
                    text.Append("  ").Append(w.Name(two[0])).Append(" 和 ").Append(w.Name(two[1])).Append("：").Append(kv.Value.Count).Append(" 件\n");
                    foreach (var t in kv.Value.Take(4))
                        text.Append("    第 ").Append(LifeWorld.DayOf(t.Time) + 1).Append(" 天 ").Append(LifeLog.Clock(t.Time)).Append(' ').Append(w.PlaceName(t.Place)).Append("  ").Append(LifeLog.Describe(t, w)).Append('\n');
                }
            }
            Only(a, aName, ta, tb);
            Only(b, bName, tb, ta);

            // What went round in one and not the other (by its words).
            List<(LifeNews News, int Knew)> Spread(LifeWorld w) => w.News.Where(n => n.Weight >= .5 && LifeWorld.DayOf(n.Time) >= fork && LifeWorld.DayOf(n.Time) <= to)
                .Select(n => (News: n, Knew: w.People.Count(p => p.Heard.Any(h => h.News == n)))).Where(x => x.Knew >= 3).OrderByDescending(x => x.Knew).ToList();
            var sa = Spread(a);
            var sb = Spread(b);
            void News(LifeWorld w, string name, List<(LifeNews News, int Knew)> mine, List<(LifeNews News, int Knew)> theirs, LifeWorld other)
            {
                var only = mine.Where(x => !theirs.Any(y => LifeLines.Tell(y.News, other) == LifeLines.Tell(x.News, w))).Take(8).ToList();
                if (only.Count == 0)
                    return;
                text.Append("\n只在").Append(name).Append("里传开的事：\n");
                foreach (var (n, knew) in only)
                    text.Append("  第 ").Append(LifeWorld.DayOf(n.Time) + 1).Append(" 天 ").Append(LifeLines.Tell(n, w)).Append(" —— ").Append(knew).Append(" 人知道\n");
            }
            News(a, aName, sa, sb, b);
            News(b, bName, sb, sa, a);
            return text.ToString();
        }
    }
}
