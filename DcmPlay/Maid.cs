using System;
using System.Collections.Generic;
using System.Threading;

namespace DcmPlay
{
    // The maid side: copies the dancer's rotations, then moves hips, feet and hands to where they belong on her body.
    public sealed class MaidRig
    {
        public sealed class Bone
        {
            public string Name, Path;
            public Bone Parent;
            public V3 Rest, Offset;      // Offset is in the parent's axes
            public Quat RestRot, Bind;   // Bind = rest rotation in the parent's axes
            public V3 Pos; public Quat Rot;
            public Dancer.Bone Source;
            public Quat Local { get { return (Parent == null ? Rot : Parent.Rot.Inverse * Rot).Unit; } }
        }

        sealed class Limb
        {
            public Bone Root, Mid, End, Toe;
            public Dancer.Bone SRoot, SMid, SEnd, SToe;
            public V3 Hint;   // where the knee or elbow points in the rest pose
        }

        const double Unit = 0.082;   // metres per MMD unit at the maid's size
        public readonly List<Bone> Bones = new List<Bone>();
        readonly Dictionary<string, Bone> byName = new Dictionary<string, Bone>();
        readonly Dancer dancer;
        readonly Limb[] legs, arms;
        readonly double legScale, touchScale, hipScale;
        public Bone this[string name] { get { return byName[name]; } }

        // Off = plain rotation copy, the same result as the Blender route. Used to compare.
        public bool Correct = true;

        public MaidRig(Dancer dancer, IEnumerable<string[]> rig) : this(dancer, rig, null) { }

        public MaidRig(Dancer dancer, IEnumerable<string[]> rig, Body body)
        {
            this.dancer = dancer;
            foreach (string[] c in rig)
            {
                var b = new Bone
                {
                    Name = c[1],
                    Rest = new V3(Rig.Num(c[3]), Rig.Num(c[4]), Rig.Num(c[5])),
                    RestRot = new Quat(Rig.Num(c[6]), Rig.Num(c[7]), Rig.Num(c[8]), Rig.Num(c[9])).Unit
                };
                if (c[2] != "-")
                    b.Parent = byName[c[2]];
                b.Path = b.Parent == null ? b.Name : b.Parent.Path + "/" + b.Name;
                b.Offset = b.Parent == null ? b.Rest : b.Parent.RestRot.Inverse * (b.Rest - b.Parent.Rest);
                b.Bind = b.Parent == null ? b.RestRot : (b.Parent.RestRot.Inverse * b.RestRot).Unit;
                Bones.Add(b);
                byName[b.Name] = b;
            }
            Link("Bip01", "腰");
            Link("Bip01 Pelvis", "下半身");
            Link("Bip01 Spine", "上半身");
            Link("Bip01 Spine1", "上半身2");
            Link("Bip01 Neck", "首");
            Link("Bip01 Head", "頭");
            legs = new Limb[2];
            arms = new Limb[2];
            for (int i = 0; i < 2; i++)
            {
                string s = i == 0 ? "左" : "右", t = i == 0 ? "Bip01 L " : "Bip01 R ";
                Link(t + "Clavicle", s + "肩");
                Link(t + "UpperArm", s + "腕捩");
                Link(t + "Forearm", s + "ひじ");
                Link(t + "Hand", s + "手首");
                Link(t + "Thigh", s + "足D");
                Link(t + "Calf", s + "ひざD");
                Link(t + "Foot", s + "足首D");
                string[] f = { "親指", "人指", "中指", "薬指", "小指" };
                for (int n = 0; n < 5; n++)
                    for (int k = 0; k < 3; k++)
                        Link(t + "Finger" + n + (k == 0 ? "" : k.ToString()), s + f[n] + (n == 0 ? "０１２" : "１２３")[k]);
                legs[i] = MakeLimb(t, s, "Thigh", "Calf", "Foot", "足D", "ひざD", "足首D", new V3(0, 0, 1));
                legs[i].Toe = byName[t + "Toe1"];
                legs[i].SToe = dancer[s + "つま先"];
                arms[i] = MakeLimb(t, s, "UpperArm", "Forearm", "Hand", "腕", "ひじ", "手首", new V3(0, 0, -1));
            }
            touchScale = Ratio(arms[0]);   // of the reference body: sliders change the arms, not the size of hands, head and hips
            double hips = legs[0].Root.Rest.y;
            if (body != null)
                Fit(body);
            hipScale = legs[0].Root.Rest.y / hips * Unit;
            legScale = Ratio(legs[0]);
        }

