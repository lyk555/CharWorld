using System;
using GenerationGame.Text;

namespace GenerationGame.WorldMachines
{
    /// <summary>
    /// Nature as it is (Docs/Machines_Plan_20261223.md 4.6): what a world has that says nothing of its own. The numbers are what such
    /// parts came to when they were first made, estimated from mechanics and heat; what whole machines come to is held against ones
    /// there were (MachineTool, NatureRealTests), not set.
    /// </summary>
    public static class NatureReal
    {
        static readonly string[] Wooden = { "wood", "iron" }, Metal = { "copper", "iron" }, Iron = { "iron" };

        static void Kind(Nature n, string id, string name, string level, bool ends = false) => n.Kinds.Add(new NatureKind { Id = id, Name = name, Level = level, Out = ends });

        /// <summary>Degrees at which water boils under so many bar over the air's own.</summary>
        public static double Boils(double bar) => 100 * Math.Pow(Math.Max(.05, 1 + bar), .25);

        /// <summary>The kinds and the ends there are in any world, real or made up.</summary>
        public static Nature Bare()
        {
            var n = new Nature();
            n.Stuffs.AddRange(NatureStuff.Common());
            n.Stuffs.AddRange(NatureStuff.Smelted());
            Kind(n, "push", Tongue.S("推"), Tongue.S("一分钟几下"));
            Kind(n, "pull", Tongue.S("拉"), Tongue.S("米每秒"));
            Kind(n, "turn", Tongue.S("转"), Tongue.S("一分钟几圈"));
            Kind(n, "heat", Tongue.S("热"), Tongue.S("度"));
            Kind(n, "steam", Tongue.S("汽"), Tongue.S("大气压"));
            Kind(n, "wind", Tongue.S("风"), Tongue.S("米每秒"));
            Kind(n, "stream", Tongue.S("水流"), Tongue.S("米落差"));
            Kind(n, "burning", Tongue.S("烧的"), Tongue.S("度"));
            foreach (var (id, name) in Ends)
                Kind(n, id, name, "", true);
            return n;
        }

        /// <summary>What the world can show and use (4.2).</summary>
        public static readonly (string Id, string Name)[] Ends =
        {
            ("grind", Tongue.S("磨面")), ("saw", Tongue.S("锯木")), ("pound", Tongue.S("捶打")), ("pump", Tongue.S("抽水")), ("blast", Tongue.S("鼓风")), ("hoist", Tongue.S("起重")), ("go", Tongue.S("走")), ("lift", Tongue.S("变轻")), ("warm", Tongue.S("取暖")), ("brew", Tongue.S("蒸煮")),
            ("light", Tongue.S("亮")), ("sound", Tongue.S("响")), ("grow", Tongue.S("长")),
        };

        public static Nature World()
        {
            var n = Bare();
            Gifts(n);
            Handwork(n);
            Heat(n);
            Smelts(n);
            return n;
        }

        /// <summary>What drives things: hands, horses, a stream, the wind, wood and coal.</summary>
        public static void Gifts(Nature n)
        {
            n.Gifts.Add(new NatureGift { Id = "hand", Name = Tongue.S("人"), Kind = "push", Unit = 75, Whole = true, Costs = 1, Level = 30, Watts = 450 });
            n.Gifts.Add(new NatureGift { Id = "hauler", Name = Tongue.S("人拉"), Kind = "pull", Unit = 75, Whole = true, Costs = 1, Level = 1, Pace = 1.3, Watts = 300 });
            n.Gifts.Add(new NatureGift { Id = "horse", Name = Tongue.S("马"), Kind = "pull", Unit = 600, Whole = true, Costs = .5, Level = 1, Pace = 1.6, Watts = 2400 });
            n.Gifts.Add(new NatureGift { Id = "stream", Name = Tongue.S("溪水"), Kind = "stream", Watts = 0, Level = 3, Fixed = true });
            n.Gifts.Add(new NatureGift { Id = "wind", Name = Tongue.S("风"), Kind = "wind", Watts = 40000, Level = 4, Often = .6 });
            // (An hour of a man gets some thirty kilograms of dry wood cut and carried, twenty-five of coal dug.)
            n.Gifts.Add(new NatureGift { Id = "wood", Name = Tongue.S("柴"), Kind = "burning", Level = 900, Unit = 15e6 / 3600, Costs = .033, Weighs = 3600 / 15e6 });
            n.Gifts.Add(new NatureGift { Id = "coal", Name = Tongue.S("煤"), Kind = "burning", Level = 1200, Unit = 29e6 / 3600, Costs = .04, Weighs = 3600 / 29e6 });
        }

        static NatureLaw Law(Nature n, string id, string name, string takes, string gives, double share, string[] of, double most, bool old = true)
        {
            var law = new NatureLaw { Id = id, Name = name, Takes = takes, Gives = gives, Share = share, Of = of, Most = most, Old = old };
            n.Laws.Add(law);
            return law;
        }

