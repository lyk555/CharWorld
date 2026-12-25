using System;
using System.Collections.Generic;
using GenerationGame.WorldCells;

namespace GenerationGame.WorldEco
{
    /// <summary>What a patch of ground mostly is.</summary>
    public enum EcoLand
    {
        Grass, Earth, Paved, Water, None,
    }

    /// <summary>
    /// The town's surface (CellSurface) in patches four metres wide: what each mostly is, and how many square metres of each it has (a
    /// yard's patch is half paved: half as much grass on it). The part that never changes while the town stands as it is.
    /// </summary>
    public sealed class EcoGround
    {
        /// <summary>How many kinds of ground there are to live on (EcoLand but None).</summary>
        public const int Lands = 4;

        public readonly int Nx, Ny;
        /// <summary>Metres a patch is wide, and the scene metres its first corner is at.</summary>
        public readonly double Size, X0, Y0;
        public readonly EcoLand[] Land;
        /// <summary>Square metres of each ground a patch has (Lands to a patch).</summary>
        public readonly float[] Metres;
        /// <summary>Which grounds these are, in a word: a saved state belongs to them.</summary>
        public readonly string Print;

        public int Count => Nx * Ny;

        EcoGround(int nx, int ny, double size, double x0, double y0, EcoLand[] land, float[] metres)
        {
            Nx = nx;
            Ny = ny;
            Size = size;
            X0 = x0;
            Y0 = y0;
            Land = land;
            Metres = metres;
            ulong h = 14695981039346656037UL;
            for (int i = 0; i < metres.Length; ++i)
                h = (h ^ (ulong)(long)Math.Round(metres[i] * 100)) * 1099511628211UL;
            Print = nx + "x" + ny + ":" + h.ToString("x16");
        }

        /// <summary>
        /// What a material is to what lives on it: leaves and ash grow again as grass; earth and what lies on it is earth; water is water;
        /// everything else is built.
        /// </summary>
        public static EcoLand LandOf(string material)
        {
            switch (material)
            {
                case "plant":
                case "plant_dead":
                case "ash": return EcoLand.Grass;
                case "earth":
                case "snow": return EcoLand.Earth;
                case "water":
                case "ice": return EcoLand.Water;
                default: return EcoLand.Paved;
            }
        }

        /// <summary>The surface cut over this grid.</summary>
        public static EcoGround Of(CellGrid grid, CellSurface surface, Func<string, EcoLand> landOf = null) =>
            Of(surface, grid.Materials, grid.Size, grid.X0, grid.Y0, landOf);

        /// <summary>A surface in patches (landOf: what a world's own materials are to what lives on them; LandOf without it).</summary>
        public static EcoGround Of(CellSurface surface, CellMaterials materials, double cell, double x0, double y0, Func<string, EcoLand> landOf = null, double size = 4)
        {
            int per = Math.Max(1, (int)Math.Round(size / cell)), nx = (surface.Nx + per - 1) / per, ny = (surface.Ny + per - 1) / per;
            var lands = new EcoLand[materials.Count];
            for (int i = 0; i < lands.Length; ++i)
                lands[i] = (landOf ?? LandOf)(materials[i].Id);
            var metres = new float[nx * ny * Lands];
            for (int y = 0; y < surface.Ny; ++y)
                for (int x = 0; x < surface.Nx; ++x)
                {
                    int c = y * surface.Nx + x;
                    if (float.IsNaN(surface.Height[c]) && !surface.Sea[c])
                        continue;
                    var land = surface.Sea[c] ? EcoLand.Water : surface.Material[c] < lands.Length ? lands[surface.Material[c]] : EcoLand.Paved;
                    if (land != EcoLand.None)
                        metres[(y / per * nx + x / per) * Lands + (int)land] += (float)(cell * cell);
                }
            var kinds = new EcoLand[nx * ny];
            for (int p = 0; p < kinds.Length; ++p)
            {
                float dry = metres[p * Lands] + metres[p * Lands + 1] + metres[p * Lands + 2], water = metres[p * Lands + 3];
                kinds[p] = EcoLand.None;
                if (dry + water <= 0)
                    continue;
                // Water or land, never both: what swims stays off the quay, what walks off the sea.
                if (water >= dry)
                {
                    kinds[p] = EcoLand.Water;
                    metres[p * Lands] = metres[p * Lands + 1] = metres[p * Lands + 2] = 0;
                    continue;
                }
                metres[p * Lands + 3] = 0;
                int most = 0;
                for (int k = 1; k < 3; ++k)
                    if (metres[p * Lands + k] > metres[p * Lands + most])
                        most = k;
                kinds[p] = (EcoLand)most;
            }
            Fountains(nx, ny, kinds, metres);
            return new EcoGround(nx, ny, per * cell, x0, y0, kinds, metres);
        }

