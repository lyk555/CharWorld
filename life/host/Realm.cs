using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GenerationGame.WorldLife;
using Newtonsoft.Json.Linq;

namespace CharWorld.Life
{
    /// <summary>
    /// Where a town lies in the land it is told into: a land of several towns has the first one at its own middle and the others beside it,
    /// each living in its own metres and under its own names. What such a one tells is moved to its place and its people, animals and things
    /// go by its id and a stroke before their own ("e1/gunhild"), so that no two towns' are one; what it is told is taken back the same way.
    /// What is of the ground in cells is told as it is, with whose it is ("of", the last key of the line). The first town is told and
    /// tells as ever, but that names with a stroke are not its own.
    /// Kind by kind and field by field: a key called "at" is a place here, a time there, and words elsewhere.
    /// </summary>
    sealed class Realm
    {
        /// <summary>The town's id in the land ("" the first), and where its middle is there.</summary>
        public readonly string Id;
        public readonly double X, Z;

        public Realm(string id = "", double x = 0, double z = 0) => (Id, X, Z) = (id, x, z);

        /// <summary>"e1,320,0".</summary>
        public static Realm Of(string said)
        {
            var p = said.Split(',');
            return p.Length == 3 && p[0].Length > 0 && !p[0].Contains('/') ? new Realm(p[0], double.Parse(p[1], CultureInfo.InvariantCulture), double.Parse(p[2], CultureInfo.InvariantCulture)) : throw new FormatException("--realm id,x,z");
        }

        bool First => Id.Length == 0;

        // ── what it tells ──

        /// <summary>A line as the land is told it.</summary>
        public JObject Out(string what, JToken value)
        {
            var o = new JObject { [what] = First ? value : Moved(what, value) };
            if (!First && Whose.Contains(what))
                o["of"] = Id;
            return o;
        }

        static readonly HashSet<string> Whose = new HashSet<string> { "open", "cells", "ground", "burnt", "smoke", "plumes", "hearths", "blazes" };

        JToken Moved(string what, JToken value)
        {
            if (value == null || value.Type == JTokenType.Null)
                return value;
            // (Some of it is kept by whoever tells it, and told again.)
            var v = value.DeepClone();
            switch (what)
            {
                case "gone": case "nothing": case "waits": return Name(v);
                case "person": Named(v, "id"); break;
                case "aboard":
                    Named(v, "id");
                    Point(v["by"], 0, 2);
                    break;
                case "answer": case "choices": Named(v, "who"); break;
                case "body":
                    Named(v, "id", "aboard");
                    Points(v["way"]);
                    Point(v["rest"], 0, 2);
                    if (v["ride"] is JArray ride)
                        ride[0] = Name(ride[0]);
                    break;
                case "lies":
                    Point(v["rest"], 0, 2);
                    Point(v["up"], 0, 2);
                    break;
                case "thing":
                    Named(v, "id", "holder");
                    // (What a house is furnished with is told from its own middle.)
                    Spot(v["raise"]);
                    break;
                case "put":
                    Named(v, "id", "rider", "driver");
                    Points(v["way"]);
                    Names(v["team"]);
                    break;
                case "talk":
                    Named(v, "a", "b");
                    foreach (var line in v["lines"])
                        line[0] = Name(line[0]);
                    break;
                case "near":
                    foreach (var row in v["now"].Concat(v["more"]))
                        if (row["do"] is JObject deed)
                            Named(deed, "who");
                    break;
                case "wild":
                    foreach (var some in v)
                        Spot(some);
                    break;
                case "event": Event(v); break;
                case "journal":
                    foreach (var h in v["all"])
                        Event(h);
                    break;
                case "folk":
                    foreach (var p in v)
                    {
                        Named(p, "id");
                        Point(p["at"], 0, 2);
                    }
                    break;
                case "card":
                    Named(v, "id");
                    Point(v["at"], 0, 2);
                    foreach (var h in v["last"] ?? new JArray())
                        Event(h);
                    break;
                // (The cells' own way: x, y = -z, up.)
                case "cells":
                    Shift(v["at"], 0, X);
                    Shift(v["at"], 1, -Z);
                    break;
                case "smoke":
                    Points(v["lights"]);
                    break;
                case "hearths":
                    Points(v);
                    break;
            }
            return v;
        }

        // Something that happened: whose, where.
        void Event(JToken h)
        {
            Names(h["who"]);
            Named(h, "place");
            Point(h["at"], 0, 2);
        }

        JToken Name(JToken id) => id?.Type == JTokenType.String && (string)id is string s && s.Length > 0 && s != LifeWorld.PlayerId ? Id + "/" + s : id;

