using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Serialization;
using BepInEx;
using HarmonyLib;

namespace XmlConfigFix
{
    // Unity 5.6 Mono implements XmlSerializer.Serialize(Stream, object) with
    // Encoding.Default. On a non-Japanese Windows that turns Japanese enum names and
    // file paths into "???", and the next Deserialize fails. Write UTF-8 instead, only
    // for objects that belong to the listed plugins. Reading needs no patch: the XML
    // declaration names the encoding.
    [BepInPlugin(Id, "XML Config Fix", "1.0.0")]
    public sealed class Plugin : BaseUnityPlugin
    {
        const string Id = "com3d2.xmlconfigfix";

        void Awake()
        {
            string names = Config
                .Bind(
                    "General",
                    "Assemblies",
                    "COM3D2.ModItemExplorer.Plugin",
                    "Assembly names (no .dll, comma separated) whose XML files are written as UTF-8. Restart after changes."
                )
                .Value;
            try
            {
                Utf8Xml.Install(new Harmony(Id), names);
                Logger.LogInfo("Ready: " + names);
            }
            catch (Exception ex)
            {
                Logger.LogWarning("Disabled; XML files keep the system encoding. " + ex);
            }
        }
    }

    public static class Utf8Xml
    {
        static readonly HashSet<string> targets = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase
        );

        public static void Install(Harmony harmony, string names)
        {
            targets.Clear();
            foreach (string name in names.Split(','))
                if (name.Trim().Length > 0)
                    targets.Add(name.Trim());
            harmony.Patch(
                AccessTools.Method(
                    typeof(XmlSerializer),
                    "Serialize",
                    new[] { typeof(Stream), typeof(object) }
                ),
                prefix: new HarmonyMethod(typeof(Utf8Xml), "Write")
            );
        }

        // Same steps as the Mono method, except for the encoding.
        static bool Write(XmlSerializer __instance, Stream __0, object __1)
        {
            if (__1 == null || !targets.Contains(__1.GetType().Assembly.GetName().Name))
                return true;
            var writer = new XmlTextWriter(__0, new UTF8Encoding(false));
            writer.Formatting = Formatting.Indented;
            __instance.Serialize(writer, __1, null);
            return false;
        }
    }
}
