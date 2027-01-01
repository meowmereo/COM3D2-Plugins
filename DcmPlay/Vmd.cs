using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace DcmPlay
{
    // Body part of an MMD motion file: bone keys and the IK on/off switches.
    public sealed class Vmd
    {
        sealed class Key
        {
            public int Frame;
            public V3 Pos;
            public Quat Rot;
            public byte[] Curve;   // x1,y1,x2,y2 for X, Y, Z and rotation
        }

        readonly Dictionary<string, List<Key>> bones = new Dictionary<string, List<Key>>();
        readonly Dictionary<string, List<KeyValuePair<int, bool>>> ik = new Dictionary<string, List<KeyValuePair<int, bool>>>();
        public int LastFrame { get; private set; }
        public string Model { get; private set; }

        public Vmd(byte[] data)
        {
            using (var r = new BinaryReader(new MemoryStream(data, false)))
            {
                string magic = Text(r, 30);
                if (!magic.StartsWith("Vocaloid Motion Data"))
                    throw new InvalidDataException("Not a VMD file");
                Model = Text(r, magic == "Vocaloid Motion Data file" ? 10 : 20);
                for (uint n = r.ReadUInt32(); n > 0; n--)
                {
                    string name = Text(r, 15);
                    var k = new Key { Frame = (int)r.ReadUInt32() };
                    k.Pos = new V3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    k.Rot = new Quat(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()).Unit;
                    byte[] c = r.ReadBytes(64);
                    if (c.Length < 64)
                        throw new EndOfStreamException("VMD file is cut short");
                    // MMD reuses bytes 2 and 3 as flags. The second row repeats them, moved by one.
                    c[2] = c[17];
                    c[3] = c[18];
                    k.Curve = new byte[16];
                    Array.Copy(c, k.Curve, 16);
                    List<Key> t;
                    if (!bones.TryGetValue(name, out t))
                        bones[name] = t = new List<Key>();
                    t.Add(k);
                    if (k.Frame > LastFrame)
                        LastFrame = k.Frame;
                }
                foreach (int size in new[] { 23, 61, 28, 9 })   // morphs, camera, light, shadow
                    if (Left(r) >= 4)
                        r.BaseStream.Seek(Math.Min((long)r.ReadUInt32() * size, Left(r) - 0), SeekOrigin.Current);
                if (Left(r) >= 4)
                    for (uint n = r.ReadUInt32(); n > 0 && Left(r) >= 9; n--)
                    {
                        int frame = (int)r.ReadUInt32();
                        r.ReadByte();
                        for (uint m = r.ReadUInt32(); m > 0 && Left(r) >= 21; m--)
                        {
                            string name = Text(r, 20);
                            List<KeyValuePair<int, bool>> list;
                            if (!ik.TryGetValue(name, out list))
                                ik[name] = list = new List<KeyValuePair<int, bool>>();
                            list.Add(new KeyValuePair<int, bool>(frame, r.ReadByte() != 0));
                        }
                    }
            }
            foreach (var t in bones.Values)
                t.Sort((a, b) => a.Frame.CompareTo(b.Frame));
            foreach (var l in ik.Values)
                l.Sort((a, b) => a.Key.CompareTo(b.Key));
        }

        // At the first bone key's count, whatever the age of the file
        public static BinaryReader Open(byte[] data)
        {
            var r = new BinaryReader(new MemoryStream(data, false));
            string magic = Text(r, 30);
            if (!magic.StartsWith("Vocaloid Motion Data"))
                throw new InvalidDataException("not a VMD file");
            Text(r, magic == "Vocaloid Motion Data file" ? 10 : 20);
            return r;
        }

        // Over one section: a count and that many entries
        public static void Skip(BinaryReader r, int size)
        {
            if (Left(r) >= 4)
                r.BaseStream.Seek(Math.Min((long)r.ReadUInt32() * size, Left(r)), SeekOrigin.Current);
        }

        public static long Left(BinaryReader r) { return r.BaseStream.Length - r.BaseStream.Position; }

        // Names are Shift-JIS. The game's Mono has no such encoding, Windows does.
        public static string Text(BinaryReader r, int size)
        {
            byte[] b = r.ReadBytes(size);
            int n = Array.IndexOf(b, (byte)0);
            if (n < 0)
                n = b.Length;
            var c = new char[size];
            return n == 0 ? "" : new string(c, 0, MultiByteToWideChar(932, 0, b, n, c, size));
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern int MultiByteToWideChar(uint page, uint flags, byte[] text, int size, [Out] char[] result, int room);

        // Moves the body, not just the eyes
        public bool Dances { get { return bones.ContainsKey("センター") || bones.ContainsKey("左腕") || bones.ContainsKey("上半身"); } }

        public bool Has(string bone) { return bones.ContainsKey(bone); }

        public bool IkOn(string bone, double frame)
        {
            List<KeyValuePair<int, bool>> l;
            bool on = true;
            if (ik.TryGetValue(bone, out l))
                foreach (var k in l)
                { if (k.Key > frame) break; on = k.Value; }
            return on;
        }

        public void Sample(string bone, double frame, out V3 pos, out Quat rot)
        {
            List<Key> k;
            pos = new V3(0, 0, 0);
            rot = Quat.Identity;
            if (!bones.TryGetValue(bone, out k))
                return;
            int at = 0;
            for (int end = k.Count; at + 1 < end;)   // last key at or before the frame
            {
                int mid = (at + end) / 2;
                if (k[mid].Frame <= frame)
                    at = mid;
                else
                    end = mid;
            }
            Key a = k[at];
            pos = a.Pos;
            rot = a.Rot;
            if (frame <= a.Frame || at + 1 == k.Count)
                return;
            Key b = k[at + 1];
            double u = (frame - a.Frame) / (b.Frame - a.Frame);
            pos = new V3(a.Pos.x + (b.Pos.x - a.Pos.x) * Ease(b.Curve, 0, u),
                         a.Pos.y + (b.Pos.y - a.Pos.y) * Ease(b.Curve, 1, u),
                         a.Pos.z + (b.Pos.z - a.Pos.z) * Ease(b.Curve, 2, u));
            rot = Quat.Slerp(a.Rot, b.Rot, Ease(b.Curve, 3, u));
        }

        static double Ease(byte[] c, int i, double x)
        {
            return Ease(c[i] / 127.0, c[4 + i] / 127.0, c[8 + i] / 127.0, c[12 + i] / 127.0, x);
        }

        // MMD's curve through (x1,y1) and (x2,y2): how far the movement is when x of the time is over
        public static double Ease(double x1, double y1, double x2, double y2, double x)
        {
            if (x1 == y1 && x2 == y2)
                return x;
            double lo = 0, hi = 1, t = x;
            for (int n = 0; n < 24; n++)
            {
                double s = 1 - t, v = 3 * s * s * t * x1 + 3 * s * t * t * x2 + t * t * t;
                if (v < x)
                    lo = t;
                else
                    hi = t;
                t = (lo + hi) / 2;
            }
            double q = 1 - t;
            return 3 * q * q * t * y1 + 3 * q * t * t * y2 + t * t * t;
        }
    }
}
