using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using HarmonyLib;

namespace DcmPlay
{
    // Lets DanceCameraMotion's song lists name a .vmd where they name an .anm.
    // DCM reads the file once per song and then starts it on each maid. Reading only notes the
    // file here; the dance is made when a maid starts it, for her own body. Other files are left to DCM.
    public static class Songs
    {
        sealed class Entry { public string File; public float Delay; }

        const string Version = "1";   // change it when the converter's result changes: old cache files are then ignored
        static readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();
        static readonly Dictionary<string, byte[]> ready = new Dictionary<string, byte[]>();
        static Action<string> info, error;
        static Func<Maid, Body> measure;
        static string cache;
        static long limit;
        static FieldInfo data;
        static MethodInfo play, delay, toMan, find;
        static Type reader;

        public static void Setup(string cacheFolder, long cacheBytes, Func<Maid, Body> body, Action<string> onInfo, Action<string> onError)
        {
            cache = cacheFolder;
            limit = cacheBytes;
            measure = body;
            info = onInfo;
            error = onError;
        }

        public static void Install(Harmony harmony, Assembly dcm)
        {
            const string space = "COM3D2.DanceCameraMotion.Plugin.";
            Type t = dcm.GetType(space + "CustomAnimationManager", true);
            reader = dcm.GetType(space + "FileReader", true);
            find = Need(reader, "GetFilePath", typeof(string), typeof(string));
            data = t.GetField("customAnimationData", BindingFlags.Instance | BindingFlags.NonPublic);
            if (data == null)
                throw new MissingFieldException(t.FullName, "customAnimationData");
            play = Need(t, "CrossFadeCustomAnim", typeof(Maid), typeof(string), typeof(byte[]), typeof(bool), typeof(float));
            delay = Need(t, "GetAnimationByteData", typeof(byte[]), typeof(float));
            toMan = Need(t, "CoonvertBone", typeof(byte[]), typeof(bool), typeof(bool));
            MethodInfo read = Need(t, "ReadCustomAnimationData", typeof(string), typeof(string), typeof(bool), typeof(bool), typeof(float));
            MethodInfo start = Need(t, "CrossFadeCustomAnimation", typeof(Maid), typeof(string), typeof(bool), typeof(float));
            MethodInfo clear = Need(t, "ClearCustomAnimationData");
            harmony.Patch(read, prefix: new HarmonyMethod(typeof(Songs), "Read"));
            harmony.Patch(start, prefix: new HarmonyMethod(typeof(Songs), "Start"));
            harmony.Patch(clear, postfix: new HarmonyMethod(typeof(Songs), "Clear"));
        }

        static MethodInfo Need(Type t, string name, params Type[] args)
        {
            MethodInfo m = t.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, args, null);
            if (m == null)
                throw new MissingMethodException(t.FullName, name);
            return m;
        }

        // ReadCustomAnimationData(folder, name, isCustomAnm, isMan, animationTimeAdjustment)
        static bool Read(object __instance, string __0, string __1, bool __2, bool __3, float __4)
        {
            if (!IsVmd(__1))
                return true;
            try
            {
                Forget();
                // DCM's own lookup: also reports a missing file the way it does for .anm
                string folder = Path.Combine(__2 ? "song" : "timeline", __0 ?? "");
                string file = (string)find.Invoke(Activator.CreateInstance(reader), new object[] { __1, folder });
                if (string.IsNullOrEmpty(file))
                    return false;
                if (__3)
                    ((IDictionary)data.GetValue(__instance))[__1] = toMan.Invoke(__instance, new object[] { Make(file, null), true, true });
                else
                    entries[__4 == 0 ? __1 : __1 + __4] = new Entry { File = file, Delay = __4 };   // the names DCM uses
            }
            catch (Exception ex) { error("Cannot read " + __1 + ": " + ex); }
            return false;
        }

        // CrossFadeCustomAnimation(maid, name, isLoop, fadeTime)
        static bool Start(object __instance, Maid __0, string __1, bool __2, float __3)
        {
            Entry e;
            if (__1 == null || __0 == null || __0.boMAN || !entries.TryGetValue(__1, out e))
                return true;
            try
            {
                started = true;
                byte[] anm = Make(e.File, measure(__0));
                if (e.Delay != 0)
                    anm = (byte[])delay.Invoke(__instance, new object[] { anm, e.Delay });
                play.Invoke(__instance, new object[] { __0, __1, anm, __2, __3 });
            }
            catch (Exception ex) { error("Cannot play " + __1 + ": " + ex); }
            return false;
        }

        public static bool IsVmd(string file) { return file != null && file.EndsWith(".vmd", StringComparison.OrdinalIgnoreCase); }

        // Without DCM: the dances of the song before may go, then one for each maid
        public static void NewSong() { started = true; Forget(); }

        public static byte[] For(string file, Maid maid) { return Make(file, measure(maid)); }

        static void Clear() { entries.Clear(); ready.Clear(); used.Clear(); }

        // DCM never clears by itself, and a dance is 15 to 20 MB. The song that just played stays, for another
        // camera or the same song again; those before it are read from the cache when they are wanted.
        static readonly HashSet<string> used = new HashSet<string>();
        static bool started;

