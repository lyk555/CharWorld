using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgentFramework.Core;
using AgentFramework.Model;
using GenerationGame.ModelSettings;
using GenerationGame.Text;
using GenerationGame.WorldLife;
using GenerationGame.WorldMind;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CharWorld.Life
{
    /// <summary>
    /// What the player can do where they are. The picture says what is within their reach (touch: engine/play.mjs), here it is said what may
    /// be done with it and what else can be done here and now (near), and what they did is given to the world (do).
    /// </summary>
    sealed partial class Session
    {
        JObject _touch = new JObject();
        // Where what they ride is, which way it is turned, how far they have ridden it; on the water.
        double[] _riding;
        string _nearSaid = "";
        readonly Stopwatch _nearAt = Stopwatch.StartNew();
        bool _nearNew = true;
        // What they think of is being thought over.
        bool _thinking;
        readonly Wild _wild = new Wild();

        // What only shows among more there is to do (in hand, as it stands): LifeHandleKind's uses the menu has its own words for.
        static readonly string[] Carrying = { "take", "put", "give", "throw", "keep", "fill", "douse", "stand", "sit", "firewood" }, Standing = { "take", "put", "give", "throw", "keep", "fill", "douse", "stand", "sit", "drink", "eat" };
        static string UseWords(string use, string name) => use switch { "drink" => Tongue.F($"拿{name}喝一口"), "eat" => Tongue.F($"拿{name}吃一口"), "smash" => Tongue.F($"砸碎{name}"), "firewood" => Tongue.F($"把{name}劈成柴"), _ => Tongue.F($"拿{name}{use}", "menu") };
        static string Num(double v) => Math.Round(v, 2).ToString(CultureInfo.InvariantCulture);

        void Touch(JToken said)
        {
            _touch = said as JObject ?? new JObject();
            _nearNew = true;
        }

        void Did(JToken said)
        {
            string kind = (string)said["kind"] ?? "", who = (string)said["who"] ?? "", detail = (string)said["detail"] ?? "";
            // (The picture knows where a thing came down, not whose place that is.)
            if ((kind == LifeWorld.PutThingDeed || kind == LifeWorld.BreakThingDeed) && detail.EndsWith(",", StringComparison.Ordinal))
                detail += _me != null ? PlaceAt(_me) : _place;
            World.PlayerDo(kind, who, detail);
            _nearNew = true;
        }

        /// <summary>Off what they ride where it is now (a boat goes back to where it was taken): the picture that had them on it is gone.</summary>
        void GetDown()
        {
            if (World == null || World.PlayerRide.Length == 0)
                return;
            string at = _riding != null && _riding[5] == 0 ? string.Join(",", new[] { _riding[0], _riding[1], _riding[2], _riding[3], _riding[4] }.Select(Num)) : "";
            World.PlayerDo(LifeWorld.GetDownDeed, "", at);
            _riding = null;
        }

        /// <summary>The small things of the built world, as the town may handle them; what was moved and is built no more is gone.</summary>
        void SceneThings()
        {
            string In(int hall) => hall >= 1 && hall <= Built.Halls.Count && Built.Halls[hall - 1].Said ? Built.Halls[hall - 1].Name : "";
            var things = (Built.Ground.About["goods"] ?? new JArray()).Select(g =>
            {
                var at = Frame.ToLife(g["p"]);
                return new LifeSceneThing { Id = (string)g["id"], Kind = (string)g["kind"], Object = In((int)g["g"]), X = at[0], Y = at[1], Z = at[2] };
            }).ToList();
            var ids = new HashSet<string>(things.Select(t => t.Id), StringComparer.Ordinal);
            World.TakeSceneThings(things);
            World.ThingsGone(World.Moved.Keys.Where(id => !ids.Contains(id)).ToList());
        }

        string RideWord(string id)
        {
            string name = World.RideName(id);
            if (World.Vehicle(id) is LifeVehicle v && World.VehicleKind(v.Thing.Kind) is LifeVehicleKind k)
                return Tongue.F($"{(k.Goes == "air" ? k.Speed <= 4 ? Tongue.S("乘", "ride") : Tongue.S("开", "fly") : k.Goes == "water" ? k.By == "rider" ? Tongue.S("划", "ride") : Tongue.S("开", "sail") : k.By == "draught" ? Tongue.S("赶", "ride") : k.By == "engine" ? Tongue.S("开", "ride") : k.Leans || k.Seats > 0 && k.Holds < 2 ? Tongue.S("骑", "ride") : Tongue.S("推", "ride"))}{name}", "ride");
            return Tongue.F($"骑{name}");
        }

        void Near(bool all)
        {
            if (!all && !_nearNew && _nearAt.Elapsed.TotalSeconds < .5)
                return;
            _nearAt.Restart();
            _nearNew = false;
            var now = new JArray();
            var more = new JArray();
            static JObject Do(string label, string kind, string who = "", string detail = "") => new JObject { ["label"] = label, ["do"] = new JObject { ["kind"] = kind, ["who"] = who, ["detail"] = detail } };
            static JObject Stage(string label, string what) => new JObject { ["label"] = label, ["stage"] = what };
            static JObject No(string label) => new JObject { ["label"] = label, ["no"] = 1 };
            using var shown = Tongue.Shown();
            var world = World;
            var said = new JObject { ["now"] = now, ["more"] = more };
            if (world.PlayerResting)
            {
                said["at"] = world.RestWords;
                if (!world.PlayerAway)
                    now.Add(Do(world.Player.Doing == "sleep" ? Tongue.S("起来") : world.Player.Doing == "wait" ? Tongue.S("不等了", "do") : Tongue.S("放下手里的活", "do"), LifeWorld.WakeDeed));
            }
            else if (_touch["riding"] != null && world.PlayerRide.Length > 0)
            {
                if (_riding == null || _riding[5] != 2)
                    now.Add(Stage(world.Creature(world.PlayerRide) != null ? Tongue.F($"从{world.RideName(world.PlayerRide)}上下来") : _riding != null && _riding[5] != 0 ? Tongue.S("上岸") : Tongue.S("下来"), "down"));
            }
            else if (world.PlayerLine.Length > 0)
                Passenger(said, now, Do, Stage);
            else if (_me != null)
            {
                if ((bool?)_touch["sitting"] == true)
                    now.Add(Stage(Tongue.S("站起来"), "up"));
                Reach(now, more, Do, Stage, No);
                if (Built.RoomAt(_me) == null)
                    foreach (var (building, ways) in Built.WaysIn)
                        if (ways.Any(w => Math.Abs(w.Outside[0] - _me[0]) + Math.Abs(w.Outside[1] - _me[1]) < 1.8 && Math.Abs(w.Outside[2] - _me[2]) < 1.2) && !world.PlayerMayPass(building) && world.Town.Places.FirstOrDefault(p => !p.Gone && p.Building == building) is LifePlace of)
                            now.Add(Do(Tongue.F($"敲{of.Name}的门"), LifeWorld.KnockDeed, "", building));
                if ((bool?)_touch["seat"] == true)
                    now.Add(Stage(Tongue.S("坐下"), "sit"));
                Here(more, Do, No);
            }
            string text = said.ToString(Formatting.None);
            if (!all && text == _nearSaid)
                return;
            _nearSaid = text;
            Tell("near", said);
        }

        string _aboardSaid = "";

        /// <summary>
        /// The player as a passenger: carried off when it leaves the town with them, put off at the end of its way; the picture is told what
        /// they are on. In what goes on in the next land it is told which that is (next), so that somebody is there in time, and when they
        /// are at the border (over): whoever knows of all the towns hands them over then, or says that it cannot be (off).
        /// </summary>
        void Aboard(LifeWorld world, bool all)
        {
            // (Handed over: the next town says what they sit in.)
            if (world.PlayerNowhere)
                return;
            if (!_quiet && world.PlayerCarried() is string deed && deed.Length > 0)
                world.PlayerDo(deed, "", "");
            var on = world.PlayerLine.Length == 0 ? null : new JObject { ["id"] = world.PlayerLine, ["away"] = world.PlayerAway };
            if (on != null && world.PlayerNext is LifeLineOn next)
            {
                on["next"] = next.Land;
                if (world.PlayerAtBorder)
                    on["over"] = true;
            }
            // (What it stops by: they get off on that side of it.)
            if (on != null && world.Town.Lines.FirstOrDefault(l => "line:" + l.Id == world.PlayerLine) is LifeRunLine line && line.Railed && world.Town.Place(line.Stops[0]) is LifePlace by)
                on["by"] = new JArray(Math.Round(by.At[0], 2), Math.Round(by.At[2], 2), Math.Round(-by.At[1], 2));
            // (The hour it is there, once it has come: hurrying, the others are not to go past it.)
            double till = world.PlayerOver;
            string said = (on?.ToString(Formatting.None) ?? "") + (double.IsInfinity(till) ? "" : "|");
            if (!all && said == _aboardSaid)
                return;
            _aboardSaid = said;
            if (!double.IsInfinity(till))
                on["till"] = Math.Round(till, 2);
            Tell("aboard", on);
            _nearNew = true;
        }

        // When they were last seen on their way there still.
        double _borderAt;

        void Passenger(JObject said, JArray now, Func<string, string, string, string, JObject> doing, Func<string, string, JObject> stage)
        {
            var world = World;
            string id = world.PlayerLine;
            said["at"] = Tongue.F($"坐在{world.LineName(id)}上");
            if (!(world.LineIs(id, world.Now) is (int stop, double toward, double _)))
                return;
            bool waits = toward <= 0 && stop >= 0 && stop < world.LineStops(id);
            if (waits)
                now.Add(stage(Tongue.S("下来"), "down"));
            else if (world.PlayerNext is LifeLineOn next && stop > 0)
            {
                // (Nobody is up there yet: it stands at the border till somebody is.)
                if (!world.PlayerAtBorder)
                {
                    _borderAt = _clock.Elapsed.TotalSeconds;
                    now.Add(doing(Tongue.S("打个盹，到站叫醒你"), LifeWorld.WaitDeed, "", LifeWorld.LineWaits));
                }
                else if (_clock.Elapsed.TotalSeconds - _borderAt > 1)
                {
                    said["at"] = Tongue.F($"{world.LineName(id)}停在界上，等{next.Name}那边");
                    now.Add(stage(Tongue.S("下来"), "down"));
                }
                return;
            }
            if (stop < world.LineStops(id))
                now.Add(doing(waits ? Tongue.S("等它开") : Tongue.S("打个盹，到站叫醒你"), LifeWorld.WaitDeed, "", "until:" + (Math.Ceiling(world.LineTill(id, world.Now) / 10 + .2) * 10).ToString("0", CultureInfo.InvariantCulture)));
        }

        // With what is in hand, or within reach.
        void Reach(JArray now, JArray more, Func<string, string, string, string, JObject> doing, Func<string, string, JObject> stage, Func<string, JObject> no)
        {
            var world = World;
            string by = (string)_touch["by"] ?? "";
            var held = world.HeldBy(LifeWorld.PlayerId);
            string Uses(string use, string kind, double x, double y, double z) => $"{use},{kind},{Num(x)},{Num(y)},{Num(z)},{PlaceAt(_me)}";
            if (held != null)
            {
                var kind = world.Town.HandleAs(held.Kind);
                now.Add(new JObject(stage(Tongue.F($"放下{kind.Name}"), "put")) { ["name"] = Tongue.Own(kind.Name) });
                if (by.Length > 0 && world.HeldBy(by) == null && world.StateOf(by) is LifeState them && them.Doing != "sleep")
                    now.Add(doing(Tongue.F($"把{kind.Name}递给{world.Called(by)}"), LifeWorld.GiveThingDeed, by, held.Id));
                if (kind.Uses.Contains("throw"))
                    more.Add(stage(Tongue.F($"把{kind.Name}扔出去"), "throw"));
                foreach (string use in kind.Uses.Where(u => !Carrying.Contains(u) && (u != "drink" && u != "eat" || world.PlayerFood != null)))
                    more.Add(doing(UseWords(use, kind.Name), LifeWorld.UseThingDeed, held.Id, Uses(use, held.Kind, _me[0], _me[1], _me[2])));
            }
            if ((string)_touch["ride"] is string ride && held == null)
            {
                string why = world.PlayerMayRide(ride), name = world.RideName(ride);
                double price = why.Length > 0 ? world.HirePrice(ride) : double.NaN;
                if (why.Length == 0)
                    now.Add(doing(RideWord(ride), LifeWorld.MountDeed, ride, ""));
                else if (double.IsNaN(price))
                    now.Add(no(Tongue.F($"{name}：{why}")));
                else if (world.Player.Money >= price)
                    now.Add(doing(Tongue.F($"租{name}一天（{price:0} 文）"), LifeWorld.HireDeed, ride, ""));
                else
                    now.Add(no(Tongue.F($"租{name}一天要 {price:0} 文，你的钱不够")));
            }
            if ((string)_touch["line"] is string line && world.Ticket(line) is (bool outward, string to, double fare))
            {
                string name = world.LineName(line), ask = outward ? Tongue.F($"买来回票，坐{name}出趟门（{fare:0.##} 文）") : Tongue.F($"坐{name}往{to}去（{fare:0.##} 文）");
                now.Add(world.Player.Money >= fare ? doing(ask, LifeWorld.BoardDeed, line, "") : no(Tongue.F($"{ask}，你的钱不够")));
            }
            if (held == null && _touch["good"] is JObject good)
            {
                string id = (string)good["id"], word = (string)good["kind"];
                var kind = world.Town.HandleAs(word);
                if (world.MayTake(LifeWorld.PlayerId, id, word, out string why))
                {
                    now.Add(doing(Tongue.F($"拿起{kind.Name}"), LifeWorld.TakeThingDeed, id, word));
                    var at = world.Moved.TryGetValue(id, out var moved) ? new[] { moved.X, moved.Y, moved.Z } : world.SceneThings.Where(t => t.Id == id).Select(t => new[] { t.X, t.Y, t.Z }).FirstOrDefault() ?? _me;
                    foreach (string use in kind.Uses.Where(u => !Standing.Contains(u)))
                        more.Add(doing(UseWords(use, kind.Name), LifeWorld.UseThingDeed, id, Uses(use, word, at[0], at[1], at[2])));
                }
                else if (why == "too heavy")
                    now.Add(no(Tongue.F($"{kind.Name}太重了，拿不动")));
            }
            if ((string)_touch["beast"] is string beast && world.Creature(beast) is LifeCreature c)
                now.Add(doing(Tongue.F($"摸摸{world.CreatureName(c)}"), LifeWorld.PatDeed, beast, ""));
            if ((string)_touch["game"] is string game && world.Creature(game) is LifeCreature w && w.Animal.Owner.Length == 0)
                now.Add(doing(Tongue.F($"打{(Tongue.English ? System.Text.RegularExpressions.Regex.Replace(world.CreatureName(w), "^an? ", "the ") : world.CreatureName(w).Replace("一只", "那只"))}"), LifeWorld.StrikeDeed, game, ""));
        }

        // What else can be done where they are: their crafts, work, a bite, waiting, sleeping.
        void Here(JArray more, Func<string, string, string, string, JObject> doing, Func<string, JObject> no)
        {
            var world = World;
            double now = world.Now;
            if (world.PlayerFood is string food)
                more.Add(doing(Tongue.F($"吃带着的{(world.Goods(food)?.Name ?? food)}"), LifeWorld.EatDeed, "", ""));
            if (world.Trading)
            {
                foreach (var (craft, name, lacks) in world.PlayerCrafts().Take(4))
                    if (lacks.Length == 0)
                        more.Add(doing(craft.Length == 0 ? Tongue.F($"接着琢磨{name}") : Tongue.F($"动手：{name}"), LifeWorld.TinkerDeed, "", craft));
                    else
                        more.Add(no(craft.Length == 0 ? Tongue.F($"接着琢磨{name}（{lacks}）") : Tongue.F($"做{name}（{lacks}）")));
                if (_thinking)
                    more.Add(no(Tongue.S("正在想……")));
                else if (world.Player.Try != null)
                    more.Add(doing(Tongue.F($"不琢磨{world.Player.Try.What}了"), LifeWorld.LetGoDeed, "", ""));
                else if (world.PlayerSkills().Count > 0)
                    more.Add(new JObject { ["label"] = Tongue.S("琢磨点新东西……"), ["ask"] = "idea" });
            }
            if (world.PlayerCanWork)
                more.Add(doing(world.Player.Employer.Length > 0 ? Tongue.F($"在这儿干活（{world.Called(world.Player.Employer)}雇的）") : Tongue.F($"跟着{world.Called(world.PlayerBoss)}学手艺"), LifeWorld.WorkDeed, "", "job"));
            if (world.PlayerCanCarry)
                more.Add(doing(Tongue.S("在这儿扛货"), LifeWorld.WorkDeed, "", "carry"));
            string Until(double hours) => "until:" + (now + hours * LifeWorld.Hour).ToString("0", CultureInfo.InvariantCulture);
            // (The hour to wait till is the hour of asking: worked out again only now and then, or the list would change with every look.)
            now = Math.Ceiling(now / 600) * 600;
            more.Add(doing(Tongue.S("睡到天亮"), LifeWorld.SleepDeed, "", ""));
            more.Add(doing(Tongue.S("等一个钟头"), LifeWorld.WaitDeed, "", Until(1)));
            more.Add(doing(Tongue.S("等三个钟头"), LifeWorld.WaitDeed, "", Until(3)));
            if (world.Town.Place(world.PlayerPlace) is LifePlace place && place.Open != null && !place.OpenAt(LifeWorld.HourOf(world.Now)))
                more.Add(doing(Tongue.F($"等{world.PlaceName(place.Id)}开门"), LifeWorld.WaitDeed, "", "open:" + place.Id));
            if (world.Town.Ship != null && !world.ShipIn(world.Now))
                more.Add(doing(Tongue.F($"等{world.ShipWord}来"), LifeWorld.WaitDeed, "", "ship"));
            foreach (var k in world.Known.Where(k => k.Value.Named && k.Value.Dealt > 0 && world.StateOf(k.Key) is LifeState s && (s.Place != world.PlayerPlace || s.Walking)).OrderByDescending(k => k.Value.Last).Take(3))
                more.Add(doing(Tongue.F($"等{world.Called(k.Key)}来"), LifeWorld.WaitDeed, "", "who:" + k.Key));
        }

        /// <summary>Something new the player wants to work out, in their words: the referee says whether it can be made here and what it is; then it is begun, or not.</summary>
        void Idea(string words)
        {
            // (How it is put to the player is the interface's; what the idea itself is called is the world's.)
            void Answer(bool ok, Func<string> text)
            {
                using (Tongue.Shown())
                    Tell("idea", new JObject { ["ok"] = ok, ["t"] = Tongue.Line(text()) });
            }
            words = (words ?? "").Trim();
            if (words.Length == 0 || _thinking)
                return;
            var idea = World.PlayerIdea(words, out string problem);
            if (idea == null)
            {
                Answer(false, () => World.PlayerIdea(words, out string why) == null ? why : problem);
                return;
            }
            var model = Models.For(ModelArea.People, "people.talk", 120, ReasoningEffort.Low);
            if (model == null)
            {
                Answer(false, () => Tongue.S("还没有能用的模型，没有人能判它成不成：双击 key.cmd"));
                return;
            }
            var ask = MindAsks.Invent(World, idea, new MindFacts { Id = LifeWorld.PlayerId, Name = LifeWorld.PlayerName, Money = World.Player.Money });
            var messages = new List<AgentMessage> { AgentMessage.System(ask.System), AgentMessage.User(ask.User) };
            _thinking = _nearNew = true;
            int here = _crossings;
            Task.Run(async () =>
            {
                string text = "", error = "";
                using var late = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                if (Models.Relay.Length == 0)
                    late.CancelAfter(TimeSpan.FromSeconds(120));
                try
                {
                    var r = await model.Start(messages, Array.Empty<ModelTool>(), new ModelRequestOptions { CancellationToken = late.Token, AgentName = "people.idea", MaxOutputTokens = ask.MaxTokens }).Completion;
                    text = r.Succeeded ? r.AssistantMessage : "";
                    error = r.Succeeded ? "" : r.ErrorMessage;
                }
                catch (Exception e)
                {
                    error = e.Message;
                }
                _done.Enqueue(() =>
                {
                    if (here != _crossings)
                        return;
                    _thinking = false;
                    _nearNew = true;
                    var said = MindAnswers.Object(text);
                    if (said == null)
                    {
                        Log("the idea was not judged: " + (error.Length > 0 ? error : text));
                        Answer(false, () => Tongue.S("没有想出个结果来"));
                        return;
                    }
                    var trying = World.PlayerTries(words, said);
                    if (trying != null)
                        Answer(true, () => Tongue.F($"想好了：{trying.What}。备齐了料，在做得了它的地方按 G 接着琢磨"));
                    else
                        Answer(false, () => Tongue.F($"做不成：{World.LastIdea.Why}"));
                });
            });
        }
    }
}
