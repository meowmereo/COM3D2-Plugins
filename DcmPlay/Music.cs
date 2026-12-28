using System;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DcmPlay
{
    // DCM unpacks the whole music file whenever a song starts, half a second in which the game stands still, and
    // leaves the unpacked music of every song before in memory. The same song again, with another camera for
    // example, takes the music that is there already; another song's music replaces it.
    static class Music
    {
        static FieldInfo source;
        static MethodInfo find;
        static Type reader;
        static AudioClip clip;
        static string key;

        public static void Install(Harmony harmony, Assembly dcm)
        {
            const string space = "COM3D2.DanceCameraMotion.Plugin.";
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type t = dcm.GetType(space + "AudioManager", true);
            reader = dcm.GetType(space + "FileReader", true);
            source = t.GetField("audioMgr", all);
            find = reader.GetMethod("GetFilePath", all, null, new[] { typeof(string), typeof(string) }, null);
            MethodInfo load = t.GetMethod("LoadAndPlayAudioClip", all, null, new[] { typeof(string), typeof(string) }, null);
            if (source == null || find == null || load == null)
                throw new MissingMemberException(t.FullName, "LoadAndPlayAudioClip");
            harmony.Patch(load, prefix: new HarmonyMethod(typeof(Music), "Before"), postfix: new HarmonyMethod(typeof(Music), "After"));
        }

        static AudioSource Source(object manager)
        {
            var m = source.GetValue(manager) as AudioSourceMgr;
            return m == null ? null : m.audiosource;
        }

        // LoadAndPlayAudioClip(folder, file) sets the music and answers whether it could; it does not start it
        static bool Before(object __instance, string __0, string __1, ref bool __result, out string __state)
        {
            __state = null;
            string path = find.Invoke(Activator.CreateInstance(reader), new object[] { __1, __0 }) as string;
            if (string.IsNullOrEmpty(path))
                return true;
            var f = new FileInfo(path);
            __state = f.FullName + "|" + f.Length + "|" + f.LastWriteTimeUtc.Ticks;
            AudioSource s = Source(__instance);
            if (__state != key || clip == null || s == null || s.clip != clip)   // the game may have put its own music there
            {
                if (s != null && s.clip != null)
                { s.Stop(); s.time = 0; }   // else the place in a long song is looked for in a short one
                return true;
            }
            s.Stop();
            s.loop = false;
            __result = true;
            return false;
        }

        static void After(object __instance, bool __result, string __state)
        {
            AudioSource s = Source(__instance);
            if (!__result || __state == null || s == null || s.clip == clip)
                return;
            if (clip != null)
                UnityEngine.Object.Destroy(clip);
            clip = s.clip;
            key = __state;
        }
    }
}
