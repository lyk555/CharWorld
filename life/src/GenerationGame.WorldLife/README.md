# WorldLife：建好的世界里住的人

建造模式的场景里住的人按代码存，在一张世界状态表里过日子，彼此打交道（`Docs/LivingWorld_Plan_20261128.md` 第 4、6.1、7.2 到 7.4 节）。不依赖引擎：.NET 里测，能不开画面快进几天。

- **层：** 核心层，不引用 Unity（`noEngineReferences`）；引用 `GenerationGame.Lua`。
- **放在哪：** 场景文件夹的 `life/`，和 `project/` 并排、不在里面：`project/` 是场景 Agent 的文件、建出场景，场景按代码存时整个拿去算键；人改了不该让场景重做。
  - `life.lua`：这个世界自己的（谁住在这里、家、干活的地方、性子、平常的一天）。现在手写，以后居民 Agent 写。
  - `placed.lua`：程序写的：玩家放进来的人和请走的人（`life.leave`）。两份在一个沙盒里先后跑，程序从不改 `life.lua`。
  - `rules.json`、`rules.lua`：这个世界自己的规则（数、材料、弥漫的东西；什么时候就怎样），上帝 Agent 经 `world.law`、`world.matter`、`world.drift`、`world.rules` 写，没有就是底子。
  - `played.json`：程序写的（建造模式的 `WorldPeople`）：钟走到哪了、玩家做过什么（时刻、哪种、对谁；自己说的话和对方的回答）。世界状态表每次从头按同一个种子过、到那些时刻把玩家做的事再做一遍，所以回来时镇子还是走时的样子。
  - 每个人的人物代码在 `life/people/<id>/`（`build.lua` 和它用到的 Lua）；放进来的人是一份复制，放进来时是什么样就一直是什么样。
- **坐标：** 场景的米和 Blender 的轴（Z 朝上）；朝向是从 +X 逆时针的度数，和场景的机位一样。

## 生活代码

```lua
life.place{ id = 'bakery', name = '面包铺', kind = 'bakery', at = {5.2, -41.4, 6}, face = -12, open = {6, 14}, keeper = 'zhou', inside = true }
life.spot{ id = 'bakery.counter', place = 'bakery', at = {5.4, -41.4, 6}, face = -12 }
life.place{ id = 'h.zhou', kind = 'home', at = {-5.0, -26.7, 11}, inside = true }
life.person{ id = 'zhou', name = '老周', code = 'people/zhou', home = 'h.zhou', work = 'bakery', nature = { social = .7, diligent = .9 } }
life.habit('zhou', { { from = '4:30', at = 'work', doing = 'work' }, { from = 8, at = 'bakery.counter', doing = 'work' },
  { from = 19, at = 'tavern', doing = 'drink' }, { from = '21:30', at = 'home', doing = 'sleep' } })
life.person{ id = 'p1', name = '开花店的姑娘', code = 'people/p1', at = {-8.5, -8.2, 11.38}, face = 226.8 }   -- 放在那里的：站着

-- 埋下的事（L3）
life.person{ id = 'tie', name = '老铁', code = 'people/tie', home = 'h.tie', work = 'smithy', money = 2, wage = .9, cost = .45,
  nature = { proud = .85, temper = .65, warm = .4 } }
life.bond('zhou', 'tie', .45, '二十年的邻居')          -- 两边一样；第五个数是反过来的那一边
life.owes('tie', 'zhou', 28, '三个月的面包账')
life.knows('wu', { about = 'lin', text = '林嫂往船具里掺次货。', bad = true })
life.plan('zhou', { kind = 'collect', who = 'tie', why = '铺子也紧了' })
```