        // Takes over her bone lengths. The ankles keep their height: sliders change the legs, not the feet.
        void Fit(Body body)
        {
            double ankle = byName["Bip01 L Foot"].Rest.y;
            foreach (Bone b in Bones)
            {
                V3 own;
                if (b.Parent == null)
                    continue;
                if (body.Offsets.TryGetValue(b.Name, out own) && Body.Plausible(b.Offset, own))
                    b.Offset = own;
                b.Rest = b.Parent.Rest + b.Parent.RestRot * b.Offset;
            }
            var up = new V3(0, ankle - byName["Bip01 L Foot"].Rest.y, 0);
            foreach (Bone b in Bones)
                b.Rest += up;
            Bones[0].Offset = Bones[0].Rest;
        }

        void Link(string bone, string source) { byName[bone].Source = dancer[source]; }

        Limb MakeLimb(string t, string s, string a, string b, string c, string x, string y, string z, V3 hint)
        {
            return new Limb { Root = byName[t + a], Mid = byName[t + b], End = byName[t + c], SRoot = dancer[s + x], SMid = dancer[s + y], SEnd = dancer[s + z], Hint = hint };
        }

        static double Ratio(Limb l)
        {
            return ((l.Mid.Rest - l.Root.Rest).Length + (l.End.Rest - l.Mid.Rest).Length)
                 / ((l.SMid.Rest - l.SRoot.Rest).Length + (l.SEnd.Rest - l.SMid.Rest).Length);
        }

        // MMD faces -Z, the maid faces +Z
        static V3 Turn(V3 v) { return new V3(-v.x, v.y, -v.z); }
        static Quat Turn(Quat q) { return new Quat(-q.x, q.y, -q.z, q.w); }

        // Pass 1 finds how far hips and hands must move in every frame. Smoothing that over time stops joints from snapping.
        public void Plan(int frames) { Plan(new[] { this }, frames); }

        // The same with several maids of the same dance, one thread each. All of them get the plan.
        public static void Plan(MaidRig[] crew, int frames)
        {
            var rise = new double[frames];
            var hands = new[] { new V3[frames], new V3[frames] };
            Each(crew, frames, (m, f) => m.Scan(f, rise, hands));
            double[] lift = Smooth(rise, 4);
            var shift = new V3[2][];
            var bend = new double[4][];
            for (int i = 0; i < 2; i++)
            {
                double[][] axes = { new double[frames], new double[frames], new double[frames] };
                for (int f = 0; f < frames; f++)
                { axes[0][f] = hands[i][f].x; axes[1][f] = hands[i][f].y; axes[2][f] = hands[i][f].z; }
                for (int a = 0; a < 3; a++)
                    axes[a] = Smooth(axes[a], 2);
                shift[i] = new V3[frames];
                for (int f = 0; f < frames; f++)
                    shift[i][f] = new V3(axes[0][f], axes[1][f], axes[2][f]);
            }
            for (int i = 0; i < 4; i++)
                bend[i] = new double[frames];
            foreach (MaidRig m in crew)
            { m.lift = lift; m.shift = shift; m.bend = bend; }
            Each(crew, frames, (m, f) => m.Hinge(f));
            for (int i = 0; i < 4; i++)
                bend[i] = Smooth(bend[i], 2);
        }

