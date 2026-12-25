# GodAgent：上帝模式里玩家对着说话的那一个

`Docs/GodChat_Plan_20261218.md` 第 4 节。制作层，不引用 Unity，也不认识场景、镇子和别的 Agent：只认 `IGodWorker`（能派活的：工具叫什么、管什么、交一个活拿回结果）和宿主给的手（`GodAgentOptions.Hands`，现成的工具）。宿主是建造模式的 `BuildMode/God`，接上的是建造 Agent（工具 `build`）和居民 Agent（工具 `residents`），两个都不改，各接着自己那段对话。

- **不转述：** 玩家的原话、选中的东西、点的地方、贴的图由宿主原样交给干活的 Agent（`GodWork.Message()`：没有附言时一字不差）。`words` 只写对方不知道的：哪部分归它、别的 Agent 刚做出了什么。同一句话不给同一个 Agent 两遍。
- **自己的手：** 建造模式给的是 `world`（`WorldLife/LifeHands` 的 Lua，说明在 `StreamingAssets/GodAgent/world.txt`）和 `look`（从上往下的一张图）。此刻发生的事、一个人的样子、规则，它自己做，不派出去。
- **一件事只问一次模型：** 调用带 `last` 时，干活的 Agent 的回话就是这一轮的结尾，上帝 Agent 不再说话。
- **中途说的话** 直接进正在干活的那个 Agent（`SayAsync`），再经 `said_meanwhile` 告诉上帝 Agent，所以这一轮不会就此结束。没人在干活时，进上帝 Agent 自己这一轮。
- **停：** 打断上帝 Agent，派出去的活跟着停；`WhenIdleAsync` 等它们都停下。
- **撤销** 由宿主做，`Undone` 让下一句话前面带上一句“刚才那个要求撤了”。
- 思考固定在低档（玩家把场景那一档关掉时也关）。

面板：几个 Agent 的话进同一个 `BuildFeed`，`Lead = "GodAgent"`：谁说的话都照来的先后出现，开始和结束看上帝 Agent 的。

测试：`Dotnet/tests/GenerationGame.GodAgent.Tests`；不花钱地在游戏里走：`-GodScript=<文件>`（写法同 `-SceneScript`），不给时，有 `-SceneScript` 或 `-LifeScript` 就把每句话原样交给那一个。

用真实模型看派得准不准（先问用户）：`dotnet run -c Release --project Dotnet/tools/GenerationGame.GodTool -- -settings <settings.json> -cases Reference/GodCases/cases.json -cells Local/Cells/<切好的港镇> -out <文件>`（`-only 16,18` 只问几例）：干活的是替身，它自己的手动的是真的港镇（推演到第三天），整套约 470 万输入 token、九成六走缓存。`-lua <文件>` 不问模型，只跑一段 `world` 的 Lua。改了 `StreamingAssets/GodAgent` 里的说明后跑。
