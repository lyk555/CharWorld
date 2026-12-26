using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;
using Newtonsoft.Json.Linq;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// A species' own way of deciding, in the world (Docs/CreaturesAndVehicles_Plan_20261221.md 5.3): run at each of its forks over the
    /// table's list (LifeDecide); what it wants is turned into something that can be done here, or nothing comes of it. Code that fails
    /// is stopped for that species, and it lives by the table; the god is told.
    /// </summary>
    public sealed partial class LifeWorld
    {
        LifeDecide DecideOf(string species, string code)
        {
            if (_decides.TryGetValue(species, out var made) && made.Code == code)
                return made.Run;
            made.Run?.Dispose();
            LifeDecide run = null;
            try
            {
                run = new LifeDecide(code);
            }
            catch (FormatException e)
            {
                StopDeciding(species, code, e.Message);
            }
            _decides[species] = (code, run);
            return run;
        }

        // (Why, by the species; and the code it was, so another gets its chance.)
        void StopDeciding(string species, string code, string why)
        {
            _decidesStopped[species] = why;
            _decidesStopped[species + "\n"] = code;
        }

        bool DecidingStopped(string species, string code) => _decidesStopped.TryGetValue(species + "\n", out string was) && was == code;

        /// <summary>Species whose own way of deciding was stopped, and why.</summary>
        public IEnumerable<(string Species, string Why)> DecidesStopped => _decidesStopped.Where(d => !d.Key.EndsWith("\n", StringComparison.Ordinal) && DecidingStopped(d.Key, Species(d.Key)?.Decides ?? "")).Select(d => (d.Key, d.Value));

        void Decide(LifeCreature c, LifeSpecies kind, List<Want> options, double t)
        {
            string species = c.Animal.Species, code = kind.Decides;
            if (code.Length == 0 || DecidingStopped(species, code))
                return;
            var run = DecideOf(species, code);
            if (run == null)
                return;
            var s = c.Body;
            double[] here = s.Where(t);
            var home = _town.Place(c.Animal.Home);
            var me = new JObject
            {
                ["id"] = c.Id, ["name"] = c.Animal.Name, ["species"] = species, ["at"] = P(here), ["place"] = s.Place, ["home"] = home != null ? (JToken)home.Id : P(c.Animal.At ?? here),
                ["home_at"] = P(home?.At ?? c.Animal.At ?? here), ["owner"] = c.Animal.Owner, ["herd"] = c.Animal.Herd, ["doing"] = s.Doing, ["hungry"] = Math.Round(s.Hunger, 2),
                ["thirsty"] = Math.Round(c.Thirst, 2), ["tired"] = Math.Round(s.Tired, 2), ["afraid"] = Math.Round(c.Fright, 2), ["hurt"] = Math.Round(c.Hurt, 2), ["mouth"] = c.Mouth, ["lost"] = c.Lost,
                // How bold this one is, of its kind: its own, always the same.
                ["bold"] = Math.Round(Hash(500000 + c.Index, 0, 9, 704), 2), ["hour"] = Math.Round(HourOf(t), 2), ["day"] = DayOf(t) + 1, ["keep"] = JToken.Parse(c.Keep),
                ["hoard"] = new JObject(c.Hoard.Select(h => new JProperty(h.Key, Math.Round(h.Value, 1)))),
            };
            var list = new JArray(options.Select((o, i) => (JToken)new JObject
            {
                ["n"] = i + 1, ["doing"] = o.Doing, ["what"] = !string.IsNullOrEmpty(o.Target) ? o.Target : o.What ?? "", ["kind"] = o.Kind ?? "", ["score"] = Math.Round(o.Score, 3), ["to"] = P(o.To ?? here),
            }));
            var (back, error) = run.Run(me, list, (name, o) => See(c, kind, name, o, t), () => Hash(0x7A1F, _creatureDraws++, 0, 602));
            if (error != null)
            {
                StopDeciding(species, code, error);
                Beast(c, "code", Tongue.F($"{kind.Name}自己的习性停了：{error}"), t);
                return;
            }
            c.Keep = Sorted(back["keep"]);
            var kept = (back["kept"] as JArray ?? new JArray()).OfType<JObject>().ToDictionary(o => (int)o["n"] - 1, o => (double)o["score"]);
            var next = new List<Want>();
            for (int i = 0; i < options.Count; ++i)
                if (kept.TryGetValue(i, out double score))
                {
                    var o = options[i];
                    o.Score = Math.Max(-2, Math.Min(3, score));
                    next.Add(o);
                }
            foreach (var w in (back["wants"] as JArray ?? new JArray()).OfType<JObject>())
                if (Wanted(c, kind, w, here, t) is Want made)
                    next.Add(made);
            options.Clear();
            options.AddRange(next);
        }

        static JArray P(double[] at) => new JArray(at.Select(x => Math.Round(x, 1)));

        // What is kept, with its keys in order (a table's own order is not the same twice).
        static string Sorted(JToken t)
        {
            JToken In(JToken x) => x is JObject o ? new JObject(o.Properties().OrderBy(p => p.Name, StringComparer.Ordinal).Select(p => new JProperty(p.Name, In(p.Value)))) : x is JArray a ? new JArray(a.Select(In)) : x;
            string text = t is JObject || t is JArray && t.HasValues ? In(t).ToString(Newtonsoft.Json.Formatting.None) : "{}";
            return text.Length > 4000 ? "{}" : text;
        }

        // A wish of its code's as something it can do (null: it names nothing there is, so nothing comes of it).
        Want? Wanted(LifeCreature c, LifeSpecies kind, JObject w, double[] here, double t)
        {
            string Word(string key) => w[key]?.Type == JTokenType.String ? ((string)w[key]).Trim() : "";
            string doing = Word("doing"), what = Word("what"), from = Word("from");
            var made = new Want
            {
                Doing = doing, What = what, Score = Math.Max(-2, Math.Min(3, (double?)w["score"] ?? .5)), Minutes = Math.Max(1, Math.Min(240, (double?)w["minutes"] ?? 15)),
                Run = w["run"]?.Type == JTokenType.Boolean && (bool)w["run"], Whose = Word("whose"), Why = Word("why"),
            };
            // Where: a place, someone, a point; else where what it is about is.
            if (w["to"] is JArray point && point.Count >= 2)
                made.To = new[] { (double)point[0], (double)point[1], point.Count > 2 ? (double)point[2] : here[2] };
            else if (w["to"] is JObject table && table["id"] != null)
                made.Place = (string)table["id"];
            else if (Word("to").Length > 0)
                made.Place = Word("to");
            if (made.To == null && !string.IsNullOrEmpty(made.Place))
            {
                if (_town.Place(made.Place) is LifePlace p && !p.Gone)
                    made.To = Around(c, p.At, 1.5);
                else if (PositionOf(made.Place, t) is double[] at)
                {
                    made.Target = made.Place;
                    made.Place = "";
                    made.To = Around(c, at, 1);
                }
                else
                    return null;
            }
            switch (doing)
            {
                case "follow":
                case "nuzzle":
                case "attack":
                    if (PositionOf(what, t) == null || what == c.Id)
                        return null;
                    made.Target = what;
                    var state = FolkOf(what)?.State ?? Creature(what).Body;
                    if (doing == "attack" && ShutIn(state, t))
                        return null;
                    made.Place = state.Place;
                    made.To = doing == "attack" ? Meet(c, kind, state, here, t) : Around(c, state.Walking ? state.To : state.Where(t), 1.4);
                    made.Run |= doing == "attack";
                    break;
                case "flee":
                    if (made.To == null)
                    {
                        if (!(PositionOf(what, t) is double[] from_))
                            return null;
                        made.To = Refuge(c, from_, here, _town.Place(c.Animal.Home)?.At ?? here, t);
                    }
                    break;
                case "take":
                case "eat":
                    if (what == "grass")
                        made.Doing = "graze";
                    if (what == "grass" || what == "trough" || what == "scraps")
                        break;
                    if (Goods(what) != null)
                    {
                        string place = from.Length > 0 ? from : GoodsSeen(c, kind, here, t).Where(g => g.Goods == what).OrderBy(g => g.Metres).Select(g => g.Place).FirstOrDefault();
                        if (place == null || _town.Place(place) == null)
                            return null;
                        made.Place = place;
                        made.To = Around(c, _town.Place(place).At, 1);
                        break;
                    }
                    // (Something alive: it has to be killed first.)
                    if (doing == "take" || PositionOf(what, t) == null || what == c.Id)
                        return null;
                    w["doing"] = "attack";
                    return Wanted(c, kind, w, here, t);
                case "bring":
                    if (c.Mouth.Length == 0)
                        return null;
                    break;
                case "herd":
                    if (what.Length == 0)
                        return null;
                    break;
                case "guard":
                    if (made.To == null && _town.Place(what) is LifePlace kept)
                    {
                        made.Place = what;
                        made.To = Around(c, kept.At, 2);
                    }
                    else if (made.To == null && PositionOf(what, t) is double[] ward)
                        made.To = Around(c, ward, 2);
                    break;
                case "about":
                    made.To = Around(c, made.To ?? here, 12);
                    break;
                case "go":
                    if (made.To == null)
                        return null;
                    break;
            }
            made.To = made.To ?? here;
            made.Place = made.Place ?? "";
            return made;
        }

        /// <summary>What an animal's own code may look at (see.<name>{…}): what its eyes, nose and ears reach, nothing else.</summary>
        JToken See(LifeCreature c, LifeSpecies kind, string name, JObject o, double t)
        {
            double[] here = c.Body.Where(t);
            double Num(string key, double otherwise) => o[key] != null && (o[key].Type == JTokenType.Integer || o[key].Type == JTokenType.Float) ? (double)o[key] : otherwise;
            bool Is(string key) => o[key]?.Type == JTokenType.Boolean && (bool)o[key];
            string Word(string key) => o[key]?.Type == JTokenType.String ? ((string)o[key]).Trim() : "";
            double within = Num("within", 1e9);
            bool In(double[] at) => Off(at, here) is double off && off <= within && off <= Senses(kind, here, at, t);
            switch (name)
            {
                case "people":
                    LifeHands.Fields(o, "within", "asleep", "alone", "outdoors");
                    return new JArray(Folk().Where(r => In(r.State.Where(t)) && !ShutIn(r.State, t) && (!Is("asleep") || r.State.Doing == "sleep") && (!Is("alone") || Company(r, t) == 0) && (!Is("outdoors") || !r.State.Inside))
                        .OrderBy(r => Off(r.State.Where(t), here)).Take(30).Select(r => (JToken)new JObject
                        {
                            ["id"] = r.State.Person.Id, ["name"] = r.State.Person.Name, ["at"] = P(r.State.Where(t)), ["place"] = r.State.Place, ["metres"] = Math.Round(Off(r.State.Where(t), here), 1),
                            ["doing"] = r.State.Walking ? "walking" : r.State.Doing, ["mine"] = r.State.Person.Id == c.Animal.Owner, ["alone"] = Company(r, t) == 0, ["kind"] = r.State.Person.Kind, ["mood"] = Math.Round(r.State.Mood, 2),
                        }));
                case "animals":
                {
                    LifeHands.Fields(o, "within", "species", "lost", "herd");
                    string species = Word("species"), herd = Word("herd");
                    return new JArray(_creatures.Where(x => !x.Gone && x != c && (species.Length == 0 || x.Animal.Species == species) && (herd.Length == 0 || x.Animal.Herd == herd) && (!Is("lost") || x.Lost) && In(x.Body.Where(t)))
                        .OrderBy(x => Off(x.Body.Where(t), here)).Take(30).Select(x => (JToken)new JObject
                        {
                            ["id"] = x.Id, ["name"] = x.Animal.Name, ["species"] = x.Animal.Species, ["at"] = P(x.Body.Where(t)), ["metres"] = Math.Round(Off(x.Body.Where(t), here), 1), ["doing"] = x.Body.Doing,
                            ["owner"] = x.Animal.Owner, ["herd"] = x.Animal.Herd, ["home"] = x.Animal.Home, ["lost"] = x.Lost, ["hurt"] = Math.Round(x.Hurt, 2),
                        }));
                }
                case "goods":
                    LifeHands.Fields(o, "within", "shiny", "food", "unwatched", "id");
                    return new JArray(GoodsSeen(c, kind, here, t).Where(g => g.Metres <= within && (!Is("food") || g.Food) && (!Is("unwatched") || g.Unwatched) && (!Is("shiny") || Shiny(Goods(g.Goods)))
                            && (Word("id").Length == 0 || g.Goods == Word("id")) && Holds(kind, Goods(g.Goods)))
                        .OrderBy(g => g.Metres).Take(20).Select(g => (JToken)new JObject
                        {
                            ["id"] = g.Goods, ["name"] = g.Name, ["food"] = g.Food, ["shiny"] = Shiny(Goods(g.Goods)), ["owner"] = g.Owner, ["at_place"] = g.Place, ["at"] = P(g.At), ["count"] = Math.Floor(g.Count),
                            ["metres"] = Math.Round(g.Metres, 1), ["unwatched"] = g.Unwatched,
                        }));
                case "places":
                    LifeHands.Fields(o, "within", "kind");
                    return new JArray(_town.Places.Where(p => !p.Gone && (Word("kind").Length == 0 || p.Kind == Word("kind")) && Off(p.At, here) <= within).OrderBy(p => Off(p.At, here)).Take(30).Select(p => (JToken)new JObject
                    {
                        ["id"] = p.Id, ["name"] = p.Name, ["kind"] = p.Kind, ["at"] = P(p.At), ["metres"] = Math.Round(Off(p.At, here), 1), ["open"] = p.OpenAt(HourOf(t)), ["people"] = Here(p.Id), ["watched"] = Watched(p),
                    }));
                case "fires":
                    return new JArray(_blazes.Where(b => b.Open && _buildings.ContainsKey(b.Building) && In(_buildings[b.Building].Door)).Select(b => (JToken)new JObject
                    {
                        ["place"] = b.Place, ["at"] = P(_buildings[b.Building].Door), ["metres"] = Math.Round(Off(_buildings[b.Building].Door, here), 1),
                    }));
                case "weather":
                {
                    var w = WeatherAt(t);
                    var back = new JObject { ["sky"] = w.Sky.ToString().ToLowerInvariant(), ["wet"] = w.Wet, ["wind"] = Math.Round(w.WindSpeed, 1), ["hour"] = Math.Round(HourOf(t), 2) };
                    int season = SeasonOf(DayOf(t));
                    if (season >= 0)
                        back["season"] = SeasonIds[season];
                    if (!double.IsNaN(OutdoorsAt(t)))
                        back["degrees"] = Math.Round(OutdoorsAt(t), 1);
                    return back;
                }
                default:
                    throw new Lua.LuaSandbox.HostError("an animal sees people, animals, goods, places, fires, weather");
            }
        }

        /// <summary>Whether goods catch the eye: of metal or glass, or said to shine.</summary>
        static bool Shiny(LifeGoods g) => g != null && (g.Shiny || g.Made == "metal" || g.Made == "iron" || g.Made == "gold" || g.Made == "silver" || g.Made == "glass");
    }
}
