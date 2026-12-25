# LifeAgent：居民 Agent

一个制作 Agent 加活镇子加三个工具（`life_execute`、`life_look`、`life_life_info`），收任意自然语言的要求（“给这个镇子住上人”、加一种人、改某个人、问一句），写一个场景的生活代码（`WorldLife` 的 Lua 接口，`life.lua`）并存下；每个人的样子交给人物 Agent 按一句话捏。和场景 Agent、人物 Agent 对等：话原样交给 Agent，不认识是谁提的；只读场景，不改几何；不认识故事。方案见 `Docs/LivingWorld_Plan_20261128.md` 第 4、5、8 节和 L4。

- **层：** 制作层，不引用 Unity（`noEngineReferences`）。引用 `AgentFramework.Model`、`AgentFramework.Core`、`GameText`、`ModelSettings`、`Lua`、`WorldLife`；不引用故事、场景 Agent、人物 Agent（`Tools/Check-Dependencies.py` 查）：场景经 `ILifeScene` 读，捏人由宿主做。
- **模型：** 设置里“人物制作”（`Making`）那一档的思考，和人物 Agent 一样。
- **没有子 Agent。**

| 文件 | 内容 |
|---|---|
| `LifeHost.cs` | 宿主要实现的 `ILifeScene`：场景里有名字的东西和它们的范围（`LifeThing`）、场景自己的代码（场景 Agent 的项目文件）、某点脚下站得住的地面（`LifeGround`：高度和是什么）、俯视的地图（`LifeMapRequest`：中心、多大、地方点位和人的标记）、人走的路（导航网格烘好以后） |
| `LiveLife.cs` | 活镇子：项目文件夹的 `life.lua` 就是镇子。`execute` 先照游戏的样子跑 `life.lua` 和玩家的 `placed.lua`，再在同一个沙盒里跑 Agent 的代码（加的不留下），能问 `scene.things/files/read/ground` 和 `town.people/places/spots/kinds`；`life.save()` 把 `life.lua` 存到场景的 `life/`，告诉宿主（`Saved`），结果里说谁的样子还要捏（`LifeMaking`）。`look` 的 `map`（俯视图，地方是带号的圈、点位是小点，给了钟点再画那时的人，图例说每个号是谁、在干什么）和 `log`（按游戏的种子和步速过几天的镇志和长出来的线）。`life_info`：每个人、每类人、每个地方、埋下的事、存没存、正在捏谁 |
| `LifeTools.cs` | 三个工具：名字、说明、参数 schema |
| `LifeAgentContent.cs` | 读内容文件夹（`System.md`、`CLAUDE.md`、`skills/life.md` 生活代码的接口、`skills/town.md` 游戏怎么按它过日子、什么样的种子长得出事） |
| `LifeAgentDefinitions.cs` | Agent 的定义：文件和任务工具、三个生活工具、Claude Code 循环加任务清单提醒 |
| `LifeAgentService.cs` | 装成一个服务：开（`CLAUDE.md` 写进项目文件夹；项目里还没有 `life.lua` 时从场景的 `life/` 拿一份，所以改的是已有的镇子；接着上次的对话）、`SubmitAsync`（任意的话，原样交给 Agent）、事件 |

内容文件在 `Assets/StreamingAssets/LifeAgent/`。

## 谁的样子要捏

`WorldLife/LifeMaking`：存下的镇子里，用一句话给样子的人（`who`，代码放 `people/<id>`）和有人属于的每一类人（`life.kind` 的 `who`，代码放 `kinds/<id>`，一份代码按 `character.variant()` 出这一类的每一个）。文件夹里还没有人物代码，或者代码是按别的话捏的（`who.txt` 记着），就要捏；给人物 Agent 的话是那句话本身，一类人后面加一句“这一类镇上有几个，一份代码出每一个”，镇子写了 `life.town{ about }` 的再加一句这是什么时候、什么地方（人物 Agent 看不到场景，衣服靠它合乎时代）。直接给了代码的人（玩家放的、手写的）不捏。

## 在游戏里

上帝 Agent 的 `residents` 把活派给它（`BuildMode/Residents`），它自己的对话和项目在 `<场景>/life-agent/`。存下以后建造模式重新读镇子，世界从此刻接着走；要捏的人排成一队，一个一个交给人物 Agent（`BuildMode/PeopleMaker`：每个人在 `<场景>/life-agent/make/<id>/` 有自己的人物 Agent 文件夹，话改了接着同一段对话改），捏好写进 `life/` 就出现在镇上；状态行说正在捏谁、还有几个。打开一个场景时镇子里有没捏的人，也接着捏。

不调模型走一遍（开发版的包）：`-LifeScript=<一个 life 文件夹>`（`BuildMode/Dev/LifeScript`）让脚本化的模型读场景、把那份镇子写成 `life.lua`（有名有姓的人改成一句话给样子，用的是他人物代码第一行的注释）、存下看图、看两天的镇志；捏人改成从那个文件夹复制人物代码（`-LifeMakeSeconds` 秒一个）。配 `-BuildResidents -BuildPrompt=给这个镇子住上人`。

测试在 `Dotnet/tests/GenerationGame.LifeAgent.Tests`（脚本化模型：给它的东西；一整轮读场景、写镇子、存下并看图和镇志、看镇子；出错说哪一行、坏的文件存不下；已有的镇子和玩家放的人是起点；谁要捏、捏过的不再捏、话改了再捏）。
