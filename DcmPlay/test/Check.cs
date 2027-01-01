using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using DcmPlay;

// Patches the installed DanceCameraMotion.dll in this process and plays a made-up dance through it.
class Check
{
    static readonly List<object[]> played = new List<object[]>();
    static readonly List<string> log = new List<string>(), errors = new List<string>();

    static void Assert(bool ok, string message) { if (!ok) throw new Exception(message + "\n" + string.Join("\n", errors.ToArray())); }
    static bool Capture(Maid __0, string __1, byte[] __2, bool __3, float __4) { played.Add(new object[] { __0, __1, __2, __3, __4 }); return false; }

    static int Count(object list) { return list == null ? -1 : ((ICollection)list).Count; }
    static bool NoCamera(ref UnityEngine.Camera __result) { __result = (UnityEngine.Camera)FormatterServices.GetUninitializedObject(typeof(UnityEngine.Camera)); return false; }
    static bool NoColor(ref UnityEngine.Color __result) { __result = UnityEngine.Color.black; return false; }
    static bool Report(object __0) { errors.Add(__0 + ""); return false; }

    static float music, step = 0;
    static UnityEngine.Vector3 seen;
    static bool GetMusic(ref float __result) { __result = music; return false; }
    static bool SetMusic(float __0) { music = __0; return false; }
    static bool Step(ref float __result) { __result = step; return false; }
    static bool See(UnityEngine.Vector3 __0) { seen = __0; return false; }
    static bool KeepRotation(UnityEngine.Vector3 __0, ref UnityEngine.Vector3 __result) { __result = __0; return false; }
    static bool Near(UnityEngine.Vector3 v, double x, double y, double z) { return Math.Abs(v.x - x) + Math.Abs(v.y - y) + Math.Abs(v.z - z) < 0.002; }

    // Three keys, straight lines: 0 s at the front, 2 s twice as far away, 4 s higher
    static byte[] CameraFile()
    {
        var m = new MemoryStream();
        var w = new BinaryWriter(m);
        var head = new byte[50];
        System.Text.Encoding.ASCII.GetBytes("Vocaloid Motion Data 0002").CopyTo(head, 0);
        w.Write(head);
        w.Write(0);
        w.Write(0);
        w.Write(3);
        foreach (float[] k in new[] { new float[] { 0, -25, 12.5f }, new float[] { 60, -50, 12.5f }, new float[] { 120, -50, 25 } })
        {
            w.Write((int)k[0]);
            w.Write(k[1]);
            w.Write(0f);
            w.Write(k[2]);
            w.Write(0f);
            w.Write(0f);
            w.Write(0f);
            w.Write(0f);
            for (int i = 0; i < 6; i++)
                w.Write(new byte[] { 20, 107, 20, 107 });
            w.Write(30);
            w.Write((byte)0);
        }
        w.Write(0);
        w.Write(0);
        return m.ToArray();
    }

    static UnityEngine.Quaternion Q(double x, double y, double z, double degrees)
    {
        double s = Math.Sin(degrees * Math.PI / 360);
        return new UnityEngine.Quaternion((float)(x * s), (float)(y * s), (float)(z * s), (float)Math.Cos(degrees * Math.PI / 360));
    }

    // The turn of the forearm: exact with a straight wrist, calm while the hand is bent at a right angle
    static void CheckEnding()
    {
        var clock = new Standstill();
        float t = 0;
        for (int i = 0; i < 100; i++)
            Assert(!clock.Step(0, 0.016f), "A song that has not begun is not over");
        for (int i = 0; i < 100; i++)
            Assert(!clock.Step(t += 0.016f, 0.016f), "A running song is not over");
        Assert(!clock.Step(t, 5), "One long frame is not the end");
        Assert(!clock.Step(0, 1.5f), "The clock jumped back");
        int frames = 0;
        while (!clock.Step(0, 0.016f))
            Assert(++frames < 100, "The end was not noticed");
        Assert(frames > 50, "Too early: " + frames);
        clock.Again();
        frames = 0;
        while (!clock.Step(0, 0.016f))
        {
            Assert(!clock.Moving, "It stands still, it does not move");
            Assert(++frames < 100, "The end was not noticed a second time");
        }
        clock.Again();
        Assert(!clock.Step(1, 0.016f) && clock.Moving, "A song that repeats moves again");
        Console.WriteLine("Ending checked, noticed after " + frames + " frames");
    }

