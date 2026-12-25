using System;
using System.Collections.Generic;
using System.Globalization;
using GenerationGame.Lua;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// How one species makes up its mind, as code (life.species{ decides = [[…]] }; Docs/CreaturesAndVehicles_Plan_20261221.md 5.3): run
    /// for each of that species at each fork, over the list of what the table would have it do. It sees the animal (me), what its eyes, nose
    /// and ears reach (see), and the list (options); it may only add to the list (want), change a score (score) and take off (drop). What
    /// fails or takes too many steps stops this code for the species, and the table alone goes on.
    /// </summary>
    public sealed class LifeDecide : IDisposable
    {
        /// <summary>Lua steps one run may take (counted, not timed: the same on every machine), and how much one run may add.</summary>
        public const int MostSteps = 200000, MostWants = 24;

        /// <summary>What an animal can do: the program's, whoever writes how they are used.</summary>
        public static readonly (string Doing, string About)[] Doings =
        {
            ("go", "to a place or point: to"), ("about", "wander near here or near `to`"), ("follow", "go about with someone or another animal: what"),
            ("flee", "away from someone, an animal, a point: what"), ("eat", "what: grass, a goods of see.goods, an animal or a person already dead under it, trough"),
            ("drink", "at home or at the nearest water"), ("rest", "lie where it is, or at `to`"), ("sleep", "as rest, asleep"), ("call", "call out: heard as far as its species is loud"),
            ("attack", "bite or strike someone or another animal: what"), ("take", "take a small thing in its mouth: what (of see.goods)"),
            ("bring", "put down what it has in its mouth: to (a place, `me.home`, someone)"), ("herd", "drive its kind's flock: what (a herd's id) to (a place)"),
            ("guard", "keep watch over `what` (a place, someone): barks at a stranger, then goes for them"), ("nuzzle", "go up to someone, friendly: what"),
        };

        const string Prelude = @"
local json, ask = __json_of, __see
__see = nil
local known, wants = {}, {}
for _, n in ipairs(__doings) do known[n] = true end
__doings = nil
see = setmetatable({}, { __index = function(_, name)
  return function(o)
    local ok, back = pcall(ask, name, json(o or {}))
    if not ok then error('see.' .. tostring(name) .. ': ' .. tostring(back), 2) end
    return load('return ' .. back)()
  end
end })
local function known_doing(d, what)
  if type(d) ~= 'string' or not known[d] then
    local names = {}
    for k in pairs(known) do names[#names + 1] = k end
    table.sort(names)
    error(what .. ': no such doing ' .. tostring(d) .. '; an animal can ' .. table.concat(names, ', '), 3)
  end
end
function want(o)
  if type(o) ~= 'table' then error('want takes a table: want{ doing = ""go"", to = me.home, score = .8 }', 2) end
  known_doing(o.doing, 'want')
  if #wants < __most then wants[#wants + 1] = { doing = o.doing, what = type(o.what) == 'table' and o.what.id or o.what, to = o.to, score = tonumber(o.score) or .5, minutes = tonumber(o.minutes), run = o.run == true, why = o.why, from = type(o.what) == 'table' and o.what.at_place or nil, whose = type(o.what) == 'table' and o.what.owner or nil } end
end
function score(doing, value, what)
  known_doing(doing, 'score')
  for _, x in ipairs(options) do if x.doing == doing and (what == nil or x.what == what or x.kind == what) then x.score = tonumber(value) or x.score end end
end
function drop(doing, what)
  known_doing(doing, 'drop')
  for i = #options, 1, -1 do local x = options[i] if x.doing == doing and (what == nil or x.what == what or x.kind == what) then table.remove(options, i) end end
end
local draw, floor = __draw, math.floor
__draw = nil
math.randomseed = function() end
math.random = function(a, b)
  local x = draw()
  if a == nil then return x end
  if b == nil then a, b = 1, a end
  return floor(a + x * (b - a + 1))
end
function __run()
  __decide()
  local kept = {}
  for i, x in ipairs(options) do kept[i] = { n = x.n, score = x.score } end
  local back = json{ kept = kept, wants = wants, keep = me.keep or {} }
  wants = {}
  return back
end
";

        readonly LuaSandbox _lua;
        Func<string, JObject, JToken> _see;
        Func<double> _draw;

        public LifeDecide(string code)
        {
            _lua = new LuaSandbox(new LuaLimits { MemoryBytes = 16L * 1024 * 1024, Steps = MostSteps });
            try
            {
                _lua.Register("__see", a =>
                {
                    if (_see == null)
                        throw new LuaSandbox.HostError("there is something to see when it runs, not before");
                    return LifeHands.ToLua(_see(a.Length > 0 ? a[0] as string ?? "" : "", JToken.Parse(a.Length > 1 ? a[1] as string ?? "{}" : "{}") as JObject ?? new JObject()));
                });
                _lua.Register("__draw", _ => _draw?.Invoke() ?? .5);
                Check(_lua.Run(LifeHands.JsonOf + "\n__json_of = __to_json\n__to_json = nil", "decides", 0));
                var names = new List<string>();
                foreach (var d in Doings)
                    names.Add("'" + d.Doing + "'");
                Check(_lua.Run("__most = " + MostWants + "\n__doings = {" + string.Join(",", names) + "}\nme, options = { keep = {} }, {}\n" + Prelude, "decides", 0));
                Check(_lua.Run("function __decide() " + code + "\nend", "decides", 0));
            }
            catch (Exception)
            {
                _lua.Dispose();
                throw;
            }
        }

        static LuaResult Check(LuaResult ran) => ran.Ok ? ran : throw new FormatException(ran.Error.Split('\n')[0]);

        /// <summary>Runs it once: what it kept, added and remembers; or why it failed.</summary>
        public (JObject Back, string Error) Run(JObject me, JArray options, Func<string, JObject, JToken> see, Func<double> draw)
        {
            _see = see;
            _draw = draw;
            try
            {
                var ran = _lua.Run("me = " + LifeHands.ToLua(me) + "\nme.keep = me.keep or {}\noptions = " + LifeHands.ToLua(options) + "\nreturn __run()", "decides", 0);
                return ran.Ok ? (JObject.Parse(ran.Value), null) : (null, ran.Error.Split('\n')[0]);
            }
            finally
            {
                _see = null;
                _draw = null;
            }
        }

        public void Dispose() => _lua.Dispose();

        /// <summary>Why it does not read; "" when it does. (What it does with what it sees shows only when it runs.)</summary>
        public static string Problem(string code)
        {
            try
            {
                using (new LifeDecide(code))
                    return "";
            }
            catch (FormatException e)
            {
                return e.Message;
            }
        }
    }
}
