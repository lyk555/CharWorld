using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using GenerationGame.Text;
using GenerationGame.WorldLife;

namespace GenerationGame.WorldMind
{
    /// <summary>
    /// What a question about one person is made from, out of the world's state and their mind: the hard facts come from the world's
    /// state at the moment of asking (3.4), never from what the mind remembers of them.
    /// </summary>
    public sealed class MindFacts
    {
        public string Id = "", Name = "";
        public double Money;
        public List<(string Who, string Name, double Amount, string Why)> Owes = new List<(string, string, double, string)>();
        public List<(string Who, string Name, double Amount, string Why)> Owed = new List<(string, string, double, string)>();
        public List<LifeHabitStep> Habit = new List<LifeHabitStep>();
        /// <summary>The day just lived (for the night): where they went, a line each.</summary>
        public List<string> Lived = new List<string>();
        /// <summary>What they took in that day, and older things that still matter.</summary>
        public List<MindMemory> Today = new List<MindMemory>(), Older = new List<MindMemory>();
    }

    /// <summary>
    /// The questions put to a resident's mind (Docs/SocialSim_Architecture_20261204.md 3.2, 3.4), written by these rules: they ask for
    /// the person to be written, not played; they give no example of what to write; the hard facts come from the world's state and
    /// are said to stand; people and places are named from lists; the shared text (the town, its places, its people, the rules) comes
    /// first and is the same for everyone, the person's own text after it and short.
    /// </summary>
    public static class MindAsks
    {
        /// <summary>The making interview (3.1, how they talk): asked once, their answers kept and shown with every later question.</summary>
        public static readonly IReadOnlyList<string> VoiceQuestions = new[]
        {
            Tongue.S("你是做什么的，做了多久了？"), Tongue.S("平常一天怎么过？"), Tongue.S("这辈子最看重什么？"), Tongue.S("最看不惯什么样的人？"),
            Tongue.S("镇上你和谁最近，和谁最不对付？"), Tongue.S("要是有人当着大家的面让你下不来台，你怎么办？"),
        };

        public static string Clock(double hour)
        {
            int minutes = (int)Math.Round(hour * 60);
            return $"{minutes / 60 % 24}:{minutes % 60:00}";
        }

        /// <summary>What the town is: its words, its places (with their spots), what one can do, its people (for naming them by id).</summary>
        public static string TownText(LifeWorld world) => Town(world);

        static string Town(LifeWorld world)
        {
            var town = world.Town;
            var text = new StringBuilder();
            if (town.About.Length > 0)
                text.Append(Tongue.F($"这座镇子：{town.About}\n"));
            text.Append(Tongue.S("地方（id：名字，种类，开的钟点，谁的；点位）：\n"));
            foreach (var p in town.Places.Where(p => p.Kind != "home"))
            {
                text.Append(Tongue.F($"- {p.Id}：{(p.Name.Length > 0 ? p.Name : p.Id)}，{p.Kind}"));
                if (p.Open != null)
                    text.Append(Tongue.F($"，{Clock(p.Open[0])}–{Clock(p.Open[1])} 开"));
                if (p.Keeper.Length > 0)
                    text.Append(Tongue.F($"，{world.Name(p.Keeper)}的"));
                var spots = town.Spots.Where(s => s.Place == p.Id).Select(s => s.Id).ToList();
                if (spots.Count > 0)
                    text.Append(Tongue.F($"；{string.Join(Tongue.S("、"), spots)}"));
                text.Append('\n');
            }
            text.Append(Tongue.S("各家：home 是他自己的家，work 是他干活的地方。\n"));
            // Free land (M6): a house can be begun there (a deed; the referee rules), then built stage by stage by whoever works at the site.
            var plots = world.FreePlots.ToList();
            if (plots.Count > 0)
                text.Append(Tongue.F($"能盖房的空地（id：名字）：{string.Join(Tongue.S("、"), plots.Select(p => Tongue.F($"{p.Id}：{(p.Name.Length > 0 ? p.Name : p.Id)}")))}。盖房：先付料钱 {LifeWorld.BuildCost.ToString("0", CultureInfo.InvariantCulture)} 文动工（亲手做的事：一个人自己就能动工，料是外头船运来的，付了料钱就算备齐，不用找谁买、找谁谈），之后要人在工地上干活，{LifeWorld.SiteStages.Count - 1} 期，一期约 {LifeWorld.StageHours.ToString("0", CultureInfo.InvariantCulture)} 个钟头的活，雨天停工；盖好了一家人搬进去。\n"));
            text.Append(Tongue.S("事情：work 干活、rest 歇着、eat 吃饭、drink 喝一杯、sleep 睡觉、chat 和人待着聊天、walk 走走、pray 祷告、shop 买东西、tinker 琢磨、试做手上正琢磨着的东西\n"));
            text.Append(Tongue.S("镇上的人（id：名字，是谁）：\n"));
            foreach (var p in town.People)
            {
                string who = p.About.Length > 0 ? p.About : p.Kind.Length > 0 ? town.Kind(p.Kind)?.Name ?? p.Kind : p.Who;
                if (world.Aging && world.StageOf(p.Id) is int stage && stage >= 0)
                    who = Tongue.F($"{(stage < LifeAges.HalfGrown ? stage == LifeAges.InArms ? Tongue.S("还抱在怀里的孩子") : Tongue.S("孩子") : stage == LifeAges.HalfGrown ? Tongue.S("半大的孩子") : who.Length > 0 ? who : stage == LifeAges.AnOld ? Tongue.S("老人") : "")}，{(int)Math.Floor(world.AgeOf(p.Id))} 岁");
                text.Append(Tongue.F($"- {p.Id}：{(p.Name.Length > 0 ? p.Name : p.Id)}{(who.Length > 0 ? Tongue.F($"，{Short(who, 40)}") : "")}\n"));
            }
            return text.ToString();
        }

        static string Short(string s, int most) => Tongue.Cut(s, most, "…");

