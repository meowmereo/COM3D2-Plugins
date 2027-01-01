using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DcmPlay
{
    // Plays songs without DanceCameraMotion: music, dance, face and camera. It reads the same lists and folders.
    // Rooms, effects and costumes that a DCM list can also ask for are left out.
    sealed class OwnDeck : IDeck
    {
        const float Floor = 0.1f;   // metres, the camera stays this far above the maids' feet
        const string DcmSamples = "PluginSongList";
        static OwnDeck running;     // for the patches

        readonly string root;
        readonly Tweaks tweaks;
        readonly Func<Maid, float> headHeight;
        readonly Func<bool> fit;
        readonly Action<string> info, warn;
        readonly Dictionary<string, XElement> songs = new Dictionary<string, XElement>();
        readonly List<Part> parts = new List<Part>();
        readonly Dictionary<Maid, float> heads = new Dictionary<Maid, float>();
        readonly Clock clock = new Clock();
        List<Track> tracks;

        // The song that is on
        XElement song;
        string dir, musicKey;
        Tweak tweak = new Tweak();
        float shift, start, wantedEnd, waited;
        WWW loading;
        bool dancing, paused, free;
        int scene;
        Film film;
        double filmShift;
        Vector3 filmOffset;
        Lens before, shot;
        AudioSource music, silenced;

        public string Label { get; private set; }

        public OwnDeck(string root, Tweaks tweaks, Func<Maid, float> headHeight, Func<bool> fit, Action<string> info, Action<string> warn)
        {
            this.root = root;
            this.tweaks = tweaks;
            this.headHeight = headHeight;
            this.fit = fit;
            this.info = info;
            this.warn = warn;
            running = this;
        }

        public static void Install(Harmony harmony)
        {
            var orbit = new HarmonyMethod(typeof(OwnDeck), "AfterOrbit");
            harmony.Patch(AccessTools.Method(typeof(UltimateOrbitCamera), "Update"), postfix: orbit);
            harmony.Patch(AccessTools.Method(typeof(Maid), "Update"), postfix: new HarmonyMethod(typeof(OwnDeck), "AfterMaid"));
        }

        // The camera goes last of what moves it and before LateUpdate, where the maids' eyes look for it
        static void AfterOrbit(UltimateOrbitCamera __instance) { running.Guard(() => running.Shoot(__instance)); }
        static void AfterMaid(Maid __instance) { running.Guard(() => running.Express(__instance)); }

        // Whatever goes wrong ends the song, not the game
        void Guard(Action work)
        {
            if (!dancing)
                return;
            try { work(); }
            catch (Exception ex) { warn("Stopped " + Label + ": " + ex); Stop(); }
        }

        // ---------------------------------------------------------------- songs

        public bool Ready { get { return GameMain.Instance != null && Lens.Main != null; } }

        public List<Track> Tracks(bool again)
        {
            if (tracks != null && !again)
                return tracks;
            var entries = new List<KeyValuePair<string, XElement>>();
            var folders = new List<string>();
            string lists = Path.Combine(root, "songList");
            string[] files = Directory.Exists(lists) ? Directory.GetFiles(lists, "*.xml") : new string[0];
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            songs.Clear();
            foreach (string file in files)
            {
                try
                {
                    foreach (XElement s in XDocument.Load(file).Descendants("song"))
                    {
                        folders.Add(Text(s, "folder"));
                        Add(entries, Path.GetFileNameWithoutExtension(file), s);
                    }
                }
                catch (Exception ex) { warn("Skipped the list " + Path.GetFileName(file) + ": " + ex.Message); }
            }
            List<Library.Song> found = Library.Find(root, folders, songs.Keys, s => warn("Skipped " + s));
            foreach (XElement s in Library.ToList(found).Root.Elements("song"))
                Add(entries, Track.FoundList, s);
            return tracks = Track.Group(entries);
        }

        void Add(List<KeyValuePair<string, XElement>> entries, string list, XElement s)
        {
            string label = (string)s.Attribute("label");
            bool dance = false;
            foreach (XElement m in s.Elements("maid"))
                dance |= Text(m, "customAnimation") != "";
            if (list == DcmSamples || string.IsNullOrEmpty(label) || songs.ContainsKey(label) || !dance || Text(s, "bgm") == "")
                return;
            songs[label] = s;
            entries.Add(new KeyValuePair<string, XElement>(list, s));
        }

        static string Text(XElement e, string name) { return ((string)e.Element(name) ?? "").Trim(); }

        static float Number(string s) { return string.IsNullOrEmpty(s) ? 0 : (float)Rig.Num(s.Trim()); }

        static float Number(XElement e, string attribute) { return e == null ? 0 : Number((string)e.Attribute(attribute)); }

        static Vector3 Three(XElement e) { return new Vector3(Number(e, "x"), Number(e, "y"), Number(e, "z")); }

        public string Folder(Track track) { return SongFolder.Of(root, track); }
        public string Cover(Track track) { return SongFolder.Cover(Folder(track)); }
        public void Prepare(Track track) { SongFolder.Prepare(Folder(track), track, Here()); }
        public bool Prepared { get { return Songs.Granted; } }

        static List<Maid> Here()
        {
            var here = new List<Maid>();
            CharacterMgr all = GameMain.Instance.CharacterMgr;
            for (int i = 0; i < all.GetStockMaidCount(); i++)
            {
                Maid m = all.GetStockMaid(i);
                if (m != null && m.Visible && m.body0 != null && m.body0.isLoadedBody)
                    here.Add(m);
            }
            return here;
        }

        public string Obstacle
        {
            get
            {
                string now = SceneManager.GetActiveScene().name;
                if (now == "SceneTitle" || now == "SceneWarning" || now == "SceneLogo")
                    return "Load a game first";
                if (now.StartsWith("SceneDance"))
                    return "Not during one of the game's own dances";
                return Here().Count == 0 ? "No maid here to dance" : null;
            }
        }

        // ---------------------------------------------------------------- playing

        public bool Playing { get { return song != null; } }
        public bool Paused { get { return paused; } }
        public bool Busy { get { return song != null && !dancing; } }
        public float Time { get { return clock.Time; } }
        public float Length { get; private set; }

        public bool Play(string label)
        {
            Stop();
            Tracks(false);
            XElement s;
            if (!songs.TryGetValue(label, out s))
            { warn("No such song: " + label); return false; }
            string folder = Path.Combine(Path.Combine(root, "song"), Text(s, "folder")), file = Path.Combine(folder, Text(s, "bgm"));
            if (!File.Exists(file))
            { warn(label + ": no music at " + file); return false; }
            try
            {
                start = Number(Text(s, "startTime"));
                wantedEnd = Number(Text(s, "endTime"));
                if (music == null)
                    NewSource();
                var f = new FileInfo(file);
                string key = f.FullName + "|" + f.Length + "|" + f.LastWriteTimeUtc.Ticks;
                if (key != musicKey)
                {
                    if (music.clip != null)
                        UnityEngine.Object.Destroy(music.clip);
                    music.clip = null;
                    musicKey = key;
                    loading = new WWW(new Uri(file).AbsoluteUri.Replace("#", "%23"));
                }
                dir = folder;
                Songs.Wish(Wants(s));
            }
            catch (Exception ex) { warn(label + " cannot start: " + ex); musicKey = null; return false; }
            song = s;
            Label = label;
            waited = 0;
            scene = SceneManager.GetActiveScene().buildIndex;
            return true;
        }

        void NewSource()
        {
            var holder = new GameObject("DcmPlay music");
            UnityEngine.Object.DontDestroyOnLoad(holder);
            music = holder.AddComponent<AudioSource>();
            music.playOnAwake = false;
            music.spatialBlend = 0;
            music.outputAudioMixerGroup = GameMain.Instance.SoundMgr.mix_mgr[AudioMixerMgr.Group.Dance];
        }

        // Which maid here takes which <maid> of the song
        static IEnumerable<KeyValuePair<Maid, XElement>> Cast(XElement s)
        {
            List<Maid> here = Here();
            foreach (XElement m in s.Elements("maid"))
            {
                var slot = (int)Number(m, "slotNo");
                if (slot >= 0 && slot < here.Count && Text(m, "customAnimation") != "")
                    yield return new KeyValuePair<Maid, XElement>(here[slot], m);
            }
        }

        List<Songs.Want> Wants(XElement s)
        {
            var wants = new List<Songs.Want>();
            foreach (KeyValuePair<Maid, XElement> c in Cast(s))
            {
                string file = Path.Combine(dir, Text(c.Value, "customAnimation"));
                if (Songs.IsVmd(file) && File.Exists(file))
                    wants.Add(new Songs.Want { File = file, Maid = c.Key });
            }
            return wants;
        }

        // Every frame, before the game moves anything
        public void Tick()
        {
            if (song == null)
                return;
            try
            {
                if (SceneManager.GetActiveScene().buildIndex != scene)
                    Stop();
                else if (dancing)
                    Dance();
                else
                    Load();
            }
            catch (Exception ex) { warn("Stopped " + Label + ": " + ex); Stop(); }
        }

        void Load()
        {
            waited += UnityEngine.Time.unscaledDeltaTime;
            if (loading != null)
            {
                if (!loading.isDone)
                    return;
                WWW done = loading;
                loading = null;
                string error = done.error;
                AudioClip clip = string.IsNullOrEmpty(error) ? done.GetAudioClip(false, false) : null;
                done.Dispose();
                if (clip == null || clip.length < 1)
                    throw new InvalidDataException("the music cannot be read. " + error);
                music.clip = clip;
            }
            if (waited < 60 && (!Songs.Granted || Here().Exists(m => m.IsBusy)))
                return;
            Begin();
        }

        void Begin()
        {
            tweak = tweaks[Label];
            Retime();
            heads.Clear();
            Songs.NewSong();
            foreach (KeyValuePair<Maid, XElement> c in Cast(song))
            {
                XElement motion = c.Value.Element("customAnimation");
                string file = Path.Combine(dir, motion.Value.Trim());
                if (!File.Exists(file))
                { warn("No dance at " + file); continue; }
                byte[] dance = Songs.IsVmd(file) ? Songs.For(file, c.Key) : File.ReadAllBytes(file);
                Vector3 at = Three(c.Value.Element("position"));
                float turn = Number(c.Value.Element("rotation"), "y");
                parts.Add(new Part(c.Key, dance, Number(motion, "adjustment"), Expression(c.Value), at, turn));
            }
            if (parts.Count == 0)
                throw new InvalidDataException("nobody here has a dance in it");
            before = new Lens();
            film = Camera();
            filmOffset = Three(song.Element("cameraPositionOffset"));
            info("Song: " + Label + ", " + parts.Count + " dancing" + (film == null ? ", no camera" : ""));
            dancing = true;
            music.time = Mathf.Clamp(start + shift, 0, music.clip.length - 0.1f);
            clock.Set(music.time - shift);
            music.Play();
        }

        Face Expression(XElement maid)
        {
            XElement face = maid.Element("wneMorph"), lip = maid.Element("wneLip");
            byte[] a = Data(face), b = Data(lip);
            if (a == null && b == null)
                return null;
            float shift = Number(face, "adjustment"), lipShift = Number(lip, "adjustment");
            var f = a == null ? new Face(b, lipShift, null, 0) : new Face(a, shift, b, lipShift);
            return f.Count == 0 ? null : f;
        }

        Film Camera()
        {
            XElement e = song.Element("wneMotion");
            filmShift = Number(e, "adjustment");
            try
            {
                byte[] data = Data(e);
                return data == null ? null : new Film(data);
            }
            catch (InvalidDataException ex) { warn(Label + " plays without its camera, " + e.Value + ": " + ex.Message); return null; }
        }

        byte[] Data(XElement e)
        {
            string file = e == null || e.Value.Trim() == "" ? null : Path.Combine(dir, e.Value.Trim());
            if (file != null && !File.Exists(file))
                warn("Not found: " + file);
            return file == null || !File.Exists(file) ? null : File.ReadAllBytes(file);
        }

        void Dance()
        {
            Part lost = parts.Find(p => p.Lost);
            if (lost != null)
            { info("A dancer is gone, stopped."); Stop(); return; }
            Hush();
            if (!paused)
            {
                if (!music.isPlaying)
                {
                    if (clock.Time > Length - 1)
                    { Stop(); return; }
                    music.time = Mathf.Clamp(clock.Time + shift, 0, music.clip.length - 0.1f);
                    music.Play();   // something else has stopped it
                }
                clock.Step(Heard, UnityEngine.Time.deltaTime);
                if (clock.Time >= Length)
                { Stop(); return; }
            }
            foreach (Part p in parts)
                p.Pose(clock.Time);
        }

        float Heard { get { return music.timeSamples / (float)music.clip.frequency - shift; } }

        // The room's own music is not heard meanwhile
        void Hush()
        {
            AudioSource room = GameMain.Instance.SoundMgr.GetAudioSourceBgm();
            if (room == null || room == silenced || room.mute)
                return;
            if (silenced != null)
                silenced.mute = false;
            silenced = room;
            room.mute = true;
        }

        void Express(Maid maid)
        {
            Part p = parts.Find(x => x.Maid == maid);
            if (p != null)
                p.Express(clock.Time * Converter.Rate);
        }

        public void Pause()
        {
            if (!dancing)
                return;
            CameraFree = false;
            paused = !paused;
            if (paused)
                music.Pause();
            else
                music.UnPause();
        }

        public void Seek(float to)
        {
            if (!dancing)
                return;
            music.time = Mathf.Clamp(to + shift, 0, music.clip.length - 0.1f);
            clock.Set(music.time - shift);
        }

        // The song's time was changed by hand: dance, face and camera go to where the music is
        public void Retime()
        {
            shift = tweak.Time;
            if (music == null || music.clip == null)
                return;
            float all = music.clip.length - shift;
            Length = wantedEnd > 0 ? Math.Min(wantedEnd, all) : all;
            if (dancing)
                clock.Set(Heard);
        }

        public void Stop()
        {
            if (song == null)
                return;
            bool danced = dancing;
            dancing = paused = free = false;   // first: nothing below may come back here
            song = null;
            shot = null;
            film = null;
            if (loading != null)
            { loading.Dispose(); loading = null; musicKey = null; }
            if (music != null)
                music.Stop();
            if (silenced != null)
                silenced.mute = false;
            silenced = null;
            foreach (Part p in parts)
            {
                try { p.End(); }
                catch (Exception ex) { warn("A maid could not be put back: " + ex); }
            }
            parts.Clear();
            bool here = Lens.Main != null && SceneManager.GetActiveScene().buildIndex == scene;
            if (danced && here && before != null && !GameMain.Instance.VRMode)
                before.Restore();
            before = null;
        }

        // ---------------------------------------------------------------- camera

        void Shoot(UltimateOrbitCamera orbit)
        {
            if (film == null || free || GameMain.Instance.VRMode || Lens.Main == null || orbit.gameObject != Lens.Main.gameObject)
                return;
            V3 at, turn;
            double angle;
            film.At((clock.Time - tweak.Camera) * Converter.Rate - filmShift, out at, out turn, out angle);
            var rotation = new Vector3((float)turn.x, (float)turn.y, (float)turn.z);
            var tops = new List<Vector3>();
            float tallest = 0, floor = float.MaxValue;
            foreach (Part p in parts)
            {
                Transform t = p.Maid.transform;
                float head;
                if (!heads.TryGetValue(p.Maid, out head))
                    heads[p.Maid] = head = headHeight(p.Maid);
                tallest = Mathf.Max(tallest, head * t.localScale.y);
                floor = Mathf.Min(floor, t.position.y);
                tops.Add(t.position + new Vector3(0, head * t.localScale.y, 0));
            }
            float size = fit() && tallest > 0 ? tallest / (float)Body.CameraHead : 1;
            var plain = new Vector3((float)at.x, (float)at.y, (float)at.z);
            Vector3 position = Adjust.View(plain, rotation, size, tweak.Distance, tweak.Height, tops);
            Quaternion q = Quaternion.Euler(rotation);
            position += q * new Vector3(-filmOffset.x, filmOffset.y, -filmOffset.z);
            position.y = Mathf.Max(position.y, floor + Floor);
            orbit.transform.position = position;
            orbit.transform.rotation = q;
            Lens.Main.camera.fieldOfView = Mathf.Clamp((float)angle, 1, 170);
        }

        public bool CameraChoice { get { return dancing && paused && film != null && !GameMain.Instance.VRMode; } }

        public bool CameraFree
        {
            get { return free; }
            set
            {
                if (value == free || value && !CameraChoice)
                    return;
                if (value)
                { shot = new Lens(); Lens.Release(parts.ConvertAll(p => p.Maid)); }
                else
                    shot.RestoreOffset();
                free = value;
            }
        }

        public void ToggleWindow() { }   // there is none
    }
}
