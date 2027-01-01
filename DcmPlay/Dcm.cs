using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Xml.Linq;
using HarmonyLib;

namespace DcmPlay
{
    // What the song window needs from the player behind it
    public interface IDeck
    {
        bool Ready { get; }
        bool Playing { get; }
        bool Paused { get; }
        bool Busy { get; }       // still dressing the maids or taking the first pose
        string Label { get; }
        float Time { get; }
        float Length { get; }   // where the song ends, in seconds
        string Obstacle { get; }
        List<Track> Tracks(bool again);
        string Cover(Track track);   // an image file, or null
        bool Play(string label);
        void Stop();
        void Pause();
        void Seek(float time);
        void ToggleWindow();
        void Retime();   // the song's time or camera time was changed
        void Prepare(Track track);   // makes its dance in the background
        bool Prepared { get; }       // what was asked for last is there
        string Folder(Track track);  // or null
        bool CameraChoice { get; }   // paused, with a camera of the song that can be let go
        bool CameraFree { get; set; }
        void Tick();   // every frame, also without the window
    }

    sealed class DcmDeck : IDeck
    {
        public bool Ready { get { return Dcm.Ready; } }
        public bool Playing { get { return Dcm.Playing; } }
        public bool Paused { get { return Dcm.Paused; } }
        public bool Busy { get { return Dcm.Busy; } }
        public string Label { get { return Dcm.Label; } }
        public float Time { get { return Dcm.Time; } }
        public float Length { get { return Dcm.End; } }
        public string Obstacle { get { return Dcm.Obstacle; } }
        public List<Track> Tracks(bool again) { return Dcm.Tracks(again); }
        public string Cover(Track track) { return SongFolder.Cover(Dcm.Folder(track)); }
        public bool Play(string label) { return Dcm.Play(label); }
        public void Stop() { Dcm.Stop(); }
        public void Pause() { Dcm.Pause(); }
        public void Seek(float time) { Dcm.Seek(time); }
        public void ToggleWindow() { Dcm.ToggleWindow(); }
        public void Tick() { Dcm.Tick(); }
        public void Retime() { Dcm.Retime(); }
        public void Prepare(Track track) { Dcm.Prepare(track); }
        public bool Prepared { get { return DcmPlay.Songs.Granted; } }
        public string Folder(Track track) { return Dcm.Folder(track); }
        public bool CameraChoice { get { return Dcm.CameraChoice; } }
        public bool CameraFree
        {
            get { return Dcm.CameraFree; }
            set { if (value) Dcm.FreeCamera(); else Dcm.HoldCamera(); }
        }
    }

    // The part of DanceCameraMotion this plugin uses: its song list and its start, pause and stop buttons.
    public static partial class Dcm
    {
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static Type main;
        static FieldInfo songs, gui, windows, maids, labels, label, playing, paused, official, end, last, added, dress, group, sort;
        static MethodInfo getList, getGroups, startOrStop, pause, seek, time, window, active, dancing;
        static PropertyInfo isSong, groupOn, title, root, dressing, posing;
        static bool behind;
        static string file;
        static Action<string> info, warn;
        static object target;

        public static readonly HashSet<string> Found = new HashSet<string>();   // songs that are in no list

