using System;

namespace GenerationGame.WorldCells
{
    /// <summary>
    /// The town's wind as what shows it reads it (CellWind.Picture; Docs/WorldPhysics_Plan_20261210.md 7.12): the level wind in boxes a
    /// few cells a side, as a share of the town's wind (about 1 along its way in the open, 0 in a lee or indoors with no draught, up to
    /// CellWind.Most round a corner). The scene's grass and leaves read it as a three-dimensional texture, people's hair and clothes at
    /// where they stand (At): the same numbers, so a tree and a coat in the same place go the same way. Made once each time the flow
    /// changes (a new way, a door, a wall burnt through), on a worker; never changed after.
    /// </summary>
    public sealed class CellWindPicture
    {
        /// <summary>Of the town's wind, how much a byte's step is (a byte holds -127..127: -2..2 of the town's wind).</summary>
        public const double Unit = 1 / 63.5;

        /// <summary>The low corner of the boxes (the scene's frame, metres) and a box's side (metres).</summary>
        public readonly double X0, Y0, Z0, Size;
        /// <summary>Boxes along x, y and z.</summary>
        public readonly int Nx, Ny, Nz;
        /// <summary>Two a box, x then y, boxes along x, then y, then z: the level wind in Units of the town's.</summary>
        public readonly sbyte[] Flow;
        /// <summary>The town's way (a unit vector, the scene's x and y).</summary>
        public readonly double Dx, Dy;
        /// <summary>The flow's version it was made from (CellWind.Version).</summary>
        public readonly int Version;

        public CellWindPicture(double x0, double y0, double z0, double size, int nx, int ny, int nz, sbyte[] flow, double dx, double dy, int version)
        {
            X0 = x0;
            Y0 = y0;
            Z0 = z0;
            Size = size;
            Nx = nx;
            Ny = ny;
            Nz = nz;
            Flow = flow;
            Dx = dx;
            Dy = dy;
            Version = version;
        }

        /// <summary>A share of the town's wind as a byte of the picture.</summary>
        public static sbyte Byte(double share) => (sbyte)Math.Max(-127, Math.Min(127, Math.Round(share / Unit)));

        /// <summary>
        /// The level wind at a point (the scene's frame, metres) as a share of the town's: between the boxes' middles blended (as the
        /// texture is read); outside the boxes as at the nearest (over the top: the top boxes'; off the edges: the town's way).
        /// </summary>
        public void At(double x, double y, double z, out double fx, out double fy)
        {
            fx = Dx;
            fy = Dy;
            double gx = (x - X0) / Size - .5, gy = (y - Y0) / Size - .5, gz = (z - Z0) / Size - .5;
            if (gx < -.5 || gy < -.5 || gx > Nx - .5 || gy > Ny - .5)
                return;
            gx = Math.Max(0, Math.Min(Nx - 1, gx));
            gy = Math.Max(0, Math.Min(Ny - 1, gy));
            gz = Math.Max(0, Math.Min(Nz - 1, gz));
            int x0 = Math.Min(Nx - 2, (int)gx), y0 = Math.Min(Ny - 2, (int)gy), z0 = Math.Min(Nz - 2, (int)gz);
            x0 = Math.Max(0, x0);
            y0 = Math.Max(0, y0);
            z0 = Math.Max(0, z0);
            double ax = Math.Max(0, Math.Min(1, gx - x0)), ay = Math.Max(0, Math.Min(1, gy - y0)), az = Math.Max(0, Math.Min(1, gz - z0));
            double sx = 0, sy = 0;
            for (int k = 0; k < 8; ++k)
            {
                int i = Math.Min(Nx - 1, x0 + (k & 1)), j = Math.Min(Ny - 1, y0 + (k >> 1 & 1)), l = Math.Min(Nz - 1, z0 + (k >> 2));
                double w = ((k & 1) != 0 ? ax : 1 - ax) * ((k >> 1 & 1) != 0 ? ay : 1 - ay) * ((k >> 2) != 0 ? az : 1 - az);
                if (w == 0)
                    continue;
                int o = 2 * ((l * Ny + j) * Nx + i);
                sx += w * Flow[o];
                sy += w * Flow[o + 1];
            }
            fx = sx * Unit;
            fy = sy * Unit;
        }
    }
}
