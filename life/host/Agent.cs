using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgentFramework.Core;
using AgentFramework.Model;
using GenerationGame.LifeAgent;
using GenerationGame.ModelSettings;
using GenerationGame.Text;
using GenerationGame.WorldLife;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Settings = GenerationGame.ModelSettings.ModelSettings;

namespace CharWorld.Life
{
    /// <summary>The built world as the residents' agent asks about it, in the numbers world.js is written in.</summary>
    sealed class Scene : ILifeScene, ILifeFrame
    {
        readonly string _root, _folder;
        readonly BuiltWorld _built;

        public Scene(string root, string folder, BuiltWorld built) => (_root, _folder, _built) = (root, folder, built);

        public double[] Tell(double[] at) => new[] { at[0], -at[1], at[2] };
        public double[] Hear(double x, double z, double y) => Frame.ToLife(x, y, z);
        public double TellFace(double face) => Math.Round(Frame.Turn(face));
        public string Axes => "the numbers world.js uses: x, z, and the height y last; the picture looks from +x +z: +x goes to the lower right, +z to the lower left";

        // (Its buildings and what stands in them are asked in Lua: built, thing.)
        public IReadOnlyList<LifeThing> Things() => Array.Empty<LifeThing>();
        public IReadOnlyList<string> CodeFiles() => new[] { "world.js" };
        public string ReadCode(string path) => path == "world.js" && File.Exists(Path.Combine(_folder, path)) ? File.ReadAllText(Path.Combine(_folder, path), Encoding.UTF8) : null;
        public ILifeRoutes Routes => _built.Ways;

        public Task<LifeGround> GroundAsync(double x, double y, double z, CancellationToken cancellation)
        {
            var on = _built.Ways.OnFloor(new[] { x, y, z > 900 ? 0 : z }, z > 900 ? 60 : 3);
            if (on == null || Math.Abs(on[0] - x) + Math.Abs(on[1] - y) > 1.5)
                return Task.FromResult<LifeGround>(null);
            var room = _built.RoomAt(on);
            return Task.FromResult(new LifeGround { Height = on[2], Thing = room == null ? "" : room.Building + (room.Name.Length > 0 ? " · " + room.Name : "") });
        }

        public async Task<LifeImage> MapAsync(LifeMapRequest request, CancellationToken cancellation)
        {
            string file = Path.Combine(Path.GetTempPath(), $"charworld-map-{Environment.ProcessId}-{Guid.NewGuid():N}");
            // (A world beside another is named by its way from where the worlds are.)
            string worlds = Path.Combine(_root, "worlds"), name = Path.GetRelativePath(worlds, _folder).Replace('\\', '/').TrimEnd('/');
            if (name.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(name))
                name = Path.GetFileName(_folder.TrimEnd('/', '\\'));
            var ask = new JObject
            {
                ["centre"] = new JArray(request.Centre[0], -request.Centre[1]), ["size"] = request.Size,
                ["marks"] = new JArray(request.Marks.Select(m => new JObject { ["kind"] = m.Kind.ToString().ToLowerInvariant(), ["x"] = m.At[0], ["y"] = m.At[2], ["z"] = -m.At[1], ["n"] = m.Number })),
            };
            File.WriteAllText(file + ".json", ask.ToString(Formatting.None));
            try
            {
                var start = new ProcessStartInfo("node") { WorkingDirectory = _root, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
                foreach (string a in new[] { Path.Combine(_root, "see.mjs"), name, "map", file + ".json", file + ".png" })
                    start.ArgumentList.Add(a);
                using var p = Process.Start(start);
                var said = p.StandardOutput.ReadToEndAsync();
                var errors = p.StandardError.ReadToEndAsync();
                try
                {
                    await p.WaitForExitAsync(cancellation).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    p.Kill(true);
                    throw;
                }
                string text = (await said.ConfigureAwait(false) + await errors.ConfigureAwait(false)).Trim();
                if (!File.Exists(file + ".png"))
                    throw new InvalidOperationException("the map could not be drawn: " + text);
                return new LifeImage { Bytes = File.ReadAllBytes(file + ".png"), MediaType = "image/png", Width = 1600, Height = 1000, Note = text.Length > 0 ? text : null };
            }
            finally
            {
                foreach (string end in new[] { ".json", ".png" })
                    File.Delete(file + end);
            }
        }
    }

    /// <summary>
    /// The residents' agent as a process: life.exe &lt;folder&gt; --agent [--budget USD]. Told {"say": words} and {"stop": true}, it tells what it does
    /// in the builder's lines (words, tool, spent, end). Its own files are in &lt;world&gt;/life/agent, its conversation in &lt;world&gt;/life/talk.
    /// </summary>
    static class Residents
    {
        static readonly object Out = new object();

