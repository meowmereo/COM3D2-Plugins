using System;
using System.Diagnostics;
using System.IO;
using BepInEx;
using HarmonyLib;
using Shared;

namespace FastModScan
{
    // Unity 5.6 Mono needs several seconds to list a large Mod folder, and MaidLoader does
    // it twice at every start. Answer "every file below Mod" with a faster scanner that
    // returns the same paths in the same order.
    // BepInEx loads plugins sorted by GUID: this one must sort before "COM3D2.MaidLoader",
    // which scans as soon as it is loaded.
    [BepInPlugin("com3d2.fastmodscan", "Fast Mod Scan", "1.0.0")]
    public sealed class Plugin : BaseUnityPlugin
    {
        void Awake()
        {
            if (!Config.Bind("General", "Enabled", true, "Restart after changes.").Value)
                return;
            try
            {
                Scanner.Install(
                    new Harmony(Info.Metadata.GUID),
                    Path.Combine(Paths.GameRootPath, "Mod"),
                    Logger.LogInfo
                );
            }
            catch (Exception ex)
            {
                Logger.LogWarning("Disabled; the normal scan is used. " + ex);
            }
        }
    }

    public static class Scanner
    {
        static string root;
        static Action<object> log;

        public static void Install(Harmony harmony, string mod, Action<object> logger)
        {
            root = Path.GetFullPath(mod);
            log = logger;
            harmony.Patch(
                AccessTools.Method(
                    typeof(Directory),
                    "GetFiles",
                    new[] { typeof(string), typeof(string), typeof(SearchOption) }
                ),
                prefix: new HarmonyMethod(typeof(Scanner), "GetFiles")
            );
        }

        // Anything unusual (other folders or patterns, linked folders, read errors) is left
        // to the original method, which also throws the exceptions callers expect.
        static bool GetFiles(string __0, string __1, SearchOption __2, ref string[] __result)
        {
            if (__2 != SearchOption.AllDirectories || (__1 != "*.*" && __1 != "*") || !Inside(__0))
                return true;
            var watch = Stopwatch.StartNew();
            try
            {
                // The game passes "C:/COM3D2\Mod". Like Mono, keep that prefix as it is.
                __result = new ModIndex().Scan(__0);
            }
            catch (Exception ex)
            {
                log("Using the normal scan: " + ex.Message);
                return true;
            }
            log(__result.Length + " files in " + watch.ElapsedMilliseconds + " ms: " + __0);
            return false;
        }

        static bool Inside(string path)
        {
            if (string.IsNullOrEmpty(path) || path.EndsWith("\\") || path.EndsWith("/"))
                return false;
            try
            {
                path = Path.GetFullPath(path);
            }
            catch (Exception)
            {
                return false;
            }
            return path.Equals(root, StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase);
        }
    }
}