        /// <summary>The shared text of the night (3.2: reflect on the day, plan the next).</summary>
        public static string NightSystem(LifeWorld world) =>
            Tongue.S("这是一个社会模拟。镇上每个人各由一个人来写；你写的是其中一个人今晚躺下以后想的，和他明天打算怎么过。只写这一个人：别人会怎么想、怎么做，不归你写。\n") +
                Tongue.S("规矩：\n") +
                Tongue.S("- 他身上有多少钱、欠谁的、谁欠他的、今天出了什么事，以给你的为准，不改不添。\n") +
                Tongue.S("- 手上的货、家里存的吃的、镇上的行情和船，以给你的为准：卖完了就是买不着，家里没了就是没了。\n") +
                Tongue.F($"{(world.Cells != null && world.FuelGoods != null ? Tongue.S("- 冷暖和柴也以给你的为准：没柴就生不了火，冬夜屋里就冷；冷透了的人会病。\n") : "")}{(world.Aging ? Tongue.F($"- 年纪、谁是谁的孩子、谁怀着身孕、谁得了什么病、谁已经没了，以给你的为准；一年只有 {world.DaysInYear.ToString("0", CultureInfo.InvariantCulture)} 天。小孩子的话和念头不用当大人的写。\n") : "")}- 听来的话不一定是真的：“听某某说”的是别人嘴里的，他可以信、可以疑，但别人欠谁的账、谁有什么货，只有给你的那些才是真有的。\n") +
                Tongue.S("- 他心里的气还没消的，不会因为一句好话就过去；气什么时候消，照给你的写。\n") +
                Tongue.S("- 镇上的人只有名单里这些，不添人：名单外的家人、亲戚、伙计都没有。没给你的事实不编：他有什么东西、缺什么货、和谁有过什么往事，只照给你的写；他心里的盘算、感受、猜疑可以写。\n") +
                Tongue.S("- 照他的性子、想要的、绝不做的来写。他会记仇、会算计、会怕丢脸、会嘴硬，也会心软；不用替他讲道理，也不用让事情圆满。\n") +
                Tongue.S("- 明天的安排只写和平常不一样的几段：从几点（from）到几点（to）去哪、做什么，写出缘由；没写的钟点世界照他明天平常的过法过，to 以后回到平常。照平常过就空着。只能去下面列的地方（地方或点位的 id，或 home、work），做下面列的事情。\n") +
                Tongue.S("- 世界自己会做的不用他操心：照安排去干活，打来的鱼、做出来的东西世界照行情卖给收货的人；去铺子、摊上（安排里写 shop、eat、drink）世界照价卖给他，钱不够就赊或买不着。\n") +
                Tongue.S("- deeds 只写平常日子里不做的、对别人或对世界有后果的一件事：亲手给人东西或钱、帮人干活、还钱、拿走或挪动别人的东西、毁坏、送吃的去谁家这一类，写做什么、对谁、在哪、几点以后，做不做得成世界照规矩判。alone 是要不要背着人做：写 true，他就等没人的时候去（at 那个地方，没写就是对方家里），from 可以是夜里的钟点，他会起来去；写 false，他就去找到那个人，当面做。背着人做的，会不会让人撞见、事后会不会让人知道，由世界判。干活、扫地、做饭、补网、记账、祷告这些平常的事不写 deeds（和平常一样就不用写，不一样的写进 day）。要别人点头的事（借、讲价、托人办事、拿活计抵账）先去谈（talks），谈成了再做。deeds 只能用他眼下身上有的钱和东西：身上没钱就还不了钱、给不了钱，没货就送不了货。大多数晚上没有 deeds。\n") +
                StepsText(world) +
                AimText(world) +
                Tongue.F($"{(Crafts(world) ? Tongue.S("- craft 是他在手艺上的一个主意，大多数晚上没有；要从他自己的日子里来：他会的、见过的、手边有的、这阵子的难处。do 写一样：try 想琢磨出一样镇上还没有的东西，或者一种比现在好的做法（what 琢磨什么，一句；why 图什么；from 从他会的哪样手艺来，写手艺的 id；stuff 要用的料，写货的 id；heat 要多热的火，几度，用不着火写 0；of 是哪样货的更好的做法，新东西就空）；copy 照着别人做的那样自己也做一个（of 货的 id）；stop 不琢磨了；take 往后靠哪样手艺过活、drop 不干哪样了（of 手艺的 id）；sell、unsell 自己做的哪样东西拿出来卖、不卖了（of 货的 id）；hide、show 哪样手艺不外传、不再藏着（of）；teach 晚上教一个人（of 手艺，who 人的 id）。想得出来不等于做得成：料弄不弄得到、火够不够热、做不做得成由世界判，试成要好些天，也可能试不成。琢磨、照做、教手艺都写在这儿，不写 deeds。\n") + Tongue.F($"- 料照这些货的 id 写：{GoodsNames(world)}。\n") : "")}{(Natures(world) ? NatureText(world) : "")}- 说到镇上的人，用名单里的 id。\n\n") +
                $"{Town(world)}\n" +
                Tongue.S("回一个 JSON，不要别的字：\n") +
                Tongue.S("{\"remember\":[{\"text\":\"今天值得他长记的一件事，一句\",\"weight\":0到1}],\n") +
                Tongue.S(" \"self\":\"他这阵子的近况和心里的滋味，两三句\",\n") +
                Tongue.S(" \"concerns\":[\"心里还搁着、没了结的事，一件一句\"],\n") +
                Tongue.S(" \"views\":[{\"who\":\"人的 id\",\"toward\":\"closer|cooler|same\",\"words\":\"他现在怎么看这个人，一两句\"}],\n") +
                Tongue.S(" \"plan\":\"明天打算怎么过，一句\",\n") +
                Tongue.S(" \"day\":[{\"from\":\"9:30\",\"to\":\"11:00\",\"at\":\"地方 id\",\"doing\":\"事情\",\"why\":\"一句\"}],\n") +
                Tongue.S(" \"talks\":[{\"who\":\"人的 id\",\"about\":\"想跟他当面谈的事，一句\",\"alone\":true,\"aim\":false}],\n") +
                Tongue.S(" \"aim\":{\"do\":\"new|keep|change|drop|done\",\"for\":\"\",\"next\":\"\",\"who\":\"\",\"wait\":\"\",\"what\":\"\",\"amount\":0,\"until\":0,\"why\":\"\"},\n") +
                Tongue.F($" \"deeds\":[{{\"what\":\"要亲手做的事，一句，不带他自己的名字\",\"who\":\"对谁（人的 id），没有就空\",\"at\":\"在哪（地方 id、home、work），没有就空\",\"from\":\"几点以后\",\"alone\":false,\"steps\":[{{\"do\":\"\",\"who\":\"\",\"what\":\"\",\"amount\":0,\"at\":\"\",\"of\":\"\",\"text\":\"\",\"true\":true,\"minutes\":0}}],\"cover\":\"\",\"aim\":false}}]{(Crafts(world) ? ",\n \"craft\":{\"do\":\"try|copy|stop|take|drop|sell|unsell|hide|show|teach" + (Natures(world) ? "|look|guess|join|write" : "") + "\",\"what\":\"\",\"why\":\"\",\"from\":\"\",\"of\":\"\",\"stuff\":[],\"heat\":0,\"who\":\"\"" + (Natures(world) ? ",\"force\":\"\",\"when\":\"\",\"work\":\"\",\"at\":\"\",\"drive\":\"\",\"parts\":[],\"lift\":[]" : "") + "}" : "")}}}\n") +
                Tongue.F($"remember 只挑真要紧的，没有就空；concerns 没有就空；views 只写今天让他对谁的看法起了变化的人；day 只写明天和平常不一样的几段（每段 from 到 to），照平常的不写，照平常过就空；talks 是他明天想专门去找谁当面谈的一件事（alone 是要不要避开旁人），没有就空；deeds 最多一件，没有就空；心里没有搁着的打算、今晚也没起，aim 写 null{(Crafts(world) ? Tongue.S("；craft 没有就写 null") : "")}。");

        /// <summary>Something that takes more than a day, for every mind alike: how it is kept, thought over and let go (LifeAim), and what of it the world can tell them. No example of one.</summary>
        static string AimText(LifeWorld world) =>
            Tongue.S("- aim 是他心里搁着的一个打算：一天办不完，得过些日子才见分晓的事。一个人一次只搁一个，多数人多数时候没有；要从他自己的日子里来：他想要的、放不下的、过不去的，照他的性子。写了只是他心里有数，世界不会因此变样，事还得他自己一步步去做。\n") +
                Tongue.S("- 心里没有搁着的，今晚起一个，do 写 new。已经搁着一个的，每晚都重想一次，do 写：keep 接着搁着（别的都不用写）；change 图的还是那件事，下一步、等什么、等到哪天变了（变了的写上）；drop 放下不办了（why 为什么）；done 真办成了（给你的里头写着做过了的才算，光是打定了主意不算）；new 起一个新的（心里原来有一个的，就是丢下那个换成这个）。说好的日子过了还只写 keep，就算过去了。\n") +
                Tongue.S("- 打算里 for 写图什么，一句；next 下一步做什么，一句；who 和谁有关（人的 id），没有就空；until 最多等到第几天（照给你的“第几天”数，最多往后三十天）；wait 在等什么，世界替他看着，等到了当场让他想起来，那时做不做、怎么做他再定。wait 只能写这几样里的一样：money 身上攒够 amount 文；") +
                (world.Trading ? Tongue.S("goods 手上的货 what（货的 id）攒够 amount；") : "") +
                Tongue.S("meet 碰见 who；alone 碰见 who、旁边没别人；out 路过时看见 who 家里没人，或他不在铺子里；") +
                (world.Town.Ship != null ? Tongue.F($"ship 外头的{world.ShipWord}来；") : "") +
                Tongue.S("day 到了第 amount 天。没什么可等、或者不在这几样里的，wait 空着，夜里自己想着就是。\n") +
                Tongue.S("- 明天就要为这个打算走的那一步，照常写在 talks、deeds、day 里；talks、deeds 里的，aim 写 true。打算里写过的，concerns 里不用再写。\n");

        /// <summary>What a body can do, for every mind alike: how a deed is written step by step (LifeAct). Named, and nothing said of which are right or worth doing.</summary>
        static string StepsText(LifeWorld world) =>
            Tongue.F($"- steps 是把这件事拆成身体做的动作，照先后写，一到三步，不在一处的那步写上 at（地方的 id）。每步 do 写一样：go 去（at）；watch 守着看（at 在哪，who 看谁，没有就空，minutes 多久）；take 拿（who 原是谁的，what 货的 id，拿钱就空，amount 多少；自己藏的东西取出来，who 写他自己；到 who 家去找自己丢的东西，of 写他自己）；put 放在谁家里（who、what、amount；东西是从别人那儿拿来的，of 写原是谁的）；give 交到手里（who、what、amount；给的不够数、嘴上说够了，true 写 false，自己铺子里往后卖东西这样给，who 写 *{(world.Trading ? Tongue.S("；手上没有、镇上有卖的货，照样写 give 或 put，世界让他先去照价买来") : "")}）；say 说（who 说给谁，说给在场所有人写 *；text 说的话；of 说的是谁；what 写 loss 是说听的人丢了、坏了的东西是 of 干的，bad 是说 of 别的坏话，good 是说 of 的好话，都不是就空；true 是据他自己知道，这话真不真）；hit 打（who）；spoil 毁掉（who 谁的，what、amount）；hide 藏（what、amount 是藏起来的东西；都不写就是自己躲在 at，minutes 多久）；{(world.HasFire ? Tongue.S("fire 点火、douse 泼水（at 哪儿）；") : "")}shut 往后不让一个人进自己的铺子（who）；help 帮人干活（who，minutes 多久）。这些拆不出来的事，steps 空着，另有裁判来判。cover 是万一被人撞见，他打算怎么说，没有就空。\n");

        // Whether the world has goods and ways of making them: what a mind can have ideas about.
        static bool Crafts(LifeWorld world) => world.Trading && world.Town.Makes.Count > 0;

        // Whether this world has nature going on in it (life.nature, life.ground): what a mind can see, try and join.
        static bool Natures(LifeWorld world) => Crafts(world) && world.Natural;

        /// <summary>What there is to do about nature, for every mind alike: how it is written, and what everybody knows. No example, and nothing of what there is to be found.</summary>
        static string NatureText(LifeWorld world) =>
            Tongue.S("- 这个世界有它自己的道理，和你以为的不一定一样：什么东西一碰会怎样，只有他见过、听过的才算他知道（给你的里头有）；没见过的他不知道，也别替他点破。\n") +
                Tongue.S("- craft 的 do 还可以写这几样：look 拿料试一试，看会怎么样（stuff 用哪些料，货的 id，也可以写 stone、wood、ash、cloth；heat 烧到几度，不烧写 0；force 让它受哪种劲，写劲的 id；when 非在什么时候，写 night、day、rain、dry、cold、warm，不讲究就空），看见什么由世界说；guess 他觉得见过的哪件怪事是怎么回事（of 那件事的 id，what 他的想法，一句，对不对都行）；join 拿知道的件接一台机器（work 派它干什么活；drive 什么推它；parts 从推它的那头往后一件件写 id，前一件出哪种劲，后一件就得吃哪种劲，最后一件出要它干的活；一件要吃两种劲的，写成 件+另一路，另一路从推它的写起，用 / 隔开；work 是 go、又知道有什么能让东西变轻的，lift 照样写一路；at 放在哪，地方的 id，空着就放在用得着它的地方；what 他怎么叫它）；drive 也可以写镇上一台机器的 id：在它后头接着加。做多大、用什么料、好不好使、花多少钱、值不值当，由世界算，算完告诉他；接不到头的也会告诉他差在哪；write 把会的、见过的写下来，放在他干活的地方。\n") +
                $"- {world.KnownParts()}\n";

        static string GoodsNames(LifeWorld world) => string.Join(Tongue.S("、"), world.Town.Goods.Select(g => g.Id + " " + g.Name));

        /// <summary>
        /// The shared text of the referee of an idea (Docs/CraftAndInvention_Plan_20261222.md 7.3): whether it can be made in this town
        /// with what it has, and then what it is, how it is made, what it is good for, out of the world's closed list of uses.
        /// </summary>
        public static string InventSystem(LifeWorld world) =>
            Tongue.S("这是一个社会模拟的裁判。镇上有人想琢磨出一样新东西，或者一种更好的做法。你照这座镇子的年月、料、火和手艺判它在这儿成不成得了；成得了，就说出它是个什么东西、怎么做、有什么用。\n") +
                Tongue.S("规矩：\n") +
                Tongue.F($"- 从他会的手艺往前走一步就够得着的才成。{(Natures(world) ? Tongue.S("用到了他没见过、没听过的事的") : Tongue.S("这年月的人还弄不出来的"))}、隔着好几样没有的东西的、要的料这儿没有的、火烧不到的、违反物理的，can 写 false，why 一句说清差在哪（他会知道这句）。拿不准的，照真有这门手艺的人看成不成得了来判，不因为没人做过就不成。\n") +
                Tongue.S("- 照他说的那样东西判，不换成别的；他说得笼统，就定下最合他说法的那一样。\n") +
                Tongue.S("- 用处（does）只能从这些里挑，用得上的才写，一样东西通常一两样用处：food 能吃，一份顶几顿；burns 当柴烧，一份顶几捆柴；hot 能把火烧到几度；warm 穿着、盖着少冷几成（0 到 1）；light 天黑后能照着干几个钟头活；heals 病能短几成（0 到 1）；standing 有它让人高看几分（0 到 1）；faster 有了它做哪样货快多少倍，{货或做法的 id: 1.2}；keeps 让哪样放不住的货多放几倍，{货的 id: 1.2}；stuff 能当哪样料用，一份顶几份，{货的 id: 1}；builds 盖房的料，{\"like\":像哪种料的英文词,\"faster\":盖得快几倍}；carries 能运东西的车船，{\"like\":车船的种类,\"holds\":多装几倍,\"speed\":快几倍}；lasts 用几天就用坏了。世界没有别的用处：真正的用处一样都对不上的，can 写 false。\n") +
                Tongue.S("- 数照镇上现有的比：一步只比镇上最好的强一两成，再多世界也不认。\n") +
                Tongue.S("- 是一样货的更好的做法，better 写那样货的 id，写新的 per_hour、uses、heat 里变好的，does 不写；是新东西，better 空着。\n") +
                Tongue.S("- uses 是做一个要多少料，{货的 id: 数}，只写货里有的；没列在货里、随手能弄到不花钱的（土、水、海边和地里捡的）不用写。needs 是手边得有的家伙，写东西的种类或货的 id。at 是非在哪种地方才做得了（地方的 id 或种类），哪儿都行就空。\n") +
                Tongue.S("- per_hour 一个熟手一小时做几个；hard 多难学，1 是平常，2 是难一倍；days 一个熟手天天试，要几天试得成（3 到 40）；price 一个卖几文，照料钱和工夫；keeps_days 吃的放几天，放得住的写 0；heat 要几度的火，不用火写 0。\n") +
                Tongue.F($"{(Natures(world) ? Tongue.F($"- 他想做的要是一台机器（有东西推着它，它替人干活或自己走），can 写 true，用处不写，写 join：work 派它干什么活，drive 什么推它，parts 从推它的那头往后一件件的 id（前一件出哪种劲，后一件吃哪种劲；要吃两种的写 件+另一路，另一路用 / 隔开），lift 让它变轻的那一路，at 放在哪；只用人人都会的和他见过的件，照他的意思接，接到哪算哪，不替他补上他不知道的。好不好使由世界算，你不判。不是机器的，join 写 null。{world.KnownParts()}\n") : "")}- name 他会怎么叫它，两到六个字；like 它看着像哪样平常东西，一个英文词；looks 它的样子，一句：什么料、什么形、什么颜色、多大；made 是什么做的，一个英文词；wet 淋了雨就废的写 ruins，不怕的空着。\n\n") +
                $"{(world.Town.About.Length > 0 ? Tongue.F($"这座镇子：{world.Town.About}\n") : "")}\n" +
                Tongue.S("回一个 JSON，不要别的字：\n") +
                Tongue.F($"{{\"can\":true,\"why\":\"一句\",\"better\":\"\",\"name\":\"\",\"like\":\"\",\"looks\":\"\",\"made\":\"\",\"wet\":\"\",\"does\":{{}},\"uses\":{{}},\"needs\":[],\"at\":\"\",\"heat\":0,\"per_hour\":0,\"hard\":1,\"days\":0,\"price\":0,\"keeps_days\":0{(Natures(world) ? ",\"join\":{\"work\":\"\",\"drive\":\"\",\"parts\":[],\"lift\":[],\"at\":\"\"}" : "")}}}");

        /// <summary>An idea for the referee: who has it, what they know, what they would make it of; the town's tables as they stand.</summary>
        public static MindAsk Invent(LifeWorld world, LifeIdeaAsk idea, MindFacts f)
        {
            var text = new StringBuilder();
            text.Append(world.TablesWords()).Append('\n');
            var p = world.Town.Person(idea.Who);
            string about = p == null ? "" : p.About.Length > 0 ? p.About : p.Who;
            text.Append(Tongue.F($"琢磨的人：{f.Name}{(about.Length > 0 ? Tongue.F($"，{Short(about, 60)}") : "")}\n"));
            text.Append(world.CraftWords(idea.Who));
            text.Append(Tongue.F($"他想琢磨的：{idea.What}\n"));
            if (idea.Why.Length > 0)
                text.Append(Tongue.F($"图什么：{idea.Why}\n"));
            text.Append(Tongue.F($"从哪样手艺来：{world.CraftName(idea.From)}（{idea.From}）\n"));
            if (idea.Of.Length > 0)
                text.Append(Tongue.F($"是哪样货的做法：{world.UseName(idea.Of)}（{idea.Of}）\n"));
            if (idea.Stuff.Count > 0)
                text.Append(Tongue.F($"想用的料：{string.Join(Tongue.S("、"), idea.Stuff.Select(g => Tongue.F($"{world.UseName(g)}（{g}）")))}\n"));
            if (idea.Heat > 0)
                text.Append(Tongue.F($"想用的火：{idea.Heat.ToString("0", CultureInfo.InvariantCulture)} 度\n"));
            text.Append(Tongue.S("判一判。"));
            return new MindAsk { Kind = "invent", Who = idea.Who, Day = LifeWorld.DayOf(idea.Time), System = InventSystem(world), User = text.ToString(), Facts = f, MaxTokens = 4000 };
        }

        /// <summary>The shared text of the referee (4.3): whether a deed can be done, and its consequences in the world's basic operations.</summary>
        public static string RefereeSystem(LifeWorld world) =>
            Tongue.S("这是一个社会模拟的裁判。镇上有人要亲手做一件事；你照世界的规矩判它做不做得成，做成了世界怎么变。只判这一件事本身：别人知道以后怎么想、怎么做，不归你判。\n") +
                Tongue.S("规矩：\n") +
                Tongue.S("- 钱、货、在哪、旁边有谁、谁欠谁、答应过什么，以给你的为准。没有的钱和货拿不出来。\n") +
                Tongue.S("- 要别人当场点头的事（借钱、讲价、托人办事、开口跟人要东西、拿干活抵账），这里判不成，why 写“得当面谈”；两人之间答应过的（给你的约定里有，或两人谈过、对方应了），照约定判。直接给人东西、白帮人干活、自己去做的，可以判成。\n") +
                Tongue.S("- 不问一声就拿走、挪走、毁掉别人的东西，不用谁点头，也不论该不该：只判此时此地够不够得着、做不做得了，成了就照实写后果（拿走的写成 money 或 goods，who 是东西的主人，to 是拿的人）。agreed 写东西的主人事先点过头没有：答应过、谈妥了的写 true，没有的写 false。有没有人醒、有没有人撞见、事后谁会发现，是世界自己算的，不拿它判不成。\n") +
                Tongue.S("- 给自己照行情买卖（去铺子买吃的、把打来的鱼卖给收货的）是世界自己做的，这里判不成，why 写“照常去买卖就行”。替别人买、买来送人的不一样：判成，后果写 buy；他手上没有、铺子也不在这儿都不要紧，世界让他先去照价买了，再送到那人手里。他说的吃的喝的货单里没有一样的，写货单里最像的那样。\n") +
                Tongue.S("- 世界表示不了的事（凭空变出东西、去镇外、法术）判不成。\n") +
                Tongue.S("- 事就在给你的这个时候、这个地方做：他原先想的地方、时辰不作数，不因为地方不对判不成。\n") +
                Tongue.F($"- 成了的，后果只能用这几样写，人用名单里的 id，货用货的 id：money 钱从 who 到 to，amount 文；goods 货 what 从 who 到 to，amount 件；promise who 答应 to 在 days 天里办到 what（答应给钱的写 amount）；busy who 在这儿忙 minutes 分钟；{(world.Trading ? Tongue.S("buy who 照行情买货 what amount 件，买来给 to；") : "")}seen 旁边的人看见的样子，text 一句，带名字；notice who 以后会发现的事，text 一句；build who 在空地 what（空地的 id）上动工盖房，text 照他自己的意思写盖一座什么样的房子：做什么用、几间几层、什么料、什么样子，一两句（只有名单里的空地、身上钱够料钱的才成；料钱世界自己扣，不另写 money）{(world.HasFire ? Tongue.S("；fire 在地方 what（地方 id，空就是这儿）的房子里点着火（烧不烧得起来、烧到哪是世界自己算的）；douse 往地方 what 的房子里正烧着的地方泼几桶水") : "")}{(world.Town.Things.Count > 0 ? Tongue.F($"；break 东西 what（东西的 id：{string.Join(Tongue.S("、"), world.Town.Things.Select(x => x.Id + " " + x.Name))}）坏了，text 一句怎么坏的；mend 东西 what 修好了") : "")}{(world.SceneThings.Count > 0 ? Tongue.S("；thing 对这儿能拿的东西 what（哪一种，写名字或 id；就是这个地方的那一件）做的事，text 只写一个词：take 拿在手里、give 交给 to（人的 id）、put 放到地方 to（地方 id，空就是这儿）、return 放回原处、break 砸了") : "")}{(world.HasCreatures ? Tongue.S("；animal 对牲口或野兽 what（它的 id 或名字，或哪一种）做的事，text 只写一个词：kill 打死、slaughter 宰（自己的）、chase 赶走、tie 拴住、free 放开、feed 喂、take 收养或牵走、give 送给 to") : "")}；put 把 who 手上的 what（钱就空）amount 件背着人放在 to 家里，of 写原是谁的（自己的就空）；say who 对 to（在场所有人写 *）说 text，of 说的是谁，what 写 loss（to 丢的、坏的东西是 of 干的）、bad（坏话）、good（好话）或空，true 据他自己知道真不真；hit who 打了 to；spoil 毁掉 who 的货 what（钱就空）amount 件；hide who 把 what amount 件藏起来，都不写就是自己躲着；watch who 在这儿守着看 to；shut who 往后不让 to 进自己的铺子；help who 帮 to 干活。用不上的不写。\n") +
                Tongue.S("- 动工盖房不用谁点头：料是外头运来的，付了料钱就算备齐。他要在空地上动工、买料盖屋，空地在名单里、身上钱够，就判成，写 build；说的是找谁买料，也照动工判，不写给那人的钱。\n") +
                Tongue.S("- 不写别人心里怎么想、怎么回应。\n\n") +
                $"{Town(world)}{(world.Town.Goods.Count > 0 ? Tongue.F($"货：{string.Join(Tongue.S("、"), world.Town.Goods.Select(g => g.Id + " " + g.Name))}\n") : "")}\n" +
                Tongue.S("回一个 JSON，不要别的字：\n") +
                Tongue.S("{\"ok\":true,\"why\":\"判的缘由，一句\",\"agreed\":false,\"minutes\":30,\"ops\":[{\"op\":\"money|goods|buy|promise|busy|seen|notice|…\",\"who\":\"id\",\"to\":\"id\",\"what\":\"\",\"of\":\"\",\"true\":true,\"amount\":0,\"days\":0,\"minutes\":0,\"text\":\"\"}]}\n") +
                Tongue.S("minutes 是做这件事花了多久（分钟）。");

        /// <summary>The shared text of a reaction (3.2): something just happened to him; what he makes of it, and what he does now.</summary>
        public static string ReactSystem(LifeWorld world) =>
            Tongue.S("这是一个社会模拟。镇上每个人各由一个人来写；你写的是其中一个人：刚才出了一件和他有关的事，写他此刻心里怎么想，接下来怎么办。只写这一个人：别人会怎么想、怎么做，不归你写。\n") +
                Tongue.S("规矩：\n") +
                Tongue.S("- 他身上有多少钱、欠谁的、谁欠他的、刚才出了什么事，以给你的为准，不改不添。镇上的人只有名单里这些，不添人。\n") +
                Tongue.S("- 照他的性子、想要的、绝不做的来写。他会记仇、会算计、会怕丢脸、会嘴硬，也会心软，也可以就这么算了。\n") +
                Tongue.S("- 接下来只能是三样里的一样：none 照原来的安排过；talk 现在就去找一个人当面谈（who 人的 id，about 谈什么，一句，alone 要不要避开旁人）；deed 现在亲手做一件对别人或对世界有后果的事（what 做什么，一句，不带他的名字；who 对谁，可以空；at 在哪，可以空；alone 是要不要背着人做，写 true 就等没人的时候去；要别人点头的不算，那得去谈）。\n") +
                StepsText(world) + "\n" +
                $"{Town(world)}\n" +
                Tongue.S("回一个 JSON，不要别的字：\n") +
                Tongue.S("{\"think\":\"他心里怎么想，一两句\",\"act\":\"none|talk|deed\",\"who\":\"\",\"about\":\"\",\"alone\":false,\"what\":\"\",\"at\":\"\",\"steps\":[{\"do\":\"\",\"who\":\"\",\"what\":\"\",\"amount\":0,\"at\":\"\",\"of\":\"\",\"text\":\"\",\"true\":true,\"minutes\":0}],\"cover\":\"\",\"over\":false}\n") +
                Tongue.S("over 写 true，是这件事他心里就算过去了，往后不再计较。");

        /// <summary>A reaction: who he is, what he remembers of whoever it has to do with, where he is, what just happened, his day.</summary>
        public static MindAsk React(LifeWorld world, Mind mind, MindFacts f, LifeReactAsk react)
        {
            var text = new StringBuilder();
            Person(text, world, mind, f);
            if (react.Other.Length > 0)
                Memories(text, Tongue.F($"他记得和{world.Name(react.Other)}有关的："), mind.Memories.Where(m => m.With.Contains(react.Other)).OrderByDescending(m => m.Time).Take(5).OrderBy(m => m.Time));
            text.Append(Tongue.F($"\n现在是第 {LifeWorld.DayOf(react.Time) + 1} 天 {LifeLog.Clock(react.Time)}"));
            if (react.Place.Length > 0)
                text.Append(Tongue.F($"，在{world.PlaceName(react.Place)}"));
            text.Append(Tongue.F($"。\n刚才：{react.What}\n"));
            if (react.Other.Length > 0)
                With(text, world, f.Id, react.Other);
            var plan = world.DayPlan(f.Id, LifeWorld.DayOf(react.Time));
            if (plan.Count > 0)
                text.Append(Tongue.F($"他今天原来的安排：{string.Join(" · ", plan.Select(s => Clock(s.From) + " " + s.At + " " + s.Doing))}\n"));
            text.Append(Tongue.S("他此刻怎么想，接下来怎么办？"));
            return new MindAsk { Kind = "react", Who = f.Id, Day = LifeWorld.DayOf(react.Time), System = ReactSystem(world), User = text.ToString(), Facts = f, MaxTokens = 4000 };
        }

        /// <summary>
        /// What is shared by everybody who has come to a moment they could go either way (LifeCrux): how it is answered. Nothing is said of what
        /// one might do in it, nor what would be right.
        /// </summary>
        public static string CruxSystem(LifeWorld world) =>
            Tongue.S("这是一个社会模拟。镇上每个人各由一个人来写；你写的是其中一个人：他正走到一个当口上，往哪边走都行，写他此刻心里怎么想、图什么，然后怎么办。只写这一个人：别人会怎么想、怎么做，不归你写；做了成不成、有没有人看见，也不归你写。\n") +
                Tongue.S("规矩：\n") +
                Tongue.S("- 他知道的只有给你的这些：眼前是什么样、谁在跟前、过去有过什么事，以给你的为准，不改不添。没给你的，他不知道。镇上的人只有名单里这些，不添人。\n") +
                Tongue.S("- 换一个人站在这儿，多半会是另一个样子。照他自己的性子、想要的、绝不做的、眼下的难处和从前的事来写，要让认得他的人一看就知道是他。不用替他学好，也不用替他学坏。\n") +
                Tongue.S("- 以前也到过这样的当口的，他记得自己那时怎么想、怎么做的，后来怎么样。\n") +
                Tongue.S("- 怎么办只能是这几样里的一样：none 什么也不做，照原来的过（心里动没动过念头、为什么没做，写在 think 里）；talk 去找一个人当面谈（who 人的 id，about 谈什么，一句，alone 要不要避开旁人）；deed 亲手做一件事（what 做什么，一句，不带他的名字；who 对谁，可以空；at 在哪，可以空；alone 是要不要背着人做，写 true 就等没人的时候去；要别人点头的不算，那得去谈）。眼前写明了可以走的，还可以是 leave 离开这个镇子，不回来了。\n") +
                StepsText(world) + "\n" +
                $"{Town(world)}\n" +
                Tongue.S("回一个 JSON，不要别的字：\n") +
                Tongue.S("{\"think\":\"他心里怎么想，图什么，一两句\",\"act\":\"none|talk|deed|leave\",\"who\":\"\",\"about\":\"\",\"alone\":false,\"what\":\"\",\"at\":\"\",\"steps\":[{\"do\":\"\",\"who\":\"\",\"what\":\"\",\"amount\":0,\"at\":\"\",\"of\":\"\",\"text\":\"\",\"true\":true,\"minutes\":0}],\"cover\":\"\",\"over\":false}\n") +
                Tongue.S("over 写 true，是这件事他心里就算过去了，往后不再计较；眼前是他自己搁着的打算等到了的，over 写 true 是这个打算他不办了，act 写 none 而 over 不写 true 是这回先不动，打算还搁着。");

        /// <summary>Somebody at such a moment: who he is, what he remembers of whoever it has to do with, what he came to before, what stands before him.</summary>
        public static MindAsk Crux(LifeWorld world, Mind mind, MindFacts f, LifeReactAsk at)
        {
            var text = new StringBuilder();
            Person(text, world, mind, f);
            if (at.Other.Length > 0)
                Memories(text, Tongue.F($"他记得和{world.Name(at.Other)}有关的："), mind.Memories.Where(m => m.With.Contains(at.Other)).OrderByDescending(m => m.Time).Take(6).OrderBy(m => m.Time));
            text.Append(Tongue.F($"\n现在是第 {LifeWorld.DayOf(at.Time) + 1} 天 {LifeLog.Clock(at.Time)}"));
            if (at.Place.Length > 0)
                text.Append(Tongue.F($"，在{world.PlaceName(at.Place)}（{at.Place}）"));
            text.Append(Tongue.F($"。\n眼前：{at.What}\n"));
            if (at.Other.Length > 0)
                With(text, world, f.Id, at.Other);
            if (at.Crux == "shame")
                text.Append(Tongue.S("他要走，也走得成（leave）。\n"));
            text.Append(Tongue.S("他心里怎么想，怎么办？"));
            return new MindAsk { Kind = "crux", Who = f.Id, Day = LifeWorld.DayOf(at.Time), System = CruxSystem(world), User = text.ToString(), Facts = f, MaxTokens = 4000 };
        }

        /// <summary>A deed for the referee: who does what to whom, where and when, with the facts of the two of them.</summary>
        public static MindAsk Referee(LifeWorld world, LifeDeedAsk deed, MindFacts f)
        {
            var text = new StringBuilder();
            text.Append(Tongue.F($"现在是第 {LifeWorld.DayOf(deed.Time) + 1} 天 {LifeLog.Clock(deed.Time)}，在{world.PlaceName(deed.Place)}{(deed.Saw.Count > 0 ? Tongue.F($"，旁边有 {string.Join(Tongue.S("、"), deed.Saw.Take(8).Select(id => Tongue.F($"{world.Name(id)}（{id}）")))}{(deed.Saw.Count > 8 ? Tongue.F($" 等 {deed.Saw.Count} 人") : "")}") : Tongue.S("，旁边没别人"))}{(deed.Asleep.Count > 0 ? Tongue.F($"；睡着的有 {string.Join(Tongue.S("、"), deed.Asleep.Take(8).Select(id => Tongue.F($"{world.Name(id)}（{id}）")))}") : "")}。\n"));
            // Whose place it is, and what of theirs is there: what could be taken or spoilt without a word.
            var theirs = world.PeopleOf(deed.Place).Where(id => id != deed.Who).Take(6).ToList();
            if (theirs.Count > 0)
                text.Append(Tongue.F($"这个地方是{string.Join(Tongue.S("、"), theirs.Select(id => Tongue.F($"{world.Name(id)}（{id}）")))}的。\n"));
            var laid = world.Larder(deed.Place).Where(kv => kv.Value >= 1).ToList();
            if (laid.Count > 0)
                text.Append(Tongue.F($"屋里存着：{string.Join(Tongue.S("、"), laid.Select(kv => kv.Key + " " + kv.Value.ToString("0", CultureInfo.InvariantCulture)))}\n"));
            foreach (var id in theirs.Where(x => x != deed.With && world.StateOf(x) != null))
                text.Append(Tongue.F($"{world.Name(id)}（{id}）的东西：{string.Join(Tongue.S("、"), new[] { Tongue.F($"{world.StateOf(id).Money.ToString("0", CultureInfo.InvariantCulture)} 文") }.Concat(world.Stock(id).Where(kv => kv.Value >= 1).Select(kv => kv.Key + " " + kv.Value.ToString("0", CultureInfo.InvariantCulture))))}\n"));
            // The scene's things there one could pick up (H5: the referee's `thing`).
            string things = world.ThingsAt(deed.Place);
            if (things.Length > 0)
                text.Append(Tongue.F($"这儿能拿的东西：{things}\n"));
            foreach (var id in new[] { deed.Who, deed.With }.Where(x => x.Length > 0))
            {
                // The player, once in the town (P4): who they are to the town, what they have on them, whether they are here.
                if (id == LifeWorld.PlayerId && world.Knows(id))
                {
                    var me = world.Player;
                    text.Append(Tongue.F($"对方：{world.PlayerAbout()}；身上 {me.Money.ToString("0", CultureInfo.InvariantCulture)} 文"));
                    var carried = me.Stock.Where(kv => kv.Value >= 1).ToList();
                    if (carried.Count > 0)
                        text.Append(Tongue.F($"；手上：{string.Join(Tongue.S("、"), carried.Select(kv => kv.Key + " " + kv.Value.ToString("0", CultureInfo.InvariantCulture)))}"));
                    text.Append(me.Place == deed.Place ? Tongue.S("；就在这儿") : Tongue.S("；不在这儿")).Append("\n");
                    continue;
                }
                var p = world.Town.Person(id);
                var s = world.StateOf(id);
                if (p == null || s == null)
                    continue;
                text.Append(Tongue.F($"{(id == deed.Who ? Tongue.S("做事的人：") : Tongue.S("对方："))}{world.Name(id)}（{id}）"));
                string about = p.About.Length > 0 ? p.About : p.Who;
                if (about.Length > 0)
                    text.Append(Tongue.F($"，{Short(about, 60)}"));
                text.Append(Tongue.F($"；身上 {s.Money.ToString("0", CultureInfo.InvariantCulture)} 文"));
                var stock = world.Stock(id).Where(kv => kv.Value >= 1).ToList();
                if (stock.Count > 0)
                    text.Append(Tongue.F($"；手上：{string.Join(Tongue.S("、"), stock.Select(kv => kv.Key + " " + kv.Value.ToString("0", CultureInfo.InvariantCulture)))}"));
                if (id == deed.With)
                    text.Append(s.Place == deed.Place ? Tongue.F($"；就在这儿，{LifeLog.Doing(s.Doing)}") : Tongue.S("；不在这儿"));
                text.Append("\n");
            }
            foreach (var d in world.Debts.Where(d => d.Amount > 0 && (d.Debtor == deed.Who && d.Creditor == deed.With || d.Debtor == deed.With && d.Creditor == deed.Who)))
                text.Append(Tongue.F($"{world.Name(d.Debtor)} 欠 {world.Name(d.Creditor)} {d.Amount.ToString("0", CultureInfo.InvariantCulture)} 文{(d.Why.Length > 0 ? Tongue.F($"，{d.Why}") : "")}\n"));
            var mine = world.StateOf(deed.Who);
            if (mine != null && deed.With.Length > 0)
                foreach (var plan in mine.Plans.Where(x => (x.Kind == "promise" || x.Kind == "promised") && x.Who == deed.With && x.Before > world.Now))
                    text.Append(plan.Kind == "promise" ? Tongue.S("他答应过对方：") : Tongue.S("对方答应过他：")).Append(plan.Why).Append("\n");
            // What the two of them said to each other these last days: a yes said in a talk is an agreement (a chore to work off a
            // debt, a price), though nothing was written down for it.
            if (deed.With.Length > 0)
            {
                var talks = world.Talks.Where(t => t.Spoken && t.Kind == "talk" && t.Time > deed.Time - 3 * LifeWorld.Day && t.Time <= deed.Time &&
                                                   (t.A == deed.Who && t.B == deed.With || t.A == deed.With && t.B == deed.Who)).ToList();
                foreach (var t in talks.Skip(Math.Max(0, talks.Count - 3)))
                {
                    text.Append(Tongue.F($"两人谈过：{Ago(t.Time, deed.Time)} {world.Name(t.A)}找{world.Name(t.B)}谈“{Short(t.About, 60)}”，{world.Name(t.B)}{(t.Outcome == "refused" ? Tongue.S("回绝了") : t.Outcome == "quarrel" ? Tongue.S("吵起来了") : Tongue.S("应了"))}"));
                    var last = t.Lines.Skip(Math.Max(0, t.Lines.Count - 2)).ToList();
                    if (last.Count > 0)
                        text.Append(Tongue.F($"。最后说的：{string.Join(" ", last.Select(l => Tongue.F($"{world.Name(l.Who)}：「{Short(l.Text, 120)}」")))}"));
                    text.Append("\n");
                }
            }
            text.Append(Tongue.F($"他要做的事：{deed.What}{(deed.With.Length > 0 ? Tongue.F($"（对 {world.Name(deed.With)}）") : "")}{(deed.Alone ? Tongue.S("，背着人做") : "")}\n判一判。"));
            return new MindAsk { Kind = "referee", Who = deed.Who, Day = LifeWorld.DayOf(deed.Time), System = RefereeSystem(world), User = text.ToString(), Facts = f, MaxTokens = 4000 };
        }

        /// <summary>The shared text of a year's question (Docs/LifeCycle_Plan_20261222.md 8.2): asked once a year while the years go by at once.</summary>
        public static string YearSystem(LifeWorld world) =>
            Tongue.S("这是一个社会模拟。镇上每个人各由一个人来写；日子正一年一年地过，你写的是其中一个人：过完这一年他怎么想，往后一年里几件大事他打算怎么办。只写这一个人。\n") +
                Tongue.S("规矩：\n") +
                Tongue.S("- 年纪、家里有谁、谁没了、身上多少钱、这一年出了什么事，以给你的为准，不改不添。镇上的人只有名单里这些，不添人。\n") +
                Tongue.S("- 照他的性子、想要的、绝不做的来写，照这年月这样的镇子写。\n") +
                Tongue.S("- 平常的日子不用他操心：干活、买卖、吃饭、看病世界自己照常过。这里只问几件大事：想不想要孩子（child，0 是不要，1 是很想，没成家的也写他的想法）；没成家的想跟谁成家（marry，名单里人的 id；谁都不想写 none；没想好就空；有老伴的空着）；他干的活、守的铺子往后想交给谁（heir，人的 id；没有或没想过就空）。成不成得了由世界判，对方也得愿意。\n\n") +
                $"{Town(world)}\n" +
                Tongue.S("回一个 JSON，不要别的字：\n") +
                Tongue.S("{\"remember\":[{\"text\":\"这一年值得他记一辈子的事，一句\",\"weight\":0到1}],\"self\":\"他这一年过下来的光景和心里的滋味，两三句\",\"concerns\":[\"心里搁着的事\"],\"views\":[{\"who\":\"人的 id\",\"toward\":\"closer|cooler|same\",\"words\":\"怎么看这个人，一句\"}],\"child\":0.5,\"marry\":\"\",\"heir\":\"\"}\n") +
                Tongue.S("remember 最多两件；views 最多三个。");

        /// <summary>A year's question: who he is and how he stands, and what the year brought the town and him.</summary>
        public static MindAsk Year(LifeWorld world, Mind mind, MindFacts f, int year)
        {
            var text = new StringBuilder();
            Person(text, world, mind, f);
            Memories(text, Tongue.S("他还记得的事："), f.Older);
            var of = world.Chronicle.Where(x => world.YearOf(x.Time) == year - 1).ToList();
            var own = of.Where(x => x.Who == f.Id || x.Other == f.Id || world.Blood(f.Id, x.Who) || world.SpouseOf(f.Id) == x.Who).ToList();
            text.Append('\n').Append(year == 0 ? Tongue.S("日子才开头，还没有去年。") : Tongue.F($"刚过完的这一年（{LifeAnnals.YearName(year - 1)}）")).Append('\n');
            if (own.Count > 0)
                text.Append(Tongue.F($"他自己家里：{string.Join(" ", own.Take(12).Select(x => x.Text))}\n"));
            var others = of.Except(own).ToList();
            if (others.Count > 0)
                text.Append(Tongue.F($"镇上：{string.Join(" ", others.Skip(Math.Max(0, others.Count - 14)).Select(x => x.Text))}\n"));
            text.Append(Tongue.S("他怎么想这一年，往后几件大事打算怎么办？"));
            return new MindAsk { Kind = "year", Who = f.Id, Day = LifeWorld.DayOf(world.Now), System = YearSystem(world), User = text.ToString(), Facts = f, MaxTokens = 4000 };
        }

        /// <summary>The shared text of the making interview.</summary>
        public static string VoiceSystem(LifeWorld world) =>
            Tongue.S("这是一个社会模拟。镇上每个人各由一个人来写；现在有人在问其中一个人几个问题，你写出他会怎么答：照他是谁、他的性子、他说话的样子，口语，每题一两句，用他自己的口气。镇上的人只有名单里这些，不添名单外的人；没给你的往事不编。\n\n") +
                $"{Town(world)}\n" +
                Tongue.S("回一个 JSON，不要别的字：{\"answers\":[\"第一题的回答\", \"第二题的回答\", ...]}");

        /// <summary>The shared text of an interview (10.1: someone pulled aside and asked; it does not go into the world).</summary>
        public static string InterviewSystem(LifeWorld world) =>
            Tongue.S("这是一个社会模拟。镇上每个人各由一个人来写；现在有人把其中一个人拉到一边问话，你写出他会怎么答：照他记得的、他的看法和近况，口语，一两句，用他自己的口气。他不知道的就说不知道；镇上的人只有名单里这些，不添人，没给你的事不编。只回他说的话。\n\n") +
                $"{Town(world)}";

        /// <summary>Who they are, their nature in words, how they talk, what is on them now (from the world's state), what is on their mind.</summary>
        public static void PersonText(StringBuilder text, LifeWorld world, Mind mind, MindFacts f) => Person(text, world, mind, f);

        static void Person(StringBuilder text, LifeWorld world, Mind mind, MindFacts f)
        {
            var town = world.Town;
            var p = town.Person(f.Id);
            var kind = p.Kind.Length > 0 ? town.Kind(p.Kind) : null;
            text.Append(Tongue.F($"写的人：{f.Name}（id {f.Id}）\n"));
            string about = p.About.Length > 0 ? p.About : p.Who, lives = world.LivesWords(f.Id);
            if (lives.Length > 0)
                text.Append(Tongue.F($"年纪和家里：{lives}\n"));
            if (about.Length > 0)
                text.Append(Tongue.F($"是谁：{about}{(kind != null ? Tongue.F($"（{kind.Name}）") : "")}\n"));
            string voice = p.Voice.Length > 0 ? p.Voice : kind?.Voice ?? "", wants = p.Wants.Length > 0 ? p.Wants : kind?.Wants ?? "", never = p.Never.Length > 0 ? p.Never : kind?.Never ?? "";
            if (voice.Length > 0) text.Append(Tongue.F($"说话：{voice}\n"));
            if (wants.Length > 0) text.Append(Tongue.F($"想要：{wants}\n"));
            if (never.Length > 0) text.Append(Tongue.F($"绝不：{never}\n"));
            string nature = Nature(p);
            if (nature.Length > 0)
                text.Append(Tongue.F($"性子：{nature}\n"));
            if (mind.Voice.Length > 0)
                text.Append(Tongue.S("他自己说过的话：\n"))
                    .Append($"{mind.Voice}\n");
            text.Append(Tongue.F($"近况：{(mind.Self.Length > 0 ? mind.Self : Tongue.S("（还没写过）"))}\n"));
            // His mood now, as the world has it (4.1: the world keeps the pace of feelings; what he does with it is his).
            string mood = Mood(world, p);
            if (mood.Length > 0)
                text.Append(Tongue.F($"此刻心里：{mood}\n"));
            // Cold, as the world's physics has it (Docs/WorldPhysics_Plan_20261210.md 7.6): only in a world with its cells.
            string cold = Cold(world, p);
            if (cold.Length > 0)
                text.Append(Tongue.F($"身上：{cold}\n"));
            if (mind.Concerns.Count > 0)
                text.Append(Tongue.F($"心里搁着的事：{string.Join(Tongue.S("；"), mind.Concerns)}\n"));

            // The hard facts, from the world's state (3.4).
            text.Append(Tongue.F($"以下以这些为准——身上：{f.Money.ToString("0", CultureInfo.InvariantCulture)} 文"));
            if (p.Home.Length > 0) text.Append(Tongue.F($"；家：{world.PlaceName(p.Home)}"));
            if (p.Work.Length > 0) text.Append(Tongue.F($"；干活：{world.PlaceName(p.Work)}"));
            text.Append('\n');
            // The ties agreed in talks (M5): marriage, who he works for or learns from, who works for him.
            var ties = new List<string>();
            if (world.SpouseOf(f.Id) is string spouse && spouse.Length > 0)
                ties.Add(Tongue.F($"和{world.Name(spouse)}是两口子"));
            if (world.EmployerOf(f.Id) is string boss && boss.Length > 0)
                ties.Add(Tongue.F($"在{world.Name(boss)}手下干活，一天 {(p.Wage * LifeWorld.WorkingHours).ToString("0.#", CultureInfo.InvariantCulture)} 文"));
            if (world.MasterOf(f.Id) is string master && master.Length > 0)
                ties.Add(Tongue.F($"跟{world.Name(master)}学手艺{(world.StateOf(f.Id)?.Graduated == true ? Tongue.S("，出师了") : Tongue.S("，还没出师"))}"));
            var hands = world.HandsOf(f.Id).ToList();
            if (hands.Count > 0)
                ties.Add(Tongue.F($"手下有 {string.Join(Tongue.S("、"), hands.Select(world.Name))}"));
            // A house going up (M6): where, which stage, what is left of it.
            if (world.SiteOf(f.Id) is LifeSite site)
                ties.Add(Tongue.F($"在{world.PlaceName(site.Place)}（{site.Place}）盖房，在{LifeWorld.SiteStages[Math.Min(site.Stage, LifeWorld.SiteStages.Count - 1)]}，这一期还差约 {Math.Ceiling(LifeWorld.StageHours - site.Done).ToString("0", CultureInfo.InvariantCulture)} 个钟头的活，往后还有 {(LifeWorld.SiteStages.Count - 1 - site.Stage)} 期（去工地干活写 work，地方写工地的 id）"));
            double sick = world.SickDays(f.Id);
            if (sick > 0)
                ties.Add(Tongue.F($"病着，还得 {(sick < 1 ? Tongue.S("大半天") : Tongue.F($"{Math.Round(sick).ToString("0", CultureInfo.InvariantCulture)} 天"))}才好，下不了地干活"));
            if (ties.Count > 0)
                text.Append(Tongue.F($"眼下：{string.Join(Tongue.S("；"), ties)}\n"));
            if (world.Trading)
                Trade(text, world, p);
            foreach (var o in f.Owes)
                text.Append(Tongue.F($"他欠 {o.Name}（{o.Who}）{o.Amount.ToString("0", CultureInfo.InvariantCulture)} 文{(o.Why.Length > 0 ? Tongue.F($"，{o.Why}") : "")}\n"));
            foreach (var o in f.Owed)
                text.Append(Tongue.F($"{o.Name}（{o.Who}）欠他 {o.Amount.ToString("0", CultureInfo.InvariantCulture)} 文{(o.Why.Length > 0 ? Tongue.F($"，{o.Why}") : "")}\n"));
            var state = world.StateOf(f.Id);
            // What was promised, kept by the world until it is due.
            foreach (var plan in state.Plans.Where(x => (x.Kind == "promise" || x.Kind == "promised") && x.Before > world.Now))
                text.Append(Tongue.F($"{(plan.Kind == "promise" ? Tongue.F($"他答应过{world.Name(plan.Who)}：") : Tongue.F($"{world.Name(plan.Who)}答应过他："))}{plan.Why}（还剩 {Days((plan.Before - world.Now) / LifeWorld.Day)}）\n"));
            // What they settled on and have not done: as long as it stands here, it is not (LifeAim).
            if (world.ToDoWords(f.Id) is var todo && todo.Count > 0)
                text.Append(Tongue.S("他定了要做、到现在还没做的（没做就是没做：钱没给出去，话也没说；世界替他记着，碰上机会他就去，不用再写一遍）：\n")).Append(string.Join("", todo.Select(x => $"- {x}\n")));
            // What they did, saw or had done to them that is not talked of (LifeWrongs).
            if (world.OnTheirMind(f.Id) is var minded && minded.Count > 0)
                text.Append(Tongue.F($"他心里搁着、不随便跟人说的事：{string.Join(Tongue.S("；"), minded)}\n"));
            if (world.OldScores(f.Id) is var old && old.Count > 0)
                text.Append(Tongue.F($"过去了的旧事，当时就是这样：{string.Join(Tongue.S("；"), old)}\n"));
            // The moments they could have gone either way, and did or did not (LifeCrux).
            if (world.CameToBefore(f.Id) is var before && before.Count > 0)
                text.Append(Tongue.S("他以前到过的当口：\n")).Append(string.Join("", before.Select(x => $"- {x}\n")));
            // What they have a mind to for longer than a day, and what became of the ones before (LifeAim).
            if (world.AimWords(f.Id) is var aim && aim.Length > 0)
                text.Append(Tongue.F($"他心里搁着的一个打算（跟不跟人说由他自己）：{aim}\n"));
            if (world.AimsBefore(f.Id) is var aims && aims.Count > 0)
                text.Append(Tongue.S("他以前有过的打算：\n")).Append(string.Join("", aims.Select(x => $"- {x}\n")));
            // The player too, once they live here and they have come across them (P4).
            var bonds = state.Bonds.Where(b => (b.Key != LifeWorld.PlayerId || world.PlayerLives) && Math.Abs(b.Value.Close) >= .2 || mind.Views.ContainsKey(b.Key))
                .OrderByDescending(b => Math.Abs(b.Value.Close)).Take(8).ToList();
            if (world.PlayerLives && state.Bonds.ContainsKey(LifeWorld.PlayerId))
                text.Append(Tongue.F($"镇上新来的：{world.PlayerAbout()}\n"));
            if (bonds.Count > 0)
            {
                text.Append(Tongue.S("他对人的看法：\n"));
                foreach (var b in bonds)
                {
                    string words = mind.Views.TryGetValue(b.Key, out var v) ? v : world.WhyItWas(f.Id, b.Key, b.Value.Why);
                    text.Append(Tongue.F($"- {world.Name(b.Key)}（{b.Key}）：{Close(b.Value.Close)}{(words.Length > 0 ? Tongue.F($"，{words}") : "")}\n"));
                }
            }
            // Grudges still warm (the world's: how long they last is not his to cut short).
            var sore = state.Sore.Where(s => s.Value.Until > world.Now && s.Key != LifeWorld.PlayerId).ToList();
            if (sore.Count > 0)
                text.Append(Tongue.F($"他心里的气还没消的：{string.Join(Tongue.S("；"), sore.Select(s => Tongue.F($"{world.Name(s.Key)}（{world.WhyItWas(f.Id, s.Key, s.Value.Why)}，还得 {Days(world.SoreDays(f.Id, s.Key))}才消得了）")))}\n"));
        }

        /// <summary>Whoever it has to do with: by which id they go, what is owed between the two, and what there was between them that he knows of. What is not here there was not.</summary>
        public static void With(StringBuilder text, LifeWorld world, string me, string other)
        {
            if (!(world.Town.Person(other) is LifePerson one))
                return;
            text.Append(Tongue.F($"{world.Name(other)}的 id 是 {other}{(one.Home.Length > 0 ? Tongue.F($"，家是{world.PlaceName(one.Home)}（{one.Home}）") : "")}。"));
            var owed = world.Debts.Where(d => d.Amount > 0 && (d.Debtor == me && d.Creditor == other || d.Debtor == other && d.Creditor == me)).ToList();
            text.Append(owed.Count == 0 ? Tongue.S("两人之间的账：谁也不欠谁。")
                : Tongue.F($"两人之间的账：{string.Join(Tongue.S("；"), owed.Select(d => Tongue.F($"{world.Name(d.Debtor)}欠{world.Name(d.Creditor)} {Coins(d.Amount)} 文")))}。"));
            var was = world.Between(me, other);
            text.Append(was.Count == 0 ? Tongue.S("他知道的，两家之间没有过谁对不起谁的事。\n") : Tongue.F($"他知道的，两家之间有过的事只有这些：{string.Join(Tongue.S("；"), was)}。\n"));
        }

        static string Coins(double n) => n.ToString(n < 1 ? "0.#" : "0", CultureInfo.InvariantCulture);

        /// <summary>
        /// Trade as it stands for him (Docs/SocialSim_Architecture_20261204.md 22): what he holds, how many meals are left at home, what
        /// each seller has and asks now, when the ship comes. All from the world's state: there is what there is.
        /// </summary>
        static void Trade(StringBuilder text, LifeWorld world, LifePerson p)
        {
            string Goods(string id) => world.Goods(id)?.Name ?? id;
            var stock = world.Stock(p.Id).Where(kv => kv.Value >= 1).ToList();
            if (stock.Count > 0)
                text.Append(Tongue.F($"手上的货：{string.Join(Tongue.S("、"), stock.Select(kv => Goods(kv.Key) + " " + kv.Value.ToString("0", CultureInfo.InvariantCulture)))}\n"));
            if (p.Home.Length > 0)
            {
                double meals = world.Meals(p.Home);
                text.Append(Tongue.F($"家里存的吃的：{(meals < 1 ? Tongue.S("没了") : Tongue.F($"{meals.ToString("0", CultureInfo.InvariantCulture)} 顿"))}\n"));
                // Firewood, where hearths burn it (a winter evening and night take six or seven bundles).
                if (world.FuelGoods != null && world.HasHearth(p.Home))
                {
                    double wood = world.WoodAt(p.Home);
                    text.Append(Tongue.F($"家里的柴：{(wood < 1 ? Tongue.S("没了，生不了火") : Tongue.F($"还有 {wood.ToString("0", CultureInfo.InvariantCulture)} 捆（冬天一天一夜要烧掉四五捆）"))}\n"));
                }
            }
            // What they work with (a boat, a tool) when it is not good: no work till it is mended.
            string things = world.ThingsWords(p.Id);
            if (things.Length > 0)
                text.Append(Tongue.F($"干活用的东西：{things}\n"));
            if (Crafts(world))
                text.Append(world.CraftWords(p.Id));
            string beasts = world.BeastsWords(p.Id);
            if (beasts.Length > 0)
                text.Append(Tongue.F($"养的牲口：{beasts}\n"));
            if (world.BittenOf(p.Id) >= .1)
                text.Append(Tongue.F($"身上有被咬的伤{(world.BittenOf(p.Id) >= .8 ? Tongue.S("，很重") : "")}\n"));
            if (world.HasCreatures && world.WaryNow(world.Now) > .3)
                text.Append(Tongue.S("镇上有野兽伤了人，天黑以后没人敢独自出门\n"));
            var market = new List<string>();
            foreach (var trade in world.Town.Trades)
            {
                var have = world.Stock(trade.Who);
                market.Add(Tongue.F($"{world.Name(trade.Who)}（{world.PlaceName(world.Town.Person(trade.Who)?.Work ?? "")}）{string.Join(Tongue.S("、"), trade.Sells.Select(g => Goods(g) + (have.TryGetValue(g, out double n) && n >= 1 ? Tongue.F($" {world.PriceOf(trade.Who, g).ToString("0.0", CultureInfo.InvariantCulture)} 文，还有 {n.ToString("0", CultureInfo.InvariantCulture)}") : Tongue.S(" 卖完了"))))}"));
            }
            if (market.Count > 0)
                text.Append(Tongue.F($"镇上的行情：{string.Join(Tongue.S("；"), market)}\n"));
            if (world.Town.Ship != null)
            {
                double next = world.NextShip(world.Now);
                int days = LifeWorld.DayOf(next) - LifeWorld.DayOf(world.Now);
                text.Append(Tongue.F($"外头的船：{(world.ShipIn(world.Now) ? Tongue.F($"正在{world.PlaceName(world.Town.Ship.At)}") : double.IsInfinity(next) ? Tongue.S("一时不会来") : days <= 0 ? Tongue.S("今天来") : days == 1 ? Tongue.S("明天来") : Tongue.F($"{days} 天后来"))}\n"));
            }
        }

        /// <summary>His mood in words, from the world's number (-1 to 1) and his temper: nothing when it is middling.</summary>
        /// <summary>How cold and wet he is, in words ("" when he is neither, or the world has no physics).</summary>
        public static string Cold(LifeWorld world, LifePerson p)
        {
            var s = world.StateOf(p.Id);
            if (s == null || world.Cells == null)
                return "";
            string wet = s.Soaked > .7 ? Tongue.S("浑身湿透了") : s.Soaked > .3 ? Tongue.S("衣服淋湿了") : "";
            string cold = s.Cold > 1.1 ? Tongue.S("冻透了，手脚都是僵的") : s.Cold > .7 ? Tongue.S("冷得直哆嗦") : s.Cold > .4 ? Tongue.S("有点冷") : "";
            return wet.Length > 0 && cold.Length > 0 ? Tongue.F($"{wet}，{cold}") : wet + cold;
        }

        public static string Mood(LifeWorld world, LifePerson p)
        {
            var s = world.StateOf(p.Id);
            if (s == null)
                return "";
            bool hot = p.Trait("temper") >= .6;
            if (s.Mood <= -.5)
                return hot ? Tongue.S("正窝着火，一点就着") : Tongue.S("正憋屈，心口堵得慌");
            if (s.Mood <= -.2)
                return hot ? Tongue.S("不痛快，火气在往上顶") : Tongue.S("不大痛快");
            if (s.Mood >= .4)
                return Tongue.S("心情不错");
            return "";
        }

        static string Days(double days) => days < 1 ? Tongue.S("大半天") : days < 1.5 ? Tongue.S("一天") : days < 2.5 ? Tongue.S("两天") : Tongue.F($"{Math.Round(days).ToString("0", CultureInfo.InvariantCulture)} 天");

        /// <summary>
        /// When something was, from `now`, as one would say it (a talk a few minutes ago is not "yesterday"): minutes ago within the hour,
        /// today, yesterday, or so many days ago, with the clock where it helps.
        /// </summary>
        public static string Ago(double then, double now)
        {
            double minutes = (now - then) / LifeWorld.Minute;
            int days = LifeWorld.DayOf(now) - LifeWorld.DayOf(then);
            if (minutes < 60)
                return minutes < 2 ? Tongue.S("刚才") : Tongue.F($"{Math.Round(minutes).ToString("0", CultureInfo.InvariantCulture)} 分钟前");
            if (days == 0)
                return Tongue.F($"今天 {LifeLog.Clock(then)}");
            if (days == 1)
                return Tongue.F($"昨天 {LifeLog.Clock(then)}");
            return Tongue.F($"{days.ToString(CultureInfo.InvariantCulture)} 天前");
        }

        /// <summary>How close someone is, in words (as a mind is told it).</summary>
        public static string Closeness(double c) => Close(c);

        static string Close(double c) => c >= .6 ? Tongue.S("很亲") : c >= .3 ? Tongue.S("亲近") : c > -.2 ? Tongue.S("一般") : c > -.5 ? Tongue.S("不大对付") : Tongue.S("受不了");

        internal static string Nature(LifePerson p)
        {
            var words = new List<string>();
            void Word(string trait, string high, string low)
            {
                if (!p.Nature.TryGetValue(trait, out double v)) return;
                if (v >= .65) words.Add(high);
                else if (v <= .35) words.Add(low);
            }
            Word("social", Tongue.S("爱和人待着"), Tongue.S("不大合群"));
            Word("curious", Tongue.S("好奇"), Tongue.S("不爱管闲事"));
            Word("diligent", Tongue.S("守时勤快"), Tongue.S("散漫"));
            Word("warm", Tongue.S("心软"), Tongue.S("心硬"));
            Word("proud", Tongue.S("要面子"), Tongue.S("不在乎面子"));
            Word("tact", Tongue.S("不当面让人难堪"), Tongue.S("说话不留情面"));
            Word("temper", Tongue.S("火气大"), Tongue.S("脾气好"));
            Word("talkative", Tongue.S("爱传话"), Tongue.S("嘴紧"));
            return string.Join(Tongue.S("、"), words);
        }

        static void Memories(StringBuilder text, string title, IEnumerable<MindMemory> memories)
        {
            var list = memories.ToList();
            if (list.Count == 0)
                return;
            text.Append(title).Append('\n');
            foreach (var m in list)
                text.Append(Tongue.F($"- 第 {LifeWorld.DayOf(m.Time) + 1} 天 {LifeLog.Clock(m.Time)} {m.Text}\n"));
        }

        /// <summary>
        /// What somebody has on their mind, told to them as 你 (for a talk with the player, LifeWorld.SayAsk): how they are, what weighs on
        /// them, what they mean to do today, and what they remember - what has to do with whoever is named in the player's words first,
        /// then what mattered of late.
        /// </summary>
        public static string Inside(LifeWorld world, Mind mind, string words, int most = 8)
        {
            if (mind == null)
                return "";
            string You(string text) => Tongue.Bare(text.Trim().TrimEnd('；'));
            var said = new StringBuilder();
            if (mind.Self.Length > 0)
                said.Append(Tongue.F($"你的近况：{You(mind.Self)}。\n"));
            if (mind.Concerns.Count > 0)
                said.Append(Tongue.F($"你心里搁着的事：{string.Join(Tongue.S("；"), mind.Concerns.Select(You))}。\n"));
            if (mind.DayOf(LifeWorld.DayOf(world.Now)) is MindDay today && today.Plan.Length > 0)
                said.Append(Tongue.F($"你今天的打算：{You(today.Plan)}。\n"));
            // Whoever is named, by the whole name or by the given name alone (永华 for 陈永华).
            var named = world.Town.People.Where(p => p.Id != mind.Id && p.Name.Length > 1 &&
                (words.Contains(p.Name) || (Tongue.English ? Names.Named(words, p.Name) : p.Name.Length > 2 && words.Contains(p.Name.Substring(p.Name.Length - 2))))).Take(4).ToList();
            foreach (var p in named.Where(p => mind.Views.ContainsKey(p.Id)))
                said.Append(Tongue.F($"你对{p.Name}的看法：{You(mind.Views[p.Id])}。\n"));
            bool Of(MindMemory m) => named.Any(p => m.With.Contains(p.Id) || m.Text.Contains(p.Name));
            double since = world.Now - 4 * LifeWorld.Day;
            var kept = mind.Memories.Where(Of).OrderByDescending(m => m.Time).Take(most / 2)
                .Concat(mind.Memories.Where(m => m.Time > since).OrderByDescending(m => m.Weight).ThenByDescending(m => m.Time)).Distinct().Take(most)
                .OrderBy(m => m.Time).ToList();
            if (kept.Count > 0)
                said.Append(Tongue.S("你记得：\n"))
                    .Append($"{string.Concat(kept.Select(m => Tongue.F($"- {Ago(m.Time, world.Now)}：{You(m.Text)}\n")))}");
            return said.ToString();
        }

        /// <summary>The night (3.2): at night `day` (its small hours) they look back on the day before and plan this one.</summary>
        public static MindAsk Night(LifeWorld world, Mind mind, MindFacts f, int day)
        {
            var text = new StringBuilder();
            Person(text, world, mind, f);
            text.Append(Tongue.F($"平常的一天：{string.Join(" · ", f.Habit.Select(s => Clock(s.From) + " " + Where(world, s.At) + " " + LifeLog.Doing(s.Doing)))}\n"));
            if (day > 0)
            {
                text.Append(Tongue.F($"\n今天是第 {day} 天"));
                if (world.HasWeather)
                    text.Append(Tongue.F($"，天气：{LifeLog.Weather(world, day - 1)}"));
                text.Append(Tongue.F($"。\n他这天是这样过的：{(f.Lived.Count > 0 ? string.Join(" · ", f.Lived) : Tongue.S("（照平常）"))}\n"));
            }
            Memories(text, Tongue.S("今天他看到、听到、经历的："), f.Today);
            Memories(text, Tongue.S("更早的、还记着的要紧事："), f.Older);
            text.Append(Tongue.F($"\n明天是第 {day + 1} 天"));
            // The week (M5): which day, and whether it is the day nobody works.
            string named = world.DayName(day);
            if (named.Length > 0)
                text.Append(Tongue.F($"，{named}{(world.RestDay(day) ? Tongue.S("（歇工的日子：铺子作坊不开，只有吃喝的照开；上午做礼拜）") : "")}"));
            if (world.Festival(day))
                text.Append(Tongue.S("，过节（全镇歇工，下午都到广场上去）"));
            // The season, and the turn into the next one (its first day).
            string season = world.SeasonName(day);
            if (season.Length > 0)
                text.Append(Tongue.F($"，{season}{(world.DayOfSeason(day) == 1 && day > 0 ? Tongue.F($"（入{(Tongue.English ? season : season.Substring(0, 1))}的头一天）") : "")}"));
            if (world.HasWeather)
                text.Append(Tongue.F($"，早上看天：{world.WeatherAt(day * LifeWorld.Day + 6 * LifeWorld.Hour).Words}"));
            // How cold it is out, where the world has its physics: the small hours and the afternoon of the coming day.
            if (world.Cells != null && !double.IsNaN(world.OutdoorsAt(day * LifeWorld.Day)))
                text.Append(Tongue.F($"，外头天亮前约 {world.OutdoorsAt(day * LifeWorld.Day + 5 * LifeWorld.Hour).ToString("0", CultureInfo.InvariantCulture)} 度、午后约 {world.OutdoorsAt(day * LifeWorld.Day + 15 * LifeWorld.Hour).ToString("0", CultureInfo.InvariantCulture)} 度"));
            text.Append(Tongue.S("。写出他今晚想的，和明天的安排。"));
            return new MindAsk { Kind = "night", Who = f.Id, Day = day, System = NightSystem(world), User = text.ToString(), Facts = f, Quick = true };
        }

        static string Where(LifeWorld world, string at) =>
            at == "home" ? Tongue.S("家") : at == "work" ? Tongue.S("干活的地方") : world.Town.Spot(at) is LifeSpot s ? world.PlaceName(s.Place) : world.PlaceName(at);

        public static MindAsk Voice(LifeWorld world, Mind mind, MindFacts f)
        {
            var text = new StringBuilder();
            Person(text, world, mind, f);
            text.Append(Tongue.S("\n问他：\n"));
            for (int i = 0; i < VoiceQuestions.Count; ++i)
                text.Append(i + 1).Append(". ").Append(VoiceQuestions[i]).Append('\n');
            return new MindAsk { Kind = "voice", Who = f.Id, System = VoiceSystem(world), User = text.ToString(), Facts = f, MaxTokens = 2000 };
        }

        public static MindAsk Interview(LifeWorld world, Mind mind, MindFacts f, string question)
        {
            var text = new StringBuilder();
            Person(text, world, mind, f);
            Memories(text, Tongue.S("他记得的："), f.Older.Concat(f.Today).OrderBy(m => m.Time));
            text.Append(Tongue.F($"\n现在是第 {LifeWorld.DayOf(world.Now) + 1} 天 {LifeLog.Clock(world.Now)}。有人问他：{question}"));
            return new MindAsk { Kind = "interview", Who = f.Id, Day = LifeWorld.DayOf(world.Now), System = InterviewSystem(world), User = text.ToString(), Facts = f, MaxTokens = 1200 };
        }
    }
}
