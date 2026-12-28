using System;
using System.IO;
using System.Text;

namespace DcmPlay
{
    public static class Converter
    {
        public const double Rate = 30;

        public static byte[] ToAnm(byte[] vmd, Body body) { return ToAnm(vmd, true, body); }

        public static byte[] ToAnm(byte[] file, bool correct, Body body)
        {
            var vmd = new Vmd(file);
            var crew = new MaidRig[Math.Max(1, Math.Min(8, Environment.ProcessorCount - 1))];
            for (int n = 0; n < crew.Length; n++)
                crew[n] = new MaidRig(new Dancer(vmd, Rig.Rows("S")), Rig.Rows("T"), body) { Correct = correct };
            MaidRig maid = crew[0];
            int frames = vmd.LastFrame + 1, bones = maid.Bones.Count;
            if (correct)
                MaidRig.Plan(crew, frames);
            var keys = new float[bones][];
            for (int b = 0; b < bones; b++)
                keys[b] = new float[frames * 4];
            var root = new float[frames * 3];
            MaidRig.Each(crew, frames, (m, f) =>
            {
                m.Pose(f);
                for (int b = 0; b < bones; b++)
                    Put(keys[b], f, m.Bones[b].Local);
                V3 p = m.Bones[0].Pos;
                if (body != null)
                    p.y = body.Undo(p.y);
                root[f * 3] = (float)p.x;
                root[f * 3 + 1] = (float)p.y;
                root[f * 3 + 2] = (float)p.z;
            });
            foreach (float[] k in keys)
                Align(k);
            // Same layout as the game's own poses: rotations for every bone, position only for Bip01.
            // Twist, hip and breast bones are left out, so the game's own twist and physics drive them.
            using (var m = new MemoryStream())
            {
                var w = new BinaryWriter(m, Encoding.UTF8);
                w.Write("CM3D2_ANIM");
                w.Write(1000);
                for (int b = 0; b < bones; b++)
                {
                    bool still = !Moves(keys[b], 4, frames);
                    w.Write((byte)1);
                    w.Write(maid.Bones[b].Path);
                    for (int c = 0; c < 4; c++)
                        Channel(w, 100 + c, keys[b], c, 4, frames, still);
                    if (b == 0)
                    for (int c = 0; c < 3; c++)
                        Channel(w, 104 + c, root, c, 3, frames, false);
                }
                w.Write((byte)0);
                w.Flush();
                return m.ToArray();
            }
        }

        static void Put(float[] k, int f, Quat q)
        {
            int i = f * 4;
            k[i] = (float)q.x;
            k[i + 1] = (float)q.y;
            k[i + 2] = (float)q.z;
            k[i + 3] = (float)q.w;
        }

        // No sign jumps between keys
        static void Align(float[] k)
        {
            for (int i = 4; i < k.Length; i += 4)
                if (k[i - 4] * k[i] + k[i - 3] * k[i + 1] + k[i - 2] * k[i + 2] + k[i - 1] * k[i + 3] < 0)
                    for (int c = 0; c < 4; c++)
                        k[i + c] = -k[i + c];
        }

        static bool Moves(float[] k, int size, int frames)
        {
            for (int i = size; i < frames * size; i++)
            if (Math.Abs(k[i] - k[i % size]) > 1e-5)
                return true;
            return false;
        }

        static void Channel(BinaryWriter w, int id, float[] k, int c, int size, int frames, bool still)
        {
            int last = frames - 1, step = still ? Math.Max(1, last) : 1;
            w.Write((byte)id);
            w.Write(still && last > 0 ? 2 : frames);
            for (int f = 0; f <= last; f += step)
            {
                int a = Math.Max(0, f - 1), b = Math.Min(last, f + 1);
                float slope = still || a == b ? 0 : (float)((k[b * size + c] - k[a * size + c]) * Rate / (b - a));
                w.Write((float)(f / Rate));
                w.Write(k[f * size + c]);
                w.Write(slope);
                w.Write(slope);
            }
        }
    }
}
