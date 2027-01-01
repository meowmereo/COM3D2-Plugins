using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using Shared;
using UnityEngine;

namespace DcmPlay
{
    // What plays the songs
    public enum Source { Auto, Own, Dcm }

    [BepInPlugin("com3d2.dcmplay", "DCM Play", "2.0.0")]
    [BepInDependency("deathweasel.com3d2.api", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class Plugin : BaseUnityPlugin
    {
        const string Target = "COM3D2.DanceCameraMotion.Plugin";
        ConfigEntry<bool> own;
        ConfigEntry<KeyboardShortcut> key, pause, skip;
        ConfigEntry<Source> source;
        ConfigEntry<string> folder;
        Player player;
        IDeck deck;
        Settings settings;
        Tweaks tweaks;
        ConfigEntry<bool> fit, wrist;
        CameraMain held;   // the camera whose mouse control was taken away
        static Player shown;

        void Awake()
        {
            own = Config.Bind("General", "UseMaidBody", true, "Make the dance for each maid's own height, legs and arms. Off: one version for everybody.");
            Config.Bind("General", "CacheMB", 1000, "Converted dances kept in BepInEx\\cache\\DcmPlay. 0 = none.");
            source = Config.Bind("General", "Player", Source.Auto,
                "What plays the songs. Auto: DanceCameraMotion if it is installed, else this plugin by itself. Own: always this plugin.");
            folder = Config.Bind("General", "SongFolder", "",
                "Without DanceCameraMotion: the folder with songList and song in it. Empty: DCM's folder if there is one, else DcmPlay in the game's folder.");
            key = Config.Bind("Window", "Key", new KeyboardShortcut(KeyCode.LeftBracket, KeyCode.LeftAlt), "Opens and closes the song window.");
            pause = Config.Bind("Window", "PauseKey", new KeyboardShortcut(KeyCode.None), "Pauses the song and goes on, also while the window is hidden.");
            skip = Config.Bind("Window", "NextKey", new KeyboardShortcut(KeyCode.None), "Plays the next song, also while the window is hidden.");
            fit = Config.Bind("Camera", "AutoFit", true, "Fit MMD cameras to the tallest dancing maid. They are made for a smaller model, so without this she fills more of the picture.");
            wrist = Config.Bind("Maid", "SmoothWrists", true, "While dancing: keeps the forearm from jumping when the hand is bent at a right angle. Can be switched during a dance.");
            tweaks = new Tweaks(Path.Combine(Paths.ConfigPath, "com3d2.dcmplay.songs.txt"));
            settings = new Settings
            {
                Fit = fit,
                Next = Config.Bind("Window", "PlayNext", false, "Start the next song in the window when one ends."),
                Again = Config.Bind("Window", "PlayAgain", false, "Start the same song again when it ends."),
                Shuffle = Config.Bind("Window", "Shuffle", false, "Next and previous go through the songs in a random order."),
                Hides = Config.Bind("Window", "HideWhileDancing", true, "The window goes away a moment after a dance starts and comes back when it is paused or over. Move the mouse and click the eye to bring it back earlier."),
                Theirs = Config.Bind("Window", "ShowDcmSongs", false, "Show the songs that came with DCM (PluginSongList) under All lists. Their own lists can always be chosen."),
                Style = Config.Bind("Window", "Theme", Style.Dark, "Colours of the window."),
                Order = Config.Bind("Window", "Sort", Order.AsListed, "Order of the songs."),
                List = Config.Bind("Window", "List", "", "The song list shown in the window. Empty: all."),
                Place = Config.Bind("Window", "Place", "", "Where the window and the small bar are, and whether the bar is shown. Empty: at the right."),
                Favourites = Path.Combine(Paths.ConfigPath, "com3d2.dcmplay.favorites.txt"),
                Cameras = Path.Combine(Paths.ConfigPath, "com3d2.dcmplay.cameras.txt"),
                Stages = new Stages(Path.Combine(Paths.ConfigPath, "com3d2.dcmplay.stages.txt"), Config.Bind("Window", "Stage", "", "The room (background) for all songs. Empty: the room you are in. A song can have its own."))
            };
            AddButton();
        }

        void Update()
        {
            if (!installed)
            { Install(); return; }
            if (key.Value.IsDown())
                player.Toggle();
            if (pause.Value.IsDown())
                player.Command(0);
            if (skip.Value.IsDown())
                player.Command(1);
            deck.Tick();   // first: the window has to see that a song is over before DCM ends it
            player.Update();
            Wrist.On = wrist.Value && deck.Ready && deck.Playing;
            KeepCamera(player.Over);
        }

        // Turning and zooming the camera with the mouse, given back the way it was
        void KeepCamera(bool still)
        {
            if (still == (held != null))
                return;
            if (!still)
            { held.SetControl(true); held = null; return; }
            CameraMain c = GameMain.Instance == null ? null : GameMain.Instance.MainCamera;
            if (c != null && c.GetControl())
            { c.SetControl(false); held = c; }
        }

        // The game's own buttons under the window
        static bool GameMouse() { return !shown.Over; }

        // COM3D2.API is optional: without it there is only the key
        void AddButton()
        {
            try
            {
                Type api = Type.GetType("COM3D2API.SystemShortcutAPI, COM3D2.API");
                MethodInfo add = api == null ? null : api.GetMethod("AddButton");
                if (add == null)
                { Logger.LogInfo("COM3D2.API is not installed, no button in the gear menu."); return; }
                add.Invoke(null, new object[] { "DCM Play", (Action)(() => { if (installed) player.Toggle(); }), "DCM Play", Shapes.GearIcon() });
            }
            catch (Exception ex) { Logger.LogWarning("No button in the gear menu: " + ex); }
        }

        bool installed;

        // DCM is loaded by the UnityInjector loader, later than this plugin but before the title screen
        void Install()
        {
            Assembly dcm = null;
            if (source.Value != Source.Own)
                dcm = Array.Find(AppDomain.CurrentDomain.GetAssemblies(), a => a.GetName().Name == Target);
            bool title = GameMain.Instance != null && GameMain.Instance.GetNowSceneName() == "SceneTitle";
            if (dcm == null && !title)
                return;
            if (dcm == null && source.Value == Source.Dcm)
            { enabled = false; Logger.LogWarning("DanceCameraMotion is not installed."); return; }
            var harmony = new Harmony(Info.Metadata.GUID);
            try
            {
                long mb = ((ConfigEntry<int>)Config["General", "CacheMB"]).Value;
                string cache = Path.Combine(Paths.CachePath, "DcmPlay");
                Songs.Setup(cache, mb << 20, Measure, Logger.LogInfo, Logger.LogError);
                deck = dcm != null ? WithDcm(harmony, dcm, cache) : Alone(harmony);
                Wrist.Install(harmony);
                harmony.Patch(AccessTools.Method(typeof(UICamera), "Update"), prefix: new HarmonyMethod(typeof(Plugin), "GameMouse"));
                shown = player = new Player(deck, tweaks, settings, Logger.LogError);
                installed = true;
                string by = dcm != null ? "DanceCameraMotion " + dcm.GetName().Version : "plays by itself";
                Logger.LogInfo("Ready: " + by + ", " + key.Value + " opens the song window.");
            }
            catch (Exception ex)
            {
                harmony.UnpatchSelf();
                enabled = false;
                string what = dcm != null ? "DanceCameraMotion" : "game";
                Logger.LogError("This " + what + " version is not supported, nothing was changed. " + ex);
            }
        }

        IDeck WithDcm(Harmony harmony, Assembly dcm, string cache)
        {
            Songs.Install(harmony, dcm);
            Dcm.Install(harmony, dcm, Path.Combine(cache, "found.xml"), Logger.LogInfo, Logger.LogWarning);
            Adjust.Install(harmony, dcm, tweaks, () => Dcm.SongManager, () => Dcm.Label, Dcm.Dancers, Head,
                () => fit.Value, Logger.LogInfo, Logger.LogError);
            Music.Install(harmony, dcm);
            return new DcmDeck();
        }

        IDeck Alone(Harmony harmony)
        {
            string root = folder.Value.Trim();
            string theirs = Path.Combine(Paths.GameRootPath, "Sybaris\\UnityInjector\\Config\\DanceCameraMotion");
            if (root == "")
                root = Directory.Exists(theirs) ? theirs : Path.Combine(Paths.GameRootPath, "DcmPlay");
            Logger.LogInfo("Songs: " + root);
            var own = new OwnDeck(root, tweaks, Head, () => fit.Value, Logger.LogInfo, Logger.LogWarning);
            OwnDeck.Install(harmony);
            return own;
        }

        float Head(Maid maid)
        {
            float h = (float)MaidBody.Read(maid, Logger.LogWarning).Head();
            Logger.LogInfo("Camera: head at " + h.ToString("0.00") + " m, made for " + Body.CameraHead.ToString("0.00") + " m");
            return h;
        }

        Body Measure(Maid maid)
        {
            if (!own.Value)
                return null;
            try
            {
                Body b = MaidBody.Read(maid, Logger.LogWarning);
                Logger.LogInfo(b.Offsets.Count + " bones measured, leg " + (b.Offsets["Bip01 L Calf"].Length + b.Offsets["Bip01 L Foot"].Length).ToString("0.000") + " m (default 0.800), lift " + b.Lift.ToString("0.000"));
                return b;
            }
            catch (Exception ex)
            {
                Logger.LogWarning("Cannot measure this maid, using the default body. " + ex);
                return null;
            }
        }
    }

    static class MaidBody
    {
        // Local values only: DCM shrinks maids to almost nothing while it prepares a dance.
        public static Body Read(global::Maid maid, Action<string> warn)
        {
            TBody t = maid.body0;
            Transform root = t.m_trBones;
            var body = new Body();
            var paths = new Dictionary<string, string>();
            var scales = new Dictionary<string, Vector3>();
            foreach (string[] c in Rig.Rows("T"))
            {
                string name = c[1], parent = c[2];
                string path = paths[name] = parent == "-" ? name : paths[parent] + "/" + name;
                Transform bone = root.Find(path);
                Vector3 scale = parent == "-" ? Vector3.one : scales[parent];
                if (bone == null)
                { warn("Bone not found: " + path); scales[name] = scale; continue; }
                Vector3 p = Vector3.Scale(scale, bone.localPosition);
                if (parent != "-")
                    body.Offsets[name] = new V3(p.x, p.y, p.z);
                scales[name] = Vector3.Scale(scale, bone.localScale);
            }
            // Maid.Update raises her by (pelvis - center) * (SnityouOutScale - 1)
            if (maid.boOffsetY && t.bonemorph.SnityouOutScale > 0.1f)
            {
                body.Lift = t.bonemorph.SnityouOutScale;
                Vector3 center = Vector3.zero;
                for (Transform b = t.CenterBone; b != null && b != root; b = b.parent)
                    center = b.localPosition + b.localRotation * Vector3.Scale(b.localScale, center);
                body.Center = center.y;
            }
            return body;
        }
    }
}
