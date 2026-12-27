using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using GenerationGame.WorldLife;

namespace GenerationGame.WorldMind
{
    public sealed partial class MindTown
    {
        static readonly Dictionary<string, string> KindWords = new Dictionary<string, string>
        {
            ["collect"] = "讨账", ["confront"] = "算账", ["apologise"] = "赔不是", ["makeup"] = "说和", ["talk"] = "找人谈", ["deed"] = "亲手做",
            ["credit"] = "赊账", ["snub"] = "不理人", ["bump"] = "撞人", ["chat"] = "传话", ["repay"] = "还钱", ["payfor"] = "替人还账", ["buy"] = "买东西（卖完了的）",
            ["accuse"] = "当面质问", ["blow"] = "动手", ["tellon"] = "告发", ["hush"] = "要封口钱", ["swindle"] = "骗钱", ["ownup"] = "自己认错", ["bring"] = "送还", ["thank"] = "道谢",
        };

        static string Share(int part, int whole) => whole == 0 ? "—" : $"{part}/{whole}（{100.0 * part / whole:0}%）";

        /// <summary>
        /// The tables at the end of a town log (Docs/SocialSim_Architecture_20261204.md 10.1, M3): of these days (0 the first, both
        /// included), what kinds of things happened between people; whether they are too reasonable (requests refused, apologies taken the
        /// first time, rows made up); and what became of what the minds meant to do (at night or on the spot): done, failed, never got to.
        /// </summary>
        public string Tables(int from, int to)
        {
            bool In(double t) => LifeWorld.DayOf(t) >= from && LifeWorld.DayOf(t) <= to;
            var talks = World.Talks.Where(t => t.Notable && In(t.Time) && t.A != LifeWorld.PlayerId && t.B != LifeWorld.PlayerId).ToList();
            var text = new StringBuilder();
            text.Append("\n第 ").Append(from + 1).Append(" 到 ").Append(to + 1).Append(" 天的几张表：\n");

            // Kinds (6.3): is it all one thing?
            text.Append("事的种类：");
            text.Append(string.Join("，", talks.GroupBy(t => KindWords.TryGetValue(t.Kind, out var w) ? w : t.Kind).OrderByDescending(g => g.Count()).Select(g => g.Key + " " + g.Count())));
            int rows = talks.Count(t => t.Outcome == "quarrel"), sour = talks.Count(t => t.Soured);
            text.Append("；其中吵起来 ").Append(rows).Append(" 场，不欢而散 ").Append(sour).Append(" 场\n");

            // Too reasonable (16, third risk)?
            var asks = talks.Where(t => t.Kind == "talk" && (t.Outcome == "agreed" || t.Outcome == "refused")).ToList();
            var collects = talks.Where(t => t.Kind == "collect").ToList();
            var credit = World.Talks.Where(t => t.Kind == "credit" && In(t.Time)).ToList();
            var apologies = talks.Where(t => t.Kind == "apologise").ToList();
            text.Append("讲不讲理：找人谈的事被回绝 ").Append(Share(asks.Count(t => t.Outcome == "refused"), asks.Count))
                .Append("；赊账被拒 ").Append(Share(credit.Count(t => t.Outcome == "refused"), credit.Count))
                .Append("；讨账 ").Append(collects.Count).Append(" 回（还清 ").Append(collects.Count(t => t.Outcome == "paid")).Append("、还一部分 ").Append(collects.Count(t => t.Outcome == "part"))
                .Append("、求宽限 ").Append(collects.Count(t => t.Outcome == "begged")).Append("、吵起来 ").Append(collects.Count(t => t.Outcome == "quarrel")).Append("）")
                .Append("；赔不是头一回就被接受 ").Append(Share(apologies.Count(t => t.Outcome == "accepted"), apologies.Count));
            var fell = talks.Where(t => t.Outcome == "quarrel").Select(t => (A: t.A, B: t.B, t.Time)).ToList();
            int mended = fell.Count(q => World.Talks.Any(t => t.Time > q.Time && (t.A == q.A && t.B == q.B || t.A == q.B && t.B == q.A || t.Kind == "makeup" && (t.B == q.A || t.B == q.B) && t.Detail.Length > 0)
                                                               && (t.Outcome == "accepted" || t.Outcome == "mended" || t.Outcome == "softened")));
            text.Append("；吵过的到后来说和了 ").Append(Share(mended, fell.Count)).Append('\n');

            // What became of what they meant (has a cause: the thought it came from is in the record).
            var meant = new List<(string Kind, string Who, string What, string From)>();
            foreach (var mind in Minds.Values)
                foreach (var d in mind.Days.Where(d => d.Day >= from && d.Day <= to))
                {
                    meant.AddRange(d.Talks.Select(x => ("talk", mind.Id, x.About, "night")));
                    meant.AddRange(d.Deeds.Select(x => ("deed", mind.Id, x.What, "night")));
                }
            foreach (var r in Reacted.Where(r => In(r.Time) && r.Act.Act != "none"))
                meant.Add((r.Act.Act, r.Who, r.Act.Act == "talk" ? r.Act.About : r.Act.What, "react"));
            foreach (var group in meant.GroupBy(m => (m.Kind, m.From)))
            {
                int done = 0, failed = 0;
                foreach (var m in group)
                {
                    var happened = World.Talks.FirstOrDefault(t => t.A == m.Who && t.Kind == m.Kind && t.About == m.What && t.Origin == m.From && In(t.Time));
                    if (happened == null)
                        continue;
                    if (happened.Outcome == "failed" || happened.Outcome == "refused")
                        ++failed;
                    else
                        ++done;
                }
                int total = group.Count();
                text.Append(group.Key.From == "night" ? "夜里定的" : "当场定的").Append(group.Key.Kind == "talk" ? "找人谈" : "亲手做").Append(" ").Append(total).Append(" 件：做成或谈了 ")
                    .Append(done).Append("，没成或被回绝 ").Append(failed).Append("，没顾上 ").Append(total - done - failed).Append('\n');
            }
            int reacted = Reacted.Count(r => In(r.Time));
            text.Append("当场的反应 ").Append(reacted).Append(" 回：照原来过 ").Append(Reacted.Count(r => In(r.Time) && r.Act.Act == "none"))
                .Append("，去找人谈 ").Append(Reacted.Count(r => In(r.Time) && r.Act.Act == "talk")).Append("，去做 ").Append(Reacted.Count(r => In(r.Time) && r.Act.Act == "deed")).Append('\n');
            return text.ToString();
        }
    }
}
