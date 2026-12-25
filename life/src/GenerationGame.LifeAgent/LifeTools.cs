using System;
using System.Collections.Generic;
using System.Linq;
using AgentFramework.Core;
using AgentFramework.Model;
using Newtonsoft.Json.Linq;

namespace GenerationGame.LifeAgent
{
    /// <summary>
    /// The three tools of the residents' agent as the model sees them: execute, look, life_info (named life_execute, life_look,
    /// life_life_info). The work is the live town's.
    /// </summary>
    public static class LifeTools
    {
        public const string Provider = "life";
        public const string Execute = Provider + "_execute";
        public const string Look = Provider + "_look";
        public const string Info = Provider + "_life_info";

        public const double TimeoutSeconds = 180;

        public const string ExecuteDescription =
            "Run Lua on the town and return what it printed (and what the chunk returned). The town is what the project's life.lua makes: " +
            "each execute runs life.lua (then the player's placed.lua) as the game runs it, and then your code in the same sandbox, so your " +
            "code sees the town and can try a line before you write it in the file; what your code adds is not kept. Ask the scene with " +
            "scene.things(pattern), scene.files(), scene.read(path), scene.ground(x, y, z), and the town with town.people(), town.places(), " +
            "town.spots(), town.kinds(). life.save() keeps life.lua as it is now for the game, which then has the people still to be made " +
            "made from their words. The interface is in the life skill. Coordinates are the scene's metres, +Z up. An error names the line. " +
            "look: once the code has run, look at the town with these arguments of the look tool and return what it shows with this result.";

        public const string LookDescription =
            "Look at the town as the game has it (life.lua, then the player's placed.lua). map: the ground from above (the scene's own " +
            "picture: streets, roofs, water) around centre {x, y} (default: the middle of the places), size metres across (default: all " +
            "the places), with the places as large numbered rings and their spots as small dots; with day and time (\"8:30\"), the people " +
            "there then as numbered dots; the legend in the result says whose each number is and what they are doing. log: the town's " +
            "days as the game lives them from four in the morning of the first day (days, 1 to 14, default 3; from, the first day shown): " +
            "where each person went and why, who met whom, what they did with each other, and the threads over those days. Images stay in " +
            "the conversation; max_size sets the map's longest side (1024 default).";

        public const string InfoDescription =
            "The town now: every person (id, name, home, work, kind and which one of it, their words, whether their look is made yet), " +
            "every kind, every place, what is sown (bonds, debts, what is said, what someone means to do), whether life.lua is saved, " +
            "and who the game is making now.";

        /// <summary>The descriptions the model gets, by tool; a host whose scene is asked another way puts its own.</summary>
        public static readonly Dictionary<string, string> Told = new Dictionary<string, string> { [Execute] = ExecuteDescription, [Look] = LookDescription, [Info] = InfoDescription };

        static readonly JObject LookSchemaObject = new JObject
        {
            ["type"] = "object",
            ["properties"] = new JObject
            {
                ["map"] = new JObject
                {
                    ["type"] = "object",
                    ["properties"] = new JObject
                    {
                        ["centre"] = new JObject { ["type"] = "array", ["items"] = new JObject { ["type"] = "number" }, ["minItems"] = 2, ["maxItems"] = 2 },
                        ["size"] = new JObject { ["type"] = "number", ["minimum"] = 10, ["maximum"] = 1000 },
                        ["day"] = new JObject { ["type"] = "integer", ["minimum"] = 1, ["maximum"] = 14 },
                        ["time"] = new JObject { ["type"] = "string", ["pattern"] = "^\\d{1,2}:\\d{2}$" },
                    },
                    ["additionalProperties"] = false,
                },
                ["log"] = new JObject
                {
                    ["type"] = "object",
                    ["properties"] = new JObject
                    {
                        ["days"] = new JObject { ["type"] = "integer", ["minimum"] = 1, ["maximum"] = 14 },
                        ["from"] = new JObject { ["type"] = "integer", ["minimum"] = 1, ["maximum"] = 14 },
                    },
                    ["additionalProperties"] = false,
                },
                ["max_size"] = new JObject { ["type"] = "integer", ["minimum"] = 256, ["maximum"] = 1600 },
            },
            ["additionalProperties"] = false,
        };

