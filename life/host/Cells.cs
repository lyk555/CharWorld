using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using GenerationGame.WorldCells;
using GenerationGame.WorldLife;
using Newtonsoft.Json.Linq;

namespace CharWorld.Life
{
    /// <summary>
    /// A built world cut into cells a metre a side, for heat, fire, smoke, rain and wind (GenerationGame.WorldCells): the stretch of it the
    /// town lives in, and a little round it. Cut once from what engine/cut.mjs says of the solids, and kept in the world's life/cells under
    /// the print of what it was cut from.
    /// </summary>
    sealed class Cells
    {
        /// <summary>Another number when they are to be cut again though nothing was built.</summary>
        const int Version = 1;
        /// <summary>Metres round the town's houses; over the highest of it; a stretch cut at once.</summary>
        const double Round = 24, Over = 12;
        const int Chunk = 64;

        public CellGrid Grid;
        public CellParts Parts;
        public string Source;
        /// <summary>Seconds cutting took (0: they were kept).</summary>
        public double Took;

        static string FolderOf(string kept, string source) => Path.Combine(kept, source);

        /// <summary>The stretch of ground a town lives in (x0, z0, x1, z1 of the character world), in whole blocks of cells; null: it has no houses.</summary>
        static double[] Stretch(BuiltWorld built, LifeTown town)
        {
            var b = new[] { double.MaxValue, double.MaxValue, double.MinValue, double.MinValue };
            void Take(double x0, double z0, double x1, double z1)
            {
                b[0] = Math.Min(b[0], x0);
                b[1] = Math.Min(b[1], z0);
                b[2] = Math.Max(b[2], x1);
                b[3] = Math.Max(b[3], z1);
            }
            var lived = new HashSet<string>(town.Places.Select(p => p.Building).Where(n => n.Length > 0), StringComparer.Ordinal);
            foreach (var h in built.Halls)
                if (h.Said && h.Box != null && lived.Contains(h.Name))
                    Take(h.Box[0], h.Box[2], h.Box[3], h.Box[5]);
            foreach (var p in town.Places)
                Take(p.At[0], -p.At[1], p.At[0], -p.At[1]);
            if (b[0] > b[2])
                return null;
            double half = built.Ground.Half;
            for (int k = 0; k < 2; ++k)
            {
                b[k] = Math.Max(-half, Math.Floor((b[k] - Round) / CellGrid.B) * CellGrid.B);
                b[k + 2] = Math.Min(half, Math.Ceiling((b[k + 2] + Round) / CellGrid.B) * CellGrid.B);
            }
            return b[0] < b[2] && b[1] < b[3] ? b : null;
        }

        /// <summary>The cells a town lives in: as they were kept, or cut now. Null when it has no houses here.</summary>
        public static Cells Of(BuiltWorld built, LifeTown town, string kept) => ToCut(built, town, kept)?.Invoke();

        /// <summary>The same, to be done beside the town as it goes on: all that is of the town is read now, the cutting is what is given back.</summary>
        public static Func<Cells> ToCut(BuiltWorld built, LifeTown town, string kept)
        {
            var at = Stretch(built, town);
            if (at == null)
                return null;
            var materials = town.Rules.Materials(null);
            string source;
            using (var sha = SHA256.Create())
            using (var file = File.OpenRead(built.Ground.File))
            {
                var print = sha.ComputeHash(file).Concat(Encoding.UTF8.GetBytes($"{Version}|{string.Join(",", at)}|{materials.CutKey()}{built.HousesDone()}")).ToArray();
                source = string.Concat(sha.ComputeHash(print).Take(8).Select(v => v.ToString("x2")));
            }
            var houses = built.HouseSolids().ToList();
            return () => Kept(kept, source, materials) ?? Cut(built, houses, at, materials, kept, source);
        }

        /// <summary>Cells kept under a print; null when there are none, or not to be read.</summary>
        public static Cells Kept(string kept, string source, CellMaterials materials)
        {
            string folder = FolderOf(kept, source);
            if (string.IsNullOrEmpty(source) || !File.Exists(Path.Combine(folder, "surface.bin")))
                return null;
            try
            {
                var c = new Cells { Source = source };
                using (var s = new MemoryStream(File.ReadAllBytes(Path.Combine(folder, "grid.bin"))))
                    c.Grid = CellGrid.Load(s, materials);
                using (var s = new MemoryStream(File.ReadAllBytes(Path.Combine(folder, "parts.bin"))))
                    c.Parts = CellParts.Load(s, materials);
                using (var s = new MemoryStream(File.ReadAllBytes(Path.Combine(folder, "surface.bin"))))
                    c.Grid.Surface = CellSurface.Load(s, c.Grid);
                Directory.SetLastWriteTimeUtc(folder, DateTime.UtcNow);
                return c;
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is ArgumentException)
            {
                Console.Error.WriteLine("the cells kept cannot be read, they are cut again: " + e.Message);
                return null;
            }
        }