- **地方** `life.place`：`at` 是到了站的地方（门口、广场中间）；`inside` 进去了就看不见；`open` 开门的钟点（关着门的，不是铺主的人不去）；`kind` 程序认得几种：`home`、`tavern`、`bakery`、`food`（能吃）、`square`、`market`、`quay`（有人的地方，闷了去）、`church`、`shop`、`yard`、`view`（随便走走会去）。
- **天气** `life.weather{ clear, cloudy, rain, storm, lasts, spells }`：晴、阴、雨、风浪各占多少时候（几个 0 到 1 的份，不必加起来是 1）；`lasts` 是天气大约几个钟头变一回（默认 8）；`spells` 定死某天某几个钟头是什么天（`{ day = 3, from = 6, to = 20, sky = 'storm' }`，过了 24 是第二天）；有季节的镇子每季可以有自己的份（`autumn = { storm = .12, ... }`）。没写就一直是晴天。写一次。
- **季节** `life.calendar{ ..., season = 7, starts = 'summer' }`：一季几天、头一天是哪季；冬天的雨和风浪落的是雪（`life.weather` 写明冬天平均高于 4 度的暖地方，落的还是雨）。
- **有顶的** `life.place{ shelter = true }`：没进屋、但淋不着的地方（廊下、棚子）。进屋的地方、家、写了 `building` 的地方本来就算有顶。
- **点位** `life.spot`：地方里一个人站的位置；一个点位同时只站一个人。
- **这是什么时候、什么地方的镇子** `life.town{ about }`：一句话，人物 Agent 捏每个人时跟着那句话一起给它（`LifeMaking.Request`），它看不到场景，靠这句给人穿合乎时代的衣服；只改这句不会重捏。
- **一类人** `life.kind{ id, name, who }`（L4）：一类人的样子是一句话，人物 Agent 捏成一份人物代码（`kinds/<id>/build.lua`），按 `character.variant()` 出这一类的每一个。
- **人** `life.person`：样子三种给法，`who`（一句话，人物 Agent 捏进 `people/<id>`）、`kind`（是哪一类里的，第几个按写的先后，或 `variant = n`），或 `code`（直接给人物代码的文件夹：玩家放的、手写的）；`home`、`work` 是地方；`nature` 几个 0 到 1 的数，程序读 `social`（爱和人待着）、`curious`（爱到处看）、`diligent`（守时）、`warm`（心软、好说话）、`proud`（要面子）、`tact`（不当面让人下不来台）、`temper`（火气）、`talkative`（爱传话），没写的算 0.5，别的留着。`money` 身上的钱（文，默认 20），`wage` 干一小时活挣的，`cost` 干一小时活的本钱；有活又都没写的，一小时挣 0.6。没有家只有 `at` 的人站在那里。
- **关系** `life.bond(a, b, 亲疏, 缘由[, 反过来])`：亲疏从 -1 到 1；**欠账** `life.owes(欠的人, 债主, 数, 缘由)`；**嘴上说的** `life.knows(谁, { about, text, bad })`：一句话，说的是谁、是不是坏话；**打算** `life.plan(谁, { kind, who, other, why })`：`collect`（讨账）、`avoid`（躲着）、`apologise`（去赔不是）、`makeup`（替 `other` 去跟 `who` 说和）、`talk`（去找 `who` 谈 `why` 说的那件事：开了居民的心时由两边说，没开时是一次闲聊）。
- **习惯** `life.habit`：平常的一天，按钟点排；`at` 是地方、点位或 `"home"`、`"work"`；`doing` 程序认得 `work`、`rest`、`eat`、`drink`、`sleep`、`chat`、`walk`、`pray`、`shop`。
- 错了这一行就报错，说是哪个文件哪一行；名字指不到东西的，跑完说是哪个、有哪些。不猜。

## 世界状态表

`LifeWorld`：全镇的人在一张世界状态表里过日子，时间是从第一天零点起的游戏秒。每人只有下一个时刻（到了，或者手上这件事做完）；每件事做完是一个岔口，程序按规则选下一件：

- 照习惯（每段的钟点每天错开一点，越守时错得越少）；长的一段中间也有岔口（空闲约一小时一次、干活两小时一次），需要可以在中间冒出来。
- 饿了：在家吃、或者去开着的能吃的地方（在自己能吃的铺子里干活的就地吃）；困了：回家睡；闷了（空闲时）：去有人的地方，人越多越想去；好奇的空闲时随便走走；关着门的不去（半小时内开门的照去）；该睡了还在酒馆、旁边有人的，爱热闹的再坐一会。
- 几样打分，加一点按种子的噪声，取最高的。所以每天大体一样又不全一样；同一份代码、同一个种子、同样的路，每次一模一样（噪声是种子、第几个人、过了几个岔口的散列）。
- 走路的时间按路长：`ILifeRoutes`（没有场景时直线乘 1.3），`ILifePaths` 还给拐点，人沿着街走（游戏里是导航网格，见 `LifePlay/NavRoutes`）。`Pace` 是世界的钟比走路快几倍：世界状态表里一段路的时间乘它，身体在屏幕上走多久，世界状态表里就走多久。
- 同在一处待了十分钟以上的两个人记一次碰面（先走的那个离开时记）。
- **天气**（`LifeWeather`，方案第 25 节）：从第一天零点起两个钟头一段，每段要么照旧、要么按 `life.weather` 的份重抽一回，`spells` 盖在上面；只看种子，和谁住在这、主角做了什么都无关，从哪个钟点开始算、看到的天都一样（`WeatherAt`）。下雨：露天的地方（没顶的广场、码头、市场）除了干活不待，去有顶的地方或回家（`躲雨`），干活照干；起风浪：谁也不出门，在屋里的就待着，露天的活也停了（`起了风浪`），停工就没工钱。有 `building` 的地方下雨时人进屋（酒馆门外的酒桌、面包铺门口的台面），雨停了出来。天变的时候被淋着的人几分钟里就重新想，躲雨的人雨停后再想。镇志每天一行天气；雨棚、摊子的遮阳布只挡雨不挡风浪（`OnlyCover`、`Dry`）：小雨时棚下的人照旧待着，起风浪棚下也算淋着、收摊停工。天说变就变时（`Sudden`，上帝 Agent 一句话叫来的雨）淋着的人用跑的（`Hurries`、`Hastens`）。问模型时告诉他外头的天和季节。画面要的（`SkyShown`、`SeasonShown`，方案第 26 节）：此刻的云、雨、风、地面湿不湿、是不是雪，换天时一个钟头里慢慢过去、雨停后地面三个钟头才干；季节在一季最后几天慢慢转到下一季。
- `Join` / `Leave`：跑着的时候有人来、有人走。

