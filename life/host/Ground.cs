using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CharWorld.Life
{
    /// <summary>
    /// The two frames. The character world: metres, x right, y up, z toward the viewer; a turn is degrees from +z toward +x. The
    /// residents' world (as the game it came from): X = x, Y = -z, Z = y up; a face is degrees from +X toward +Y.
    /// </summary>
    static class Frame
    {
        public static double[] ToLife(double x, double y, double z) => new[] { x, -z, y };
        public static double[] ToLife(JToken p) => ToLife((double)p[0], (double)p[1], (double)p[2]);
        public static double Face(double turn) => Norm(turn - 90);
        public static double Turn(double face) => Norm(face + 90);
        static double Norm(double a) => ((a % 360) + 360) % 360;
    }

    /// <summary>One square of the floor (sixteen metres, quarter-metre cells): the floors one above another.</summary>
    sealed class Square
    {
        public const int N = 64, Cells = N * N;
        public float[][] Height;
        public bool[][] Bad;
    }

    /// <summary>A built world as it is asked about: engine/ground.mjs, a process of its own that works out each square when first asked. Safe from any thread.</summary>
    sealed class Ground : IDisposable
    {
        public const float None = -99;
        Process _p;
        BinaryReader _in;
        readonly object _lock = new object();
        readonly Dictionary<(int, int), Square> _squares = new Dictionary<(int, int), Square>();
        public JObject About { get; private set; }
        /// <summary>Half the side of the square world, its squares a side.</summary>
        public double Half { get; }
        public int Tiles { get; }
        public string File { get; }
        /// <summary>The print of the file as it was read, and what else is asked of it (HouseLook.Lit): it may be written again while this runs.</summary>
        public byte[] Print { get; }
        public bool Lit { get; }

        /// <summary>The world as it was built, of a world's folder: by itself, where others stand beside it and built.json has them all.</summary>
        public static string Of(string folder) => Path.Combine(folder, System.IO.File.Exists(Path.Combine(folder, "home.json")) ? "home.json" : "built.json");

        static byte[] PrintOf(string file)
        {
            using var sha = SHA256.Create();
            using var s = System.IO.File.OpenRead(file);
            return sha.ComputeHash(s);
        }

        public Ground(string root, string file)
        {
            File = file;
            // (It is read by a process of its own, a moment later: written again between the two, it is read again.)
            for (int k = 1; ; ++k)
            {
                Print = PrintOf(file);
                Lit = HouseLook.Lit(file);
                Begin(root, file);
                if (k == 3 || PrintOf(file).AsSpan().SequenceEqual(Print))
                    break;
                Dispose();
            }
            Half = (double)About["half"];
            Tiles = (int)About["tiles"];
        }

        void Begin(string root, string file)
        {
            var start = new ProcessStartInfo("node") { WorkingDirectory = root, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, StandardErrorEncoding = Encoding.UTF8, StandardInputEncoding = new UTF8Encoding(false) };
            start.ArgumentList.Add("--max-old-space-size=" + Math.Max(4096, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1048576 / 2));
            start.ArgumentList.Add(Path.Combine(root, "engine", "ground.mjs"));
            start.Environment["CHARWORLD"] = file;
            _p = Process.Start(start);
            var said = new StringBuilder();
            _p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (said) said.AppendLine(e.Data); };
            _p.BeginErrorReadLine();
            _in = new BinaryReader(new BufferedStream(_p.StandardOutput.BaseStream, 1 << 16));
            try
            {
                About = Json(new JObject { ["about"] = 1 });
            }
            catch (EndOfStreamException)
            {
                throw new IOException("the built world cannot be read: " + said);
            }
        }

        public byte[] Ask(JObject question)
        {
            lock (_lock)
            {
                _p.StandardInput.WriteLine(question.ToString(Formatting.None));
                _p.StandardInput.Flush();
                return _in.ReadBytes(_in.ReadInt32());
            }
        }

        JObject Json(JObject question)
        {
            var o = JObject.Parse(Encoding.UTF8.GetString(Ask(question)));
            if (o["error"] != null)
                throw new IOException((string)o["error"]);
            return o;
        }

        public Square At(int tx, int tz)
        {
            lock (_lock)
            {
                if (_squares.TryGetValue((tx, tz), out var s))
                    return s;
                var b = Ask(new JObject { ["tile"] = new JArray(tx, tz) });
                int n = BitConverter.ToInt32(b, 0), at = 4;
                s = new Square { Height = new float[n][], Bad = new bool[n][] };
                for (int l = 0; l < n; ++l)
                {
                    s.Height[l] = new float[Square.Cells];
                    Buffer.BlockCopy(b, at, s.Height[l], 0, Square.Cells * 4);
                    at += Square.Cells * 4;
                    s.Bad[l] = new bool[Square.Cells];
                    for (int i = 0; i < Square.Cells; ++i)
                        s.Bad[l][i] = b[at + i] != 0;
                    at += Square.Cells;
                }
                return _squares[(tx, tz)] = s;
            }
        }

        /// <summary>A house of the residents' stands there from now on (null: no more): the squares about it are worked out again.</summary>
        public void Raise(string id, JObject house, double x, double z, double round)
        {
            lock (_lock)
            {
                Ask(new JObject { ["raise"] = new JArray(id, house ?? (JToken)JValue.CreateNull()) });
                foreach (var k in new List<(int X, int Z)>(_squares.Keys))
                    if ((k.X + 1) * 16 - Half > x - round && k.X * 16 - Half < x + round && (k.Z + 1) * 16 - Half > z - round && k.Z * 16 - Half < z + round)
                        _squares.Remove(k);
            }
        }

        public void Dispose()
        {
            try
            {
                _p.StandardInput.Close();
                if (!_p.WaitForExit(1000))
                    _p.Kill(true);
            }
            catch (InvalidOperationException) { }
            _p.Dispose();
        }
    }
}
