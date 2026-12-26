using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GenerationGame.Lua;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// The trade part of the life code (LifeTrade; Docs/SocialSim_Architecture_20261204.md 22): life.goods, life.make, life.trade,
    /// life.ship, life.larder. Goods are written before anything that names them, people and places before the trade that names them;
    /// a mistake fails the line it is on and says what there is.
    /// </summary>
    static class LifeTradeCode
    {
        static object Arg(object[] a, int i) => i < a.Length ? a[i] : null;

        static double Number(object value, string what)
        {
            switch (value)
            {
                case double d when !double.IsNaN(d) && !double.IsInfinity(d): return d;
                case long l: return l;
                default: throw new LuaSandbox.HostError(what + " must be a number");
            }
        }

        static string GoodsId(LifeTown town, string id, string what)
        {
            if (town.Goods.All(g => g.Id != id))
                throw new LuaSandbox.HostError($"{what}: no goods \"{id}\" (write life.goods first; goods: {string.Join(", ", town.Goods.Select(g => g.Id))})");
            return id;
        }

        static SortedDictionary<string, double> Pairs(LifeTown town, object value, string what)
        {
            var map = new SortedDictionary<string, double>(StringComparer.Ordinal);
            foreach (string part in (value as string ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = part.IndexOf('=');
                string id = part.Substring(0, eq);
                if (!double.TryParse(part.Substring(eq + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || v < 0)
                    throw new LuaSandbox.HostError($"{what}: {id} must be a number, 0 or more");
                map[GoodsId(town, id, what)] = v;
            }
            return map;
        }

        static List<string> List(LifeTown town, object value, string what) =>
            (value as string ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(id => GoodsId(town, id, what)).ToList();

        static string Person(LifeTown town, object value, string what)
        {
            string id = value as string ?? throw new LuaSandbox.HostError(what + ": who is the id of a person");
            if (town.Person(id) == null)
                throw new LuaSandbox.HostError($"{what}: no person \"{id}\" yet (write life.person first)");
            return id;
        }

        public static object Goods(LifeTown town, object[] a)
        {
            string id = Arg(a, 0) as string ?? throw new LuaSandbox.HostError(Tongue.S("life.goods needs an id: life.goods{ id = \"fish\", name = \"鱼\", price = 2 }"));
            if (town.Goods.Any(g => g.Id == id))
                throw new LuaSandbox.HostError($"life.goods: \"{id}\" is written twice");
            double price = Arg(a, 2) == null ? 1 : Number(Arg(a, 2), $"life.goods \"{id}\": price");
            if (price <= 0)
                throw new LuaSandbox.HostError($"life.goods \"{id}\": price is more than nothing (coins)");
            bool isFood = Arg(a, 3) is bool food && food, isFuel = Arg(a, 4) is bool fuel && fuel;
            if (isFood && isFuel)
                throw new LuaSandbox.HostError($"life.goods \"{id}\": something is eaten (food) or burnt (fuel), not both");
            var goods = new LifeGoods { Id = id, Name = Arg(a, 1) as string ?? id, Price = price, Food = isFood, Fuel = isFuel };
            // Its place in the world (LifeCarry): what it is carried in and how many that holds, what it is made of, how long it keeps.
            string size = Arg(a, 5) as string ?? "";
            if (size.Length > 0 && Array.IndexOf(LifeGoods.Sizes, size) < 0)
                throw new LuaSandbox.HostError($"life.goods \"{id}\": size is what one is carried in: {string.Join(", ", LifeGoods.Sizes)} (no \"{size}\")");
            goods.Size = size;
            if (Arg(a, 6) != null)
            {
                goods.Per = Number(Arg(a, 6), $"life.goods \"{id}\": per");
                if (goods.Per <= 0 || size.Length == 0)
                    throw new LuaSandbox.HostError($"life.goods \"{id}\": per is how many of it one {(size.Length > 0 ? size : "size")} holds, more than nothing (with a size)");
            }
            goods.Pack = Arg(a, 7) as string ?? LifeGoods.PackOf(size);
            goods.Made = Arg(a, 8) as string ?? "";
            if (Arg(a, 9) != null)
            {
                goods.Keeps = Number(Arg(a, 9), $"life.goods \"{id}\": keeps");
                if (goods.Keeps <= 0)
                    throw new LuaSandbox.HostError($"life.goods \"{id}\": keeps is how many days it keeps, more than nothing (leave it out: it keeps)");
            }
            goods.Wet = Arg(a, 10) as string ?? "";
            if (goods.Wet.Length > 0 && goods.Wet != "ruins")
                throw new LuaSandbox.HostError($"life.goods \"{id}\": wet is what the wet does to it: \"ruins\" (or leave it out)");
            goods.Shiny = Arg(a, 11) is bool shiny && shiny;
            // What it is good for (LifeUses): what does not read fails its line; the goods it names are looked at once all are written (Check).
            if (Arg(a, 12) is string does)
            {
                goods.Does = LifeUses.Read(Newtonsoft.Json.Linq.JToken.Parse(does) as Newtonsoft.Json.Linq.JObject, wrong => throw new LuaSandbox.HostError($"life.goods \"{id}\": does: {wrong}"));
                if (goods.Does.Food > 0)
                    goods.Food = true;
            }
            goods.Stuff = Arg(a, 13) as string ?? "";
            if (Arg(a, 14) != null)
                goods.Kilograms = Math.Max(1e-4, Number(Arg(a, 14), $"life.goods \"{id}\": kg"));
            town.Goods.Add(goods);
            return null;
        }

        public static object Make(LifeTown town, object[] a)
        {
            string who = Arg(a, 0) == null ? "" : Person(town, Arg(a, 0), "life.make");
            string kind = Arg(a, 1) as string ?? "";
            if (who.Length == 0 && kind.Length == 0 || who.Length > 0 && kind.Length > 0)
                throw new LuaSandbox.HostError("life.make: who (one person) or kind (everyone of a life.kind), one of them");
            if (kind.Length > 0 && town.Kind(kind) == null)
                throw new LuaSandbox.HostError($"life.make: no kind \"{kind}\" yet (write life.kind first)");
            string makes = GoodsId(town, Arg(a, 2) as string ?? "", "life.make: makes");
            double perHour = Number(Arg(a, 3), "life.make: per_hour");
            if (perHour <= 0)
                throw new LuaSandbox.HostError("life.make: per_hour is how many an hour of work makes, more than nothing");
            double rain = Arg(a, 5) == null ? 1 : Number(Arg(a, 5), "life.make: rain");
            var make = new LifeMake { Id = makes, Who = who, Kind = kind, Makes = makes, PerHour = perHour, Uses = Pairs(town, Arg(a, 4), "life.make: uses"), Rain = Math.Max(0, Math.Min(1, rain)) };
            // What more it needs (LifeCraft).
            if (Newtonsoft.Json.Linq.JToken.Parse(Arg(a, 6) as string ?? "{}") is Newtonsoft.Json.Linq.JObject more)
            {
                double Num(string key, double otherwise) => more[key] == null || more[key].Type == Newtonsoft.Json.Linq.JTokenType.Null ? otherwise
                    : more[key].Type == Newtonsoft.Json.Linq.JTokenType.Integer || more[key].Type == Newtonsoft.Json.Linq.JTokenType.Float ? Math.Max(0, (double)more[key]) : throw new LuaSandbox.HostError("life.make: " + key + " is a number");
                string Word(string key) => more[key]?.Type == Newtonsoft.Json.Linq.JTokenType.String ? ((string)more[key]).Trim() : "";
                make.Heat = Num("heat", 0);
                make.Hard = Math.Max(.25, Num("hard", 1));
                make.At = Word("at");
                make.Work = Word("work");
                if (make.Work.Length > 0 && Array.IndexOf(LifeMachineCode.Works, make.Work) < 0)
                    throw new LuaSandbox.HostError("life.make: work is the kind of work it is, that a machine may do: " + string.Join(", ", LifeMachineCode.Works) + $" (no \"{make.Work}\")");
                make.Tend = Math.Max(.01, Math.Min(1, Num("tend", .1)));
                make.Name = Word("name");
                make.Ground = Word("ground");
                if (make.Ground.Length > 0 && (!town.GroundsSaid.TryGetValue(make.Ground, out var ground) || ground["goods"]?.ToString() != makes))
                    throw new LuaSandbox.HostError($"life.make: ground is a life.ground of {makes} written before it (no \"{make.Ground}\")");
                if (Word("id").Length > 0)
                    make.Id = Word("id");
                if (more["needs"]?.Type == Newtonsoft.Json.Linq.JTokenType.String)
                    make.Needs.Add(Word("needs"));
                else if (more["needs"] is Newtonsoft.Json.Linq.JArray needs)
                    make.Needs.AddRange(needs.Select(n => n.ToString()));
            }
            town.Makes.Add(make);
            return null;
        }

        /// <summary>life.knows{ who, make, skill }: how well someone knows a craft (what the code has them at, they know full without it).</summary>
        public static object Skill(LifeTown town, object[] a)
        {
            string who = Person(town, Arg(a, 0), "life.knows");
            string make = Arg(a, 1) as string ?? throw new LuaSandbox.HostError($"life.knows \"{who}\": make is a way of making (life.make's goods or id), or mend.boat and the like");
            double skill = Arg(a, 2) == null ? 1 : Number(Arg(a, 2), $"life.knows \"{who}\": skill");
            if (skill < 0 || skill > 1)
                throw new LuaSandbox.HostError($"life.knows \"{who}\": skill is from 0 (nothing of it) to 1 (a good hand)");
            town.Skills.RemoveAll(s => s.Who == who && s.Make == make);
            town.Skills.Add(new LifeSkillCode { Who = who, Make = make, Skill = skill });
            return null;
        }

        /// <summary>How hot the fire of a place of this kind is, when the code does not say (degrees; 0: none of its own).</summary>
        public static double ForgeHeat(string kind)
        {
            switch (kind)
            {
                case "smithy": case "forge": case "foundry": return 1200;
                case "pottery": case "kiln": case "brickworks": case "glassworks": return 1000;
                default: return 0;
            }
        }

        // The hottest a place can be as the code has it (a hearth in a house: 700; whether it has one, the scene says).
        static double Hottest(LifePlace p) => p.Heat > 0 ? p.Heat : ForgeHeat(p.Kind) > 0 ? ForgeHeat(p.Kind) : p.Inside ? 700 : 0;

        /// <summary>What the makings and the uses name is all there ("" if so): things may be written after what needs them.</summary>
        public static string Check(LifeTown town)
        {
            bool Goods(string id) => town.Goods.Any(g => g.Id == id);
            string goods = string.Join(", ", town.Goods.Select(g => g.Id));
            foreach (var m in town.Makes)
            {
                foreach (string need in m.Needs)
                    if (!Goods(need) && !town.Things.Any(x => x.Id == need || x.Kind == need))
                        return $"life.make \"{m.Id}\": needs \"{need}\" is neither goods ({goods}) nor a life.thing's id or kind ({string.Join(", ", town.Things.Select(x => x.Id).Take(12))})";
                if (m.At.Length > 0 && town.Places.All(p => p.Id != m.At && p.Kind != m.At))
                    return $"life.make \"{m.Id}\": at \"{m.At}\" is neither a place nor a kind of place here";
                // Whoever the code has at it could never make one: said here, or nobody would know why nothing is made.
                var works = m.Heat <= 0 || m.Who.Length == 0 || m.At.Length > 0 ? null : town.Place(town.Person(m.Who)?.Work ?? "");
                if (works != null && Hottest(works) < m.Heat && town.Goods.All(g => !(g.Does?.Hot >= m.Heat)))
                    return $"life.make \"{m.Id}\": asks for a fire of {m.Heat:0} degrees, and \"{works.Id}\" where \"{m.Who}\" works has {(Hottest(works) > 0 ? Hottest(works).ToString("0") : "none")}: say how hot it gets there, life.place{{ id = \"{works.Id}\", heat = ... }}";
            }
            foreach (var s in town.Skills)
                if (town.Makes.All(m => m.Id != s.Make) && !s.Make.StartsWith("mend.", StringComparison.Ordinal))
                    return $"life.knows \"{s.Who}\": no way of making \"{s.Make}\" (there are {string.Join(", ", town.Makes.Select(m => m.Id).Distinct())}, and mend.<kind>)";
            foreach (var g in town.Goods.Where(g => g.Does != null))
            {
                foreach (string k in g.Does.Keeps.Keys.Concat(g.Does.Stuff.Keys))
                    if (!Goods(k))
                        return $"life.goods \"{g.Id}\": does names \"{k}\", which is no goods (there are {goods})";
                foreach (string k in g.Does.Faster.Keys)
                    if (!Goods(k) && town.Makes.All(m => m.Id != k))
                        return $"life.goods \"{g.Id}\": does.faster names \"{k}\", neither goods nor a way of making";
                if (g.Does.Carries.Length > 0 && town.VehicleAs(g.Does.Carries) == null)
                    return $"life.goods \"{g.Id}\": does.carries is like a kind of vehicle ({string.Join(", ", LifeVehicleKind.CommonIds)})";
            }
            return "";
        }

        public static object Trade(LifeTown town, object[] a)
        {
            string who = Person(town, Arg(a, 0), "life.trade");
            if (town.Trades.Any(x => x.Who == who))
                throw new LuaSandbox.HostError($"life.trade: \"{who}\" is written twice");
            if (town.Person(who).Work.Length == 0)
                throw new LuaSandbox.HostError($"life.trade \"{who}\": sells at their work, and has none (life.person work = ...)");
            var trade = new LifeTrade { Who = who, Sells = List(town, Arg(a, 1), "life.trade: sells"), Buys = List(town, Arg(a, 2), "life.trade: buys"), Keep = Pairs(town, Arg(a, 3), "life.trade: keep") };
            if (trade.Sells.Count == 0 && trade.Buys.Count == 0)
                throw new LuaSandbox.HostError($"life.trade \"{who}\": sells or buys something");
            town.Trades.Add(trade);
            return null;
        }

        public static object Ship(LifeTown town, object[] a)
        {
            if (town.Ship != null)
                throw new LuaSandbox.HostError("life.ship is written once");
            string at = Arg(a, 0) as string ?? "";
            if (town.Place(at) == null)
                throw new LuaSandbox.HostError($"life.ship: at is a place written before it (no \"{at}\")");
            var ship = new LifeShip { At = at, Sells = Pairs(town, Arg(a, 4), "life.ship: sells"), Buys = Pairs(town, Arg(a, 5), "life.ship: buys") };
            if (Arg(a, 1) != null)
                ship.Every = Math.Max(1, (int)Math.Round(Number(Arg(a, 1), "life.ship: every")));
            if (Arg(a, 2) != null)
                ship.From = Number(Arg(a, 2), "life.ship: from");
            if (Arg(a, 3) != null)
                ship.To = Number(Arg(a, 3), "life.ship: to");
            if (Arg(a, 6) is string by && by.Length > 0)
                ship.Vehicle = town.VehicleAs(by) != null ? by : throw new LuaSandbox.HostError($"life.ship: vehicle is one written before it (life.vehicle) or a common one ({string.Join(", ", LifeVehicleKind.CommonIds)})");
            if (ship.From < 0 || ship.To > 24 || ship.To <= ship.From)
                throw new LuaSandbox.HostError("life.ship: from and to are hours of the day, from before to");
            town.Ship = ship;
            return null;
        }

        public static object Larder(LifeTown town, object[] a)
        {
            string home = Arg(a, 0) as string ?? "";
            var place = town.Place(home);
            if (place == null || place.Kind != "home")
                throw new LuaSandbox.HostError($"life.larder: the first is a home written before it (no home \"{home}\")");
            town.Larders[home] = Pairs(town, Arg(a, 1), "life.larder");
            return null;
        }
    }
}
