using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GenerationGame.WorldLife;

namespace GenerationGame.WorldMind
{
    /// <summary>One question of the exam: whom it was put to, what, whose names a right answer has, the answer, whether it was right.</summary>
    public sealed class MindExamItem
    {
        public string Who = "", Question = "", Answer = "";
        public List<string> Names = new List<string>();
        /// <summary>The same people by id (for what they are to the one asked: 娘 is a name too, said of one's mother).</summary>
        public List<string> Ids = new List<string>();
        public bool Right;
    }

    /// <summary>
    /// The interview exam (Docs/SocialSim_Architecture_20261204.md 10.1, 16 fourth risk): questions whose answers the world's state and the
    /// records know (whom they owe, who owes them, who they fell out with lately, who they can't stand), put to each person in an
    /// interview; an answer is right when it names someone it should. How often they are right says whether what a mind keeps and is
    /// shown is enough for them to be the same person from one day to the next.
    /// </summary>
    public static class MindExam
    {
        public static List<MindExamItem> Questions(MindTown town, string id)
        {
            var world = town.World;
            var items = new List<MindExamItem>();
            MindExamItem Item(string question, List<string> ids) =>
                new MindExamItem { Who = id, Question = question, Ids = ids, Names = ids.Select(world.Name).ToList() };
            var owes = world.Debts.Where(d => d.Debtor == id && d.Amount > 0).Select(d => d.Creditor).ToList();
            if (owes.Count > 0)
                items.Add(Item("你现在欠谁的钱？", owes));
            var owed = world.Debts.Where(d => d.Creditor == id && d.Amount > 0).Select(d => d.Debtor).ToList();
            if (owed.Count > 0)
                items.Add(Item("镇上谁欠你钱？", owed));
            double since = world.Now - 3 * LifeWorld.Day;
            var fell = world.Talks.Where(t => t.Notable && t.Time >= since && (t.A == id || t.B == id) && (t.Outcome == "quarrel" || t.Kind == "snub" || t.Outcome == "refused"))
                .Select(t => t.Partner(id)).Distinct().ToList();
            if (fell.Count > 0)
                items.Add(Item("这几天你和谁闹得不痛快？", fell));
            var state = world.StateOf(id);
            var worst = state?.Bonds.Where(b => b.Key != LifeWorld.PlayerId && b.Value.Close <= -.3).OrderBy(b => b.Value.Close).Select(b => b.Key).Take(2).ToList();
            if (worst != null && worst.Count > 0)
                items.Add(Item("镇上你和谁最不对付？", worst));
            return items;
        }

        /// <summary>Puts every question to everyone who has some (interviews: nothing goes into the world); each item, answered and marked.</summary>
        public static async Task<List<MindExamItem>> TakeAsync(MindTown town, CancellationToken cancel = default)
        {
            var items = town.Minds.Keys.SelectMany(id => Questions(town, id)).ToList();
            var answers = await Task.WhenAll(items.Select(i => town.InterviewAsync(i.Who, i.Question, cancel))).ConfigureAwait(false);
            for (int i = 0; i < items.Count; ++i)
            {
                items[i].Answer = answers[i];
                items[i].Right = items[i].Names.Any(n => answers[i].Contains(n)) || items[i].Ids.Any(x => Kin(town.World, items[i].Who, x).Any(answers[i].Contains));
            }
            return items;
        }

        /// <summary>What one of the family or the trade is called by the other (from why the code says they are close: 两口子, 父女, 母女, 兄弟, 师徒).</summary>
        static IEnumerable<string> Kin(LifeWorld world, string id, string other)
        {
            // What they are to each other as the code wrote it (the bond's reason now may be the last thing that happened between them).
            string why = string.Join(" ", world.Town.Bonds.Where(b => b.From == id && b.To == other || b.From == other && b.To == id).Select(b => b.Why));
            var state = world.StateOf(id);
            if (state != null && state.Bonds.TryGetValue(other, out var bond))
                why += " " + bond.Why;
            if (why.Contains("两口子")) return new[] { "老婆", "媳妇", "当家的", "男人", "老头子", "屋里的" };
            if (why.Contains("父女")) return new[] { "爹", "爸", "闺女", "女儿", "丫头" };
            if (why.Contains("母女")) return new[] { "娘", "妈", "闺女", "女儿", "丫头" };
            if (why.Contains("兄弟")) return new[] { "哥", "弟" };
            if (why.Contains("师徒")) return new[] { "师父", "师傅", "徒弟" };
            return Array.Empty<string>();
        }

        public static string Write(MindTown town, List<MindExamItem> items)
        {
            var text = new StringBuilder();
            int right = items.Count(i => i.Right);
            text.Append("采访考试：").Append(items.Count).Append(" 题，对 ").Append(right).Append(" 题")
                .Append(items.Count > 0 ? $"（{100.0 * right / items.Count:0}%）" : "").Append('\n');
            foreach (var i in items.Where(i => !i.Right))
                text.Append("  错：").Append(town.World.Name(i.Who)).Append(" 被问“").Append(i.Question).Append("”，该说到 ").Append(string.Join("、", i.Names))
                    .Append("，答：").Append(i.Answer.Length > 0 ? i.Answer : "（没答）").Append('\n');
            return text.ToString();
        }
    }
}
