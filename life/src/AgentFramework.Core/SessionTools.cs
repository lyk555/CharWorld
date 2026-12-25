using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgentFramework.Model;
using Newtonsoft.Json.Linq;

namespace AgentFramework.Core
{
    /// <summary>
    /// The tools that reach into the session itself: Agent (start a subagent), SendMessage (continue one) and Skill (load a
    /// skill's instructions). The prompts and skills written for them rely on their names, descriptions,
    /// schemas and result shapes.
    /// </summary>
    public static class SessionTools
    {
        const string AgentDescription =
            "Launches a subagent to handle a complex, multi-step task on its own. Each agent has its own " +
            "instructions and tools; it works until it is done and hands back a single final message.";

        const string AgentUsage =
            "\n\nWhen not to use it: work a few of your own tool calls do, or a step whose result you need before you can decide " +
            "the next.\n\nUsage:\n- Give a description of three to five words and a prompt with the whole task: what to do, what " +
            "is known or decided, and what to hand back. An agent that starts empty knows only the prompt; one that starts with " +
            "this whole conversation needs only its task.\n- Start several agents in one response when their work is independent; " +
            "they run at the same time.\n- run_in_background: the call answers at once with the agent's id and you go on with your own " +
            "work while it runs; its report comes to you as a message when it is done (several in the background report as each " +
            "finishes). Your turn does not end before every agent you started in the background has reported: when you have nothing " +
            "left to do but wait, end your reply and the next report wakes you. Without it the call waits for the agent's report." +
            "\n- What an agent hands back is for you, not the user: tell the user what matters.\n- When " +
            "an agent's description says to use it proactively, use it whenever the task matches, without being asked.";

        /// <summary>What a subagent's turn becomes for the agent that started it: its answer and what it spent, or why it failed.</summary>
        static ToolOutcome HandBack(string agent, AgentSession child, TurnResult result)
        {
            if (result == null || result.Outcome == TurnOutcome.Interrupted || result.Outcome == TurnOutcome.Cancelled)
                return ToolOutcome.Stopped("The subagent was stopped.");
            // Whatever stopped the subagent, its parent hears it as a tool error and goes on.
            if (result.Outcome == TurnOutcome.Failed)
                return ToolOutcome.Fail($"The subagent failed: {result.Message}");
            var json = new JObject { ["agent"] = agent, ["result"] = result.FinalMessage };
            if (!string.IsNullOrEmpty(result.StructuredOutput))
                json["structured_output"] = result.StructuredOutput;
            json["session_id"] = child.Id;
            json["input_tokens"] = result.Usage.Input;
            json["output_tokens"] = result.Usage.Output;
            return ToolOutcome.Ok(json);
        }

        /// <summary>A background agent's report as its parent is told it: what the Agent tool would have answered.</summary>
        static AgentMessage Report(string description, AgentSession child, ToolOutcome outcome)
        {
            string head = $"The agent you started in the background, \"{description}\" (agent_id {child.Id}), ";
            string text = outcome.Success ? head + "has finished. Its report:\n" + outcome.Result
                : head + "did not finish: " + outcome.Error;
            return AgentMessage.Host(HostMessage.AgentReport, text);
        }

        /// <summary>Sends the child its message and waits for the turn it starts; a stopped parent ends the child.</summary>
        static async Task<TurnResult> RunChild(AgentSession child, string message, CancellationToken cancellation)
        {
            if (cancellation.IsCancellationRequested)
            {
                child.EndOnScheduler();
                return null;
            }
            var stopped = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (cancellation.Register(() => stopped.TrySetResult(true)))
            {
                var run = child.RunOnScheduler(message);
                var first = await Task.WhenAny(run, stopped.Task);
                if (first == run)
                    return await run;
                child.EndOnScheduler();
                return await run;
            }
        }

        /// <summary>The Agent tool of an agent with these subagents: its description lists them and its schema names them.</summary>
        public static ITool AgentTool(IReadOnlyList<AgentDefinition> subagents)
        {
            string description = $"{AgentDescription}\n\nAvailable agents:";
            foreach (var subagent in subagents)
                description += $"\n- {subagent.Name}: {subagent.Description}";
            description += AgentUsage;
            var schema = new JObject
            {
                ["type"] = "object",
                ["properties"] = new JObject
                {
                    ["description"] = new JObject { ["type"] = "string", ["description"] = "The task in three to five words." },
                    ["prompt"] = new JObject { ["type"] = "string", ["description"] = "The task for the agent, with everything it needs to know." },
                    ["subagent_type"] = new JObject
                    {
                        ["type"] = "string", ["description"] = "Which agent to start.", ["enum"] = new JArray(subagents.Select(s => s.Name)),
                    },
                    ["run_in_background"] = new JObject
                    {
                        ["type"] = "boolean",
                        ["description"] = "Answer at once and let the agent work while you go on; its report comes as a message when it is done.",
                    },
                },
                ["required"] = new JArray("description", "prompt", "subagent_type"),
            };
            // Needs no permission itself, and several may run at once: each subagent's calls are checked under its own permissions.
            var spec = new ToolSpec { Name = "Agent", Description = description, InputSchemaJson = Json.Write(schema), ReadOnly = true, ConcurrencySafe = true };
            return new FunctionTool(spec, async (args, context) =>
            {
                string type = args.Str("subagent_type");
                var session = context.Session;
                string description = args.Str("description") ?? "";
                var child = session.StartSubagent(type, context.Call.Id, description, out string error);
                if (child == null)
                    return ToolOutcome.Fail(error);
                if (args["run_in_background"]?.Type == JTokenType.Boolean && (bool)args["run_in_background"])
                {
                    // The turn's own stop ends it (an interrupt, the session's end); the call answering does not.
                    var turn = session.TurnToken;
                    string prompt = args.Str("prompt") ?? "";
                    session.BackgroundStarted(child);
                    session.Forget(async () =>
                    {
                        var done = await RunChild(child, prompt, turn);
                        child.ParkOrEnd();
                        session.BackgroundReported(child, Report(description, child, HandBack(type, child, done)));
                    });
                    return ToolOutcome.Ok(new JObject
                    {
                        ["agent_id"] = child.Id, ["description"] = description, ["status"] = "running in the background",
                        ["note"] = "Its report comes to you as a message when it is done; go on with your own work meanwhile.",
                    });
                }
                var result = await RunChild(child, args.Str("prompt") ?? "", context.Cancellation);
                // Kept for SendMessage when its parent offers it; ended otherwise. Its usage joins the parent's here.
                child.ParkOrEnd();
                return HandBack(type, child, result);
            });
        }