## 上帝的手和规则

- **`LifeHands`**：上帝 Agent 的 `world.*`（Lua）。宿主用 `Extra` 换掉或添上要用场景、要捏人的那几样，`On` 让动世界的事回到画面的线程。规则里的 `w` 是同一套，少了捏人和写规则。
- **`LifeRules`**：数的表（`Laws`：名字、底子、范围、管什么）、材料、弥漫的东西；`Into` 把它们写进物理的各份选项。`LifeTown.Rules` 带着它；数都是底子时，选项和没有这一层时一位不差。
- **`LifeRuleBook`**：`rules.lua`。`Comes` 是世界走到某一种时刻时叫规则的口子，没有规则时什么都不做。一条规则出错或超过步数就停，`RulesStopped` 说为什么。`LifeDriftRule` 是弥漫的东西每格跑的那条式子。

## 买卖（写了 `life.goods` 的镇子）

`LifeTrade`（架构方案第 22、23 节）：东西只记数，在人手上和各家米缸里。`life.goods{ id, name, price, food }`、`life.make{ who 或 kind, makes, per_hour, uses, rain }`（干活时做出来）、`life.trade{ who, sells, buys, keep }`（在干活的地方卖；keep 是想留的数，价跟着存货走）、`life.ship{ at, every, from, to, sells, buys }`（外头的船，风浪天不来）、`life.larder(家, { ... })`、`life.town{ upkeep }`（每人每天的开销）。家里没吃的出去买，卖完了吃不上；自己做自己卖的不拿凭空的工钱，码头的只在有船时有，铺子里的伙计由铺主付；一家人晚上合一个钱袋。镇志每天多“买卖”两行。没写这些的镇子和原来一样。

`LifeCarry`（物理方案第 33 节，W1）：东西有地方。`life.goods` 可以再写 `size`（handful、hand、armful、load、cask）、`per`（一个装几份）、`pack`（叫什么）、`made`、`keeps`（几天坏）、`wet = 'ruins'`。有 size 的从船上按整袋整桶买，卸在码头堆着（`LifePile`），在那里干活、不做东西不做买卖的人一趟趟扛进物主卖货的地方，物主按趟付工钱；没人扛物主自己去。露天堆着怕湿的淋雨就废；有 keeps 的每夜照存了几天坏，卖的吃的先去最旧的，天冷放得久。镇志多“码头上”“天黑还堆着”“淋了雨废了”“坏了”几行。没写这些的镇子一字不差。

`LifeFurniture`（物理方案第 34 节）：场景的代码问出来的家具（场景的 `asked/` 里每件有 kind 的答案：`{building, kind, at, facing, size, seats, outside}`），`LifeTown.TakeFurniture` 接住，`FurnitureOf(地方)` 是那栋房子的、露天的地方是 15 米内的摊子和井。`LifeWorld.Laid(地方)` 从数现算货搁在哪件上：卖的先上柜台或摊子，再货架、箱子，放不下的在地上；袋、桶、抱的立在地上；家里吃的在箱子和桶里，柴在炉边。不是状态，不进存档。

`LifeDoors`（物理方案第 36 节，W4）：门。场景的门扇照关着的样子单独建、问出铰链（`SceneAgent` 的 `SceneLeaf`），画面上有人走近才转开（建造模式的 `DoorsShown`）；世界说一栋的门对主角开不开：`StandsOpen`（里头有对外开门的地方、在钟点里，和格子里那道门同一个说法）、`PlayerMayPass`（开着，或者是他租铺位、干活的地方，或者刚有人给他开过门，或者他就在里头）。居民照世界的安排走，门对他们总开。`KnockDeed`（detail 是哪栋）：里头醒着的来（看铺子的、住这儿的先），都睡着吵醒一个、他记一笔；冷淡的、夜里被吵醒又不熟的隔着门回一句不开；开了门让他进半个钟头、在门口站五分钟（`DoorWait`）等他开口，开口或进门就是回话（问模型的话里有“他刚才敲你家的门”），不理就关门、记一小笔；没人在，没人应。`AtDoor` 说谁站在哪栋门口（画面让他站在门里）。