        public static void Install(Harmony harmony, Assembly dcm, string listFile, Action<string> onInfo, Action<string> onWarning)
        {
            file = listFile;
            info = onInfo;
            warn = onWarning;
            const string space = "COM3D2.DanceCameraMotion.Plugin.";
            main = dcm.GetType(space + "DanceCameraMotion", true);
            songs = Field("songMgr");
            gui = Field("guiMgr");
            windows = Field("maidWindowMgr");
            maids = Field("maidMgr");
            dress = Field("dressMgr");
            labels = Field("danceLabelDic");
            label = Field("danceLabel");
            playing = Field("isFreeDance");
            paused = Field("isFreeStoped");
            official = Field("isDance");
            end = Field("endBgmTime");
            last = Field("freeSliderMax");
            added = Field("additionalBgmTime");
            group = Field("danceGroupIndex");
            sort = Field("danceListSortType");
            getList = Method(main, "GetDanceList", typeof(int));
            getGroups = Method(main, "GetDanceListGroup", typeof(int));
            startOrStop = Method(main, "StartOrStopDance");
            pause = Method(main, "StopFreeDance", typeof(bool));
            seek = Method(main, "SetAnimationAndBgmTime", typeof(float), typeof(bool));
            time = Method(main, "GetBgmTime");
            window = Method(main, "ClickGearButton", typeof(UnityEngine.GameObject));
            active = Method(maids.FieldType, "GetActiveMaids");
            dancing = Method(maids.FieldType, "GetDanceMaids", typeof(List<Maid>));
            isSong = Property(songs.FieldType, "IsSong");
            groupOn = Property(gui.FieldType, "IsFreeGroupOn");
            title = Property(windows.FieldType, "IsTitle");
            dressing = Property(dress.FieldType, "IsStarting");
            posing = Property(songs.FieldType, "IsPoseCash");
            InstallEnding(harmony, dcm.GetType(space + "CameraManager", true));
            InstallView(dcm.GetType(space + "MyHelper", true), dcm.GetType(space + "CameraManager", true));
            root = Property(dcm.GetType(space + "MyHelper", true), "RootFolder");
            harmony.Patch(Method(dcm.GetType(space + "FileReader", true), "GetFreeDanceLabel", typeof(string), typeof(bool)), postfix: new HarmonyMethod(typeof(Dcm), "AddFound"));
        }

        static FieldInfo Field(string name)
        {
            FieldInfo f = main.GetField(name, All);
            if (f == null)
                throw new MissingFieldException(main.FullName, name);
            return f;
        }

        static MethodInfo Method(Type t, string name, params Type[] args)
        {
            MethodInfo m = t.GetMethod(name, All, null, args, null);
            if (m == null)
                throw new MissingMethodException(t.FullName, name);
            return m;
        }

        static PropertyInfo Property(Type t, string name)
        {
            PropertyInfo p = t.GetProperty(name, All);
            if (p == null)
                throw new MissingMemberException(t.FullName, name);
            return p;
        }

        // GetFreeDanceLabel: list file -> its songs. One more list, written by this plugin, holds the songs that are in no other.
        static void AddFound(bool __1, Dictionary<string, List<string>> __result)
        {
            if (!__1 || __result == null)
                return;
            try
            {
                Found.Clear();
                var known = new HashSet<string>();
                var folders = new List<string>();
                foreach (KeyValuePair<string, List<string>> list in __result)
                {
                    known.UnionWith(list.Value);
                    foreach (XElement f in XDocument.Load(list.Key).Descendants("folder"))
                        folders.Add(f.Value);
                }
                List<Library.Song> all = Library.Find((string)root.GetValue(null, null), folders, known, s => warn("Skipped " + s));
                if (all.Count == 0)
                    return;
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                Library.ToList(all).Save(file);
                __result[file] = all.ConvertAll(s => s.Label);
                Found.UnionWith(__result[file]);
                info(all.Count + " songs found that are in no list: " + string.Join(", ", __result[file].ToArray()));
            }
            catch (Exception ex) { Found.Clear(); __result.Remove(file); warn("Cannot look for songs: " + ex); }
        }

        public static bool Ready
        {
            get
            {
                if (target as UnityEngine.Object == null)
                    target = UnityEngine.Object.FindObjectOfType(main);
                return target as UnityEngine.Object != null;
            }
        }

        public static object Target { set { target = value; } }

        public static bool Playing { get { return (bool)playing.GetValue(target); } }
        public static bool Paused { get { return (bool)paused.GetValue(target); } }
        // DCM holds the song back while it prepares, and starts it by itself. Pausing or seeking then would leave music and dance apart.
        public static bool Busy
        {
            get { return Playing && ((bool)dressing.GetValue(dress.GetValue(target), null) || (bool)posing.GetValue(songs.GetValue(target), null)); }
        }

        public static string Label { get { return (string)label.GetValue(target); } }
        public static float Time { get { return (float)time.Invoke(target, null); } }
        public static float End { get { return (float)end.GetValue(target); } }

        // Why a song cannot start here, or null
        public static string Obstacle
        {
            get
            {
                if ((bool)official.GetValue(target))
                    return "Not during one of the game's own dances";
                if ((bool)title.GetValue(windows.GetValue(target), null))
                    return "Load a game first";
                var here = active.Invoke(maids.GetValue(target), null) as ICollection;
                return here == null || here.Count == 0 ? "No maid here to dance" : null;
            }
        }

