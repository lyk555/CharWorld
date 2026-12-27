using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// The town log (Docs/LivingWorld_Plan_20261128.md 7.6): what happened each day, for whoever makes and tunes the town, not for the
    /// player. For each day: everyone's day as one line (where they went, when, what for), the forks where they did not do what the
    /// habit says and why, and who was in one place together for a while.
    /// </summary>
    public static class LifeLog
    {
        [ThreadStatic] static LifeWorld _indexed;
        [ThreadStatic] static int _indexedCount;
        [ThreadStatic] static Dictionary<(string, int), List<LifeEvent>> _index;

        /// <summary>Everyone's day as a list of (when they set off or were already there, the place, what for, why), in order.</summary>
        public static List<(double Time, string Place, string Doing, LifeWhy Why)> DayOf(LifeWorld world, string person, int day)
        {
            var list = new List<(double, string, string, LifeWhy)>();
            // The world's events by person and day (made once for as many as there are now): a long run's log is not every event read
            // again for every person and day.
            if (_indexed != world || _indexedCount != world.Events.Count)
            {
                _index = new Dictionary<(string, int), List<LifeEvent>>();
                foreach (var x in world.Events)
                {
                    var key = (x.Person, LifeWorld.DayOf(x.Time));
                    if (!_index.TryGetValue(key, out var those))
                        _index[key] = those = new List<LifeEvent>();
                    those.Add(x);
                }
                _indexed = world;
                _indexedCount = world.Events.Count;
            }
            if (!_index.TryGetValue((person, day), out var events))
                return list;
            foreach (var e in events)
            {
                if (e.Kind == LifeEvent.Kinds.Go || e.Kind == LifeEvent.Kinds.Do || e.Kind == LifeEvent.Kinds.Arrive && e.Time == world.Start)
                {
                    // A trip with goods is in the day's goods (the trips each made), not a line of its own each time.
                    if (e.Doing == "carry")
                        continue;
                    // Moving within a place, or a fork that changed nothing anyone would see, is not a new line.
                    if (list.Count > 0 && list[list.Count - 1].Item2 == e.Place && list[list.Count - 1].Item3 == e.Doing && list[list.Count - 1].Item4 == e.Why)
                        continue;
                    list.Add((e.Time, e.Place, e.Doing, e.Why));
                }
            }
            return list;
        }

        public static string Write(LifeWorld world, int firstDay, int days)
        {
            var town = world.Town;
            var text = new StringBuilder();
            string Who(string id) => town.Person(id) is LifePerson p && p.Name.Length > 0 ? p.Name : id == LifeWorld.PlayerId ? LifeWorld.PlayerName : id;
            string Where(string id) => town.Place(id) is LifePlace p && p.Name.Length > 0 ? p.Name : id;
            int width = town.People.Count == 0 ? 0 : town.People.Max(p => Width(Who(p.Id)));
            for (int day = firstDay; day < firstDay + days; ++day)
            {
                text.Append(Tongue.F($"第 {day + 1} 天\n"));
                if (world.HasWeather)
                    text.Append(Tongue.F($"  天气：{Weather(world, day)}\n"));
                text.Append(world.Economy(day));
                foreach (var (time, line) in world.RuleNotes(day))
                    text.Append("  ").Append(Clock(time)).Append(' ').Append(line).Append('\n');
                var lost = world.EcoLost(day).Where(x => x.Count >= .5).ToList();
                if (lost.Count > 0)
                    text.Append(Tongue.F($"  被吃掉的：{string.Join(Tongue.S("、"), lost.Select(x => x.Kind == "grain" ? Tongue.F($"老鼠吃了{world.Goods(x.Goods)?.Name ?? x.Goods} {x.Count:0}") : Tongue.F($"海鸥叼了{world.Goods(x.Goods)?.Name ?? x.Goods} {x.Count:0}")))}\n"));
                foreach (var e in world.Events.Where(e => e.Kind == LifeEvent.Kinds.Beast && LifeWorld.DayOf(e.Time) == day).OrderBy(e => e.Time))
                    text.Append(Tongue.F($"  动物：{Clock(e.Time)} {e.Doing}\n"));
                // What came from outside by the clock, and who was there when it stood.
                foreach (var line in town.Lines.Where(l => l.Stops.Count == 1 && (l.Every <= 1 || day % l.Every == l.Every - 1)))
                    foreach (double hour in line.Hours)
                    {
                        double comes = day * LifeWorld.Day + hour * LifeWorld.Hour;
                        if (comes > world.Now)
                            continue;
                        var there = town.People.Where(p => DayOf(world, p.Id, day).LastOrDefault(s => s.Time <= comes + line.Stays * LifeWorld.Minute) is var last && last.Place == line.Stops[0]).Select(p => Who(p.Id)).ToList();
                        text.Append(Tongue.F($"  班线：{Clock(comes)} {line.Name}{(line.Railed && line.Comes == null ? Tongue.S("停在") : Tongue.S("到了"))}{Where(line.Stops[0])}，{(line.Railed && line.Goes == null ? Tongue.S("到这儿为止") : Tongue.F($"{Clock(comes + line.Stays * LifeWorld.Minute)} 开走"))}{(there.Count > 0 ? Tongue.F($"；那时在的有 {string.Join(Tongue.S("、"), there.Take(8))}{(there.Count > 8 ? Tongue.F($" 等 {there.Count} 人") : "")}") : "")}\n"));
                    }
                if (world.Aging)
                    foreach (string line in world.LivesOn(day))
                        text.Append(Tongue.F($"  生老病死：{line}\n"));
                text.Append(Tongue.S("  每个人这一天：\n"));
                foreach (var person in town.People.Where(p => p.Habit.Count > 0))
                {
                    var steps = DayOf(world, person.Id, day);
                    text.Append("    ").Append(Pad(Who(person.Id), width)).Append("  ");
                    text.Append(string.Join(" · ", steps.Select(s => $"{Clock(s.Time)} {Where(s.Place)}{(s.Doing.Length > 0 ? " " + Doing(s.Doing) : "")}{(s.Why != LifeWhy.Habit ? Tongue.F($"（{Why(s.Why)}）") : "")}")));
                    text.Append('\n');
                }
                var off = world.Events.Where(e => (e.Kind == LifeEvent.Kinds.Go || e.Kind == LifeEvent.Kinds.Do) && e.Why != LifeWhy.Habit && LifeWorld.DayOf(e.Time) == day).ToList();
                text.Append(Tongue.F($"  不照习惯的：{off.Count} 次\n"));
                foreach (var e in off)
                    text.Append("    ").Append(Clock(e.Time)).Append(' ').Append(Who(e.Person)).Append(' ').Append(Why(e.Why))
                        .Append(e.Kind == LifeEvent.Kinds.Go ? Tongue.S("，去") : Tongue.S("，在")).Append(Where(e.Place)).Append(Doing(e.Doing)).Append('\n');
                var talks = world.Talks.Where(x => x.Notable && LifeWorld.DayOf(x.Time) == day).ToList();
                int told = world.Talks.Count(x => x.News != null && (x.Outcome == "told" || x.Kind == "tell") && LifeWorld.DayOf(x.Time) == day);
                text.Append(Tongue.F($"  人和人之间的事：{talks.Count} 件（另有 {world.Talks.Count(x => LifeWorld.DayOf(x.Time) == day && (x.Kind == "greet" || x.Kind == "chat"))} 次招呼和闲聊，{world.Talks.Count(x => LifeWorld.DayOf(x.Time) == day && x.Kind == "buy")} 次买东西，传了 {told} 次话）\n"));
                foreach (var x in talks)
                {
                    text.Append("    ").Append(Clock(x.Time)).Append(' ').Append(Where(x.Place)).Append("  ").Append(Describe(x, world)).Append('\n');
                    // Said by the minds: their own words.
                    if (x.Spoken)
                        foreach (var l in x.Lines)
                            text.Append(Tongue.F($"        {Who(l.Who)}：{l.Text}\n"));
                }
                var met = world.Events.Where(e => e.Kind == LifeEvent.Kinds.Met && LifeWorld.DayOf(e.Time) == day && town.Place(e.Place)?.Kind != "home").ToList();
                text.Append(Tongue.F($"  碰面（在一处待了 10 分钟以上）：{met.Count} 次\n"));
                foreach (var e in met)
                    text.Append(Tongue.F($"    {Clock(e.Time - e.Seconds)}–{Clock(e.Time)} {Who(e.Person)}、{Who(e.Other)} 在{Where(e.Place)}\n"));
                text.Append('\n');
            }
            return text.ToString();
        }

        /// <summary>What happened in a talk, in a line: who did what to whom, how it went, who saw it.</summary>
        public static string Describe(LifeTalk x, LifeWorld world, Func<string, string> name = null, bool seen = true)
        {
            name ??= world.Name;
            string a = name(x.A), b = name(x.B), n = x.Amount.ToString("0");
            string d;
            switch (x.Kind + "." + x.Outcome)
            {
                case "chat.told": d = Tongue.F($"{a}跟{b}说：{LifeLines.Tell(x.News, world, x.A, b)}"); break;
                case "credit.ok": d = Tongue.F($"{a}在{b}那儿赊账"); break;
                case "credit.refused": d = Tongue.F($"{b}不肯再给{a}赊账"); break;
                case "collect.paid": d = Tongue.F($"{a}向{b}讨账，{b}还清了 {n} 文"); break;
                case "collect.part": d = Tongue.F($"{a}向{b}讨账，{b}先还了 {n} 文"); break;
                case "collect.begged": d = Tongue.F($"{a}向{b}讨 {n} 文，{b}求再宽限几天"); break;
                case "collect.quarrel": d = Tongue.F($"{a}向{b}讨 {n} 文，吵起来了"); break;
                case "confront.quarrel": d = Tongue.F($"{a}找{b}算账（{b}在背后说过{a}），吵起来了"); break;
                case "repay.paid": d = Tongue.F($"{a}还了{b} {n} 文，还清了"); break;
                case "repay.part": d = Tongue.F($"{a}还了{b} {n} 文"); break;
                case "apologise.accepted": d = Tongue.F($"{a}给{b}赔不是，{b}接受了"); break;
                case "apologise.refused": d = Tongue.F($"{a}给{b}赔不是，{b}不领情"); break;
                case "makeup.softened": d = Tongue.F($"{a}替{name(x.Detail)}去找{b}说和{(x.Amount > 0 ? Tongue.F($"，替他还了 {n} 文") : "")}，{b}松了口"); break;
                case "makeup.refused": d = Tongue.F($"{a}替{name(x.Detail)}去找{b}说和，{b}不听"); break;
                case "snub.snub": d = Tongue.F($"{a}不理{b}"); break;
                case "payfor.ok": d = Tongue.F($"{a}替{b}还了欠{name(x.News?.Origin ?? "")}的 {n} 文"); break;
                case "apologise.ok": d = Tongue.F($"{a}给{b}赔不是"); break;
                case "bump.again": d = Tongue.F($"{a}又撞了{b}"); break;
                case "apologise.quarrel": d = Tongue.F($"{a}去给{b}赔不是，又吵起来了"); break;
                case "collect.settled": d = Tongue.F($"{a}找{b}讨账，账已经清了"); break;
                case "confront.mended": d = Tongue.F($"{a}找{b}算账，当面说开了"); break;
                case "confront.talked": d = Tongue.F($"{a}找{b}算账，话说了，没吵起来"); break;
                case "talk.talked": d = Tongue.F($"{a}找{b}谈{(x.About.Length > 0 ? Tongue.F($"“{x.About}”") : Tongue.S("事"))}"); break;
                case "talk.agreed": d = Tongue.F($"{a}找{b}谈{(x.About.Length > 0 ? Tongue.F($"“{x.About}”") : Tongue.S("事"))}，{b}应了"); break;
                case "talk.refused": d = Tongue.F($"{a}找{b}谈{(x.About.Length > 0 ? Tongue.F($"“{x.About}”") : Tongue.S("事"))}，{b}没答应"); break;
                // What people do to each other that is not right (LifeWrongs): what the town may know of it, no more.
                case "accuse.denied": d = Tongue.F($"{a}问{b}是不是拿了东西，{b}说没有"); break;
                case "accuse.blamed": d = Tongue.F($"{a}问{b}是不是拿了东西，{b}说是{name(x.Detail)}干的"); break;
                case "accuse.pointed": d = Tongue.F($"{a}问{b}是不是拿了东西，{b}说亲眼看见是{name(x.Detail)}干的"); break;
                case "accuse.wronged": d = Tongue.F($"{a}问{b}是不是拿了东西，把{b}冤枉了"); break;
                case "accuse.confessed": d = Tongue.F($"{a}当面问{b}，{b}认了"); break;
                case "accuse.quarrel": d = Tongue.F($"{a}当面问{b}，吵起来了"); break;
                case "ownup.confessed": d = Tongue.F($"{a}找{b}认了错"); break;
                case "ownup.forgiven": d = Tongue.F($"{a}找{b}认了错，{b}没跟他计较"); break;
                case "bring.cleared": d = Tongue.F($"{a}把在自己家翻出来的东西送还给{b}，{b}信他没拿"); break;
                case "bring.doubted": d = Tongue.F($"{a}把在自己家翻出来的东西送还给{b}，{b}疑心就是他拿的"); break;
                case "thank.ok": d = Tongue.F($"{a}找{b}道谢"); break;
                case "tellon.ok": d = Tongue.F($"{a}避开人，跟{b}说了件要紧事"); break;
                case "hush.paid":
                case "hush.refused": d = Tongue.F($"{a}把{b}叫到一边说了几句"); break;
                case "swindle.ok": d = Tongue.F($"{a}说家里有急用，{b}给了他 {n} 文"); break;
                case "swindle.refused": d = Tongue.F($"{a}说家里有急用，想跟{b}拿点钱，{b}没给"); break;
                case "collect.denied": d = Tongue.F($"{a}向{b}讨 {n} 文，{b}说没这回事"); break;
                case "blow.hit": d = Tongue.F($"{a}把{b}打了"); break;
                case "blow.lost": d = Tongue.F($"{a}跟{b}动了手，反被{b}打倒"); break;
                case "blow.fought": d = Tongue.F($"{a}和{b}打了起来"); break;
                case "hint.sorry": d = Tongue.F($"{a}跟{b}说都看见了，{b}说会自己去认"); break;
                case "hint.paid": d = Tongue.F($"{a}跟{b}说都看见了，{b}塞了 {n} 文，求别说出去"); break;
                case "hint.silent": d = Tongue.F($"{a}跟{b}说都看见了，{b}没作声"); break;
                case "hint.denied": d = Tongue.F($"{a}跟{b}说都看见了，{b}说看错人了"); break;
                case "deed.done": d = Tongue.F($"{a}{x.About}", "deed") + (x.Seconds >= 10 * LifeWorld.Minute ? Tongue.F($"（{Math.Round(x.Seconds / LifeWorld.Minute)} 分钟）") : "") + (x.Problems.Count > 0 ? Tongue.F($"（没做成的：{string.Join(Tongue.S("；"), x.Problems)}）") : ""); break;
                case "deed.failed": d = Tongue.F($"{a}想{x.About}，没成：{x.Ruling}"); break;
                case "talk.quarrel": d = Tongue.F($"{a}找{b}谈{(x.About.Length > 0 ? Tongue.F($"“{x.About}”") : Tongue.S("事"))}，吵起来了"); break;
                // With the player (P3, P4): what they said, someone come up to them, word passed on, paid back.
                case "say.ok":
                case "say.warm":
                case "say.cold": d = Tongue.F($"{a}跟{b}说：“{x.About}”"); break;
                case "door.opened": d = Tongue.F($"{b}敲{world.PlaceName(x.Place)}的门，{a}来开了门"); break;
                case "door.woke": d = Tongue.F($"{b}敲{world.PlaceName(x.Place)}的门，把{a}吵醒了，{a}来开了门"); break;
                case "door.refused": d = Tongue.F($"{b}敲{world.PlaceName(x.Place)}的门，{a}隔着门说{(x.About.Length > 0 ? x.About : Tongue.S("不方便"))}，没开"); break;
                case "door.ignored": d = Tongue.F($"{a}开了门，{b}没说话，{a}又关上了"); break;
                case "knock.nobody": d = Tongue.F($"{a}敲{world.PlaceName(x.Place)}的门，没人应"); break;
                case "approach.waiting":
                case "approach.answered": d = Tongue.F($"{a}去找{b}，想跟他说：{x.About}"); break;
                case "approach.ignored": d = Tongue.F($"{a}去找{b}说话，{b}不理"); break;
                case "approach.left": d = Tongue.F($"{a}去找{b}说话，{b}走开了"); break;
                case "message.told": d = Tongue.F($"{a}替{name(x.Detail)}给{b}带话：{x.About}"); break;
                case "remind.asked": d = Tongue.F($"{a}问{b}答应的事：{x.About}"); break;
                case "collect.asked": d = Tongue.F($"{a}找{b}讨账（{n} 文）"); break;
                case "buy.soldout": d = Tongue.F($"{a}想在{b}那儿买东西，卖完了"); break;
                case "lodge.ok": d = Tongue.F($"{a}在{b}那儿租了个铺位（{n} 文）"); break;
                case "lodge.refused": d = Tongue.F($"{a}想在{b}那儿赊个铺位，{b}不肯"); break;
                case "sell.ok": d = Tongue.F($"{a}把{world.Goods(x.Detail)?.Name ?? x.Detail}卖给{b}（{n} 文）"); break;
                case "borrow.ok": d = Tongue.F($"{a}向{b}借钱，{b}借了"); break;
                case "borrow.refused": d = Tongue.F($"{a}向{b}借钱，{b}不肯"); break;
                case "askwork.ok": d = Tongue.F($"{a}问{b}有没有活，{b}雇了他"); break;
                case "askwork.refused": d = Tongue.F($"{a}问{b}有没有活，{b}说不缺人"); break;
                case "quit.ok": d = Tongue.F($"{a}不在{b}那儿干了"); break;
                case "trade.ok":
                {
                    int cut = x.Detail.IndexOf(':');
                    string id = cut < 0 ? x.Detail : x.Detail.Substring(0, cut), many = cut < 0 ? "" : Tongue.F($" {x.Detail.Substring(cut + 1)} 个");
                    d = Tongue.F($"{(x.A == "ship" ? world.ShipWord == Tongue.S("船") ? Tongue.S("船上") : world.ShipWord : a)}卖给{(x.B == "ship" ? world.ShipWord == Tongue.S("船") ? Tongue.S("船上") : world.ShipWord : b)}{many}{world.Goods(id)?.Name ?? id}（{x.Amount:0.#} 文）");
                    break;
                }
                default: d = Tongue.F($"{a}和{b}：{x.Kind} {x.Outcome}"); break;
            }
            if (x.Soured)
                d += Tongue.S("，不欢而散");
            if (x.Agreements.Count > 0)
                d += Tongue.F($"；{string.Join(Tongue.S("，"), x.Agreements)}");
            return seen && x.Saw.Count > 0 ? Tongue.F($"{d}（{x.Saw.Count} 人看见）") : d;
        }

        /// <summary>
        /// The threads: for each two people with a run of things between them (talks of note, and others making it up between them), what
        /// happened, in order; then how the closeness between them moved, and how far what happened went round and how it was told.
        /// </summary>
        public static string Threads(LifeWorld world, int least = 3)
        {
            var text = new StringBuilder();
            string Pair(string a, string b) => string.CompareOrdinal(a, b) < 0 ? a + "|" + b : b + "|" + a;
            var threads = new Dictionary<string, List<LifeTalk>>(StringComparer.Ordinal);
            // Passing something on in a chat is not a thing between the two who chatted: it shows in how far the news went.
            foreach (var x in world.Talks.Where(t => t.Notable && t.Outcome != "told"))
            {
                string key = x.Kind == "makeup" ? Pair(x.B, x.Detail) : x.Kind == "payfor" ? Pair(x.B, x.News?.Origin ?? "") : Pair(x.A, x.B);
                if (!threads.TryGetValue(key, out var list))
                    threads[key] = list = new List<LifeTalk>();
                list.Add(x);
            }
            foreach (var kv in threads.Where(kv => kv.Value.Count >= least).OrderByDescending(kv => kv.Value.Count(t => t.Kind != "credit")).ThenBy(kv => kv.Key, StringComparer.Ordinal))
            {
                var ids = kv.Key.Split('|');
                var sa = world.StateOf(ids[0]);
                var sb = world.StateOf(ids[1]);
                text.Append(Tongue.F($"{world.Name(ids[0])} 和 {world.Name(ids[1])}：{kv.Value.Count} 件"));
                if (sa != null && sb != null)
                    text.Append(Tongue.F($"（到最后：{world.Name(ids[0])}对{world.Name(ids[1])} {sa.Close(ids[1]):+0.00;-0.00}，反过来 {sb.Close(ids[0]):+0.00;-0.00}）"));
                text.Append('\n');
                foreach (var x in kv.Value)
                    text.Append(Tongue.F($"  第 {LifeWorld.DayOf(x.Time) + 1} 天 {Clock(x.Time)} {world.PlaceName(x.Place)}  {Describe(x, world)}\n"));
            }
            var spread = world.News.Where(n => n.Weight >= .5).Select(n => (News: n, Knew: world.People.Where(p => p.Heard.Any(h => h.News == n)).ToList()))
                .Where(x => x.Knew.Count >= 3).OrderByDescending(x => x.Knew.Count).Take(12).ToList();
            if (spread.Count > 0)
            {
                text.Append(Tongue.S("\n传开的事（知道的人数，各怪谁）：\n"));
                foreach (var (n, knew) in spread)
                {
                    text.Append(Tongue.F($"  第 {LifeWorld.DayOf(n.Time) + 1} 天 {LifeLines.Tell(n, world)} —— {knew.Count} 人知道"));
                    bool blamed = n.Kind == "quarrel" || n.Kind == "refused" || n.Kind == "apology.refused" || n.Kind == "rumour";
                    var blames = knew.Select(p => p.Heard.First(h => h.News == n).Blames).Where(b => blamed && b.Length > 0).GroupBy(b => b).OrderByDescending(g => g.Count());
                    foreach (var g in blames)
                        text.Append(Tongue.F($"，{g.Count()} 人怪{world.Name(g.Key)}"));
                    text.Append('\n');
                }
            }
            // The houses going up (M6): what was said at each site as it went (begun, each stage done, moved in), and where it stands.
            if (world.Sites.Count > 0)
            {
                text.Append(Tongue.S("\n盖房：\n"));
                foreach (var site in world.Sites)
                {
                    text.Append(Tongue.F($"  {world.Name(site.Owner)}在 {site.Plot}：{(site.Cancelled ? Tongue.S("盖不成了") : site.Finished ? Tongue.S("盖好了") : Tongue.F($"在{LifeWorld.SiteStages[Math.Min(site.Stage, LifeWorld.SiteStages.Count - 1)]}，这一期干了 {site.Done:0.#} 个钟头"))}\n"));
                    foreach (var n in world.News.Where(n => n.Place == site.Place && n.A == site.Owner && n.Kind == "happen"))
                        text.Append(Tongue.F($"    第 {LifeWorld.DayOf(n.Time) + 1} 天 {Clock(n.Time)} {n.Text}\n"));
                }
            }
            return text.ToString();
        }

        /// <summary>How much of one person's days differ from their other days: for each day, the places and what for, in order.</summary>
        public static string Signature(LifeWorld world, string person, int day) =>
            string.Join(">", DayOf(world, person, day).Select(s => s.Place + ":" + s.Doing));

        public static string Clock(double t)
        {
            double h = LifeWorld.HourOf(t);
            int minutes = (int)Math.Floor(h * 60 + 1e-6);
            return $"{minutes / 60:00}:{minutes % 60:00}";
        }

        /// <summary>A day's weather as it turned: 00:00 晴 · 10:00 下着小雨 · 16:00 阴.</summary>
        public static string Weather(LifeWorld world, int day)
        {
            var parts = new List<string>();
            string last = "";
            for (double t = day * LifeWorld.Day; t < (day + 1) * LifeWorld.Day; t += 10 * LifeWorld.Minute)
            {
                string words = world.WeatherAt(t).Words;
                if (words != last)
                    parts.Add(Clock(t) + " " + words);
                last = words;
            }
            return string.Join(" · ", parts);
        }

        static string Why(LifeWhy why)
        {
            switch (why)
            {
                case LifeWhy.Hungry: return Tongue.S("饿了");
                case LifeWhy.Tired: return Tongue.S("困了");
                case LifeWhy.Cold: return Tongue.S("冷");
                case LifeWhy.Fuel: return Tongue.S("柴不够了");
                case LifeWhy.Lonely: return Tongue.S("闷了");
                case LifeWhy.Wander: return Tongue.S("随便走走");
                case LifeWhy.Closed: return Tongue.S("那里关着门");
                case LifeWhy.Late: return Tongue.S("坐得晚");
                case LifeWhy.Placed: return Tongue.S("放在那里");
                case LifeWhy.Avoid: return Tongue.S("躲着人");
                case LifeWhy.Upset: return Tongue.S("心里不痛快");
                case LifeWhy.Seek: return Tongue.S("去找人");
                case LifeWhy.Broke: return Tongue.S("手头紧");
                case LifeWhy.Rain: return Tongue.S("躲雨");
                case LifeWhy.Storm: return Tongue.S("起了风浪");
                case LifeWhy.Larder: return Tongue.S("家里没吃的了");
                case LifeWhy.Restock: return Tongue.S("去进货");
                case LifeWhy.Carry: return Tongue.S("扛货");
                case LifeWhy.Repair: return Tongue.S("干活的家什坏了");
                case LifeWhy.Sent: return Tongue.S("不由自主");
                case LifeWhy.Tend: return Tongue.S("照看牲口");
                case LifeWhy.Useful: return Tongue.S("想添置样东西");
                case LifeWhy.Tinker: return Tongue.S("琢磨手艺");
                case LifeWhy.Lamp: return Tongue.S("点着灯接着干");
                case LifeWhy.Nurse: return Tongue.S("照看病人");
                case LifeWhy.Mourn: return Tongue.S("送葬");
                case LifeWhy.Sell: return Tongue.S("去卖自己做的东西");
                // (What they are really there for is not to be read off them.)
                case LifeWhy.Creep: return Tongue.S("随便走走");
                case LifeWhy.Look: return Tongue.S("去看个究竟");
                default: return Tongue.S("照习惯");
            }
        }

        /// <summary>What someone is doing, in words (干活, 歇着 ...).</summary>
        public static string Doing(string doing)
        {
            switch (doing)
            {
                case "work": return Tongue.S("干活");
                case "rest": return Tongue.S("歇着");
                case "eat": return Tongue.S("吃饭");
                case "drink": return Tongue.S("喝一杯");
                case "sleep": return Tongue.S("睡觉");
                case "chat": return Tongue.S("聊天");
                case "pray": return Tongue.S("祷告");
                case "shop": return Tongue.S("买东西");
                case "fuel": return Tongue.S("买柴");
                case "carry": return Tongue.S("扛货");
                case "fetch": return Tongue.S("取货");
                case "mend": return Tongue.S("送去修");
                case "walk": return Tongue.S("走走");
                case "home": return Tongue.S("在家");
                case "stand": return Tongue.S("站着");
                case "visit": return Tongue.S("找人");
                case "feed": return Tongue.S("喂牲口");
                case "herd": return Tongue.S("放牧");
                case "search": return Tongue.S("找走丢的牲口");
                case "play": return Tongue.S("玩");
                case "forage": return Tongue.S("找吃的");
                case "nurse": return Tongue.S("照看病人");
                case "heal": return Tongue.S("看病", "doing");
                case "mourn": return Tongue.S("送葬");
                case "tinker": return Tongue.S("琢磨着做东西");
                case "look": return Tongue.S("看热闹");
                case "watch": return Tongue.S("看火");
                case "water": return Tongue.S("提水救火");
                default: return doing;
            }
        }

        static int Width(string s) => s.Sum(c => c > 0x2E80 ? 2 : 1);

        internal static string Pad(string s, int width) => s + new string(' ', Math.Max(0, width - Width(s)));
    }
}
