using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// Something somebody has a mind to that takes more than a day (盘算): what for, what next, what they wait for and till when at the latest. In
    /// their own words, and theirs alone: it changes nothing in the world. The world only tells when what they wait for is there (as far as
    /// they can see it themselves), keeps what they did about it, and has them think it over again each night.
    /// </summary>
    public sealed class LifeAim
    {
        /// <summary>money: so much on them; goods: so much of What in hand; meet: Who before them; alone: Who before them and nobody else by; out: nobody in at Who's; ship: the ship is in; day: a certain day; "": nothing the world can tell, only the nights.</summary>
        public static readonly IReadOnlyList<string> Waits = new[] { "money", "goods", "meet", "alone", "out", "ship", "day" };

        /// <summary>Which of theirs it is, counted from 1 (LifePlan.Aim).</summary>
        public int Id;
        public string For = "", Next = "", Who = "", Wait = "", What = "";
        /// <summary>How much, or which day (1 the first); and how much there was when they began to wait for it.</summary>
        public double Amount, From;
        /// <summary>Since when, till when at the latest, and when what they wait for was there and they were asked (0: not yet, since they last thought it over).</summary>
        public double Since, Until, Came;
        /// <summary>What they did about it, or let be, the latest last.</summary>
        public readonly List<LifeAimStep> Did = new List<LifeAimStep>();
        /// <summary>When it was over, how (done, dropped, lapsed) and why, in their words.</summary>
        public double Over;
        public string End = "", Why = "";
    }

    public sealed class LifeAimStep
    {
        public double Time;
        public string Text = "";
    }

    /// <summary>What a night made of it: keep, change (what is given; Wait null: as it was), drop, done, or new; Until a day, counted as the days are told.</summary>
    public sealed class LifeAimSaid
    {
        public static readonly IReadOnlyList<string> Dos = new[] { "keep", "change", "drop", "done", "new" };
        public string Do = "", For = "", Next = "", Who = "", Wait, What = "", Why = "";
        public double Amount, Until;
    }

    public sealed partial class LifeState
    {
        /// <summary>What they have a mind to these days (null: nothing), those that are over (the latest last), and how many there were. (Only with minds.)</summary>
        public LifeAim Aim;
        public readonly List<LifeAim> Aims = new List<LifeAim>();
        public int AimsHad;
    }

    public sealed partial class LifeWorld
    {
        /// <summary>How many days ahead somebody can put a thing off to.</summary>
        public const int AimDays = 30;

        // How long they give it when they do not say.
        const int AimUsually = 10;

        /// <summary>What they made of it tonight; false, saying why, when nothing could be made of that.</summary>
        public bool TakeAim(string id, LifeAimSaid said, out string problem)
        {
            problem = "";
            if (!_byId.TryGetValue(id, out var r) || r.Gone || r == _player)
            {
                problem = "no one \"" + id + "\"";
                return false;
            }
            var s = r.State;
            string what = said.Do;
            double came = 0;
            // (To keep, or change, what they had not told of before: they have it from tonight.)
            if ((what == "change" || what == "keep" && said.For.Length > 0) && s.Aim == null)
                what = "new";
            // (Kept, with something else written in it than there was: that is changed, the rest stays.)
            if (what == "keep" && Otherwise(s.Aim, said))
            {
                what = "change";
                if (string.IsNullOrEmpty(said.Wait) || said.Wait == s.Aim.Wait && (said.Amount <= 0 || Math.Round(said.Amount) == s.Aim.Amount))
                    (said.Wait, came) = (null, s.Aim.Wait == "money" || s.Aim.Wait == "goods" || s.Aim.Wait == "day" ? s.Aim.Came : 0);
            }
            if (what == "new" && said.For.Length == 0)
            {
                problem = "an aim for nothing";
                return false;
            }
            if (what != "new" && s.Aim == null)
            {
                problem = "nothing on their mind to " + what;
                return false;
            }
            // Said to be done, with the step they settled on for it not taken yet: it is not.
            if (what == "done" && StillToDo(r).FirstOrDefault(p => p.Aim == s.Aim.Id || p.Who.Length > 0 && p.Who == s.Aim.Who) is LifePlan yet)
            {
                problem = "not done yet: " + yet.Why;
                if (Now > s.Aim.Until)
                    s.Aim.Until = yet.Before;
                return true;
            }
            switch (what)
            {
                case "drop":
                case "done":
                    AimOver(s, what == "done" ? "done" : "dropped", said.Why, Now);
                    return true;
                case "keep":
                    // (Its day is past, and they gave it no other.)
                    if (Now > s.Aim.Until)
                        AimOver(s, "lapsed", said.Why, Now);
                    // (What comes and goes they may come upon again; what is there stays there, and tonight they thought of it.)
                    else if (s.Aim.Wait == "meet" || s.Aim.Wait == "alone" || s.Aim.Wait == "out" || s.Aim.Wait == "ship")
                        s.Aim.Came = 0;
                    return true;
                case "new":
                    if (s.Aim != null)
                        AimOver(s, "dropped", said.Why.Length > 0 ? said.Why : Tongue.S("有了别的打算"), Now);
                    s.Aim = new LifeAim { Id = ++s.AimsHad, Since = Now };
                    break;
            }
            var aim = s.Aim;
            aim.Came = came;
            if (said.For.Length > 0)
                aim.For = Bare(said.For);
            if (said.Next.Length > 0)
                aim.Next = Bare(said.Next);
            if (said.Who.Length > 0)
            {
                if (said.Who != id && (said.Who == PlayerId ? _playerLives : _byId.TryGetValue(said.Who, out var who) && !who.Gone))
                    aim.Who = said.Who;
                else
                    problem = "no one \"" + said.Who + "\" in it";
            }
            // The days as they are told: "tomorrow is day N". (A small number: so many days from now.)
            int next = DayOf(Now) + 1;
            int DayNamed(double n) => (int)Math.Min(next + AimDays - 1, n < next ? next - 1 + Math.Max(1, Math.Round(n)) : Math.Round(n));
            if (said.Wait != null)
            {
                (aim.Wait, aim.What, aim.Amount, aim.From) = (said.Wait, "", 0, 0);
                switch (aim.Wait)
                {
                    case "money":
                        (aim.Amount, aim.From) = (Math.Max(1, Math.Round(said.Amount)), s.Money);
                        break;
                    case "goods":
                        if (_town.Goods.FirstOrDefault(g => g.Id == said.What || g.Name == said.What) is LifeGoods goods)
                            (aim.What, aim.Amount, aim.From) = (goods.Id, Math.Max(1, Math.Round(said.Amount)), Have(s.Stock, goods.Id));
                        else
                            (aim.Wait, problem) = ("", "no goods \"" + said.What + "\" to wait for");
                        break;
                    case "meet":
                    case "alone":
                    case "out":
                        if (aim.Who.Length == 0)
                            (aim.Wait, problem) = ("", problem.Length > 0 ? problem : "waits for no one");
                        break;
                    case "ship":
                        if (_town.Ship == null)
                            (aim.Wait, problem) = ("", "no ship comes here");
                        break;
                    case "day":
                        if (said.Amount > 0)
                            aim.Amount = DayNamed(said.Amount);
                        else
                            (aim.Wait, problem) = ("", "waits for no day");
                        break;
                    default:
                        if (aim.Wait.Length > 0)
                            (aim.Wait, problem) = ("", "cannot wait for \"" + said.Wait + "\"");
                        break;
                }
            }
            if (said.Until > 0)
                aim.Until = DayNamed(said.Until) * Day;
            else if (aim.Until < Now)
                aim.Until = (next - 1 + AimUsually) * Day;
            if (aim.Wait == "day")
                aim.Until = Math.Max(aim.Until, aim.Amount * Day);
            return true;
        }

        // Whether what they wrote of it is not what it was (nothing written: as it was).
        static bool Otherwise(LifeAim aim, LifeAimSaid said) =>
            said.For.Length > 0 && Bare(said.For) != aim.For || said.Next.Length > 0 && Bare(said.Next) != aim.Next || said.Who.Length > 0 && said.Who != aim.Who
            || !string.IsNullOrEmpty(said.Wait) && said.Wait != aim.Wait || said.Until > 0 && said.Until * Day > aim.Until;

        // What a mind has settled on doing, or having out with somebody, and has not done.
        IEnumerable<LifePlan> StillToDo(Resident r) => r.State.Plans.Where(p => (p.Kind == "deed" || p.Kind == "talk") && p.From.Length > 0 && Now <= p.Before);

        /// <summary>The same in words, a line each: as long as it stands here it is not done (but for what they are at just now).</summary>
        public List<string> ToDoWords(string id) =>
            _byId.TryGetValue(id, out var r) ? StillToDo(r).Where(p => !(p.Kind == "talk" && Pending != null && Pending.A == id && Pending.B == p.Who)).Select(p =>
                (p.Kind == "talk" ? Tongue.F($"找{Name(p.Who)}（{p.Who}）当面谈：{Bare(p.Why)}") : p.Who.Length > 0 && !p.Alone ? Tongue.F($"{Bare(p.Why)}（得碰上{Name(p.Who)}（{p.Who}）当面做）") : Bare(p.Why))
                + (double.IsInfinity(p.Before) ? "" : Tongue.F($"，最晚到第 {DayOf(p.Before) + 1} 天 {LifeLog.Clock(p.Before)}"))).ToList() : new List<string>();

        /// <summary>What they have just settled on, on the spot (what they thought is how it is known), in words; "" nothing.</summary>
        public string MeansTo(string id, string think) =>
            _byId.TryGetValue(id, out var r) && StillToDo(r).LastOrDefault(p => p.From == "react" && p.After >= Now && (p.Think == think || think.Length > 0 && p.Think.StartsWith(think, StringComparison.Ordinal))) is LifePlan p
                ? p.Kind == "talk" ? Tongue.F($"找{Name(p.Who)}谈：{Bare(p.Why)}") : Bare(p.Why) : "";

        static string Bare(string words) => words.Trim().TrimEnd('。', '.', '；', ';');

        static void AimOver(LifeState s, string end, string why, double t)
        {
            (s.Aim.End, s.Aim.Why, s.Aim.Over) = (end, Bare(why), t);
            s.Aims.Add(s.Aim);
            if (s.Aims.Count > 6)
                s.Aims.RemoveAt(0);
            s.Aim = null;
        }

        /// <summary>What they have just settled on (their last plan) is a step of what they have a mind to.</summary>
        public void ForTheAim(string id)
        {
            if (StateOf(id) is LifeState s && s.Aim != null && s.Plans.Count > 0)
                Toward(s.Aim, s.Plans[s.Plans.Count - 1]);
        }

        // (What comes of it leads back to the day they first thought of it.)
        void Toward(LifeAim aim, LifePlan plan)
        {
            plan.Aim = aim.Id;
            string began = Tongue.F($"从第 {DayOf(aim.Since) + 1} 天起就打算着：{aim.For}");
            plan.Think = plan.Think.Length > 0 ? Tongue.F($"{plan.Think}（{began}）") : began;
        }

        // How a step of it went, kept with it.
        static void AimDid(Resident r, int id, string how, double t)
        {
            var aim = id <= 0 ? null : r.State.Aim?.Id == id ? r.State.Aim : r.State.Aims.FirstOrDefault(x => x.Id == id);
            if (aim == null || aim.Did.Count > 0 && aim.Did[aim.Did.Count - 1].Text == how && DayOf(aim.Did[aim.Did.Count - 1].Time) == DayOf(t))
                return;
            aim.Did.Add(new LifeAimStep { Time = t, Text = how });
            if (aim.Did.Count > 8)
                aim.Did.RemoveAt(0);
        }

        /// <summary>What they wait for is there, as far as they can see it from where they are: the world stops and asks them, as at any such moment (LifeCrux).</summary>
        void AimComes(Resident r, LifePlace place, List<Resident> here, double t)
        {
            var s = r.State;
            var aim = s.Aim;
            if (aim == null || aim.Wait.Length == 0 || aim.Came > 0 || t > aim.Until || !MayBeAsked(r, t) || s.Plans.Any(p => p.Aim == aim.Id) || aim.Who.Length > 0 && StillToDo(r).Any(p => p.Who == aim.Who))
                return;
            var up = here.Where(x => x != r && Awake(x) && !Lurking(x, t)).ToList();
            string there = WaitedFor(r, aim, place, here, up, t);
            if (there == null)
                return;
            aim.Came = t;
            AskedNow(t);
            string next = aim.Next.Length > 0 ? Tongue.F($"原想着下一步：{aim.Next}。") : "";
            _reactions.Add(new LifeReactAsk { Who = PersonOf(r), What = Tongue.F($"你从第 {DayOf(aim.Since) + 1} 天起就有个打算，图的是{aim.For}。{next}{there}") + Beside(up, aim.Who), Other = aim.Who, Place = place.Id, Time = t, Crux = "aim" });
        }

        // The thing itself, in words; null while it is not there, or they cannot tell.
        string WaitedFor(Resident r, LifeAim aim, LifePlace place, List<Resident> here, List<Resident> up, double t)
        {
            var s = r.State;
            bool with = up.Any(x => PersonOf(x) == aim.Who);
            switch (aim.Wait)
            {
                case "money":
                    return s.Money >= aim.Amount ? Tongue.F($"你要攒的 {aim.Amount:0} 文够了，身上有 {s.Money:0} 文。") : null;
                case "goods":
                    return Have(s.Stock, aim.What) >= aim.Amount ? Tongue.F($"你要攒的{Goods(aim.What)?.Name ?? aim.What}够了，手上有 {Have(s.Stock, aim.What):0}。") : null;
                case "meet":
                    return with ? Tongue.F($"你等的就是碰见{Name(aim.Who)}，眼下就在跟前。") : null;
                case "alone":
                    return with && up.Count == 1 ? Tongue.F($"你等的就是单独碰见{Name(aim.Who)}，眼下就在跟前。") : null;
                case "out":
                    if (!_byId.TryGetValue(aim.Who, out var who) || who.Gone)
                        return null;
                    if (place.Keeper == aim.Who && !here.Contains(who))
                        return Tongue.F($"你等的就是{Name(aim.Who)}不在，眼下你在{PlaceName(place.Id)}，没见着人。");
                    var home = _town.Place(who.State.Person.Home);
                    return home != null && !home.Gone && home.Id != s.Place && !(_present.TryGetValue(home.Id, out var inside) && inside.Count > 0) && OffTheWay(s.From, s.To, home.At) <= PassesBy
                        ? Tongue.F($"你等的就是{Name(aim.Who)}家里没人，刚才来的路上经过，里头看着没人。") : null;
                case "ship":
                    return ShipIn(t) ? Tongue.F($"你等的{ShipWord}来了。") : null;
                case "day":
                    return DayOf(t) + 1 >= aim.Amount ? Tongue.S("你等的日子到了。") : null;
                default:
                    return null;
            }
        }

        string Beside(List<Resident> up, string but)
        {
            var by = up.Where(x => PersonOf(x) != but).Take(5).Select(x => x == _player ? PlayerName : Name(PersonOf(x))).ToList();
            return by.Count > 0 ? Tongue.F($"旁边有{string.Join(Tongue.S("、"), by)}。") : Tongue.S("旁边没别人。");
        }

        // They answered: done with it, or let it be this time (what they go and do about it is kept when it is done).
        void AimAnswered(Resident r, LifeReactAsk ask, LifeReaction answer, bool acted)
        {
            var aim = r.State.Aim;
            if (aim == null)
                return;
            if (acted)
            {
                foreach (var plan in r.State.Plans.Where(p => p.From == "react" && p.After >= Now && p.Aim == 0 && p.Think == answer.Think))
                    Toward(aim, plan);
                return;
            }
            string thought = answer.Think.Length > 0 ? Tongue.F($"，当时想：{Bare(answer.Think)}") : "";
            AimDid(r, aim.Id, answer.Act == "deed" && answer.What.Length > 0 ? Tongue.F($"等到了，想{answer.What}，没做成", "deed") : Tongue.F($"等到了，没动{thought}"), ask.Time);
            if (answer.Over)
                AimOver(r.State, "dropped", answer.Think, Now);
        }

        string AimWaits(LifeAim aim) => aim.Wait switch
        {
            "money" => Tongue.F($"身上攒够 {aim.Amount:0} 文"),
            "goods" => Tongue.F($"手上的{Goods(aim.What)?.Name ?? aim.What}够 {aim.Amount:0}"),
            "meet" => Tongue.F($"碰见{Name(aim.Who)}"),
            "alone" => Tongue.F($"单独碰见{Name(aim.Who)}"),
            "out" => Tongue.F($"{Name(aim.Who)}家里或铺子里没人"),
            "ship" => Tongue.F($"外头的{ShipWord}来"),
            "day" => Tongue.F($"第 {aim.Amount:0} 天"),
            _ => "",
        };

        /// <summary>What they have a mind to, as it stands, in words ("" nothing): what for, what next, what they wait for and how far that is, till when, what they did about it.</summary>
        public string AimWords(string id)
        {
            if (!(StateOf(id)?.Aim is LifeAim aim))
                return "";
            var s = StateOf(id);
            var words = new List<string> { Tongue.F($"从第 {DayOf(aim.Since) + 1} 天起，图的是{aim.For}") };
            if (aim.Who.Length > 0)
                words.Add(Tongue.F($"和{Name(aim.Who)}（{aim.Who}）有关") + (_byId.TryGetValue(aim.Who, out var who) && !who.Gone || aim.Who == PlayerId ? "" : Tongue.S("，人已经不在镇上了")));
            if (aim.Next.Length > 0)
                words.Add(Tongue.F($"下一步：{aim.Next}"));
            if (aim.Wait.Length > 0)
            {
                string far = aim.Wait == "money" ? Tongue.F($"（开始等的时候 {aim.From:0} 文，现在 {s.Money:0} 文）") : aim.Wait == "goods" ? Tongue.F($"（开始等的时候 {aim.From:0}，现在 {Have(s.Stock, aim.What):0}）") : "";
                words.Add(Tongue.F($"在等{AimWaits(aim)}{far}") + (aim.Came > 0 ? Tongue.F($"，第 {DayOf(aim.Came) + 1} 天等到了") : ""));
            }
            words.Add(Now > aim.Until ? Tongue.F($"说好最多等到第 {aim.Until / Day:0} 天，已经过了") : Tongue.F($"最多等到第 {aim.Until / Day:0} 天"));
            if (aim.Did.Count > 0)
                words.Add(Tongue.F($"为它做过的：{AimSteps(aim)}"));
            return string.Join(Tongue.S("；"), words);
        }

        string AimSteps(LifeAim aim) => string.Join(Tongue.S("；"), aim.Did.Select(x => Tongue.F($"第 {DayOf(x.Time) + 1} 天{x.Text}")));

        /// <summary>What they had a mind to before, and what became of it, a line each, the latest last.</summary>
        public List<string> AimsBefore(string id, int most = 3) =>
            StateOf(id) is LifeState s ? s.Aims.Skip(Math.Max(0, s.Aims.Count - most)).Select(x => Tongue.F($"第 {DayOf(x.Since) + 1} 天到第 {DayOf(x.Over) + 1} 天，图的是{x.For}；")
                + (x.Did.Count > 0 ? Tongue.F($"做过的：{AimSteps(x)}；") : "") + (x.End == "done" ? Tongue.S("办成了") : x.End == "lapsed" ? Tongue.S("没等到，过去了") : Tongue.S("放下了")) + (x.Why.Length > 0 ? Tongue.F($"：{x.Why}") : "")).ToList() : new List<string>();
    }
}
