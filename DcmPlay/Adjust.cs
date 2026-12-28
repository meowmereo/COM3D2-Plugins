using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DcmPlay
{
    // What was changed by hand for one song
    public sealed class Tweak
    {
        public float Time, Camera;         // seconds, + = later: everything against the music, and the camera against the dance
        public float Distance = 1, Height; // camera: times as far away, metres up
        public bool Default { get { return Time == 0 && Camera == 0 && Distance == 1 && Height == 0; } }
    }

    // One line per song: name, time, camera time, distance, height. Songs without changes are not in the file.
    public sealed class Tweaks
    {
        readonly string file;
        readonly Dictionary<string, Tweak> all = new Dictionary<string, Tweak>();

        public Tweaks(string file)
        {
            this.file = file;
            if (!File.Exists(file))
                return;
            foreach (string l in File.ReadAllLines(file))
            {
                string[] c = l.Split('\t');
                float a, b, d, h;
                if (c.Length == 5 && Read(c[1], -30, 30, out a) && Read(c[2], -30, 30, out b) && Read(c[3], 0.3f, 3, out d) && Read(c[4], -2, 2, out h))
                    all[c[0]] = new Tweak { Time = a, Camera = b, Distance = d, Height = h };
            }
        }

        static bool Read(string s, float low, float high, out float v)
        {
            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= low && v <= high;
        }

        // Always the same object for the same song, so changes work while it plays
        public Tweak this[string label]
        {
            get
            {
                Tweak t;
                if (!all.TryGetValue(label ?? "", out t))
                    all[label ?? ""] = t = new Tweak();
                return t;
            }
        }

        public void Save()
        {
            var lines = new List<string>();
            foreach (KeyValuePair<string, Tweak> t in all)
                if (!t.Value.Default)
                    lines.Add(string.Join("\t", new[] { t.Key, Text(t.Value.Time), Text(t.Value.Camera), Text(t.Value.Distance), Text(t.Value.Height) }));
            lines.Sort(StringComparer.Ordinal);
            File.WriteAllLines(file, lines.ToArray());
        }

        static string Text(float v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }
    }

    // Puts those changes, and the camera's fit to the maids, into DCM while it plays a song.
    // Time: DCM takes its clock from the music. Here that clock gets an offset, so dance, face, camera and effects stay together.
    public static class Adjust
    {
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const float Frame = 1 / 30f;

        static Func<object> manager;      // DCM's SongManager
        static Func<string> label;
        static Func<List<Maid>> dancers;
        static Func<Maid, float> measure; // height of the head bone, metres
        static Func<bool> fit;
        static Action<string> info, error;
        static Type reader;
        static MethodInfo find;
        static Tweaks tweaks;
        static PropertyInfo audio;
        static FieldInfo camera, play, times, index, lerp, motion, first, length;

        static Tweak now = new Tweak();
        static float shift;               // the part of now.Time that DCM's clock has
        static bool mmd, inside, sync, late, failed;
        static readonly Dictionary<Maid, float> heads = new Dictionary<Maid, float>();

        public static void Install(Harmony harmony, Assembly dcm, Tweaks saved, Func<object> songManager, Func<string> currentLabel, Func<List<Maid>> maids, Func<Maid, float> headHeight, Func<bool> fitCamera, Action<string> onInfo, Action<string> onError)
        {
            tweaks = saved;
            manager = songManager;
            label = currentLabel;
            dancers = maids;
            measure = headHeight;
            fit = fitCamera;
            info = onInfo;
            error = onError;
            const string space = "COM3D2.DanceCameraMotion.Plugin.";
            Type songs = dcm.GetType(space + "SongManager", true), sound = dcm.GetType(space + "AudioManager", true), line = dcm.GetType(space + "TimelineCameraManager", true);
            Type set = dcm.GetType(space + "TimeLinePlaySet", true), key = dcm.GetType(space + "TimeLinePlayLoopSet", true);
            reader = dcm.GetType(space + "FileReader", true);
            find = reader.GetMethod("GetFilePath", All, null, new[] { typeof(string), typeof(string) }, null);
            if (find == null)
                throw new MissingMethodException(reader.FullName, "GetFilePath");
            audio = songs.GetProperty("AudioMgr", All);
            if (audio == null)
                throw new MissingMemberException(songs.FullName, "AudioMgr");
            camera = Field(songs, "cameraMgr");
            play = Field(line, "playData");
            times = Field(line, "playTimeData");
            index = Field(set, "listIndex");
            lerp = Field(set, "lerpFrame");
            motion = Field(set, "motion");
            first = Field(key, "stFrame");
            length = Field(key, "deltaFrame");
            Patch(harmony, sound, "LoadAndPlayAudioClip", "Load", null);
            Patch(harmony, sound, "SetAudioClipTime", "SetClock", null);
            Patch(harmony, sound, "GetAudioClipTime", null, "Clock");
            Patch(harmony, sound, "GetAudioClipLength", null, "Clock");
            Patch(harmony, songs, "GetSongCameraData", "CameraKind", null);
            Patch(harmony, songs, "ChangeSongCameraData", "CameraTime", "CameraSync");
            Patch(harmony, songs, "SetTimelineCameraTransform", "Enter", "Leave");
            Patch(harmony, line, "GetSelectedFrameTransform", null, "Place");
        }

        static FieldInfo Field(Type t, string name)
        {
            for (Type b = t; b != null; b = b.BaseType)
            {
                FieldInfo f = b.GetField(name, All | BindingFlags.DeclaredOnly);
                if (f != null)
                    return f;
            }
            throw new MissingFieldException(t.FullName, name);
        }

        static void Patch(Harmony harmony, Type t, string name, string before, string after)
        {
            MethodInfo m = t.GetMethod(name, All);
            if (m == null)
                throw new MissingMethodException(t.FullName, name);
            harmony.Patch(m, before == null ? null : new HarmonyMethod(typeof(Adjust), before), after == null ? null : new HarmonyMethod(typeof(Adjust), after));
        }

        // ---------------------------------------------------------------- time

        static bool Mine(object sound) { object m = manager(); return m != null && ReferenceEquals(audio.GetValue(m, null), sound); }

        // LoadAndPlayAudioClip: a song begins
        static void Load(object __instance)
        {
            if (!Mine(__instance))
                return;
            info("Song: " + label());
            now = tweaks[label()];
            shift = now.Time;
            mmd = sync = late = failed = false;
            heads.Clear();
        }

        static void SetClock(object __instance, ref float __0)
        {
            if (shift == 0 || !Mine(__instance))
                return;
            __0 += shift;
            if (__0 < 0)
            { __0 = 0; late = true; }   // the dance has to begin in the middle, see Tick
        }

        static void Clock(object __instance, ref float __result) { if (shift != 0 && Mine(__instance)) __result -= shift; }

        // The music has no time before its start. Once it runs, the dance jumps to where it should be by now.
        public static bool Late(float time) { if (!late || time < 0.5f - shift) return false; late = false; return true; }

        // Takes over a changed time. Returns by how much DCM's clock moves.
        public static float Shift() { float by = shift - now.Time; shift = now.Time; return by; }

        public static void Resync() { sync = true; }

        // ---------------------------------------------------------------- camera

        // GetSongCameraData(folder, name, slerp, frames, isWne): only cameras made in MMD have MMD's measures
        // DCM stops the whole song when such a file is not a plain camera file, so that one is left out.
        static bool CameraKind(string __0, string __1, bool __4, ref bool __result)
        {
            mmd = __4;
            if (!__4)
                return true;
            string wrong = null;
            try
            {
                var file = (string)find.Invoke(Activator.CreateInstance(reader), new object[] { __1, __0 });
                if (!string.IsNullOrEmpty(file))
                    wrong = NoCamera(file);
            }
            catch (Exception ex) { wrong = ex.Message; }
            if (wrong == null)
                return true;
            error(label() + " plays without its camera, " + __1 + ": " + wrong);
            return __result = false;
        }

        // Why DCM cannot read a camera from this .vmd, or null. It expects no bone and no face keys before the camera.
        public static string NoCamera(string file)
        {
            using (var r = new BinaryReader(File.OpenRead(file)))
            {
                if (r.BaseStream.Length < 62)
                    return "not a camera file";
                r.BaseStream.Position = 50;
                int bones = r.ReadInt32(), faces = r.ReadInt32();
                if (bones != 0 || faces != 0)
                    return "this is a dance or face file";
                int keys = r.ReadInt32();
                return keys <= 0 ? "no camera keys" : r.BaseStream.Length < 62 + keys * 61L ? "the file is cut off" : null;
            }
        }

        // ChangeSongCameraData(bgmTime, startTime)
        static void CameraTime(object __instance, ref float __0, ref float __1)
        {
            __0 -= now.Camera;
            __1 = Mathf.Max(0, __1 - now.Camera);
            if (sync)
                ((IDictionary)times.GetValue(camera.GetValue(__instance)))[0] = -1000f;   // DCM then looks for the key again
        }

        // DCM starts such a key from its beginning. Here it goes on from the middle.
        static void CameraSync(object __instance, float __0)
        {
            if (!sync)
                return;
            sync = false;
            object line = camera.GetValue(__instance), set = play.GetValue(line);
            var keys = motion.GetValue(set) as IList;
            int at = (int)index.GetValue(set);
            if (keys == null || at < 0 || at >= keys.Count)
                return;
            int frames = (int)length.GetValue(keys[at]);
            lerp.SetValue(set, frames <= 0 ? 0 : Mathf.Clamp01((__0 / Frame - (int)first.GetValue(keys[at])) / frames));
            play.SetValue(line, set);
        }

        static void Enter() { inside = true; }
        static void Leave() { inside = false; }

        // GetSelectedFrameTransform(position, rotation, viewAngle)
        static void Place(ref Vector3 __0, ref Vector3 __1)
        {
            if (!inside || failed)
                return;
            try
            {
                float size = 1;
                var at = new List<Vector3>();
                if (mmd && fit() || now.Distance != 1)
                {
                    float tallest = 0;
                    foreach (Maid m in dancers())
                    {
                        Transform t = m.transform;
                        if (t.localScale.y < 0.1f)
                            continue;   // DCM hides maids by making them tiny
                        float head;
                        if (!heads.TryGetValue(m, out head))
                            heads[m] = head = measure(m);
                        tallest = Mathf.Max(tallest, head * t.localScale.y);
                        at.Add(t.position + new Vector3(0, head * t.localScale.y, 0));
                    }
                    if (mmd && fit() && tallest > 0)
                        size = tallest / (float)Body.CameraHead;
                }
                __0 = View(__0, __1, size, now.Distance, now.Height, at);
            }
            catch (Exception ex) { failed = true; error("Camera left as it is for this song: " + ex); }
        }

        // size: the whole scene around the stage's centre, so a taller maid fills the picture as the model did.
        // distance: straight back from the maids, as far as they are away. A camera that looks elsewhere stays.
        public static Vector3 View(Vector3 position, Vector3 rotation, float size, float distance, float height, List<Vector3> maids)
        {
            position *= size;
            if (distance != 1 && maids.Count > 0)
            {
                float x = rotation.x * Mathf.Deg2Rad, y = rotation.y * Mathf.Deg2Rad, away = 0;
                var ahead = new Vector3(Mathf.Cos(x) * Mathf.Sin(y), -Mathf.Sin(x), Mathf.Cos(x) * Mathf.Cos(y));
                foreach (Vector3 m in maids)
                    away += Mathf.Clamp(Vector3.Dot(m - position, ahead), 0, 10);
                position -= ahead * (away / maids.Count * (distance - 1));
            }
            position.y += height;
            return position;
        }
    }
}
