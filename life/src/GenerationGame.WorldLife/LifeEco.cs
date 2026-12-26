using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using GenerationGame.Lua;
using GenerationGame.Text;
using GenerationGame.WorldEco;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>What lives wild and is only counted (life.wild): a species, and how many of it there are here against what is usual of its kind (1).</summary>
    public sealed class LifeWild
    {
        public string Species = "";
        public double Much = 1;
    }

    public sealed partial class LifeTown
    {
        /// <summary>What lives here only counted (life.wild): none, and the town has no ecology (fishing brings what it always did).</summary>
        public List<LifeWild> Wild = new List<LifeWild>();
    }

    /// <summary>
    /// How one of the kinds only counted changes on a patch of ground, in Lua (life.species{ spreads = "…" }): the body of a function of v
    /// (how many are there), food (kilograms of what it eats there), eaters, around (the mean of the four patches beside), degrees, season
    /// (0 the first of spring .. 4), hour, day, rain, giving how many there are an hour on.
    /// </summary>
    public sealed class LifeSpreadRule : IEcoRule
    {
        readonly string _code;
        LuaSandbox _lua;

        public LifeSpreadRule(string code) => _code = code;

        static LuaSandbox Made(string code)
        {
            var lua = new LuaSandbox(new LuaLimits { MemoryBytes = 64L * 1024 * 1024, Steps = 20L * 1000 * 1000 });
            var ran = lua.Run("math.random, math.randomseed = nil, nil", "spreads", 0);
            ran = ran.Ok ? lua.Run("function __patch(v, food, eaters, around, degrees, season, hour, day, rain) " + code + "\nend", "spreads", 0) : ran;
            if (ran.Ok)
                ran = lua.Run(@"function __work(n, season, hour, day, rain)
  local patch, v, food, eaters, around, degrees = __patch, __v, __food, __eaters, __around, __degrees
  __next = __next or {}
  local next = __next
  for i = 1, n do
    local x = patch(v[i], food[i], eaters[i], around[i], degrees[i], season, hour, day, rain)
    if type(x) ~= 'number' then error('it gives ' .. type(x) .. ', not how many there are: return a number', 0) end
    next[i] = x
  end
end", "spreads", 0);
            if (ran.Ok)
                return lua;
            lua.Dispose();
            throw new FormatException(ran.Error.Split('\n')[0]);
        }

        public string Work(int count, EcoRuled at, float[] next)
        {
            try
            {
                _lua = _lua ?? Made(_code);
            }
            catch (FormatException e)
            {
                return e.Message;
            }
            _lua.SetNumbers("__v", at.Here, count);
            _lua.SetNumbers("__food", at.Food, count);
            _lua.SetNumbers("__eaters", at.Eaters, count);
            _lua.SetNumbers("__around", at.Around, count);
            _lua.SetNumbers("__degrees", at.Degrees, count);
            string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);
            var ran = _lua.Run($"__work({count}, {N(at.Season)}, {N(at.Hour)}, {N(at.Day)}, {N(at.Rain)})", "spreads", 0);
            if (!ran.Ok)
                return ran.Error.Split('\n')[0];
            _lua.GetNumbers("__next", next, count);
            return "";
        }

        /// <summary>Why a rule does not work (tried on a few patches); "" when it does.</summary>
        public static string Problem(string code)
        {
            var some = new float[] { 0, 2, 40 };
            return new LifeSpreadRule(code).Work(3, new EcoRuled { Here = some, Food = some, Eaters = some, Around = some, Degrees = new float[] { -5, 10, 25 }, Season = 1.5, Hour = 12, Day = 3, Rain = .5 }, new float[3]);
        }
    }

    /// <summary>
    /// The ecology under the town (Docs/CreaturesAndVehicles_Plan_20261221.md 6.2; WorldEco): grass, fish and what is wild, only counted,
    /// a patch of four metres at a time, an hour a step, by the town's own rain and warmth. The town takes from it and pays for it: fishers
    /// catch by how many fish there are, flocks eat the grass they stand on, rats eat the stores and cats the rats, gulls the fish left on
    /// the quay, wolves come for the sheep when the wood is empty of rabbits. Only in a town whose code says what lives wild (life.wild) and
    /// that has its physics (the ground comes from its cells).
    /// </summary>
    public sealed partial class LifeWorld
    {
        [LifeNotSaved] EcoField _eco;
        // As it was when the state was written (compressed), till the cells are there again to put it on.
        string _ecoKept;
        double _ecoAt = double.NaN;
        [LifeNotSaved] float[] _ecoWet;
        [LifeNotSaved] List<int> _ecoWater;
        /// <summary>How the town's own fishing had settled: as many fish as there are when it is fished as it always was, against none fished.</summary>
        const double Fished = .7;
        /// <summary>Wolves that would come in tonight, a share of one at a time; what was lost to each kind (goods, days' sums, for the log).</summary>
        double _prowl;
        readonly SortedDictionary<string, double> _ecoLost = new SortedDictionary<string, double>(StringComparer.Ordinal);

        /// <summary>The town's ecology (null: none); told after each hour of it, on the world's thread.</summary>
        public EcoField Eco => _eco;
        [LifeNotSaved] public long EcoSteps;

        bool Wild => _town.Wild.Count > 0;

        // Which of the ecology's kinds a species of the world's is, and what it is said to be like there.
        EcoKinds EcoKindsNow()
        {
            var said = new List<EcoKindSaid>();
            var there = new List<string> { "grass", "grain", "landed_fish" };
            var common = EcoKinds.Common();
            foreach (var w in _town.Wild)
            {
                var s = Species(w.Species);
                if (s == null)
                    continue;
                there.Add(s.Id);
                bool known = common.Of(s.Id) != null;
                string like = known ? s.Id : s.Plan == "fish" ? "cod" : s.Plan == "bird" ? "gull" : s.Eats.Any(e => Species(e) != null) ? "wolf" : s.Height < .12 ? "rat" : "rabbit";
                var one = new EcoKindSaid { Id = s.Id, Name = s.Name, Like = known ? "" : like };
                var of = common.Of(like);
                one.Values["per_hectare"] = of[EcoTrait.PerHectare] * w.Much * _town.Rules[LifeRules.WildMuch];
                var usual = LifeSpecies.CommonOf(like);
                // What was changed about it in the world's own words, against its common one.
                if (usual != null && usual.Young > 0)
                    one.Values["young"] = of[EcoTrait.Young] * s.Young / usual.Young * _town.Rules[LifeRules.WildBreeds];
                if (!known || usual != null && !s.Eats.SequenceEqual(usual.Eats))
                    one.Foods = s.Eats.Select(e => e == "grass" ? "grass" : e == "grain" || e == "bread" || e == "scraps" ? "grain" : e == "fish" ? "landed_fish" : e).Where(e => e == "grass" || e == "grain" || e == "landed_fish" || _town.Wild.Any(x => x.Species == e))
                        .Distinct().Select(e => new EcoFood(e)).ToList();
                said.Add(one);
            }
            said.Insert(0, new EcoKindSaid { Id = "grass", Values = { ["young"] = common.Of("grass")[EcoTrait.Young] * _town.Rules[LifeRules.GrassGrows] } });
            return EcoKinds.World(said, there);
        }

        // The ecology begins, or goes on as it was kept, once there is ground for it.
        void EcoReady()
        {
            if (_eco != null || !Wild || _cellGrid?.Surface == null)
                return;
            var ground = EcoGround.Of(_cellGrid, _cellGrid.Surface);
            var calendar = new EcoCalendar();
            if (_town.Calendar is LifeCalendar c && (c.Season > 0 || c.Days != null))
            {
                calendar.Days = c.Days != null ? (int[])c.Days.Clone() : new[] { c.Season, c.Season, c.Season, c.Season };
                calendar.Starts = c.Starts;
            }
            else
                calendar.Days = new[] { 0, 0, 0, 0 };
            _eco = new EcoField(ground, EcoKindsNow(), (int)(_seed % int.MaxValue), new EcoOptions { Calendar = calendar });
            EcoRulesOwn();
            _ecoWater = Enumerable.Range(0, ground.Count).Where(p => ground.Land[p] == EcoLand.Water).ToList();
            if (_ecoKept != null)
            {
                bool read;
                using (var zip = new GZipStream(new MemoryStream(Convert.FromBase64String(_ecoKept)), CompressionMode.Decompress))
                using (var all = new MemoryStream())
                {
                    zip.CopyTo(all);
                    all.Position = 0;
                    read = _eco.Load(all);
                }
                _ecoKept = null;
                if (read)
                    return;
            }
            // Begun now: the town has fished here as long as anyone remembers.
            foreach (var w in _town.Wild)
                if (_ecoWater.Count > 0 && Species(w.Species)?.Plan == "fish")
                    foreach (int p in _ecoWater)
                        _eco.Set(w.Species, p, _eco.At(w.Species, p) * Fished);
            _ecoAt = Math.Ceiling(Now / Hour) * Hour;
        }

        void EcoRulesOwn()
        {
            foreach (var w in _town.Wild)
                if (_eco.Kinds.IndexOf(w.Species) >= 0 && Species(w.Species)?.Spreads is string code)
                    _eco.SetRule(w.Species, code.Length > 0 ? new LifeSpreadRule(code) : null);
        }

        // The species or the laws changed: the ecology goes by them from its next hour.
        void EcoKindsChanged()
        {
            if (_eco == null)
                return;
            _eco.TakeKinds(EcoKindsNow(), false);
            EcoRulesOwn();
        }

        string EcoWritten()
        {
            if (_eco == null)
                return _ecoKept;
            using (var all = new MemoryStream())
            {
                using (var zip = new GZipStream(all, CompressionLevel.Fastest, true))
                using (var raw = new MemoryStream())
                {
                    _eco.Save(raw);
                    raw.Position = 0;
                    raw.CopyTo(zip);
                }
                return Convert.ToBase64String(all.ToArray());
            }
        }

        // Whole hours of it, up to a moment (Advance, before each thing that happens).
        void EcoUpTo(double t)
        {
            if (!Wild || _cellGrid == null)
                return;
            EcoReady();
            while (_eco != null && _ecoAt <= t)
            {
                double at = _ecoAt;
                _ecoAt += Hour;
                EcoHourNow(at);
            }
        }

        void EcoHourNow(double at)
        {
            // What the town leaves about for them: the stores behind walls for the rats, fish lying on the quay and the stalls for the gulls.
            var stores = _eco.Kinds.IndexOf("rat") >= 0 || _town.Wild.Any(w => Species(w.Species)?.Eats.Contains("grain") == true) ? EcoLay(at) : null;
            var weather = WeatherAt(at);
            if (_water != null)
                _ecoWet = _eco.Wetness(_water, _ecoWet);
            double season = SeasonOf(DayOf(at)) >= 0 ? SeasonShown(at) : double.NaN;
            _eco.Step(new EcoHour { Season = season < 0 ? double.NaN : season, Outdoors = OutdoorsAt(at), Rain = weather.Wet ? Math.Max(.3, weather.Rain) : 0, Wet = _water != null ? _ecoWet : null });
            ++EcoSteps;
            if (stores != null)
                EcoEaten(stores, at);
            if (Math.Abs(HourOf(at) - 21) < .01)
                WolvesTonight(at);
        }

        sealed class EcoStore
        {
            public string Kind, Goods, Owner, Place;
            public SortedDictionary<string, double> In;
            public LifePile Pile;
            public int Patch;
            public double Kilograms;
        }

        // Kilograms of one of some goods, to what eats it.
        static double KilogramsOf(LifeGoods g) => g.Id == "fish" ? 1.5 : .4;

        List<EcoStore> EcoLay(double at)
        {
            var stores = new List<EcoStore>();
            void Lay(string kind, string goods, SortedDictionary<string, double> from, LifePile pile, double n, LifePlace place, string owner)
            {
                int patch = place == null || n < 1 ? -1 : _eco.Ground.At(place.At[0], place.At[1]);
                if (patch >= 0)
                    stores.Add(new EcoStore { Kind = kind, Goods = goods, In = from, Pile = pile, Patch = patch, Owner = owner, Place = place.Id, Kilograms = n * KilogramsOf(Goods(goods)) });
            }
            foreach (var g in _town.Goods.Where(g => g.Food || g.Id == "flour" || g.Id == "grain"))
            {
                bool fish = g.Id == "fish";
                foreach (var home in _larders.OrderBy(l => l.Key, StringComparer.Ordinal))
                    if (!fish)
                        Lay("grain", g.Id, home.Value, null, Have(home.Value, g.Id), _town.Place(home.Key), home.Key);
                foreach (var trade in _town.Trades)
                    if (_byId.TryGetValue(trade.Who, out var r) && !r.Gone && _town.Place(r.State.Person.Work) is LifePlace shop && Have(r.State.Stock, g.Id) is double have && have >= 1)
                    {
                        // (Fish on an open stall by day is the gulls'; shut away it is nobody's.)
                        if (!fish)
                            Lay("grain", g.Id, r.State.Stock, null, have, shop, trade.Who);
                        else if (!shop.Inside && shop.OpenAt(HourOf(at)))
                            Lay("landed_fish", g.Id, r.State.Stock, null, have, shop, trade.Who);
                    }
            }
            foreach (var pile in _piles)
                if (Goods(pile.Goods) is LifeGoods g && (g.Food || g.Id == "flour"))
                    Lay(g.Id == "fish" ? "landed_fish" : "grain", g.Id, null, pile, pile.Count, _town.Place(pile.Place), pile.Owner);
            foreach (string kind in new[] { "grain", "landed_fish" })
                for (int p = 0; p < _eco.Ground.Count; ++p)
                    if (_eco.At(kind, p) > 0)
                        _eco.Set(kind, p, 0);
            foreach (var s in stores)
                _eco.Put(s.Kind, s.Patch, s.Kilograms);
            return stores;
        }

        // What of it was eaten in the hour comes off whoever's it was.
        void EcoEaten(List<EcoStore> stores, double at)
        {
            foreach (var spot in stores.GroupBy(s => (s.Kind, s.Patch)))
            {
                double laid = spot.Sum(s => s.Kilograms), left = _eco.At(spot.Key.Kind, spot.Key.Patch);
                double share = laid <= 0 ? 0 : Math.Max(0, Math.Min(1, 1 - left / laid));
                if (share <= 1e-9)
                    continue;
                foreach (var s in spot)
                {
                    double n = s.Kilograms * share / KilogramsOf(Goods(s.Goods));
                    if (s.Pile != null)
                        s.Pile.Count = Math.Max(0, s.Pile.Count - n);
                    else
                        Add(s.In, s.Goods, -n);
                    string key = DayOf(at) + "|" + s.Kind + "|" + s.Goods;
                    _ecoLost[key] = (_ecoLost.TryGetValue(key, out double was) ? was : 0) + n;
                }
            }
            _piles.RemoveAll(p => p.Count < 1e-6);
            foreach (string old in _ecoLost.Keys.Where(k => int.Parse(k.Substring(0, k.IndexOf('|')), CultureInfo.InvariantCulture) < DayOf(at) - 5).ToList())
                _ecoLost.Remove(old);
        }

        /// <summary>What the uncounted ate of the town's goods on a day (kind of store, goods: how many), for the log.</summary>
        public IEnumerable<(string Kind, string Goods, double Count)> EcoLost(int day) => _ecoLost.Where(k => k.Key.StartsWith(day + "|", StringComparison.Ordinal)).Select(k => (k.Key.Split('|')[1], k.Key.Split('|')[2], k.Value));

        // ── what the town takes ──

        /// <summary>A species that is only counted here and whose catching gives these goods (fish: the cod), or null.</summary>
        LifeSpecies Caught(string goods)
        {
            if (_eco == null)
                return null;
            foreach (var w in _town.Wild)
                if (Species(w.Species) is LifeSpecies s && s.Gives.TryGetValue(goods, out var y) && y.Every <= 0 && _eco.Kinds.IndexOf(s.Id) >= 0)
                    return s;
            return null;
        }

        // Fishing (or hunting) goods out of what lives here: as many as usual where there are as many as usual under the town's old way of
        // fishing, fewer where they have grown few; what is caught is gone from the water.
        double Catches(Resident r, string goods, double n)
        {
            var s = Caught(goods);
            if (s == null || n <= 0)
                return n;
            var patches = s.Plan == "fish" ? _ecoWater : _eco.Ground.Round(r.State.To[0], r.State.To[1], 60);
            if (patches.Count == 0)
                return 0;
            double there = _eco.Against(s.Id, patches) / (s.Plan == "fish" ? Fished : 1);
            double each = Math.Max(1e-6, s.Gives[goods].Much);
            double got = n * Math.Max(0, Math.Min(1.6, there));
            return _eco.Take(s.Id, patches, got / each) * each;
        }

        /// <summary>How the fish (or whatever the goods come from) stand against what the town is used to (1 as usual), or NaN when that is not counted.</summary>
        public double StandOf(string goods) => Caught(goods) is LifeSpecies s ? _eco.Against(s.Id, s.Plan == "fish" ? _ecoWater : null) / (s.Plan == "fish" ? Fished : 1) : double.NaN;

        // Grass for an animal where it stands: portions wanted (its day's food is ADay of them, about its own weight's worth of kilograms) as far as it grows there.
        double GrassThere(LifeSpecies kind, double[] at, double wanted)
        {
            if (_eco == null)
                return wanted;
            var patches = _eco.Ground.Round(at[0], at[1], 6);
            if (patches.Count == 0)
                return wanted;
            const double kilograms = 1.25;
            return _eco.Take("grass", patches, wanted * kilograms) / kilograms;
        }

        // Of some spots about a range, the one with the most grass (its flock spreads over what is left).
        double[] Greenest(LifeCreature c, double[] middle, double reach)
        {
            if (_eco == null)
                return null;
            double best = -1;
            double[] at = null;
            for (int i = 0; i < 6; ++i)
            {
                double angle = Hash(500000 + c.Index, c.Forks, 70 + i, 706) * Math.PI * 2, r = reach * Math.Sqrt(Hash(500000 + c.Index, c.Forks, 80 + i, 706));
                var p = new[] { middle[0] + Math.Cos(angle) * r, middle[1] + Math.Sin(angle) * r, middle[2] };
                int patch = _eco.Ground.At(p[0], p[1]);
                double grass = patch < 0 ? 0 : _eco.At("grass", patch);
                if (grass > best)
                {
                    best = grass;
                    at = p;
                }
            }
            return best > 0 ? at : null;
        }

        // Prey that is only counted near an animal (rats for a cat): the patch with the most of it within its senses.
        (string Species, double[] At, double Many)? WildPrey(LifeCreature c, LifeSpecies kind, double[] here)
        {
            if (_eco == null)
                return null;
            (string, double[], double)? best = null;
            double most = .25;
            foreach (var w in _town.Wild)
            {
                if (!kind.Eats.Contains(w.Species) || _eco.Kinds.IndexOf(w.Species) < 0)
                    continue;
                foreach (int p in _eco.Ground.Round(here[0], here[1], Math.Min(80, Math.Max(kind.Sees, kind.Smells))))
                {
                    double n = _eco.At(w.Species, p);
                    if (n <= most)
                        continue;
                    most = n;
                    _eco.Ground.Middle(p, out double x, out double y);
                    best = (w.Species, new[] { x, y, here[2] }, n);
                }
            }
            return best;
        }

        // It hunts where they are: caught, one or a few of them, as it needs.
        void HuntsWild(LifeCreature c, LifeSpecies kind, string species, double t)
        {
            var prey = Species(species);
            var eco = _eco?.Kinds.Of(species);
            if (eco == null || prey == null)
                return;
            double weight = Math.Max(.05, eco[EcoTrait.Weight]), portion = kind.ADay * Math.Max(.2, c.Body.Hunger);
            // (A portion of a small beast's is a few hundred grams.)
            double wants = Math.Max(1, Math.Ceiling(portion * .4 / weight));
            double got = _eco.Take(species, _eco.Ground.Round(c.Body.To[0], c.Body.To[1], 6), wants);
            if (got < .2)
                return;
            double food = got * weight / .4;
            Eats(c, kind, ref food);
            if (c.Animal.Name.Length > 0 && Draw(c, 33) < .3)
                Beast(c, "caught", Tongue.F($"{CreatureName(c)}逮了只{prey.Name}"), t);
        }

        // Dusk: where little is left to eat in the wild, wolves come in towards the sheep: so many of those counted about the pen become beasts
        // of the world for the night, and go back when it is over.
        void WolvesTonight(double t)
        {
            foreach (var back in _creatures.Where(c => !c.Gone && (c.Animal.Herd == "wild.tonight" || c.Animal.Herd == MetHerd && Now > _outTill) && c.Born < t - 6 * Hour).ToList())
                GoesWild(back);
            foreach (var w in _town.Wild)
            {
                var s = Species(w.Species);
                if (s == null || s.Strength < .5 || _eco.Kinds.IndexOf(s.Id) < 0)
                    continue;
                var prey = _creatures.Where(c => !c.Gone && s.Eats.Contains(c.Animal.Species) && c.Animal.Owner.Length > 0).ToList();
                if (prey.Count == 0)
                    continue;
                double empty = 1;
                foreach (var other in _town.Wild.Where(x => s.Eats.Contains(x.Species)))
                    empty = Math.Min(empty, Math.Max(0, 1 - _eco.Against(other.Species)));
                var home = _town.Place(prey[0].Animal.Home);
                if (home == null)
                    continue;
                var near = _eco.Ground.Round(home.At[0], home.At[1], 150);
                _prowl += _eco.Many(s.Id, near) * (.02 + .5 * empty) * (SeasonOf(DayOf(t)) == 3 ? 2 : 1);
                int come = (int)Math.Floor(_prowl);
                if (come < 1)
                    continue;
                _prowl -= come;
                come = Math.Min(4, come);
                double got = _eco.Take(s.Id, near, come);
                // From where the most of them are, not the pen's own door.
                double[] from = home.At;
                double most = -1;
                foreach (int p in near)
                {
                    _eco.Ground.Middle(p, out double x, out double y);
                    double far = Math.Sqrt((x - home.At[0]) * (x - home.At[0]) + (y - home.At[1]) * (y - home.At[1]));
                    double worth = _eco.At(s.Id, p) * Math.Min(1, far / 90);
                    if (far > 45 && worth > most)
                    {
                        most = worth;
                        from = new[] { x, y, home.At[2] };
                    }
                }
                for (int i = 0; i < come && got > 0; ++i)
                {
                    var a = new LifeAnimal { Id = NewAnimalId(s.Id), Species = s.Id, Herd = "wild.tonight", OfTheWorld = true, Code = LifeCode.KindsFolder + "/" + s.Id, Variant = 1 + (int)(Hash(700, DayOf(t), i, 707) * 6), At = from };
                    var c = AddCreature(a, t, new[] { from[0] + 3 * i, from[1] + 2 * i, from[2] });
                    c.Born = t;
                    c.Body.Hunger = 1 + empty;
                }
                Beast(_creatures.Last(), "came", Tongue.F($"天黑以后有 {come} 只{s.Name}摸到镇子边上来了"), t);
            }
        }

        void GoesWild(LifeCreature c)
        {
            if (_eco != null)
            {
                int patch = _eco.Ground.At(c.Body.Where(Now)[0], c.Body.Where(Now)[1]);
                if (patch >= 0)
                    _eco.Put(c.Animal.Species, patch, 1);
            }
            LeaveAnimal(c.Id);
        }

        // ── shown ──

        /// <summary>What is only counted here: how many of each, against what is usual (1), and where its own rule was stopped.</summary>
        public JArray WildJson()
        {
            var all = new JArray();
            if (_eco == null)
                return all;
            foreach (string id in new[] { "grass" }.Concat(_town.Wild.Select(w => w.Species)).Distinct())
            {
                if (_eco.Kinds.IndexOf(id) < 0)
                    continue;
                var o = new JObject { ["id"] = id, ["name"] = id == "grass" ? Tongue.S("草") : Species(id)?.Name ?? id, ["how_many"] = Math.Round(_eco.Many(id), id == "grass" ? 0 : 1), ["against_usual"] = Math.Round(_eco.Against(id), 2) };
                if (_eco.StoppedOf(id).Length > 0)
                    o["rule_stopped"] = _eco.StoppedOf(id);
                all.Add(o);
            }
            return all;
        }

        /// <summary>The god makes one of those counted more or fewer: everywhere, or within metres of a point (much: times what there are). Why not, or "".</summary>
        public string WildTimes(string id, double much, double[] at, double within)
        {
            if (_eco == null)
                return "nothing is counted here: say what lives wild first (life.wild, the residents' agent), and the scene must have been gone over";
            if (_eco.Kinds.IndexOf(id) < 0)
                return "no \"" + id + "\" is counted here; there are " + string.Join(", ", _eco.Kinds.All.Where(k => !k.Lies).Select(k => k.Id));
            var patches = at == null ? Enumerable.Range(0, _eco.Ground.Count).ToList() : _eco.Ground.Round(at[0], at[1], within);
            foreach (int p in patches)
                _eco.Set(id, p, _eco.At(id, p) * Math.Max(0, Math.Min(50, much)));
            return "";
        }
    }
}
