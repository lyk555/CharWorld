using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// The player at a craft (Docs/CraftAndInvention_Plan_20261222.md 10): what they know comes only of what they did (working for someone
    /// at it, learning from a master); what they say they want to work out goes to the referee as a resident's idea does (asked by the game
    /// when they say it, the answer kept with the deed: living it again asks nothing); then they put their hours in themselves, and it comes
    /// off or not as for anyone. What they can make they make, a couple of hours at a go, and sell to whoever has a use for it.
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>The player sets about working something out (Detail: their words; Reply: the referee's JSON); is at it, or at making something (Detail: the craft; empty: what they are working out); lets it go.</summary>
        public const string TryDeed = "try", TinkerDeed = "tinker", LetGoDeed = "letgo";

        /// <summary>
        /// The player's idea as the referee is to be asked about it (MindAsks.Invent), from their words where they are now; null, saying
        /// why, when they are not fit to try it (no craft known well enough, their hands full with another).
        /// </summary>
        public LifeIdeaAsk PlayerIdea(string words, out string problem) => Fitting(_player, new LifeIdea { Do = "try", What = words ?? "" }, Now, out problem);

        /// <summary>The player sets about it, as the referee said it would be: what they are working out now, or null (why it cannot be: LastIdea).</summary>
        public LifeTry PlayerTries(string words, JObject said)
        {
            PlayerDo(TryDeed, "", (words ?? "").Trim(), reply: (said ?? new JObject()).ToString(Formatting.None));
            return _player.State.Try;
        }

        /// <summary>
        /// What the player can set their hands to here now: what they are working out, while the day has hours left for it (Craft ""),
        /// and what they know how to make, with what it takes; Lacks: what is wanting for it here ("" nothing).
        /// </summary>
        public List<(string Craft, string Name, string Lacks)> PlayerCrafts()
        {
            var list = new List<(string, string, string)>();
            var place = _town.Place(PlayerPlace);
            if (!Trading || place == null)
                return list;
            var x = _player.State.Try;
            if (x != null)
                list.Add(("", x.What, x.Today >= TryHours - .1 ? Tongue.S("今天试够了") : Lacks(_player, x.Make, place)));
            foreach (var m in _town.Makes.Where(m => m.PerHour > 0 && _player.State.Knows.ContainsKey(m.Id) && Skill(_player, m.Id) >= .2).GroupBy(m => m.Id).Select(g => g.FirstOrDefault(m => Lacks(_player, m, place).Length == 0) ?? g.First()))
            {
                string lacks = Lacks(_player, m, place);
                if (lacks.Length == 0 && HoursOfStuff(m) <= 0)
                    lacks = Tongue.F($"缺{string.Join(Tongue.S("、"), m.Uses.Where(u => HaveFor(_player.State.Stock, u.Key) <= 0).Select(u => Goods(u.Key)?.Name ?? u.Key))}");
                list.Add((m.Id, CraftName(m.Id), lacks));
            }
            return list;
        }

        /// <summary>What the player knows of crafts, the best first (their sheet).</summary>
        public List<string> PlayerSkills() => _player.State.Knows.Where(k => k.Value.Skill >= .02).OrderByDescending(k => k.Value.Skill)
            .Select(k => CraftName(k.Key) + " " + SkillWords(k.Value.Skill)).ToList();

        public static string SkillWords(double skill) => skill >= .95 ? Tongue.S("精了") : skill >= .7 ? Tongue.S("熟了") : skill >= .4 ? Tongue.S("上手了") : skill >= .2 ? Tongue.S("会一点") : Tongue.S("才看了几眼");

        // How long what they carry of its stuff lasts (hours, two at the most).
        double HoursOfStuff(LifeMake m) => m.Uses.Where(u => u.Value > 0).Select(u => HaveFor(_player.State.Stock, u.Key) / (u.Value * m.PerHour)).Concat(new[] { 2.0 }).Min();

        // Whether a deed is one of these; done.
        bool PlayerCraftDeed(LifeDeed deed, double t)
        {
            switch (deed.Kind)
            {
                case TryDeed:
                {
                    var ask = Fitting(_player, new LifeIdea { Do = "try", What = deed.Detail }, t, out string why);
                    LifeRecipeSaid said = null;
                    if (ask != null)
                        try
                        {
                            said = LifeRecipeSaid.Read(JObject.Parse(deed.Reply));
                        }
                        catch (JsonException)
                        {
                        }
                    // (A machine: the world works out whether it goes, not the referee.)
                    if (ask != null && Natural && said != null && said.Can && said.Join != null)
                    {
                        (said.Join.What, said.Join.Why) = (ask.What, ask.Why);
                        bool goes = Join(_player, said.Join, t, out why);
                        LastIdea = (PlayerId, goes ? "" : why);
                        PlayerCraftNote(goes ? Tongue.F($"想好了，动手做{_player.State.Try.What}") : Tongue.F($"想{Phrase(deed.Detail)}，做不成：{why}"), t);
                        return true;
                    }
                    var made = ask == null ? null : said == null || !said.Can ? null : Recipe(_player, said, ask, t, true, out why);
                    if (made == null && why.Length == 0)
                        why = said != null && said.Why.Length > 0 ? said.Why : Tongue.S("说不清是个什么东西");
                    LastIdea = (PlayerId, made == null ? why : "");
                    if (made != null)
                        _player.State.Try = made;
                    string text = made != null ? Tongue.F($"想好了，试着做{made.What}") : Tongue.F($"想{Phrase(deed.Detail)}，做不成：{why}");
                    CraftNote(t, Tongue.F($"{PlayerName}{(made != null ? Tongue.F($"开始琢磨{made.What}") : text)}"));
                    PlayerCraftNote(text, t);
                    return true;
                }
                case LetGoDeed:
                    if (_player.State.Try != null)
                        GiveUp(_player, t, Tongue.S("不琢磨了"));
                    return true;
                case TinkerDeed:
                {
                    var can = PlayerCrafts().FirstOrDefault(c => c.Craft == deed.Detail && c.Lacks.Length == 0);
                    if (can.Name == null)
                        return true;
                    double hours = deed.Detail.Length == 0 ? TryHours - _player.State.Try.Today : HoursOfStuff(Craft(deed.Detail));
                    PlayerRest("tinker", deed.Detail, t + hours * Hour, t);
                    _playerPaidTo = t;
                    return true;
                }
            }
            return false;
        }

        // The hours the player had at it, put in (PlayerStir).
        void PlayerTinkered(double t)
        {
            double hours = Math.Max(0, t - _playerPaidTo) / Hour;
            _playerPaidTo = t;
            if (hours <= 0)
                return;
            if (_playerWait.Length == 0)
            {
                if (_player.State.Try != null)
                    _player.State.Try.Today = Math.Min(TryHours, _player.State.Try.Today + hours);
                return;
            }
            if (!(Craft(_playerWait) is LifeMake m))
                return;
            double had = Math.Floor(Have(_player.State.Stock, m.Makes) + 1e-6);
            Produce(_player, m, hours, _player.State.Stock, t);
            Learn(_player, m.Id, hours, t);
            double made = Math.Floor(Have(_player.State.Stock, m.Makes) + 1e-6) - had;
            if (made >= 1)
                PlayerCraftNote(Tongue.F($"做出了 {made.ToString("0")} 个{UseName(m.Makes)}"), t);
        }

        // A line in the player's own day.
        void PlayerCraftNote(string text, double t) => Emit(new LifeEvent { Kind = LifeEvent.Kinds.Do, Time = t, Person = PlayerId, Place = PlayerPlace, Doing = "craft", Other = text });

        /// <summary>What someone would give the player for something made here that they have a use for (its going price, as far as they have it); 0: they would not.</summary>
        double UsefulPrice(Resident buyer, string goods)
        {
            if (!UsesAny || !(Goods(goods) is LifeGoods g) || !g.OfTheWorld || Worth(buyer, g, Now) < .3)
                return 0;
            return buyer.State.Money - 2 >= g.Price ? g.Price : 0;
        }
    }
}
