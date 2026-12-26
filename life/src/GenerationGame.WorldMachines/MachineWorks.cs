using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;

namespace GenerationGame.WorldMachines
{
    /// <summary>Where a machine stands and who builds it: how much of nature's gifts there is there, how true they work, what the road is like.</summary>
    public sealed class MachinePlace
    {
        /// <summary>Gifts that are other here than nature's list says (a stream that falls three metres, a hill in the wind; watts 0: none).</summary>
        public Dictionary<string, NatureGift> Gifts = new Dictionary<string, NatureGift>(StringComparer.Ordinal);
        /// <summary>How true the parts are made (NatureAt.Fit).</summary>
        public double Fit = .4;
        /// <summary>The pull a kilogram's weight takes to roll: .05 a town's street, .1 mud, .004 rails; the fastest the road bears, metres a second.</summary>
        public double Rolls = .05, Fastest = 6;
        /// <summary>How many hours of men's work iron has come down to, times the usual (a powered bellows, a hammer).</summary>
        public double IronEasier = 1;
        /// <summary>The stuffs to be had here (null: any), and by them what does instead of what a law asks for (NatureStuff.Like).</summary>
        public HashSet<string> Has;
        /// <summary>What holds at the moment asked about (night, rain ...): a part that wants what does not hold does nothing. Null: over the year.</summary>
        public NatureWhen? Now;
        /// <summary>How heavy things are, times the usual.</summary>
        public double Gravity = 1;

        public NatureGift Of(NatureGift gift) => Gifts.TryGetValue(gift.Id, out var here) ? here : gift;
    }

    /// <summary>
    /// What a machine comes to, by the laws of its world (Docs/Machines_Plan_20261223.md 5): gone through from what drives it to what it
    /// does, as it runs steadily; nobody judges it. What is joined to what is whoever thought of it's; how big, of what stuff, at what
    /// pressure, is found here (Best).
    /// </summary>
    public static class MachineWorks
    {
        public const double G = 9.81;
        const double Rider = 75, AirPull = .5 * 1.2 * 2.5;

        sealed class Run
        {
            public Nature Nature;
            public MachinePlace Place;
            public double Size, Chosen, Often = 1;
            public MachineSum Sum;
            public NatureWhen When;
            public bool Fixed;
            public double FuelAlong;
        }

        /// <summary>
        /// What it comes to at this size: `watts` taken from each thing that drives it, `chosen` the level where one is chosen (a boiler's
        /// bar). `load`: kilograms carried, by what goes about.
        /// </summary>
        public static MachineSum Sum(Nature nature, Machine machine, MachinePlace place, double watts, double chosen = 1, double load = 0)
        {
            var sum = new MachineSum();
            var run = new Run { Nature = nature, Place = place, Size = watts, Chosen = chosen, Sum = sum };
            if (!machine.Main.Whole || machine.Lifter != null && !machine.Lifter.Whole)
            {
                sum.Why = Tongue.S("有一头空着，没有东西推它");
                return sum;
            }
            var kind = nature.Kind(machine.Main.Gives);
            if (kind == null || !kind.Out)
            {
                sum.Why = Tongue.S("没接上活儿");
                return sum;
            }
            var last = Through(run, machine.Main, 0);
            double lifts = 0;
            if (sum.Why.Length == 0 && machine.Lifter != null)
                lifts = Through(run, machine.Lifter, 0).Watts;
            if (sum.Why.Length == 0 && place.Now is NatureWhen now && (run.When & ~now) != 0)
                sum.Why = Tongue.F($"眼下不是时候（得{NatureWords.When(run.When & ~now)}）");
            sum.Time = Nature.Time(run.When) * run.Often;
            if (sum.Why.Length == 0 && sum.Time <= 0)
                sum.Why = Tongue.S("各部件要的时候凑不到一块");
            if (sum.Why.Length > 0)
                return sum;
            sum.Kilograms = sum.Parts.Sum(p => p.Kilograms);
            sum.Goes = kind.Id == "go";
            sum.Gives = last.Watts;
            if (kind.Id == "lift")
                sum.Lifts = last.Watts;
            if (sum.Goes)
                Go(run, machine, last, lifts, load);
            sum.Minds += last.Unvalved ? 1 : 0;
            sum.Built = sum.Parts.Where(p => p.Of != null).Sum(p => p.Kilograms * p.Of.Hours / (p.Of.Id == "iron" ? place.IronEasier : 1)) + 4 * sum.Parts.Count;
            // Mended and built again, over some ten years of days.
            sum.Costs += sum.Minds + sum.Built / 10000;
            return sum;
        }

