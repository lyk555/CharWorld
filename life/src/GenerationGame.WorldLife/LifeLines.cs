using System;
using System.Collections.Generic;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// What people say in a talk, and how a piece of news is told (Docs/LivingWorld_Plan_20261128.md 7.5: without a model they say
    /// lines written beforehand). These are the program's own few for each kind of talk and how it went; the residents' agent will
    /// write each person's (L4), the model can speak for them (L5). Which line is said is chosen by a hash of the talk, the same every
    /// time. The lines share the talk's minutes evenly, each with the motion it is said with (the people's own talk and react motions).
    /// </summary>
    public static class LifeLines
    {
        public static void Write(LifeTalk talk, LifeWorld world)
        {
            string a = world.Name(talk.A), b = world.Name(talk.B);
            var lines = new List<(string Who, string Text, string Motion)>();
            void A(string text, string motion = "talk") => lines.Add((talk.A, text, motion));
            void B(string text, string motion = "talk") => lines.Add((talk.B, text, motion));
            uint h = Hash(talk.A + "|" + talk.B + "|" + talk.Kind + "|" + Math.Floor(talk.Time));
            string Pick(params string[] options) => options[(int)(h++ % (uint)options.Length)];
            double hour = LifeWorld.HourOf(talk.Time);
            string n = talk.Amount.ToString("0");
            bool player = talk.A == LifeWorld.PlayerId;
            // Who tells the news: the one who began a chat, or the resident the player chats with.
            string teller = player && talk.Kind == "chat" ? talk.B : talk.A, hearer = teller == talk.A ? talk.B : talk.A;
            string news = talk.News != null ? Tell(talk.News, world, teller, world.Name(hearer)) : "";
            // Their own affair is told as theirs, not as hearsay.
            string heard = talk.News != null && (talk.News.A == teller || talk.News.B == teller || talk.News.Origin == teller) ? "" : "听说";

            switch (talk.Kind + "." + talk.Outcome)
            {
                case "greet.ok":
                {
                    // A greeting and the answer that goes with it.
                    var pairs = talk.B == LifeWorld.PlayerId ? new[] { ("又见面了！", ""), ("是你啊！", ""), ("哟，你来啦。", "") }
                        : hour < 11 ? new[] { ($"早啊，{b}。", "早。"), ($"{b}，起得早啊。", "哎，睡不着。") }
                        : hour < 14 ? new[] { ($"{b}，吃过了？", "吃过了，你呢？"), ($"{b}，忙着呢？", "瞎忙。") }
                        : hour < 18 ? new[] { ($"{b}，下午好啊。", "下午好。"), ($"{b}，歇会儿？", "歇会儿，歇会儿。") }
                        : new[] { ($"{b}，晚上好。", "晚上好。"), ($"{b}，来啦。", "来啦。") };
                    var (hello, answer) = pairs[(int)(h++ % (uint)pairs.Length)];
                    A(hello, "talk.happy");
                    if (answer.Length > 0)
                        B(answer, "talk");
                    break;
                }
                case "greet.met":
                    A(player ? "你好，我是外地来的。" : Pick("这位面生，新来的？", $"我是{a}，就住这儿。"), "talk.happy");
                    B(talk.B == LifeWorld.PlayerId ? "你好。" : $"我叫{b}。", "talk");
                    break;
                case "greet.cold":
                    A(player ? "你好。" : $"{b}。", "talk");
                    B("……", "stand.suspicious");
                    break;
                case "snub.snub":
                    A("（扭过头去）", "react.impatient");
                    break;
                case "chat.ok":
                {
                    if (player)
                    {
                        A("最近镇上怎么样？", "talk");
                        B(Pick("还行，老样子。", "没什么新鲜的。"), "talk");
                        break;
                    }
                    // Both come to look at something that stands there all of a sudden: of that.
                    if (world.StateOf(talk.A)?.Doing == "look" && world.StateOf(talk.B)?.Doing == "look")
                    {
                        var seen = new[]
                        {
                            ("昨天还没有呢。", "可不是，一转眼的事。"), ("你说这是谁立的？", "谁知道呢。"), ("看得我脖子都酸了。", "往后站站就好了。"),
                            ("上去能看多远？", "怕是整个镇子都看得见。"), ("往后认路倒方便了。", "嗯，抬头就是。"), ("好好的地方，说变就变。", "看惯了就好。"),
                        };
                        var (first, then) = seen[(int)(h++ % (uint)seen.Length)];
                        A(first, "talk");
                        B(then, "talk");
                        break;
                    }
                    // (Of boats and fish only where a ship puts in and fish is sold.)
                    bool port = world.Town.Ship is LifeShip ship && world.VehicleKind(ship.Vehicle)?.Goes == "water" && world.Goods("fish") != null;
                    var pairs = !port ? new[]
                    {
                        ("今天风大，路上人都少了。", "可不是嘛，眼都睁不开。"), ("这几天东西又贵了。", "谁说不是呢。"), ("家里都还好吧？", "都好，都好。"),
                        ("昨晚没睡好。", "看你眼圈都是青的。"), ("晚上去喝一杯？", "哈哈，你请？"), ("听说有外地人要来。", "哪儿来的？"),
                    } : new[]
                    {
                        ("今天风大，船回得早。", "可不是嘛，浪也大。"), ("这几天鱼价又落了。", "谁说不是呢。"), ("家里都还好吧？", "都好，都好。"),
                        ("这天要下雨不下的。", "憋得人难受。"), ("晚上去喝一杯？", "哈哈，你请？"), ("听说要来条外地的船。", "哪儿来的？"),
                    };
                    var (say, answer) = pairs[(int)(h++ % (uint)pairs.Length)];
                    A(say, "talk");
                    B(answer, "talk.happy");
                    break;
                }
                case "chat.told":
                    if (player)
                    {
                        A("最近镇上有什么事？", "talk");
                        B(heard + news, "talk");
                    }
                    else
                    {
                        A(heard + news, heard.Length > 0 ? "talk" : "talk.sad");
                        B(heard.Length > 0 ? Pick("真的假的？", "我就说嘛。", "这话可不能乱说。", "唉，怎么闹成这样。") : Pick("唉。", "别往心里去。"), "react.surprised");
                    }
                    break;
                case "buy.ok":
                    A(player ? "来一份。" : Pick(world.Goods("bread") != null ? "来个面包。" : "给我拿一份。", "老样子。", "来一份。"), "talk");
                    B($"{n} 文。", "talk.happy");
                    break;
                case "credit.ok":
                    A("先记账上行吗？", "talk.embarrassed");
                    B("记上了。", "talk");
                    break;
                case "credit.refused":
                    A("先记账上……", "talk.embarrassed");
                    B(Pick("账上已经不少了，现钱吧。", "不能再赊了。"), "talk.bored");
                    A("……", "react.embarrassed");
                    break;
                case "collect.paid":
                    A($"{b}，那笔账……", "talk");
                    B($"给，{n} 文，都在这儿了。", "talk");
                    A("好，两清了。", "talk.happy");
                    break;
                case "collect.part":
                    A($"{b}，那笔账……", "talk");
                    B($"先给你 {n} 文，剩下的过几天。", "talk.embarrassed");
                    A("那行。", "talk");
                    break;
                case "collect.begged":
                    A($"{b}，那 {n} 文，你看……", "talk.embarrassed");
                    B(Pick("再宽限几天，手头实在紧。", "过几天，过几天一定还。"), "talk.sad");
                    A("……那行吧。", "react.impatient");
                    break;
                case "collect.quarrel":
                    A($"{b}，欠的 {n} 文到底什么时候还？", "talk");
                    B(talk.Saw.Count >= 2 ? "当着这么多人，你什么意思！" : "就这么信不过我？", "talk.angry");
                    A("欠账还钱，天经地义！", "talk.angry");
                    B("我又不是不还！", "react.angry");
                    break;
                case "confront.quarrel":
                    A($"{b}，你在背后说我什么了？", "talk.angry");
                    B("我说什么了？", "talk.angry");
                    A("你自己心里清楚！", "react.angry");
                    break;
                case "repay.paid":
                    A($"{b}，欠你的 {n} 文，都在这儿。", "talk");
                    B("好，两清了。", "talk.happy");
                    break;
                case "repay.part":
                    A($"{b}，先还你 {n} 文。", "talk");
                    B("嗯，不急。", "talk");
                    break;
                case "apologise.accepted":
                    A(player ? "刚才对不住。" : $"{b}，那天是我不对。", "talk.embarrassed");
                    B(Pick("算了，都过去了。", "行了，别提了。"), "talk.happy");
                    break;
                case "apologise.refused":
                    A(player ? "刚才对不住。" : $"{b}，那天……", "talk.embarrassed");
                    B(player ? "哼。" : "你还有脸来？", "talk.angry");
                    A("……", "react.sad");
                    break;
                case "makeup.softened":
                    A($"{b}，{world.Name(talk.Detail)}那人嘴硬，心里过意不去。", "talk");
                    if (talk.Amount > 0)
                        A($"这 {n} 文，我先替他还上。", "talk");
                    B("……唉，看在你的面上。", "talk.sad");
                    break;
                case "makeup.refused":
                    A($"{b}，{world.Name(talk.Detail)}那事……", "talk");
                    B("这事你别管。", "talk.bored");
                    break;
                case "payfor.ok":
                    A($"你欠{world.Name(talk.News?.Origin ?? "")}的 {n} 文，我替你还了。", "talk");
                    B("这……我怎么谢你才好！", "react.happy");
                    break;
                case "tell.ok":
                    A("我听说" + Tell(talk.News, world, LifeWorld.PlayerId, b), "talk");
                    B(Pick("真的？", "这我倒不知道。", "唉。"), "react.surprised");
                    break;
                case "bump.ok":
                    B(Pick("哎哟！看着点路！", "哎！"), "react.surprised");
                    break;
                case "bump.again":
                    B("又是你！", "react.angry");
                    break;
                case "buy.soldout":
                    A(player ? "还有吗？" : "还有吗？", "talk");
                    B(Pick("今天的卖完了。", "没了，明天早点来。"), "talk.sad");
                    break;
                case "knock.nobody":
                    A(Pick("有人在家吗？", "有人吗？"), "talk");
                    break;
                case "door.opened":
                    A(Pick("谁呀？哦，是你。", "来了来了。有事？"), "talk");
                    break;
                case "door.woke":
                    A(Pick(hour < 6 ? "谁啊……天还没亮呢。" : hour >= 20 ? "谁啊……这么晚了。" : "谁啊……", "来了……什么事？"), "talk.bored");
                    break;
                case "door.refused":
                    A(talk.About.Length > 0 ? Pick("这么晚了，明天再来吧。", "睡下了，有事明天说。") : Pick("现在不方便，回头再说。", "忙着呢，改天吧。"), "talk.bored");
                    break;
                case "door.ignored":
                    A(Pick("……没事我关门了。", "敲了门又不说话。"), "talk.bored");
                    break;
                case "approach.waiting":
                    A(talk.Detail == "apologise" ? Pick("那天的事，是我不对。", "有句话想跟你说……那天是我不好。") : Pick("哎，有空吗？有点事想跟你说。", "等等，我正找你呢。"), "talk");
                    break;
                case "approach.ignored":
                    A(Pick("算了。", "……不理人就算了。"), "talk.bored");
                    break;
                case "approach.left":
                    A("哎——", "talk.sad");
                    break;
                case "message.told":
                    A($"{world.Name(talk.Detail)}托我带话给你：{talk.About}", "talk");
                    break;
                case "collect.asked":
                    A(Pick($"那 {n} 文，说好的日子到了。", $"欠我的 {n} 文，该还了吧？"), "talk");
                    break;
                case "remind.asked":
                    A($"你答应我的事（{talk.About}），怎么样了？", "talk");
                    break;
                case "borrow.ok":
                    A("能借我点钱吗？", "talk.embarrassed");
                    B($"{n} 文，先拿着，七天里还我。", "talk");
                    break;
                case "borrow.refused":
                    A("能借我点钱吗？", "talk.embarrassed");
                    B(Pick("我也紧，借不了。", "这个……不方便。"), "talk.bored");
                    break;
                case "askwork.ok":
                    A("你这儿缺人手吗？", "talk");
                    B($"来吧，一天 {n} 文。", "talk.happy");
                    break;
                case "askwork.refused":
                    A("你这儿缺人手吗？", "talk");
                    B(Pick("眼下不缺人。", "用不着，忙得过来。"), "talk.bored");
                    break;
                case "quit.ok":
                    A("我不在这儿干了。", "talk");
                    B("那好吧。", "talk");
                    break;
                case "sell.ok":
                    A("这个你收吗？", "talk");
                    B($"{n} 文，我收了。", "talk");
                    break;
                case "lodge.ok":
                    A("今晚有铺位吗？", "talk");
                    B(Pick($"楼上还有一个，{n} 文。", $"有，{n} 文一晚。"), "talk.happy");
                    break;
                case "lodge.refused":
                    A("今晚的铺位，先记账上行吗？", "talk.embarrassed");
                    B("铺位得先给钱。", "talk.bored");
                    break;
                default:
                    A("……", "talk");
                    break;
            }
            // The player worn out (very hungry, or tired out): whoever greets or chats with them sees it (P2, soft).
            if (player && (talk.Kind == "greet" || talk.Kind == "chat") && world.PlayerWorn && lines.Exists(l => l.Who == talk.B))
                B(world.PlayerHunger > 1 ? "你脸色不大好，饿着呢吧？" : "你脸色不大好，累坏了吧？", "talk.sad");
            lines.RemoveAll(l => l.Text.Length == 0);
            talk.Lines.Clear();
            double each = lines.Count == 0 ? 0 : talk.Seconds / lines.Count;
            for (int i = 0; i < lines.Count; ++i)
                talk.Lines.Add(new LifeLine { Who = lines[i].Who, Text = lines[i].Text, Motion = lines[i].Motion, At = i * each, Seconds = each });
        }

        /// <summary>
        /// A piece of news as `teller` would tell it to `hearer` (named): whom the teller blames shapes how it is said. Without a teller
        /// (the town log), as it happened.
        /// </summary>
        public static string Tell(LifeNews n, LifeWorld world, string teller = "", string hearer = "")
        {
            string blames = "";
            if (teller.Length > 0)
            {
                var state = teller == LifeWorld.PlayerId ? world.Player : world.StateOf(teller);
                var heard = state?.Heard.Find(x => x.News == n);
                blames = heard?.Blames ?? "";
            }
            string text = Told(n, world, blames, hearer);
            // Told by one of the two (or whoever said it first): they say "I".
            if (teller.Length > 0 && teller != LifeWorld.PlayerId && (n.A == teller || n.B == teller || n.Origin == teller))
                text = text.Replace(world.Name(teller), "我");
            return text;
        }

        static string Told(LifeNews n, LifeWorld world, string blames, string hearer)
        {
            string a = world.Name(n.A), b = world.Name(n.B), place = world.PlaceName(n.Place), amount = n.Amount.ToString("0");
            switch (n.Kind)
            {
                case "quarrel":
                    if (n.Amount > 0)
                        return blames == n.A ? $"{a}为了 {amount} 文钱当着人给{b}难堪。" : blames == n.B ? $"{b}欠{a}的钱不还，还跟人吵。" : $"{a}和{b}在{place}为欠账吵了一架。";
                    return blames == n.A ? $"{a}跑去找{b}的茬。" : blames == n.B ? $"{b}跟{a}吵起来了，嘴上不饶人。" : $"{a}和{b}在{place}吵了一架。";
                case "refused":
                    return blames == n.A ? $"{a}连一点账都不肯给{b}赊。" : blames == n.B ? $"{b}在{a}那儿赊了 {amount} 文还想赊。" : $"{a}不肯再给{b}赊账了。";
                case "paid":
                    return $"{a}把欠{b}的账还清了。";
                case "apology":
                    return $"{a}去给{b}赔了不是，两人和好了。";
                case "apology.refused":
                    return blames == n.A ? $"{a}装模作样去赔不是，{b}没理他。" : $"{a}去赔不是，{b}不领情。";
                case "makeup":
                    return n.Amount > 0 ? $"{a}替{world.Name(n.Origin)}去{b}那儿说和，还替他还了 {amount} 文。" : $"{a}替{world.Name(n.Origin)}去{b}那儿说和了。";
                case "payfor":
                    return $"那个外乡人替{b}把欠{world.Name(n.Origin)}的 {amount} 文还了。";
                case "bump":
                    return $"那个外乡人走路不看人，把{b}撞了。";
                case "rumour":
                    if (hearer.Length > 0 && world.Name(n.B) == hearer)
                        return $"{world.Name(n.Origin)}在背后说你：{n.Text}";
                    return blames == n.Origin && n.Origin.Length > 0 ? $"{world.Name(n.Origin)}到处说{b}的闲话：{n.Text}" : n.Text;
                case "deed":
                case "ties":
                case "fire":
                case "beast":
                case "death":
                    return n.Text.Length > 0 ? n.Text : $"{a}的事。";
                default:
                    // (Said in words of its own: a craft shown, something worked out, a boat broken, a house begun.)
                    return n.Text.Length > 0 ? n.Text : b.Length > 0 ? $"{a}和{b}的事。" : $"{a}的事。";
            }
        }

        /// <summary>FNV-1a: the same number for the same text in every run (string.GetHashCode is not).</summary>
        static uint Hash(string s)
        {
            uint h = 2166136261;
            foreach (char c in s)
                h = (h ^ c) * 16777619;
            return h;
        }
    }
}