        static void Forget()
        {
            if (!started)
                return;   // still the same song, its next maid
            started = false;
            foreach (string name in new List<string>(ready.Keys))
            if (!used.Contains(name))
                ready.Remove(name);
            used.Clear();
        }

        // ---- made ahead, on another thread

        // One dance for one body. Only the thread that took it (Taken) writes to it, until Done.
        sealed class Job { public string Name, File, Note, Error; public Body Body; public byte[] Anm; public bool Taken, Done; }
        public struct Want { public string File; public Maid Maid; }

        static readonly List<Job> jobs = new List<Job>();   // also the lock
        static Thread worker;

        // These dances and no others. Called with the same ones again it only looks for changed files and bodies.
        public static void Wish(IEnumerable<Want> wants)
        {
            var wished = new List<Job>();
            foreach (Want w in wants)
            {
                Body body = measure(w.Maid);
                string name = Name(new FileInfo(w.File), body);
                if (!wished.Exists(j => j.Name == name))
                    wished.Add(new Job { Name = name, File = w.File, Body = body });
            }
            lock (jobs)
            {
                for (int i = 0; i < wished.Count; i++)
                { Job old = jobs.Find(j => j.Name == wished[i].Name); if (old != null) wished[i] = old; }
                jobs.Clear();
                jobs.AddRange(wished);
                foreach (Job j in jobs)
                { byte[] anm; if (!j.Taken && ready.TryGetValue(j.Name, out anm)) { j.Anm = anm; j.Taken = j.Done = true; } }
                if (worker != null || !jobs.Exists(j => !j.Taken))
                    return;
                worker = new Thread(Work) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
                worker.Start();
            }
        }

        // Everything wished for is there, or cannot be made
        public static bool Granted { get { lock (jobs) return !jobs.Exists(j => !j.Done); } }

        static void Work()
        {
            while (true)
            {
                Job job;
                lock (jobs)
                {
                    job = jobs.Find(j => !j.Taken);
                    if (job == null)
                    { worker = null; return; }
                    job.Taken = true;
                }
                try
                { job.Anm = Get(job.Name, job.File, job.Body, s => job.Note = s + ", made ahead"); }
                catch (Exception ex) { job.Error = ex.Message; }   // tried again, and reported, when the song starts
                lock (jobs)
                { job.Done = true; System.Threading.Monitor.PulseAll(jobs); }
            }
        }

        // The dance if it was made ahead. One that is just being made is waited for, that is faster than starting over.
        static byte[] Ahead(string name)
        {
            lock (jobs)
            {
                Job job = jobs.Find(j => j.Name == name);
                if (job == null || !job.Taken)
                { jobs.Remove(job); return null; }
                while (!job.Done)
                    System.Threading.Monitor.Wait(jobs);
                jobs.Remove(job);
                if (job.Note != null)
                    info(job.Note);
                return job.Anm;
            }
        }

        // From memory, from the cache folder, or newly made
        static byte[] Make(string file, Body body)
        {
            string name = Name(new FileInfo(file), body);
            used.Add(name);
            byte[] anm;
            if (ready.TryGetValue(name, out anm))
                return anm;
            return ready[name] = Ahead(name) ?? Get(name, file, body, info);
        }

        static byte[] Get(string name, string file, Body body, Action<string> info)
        {
            byte[] anm = null;
            string saved = Path.Combine(cache, name);
            var watch = Stopwatch.StartNew();
            try
            {
                if (File.Exists(saved))
                {
                    anm = File.ReadAllBytes(saved);
                    File.SetLastWriteTimeUtc(saved, DateTime.UtcNow);
                }
            }
            catch (IOException) { anm = null; }
            bool cached = anm != null && anm.Length > 0;
            if (!cached)
            {
                anm = Converter.ToAnm(File.ReadAllBytes(file), body);
                Save(saved, anm, info);
            }
            info(Path.GetFileName(file) + (cached ? " from cache, " : " converted, ") + watch.ElapsedMilliseconds + " ms");
            return anm;
        }

        static string Name(FileInfo f, Body body)
        {
            string key = Version + "|" + f.FullName.ToLowerInvariant() + "|" + f.Length + "|" + f.LastWriteTimeUtc.Ticks + "|" + (body == null ? "" : body.Key);
            var s = new StringBuilder();
            foreach (byte b in new MD5CryptoServiceProvider().ComputeHash(Encoding.UTF8.GetBytes(key)))
                s.Append(b.ToString("x2"));
            return s + ".vmdanm";
        }

        // The cache only saves time. Trouble with it must not stop the dance.
        static void Save(string path, byte[] anm, Action<string> info)
        {
            if (limit <= 0)
                return;
            try
            {
                Directory.CreateDirectory(cache);
                string part = path + "." + Thread.CurrentThread.ManagedThreadId + ".tmp";
                File.WriteAllBytes(part, anm);
                if (File.Exists(path))
                    File.Delete(path);
                File.Move(part, path);
                var files = new List<FileInfo>(new DirectoryInfo(cache).GetFiles("*.vmdanm"));
                files.Sort((a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
                long sum = 0;
                foreach (FileInfo f in files)
                if ((sum += f.Length) > limit && f.Name != Path.GetFileName(path))
                    f.Delete();
            }
            catch (Exception ex) { info("Not cached: " + ex.Message); }
        }
    }
}
