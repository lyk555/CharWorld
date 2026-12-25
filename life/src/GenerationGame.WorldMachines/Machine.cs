using System;
using System.Collections.Generic;
using System.Linq;

namespace GenerationGame.WorldMachines
{
    /// <summary>One part: a law at work, and what hands it its force; or, at the start, something nature gives. Never changed once made.</summary>
    public sealed class MachinePart
    {
        public readonly NatureLaw Law;
        public readonly NatureGift Gift;
        public readonly MachinePart From, Also;
        /// <summary>How many parts, and which in what order: two with the same key are the same thing.</summary>
        public readonly int Count;
        public readonly string Key;

        public MachinePart(NatureGift gift)
        {
            Gift = gift;
            Key = gift.Id;
        }

        /// <summary>From may be null: a piece still without what drives it.</summary>
        public MachinePart(NatureLaw law, MachinePart from, MachinePart also = null)
        {
            Law = law;
            From = from;
            Also = also;
            Count = 1 + (from?.Count ?? 0) + (also?.Count ?? 0);
            Key = (from == null ? "_" : from.Key) + (law.Also.Length > 0 ? "+" + (also == null ? "_" : also.Key) : "") + ">" + law.Id;
            if (also != null || law.Also.Length > 0)
                Key = "(" + Key + ")";
        }

        public string Gives => Gift != null ? Gift.Kind : Law.Gives;
        /// <summary>Every joint has something on it.</summary>
        public bool Whole => Gift != null || From != null && From.Whole && (Law.Also.Length == 0 || Also != null && Also.Whole);
        /// <summary>The kind that goes on its first open joint ("" none open).</summary>
        public string Open => Gift != null ? "" : From == null ? Law.Takes : From.Open.Length > 0 ? From.Open : Law.Also.Length == 0 ? "" : Also == null ? Law.Also : Also.Open;

        /// <summary>The same with `piece` on its first open joint.</summary>
        public MachinePart With(MachinePart piece)
        {
            if (Gift != null)
                return this;
            if (From == null)
                return new MachinePart(Law, piece, Also);
            if (From.Open.Length > 0)
                return new MachinePart(Law, From.With(piece), Also);
            return Law.Also.Length == 0 ? this : new MachinePart(Law, From, Also == null ? piece : Also.With(piece));
        }

        public IEnumerable<MachinePart> All()
        {
            if (From != null)
                foreach (var p in From.All())
                    yield return p;
            if (Also != null)
                foreach (var p in Also.All())
                    yield return p;
            yield return this;
        }

        public override string ToString() => Key;
    }

    /// <summary>Something put together: what does the work, and, where it goes about, what may take some of its weight off.</summary>
    public sealed class Machine
    {
        public readonly MachinePart Main, Lifter;

        public Machine(MachinePart main, MachinePart lifter = null)
        {
            Main = main;
            Lifter = lifter;
        }

        public string Key => Lifter == null ? Main.Key : Main.Key + " & " + Lifter.Key;
        public int Count => Main.Count + (Lifter?.Count ?? 0);
        public IEnumerable<MachinePart> All() => Lifter == null ? Main.All() : Main.All().Concat(Lifter.All());
        /// <summary>It has something of this world's own in it.</summary>
        public bool Own => All().Any(p => p.Law != null && p.Law.Own || p.Gift != null && p.Gift.Own);

        public override string ToString() => Key;
    }

    /// <summary>What one part came to: what goes in, what comes out, what it is of, what it weighs, how near it is to giving way.</summary>
    public sealed class MachinePartSum
    {
        public MachinePart Part;
        public double In, Out, Level, Kilograms, Strain;
        public NatureStuff Of;
    }

    /// <summary>What a machine comes to when it runs steadily.</summary>
    public sealed class MachineSum
    {
        /// <summary>Why it does nothing ("" it runs).</summary>
        public string Why = "";
        /// <summary>What it gives: watts of its kind of use; of something that goes about, kilograms times metres a second carried.</summary>
        public double Gives;
        /// <summary>The share of the time it runs at all.</summary>
        public double Time = 1;
        /// <summary>Hours of men's work each hour of running takes (fuel, feed, minding, mending), and the hours it took to build.</summary>
        public double Costs, Built;
        public double Kilograms, Minds;
        /// <summary>Of what burns, kilograms an hour.</summary>
        public double Burns;
        /// <summary>Something that goes about: metres a second, kilograms it carries, whether it is off the ground, newtons taken off its weight.</summary>
        public double Speed, Holds, Lifts;
        public bool Goes, Floats;
        public List<MachinePartSum> Parts = new List<MachinePartSum>();
        /// <summary>The part that would give way first.</summary>
        public MachinePartSum Weakest => Parts.OrderByDescending(p => p.Strain).FirstOrDefault();
    }
}
