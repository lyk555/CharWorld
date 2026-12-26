using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Lua;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// One thing with a name (life.thing; Docs/WorldPhysics_Plan_20261210.md 4.4): what it is (a boat, a tool one works with), whose,
    /// where it is kept, and who else works with it. Its owner and they cannot do their work while it is not good.
    /// </summary>
    public sealed class LifeNamedThing
    {
        public string Id = "", Kind = "", Name = "", Owner = "", At = "";
        public List<string> Users = new List<string>();
        /// <summary>A vehicle (its kind is one: LifeVehicleKind), not a plain boat or tool that only is good or broken.</summary>
        public bool Vehicle;
        /// <summary>A boat that goes out to fish: where its ground is (the scene's metres); null: it lies where it is kept.</summary>
        public double[] Sails;
        /// <summary>The object of the scene it is ("" by its id, or the nearest of its kind); where it stands when its place does not say, which way.</summary>
        public string Object = "";
        public double[] Point;
        public double Face;
        /// <summary>Put in by the god: not in the town's code.</summary>
        public bool OfTheWorld;
        /// <summary>The goods it was bought or made as, when it is one of something that came to be useful here (LifeUseful); "" else.</summary>
        public string Of = "";
        /// <summary>A machine (life.machine; LifeMachines): what drives it and its parts; null: none.</summary>
        public LifeMachineMade Machine;
        /// <summary>Of a machine somebody here made: who ("" the town had it).</summary>
        public string Maker = "";
        /// <summary>The kind every machine is (needs, mend).</summary>
        public const string MachineKind = "machine";

        /// <summary>The kinds of things there are: what one works with.</summary>
        public static readonly string[] Kinds = { "boat", "tool" };

        public LifeNamedThing Copy() => (LifeNamedThing)MemberwiseClone();

        public bool Used(string id) => Owner == id || Users.Contains(id);
    }

    /// <summary>Who mends a kind of thing (life.mend), in how many days, for how much.</summary>
    public sealed class LifeMend
    {
        public string Kind = "", By = "";
        public double Days = 1, Price;
    }

    /// <summary>A thing that is not good now: broken (since when, why), or being mended (by whom, till when).</summary>
    public sealed class LifeThingNow
    {
        public string State = "broken", Why = "", Mender = "";
        public double Since, Until;
    }

    /// <summary>The things part of the life code: life.thing, life.mend (people and places written before them).</summary>
    static class LifeThingCode
    {
        static object Arg(object[] a, int i) => i < a.Length ? a[i] : null;

        static string Person(LifeTown town, object value, string what)
        {
            string id = value as string ?? throw new LuaSandbox.HostError(what + " is the id of a person");
            if (town.Person(id) == null)
                throw new LuaSandbox.HostError($"{what}: no person \"{id}\" yet (write life.person first)");
            return id;
        }

        public static object Thing(LifeTown town, object[] a)
        {
            string id = Arg(a, 0) as string ?? throw new LuaSandbox.HostError(Tongue.S("life.thing needs an id: life.thing{ id = \"boat.hai\", kind = \"boat\", name = \"阿海的船\", owner = \"hai\", at = \"pier3\" }"));
            if (town.Things.Any(x => x.Id == id))
                throw new LuaSandbox.HostError($"life.thing: \"{id}\" is written twice");
            string kind = Arg(a, 1) as string ?? "";
            var extra = Newtonsoft.Json.Linq.JToken.Parse(Arg(a, 6) as string ?? "{}") as Newtonsoft.Json.Linq.JObject ?? new Newtonsoft.Json.Linq.JObject();
            bool vehicle = extra["vehicle"] != null || town.VehicleAs(kind) != null && Array.IndexOf(LifeNamedThing.Kinds, kind) < 0 || extra["sails"] != null;
            if (Array.IndexOf(LifeNamedThing.Kinds, kind) < 0 && town.VehicleAs(kind) == null)
                throw new LuaSandbox.HostError($"life.thing \"{id}\": kind is what it is: {string.Join(", ", LifeNamedThing.Kinds.Concat(LifeVehicleKind.CommonIds).Concat(town.VehiclesSaid.Keys).Distinct())} (no \"{kind}\")");
            string owner = Person(town, Arg(a, 3), $"life.thing \"{id}\": owner");
            string at = Arg(a, 4) as string ?? "";
            if (at.Length > 0 && town.Place(at) == null && town.Spot(at) == null)
                throw new LuaSandbox.HostError($"life.thing \"{id}\": at is a place or a spot written before it (no \"{at}\")");
            var users = (Arg(a, 5) as string ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(u => Person(town, u, $"life.thing \"{id}\": users")).ToList();
            double[] Three(string key) => extra[key] is Newtonsoft.Json.Linq.JArray p && p.Count >= 2 && p.All(x => x.Type == Newtonsoft.Json.Linq.JTokenType.Integer || x.Type == Newtonsoft.Json.Linq.JTokenType.Float)
                ? new[] { (double)p[0], (double)p[1], p.Count > 2 ? (double)p[2] : 0 } : null;
            town.TakeColours(extra, id);
            town.Things.Add(new LifeNamedThing
            {
                Id = id, Kind = kind, Name = Arg(a, 2) as string ?? id, Owner = owner, At = at, Users = users, Vehicle = vehicle, Sails = Three("sails"), Point = Three("point"), Object = extra["object"]?.ToString() ?? "",
                Face = extra["face"] != null && (extra["face"].Type == Newtonsoft.Json.Linq.JTokenType.Integer || extra["face"].Type == Newtonsoft.Json.Linq.JTokenType.Float) ? (double)extra["face"] : 0,
            });
            return null;
        }

        public static object Mend(LifeTown town, object[] a)
        {
            string kind = Arg(a, 0) as string ?? "";
            if (Array.IndexOf(LifeNamedThing.Kinds, kind) < 0 && kind != LifeNamedThing.MachineKind && town.VehicleAs(kind) == null)
                throw new LuaSandbox.HostError($"life.mend: kind is what is mended: {string.Join(", ", LifeNamedThing.Kinds)}, {LifeNamedThing.MachineKind} (no \"{kind}\")");
            if (town.Mends.Any(m => m.Kind == kind))
                throw new LuaSandbox.HostError($"life.mend: \"{kind}\" is written twice");
            string by = Person(town, Arg(a, 1), "life.mend: by");
            double days = Arg(a, 2) is double d ? d : Arg(a, 2) is long l ? l : 1;
            double price = Arg(a, 3) is double p ? p : Arg(a, 3) is long q ? q : 0;
            if (days <= 0 || price < 0)
                throw new LuaSandbox.HostError("life.mend: days is more than nothing, price nought or more");
            town.Mends.Add(new LifeMend { Kind = kind, By = by, Days = days, Price = price });
            return null;
        }
    }

    /// <summary>
    /// Things with a name (Docs/WorldPhysics_Plan_20261210.md 4.4; W1): a boat, a tool, good or not. Whoever works with one that is
    /// not good does not do their work (a fisher does not put out, a smith does not forge): they rest instead, and its owner takes it
    /// to whoever mends that kind (life.mend), pays what it costs (what they have not got is owed), and has it back good after the
    /// days. What breaks it: the god (a happening), a deed (the referee's break), and later the sea. A town without things is as it was.
    /// </summary>
    public sealed partial class LifeWorld
    {
        // The things that are not good, by id (those not here are good).
        readonly SortedDictionary<string, LifeThingNow> _things = new SortedDictionary<string, LifeThingNow>(StringComparer.Ordinal);

        /// <summary>A thing's state: "good", "broken", "mending".</summary>
        public string ThingState(string id) => _things.TryGetValue(id ?? "", out var now) ? now.State : "good";

        /// <summary>The thing of a name (null: none).</summary>
        public LifeNamedThing Thing(string id) => _town.Things.FirstOrDefault(x => x.Id == id);

        /// <summary>The thing someone works with that keeps them from their work (not good), or null.</summary>
        LifeNamedThing Idle(Resident r)
        {
            if (_things.Count == 0)
                return null;
            string id = r.State.Person.Id;
            // (A cart or a bicycle broken is no reason not to work: they go on foot; nor a machine: they work by hand.)
            return _town.Things.FirstOrDefault(x => x.Used(id) && _things.ContainsKey(x.Id) && x.Of.Length == 0 && x.Machine == null && (!x.Vehicle || x.Sails != null));
        }

        /// <summary>Someone's things that are not good, in words, for the minds ("" none; all of them with `all`): 阿海的船，坏了，还没修.</summary>
        public string ThingsWords(string id, bool all = false) =>
            string.Join(Tongue.S("；"), _town.Things.Where(x => x.Used(id) && (all || _things.ContainsKey(x.Id))).Select(x => Tongue.F($"{x.Name}，{ThingWords(x)}")));

        string ThingWords(LifeNamedThing x)
        {
            if (!_things.TryGetValue(x.Id, out var now))
                return x.Machine != null ? MachineWords(x) : Tongue.S("好好的");
            if (now.State == "mending")
            {
                int days = DayOf(now.Until) - DayOf(Now);
                return Tongue.F($"坏了{(now.Why.Length > 0 ? Tongue.F($"（{now.Why}）") : "")}，在{Name(now.Mender)}那儿修，{(days <= 0 ? Tongue.S("今天") : days == 1 ? Tongue.S("明天") : Tongue.F($"{days} 天后"))}修好");
            }
            return Tongue.F($"坏了{(now.Why.Length > 0 ? Tongue.F($"（{now.Why}）") : "")}，还没修");
        }

        /// <summary>A thing breaks now (the god, a deed, the sea): its owner and users stop work at their next turn. Why not, or "".</summary>
        public string Break(string id, string why, double t)
        {
            var thing = Thing(id);
            if (thing == null)
                return "no thing \"" + id + "\"";
            if (_things.TryGetValue(id, out var was) && was.State == "broken")
                return "";
            _things[id] = new LifeThingNow { State = "broken", Since = t, Why = why ?? "" };
            Note(t, Tongue.F($"{thing.Name}坏了{(string.IsNullOrEmpty(why) ? "" : Tongue.F($"（{why}）"))}"));
            Comes("broke", () => new Newtonsoft.Json.Linq.JObject { ["thing"] = thing.Id, ["who"] = thing.Owner });
            foreach (string who in new[] { thing.Owner }.Concat(thing.Users))
                if (_byId.TryGetValue(who, out var r) && !r.Gone && r.State.Doing == "work" && !r.State.Walking && r.Next > t + Minute)
                    Queue(r, t + Minute);
            Spread("thing", thing.Owner, Tongue.F($"{thing.Name}坏了{(string.IsNullOrEmpty(why) ? "" : Tongue.F($"，{why}"))}。"), "", t, .4);
            return "";
        }

        /// <summary>A thing is good again now (the god, a deed).</summary>
        public string MendNow(string id, double t)
        {
            var thing = Thing(id);
            if (thing == null)
                return "no thing \"" + id + "\"";
            if (_things.Remove(id))
                Note(t, Tongue.F($"{thing.Name}修好了"));
            return "";
        }

        // A line of the day's things in the town log.
        void Note(double t, string text)
        {
            var day = GoodsDay(t);
            day.Things.Add(LifeLog.Clock(t) + " " + text);
        }

        /// <summary>
        /// Their habit has them at work and what they work with is not good (Choose): the owner of a broken one with someone to mend
        /// it, in the day, off to them with it (or at it themselves, when it is theirs to mend); else no work: the habit's time at home
        /// (returns null, and `habit` is that).
        /// </summary>
        Choice? Unable(Resident r, double t, ref Choice habit)
        {
            var thing = Idle(r);
            if (thing == null)
                return BrokenRide(r, t);
            var p = r.State.Person;
            var now = _things[thing.Id];
            var rule = MenderOf(thing);
            double hour = HourOf(t);
            // Theirs to mend themselves (a smith's own anvil): at their work, mending it (unpaid: Idle), the days it takes.
            if (rule != null && rule.By == p.Id && thing.Owner == p.Id)
            {
                if (now.State == "broken")
                    StartMending(thing, rule, r, r, t, 0);
                return null;
            }
            if (now.State == "broken" && thing.Owner == p.Id && rule != null && _byId.TryGetValue(rule.By, out var mender) && !mender.Gone && hour >= 7 && hour < 18
                && _town.Place(mender.State.Person.Work) is LifePlace shop)
                return new Choice { Place = shop, Doing = "mend", Why = LifeWhy.Repair, Until = t + 40 * Minute, Score = 2 };
            if (p.Home.Length > 0 && _town.Place(HomeOf(p)) is LifePlace home)
                habit = new Choice { Place = home, Doing = "rest", Why = LifeWhy.Repair, Until = habit.Until, Score = habit.Score };
            return null;
        }

        // A cart or a car of theirs broken (tipped over, wrecked): it keeps nobody from work, but in the day, with someone to mend it, they
        // see to it on the way (once it is with the mender, as any other thing).
        Choice? BrokenRide(Resident r, double t)
        {
            var p = r.State.Person;
            double hour = HourOf(t);
            if (hour < 7 || hour >= 18)
                return null;
            var cart = _town.Things.FirstOrDefault(x => (x.Vehicle && x.Sails == null || x.Of.Length > 0 || x.Machine != null) && x.Owner == p.Id && ThingState(x.Id) == "broken" && (x.Of.Length == 0 || MenderOf(x) != null));
            var rule = MenderOf(cart);
            if (rule == null || !_byId.TryGetValue(rule.By, out var mender) || mender.Gone)
                return null;
            if (rule.By == p.Id)
            {
                StartMending(cart, rule, r, r, t, 0);
                return null;
            }
            return _town.Place(mender.State.Person.Work) is LifePlace shop ? new Choice { Place = shop, Doing = "mend", Why = LifeWhy.Repair, Until = t + 40 * Minute, Score = 2 } : (Choice?)null;
        }

        /// <summary>Come to the mender with a broken thing (ArriveAt): with the mender there, it is left with them and paid for.</summary>
        void BringToMend(Resident r, double t)
        {
            if (r.State.Doing != "mend" || _things.Count == 0)
                return;
            var p = r.State.Person;
            var thing = _town.Things.FirstOrDefault(x => x.Owner == p.Id && ThingState(x.Id) == "broken" && (x.Of.Length == 0 && x.Machine == null || MenderOf(x)?.By is string by && by != p.Id));
            var rule = MenderOf(thing);
            if (rule == null || !_byId.TryGetValue(rule.By, out var mender) || mender.Gone)
                return;
            // The mender at their work (or anywhere here) and awake: left with them.
            if (!mender.Present || mender.State.Place != r.State.Place || mender.State.Doing == "sleep")
                return;
            StartMending(thing, rule, r, mender, t, rule.Price);
        }

        void StartMending(LifeNamedThing thing, LifeMend rule, Resident owner, Resident mender, double t, double price)
        {
            double paid = Math.Max(0, Math.Min(price, owner.State.Money));
            owner.State.Money -= paid;
            mender.State.Money += paid;
            string owed = "";
            if (price - paid > .05)
            {
                var debt = Debt(owner.State.Person.Id, mender.State.Person.Id);
                if (debt == null)
                    _debts.Add(debt = new LifeDebt { Debtor = owner.State.Person.Id, Creditor = mender.State.Person.Id, Since = t, Why = Tongue.F($"修{thing.Name}的钱") });
                debt.Amount += price - paid;
                owed = Tongue.F($"，欠 {price - paid:0} 文");
            }
            var now = _things[thing.Id];
            now.State = "mending";
            now.Mender = mender.State.Person.Id;
            now.Until = t + rule.Days * Day;
            Learn(mender, thing.Of.Length > 0 ? _town.Makes.FirstOrDefault(m => m.Makes == thing.Of)?.Id ?? "mend.tool" : "mend." + (thing.Machine != null ? LifeNamedThing.MachineKind : thing.Kind), 8 * rule.Days, t);
            // Its name without its owner's (阿海的船: 船), said by its owner.
            string mine = Tongue.F($"{Name(owner.State.Person.Id)}的");
            string what = thing.Name.StartsWith(mine, StringComparison.Ordinal) && thing.Name.Length > mine.Length ? thing.Name.Substring(mine.Length).TrimStart() : thing.Name;
            Note(t, owner == mender ? Tongue.F($"{Name(owner.State.Person.Id)}自己修{what}，{rule.Days:0.#} 天")
                : thing.Machine != null ? Tongue.F($"{Name(owner.State.Person.Id)}请{Name(mender.State.Person.Id)}来修{what}，付了 {paid:0} 文{owed}，{rule.Days:0.#} 天")
                : Tongue.F($"{Name(owner.State.Person.Id)}把{what}交给{Name(mender.State.Person.Id)}修，付了 {paid:0} 文{owed}，{rule.Days:0.#} 天"));
        }

        /// <summary>What is being mended is done when its days are up (Advance, before each thing that happens).</summary>
        void MendUpTo(double t)
        {
            if (_things.Count == 0)
                return;
            foreach (var kv in _things.Where(kv => kv.Value.State == "mending" && kv.Value.Until <= t).ToList())
            {
                _things.Remove(kv.Key);
                var thing = Thing(kv.Key);
                if (thing == null)
                    continue;
                var day = GoodsDay(kv.Value.Until);
                day.Things.Add(Tongue.F($"{LifeLog.Clock(kv.Value.Until)} {thing.Name}修好了"));
            }
        }
    }
}
