using System;
using System.Collections.Generic;
using GenerationGame.Text;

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
            string heard = talk.News != null && (talk.News.A == teller || talk.News.B == teller || talk.News.Origin == teller) ? "" : Tongue.S("听说");

            switch (talk.Kind + "." + talk.Outcome)
            {
                case "greet.ok":
                {
                    // A greeting and the answer that goes with it.
                    var pairs = talk.B == LifeWorld.PlayerId ? new[] { (Tongue.S("又见面了！"), ""), (Tongue.S("是你啊！"), ""), (Tongue.S("哟，你来啦。"), "") }
                        : hour < 11 ? new[] { (Tongue.F($"早啊，{b}。"), Tongue.S("早。")), (Tongue.F($"{b}，起得早啊。"), Tongue.S("哎，睡不着。")) }
                        : hour < 14 ? new[] { (Tongue.F($"{b}，吃过了？"), Tongue.S("吃过了，你呢？")), (Tongue.F($"{b}，忙着呢？"), Tongue.S("瞎忙。")) }
                        : hour < 18 ? new[] { (Tongue.F($"{b}，下午好啊。"), Tongue.S("下午好。")), (Tongue.F($"{b}，歇会儿？"), Tongue.S("歇会儿，歇会儿。")) }
                        : new[] { (Tongue.F($"{b}，晚上好。"), Tongue.S("晚上好。")), (Tongue.F($"{b}，来啦。"), Tongue.S("来啦。")) };
                    var (hello, answer) = pairs[(int)(h++ % (uint)pairs.Length)];
                    A(hello, "talk.happy");
                    if (answer.Length > 0)
                        B(answer, "talk");
                    break;
                }
                case "greet.met":
                    A(player ? Tongue.S("你好，我是外地来的。") : Pick(Tongue.S("这位面生，新来的？"), Tongue.F($"我是{a}，就住这儿。")), "talk.happy");
                    B(talk.B == LifeWorld.PlayerId ? Tongue.S("你好。") : Tongue.F($"我叫{b}。"), "talk");
                    break;
                case "greet.cold":
                    A(player ? Tongue.S("你好。") : Tongue.F($"{b}。"), "talk");
                    B(Tongue.S("……"), "stand.suspicious");
                    break;
                case "snub.snub":
                    A(Tongue.S("（扭过头去）"), "react.impatient");
                    break;
                case "chat.ok":
                {
                    if (player)
                    {
                        A(Tongue.S("最近镇上怎么样？"), "talk");
                        B(Pick(Tongue.S("还行，老样子。"), Tongue.S("没什么新鲜的。")), "talk");
                        break;
                    }
                    // Both come to look at something that stands there all of a sudden: of that.
                    if (world.StateOf(talk.A)?.Doing == "look" && world.StateOf(talk.B)?.Doing == "look")
                    {
                        var seen = new[]
                        {
                            (Tongue.S("昨天还没有呢。"), Tongue.S("可不是，一转眼的事。")), (Tongue.S("你说这是谁立的？"), Tongue.S("谁知道呢。")), (Tongue.S("看得我脖子都酸了。"), Tongue.S("往后站站就好了。")),
                            (Tongue.S("上去能看多远？"), Tongue.S("怕是整个镇子都看得见。")), (Tongue.S("往后认路倒方便了。"), Tongue.S("嗯，抬头就是。")), (Tongue.S("好好的地方，说变就变。"), Tongue.S("看惯了就好。")),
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
                        (Tongue.S("今天风大，路上人都少了。"), Tongue.S("可不是嘛，眼都睁不开。")), (Tongue.S("这几天东西又贵了。"), Tongue.S("谁说不是呢。")), (Tongue.S("家里都还好吧？"), Tongue.S("都好，都好。")),
                        (Tongue.S("昨晚没睡好。"), Tongue.S("看你眼圈都是青的。")), (Tongue.S("晚上去喝一杯？"), Tongue.S("哈哈，你请？")), (Tongue.S("听说有外地人要来。"), Tongue.S("哪儿来的？")),
                    } : new[]
                    {
                        (Tongue.S("今天风大，船回得早。"), Tongue.S("可不是嘛，浪也大。")), (Tongue.S("这几天鱼价又落了。"), Tongue.S("谁说不是呢。")), (Tongue.S("家里都还好吧？"), Tongue.S("都好，都好。")),
                        (Tongue.S("这天要下雨不下的。"), Tongue.S("憋得人难受。")), (Tongue.S("晚上去喝一杯？"), Tongue.S("哈哈，你请？")), (Tongue.S("听说要来条外地的船。"), Tongue.S("哪儿来的？")),
                    };
                    var (say, answer) = pairs[(int)(h++ % (uint)pairs.Length)];
                    A(say, "talk");
                    B(answer, "talk.happy");
                    break;
                }
                case "chat.told":
                    if (player)
                    {
                        A(Tongue.S("最近镇上有什么事？"), "talk");
                        B(heard + news, "talk");
                    }
                    else
                    {
                        A(heard + news, heard.Length > 0 ? "talk" : "talk.sad");
                        B(heard.Length > 0 ? Pick(Tongue.S("真的假的？"), Tongue.S("我就说嘛。"), Tongue.S("这话可不能乱说。"), Tongue.S("唉，怎么闹成这样。")) : Pick(Tongue.S("唉。"), Tongue.S("别往心里去。")), "react.surprised");
                    }
                    break;
                case "buy.ok":
                    A(player ? Tongue.S("来一份。") : Pick(world.Goods("bread") != null ? Tongue.S("来个面包。") : Tongue.S("给我拿一份。"), Tongue.S("老样子。"), Tongue.S("来一份。")), "talk");
                    B(Tongue.F($"{n} 文。"), "talk.happy");
                    break;
                case "credit.ok":
                    A(Tongue.S("先记账上行吗？"), "talk.embarrassed");
                    B(Tongue.S("记上了。"), "talk");
                    break;
                case "credit.refused":
                    A(Tongue.S("先记账上……"), "talk.embarrassed");
                    B(Pick(Tongue.S("账上已经不少了，现钱吧。"), Tongue.S("不能再赊了。")), "talk.bored");
                    A(Tongue.S("……"), "react.embarrassed");
                    break;
                case "collect.paid":
                    A(Tongue.F($"{b}，那笔账……"), "talk");
                    B(Tongue.F($"给，{n} 文，都在这儿了。"), "talk");
                    A(Tongue.S("好，两清了。"), "talk.happy");
                    break;
                case "collect.part":
                    A(Tongue.F($"{b}，那笔账……"), "talk");
                    B(Tongue.F($"先给你 {n} 文，剩下的过几天。"), "talk.embarrassed");
                    A(Tongue.S("那行。"), "talk");
                    break;
                case "collect.begged":
                    A(Tongue.F($"{b}，那 {n} 文，你看……"), "talk.embarrassed");
                    B(Pick(Tongue.S("再宽限几天，手头实在紧。"), Tongue.S("过几天，过几天一定还。")), "talk.sad");
                    A(Tongue.S("……那行吧。"), "react.impatient");
                    break;
                case "collect.quarrel":
                    A(Tongue.F($"{b}，欠的 {n} 文到底什么时候还？"), "talk");
                    B(talk.Saw.Count >= 2 ? Tongue.S("当着这么多人，你什么意思！") : Tongue.S("就这么信不过我？"), "talk.angry");
                    A(Tongue.S("欠账还钱，天经地义！"), "talk.angry");
                    B(Tongue.S("我又不是不还！"), "react.angry");
                    break;
                case "confront.quarrel":
                    A(Tongue.F($"{b}，你在背后说我什么了？"), "talk.angry");
                    B(Tongue.S("我说什么了？"), "talk.angry");
                    A(Tongue.S("你自己心里清楚！"), "react.angry");
                    break;
                case "repay.paid":
                    A(Tongue.F($"{b}，欠你的 {n} 文，都在这儿。"), "talk");
                    B(Tongue.S("好，两清了。"), "talk.happy");
                    break;
                case "repay.part":
                    A(Tongue.F($"{b}，先还你 {n} 文。"), "talk");
                    B(Tongue.S("嗯，不急。"), "talk");
                    break;
                case "apologise.accepted":
                    A(player ? Tongue.S("刚才对不住。") : Tongue.F($"{b}，那天是我不对。"), "talk.embarrassed");
                    B(Pick(Tongue.S("算了，都过去了。"), Tongue.S("行了，别提了。")), "talk.happy");
                    break;
                case "apologise.refused":
                    A(player ? Tongue.S("刚才对不住。") : Tongue.F($"{b}，那天……"), "talk.embarrassed");
                    B(player ? Tongue.S("哼。") : Tongue.S("你还有脸来？"), "talk.angry");
                    A(Tongue.S("……"), "react.sad");
                    break;
                case "makeup.softened":
                    A(Tongue.F($"{b}，{world.Name(talk.Detail)}那人嘴硬，心里过意不去。"), "talk");
                    if (talk.Amount > 0)
                        A(Tongue.F($"这 {n} 文，我先替他还上。"), "talk");
                    B(Tongue.S("……唉，看在你的面上。"), "talk.sad");
                    break;
                case "makeup.refused":
                    A(Tongue.F($"{b}，{world.Name(talk.Detail)}那事……"), "talk");
                    B(Tongue.S("这事你别管。"), "talk.bored");
                    break;
                case "payfor.ok":
                    A(Tongue.F($"你欠{world.Name(talk.News?.Origin ?? "")}的 {n} 文，我替你还了。"), "talk");
                    B(Tongue.S("这……我怎么谢你才好！"), "react.happy");
                    break;
                case "tell.ok":
                    A(Tongue.F($"我听说{Tell(talk.News, world, LifeWorld.PlayerId, b)}"), "talk");
                    B(Pick(Tongue.S("真的？"), Tongue.S("这我倒不知道。"), Tongue.S("唉。")), "react.surprised");
                    break;
                case "bump.ok":
                    B(Pick(Tongue.S("哎哟！看着点路！"), Tongue.S("哎！")), "react.surprised");
                    break;
                case "bump.again":
                    B(Tongue.S("又是你！"), "react.angry");
                    break;
                case "buy.soldout":
                    A(player ? Tongue.S("还有吗？") : Tongue.S("还有吗？"), "talk");
                    B(Pick(Tongue.S("今天的卖完了。"), Tongue.S("没了，明天早点来。")), "talk.sad");
                    break;
                case "knock.nobody":
                    A(Pick(Tongue.S("有人在家吗？"), Tongue.S("有人吗？")), "talk");
                    break;
                case "door.opened":
                    A(Pick(Tongue.S("谁呀？哦，是你。"), Tongue.S("来了来了。有事？")), "talk");
                    break;
                case "door.woke":
                    A(Pick(hour < 6 ? Tongue.S("谁啊……天还没亮呢。") : hour >= 20 ? Tongue.S("谁啊……这么晚了。") : Tongue.S("谁啊……"), Tongue.S("来了……什么事？")), "talk.bored");
                    break;
                case "door.refused":
                    A(talk.About.Length > 0 ? Pick(Tongue.S("这么晚了，明天再来吧。"), Tongue.S("睡下了，有事明天说。")) : Pick(Tongue.S("现在不方便，回头再说。"), Tongue.S("忙着呢，改天吧。")), "talk.bored");
                    break;
                case "door.ignored":
                    A(Pick(Tongue.S("……没事我关门了。"), Tongue.S("敲了门又不说话。")), "talk.bored");
                    break;
                case "approach.waiting":
                    A(talk.Detail == "apologise" ? Pick(Tongue.S("那天的事，是我不对。"), Tongue.S("有句话想跟你说……那天是我不好。")) : Pick(Tongue.S("哎，有空吗？有点事想跟你说。"), Tongue.S("等等，我正找你呢。")), "talk");
                    break;
                case "approach.ignored":
                    A(Pick(Tongue.S("算了。"), Tongue.S("……不理人就算了。")), "talk.bored");
                    break;
                case "approach.left":
                    A(Tongue.S("哎——"), "talk.sad");
                    break;
                case "message.told":
                    A(Tongue.F($"{world.Name(talk.Detail)}托我带话给你：{talk.About}"), "talk");
                    break;
                case "collect.asked":
                    A(Pick(Tongue.F($"那 {n} 文，说好的日子到了。"), Tongue.F($"欠我的 {n} 文，该还了吧？")), "talk");
                    break;
                case "remind.asked":
                    A(Tongue.F($"你答应我的事（{talk.About}），怎么样了？"), "talk");
                    break;
                case "borrow.ok":
                    A(Tongue.S("能借我点钱吗？"), "talk.embarrassed");
                    B(Tongue.F($"{n} 文，先拿着，七天里还我。"), "talk");
                    break;
                case "borrow.refused":
                    A(Tongue.S("能借我点钱吗？"), "talk.embarrassed");
                    B(Pick(Tongue.S("我也紧，借不了。"), Tongue.S("这个……不方便。")), "talk.bored");
                    break;
                case "talk.talked":
                    A(Pick(Tongue.S("有件事，一直想跟你说。"), Tongue.S("你有空吗？我有话跟你说。")), "talk");
                    B(Pick(Tongue.S("你说，我听着。"), Tongue.S("难为你肯告诉我。")), "talk");
                    break;
                case "talk.agreed":
                    A(Tongue.S("有件事想求你。"), "talk.embarrassed");
                    B(Pick(Tongue.S("行，我应下了。"), Tongue.S("这事我帮你。")), "talk.happy");
                    break;
                case "talk.refused":
                    A(Tongue.S("有件事想求你。"), "talk.embarrassed");
                    B(Pick(Tongue.S("这事不成。"), Tongue.S("你别为难我。")), "talk.bored");
                    break;
                case "talk.quarrel":
                    A(Tongue.S("有件事得跟你说。"), "talk");
                    B(Tongue.S("你还有脸跟我说这个？"), "talk.angry");
                    break;
                case "accuse.denied":
                    A(Tongue.S("我那东西，是不是你拿的？"), "talk.angry");
                    B(Pick(Tongue.S("你可别乱说，我没拿。"), Tongue.S("我？我连你家门都没进过。")), "talk");
                    break;
                case "accuse.blamed":
                    A(Tongue.S("我那东西，是不是你拿的？"), "talk.angry");
                    B(Tongue.F($"不是我。你去问问{world.Name(talk.Detail)}。"), "talk");
                    break;
                case "accuse.pointed":
                    A(Tongue.S("我那东西，是不是你拿的？"), "talk.angry");
                    B(Tongue.F($"你问错人了。是{world.Name(talk.Detail)}，我亲眼看见的。"), "talk");
                    break;
                case "accuse.wronged":
                    A(Tongue.S("我那东西，是不是你拿的？"), "talk.angry");
                    B(Pick(Tongue.S("你把我当什么人了！"), Tongue.S("我没拿。你竟疑心到我头上。")), "talk.sad");
                    break;
                case "accuse.confessed":
                    A(Tongue.S("你自己说，是不是你干的？"), "talk.angry");
                    B(Pick(Tongue.S("……是我。我赔你。"), Tongue.S("是我不对，我认。")), "talk.embarrassed");
                    break;
                case "accuse.quarrel":
                    A(Tongue.S("你自己干的事，还不认？"), "talk.angry");
                    B(Tongue.S("你少血口喷人！"), "talk.angry");
                    break;
                case "ownup.confessed":
                case "ownup.forgiven":
                    A(Tongue.S("那件事，是我干的。"), "talk.embarrassed");
                    B(talk.Outcome == "forgiven" ? Tongue.S("你肯来说，就算了。") : Tongue.S("……原来是你。"), talk.Outcome == "forgiven" ? "talk" : "talk.sad");
                    break;
                case "bring.cleared":
                    A(Tongue.S("这是在我家翻出来的，我一看就是你丢的那个。"), "talk");
                    B(Tongue.S("……是我的。多亏你送回来。"), "talk");
                    break;
                case "bring.doubted":
                    A(Tongue.S("这是在我家翻出来的，不知道谁放的。"), "talk");
                    B(Tongue.S("在你家？那它是自己长腿跑去的？"), "talk.angry");
                    break;
                case "thank.ok":
                    A(Tongue.S("那回的东西，是你放的吧。我记着呢。"), "talk");
                    B(Pick(Tongue.S("哪有的事。快别提了。"), Tongue.S("一点小事，你别往外说。")), "talk.embarrassed");
                    break;
                case "tellon.ok":
                    A(Tongue.S("你过来，有件事你得知道。"), "talk");
                    B(Tongue.S("……你看清楚了？"), "talk.sad");
                    break;
                case "hush.paid":
                    A(Tongue.S("那天的事，我可都看见了。"), "talk");
                    B(Tongue.F($"{n} 文，你拿着，别说出去。"), "talk.embarrassed");
                    break;
                case "hush.refused":
                    A(Tongue.S("那天的事，我可都看见了。"), "talk");
                    B(Tongue.S("你爱说就说去。"), "talk.angry");
                    break;
                case "swindle.ok":
                    A(Tongue.S("家里出了急事，能不能先帮我一把？"), "talk.sad");
                    B(Tongue.F($"{n} 文，你先拿去用。"), "talk");
                    break;
                case "swindle.refused":
                    A(Tongue.S("家里出了急事，能不能先帮我一把？"), "talk.sad");
                    B(Pick(Tongue.S("我手头也紧。"), Tongue.S("这个……我得想想。")), "talk.bored");
                    break;
                case "collect.denied":
                    A(Tongue.F($"那 {n} 文，该还了吧？"), "talk");
                    B(Tongue.S("什么钱？我可不欠你的。"), "talk.bored");
                    break;
                case "blow.hit":
                case "blow.lost":
                case "blow.fought":
                    A(Tongue.S("今天就跟你算这笔账！"), "talk.angry");
                    if (talk.Outcome != "hit")
                        B(Tongue.S("来啊！"), "talk.angry");
                    break;
                case "hint.sorry":
                    A(Tongue.S("那天的事，我都看见了。"), "talk");
                    B(Tongue.S("……我会自己去说的。"), "talk.embarrassed");
                    break;
                case "hint.paid":
                    A(Tongue.S("那天的事，我都看见了。"), "talk");
                    B(Tongue.F($"{n} 文，你拿着，别说出去。"), "talk.embarrassed");
                    break;
                case "hint.silent":
                    A(Tongue.S("那天的事，我都看见了。"), "talk");
                    B(Tongue.S("……"), "talk.embarrassed");
                    break;
                case "hint.denied":
                    A(Tongue.S("那天的事，我都看见了。"), "talk");
                    B(Tongue.S("你看错人了。"), "talk.bored");
                    break;
                case "askwork.ok":
                    A(Tongue.S("你这儿缺人手吗？"), "talk");
                    B(Tongue.F($"来吧，一天 {n} 文。"), "talk.happy");
                    break;
                case "askwork.refused":
                    A(Tongue.S("你这儿缺人手吗？"), "talk");
                    B(Pick(Tongue.S("眼下不缺人。"), Tongue.S("用不着，忙得过来。")), "talk.bored");
                    break;
                case "quit.ok":
                    A(Tongue.S("我不在这儿干了。"), "talk");
                    B(Tongue.S("那好吧。"), "talk");
                    break;
                case "sell.ok":
                    A(Tongue.S("这个你收吗？"), "talk");
                    B(Tongue.F($"{n} 文，我收了。"), "talk");
                    break;
                case "lodge.ok":
                    A(Tongue.S("今晚有铺位吗？"), "talk");
                    B(Pick(Tongue.F($"楼上还有一个，{n} 文。"), Tongue.F($"有，{n} 文一晚。")), "talk.happy");
                    break;
                case "lodge.refused":
                    A(Tongue.S("今晚的铺位，先记账上行吗？"), "talk.embarrassed");
                    B(Tongue.S("铺位得先给钱。"), "talk.bored");
                    break;
                default:
                    A(Tongue.S("……"), "talk");
                    break;
            }
            // The player worn out (very hungry, or tired out): whoever greets or chats with them sees it (P2, soft).
            if (player && (talk.Kind == "greet" || talk.Kind == "chat") && world.PlayerWorn && lines.Exists(l => l.Who == talk.B))
                B(world.PlayerHunger > 1 ? Tongue.S("你脸色不大好，饿着呢吧？") : Tongue.S("你脸色不大好，累坏了吧？"), "talk.sad");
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
                text = Tongue.Me(text, world.Name(teller));
            return text;
        }

        static string Told(LifeNews n, LifeWorld world, string blames, string hearer)
        {
            string a = world.Name(n.A), b = world.Name(n.B), place = world.PlaceName(n.Place), amount = n.Amount.ToString("0");
            switch (n.Kind)
            {
                case "quarrel":
                    if (n.Text.Length > 0)
                        return Tongue.F($"{a}和{b}在{place}吵了一架：{n.Text}。");
                    if (n.Amount > 0)
                        return blames == n.A ? Tongue.F($"{a}为了 {amount} 文钱当着人给{b}难堪。") : blames == n.B ? Tongue.F($"{b}欠{a}的钱不还，还跟人吵。") : Tongue.F($"{a}和{b}在{place}为欠账吵了一架。");
                    return blames == n.A ? Tongue.F($"{a}跑去找{b}的茬。") : blames == n.B ? Tongue.F($"{b}跟{a}吵起来了，嘴上不饶人。") : Tongue.F($"{a}和{b}在{place}吵了一架。");
                case "refused":
                    return blames == n.A ? Tongue.F($"{a}连一点账都不肯给{b}赊。") : blames == n.B ? Tongue.F($"{b}在{a}那儿赊了 {amount} 文还想赊。") : Tongue.F($"{a}不肯再给{b}赊账了。");
                case "paid":
                    return Tongue.F($"{a}把欠{b}的账还清了。");
                case "apology":
                    return Tongue.F($"{a}去给{b}赔了不是，两人和好了。");
                case "apology.refused":
                    return blames == n.A ? Tongue.F($"{a}装模作样去赔不是，{b}没理他。") : Tongue.F($"{a}去赔不是，{b}不领情。");
                case "makeup":
                    return n.Amount > 0 ? Tongue.F($"{a}替{world.Name(n.Origin)}去{b}那儿说和，还替他还了 {amount} 文。") : Tongue.F($"{a}替{world.Name(n.Origin)}去{b}那儿说和了。");
                case "payfor":
                    return Tongue.F($"那个外乡人替{b}把欠{world.Name(n.Origin)}的 {amount} 文还了。");
                case "bump":
                    return Tongue.F($"那个外乡人走路不看人，把{b}撞了。");
                case "rumour":
                    if (hearer.Length > 0 && world.Name(n.B) == hearer)
                        return Tongue.F($"{world.Name(n.Origin)}在背后说你：{n.Text}");
                    return blames == n.Origin && n.Origin.Length > 0 ? Tongue.F($"{world.Name(n.Origin)}到处说{b}的闲话：{n.Text}") : n.Text;
                case "deed":
                case "ties":
                case "fire":
                case "beast":
                case "death":
                    return n.Text.Length > 0 ? n.Text : Tongue.F($"{a}的事。");
                default:
                    // (Said in words of its own: a craft shown, something worked out, a boat broken, a house begun.)
                    return n.Text.Length > 0 ? n.Text : b.Length > 0 ? Tongue.F($"{a}和{b}的事。") : Tongue.F($"{a}的事。");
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
