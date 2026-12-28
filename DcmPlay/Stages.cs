using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;

namespace DcmPlay
{
    // The room a song is danced in: one for all songs, or one of its own. The room from before comes back afterwards.
    public sealed class Stages
    {
        public const string Same = "-";    // this song keeps the room that is there, whatever is set for all songs
        readonly string file;
        readonly Dictionary<string, string> own = new Dictionary<string, string>();   // song → background
        readonly BepInEx.Configuration.ConfigEntry<string> all;
        string put, before, studio;        // ours now; the game's from before; Edit UI's own studio from before

        public Stages(string file, BepInEx.Configuration.ConfigEntry<string> all)
        {
            this.file = file;
            this.all = all;
            if (!File.Exists(file))
                return;
            foreach (string l in File.ReadAllLines(file))
            {
                string[] c = l.Split('\t');
                if (c.Length == 2 && c[0] != "" && c[1] != "")
                    own[c[0]] = c[1];
            }
        }

        // Empty: nothing chosen for this song
        public string Of(string song) { string s; return own.TryGetValue(song, out s) ? s : ""; }
        public string All { get { return all.Value; } set { all.Value = value; } }

        public void Choose(string song, string background)
        {
            if (background == "")
                own.Remove(song);
            else
                own[song] = background;
            var lines = new List<string>();
            foreach (KeyValuePair<string, string> s in own)
                lines.Add(s.Key + "\t" + s.Value);
            lines.Sort(StringComparer.Ordinal);
            File.WriteAllLines(file, lines.ToArray());
        }

        // Name of the background and what to show: the user's own rooms, then the game's stages
        public static List<KeyValuePair<string, string>> List()
        {
            PhotoBGData.Create();
            var mine = new List<KeyValuePair<string, string>>();
            var game = new List<KeyValuePair<string, string>>();
            foreach (PhotoBGData d in PhotoBGData.data)
            {
                string b = d.create_prefab_name;
                if (string.IsNullOrEmpty(b))
                    continue;
                if (d.category == "Meow Rooms")
                    mine.Add(new KeyValuePair<string, string>(b, d.name));
                else if (b.IndexOf("stage", StringComparison.OrdinalIgnoreCase) >= 0 || b.StartsWith("Theater", StringComparison.OrdinalIgnoreCase))
                    game.Add(new KeyValuePair<string, string>(b, b.Replace('_', ' ')));
            }
            mine.AddRange(game);
            return mine;
        }

        // Before a song starts
        public void Put(string song)
        {
            string s = Of(song);
            if (s == "")
                s = All;
            if (s == Same)
                s = "";
            BgMgr rooms = GameMain.Instance.BgMgr;
            string now = rooms.GetBGName() ?? "";
            if (put != null && now != put)
                put = null;   // changed by hand meanwhile: that one stays
            if (s == "")
            { Back(); return; }
            if (now == s)
                return;
            if (put == null)
            { before = now; studio = Studio("get_Now", null) as string ?? ""; }
            if (studio != "")
                Studio("Remove", null);
            rooms.ChangeBg(s);
            rooms.SetPos(Vector3.zero);
            rooms.SetRot(Vector3.zero);
            put = s;
        }

        // After the last song
        public void Back()
        {
            if (put == null)
                return;
            BgMgr rooms = GameMain.Instance.BgMgr;
            bool still = rooms.GetBGName() == put;
            put = null;
            if (!still)
                return;
            if (studio != "" && true.Equals(Studio("Put", new object[] { studio })))
                return;
            if (before == "")
                rooms.DeleteBg();
            else
                rooms.ChangeBg(before);
        }

        // Edit UI's plain studios and sky pictures are not rooms of the game
        static object Studio(string method, object[] with)
        {
            Type t = AccessTools.TypeByName("EditUi.Backdrop");
            if (t == null)
                return null;
            var m = AccessTools.Method(t, method);
            return m == null ? null : m.Invoke(null, with);
        }
    }
}
