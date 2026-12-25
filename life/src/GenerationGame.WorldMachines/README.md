# WorldMachines：一个世界的自然，和照它算的机器

不依赖引擎，不认识人和镇子。`Docs/Machines_Plan_20261223.md` 的 P0；接进居民的世界的是 `WorldLife` 的 `LifeMachines`、`LifeNature`、`LifeSeen`。

- `Nature`：一个世界的自然，全是数据：有哪几种劲（`NatureKind`）、哪些道理（`NatureLaw`：什么料的什么部件把哪种劲变成哪种，变过去几成，什么时候才成）、自然白给的（`NatureGift`：人、马、溪水、风、柴、煤、自己会放出劲的料）、料（`NatureStuff`）。`Ring()` 找转一圈多出来的圈（白给）。
- `NatureReal`：现实那一套，什么都没说的世界用它。数照力学和热学估，整台机器和历史上有数的比（`MachineTool check`），不是一台台调出来的。
- `NatureMadeUp`：照种子编的一套，现实那套里的轮子、杠杆照旧，另有几种自己的劲和二十几条自己的道理。同一个种子，同一套。
- `MachinePart`、`Machine`：部件怎么接。`MachineWorks`：接起来算成什么（只算稳稳转着时）；多大、用什么料、多少压力由 `Best` 挑，结构不由它挑。

`NatureSaid`：把说出来的自然（`made_up`、`kinds`、`laws`、`gifts`、`smelts`、`without`）读成 `Nature`。`NatureWords`：把一串部件、一条道理说成话，查接不接得上。

道理里的式子是 `Func<NatureAt, double>`；式子由 Lua 写的（`rule`）由用这个库的一方接（和 `ICellDriftRule` 一样），这里不引用 Lua。

不开画面跑：`dotnet run -c Release --project Dotnet/tools/GenerationGame.MachineTool -- check | real | madeup | odd | show -seed 7`。
