using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DcmPlay
{
    // Measure.exe dance.vmd ... : contact errors in cm, before (plain copy) | after (corrected).
    static class Measure
    {
        const double U = 0.082;
        static double P(List<double> l, double p) { if (l.Count == 0) return 0; l.Sort(); return l[(int)((l.Count - 1) * p)]; }
        static double Under(Quat r, V3 a, V3 p) { return (r * (new V3(p.x, 0, p.z) - a)).y; }
        static double Deg(Quat a, Quat b) { return 2 * Math.Acos(Math.Min(1, Math.Abs(Quat.Dot(a, b)))) * 180 / Math.PI; }

        static int Main(string[] files)
        {
            int bad = 0;
            foreach (string file in files)
            {
                var vmd = new Vmd(File.ReadAllBytes(file));
                var line = new List<string>();
                foreach (bool fix in new[] { false, true })
                {
                    var d = new Dancer(vmd, Rig.Rows("S"));
                    var m = new MaidRig(d, Rig.Rows("T")) { Correct = fix };
                    if (fix)
                        m.Plan(vmd.LastFrame + 1);
                    double scale = fix ? U * 0.918 : U;
                    List<double> hand = new List<double>(), floor = new List<double>(), slide = new List<double>(), jerk = new List<double>(), ground = new List<double>();
                    var was = new Dictionary<string, Quat>();
                    var step = new Dictionary<string, double>();
                    V3[] sf = new V3[2], mf = new V3[2];
                    for (int f = 0; f <= vmd.LastFrame; f++)
                    {
                        m.Pose(f);
                        double gap = (d["左手首"].Pos - d["右手首"].Pos).Length * U;
                        if (gap < 0.18)
                            hand.Add(Math.Abs((m["Bip01 L Hand"].Pos - m["Bip01 R Hand"].Pos).Length - gap) * 100);
                        foreach (string n in new[] { "L", "R" })
                        {
                            double y = d[(n == "L" ? "左" : "右") + "手首"].Pos.y * U;
                            if (y < 0.12)
                                ground.Add(Math.Abs(m["Bip01 " + n + " Hand"].Pos.y - y) * 100);
                        }
                        for (int i = 0; i < 2; i++)
                        {
                            string s = i == 0 ? "左" : "右", t = i == 0 ? "Bip01 L " : "Bip01 R ";
                            Dancer.Bone a = d[s + "足首D"], toe = d[s + "つま先"];
                            MaidRig.Bone b = m[t + "Foot"], e = m[t + "Toe1"];
                            Quat r = (b.Rot * b.RestRot.Inverse).Unit;
                            double ss = a.Pos.y + Math.Min(Under(a.Rot, a.Rest, a.Rest), Under(a.Rot, a.Rest, toe.Rest));
                            double ms = b.Pos.y + Math.Min(Under(r, b.Rest, b.Rest), Under(r, b.Rest, e.Rest));
                            if (Math.Abs(ss) * U < 0.02)
                                floor.Add(Math.Abs(ms - ss * U) * 100);
                            if (f > 0)
                            {
                                double v = Flat(a.Pos - sf[i]) * U * 30;
                                if (ss * U < 0.02 && v < 0.03)
                                    slide.Add(Flat(b.Pos - mf[i]) * 3000);
                            }
                            sf[i] = a.Pos;
                            mf[i] = b.Pos;
                            foreach (string n in new[] { "Thigh", "Calf", "UpperArm", "Forearm" })
                            {
                                MaidRig.Bone x = m[t + n];
                                Dancer.Bone src = x.Source;
                                double prev;
                                Quat q;
                                if (was.TryGetValue(x.Name, out q))
                                { double own = Deg(q, x.Rot); step.TryGetValue(x.Name, out prev); double srcStep = Deg(was["s" + x.Name], src.Rot); jerk.Add(own - srcStep); }
                                was[x.Name] = x.Rot;
                                was["s" + x.Name] = src.Rot;
                            }
                        }
                        foreach (MaidRig.Bone b in m.Bones)
                        if (double.IsNaN(b.Rot.x + b.Pos.x))
                            bad++;
                    }
                    line.Add(string.Format("hands {0,4:0.0}/{1,4:0.0} floor {2,4:0.0}/{3,4:0.0} slide {4,4:0.0}/{5,4:0.0} extra turn/frame {6,4:0.0}/{7,5:0.0} palm on floor {10:0.0}/{11:0.0} [{8},{9},{12}]", P(hand, .5), P(hand, .95), P(floor, .5), P(floor, .95), P(slide, .5), P(slide, .95), P(jerk, .99), P(jerk, 1), hand.Count, slide.Count, P(ground, .5), P(ground, .95), ground.Count));
                }
                Console.WriteLine(Path.GetFileNameWithoutExtension(file) + "\n   old " + line[0] + "\n   new " + line[1]);
            }
            if (bad > 0)
                Console.WriteLine("NaN: " + bad);
            return bad;
        }
        static double Flat(V3 v) { return Math.Sqrt(v.x * v.x + v.z * v.z); }
    }
}