        static void Go(Run run, Machine machine, NatureFlow drive, double lifts, double load)
        {
            var sum = run.Sum;
            if (run.Fixed)
            {
                sum.Why = Tongue.S("钉在地上的，走不了");
                return;
            }
            bool walked = drive.Pace > 0;
            double tare = 30 + .35 * load, all = sum.Kilograms * 1.15 + tare + load + run.FuelAlong + (walked ? 0 : Rider), weight = all * G * run.Place.Gravity - lifts;
            sum.Lifts = lifts;
            sum.Floats = weight <= 0;
            weight = Math.Max(0, weight);
            bool grips = machine.Main.Law.Grips;
            if (sum.Floats && grips)
            {
                sum.Why = Tongue.S("离了地，轮子抓不着东西");
                return;
            }
            double rolls = run.Place.Rolls * weight, fastest = walked ? drive.Pace : run.Place.Fastest * (sum.Floats ? 2 : 1), lo = 0, hi = fastest;
            for (int i = 0; i < 30; ++i)
            {
                double v = (lo + hi) / 2, pull = rolls + AirPull * v * v, watts = drive.Watts;
                if (machine.Main.Law.Before)
                {
                    // Most at a third of what blows; none when it goes as fast.
                    double part = v / Math.Max(.1, machine.Main.From.Gift != null ? run.Place.Of(machine.Main.From.Gift).Level : drive.Level);
                    if (part >= 1)
                    {
                        hi = v;
                        continue;
                    }
                    watts *= 6.75 * part * (1 - part) * (1 - part);
                    pull = rolls;
                }
                if (pull * v <= watts && (!grips || pull <= .35 * weight))
                    lo = v;
                else
                    hi = v;
            }
            sum.Speed = lo;
            sum.Holds = load;
            sum.Gives = load * lo;
            if (lo < .2)
                sum.Why = Tongue.S("推不动自己");
        }

        static double Off(double level, double wants) => wants <= 0 || level <= 0 ? 1 : Math.Min(level / wants, wants / level);

        static NatureFlow Through(Run run, MachinePart part, double wanted)
        {
            var sum = run.Sum;
            var flow = new NatureFlow();
            if (sum.Why.Length > 0)
                return flow;
            if (part.Gift != null)
            {
                var gift = run.Place.Of(part.Gift);
                double units = gift.Unit > 0 ? run.Size / gift.Unit : 0;
                if (gift.Whole)
                    units = Math.Max(1, Math.Round(units));
                flow.Watts = gift.Whole ? units * gift.Unit : run.Size;
                if (flow.Watts > gift.Watts)
                {
                    flow.Watts = gift.Watts;
                    units = gift.Unit > 0 ? flow.Watts / gift.Unit : 0;
                }
                if (flow.Watts <= 0)
                {
                    sum.Why = Tongue.F($"这儿没有{gift.Name}");
                    return flow;
                }
                flow.Level = gift.Level;
                flow.Pace = gift.Pace;
                flow.Uneven = gift.Kind == "push";
                sum.Costs += units * gift.Costs;
                double burns = flow.Watts * gift.Weighs;
                sum.Burns += burns;
                run.FuelAlong += 4 * burns;
                run.When |= gift.When;
                run.Often = Math.Min(run.Often, gift.Often);
                run.Fixed |= gift.Fixed;
                sum.Parts.Add(new MachinePartSum { Part = part, In = flow.Watts, Out = flow.Watts, Level = flow.Level, Kilograms = flow.Watts * gift.Stands, Of = run.Nature.Stuff(gift.Stuff) });
                return flow;
            }
            var law = part.Law;
            var came = Through(run, part.From, law.Gears ? wanted > 0 ? wanted : law.Wants : law.Wants);
            var second = law.Also.Length > 0 ? Through(run, part.Also, 0) : new NatureFlow();
            if (sum.Why.Length > 0)
                return flow;
            if (part.From.Gives != law.Takes || law.Also.Length > 0 && part.Also.Gives != law.Also)
            {
                sum.Why = Tongue.S("接不上");
                return flow;
            }
            if (law.Needs > 0 && came.Level < law.Needs)
            {
                sum.Why = Tongue.F($"{law.Name}：劲不够强");
                return flow;
            }
            double watts = came.Watts + second.Watts, fit = run.Place.Fit;
            // Of what stands it: the cheapest.
            MachinePartSum best = null;
            double cost = double.MaxValue, share = 0;
            var has = run.Place.Has;
            for (int i = 0, all = has == null ? law.Of.Length : run.Nature.Stuffs.Count; i < all; ++i)
            {
                // (Where one looks to what there is: those asked for, and what does instead.)
                var of = has == null ? run.Nature.Stuff(law.Of[i]) : run.Nature.Stuffs[i];
                if (of == null || has != null && (!has.Contains(of.Id) || Array.IndexOf(law.Of, of.Id) < 0 && (of.Like.Length == 0 || Array.IndexOf(law.Of, of.Like) < 0)))
                    continue;
                var at = new NatureAt { Watts = watts, Level = came.Level, Chosen = run.Chosen, Of = of, Fit = fit };
                double strain = 0;
                // (What water cools stands more than its stuff does; the rest is as hot as what comes to it.)
                if (law.Takes == "heat" && law.Stands == null && of.Gives < came.Level)
                    continue;
                if (law.Stands != null)
                {
                    strain = run.Chosen / Math.Max(1e-9, law.Stands(at));
                    if (strain > 1)
                        continue;
                }
                double kilograms = Math.Max(law.Least, law.MassBy != null ? law.MassBy(at) : watts / law.Most);
                double hours = kilograms * of.Hours / (of.Id == "iron" ? run.Place.IronEasier : 1);
                if (hours >= cost)
                    continue;
                cost = hours;
                share = law.ShareBy != null ? law.ShareBy(at) : law.Share;
                best = new MachinePartSum { Part = part, In = watts, Of = of, Kilograms = kilograms, Strain = strain };
                best.Level = law.Stands != null ? run.Chosen : law.LevelBy != null ? law.LevelBy(at) : law.GivesLevel > 0 ? law.GivesLevel : came.Level * law.Raises;
            }
            if (best == null)
            {
                sum.Why = Tongue.F($"{law.Name}：没有吃得住的料（要{string.Join(Tongue.S("、"), law.Of.Select(s => run.Nature.Stuff(s)?.Name ?? s))}）");
                return flow;
            }
            if (law.Gears && wanted > 0)
                best.Level = Math.Max(came.Level / 10, Math.Min(came.Level * 10, wanted));
            share *= 1 - law.Tight * (1 - fit);
            share *= Math.Sqrt(Off(came.Level, law.Gears ? 0 : law.Wants));
            if (law.WantsEven && came.Uneven)
                share *= .4;
            flow.Watts = watts * Math.Max(0, share);
            flow.Level = best.Level;
            flow.Uneven = law.Blows || came.Uneven && !law.Evens;
            flow.Unvalved = law.WantsValve ? !came.Unvalved && !HasValve(part.From) : came.Unvalved;
            flow.Pace = came.Pace;
            best.Out = flow.Watts;
            sum.Parts.Add(best);
            sum.Minds += law.Minds;
            run.When |= law.When;
            run.Often = Math.Min(run.Often, law.Often);
            run.Fixed |= law.Fixed;
            return flow;
        }

