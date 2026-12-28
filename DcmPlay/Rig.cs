using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace DcmPlay
{
    // Rig.txt: S = MMD reference skeleton (MMD units), T = maid in the same pose (metres, Unity axes).
    public static class Rig
    {
        static readonly List<string[]> rows = Load();

        static List<string[]> Load()
        {
            var list = new List<string[]>();
            using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Rig.txt"), Encoding.UTF8))
                for (string l; (l = r.ReadLine()) != null;)
                    if (l.Length > 0)
                        list.Add(l.Split('\t'));
            return list;
        }

        public static List<string[]> Rows(string kind) { return rows.FindAll(c => c[0] == kind); }
        public static double Num(string s) { return double.Parse(s, CultureInfo.InvariantCulture); }
    }
}