        sealed class Solid
        {
            public int Id, Hall, Material;
            /// <summary>Whose it is, when it is of a house the residents put up ("" it is of the built world).</summary>
            public string Name = "";
            public double Thick;
            public float[] Points;
            public uint[] Corners;
            public float[] Box;
        }

        // What stands in a stretch, a chunk at a time (a solid reaching into two is told once).
        static List<Solid> Solids(Ground ground, double[] at, CellMaterials materials)
        {
            var all = new List<Solid>();
            var had = new HashSet<(int, int)>();
            for (double z = at[1]; z < at[3]; z += Chunk)
                for (double x = at[0]; x < at[2]; x += Chunk)
                {
                    var b = ground.Ask(new JObject { ["solids"] = new JArray(x, z, Math.Min(at[2], x + Chunk), Math.Min(at[3], z + Chunk)) });
                    int n = BitConverter.ToInt32(b, 0);
                    var head = JObject.Parse(Encoding.UTF8.GetString(b, 4, n));
                    if (head["error"] != null)
                        throw new IOException((string)head["error"]);
                    int[] ids = head["id"].ToObject<int[]>(), halls = head["g"].ToObject<int[]>(), nv = head["nv"].ToObject<int[]>(), nt = head["nt"].ToObject<int[]>();
                    var of = head["m"].ToObject<string[]>();
                    var thick = head["t"].ToObject<double[]>();
                    int points = 4 + n, corners = points + nv.Sum() * 12;
                    for (int i = 0; i < ids.Length; ++i)
                    {
                        int m = Math.Max(0, materials.IndexOf(of[i]));
                        if (ids[i] < 0 || had.Add((ids[i], m)))
                        {
                            var s = new Solid { Id = ids[i], Hall = halls[i], Material = m, Thick = thick[i], Points = new float[nv[i] * 3], Corners = new uint[nt[i] * 3], Box = new[] { 1e9f, 1e9f, 1e9f, -1e9f, -1e9f, -1e9f } };
                            Buffer.BlockCopy(b, points, s.Points, 0, s.Points.Length * 4);
                            Buffer.BlockCopy(b, corners, s.Corners, 0, s.Corners.Length * 4);
                            for (int k = 0; k < s.Points.Length; ++k)
                            {
                                s.Box[k % 3] = Math.Min(s.Box[k % 3], s.Points[k]);
                                s.Box[3 + k % 3] = Math.Max(s.Box[3 + k % 3], s.Points[k]);
                            }
                            all.Add(s);
                        }
                        points += nv[i] * 12;
                        corners += nt[i] * 12;
                    }
                }
            return all;
        }