        void Scan(int f, double[] rise, V3[][] hands)
        {
            dancer.Pose(f);
            Copy();
            PlaceHips(0);
            rise[f] = HipRise();
            foreach (Limb l in legs)
                Reach(l, FootGoal(l), Bend(l, FootGoal(l), 1));
            Place();
            for (int i = 0; i < 2; i++)
                hands[i][f] = HandShift(i);
        }

        void Hinge(int f)
        {
            dancer.Pose(f);
            Copy();
            PlaceHips(lift[f]);
            for (int i = 0; i < 2; i++)
            {
                V3 goal = FootGoal(legs[i]);
                bend[i][f] = (Bend(legs[i], goal, 1) - Bend(legs[i])) * Fade(Sole(legs[i]) * legScale, 0.03, 0.10);
                Reach(legs[i], goal, Bend(legs[i], goal, 1));
            }
            Place();
            for (int i = 0; i < 2; i++)
                bend[2 + i][f] = Bend(arms[i], arms[i].End.Pos + shift[i][f], 0.6) - Bend(arms[i]);
        }

        // Frames do not depend on each other, so every maid of the crew takes a share of them
        public static void Each(MaidRig[] crew, int frames, Action<MaidRig, int> work)
        {
            Exception error = null;
            var threads = new Thread[crew.Length];
            for (int n = 0; n < crew.Length; n++)
            {
                int first = n;
                threads[n] = new Thread(() =>
                {
                    try
                    { for (int f = first; f < frames; f += crew.Length) work(crew[first], f); }
                    catch (Exception ex) { error = ex; }
                });
                threads[n].IsBackground = true;
                threads[n].Priority = Thread.CurrentThread.Priority;   // made ahead: the game comes first
                threads[n].Start();
            }
            foreach (Thread t in threads)
                t.Join();
            if (error != null)
                throw new InvalidOperationException("Conversion failed: " + error.Message, error);
        }

        double[] lift;     // hips up, metres
        V3[][] shift;      // hands, metres
        double[][] bend;   // knees and elbows, radians more than the dancer

        static double[] Smooth(double[] v, double sigma)
        {
            var r = new double[v.Length];
            int side = (int)(sigma * 3);
            for (int f = 0; f < v.Length; f++)
            {
                double sum = 0;
                for (int n = Math.Max(0, f - side); n <= Math.Min(v.Length - 1, f + side); n++)
                {
                    double w = Math.Exp(-(n - f) * (n - f) / (2 * sigma * sigma));
                    r[f] += v[n] * w;
                    sum += w;
                }
                r[f] /= sum;
            }
            return r;
        }

        // Pass 2
        public void Pose(int frame)
        {
            dancer.Pose(frame);
            Copy();
            if (!Correct)
            {
                Dancer.Bone g = dancer["グルーブ"];
                Bones[0].Rot = (Turn(g.Rot) * Bones[0].RestRot).Unit;
                Bones[0].Pos = Bones[0].Rest + Turn(g.Pos - g.Rest) * Unit;
                Place();
                return;
            }
            PlaceHips(lift[frame]);
            for (int i = 0; i < 2; i++)
                Reach(legs[i], FootGoal(legs[i]), Bend(legs[i]) + bend[i][frame]);
            Place();
            for (int i = 0; i < 2; i++)
                if (shift[i][frame].Length > 1e-5)
                    Reach(arms[i], arms[i].End.Pos + shift[i][frame], Bend(arms[i]) + bend[2 + i][frame]);
            Place();
        }

        void Copy()
        {
            foreach (Bone b in Bones)
                b.Rot = b.Source != null ? (Turn(b.Source.Rot) * b.RestRot).Unit : (b.Parent.Rot * b.Bind).Unit;
        }