        /// <summary>What wheels, cranks and levers do, and the work at the end of them.</summary>
        public static void Handwork(Nature n)
        {
            NatureLaw l;
            l = Law(n, "crank", Tongue.S("曲柄"), "push", "turn", .9, Wooden, 40); l.Blows = true;
            l = Law(n, "cam", Tongue.S("凸轮"), "turn", "push", .85, Wooden, 40); l.Blows = true; l.Raises = 4;
            l = Law(n, "gear", Tongue.S("齿轮"), "turn", "turn", .85, Wooden, 30); l.Gears = true; l.Tight = .2;
            l = Law(n, "flywheel", Tongue.S("飞轮"), "turn", "turn", .97, new[] { "stone", "iron" }, 15, false); l.Evens = true; l.Sight = Tongue.S("转着的重轮子停不下来，一下一下的劲经它一过就匀了");
            l = Law(n, "lever", Tongue.S("杠杆"), "push", "push", .93, Wooden, 60); l.Gears = true;
            l = Law(n, "gin", Tongue.S("绞盘"), "pull", "turn", .8, Wooden, 4); l.GivesLevel = 3; l.Fixed = true;
            // Overshot: the wheel as high as the fall, going round at some three fifths of the speed it would throw the water off at.
            l = Law(n, "waterwheel", Tongue.S("水轮"), "stream", "turn", .62, Wooden, 2.5); l.Fixed = true; l.LevelBy = at => 26 / Math.Sqrt(Math.Max(.5, at.Level)); l.ShareBy = at => at.Level < 1 ? .25 : .62;
            // Sails: the wind's watts through the circle they sweep, so much of it caught; the frame and the tower by that circle.
            l = Law(n, "sails", Tongue.S("风帆"), "wind", "turn", .15, new[] { "wood" }, 1); l.Fixed = true; l.LevelBy = at => 60 * 2.2 * at.Level / (Math.PI * SailsWide(at)); l.MassBy = at => 14 * at.Watts / (.6 * Math.Pow(Math.Max(1, at.Level), 3));
            l.Minds = .5;
            l = Law(n, "sailcart", Tongue.S("挂帆"), "wind", "go", .12, new[] { "cloth" }, 1, false); l.MassBy = at => 1.5 * at.Watts / (.6 * Math.Pow(Math.Max(1, at.Level), 3)); l.Minds = 1; l.Shows = .3; l.Before = true; l.Often = .25; l.Sight = Tongue.S("风把一块布兜住，能推着架在轮子上的东西走");
            // The work.
            l = Law(n, "millstone", Tongue.S("磨盘"), "turn", "grind", .8, new[] { "stone" }, 5); l.Wants = 100; l.WantsEven = true;
            l = Law(n, "sawing", Tongue.S("锯"), "push", "saw", .7, Iron, 100); l.Wants = 120;
            l = Law(n, "hammer", Tongue.S("锤"), "push", "pound", .8, Wooden, 15); l.Wants = 60;
            l = Law(n, "pump", Tongue.S("泵"), "push", "pump", .7, new[] { "wood", "copper", "iron" }, 15); l.Wants = 15; l.Tight = .4;
            l = Law(n, "bellows", Tongue.S("风箱"), "push", "blast", .6, new[] { "wood" }, 30); l.Wants = 20;
            l = Law(n, "drum", Tongue.S("卷筒"), "turn", "hoist", .85, Wooden, 20); l.Wants = 15;
            l = Law(n, "shafts", Tongue.S("车辕"), "pull", "go", .95, new[] { "wood" }, 20);
            l = Law(n, "wheels", Tongue.S("轮子抓地"), "turn", "go", .7, Wooden, 25, false); l.Grips = true; l.Wants = 20; l.Minds = 1; l.Shows = .5; l.Sight = Tongue.S("轴自己转，轮子抓着地，车不用拉就往前走");
            // Blades turned in the air: a poor push, but one that needs no ground.
            l = Law(n, "paddles", Tongue.S("桨"), "turn", "go", .25, Wooden, 30, false); l.Wants = 200; l.Minds = 1; l.Shows = .3; l.Sight = Tongue.S("几片斜着的叶子转快了，会推着架子往前去，不用踩着地");
        }

        static double SailsWide(NatureAt at) => Math.Sqrt(at.Watts / (.6 * Math.Pow(Math.Max(1, at.Level), 3)) * 4 / Math.PI);