`LifeThings`（物理方案第 35 节）：独一件的东西。`life.thing{ id, kind = 'boat'|'tool', name, owner, at, users }`、`life.mend{ kind, by, days, price }`。世界状态表记着哪件坏了、在修；不好时物主和 users 干不了活（不做东西、没工钱，回家歇着），物主白天送去给修的人，付钱（不够的记作欠），几天后好；修的人是自己就在干活的地方自己修。上帝的事、裁判的操作都有 `break`、`mend`。镇志多一行“东西：……”。

`LifeMachines`（机器方案第 15.4 节）：风、溪水、牲口带的机器。`life.machine` 是一件 `kind = 'machine'` 的独一件的东西，给多少劲由 `WorldMachines` 的公式算（`MachineGives`）；`life.make{ work, tend }` 的活在它转着时快几倍（`MachineTimes`），风箱抬炉温（`Blown`），泵帮着救火（`Pumped`）。流水是 `LifeStream`（`asked/streams`）。镇志多一行“机器：……”。

`LifeNature`、`LifeSeen`、`LifeNatureHands`、`LifeMachineLook`（机器方案第 15.5 节）：代码写了 `life.nature{}` 或 `life.ground`（或上帝说了）才有（`LifeWorld.Natural`），没写的一字不差。
- `LifeNature`：地里的料（`LifeDeposit`：越挖越深、越湿、越难）、炼、林子。
- `LifeSeen`：道理是人撞见的（`LifeState.Seen`，看见、听说、看机器、看书、动手试），各人猜各人的，没人纠正；`Join` 把一个念头里的部件接起来，由 `MachineWorks` 算，算得成又值得做的才动手；书 `LifeBook`。`Wonder`：不问心，照种子随便凑念头，推几十年看走得到哪用的（`LifeTool -wonder`），游戏里是 0。
- `LifeNatureHands`：`world.nature`、`ground`、`machine`、`machines`、`shown`；放机器和让人看见记成发生过的事，世界重走一遍照做。
- `LifeMachineLook`：照部件出样子（`turn.*` 会转、`push.*` 来回、`glow.*` 烧着才亮），`BuildMode/ThingMaking` 摆进场景，`MachinesShown` 让它动。

## 怨气（开了居民的心时）

`LifeFeelings`（架构方案第 20 节）：吵架、当众被讨账、赔不是被顶回来、不肯再赊、见了不理、听说被人在背后说，记上一口气（`LifeState.Sore`），世界数着几天才消（`SoreDays`）。气没消时，接了赔不是、有人说和、当面说开只去去火（亲近 `EdgeOff`、气减半），夜里想对他好一点数也不动（`Regard`）；消了才彻底和好。心说的话里吵不吵起来也在这里（第 25 节）：心给每句一个火气，`Heat` 按脾气、会不会说话、交情、气没消、喝了酒、心情坏、当众被逼换成热度，`Flared` 定是不是吵起来了（一个人到 `BoilOver`，或两人一来一回都到 `Hot`）；`Soured` 定是不是原地打转（最近六句都上火、没人松口、也不再往上走），是的话世界收场，不欢而散（各冷一点、各记一两天的气，不传、不躲，第 26 节）。`Feelings` 由 `WorldMind` 打开，只按规则过的镇子不受影响。

## 人和人（L3）

`LifeSocial`（`LifeWorld` 的另一半），全按规则，不问模型：

