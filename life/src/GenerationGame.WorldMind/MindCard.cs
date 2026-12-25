using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GenerationGame.WorldLife;

namespace GenerationGame.WorldMind
{
    /// <summary>
    /// One resident as the person panel shows them (Docs/SocialSim_Architecture_20261204.md 10.1, 27): who they are, where they are and
    /// what doing, how they feel, their money and debts, what they planned for today and why, what they thought last night, what is on
    /// their mind, how they see people, grudges still warm, promises, what they remember lately. The lines are the world's words (names,
    /// places) and the model's (their thoughts), as the town log has them.
    /// </summary>
    public sealed class MindCard
    {
        public string Id = "", Name = "", About = "", Where = "", Mood = "", Self = "";
        /// <summary>How warm it is where they are, how cold they are, the wood at home (a world with its physics; "" otherwise).</summary>
        public string Warmth = "";
        /// <summary>Their age, parents, children, health (a world whose people age; "" otherwise).</summary>
        public string Life = "";
        public double Money;
        /// <summary>Last night's thinking: what they made of the day before (empty when they did not think: quiet, or it failed, see Night).</summary>
        public string Night = "";
        public List<string> Debts = new List<string>(), Today = new List<string>(), Concerns = new List<string>(), Views = new List<string>(),
            Grudges = new List<string>(), Promises = new List<string>(), Memories = new List<string>();
    }

    public sealed partial class MindTown
    {
        // Where they are, how warm (degrees), how cold they are, and their home's wood, in a world with its physics; and what they work
        // with when it is not good (LifeThings).
        string Warmth(LifeState state, LifePerson p)
        {
            var parts = new List<string>();
            double here = World.TemperatureOf(state, World.Now);
            if (!double.IsNaN(here))
            {
                parts.Add("这里 " + here.ToString("0", CultureInfo.InvariantCulture) + " 度");
                string cold = MindAsks.Cold(World, p);
                if (cold.Length > 0)
                    parts.Add(cold);
                if (World.FuelGoods != null && p.Home.Length > 0 && World.HasHearth(p.Home))
                    parts.Add("家里的柴 " + World.WoodAt(p.Home).ToString("0", CultureInfo.InvariantCulture) + " 捆");
            }
            string things = World.ThingsWords(p.Id);
            if (things.Length > 0)
                parts.Add(things);
            string beasts = World.BeastsWords(p.Id);
            if (beasts.Length > 0)
                parts.Add("养着：" + beasts);
            return string.Join("，", parts);
        }

        /// <summary>The person panel's card for someone with a mind (null for anyone else).</summary>
        public MindCard Card(string id, int memories = 8)
        {
            if (!Minds.TryGetValue(id, out var mind))
                return null;
            var state = World.StateOf(id);
            var p = World.Town.Person(id);
            if (state == null || p == null)
                return null;
            string N(double v) => v.ToString("0", CultureInfo.InvariantCulture);
            var card = new MindCard
            {
                Id = id, Name = World.Name(id), About = p.About.Length > 0 ? p.About : p.Who, Money = state.Money, Self = mind.Self,
                Where = World.PlaceName(state.Place) + (state.Doing.Length > 0 ? "，" + LifeLog.Doing(state.Doing) : ""),
                Mood = MindAsks.Mood(World, p),
                Warmth = Warmth(state, p),
                Life = World.LivesWords(id, false),
            };
            foreach (var d in World.Debts.Where(d => d.Amount > 0 && (d.Debtor == id || d.Creditor == id)))
                card.Debts.Add(d.Debtor == id ? $"欠{World.Name(d.Creditor)} {N(d.Amount)} 文" + (d.Why.Length > 0 ? "，" + d.Why : "")
                    : $"{World.Name(d.Debtor)}欠他 {N(d.Amount)} 文" + (d.Why.Length > 0 ? "，" + d.Why : ""));

            // Today: what the night before planned (the day a night plans is the one it falls in).
            var day = mind.DayOf(LifeWorld.DayOf(World.Now - Options.NightHour * LifeWorld.Hour));
            if (day == null)
                card.Today.Add("还没为今天想过，照习惯过");
            else if (day.Quiet)
                card.Today.Add("昨夜没出什么事，心里也没搁着事，没多想，照习惯过");
            else if (day.Failed.Length > 0)
                card.Today.Add("昨夜没想成（" + day.Failed + "），照习惯过");
            else
            {
                card.Night = day.Self;
                if (day.Plan.Length > 0)
                    card.Today.Add(day.Plan);
                foreach (var s in day.Steps)
                    card.Today.Add(MindAsks.Clock(s.From) + " " + Where(s.At, id) + "，" + LifeLog.Doing(s.Doing) + (s.Why.Length > 0 ? "（" + s.Why + "）" : ""));
                foreach (var (who, about) in day.Talks)
                    card.Today.Add("想找" + World.Name(who) + "谈：" + about);
                foreach (var (what, who, at, from) in day.Deeds)
                    card.Today.Add("要做：" + what + (who.Length > 0 ? "（对" + World.Name(who) + "）" : "") + "，" + MindAsks.Clock(from) + " 以后");
            }
            if (World.TryOf(id) is LifeTry trying)
                card.Today.Add("在琢磨" + trying.What + "，试了 " + trying.Tried + " 回" + (trying.Lacks.Length > 0 ? "，" + trying.Lacks : ""));
            card.Concerns.AddRange(mind.Concerns);
            foreach (var b in state.Bonds.Where(b => b.Key != LifeWorld.PlayerId && (Math.Abs(b.Value.Close) >= .2 || mind.Views.ContainsKey(b.Key)))
                         .OrderByDescending(b => Math.Abs(b.Value.Close)).Take(8))
            {
                string words = mind.Views.TryGetValue(b.Key, out var v) ? v : b.Value.Why;
                card.Views.Add(World.Name(b.Key) + "：" + MindAsks.Closeness(b.Value.Close) + (words.Length > 0 ? "，" + words : ""));
            }
            foreach (var s in state.Sore.Where(s => s.Value.Until > World.Now && s.Key != LifeWorld.PlayerId))
            {
                double left = (s.Value.Until - World.Now) / LifeWorld.Day;
                card.Grudges.Add("对" + World.Name(s.Key) + "的气还没消：" + s.Value.Why + "（还得 " + (left < 1 ? "大半天" : N(Math.Round(left)) + " 天") + "）");
            }
            foreach (var plan in state.Plans.Where(x => (x.Kind == "promise" || x.Kind == "promised") && x.Before > World.Now))
                card.Promises.Add((plan.Kind == "promise" ? "答应过" + World.Name(plan.Who) + "：" : World.Name(plan.Who) + "答应过他：") + plan.Why);
            foreach (var m in mind.Memories.OrderByDescending(m => m.Time).Take(memories))
                card.Memories.Add("第 " + (LifeWorld.DayOf(m.Time) + 1) + " 天 " + LifeLog.Clock(m.Time) + (m.Place.Length > 0 ? " " + m.Place : "") + "：" + m.Text);
            return card;
        }
    }
}
