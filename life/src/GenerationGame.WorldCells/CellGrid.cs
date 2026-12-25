using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GenerationGame.WorldCells
{
    /// <summary>The three faces a cell keeps, toward its neighbour on +X, +Y and +Z (the one on -X keeps the face between them).</summary>
    public enum CellFace
    {
        East = 0,
        North = 1,
        Up = 2,
    }

    /// <summary>
    /// What a block of cells is: kept cell by cell, or all the same so nothing is kept for it (open air under the sky, air under a
    /// roof, ground).
    /// </summary>
    public enum CellBlockKind : byte
    {
        Sky = 0,
        Shaded = 1,
        Ground = 2,
        Kept = 3,
    }

    /// <summary>
    /// A town cut into cells (Docs/WorldPhysics_Plan_20261210.md 7.1): one metre each by default, in the scene's metres and axes (Z up).
    /// This is the part that does not change while the town lives: whether a cell is air or solid and of what, and how open each face
    /// between two cells is (a thin wall, a door, a window stands on a face, not in a cell: “两格之间通几成”) and what closes the rest
    /// of it. Cells are kept in blocks of 8×8×8; a block that is all open air, all shaded air or all ground keeps nothing. What changes
    /// (heat, smoke, water) is kept apart (CellHeat), only where it differs from what the weather makes it.
    /// </summary>
    public sealed class CellGrid
    {
        public const int B = 8, BB = B * B, BBB = B * B * B;
        const byte Open = 255;

        public readonly CellMaterials Materials;
        /// <summary>Metres a cell.</summary>
        public readonly double Size;
        /// <summary>The grid's lowest corner, scene metres.</summary>
        public readonly double X0, Y0, Z0;
        /// <summary>Cells along each axis (a whole number of blocks).</summary>
        public readonly int Nx, Ny, Nz;
        public readonly int Bx, By, Bz;
        /// <summary>The material ground blocks are of.</summary>
        public readonly ushort Ground;
        /// <summary>What the grid was cut from (the scene files' print), to tell when it must be cut again.</summary>
        public string Source = "";
        /// <summary>The surface rain falls on, cut from the same scene (CellCutter.CutSurface; kept beside the grid, not in it); null: none, no water.</summary>
        public CellSurface Surface;

        readonly CellBlockKind[] _kinds;
        readonly Block[] _blocks;
        /// <summary>Bumped on every change, so what is worked out from the grid (CellHeat's coefficients) is worked out again.</summary>
        public int Changes { get; private set; }

        internal sealed class Block
        {
            public readonly ushort[] Fill = new ushort[BBB];
            /// <summary>How open each face is (0 closed .. 255 open), three a cell: East, North, Up.</summary>
            public readonly byte[] Open = new byte[3 * BBB];
            /// <summary>What closes the rest of each face (a material; 0 when nothing does).</summary>
            public readonly ushort[] Wall = new ushort[3 * BBB];
            public readonly bool[] Sky = new bool[BBB];
        }

        public CellGrid(CellMaterials materials, double x0, double y0, double z0, int cellsX, int cellsY, int cellsZ, double size = 1,
            string ground = "earth")
        {
            if (cellsX <= 0 || cellsY <= 0 || cellsZ <= 0 || size <= 0)
                throw new ArgumentException("a grid has cells");
            Materials = materials ?? CellMaterials.Common();
            Size = size;
            X0 = x0;
            Y0 = y0;
            Z0 = z0;
            Bx = (cellsX + B - 1) / B;
            By = (cellsY + B - 1) / B;
            Bz = (cellsZ + B - 1) / B;
            Nx = Bx * B;
            Ny = By * B;
            Nz = Bz * B;
            int g = Materials.IndexOf(ground);
            Ground = (ushort)(g > 0 ? g : Math.Max(0, Materials.IndexOf("earth")));
            _kinds = new CellBlockKind[Bx * By * Bz];
            _blocks = new Block[_kinds.Length];
        }

        /// <summary>
        /// The same cells with their materials' numbers as another table has them (a world's rules changed: what wood catches at); null
        /// when the table does not have these materials in this order (it is then cut again). The cells themselves are shared.
        /// </summary>
        public CellGrid With(CellMaterials materials)
        {
            if (materials.Count < Materials.Count)
                return null;
            for (int i = 0; i < Materials.Count; ++i)
                if (materials[i].Id != Materials[i].Id)
                    return null;
            var grid = new CellGrid(materials, X0, Y0, Z0, Nx, Ny, Nz, Size, Materials[Ground].Id) { Source = Source, Surface = Surface };
            Array.Copy(_kinds, grid._kinds, _kinds.Length);
            Array.Copy(_blocks, grid._blocks, _blocks.Length);
            return grid;
        }

        public int Blocks => _kinds.Length;
        public CellBlockKind KindOf(int block) => _kinds[block];
        internal Block KeptBlock(int block) => _blocks[block];

        public int KeptBlocks
        {
            get
            {
                int n = 0;
                foreach (var k in _kinds)
                    if (k == CellBlockKind.Kept)
                        ++n;
                return n;
            }
        }

        public bool Inside(int x, int y, int z) => x >= 0 && y >= 0 && z >= 0 && x < Nx && y < Ny && z < Nz;

        public int BlockOf(int x, int y, int z) => ((z / B) * By + y / B) * Bx + x / B;
        public static int Local(int x, int y, int z) => ((z % B) * B + y % B) * B + x % B;

        public void BlockCorner(int block, out int x, out int y, out int z)
        {
            x = block % Bx * B;
            y = block / Bx % By * B;
            z = block / (Bx * By) * B;
        }

        /// <summary>The cell a point (scene metres) is in; false outside the grid.</summary>
        public bool CellAt(double px, double py, double pz, out int x, out int y, out int z)
        {
            x = (int)Math.Floor((px - X0) / Size);
            y = (int)Math.Floor((py - Y0) / Size);
            z = (int)Math.Floor((pz - Z0) / Size);
            return Inside(x, y, z);
        }

        /// <summary>The column a point (scene metres, its height whatever it is) is over; false off the grid.</summary>
        public bool ColumnAt(double px, double py, out int x, out int y)
        {
            x = (int)Math.Floor((px - X0) / Size);
            y = (int)Math.Floor((py - Y0) / Size);
            return x >= 0 && y >= 0 && x < Nx && y < Ny;
        }

        /// <summary>The middle of a cell, scene metres.</summary>
        public void Middle(int x, int y, int z, out double px, out double py, out double pz)
        {
            px = X0 + (x + .5) * Size;
            py = Y0 + (y + .5) * Size;
            pz = Z0 + (z + .5) * Size;
        }

        /// <summary>
        /// The cells of air under a roof reached from one through faces at least a third open (a building's rooms from inside its door,
        /// its stairs and storeys), within so many cells of it along each axis, at most `most` of them; nearest first by steps, ties
        /// in the order of the cells, so it is the same each time. Empty when the cell is not such.
        /// </summary>
        public List<(int X, int Y, int Z)> Indoors(int x, int y, int z, int within, int most = 4000)
        {
            var found = new List<(int, int, int)>();
            if (!Inside(x, y, z) || FillOf(x, y, z) != 0 || SkyOver(x, y, z))
                return found;
            var seen = new HashSet<(int, int, int)> { (x, y, z) };
            var front = new Queue<(int X, int Y, int Z)>();
            front.Enqueue((x, y, z));
            while (front.Count > 0 && found.Count < most)
            {
                var c = front.Dequeue();
                found.Add(c);
                foreach (var (dx, dy, dz) in Steps)
                {
                    int nx = c.X + dx, ny = c.Y + dy, nz = c.Z + dz;
                    if (Math.Abs(nx - x) > within || Math.Abs(ny - y) > within || Math.Abs(nz - z) > within || !Inside(nx, ny, nz) || seen.Contains((nx, ny, nz)))
                        continue;
                    if (FillOf(nx, ny, nz) != 0 || SkyOver(nx, ny, nz))
                        continue;
                    var face = dx != 0 ? CellFace.East : dy != 0 ? CellFace.North : CellFace.Up;
                    if (OpenOf(Math.Min(c.X, nx), Math.Min(c.Y, ny), Math.Min(c.Z, nz), face, out _) < .34)
                        continue;
                    seen.Add((nx, ny, nz));
                    front.Enqueue((nx, ny, nz));
                }
            }
            return found;
        }

        static readonly (int, int, int)[] Steps = { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };

        /// <summary>The material a cell is filled with: 0 for air; outside the grid, air.</summary>
        public ushort FillOf(int x, int y, int z)
        {
            if (!Inside(x, y, z))
                return 0;
            int b = BlockOf(x, y, z);
            switch (_kinds[b])
            {
                case CellBlockKind.Kept: return _blocks[b].Fill[Local(x, y, z)];
                case CellBlockKind.Ground: return Ground;
                default: return 0;
            }
        }

        /// <summary>How open a cell's face is (0..1) and what closes the rest (a material, 0 when nothing). Outside the grid: open.</summary>
        public double OpenOf(int x, int y, int z, CellFace face, out ushort wall)
        {
            wall = 0;
            if (!Inside(x, y, z))
                return 1;
            int b = BlockOf(x, y, z);
            if (_kinds[b] != CellBlockKind.Kept)
                return 1;
            int i = 3 * Local(x, y, z) + (int)face;
            wall = _blocks[b].Wall[i];
            return _blocks[b].Open[i] / 255.0;
        }

        /// <summary>Whether a cell is open air with nothing over it but sky (rain falls in it, its warmth goes up and away).</summary>
        public bool SkyOver(int x, int y, int z)
        {
            if (!Inside(x, y, z))
                return z >= Nz;
            int b = BlockOf(x, y, z);
            switch (_kinds[b])
            {
                case CellBlockKind.Kept: return _blocks[b].Sky[Local(x, y, z)];
                case CellBlockKind.Sky: return true;
                default: return false;
            }
        }

        Block Keep(int b)
        {
            if (_kinds[b] == CellBlockKind.Kept)
                return _blocks[b];
            var block = new Block();
            ushort fill = _kinds[b] == CellBlockKind.Ground ? Ground : (ushort)0;
            bool sky = _kinds[b] == CellBlockKind.Sky;
            for (int i = 0; i < BBB; ++i)
            {
                block.Fill[i] = fill;
                block.Sky[i] = sky;
            }
            for (int i = 0; i < block.Open.Length; ++i)
                block.Open[i] = Open;
            _blocks[b] = block;
            _kinds[b] = CellBlockKind.Kept;
            return block;
        }

        /// <summary>Fills a cell with a material (0: air). Call Settle when the grid is made.</summary>
        public void SetFill(int x, int y, int z, int material)
        {
            if (!Inside(x, y, z))
                return;
            if (material < 0 || material >= Materials.Count)
                throw new ArgumentOutOfRangeException(nameof(material));
            Keep(BlockOf(x, y, z)).Fill[Local(x, y, z)] = (ushort)material;
            ++Changes;
        }

        /// <summary>
        /// How open a face is (0..1) and what closes the rest (a material; 0 for nothing: the face is that open and the rest is open too).
        /// A door's face is set again when it opens or shuts; a wall that burns away opens its face.
        /// </summary>
        public void SetFace(int x, int y, int z, CellFace face, double open, int wall)
        {
            if (!Inside(x, y, z))
                return;
            if (wall < 0 || wall >= Materials.Count)
                throw new ArgumentOutOfRangeException(nameof(wall));
            var block = Keep(BlockOf(x, y, z));
            int i = 3 * Local(x, y, z) + (int)face;
            block.Open[i] = (byte)Math.Round(Math.Max(0, Math.Min(1, open)) * 255);
            block.Wall[i] = (ushort)wall;
            ++Changes;
        }

        /// <summary>Makes every cell below a height ground (cells whose middle is under it), column by column (heights in scene metres).</summary>
        public void GroundUnder(Func<double, double, double> height)
        {
            for (int y = 0; y < Ny; ++y)
                for (int x = 0; x < Nx; ++x)
                {
                    Middle(x, y, 0, out double px, out double py, out _);
                    double top = height(px, py);
                    for (int z = 0; z < Nz; ++z)
                    {
                        Middle(x, y, z, out _, out _, out double pz);
                        if (pz >= top)
                            break;
                        int b = BlockOf(x, y, z);
                        if (_kinds[b] == CellBlockKind.Ground)
                            continue;
                        Keep(b).Fill[Local(x, y, z)] = Ground;
                    }
                }
            ++Changes;
        }

        /// <summary>
        /// Works out which cells have sky over them (air all the way up, through faces at least half open) and lets go of blocks that
        /// are all one thing. Call when the grid is made and after changing it.
        /// </summary>
        public void Settle()
        {
            // Sky: column by column from the top down.
            for (int y = 0; y < Ny; ++y)
                for (int x = 0; x < Nx; ++x)
                {
                    bool sky = true;
                    for (int z = Nz - 1; z >= 0; --z)
                    {
                        int b = BlockOf(x, y, z);
                        int l = Local(x, y, z);
                        if (_kinds[b] == CellBlockKind.Kept)
                        {
                            var block = _blocks[b];
                            sky = sky && block.Fill[l] == 0 && block.Open[3 * l + (int)CellFace.Up] >= 128;
                            block.Sky[l] = sky;
                        }
                        else if (_kinds[b] == CellBlockKind.Ground)
                            sky = false;
                        else if ((_kinds[b] == CellBlockKind.Sky) != sky)
                            Keep(b).Sky[l] = sky;
                    }
                }
            // Blocks all one thing keep nothing.
            for (int b = 0; b < _kinds.Length; ++b)
            {
                if (_kinds[b] != CellBlockKind.Kept)
                    continue;
                var block = _blocks[b];
                bool same = true;
                ushort fill = block.Fill[0];
                bool sky = block.Sky[0];
                for (int i = 0; i < BBB && same; ++i)
                    same = block.Fill[i] == fill && block.Sky[i] == sky && block.Open[3 * i] == Open && block.Open[3 * i + 1] == Open
                        && block.Open[3 * i + 2] == Open;
                if (!same)
                    continue;
                if (fill == 0)
                    _kinds[b] = sky ? CellBlockKind.Sky : CellBlockKind.Shaded;
                else if (fill == Ground)
                    _kinds[b] = CellBlockKind.Ground;
                else
                    continue;
                _blocks[b] = null;
            }
            ++Changes;
        }

        const string Magic = "GGCELLS1";

        /// <summary>Writes the grid (what does not change): cut once from the scene and kept beside it.</summary>
        public void Save(Stream stream)
        {
            using (var w = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                w.Write(Magic);
                w.Write(Source ?? "");
                w.Write(Size);
                w.Write(X0);
                w.Write(Y0);
                w.Write(Z0);
                w.Write(Nx);
                w.Write(Ny);
                w.Write(Nz);
                w.Write(Materials.Count);
                foreach (var m in Materials.All)
                    w.Write(m.Id);
                w.Write(Materials[Ground].Id);
                for (int b = 0; b < _kinds.Length; ++b)
                {
                    w.Write((byte)_kinds[b]);
                    if (_kinds[b] != CellBlockKind.Kept)
                        continue;
                    var block = _blocks[b];
                    foreach (ushort f in block.Fill)
                        w.Write(f);
                    w.Write(block.Open);
                    foreach (ushort f in block.Wall)
                        w.Write(f);
                    foreach (bool s in block.Sky)
                        w.Write(s);
                }
            }
        }

        /// <summary>
        /// Reads a grid written by Save, against a world's materials: a material it was cut with that the table no longer has becomes
        /// air (said in notes).
        /// </summary>
        public static CellGrid Load(Stream stream, CellMaterials materials, List<string> notes = null)
        {
            materials = materials ?? CellMaterials.Common();
            using (var r = new BinaryReader(stream, Encoding.UTF8, true))
            {
                if (r.ReadString() != Magic)
                    throw new InvalidDataException("not a cell grid");
                string source = r.ReadString();
                double size = r.ReadDouble(), x0 = r.ReadDouble(), y0 = r.ReadDouble(), z0 = r.ReadDouble();
                int nx = r.ReadInt32(), ny = r.ReadInt32(), nz = r.ReadInt32();
                int count = r.ReadInt32();
                var map = new ushort[count];
                for (int i = 0; i < count; ++i)
                {
                    string id = r.ReadString();
                    int at = materials.IndexOf(id);
                    if (at < 0)
                    {
                        notes?.Add("the grid was cut with \"" + id + "\", which this world's materials have none of; it is air");
                        at = 0;
                    }
                    map[i] = (ushort)at;
                }
                var grid = new CellGrid(materials, x0, y0, z0, nx, ny, nz, size, r.ReadString()) { Source = source };
                for (int b = 0; b < grid._kinds.Length; ++b)
                {
                    var kind = (CellBlockKind)r.ReadByte();
                    grid._kinds[b] = kind;
                    if (kind != CellBlockKind.Kept)
                        continue;
                    var block = new Block();
                    for (int i = 0; i < BBB; ++i)
                        block.Fill[i] = map[r.ReadUInt16()];
                    byte[] open = r.ReadBytes(block.Open.Length);
                    if (open.Length != block.Open.Length)
                        throw new EndOfStreamException("a cell grid cut short");
                    Array.Copy(open, block.Open, open.Length);
                    for (int i = 0; i < block.Wall.Length; ++i)
                        block.Wall[i] = map[r.ReadUInt16()];
                    for (int i = 0; i < BBB; ++i)
                        block.Sky[i] = r.ReadBoolean();
                    grid._blocks[b] = block;
                }
                return grid;
            }
        }
    }
}