        public static readonly ITool SendMessage = new FunctionTool(
            new ToolSpec
            {
                Name = "SendMessage",
                Description =
                    "Sends a message to a subagent you started, named by its agent_id or the description you started it with. One that " +
                    "finished goes on from where it stopped, with all it knew, and answers as the Agent tool does; one running in the " +
                    "background gets the message at its next step.",
                InputSchemaJson =
                    "{\"type\":\"object\",\"properties\":{\"to\":{\"type\":\"string\",\"description\":\"The agent_id, or the description it was started with.\"}," +
                    "\"message\":{\"type\":\"string\",\"description\":\"What to tell it.\"}," +
                    "\"run_in_background\":{\"type\":\"boolean\",\"description\":\"Let it work in the background and go on (for agents that may).\"}}," +
                    "\"required\":[\"to\",\"message\"]}",
                ReadOnly = true,
                ConcurrencySafe = true,
            },
            async (args, context) =>
            {
                var target = context.Session.FindSubagent(args.Str("to"), out string error);
                if (target == null)
                    return ToolOutcome.Fail(error);
                // A turn of its own is under way: the message joins it, as the user's would.
                if (target.StateInternal == SessionState.Running)
                {
                    target.SendOnScheduler(AgentMessage.User(args.Str("message") ?? ""));
                    return ToolOutcome.Ok(new JObject { ["agent_id"] = target.Id, ["status"] = "queued" });
                }
                string refused = target.Reactivate();
                if (refused != null)
                    return ToolOutcome.Fail(refused);
                var result = await RunChild(target, args.Str("message") ?? "", context.Cancellation);
                target.ParkOrEnd();
                return HandBack(target.SubagentName, target, result);
            });

        const string SkillDescription = "Loads the instructions of one of the skills listed in your instructions. Use it when a skill fits the task.";

        /// <summary>The instructions with the arguments put in ($ARGUMENTS, $&lt;name&gt;); null with the error when a required one is missing.</summary>
        public static string PutSkillArguments(Skill skill, JObject args, string text, out string error)
        {
            error = null;
            var all = new List<string>();
            foreach (var argument in skill.Arguments)
            {
                JToken given = args?[argument.Name];
                bool has = given != null && given.Type != JTokenType.Null;
                if (!has && argument.Required)
                {
                    error = $"The skill {skill.Name} needs the argument {argument.Name}.";
                    return null;
                }
                string value = !has ? "" : given.Type == JTokenType.String ? (string)given : Json.Write(given);
                text = text.Replace("$" + argument.Name, value);
                if (has)
                    all.Add($"{argument.Name}: {value}");
            }
            return text.Replace("$ARGUMENTS", string.Join("\n", all));
        }

        /// <summary>The Skill tool; the skills that take arguments say which in its description, and "args" carries them by name.</summary>
        public static ITool SkillTool(IReadOnlyList<Skill> withArguments)
        {
            string description = SkillDescription;
            foreach (var skill in withArguments)
                description += $"\nArguments of {skill.Name}: " +
                               string.Join(", ", skill.Arguments.Select(a => $"{a.Name}{(a.Required ? "" : "?")} ({a.Description})"));
            var properties = new JObject { ["skill"] = new JObject { ["type"] = "string", ["description"] = "The skill's name." } };
            if (withArguments.Count > 0)
                properties["args"] = new JObject { ["type"] = "object", ["description"] = "The skill's arguments by name, for a skill that takes them." };
            var schema = new JObject { ["type"] = "object", ["properties"] = properties, ["required"] = new JArray("skill") };
            return new FunctionTool(new ToolSpec { Name = "Skill", Description = description, InputSchemaJson = Json.Write(schema), ReadOnly = true },
                (args, context) =>
                {
                    // A skill only the application loads is not one the model can call.
                    string name = args.Str("skill");
                    var skill = context.Session.FindSkill(name);
                    if (skill == null || !skill.ModelInvocable)
                        return ToolOutcome.Fail($"There is no skill {name}.");
                    string text = PutSkillArguments(skill, args.Obj("args"), context.Session.LoadSkillInstructions(skill), out string error);
                    if (text == null)
                        return ToolOutcome.Fail(error);
                    context.Session.NoteSkillInvoked(skill.Name);
                    var result = new JObject { ["skill"] = skill.Name, ["instructions"] = text };
                    if (skill.Resources.Count > 0)
                        result["files"] = new JArray(skill.Resources.Select(r => $"skills/{skill.Name}/{r.Path}"));
                    return ToolOutcome.Ok(result);
                });
        }
    }
}
