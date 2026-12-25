# AgentFramework.Core

Agent 框架的核心：定义、流程图与执行器、会话、工具、权限、上下文压缩、子 Agent、技能、任务清单、会话存储。纯 .NET（C# 9、.NET Standard 2.1），不引用 Unity，也不引用项目的任何程序集；只引用 `AgentFramework.Model`。Unity 外用 `Dotnet/src/AgentFramework.Core` 编译，测试在 `Dotnet/tests/AgentFramework.Core.Tests`（`powershell -File Tools/Run-Tests.ps1`，全部用脚本化模型，不调真实模型）。

## 有什么

| 文件 | 内容 |
|---|---|
| `Definition.cs` | `AgentDefinition`（纯数据，`FromJson`/`ToJson`）和把它编成会话用的 `CompiledDefinition` |
| `Graph.cs`、`Templates.cs`、`Nodes.cs` | 流程图、执行器、图检查；Claude Code 循环模板；一轮里的各个步骤节点 |
| `AgentSession.cs` 及 `ModelStep.cs`、`ToolStep.cs`、`Compaction.cs`、`SessionResume.cs` | 会话：消息、排队、打断、记录、用量、任务、技能、子 Agent；调模型、跑工具、压缩、续接 |
| `Tools.cs`、`BuiltInTools.cs`、`SessionTools.cs` | 工具接口、权限；Read/Write/Edit/Glob/Grep、任务工具；Agent、SendMessage、Skill |
| `Checks.cs` | 检查槽和任务清单提醒（清单为空也提醒建一个） |
| `Context.cs` | 压缩策略（默认 20 万窗口，再取模型容量较小者）、清旧工具结果、检查点 |
| `ProjectFiles.cs` | `IProjectFiles`：磁盘实现（以一个文件夹为根，路径出不去）和内存实现 |
| `Skills.cs` | 技能；`SkillFolder` 读文件夹里带 front matter 的 markdown（`<名>.md` 或 `<名>/SKILL.md`） |
| `SessionStore.cs` | `ISessionStore`；`FileSessionStore`（`<根>/<会话>.jsonl` 追加写，图片在 `<根>/<会话>/images/`）和内存实现 |
| `SessionOptions.cs` | 会话选项、`SessionHost`、`SessionEventQueue`、会话的调度器 |

## Claude Code 循环这张图

```
Start → AddMessage → ManageContext ─(Done/Compacted)→ CallModel
CallModel ─ToolCalls→ RunTools ─Done→ JoinQueued ─(Joined/NoneQueued)→ ManageContext
CallModel ─Text→ CheckOutput ─Passed→ CheckBeforeEnd ─Passed→ EndTurn → WaitForMessage ─Received→ AddMessage
CheckOutput ─Rewrite→ AddReminder；CheckBeforeEnd ─Blocked→ AddReminder；AddReminder → ManageContext
CallModel ─ContextOverflow→ CompactAfterOverflow(force) → CallModel
RunTools ─EndTurn→ EndTurn；各节点的 Failed → EndTurn
```

它是 `Templates.ClaudeCodeLoop()` 给出的数据，定义里 `Graph` 为空时用它；改连线、加节点（`AgentNodes.Registry.With(...)`）或换整张图都不用改会话。检查放在节点的配置里，例如场景 Agent 在 RunTools 上挂任务清单提醒：`Templates.Configure(loop, "RunTools", {"afterToolChecks":[{"kind":"TaskListReminder"}]})`。

## 宿主怎么用

```csharp
var definition = AgentDefinition.FromJson(json);           // 或直接 new
var session = AgentSession.Create(definition, new SessionOptions
{
    ResolveModel = name => providers[name],                 // 定义里的 Model 引用
    ReasoningEffortFor = area => settings.EffortFor(area),  // 定义里的 ThinkingArea
    Files = new DiskProjectFiles(projectFolder),
    ToolProviders = { sceneTools },                         // 宿主的工具，定义按名字取用
    Store = new FileSessionStore(sessionsFolder),
    Host = new MyHost(),                                    // 技能的 !{key}、压缩时的状态说明
});
using var queue = new SessionEventQueue(session, withSubagents: true);
session.Send("建一座小屋");                                 // 或 await session.RunAsync(...)
// 主线程每帧：while (queue.TryDequeue(out var e)) Show(e);
```

