using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// A house going up (Docs/SocialSim_Architecture_20261204.md 32, M6; WorldRunning plan 8): on which plot, whose, what in their words,
    /// its place in the world (a building site people go and work at), which stage it is at and how much of it is done (worker-hours),
    /// when it was begun and whether it is finished (then it is the owner's household's home).
    /// </summary>
    public sealed class LifeSite
    {
        public string Plot = "", Owner = "", What = "", Place = "";
        public int Stage;
        public double Done, Began;
        public bool Finished;
        /// <summary>Stopped for good: the land was taken from under it (the player's own building came over the plot).</summary>
        public bool Cancelled;
        /// <summary>A burnt building repaired as it was (its id; "" for a new house), and how much of the work of a house it is (0 or 1: all).</summary>
        public string Repair = "";
        public double Scale;
        /// <summary>The material made here it goes up with ("" what the ship brings), and how many times as fast.</summary>
        public string With = "";
        public double Faster = 1;
    }

    public sealed partial class LifeWorld
    {
        /// <summary>The stages of a house, in order (the first, getting the materials, is paid for when it is begun).</summary>
        public static readonly IReadOnlyList<string> SiteStages = new[] { Tongue.S("备料"), Tongue.S("打地基"), Tongue.S("起墙"), Tongue.S("上梁"), Tongue.S("封顶") };

        /// <summary>Worker-hours a stage takes (one man alone: two days of work a stage).</summary>
        public const double StageHours = 16;

        /// <summary>What the materials cost (coins, paid when it is begun: they leave the town).</summary>
        public const double BuildCost = 40;

        readonly List<LifeSite> _sites = new List<LifeSite>();

        /// <summary>The houses begun, finished or not.</summary>
        public IReadOnlyList<LifeSite> Sites => _sites;

        /// <summary>Plots no longer to be built on (the player's own building came over them; WorldPeople says so).</summary>
        public readonly HashSet<string> BlockedPlots = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>The plots free to build on now.</summary>
        public IEnumerable<LifePlot> FreePlots => _town.Plots.Where(p => !BlockedPlots.Contains(p.Id) && _sites.All(s => s.Plot != p.Id));

        /// <summary>Someone's house going up (not finished), or null.</summary>
        public LifeSite SiteOf(string owner) => _sites.FirstOrDefault(s => s.Owner == owner && !s.Finished);

        /// <summary>Whether this names a plot of the town's.</summary>
        public bool IsPlot(string id) => !string.IsNullOrEmpty(id) && _town.Plots.Any(p => p.Id == id);

        /// <summary>
        /// A plot named where a place is meant (a mind says "work at plot.east"): the site or house on it, the latest; "" for land
        /// with nothing on it; anything else as it is.
        /// </summary>
        public string PlaceOnPlot(string at)
        {
            if (!IsPlot(at))
                return at;
            var site = _sites.LastOrDefault(s => s.Plot == at && !s.Cancelled);
            return site != null ? site.Place : "";
        }

        LifeSite SiteAt(string place) => _sites.FirstOrDefault(s => s.Place == place && !s.Finished);

        /// <summary>A place come to be while the world goes (a building site): its turns are kept like the others'.</summary>
        void AddPlace(LifePlace place)
        {
            place.OfTheWorld = true;
            _town.Places.Add(place);
            Array.Resize(ref _placeNext, _town.Places.Count);
            _placeNext[_placeNext.Length - 1] = double.PositiveInfinity;
        }

        /// <summary>Someone begins a house on a plot as the referee's "build" would (development, a tool): why not, or "".</summary>
        public string BeginHouse(string owner, string plotId, string what, double t) =>
            _byId.TryGetValue(owner ?? "", out var r) && !r.Gone ? Build(r, plotId, what, t) : "no one \"" + owner + "\"";

        /// <summary>Someone begins a house on a plot (the referee's "build"): why not, or "".</summary>
        // By the rules, once a day (with minds, whoever wants a house decides it themselves): somebody grown who lives in another's house
        // looks for one of their own when they have the means: an empty one, else one is begun on free land, one in the town at a time.
        void MaybeBuild(Resident r, double t)
        {
            if (_town.Plots.Count == 0 || !RulesDecide)
                return;
            var s = r.State;
            var p = s.Person;
            if (!AdultNow(r) || s.Retired || Sick(r, t) || Aging && AgeOf(r, t) > _town.Ages.Old * .95 || s.Money < BuildCost + 15 || _sites.Any(x => !x.Finished && x.Repair.Length == 0))
                return;
            var home = _town.Place(p.Home);
            if (home != null)
            {
                bool Ours(Resident x) => x == r || s.Spouse.Length > 0 && x.State.Person.Id == s.Spouse;
                var others = Household(r).Where(x => !Ours(x) && AdultNow(x)).ToList();
                // Whose the house is stays: its keeper, else who has been about the longest. Whoever lives over their work does too.
                if (others.Count == 0 || home.Keeper == p.Id || s.Spouse.Length > 0 && home.Keeper == s.Spouse || _town.Place(p.Work) is LifePlace work && (work.Id == home.Id || work.Building.Length > 0 && work.Building == home.Building))
                    return;
                if (home.Keeper.Length == 0 && (Aging ? others.All(x => x.State.Born >= s.Born) : others.All(x => x.Index > r.Index)))
                    return;
            }
            if (Hash(r.Index, DayOf(t), 0, 333) >= .25)
                return;
            var lived = new HashSet<string>(_people.Where(x => !x.Gone).Select(x => x.State.Person.Home), StringComparer.Ordinal);
            var empty = _town.Places.Where(x => !x.Gone && x.Kind == "home" && !lived.Contains(x.Id) && !Unlivable(x.Building)).OrderBy(x => Far(s.To, x)).ThenBy(x => x.Id, StringComparer.Ordinal).FirstOrDefault();
            if (empty != null)
                MoveTo(r, empty, t);
            else if (FreePlots.FirstOrDefault() is LifePlot plot && Build(r, plot.Id, Tongue.S("自己住的房子"), t).Length == 0 && Aging)
                Chronicled("house", p.Id, "", Tongue.F($"{Name(p.Id)}攒够了料钱，在{(plot.Name.Length > 0 ? plot.Name : plot.Id)}动工盖房。"), t);
        }

        string Build(Resident owner, string plotId, string what, double t)
        {
            var plot = _town.Plots.FirstOrDefault(p => p.Id == plotId);
            string id = owner.State.Person.Id;
            if (plot == null)
                return "no plot \"" + plotId + "\"";
            if (!FreePlots.Contains(plot))
                return plot.Id + " is not free";
            if (SiteOf(id) != null)
                return "already building";
            if (owner.State.Money < BuildCost)
                return $"materials cost {BuildCost:0}, has {owner.State.Money:0}";
            owner.State.Money -= BuildCost;
            // Of a material made here, when there is one: half of what it costs goes to whoever makes it, not out of the town.
            var material = MaterialHere(owner);
            if (material is ValueTuple<LifeGoods, Resident> of)
                of.Item2.State.Money += BuildCost * .5;
            var place = new LifePlace { Id = "site." + plot.Id, Name = Tongue.F($"{Name(id)}家的工地"), Kind = "site", At = (double[])plot.At.Clone() };
            AddPlace(place);
            _sites.Add(new LifeSite { Plot = plot.Id, Owner = id, What = (what ?? "").Trim(), Place = place.Id, Stage = 1, Began = t, With = material?.Goods.Id ?? "", Faster = material?.Goods.Does.BuildsFaster ?? 1 });
            Spread("build", id, Tongue.F($"{Name(id)}在{(plot.Name.Length > 0 ? plot.Name : plot.Id)}动工盖房了{(string.IsNullOrWhiteSpace(what) ? Tongue.S("。") : Tongue.F($"：{what.Trim()}。"))}"), place.Id, t, .7);
            return "";
        }

        /// <summary>
        /// Development and tools: the house going up on a plot is finished now (the owners move in, as when the work is done). Why
        /// not, or "".
        /// </summary>
        public string FinishHouse(string plotId, double t)
        {
            var site = _sites.FirstOrDefault(s => s.Plot == plotId && !s.Finished);
            if (site == null)
                return "no house going up on \"" + plotId + "\"";
            site.Stage = SiteStages.Count;
            FinishSite(site, t);
            return "";
        }

        /// <summary>Work done at a building site (anyone working there): stage by stage; nothing in the rain; finished, the owners move in.</summary>
        void Builds(Resident r, double hours, double t)
        {
            var site = SiteAt(r.State.Place);
            if (site == null || hours <= 0 || WeatherAt(t).Wet)
                return;
            site.Done += hours;
            double stage = StageHours * (site.Scale > 0 ? site.Scale : 1) / Math.Max(1, site.Faster);
            while (!site.Finished && site.Done >= stage)
            {
                site.Done -= stage;
                site.Stage++;
                if (site.Stage >= SiteStages.Count)
                    FinishSite(site, t);
                else if (site.Repair.Length == 0)
                    Spread("build", site.Owner, Tongue.F($"{Name(site.Owner)}家的房子{SiteStages[site.Stage - 1]}完了，在{SiteStages[site.Stage]}。"), site.Place, t, .35);
            }
        }

        /// <summary>
        /// A plot is no longer free (the player built over it, M6: the god's building and the town's meet): no house begins there now; one
        /// going up there stops for good, whoever was hired for it is done, its owner has something to make of it, the town hears.
        /// </summary>
        void PlotTaken(string plotId, string why, double t)
        {
            BlockedPlots.Add(plotId);
            var site = _sites.FirstOrDefault(s => s.Plot == plotId && !s.Finished);
            if (site == null)
                return;
            site.Finished = true;
            site.Cancelled = true;
            if (_town.Place(site.Place) is LifePlace place)
                place.Name = Tongue.F($"{Name(site.Owner)}家废了的工地");
            foreach (var hand in _people.Where(x => !x.Gone && x.State.Person.Work == site.Place).ToList())
                EndWork(hand);
            var plot = _town.Plots.First(p => p.Id == plotId);
            string text = Tongue.F($"{Name(site.Owner)}在{(plot.Name.Length > 0 ? plot.Name : plot.Id)}盖到一半的房子盖不成了：地上起了别的{(why.Length > 0 ? Tongue.F($"（{why}）") : "")}。");
            if (_byId.TryGetValue(site.Owner, out var owner))
                owner.State.Mood = Math.Max(-1, owner.State.Mood - .4);
            Spread("build", site.Owner, text, site.Place, t, .8);
            // The owner is told, wherever he is (asleep: he wakes to it, and his night has it).
            if (owner != null && _news.LastOrDefault() is LifeNews told && told.Text == text && !HasHeard(owner.State, told))
                Hear(owner, told, "", false, t, "");
            React(site.Owner, Tongue.F($"你在{(plot.Name.Length > 0 ? plot.Name : plot.Id)}盖的房子盖不成了：那块地上起了别的{(why.Length > 0 ? Tongue.F($"（{why}）") : "")}，料钱白花了。"), "", site.Place, t);
        }

        // Not grown yet, and theirs or their spouse's.
        bool ChildOf(Resident x, Resident of)
        {
            if (AdultNow(x))
                return false;
            string id = of.State.Person.Id, other = of.State.Spouse;
            bool Is(string parent) => parent.Length > 0 && (parent == id || parent == other);
            return Is(x.State.Mother) || Is(x.State.Father);
        }

        void FinishSite(LifeSite site, double t)
        {
            site.Finished = true;
            if (site.Repair.Length > 0)
            {
                Repaired(site, t);
                return;
            }
            var place = _town.Place(site.Place);
            if (place == null || !_byId.TryGetValue(site.Owner, out var owner))
                return;
            place.Kind = "home";
            place.Inside = true;
            place.Name = Tongue.F($"{Name(site.Owner)}家");
            // The house as the scene has it: gone into by its door, when the scene's code has said where it is.
            if (_town.HousePrefix.Length > 0)
            {
                place.Building = _town.HousePrefix + site.Plot;
                if (_town.WaysInto.TryGetValue(place.Building, out var ways) && ways.Count > 0)
                {
                    place.Ways = ways.ToList();
                    place.At = (double[])ways[0].Outside.Clone();
                }
            }
            // The household moves in; whoever was hired for it is done there.
            string old = owner.State.Person.Home;
            foreach (var x in _people.Where(x => !x.Gone && (x == owner || old.Length > 0 && x.State.Person.Home == old && (x.State.Spouse == site.Owner || ChildOf(x, owner)))).ToList())
                x.State.Person.Home = place.Id;
            foreach (var hand in _people.Where(x => !x.Gone && x.State.Person.Work == place.Id).ToList())
                EndWork(hand);
            _restHabits.Clear();
            Spread("build", site.Owner, Tongue.F($"{Name(site.Owner)}家的新房盖好了，搬进去了。"), place.Id, t, .8);
        }
    }
}
