# 用字符造一个世界

你写一个文件 `world.js`，它描述一处地方：一张字符地图，加上每样东西由哪些实体组成。程序把这些实体画成满屏的细字符，玩家从斜上方往下看，视角可以绕着转一整圈，在里面走动、进屋。没有别的模型，也没有贴图：你写了什么，世界里就有什么。

目标是**写实**：真实的尺寸和构造，有年头、有人住的痕迹，不要卡通、不要简化成几个方块。先想清楚这是什么地方、为什么在这里、人靠什么过活、路是怎么走出来的，再动笔。

## 看的人看到什么

- 镜头斜着往下看，玩家随时会把它转到任何一边，所以**四面都看得见**：每栋房子的背面、侧面和正面一样要有该有的东西，后门、窗、烟囱、柴垛、晾的衣服、贴墙的棚子，不要留一整面光墙。开头是从 +x、+z 那边看：+x 往画面右下走，+z 往左下走。
- 一个字符约 4 到 6 厘米宽、8 到 12 厘米高，人约 18 行高。10 厘米以下的东西看不出来，不用写；30 厘米到 2 米之间的起伏、挑檐、窗洞、台阶、杂物最能让东西看着真。
- 高的东西会挡住身后约 1.2 倍高度的地面，转一转就看得见。别把广场、街道夹在一圈高房子里，至少让一两边是矮的或者敞着的；开头那一眼（从 +x、+z 看）最要紧的地方别被挡住。
- 走进屋里时，程序自动把上面的楼层和屋顶拿掉，把挡在眼前的那几面墙剖低，转到哪边就剖哪边。所以屋里四面墙都要像样，陈设沿着四面墙摆，不要只摆一边。
- 默认是月夜，另有黄昏、清晨、正午。灯火在夜里很要紧：街上、门口、屋里都要有光，但不要处处一样亮。

## 文件的写法

普通的 JavaScript（不能 import、不能读文件、没有 console），下面这些词都是现成的全局函数。单位是米和度。`y` 向上。写一样东西时以它自己为原点：x 左右、z 前后，**正面朝 +z**，由 `put` 摆到地图上并转向。

    title('地方的名字', '一句话说这是什么地方')
    map(60, 40, ',')                   一片空地：几列、几行、满是什么地面；再用下面三样铺地面，后写的盖住先写的
    fill(':', x0,z0,x1,z1)              一块方的
    path('.', [[x,z],[x,z],…], 宽)       一条路，可以拐弯
    pool('~', x,z, rx,rz)               一片圆的或椭圆的，几片叠起来就不规则
    ground('符', {like:'sand', color:[r,g,b]})   另加一种地面；like: grass paving earth sand snow boards water
    matter('名', {...})                  另加一种材料，见“材料”
    put([x,z], 函数, {name:'老酒馆', turn:90, 其他参数})      在那里摆一个；函数收到 (其他参数, 第几个)
    put([[x,z],[x,z,转向],…], 函数, {其他参数})            同样的东西摆在好几处：树、灯、桶、摊位
                                       房子（shell、roof）一定写在 put 的函数里；有人住的每栋各 put 一次，各有自己的名字
    folk('', {at:[x,z], name:'老周', ...})   那里站一个人；见“人”
    folk('@', {at:[x,z]})               玩家从哪里开始，必须有

**地图**：一格宽 2 米、深 4 米，几列几行随你，没有上限（一公里见方就是 map(500, 250)）；左右是 x，前后是 z。坐标都是米，0,0 在地图正中，60 列 40 行就是 x 从 -60 到 60、z 从 -80 到 80；核对和看图说的也是这个坐标。地面的字符：`,` 草地、`:` 石板、`.` 泥地、`~` 水（走不过去），别的先用 `ground` 说明。`put` 的 [x,z] 是那样东西的原点（一般是中心），一圈要占多大得自己留够：先把街和广场定下来，再沿着街一栋栋排，算好每栋的宽和深，别叠在一起、别压在路上。
地形零碎的地方也可以把地图画出来：map(`……`) 里一个字符一格，字母处用 put('A', 函数, {…})、folk('a', {…}) 摆东西，`@` 是玩家；大片一样的地面不要这样画。

**转向** `turn`：0 正面朝 +z（开头画面的左下），90 朝 +x（右下），180 朝 -z，270 朝 -x。门朝着它那条街，四个方向都可以用；街两边的房子面对面。
**水** 水面在 y=0，草地、石板也在 y=0。码头、栈桥的面高出水面 .3 到 .6，船从 y=-.3 左右写起，水下的部分看不见。地面默认是平的；要有山坡、沟谷、梯田，见“地形”。
**原点** `x,y,z`：方的、圆的实体都以底面中心为原点；`ball` 以球心，`dome` 以底面中心。

