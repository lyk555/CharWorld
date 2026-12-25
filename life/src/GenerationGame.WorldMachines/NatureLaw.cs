using System;
using System.Collections.Generic;

namespace GenerationGame.WorldMachines
{
    /// <summary>
    /// A kind of force that can be handed from one part to the next (Docs/Machines_Plan_20261223.md 4.1): so many watts of it, and how
    /// strong it is (its level: turns a minute, strokes a minute, degrees, bar, metres a second, metres of fall). Or, at the end, what
    /// the world can show and use (Out): flour ground, water lifted, light, going along, weight taken off.
    /// </summary>
    public sealed class NatureKind
    {
        public string Id = "", Name = "", Level = "";
        /// <summary>One of the ends the world knows what to do with; nothing takes it further.</summary>
        public bool Out;
        /// <summary>This world's own: nobody's books have it.</summary>
        public bool Own;

        public override string ToString() => Id;
    }

    /// <summary>When a law holds.</summary>
    [Flags]
    public enum NatureWhen
    {
        Always = 0, Night = 1, Day = 2, Rain = 4, Dry = 8, Cold = 16, Warm = 32,
    }

    /// <summary>What comes along to a part: watts, level, and what is to be known of the way it came.</summary>
    public struct NatureFlow
    {
        public double Watts, Level;
        /// <summary>It comes in blows, not evenly (off a crank with no flywheel); a hand must let it in and out each stroke (no valve).</summary>
        public bool Uneven, Unvalved;
        /// <summary>The fastest whatever pulls can walk, metres a second (0: nothing walks).</summary>
        public double Pace;
    }

    /// <summary>What a law is asked about: what comes in, what the part is of, how well it is made.</summary>
    public struct NatureAt
    {
        public double Watts, Level;
        /// <summary>The level it is built to give, where that is for whoever builds it to choose (a boiler's pressure).</summary>
        public double Chosen;
        public NatureStuff Of;
        /// <summary>How true the parts are made: 0 hewn with an axe .. 1 bored on a good lathe.</summary>
        public double Fit;
    }

    /// <summary>
    /// One law of a world's nature: something, of some stuff, at some time, turns one kind of force into another, so much of it. Real
    /// ones and made-up ones are the same kind of row (NatureReal, NatureMadeUp); a formula stands where a number will not do.
    /// </summary>
    public sealed class NatureLaw
    {
        public string Id = "", Name = "";
        public string Takes = "", Gives = "";
        /// <summary>A second kind that must come in with it ("" none).</summary>
        public string Also = "";
        /// <summary>What such a part can be of (ids); the cheapest that stands it is taken.</summary>
        public string[] Of = Array.Empty<string>();
        public NatureWhen When;
        /// <summary>How much of what comes in comes out (watts of watts; newtons of watts where it gives "lift").</summary>
        public double Share = .8;
        /// <summary>How much of that is lost in a part made badly (0 none .. 1 all of it).</summary>
        public double Tight;
        /// <summary>Watts in a kilogram of the part can take: a stronger one is a bigger one.</summary>
        public double Most = 50;
        /// <summary>The least a part of it weighs, kilograms.</summary>
        public double Least = 2;
        /// <summary>The level it wants to be driven at (0: any); the level it gives (0: as many times what came in as Raises says).</summary>
        public double Wants, GivesLevel, Raises = 1;
        /// <summary>The level that comes in must be at least this.</summary>
        public double Needs;
        public Func<NatureAt, double> ShareBy, MassBy, LevelBy;
        /// <summary>Whoever builds it chooses the level it gives, up to what this says it stands (null: nothing to choose).</summary>
        public Func<NatureAt, double> Stands;
        /// <summary>It turns fast to slow or slow to fast, to what is wanted next; it evens what comes in blows; it lets in and out by itself.</summary>
        public bool Gears, Evens, Valves;
        /// <summary>What comes out of it comes in blows; it must be let in and out.</summary>
        public bool Blows, WantsValve;
        /// <summary>It must be even (a millstone); it stands on the ground and goes nowhere.</summary>
        public bool WantsEven, Fixed;
        /// <summary>It goes along by holding on to the ground (a driven wheel): off the ground it has nothing to hold.</summary>
        public bool Grips;
        /// <summary>It is pushed along by what goes past it (a sail before the wind): the faster it goes, the less there is.</summary>
        public bool Before;
        /// <summary>The share of the time it serves, by the way things are (the wind blows where one is going).</summary>
        public double Often = 1;
        /// <summary>Hands it takes to mind it.</summary>
        public double Minds;
        /// <summary>The town knows it from before.</summary>
        public bool Old;
        public bool Own;
        /// <summary>How plainly it is to be seen where it happens (0 nobody would ever notice .. 1 anyone would).</summary>
        public double Shows = 1;
        /// <summary>What someone sees who sees it happen, in plain words ("" put together from the rest: NatureWords.Sight).</summary>
        public string Sight = "";

        public override string ToString() => Id;
    }

    /// <summary>What nature gives by itself: a stream's fall, the wind, what a man or a horse can do, wood and coal to burn, a stuff that gives something off.</summary>
    public sealed class NatureGift
    {
        public string Id = "", Name = "", Kind = "";
        /// <summary>The most of it there is where one stands (watts); its level.</summary>
        public double Watts = 1e9, Level = 1;
        /// <summary>Hours of a man's work it costs, an hour each unit of Unit watts (a horse's feed, a kilogram of coal); it comes in whole units (hands, horses).</summary>
        public double Costs, Unit;
        public bool Whole;
        /// <summary>Kilograms to have along for an hour of a watt (fuel), and for a unit of it as it stands (stuff that gives off).</summary>
        public double Weighs, Stands;
        public double Pace;
        /// <summary>The share of the time there is enough of it.</summary>
        public double Often = 1;
        public NatureWhen When;
        /// <summary>Only on the spot (a stream).</summary>
        public bool Fixed;
        public bool Own;
        public string Stuff = "";

        public NatureGift At(double watts, double level)
        {
            var c = (NatureGift)MemberwiseClone();
            c.Watts = watts;
            c.Level = level;
            return c;
        }

        public override string ToString() => Id;
    }
}