- **轮到：** 一处有两个以上醒着的人，每隔几分钟轮一次：先结账（有钱付钱；没钱赊账，铺主看交情和账有多长，太长就不赊，被拒的两三天不去那儿买；手头紧、在那儿已经欠了 10 文的，习惯里的那顿饭、那杯酒改在家里），再挑分最高的一对打交道，分够才做；那里正有人吵架时不开始别的。这一轮的噪声只看地方和钟点（同一种子、同样的事，哪儿都一样；别处多了一件事，这里不跟着变）。
- **说话算话：** 在说话的人说完才走。
- **几种：** 招呼（受不了的人不理）、闲聊（亲疏慢慢涨，最多到 0.6；顺便把听来的事传过去）、讨账（多急对多不愿当着人：账老、手头紧就急，`tact` 高的等没人时，喝了几杯就顾不上）、欠的人怎么应（有钱还清、有点还一部分、没有就求宽限，当着人又要面子的会恼，恼了就是吵）、还账、赔不是（对方接不接看心软、交情、隔了几天、要不要面子）、说和（和两边都熟的人去找一边，替欠账的还上一部分，对方松口，另一边就去赔不是）、找某人算账（听说有人在背后说自己）。
- **一件事改什么：** 两个人的亲疏、心情、钱、欠账、打算；在场的人都看见了，各记一条，也就知道了这件事；当着两个人以上被下了面子的，几天里躲着那人和那地方，那人来了就走；心软的过一两天想去赔不是。
- **消息：** 每人有自己知道的那一份（谁告诉的、怪谁）。听到的人怪和自己不亲的那一边（为欠账吵的稍向着债主），分不出来就照告诉他的人的说法；怪谁就对谁冷一点；不是坏话的传言不怪谁。自己的事用“我”说，不说“听说”；知道两人已经和好了的，不再传他们吵架。坏话传到被说的人耳朵里（只有和他亲的才会告诉他），他就记恨最先说的人，要找他算账。`LifeLines.Tell` 按怪谁说出不同的话。
- **打算推着人走：** 要找的人在哪就去哪（讨账的看他身边有没有人）；躲的人和地方不去，躲的人来了就走；心情坏的一个人去码头、堤上待着。每天夜里按规则想一想：记恨慢慢淡（淡到代码里写的那样为止，几年的旧怨不会自己没了），吵过几天、气消了的，心软的会决定去赔不是。和好了的至少能说上话。
- **主角：** 世界状态表里的另一个人（`player`，外乡人）。`PlayerChoices` 是按 E 能做的（招呼、闲聊、买东西、替他还账、说说听来的事、赔不是），`PlayerDo` 做；跑着撞了人 `PlayerBumped`，走到人跟前停下 `PlayerNear`（喜欢你的先开口，受不了你的扭头）。做过的事都留着（`Deeds`），从头再过一遍时同一时刻再做，所以同一个种子加同样的事，结果一样。每个居民对主角也有亲疏，替人还账、撞人这些也会传开。P1（`LifePlayer`，`Docs/PlayerInWorld_Plan_20261210.md` 第 20 节）：主角不进居民的名单，进在场名单：`PlayerAt` 说他到了哪（游戏照身子停在哪定），那里的人把他算作旁人（几个人看着、谁看见了），世界不替他配对；他看见听见的照记（`Known`：见过谁、知不知道名字、打过几回交道，`Called` 是他对一个人的叫法；`PlayerDay` 是他一天知道的事）；`sleep`、`wait`（到点、某人来、某处开门、船来）由世界叫醒（`PlayerWoke`），`wake` 自己起来；都是做过的事，重演照做。没有他的地方世界一字不差。P2（`LifePlayerLiving`，第 21 节）：他到过一处以后就饿、就困、每天交开销（`PlayerHunger`、`PlayerTiredness`，`PlayerWorn` 时扛货慢、别人说他脸色不好）；E 的单子上有铺主摊主此刻有的货（价是此刻的价，钱不够照赊账的规矩）、吃一顿、喝一杯、酒馆的铺位、还账讨账（`PlayerDealings`、`PlayerDeals`）；`work carry` 在码头一趟趟扛货给物主，按趟加船在时按钟点拿钱；`eatown` 吃带着的；`PlayerDays` 是他每天的账。P3（`LifePlayerTalk`，第 22 节）：主角对谁打字说话，回答的模型同时说出主角这句话里做了什么、自己回话时做了什么（`LifeSaid.Acts`：pay、give、promise、propose、accept、refuse、quit），`PlayerTalkActs` 照做得到的做；提出的事等对方应（`PlayerOffer`）；雇工、拜师走 `Agree`，借钱成一笔到期的账；欠的账、答应的事到了日子，`PlayerReminded` 让对方碰面时问；没模型时 `PlayerAsks` 的借钱、问活计、不干了照规矩应；被雇了 `work job` 在东家那儿干活，工钱从东家钱袋出。P4（`LifePlayerCalls`，第 23 节）：主角到过镇上以后，找人那套能找他（`Seeking`、`Social`）；一处轮到人和人打交道时 `PlayerApproached`：欠他的到日子照还、托带的话转告（`PlayerMessages`）、打算找他谈的走过来开口等他回话（`PlayerCalls`，回话就是他跟这人打交道，没理 `PlayerCallsEnd` 记一笔）；打算的日子过了没碰上，`LeaveWord` 托酒馆掌柜带话；`Intend` 收得下找主角；`Knows` 让心收下对主角的看法。
- **进屋：** `inside = true` 的地方到了就是进去了；`building` 是它在场景里那栋房子的名字。戏台（`LifePlay/LifeStage`）在那栋房子里找站的地方，人进去站着，看得见；世界状态表不管屋里站哪。
- **自由搭话（L5 第一步，`LifeSay`）：** 主角对居民打字说的话，`SayAsk` 出要问模型的话（这个人的底子：`life.person` 的 `about`、`voice`、`wants`、`never`，一类人的用 `life.kind` 的；此刻在哪、心情、钱；和谁亲疏、谁欠谁、心里的打算；对主角怎么看、记得和他的什么；他知道、愿意讲的几件事，编了号；和主角先前说过的几轮），模型只回一个 JSON：说的话、神情、对主角更好不变更差和理由、讲了第几件事。`LifeSaid.Read` 宽松地读，`PlayerSays` 把它放进世界状态表：头顶说出来（神情是说话的动作）、亲疏挪一点、记一条、讲了的事主角就知道了。说之前 `PlayerListens` 让他站住听三分钟。两样都是主角做的事，回答原样留在 `Deeds` 里（`Reply`），从头再过一遍时不问模型。模型是建造模式的事（`BuildMode/PeopleTalk`），这里不引用。 他在话里自己拿定了主意要亲手去做的事写成 `me` 里的 `{"act":"do","what","at","days"}`：记成他的一件 `deed`（`LifePlan.From = "said"`，最多三件，同一件说两遍还是一件），到时候和夜里定的一样交裁判；只是问问、想想的不算。有空地时 `SayAsk` 说清空地在哪、料钱多少、不用谁点头。没做什么时那几栏也照写空的：旧话里省了，模型就学着不写。当场起意去做的事（`react`）一天里两次没成就不再试。
- **说的话：** `LifeLines` 是程序自己的几句（每种事、每种结果几句，按这次事的散列挑，带动作）；以后居民 Agent 给每个人写，模型能替人说（第 7.5 节）。

