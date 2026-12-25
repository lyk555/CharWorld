namespace GenerationGame.WorldEco
{
    /// <summary>What a kind's own rule is given of the patches it is asked for, many at once; the arrays are the caller's to read, not to keep.</summary>
    public sealed class EcoRuled
    {
        /// <summary>How many of it there are on the patch, those eaten this hour already gone.</summary>
        public float[] Here;
        /// <summary>Kilograms of what it eats there (each food by how readily it eats it).</summary>
        public float[] Food;
        /// <summary>How many there are there of those that eat it.</summary>
        public float[] Eaters;
        /// <summary>How many of it the four patches round it have on the mean (one it cannot live on counts as this one).</summary>
        public float[] Around;
        public float[] Degrees;
        /// <summary>0 the first of spring .. 1 the first of summer .. 4; less than 0: a world without seasons.</summary>
        public double Season;
        /// <summary>The hour of the day, 0..24; the days gone since the world began; the rain, 0 none .. 1 steady.</summary>
        public double Hour, Day, Rain;
    }

    /// <summary>
    /// A kind's own rule (Docs/CreaturesAndVehicles_Plan_20261221.md 6.1): how many of it a patch has an hour on, in place of the common
    /// rules' growing, dying and spreading (it eats and is eaten as the others are). Whoever hosts the world runs it (as Lua): this
    /// module only asks.
    /// </summary>
    public interface IEcoRule
    {
        /// <summary>Works `count` patches out into `next`; "" or why it cannot (it is then not asked again, and the common rules take over).</summary>
        string Work(int count, EcoRuled at, float[] next);
    }
}
