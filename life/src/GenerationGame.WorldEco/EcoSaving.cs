using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GenerationGame.WorldEco
{
    public sealed partial class EcoField
    {
        const string Magic = "GGECO1";

        /// <summary>
        /// Writes how it stands: the hour, how wet the ground is, each kind's counts and what was usual of it, and which kinds' own rules
        /// were stopped. The ground, the kinds and the rules are the world's code: they are not in it.
        /// </summary>
        public void Save(Stream stream)
        {
            using (var w = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                w.Write(Magic);
                w.Write(Ground.Print);
                w.Write(Seed);
                w.Write(Hours);
                foreach (float v in _moist)
                    w.Write(v);
                w.Write(Kinds.Count);
                for (int k = 0; k < Kinds.Count; ++k)
                {
                    w.Write(Kinds[k].Id);
                    foreach (double v in _usual[k])
                        w.Write(v);
                    foreach (float v in _count[k])
                        w.Write(v);
                }
                w.Write(_stopped.Count);
                foreach (var pair in _stopped)
                {
                    w.Write(pair.Key);
                    w.Write(pair.Value);
                }
            }
        }

        /// <summary>
        /// Reads what Save wrote into this one; false (and nothing changed): it is of another ground, or not whole. A kind it does not know
        /// stays as it was here, one there is none of any more is left out.
        /// </summary>
        public bool Load(Stream stream)
        {
            int seed;
            long hours;
            var moist = new float[_m];
            var counts = new Dictionary<string, (double[] Usual, float[] Count)>(StringComparer.Ordinal);
            var stopped = new SortedDictionary<string, string>(StringComparer.Ordinal);
            try
            {
                using (var r = new BinaryReader(stream, Encoding.UTF8, true))
                {
                    if (r.ReadString() != Magic || r.ReadString() != Ground.Print)
                        return false;
                    seed = r.ReadInt32();
                    hours = r.ReadInt64();
                    for (int p = 0; p < _m; ++p)
                        moist[p] = r.ReadSingle();
                    int kinds = r.ReadInt32();
                    for (int k = 0; k < kinds; ++k)
                    {
                        string id = r.ReadString();
                        var usual = new double[EcoGround.Lands];
                        for (int l = 0; l < usual.Length; ++l)
                            usual[l] = r.ReadDouble();
                        var count = new float[_m];
                        for (int p = 0; p < _m; ++p)
                            count[p] = r.ReadSingle();
                        counts[id] = (usual, count);
                    }
                    for (int left = r.ReadInt32(); left > 0; --left)
                    {
                        string id = r.ReadString();
                        stopped[id] = r.ReadString();
                    }
                }
            }
            catch (Exception e) when (e is IOException || e is FormatException)
            {
                return false;
            }
            if (seed != Seed)
            {
                Seed = seed;
                Lay();
            }
            Hours = hours;
            _moist = moist;
            _stopped = stopped;
            for (int k = 0; k < Kinds.Count; ++k)
                if (counts.TryGetValue(Kinds[k].Id, out var was))
                {
                    _usual[k] = was.Usual;
                    _count[k] = was.Count;
                }
            return true;
        }
    }
}