`LifeLog`：镇志，给做镇子、调规则的人看：每天每个人的一天一行、不照习惯的岔口和为什么、人和人之间的事（谁对谁做了什么、怎么样、几个人看见）、谁和谁在哪待了一阵；`Threads` 出几天里的线（两个人之间连着发生的事，和最后的亲疏）和传开的事（几个人知道、各怪谁）。`dotnet run -c Release --project Dotnet/tools/GenerationGame.LifeTool -- <life 文件夹> [-days 14] [-seed 1] [-seed2 2] [-people 1] [-act <第几天>,<钟点>,<哪种>,<对谁>[,<细节>]] [-ask <第几天>,<钟点>,<对谁>,<话>] [-all 1]` 不开画面快进，写到 `Local/LifeLog/<标记>/`（`-ask` 印出那时对他说这句话要问模型的整段话，`-people 1` 顺带跑一遍每个人的人物代码，`-act` 是主角在那时做的事，比如 `-act 1,7:30,payfor,tie`）。

`LifeNumbers`：做实验用的数（M7）：`LifeWorld.Numbers(天)` 一天的数（天气、船、成交、卖完没吃上、镇上的钱和吃的、欠账、一文没有的人数、心情、找人谈、被回绝、吵、说和、讨账、亲手做），`DaysCsv`、`PursesCsv` 导出成表（每天一行；每人每天的钱），`Compare` 把从同一刻分开的两个世界并排比（每天的数、几个人的日子不一样、到最后谁的钱、心情、交情差得最多、只在一边有的线和传开的事）。上帝做实验的几样事（`LifeHappen`）：`weather`（从这时起几天的天，盖过镇子自己的天）、`belief`（往一个人心里放一个念头，说到谁就是关于谁的坏话，只有他说出去别人才知道）、`money`（给钱或拿走）。`LifeTool -fork <第几天> -happen … -forkhappen …` 推两个世界、出 `compare.txt`，分出去的那个复用前一个问过的。

谁用：建造模式的 `WorldPeople` 读写生活代码、带着世界状态表和钟，`LifePlay` 的 `LifeStage` 把世界状态表里的人建成身体演出来。

测试：`Dotnet/tests/GenerationGame.WorldLife.Tests`（生活代码读回、每种错说出是什么在哪；同一种子两次一样、换种子不一样；习惯看得出来又不是天天一样；需要盖过空闲；关着门的去别处；一个点位一个人；走路花时间、沿着路走、钟的快慢；有人来有人走；一百人十四天一眨眼。L3 的 `LifeTalkTests`：埋的东西读回；逼债吵起来、看见的人记得；当众丢了面子的躲着那地方，直到有人说和；消息各人说法不同；和两边都熟的人说和、赔不是；同一种子同样的事；主角替人还了账就不吵了、镇上的人对他好一点；主角能做什么；主角做的事原样再过一遍；赊账太长被拒、不再去；每件事都有话。天气的 `LifeWeatherTests`：生活代码读回、每种错说出来；同一种子同样的天、换种子不一样、半年里各种天的份对得上、一种天连着几个钟头；下雨从露天躲开、雨停回来；雨里照常干活、风浪停工少挣钱、风浪天回家不去棚子；雨里进屋、雨停出来；问模型的话里有天气；同一种子同样的天过得一模一样。L5 的 `LifeSayTests`：底子读回；要问的话里有底子、世界状态表里的状态、知道的事和回答的格式；回答说出来、挪亲疏、讲的事主角知道了、下一轮带着说过的话；说过的不问模型原样再过一遍；回答宽松地读）。