    static void CheckTracks()
    {
        Func<string, string, string, string, string> song = (label, folder, camera, info) => "<song label=\"" + label + "\" type=\"song\">" + info + "<folder>" + folder + "</folder><bgm>a.ogg</bgm><wneMotion>" + camera + "</wneMotion><maid slotNo=\"0\"><customAnimation>d.vmd</customAnimation></maid></song>";
        var all = new List<KeyValuePair<string, System.Xml.Linq.XElement>>();
        foreach (string s in new[] {
            song("[VMD](G)I-DLE - Queencard", @"Me\VMD\NatsumiSan\Q", "Camera.vmd", ""), song("[VMD](G)I-DLE - Queencard [Camera 000MMD]", @"Me\VMD\NatsumiSan\Q", "Camera2.vmd", ""), song("[VMD](G)I-DLE - Queencard [Camera low-angle 000MMD]", @"Me\VMD\NatsumiSan\Q", "Camera1.vmd", ""),
            song("[VMD]Yousa", @"Me\VMD\Yousa", "x_camera_by_\u7F51\u6291.vmd", "<info artist=\"Marine\" music=\" \" link=\"https://a\" />"), song("[VMD]Plain", @"Me\VMD\Plain", "Camera by Imagine Breaker-Studios.vmd", ""), song("[Dance]Theirs", @"P\T", "c.vmd", "") })
            all.Add(new KeyValuePair<string, System.Xml.Linq.XElement>("L", System.Xml.Linq.XElement.Parse(s)));
        List<Track> t = Track.Group(all);
        Assert(t.Count == 4 && t[0].Title == "(G)I-DLE - Queencard" && t[0].Key.StartsWith("G)") && t[0].Artist == "NatsumiSan" && t[0].Line == "NatsumiSan" && t[0].ManyCameras, "Track: " + t[0].Title + "|" + t[0].Line);
        Assert(t[0].CameraName(0) == "" && t[0].CameraName(1) == "000MMD" && t[0].CameraName(2) == "low-angle 000MMD", "Cameras: " + t[0].CameraName(0) + "|" + t[0].CameraName(1) + "|" + t[0].CameraName(2));
        Assert(t[1].Artist == "Marine" && t[1].CameraName(0) == "\u7F51\u6291" && !t[1].About.ContainsKey("music") && t[1].About["link"] == "https://a", "Info: " + t[1].CameraName(0));
        Assert(t[2].Artist == "" && t[2].Line == "" && t[2].CameraName(0) == "Imagine Breaker-Studios" && t[3].Line == "Dance", "Plain: " + t[2].Line + "|" + t[2].CameraName(0) + "|" + t[3].Line);
        Assert(t[1].Matches("marine") && !t[2].Matches("marine") && t[0].Dances.Count == 1, "Search");
        Console.WriteLine("Songs of a list checked");
    }

    static void CheckWrist(Harmony harmony)
    {
        Wrist.Install(harmony);   // fails when a field of the game has another name
        UnityEngine.Quaternion rest = Q(1, 0, 0, -88.5);
        foreach (float a in new[] { 0f, 50, -120, 175 })
            Assert(Math.Abs(Wrist.Turn(rest, Q(1, 0, 0, a) * rest) - a) < 0.1, "Turn of " + a + ": " + Wrist.Turn(rest, Q(1, 0, 0, a) * rest));
        float worst = 0, before = 0;
        for (int i = 0; i <= 40; i++)   // from 80 to 100 degrees, passing beside the point where the hand's axis lies along the arm
        {
            float t = Wrist.Turn(rest, Q(1, 0, 0, 40) * Q(0, 0, 1, 80 + i * 0.5) * Q(0, 1, 0, 3) * rest);
            if (i > 0)
                worst = Math.Max(worst, Math.Abs(t - before));
            before = t;
        }
        Assert(worst < 2, "The forearm jumps by " + worst);
        Console.WriteLine("Wrist checked, largest step " + worst.ToString("0.00"));
    }

