using System;

namespace GenerationGame.WorldCells
{
    /// <summary>
    /// How far a cell of one grid is from the same place's cell in another cut of the same town (Docs/GodChat_Plan_20261218.md 5: the
    /// scene was built on and cut again; its box may have grown). Grids are cut on whole metres, so it is whole cells.
    /// </summary>
    public readonly struct CellShift
    {
        public readonly int X, Y, Z;

        CellShift(int x, int y, int z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static CellShift Between(CellGrid from, CellGrid to)
        {
            if (from.Size != to.Size)
                throw new ArgumentException("the cells of the two grids are not the same size");
            return new CellShift((int)Math.Round((from.X0 - to.X0) / to.Size), (int)Math.Round((from.Y0 - to.Y0) / to.Size), (int)Math.Round((from.Z0 - to.Z0) / to.Size));
        }
    }
}