## 场景又盖了东西，世界接着走（`LifeFit`）

`Docs/GodChat_Plan_20261218.md` 第 5 节。场景变了重切出新的格子，或镇子的地方变了：`BeginFit`（世界自己的线程上记下现在有哪些地方）→ `FitCells`（工作线程：门、壁炉、房子里的格子、新旧部件对号、风的图）→ `GoOnWithCells`（片刻就好：热、烟、水、烧到哪一步照原来的位置搬过去，新盖的是完整的、干的，拆掉的没了，拆掉的房子上的火算完）。不重放。`hearths` 给 null 是“还没人问过这个场景的壁炉”：屋里不算冷，问到了再算。

## 立着的东西变了（`LifeStands`）

`StandsNow(变了哪些)`：宿主在读回世界、接过新的镇子代码（`TakeTown`）之前叫一次。一处的变化合成一条消息；户外、醒着、够近（60 米加四倍高）的人亲眼看见；好奇的去看二十几到七十分钟（`Looking`，`look`），一处最多 `StandsLookers`（36）人，站位由宿主按楼脚给（`Stood`），谁都挑离自己近、旁边有一两个伴的位置，所以人是一堆一堆的，多在他们来的那一侧；两个都在看的人闲聊时说的是眼前这件事（`LifeLines`）；家或干活的地方就是它的、或者在它 25 米内的，最多六个人，等开了心就问他们怎么办（`_touched`，进存档）。家没了的心情大跌。

## 谁的样子要捏（L4）

`LifeMaking`：镇子里用一句话给样子的人和有人属于的每一类人，文件夹里还没有人物代码、或代码是按别的话捏的（`who.txt`），就要捏（`Jobs`）；`Request` 是交给人物 Agent 的话（一类人加一句有几个、一份代码出每一个），`Done` 把捏好的代码和那句话存进文件夹。居民 Agent（`LifeAgent`）存下镇子时、建造模式打开场景时问它。`LifeCodeRun` 是一步步跑生活代码的沙盒，居民 Agent 在上面加它自己的函数。

## 自己说的行动（开了居民的心时，M3）

`LifeDeedHand`（架构方案第 29 节）：心在夜里定下要亲手做的事（`PlanDeed`，`LifePlan` 的 `deed`），世界让他去那个地方或找那个人，到了停下来交给裁判（`PendingDeed`），`FinishDeed` 照裁判写的基本操作做（`money`、`goods`、`promise`、`busy`、`seen`、`notice`），只动有的钱和货，做不了的记在这件事上（`LifeTalk.Problems`），镇志里一行。`MindDeeds` 由 `WorldMind` 打开；没开心的镇子一字不变。背着人做的（`LifePlan.Alone`）不去找那个人，等没人时去那个地方，夜里的钟点就起来去。

`LifeLedger`：人对人做的事的账本，规则的（`LifeWrongs`）和心的进同一本。一行是事实（`Act`、`Of`、`True`、`Ear`、`Got`、`Agreed`、`Saw`、`Meant`、`Thought`、`Cause`），叫什么（`Kind`）由事实推出来，空的就是没什么可追究。裁判判成了的，`TouchOf` 看每样操作动了谁的东西，没点头的先看有没有人撞见（`CatchesAt`），做成了进账，再由世界算谁看见、哪天发现（`Follows`）。

`LifeActs`：身体能做的十二样（`Verbs`），规则和心都交同一张单子（`LifeAct`），`Acts` 搬钱搬货、写一行账，不管对不对、谁看见。`LifeLaid`：放下的东西（`_laid`，`LifeWrong.Lies`）谁来翻出（`ComesUpon`）、送还、说破、道谢，去人家里找（`Searches`），守着和躲着（`_watches`、`Lurks`），藏起来的（`Stash`）。`LifeSteps`：心写的一到三步：`Steps` 查得过不过，`Judges` 判成不成，换了地方的后半截另作一件事（`GoesOn`）；到点了人正闲着，就起身去（`StaysTill`）。要给出去的货手上没有、镇上有人卖的，`Buys` 在前面加一步 `buy`（去铺子，照 `PriceOf` 买，`Deal` 记账）；裁判判了 `buy` 的由 `Errand` 拆成同样的步骤。同一件事定了两回，`SameDeed` 认出来，只留后一回。