    // Camera and clock through DCM's own classes
    static void CheckAdjust(Harmony harmony, Assembly dcm, string song)
    {
        const string space = "COM3D2.DanceCameraMotion.Plugin.";
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        Func<Type, object> raw = FormatterServices.GetUninitializedObject;
        var file = Path.GetFullPath("tweaks.txt");
        File.Delete(file);
        var tweaks = new Tweaks(file);
        Tweak t = tweaks["Mine"];
        t.Time = 1.5f;
        t.Camera = -0.25f;
        t.Distance = 1.2f;
        t.Height = 0.1f;
        tweaks.Save();
        Tweak again = new Tweaks(file)["Mine"];
        Assert(again.Time == 1.5f && again.Camera == -0.25f && again.Distance == 1.2f && again.Height == 0.1f && File.ReadAllLines(file).Length == 1, "Tweaks file");
        t.Time = t.Camera = t.Height = 0;
        t.Distance = 1;

        // Size around the stage's centre; distance along the view, by the distance to the maid
        var none = new List<UnityEngine.Vector3>();
        var maid = new List<UnityEngine.Vector3> { new UnityEngine.Vector3(0, 1.5f, 0) };
        var front = new UnityEngine.Vector3(0, 1.5f, 3);
        var back = new UnityEngine.Vector3(0, 180, 0);
        Assert(Near(Adjust.View(front, back, 1.1f, 1, 0, none), 0, 1.65, 3.3), "Size");
        Assert(Near(Adjust.View(front, back, 1, 1.2f, 0.1f, maid), 0, 1.6, 3.6), "Distance");
        Assert(Near(Adjust.View(front, new UnityEngine.Vector3(0, 0, 0), 1, 1.2f, 0, maid), 0, 1.5, 3), "A camera that looks away moved");
        Assert(Near(Adjust.View(new UnityEngine.Vector3(0, 4.5f, 0), new UnityEngine.Vector3(90, 0, 0), 1, 1.5f, 0, maid), 0, 6, 0), "From above");
        var tall = new Body();
        foreach (string s in new[] { "Bip01 L Calf", "Bip01 L Foot", "Bip01 R Calf", "Bip01 R Foot" })
            tall.Offsets[s] = new V3(-0.45, 0, 0);
        Assert(Math.Abs(new Body().Head() - 1.482) < 0.001 && Math.Abs(tall.Head() - 1.582) < 0.004 && Math.Abs(Body.CameraHead - 1.376) < 0.001, "Head heights " + new Body().Head() + ", " + tall.Head() + ", " + Body.CameraHead);

        Type songs = dcm.GetType(space + "SongManager", true), sound = dcm.GetType(space + "AudioManager", true), line = dcm.GetType(space + "TimelineCameraManager", true), view = dcm.GetType(space + "CameraManager", true);
        object manager = raw(songs), player = raw(sound), other = raw(sound);
        songs.GetProperty("AudioMgr").SetValue(manager, player, null);
        songs.GetField("cameraMgr", all).SetValue(manager, Activator.CreateInstance(line, new object[] { true }));
        object source = raw(typeof(AudioSourceMgr));
        foreach (object s in new[] { player, other })
            sound.GetField("audioMgr", all).SetValue(s, source);
        MethodInfo stub = typeof(AudioSourceMgr).GetMethod("get_audiosource", all);
        if (stub == null)
            typeof(AudioSourceMgr).GetField("audiosource", all).SetValue(source, raw(typeof(UnityEngine.AudioSource)));
        PropertyInfo time = typeof(UnityEngine.AudioSource).GetProperty("time");
        harmony.Patch(time.GetGetMethod(), prefix: new HarmonyMethod(typeof(Check), "GetMusic"));
        harmony.Patch(time.GetSetMethod(), prefix: new HarmonyMethod(typeof(Check), "SetMusic"));
        harmony.Patch(typeof(UnityEngine.Time).GetProperty("deltaTime").GetGetMethod(), prefix: new HarmonyMethod(typeof(Check), "Step"));
        harmony.Patch(dcm.GetType(space + "MyHelper", true).GetMethod("CulcSlerpToVec3", all), prefix: new HarmonyMethod(typeof(Check), "KeepRotation"));   // needs Unity's own code
        harmony.Patch(view.GetMethod("SetTimelineCameraTransform", all), prefix: new HarmonyMethod(typeof(Check), "See"));
        Adjust.Install(harmony, dcm, tweaks, () => manager, () => "Mine", () => new List<Maid>(), m => 1.5f, () => true, log.Add, errors.Add);

        MethodInfo load = sound.GetMethod("LoadAndPlayAudioClip"), set = sound.GetMethod("SetAudioClipTime"), get = sound.GetMethod("GetAudioClipTime");
        MethodInfo move = songs.GetMethod("ChangeSongCameraData"), show = songs.GetMethod("SetTimelineCameraTransform"), read = songs.GetMethod("GetSongCameraData");
        Action begin = () => load.Invoke(player, new object[] { "none", "none.ogg" });
        Func<object, float> clock = s => (float)get.Invoke(s, null);
        Action<float> camera = at => { move.Invoke(manager, new object[] { at, 0f }); show.Invoke(manager, new object[] { raw(view), true, UnityEngine.Vector3.zero }); };
        File.WriteAllBytes(song + "\\c.vmd", CameraFile());
        errors.Clear();
        Assert((bool)read.Invoke(manager, new object[] { "song\\A\\\u8E0A", "c.vmd", Enum.ToObject(read.GetParameters()[2].ParameterType, 2), 0, true }), "DCM did not read the camera");

        // A dance file named as the camera stops the song in DCM; now it only has no camera
        Assert(!(bool)read.Invoke(manager, new object[] { "song\\A\\\u8E0A", "\u8E0A.vmd", Enum.ToObject(read.GetParameters()[2].ParameterType, 2), 0, true }) && errors.Count == 1 && errors[0].StartsWith("Mine plays without"), "Dance file as camera");
        errors.Clear();
        byte[] cut = CameraFile();
        Array.Resize(ref cut, 150);
        File.WriteAllBytes(song + "\\cut.vmd", cut);
        Assert(Adjust.NoCamera(song + "\\cut.vmd") == "the file is cut off" && Adjust.NoCamera(song + "\\broken.vmd") != null && Adjust.NoCamera(song + "\\c.vmd") == null, "Camera files");
        Assert((bool)read.Invoke(manager, new object[] { "song\\A\\\u8E0A", "c.vmd", Enum.ToObject(read.GetParameters()[2].ParameterType, 2), 0, true }), "Camera again");

        // Without changes nothing is touched
        begin();
        set.Invoke(player, new object[] { 3f });
        Assert(music == 3 && clock(player) == 3, "Clock without changes");
        camera(0);
        UnityEngine.Vector3 start = seen;
        Assert(Math.Abs(start.y - 1) < 0.001 && Math.Abs(Math.Abs(start.z) - 2) < 0.001, "Start of the camera: " + start.x + " " + start.y + " " + start.z);
        // Half way between two keys, right after a jump
        Adjust.Resync();
        camera(1);
        Assert(Math.Abs(Math.Abs(seen.z) - 3) < 0.05, "Camera after a jump: " + seen.z);
        Adjust.Resync();
        camera(3);
        Assert(Math.Abs(seen.y - 1.5) < 0.05, "Camera after a second jump: " + seen.y);
        t.Height = 0.2f;
        Adjust.Resync();
        camera(1);
        Assert(Math.Abs(seen.y - 1.2) < 0.001, "Camera height");
        t.Height = 0;
        // One second later: at 2 s it is where it was at 1 s
        t.Camera = 1;
        Adjust.Resync();
        camera(2);
        Assert(Math.Abs(Math.Abs(seen.z) - 3) < 0.05, "Camera time: " + seen.z);
        t.Camera = 0;

        // The dance comes 1.5 s after the music: the music starts there, DCM's clock at 0. Other players are left alone.
        t.Time = 1.5f;
        begin();
        set.Invoke(player, new object[] { 0f });
        Assert(music == 1.5f && clock(player) == 0 && clock(other) == 1.5f && !Adjust.Late(5), "Later dance: music " + music + ", clock " + clock(player));
        t.Time = 1;
        Assert(Adjust.Shift() == 0.5f && clock(player) == 0.5f, "Changed while playing: " + clock(player));
        // Before the music: it cannot start earlier, so the dance jumps in once
        t.Time = -1;
        begin();
        set.Invoke(player, new object[] { 0f });
        Assert(music == 0 && clock(player) == 1 && !Adjust.Late(1.2f) && Adjust.Late(1.6f) && !Adjust.Late(1.7f), "Earlier dance: music " + music + ", clock " + clock(player));
        Assert(errors.Count == 0, "Errors");
        Console.WriteLine("Camera and timing checked");
    }

