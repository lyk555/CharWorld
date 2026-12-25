using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace GenerationGame.WorldCells
{
    /// <summary>
    /// A roof or a floor of what does not burn (tiles, a slab) resting on what does (rafters, joists): a face between two cells that
    /// stays shut until every part it rests on has burnt through, then falls in (Docs/WorldPhysics_Plan_20261210.md 7.2 “塌”; the
    /// falling is not shown, 11). Walls stand: a stone or plaster wall is the shell a burnt house keeps.
    /// </summary>
    public sealed class CellRest
    {
        public int X, Y, Z;
        public CellFace Face;
        /// <summary>The parts it rests on (ids).</summary>
        public int[] On = new int[0];
    }

    /// <summary>
    /// The parts a scene was cut into (Docs/WorldPhysics_Plan_20261210.md 7.1 “部件从哪来”), as they are before anything burns or gets
    /// wet, and the roofs that rest on them: cut once from what the scene's code built, kept beside its cells with the print of the
    /// code. Each world burns its own copies (Fresh).
    /// </summary>
    public sealed class CellParts
    {
        /// <summary>The print of what they were cut from (CellGrid.Source).</summary>
        public string Source = "";
        public readonly List<CellPart> Parts = new List<CellPart>();
        public readonly List<CellRest> Rests = new List<CellRest>();
        /// <summary>
        /// What each owner is (CellPart.Owner: the name of the scene's object it was cut from, a placed copy's with #n): a building's
        /// own parts are those of the object named as it, wherever they are (its upper floors, its roof).
        /// </summary>
        public readonly List<string> Owners = new List<string>();

        /// <summary>The name of a part's owner, or "".</summary>
        public string OwnerOf(CellPart p) => p.Owner >= 0 && p.Owner < Owners.Count ? Owners[p.Owner] : "";

        /// <summary>A world's own copies, as cut.</summary>
        public List<CellPart> Fresh() => Parts.Select(p => p.Copy()).ToList();

        /// <summary>Kilograms of each material there is, by its id (for the tools).</summary>
        public IEnumerable<(string Material, int Parts, double Kilograms)> ByMaterial(CellMaterials materials) =>
            Parts.GroupBy(p => p.Material).OrderByDescending(g => g.Sum(p => p.Kilograms))
                .Select(g => (materials[g.Key].Id, g.Count(), g.Sum(p => p.Kilograms)));

        const string Magic = "GGPARTS3";

        public void Save(Stream stream, CellMaterials materials)
        {
            using (var w = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                w.Write(Magic);
                w.Write(Source ?? "");
                w.Write(Owners.Count);
                foreach (string owner in Owners)
                    w.Write(owner ?? "");
                w.Write(materials.Count);
                foreach (var m in materials.All)
                    w.Write(m.Id);
                w.Write(Parts.Count);
                foreach (var p in Parts)
                {
                    w.Write(p.Id);
                    w.Write(p.Owner);
                    w.Write(p.X);
                    w.Write(p.Y);
                    w.Write(p.Z);
                    w.Write(p.Across);
                    if (p.Across)
                    {
                        w.Write(p.X2);
                        w.Write(p.Y2);
                        w.Write(p.Z2);
                    }
                    w.Write((ushort)p.Material);
                    w.Write((float)p.Kilograms);
                    w.Write((float)p.Exposed);
                    w.Write(p.Mx);
                    w.Write(p.My);
                    w.Write(p.Mz);
                    w.Write(p.Closes.Count);
                    foreach (var (x, y, z, face) in p.Closes)
                    {
                        w.Write(x);
                        w.Write(y);
                        w.Write(z);
                        w.Write((byte)face);
                    }
                }
                w.Write(Rests.Count);
                foreach (var r in Rests)
                {
                    w.Write(r.X);
                    w.Write(r.Y);
                    w.Write(r.Z);
                    w.Write((byte)r.Face);
                    w.Write(r.On.Length);
                    foreach (int id in r.On)
                        w.Write(id);
                }
            }
        }

        /// <summary>
        /// Reads parts written by Save, against a world's materials: a part of a material the table no longer has is left out (said in
        /// notes), and so is a roof resting on it.
        /// </summary>
        public static CellParts Load(Stream stream, CellMaterials materials, List<string> notes = null)
        {
            using (var r = new BinaryReader(stream, Encoding.UTF8, true))
            {
                if (r.ReadString() != Magic)
                    throw new InvalidDataException("not a town's parts");
                var parts = new CellParts { Source = r.ReadString() };
                int owners = r.ReadInt32();
                for (int i = 0; i < owners; ++i)
                    parts.Owners.Add(r.ReadString());
                int count = r.ReadInt32();
                var map = new int[count];
                for (int i = 0; i < count; ++i)
                {
                    string id = r.ReadString();
                    map[i] = materials.IndexOf(id);
                    if (map[i] < 0)
                        notes?.Add("parts were cut of \"" + id + "\", which this world's materials have none of; they are left out");
                }
                int n = r.ReadInt32();
                var left = new HashSet<int>();
                for (int i = 0; i < n; ++i)
                {
                    var p = new CellPart { Id = r.ReadInt32(), Owner = r.ReadInt32(), X = r.ReadInt32(), Y = r.ReadInt32(), Z = r.ReadInt32(), Across = r.ReadBoolean() };
                    if (p.Across)
                    {
                        p.X2 = r.ReadInt32();
                        p.Y2 = r.ReadInt32();
                        p.Z2 = r.ReadInt32();
                    }
                    int material = map[r.ReadUInt16()];
                    p.Kilograms = r.ReadSingle();
                    p.Exposed = r.ReadSingle();
                    p.Mx = r.ReadSingle();
                    p.My = r.ReadSingle();
                    p.Mz = r.ReadSingle();
                    int closes = r.ReadInt32();
                    for (int k = 0; k < closes; ++k)
                        p.Closes.Add((r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), (CellFace)r.ReadByte()));
                    if (material < 0)
                    {
                        left.Add(p.Id);
                        continue;
                    }
                    p.Material = material;
                    p.Name = p.Owner + "." + materials[material].Id;
                    parts.Parts.Add(p);
                }
                int rests = r.ReadInt32();
                for (int i = 0; i < rests; ++i)
                {
                    var rest = new CellRest { X = r.ReadInt32(), Y = r.ReadInt32(), Z = r.ReadInt32(), Face = (CellFace)r.ReadByte() };
                    rest.On = new int[r.ReadInt32()];
                    for (int k = 0; k < rest.On.Length; ++k)
                        rest.On[k] = r.ReadInt32();
                    if (!rest.On.Any(left.Contains))
                        parts.Rests.Add(rest);
                }
                return parts;
            }
        }
    }
}
