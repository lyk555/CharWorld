字符世界 (CharWorld) {version}

打一句话，终端里长出一座城。城里的人自己过日子，你走进去，跟他们住在一起。
(English below.)


*** 怎么开始 ******************************************

1. 把整个 zip 解压到一个能写的地方，比如桌面或者 D 盘。不要在压缩包里直接打开，也不要放进 Program Files。
2. 双击 key.cmd，贴上 OpenAI 的 API 钥匙，回车。钥匙要能用 gpt-6.3-astra，用不了会告诉你。
   它存在你的用户目录里，不在这个文件夹里，所以把文件夹拷给别人也不会带出去。
3. 双击 CharWorld.exe，写下想要一个什么样的地方，回车。它一边写，地方一边长出来；
   没造完也能走进去：输入框空着，按回车。

别的什么都不用装。需要 64 位的 Windows 10（2004 以上）或 Windows 11，最好有一块像样的显卡。
这个包没有签名，Windows 可能会拦一下：点“更多信息”，再点“仍要运行”。

包里没有现成的世界，第一座城要自己造。


*** 要花钱的地方 ***************************************

世界自己走不花钱，问模型才花，花的是你自己的钥匙。

造地方、改地方    一句话最多花几美元，由 settings.json 里的 budget 管；key.cmd 头一次写的是 3，0 是不限
居民说话          默认开着，/talk 关掉；不受 budget 限制
居民自己想事      默认关着，按 M 开关；不受 budget 限制

/cost 看花了多少。/minds 可以给居民另选一个便宜的模型。


*** 按键 **********************************************

方向键、W A S D   走；按住 Shift 或按 R 走得快些
Q E，滚轮         转着看，拉近拉远
回车              跟身边的人说话
F、G              做手边的事；列出手边能做的全部
J                 翻册子：见闻、居民、我
B，或点一下画面   指着一处造东西、改东西
O                 在地的边上，往外造一块
T                 快进到下一个时辰
M                 让居民自己想事
Esc               回到全景，说一句话改整个地方
?  /              全部按键；全部指令（/language 换成英文，/places 换个地方，/save 当场存）


*** 存档和换新版本 **************************************

你造的世界在 worlds 里，设置在 settings.json 里。换新版本的时候，把这两样拷进新的文件夹。
出了毛病，看 log.txt。


*** 用到的别人的东西 *************************************

Node.js、.NET、Windows Terminal、Cascadia 字体、Newtonsoft.Json、KeraLua 和 Lua。许可都在 licenses 里。



=======================================================
ENGLISH
=======================================================

Type a sentence and a town grows in the terminal. Its people live their own lives; walk in and live among them.


*** GETTING STARTED ***********************************

1. Extract the whole zip to a folder that can be written to, such as the desktop. Do not run it from inside the zip or from Program Files.
2. Double-click key.cmd, paste an OpenAI API key and press Enter. The key must be able to use gpt-6.3-astra; you are told if it cannot.
   It is kept in your user folder and not in this one.
3. Double-click CharWorld.exe. The menus begin in Chinese: type /language to change them to English.
   Then write what kind of place you want and press Enter. It grows while it is being written, and you can walk in
   before it is finished: leave the line empty and press Enter.

Nothing else has to be installed. 64-bit Windows 10 (2004 or later) or Windows 11 is needed, preferably with a decent graphics card.
The package is not signed, so Windows may stop it once: choose "More info", then "Run anyway".

No ready-made world is included; the first town is yours to make.


*** WHAT COSTS MONEY **********************************

The world runs by itself for free. Only asking the model costs money, on your own key.

Building and changing places    "budget" in settings.json is the most one sentence may cost, in US dollars; key.cmd sets it to 3 at first, 0 is no limit
Residents talking               on by default, /talk turns it off; not limited by budget
Residents thinking              off by default, M turns it on; not limited by budget

/cost shows what was spent. /minds gives the residents a cheaper model of their own.


*** KEYS **********************************************

Arrows, W A S D   walk; hold Shift or press R to go faster
Q E, wheel        turn the view, zoom
Enter             talk to whoever is near
F, G              do what is at hand; list everything that can be done here
J                 the book: news, residents, yourself
B, or a click     point at a spot to build or change something there
O                 at the edge of the land, build further outward
T                 skip to the next part of the day
M                 let the residents think for themselves
Esc               back to the overview, where a sentence changes the whole place
?  /              all keys; all commands (/language, /places, /save)


*** SAVES AND NEW VERSIONS ****************************

Your worlds are in the worlds folder, your settings in settings.json. Copy both into the folder of a new version.
If something goes wrong, look in log.txt.


*** SOFTWARE BY OTHERS ********************************

Node.js, .NET, Windows Terminal, the Cascadia fonts, Newtonsoft.Json, KeraLua and Lua. Their licences are in the licenses folder.
