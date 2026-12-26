using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// The sky over a land of several towns, which is one: what the first town's weather, seasons and light hang on, written down by it
    /// (life/sky.json) and taken by the others in place of their own. With it the weather is a function of the clock alone, so they need
    /// not be told more: the climate and the calendar, what the god has said of the light, the season and the warmth, the skies the god
    /// sent, and the chain of skies as far as it was drawn (what was drawn before a climate changed stays drawn).
    /// </summary>
    public sealed class LifeSkyOver
    {
        public const string FileName = "sky.json";

        public LifeClimate Climate;
        public LifeCalendar Calendar;
        public LifeTimeSaid Time = new LifeTimeSaid();
        public double Warmer;
        public List<LifeSpell> Sent = new List<LifeSpell>();
        public List<LifeSky> Skies = new List<LifeSky>();

        // (Field by field: the seasons' and the warmth's arrays are filled in, not replaced, and nothing said is null, not a number.)
        static JToken Said(double v) => double.IsNaN(v) ? JValue.CreateNull() : (JToken)v;
        static double Heard(JToken v) => v == null || v.Type == JTokenType.Null ? double.NaN : (double)v;
        static JObject Shares(double clear, double cloudy, double rain, double storm) => new JObject { ["clear"] = clear, ["cloudy"] = cloudy, ["rain"] = rain, ["storm"] = storm };
        static JArray Spells(IEnumerable<LifeSpell> some) => new JArray(some.Select(s => new JObject { ["day"] = s.Day, ["from"] = s.From, ["to"] = s.To, ["sky"] = s.Sky.ToString().ToLowerInvariant(), ["snow"] = s.Snow }));
        static IEnumerable<LifeSpell> SpellsOf(JToken some) => (some as JArray ?? new JArray()).Select(s => new LifeSpell { Day = (int)s["day"], From = (double)s["from"], To = (double)s["to"], Sky = LifeWorld.SkyNamed((string)s["sky"]) ?? LifeSky.Clear, Snow = (bool)s["snow"] });

        /// <summary>Written down; the chain of skies only when asked for (it grows by itself: longer is not another sky).</summary>
        public string Text(bool chain)
        {
            var o = new JObject { ["climate"] = null, ["calendar"] = null };
            if (Climate is LifeClimate c)
            {
                var said = Shares(c.Clear, c.Cloudy, c.Rain, c.Storm);
                (said["lasts"], said["swing"], said["windFrom"]) = (c.Lasts, c.Swing, Said(c.WindFrom));
                said["warmth"] = new JArray(c.Warmth.Select(Said));
                said["seasons"] = new JArray(c.BySeason.Select(s => s == null ? JValue.CreateNull() : (JToken)Shares(s.Clear, s.Cloudy, s.Rain, s.Storm)));
                said["spells"] = Spells(c.Spells);
                o["climate"] = said;
            }
            if (Calendar is LifeCalendar k)
                o["calendar"] = new JObject { ["week"] = k.Week, ["rest"] = k.Rest, ["season"] = k.Season, ["days"] = k.Days == null ? null : new JArray(k.Days), ["starts"] = k.Starts };
            (o["time"], o["warmer"], o["sent"]) = (Time.Json(), Warmer, Spells(Sent));
            if (chain)
                o["skies"] = string.Concat(Skies.Select(s => (int)s));
            return o.ToString(Formatting.None);
        }

        public static LifeSkyOver Read(string text)
        {
            var o = JObject.Parse(text);
            var sky = new LifeSkyOver { Warmer = (double?)o["warmer"] ?? 0, Time = LifeTimeSaid.Of(o["time"] as JObject ?? new JObject()), Sent = SpellsOf(o["sent"]).ToList(), Skies = ((string)o["skies"] ?? "").Select(d => (LifeSky)(d - '0')).ToList() };
            if (o["climate"] is JObject c)
            {
                double Of(JToken from, string key) => (double)from[key];
                var climate = sky.Climate = new LifeClimate { Clear = Of(c, "clear"), Cloudy = Of(c, "cloudy"), Rain = Of(c, "rain"), Storm = Of(c, "storm"), Lasts = Of(c, "lasts"), Swing = Of(c, "swing"), WindFrom = Heard(c["windFrom"]) };
                for (int i = 0; i < 4; ++i)
                {
                    climate.Warmth[i] = Heard(c["warmth"][i]);
                    if (c["seasons"][i] is JObject s)
                        climate.BySeason[i] = new LifeShares { Clear = Of(s, "clear"), Cloudy = Of(s, "cloudy"), Rain = Of(s, "rain"), Storm = Of(s, "storm") };
                }
                climate.Spells.AddRange(SpellsOf(c["spells"]));
            }
            if (o["calendar"] is JObject k)
                sky.Calendar = new LifeCalendar { Week = (int)k["week"], Rest = (int)k["rest"], Season = (int)k["season"], Days = (k["days"] as JArray)?.Select(d => (int)d).ToArray(), Starts = (int)k["starts"] };
            return sky;
        }

        /// <summary>A town's code with this sky over it in place of its own: before a world is made of it, or takes it.</summary>
        public void Into(LifeTown town)
        {
            (town.Climate, town.Calendar) = (Climate, Calendar);
            town.Rules = town.Rules.Copy();
            town.Rules.Time = Time;
            town.Rules.Set(LifeRules.Warmer, Warmer);
        }
    }

    public sealed partial class LifeWorld
    {
        // The sky is another town's: none is sent from here.
        [LifeNotSaved] bool _skyGiven;

        /// <summary>What this town's sky hangs on.</summary>
        public LifeSkyOver SkyOver() => new LifeSkyOver { Climate = _town.Climate, Calendar = _town.Calendar, Time = _town.Rules.Time, Warmer = _town.Rules[LifeRules.Warmer], Sent = _godSkies.ToList(), Skies = _skies.ToList() };

        /// <summary>The sky another town keeps is over this one too, from now (its code has the climate and the rules already: LifeSkyOver.Into, TakeRules).</summary>
        public void TakeSky(LifeSkyOver sky)
        {
            _skyGiven = true;
            (_town.Climate, _town.Calendar) = (sky.Climate, sky.Calendar);
            _godSkies.Clear();
            _godSkies.AddRange(sky.Sent);
            _skies.Clear();
            _skies.AddRange(sky.Skies);
            _lastWeather = null;
            WeatherTurns(Now);
        }
    }
}