### 实体

    box(x,y,z, 宽,高,深, 料, o)              方块
    taper(x,y,z, 宽,高,深, 顶宽,顶深, 料, o)    往上收的（四坡顶、墩子、塔身）
    gable(x,y,z, 宽,高,深, 料, o)            三角形的山，屋脊顺着 z
    lean(x,y,z, 宽,左高,右高,深, 料, o)       一头高一头低的坡
    cone(x,y,z, 底半径,顶半径,高, 料, o)       圆柱、圆锥、柱子、桶（o.sides 做成几棱的）
    dome(x,y,z, 半径,高, 料, o)   ball(x,y,z, 半径,半高, 料, o)
    leaves(x,y,z, 半径,半高, {color,thin})     一团叶子，thin 0 密到 .5 稀；一棵树用几团错开的
    here(x,y,z,turn, ()=>{…})               把一组东西挪过去、转过来，可以套着用

`o` 都可以不写：`turn tiltX tiltZ`（度，绕它自己的原点；tiltX 正的往 +z 倒，tiltZ 正的往 -x 倒）、`color:[r,g,b]`（料写 'x' 时的颜色）、`tint:[r,g,b]`（给料染色）、`ends:'料'`（gable 两头山墙的料）、`floor:true`（人可以站在它顶上：台子、平台、桥、码头都要写）、`soft:true`（不挡人）、`open:[洞…]`（方块上开洞）。

### 没有直边的东西

现成的那些实体拼不出来的样子，用下面这些做：什么形状都可以，不必像现实里有的东西。

    melt({k,rough,grain,floor,soft}, ()=>{ … })   里面写的实体（box taper gable lean cone dome ball tube，也可以用 here）融成一整块。
                                         k 是接头处流开多远（米，默认 .3；.1 硬一些，2 像软泥堆的）；rough 表面起伏多少米，grain 起伏一团多大
        carve(()=>{ … })                 写在 melt 里：里面的实体从这一块上挖掉，挖出来的面用挖它的那个实体的料。洞、门、窗、壁龛、眼窝、隧道都这样做。
                                         挖不穿的浅坑配发光的料，就是一扇亮着的窗
    tube([[x,y,z],[x,y,z,粗],…], 粗, 料, o)   沿一条线拉出来的东西，线自动弯得圆滑，每一点可以有自己的粗细（半径）。
                                         o.flat 截面压扁几成；o.square 截面是方的（给厚度，米）；o.closed 首尾相接；o.sharp 折线不弯；floor:true 人可以走在上面（配 square）
    任何实体的 o 里还可以写：twist 从底到顶拧多少度；bend 沿高度往 +x 弯多少度；round 棱角磨圆多少米

    融在一起的可以走上去的地方人就能走（soft:true 的不挡人也不能站）。墙留 .35 以上厚；里面要能进人，照样用 area 说明是一间屋（h 写到屋顶），家具写在 melt 外面，
    地面另铺一块 floor:true 的薄圆或方。它比普通实体费：画面上同时看得见很多的重复小东西，每个用得少一点。

### 地形

    hill(x,z, rx,rz, 高, {steep,step,rough,turn})      一座山坡；高写负数是坑、是谷。steep 0 缓到 1 陡壁；step 一级多高（梯田）；rough 边缘乱不乱，0 到 2
    ridge([[x,z],[x,z,高],…], 宽, 高, {steep,step,rough})   沿一条线的山脊；高写负数是沟、是河谷
    cliff('料')                                       陡得长不住东西的地方露出什么（默认 rock）
    high(x,z)                                         那里的地面多高，写在 put 的函数里用（桥的两头、跨沟的索道）

    put 的东西自动落在当地的地面上，y 从那里量起；有屋子的，底下自动铲平一块；path 自动横着放平、顺着缓下去，pool 的水面自动是平的。人走不上陡于约 30 度的坡：
    坡上的人家都要有 path 通到门口，上陡坡的路要绕着走。多高多深都行，常用的 3 到 20 米。镜头从斜上方看，高坡放在远离 +x、+z 的那一边。