        static void Tell(string kind, params object[] rest)
        {
            var o = new JObject { ["k"] = kind };
            for (int i = 0; i + 1 < rest.Length; i += 2)
                o[(string)rest[i]] = rest[i + 1] == null ? null : JToken.FromObject(rest[i + 1]);
            lock (Out)
                Console.Out.WriteLine(o.ToString(Formatting.None));
        }

        /// <summary>The agent on a world as it is built now, its conversation taken up where it was.</summary>
        public static LifeAgentService Open(string root, string folder, BuiltWorld built, IModelProvider model)
        {
            string life = Path.Combine(folder, "life"), project = Path.Combine(life, "agent"), code = Path.Combine(life, LiveLife.CodeFile), mine = Path.Combine(project, LiveLife.CodeFile);
            Directory.CreateDirectory(project);
            // The town as the game has it is where the work goes on from (changed by hand since, or by an older copy put back; or the agent's own is nothing but zeros,
            // as a computer that failed leaves it: it would write a new town in the place of the one there is).
            if (File.Exists(code) && (!File.Exists(mine) || File.GetLastWriteTimeUtc(code) > File.GetLastWriteTimeUtc(mine) || File.ReadAllText(mine, Encoding.UTF8).Contains('\0')))
                File.Copy(code, mine, true);
            string content = Path.Combine(root, "life", "content", "LifeAgent"), tools = Path.Combine(content, "tools.json");
            foreach (var p in JObject.Parse(File.ReadAllText(tools, Encoding.UTF8)).Properties())
                LifeTools.Told[p.Name] = (string)p.Value;
            return new LifeAgentService(new LifeAgentOptions
            {
                Model = () => model, ContentRoot = content, ProjectFolder = project, LifeFolder = life, SessionsFolder = Path.Combine(life, "talk"), SessionId = "residents",
                Scene = new Scene(root, folder, built), Language = Tongue.English ? "en" : "zh", ModelInputLimit = 200000,
                Also = Session.HomeOf(folder) == null ? "" : "This town lies beside another one in the same land. Its weather, its calendar and its seasons are the first town's: life.weather and life.calendar written here do nothing, leave them out.",
            });
        }

        public static int Run(string root, string folder, BuiltWorld built, double budget)
        {
            var model = Models.For(ModelArea.Making, "residents", 1200, ReasoningEffort.High, true);
            if (model == null)
            {
                Tell("end", "ok", false, "how", "Failed", "t", "no model", "seconds", 0, "usd", 0);
                return 1;
            }
            string named = Models.Relay.Length > 0 ? "relay" : Settings.GetModel().Trim().Length > 0 ? Settings.GetModel().Trim() : Settings.DefaultModel();
            var purse = new Purse(model, Purse.Price(root, named), budget > 0 ? budget : double.PositiveInfinity);
            using var agent = Open(root, folder, built, purse);
            var soFar = new AgentUsage();
            string last = "";
            agent.Event += e =>
            {
                switch (e.Kind)
                {
                    case SessionEventKind.AssistantMessage:
                        if (e.Text.Trim().Length > 0)
                            Tell("words", "t", last = e.Text.Trim());
                        break;
                    case SessionEventKind.ToolStarted:
                        Tell("tool", "tool", e.ToolName);
                        break;
                    case SessionEventKind.ToolFinished:
                        Tell("did", "tool", e.ToolName, "ok", e.Success, "t", e.Success ? "" : e.Summary);
                        break;
                    case SessionEventKind.Usage:
                        if (e.Usage != null)
                        {
                            purse.Spent += purse.Of(e.Usage);
                            soFar.Add(e.Usage);
                            Tell("spent", "usd", Math.Round(purse.Spent, 4), "input", soFar.Input, "cached", soFar.CachedInput, "output", soFar.Output, "calls", soFar.ModelCalls);
                        }
                        break;
                }
            };
            Task turn = Task.CompletedTask;
            for (string line; (line = Console.In.ReadLine()) != null;)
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
                    agent.Interrupt("the player stopped it");
                else if ((string)o["say"] is string say && say.Trim().Length > 0 && turn.IsCompleted)
                    turn = Task.Run(async () =>
                    {
                        var watch = Stopwatch.StartNew();
                        TurnResult r;
                        try
                        {
                            r = await agent.SubmitAsync(say).ConfigureAwait(false);
                        }
                        catch (Exception e)
                        {
                            r = new TurnResult { Outcome = TurnOutcome.Failed, Message = e.Message };
                        }
                        Tell("end", "ok", r.Outcome == TurnOutcome.Success, "how", r.Outcome.ToString(), "t", r.Outcome == TurnOutcome.Success ? last : r.Message, "saves", agent.Life.Saves, "seconds", Math.Round(watch.Elapsed.TotalSeconds, 1), "usd", Math.Round(purse.Spent, 4));
                    });
            }
            agent.Interrupt("closed");
            turn.Wait(3000);
            return 0;
        }
    }
}
