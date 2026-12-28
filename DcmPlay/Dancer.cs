using System;
using System.Collections.Generic;

namespace DcmPlay
{
    // The MMD side: poses the reference skeleton the way MMD does (parents, append bones, leg and toe IK).
    public sealed class Dancer
    {
        public sealed class Bone
        {
            public string Name;
            public Bone Parent, Append;
            public double Ratio;
            public V3 Rest, Offset;
            public V3 KeyPos; public Quat KeyRot;   // from the file
            public Quat Local, Ik = Quat.Identity;  // Local = key + append, Ik = added by the solver
            public V3 Pos; public Quat Rot;         // model space
        }

        readonly List<Bone> bones = new List<Bone>();      // parents always come first
        readonly Dictionary<string, Bone> byName = new Dictionary<string, Bone>();
        readonly Vmd vmd;
        public Bone this[string name] { get { return byName[name]; } }

        public Dancer(Vmd vmd, IEnumerable<string[]> rig)
        {
            this.vmd = vmd;
            var rows = new List<string[]>(rig);
            foreach (string[] c in rows)
            {
                var b = new Bone { Name = c[1], Rest = new V3(Rig.Num(c[3]), Rig.Num(c[4]), Rig.Num(c[5])), Ratio = Rig.Num(c[7]) };
                if (c[2] != "-")
                    b.Parent = byName[c[2]];
                b.Offset = b.Parent == null ? b.Rest : b.Rest - b.Parent.Rest;
                bones.Add(b);
                byName[b.Name] = b;
            }
            foreach (string[] c in rows)
            if (c[6] != "-")
                byName[c[1]].Append = byName[c[6]];
        }

        public void Pose(double frame)
        {
            foreach (Bone b in bones)
            {
                vmd.Sample(b.Name, frame, out b.KeyPos, out b.KeyRot);
                b.Ik = Quat.Identity;
            }
            Update();
            foreach (string s in new[] { "左", "右" })
            {
                if (vmd.IkOn(s + "足ＩＫ", frame))
                    Solve(byName[s + "足ＩＫ"].Pos, byName[s + "足首"], new[] { byName[s + "ひざ"], byName[s + "足"] }, 40, 2.0);
                if (vmd.IkOn(s + "つま先ＩＫ", frame))
                    Solve(byName[s + "つま先ＩＫ"].Pos, byName[s + "つま先"], new[] { byName[s + "足首"] }, 3, 4.0);
            }
            Update();   // append bones copy the solved legs
        }

        void Update() { foreach (Bone b in bones) Update(b); }

        static void Update(Bone b)
        {
            Quat r = b.KeyRot;
            if (b.Append != null)
            {
                Quat a = b.Append.Ik * b.Append.Local;
                if (b.Ratio < 0)
                    a = a.Inverse;
                r = r * Quat.Slerp(Quat.Identity, a, Math.Abs(b.Ratio));
            }
            b.Local = r;
            r = b.Ik * r;
            V3 p = b.Offset + b.KeyPos;
            if (b.Parent == null)
            { b.Pos = p; b.Rot = r; }
            else
            { b.Pos = b.Parent.Pos + b.Parent.Rot * p; b.Rot = b.Parent.Rot * r; }
        }

        // Cyclic coordinate descent as in MMD. A knee (two-link chain) only bends backwards around X.
        static void Solve(V3 goal, Bone tip, Bone[] links, int loops, double step)
        {
            bool leg = links.Length == 2;
            double bend = 0, best = double.MaxValue;
            var keep = new Quat[links.Length];
            for (int n = 0; n < loops; n++)
            {
                for (int i = 0; i < links.Length; i++)
                {
                    Bone l = links[i];
                    Quat inv = l.Rot.Inverse;
                    V3 to = (inv * (goal - l.Pos)).Unit, from = (inv * (tip.Pos - l.Pos)).Unit;
                    double angle = Math.Acos(Math.Max(-1, Math.Min(1, V3.Dot(from, to))));
                    if (leg && i == 0)
                    {
                        angle = Math.Min(angle, step);
                        double up = V3.Dot(Quat.AngleAxis(angle, new V3(1, 0, 0)) * from, to);
                        double down = V3.Dot(Quat.AngleAxis(-angle, new V3(1, 0, 0)) * from, to);
                        double next = bend + (up > down ? angle : -angle);
                        if (n == 0 && next > 0)
                            next = -next;
                        bend = Math.Max(-Math.PI, Math.Min(-0.0087, next));
                        l.Ik = Quat.AngleAxis(bend, new V3(1, 0, 0)) * l.Local.Inverse;
                    }
                    else
                    {
                        if (angle < 1e-7)
                            continue;
                        V3 axis = V3.Cross(from, to).Unit;
                        l.Ik = l.Ik * l.Local * Quat.AngleAxis(Math.Min(angle, step), axis) * l.Local.Inverse;
                    }
                    l.Ik = l.Ik.Unit;
                    for (int j = i; j >= 0; j--)
                        Update(links[j]);
                    Update(tip);
                }
                double miss = (tip.Pos - goal).Length;
                if (miss < best)
                { best = miss; for (int i = 0; i < links.Length; i++) keep[i] = links[i].Ik; }
                if (miss < 1e-4)
                    break;
            }
            for (int i = links.Length - 1; i >= 0; i--)
            { links[i].Ik = keep[i]; Update(links[i]); }
            Update(tip);
        }
    }
}
