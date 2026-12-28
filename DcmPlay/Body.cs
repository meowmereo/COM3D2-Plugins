using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DcmPlay
{
    // One maid's own proportions. Null everywhere = the reference body in Rig.txt.
    public sealed class Body
    {
        // Bone positions in the parent's axes (Transform.localPosition), as set by the body sliders
        public readonly Dictionary<string, V3> Offsets = new Dictionary<string, V3>();

        // The game lifts tall maids itself: drawn height = Center + (animated height - Center) * Lift
        public double Lift = 1, Center = 0;

        // Same key = same dance (to a tenth of a millimetre)
        public string Key
        {
            get
            {
                var s = new StringBuilder();
                foreach (var b in Offsets)
                    Add(s.Append(b.Key), b.Value.x, b.Value.y, b.Value.z);
                Add(s, Lift, Center);
                return s.ToString();
            }
        }

        static void Add(StringBuilder s, params double[] values)
        {
            foreach (double v in values)
                s.Append(' ').Append(Math.Round(v * 10000).ToString(CultureInfo.InvariantCulture));
        }

        // Height of Tda Miku's head bone in metres, as DCM reads MMD cameras (12.5 units = 1 m)
        public static readonly double CameraHead = Rig.Num(Rig.Rows("S").Find(c => c[1] == "頭")[4]) / 12.5;

        // Height of her head bone when she stands straight. The ankles keep their height, as in the dance.
        public double Head()
        {
            var at = new Dictionary<string, V3>();
            var rest = new Dictionary<string, V3>();
            var turn = new Dictionary<string, Quat>();
            foreach (string[] c in Rig.Rows("T"))
            {
                V3 r = new V3(Rig.Num(c[3]), Rig.Num(c[4]), Rig.Num(c[5])), own;
                rest[c[1]] = r;
                turn[c[1]] = new Quat(Rig.Num(c[6]), Rig.Num(c[7]), Rig.Num(c[8]), Rig.Num(c[9])).Unit;
                if (c[2] == "-")
                { at[c[1]] = r; continue; }
                V3 offset = turn[c[2]].Inverse * (r - rest[c[2]]);
                if (Offsets.TryGetValue(c[1], out own) && Plausible(offset, own))
                    offset = own;
                at[c[1]] = at[c[2]] + turn[c[2]] * offset;
            }
            return at["Bip01 Head"].y - at["Bip01 L Foot"].y + rest["Bip01 L Foot"].y;
        }

        public double Undo(double y) { return Center + (y - Center) / Lift; }

        // A bone that is far from the reference (other skeleton, broken mod) is not trusted
        public static bool Plausible(V3 reference, V3 own)
        {
            double a = reference.Length, b = own.Length;
            if (a < 0.001)
                return b < 0.01;
            return b > a * 0.5 && b < a * 2 && V3.Dot(reference, own) > 0.85 * a * b;
        }
    }
}
