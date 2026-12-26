using System;
using System.Collections.Generic;
using System.Linq;
using GenerationGame.Text;
using GenerationGame.WorldCells;

namespace GenerationGame.WorldMachines
{
    /// <summary>
    /// What a part can be made of, and what a law asks of it that the cells' table has no word for (Docs/Machines_Plan_20261223.md 6.2):
    /// how strong it is, at what heat it gives way, what a kilogram of it costs worked into a part. Kept here and not among the cells'
    /// properties, so that no scene need be cut again for it.
    /// </summary>
    public sealed class NatureStuff
    {
        public string Id = "", Name = "";
        /// <summary>Kilograms a cubic metre; the pull it bears for good, in megapascals (a riveted or carved part, not a test piece).</summary>
        public double Density = 1000, Strength = 1;
        /// <summary>Degrees at which it burns, melts or crumbles.</summary>
        public double Gives = 300;
        /// <summary>Hours of work in a kilogram of it as a part: getting it, working it.</summary>
        public double Hours = 1;
        /// <summary>The stuff it does instead of, where a law asks for that ("" none): bronze for copper, steel for iron.</summary>
        public string Like = "";
        /// <summary>This world's own: nobody's books have it.</summary>
        public bool Own;

        public override string ToString() => Id;

        /// <summary>What comes out of the ground and the fire besides (6.2): each does instead of a common one, where somebody has it.</summary>
        public static List<NatureStuff> Smelted()
        {
            NatureStuff S(string id, string name, string like, double strength, double gives, double hours, double density) =>
                new NatureStuff { Id = id, Name = name, Like = like, Strength = strength, Gives = gives, Hours = hours, Density = density };
            return new List<NatureStuff>
            {
                S("bronze", Tongue.S("青铜"), "copper", 60, 850, 5, 8800), S("tin", Tongue.S("锡"), "", 5, 200, 6, 7300), S("lead", Tongue.S("铅"), "", 4, 300, 3, 11300),
                S("castiron", Tongue.S("生铁"), "iron", 30, 1100, 1.2, 7200), S("steel", Tongue.S("钢"), "iron", 130, 1300, 4, 7800), S("brick", Tongue.S("砖"), "ceramic", 3, 1200, .1, 1800),
            };
        }

        /// <summary>The stuffs a town has at first: the cells' materials, and the metals told apart.</summary>
        public static List<NatureStuff> Common()
        {
            var cells = CellMaterials.Common();
            NatureStuff S(string id, string name, double strength, double gives, double hours, double density = 0) => new NatureStuff
            {
                Id = id, Name = name, Strength = strength, Gives = gives, Hours = hours, Density = density > 0 ? density : cells.Of(id)[CellProperty.Density],
            };
            return new List<NatureStuff>
            {
                S("wood", Tongue.S("木"), 6, 250, .15), S("stone", Tongue.S("石"), 1.5, 1200, .08), S("ceramic", Tongue.S("陶"), 2, 1100, .3), S("glass", Tongue.S("玻璃"), 4, 600, 1.5), S("cloth", Tongue.S("布"), 5, 200, 2),
                S("copper", Tongue.S("铜"), 25, 900, 5, 8900), S("iron", Tongue.S("铁"), 45, 1200, 3, 7800),
            };
        }
    }
}