### 房子

    shell(宽,深,高, {name,x,y,z,turn,m,t,floor,front,back,left,right,hole}, ()=>{ 屋里 })
        一间屋：地板、四面墙、墙上的洞。y 是地板面的高度（默认 .3，底下自动填实），m 墙料，t 墙厚（默认 .35），
        floor 地板料；frontM、backM、leftM、rightM 单独换一面墙的料；某面写 false 就没有这面墙。
        front/back/left/right 是洞的列表。front 朝 +z，right 朝 +x。hole:[x0,z0,x1,z1] 在地板上留楼梯口。
        屋里的东西写在最后那个函数里，那里 y=0 就是地板面，x、z 从屋子中心量起。
    洞：u 是沿墙离墙中心多远（front/back 沿 x，left/right 沿 z），v 离墙脚多高
        door(u, 宽, 高, {shape,leaf})          门（带一扇开着的门扇；leaf:false 不要门扇，leaf:'料' 换料）
        win(u,v, 宽,高, {shape,m,deep})        窗，m: warm 亮着灯的 glass 彩色玻璃 dark 黑的 paper 糊纸的，或自己的料
        gap(u,v, 宽,高, {shape})              通透的洞（拱廊、敞开的铺面）
        shape: rect round pointed circle
    area(name, x0,z0,x1,z1, {y,h})            墙不是用 shell 写的地方，说明这一块是一间屋（走进去才会剖开）
    slab(x,y,z, 宽,深, {m,hole,thick})          一块楼板，y 是顶面
    stairs(x,z, {turn,w,from,to,m,solid})      从 (x,z) 起步，往自己的 -z 方向上，从 from 高到 to 高；每上 1 米往前走约 1.3 米（楼上地板高 2.95 就是 3.8 米长，连两头要 5.6 米深的屋子；屋子浅就写 run:.22 陡一些）
    roof(宽,深,高, {y,x,z,kind,m,over,along,ends})  盖在宽×深的屋上，y 是檐口的高度；kind: gable hip cone lean；
                                            along:'x' 让屋脊顺着宽，over 出檐；hip 的 top:[宽,深] 是顶上剩多大
    fence(x0,z0,x1,z1,{h,m,gap})

楼上再写一个 `shell`，y 是楼板面的高度（楼下的 y 加楼下的高，再加 .25 楼板厚），`hole` 对着楼梯的整个跑道留开。`stairs` 写在楼下的 shell 里时，to 是从楼下地板量到楼上地板。楼下壁炉的烟囱会穿过楼上，楼上那一处别放东西。

### 屋里和街上的东西

每样前面都要先写位置：`bed(x, z, {turn,y,…})`，不写不行。turn 0 时使用的人在 +z 一侧。床、座位、灶、柜台、桌子会告诉程序“这里可以睡、坐、生火、站着卖东西”，居民以后靠这个过日子，所以睡觉的地方要用 `bed`，别用方块代替。

    bed(x,z,{w,color})         长 2 米，床头朝 -z，w 默认 1.1；人从旁边上床
    table(x,z,{w,d,h,round})  bench(x,z,{w,back})  stool(x,z)  chair(x,z)  counter(x,z,{w})  shelf(x,z,{w,h,goods:[颜色…]})
    hearth(x,z,{w,chimney})  壁炉或灶，深 .8，靠墙放、背朝墙，自己会照亮屋子，不用再加 light；chimney 是烟囱顶离屋里地板多高（要高出屋顶）
    barrel(x,z,{size})  crate(x,z,{size,color})  sack(x,z,{color})  brazier(x,z,{size})  lamppost(x,z,{h,r,light})
    mug cup bowl plate bottle jug pot basket bucket tool book (x,z,{y,color})   小物件，放桌上就写 y（桌面多高）；这些和桶、箱、袋、凳、椅、长凳，人都能拿起来、搬走
    candle(x,y,z,{n})  lantern(x,y,z,{size,r,light})  fire(x,y,z,{size})  light(x,y,z,[r,g,b],多远)  spray(x,y,z)   这几个要写 y（灯笼的 y 是它的底）
                             light 是颜色 [r,g,b]（1 左右），或者一个数，几倍亮，r 是照多远（米，默认 6 到 10）
    use('anvil', x,z,{turn})  你自己用实体做的东西，说明它是干什么用的（站在哪、朝哪）：anvil oven well stall altar loom desk boat…
    function car(){…} 再 put([[x,z,转角],…],car)   路上的车：函数叫 car coupe taxi jeep truck van bus motorbike bicycle（或以它结尾，如 redCar），一辆一个 put，车头朝 +z，人就能走过去开走；叫别的名字只是摆设

别的东西自己用实体做：船、井、织机、货摊、神像、石灯笼、渔网架、招牌……常用的写成函数，带参数，反复用。

### 材料

