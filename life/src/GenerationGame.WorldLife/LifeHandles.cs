using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GenerationGame.Lua;
using GenerationGame.Text;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// What a kind of thing one could pick up is like (Docs/HandledThings_Plan_20261222.md 6): the program knows five ways of holding
    /// it (in a hand, in both arms, on a shoulder, dragged, or not at all) and a few uses it carries out itself; the rest of what may be
    /// done with a thing is the judge's to say then. Open like the vehicles: the common ones, over them the town's code's (life.handle),
    /// over that the god's (rules.json). A use is not what a thing is but what someone does with it, so the same crate is sat on, kept
    /// goods in, carried and broken up for the fire.
    /// </summary>
    public sealed class LifeHandleKind
    {
        public string Id = "", Name = "";
        /// <summary>hand, arms, shoulder, drag, none.</summary>
        public string Hold = "hand";
        /// <summary>Kilograms, as it stands empty.</summary>
        public double Weight = 1;
        /// <summary>What may be done with it, in the program's words (Uses) or any other (the judge's then).</summary>
        public List<string> Uses = new List<string>();
        /// <summary>What it is made of (wood, clay, metal, glass, cloth, straw, stone, leather).</summary>
        public string Matter = "wood";

        public static readonly string[] Holds = { "hand", "arms", "shoulder", "drag", "none" };

        /// <summary>
        /// What the program does itself: carry it about (take, put), hand it over (give), throw it; drink or eat from it (what was bought
        /// in it); sit or stand on it; keep goods in it; break it (smash), break it up for the fire (firewood); fill it with water and
        /// throw the water on a fire (fill, douse).
        /// </summary>
        public static readonly string[] Known = { "take", "put", "give", "throw", "drink", "eat", "sit", "stand", "keep", "smash", "firewood", "fill", "douse" };

        /// <summary>Whether a fall or a blow breaks it (it is clay or glass).</summary>
        public bool Breaks => Matter == "clay" || Matter == "glass" || Uses.Contains("smash");

        LifeHandleKind Copy()
        {
            var c = (LifeHandleKind)MemberwiseClone();
            c.Uses = new List<string>(Uses);
            return c;
        }

        public static IEnumerable<string> Fields => new[] { "id", "like", "name", "hold", "weight", "uses", "matter" };

        /// <summary>What is said over what it is; a FormatException, saying what there is, at what does not read.</summary>
        public LifeHandleKind With(JObject said, List<string> notes = null)
        {
            var k = Copy();
            string Word(JToken v, string key) => v.Type == JTokenType.String ? ((string)v).Trim() : throw new FormatException(key + " is words (a string)");
            foreach (var p in said.Properties())
            {
                var v = p.Value;
                if (p.Name == "id" || p.Name == "like" || v.Type == JTokenType.Null)
                    continue;
                switch (p.Name)
                {
                    case "name": k.Name = Word(v, "name"); break;
                    case "matter": k.Matter = Word(v, "matter"); break;
                    case "hold":
                        k.Hold = Array.IndexOf(Holds, Word(v, "hold")) >= 0 ? Word(v, "hold") : throw new FormatException("hold is one of " + string.Join(", ", Holds));
                        break;
                    case "weight":
                        if (v.Type != JTokenType.Integer && v.Type != JTokenType.Float)
                            throw new FormatException("weight is kilograms, a number");
                        double held = Math.Max(.01, Math.Min(5000, (double)v));
                        if (held != (double)v)
                            notes?.Add($"{Id}: weight {((double)v).ToString("0.###", CultureInfo.InvariantCulture)} held to {held.ToString("0.###", CultureInfo.InvariantCulture)}");
                        k.Weight = held;
                        break;
                    case "uses":
                        if (!(v is JArray uses) || uses.Any(u => u.Type != JTokenType.String))
                            throw new FormatException("uses is a list of words: { 'take', 'drink', 'smash' }");
                        k.Uses = uses.Select(u => ((string)u).Trim()).Where(u => u.Length > 0).Distinct().ToList();
                        break;
                    default:
                        throw new FormatException($"no such field \"{p.Name}\"; there are {string.Join(", ", Fields)}");
                }
            }
            if (k.Name.Length == 0)
                k.Name = k.Id;
            return k;
        }

        public JObject Json() => new JObject
        {
            ["id"] = Id, ["name"] = Name, ["hold"] = Hold, ["weight"] = Math.Round(Weight, 3), ["matter"] = Matter, ["uses"] = new JArray(Uses),
        };

        static readonly Dictionary<string, LifeHandleKind> Table = new Dictionary<string, LifeHandleKind>(StringComparer.Ordinal);
        static readonly List<string> Order = new List<string>();

        static void Common(string id, string name, string hold, double weight, string matter, string uses)
        {
            Table[id] = new LifeHandleKind { Id = id, Name = name, Hold = hold, Weight = weight, Matter = matter, Uses = uses.Split(' ').ToList() };
            Order.Add(id);
        }

        static LifeHandleKind()
        {
            Common("mug", Tongue.S("酒杯"), "hand", .3, "wood", "take put give throw drink");
            Common("cup", Tongue.S("杯子"), "hand", .2, "clay", "take put give throw drink smash");
            Common("bowl", Tongue.S("碗"), "hand", .3, "clay", "take put give throw eat smash");
            Common("plate", Tongue.S("盘子"), "hand", .4, "clay", "take put give throw eat smash");
            Common("bottle", Tongue.S("瓶子"), "hand", .6, "glass", "take put give throw drink smash");
            Common("jug", Tongue.S("陶罐"), "hand", 1.2, "clay", "take put give throw drink fill douse smash");
            Common("pot", Tongue.S("锅"), "hand", 2, "metal", "take put give throw fill douse");
            Common("basket", Tongue.S("篮子"), "arms", 1, "straw", "take put give throw keep");
            Common("bucket", Tongue.S("水桶"), "hand", 1.5, "wood", "take put give throw fill douse sit");
            Common("crate", Tongue.S("木箱"), "arms", 12, "wood", "take put give sit stand keep firewood");
            Common("barrel", Tongue.S("木桶"), "drag", 30, "wood", "take put sit stand keep firewood");
            Common("sack", Tongue.S("麻袋"), "shoulder", 25, "cloth", "take put give throw sit keep");
            Common("stool", Tongue.S("凳子"), "hand", 3, "wood", "take put give throw sit stand smash firewood");
            Common("chair", Tongue.S("椅子"), "arms", 6, "wood", "take put give sit stand smash firewood");
            Common("bench", Tongue.S("长凳"), "drag", 15, "wood", "take put sit stand firewood");
            Common("lamp", Tongue.S("灯"), "hand", 1, "metal", "take put give throw");
            Common("tool", Tongue.S("工具"), "hand", 1.5, "metal", "take put give throw");
            Common("book", Tongue.S("书"), "hand", .6, "cloth", "take put give throw");
            Common("box", Tongue.S("盒子"), "hand", 1.5, "wood", "take put give throw keep");
        }

        public static IReadOnlyList<string> CommonIds => Order;

        public static LifeHandleKind CommonOf(string id) => Table.TryGetValue(id ?? "", out var k) ? k : null;

        /// <summary>A kind as a world has it: the common one (or the one it is said to be like), with what the town's code and then the god say.</summary>
        public static LifeHandleKind Made(string id, IEnumerable<JObject> said, Func<string, LifeHandleKind> other = null, List<string> notes = null)
        {
            var words = said.Where(o => o != null).ToList();
            string like = words.Select(o => o["like"]?.Type == JTokenType.String ? ((string)o["like"]).Trim() : "").LastOrDefault(x => x.Length > 0) ?? "";
            var from = CommonOf(id);
            if (like.Length > 0 && like != id)
                from = other?.Invoke(like) ?? CommonOf(like) ?? throw new FormatException($"like \"{like}\": there is no such thing; there are {string.Join(", ", Order)}");
            if (from == null)
                from = new LifeHandleKind { Uses = new List<string> { "take", "put", "give" } };
            var made = from.Copy();
            if (made.Id != id)
            {
                made.Id = id;
                made.Name = id;
            }
            foreach (var o in words)
                made = made.With(o, notes);
            return made;
        }
    }

    /// <summary>
    /// A thing of the scene that was moved from where it was built (Docs/HandledThings_Plan_20261222.md 7.1): which (the scene's answer's
    /// id), what kind, who holds it now, or where it was put (the scene's frame, metres, degrees; the place it is in); broken. What was
    /// never moved is not here: the scene's code has it where it was built.
    /// </summary>
    public sealed class LifeMovedThing
    {
        public string Id = "", Kind = "";
        /// <summary>Whoever has it in hand ("" nobody).</summary>
        public string Holder = "";
        /// <summary>Where it was put (when nobody holds it), and the place that is in ("" out in the town).</summary>
        public double X, Y, Z, Face;
        public string Place = "";
        public bool Broken;
        /// <summary>When it was last put down or broken (game seconds); who saw the player take it up in its own place ("" nobody).</summary>
        public double Since;
        public string SeenBy = "";
    }

    /// <summary>A thing the scene's code built (what its eye said of it, given by whoever shows the scene): where it was built, whose place it is in.</summary>
    public sealed class LifeSceneThing
    {
        public string Id = "", Kind = "", Object = "";
        public double X, Y, Z;
    }

    public sealed partial class LifeTown
    {
        public SortedDictionary<string, JObject> HandlesSaid = new SortedDictionary<string, JObject>(StringComparer.Ordinal);

        /// <summary>
        /// What the scene's eye said of kinds of things no table has (like = one that is, name = what it is called), set by whoever
        /// shows the scene; under what the town's code and the god say.
        /// </summary>
        public SortedDictionary<string, JObject> HandlesSeen = new SortedDictionary<string, JObject>(StringComparer.Ordinal);

        /// <summary>A kind of thing as this town has it, with what its rules say of it (never null: a kind nobody wrote is taken, put and given).</summary>
        public LifeHandleKind HandleAs(string id)
        {
            id = id ?? "";
            HandlesSeen.TryGetValue(id, out var seen);
            HandlesSaid.TryGetValue(id, out var code);
            var rules = Rules.Handles.TryGetValue(id, out var said) ? said : null;
            return LifeHandleKind.Made(id, new[] { seen, code, rules }, other => other == id ? null : HandleAs(other));
        }
    }

    public sealed partial class LifeWorld
    {
        /// <summary>The scene's things moved from where they were built, by their ids (what the scene's code says of them stays as it is).</summary>
        public SortedDictionary<string, LifeMovedThing> Moved = new SortedDictionary<string, LifeMovedThing>(StringComparer.Ordinal);

        /// <summary>The scene's things as its code built them (set by whoever shows the scene; not kept: the scene says them again).</summary>
        [LifeNotSaved] public List<LifeSceneThing> SceneThings = new List<LifeSceneThing>();
        [LifeNotSaved] Dictionary<string, LifeSceneThing> _sceneThings = new Dictionary<string, LifeSceneThing>(StringComparer.Ordinal);

        /// <summary>The day things were last tidied away (H5: each morning their places' people put back what was moved).</summary>
        int _tidiedDay = -1;

        public void TakeSceneThings(IEnumerable<LifeSceneThing> things)
        {
            SceneThings = things.ToList();
            _sceneThings = SceneThings.GroupBy(t => t.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        }

        /// <summary>The place a thing of the scene belongs to (the one in the building it was built into, a keeper's first), or null.</summary>
        public LifePlace HomeOf(string id) =>
            _sceneThings.TryGetValue(id ?? "", out var t) ? PlacesIn(t.Object).OrderByDescending(p => p.Keeper.Length > 0).FirstOrDefault() : null;

        // Who sees to a place's things: its keeper, else whoever lives there.
        Resident CaretakerOf(LifePlace place)
        {
            if (place == null)
                return null;
            if (place.Keeper.Length > 0 && _byId.TryGetValue(place.Keeper, out var keeper) && !keeper.Gone)
                return keeper;
            return _people.FirstOrDefault(r => !r.Gone && r.State.Person.Home == place.Id);
        }

        /// <summary>
        /// Each morning at half past seven, each place's keeper (or whoever lives there) puts back the things of theirs that were moved
        /// and lie elsewhere, and gets new for what was broken two days or more ago: as the scene's code built them again. Nothing is
        /// done in a world where nothing was moved.
        /// </summary>
        void TidyUpTo(double t)
        {
            if (_sceneThings.Count == 0)
                return;
            int day = DayOf(t);
            if (day <= _tidiedDay || t < day * Day + 7.5 * Hour)
                return;
            // (Tidied this morning even with nothing out of place: what is moved later in the day waits for the next.)
            _tidiedDay = day;
            if (Moved.Count == 0)
                return;
            foreach (var m in Moved.Values.ToList())
            {
                if (m.Holder.Length > 0 || Alight(m.Id))
                    continue;
                var home = HomeOf(m.Id);
                var who = CaretakerOf(home);
                // (Nothing is put back into a house on fire, or one burnt past living in.)
                if (who == null || OnFire(home) || home.Building.Length > 0 && Unlivable(home.Building))
                    continue;
                var kind = Town.HandleAs(m.Kind);
                string place = home.Name.Length > 0 ? home.Name : home.Id;
                if (m.Broken)
                {
                    if (t - m.Since < 2 * Day)
                        continue;
                    Moved.Remove(m.Id);
                    Note(t, Tongue.F($"{Name(who.State.Person.Id)}给{place}添了一个新的{kind.Name}"));
                    continue;
                }
                // (Put somewhere in its own place: let be.)
                if (m.Place == home.Id)
                    continue;
                Moved.Remove(m.Id);
                Note(t, Tongue.F($"{Name(who.State.Person.Id)}把{kind.Name}收回了{place}"));
            }
        }

        /// <summary>
        /// The referee's `thing` (H5): what someone does with a thing of the scene (what: its id, or a kind or its name, the one of the
        /// place it is done in; text: take, give (to someone, `to`), put (in a place, `to`; empty: here), return (where it was built),
        /// break). What was wrong, or "".
        /// </summary>
        string ThingDone(LifeOp op, Resident who, Resident to, string place, double t)
        {
            string what = (op.What ?? "").Trim(), verb = (op.Text ?? "").Trim().ToLowerInvariant();
            var thing = SceneThingOf(what, place);
            if (thing == null)
                return $"no thing \"{what}\" here";
            string id = PersonOf(who);
            switch (verb)
            {
                case "take":
                    return TakeThing(id, thing.Id, thing.Kind, out string why) ? "" : why;
                case "give":
                    if (to == null)
                        return "give it to whom?";
                    if (!TakeThing(id, thing.Id, thing.Kind, out why))
                        return why;
                    return GiveThing(id, PersonOf(to), thing.Id) ? "" : "their hands are full";
                case "put":
                {
                    var at = _town.Place(string.IsNullOrEmpty(op.To) ? place : op.To);
                    if (at == null)
                        return "no place \"" + op.To + "\"";
                    if (!TakeThing(id, thing.Id, thing.Kind, out why))
                        return why;
                    PutThing(id, thing.Id, at.At[0], at.At[1], at.At[2], 0, at.Id);
                    return "";
                }
                case "return":
                    Moved.Remove(thing.Id);
                    return "";
                case "break":
                    BreakThing(thing.Id, thing.Kind, id, thing.X, thing.Y, thing.Z, place);
                    return "";
                default:
                    return "text is one of take, give, put, return, break";
            }
        }

        // The thing of the scene a word names: its id, or its kind or name, the one of the place it is done in.
        LifeSceneThing SceneThingOf(string what, string place)
        {
            if (_sceneThings.TryGetValue(what, out var named))
                return named;
            string kind = LifeHandleKind.CommonIds.Concat(_town.HandlesSaid.Keys).Concat(_town.HandlesSeen.Keys).FirstOrDefault(k => k == what || Town.HandleAs(k).Name == what) ?? what;
            bool Free(LifeSceneThing x) => !Moved.TryGetValue(x.Id, out var m) || m.Holder.Length == 0 && !m.Broken;
            return SceneThings.Where(x => x.Kind == kind && Free(x) && HomeOf(x.Id)?.Id == place).OrderBy(x => Moved.ContainsKey(x.Id)).FirstOrDefault()
                   ?? SceneThings.Where(x => x.Kind == kind && Free(x) && Moved.TryGetValue(x.Id, out var m) && m.Place == place).FirstOrDefault();
        }

        static string PersonOf(Resident r) => r.State.Person.Id;

        /// <summary>The scene's things the referee may name (their kinds and names, how many of each where it is done).</summary>
        public string ThingsAt(string place)
        {
            var here = SceneThings.Where(x => HomeOf(x.Id)?.Id == place).GroupBy(x => x.Kind).Select(g => $"{g.Key} {Town.HandleAs(g.Key).Name} {g.Count()}").ToList();
            return string.Join(Tongue.S("、"), here);
        }

        // Whoever sees to a thing's place, there and awake when the player takes it up, or "".
        string WatchedBy(string id)
        {
            var home = HomeOf(id);
            var keeper = CaretakerOf(home);
            return keeper != null && keeper.State.Place == home.Id && !keeper.State.Walking && keeper.State.Doing != "sleep" ? keeper.State.Person.Id : "";
        }

        // A thing taken up under its keeper's eyes is put down out of its place: they saw it go, and think the less of the player for it.
        void SeenGone(LifeMovedThing m, double t)
        {
            var home = HomeOf(m.Id);
            if (m.SeenBy.Length == 0 || home == null || m.Place == home.Id || !_byId.TryGetValue(m.SeenBy, out var keeper))
                return;
            Remember(keeper, "took", PlayerId, home.Id, -.15, t);
            Note(t, Tongue.F($"{Name(m.SeenBy)}看见{PlayerName}拿走了{(home.Name.Length > 0 ? home.Name : home.Id)}的{Town.HandleAs(m.Kind).Name}"));
            m.SeenBy = "";
        }

        /// <summary>What someone holds now, or null.</summary>
        public LifeMovedThing HeldBy(string who) => Moved.Values.FirstOrDefault(m => m.Holder == who);

        /// <summary>
        /// Someone takes a thing in hand (the scene's id and kind): false when they hold something already, it is broken, someone else has
        /// it, or it is too heavy for them to lift. Why not, in words, otherwise "".
        /// </summary>
        public bool TakeThing(string who, string id, string kind, out string why)
        {
            if (!MayTake(who, id, kind, out why))
                return false;
            Moved.TryGetValue(id, out var m);
            bool built = m == null;
            if (m == null)
                Moved[id] = m = new LifeMovedThing { Id = id, Kind = kind };
            // Taken up by the player from where it was built, its keeper by: they see it.
            if (who == PlayerId && built && _sceneThings.ContainsKey(id))
                m.SeenBy = WatchedBy(id);
            m.Holder = who;
            return true;
        }

        /// <summary>Whether someone may take a thing in hand now (TakeThing), and why not in words.</summary>
        public bool MayTake(string who, string id, string kind, out string why)
        {
            why = "";
            Moved.TryGetValue(id, out var m);
            if (HeldBy(who) is LifeMovedThing held && held.Id != id)
                why = "hands full";
            else if (m != null && m.Holder.Length > 0 && m.Holder != who)
                why = "someone has it";
            else if (m != null && m.Broken)
                why = "broken";
            else if (Town.HandleAs(kind).Hold == "none")
                why = "too heavy";
            return why.Length == 0;
        }

        /// <summary>Whoever holds a thing puts it down there (the scene's frame; in a place or "" out in the town); false when they do not hold it.</summary>
        public bool PutThing(string who, string id, double x, double y, double z, double face, string place)
        {
            if (!Moved.TryGetValue(id, out var m) || m.Holder != who)
                return false;
            m.Holder = "";
            m.X = x;
            m.Y = y;
            m.Z = z;
            m.Face = face;
            m.Place = place ?? "";
            m.Since = Now;
            // Carried out of a place whose keeper saw it taken up (H5).
            SeenGone(m, Now);
            return true;
        }

        /// <summary>Hands a thing over (it is then the other's to hold): false when the one giving does not hold it or the other's hands are full.</summary>
        public bool GiveThing(string from, string to, string id)
        {
            if (!Moved.TryGetValue(id, out var m) || m.Holder != from || HeldBy(to) != null || StateOf(to) == null)
                return false;
            m.Holder = to;
            var kind = Town.HandleAs(m.Kind);
            Note(Now, Tongue.F($"{Name(from)}把{kind.Name}递给了{Name(to)}"));
            return true;
        }

        /// <summary>A thing breaks (thrown down, dropped, smashed): it lies where it is, broken, and nobody holds it.</summary>
        public void BreakThing(string id, string kind, string who, double x, double y, double z, string place)
        {
            if (!Moved.TryGetValue(id, out var m))
                Moved[id] = m = new LifeMovedThing { Id = id, Kind = kind };
            m.Holder = "";
            m.Broken = true;
            m.Since = Now;
            m.X = x;
            m.Y = y;
            m.Z = z;
            m.Place = place ?? "";
            Note(Now, who.Length > 0 ? Tongue.F($"{Name(who)}摔碎了{Town.HandleAs(kind).Name}") : Tongue.F($"{Town.HandleAs(kind).Name}碎了"));
        }

        // ── given the world by the player: kept as deeds, so the world lived again from the start does them again ──

        /// <summary>
        /// takething: who = the thing's id, detail = its kind. putthing: who = the id, detail = "x,y,z,face,place". givething: who = to
        /// whom, detail = the id. breakthing: who = the id, detail = "kind,x,y,z,place".
        /// </summary>
        public const string TakeThingDeed = "takething", PutThingDeed = "putthing", GiveThingDeed = "givething", BreakThingDeed = "breakthing";

        /// <summary>usething: who = the thing's id, detail = "use,kind,x,y,z,place": smash, firewood, drink, eat, or a use the program does not know.</summary>
        public const string UseThingDeed = "usething";

        public static bool HandDeed(string kind) => kind == TakeThingDeed || kind == PutThingDeed || kind == GiveThingDeed || kind == BreakThingDeed || kind == UseThingDeed;

        static double[] Numbers(IEnumerable<string> parts) =>
            parts.Select(p => double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out double x) ? x : 0).ToArray();

        bool PlayerHandles(LifeDeed deed, double t)
        {
            switch (deed.Kind)
            {
                case TakeThingDeed:
                    TakeThing(PlayerId, deed.Who, deed.Detail, out _);
                    return true;
                case PutThingDeed:
                {
                    var parts = deed.Detail.Split(',');
                    var n = Numbers(parts.Take(4));
                    if (n.Length == 4)
                        PutThing(PlayerId, deed.Who, n[0], n[1], n[2], n[3], parts.Length > 4 ? parts[4] : "");
                    return true;
                }
                case GiveThingDeed:
                    GiveThing(PlayerId, deed.Who, deed.Detail);
                    return true;
                case BreakThingDeed:
                {
                    var parts = deed.Detail.Split(',');
                    var n = Numbers(parts.Skip(1).Take(3));
                    if (n.Length == 3 && (!Moved.TryGetValue(deed.Who, out var m) || m.Holder == PlayerId || m.Holder.Length == 0 && !m.Broken))
                        BreakThing(deed.Who, parts[0], PlayerId, n[0], n[1], n[2], parts.Length > 4 ? parts[4] : "");
                    return true;
                }
                case UseThingDeed:
                    PlayerUses(deed.Who, deed.Detail.Split(','), t);
                    return true;
            }
            return false;
        }

        // The player does something with a thing (UseThingDeed): what the program knows, else a line in the log and, with the minds
        // on, a deed of theirs for the referee to rule on.
        void PlayerUses(string id, string[] said, double t)
        {
            if (said.Length < 2)
                return;
            string use = said[0], kind = said[1];
            var n = Numbers(said.Skip(2).Take(3));
            string place = said.Length > 5 ? said[5] : "";
            Moved.TryGetValue(id, out var m);
            if (m != null && (m.Broken || m.Holder.Length > 0 && m.Holder != PlayerId))
                return;
            var handle = Town.HandleAs(kind);
            switch (use)
            {
                case "smash":
                    if (n.Length == 3)
                        BreakThing(id, kind, PlayerId, n[0], n[1], n[2], place);
                    return;
                case "firewood":
                {
                    // Broken up: what burns of it, a bundle for every five kilograms or so, to the player's stock (the town's fuel).
                    var fuel = _town.Goods.FirstOrDefault(g => g.Fuel);
                    if (n.Length < 3)
                        return;
                    if (m == null)
                        Moved[id] = m = new LifeMovedThing { Id = id, Kind = kind };
                    m.Holder = "";
                    m.Broken = true;
                    m.X = n[0];
                    m.Y = n[1];
                    m.Z = n[2];
                    m.Place = place;
                    double bundles = Math.Max(1, Math.Round(handle.Weight / 5));
                    if (fuel != null)
                        Add(_player.State.Stock, fuel.Id, bundles);
                    Note(t, Tongue.F($"{PlayerName}把{handle.Name}劈成了柴{(fuel != null ? Tongue.F($"（{bundles:0} 捆{fuel.Name}）") : "")}"));
                    return;
                }
                case "drink":
                case "eat":
                    if (PlayerFood != null)
                        PlayerEatsHisOwn(t);
                    return;
            }
            Note(t, Tongue.F($"{PlayerName}拿{handle.Name}{use}"));
            // What the program does not do itself: the referee's to rule on, as a deed of the player's own here and now.
            if (MindDeeds && _player != null)
                _player.State.Plans.Add(new LifePlan { Kind = "deed", Why = Tongue.F($"拿{handle.Name}{use}"), Place = _player.State.Place, After = t, Before = t + Hour, From = "player" });
        }

        /// <summary>The scene's things no longer built (its code changed): out of the world, a line in its log for each held.</summary>
        public void ThingsGone(IEnumerable<string> ids)
        {
            foreach (string id in ids)
                if (Moved.TryGetValue(id, out var m))
                {
                    if (m.Holder.Length > 0)
                        Note(Now, Tongue.F($"{Name(m.Holder)}手里的{Town.HandleAs(m.Kind).Name}没了"));
                    Moved.Remove(id);
                }
        }
    }

    /// <summary>The handling part of the life code: life.handle.</summary>
    static class LifeHandleCode
    {
        /// <summary>After LifeVehicleCode's prelude (which leaves __life_json).</summary>
        public const string Prelude = @"
do
local json, pcall, error, type, tostring = __life_json, pcall, error, type, tostring
life.handle = function(o)
  if type(o) ~= 'table' then error('life.handle takes a table: life.handle{ id = ""mug"", name = ""酒杯"", hold = ""hand"", weight = 0.3, uses = { ""take"", ""drink"" } }', 2) end
  local ok, back = pcall(__life_handle, json(o, 0))
  if not ok then error((tostring(back):gsub('^[^:]*prelude:%d+: ', '')), 2) end
  return o.id
end
end
";

        public static void Install(LuaSandbox lua, LifeTown town, Func<object, string, string> idOf)
        {
            lua.Register("__life_handle", a =>
            {
                try
                {
                    var o = JToken.Parse(a.Length > 0 ? a[0] as string ?? "{}" : "{}") as JObject ?? new JObject();
                    string id = idOf(o["id"]?.Type == JTokenType.String ? (string)o["id"] : null, "life.handle");
                    if (town.HandlesSaid.ContainsKey(id))
                        throw new FormatException($"\"{id}\" is written twice");
                    LifeHandleKind.Made(id, new[] { o }, town.HandleAs);
                    town.HandlesSaid[id] = o;
                }
                catch (FormatException e)
                {
                    throw new LuaSandbox.HostError("life.handle: " + e.Message);
                }
                return null;
            });
        }
    }
}