        void Named(JToken o, params string[] keys)
        {
            foreach (string key in keys)
                if (o[key] is JToken id)
                    o[key] = Name(id);
        }

        void Names(JToken list)
        {
            for (int i = 0; list is JArray a && i < a.Count; ++i)
                a[i] = Name(a[i]);
        }

        void Points(JToken list)
        {
            foreach (var p in list as JArray ?? new JArray())
                Point(p, 0, 2);
        }

        void Point(JToken p, object x, object z)
        {
            Shift(p, x, X);
            Shift(p, z, Z);
        }

        void Spot(JToken o) => Point(o, "x", "z");

        // A number moved, with as many places after the point as it had (and the way it is moved by).
        static void Shift(JToken of, object key, double by)
        {
            if (of == null || of.Type == JTokenType.Null || by == 0)
                return;
            double v = (double)of[key];
            int places = Math.Max(Places(v), Places(by));
            of[key] = of[key].Type == JTokenType.Integer && places == 0 ? (JToken)(long)Math.Round(v + by) : Math.Round(v + by, places);
        }

        static int Places(double v)
        {
            int n = 0;
            while (n < 12 && Math.Round(v, n) != v)
                ++n;
            return n;
        }

        // ── what it is told ──

        /// <summary>One key of a line told, as the town has it; null: it is another town's, and nothing to this one.</summary>
        public JToken In(string what, JToken value)
        {
            switch (what)
            {
                // (Nobody of this town: nobody.)
                case "with": return Own(value) ?? JValue.CreateNull();
                case "choices": case "card": return Own(value);
                case "me":
                    Point(value, 0, 2, -1);
                    return value;
                case "beside":
                    foreach (var box in value)
                    {
                        Point(box, 0, 1, -1);
                        Point(box, 2, 3, -1);
                    }
                    return value;
                case "touch":
                    if (value is JObject touch)
                    {
                        foreach (string key in new[] { "riding", "by", "ride", "line", "beast", "game", "held" })
                            if (touch[key] != null)
                                OwnOf(touch, key);
                        if (touch["good"] is JObject good && !OwnOf(good, "id"))
                            touch.Remove("good");
                    }
                    return value;
                case "say": return OwnOf(value, "who") ? value : null;
                case "house": return OwnOf(value, "plot") && OwnOf(value, "owner") ? value : null;
                case "do":
                    if (!OwnOf(value, "who"))
                        return null;
                    // (Only what the picture itself says where: what the town made for it comes back as it went.)
                    int at = Array.IndexOf(First_, (string)value["kind"]) >= 0 ? 0 : Array.IndexOf(Second_, (string)value["kind"]) >= 0 ? 1 : -1;
                    if (at >= 0 && value["detail"]?.Type == JTokenType.String && !First)
                        value["detail"] = Placed((string)value["detail"], at);
                    return value;
                default: return value;
            }
        }

        // The deeds whose words begin with x, y, up in the town's frame (y = -z), and those that have them after a kind.
        static readonly string[] First_ = { LifeWorld.GetDownDeed, LifeWorld.ShoveDeed, LifeWorld.PutThingDeed, LifeWorld.AlightDeed }, Second_ = { LifeWorld.FoundDeed, LifeWorld.BreakThingDeed };

        string Placed(string detail, int at)
        {
            var p = detail.Split(',');
            void By(int i, double by)
            {
                if (i < p.Length && decimal.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out decimal v))
                    p[i] = (v + (decimal)by).ToString(CultureInfo.InvariantCulture);
            }
            By(at, -X);
            By(at + 1, Z);
            return string.Join(",", p);
        }

        void Point(JToken p, object x, object z, int back)
        {
            Shift(p, x, back * X);
            Shift(p, z, back * Z);
        }

        // A name as the town has it; null: another town's.
        JToken Own(JToken id)
        {
            string s = id?.Type == JTokenType.String ? (string)id : "";
            if (s.Length == 0 || s == LifeWorld.PlayerId)
                return id;
            if (First)
                return s.Contains('/') ? null : id;
            return s.StartsWith(Id + "/", StringComparison.Ordinal) ? new JValue(s.Substring(Id.Length + 1)) : null;
        }

        // The same of an object's; false: it is another town's, and taken out.
        bool OwnOf(JToken o, string key)
        {
            if (!(o is JObject) || o[key] == null)
                return true;
            if (Own(o[key]) is JToken own)
            {
                o[key] = own;
                return true;
            }
            ((JObject)o).Remove(key);
            return false;
        }
    }
}