        /// <summary>Patches a water has at least for anything to live in it, unless it goes on beyond the map's edge.</summary>
        public const int SmallestWater = 8;

        // A fountain, a trough: no fish in it, it is as what is built.
        static void Fountains(int nx, int ny, EcoLand[] kinds, float[] metres)
        {
            var seen = new bool[kinds.Length];
            for (int start = 0; start < kinds.Length; ++start)
            {
                if (seen[start] || kinds[start] != EcoLand.Water)
                    continue;
                var water = new List<int> { start };
                seen[start] = true;
                bool edge = false;
                for (int i = 0; i < water.Count; ++i)
                {
                    int x = water[i] % nx, y = water[i] / nx;
                    foreach (var (tx, ty) in new[] { (x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1) })
                        if (tx < 0 || ty < 0 || tx >= nx || ty >= ny)
                            edge = true;
                        else if (!seen[ty * nx + tx] && kinds[ty * nx + tx] == EcoLand.Water)
                        {
                            seen[ty * nx + tx] = true;
                            water.Add(ty * nx + tx);
                        }
                }
                if (edge || water.Count >= SmallestWater)
                    continue;
                foreach (int p in water)
                {
                    kinds[p] = EcoLand.Paved;
                    metres[p * Lands + (int)EcoLand.Paved] = metres[p * Lands + (int)EcoLand.Water];
                    metres[p * Lands + (int)EcoLand.Water] = 0;
                }
            }
        }

        /// <summary>The patch at a point of the scene (metres); -1 off the ground.</summary>
        public int At(double x, double y)
        {
            double i = Math.Floor((x - X0) / Size), j = Math.Floor((y - Y0) / Size);
            return i >= 0 && j >= 0 && i < Nx && j < Ny ? (int)j * Nx + (int)i : -1;
        }

        /// <summary>The middle of a patch (scene metres).</summary>
        public void Middle(int patch, out double x, out double y)
        {
            x = X0 + (patch % Nx + .5) * Size;
            y = Y0 + (patch / Nx + .5) * Size;
        }

        /// <summary>The patches whose middle is within `radius` metres of a point, or at least the one it is on.</summary>
        public List<int> Round(double x, double y, double radius)
        {
            var found = new List<int>();
            int i0 = Math.Max(0, (int)Math.Floor((x - radius - X0) / Size)), i1 = Math.Min(Nx - 1, (int)Math.Floor((x + radius - X0) / Size));
            int j0 = Math.Max(0, (int)Math.Floor((y - radius - Y0) / Size)), j1 = Math.Min(Ny - 1, (int)Math.Floor((y + radius - Y0) / Size));
            for (int j = j0; j <= j1; ++j)
                for (int i = i0; i <= i1; ++i)
                {
                    Middle(j * Nx + i, out double px, out double py);
                    if ((px - x) * (px - x) + (py - y) * (py - y) <= radius * radius)
                        found.Add(j * Nx + i);
                }
            if (found.Count == 0 && At(x, y) is int at && at >= 0)
                found.Add(at);
            return found;
        }
    }
}
