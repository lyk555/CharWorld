using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// A piece of furniture as the scene's code says it (Docs/WorldPhysics_Plan_20261210.md 4.3; a question of the scene's asked/,
    /// answering { building, kind, at, facing, size, seats, outside }): the scene object it is part of, what it is, where it stands
    /// (scene metres, the middle of its foot), which way it faces (degrees from +X: a counter or a stall, the way whoever stands
    /// behind it looks; a shelf or a chest, its open side; a bed, its head; a table, its length), its length, width and height,
    /// how many sit on it (a seat), and whether it stands outside its building (a barrel by the door).
    /// </summary>
    public sealed class LifeFurniture
    {
        public string Building = "", Kind = "";
        public double[] At = new double[3];
        public double Facing;
        public double[] Size = new double[3];
        public int Seats;
        public bool Outside;

        /// <summary>The kinds the program knows; a piece of another kind is passed over.</summary>
        public static readonly string[] Kinds =
        {
            "counter", "stall", "shelf", "table", "seat", "bed", "chest", "barrel", "crate", "larder", "hearth", "lamp", "pile", "well", "mooring",
        };

        /// <summary>Where goods for sale are laid out (a counter, a stall).</summary>
        public bool Shows => Kind == "counter" || Kind == "stall";

        /// <summary>Where goods are kept (a shelf, a larder, a chest, a barrel, a crate).</summary>
        public bool Keeps => Kind == "shelf" || Kind == "larder" || Kind == "chest" || Kind == "barrel" || Kind == "crate";

        /// <summary>
        /// How much it holds (cubic metres): a counter or a stall what lies on its top (a hand deep), a shelf half its box, a chest, a
        /// barrel, a crate, a larder most of theirs, a hearth a stack of firewood beside it; nothing else holds goods.
        /// </summary>
        public double Holds
        {
            get
            {
                double box = Size[0] * Size[1] * Size[2];
                switch (Kind)
                {
                    case "counter":
                    case "stall": return Size[0] * Size[1] * .3;
                    case "shelf": return box * .5;
                    case "chest":
                    case "barrel":
                    case "crate":
                    case "larder": return box * .8;
                    case "hearth": return 1;
                    default: return 0;
                }
            }
        }

        /// <summary>The pieces an answer lists (a kept question's record, {..., answer: [...]}, or the list itself); others passed over.</summary>
        public static List<LifeFurniture> Read(string json)
        {
            var pieces = new List<LifeFurniture>();
            JToken root;
            try
            {
                root = JToken.Parse(json);
            }
            catch (Newtonsoft.Json.JsonException)
            {
                return pieces;
            }
            var list = root as JArray ?? (root as JObject)?["answer"] as JArray ?? new JArray();
            double[] Three(JToken t) => t is JArray a && a.Count == 3 && a.All(v => v.Type == JTokenType.Float || v.Type == JTokenType.Integer)
                ? a.Select(v => (double)v).ToArray() : null;
            foreach (var item in list.OfType<JObject>())
            {
                string building = (string)item["building"] ?? "", kind = (string)item["kind"] ?? "";
                var at = Three(item["at"]);
                if (building.Length == 0 || at == null || Array.IndexOf(Kinds, kind) < 0)
                    continue;
                pieces.Add(new LifeFurniture
                {
                    Building = building, Kind = kind, At = at, Facing = (double?)item["facing"] ?? 0, Size = Three(item["size"]) ?? new[] { 1.0, 1.0, 1.0 },
                    Seats = (int?)item["seats"] ?? 0, Outside = (bool?)item["outside"] ?? false,
                });
            }
            return pieces;
        }
    }

    /// <summary>Goods lying on a piece of furniture at a place (null: on the floor, or in a pile), whose, how many.</summary>
    public sealed class LifeLaid
    {
        public LifeFurniture Piece;
        public string Owner = "", Goods = "";
        public double Count;
    }

    /// <summary>
    /// Where the counts are (Docs/WorldPhysics_Plan_20261210.md 4.1, 4.3): at a place, on its furniture. A seller's goods for sale lie
    /// on the counter or stall nearest where they stand, what they keep and do not sell (a baker's flour) on a shelf, a crate, a chest,
    /// a barrel; a home's food is in its larder, chest or barrel, its firewood by the hearth; what came to be carried in lies in a pile.
    /// Worked out from the counts as they are (not state): a town whose scene has said nothing of its furniture has its goods "there".
    /// </summary>
    public sealed partial class LifeWorld
    {
        /// <summary>The goods lying at a place now, piece by piece (a piece null: on the floor, or a pile to be carried in).</summary>
        public List<LifeLaid> Laid(string placeId)
        {
            var laid = new List<LifeLaid>();
            var place = _town.Place(placeId);
            if (place == null)
                return laid;
            var pieces = _town.FurnitureOf(place);
            var room = new Dictionary<LifeFurniture, double>();
            void Lay(LifeFurniture piece, string owner, string goods, double n)
            {
                if (n < .5)
                    return;
                var at = laid.FirstOrDefault(x => x.Piece == piece && x.Owner == owner && x.Goods == goods);
                if (at != null)
                    at.Count += n;
                else
                    laid.Add(new LifeLaid { Piece = piece, Owner = owner, Goods = goods, Count = n });
            }
            // Into the pieces in turn, as much as each still holds; what is over on the floor.
            void LayIn(IEnumerable<LifeFurniture> order, string owner, string goods, double n)
            {
                var g = Goods(goods);
                double bulk = g?.Bulk ?? LifeGoods.LooseBulk;
                // Sacks, casks and armfuls stand on the floor (or are shown on a counter, stacked by the hearth), not in a chest or a barrel.
                bool big = g != null && (g.Size == "armful" || g.Size == "load" || g.Size == "cask");
                foreach (var piece in order)
                {
                    if (big && piece.Keeps)
                        continue;
                    if (!room.TryGetValue(piece, out double left))
                        left = piece.Holds;
                    double fit = Math.Min(n, left / bulk);
                    if (fit <= 1e-9)
                        continue;
                    Lay(piece, owner, goods, fit);
                    room[piece] = left - fit * bulk;
                    n -= fit;
                    if (n < .5)
                        return;
                }
                Lay(null, owner, goods, n);
            }
            IEnumerable<LifeFurniture> Near(IEnumerable<LifeFurniture> some, double[] near) => some.OrderBy(p => Flat(p.At, near));
            // A home: food in its larder (a chest, a barrel), firewood by the hearth.
            if (place.Kind == "home" && _larders.TryGetValue(place.Id, out var larder))
                foreach (var kv in larder)
                {
                    var keeps = Near(pieces.Where(p => p.Keeps && !p.Outside), place.At).OrderBy(p => p.Kind == "larder" ? 0 : p.Kind == "chest" || p.Kind == "barrel" ? 1 : 2);
                    LayIn(Goods(kv.Key)?.Fuel == true ? pieces.Where(p => p.Kind == "hearth").Concat(keeps) : keeps, place.Id, kv.Key, kv.Value);
                }
            // Who trades here: what they sell on the counter or stall nearest where they stand, then kept; the rest kept.
            foreach (var r in TradersAt(place))
            {
                var trade = TradeOf(r.State.Person.Id);
                var stand = StandOf(r.State.Person, place);
                var shows = Near(pieces.Where(p => p.Shows), stand).OrderBy(p => p.Outside).ToList();
                var keeps = Near(pieces.Where(p => p.Keeps && !p.Outside), stand).ToList();
                foreach (var kv in r.State.Stock)
                    LayIn(trade.Sells.Contains(kv.Key) ? shows.Take(1).Concat(keeps) : keeps, r.State.Person.Id, kv.Key, kv.Value);
            }
            foreach (var pile in _piles.Where(p => p.Place == place.Id))
                Lay(null, pile.Owner, pile.Goods, pile.Count);
            return laid;
        }

        // Where someone stands at a place they work at: the spot of their habit there, else the place's point.
        double[] StandOf(LifePerson p, LifePlace place)
        {
            foreach (var step in p.Habit)
                if (_town.Spot(step.At) is LifeSpot spot && spot.Place == place.Id)
                    return spot.At;
            return place.At;
        }

        static double Flat(double[] a, double[] b) => Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]));

        /// <summary>What lies where at a place, in words: "柜台：面包 50（老周的）；货架：面粉 120（老周的）" ("" nothing).</summary>
        public string LaidWords(string placeId)
        {
            string PieceName(LifeFurniture p) => p == null ? Tongue.S("地上") : KindWords(p.Kind);
            return string.Join(Tongue.S("；"), Laid(placeId).GroupBy(x => PieceName(x.Piece)).Select(g =>
                Tongue.F($"{g.Key}：{string.Join(Tongue.S("、"), g.Select(x => Tongue.F($"{Goods(x.Goods)?.Name ?? x.Goods} {x.Count:0}（{(x.Owner == placeId ? Tongue.S("家里") : Tongue.F($"{Name(x.Owner)}的"))}）")))}")));
        }

        /// <summary>A kind of furniture in words.</summary>
        public static string KindWords(string kind)
        {
            switch (kind)
            {
                case "counter": return Tongue.S("柜台");
                case "stall": return Tongue.S("摊子");
                case "shelf": return Tongue.S("货架");
                case "table": return Tongue.S("桌子");
                case "seat": return Tongue.S("凳子");
                case "bed": return Tongue.S("床");
                case "chest": return Tongue.S("箱子");
                case "barrel": return Tongue.S("桶");
                case "crate": return Tongue.S("木箱");
                case "larder": return Tongue.S("米缸");
                case "hearth": return Tongue.S("炉边");
                case "lamp": return Tongue.S("灯");
                case "pile": return Tongue.S("空地");
                case "well": return Tongue.S("井");
                case "mooring": return Tongue.S("系船桩");
                default: return kind;
            }
        }
    }
}
