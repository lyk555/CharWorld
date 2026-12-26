using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldLife
{
    /// <summary>
    /// Something the player had built, pulled down or moved while the town stood still: its name, which of the three, where it is (gone:
    /// where it was), how wide and high it is, and points of the floor round it where one can stand and look (the host's: it has the ground).
    /// </summary>
    public sealed class LifeStood
    {
        public const string New = "new", Gone = "gone", Moved = "moved";
        public string Name = "", How = New;
        public double[] At = { 0, 0, 0 };
        public double Wide, High;
        public List<double[]> Round = new List<double[]>();
    }

    public sealed partial class LifeWorld
    {
        /// <summary>Metres from which something new is seen by whoever is out of doors, and by how many times its height farther.</summary>
        const double StandsSeen = 60, StandsHigh = 4;
        /// <summary>Metres within which it is beside somebody's home or work, and how many are asked what they make of it.</summary>
        const double StandsBeside = 25;
        const int StandsAsked = 6, StandsNews = 6, StandsLookers = 36;

        // What is still to be put to the minds of those it touches (they may be opened only after the town is: Advance).
        readonly List<LifeReactAsk> _touched = new List<LifeReactAsk>();

        /// <summary>
        /// What stands in the world is not what stood there: whoever is out of doors and near enough sees it, and it goes round from them as
        /// news does; the curious go and look; those whose home or work it was, or who have it beside them now, have something to make of it
        /// (with minds). Said before the town's code as it is now is taken (TakeTown), while their homes are still the ones they had.
        /// </summary>
        public void StandsNow(IReadOnlyList<LifeStood> changed)
        {
            double t = Now;
            var gone = new HashSet<string>(changed.Where(c => c.How == LifeStood.Gone).Select(c => c.Name), StringComparer.Ordinal);
            var names = new HashSet<string>(changed.Select(c => c.Name), StringComparer.Ordinal);
            var left = changed.ToList();
            int told = 0;
            while (left.Count > 0 && told++ < StandsNews)
            {
                // What was done in one spot is one piece of news.
                var first = left[0];
                var here = left.Where(c => c.How == first.How && Math.Sqrt(Far2(c.At, first.At)) <= StandsSeen).ToList();
                left.RemoveAll(here.Contains);
                var near = _town.Places.Where(p => !p.Gone && p.Kind != "home" && p.Kind != "site" && !names.Contains(p.Building) && Math.Sqrt(Far2(p.At, first.At)) <= 2 * StandsSeen)
                    .OrderBy(p => Far2(p.At, first.At)).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault();
                string what = string.Join(Tongue.S("、"), here.Select(c => Plain(c.Name)).Distinct().Take(3)) + (here.Select(c => Plain(c.Name)).Distinct().Count() > 3 ? Tongue.F($"这些，一共 {here.Count} 处") : "");
                string by = near != null && PlaceName(near.Id).Length > 0 ? Tongue.F($"{PlaceName(near.Id)}那边") : "";
                string text = first.How == LifeStood.Gone ? Tongue.F($"{by}的{what}没了。") : first.How == LifeStood.Moved ? Tongue.F($"{what}挪了地方{(by.Length > 0 ? Tongue.F($"，如今在{by}") : "")}。") : Tongue.F($"{by}新起了{what}。");
                if (first.How == LifeStood.Gone && by.Length == 0)
                    text = Tongue.F($"{what}没了。");
                var news = NewNews("happen", "", "", near?.Id ?? "", t, 0, .8, false, text);

                // Who sees it: awake and out of doors, as far as it is seen.
                double reach = StandsSeen + StandsHigh * here.Max(c => c.High) + here.Max(c => c.Wide) / 2;
                var saw = _people.Where(r => !r.Gone && r.AtSea.Length == 0 && r.State.Doing != "sleep" && (r.State.Walking || !r.State.Inside))
                    .Select(r => (R: r, Far: Math.Sqrt(here.Min(c => Far2(r.State.Where(t), c.At))))).Where(x => x.Far <= reach).OrderBy(x => x.Far).ThenBy(x => x.R.Index).ToList();
                foreach (var x in saw)
                    Hear(x.R, news, "", true, t, "");
                if (_player != null)
                    Hear(_player, news, "", true, t, "");

                // Whom it touches: whose home or work it was, else who has it beside them; the nearest first.
                var touched = new List<(Resident R, double Far, string What)>();
                foreach (var r in _people.Where(r => !r.Gone))
                {
                    var p = r.State.Person;
                    LifePlace home = _town.Place(p.Home), work = _town.Place(p.Work);
                    bool mine = home != null && here.Any(c => c.Name == home.Building), job = work != null && here.Any(c => c.Name == work.Building);
                    if (first.How != LifeStood.New && (mine || job))
                    {
                        string lost = mine ? Tongue.S("你的家") : Tongue.F($"你干活的{PlaceName(work.Id)}");
                        if (first.How == LifeStood.Gone)
                            r.State.Mood = Math.Max(-1, r.State.Mood - .4);
                        touched.Add((r, mine ? -2 : -1, first.How == LifeStood.Gone ? Tongue.F($"{lost}没了：好端端的房子，一转眼就不在了。") : Tongue.F($"{lost}挪了地方，整栋挪的{(by.Length > 0 ? Tongue.F($"，如今在{by}") : "")}。")));
                        continue;
                    }
                    double Beside(LifePlace of) => of == null || of.Gone || gone.Contains(of.Building) ? double.PositiveInfinity : here.Min(c => Math.Sqrt(Far2(of.At, c.At)) - c.Wide / 2);
                    double h = Beside(home), w = Beside(work);
                    // (Whoever keeps a shop minds what comes up beside it more than whoever works there.)
                    if (work != null && work.Keeper == p.Id)
                        w -= StandsBeside;
                    if (Math.Min(h, w) <= (work != null && work.Keeper == p.Id ? 0 : StandsBeside))
                        touched.Add((r, Math.Min(h, w), Tongue.F($"{(w <= h ? (work.Keeper == p.Id ? Tongue.F($"你的{PlaceName(work.Id)}") : Tongue.F($"你干活的{PlaceName(work.Id)}")) : Tongue.S("你家"))}边上{(first.How == LifeStood.Gone ? Tongue.F($"的{what}没了。") : first.How == LifeStood.Moved ? Tongue.F($"如今立着{what}，是从别处挪来的。") : Tongue.F($"一转眼立起了{what}，原先没有的。"))}")));
                }
                foreach (var x in touched.OrderBy(x => x.Far).ThenBy(x => x.R.Index).Take(StandsAsked))
                {
                    Hear(x.R, news, "", true, t, "");
                    if (_touched.All(q => q.Who != x.R.State.Person.Id))
                        _touched.Add(new LifeReactAsk { Who = x.R.State.Person.Id, What = x.What, Place = x.R.State.Place, Time = t });
                }

                // The curious go and look, as many as there is room for round it.
                var spots = here.SelectMany(c => c.Round.Select(p => (At: p, Of: c))).ToList();
                if (near == null || spots.Count == 0)
                    continue;
                var stood = new List<double[]>();
                foreach (var (r, far) in saw)
                {
                    if (stood.Count >= StandsLookers || spots.Count == 0)
                        break;
                    var s = r.State;
                    if (s.Person.Habit.Count == 0 || r.Looking != null || r.FireDuty.Length > 0 || Sick(r, t) || Hash(r.Index, news.Id, 0, 351) >= .25 + .55 * s.Person.Trait("curious"))
                        continue;
                    // On the side they come from, rather near it than far off, and sooner beside somebody who stands there already than alone: people look on in knots.
                    double[] from = s.Where(t);
                    double Dear((double[] At, LifeStood Of) x)
                    {
                        int mates = stood.Count(q => Far2(q, x.At) < 2.2 * 2.2);
                        return Math.Sqrt(Far2(from, x.At)) + 1.5 * Math.Sqrt(Far2(x.Of.At, x.At)) - (mates == 0 ? 0 : mates <= 3 ? 9 + mates : 12 - 4 * (mates - 3));
                    }
                    var best = spots.OrderBy(Dear).First();
                    var (at, of) = best;
                    stood.Add(at);
                    spots.RemoveAll(x => Far2(x.At, at) < .9 * .9);
                    r.Looking = new LifeSpot { Id = "look." + s.Person.Id, Place = near.Id, Kind = "look", At = at, Face = Math.Atan2(of.At[1] - at[1], of.At[0] - at[0]) * 180 / Math.PI };
                    r.LookUntil = t + (25 + 45 * Hash(r.Index, news.Id, 1, 352)) * Minute;
                    if (r.Present && !s.Walking && (s.Talk == null || !s.Talk.On(t)) && r.Next > t + Minute)
                        Queue(r, t + Minute * (1 + 3 * Hash(r.Index, news.Id, 2, 353)));
                }
            }
        }

        // A second house of a name is "name 2" to the program, and the name to them.
        static string Plain(string name)
        {
            int at = name.LastIndexOf(' ');
            return at > 0 && at < name.Length - 1 && name.Skip(at + 1).All(char.IsDigit) ? name.Substring(0, at) : name;
        }

        /// <summary>What someone gone to look at something new does next: stands before it a while.</summary>
        Choice? LookChoice(Resident r, double t)
        {
            if (r.Looking == null)
                return null;
            if (t >= r.LookUntil || Sick(r, t) || !(_town.Place(r.Looking.Place) is LifePlace place) || place.Gone)
            {
                r.Looking = null;
                return null;
            }
            return new Choice { Place = place, Spot = r.Looking, Doing = "look", Why = LifeWhy.Look, Until = r.LookUntil, Score = 8 };
        }

        // Those it touches are asked, once there are minds to ask.
        void Touched()
        {
            foreach (var x in _touched)
                React(x.Who, x.What, x.Other, x.Place, Now);
            _touched.Clear();
        }
    }
}
