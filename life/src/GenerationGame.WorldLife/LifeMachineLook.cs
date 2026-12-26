using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using GenerationGame.Text;
using GenerationGame.WorldMachines;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// What a machine of so many parts looks like (Docs/Machines_Plan_20261223.md 11; P5), as Lua in the scene's own code: no agent, no
    /// model. A row of its parts on a bed, from what drives it to what it does, each part the plain thing it is, as big as what it weighs;
    /// what turns or goes to and fro an object of its own. What this world alone has is a lump of its stuff in a cage. Metres, its
    /// front to +x, its foot at z = 0.
    /// </summary>
    public sealed class LifeMachineLook
    {
        /// <summary>A part of it that moves: the object's name after the machine's ("turn.2"; "glow.3": only there while it runs), its hub and axis, which law it is at work in ("" none); how far it goes to and fro along the axis (0: it turns).</summary>
        public sealed class Moving
        {
            public string Name = "";
            public double[] Hub, Axis;
            public string Part = "";
            public double Stroke, Radius;
        }

        public readonly List<Moving> Moves = new List<Moving>();
        /// <summary>thing.lua: returns a table with build().</summary>
        public string Lua = "";
        /// <summary>Metres long, wide, high; where one sits on it (null: nobody does).</summary>
        public double Long, Wide, High;
        public double[] Seat;

        readonly StringBuilder _text = new StringBuilder();
        readonly SortedDictionary<string, string> _mats = new SortedDictionary<string, string>(StringComparer.Ordinal);

        static string N(double v) => (Math.Round(v, 3) + 0.0).ToString("0.###", CultureInfo.InvariantCulture);
        static string P(double x, double y, double z) => "{" + N(x) + "," + N(y) + "," + N(z) + "}";

        void Box(string mat, double x0, double y0, double z0, double x1, double y1, double z1) => _text.Append($"  box('{Mat(mat)}', {P(Math.Min(x0, x1), Math.Min(y0, y1), Math.Min(z0, z1))}, {P(Math.Max(x0, x1), Math.Max(y0, y1), Math.Max(z0, z1))})\n");
        void Rod(string mat, double[] a, double[] b, double r0, double r1, int sides = 10) => _text.Append($"  rod('{Mat(mat)}', {P(a[0], a[1], a[2])}, {P(b[0], b[1], b[2])}, {N(r0)}, {N(r1)}, {sides})\n");
        void Wheel(string mat, double[] c, double[] axis, double r, double wide, int spokes) => _text.Append($"  wheel('{Mat(mat)}', {P(c[0], c[1], c[2])}, {P(axis[0], axis[1], axis[2])}, {N(r)}, {N(wide)}, {spokes})\n");
        void Begin(string name) => _text.Append($"  begin('{name}')\n");

        // colour, roughness, metal, glow
        string Mat(string stuff)
        {
            if (_mats.ContainsKey(stuff))
                return stuff;
            string of;
            switch (stuff)
            {
                case "wood": of = "{.30,.19,.105}, .85, 0"; break;
                case "plank": of = "{.42,.28,.16}, .85, 0"; break;
                case "iron": case "castiron": case "steel": of = "{.10,.105,.12}, .5, .6"; break;
                case "copper": of = "{.55,.25,.12}, .4, .8"; break;
                case "bronze": of = "{.42,.29,.11}, .4, .8"; break;
                case "stone": of = "{.36,.35,.33}, .95, 0"; break;
                case "ceramic": case "brick": of = "{.36,.16,.10}, .95, 0"; break;
                case "cloth": of = "{.78,.72,.60}, .95, 0"; break;
                case "fire": of = "{1,.45,.12}, .6, 0, {1,.42,.10}, 4"; break;
                default:
                    // (A stuff nobody has seen: a colour of its own, faintly alight.)
                    uint h = 2166136261;
                    foreach (char c in stuff)
                        h = (h ^ c) * 16777619;
                    double hue = h % 360 / 60.0, v = .75, x = v * (1 - Math.Abs(hue % 2 - 1));
                    var rgb = hue < 1 ? new[] { v, x, .1 } : hue < 2 ? new[] { x, v, .1 } : hue < 3 ? new[] { .1, v, x } : hue < 4 ? new[] { .1, x, v } : hue < 5 ? new[] { x, .1, v } : new[] { v, .1, x };
                    of = $"{P(rgb[0], rgb[1], rgb[2])}, .3, 0, {P(rgb[0], rgb[1], rgb[2])}, .8";
                    break;
            }
            _mats[stuff] = of;
            return stuff;
        }

        static readonly double[] X = { 1, 0, 0 }, Y = { 0, 1, 0 }, Z = { 0, 0, 1 };

        void Move(string kind, string part, double[] hub, double[] axis, double radius, double stroke = 0)
        {
            var m = new Moving { Name = kind + "." + (Moves.Count + 1), Hub = hub, Axis = axis, Part = part, Stroke = stroke, Radius = radius };
            Moves.Add(m);
            Begin(m.Name);
        }

        /// <summary>One of a world's machines.</summary>
        public static LifeMachineLook Of(LifeMachineMade made, LifeWorld world) => Of(made, world.Town.Nature);

        internal static LifeMachineLook Of(LifeMachineMade made, Nature nature)
        {
            var look = new LifeMachineLook();
            look.Make(made, nature);
            return look;
        }

        void Make(LifeMachineMade made, Nature nature)
        {
            bool goes = made.Work == "go";
            // Every part of it once, its drive first; what a second drive brings after it, small.
            var parts = new List<string> { made.Drive };
            parts.AddRange(made.Parts.SelectMany(w => w.Split('+', '/')));
            parts.AddRange(made.Lift.SelectMany(w => w.Split('+', '/')));
            double s = Math.Max(.45, Math.Min(1.5, Math.Pow(Math.Max(20, made.Kilograms) / parts.Count / 250, 1.0 / 3)));
            double bed = goes && !made.Floats ? .55 * s + .12 : .12, x = 0, high = 1.2;
            var body = new List<Action>();
            double y = 0, wide = 1.1 * s;
            string iron = made.Has != null && !made.Has.Contains("iron") ? "wood" : "iron";
            Begin("");
            for (int i = 0; i < parts.Count; ++i)
            {
                string id = parts[i];
                string part = id;
                double c = x + s * .5, step = s, z = bed;
                var law = nature.Law(id);
                var gift = nature.Gift(id);
                switch (id)
                {
                    case "wind": case "horse": case "hauler": case "stream": case "wheels": case "shafts": continue;
                    case "hand":
                        body.Add(() => { Move("turn", "", new[] { c, -.55 * s, z + .75 }, Y, .3); Wheel("wood", new[] { c, -.55 * s, z + .75 }, Y, .3, .06, 4); Rod(iron, new[] { c + .24, -.55 * s, z + .75 }, new[] { c + .24, -.8 * s, z + .75 }, .025, .025, 6); });
                        Box("wood", c - .06, -.5 * s, z, c + .06, -.4 * s, z + .85);
                        high = Math.Max(high, z + 1.1);
                        step = .7 * s;
                        break;
                    case "coal": case "wood":
                        Box("plank", c - .3 * s, -.3 * s, z, c + .3 * s, .3 * s, z + .35 * s);
                        Rod(id == "coal" ? "iron" : "wood", new[] { c - .2 * s, 0, z + .4 * s }, new[] { c + .2 * s, 0, z + .4 * s }, .16 * s, .16 * s, 6);
                        step = .7 * s;
                        break;
                    case "sails":
                    {
                        double r = Math.Max(1.2, Math.Min(9, made.Wide / 2)), top = z + r + 1.2;
                        Rod("wood", new[] { c, 0, 0 }, new[] { c, 0, top + .3 }, .28 * s + .06 * r, .2 * s, 8);
                        Rod(iron, new[] { c - .6, 0, top }, new[] { c + .5, 0, top }, .07, .07, 8);
                        body.Add(() =>
                        {
                            Move("turn", part, new[] { c - .7, 0, top }, X, r);
                            for (int k = 0; k < 4; ++k)
                            {
                                double a = k * Math.PI / 2, cy = Math.Cos(a), cz = Math.Sin(a);
                                Rod("wood", new[] { c - .7, 0, top }, new[] { c - .7, cy * r, top + cz * r }, .07, .04, 6);
                                _text.Append($"  sheet('{Mat("cloth")}', {P(c - .74, cy * r * .22, top + cz * r * .22)}, {P(c - .74, cy * r * .97, top + cz * r * .97)}, {P(.1 * r * .4, -cz * r * .24, cy * r * .24)})\n");
                            }
                        });
                        high = Math.Max(high, top + r);
                        step = 1.2 * s;
                        break;
                    }
                    case "sailcart":
                        Rod("wood", new[] { c, 0, z }, new[] { c, 0, z + 2.6 * s }, .06 * s, .04 * s, 8);
                        Rod("wood", new[] { c, -.9 * s, z + 2.4 * s }, new[] { c, .9 * s, z + 2.4 * s }, .035 * s, .035 * s, 6);
                        _text.Append($"  sheet('{Mat("cloth")}', {P(c + .05, 0, z + .8 * s)}, {P(c + .05, 0, z + 2.38 * s)}, {P(.25 * s, 1.7 * s, 0)})\n");
                        high = Math.Max(high, z + 2.7 * s);
                        break;
                    case "waterwheel":
                        body.Add(() =>
                        {
                            Move("turn", part, new[] { c, .8 * s, 1.0 * s }, Y, 1.1 * s);
                            Wheel("wood", new[] { c, .8 * s, 1.0 * s }, Y, 1.1 * s, .5 * s, 8);
                        });
                        Rod(iron, new[] { c, .8 * s, 1.0 * s }, new[] { c, -.3 * s, 1.0 * s }, .05, .05, 8);
                        wide = Math.Max(wide, 2.2 * s);
                        step = 1.4 * s;
                        high = Math.Max(high, 2.1 * s);
                        break;
                    case "gin":
                        Rod("wood", new[] { c, 0, z }, new[] { c, 0, z + 1.7 }, .1, .1, 8);
                        body.Add(() => { Move("turn", part, new[] { c, 0, z + 1.3 }, Z, 2.2); Rod("wood", new[] { c - 2.2, 0, z + 1.3 }, new[] { c + .8, 0, z + 1.3 }, .07, .07, 6); Rod("wood", new[] { c, 0, z + 1.35 }, new[] { c, 0, z + 1.6 }, .45, .45, 12); });
                        high = Math.Max(high, z + 1.7);
                        break;
                    case "grate":
                        Box("brick", c - .45 * s, -.45 * s, z, c + .45 * s, .45 * s, z + .6 * s);
                        Box("iron", c - .22 * s, -.465 * s, z + .1 * s, c + .22 * s, -.44 * s, z + .36 * s);
                        body.Add(() => { Move("glow", part, new[] { c, -.47 * s, z + .2 * s }, Y, 0); Box("fire", c - .2 * s, -.48 * s, z + .11 * s, c + .2 * s, -.46 * s, z + .34 * s); });
                        Rod(iron, new[] { c + .3 * s, .2 * s, z + .6 * s }, new[] { c + .3 * s, .2 * s, z + 2.3 * s }, .1 * s, .085 * s, 10);
                        high = Math.Max(high, z + 2.3 * s);
                        break;
                    case "hearth":
                        Box("stone", c - .5 * s, -.4 * s, z, c + .5 * s, .4 * s, z + .25 * s);
                        Rod("fire", new[] { c, 0, z + .25 * s }, new[] { c, 0, z + .6 * s }, .2 * s, .01, 6);
                        break;
                    case "boiler": case "still":
                    {
                        string of = id == "still" || made.Has != null && made.Has.Contains("copper") ? "copper" : "iron";
                        Box("brick", c - .5 * s, -.4 * s, z, c + .5 * s, .4 * s, z + .3 * s);
                        Rod(of, new[] { c - .6 * s, 0, z + .75 * s }, new[] { c + .6 * s, 0, z + .75 * s }, .45 * s, .45 * s, 14);
                        foreach (double b in new[] { -.4, 0, .4 })
                            Rod("iron", new[] { c + (b - .02) * s, 0, z + .75 * s }, new[] { c + (b + .02) * s, 0, z + .75 * s }, .47 * s, .47 * s, 14);
                        Rod(of, new[] { c, 0, z + 1.15 * s }, new[] { c, 0, z + 1.45 * s }, .13 * s, .1 * s, 10);
                        step = 1.25 * s;
                        high = Math.Max(high, z + 1.45 * s);
                        break;
                    }
                    case "cylinder": case "condenser":
                        Rod("iron", new[] { c, 0, z }, new[] { c, 0, z + .9 * s }, .24 * s, .24 * s, 14);
                        Rod("copper", new[] { c, 0, z + .9 * s }, new[] { c, 0, z + .96 * s }, .28 * s, .28 * s, 14);
                        if (id == "condenser")
                            Rod("copper", new[] { c, .42 * s, z }, new[] { c, .42 * s, z + .5 * s }, .15 * s, .15 * s, 10);
                        body.Add(() => { Move("push", part, new[] { c, 0, z + 1.0 * s }, Z, .05, .28 * s); Rod("iron", new[] { c, 0, z + .8 * s }, new[] { c, 0, z + 1.35 * s }, .05 * s, .05 * s, 8); });
                        high = Math.Max(high, z + 1.7 * s);
                        break;
                    case "valve":
                        Rod("copper", new[] { c, 0, z }, new[] { c, 0, z + .5 * s }, .09 * s, .09 * s, 8);
                        Wheel("iron", new[] { c, 0, z + .58 * s }, Z, .13 * s, .03 * s, 3);
                        step = .5 * s;
                        break;
                    case "crank": case "flywheel": case "gear": case "cam":
                    {
                        double r = (id == "flywheel" ? .8 : id == "gear" ? .5 : id == "crank" ? .4 : .26) * s, up = z + Math.Max(.7 * s, r + .05);
                        Box("wood", c - .06 * s, -.32 * s, z, c + .06 * s, -.22 * s, up + .08 * s);
                        Box("wood", c - .06 * s, .22 * s, z, c + .06 * s, .32 * s, up + .08 * s);
                        string of = id == "flywheel" ? "stone" : id == "gear" ? "wood" : iron;
                        body.Add(() =>
                        {
                            Move("turn", part, new[] { c, 0, up }, Y, r);
                            Rod(iron, new[] { c, -.36 * s, up }, new[] { c, .36 * s, up }, .035 * s, .035 * s, 8);
                            if (id == "cam")
                                Rod(of, new[] { c + r * .4, -.08 * s, up }, new[] { c + r * .4, .08 * s, up }, r, r, 12);
                            else
                                Wheel(of, new[] { c, 0, up }, Y, r, (id == "flywheel" ? .16 : .1) * s, id == "flywheel" ? 4 : 6);
                            if (id == "gear")
                                for (int k = 0; k < 14; ++k)
                                {
                                    double a = k * Math.PI / 7;
                                    Rod(of, new[] { c + Math.Cos(a) * r * .95, 0, up + Math.Sin(a) * r * .95 }, new[] { c + Math.Cos(a) * r * 1.14, 0, up + Math.Sin(a) * r * 1.14 }, .045 * s, .03 * s, 4);
                                }
                            if (id == "crank")
                                Rod(iron, new[] { c + r * .7, -.2 * s, up }, new[] { c + r * .7, .06 * s, up }, .04 * s, .04 * s, 8);
                        });
                        step = Math.Max(.6 * s, r * 2.1);
                        high = Math.Max(high, up + r);
                        break;
                    }
                    case "lever": case "hammer": case "sawing": case "pump": case "bellows":
                        Box("wood", c - .07 * s, -.09 * s, z, c + .07 * s, .09 * s, z + (id == "bellows" ? .3 : 1.0) * s);
                        if (id == "pump")
                        {
                            Rod("wood", new[] { c + .3 * s, 0, 0 }, new[] { c + .3 * s, 0, z + .8 * s }, .13 * s, .13 * s, 10);
                            Rod("wood", new[] { c + .3 * s, 0, z + .6 * s }, new[] { c + .3 * s, -.5 * s, z + .5 * s }, .06 * s, .05 * s, 8);
                        }
                        if (id == "sawing")
                            Box("plank", c - .1 * s, -.5 * s, z + .4 * s, c + .6 * s, .5 * s, z + .5 * s);
                        if (id == "hammer")
                            Box("stone", c + .15 * s, -.2 * s, z, c + .55 * s, .2 * s, z + .35 * s);
                        body.Add(() =>
                        {
                            Move("push", part, new[] { c, 0, z + .9 * s }, Z, .1, (id == "bellows" ? .1 : .18) * s);
                            if (id == "bellows")
                                Box("plank", c - .45 * s, -.35 * s, z + .4 * s, c + .45 * s, .35 * s, z + .6 * s);
                            else
                                Rod("wood", new[] { c - .45 * s, 0, z + 1.05 * s }, new[] { c + .45 * s, 0, z + 1.05 * s }, .05 * s, .05 * s, 6);
                            if (id == "sawing")
                                Box("iron", c + .24 * s, -.01, z + .3 * s, c + .3 * s, .01, z + 1.05 * s);
                            else if (id == "hammer")
                                Box(iron, c + .25 * s, -.12 * s, z + .6 * s, c + .45 * s, .12 * s, z + 1.0 * s);
                            else if (id == "pump")
                                Rod(iron, new[] { c + .3 * s, 0, z + .6 * s }, new[] { c + .3 * s, 0, z + 1.05 * s }, .03 * s, .03 * s, 6);
                        });
                        step = 1.1 * s;
                        high = Math.Max(high, z + 1.3 * s);
                        break;
                    case "millstone":
                        Rod("stone", new[] { c, 0, z }, new[] { c, 0, z + .3 * s }, .5 * s, .5 * s, 16);
                        body.Add(() => { Move("turn", part, new[] { c, 0, z + .4 * s }, Z, .5 * s); Rod("stone", new[] { c, 0, z + .32 * s }, new[] { c, 0, z + .52 * s }, .48 * s, .48 * s, 16); Box("wood", c - .4 * s, -.04 * s, z + .52 * s, c + .4 * s, .04 * s, z + .58 * s); });
                        break;
                    case "drum":
                        Box("wood", c - .06 * s, -.45 * s, z, c + .06 * s, -.36 * s, z + .8 * s);
                        Box("wood", c - .06 * s, .36 * s, z, c + .06 * s, .45 * s, z + .8 * s);
                        body.Add(() => { Move("turn", part, new[] { c, 0, z + .7 * s }, Y, .2 * s); Rod("wood", new[] { c, -.35 * s, z + .7 * s }, new[] { c, .35 * s, z + .7 * s }, .2 * s, .2 * s, 8); Rod("cloth", new[] { c, -.2 * s, z + .7 * s }, new[] { c, .15 * s, z + .7 * s }, .23 * s, .23 * s, 8); });
                        break;
                    case "paddles":
                        Rod(iron, new[] { c - .5 * s, 0, z + .9 * s }, new[] { c + .1 * s, 0, z + .9 * s }, .05 * s, .05 * s, 8);
                        Box("wood", c - .3 * s, -.06 * s, z, c - .18 * s, .06 * s, z + .95 * s);
                        body.Add(() =>
                        {
                            Move("turn", part, new[] { c + .1 * s, 0, z + .9 * s }, X, .8 * s);
                            for (int k = 0; k < 3; ++k)
                            {
                                double a = k * Math.PI * 2 / 3 + .3, cy = Math.Cos(a), cz = Math.Sin(a);
                                _text.Append($"  sheet('{Mat("plank")}', {P(c + .1 * s, cy * .08 * s, z + .9 * s + cz * .08 * s)}, {P(c + .1 * s, cy * .8 * s, z + .9 * s + cz * .8 * s)}, {P(.14 * s, -cz * .2 * s, cy * .2 * s)})\n");
                            }
                        });
                        high = Math.Max(high, z + 1.8 * s);
                        break;
                    default:
                    {
                        // Of this world's own: a lump of its stuff in a cage of iron (one that turns or pushes, moving in it).
                        string of = law != null ? law.Of.FirstOrDefault() ?? "x" : gift?.Stuff.Length > 0 ? gift.Stuff : "x";
                        double r = .3 * s, up = z + .5 * s;
                        foreach (int a in new[] { -1, 1 })
                            foreach (int b in new[] { -1, 1 })
                                Box(iron, c + a * .36 * s - .025, b * .36 * s - .025, z, c + a * .36 * s + .025, b * .36 * s + .025, z + 1.0 * s);
                        Box(iron, c - .4 * s, -.4 * s, z + 1.0 * s, c + .4 * s, .4 * s, z + 1.05 * s);
                        string gives = law?.Gives ?? "";
                        void Lump()
                        {
                            Rod(of, new[] { c, 0, up - r }, new[] { c, 0, up }, r * .35, r, 6);
                            Rod(of, new[] { c, 0, up }, new[] { c, 0, up + r * 1.2 }, r, r * .1, 6);
                        }
                        if (gives == "turn" || gives == "go")
                            body.Add(() => { Move("turn", part, new[] { c, 0, up }, Z, r); Lump(); });
                        else if (gives == "push")
                            body.Add(() => { Move("push", part, new[] { c, 0, up }, Z, r, .1 * s); Lump(); });
                        else
                            Lump();
                        high = Math.Max(high, z + 1.1 * s);
                        break;
                    }
                }
                x += step + .08;
            }
            // Something that goes has room for a driver behind, and its load.
            double length = Math.Max(1.2, x);
            if (goes)
            {
                double sit = length + .45;
                Box("plank", sit - .22, -.4, bed + .4, sit + .22, .4, bed + .46);
                Box("wood", sit - .18, -.34, bed, sit + .18, .34, bed + .4);
                Seat = new[] { sit, 0.0, bed + .46 };
                length += .8;
                if (made.Load > 150)
                {
                    double hold = Math.Min(1.6, .4 + made.Load / 1500);
                    foreach (int b in new[] { -1, 1 })
                        Box("plank", length, b * wide * .5 - .03, bed, length + hold, b * wide * .5 + .03, bed + .35);
                    length += hold;
                }
                high = Math.Max(high, bed + 1.3);
            }
            Box("plank", -.08, -wide * .5, bed - .07, length, wide * .5, bed);
            foreach (int b in new[] { -1, 1 })
                Box("wood", -.12, b * wide * .38 - .05, bed - (goes ? .16 : .12), length + .04, b * wide * .38 + .05, bed - .07);
            if (goes && made.Floats)
                foreach (int b in new[] { -1, 1 })
                    Rod("wood", new[] { -.1, b * wide * .45, .05 }, new[] { length, b * wide * .45, .05 }, .05, .05, 6);
            foreach (var a in body)
                a();
            if (goes && !made.Floats)
            {
                double r = .5 * bed + .12;
                foreach (double at in new[] { length * .16, length * .84 })
                    foreach (int b in new[] { -1, 1 })
                    {
                        var hub = new[] { at, b * (wide * .5 + .06), r };
                        Moves.Add(new Moving { Name = "wheel." + (Moves.Count + 1), Hub = hub, Axis = Y, Part = "", Radius = r });
                        Begin(Moves[Moves.Count - 1].Name);
                        Wheel("wood", hub, Y, r, .09, 8);
                    }
            }
            // Its middle over the origin; its front (where what drives it is) to +x.
            double half = length / 2;
            foreach (var m in Moves)
                (m.Hub, m.Axis) = (new[] { half - m.Hub[0], -m.Hub[1], m.Hub[2] }, new[] { -m.Axis[0], -m.Axis[1], m.Axis[2] });
            if (Seat != null)
                Seat = new[] { half - Seat[0], -Seat[1], Seat[2] };
            (Long, Wide, High) = (length, wide + (goes ? .24 : 0), high);
            var lua = new StringBuilder(Tongue.S("-- 程序照机器的部件写的（世界状态表里的一台机器），不要改：前头朝 +x，底在 z = 0。\nlocal T = {}\n"));
            lua.Append(Helpers).Append("function T.build(ID)\n  start(ID, ").Append(N(half)).Append(")\n");
            foreach (var m in _mats)
                lua.Append($"  mat('{m.Key}', {m.Value})\n");
            lua.Append(_text).Append("  finish()\nend\nreturn T\n");
            Lua = lua.ToString();
        }

        const string Helpers = @"local root, half, mats, slots, v, f, m, name
local function P(p) return {half - p[1], -p[2], p[3]} end
local function vert(p) v[#v + 1] = P(p); return #v - 1 end
local function face(k, ...) f[#f + 1] = {...}; m[#m + 1] = slots[k] end
local function start(id, h) root, half, mats, slots, name = id, h, {}, {}, nil end
local function mat(k, c, rough, metal, glow, bright)
  local x = bpy.data.materials.new(root .. '.' .. k)
  x.use_nodes = true
  local b = x.node_tree.nodes['Principled BSDF']
  b.inputs['Base Color'].default_value = {c[1], c[2], c[3], 1}
  b.inputs['Roughness'].default_value = rough
  b.inputs['Metallic'].default_value = metal
  if glow then
    b.inputs['Emission Color'].default_value = {glow[1], glow[2], glow[3], 1}
    b.inputs['Emission Strength'].default_value = bright
  end
  slots[k] = #mats
  mats[#mats + 1] = x
end
local function finish()
  if not name or #f == 0 then return end
  local me = bpy.data.meshes.new(name)
  me.from_pydata(v, {}, f)
  for _, x in ipairs(mats) do me.materials.append(x) end
  local i = 0
  for p in me.polygons do i = i + 1; p.material_index = m[i] end
  local ob = bpy.data.objects.new(name, me)
  bpy.context.collection.objects.link(ob)
end
local function begin(part) finish(); v, f, m = {}, {}, {}; name = part == '' and root or root .. '.' .. part end
local function box(k, a, b)
  local q = {}
  for i = 0, 7 do q[i] = vert{i % 2 == 0 and a[1] or b[1], i // 2 % 2 == 0 and a[2] or b[2], i < 4 and a[3] or b[3]} end
  face(k, q[0], q[2], q[3], q[1]) face(k, q[4], q[5], q[7], q[6]) face(k, q[0], q[1], q[5], q[4])
  face(k, q[2], q[6], q[7], q[3]) face(k, q[0], q[4], q[6], q[2]) face(k, q[1], q[3], q[7], q[5])
end
local function frame(d)
  local l = math.sqrt(d[1] ^ 2 + d[2] ^ 2 + d[3] ^ 2); d = {d[1] / l, d[2] / l, d[3] / l}
  local h = math.abs(d[3]) < .9 and {0, 0, 1} or {1, 0, 0}
  local u = {h[2] * d[3] - h[3] * d[2], h[3] * d[1] - h[1] * d[3], h[1] * d[2] - h[2] * d[1]}
  l = math.sqrt(u[1] ^ 2 + u[2] ^ 2 + u[3] ^ 2); u = {u[1] / l, u[2] / l, u[3] / l}
  return d, u, {d[2] * u[3] - d[3] * u[2], d[3] * u[1] - d[1] * u[3], d[1] * u[2] - d[2] * u[1]}
end
local function ring(c, u, w, r, n)
  local q = {}
  for i = 0, n - 1 do
    local a = 2 * math.pi * (i + .5) / n
    q[i] = vert{c[1] + r * (math.cos(a) * u[1] + math.sin(a) * w[1]), c[2] + r * (math.cos(a) * u[2] + math.sin(a) * w[2]), c[3] + r * (math.cos(a) * u[3] + math.sin(a) * w[3])}
  end
  return q
end
local function rod(k, a, b, r0, r1, n)
  local _, u, w = frame{b[1] - a[1], b[2] - a[2], b[3] - a[3]}
  local p, q = ring(a, u, w, r0, n), ring(b, u, w, r1, n)
  local low, top = {}, {}
  for i = 0, n - 1 do
    local j = (i + 1) % n
    face(k, p[i], p[j], q[j], q[i])
    low[#low + 1] = p[n - 1 - i]; top[#top + 1] = q[i]
  end
  face(k, table.unpack(low)) face(k, table.unpack(top))
end
local function wheel(k, c, axis, r, wide, spokes)
  local d, u, w = frame(axis)
  local function at(s) return {c[1] + d[1] * s, c[2] + d[2] * s, c[3] + d[3] * s} end
  local n, thick = 20, math.max(.035, r * .14)
  local a, b = ring(at(-wide / 2), u, w, r, n), ring(at(wide / 2), u, w, r, n)
  local e, g = ring(at(-wide / 2), u, w, r - thick, n), ring(at(wide / 2), u, w, r - thick, n)
  for i = 0, n - 1 do
    local j = (i + 1) % n
    face(k, a[i], a[j], b[j], b[i]) face(k, g[i], g[j], e[j], e[i]) face(k, b[i], b[j], g[j], g[i]) face(k, e[i], e[j], a[j], a[i])
  end
  for i = 0, spokes - 1 do
    local t = 2 * math.pi * i / spokes
    local x, y = math.cos(t) * (r - thick * .5), math.sin(t) * (r - thick * .5)
    rod(k, c, {c[1] + u[1] * x + w[1] * y, c[2] + u[2] * x + w[2] * y, c[3] + u[3] * x + w[3] * y}, thick * .5, thick * .4, 4)
  end
  rod(k, at(-wide * .7), at(wide * .7), r * .16, r * .16, 8)
end
-- 一张薄片（布、叶子）：从 a 到 b，横着宽 w（向量），两面都有
local function sheet(k, a, b, w)
  local q = {}
  for i, s in ipairs{{a, -.5}, {a, .5}, {b, .5}, {b, -.5}} do q[i] = {s[1][1] + w[1] * s[2], s[1][2] + w[2] * s[2], s[1][3] + w[3] * s[2]} end
  local x = {vert(q[1]), vert(q[2]), vert(q[3]), vert(q[4])}
  face(k, x[1], x[2], x[3], x[4])
  local y = {vert(q[1]), vert(q[2]), vert(q[3]), vert(q[4])}
  face(k, y[4], y[3], y[2], y[1])
end
";
    }
}