        void PlaceHips(double up)
        {
            Bones[0].Pos = Bones[0].Rest;
            Place();
            V3 hip = (legs[0].SRoot.Pos + legs[1].SRoot.Pos) * 0.5, want = Turn(hip) * legScale;
            want.y = legs[0].End.Rest.y + (hip.y - legs[0].SEnd.Rest.y) * legScale + up;
            Bones[0].Pos += want - (legs[0].Root.Pos + legs[1].Root.Pos) * 0.5;
            Place();
        }

        // How far the hips must rise so that standing legs bend as much as the dancer's
        double HipRise()
        {
            double rise = 0, sum = 0;
            foreach (Limb l in legs)
            {
                V3 goal = FootGoal(l), h = l.Root.Pos;
                double far = Stretch(l) * Length(l);
                double flat = (h.x - goal.x) * (h.x - goal.x) + (h.z - goal.z) * (h.z - goal.z);
                double tall = Math.Sqrt(Math.Max(0, far * far - flat));
                double w = Fade(goal.y - l.End.Rest.y, 0.03, 0.12) * Fade(-tall / far, -0.8, -0.4);
                rise += (goal.y + tall - h.y) * w;
                sum += w;
            }
            rise = Math.Max(-0.04, Math.Min(0.04, rise / Math.Max(1, sum)));
            // Her back is longer than the dancer's. With a palm on the floor the hips go down by the full distance, or her arms are too short.
            Dancer.Bone s = legs[0].SRoot, t = legs[1].SRoot;
            double full = legs[0].Root.Rest.y + ((s.Pos.y + t.Pos.y) * 0.5 - s.Rest.y) * hipScale - (legs[0].Root.Pos.y + legs[1].Root.Pos.y) * 0.5;
            double palm = Math.Max(Near(arms[0].SEnd.Pos.y, 0.12, 0.25), Near(arms[1].SEnd.Pos.y, 0.12, 0.25));
            return rise + (full - rise) * palm;
        }

        static double Length(Limb l) { return (l.Mid.Rest - l.Root.Rest).Length + (l.End.Rest - l.Mid.Rest).Length; }

        static double Stretch(Limb l)
        {
            return (l.SEnd.Pos - l.SRoot.Pos).Length / ((l.SMid.Pos - l.SRoot.Pos).Length + (l.SEnd.Pos - l.SMid.Pos).Length);
        }

        // Knee or elbow angle, 0 = straight: the dancer's own, and the one that reaches a goal.
        // slack = share of the dancer's unused reach that may be used
        static double Bend(Limb l) { return Angle((l.SMid.Pos - l.SRoot.Pos).Length, (l.SEnd.Pos - l.SMid.Pos).Length, (l.SEnd.Pos - l.SRoot.Pos).Length); }

        static double Bend(Limb l, V3 goal, double slack)
        {
            double own = Stretch(l), most = (own + (1 - own) * slack) * Length(l);
            return Angle((l.Mid.Rest - l.Root.Rest).Length, (l.End.Rest - l.Mid.Rest).Length, Math.Min(most, (goal - l.Root.Pos).Length));
        }

        static double Angle(double a, double b, double far)
        {
            return Math.PI - Math.Acos(Math.Max(-1, Math.Min(1, (a * a + b * b - far * far) / (2 * a * b))));
        }

        void Place()
        {
            for (int i = 1; i < Bones.Count; i++)
            {
                Bone b = Bones[i];
                if (b.Source == null)
                    b.Rot = (b.Parent.Rot * b.Bind).Unit;
                b.Pos = b.Parent.Pos + b.Parent.Rot * b.Offset;
            }
        }

        // The lowest point of heel and toe keeps the dancer's height above the floor
        V3 FootGoal(Limb l)
        {
            V3 p = Turn(l.SEnd.Pos) * legScale;
            Quat r = Turn(l.SEnd.Rot);
            p.y = Sole(l) * legScale - Math.Min(Under(r, l.End.Rest, l.End.Rest), Under(r, l.End.Rest, l.Toe.Rest));
            return p;
        }