- **加工具：** 实现 `ITool`（`Spec` 写名字、说明、手写的 JSON schema、`ReadOnly`、可选 `ConcurrencySafe`、`TimeoutSeconds`；`ExecuteAsync(JObject 参数, ToolContext)`），或用 `FunctionTool`。放进一个 `IToolProvider` 交给 `SessionOptions.ToolProviders`，定义的 `Tools` 写它的名字（`"*"` 是宿主的全部工具）。结果用 `ToolOutcome.Ok(...)`、`Fail(...)`；`Ok` 可以带图片（`ContentPart` 图片），这一批结果之后作为一条“观察”消息给模型看。
- **工具的线程：** 会话和它的子 Agent 在同一个调度器上一次跑一段（线程池上，不占主线程）；工具从这里开始执行。要在 Unity 主线程做的事由工具自己转过去再 `await`；耗时的同步工作放进 `Task.Run`，不要在工具里同步阻塞。
- **并发：** 同一条回复里的调用按顺序跑；只读工具和 Agent 调用相邻时一起跑（Claude Code 的做法）。节点配置 `order` 可改成 `AllInOrder` 或 `AllTogether`。
- **权限：** 只有 dontAsk：定义给的工具都允许；定义的 `Permissions.Deny` 规则（可按参数内容）和宿主的 `PermissionHook` 可以拒绝某次调用。子 Agent 只有它自己定义里写的工具，和父会话共用同一批工具提供者（同一份活资源）。
- **事件：** 只有一种 `SessionEvent`，按 `Kind` 区分：轮开始、回复文字片段、思考片段、整段回复、工具调用的输入边写边来的片段（`ToolInputDelta`，写代码时给人看）、工具开始/结束（带一行摘要）、消息排队/并入/被拒、任务清单变了、压缩、用量、子 Agent 开始/结束、错误、轮结束（`Result`）、会话结束。事件在会话的工作线程上按顺序发出；`SessionEventQueue` 把它们排好交给 UI 线程。
- **在两步之间等：** 每次问模型之前会 `await SessionHost.BeforeRequestAsync(session)`（子 Agent 也是）。宿主可以让 Agent 在这里停一会儿（机器内存紧：场景 Agent 的 `Hold`），这时上一步的工具都已做完、对话不变；等着时被打断，放行后这一轮就结束。默认立即返回。
- **续接：** 新会话 `await session.ResumeAsync(id)`，返回 null 表示接上；进程中途停下的那一轮会补齐工具结果。
- **没有轮数和时间上限：** 只有模型层每次请求的超时和宿主给工具设的超时。输出上限用定义的 `MaxOutputTokens`（场景 Agent 为 256,000），随请求发出（`ModelRequestOptions.MaxOutputTokens`）。

## 没带的，和为什么

方案 6.6：只带用得上的。后台任务、动态工作流、记忆、知识库、MCP、会话分叉与回退、子图与汇合节点、备用模型、预算与截止时间、请求前缀记录、ask/acceptEdits 权限模式、fork 式子 Agent、子 Agent 的隔离副本都没有做：用它的 Agent 都是一个主 Agent 加普通的帮手子 Agent，用不上这些。可视化编辑器在 U8 用 Graph Toolkit 做；`ScriptableObject` 外壳以后放在 `AgentFramework.Unity`。

## 几处取舍

- **线程模型：** 一棵会话树一个独占调度器（`ConcurrentExclusiveSchedulerPair`），不占主线程。
- **工具失败：** 回给模型的是紧凑的 `{"error": ...}`，工具另有内容时才带 `diagnostics`，少占上下文。
- **`ReadOnly` 默认 false**：没写明的按“会改东西”处理，更保险；只读的才和别的只读调用一起跑。
- **长结果另存**在会话记录里（`saved_output`），不另写 `outputs/` 文件；Read/Grep 照样能读 `outputs/<调用>.txt`。
- **图片**由会话交给存储按 id 存（记录里是 `{"type":"image","artifact":{"id":…}}`）；没有存储时内联字节。