        /// <summary>What fire does: warms, boils, and what boiling can be made to do.</summary>
        public static void Heat(Nature n)
        {
            NatureLaw l;
            l = Law(n, "grate", Tongue.S("炉膛"), "burning", "heat", .5, new[] { "stone", "iron" }, 1000); l.Least = 30; l.LevelBy = at => at.Level; l.Tight = .2;
            l = Law(n, "hearth", Tongue.S("敞着烤火"), "heat", "warm", .6, new[] { "stone" }, 200); l.Needs = 60;
            // Twenty kilowatts through a square metre; the shell by what presses on it, riveted, half a metre round; its setting and water.
            l = Law(n, "boiler", Tongue.S("锅", "machine"), "heat", "steam", .6, Metal, 100); l.Needs = 200; l.Least = 15; l.Tight = .2; l.Minds = .5;
            l.MassBy = at => at.Watts / 20000 * (70 + at.Of.Density * (.003 + at.Chosen * 1e5 * .5 / (at.Of.Strength * 1e6)));
            l.Stands = at => at.Of.Strength * at.Fit * .25;
            l = Law(n, "still", Tongue.S("蒸煮"), "steam", "brew", .8, new[] { "copper", "wood" }, 500);
            // Pushed out by the steam and let off into the air: half of what heat between those two can give. A small one loses most of it
            // through its walls (a kilowatt: half).
            l = Law(n, "cylinder", Tongue.S("汽缸"), "steam", "push", .03, Metal, 10, false); l.Tight = .8; l.Blows = true; l.WantsValve = true; l.GivesLevel = 15; l.Least = 40; l.Shows = .6; l.Sight = Tongue.S("锅里的汽憋足了，能把塞住管子的塞子顶出去");
            l.ShareBy = at => Walls(at.Watts, .5 * (Boils(at.Level) - 100) / (Boils(at.Level) + 273)); var cylinder = l; l.MassBy = at => Sized(at, cylinder.ShareBy(at));
            // Drawn in as the steam in it turns back to water: works with no pressure at all, and cools itself each stroke.
            var c = Law(n, "condenser", Tongue.S("冷凝的缸"), "steam", "push", .05, Metal, 10, false); c.Tight = .8; c.Blows = true; c.WantsValve = true; c.GivesLevel = 12; c.Fixed = true; c.Least = 100; c.Shows = .3; c.Sight = Tongue.S("一筒汽忽然凉了，会把塞子往里吸，吸得很有劲");
            c.ShareBy = at => Walls(at.Watts, .05); c.MassBy = at => Sized(at, c.ShareBy(at));
            l = Law(n, "valve", Tongue.S("阀"), "steam", "steam", .97, Metal, 20000, false); l.Valves = true; l.Shows = .5; l.Sight = Tongue.S("一片活门顶开又落下，汽只往一头走，不用人开关");
        }

        /// <summary>What a fire makes of what is put in it (6.2): by weight, how hot, what comes out of a kilogram of the first.</summary>
        public static void Smelts(Nature n)
        {
            void S(string id, string name, string takes, double heat, string gives, double share, double shows, bool old = false) =>
                n.Smelts.Add(new NatureSmelt { Id = id, Name = name, Takes = NatureSmelt.Weights(takes), Heat = heat, Gives = gives, Share = share, Shows = shows, Old = old });
            S("charcoal", Tongue.S("烧炭"), "wood=1", 400, "charcoal", .2, 1, true);
            S("brick", Tongue.S("烧砖"), "clay=1", 850, "brick", .85, 1, true);
            S("pots", Tongue.S("烧陶"), "clay=1 wood=.5", 900, "ceramic", .85, 1, true);
            S("lime", Tongue.S("烧石灰"), "limestone=1", 900, "lime", .55, .8, true);
            S("salt", Tongue.S("煮盐"), "brine=1", 100, "salt", .03, 1, true);
            S("copper", Tongue.S("炼铜"), "copper_ore=1 charcoal=.5", 1100, "copper", .2, .5);
            S("tin", Tongue.S("炼锡"), "tin_ore=1 charcoal=.4", 900, "tin", .3, .5);
            S("lead", Tongue.S("炼铅"), "lead_ore=1 charcoal=.3", 800, "lead", .5, .6);
            S("bronze", Tongue.S("铜里掺锡"), "copper=1 tin=.12", 950, "bronze", 1.1, .3);
            S("iron", Tongue.S("炼铁"), "iron_ore=1 charcoal=1", 1150, "iron", .25, .3);
            S("castiron", Tongue.S("铁化成水"), "iron_ore=1 charcoal=1.2", 1400, "castiron", .5, .5);
            S("coke", Tongue.S("闷煤"), "coal=1", 600, "coke", .6, .4);
            S("castiron.coke", Tongue.S("用焦炭化铁"), "iron_ore=1 coke=1.2", 1400, "castiron", .5, .4);
            S("steel", Tongue.S("把铁烧成钢"), "iron=1 charcoal=.2", 1100, "steel", .9, .15);
            S("glass", Tongue.S("烧玻璃"), "sand=1 ash=.4", 1100, "glass", .8, .4);
        }

        static double Walls(double watts, double share) => share * watts * share / (watts * share + 1000);

        /// <summary>A quarter of a tonne of iron to a kilowatt.</summary>
        static double Sized(NatureAt at, double share) => .25 * at.Watts * share * (1 - .8 * (1 - at.Fit));
    }
}