`LifeCrux`：节骨眼。`MindDeeds` 开着时，`LifeWrongs`、`LifeLaid` 里原来掷骰子替人拿主意的地方都改走这里：`Faces` 一天一次看轮不轮到（只看处境，不看性子），`Comes` 记下一件（`LifeState.Crux`），`Crosses`/`Meets` 等到人在跟前或屋里没人才问，`Scene` 写眼前（只写他知道的、看得见的），答案由 `FinishReaction` 办，`KeepsIt` 记进 `Before`，成没成由 `CameOf` 补上。`FinishReaction(null)` 是没答上来：什么也不发生。`TheirsToSettle` 在心醒来时把骰子已经定了、还没做的打算撤掉，改成轮到他面对。

`LifeAim`：盘算，跨好几天的打算。`TakeAim` 收一晚的答复（keep、change、drop、done、new），`AimComes` 在人走到一处时看等的事到了没有（`WaitedFor`，只凭他看得见的），到了就排进 `LifeReactAsk`（`Crux = "aim"`），`AimAnswered` 收答案；`LifePlan.Aim` 标着哪一步是为它走的，成没成由 `AimDid` 记回去。心里没有却写 keep、又写了图什么的，当 new；定了要做的那一步还没做（`StillToDo`）就写 done 的，不算。说好的日子过了，那晚只写 keep 就算过去；两天没人理也算过去。没有心的世界里它不起作用，也没有骰子替他办。

## 日历、一家人和位置（M5）

`life.calendar{ week, rest }`：礼拜日照习惯的人不干活、上午去教堂（`HabitOn`），开吃喝铺子的照开。`LifeTies`（架构方案第 31 节）：一场话里一方 `propose`（`marry`、`hire`、`apprentice`、`graduate`、`handover`）、另一方 `accept`，世界改它自己那份人和地方（`LifeTown.ForWorld`：每个世界一份，看的世界和先走的世界互不相碰）；`quit`、`dismiss` 一方说了就算。工钱按钟点从东家钱袋出（`PaidByEmployer`）。

## 动物、骑和载具、生态（`Docs/CreaturesAndVehicles_Plan_20261221.md` 第 18 到 23 节）

- **动物**：`LifeSpecies`（性子表）、`LifeDecide`（每种自己的 `decides`）、`LifeAnimals`（一只只过日子）、`LifeHabits`（列单子、挑一件）、`LifeBites`（咬人）、`LifeBeasts`（上帝和裁判的手）。排队的序号从一百万起；没写动物的镇子一件事都不多。
- **载具**：`LifeVehicles`（性子表、`life.vehicle`、`life.line`）、`LifeRides`（谁几时骑、搬几趟、出海、主角上下和租）。路分四种：`narrow`（人走的）、`ride`（骑马的，上得了台阶）、`wide`（车走的，上不了台阶）、`water`/`rail`/`air`（直着走）；宽的两种由宿主给（`ILifeWideRoutes`），没给就照人的走。
- **沿铁轨走的线**（`LifeRails`；`life.line` 的 `comes`、`goes`、`onward`，不写就和以前一样：直着进来，原路退回去）：来路和去路各是一串点和几分钟，`LineOn` 按路程说出它在哪、车头朝哪（前后两个轮架各踩在铁轨上，所以拐弯不跳）；出站先慢后匀，过地界时是匀速，两边的点和钟点对上，车就接得上。坐着它过界的，钟停在界上（`PlayerOver`），等宿主把人交给下一块（`LifeCrossing` 的包裹里多一个 `line`），那边 `PlayerSits` 让他坐回同一趟车；交到一半断了，人还坐在原来那趟上。票上的那一站没坐到就下来的（没人接 `PutOffDeed`、在界上不等了、那边没有这条线、车已经开走），票钱退一次。
- **生态**：`LifeEco` 把 `WorldEco` 接到打鱼、放牧、鼠和猫、海鸥、狼；`life.wild` 写了才有。

## 拿得起的东西（`Docs/HandledThings_Plan_20261222.md` 第 6、7 节）

- `LifeHandles`：拿法和用法的表 `LifeHandleKind`（常见十九种；`life.handle`、`rules.json` 的 `handles` 加和改；拿法 hand、arms、shoulder、drag、none），世界状态表里挪过的东西 `Moved`（`LifeMovedThing`：在谁手里、放在哪、碎没碎；没挪过的不在上面，场景的代码照旧有它）。主角拿、放、递、摔、用是主角做过的事（`TakeThingDeed`、`PutThingDeed`、`GiveThingDeed`、`BreakThingDeed`、`UseThingDeed`），世界重走一遍照做；劈成柴的柴进主角的货。没人动东西的镇子一字不差。

