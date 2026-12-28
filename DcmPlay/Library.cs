using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace DcmPlay
{
    // Finds songs that are in DCM's song folder but in none of its lists, and describes them the way a list does.
    // A song is a folder with music and a dance. What a .vmd is for is read from the file, not from its name.
    public static class Library
    {
        public sealed class Song
        {
            public string Label, Folder, Music, Camera, Lip;
            public List<string> Dances = new List<string>(), Faces = new List<string>();   // one per maid, a face may be null
        }

        sealed class Motion { public string Name; public int Bones, Morphs, Cameras; public bool Dance; }

        static readonly Dictionary<string, Motion> known = new Dictionary<string, Motion>();
        static readonly Dictionary<string, int> lengths = new Dictionary<string, int>();
        static readonly Regex lip = new Regex("lip|mouth|リップ|口", RegexOptions.IgnoreCase);
        static readonly Regex special = new Regex("fix|固定|ロー|low|サブ|sub|[2-9]", RegexOptions.IgnoreCase);

        // root = ...\DanceCameraMotion. taken = folders already used by lists, relative to root\song.
        public static List<Song> Find(string root, ICollection<string> taken, ICollection<string> labels, Action<string> skipped)
        {
            var songs = new List<Song>();
            string top = Path.Combine(root, "song");
            if (!Directory.Exists(top))
                return songs;
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string t in taken)
                used.Add(Clean(t));
            var names = new HashSet<string>(labels, StringComparer.Ordinal);
            var open = new Stack<string>();
            open.Push(top);
            while (open.Count > 0)
            {
                string dir = open.Pop(), folder = dir.Length == top.Length ? "" : dir.Substring(top.Length + 1);
                if (folder == "プラグイン付属")
                    continue;   // DCM's own samples
                try
                {
                    foreach (string d in Directory.GetDirectories(dir))
                        open.Push(d);
                    if (folder == "" || used.Contains(folder))
                        continue;
                    foreach (Song s in Read(dir, folder))
                    {
                        string name = s.Label;
                        for (int n = 2; !names.Add(s.Label); n++)
                            s.Label = name + " (" + n + ")";
                        songs.Add(s);
                    }
                }
                catch (Exception ex) { skipped(folder + ": " + ex.Message); }
            }
            songs.Sort((a, b) => string.Compare(a.Label, b.Label, StringComparison.OrdinalIgnoreCase));
            return songs;
        }

        static string Clean(string folder) { return folder.Trim().Replace('/', '\\').Trim('\\'); }

        // One song per camera, the first one without a suffix. Empty = not a song folder.
        public static List<Song> Read(string dir, string folder)
        {
            var songs = new List<Song>();
            string music = null;
            long size = 0;
            var motions = new List<Motion>();
            var ready = new List<string>();
            string[] files = Directory.GetFiles(dir);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (string f in files)
            {
                string e = Path.GetExtension(f).ToLowerInvariant();
                if (e == ".vmd")
                { Motion m = Look(f); if (m != null) motions.Add(m); }
                else if (e == ".anm")
                    ready.Add(Path.GetFileName(f));
                else if ((e == ".ogg" || e == ".wav") && new FileInfo(f).Length > size)
                { music = Path.GetFileName(f); size = new FileInfo(f).Length; }
            }
            List<Motion> dances = motions.FindAll(m => m.Dance);
            if (music == null || (dances.Count == 0 && ready.Count == 0))
                return songs;

            var first = new Song { Label = Path.GetFileName(folder), Folder = folder, Music = music };
            if (dances.Count == 0)
            {
                long longest = 0;
                foreach (string n in ready)
                    longest = Math.Max(longest, new FileInfo(Path.Combine(dir, n)).Length);
                foreach (string n in ready)
                if (new FileInfo(Path.Combine(dir, n)).Length > longest * 0.95)
                    first.Dances.Add(n);
            }
            else if (dances.Count == 1)
                first.Dances.Add(dances[0].Name);
            else
            {
                // Dances of the same length belong together: one maid each
                int longest = 0;
                foreach (Motion m in dances)
                    longest = Math.Max(longest, Length(Path.Combine(dir, m.Name)));
                foreach (Motion m in dances)
                if (Length(Path.Combine(dir, m.Name)) > longest * 0.95)
                    first.Dances.Add(m.Name);
            }
            List<Motion> faces = motions.FindAll(m => !m.Dance && m.Morphs > 0);
            Motion mouth = faces.Find(m => lip.IsMatch(m.Name));
            faces.RemoveAll(m => lip.IsMatch(m.Name));
            faces.Sort((a, b) => b.Morphs - a.Morphs);
            if (mouth != null)
                first.Lip = mouth.Name;
            foreach (string dance in first.Dances)
            {
                Motion own = dances.Find(m => m.Name == dance), face = null;
                int best = -1;
                foreach (Motion m in faces)
                {
                    int alike = first.Dances.Count > 1 ? Alike(m.Name, dance) : 0;
                    if (alike > best)
                    { best = alike; face = m; }
                }
                // No face file: the dance brings its own, or the lip file is for the whole face
                if (face == null && mouth != null && (own == null || own.Morphs * 10 < mouth.Morphs))
                { face = mouth; first.Lip = null; }
                first.Faces.Add(face != null ? face.Name : own != null ? own.Name : null);
            }

            List<Motion> cameras = motions.FindAll(m => m.Cameras > 1);
            cameras.Sort((a, b) => Rank(a) != Rank(b) ? Rank(a) - Rank(b) : b.Cameras != a.Cameras ? b.Cameras - a.Cameras : string.CompareOrdinal(a.Name, b.Name));
            songs.Add(first);
            for (int i = 0; i < cameras.Count; i++)
            {
                if (i == 0)
                { first.Camera = cameras[0].Name; continue; }
                var other = new Song { Label = first.Label + " [" + Path.GetFileNameWithoutExtension(cameras[i].Name) + "]", Folder = folder, Music = music, Camera = cameras[i].Name, Lip = first.Lip, Dances = first.Dances, Faces = first.Faces };
                songs.Add(other);
            }
            return songs;
        }

        // Longest piece two names have in common: "face_marine.vmd" goes with "motion_marine.anm"
        static int Alike(string a, string b)
        {
            a = Path.GetFileNameWithoutExtension(a).ToLowerInvariant();
            b = Path.GetFileNameWithoutExtension(b).ToLowerInvariant();
            int best = 0;
            for (int i = 0; i < a.Length; i++)
                for (int j = 0; j < b.Length; j++)
                {
                    int n = 0;
                    while (i + n < a.Length && j + n < b.Length && a[i + n] == b[j + n])
                        n++;
                    best = Math.Max(best, n);
                }
            return best;
        }

        static int Rank(Motion m) { return special.IsMatch(Path.GetFileNameWithoutExtension(m.Name)) ? 1 : 0; }

        // Only the counts in front of each block are read, so a big file costs nothing. Null = not a VMD.
        static Motion Look(string file)
        {
            var info = new FileInfo(file);
            string key = file + "|" + info.Length + "|" + info.LastWriteTimeUtc.Ticks;
            Motion m;
            if (known.TryGetValue(key, out m))
                return m;
            using (var r = new BinaryReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)))
                if (info.Length > 54 && System.Text.Encoding.ASCII.GetString(r.ReadBytes(20)) == "Vocaloid Motion Data")
                {
                    m = new Motion { Name = info.Name };
                    long at = 50;
                    m.Bones = Count(r, ref at, 111);
                    m.Morphs = Count(r, ref at, 23);
                    m.Cameras = Count(r, ref at, 61);
                    m.Dance = m.Bones >= 2000;
                    if (!m.Dance && m.Bones > 1 && m.Bones * 111L + 54 <= info.Length)   // few keys: a short dance, or just the eyes
                    {
                        r.BaseStream.Position = 0;
                        m.Dance = new Vmd(r.ReadBytes((int)info.Length)).Dances;
                    }
                }
            return known[key] = m;
        }

        static int Count(BinaryReader r, ref long at, int size)
        {
            if (at + 4 > r.BaseStream.Length)
                return 0;   // some tools leave out the last blocks
            r.BaseStream.Position = at;
            uint n = r.ReadUInt32();
            at += 4 + (long)n * size;
            return n > int.MaxValue ? 0 : (int)n;
        }

        static int Length(string file)
        {
            string key = file + "|" + new FileInfo(file).LastWriteTimeUtc.Ticks;
            int n;
            if (!lengths.TryGetValue(key, out n))
                lengths[key] = n = new Vmd(File.ReadAllBytes(file)).LastFrame;
            return n;
        }

        public static XDocument ToList(List<Song> songs)
        {
            var list = new XElement("SongList");
            foreach (Song s in songs)
            {
                var song = new XElement("song", new XAttribute("label", s.Label), new XAttribute("type", "song"),
                    new XElement("folder", s.Folder), new XElement("bgm", s.Music));
                if (s.Camera != null)
                    song.Add(new XElement("wneMotion", new XAttribute("slerpType", "2"), s.Camera), new XElement("cameraPositionOffset", new XAttribute("z", "0.5")));
                for (int i = 0; i < s.Dances.Count; i++)
                {
                    var maid = new XElement("maid", new XAttribute("slotNo", i), new XElement("customAnimation", s.Dances[i]));
                    if (s.Faces[i] != null)
                        maid.Add(new XElement("wneMorph", s.Faces[i]));
                    if (s.Lip != null)
                        maid.Add(new XElement("wneLip", s.Lip));
                    song.Add(maid);
                }
                list.Add(song);
            }
            return new XDocument(new XDeclaration("1.0", "utf-8", null), list);
        }
    }
}