        // All songs, in the order of the lists. Looks at the disk again only when asked to.
        public static List<string> Songs(bool again)
        {
            object manager = songs.GetValue(target);
            var known = labels.GetValue(target) as Dictionary<string, List<string>>;
            if (again || known == null || known.Count == 0 || !(bool)isSong.GetValue(manager, null))
            {
                string before = Label;
                bool change = !(bool)isSong.GetValue(manager, null);
                isSong.SetValue(manager, true, null);
                getList.Invoke(target, new object[] { 0 });
                if (change)   // what DCM does when its own song switch is used
                {
                    getGroups.Invoke(target, new object[] { 0 });
                    group.SetValue(target, 0);
                    sort.SetValue(target, Enum.ToObject(sort.FieldType, 0));
                }
                known = labels.GetValue(target) as Dictionary<string, List<string>>;
                if (known != null)
                foreach (List<string> l in known.Values)
                if (before != null && l.Contains(before))
                    label.SetValue(target, before);
            }
            var all = new List<string>();
            if (known != null)
            foreach (List<string> l in known.Values)
                all.AddRange(l);
            return all;
        }

        // False: DCM did not start it, its reason is in the log
        public static bool Play(string song)
        {
            if (Playing)
                Stop();
            Songs(false);
            groupOn.SetValue(gui.GetValue(target), false, null);   // a group would choose its own song
            label.SetValue(target, song);
            startOrStop.Invoke(target, null);
            return Playing;
        }

        public static void Stop()
        {
            HoldCamera();
            if (Playing)
                startOrStop.Invoke(target, null);
        }

        public static void Pause()
        {
            HoldCamera();
            bool p = !Paused;
            pause.Invoke(target, new object[] { p });
            paused.SetValue(target, p);
        }

        // The same as DCM's own time slider
        public static void Seek(float to)
        {
            bool p = Paused;
            seek.Invoke(target, new object[] { to, p });
            Adjust.Resync();
            if (!p)
                pause.Invoke(target, new object[] { false });
        }

        // For Adjust
        public static object SongManager { get { return target == null ? null : songs.GetValue(target); } }

        public static List<Maid> Dancers()
        {
            object m = maids.GetValue(target);
            var here = active.Invoke(m, null) as List<Maid>;
            return here == null || here.Count == 0 ? new List<Maid>() : (List<Maid>)dancing.Invoke(m, new object[] { here });
        }

        // Every frame, also without the window
        public static void Tick()
        {
            if (target as UnityEngine.Object == null && UnityEngine.Time.frameCount % 30 != 0)
                return;   // looking for DCM is slow
            if (!Ready)
                return;
            WatchView();
            WatchEnd();
            if (!Playing || Busy)
                return;
            if (behind || !Paused && Adjust.Late(Time))
            { behind = false; Seek(Math.Max(0, Time)); }
        }

        public static void Retime()
        {
            if (!Playing)
                return;
            float by = Adjust.Shift();
            if (by == 0)
            { Adjust.Resync(); return; }
            float max = (float)last.GetValue(target), stop = End;
            last.SetValue(target, max + by);
            if ((float)added.GetValue(target) == max)
                added.SetValue(target, max + by);
            end.SetValue(target, stop == max ? max + by : Math.Min(stop, max + by));
            if (Busy)
                behind = true;
            else
                Seek(Math.Max(0, Time));
        }

        public static List<Track> Tracks(bool again)
        {
            Songs(again);
            var entries = new List<KeyValuePair<string, XElement>>();
            var known = labels.GetValue(target) as Dictionary<string, List<string>>;
            if (known != null)
                foreach (string list in known.Keys)
                {
                    string name = list == file ? Track.FoundList : Path.GetFileNameWithoutExtension(list);
                    foreach (XElement s in XDocument.Load(list).Root.Elements("song"))
                        entries.Add(new KeyValuePair<string, XElement>(name, s));
                }
            return Track.Group(entries);
        }

        public static string Folder(Track track) { return SongFolder.Of((string)root.GetValue(null, null), track); }

        public static void Prepare(Track track)
        {
            SongFolder.Prepare(Folder(track), track, active.Invoke(maids.GetValue(target), null) as List<Maid>);
        }

        public static void ToggleWindow() { window.Invoke(target, new object[] { null }); }
    }
}