        static bool HasValve(MachinePart part) => part?.Law != null && part.Law.Valves;

        static readonly double[] Pressures = { .1, .2, .35, .6, 1, 1.6, 2.5, 4, 6, 9 }, Loads = { 60, 120, 250, 500, 900, 1500, 2500, 4000 };

        /// <summary>
        /// The size, pressure and load at which it is worth most by `worth` (of what it comes to): looked for in steps as wide as a
        /// village can build, then closer about the best. Null: it does nothing at any.
        /// </summary>
        public static MachineSum Best(Nature nature, Machine machine, MachinePlace place, Func<MachineSum, double> worth, out double value)
        {
            MachineSum best = null;
            value = double.MinValue;
            if (!machine.Main.Whole)
                return null;
            bool chosen = false, goes = machine.Main.Gives == "go", burns = false;
            foreach (var p in machine.All())
            {
                chosen |= p.Law?.Stands != null;
                burns |= p.Gift != null && p.Gift.Weighs > 0;
            }
            // (What is made of heat takes far more in than comes out.)
            int sizes = burns ? 24 : 19, pressures = chosen ? Pressures.Length : 1, loads = goes ? Loads.Length : 1;
            var tried = new HashSet<int>();
            int bestS = -1, bestP = 0, bestL = 0;
            double top = double.MinValue;
            void At(int s, int p, int l)
            {
                if (s < 0 || p < 0 || l < 0 || s >= sizes || p >= pressures || l >= loads || !tried.Add(s * 1000 + p * 20 + l))
                    return;
                var sum = Sum(nature, machine, place, 40 * Math.Pow(1.6, s), chosen ? Pressures[p] : 1, goes ? Loads[l] : 0);
                if (sum.Why.Length > 0)
                    return;
                double v = worth(sum);
                if (v <= top)
                    return;
                top = v;
                best = sum;
                (bestS, bestP, bestL) = (s, p, l);
            }
            for (int s = 0; s < sizes; s += 2)
                for (int p = 0; p < pressures; p += 3)
                    for (int l = 0; l < loads; l += 2)
                        At(s, p, l);
            for (int from = -1; from != bestS * 1000 + bestP * 20 + bestL && bestS >= 0;)
            {
                from = bestS * 1000 + bestP * 20 + bestL;
                var (s, p, l) = (bestS, bestP, bestL);
                for (int ds = -1; ds <= 1; ++ds)
                    for (int dp = -1; dp <= 1; ++dp)
                        for (int dl = -1; dl <= 1; ++dl)
                            At(s + ds, p + dp, l + dl);
            }
            value = top;
            return best;
        }

        /// <summary>Why it does nothing, at a middling size ("" it does something).</summary>
        public static string Why(Nature nature, Machine machine, MachinePlace place) => Sum(nature, machine, place, 2000, 1, 250).Why;
    }
}
