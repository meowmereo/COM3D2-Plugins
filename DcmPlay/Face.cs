using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace DcmPlay
{
    // The face of an MMD motion file, as strengths of the maid's own face morphs
    public sealed class Face
    {
        sealed class Part { public string Morph; public float Strength; }
        sealed class Move { public Part[] Parts; public List<KeyValuePair<double, float>> Keys; }

        static readonly Dictionary<string, Part[]> table = new Dictionary<string, Part[]>();
        static readonly HashSet<string> sounds = new HashSet<string>(), marks = new HashSet<string>();
        static Part[] limit = new Part[0];

        // Every morph a song may move. All of them are set in every frame, so nothing of the maid's own expression is left over.
        public static readonly string[] Morphs =
        {
            "eyeclose", "eyeclose2", "eyeclose3", "eyeclose5", "eyeclose6", "eyeclose7", "eyeclose8", "eyebig", "hitomis", "hitomih",
            "mayuv", "mayuw", "mayuha", "mayuup", "mayuvhalf", "moutha", "mouthi", "mouthc", "mouths", "mouthup", "mouthdw",
            "mouthuphalf", "mouthhe",
            "tangout", "tangup", "tangs", "tangopen", "tanga", "tangi", "tangwidth", "tangroll",
            "hohos", "hoho", "hohol", "hoho2", "tear1", "tear2", "tear3", "namida", "shock", "yodare"
        };

        static Face()
        {
            using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Faces.txt"), Encoding.UTF8))
                for (string l; (l = r.ReadLine()) != null;)
                {
                    string[] c = l.Split('\t');
                    if (c.Length < 3 || l[0] == '#')
                        continue;
                    var parts = new List<Part>();
                    foreach (string p in c[1].Split(','))
                    { string[] s = p.Split('*'); parts.Add(new Part { Morph = s[0], Strength = s.Length > 1 ? (float)Rig.Num(s[1]) : 1 }); }
                    if (c[0] == "limit")
                        limit = parts.ToArray();
                    else
                        foreach (string name in c[2].Split(' '))
                        {
                            table[name] = parts.ToArray();
                            if (c[0] == "mouth")
                                sounds.Add(name);
                            if (c[0] == "marks")
                                marks.Add(parts[0].Morph);
                        }
                }
        }

        readonly List<Move> moves = new List<Move>();

        // The same name is written in several ways
        static string Plain(string name)
        {
            return name.Replace('２', '2').Replace("ｳｨﾝｸ", "ウィンク").Replace("ウインク", "ウィンク");
        }

        // lips: a second file for the sounds alone, or null. Shifts in frames, later when positive.
        public Face(byte[] data, double shift, byte[] lips, double lipShift)
        {
            Read(data, shift, n => lips == null || !sounds.Contains(n));
            if (lips != null)
                Read(lips, lipShift, n => sounds.Contains(n));
        }

        public int Count { get { return moves.Count; } }

        void Read(byte[] data, double shift, Predicate<string> wanted)
        {
            var found = new Dictionary<string, Move>();
            using (BinaryReader r = Vmd.Open(data))
            {
                Vmd.Skip(r, 111);
                for (uint n = Vmd.Left(r) < 4 ? 0 : r.ReadUInt32(); n > 0 && Vmd.Left(r) >= 23; n--)
                {
                    string name = Plain(Vmd.Text(r, 15));
                    double frame = r.ReadUInt32() + shift;
                    float value = r.ReadSingle();
                    Part[] parts;
                    if (!table.TryGetValue(name, out parts) || !wanted(name))
                        continue;
                    Move m;
                    if (!found.TryGetValue(name, out m))
                        found[name] = m = new Move { Parts = parts, Keys = new List<KeyValuePair<double, float>>() };
                    m.Keys.Add(new KeyValuePair<double, float>(frame, Math.Max(0, Math.Min(1, value))));
                }
            }
            foreach (Move m in found.Values)
            {
                if (!m.Keys.Exists(k => k.Value > 0.001f))
                    continue;   // only written down, never used
                m.Keys.Sort((a, b) => a.Key.CompareTo(b.Key));
                moves.Add(m);
            }
        }

        // All morphs at this frame. Several MMD morphs may move the same one: they are added up here, in every frame.
        public void At(double frame, Dictionary<string, float> result)
        {
            foreach (string m in Morphs)
                result[m] = 0;
            foreach (Move m in moves)
            {
                float v = Value(m.Keys, frame);
                if (v > 0)
                foreach (Part p in m.Parts)
                    result[p.Morph] += v * p.Strength;
            }
            foreach (string m in Morphs)
                result[m] = Math.Min(1, result[m]);
            foreach (Part p in limit)
                result[p.Morph] = Math.Min(p.Strength, result[p.Morph]);
            foreach (string m in marks)
                result[m] = result[m] < 0.5f ? 0 : 1;   // blush and tears are there or not
            Lids(result);
        }

        static float Value(List<KeyValuePair<double, float>> keys, double frame)
        {
            int at = 0;
            for (int end = keys.Count; at + 1 < end;)
            {
                int mid = (at + end) / 2;
                if (keys[mid].Key <= frame)
                    at = mid;
                else
                    end = mid;
            }
            KeyValuePair<double, float> a = keys[at];
            if (frame <= a.Key || at + 1 == keys.Count)
                return a.Value;
            KeyValuePair<double, float> b = keys[at + 1];
            return a.Value + (b.Value - a.Value) * (float)((frame - a.Key) / (b.Key - a.Key));
        }

        // An eye cannot be more than closed: each lid gets at most 1 from everything that closes it
        static void Lids(Dictionary<string, float> r)
        {
            float close = r["eyeclose"], smile = Math.Min(r["eyeclose2"], 1 - close), room = 1 - close - smile;
            r["eyeclose2"] = smile;
            Pair(r, "eyeclose5", "eyeclose6", room);
            Pair(r, "eyeclose7", "eyeclose8", room);
            r["eyeclose3"] = Math.Min(r["eyeclose3"], room);
        }

        static void Pair(Dictionary<string, float> r, string a, string b, float room)
        {
            r[a] = Math.Min(r[a], room);
            r[b] = Math.Min(r[b], room - r[a]);
        }
    }
}
