using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgentFramework.Core;
using AgentFramework.Model;
using AgentFramework.Model.Dev;
using CharWorld;
using CharWorld.Life;
using GenerationGame.ModelSettings;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Settings = GenerationGame.ModelSettings.ModelSettings;

/// <summary>
/// The building agent of the character world: reads {"say": words} and {"stop": true}, one JSON a line, and tells what it does the same
/// way. One world, one conversation, kept in the world's folder.
///   builder -root &lt;CharWorld&gt; -world &lt;folder&gt; -settings &lt;the game's model settings file&gt; -budget &lt;USD for each saying; 0: no limit&gt; [-script &lt;JSON&gt;: answers instead of a model]
/// </summary>
static class Program
{
    static readonly object Out = new object();
    static readonly TextWriter Lines = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };

    static void Tell(string kind, params object[] rest)
    {
        var o = new JObject { ["k"] = kind };
        for (int i = 0; i + 1 < rest.Length; i += 2)
            o[(string)rest[i]] = rest[i + 1] == null ? null : JToken.FromObject(rest[i + 1]);
        lock (Out)
            Lines.WriteLine(o.ToString(Formatting.None));
    }

    static string root, world, folder, file, checkedLast = "";

    // A turn does not end on a world that cannot be opened: what the last check said is all this looks at.
    static CheckAnswer Opens(CheckContext context) =>
        checkedLast.StartsWith("ERROR ", StringComparison.Ordinal) && !checkedLast.StartsWith("ERROR of the program", StringComparison.Ordinal) ? CheckAnswer.Block("The world cannot be opened yet, so the player sees nothing. Mend this first, and do not stop before it opens:\n" + checkedLast)
        : checkedLast.Contains("there is no '@'") ? CheckAnswer.Block("The player has nowhere to start, and the place is not finished. Go on until it is one the player can walk in.")
        : null;

    static async Task<string> See(CancellationToken stop, params string[] args)
    {
        var start = new ProcessStartInfo("node") { WorkingDirectory = root, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, CreateNoWindow = true };
        foreach (string a in new[] { Path.Combine(root, "see.mjs"), world }.Concat(args))
            start.ArgumentList.Add(a);
        using var p = Process.Start(start);
        p.StandardInput.Close();
        var output = p.StandardOutput.ReadToEndAsync();
        var errors = p.StandardError.ReadToEndAsync();
        // However large the world is, it is waited for; the builder itself ends code that never ends.
        try
        {
            await p.WaitForExitAsync(stop);
        }
        catch (OperationCanceledException)
        {
            p.Kill(true);
            throw;
        }
        return (await output + await errors).Trim();
    }

    static async Task<ToolOutcome> Checked(ToolContext context, JObject result)
    {
        string check = checkedLast = await See(context.Cancellation, "check");
        Tell("check", "t", check);
        result["check"] = check;
        return ToolOutcome.Ok(result);
    }

    static FunctionTool Tool(string name, string about, string schema, bool reads, Func<JObject, ToolContext, Task<ToolOutcome>> run) =>
        new FunctionTool(new ToolSpec { Name = name, Description = about, InputSchemaJson = schema, ReadOnly = reads, NeverSpill = true, TimeoutSeconds = 0 }, run);

    // The world file, beside the old one and down on the disk, and only then in its place: written straight over it, all that was built and paid for is gone when the computer fails within the next seconds,
    // for nowhere else is there more than what stood before this request. (Where that cannot be done for two seconds, as something reads it all the time, it is written over it after all.)
    static void Put(string text)
    {
        var bytes = new UTF8Encoding(false).GetBytes(text);
        string part = file + ".part";
        using (var to = File.Create(part))
        {
            to.Write(bytes);
            to.Flush(true);
        }
        for (int tries = 0; ; ++tries, Thread.Sleep(100))
            try
            {
                File.Move(part, file, true);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (tries < 20)
                    continue;
                File.WriteAllBytes(file, bytes);
                File.Delete(part);
                return;
            }
    }

    static IEnumerable<ITool> Tools()
    {
        yield return Tool("write_world", "Writes the whole world file (JavaScript in the words of the guide). What the program finds wrong comes back.",
            "{\"type\":\"object\",\"properties\":{\"code\":{\"type\":\"string\",\"description\":\"The complete file.\"}},\"required\":[\"code\"],\"additionalProperties\":false}", false, async (a, c) =>
            {
                string code = (string)a["code"] ?? "";
                if (code.Trim().Length == 0)
                    return ToolOutcome.Fail("code is empty");
                Put(code);
                return await Checked(c, new JObject { ["characters"] = code.Length });
            });
        yield return Tool("add_world", "Writes further code after the end of the world file; the player sees each building rise as it is written. What the program finds wrong comes back.",
            "{\"type\":\"object\",\"properties\":{\"code\":{\"type\":\"string\",\"description\":\"What comes after what is there; nothing that is already in the file.\"}},\"required\":[\"code\"],\"additionalProperties\":false}", false, async (a, c) =>
            {
                if (!File.Exists(file))
                    return ToolOutcome.Fail("there is no world yet; begin it with write_world");
                string code = (string)a["code"] ?? "";
                if (code.Trim().Length == 0)
                    return ToolOutcome.Fail("code is empty");
                Put(File.ReadAllText(file).TrimEnd() + "\n\n" + code.Trim() + "\n");
                return await Checked(c, new JObject { ["characters_in_all"] = new FileInfo(file).Length });
            });
        yield return Tool("edit_world", "Changes the world file: each old text, which must occur exactly once, is replaced by its new text, in order. An edit that does not fit is told and left out; the others are made.",
            "{\"type\":\"object\",\"properties\":{\"edits\":{\"type\":\"array\",\"minItems\":1,\"items\":{\"type\":\"object\",\"properties\":{\"old\":{\"type\":\"string\"},\"new\":{\"type\":\"string\"}},\"required\":[\"old\",\"new\"],\"additionalProperties\":false}}},\"required\":[\"edits\"],\"additionalProperties\":false}", false, async (a, c) =>
            {
                if (!File.Exists(file))
                    return ToolOutcome.Fail("there is no world yet; write it with write_world");
                string text = File.ReadAllText(file).Replace("\r\n", "\n");
                int made = 0;
                var not = new JArray();
                foreach (var e in (a["edits"] as JArray ?? new JArray()).OfType<JObject>())
                {
                    string next = BuiltInTools.ReplaceText("the file", text, ((string)e["old"] ?? "").Replace("\r\n", "\n"), ((string)e["new"] ?? "").Replace("\r\n", "\n"), false, out _, out string error);
                    if (next == null)
                    {
                        string old = (string)e["old"] ?? "";
                        not.Add(new JObject { ["old"] = old.Length > 120 ? old.Substring(0, 120) + "…" : old, ["error"] = error });
                        continue;
                    }
                    text = next;
                    ++made;
                }
                if (made > 0)
                    Put(text);
                var result = new JObject { ["made"] = made };
                if (not.Count > 0)
                    result["left_out"] = not;
                return await Checked(c, result);
            });
        yield return Tool("read_world", "The world file as it is now, with line numbers.",
            "{\"type\":\"object\",\"properties\":{\"from\":{\"type\":\"integer\"},\"lines\":{\"type\":\"integer\"}},\"additionalProperties\":false}", true, (a, c) =>
            {
                if (!File.Exists(file))
                    return Task.FromResult(ToolOutcome.Fail("there is no world yet"));
                var lines = File.ReadAllText(file).Replace("\r\n", "\n").Split('\n');
                int from = Math.Max(1, (int?)a["from"] ?? 1), count = (int?)a["lines"] ?? lines.Length;
                return Task.FromResult(ToolOutcome.Ok(string.Join("\n", lines.Skip(from - 1).Take(count).Select((l, i) => $"{from + i}\t{l}"))));
            });
        if (alone)
            yield return Tool("people", "Gives the place its residents, or changes who lives there and how. Somebody else does it, who reads the world file and writes each person's home, work, day, nature, and what is between them; from then on they live there by the clock. Say in a few sentences, in the player's language, what the player wants of the people and what you know of the place that its code does not say. Only once every building opens and can be reached; it takes some minutes. What was done comes back in words.",
            "{\"type\":\"object\",\"properties\":{\"request\":{\"type\":\"string\"}},\"required\":[\"request\"],\"additionalProperties\":false}", false, async (a, c) => await People((string)a["request"] ?? "", c));
        yield return Tool("look", "Pictures of the world as the player sees it. Give the places, each \"x,z\" or \"x,z,y\" or \"x,z,y,zoom,hour,turn\": metres; y the height of the floor (empty: the lowest); zoom metres a character (.06 as the game, .2 to .3 a wide view); hour 0 night 1 dusk 2 dawn 3 noon; turn the side one looks from, in degrees (0 from +x +z, 180 shows the backs). A place inside a room shows the room opened. For example \"0,4\", \"-12,6,3.2\", \"0,0,,.25,3\", \"0,0,,.12,0,180\".",
            "{\"type\":\"object\",\"properties\":{\"places\":{\"type\":\"array\",\"minItems\":1,\"items\":{\"type\":\"string\"}}},\"required\":[\"places\"],\"additionalProperties\":false}", true, async (a, c) =>
            {
                var places = (a["places"] as JArray ?? new JArray()).Select(p => ((string)p ?? "").Replace(" ", "")).ToList();
                var bad = places.Where(p => !System.Text.RegularExpressions.Regex.IsMatch(p, @"^-?[\d.]+,-?[\d.]+(,-?[\d.]*){0,4}$")).ToList();
                if (places.Count == 0 || bad.Count > 0)
                    return ToolOutcome.Fail("a place is \"x,z[,y[,zoom[,hour[,turn]]]]\": " + string.Join(" ", bad));
                string said = await See(c.Cancellation, new[] { "look" }.Concat(places).ToArray());
                if (!said.Contains(".png") || said.Contains("ERROR"))
                    return ToolOutcome.Fail(said);
                var images = new List<ContentPart>();
                var notes = new List<string>();
                int n = 0;
                foreach (string line in said.Split('\n').Select(l => l.Trim()).Where(l => l.Contains(".png")))
                {
                    int end = line.IndexOf(".png", StringComparison.Ordinal) + 4;
                    images.Add(ContentPart.MakeImageBytes(File.ReadAllBytes(line.Substring(0, end)), "image/png"));
                    notes.Add($"{n + 1}: {places[Math.Min(n, places.Count - 1)]} {line.Substring(end).Trim()}".Trim());
                    ++n;
                }
                return ToolOutcome.Ok(new JObject { ["pictures"] = new JArray(notes) }, images);
            });
    }

    static Purse purse;

    // The residents' agent (life/run/life.exe --agent), its words passed on, its cost out of the same purse.
    static async Task<ToolOutcome> People(string request, ToolContext context)
    {
        if (request.Trim().Length == 0)
            return ToolOutcome.Fail("request is empty");
        if (!File.Exists(Path.Combine(folder, "built.json")))
            return ToolOutcome.Fail("there is no world yet for anyone to live in");
        // (told of nothing or less, that one would take it for no limit at all)
        if (purse.Left < .0001)
            return ToolOutcome.Fail("the money for this request is used up");
        var start = new ProcessStartInfo(Path.Combine(root, "life", "run", "life.exe")) { WorkingDirectory = root, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, CreateNoWindow = true };
        foreach (string s in new[] { folder, "--agent", "--budget", double.IsInfinity(purse.Left) ? "0" : purse.Left.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture) })
            start.ArgumentList.Add(s);
        start.Environment["CHARWORLD_ROOT"] = root;
        start.Environment["CHARWORLD_MODELS"] = settingsFile;
        using var p = Process.Start(start);
        var errors = p.StandardError.ReadToEndAsync();
        JObject end = null;
        double paid = 0;
        try
        {
            p.StandardInput.WriteLine(new JObject { ["say"] = request }.ToString(Formatting.None));
            p.StandardInput.Flush();
            while (end == null && await p.StandardOutput.ReadLineAsync().WaitAsync(context.Cancellation) is string line)
            {
                JObject o;
                try
                {
                    o = JObject.Parse(line);
                }
                catch (JsonException)
                {
                    continue;
                }
                switch ((string)o["k"])
                {
                    case "words": Tell("words", "t", (string)o["t"]); break;
                    case "tool": Tell("tool", "tool", "people"); break;
                    case "did":
                        if ((bool?)o["ok"] == false)
                            Tell("note", "t", "people: " + (string)o["t"]);
                        break;
                    case "spent":
                        purse.Spent += (double)o["usd"] - paid;
                        paid = (double)o["usd"];
                        Tell("spent", "usd", Math.Round(purse.Spent - kept, 4));
                        break;
                    case "end": end = o; break;
                }
            }
            p.StandardInput.Close();
            await p.WaitForExitAsync(new CancellationTokenSource(5000).Token);
        }
        catch (OperationCanceledException)
        {
            if (!p.HasExited)
                p.Kill(true);
            if (context.Cancellation.IsCancellationRequested)
                throw;
        }
        if (end == null)
            return ToolOutcome.Fail("the residents could not be written: " + await errors);
        bool well = (bool)end["ok"];
        var result = new JObject { [well ? "done" : "stopped"] = (string)end["t"], ["kept"] = (int?)end["saves"] > 0 };
        return well || (int?)end["saves"] > 0 ? ToolOutcome.Ok(result) : ToolOutcome.Fail(result.ToString(Formatting.None));
    }

    static string settingsFile = "";
    // Whether it is the only one the player talks to; else somebody else sees to who lives there (life/host/God.cs).
    static bool alone = true;
    static double kept;

    // The code in arguments that are still arriving: {"code":"… as far as it goes.
    static string Written(string json)
    {
        var m = System.Text.RegularExpressions.Regex.Match(json, "\"code\"\\s*:\\s*\"");
        if (!m.Success)
            return null;
        var s = new StringBuilder();
        for (int i = m.Index + m.Length; i < json.Length && json[i] != '"'; ++i)
        {
            if (json[i] != '\\')
            {
                s.Append(json[i]);
                continue;
            }
            if (++i >= json.Length)
                break;
            if (json[i] == 'u')
            {
                if (i + 4 >= json.Length)
                    break;
                s.Append((char)Convert.ToInt32(json.Substring(i + 1, 4), 16));
                i += 4;
            }
            else
                s.Append(json[i] switch { 'n' => '\n', 't' => '\t', 'r' => '\r', 'b' => '\b', 'f' => '\f', var c => c });
        }
        return s.ToString();
    }

    // What a world is written in is said once, when it is begun, and kept beside it (the file "language": en or zh; without it Chinese); what is built on beside it is in the same. The guide's examples are Chinese, so English has to be asked for at length.
    static string InEnglish()
    {
        string file = Path.Combine(root, "worlds", world.Split('/', '\\')[0], "language");
        return !File.Exists(file) || File.ReadAllText(file).Trim().ToLowerInvariant() != "en" ? "" : """


            # 这个世界用英文

            不管玩家用什么语言说话，这个世界里的字全是英文：`title` 的名字和那句话，每栋房子、每间屋的 `name`，招牌，你起的材料和东西的名字，`folk` 的 `name` 和 `about`，交给 `people` 的话。人名、地名要像那个地方、那个年代的人会起的，不要拼音，不要中英混写。说明书里的中文名字只是例子，写的时候都换成英文，像这样：
                title('Saltmarsh Cove', 'A fishing village below the cliffs, where the herring boats come in at dusk')
                put([12,-20], tavern, {name:'The Old Anchor'})
                folk('', {name:'Tom Reed', about:'Mends nets on the quay and knows whose boat is late', at:'The Old Anchor/Taproom', by:'counter'})
            边上已经造好的地方、已经有的名字，照原样写，一个字母都不改。只有最后跟玩家说的话，用玩家说的语言。
            """;
    }

    static string Arg(string[] args, string name, string otherwise = "")
    {
        int at = Array.IndexOf(args, "-" + name);
        return at >= 0 && at + 1 < args.Length ? args[at + 1] : otherwise;
    }

    static async Task<int> Main(string[] args)
    {
        root = Path.GetFullPath(Arg(args, "root", "."));
        world = Arg(args, "world");
        folder = Path.Combine(root, "worlds", world);
        file = Path.Combine(folder, "world.js");
        Directory.CreateDirectory(folder);
        alone = Arg(args, "people", "1") != "0";
        string script = Arg(args, "script"), settings = Arg(args, "settings");
        IModelProvider model;
        string relay = Environment.GetEnvironmentVariable("CHARWORLD_RELAY") ?? "";
        if (relay.Length > 0)
            model = new RelayModel(relay);
        else if (script.Length > 0)
            model = new ScriptedModelProvider(new ModelScript { Replies = JsonConvert.DeserializeObject<List<ScriptedReply>>(File.ReadAllText(script)) });
        else
        {
            Settings.Configure(Path.GetFullPath(settings), false);
            Settings.Install();
            model = new HttpModelProvider(new ModelConfig
            {
                // The scene agent's own connection (BuildMode/BuildSession.SceneModel); the settings file puts the player's service in its place.
                Name = "scene", Protocol = ModelProtocol.AnthropicMessages, EndpointUrl = "https://api.deepseek.com/anthropic/v1/messages", Model = "deepseek-flash",
                PromptCacheMarkers = PromptCacheMarkers.Anthropic, ReasoningFormat = ReasoningFormat.OutputConfigEffort, OverrideGroup = Settings.AreaGroup(ModelArea.Scene),
                ReasoningEffort = ReasoningEffort.High, TimeoutSeconds = 1200, ContextWindowTokens = 200000, StreamResponse = true,
            });
        }
        string named = relay.Length > 0 ? "relay" : script.Length > 0 ? "scripted" : Settings.GetModel().Trim().Length > 0 ? Settings.GetModel().Trim() : Settings.DefaultModel();
        settingsFile = settings.Length > 0 ? Path.GetFullPath(settings) : "";
        purse = new Purse(model, Purse.Price(root, named), double.Parse(Arg(args, "budget", "0"), System.Globalization.CultureInfo.InvariantCulture) is var most && most > 0 ? most : double.PositiveInfinity);
        var definition = new AgentDefinition
        {
            Name = "Builder", SystemPrompt = File.ReadAllText(Path.Combine(root, "agent", "prompt.md")).Trim() + "\n\n" + File.ReadAllText(Path.Combine(root, "guide", "guide.md")).Trim() + InEnglish(),
            ThinkingArea = Settings.AreaGroup(ModelArea.Scene), MaxOutputTokens = 100000, Tools = new List<string> { "*" }, Context = new ContextPolicy { Compaction = true, ContextTokenLimit = 200000 },
            MaxSubagentDepth = 0, BeforeEndBlockCap = 4, Graph = Templates.ClaudeCodeLoop(),
        };
        foreach (var node in definition.Graph.Nodes.Where(n => n.Kind == "CheckBeforeEnd"))
        {
            node.Config ??= new JObject();
            node.Config["checks"] = new JArray(new JObject { ["kind"] = "Opens" });
        }
        var store = new FileSessionStore(Path.Combine(folder, "talk"));
        var session = AgentSession.Create(definition, new SessionOptions { Model = purse, ToolProviders = new List<IToolProvider> { new ToolProvider(Tools()) }, Store = store, SessionId = "talk", ReasoningEffortFor = _ => Enum.TryParse<ReasoningEffort>(Arg(args, "effort"), true, out var effort) ? effort : (ReasoningEffort?)null, Checks = CheckRegistry.Default.With(new FunctionCheck("Opens", Opens)) });
        var writing = new Dictionary<string, int>();
        var drawn = Stopwatch.StartNew();
        var said = new StringBuilder();
        bool told = false;
        AgentUsage soFar = new AgentUsage();
        session.Event += e =>
        {
            switch (e.Kind)
            {
                case SessionEventKind.AssistantDelta:
                    said.Append(e.Text);
                    break;
                case SessionEventKind.AssistantMessage:
                    if (!told && e.Text.Trim().Length > 0)
                        Tell("words", "t", e.Text.Trim());
                    said.Clear();
                    told = false;
                    break;
                case SessionEventKind.ThinkingDelta:
                    Tell("thinking", "t", e.Text);
                    break;
                case SessionEventKind.ToolInputDelta:
                    if (!told && said.ToString().Trim().Length > 0)
                    {
                        told = true;
                        Tell("words", "t", said.ToString().Trim());
                    }
                    if ((e.ToolName == "write_world" || e.ToolName == "add_world") && drawn.ElapsedMilliseconds > 900 && Written(e.ArgumentsJson) is string soFarWritten)
                    {
                        drawn.Restart();
                        bool more = e.ToolName == "add_world";
                        File.WriteAllText(Path.Combine(folder, "draft.js"), (more && File.Exists(file) ? File.ReadAllText(file).TrimEnd() + "\n\n" : "") + soFarWritten);
                        Tell("draft", "n", soFarWritten.Length, "more", more);
                    }
                    if (e.ArgumentsJson.Length - (writing.TryGetValue(e.ToolCallId, out int was) ? was : -400) >= 400)
                    {
                        writing[e.ToolCallId] = e.ArgumentsJson.Length;
                        Tell("writing", "tool", e.ToolName, "n", e.ArgumentsJson.Length);
                    }
                    break;
                case SessionEventKind.ToolStarted:
                    Tell("tool", "tool", e.ToolName, "places", e.ToolName == "look" ? JObject.Parse(e.ArgumentsJson)["places"] : null);
                    break;
                case SessionEventKind.ToolFinished:
                    Tell("did", "tool", e.ToolName, "ok", e.Success, "t", e.Success ? "" : e.Summary);
                    break;
                case SessionEventKind.Usage:
                    if (e.Usage != null)
                    {
                        purse.Spent += purse.Of(e.Usage);
                        soFar.Add(e.Usage);
                        Tell("spent", "usd", Math.Round(purse.Spent - kept, 4), "input", soFar.Input, "cached", soFar.CachedInput, "output", soFar.Output, "calls", soFar.ModelCalls);
                    }
                    break;
                case SessionEventKind.Compacted:
                    Tell("note", "t", "compacted");
                    break;
            }
        };
        if (File.Exists(store.RecordsPath("talk")))
        {
            string problem = await session.ResumeAsync("talk");
            if (problem != null)
                Tell("note", "t", "the conversation could not be taken up: " + problem);
        }
        Tell("ready", "model", named);
        Task turn = Task.CompletedTask;
        var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        while (await input.ReadLineAsync() is string line)
        {
            JObject o;
            try
            {
                o = JObject.Parse(line);
            }
            catch (JsonException)
            {
                continue;
            }
            if ((bool?)o["stop"] == true)
                session.Interrupt("the player stopped it");
            else if ((string)o["say"] is string say && say.Trim().Length > 0)
            {
                if (!turn.IsCompleted)
                {
                    session.Send(say);
                    continue;
                }
                purse.Refill();
                if ((double?)o["most"] is double share && share > 0)
                    purse.Most = share;
                kept = purse.Spent;
                soFar = new AgentUsage();
                var watch = Stopwatch.StartNew();
                turn = Task.Run(async () =>
                {
                    TurnResult r;
                    try
                    {
                        r = await session.RunAsync(say);
                    }
                    catch (Exception e)
                    {
                        r = new TurnResult { Outcome = TurnOutcome.Failed, Message = e.Message };
                    }
                    Tell("end", "ok", r.Outcome == TurnOutcome.Success, "how", r.Outcome.ToString(), "t", r.Outcome == TurnOutcome.Success ? "" : r.Message, "seconds", Math.Round(watch.Elapsed.TotalSeconds, 1),
                        "usd", Math.Round(purse.Spent - kept, 4), "input", soFar.Input, "cached", soFar.CachedInput, "output", soFar.Output, "calls", soFar.ModelCalls);
                });
            }
        }
        session.Interrupt("closed");
        await Task.WhenAny(turn, Task.Delay(3000));
        return 0;
    }
}