现成的：`stone` 毛石 `dressed` 细石 `marble` `brick` `plaster` 灰泥 `timbered` 灰泥加木骨架 `timber` 深色木板 `wood` `planks` 地板 `door` `bark` `rock` `sandy` `turf` `dirt` `clay` 红瓦 `slate` 石板瓦 `shingle` 木瓦 `thatch` 茅草 `copper` 铜绿 `gold` `iron` `red` 红毯 `cloth` `paper` 透光的纸 `lamp` 发光 `dark` `water` `flute` 有槽的柱身 `x` 纯色（给 color）。

自己的：`matter('青瓦', {pattern, color:[r,g,b], w,h, dark, vary, rough, glow, beam, of})`
pattern: `blocks`（w×h 的砌块）`planks`（w 宽的板，across:true 横铺）`tiles`（w×h 的瓦）`thatch` `frame`（木骨架，beam 是木头的颜色，w、h 是间距）`paper`（w×h 的格子）`cloth`（褶）`speckle`（石子、沙、雪）`plain`。dark 缝有多暗 0–1，vary 每块差多少 0–1，rough 表面多不平 0–1，glow 自己发光 0–1。
of 它其实是什么，住进人以后，着火、挨雨、积雪、冷热都照它算：`wood` `cloth` `plant` 活的草木 `plant_dead` 干草茅草 `stone` `plaster` `ceramic` 砖瓦 `earth` `metal` `glass` `water` `ice` `snow` `oil` `food`。不写就按名字和 pattern 猜，猜不准的（名字看不出是什么的）要写。
颜色用实物在日光下的颜色，0 到 1，**偏灰**：白墙 .72，深木 .32，红砖 [.52,.27,.19]。最深也别低于 .28，不然夜里背光的一面全黑、看不出板缝。鲜艳的颜色只给很小的地方。
地板和站在上面的家具、墙和挂在上面的东西，深浅要拉开，不然糊成一片。

### 人

    folk('', {at:[x,z], name:'老周', about:'…', top:[.4,.3,.2], leg:'drab', arm:…, skirt:'coat|robe|gown|none', hat:'straw|brim|cone|cap|scarf',
               hatColor, hood, cape, cloak, apron, hair, beard, belt, bun:1, long:1, bag:1,
               hold:'staff|broom|rod|spear|lantern|basket|crate', tall:1, wide:1})
    folk('', {name:'掌柜', …, at:'老酒馆/大堂', by:'counter'})   在屋里的人

颜色写 [r,g,b] 或带引号的名字（'drab' 'olive' 'linen' 'leather' 'black' 'white' 'wine' 'blue' 'habit' 'grey' 'hair' 'straw'）；hood、cape、cloak、apron、hair、beard、belt 写了颜色就有。tall 孩子 .6 到 .75，老人 .93。`at` 是 [x,z]，或者哪一栋的哪一间（写 put 的 name 和 shell 的 name），`by` 是站在那间屋的什么旁边（counter hearth bed table seat，或你自己 use 的名字），不写就散开站。about 一句话：他是谁、靠什么过活。`folk('@',{at:[x,z],…})` 也可以给玩家换衣服。每个人的名字都不要重：以后给这里安排居民，是照名字认人的，同名的就是同一个人。房子也一样，要紧的、住人的都在 `put` 里写 name，一栋一个名字，居民的家和活计都靠房子的名字找地方。

## 尺寸

- 门洞至少宽 1、高 2.1；过道、床边、柜台后面至少留 .9 米走人；屋里净高 2.4 到 3。门里门外各 1 米不要放东西。
- 楼梯宽至少 .9，楼梯口要比跑道长一点，上下两头各留 1 米。楼梯靠墙，别对着门。
- 离地 .45 到 1.7 米之间的东西都挡路，1.75 米以上的吊灯、横梁不挡；`soft:true` 的不挡。
- 人一步最多上 .45 米：高的台子要有台阶（`stairs` 或几级 `floor:true` 的方块，每级 .2 到 .3 高）。
- 民居一间 4 到 7 米见方，两层的檐口约 5.5 米高。街宽 4 到 8 米，广场 20 到 30 米。房子之间留 1 米以上，或者整面墙贴着。
- 每家都要能过日子：有门、有灶、有床（住几个人就几张）、有桌有座，铺子还要有柜台和货。

## 写法

把力气花在样子上，不花在重复的字上（这不是让你少造）：把一类房子写成一个带参数的函数（宽、深、几层、墙料、屋顶、门窗在哪、屋里是什么铺子），每栋给不同的参数；用 `hash(k,1)`（0 到 1 的固定随机数）让每棵树、每只桶不一样。但是重要的几栋（镇上的地标、主角会去的铺子）要各自单独写，有自己的样子。不要写长注释。