        static Cells Cut(BuiltWorld built, List<(string Building, string Material, float[] Points, uint[] Corners)> houses, double[] at, CellMaterials materials, string kept, string source)
        {
            var clock = Stopwatch.StartNew();
            var solids = Solids(built.Ground, at, materials);
            foreach (var (building, material, points, corners) in houses)
            {
                var s = new Solid { Name = building, Material = Math.Max(0, materials.IndexOf(material)), Points = points, Corners = corners, Box = new[] { 1e9f, 1e9f, 1e9f, -1e9f, -1e9f, -1e9f } };
                for (int k = 0; k < points.Length; ++k)
                {
                    s.Box[k % 3] = Math.Min(s.Box[k % 3], points[k]);
                    s.Box[3 + k % 3] = Math.Max(s.Box[3 + k % 3], points[k]);
                }
                solids.Add(s);
            }
            var threads = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) };
            // Low enough for the beds of the waters and the valleys, high enough for the smoke over the highest roof.
            double low = Math.Floor(solids.Min(s => s.Box[2]) - 1), high = Math.Ceiling(solids.Max(s => s.Box[5]) + Over);
            double x0 = at[0], y0 = -at[3], x1 = at[2], y1 = -at[1];
            var grid = new CellGrid(materials, x0, y0, low, (int)(x1 - x0), (int)(y1 - y0), (int)(high - low)) { Source = source };
            var surface = new CellSurface(grid.Nx, grid.Ny);
            // Each chunk with a cell of its neighbours round it, so that the faces between two chunks are cut too.
            for (int cy = 0; cy < grid.Ny; cy += Chunk)
                for (int cx = 0; cx < grid.Nx; cx += Chunk)
                {
                    int ax = Math.Max(0, cx - CellGrid.B), ay = Math.Max(0, cy - CellGrid.B), bx = Math.Min(grid.Nx, cx + Chunk + CellGrid.B), by = Math.Min(grid.Ny, cy + Chunk + CellGrid.B);
                    var cutter = new CellCutter { Threads = threads };
                    foreach (var s in solids)
                        if (s.Box[0] <= x0 + bx && s.Box[3] >= x0 + ax && s.Box[1] <= y0 + by && s.Box[4] >= y0 + ay)
                            cutter.Add(s.Points, s.Corners, 0, s.Corners.Length, s.Material, 0, s.Thick);
                    if (cutter.Triangles == 0)
                        continue;
                    var part = cutter.Cut(materials, x0 + ax, y0 + ay, low, x0 + bx, y0 + by, low + grid.Nz);
                    var rain = cutter.CutSurface(part);
                    int ex = Math.Min(grid.Nx, cx + Chunk), ey = Math.Min(grid.Ny, cy + Chunk);
                    for (int y = cy; y < ey; ++y)
                        for (int x = cx; x < ex; ++x)
                        {
                            int here = y * grid.Nx + x, there = (y - ay) * part.Nx + x - ax;
                            surface.Height[here] = rain.Height[there];
                            surface.Material[here] = rain.Material[there];
                            surface.Sea[here] = rain.Sea[there];
                            for (int z = 0; z < grid.Nz; ++z)
                            {
                                int fill = part.FillOf(x - ax, y - ay, z);
                                if (fill != 0)
                                    grid.SetFill(x, y, z, fill);
                                for (int f = 0; f < 3; ++f)
                                {
                                    double open = part.OpenOf(x - ax, y - ay, z, (CellFace)f, out ushort wall);
                                    if (wall != 0)
                                        grid.SetFace(x, y, z, (CellFace)f, open, wall);
                                }
                            }
                        }
                }
            grid.Settle();
            grid.Surface = surface;
            // What burns, a house's all one owner's, what stands by itself its own.
            var burning = new CellCutter { Threads = threads };
            var parts = new CellParts { Source = source };
            var owners = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var s in solids.Where(s => materials[s.Material].Parts))
            {
                string whose = s.Name.Length > 0 ? s.Name : s.Hall > 0 && s.Hall <= built.Halls.Count ? built.Halls[s.Hall - 1].Said ? built.Halls[s.Hall - 1].Name : "#" + s.Hall : "." + s.Id;
                if (!owners.TryGetValue(whose, out int owner))
                {
                    owners[whose] = owner = parts.Owners.Count;
                    parts.Owners.Add(whose);
                }
                burning.Add(s.Points, s.Corners, 0, s.Corners.Length, s.Material, owner, s.Thick);
            }
            parts.Parts.AddRange(burning.CutParts(grid, parts.Rests));
            var cells = new Cells { Grid = grid, Parts = parts, Source = source, Took = clock.Elapsed.TotalSeconds };
            cells.Keep(kept);
            return cells;
        }

        void Keep(string kept)
        {
            try
            {
                string folder = FolderOf(kept, Source);
                Directory.CreateDirectory(folder);
                // The surface last: with it they are whole.
                foreach (var (name, write) in new (string, Action<Stream>)[] { ("grid.bin", Grid.Save), ("parts.bin", s => Parts.Save(s, Grid.Materials)), ("surface.bin", Grid.Surface.Save) })
                    using (var s = File.Create(Path.Combine(folder, name)))
                        write(s);
                // Those of the last few times (a world goes on from the ones it was kept with).
                foreach (string old in Directory.GetDirectories(kept).OrderByDescending(Directory.GetLastWriteTimeUtc).Skip(3))
                    Directory.Delete(old, true);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Console.Error.WriteLine("the cells cannot be kept: " + e.Message);
            }
        }
    }
}
