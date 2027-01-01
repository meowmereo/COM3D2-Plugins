using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.RegularExpressions;
using System.Threading;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Shared;
using UnityEngine;
using Item = SceneEdit.SMenuItem;

namespace MaidEdit
{
    [BepInPlugin(Id, "Edit Accelerator", "2.2.1")]
    // Both soft: SML has another id in COM3D2.5. Without SML the plugin says so and does nothing.
    [BepInDependency("ShortMenuLoader", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("org.krypto5863.com3d2.shortmenuloader", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("ShortMenuVanillaDatabase", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class Plugin : BaseUnityPlugin
    {
        const string Id = "local.com3d2.editaccelerator";

        // SML 1.7 of COM3D2.5: that game lists files and draws icons fast enough by itself, only the colours are slow
        static readonly Guid NewSml = new Guid("68fc8a19-64cb-484e-8546-2f8b5a92bdbf");

        void LateUpdate()
        {
            Tabs.Tick();
        }

        void Awake()
        {
            if (!Config.Bind("Edit", "Enabled", true, "Restart game after changes.").Value)
                return;
            var hooks = new Harmony(Id);
            try
            {
                bool fast = Config
                    .Bind(
                        "Edit",
                        "FastMenus",
                        true,
                        "One-pass scan and linear SML worker. False for profiling stock SML."
                    )
                    .Value;
                int cap = Config
                    .Bind(
                        "Edit",
                        "PreloadIcons",
                        0,
                        "0: on demand with SML texture cache; positive: max distinct upfront; -1: stock SML. SML icon switch still applies."
                    )
                    .Value;
                Assembly sml = null;
                foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                    if (a.GetName().Name == "COM3D2.ShortMenuLoader")
                        sml = a;
                if (sml != null && sml.ManifestModule.ModuleVersionId == NewSml)
                {
                    if (fast)
                        Lookups.InstallColours(hooks, sml);
                    Logger.LogInfo("COM3D2.5: " + (fast ? "faster colours" : "off"));
                    return;
                }
                Engine.Install(hooks, sml, fast, cap, Logger.LogInfo);
                BepInEx.Logging.Logger.Listeners.Add(new Profile());
                var lookups = new Harmony(Id + ".lookups");
                try
                {
                    if (fast)
                        Lookups.Install(lookups, sml, Logger.LogInfo);
                }
                catch (Exception e)
                {
                    lookups.UnpatchSelf();
                    Logger.LogWarning("Fast lookups disabled. Edit loader stays active. " + e);
                }
                var tabs = new Harmony(Id + ".tabs");
                try
                {
                    Tabs.Install(tabs, sml, Config, Logger);
                }
                catch (Exception e)
                {
                    tabs.UnpatchSelf();
                    Logger.LogWarning("Tab streaming disabled. Edit loader stays active. " + e);
                }
            }
            catch (Exception ex)
            {
                hooks.UnpatchSelf();
                Logger.LogWarning("Disabled; using original SML. " + ex);
            }
        }
    }

    // Record the same milestones regardless of whether FastMenus is on. Do not mix
    // the icon worker's independent clock with WatchOverall.
    public sealed class Profile : ILogListener
    {
        public void Dispose() { }

        public void LogEvent(object sender, LogEventArgs e)
        {
            if (e.Source.SourceName != "ShortMenuLoader" || e.Level != LogLevel.Info)
                return;
            string text = e.Data as string;
            if (text == null)
                return;
            try
            {
                var clock = (Stopwatch)Engine.Overall.GetValue(null);
                if (text.StartsWith("Files began"))
                    Engine.Began = clock.ElapsedMilliseconds;
                if (text.StartsWith("Vanilla menus finished"))
                    Engine.Vanilla = clock.ElapsedMilliseconds;
                if (text.StartsWith("Standard mods finished"))
                    Engine.Mods = clock.ElapsedMilliseconds;
                if (text.StartsWith("All loaders finished"))
                    Engine.All = clock.ElapsedMilliseconds;
                if (!text.StartsWith("Loading completely done"))
                    return;
                string path = Path.Combine(Paths.BepInExRootPath, "EditAccelerator.csv");
                using (var w = new StreamWriter(path, true))
                {
                    if (w.BaseStream.Length == 0)
                        w.WriteLine(
                            "utc,fast,icon_cap,sml_preload,scan_ms,begin_ms,worker_ms,vanilla_ms,mods_ms,all_ms,done_ms,files,variants,items,checked,reparsed,managed_MiB"
                        );
                    w.WriteLine(
                        string.Join(
                            ",",
                            new string[]
                            {
                                DateTime.UtcNow.ToString("s"),
                                Engine.Fast.ToString(),
                                Engine.Cap.ToString(),
                                (
                                    (BepInEx.Configuration.ConfigEntry<bool>)
                                        Engine.Preload.GetValue(null)
                                ).Value.ToString(),
                                Engine.ScanMs.ToString(),
                                Engine.Began.ToString(),
                                Engine.WorkerMs.ToString(),
                                Engine.Vanilla.ToString(),
                                Engine.Mods.ToString(),
                                Engine.All.ToString(),
                                clock.ElapsedMilliseconds.ToString(),
                                Engine.Count.ToString(),
                                Engine.Variants.ToString(),
                                Engine.Items.ToString(),
                                Engine.Checked.ToString(),
                                Engine.Parsed.ToString(),
                                (GC.GetTotalMemory(false) / 1048576).ToString(),
                            }
                        )
                    );
                }
            }
            catch (Exception)
            { /* A read-only log directory must not stop Edit. */
            }
        }
    }

    public static class Engine
    {
        const BindingFlags Flags =
            BindingFlags.Static
            | BindingFlags.Instance
            | BindingFlags.Public
            | BindingFlags.NonPublic;
        delegate bool Parse(Item item, string name, out string icon);
        static Parse parse;
        static FieldInfo files,
            paths,
            ready,
            cacheReady,
            pending,
            cache,
            icons,
            loads,
            duplicates;
        static Action<object> log;
        static Texture2D white;
        static volatile bool unchanged;
        internal static FieldInfo Overall,
            Preload;
        internal static bool Fast;
        internal static int Cap,
            Count,
            Variants,
            Items,
            Checked,
            Parsed;
        internal static long Began,
            Vanilla,
            Mods,
            All,
            ScanMs,
            WorkerMs;
        public static MethodInfo Worker,
            Save;

        static FieldInfo Field(Type type, string name)
        {
            FieldInfo field = type.GetField(name, Flags);
            if (field == null)
                throw new MissingFieldException(type.FullName, name);
            return field;
        }

        static HarmonyMethod Hook(string name)
        {
            return new HarmonyMethod(typeof(Engine).GetMethod(name, Flags));
        }

        public static void Install(
            Harmony h,
            Assembly asm,
            bool fast,
            int cap,
            Action<object> logger
        )
        {
            if (
                asm == null
                || asm.ManifestModule.ModuleVersionId
                    != new Guid("86d3060b-afe1-4e8b-aaa9-be3f1ab80338")
            )
                throw new NotSupportedException(
                    "Expected the CMI 2.6.5 build of ShortMenuLoader 1.5.9"
                );
            log = logger;
            Fast = fast;
            Cap = cap;
            var sml = asm.GetType("ShortMenuLoader.ShortMenuLoader", true);
            var gs = asm.GetType("ShortMenuLoader.Loaders.GsModMenuLoad", true);
            var quick = asm.GetType("ShortMenuLoader.QuickEdit", true);
            var closure = gs.GetNestedType("<>c__DisplayClass9_0", Flags);
            files = Field(sml, "FilesInModFolder");
            Overall = Field(sml, "WatchOverall");
            Preload = Field(sml, "UseIconPreloader");
            paths = Field(gs, "FilesDictionary");
            ready = Field(gs, "DictionaryBuilt");
            cacheReady = Field(gs, "_cacheLoadDone");
            pending = Field(gs, "FilesToRead");
            cache = Field(gs, "_menuCache");
            icons = Field(quick, "FRidsToStubs");
            loads = Field(closure, "listOfLoads");
            duplicates = Field(closure, "listOfDuplicates");
            parse = (Parse)
                Delegate.CreateDelegate(typeof(Parse), gs.GetMethod("GetMenuItemSetUp", Flags));
            Worker = closure.GetMethod("<GsMenuLoadStart>b__0", Flags);
            Save = gs.GetNestedType("<>c", Flags).GetMethod("<SaveCache>b__8_0", Flags);
            h.Patch(
                sml.GetNestedType("<InitMenuNative>d__20", Flags).GetMethod("MoveNext", Flags),
                transpiler: Hook("ScanPatch")
            );
            if (fast)
            {
                h.Patch(Worker, prefix: Hook("Run"));
                h.Patch(Save, prefix: Hook("NeedSave"));
                h.Patch(
                    sml.GetNestedType("<>c__DisplayClass21_0", Flags)
                        .GetMethod("<FixedInitMenu>b__2", Flags),
                    transpiler: Hook("ColorPatch")
                );
            }
            if (cap >= 0)
                h.Patch(
                    quick
                        .GetNestedType("<>c__DisplayClass12_0", Flags)
                        .GetMethod("<TextureLoader>b__0", Flags),
                    transpiler: Hook("IconPatch")
                );
            log(
                "Ready: fast="
                    + fast
                    + ", icon cap="
                    + cap
                    + ". Results: BepinEx/EditAccelerator.csv"
            );
        }

        public static IEnumerable<CodeInstruction> ScanPatch(
            IEnumerable<CodeInstruction> instructions
        )
        {
            int n = 0;
            foreach (var ins in instructions)
            {
                var m = ins.operand as MethodInfo;
                if (
                    m != null
                    && m.DeclaringType == typeof(Directory)
                    && m.Name == "GetFiles"
                    && m.GetParameters().Length == 3
                )
                {
                    ins.operand = typeof(Engine).GetMethod("Scan");
                    n++;
                }
                yield return ins;
            }
            if (n != 1)
                throw new InvalidOperationException("Unexpected scan IL");
        }

        // List.FindAll uses the same pattern throughout a single color set.
        [ThreadStatic]
        static Regex lastColor;

        [ThreadStatic]
        static string lastPattern;

        public static Regex Color(string pattern)
        {
            if (lastColor == null || lastPattern != pattern)
            {
                lastColor = new Regex(pattern);
                lastPattern = pattern;
            }
            return lastColor;
        }

        public static IEnumerable<CodeInstruction> ColorPatch(
            IEnumerable<CodeInstruction> instructions
        )
        {
            int n = 0;
            foreach (var ins in instructions)
            {
                var ctor = ins.operand as ConstructorInfo;
                if (
                    ins.opcode == OpCodes.Newobj
                    && ctor != null
                    && ctor.DeclaringType == typeof(Regex)
                    && ctor.GetParameters().Length == 1
                )
                {
                    ins.opcode = OpCodes.Call;
                    ins.operand = typeof(Engine).GetMethod("Color");
                    n++;
                }
                yield return ins;
            }
            if (n != 1)
                throw new InvalidOperationException("Unexpected color IL");
        }

        public static IEnumerable<CodeInstruction> IconPatch(
            IEnumerable<CodeInstruction> instructions
        )
        {
            int n = 0;
            foreach (var ins in instructions)
            {
                var ctor = ins.operand as ConstructorInfo;
                if (
                    ins.opcode == OpCodes.Newobj
                    && ctor != null
                    && ctor.DeclaringType.Name == "ConcurrentQueue`1"
                    && ctor.GetParameters().Length == 1
                )
                {
                    yield return new CodeInstruction(
                        OpCodes.Call,
                        typeof(Engine).GetMethod("Limit")
                    );
                    n++;
                }
                yield return ins;
            }
            if (n != 1)
                throw new InvalidOperationException("Unexpected icon IL");
        }

        public static IEnumerable<string> Limit(IEnumerable<string> queue)
        {
            return ModIndex.Unique(queue, Cap);
        }

        public static string[] Scan(string path, string pattern, SearchOption option)
        {
            // Called from InitMenuNative.MoveNext on the main thread, never from a Task.
            if (Fast)
                white = Texture2D.whiteTexture;
            return ScanFiles(path, pattern, option);
        }

        public static string[] ScanFiles(string path, string pattern, SearchOption option)
        {
            var watch = Stopwatch.StartNew();
            unchanged = false;
            Checked = Parsed = Variants = Items = Fast ? 0 : -1;
            WorkerMs = Began = Vanilla = All = Mods = -1;
            string[] result = null;
            if (Fast && pattern == "*.*" && option == SearchOption.AllDirectories)
            {
                try
                {
                    result = new ModIndex().Scan(path);
                }
                catch (Exception ex)
                {
                    log("Using SML directory scan: " + ex.Message);
                }
            }
            bool native = result != null;
            if (!native)
                result = Directory.GetFiles(path, pattern, option);
            ScanMs = watch.ElapsedMilliseconds;
            Count = result.Length;
            log("Scan: " + Count + " files, " + ScanMs + " ms; indexed=" + native);
            return result;
        }

        static bool NeedSave()
        {
            return !unchanged;
        }

        // SML normally feeds a shared dictionary and consumes FirstOrDefault/Remove
        // in a loop. One worker can instead visit each key once and let the original
        // parser populate its stream slot on cache miss. Keep SML's coroutine, merge,
        // menu grouping, priorities, vanilla exclusions and RID handling unchanged.
        static bool Run(object __instance)
        {
            var watch = Stopwatch.StartNew();
            unchanged = false;
            var dict = (Dictionary<string, string>)paths.GetValue(null);
            var streams = (Dictionary<string, MemoryStream>)pending.GetValue(null);
            var rid = (Dictionary<int, string>)icons.GetValue(null);
            var result = (HashSet<Item>)loads.GetValue(__instance);
            var dup = (List<string>)duplicates.GetValue(__instance);
            var input = (string[])files.GetValue(null);
            if (dict.Count != 0 || streams.Count != 0 || result.Count != 0 || dup.Count != 0)
                return true;
            var keys = new List<string>();
            foreach (string path in input)
            {
                if (!path.EndsWith(".menu", StringComparison.OrdinalIgnoreCase))
                    continue;
                string key = Path.GetFileName(path).ToLower();
                if (dict.ContainsKey(key))
                {
                    dup.Add(path);
                    continue;
                }
                dict.Add(key, path);
                if (!ModIndex.Variant(key))
                    keys.Add(key);
            }
            Variants = dict.Count - keys.Count;
            Thread.MemoryBarrier();
            ready.SetValue(null, true);
            long indexed = watch.ElapsedMilliseconds;
            while (!(bool)cacheReady.GetValue(null))
                Thread.Sleep(50);
            long waiting = watch.ElapsedMilliseconds - indexed;
            var metadata = (IDictionary)cache.GetValue(null);
            int before = metadata.Count;
            Checked = Parsed = 0;
            foreach (string key in keys)
            {
                object previous = metadata[key];
                if (previous != null)
                    Checked++;
                streams[key] = null;
                try
                {
                    string icon;
                    var item = new Item();
                    if (parse(item, key, out icon) && icon != null)
                    {
                        result.Add(item);
                        rid[item.m_nMenuFileRID] = icon;
                        item.m_texIcon = white;
                    }
                }
                finally
                {
                    MemoryStream stream = streams[key];
                    if (stream != null)
                        stream.Close();
                    streams.Remove(key);
                }
                // SML assigns a new stub after parsing, including stale entries.
                if (!object.ReferenceEquals(previous, metadata[key]))
                    Parsed++;
            }
            // Leave timestamp checks, parsing and all writes to SML.
            unchanged = before == keys.Count && Checked == before && Parsed == 0 && before > 0;
            Items = result.Count;
            WorkerMs = watch.ElapsedMilliseconds;
            log(
                "SML worker: "
                    + WorkerMs
                    + " ms (index="
                    + indexed
                    + ", cache wait="
                    + waiting
                    + "), items="
                    + Items
                    + ", variants="
                    + Variants
                    + ", checked="
                    + Checked
                    + ", reparsed="
                    + Parsed
                    + ", skip unchanged save="
                    + unchanged
            );
            return false;
        }
    }
}
