using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GenerationGame.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// The player going over from this town into another of the same land, and coming from one: each town is a ledger of its own, and the
    /// player's money, what they carry, their body and what they can do go from the one to the other in a parcel. The crossings are counted
    /// (n), and a ledger keeps the last it had part in with its state, so that a line lost, said twice or late, or a town that broke off in
    /// the middle, neither doubles the money nor loses it: first the player leaves (PlayerCrosses: from then they are nowhere here, their
    /// money still in this ledger), then whoever carries the parcel keeps it, then it is gone from here (PlayerGone) and set there
    /// (PlayerArrives: set, not added). Between towns the player is nowhere: nobody meets them, nothing is due from them, they need nothing,
    /// as in a world they never came into. What they are to people (ties, debts, a job, a bunk) stays where it is.
    /// </summary>
    public sealed partial class LifeWorld
    {
        // (Both in what is remembered of when what was last done, so that a town nobody ever crossed from is kept as it always was.)
        // Nowhere: the crossing the player left by, their money still here; 0: nothing of theirs is here.
        // Paid: the last day that had ended when they set out, its living paid for where they were.
        const string CrossedKey = "crossed", NowhereKey = "nowhere", PaidKey = "paid";

        // What they sat in when they set out (PlayerSeat), as long as they may still turn out to be here.
        string _playerLeft = "";

        /// <summary>The last crossing this town knows the end of (0: none).</summary>
        public long PlayerCrossed => _last.TryGetValue(CrossedKey, out double n) ? (long)n : 0;

        /// <summary>The player is in another town, or on their way to it.</summary>
        public bool PlayerNowhere => _last.ContainsKey(NowhereKey);

        /// <summary>Why the player cannot go over now, in words ("": they can; also sitting in what goes over the border itself).</summary>
        public string PlayerBound => _playerLine.Length > 0 && !PlayerAtBorder ? Tongue.F($"坐在{LineName(_playerLine)}上") : "";

        /// <summary>A town of a land begun while the player is in another: there is nothing of theirs here.</summary>
        public void PlayerElsewhere()
        {
            _player.State.Money = 0;
            _player.State.Stock.Clear();
            _player.State.Own.Clear();
            PlayerSetsOut(0);
        }

        /// <summary>The player goes over by crossing n: up from rest and out of the talk, and nowhere from now on; their money stays in this
        /// ledger till PlayerGone. The parcel; null when they cannot, and why (nothing is changed then). Said again, the same parcel again.
        /// Anyhow: off whatever carries them too (the town stands still, and nothing will bring them to a stop).</summary>
        public JObject PlayerCrosses(long n, out string why, bool anyhow = false)
        {
            // (Gone over already, or never here: an empty parcel would be taken for all they have.)
            why = PlayerNowhere ? n <= PlayerCrossed || _last[NowhereKey] == 0 ? Tongue.S("不在这儿") : "" : n <= PlayerCrossed ? Tongue.S("已经走了") : anyhow ? "" : PlayerBound;
            if (why.Length > 0)
                return null;
            if (!PlayerNowhere)
            {
                _last[PaidKey] = _snapped;
                _playerLeft = PlayerAtBorder ? PlayerSeat().ToString(Formatting.None) : "";
            }
            PlayerSetsOut(n);
            var s = _player.State;
            var goods = new JObject();
            foreach (string id in s.Stock.Keys.Concat(s.Own.Keys).Distinct().OrderBy(g => g, StringComparer.Ordinal))
                if (Goods(id) is LifeGoods g)
                    goods[id] = JObject.FromObject(g, ParcelJson);
            double Of(IDictionary<string, double> d) => d.TryGetValue(PlayerId, out double v) ? v : 0;
            var parcel = new JObject
            {
                // (Crossed, the last this town had part in: gone back to an older state it may never have had what came last, and that parcel still counts.)
                ["n"] = n, ["crossed"] = PlayerCrossed, ["paid"] = _last[PaidKey], ["money"] = s.Money, ["stock"] = JObject.FromObject(s.Stock), ["goods"] = goods, ["own"] = JObject.FromObject(s.Own), ["knows"] = JObject.FromObject(s.Knows, ParcelJson),
                ["body"] = new JObject
                {
                    ["hunger"] = s.Hunger, ["tired"] = s.Tired, ["lonely"] = s.Lonely, ["cold"] = s.Cold, ["soaked"] = s.Soaked, ["mood"] = s.Mood, ["health"] = s.Health,
                    ["fasted"] = s.Fasted, ["starved"] = s.Starved, ["chilled"] = s.Chilled, ["wetted"] = s.Wetted, ["spent"] = s.Spent, ["foul"] = s.AteFoul,
                    ["bitten"] = Of(_bitten), ["bittenAt"] = Of(_bittenAt), ["sickUntil"] = Of(_sickUntil), ["ill"] = s.Ill == null ? null : JObject.FromObject(s.Ill), ["safe"] = JObject.FromObject(s.Safe),
                },
            };
            if (_playerLeft.Length > 0)
                parcel["line"] = JObject.Parse(_playerLeft);
            return parcel;
        }

        /// <summary>The parcel of crossing n is in safe hands: what is in it is no more here. False: this town had done that.</summary>
        public bool PlayerGone(long n)
        {
            if (n <= PlayerCrossed)
                return false;
            PlayerSetsOut(0);
            _playerLeft = "";
            var s = _player.State;
            s.Money = 0;
            s.Stock.Clear();
            s.Own.Clear();
            Well();
            _last[CrossedKey] = n;
            return true;
        }

        /// <summary>
        /// The player comes with the parcel of crossing n: their money, what they carry and their body are as it says, whatever was here.
        /// Goods this town has under the same id and name are those, or of the same name; others come to be here with them (nobody's making).
        /// What they can do of this town's crafts, the better counts. False: this town had them already (come back to when a crossing came to nothing).
        /// </summary>
        public bool PlayerArrives(JObject parcel)
        {
            long n = (long?)parcel["n"] ?? 0;
            if (n < PlayerCrossed || n == PlayerCrossed && !PlayerNowhere)
                return false;
            if (n > PlayerCrossed)
                PlayerSetsOut(0);
            _last.Remove(NowhereKey);
            _playerLives = true;
            _player.Since = Now;
            if (n == PlayerCrossed)
            {
                PlayerSitsStill();
                return false;
            }
            _playerLeft = "";
            _last[CrossedKey] = n;
            // (A town some seconds behind has the end of that day before it yet.)
            if ((double?)parcel["paid"] is double paid)
                _last[PaidKey] = paid;
            var s = _player.State;
            var taken = new Dictionary<string, string>(StringComparer.Ordinal);
            ComeOut();
            void Take(string what, SortedDictionary<string, double> into)
            {
                if (!(parcel[what] is JObject from))
                    return;
                into.Clear();
                foreach (var p in from.Properties())
                {
                    if (!taken.TryGetValue(p.Name, out string id))
                        taken[p.Name] = id = GoodsHere(p.Name, (parcel["goods"] as JObject)?[p.Name] as JObject);
                    into[id] = (into.TryGetValue(id, out double had) ? had : 0) + (double)p.Value;
                }
            }
            s.Money = (double?)parcel["money"] ?? s.Money;
            Take("stock", s.Stock);
            Take("own", s.Own);
            foreach (var p in (parcel["knows"] as JObject)?.Properties() ?? Enumerable.Empty<JProperty>())
                if (Craft(p.Name) != null && p.Value.ToObject<LifeKnow>() is LifeKnow know && (!s.Knows.TryGetValue(p.Name, out var had) || know.Skill > had.Skill))
                    s.Knows[p.Name] = know;
            if (!(parcel["body"] is JObject b))
                return true;
            double Of(string key) => (double?)b[key] ?? 0;
            (s.Hunger, s.Tired, s.Lonely, s.Cold, s.Soaked, s.Mood) = (Of("hunger"), Of("tired"), Of("lonely"), Of("cold"), Of("soaked"), Of("mood"));
            (s.Health, s.Fasted, s.Starved, s.Chilled, s.Wetted, s.Spent, s.AteFoul) = ((double?)b["health"] ?? 1, Of("fasted"), Of("starved"), Of("chilled"), Of("wetted"), Of("spent"), (bool?)b["foul"] == true);
            void Put(IDictionary<string, double> into, double v)
            {
                if (v != 0)
                    into[PlayerId] = v;
                else
                    into.Remove(PlayerId);
            }
            Put(_bitten, Of("bitten"));
            Put(_bittenAt, Of("bittenAt"));
            Put(_sickUntil, Of("sickUntil"));
            Well();
            // (Where nobody falls ill, or it is not known, it would never end.)
            if (Aging && b["ill"] is JObject ill && ill.ToObject<LifeIll>() is LifeIll with && Illness(with.Id) != null)
            {
                s.Ill = with;
                ++_ills;
            }
            s.Safe.Clear();
            foreach (var p in (b["safe"] as JObject)?.Properties() ?? Enumerable.Empty<JProperty>())
                s.Safe[p.Name] = (double)p.Value;
            PlayerSits(parcel["line"]);
            return true;
        }

        /// <summary>They had set out and got nowhere, and the town was left so: they are here (or it is said again that they are gone).</summary>
        public void PlayerStayed()
        {
            if (!PlayerNowhere || _last[NowhereKey] <= PlayerCrossed)
                return;
            _last.Remove(NowhereKey);
            _playerLives = true;
            _player.Since = Now;
            PlayerSitsStill();
        }

        // Up, out of the place they were at, off everybody's hands: from now they are nowhere here.
        void PlayerSetsOut(long n)
        {
            if (!PlayerNowhere)
            {
                PlayerNeedsTo(Now);
                // (Mostly done before this, where they stand. A town that broke off finds them riding still, or with something in hand.)
                if (PlayerAway)
                    PlayerBack(Now);
                (_playerLine, _playerOutward) = ("", false);
                if (_playerRide.Length > 0)
                    PlayerDo(GetDownDeed, "");
                if (HeldBy(PlayerId) is LifeMovedThing held)
                {
                    var at = _town.Place(PlayerPlace)?.At ?? new[] { held.X, held.Y, held.Z };
                    PutThing(PlayerId, held.Id, at[0], at[1], at[2], held.Face, PlayerPlace);
                }
                PlayerArrive("", Now);
                if (_calls.Count > 0)
                    PlayerCallsEnd(Now, true);
                _outAt = null;
                _outTill = double.NegativeInfinity;
                _playerLives = false;
            }
            _last[NowhereKey] = n;
        }

        void Well()
        {
            if (_player.State.Ill != null)
                _ills = Math.Max(0, _ills - 1);
            _player.State.Ill = null;
        }

        // What goods of another town are here.
        string GoodsHere(string id, JObject said)
        {
            var known = Goods(id);
            string name = (string)said?["Name"] ?? "";
            if (known != null && (said == null || known.Name == name))
                return id;
            if (name.Length > 0 && _town.Goods.FirstOrDefault(g => g.Name == name) is LifeGoods same)
                return same.Id;
            var made = said?.ToObject<LifeGoods>(ParcelJson) ?? new LifeGoods { Name = id };
            made.Id = id;
            for (int k = 2; Goods(made.Id) != null || _madeGoods.Any(g => g.Id == made.Id); ++k)
                made.Id = id + "." + k;
            made.OfTheWorld = true;
            made.By = "";
            made.Since = Now;
            // (What came to be in a world is asked what it is good for without a second look: one that says nothing says so.)
            made.Does ??= new LifeUses();
            _madeGoods.Add(made);
            LayMade();
            return made.Id;
        }

        // What a thing is made of, not what is worked out from it.
        sealed class Fields : DefaultContractResolver
        {
            protected override List<MemberInfo> GetSerializableMembers(Type type) => base.GetSerializableMembers(type).Where(m => m is FieldInfo || m is PropertyInfo p && p.CanWrite).ToList();
        }

        static readonly JsonSerializer ParcelJson = JsonSerializer.Create(new JsonSerializerSettings { ContractResolver = new Fields() });
    }
}
