using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace DcmPlay
{
    // One song as the window shows it. Lists have an entry for every camera; those are put together here.
    public sealed class Track
    {
        public const string FoundList = "Found by DCM Play";
        public string Title, Tag, Folder, List;   // List: the file it is written in, without .xml
        // Who shared or traced the dance. One song can have versions by several people. "" = not known.
        public string Artist = "";
        // <info>, written by hand: who made face, camera and music, a link, a note. Only what is there.
        public readonly Dictionary<string, string> About = new Dictionary<string, string>();
        public string Music = "";
        public readonly List<string> Dances = new List<string>(), Faces = new List<string>(), Lips = new List<string>();   // files, by maid
        public readonly List<string> CameraFiles = new List<string>();   // same order as Labels
        public int Number;   // place in the lists
        public bool Found { get { return List == FoundList; } }
        public int Maids;
        public readonly List<string> Labels = new List<string>(), Cameras = new List<string>();   // same order

        static readonly Regex tag = new Regex(@"^\s*[\[【]([^\]】]+)[\]】]\s*"), whole = new Regex(@"^[\[(（【]([^\[\](（【）)】]+)[\])）】]$");
        static readonly Regex camera = new Regex(@"\s*[\[(（【][^\[(（【]*(camera|cam\b|カメラ|angle|アングル)[^\])）】]*[\])）】]\s*$", RegexOptions.IgnoreCase);

        // songs: list name and <song> element, in the order DCM reads them
        public static List<Track> Group(IEnumerable<KeyValuePair<string, XElement>> songs)
        {
            var all = new List<Track>();
            var byKey = new Dictionary<string, Track>();
            var seen = new HashSet<string>();
            foreach (KeyValuePair<string, XElement> entry in songs)
            {
                XElement s = entry.Value;
                string label = (string)s.Attribute("label");
                if (string.IsNullOrEmpty(label) || !seen.Add(label))
                    continue;   // DCM plays the first of two equal names
                string folder = ((string)s.Element("folder") ?? "").Trim(), key = entry.Key + "|" + folder + "|" + (string)s.Element("bgm");
                int maids = 0;
                foreach (XElement m in s.Elements("maid"))
                { key += "|" + ((string)m.Element("customAnimation") ?? (string)m.Element("animation")); maids++; }
                Track t;
                if (!byKey.TryGetValue(key, out t))
                    all.Add(byKey[key] = t = new Track { Folder = folder, Maids = maids, List = entry.Key, Number = all.Count, Music = ((string)s.Element("bgm") ?? "").Trim() });
                t.Labels.Add(label);
                t.CameraFiles.Add(((string)s.Element("wneMotion") ?? (string)s.Element("cameraMotion") ?? "").Trim());
                t.Read(s);
            }
            foreach (Track t in all)
                t.Name();
            return all;
        }

        static readonly Regex by = new Regex(@"(?:^|[\s_\-(（\[])by[\s_\-:：]+(.+?)[)）\]]?$", RegexOptions.IgnoreCase), word = new Regex(@"^(camera|cam|カメラ)(?=[\s_\-:\d]|$)[\s_\-:]*", RegexOptions.IgnoreCase);

        void Read(XElement s)
        {
            XElement i = s.Element("info");
            if (i != null)
            foreach (XAttribute a in i.Attributes())
            { string v = a.Value.Trim(); if (v != "" && !About.ContainsKey(a.Name.LocalName)) About[a.Name.LocalName] = v; }
            if (Labels.Count > 1)
                return;   // the versions share the dance
            foreach (XElement m in s.Elements("maid"))
            {
                Dances.Add(((string)m.Element("customAnimation") ?? "").Trim());
                Faces.Add(((string)m.Element("wneMorph") ?? "").Trim());
                Lips.Add(((string)m.Element("wneLip") ?? "").Trim());
            }
        }

        // VMD\<person>\<song>: a folder of songs by one person
        void Person()
        {
            if (About.TryGetValue("artist", out Artist))
                return;
            string[] f = Folder.Split('\\', '/');
            Artist = f.Length > 2 && f[f.Length - 3].Equals("VMD", StringComparison.OrdinalIgnoreCase) ? f[f.Length - 2] : "";
        }

        // Versions with the same camera file differ in something else
        public bool ManyCameras { get { return new HashSet<string>(CameraFiles).Count > 1; } }

        // Who made the camera, or what sets it apart. "" = not known
        public string CameraName(int i)
        {
            string name = Cameras[i] == "Default" ? "" : word.Replace(Cameras[i], "").Trim();
            Match m = by.Match(Path.GetFileNameWithoutExtension(CameraFiles[i]));
            if (name.Trim('0', '1', '2', '3', '4', '5', '6', '7', '8', '9') == "")
                name = m.Success ? m.Groups[1].Value.Trim() : About.ContainsKey("camera") && Labels.Count == 1 ? About["camera"] : "";
            return name;
        }

        // What the row says under the title
        public string Line
        {
            get
            {
                var parts = new List<string>();
                if (Artist != "")
                    parts.Add(Artist);
                else if (Tag != "" && Tag != "VMD" && Tag != "MEOW")
                    parts.Add(Tag);
                if (Maids > 1)
                    parts.Add(Maids + " maids");
                if (Found)
                    parts.Add("found");
                return string.Join("  ·  ", parts.ToArray());
            }
        }

        // For sorting: brackets and quotes in front do not count
        public string Key { get { string k = Title.TrimStart(" \"'([{（【「『～~*★☆".ToCharArray()); return k == "" ? Title : k; } }

        void Name()
        {
            Person();
            var tags = new List<string>();
            var names = new List<string>();
            var plain = new HashSet<string>();
            foreach (string l in Labels)
            {
                Match m = tag.Match(l);
                bool has = m.Success && m.Length < l.Length;
                tags.Add(has ? m.Groups[1].Value.Trim() : "");
                names.Add(has ? l.Substring(m.Length).Trim() : l.Trim());
                plain.Add(Plain(l.Substring(has ? m.Length : 0)));
            }
            bool sameTag = tags.TrueForAll(t => t == tags[0]), sameName = names.TrueForAll(n => n == names[0]);
            Title = Plain(names[0]);
            if (sameName && !sameTag)
            { Tag = ""; Cameras.AddRange(tags); return; }   // [sitting] Song, [standing] Song
            Tag = tags[0];
            if (sameTag && plain.Count > 1)
            {
                // What the names have in common, without an open bracket
                string common = names[0];
                foreach (string n in names)
                while (!n.StartsWith(common, StringComparison.Ordinal))
                    common = common.Substring(0, common.Length - 1);
                int open = common.LastIndexOfAny("[(（【".ToCharArray());
                if (open > 0 && common.IndexOfAny("])）】".ToCharArray(), open) < 0)
                    common = common.Substring(0, open);
                common = common.Trim(' ', '-', '_');
                if (common.Length > 2)
                    Title = common;
            }
            for (int i = 0; i < names.Count; i++)
            {
                string c = tags[i] == Tag && names[i].StartsWith(Title, StringComparison.Ordinal) ? names[i].Substring(Title.Length).Trim(' ', '-', '_') : Labels[i];
                Match all = whole.Match(c);
                Cameras.Add(c == "" ? "Default" : all.Success ? all.Groups[1].Value : c);
            }
        }

        static string Plain(string name)
        {
            string p = camera.Replace(name, "").Trim();
            return p == "" ? name.Trim() : p;
        }

        public bool Matches(string search)
        {
            if (search == "")
                return true;
            if (Artist.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            foreach (string l in Labels)
            if (l.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            return Folder.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
