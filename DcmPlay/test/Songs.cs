using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using DcmPlay;

// Compares automatic detection with songs that were entered by hand. Songs.exe <DanceCameraMotion folder> <list.xml> ...
static class SongsTest
{
    static int Main(string[] a)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        int songs = 0, music = 0, dance = 0, camera = 0, first = 0, face = 0, lip = 0, withCam = 0, withLip = 0;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        long worst = 0;
        foreach (string file in a.Skip(1))
            foreach (XElement s in XDocument.Load(file).Root.Elements("song"))
            {
                string folder = (string)s.Element("folder"), label = (string)s.Attribute("label");
                var t = System.Diagnostics.Stopwatch.StartNew();
                List<Library.Song> found = Library.Read(Path.Combine(a[0], "song\\" + folder), folder);
                worst = Math.Max(worst, t.ElapsedMilliseconds);
                songs++;
                if (found.Count == 0)
                { Console.WriteLine("NOT FOUND  " + label); continue; }
                var f = found[0];
                var wrong = new List<string>();
                Func<string, string, bool> same = (x, y) => string.Equals((x ?? "").Trim(), y ?? "", StringComparison.OrdinalIgnoreCase);
                if (same((string)s.Element("bgm"), f.Music))
                    music++;
                else
                    wrong.Add("music: " + f.Music + " <> " + (string)s.Element("bgm"));
                string cam = (string)s.Element("wneMotion");
                if (cam != null)
                { withCam++; if (found.Any(x => same(cam, x.Camera))) camera++; else wrong.Add("camera missing: " + cam); if (same(cam, f.Camera)) first++; else wrong.Add("first camera " + f.Camera + " <> " + cam); }
                var maids = s.Elements("maid").ToList();
                var want = maids.Select(m => Path.GetFileNameWithoutExtension((string)m.Element("customAnimation"))).ToList();
                var got = f.Dances.Select(Path.GetFileNameWithoutExtension).ToList();
                if (want.OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(got.OrderBy(x => x, StringComparer.Ordinal)))
                    dance++;
                else
                    wrong.Add("dance: " + string.Join(" + ", got) + " <> " + string.Join(" + ", want));
                string wm = (string)maids[0].Element("wneMorph"), gm = f.Faces[Math.Max(0, got.IndexOf(want[0]))];
                if (same(wm, gm))
                    face++;
                else
                    wrong.Add("face: " + gm + " <> " + wm);
                string wl = (string)maids[0].Element("wneLip");
                if (wl != null)
                { withLip++; if (same(wl, f.Lip)) lip++; else wrong.Add("lip: " + f.Lip + " <> " + wl); }
                if (wrong.Count > 0)
                    Console.WriteLine(label + "\n      " + string.Join("\n      ", wrong));
            }
        Console.WriteLine("{0} songs: music {1}, dance {2}, camera found {3}/{4} (first choice {5}), face {6}, lip {7}/{8}; {9} ms, slowest folder {10} ms", songs, music, dance, camera, withCam, first, face, lip, withLip, watch.ElapsedMilliseconds, worst);
        return 0;
    }
}
