using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using GenerationGame.WorldLife;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldMind
{
    /// <summary>A night's answer, as read: what to keep, how they are now, what is on their mind, how they lean, the plan of the day.</summary>
    public sealed class NightAnswer
    {
        public List<(string Text, double Weight)> Remember = new List<(string, double)>();
        public string Self = "", Plan = "";
        public List<string> Concerns = new List<string>();
        public List<(string Who, int Toward, string Words)> Views = new List<(string, int, string)>();
        public List<(double From, string At, string Doing, string Why)> Day = new List<(double, string, string, string)>();
        /// <summary>Until when each step of Day goes (its "to", hours), NaN where none was given: then it goes on to the next step.</summary>
        public List<double> Until = new List<double>();
        public List<(string Who, string About, bool Alone)> Talks = new List<(string, string, bool)>();
        public List<(string What, string Who, string At, double From, bool Alone, List<LifeAct> Steps, string Cover)> Deeds = new List<(string, string, string, double, bool, List<LifeAct>, string)>();
        /// <summary>What they mean to do about a craft (LifeIdea: something to work out, a trade to take up ...); null: nothing.</summary>
        public LifeIdea Craft;
        /// <summary>What they made of what they have a mind to for longer than a day (LifeAim; null: nothing said of it), and whether the talk and the deed of tomorrow are steps of it.</summary>
        public LifeAimSaid Aim;
        public bool AimTalk, AimDeed;
    }

    /// <summary>
    /// Reading what a mind answered, leniently (like LifeSaid.Read): the first JSON object in the text, fields that are missing or of
    /// another shape left empty. What makes no sense to the world (a place that is not there) is the world's to leave out, not this.
    /// </summary>
    public static class MindAnswers
    {
        public static JObject Object(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;
            int start = text.IndexOf('{'), end = text.LastIndexOf('}');
            if (start < 0 || end <= start)
                return null;
            try
            {
                return JObject.Parse(text.Substring(start, end - start + 1));
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static string Words(JToken t) => t != null && t.Type == JTokenType.String ? ((string)t).Trim() : "";

        public static double Number(JToken t, double otherwise)
        {
            if (t == null) return otherwise;
            if (t.Type == JTokenType.Float || t.Type == JTokenType.Integer) return (double)t;
            return double.TryParse(Words(t), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : otherwise;
        }

        /// <summary>An hour of the day: 6.5, "6:30", "06:30".</summary>
        public static double Hour(JToken t)
        {
            if (t == null) return double.NaN;
            if (t.Type == JTokenType.Float || t.Type == JTokenType.Integer) return (double)t;
            var m = Regex.Match(Words(t), @"^(\d{1,2})(?::(\d{2}))?$");
            return m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) + (m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) / 60.0 : 0) : double.NaN;
        }

        public static NightAnswer Night(string text)
        {
            var o = Object(text);
            if (o == null)
                return null;
            var a = new NightAnswer { Self = Words(o["self"]), Plan = Words(o["plan"]) };
            if (o["remember"] is JArray remember)
                foreach (var r in remember)
                {
                    string t = r.Type == JTokenType.String ? Words(r) : Words(r["text"]);
                    if (t.Length > 0)
                        a.Remember.Add((t, Math.Max(0, Math.Min(1, Number(r.Type == JTokenType.Object ? r["weight"] : null, .6)))));
                }
            if (o["concerns"] is JArray concerns)
                a.Concerns = concerns.Select(Words).Where(c => c.Length > 0).ToList();
            if (o["views"] is JArray views)
                foreach (var v in views.OfType<JObject>())
                {
                    string who = Words(v["who"]), toward = Words(v["toward"]).ToLowerInvariant();
                    if (who.Length > 0)
                        a.Views.Add((who, toward == "closer" ? 1 : toward == "cooler" ? -1 : 0, Words(v["words"])));
                }
            if (o["talks"] is JArray talks)
                foreach (var x in talks.OfType<JObject>())
                {
                    string who = Words(x["who"]), about = Words(x["about"]);
                    if (who.Length > 0 && about.Length > 0)
                        a.Talks.Add((who, about, x["alone"]?.Type == JTokenType.Boolean && (bool)x["alone"]));
                }
            static bool Yes(JToken t) => t?.Type == JTokenType.Boolean && (bool)t;
            a.AimTalk = Yes((o["talks"] as JArray)?.OfType<JObject>().FirstOrDefault()?["aim"]);
            a.AimDeed = Yes((o["deeds"] as JArray)?.OfType<JObject>().FirstOrDefault()?["aim"]);
            a.Aim = Aim(o["aim"] as JObject);
            if (o["day"] is JArray day)
                foreach (var s in day.OfType<JObject>())
                {
                    a.Day.Add((Hour(s["from"]), Words(s["at"]), Words(s["doing"]), Words(s["why"])));
                    a.Until.Add(s["to"] != null ? Hour(s["to"]) : double.NaN);
                }
            if (o["deeds"] is JArray deeds)
                foreach (var x in deeds.OfType<JObject>())
                {
                    string what = Words(x["what"]);
                    if (what.Length > 0)
                        a.Deeds.Add((what, Words(x["who"]), Words(x["at"]), Hour(x["from"]), x["alone"]?.Type == JTokenType.Boolean && (bool)x["alone"], Steps(x["steps"]), Words(x["cover"])));
                }
            var craft = o["craft"] as JObject ?? (o["craft"] as JArray)?.OfType<JObject>().FirstOrDefault();
            if (craft != null && LifeIdea.Dos.Contains(Words(craft["do"]).ToLowerInvariant()))
                a.Craft = new LifeIdea
                {
                    Do = Words(craft["do"]).ToLowerInvariant(), What = Words(craft["what"]), Why = Words(craft["why"]), From = Words(craft["from"]), Of = Words(craft["of"]), Who = Words(craft["who"]),
                    Heat = Math.Max(0, Number(craft["heat"], 0)), Force = Words(craft["force"]), When = Words(craft["when"]), Work = Words(craft["work"]), At = Words(craft["at"]), Drive = Words(craft["drive"]),
                    Parts = craft["parts"] is JArray parts ? parts.Select(Words).Where(x => x.Length > 0).ToList() : new List<string>(),
                    Lift = craft["lift"] is JArray lift ? lift.Select(Words).Where(x => x.Length > 0).ToList() : new List<string>(),
                    Stuff = craft["stuff"] is JArray stuff ? stuff.Select(Words).Where(x => x.Length > 0).ToList() : new List<string>(),
                };
            return a;
        }

        /// <summary>What a night made of what they have a mind to, as read (null: nothing was said of it).</summary>
        static LifeAimSaid Aim(JObject x)
        {
            string what = Words(x?["do"]).ToLowerInvariant();
            // (With no word on what to do with it, but something in it: they mean that.)
            if (x != null && what.Length == 0 && Words(x["for"]).Length > 0)
                what = "change";
            return !LifeAimSaid.Dos.Contains(what) ? null : new LifeAimSaid
            {
                Do = what, For = Words(x["for"]), Next = Words(x["next"]), Who = Words(x["who"]), What = Words(x["what"]), Why = Words(x["why"]), Amount = Number(x["amount"], 0), Until = Number(x["until"], 0),
                Wait = x["wait"] == null || x["wait"].Type == JTokenType.Null ? null : Words(x["wait"]).ToLowerInvariant(),
            };
        }

        /// <summary>A deed step by step, as read (LifeAct): null when there are none; whether the world knows them is the world's to say.</summary>
        public static List<LifeAct> Steps(JToken t)
        {
            var steps = (t as JArray)?.OfType<JObject>().Where(x => Words(x["do"]).Length > 0).Select(x => new LifeAct
            {
                Do = Words(x["do"]), Who = Words(x["who"]), What = Words(x["what"]), At = Words(x["at"]), Of = Words(x["of"]), Text = Words(x["text"]),
                Amount = Number(x["amount"], 0), Minutes = Number(x["minutes"], 0), True = !(x["true"]?.Type == JTokenType.Boolean) || (bool)x["true"],
            }).ToList();
            return steps == null || steps.Count == 0 ? null : steps;
        }

        /// <summary>The referee's word on something someone wants to work out, as read; null when there is no object at all.</summary>
        public static LifeRecipeSaid Recipe(string text) => Object(text) is JObject o ? LifeRecipeSaid.Read(o) : null;

        /// <summary>A reaction, as read: what they think (kept) and what they do (null when unreadable: then nobody has answered; none when it is nothing known).</summary>
        public static (string Think, LifeReaction Act) Reaction(string text)
        {
            var o = Object(text);
            if (o == null)
                return ("", null);
            string act = Words(o["act"]).ToLowerInvariant();
            return (Words(o["think"]), new LifeReaction
            {
                Act = act == "talk" || act == "deed" || act == "leave" ? act : "none", Over = o["over"]?.Type == JTokenType.Boolean && (bool)o["over"], Who = Words(o["who"]), About = Words(o["about"]), What = Words(o["what"]), At = Words(o["at"]),
                Alone = o["alone"]?.Type == JTokenType.Boolean && (bool)o["alone"], Steps = Steps(o["steps"]), Cover = Words(o["cover"]),
            });
        }

        /// <summary>The referee's ruling, as read (null when there is no object at all); operations the world does not know are left out.</summary>
        public static LifeRuling Ruling(string text)
        {
            var o = Object(text);
            if (o == null)
                return null;
            var ruling = new LifeRuling { Ok = o["ok"]?.Type == JTokenType.Boolean && (bool)o["ok"], Why = Words(o["why"]), Minutes = Number(o["minutes"], 15), Agreed = o["agreed"]?.Type == JTokenType.Boolean ? (bool)o["agreed"] : (bool?)null };
            if (o["ops"] is JArray ops)
                foreach (var x in ops.OfType<JObject>())
                {
                    string op = Words(x["op"]).ToLowerInvariant();
                    if (!LifeWorld.Ops.Contains(op))
                        continue;
                    ruling.Ops.Add(new LifeOp
                    {
                        Op = op, Who = Words(x["who"]), To = Words(x["to"]), What = Words(x["what"]), Text = Words(x["text"]),
                        Of = Words(x["of"]), True = !(x["true"]?.Type == JTokenType.Boolean) || (bool)x["true"], Amount = Number(x["amount"], 0), Days = Number(x["days"], 0), Minutes = Number(x["minutes"], 0),
                    });
                }
            return ruling;
        }

        public static List<string> Voice(string text)
        {
            var o = Object(text);
            return o?["answers"] is JArray answers ? answers.Select(Words).Where(x => x.Length > 0).ToList() : new List<string>();
        }
    }
}