        // Height of the dancer's lowest point, MMD units
        static double Sole(Limb l)
        {
            return l.SEnd.Pos.y + Math.Min(Under(l.SEnd.Rot, l.SEnd.Rest, l.SEnd.Rest), Under(l.SEnd.Rot, l.SEnd.Rest, l.SToe.Rest));
        }

        static double Under(Quat r, V3 ankle, V3 point) { return (r * (new V3(point.x, 0, point.z) - ankle)).y; }

        // Free hands keep the dancer's angles. Near the other hand, head, hips, knees or floor they keep the distance instead.
        V3 HandShift(int i)
        {
            Limb a = arms[i], o = arms[1 - i];
            V3 free = a.End.Pos, s = a.SEnd.Pos, move = new V3(0, 0, 0);
            double sum = 0;
            Pull(ref move, ref sum, free, s, (a.SRoot.Pos + o.SRoot.Pos) * 0.5, (a.Root.Pos + o.Root.Pos) * 0.5, Near((s - o.SEnd.Pos).Length, 0.15, 0.40));
            Dancer.Bone head = dancer["頭"];
            V3 mid = head.Pos + head.Rot * new V3(0, 1.2, 0);
            Pull(ref move, ref sum, free, s, head.Pos, byName["Bip01 Head"].Pos, Near((s - mid).Length, 0.15, 0.30));
            foreach (Limb l in legs)
            {
                Pull(ref move, ref sum, free, s, l.SRoot.Pos, l.Root.Pos, Near((s - l.SRoot.Pos).Length, 0.12, 0.25));
                Pull(ref move, ref sum, free, s, l.SMid.Pos, l.Mid.Pos, Near((s - l.SMid.Pos).Length, 0.12, 0.25));
            }
            Pull(ref move, ref sum, free, s, new V3(s.x, 0, s.z), new V3(free.x, 0, free.z), Near(s.y, 0.12, 0.25));   // hand on the floor
            return move * (1 / Math.Max(1, sum));
        }

        void Pull(ref V3 move, ref double sum, V3 free, V3 hand, V3 from, V3 to, double weight)
        {
            if (weight <= 0)
                return;
            move += (to + Turn(hand - from) * touchScale - free) * weight;
            sum += weight;
        }

        static double Near(double units, double full, double none) { return Fade(units * Unit, full, none); }

        // 1 up to full, 0 from none on, smooth in between
        static double Fade(double x, double full, double none)
        {
            double t = Math.Max(0, Math.Min(1, (none - x) / (none - full)));
            return t * t * (3 - 2 * t);
        }

        // Points the limb at the goal with the given knee or elbow angle. Keeps the plane in which the dancer bends it.
        static void Reach(Limb l, V3 goal, double angle)
        {
            V3 h = l.Root.Pos, k = l.Mid.Pos, e = l.End.Pos;
            double a = (k - h).Length, b = (e - k).Length;
            V3 to = goal - h, dir = to.Unit;
            double d = Math.Sqrt(a * a + b * b + 2 * a * b * Math.Cos(Math.Max(0.01, Math.Min(2.9, angle))));
            // A nearly straight limb has no clear plane of its own, there the joint's hinge decides
            V3 side = Quat.FromTo(e - h, to) * (k - h) + Turn(l.SMid.Parent.Rot) * l.Hint * (a * 0.15);
            side = (side - dir * V3.Dot(side, dir)).Unit;
            double along = (a * a + d * d - b * b) / (2 * d);
            V3 mid = h + dir * along + side * Math.Sqrt(Math.Max(0, a * a - along * along)), end = h + dir * d;
            l.Root.Rot = (Quat.FromTo(k - h, mid - h) * l.Root.Rot).Unit;
            l.Mid.Rot = (Quat.FromTo(e - k, end - mid) * l.Mid.Rot).Unit;
        }
    }
}