    static Maid NewMaid(bool man)
    {
        var m = (Maid)FormatterServices.GetUninitializedObject(typeof(Maid));
        typeof(UnityEngine.Object).GetField("m_CachedPtr", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(m, new IntPtr(1));   // "alive"
        m.boMAN = man;
        return m;
    }

    // Two seconds: the hips go down, the left arm turns. Names are Shift-JIS bytes.
    static byte[] Dance()
    {
        var m = new MemoryStream();
        var w = new BinaryWriter(m);
        var head = new byte[50];
        System.Text.Encoding.ASCII.GetBytes("Vocaloid Motion Data 0002").CopyTo(head, 0);
        w.Write(head);
        w.Write(4);
        Action<byte[], int, float, float> key = (name, frame, y, z) =>
        {
            var n = new byte[15];
            name.CopyTo(n, 0);
            w.Write(n);
            w.Write(frame);
            w.Write(0f);
            w.Write(y);
            w.Write(0f);
            w.Write(0f);
            w.Write(0f);
            w.Write(z);
            w.Write((float)Math.Sqrt(1 - z * z));
            var c = new byte[64];
            for (int i = 0; i < 64; i++)
                c[i] = (byte)(i % 16 < 8 ? 20 : 107);
            w.Write(c);
        };
        byte[] center = { 0x83, 0x5A, 0x83, 0x93, 0x83, 0x5E, 0x81, 0x5B }, arm = { 0x8D, 0xB6, 0x98, 0x72 };
        key(center, 0, 0, 0);
        key(center, 60, -4, 0);
        key(arm, 0, 0, 0);
        key(arm, 60, 0, 0.5f);
        for (int i = 0; i < 4; i++)
            w.Write(0);
        return m.ToArray();
    }

    // path -> channel -> keys (time, value)
    static Dictionary<string, Dictionary<int, List<float[]>>> Parse(byte[] anm)
    {
        var all = new Dictionary<string, Dictionary<int, List<float[]>>>();
        var r = new BinaryReader(new MemoryStream(anm));
        Assert(r.ReadString() == "CM3D2_ANIM", "Bad header");
        r.ReadInt32();
        int next = r.ReadByte();
        while (next == 1)
        {
            var bone = all[r.ReadString()] = new Dictionary<int, List<float[]>>();
            while ((next = r.ReadByte()) >= 100)
            {
                var keys = bone[next] = new List<float[]>();
                for (int n = r.ReadInt32(); n > 0; n--)
                { keys.Add(new[] { r.ReadSingle(), r.ReadSingle() }); r.ReadSingle(); r.ReadSingle(); }
            }
        }
        return all;
    }

    static float Last(byte[] anm, string bone, int channel) { var k = Parse(anm)[bone][channel]; return k[k.Count - 1][1]; }

    static byte[] FaceFile(params object[] keys)
    {
        var m = new MemoryStream();
        var w = new BinaryWriter(m);
        var head = new byte[50];
        System.Text.Encoding.ASCII.GetBytes("Vocaloid Motion Data 0002").CopyTo(head, 0);
        w.Write(head);
        w.Write(0);
        w.Write(keys.Length / 3);
        for (int i = 0; i < keys.Length; i += 3)
        {
            var name = new byte[15];
            ((byte[])keys[i]).CopyTo(name, 0);
            w.Write(name);
            w.Write((int)keys[i + 1]);
            w.Write((float)keys[i + 2]);
        }
        return m.ToArray();
    }

    // What plays without DCM: camera, face and clock
    static void CheckOwnPlayer()
    {
        var film = new Film(CameraFile());
        V3 at, turn;
        double angle;
        double[][] places = { new[] { -5, 1, 2.0 }, new[] { 0, 1, 2.0 }, new[] { 30, 1, 3.0 }, new[] { 90, 1.5, 4 }, new[] { 500, 2, 4.0 } };
        foreach (double[] w in places)
        {
            film.At(w[0], out at, out turn, out angle);
            bool there = Math.Abs(at.x) + Math.Abs(at.y - w[1]) + Math.Abs(at.z - w[2]) < 0.002;
            Assert(there && angle == 30 && turn.y == 180, "Camera at frame " + w[0] + ": " + at.x + " " + at.y + " " + at.z);
        }
        byte[] a = { 0x82, 0xA0 }, i = { 0x82, 0xA2 };
        byte[] blink = { 0x82, 0xDC, 0x82, 0xCE, 0x82, 0xBD, 0x82, 0xAB }, smile = { 0x8F, 0xCE, 0x82, 0xA2 };
        byte[] first = FaceFile(a, 0, 0f, a, 10, 1f, a, 20, 0f, i, 10, 0f, i, 20, 1f, blink, 0, 1f, smile, 0, 1f);
        var v = new Dictionary<string, float>();
        new Face(first, 0, null, 0).At(15, v);
        Assert(Math.Abs(v["moutha"] - 0.5) < 0.001 && Math.Abs(v["mouthi"] - 0.3) < 0.001,
            "One sound goes over into the next: " + v["moutha"] + " " + v["mouthi"]);
        Assert(v["eyeclose"] == 1 && v["eyeclose2"] == 0, "A closed eye is not closed twice");
        new Face(first, 5, FaceFile(i, 0, 1f), 0).At(15, v);
        Assert(Math.Abs(v["moutha"] - 0.2) < 0.001 && Math.Abs(v["mouthi"] - 0.6) < 0.001, "Lips come from their own file");
        var clock = new DcmPlay.Clock();
        clock.Set(3);
        clock.Step(3, 0.02f);
        Assert(clock.Time == 3, "Waits until the music is heard");
        float music = 3, last = 3;
        for (int n = 0; n < 300; n++)
        {
            music += n % 3 == 2 ? 0.048f : 0;   // the music's time comes in steps
            clock.Step(music, 0.016f);
            bool even = clock.Time > last && clock.Time - last < 0.03f && Math.Abs(clock.Time - music) < 0.05f;
            Assert(n < 3 || even, "Even steps: " + clock.Time + " " + music);
            last = clock.Time;
        }
        clock.Step(60, 0.016f);
        Assert(clock.Time == 60, "A jump is followed at once");
    }

    static int Main(string[] args)
    {
        try
        {
            string injector = args[0] + "\\Sybaris\\UnityInjector";
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
            {
                string n = e.Name.Split(',')[0] + ".dll";
                if (n == "UnityInjector.dll")
                    n = "BepInEx.UnityInjectorLoader.dll";   // its types are in the loader
                foreach (string d in new[] { injector, args[0] + "\\Sybaris", args[0] + "\\BepinEx\\plugins\\UnityInjectorLoader", args[0] + "\\BepinEx\\plugins" })
                    if (File.Exists(d + "\\" + n))
                        return Assembly.LoadFrom(d + "\\" + n);
                return null;
            };
            Assembly dcm = Assembly.LoadFrom(injector + "\\COM3D2.DanceCameraMotion.Plugin.dll");
            const string space = "COM3D2.DanceCameraMotion.Plugin.";
            Type t = dcm.GetType(space + "CustomAnimationManager", true);
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

            string root = Path.GetFullPath("dcm"), song = root + "\\song\\A\\\u8E0A", cache = Path.GetFullPath("cache");
            if (Directory.Exists(cache))
            foreach (string f in Directory.GetFiles(cache, "*.vmdanm"))
                File.Delete(f);
            Directory.CreateDirectory(song);
            File.WriteAllBytes(song + "\\\u8E0A.vmd", Dance());
            File.WriteAllBytes(song + "\\plain.anm", new byte[] { 1, 2, 3 });
            File.WriteAllBytes(song + "\\broken.vmd", new byte[] { 1, 2, 3 });
            dcm.GetType(space + "MyHelper", true).GetProperty("RootFolder", all).SetValue(null, root + "\\", null);

            var harmony = new Harmony("dcmplay.check");
            MethodInfo raw = t.GetMethod("CrossFadeCustomAnim", all);
            harmony.Patch(raw, prefix: new HarmonyMethod(typeof(Check), "Capture"));
            var tall = new Body { Lift = 1.12 };
            tall.Offsets["Bip01 L Calf"] = new V3(-0.45, 0, 0);
            tall.Offsets["Bip01 R Calf"] = new V3(-0.45, 0, 0);
            tall.Offsets["Bip01 L Foot"] = new V3(-0.45, 0, 0);
            tall.Offsets["Bip01 R Foot"] = new V3(-0.45, 0, 0);
            Maid a = NewMaid(false), b = NewMaid(false), man = NewMaid(true);
            CheckOwnPlayer();
            Songs.Setup(cache, 1 << 20, m => ReferenceEquals(m, b) ? tall : new Body(), log.Add, errors.Add);
            Songs.Install(harmony, dcm);

            object dance = Activator.CreateInstance(t);
            var data = (IDictionary)t.GetField("customAnimationData", all).GetValue(dance);
            MethodInfo read = t.GetMethod("GetCustomAnimationData", all), readMan = t.GetMethod("GetManCustomAnimationData", all), start = t.GetMethod("CrossFadeCustomAnimation", all);
            Action<string, float> get = (name, wait) => read.Invoke(dance, new object[] { "A\\\u8E0A", name, true, wait });
            Action<Maid, string> go = (m, name) => start.Invoke(dance, new object[] { m, name, false, 0.25f });

            // Other files are DCM's business
            get("plain.anm", 0);
            go(a, "plain.anm");
            Assert(played.Count == 1 && ((byte[])played[0][2]).Length == 3, ".anm changed");

            string vmd = "\u8E0A.vmd";
            get(vmd, 0);
            go(a, vmd);
            go(b, vmd);
            go(a, vmd);
            Assert(played.Count == 4 && log.Count == 2 && errors.Count == 0, "Expected two conversions, played " + played.Count + ", logged " + log.Count);
            byte[] first = (byte[])played[1][2], second = (byte[])played[2][2];
            Assert((string)played[1][1] == vmd && !(bool)played[1][3] && (float)played[1][4] == 0.25f && ReferenceEquals(played[2][0], b), "Wrong arguments");
            Assert(ReferenceEquals(played[3][2], first), "Converted twice");
            var bones = Parse(first);
            Assert(bones.Count == 64, "Bones: " + bones.Count);
            Assert(bones["Bip01"][105].Count == 61, "Frames: " + bones["Bip01"][105].Count);
            float low = Last(first, "Bip01", 105), high = bones["Bip01"][105][0][1];
            Assert(high - low > 0.25f && high - low < 0.36f, "Hips did not follow the dance: " + high + " -> " + low);   // proves the Japanese names were read
            string armPath = "Bip01/Bip01 Spine/Bip01 Spine0a/Bip01 Spine1/Bip01 Spine1a/Bip01 L Clavicle/Bip01 L UpperArm";
            Assert(bones[armPath][100].Count == 61, "The arm does not move");
            // Standing height of the tall maid: the game multiplies it by Lift afterwards
            float tallHigh = Parse(second)["Bip01"][105][0][1];
            Assert(Math.Abs(tallHigh * 1.12 - (high + 0.1003)) < 0.01, "Tall maid's hips: " + tallHigh * 1.12 + ", default " + high);

            get(vmd, 1.5f);
            go(a, vmd + 1.5f);
            byte[] late = (byte[])played[4][2];
            var times = Parse(late)["Bip01"][105];
            Assert(Math.Abs(times[times.Count - 1][0] - 3.5f) < 0.02f, "Time adjustment ends at " + times[times.Count - 1][0]);

            // Men: DCM's own bone conversion
            readMan.Invoke(dance, new object[] { "A\\\u8E0A", vmd });
            go(man, vmd);
            Assert(played.Count == 6 && errors.Count == 0, "Man not played");
            bool manBones = false;
            foreach (string p in Parse((byte[])played[5][2]).Keys)
                manBones |= p.StartsWith("ManBip");
            Assert(manBones, "No man bones");

            // A new song forgets the old one, the cache does not
            t.GetMethod("ClearCustomAnimationData", all).Invoke(dance, null);
            int before = played.Count;
            go(a, vmd);
            Assert(played.Count == before, "Played after clearing");
            get(vmd, 0);
            go(a, vmd);
            Assert(log[log.Count - 1].Contains("from cache") && Convert.ToBase64String((byte[])played[before][2]) == Convert.ToBase64String(first), "Cache");

            // Made ahead on another thread: the same dance, taken without converting again. In the middle of it too.
            foreach (string f in Directory.GetFiles(cache, "*.vmdanm"))
                File.Delete(f);
            string dancePath = song + "\\" + vmd;
            t.GetMethod("ClearCustomAnimationData", all).Invoke(dance, null);
            log.Clear();
            Songs.Wish(new[] { new Songs.Want { File = dancePath, Maid = a }, new Songs.Want { File = dancePath, Maid = b } });
            var waited = System.Diagnostics.Stopwatch.StartNew();
            while (!Songs.Granted)
            { Assert(waited.ElapsedMilliseconds < 20000, "Never made"); System.Threading.Thread.Sleep(5); }
            Assert(log.Count == 0, "Logged from another thread");
            before = played.Count;
            get(vmd, 0);
            go(a, vmd);
            go(b, vmd);
            Assert(log.Count == 2 && log[0].EndsWith("made ahead") && log[1].EndsWith("made ahead"), "Not taken: " + string.Join("|", log.ToArray()));
            Assert(Convert.ToBase64String((byte[])played[before][2]) == Convert.ToBase64String(first) && Convert.ToBase64String((byte[])played[before + 1][2]) == Convert.ToBase64String(second), "Made ahead, but different");
            foreach (string f in Directory.GetFiles(cache, "*.vmdanm"))
                File.Delete(f);
            t.GetMethod("ClearCustomAnimationData", all).Invoke(dance, null);
            log.Clear();
            Songs.Wish(new[] { new Songs.Want { File = dancePath, Maid = a } });
            get(vmd, 0);
            go(a, vmd);   // at once: waits for it, or makes it here, but never both
            Assert(log.Count == 1 && Songs.Granted, "At once: " + string.Join("|", log.ToArray()));
            Songs.Wish(new[] { new Songs.Want { File = dancePath, Maid = a } });
            Assert(Songs.Granted, "Already in memory");
            Songs.Wish(new[] { new Songs.Want { File = song + "\\broken.vmd", Maid = a } });
            while (!Songs.Granted)
                System.Threading.Thread.Sleep(5);
            Songs.Wish(new Songs.Want[0]);
            // Songs before the last one are forgotten
            var kept = (Dictionary<string, byte[]>)typeof(Songs).GetField("ready", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            var song2 = song + "\\" + "second.vmd";
            File.Copy(dancePath, song2, true);
            File.AppendAllText(song2, "");
            for (int i = 0; i < 3; i++)
            { get(vmd, 0); go(a, vmd); go(b, vmd); get("second.vmd", 0); go(a, "second.vmd"); }
            Assert(kept.Count == 3, "Kept in memory: " + kept.Count);
            get("second.vmd", 0);
            go(a, "second.vmd");
            get("second.vmd", 0);
            go(a, "second.vmd");
            Assert(kept.Count == 1, "Kept in memory after a repeat: " + kept.Count);
            File.Delete(song2);
            Console.WriteLine("Made ahead checked");
            log.Clear();
            before = played.Count - 1;

            CheckTracks();
            // Trouble is logged and does not reach DCM
            get("missing.vmd", 0);
            go(a, "missing.vmd");
            Assert(errors.Count == 0 && played.Count == before + 1, "Missing file");
            get("broken.vmd", 0);
            go(a, "broken.vmd");
            Assert(errors.Count == 1 && played.Count == before + 1, "Broken file");
            // Songs in no list
            Directory.CreateDirectory(root + "\\songList");
            File.WriteAllText(root + "\\songList\\mine.xml", "<SongList><song label=\"Mine\" type=\"song\"><info artist=\"Me\" note=\"x\" /><folder>A/\u8E0A</folder><bgm>a.ogg</bgm><maid slotNo=\"0\"><customAnimation>plain.anm</customAnimation></maid></song></SongList>");
            foreach (string d in new[] { "A\\Two", "B\\Two", "NoMusic" })
            { Directory.CreateDirectory(root + "\\song\\" + d); File.WriteAllBytes(root + "\\song\\" + d + "\\d.vmd", Dance()); }
            File.WriteAllBytes(root + "\\song\\A\\Two\\m.ogg", new byte[9]);
            File.WriteAllBytes(root + "\\song\\B\\Two\\m & m.ogg", new byte[9]);
            File.WriteAllBytes(song + "\\a.ogg", new byte[9]);
            File.WriteAllBytes(root + "\\song\\B\\Two\\e.vmd", Dance());
            Dcm.Install(harmony, dcm, cache + "\\found.xml", log.Add, errors.Add);
            Type main = dcm.GetType(space + "DanceCameraMotion", true);
            object dcmPlugin = FormatterServices.GetUninitializedObject(main);
            typeof(UnityEngine.Object).GetField("m_CachedPtr", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(dcmPlugin, new IntPtr(1));
            FieldInfo mgr = main.GetField("songMgr", all);
            mgr.SetValue(dcmPlugin, FormatterServices.GetUninitializedObject(mgr.FieldType));
            Dcm.Target = dcmPlugin;
            harmony.Patch(typeof(UnityEngine.Debug).GetMethod("LogError", new[] { typeof(object) }), prefix: new HarmonyMethod(typeof(Check), "Report"));
            // There is no Unity here, and DCM asks the camera for its background colour
            harmony.Patch(dcm.GetType(space + "MyHelper", true).GetMethod("GetCameraMain", all), prefix: new HarmonyMethod(typeof(Check), "NoCamera"));
            harmony.Patch(typeof(UnityEngine.Camera).GetProperty("backgroundColor").GetGetMethod(), prefix: new HarmonyMethod(typeof(Check), "NoColor"));
            CheckAdjust(harmony, dcm, song);
            CheckWrist(harmony);
            CheckEnding();
            errors.Clear();
            List<string> titles = Dcm.Songs(true);
            Assert(errors.Count == 0 && string.Join("|", titles.ToArray()) == "Mine|Two|Two (2)", "Songs: " + string.Join("|", titles.ToArray()));
            Assert(Dcm.Found.Count == 2 && Dcm.Label == "Mine", "Found: " + Dcm.Found.Count + ", chosen " + Dcm.Label);
            object reader = Activator.CreateInstance(dcm.GetType(space + "FileReader", true));
            MethodInfo details = reader.GetType().GetMethod("GetFreeDanceData", all);
            Assert(Count(details.Invoke(reader, new object[] { cache + "\\found.xml", "Two", true })) == 2, "Two maids expected");
            Assert(Count(details.Invoke(reader, new object[] { cache + "\\found.xml", "Two (2)", true })) == 1, "One maid expected");
            // python tools\mono.py DcmPlay real: every folder of the installed DCM as if there were no lists. Only reads there.
            if (args.Length > 1)
            {
                dcm.GetType(space + "MyHelper", true).GetProperty("RootFolder", all).SetValue(null, injector + "\\Config\\DanceCameraMotion\\", null);
                errors.Clear();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var lists = (Dictionary<string, List<string>>)reader.GetType().GetMethod("GetFreeDanceLabel", all).Invoke(reader, new object[] { root + "\\songList", true });
                Console.WriteLine("Found " + Dcm.Found.Count + " songs in " + clock.ElapsedMilliseconds + " ms, skipped " + errors.Count);
                foreach (string s in errors)
                    Console.WriteLine(s);
                errors.Clear();
                MethodInfo cameras = reader.GetType().GetMethod("GetDanceCameraMotionData", all);
                int maidCount = 0, none = 0;
                foreach (string s in lists[cache + "\\found.xml"])
                {
                    object read1 = details.Invoke(reader, new object[] { cache + "\\found.xml", s, true });
                    if (Count(read1) < 1)
                    { Console.WriteLine("DCM cannot read: " + s); none++; continue; }
                    maidCount += Count(read1);
                    if (Count(cameras.Invoke(reader, new object[] { cache + "\\found.xml", s, true })) < 1)
                    { Console.WriteLine("No camera data: " + s); none++; }
                }
                Console.WriteLine(maidCount + " maids, " + none + " problems, " + errors.Count + " errors");
                foreach (string s in errors)
                    Console.WriteLine(s);
                Assert(none == 0 && errors.Count == 0, "Real library");
                Console.WriteLine("PASS");
                return 0;
            }
            foreach (string l in log)
                Console.WriteLine(l);
            Console.WriteLine("PASS");
            return 0;
        }
        catch (Exception ex) { Console.WriteLine(ex); return 1; }
    }
}