        public static readonly string LookSchema = LookSchemaObject.ToString(Newtonsoft.Json.Formatting.None);

        public const string LookArgument = "look";

        public static readonly string ExecuteSchema = new JObject
        {
            ["type"] = "object",
            ["properties"] = new JObject
            {
                ["code"] = new JObject { ["type"] = "string", ["description"] = "Lua to run after life.lua." },
                [LookArgument] = new JObject(LookSchemaObject.Properties().Select(p => new JProperty(p.Name, p.Value.DeepClone())))
                {
                    ["description"] = "Look at the town once the code has run, with the look tool's arguments: what it shows comes back with this result.",
                },
            },
            ["required"] = new JArray("code"),
            ["additionalProperties"] = false,
        }.ToString(Newtonsoft.Json.Formatting.None);

        public const string InfoSchema = "{\"type\":\"object\",\"properties\":{},\"additionalProperties\":false}";

        static List<ContentPart> Images(IEnumerable<LifeImage> images) => images.Select(i => ContentPart.MakeImageBytes(i.Bytes, i.MediaType)).ToList();

        static ToolOutcome Broken(string tool, Exception error) => ToolOutcome.Fail($"{tool}: {error.Message}");

        public static IToolProvider For(LiveLife life)
        {
            var execute = new FunctionTool(new ToolSpec
            {
                Name = Execute, Description = Told[Execute], InputSchemaJson = ExecuteSchema, TimeoutSeconds = TimeoutSeconds,
            }, async (args, context) =>
            {
                try
                {
                    var step = await life.ExecuteAsync((string)args["code"] ?? "", context.Cancellation).ConfigureAwait(false);
                    if (!step.Ok)
                    {
                        var failed = ToolOutcome.Fail(step.Error ?? "execute failed");
                        failed.Result = Json.Write(step.Receipt);
                        return failed;
                    }
                    if (!(args[LookArgument] is JObject lookArguments))
                        return ToolOutcome.Ok(step.Receipt);
                    var seen = await life.LookAsync(lookArguments, context.Cancellation).ConfigureAwait(false);
                    if (!seen.Ok)
                    {
                        step.Receipt["look_failed"] = seen.Error;
                        return ToolOutcome.Ok(step.Receipt);
                    }
                    step.Receipt[LookArgument] = seen.Result;
                    return ToolOutcome.Ok(step.Receipt, Images(seen.Images));
                }
                catch (Exception e) when (!(e is OperationCanceledException))
                {
                    return Broken("execute", e);
                }
            });
            var look = new FunctionTool(new ToolSpec
            {
                Name = Look, Description = Told[Look], InputSchemaJson = LookSchema, ReadOnly = true, ConcurrencySafe = true,
                TimeoutSeconds = TimeoutSeconds, NeverSpill = true,
            }, async (args, context) =>
            {
                try
                {
                    var seen = await life.LookAsync(args, context.Cancellation).ConfigureAwait(false);
                    return seen.Ok ? ToolOutcome.Ok(seen.Result, Images(seen.Images)) : ToolOutcome.Fail(seen.Error);
                }
                catch (Exception e) when (!(e is OperationCanceledException))
                {
                    return Broken("look", e);
                }
            });
            var info = new FunctionTool(new ToolSpec
            {
                Name = Info, Description = Told[Info], InputSchemaJson = InfoSchema, ReadOnly = true, ConcurrencySafe = true, TimeoutSeconds = TimeoutSeconds,
            }, async (args, context) =>
            {
                try
                {
                    return ToolOutcome.Ok(await life.InfoAsync(context.Cancellation).ConfigureAwait(false));
                }
                catch (Exception e) when (!(e is OperationCanceledException))
                {
                    return Broken("life_info", e);
                }
            });
            return new ToolProvider(execute, look, info);
        }
    }
}
