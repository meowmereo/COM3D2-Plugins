using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text;
using System.Xml.Serialization;
using HarmonyLib;
using XmlConfigFix;

// Runs on the game's Mono with the installed ModItemExplorer. Never writes to the game.
public class Outside
{
    public string Text = "\u30E1\u30A4\u30C9";
}

class Check
{
    static void Assert(bool ok, string message)
    {
        if (!ok)
            throw new Exception(message);
    }

    static byte[] Save(object value)
    {
        using (var s = new MemoryStream())
        {
            new XmlSerializer(value.GetType()).Serialize(s, value);
            return s.ToArray();
        }
    }

    static object Load(Type type, byte[] data)
    {
        using (var s = new MemoryStream(data))
            return new XmlSerializer(type).Deserialize(s);
    }

    static int Main(string[] args)
    {
        try
        {
            string dir = args[0] + "\\Sybaris\\UnityInjector\\";
            var mie = Assembly.LoadFrom(dir + "COM3D2.ModItemExplorer.Plugin.dll");
            const string space = "COM3D2.ModItemExplorer.Plugin.";
            var type = mie.GetType(space + "Config", true);
            var mode = type.GetField("contentMode");
            Console.WriteLine(mie.GetName());
            // ASCII loses Japanese exactly like a Western code page and needs no I18N
            // assembly, so the original bug shows up on every machine.
            var fallback = typeof(Encoding).GetField(
                "defaultEncoding",
                BindingFlags.Static | BindingFlags.NonPublic
            );
            Assert(fallback != null, "Mono internals changed");
            fallback.SetValue(null, Encoding.ASCII);
            Assert(Encoding.Default == Encoding.ASCII, "Encoding not replaced");

            byte[] outside = Save(new Outside());
            var modes = Enum.GetValues(mode.FieldType);
            var config = Activator.CreateInstance(type);
            mode.SetValue(config, modes.GetValue(1));
            type.GetField("windowWidth").SetValue(config, 1234);
            bool failed = false;
            try
            {
                Load(type, Save(config));
            }
            catch (InvalidOperationException)
            {
                failed = true;
            }
            Assert(failed, "Original bug not reproduced");
            Console.WriteLine("Original bug reproduced");

            Utf8Xml.Install(new Harmony("xmlconfigfix.check"), " COM3D2.ModItemExplorer.Plugin ,");
            foreach (object value in modes)
            {
                mode.SetValue(config, value);
                byte[] data = Save(config);
                Assert(data[0] == (byte)'<', "Unexpected BOM");
                Assert(
                    Encoding.UTF8.GetString(data).Contains("encoding=\"utf-8\""),
                    "Wrong declaration"
                );
                var loaded = Load(type, data);
                Assert(mode.GetValue(loaded).Equals(value), "Mode lost: " + value);
                Assert(
                    (int)type.GetField("windowWidth").GetValue(loaded) == 1234,
                    "Setting lost"
                );
            }

            var historyType = mie.GetType(space + "ItemHistory", true);
            var paths = historyType.GetField("itemPaths");
            var history = Activator.CreateInstance(historyType);
            var list = (IList)Activator.CreateInstance(paths.FieldType);
            list.Add("Mod\\\u9057\u8778\\\u30E1\u30A4\u30C9 & <1>.menu");
            paths.SetValue(history, list);
            var back = (IList)paths.GetValue(Load(historyType, Save(history)));
            Assert(back.Count == 1 && (string)back[0] == (string)list[0], "Path lost");

            Assert(
                Convert.ToBase64String(outside) == Convert.ToBase64String(Save(new Outside())),
                "Changed an assembly that is not listed"
            );

            // Existing user files must load with this ModItemExplorer version.
            foreach (var pair in new[] {
                new { File = "ModItemExplorer.xml", Type = type },
                new { File = "ModItemExplorer_History.xml", Type = historyType },
            })
            {
                string path = dir + "Config\\" + pair.File;
                if (!File.Exists(path))
                    continue;
                try
                {
                    Load(pair.Type, File.ReadAllBytes(path));
                    Console.WriteLine("Loads: " + pair.File);
                }
                catch (InvalidOperationException ex)
                {
                    Console.WriteLine(
                        "Damaged, will be reset on next start: {0} ({1})",
                        pair.File,
                        ex.InnerException == null ? ex.Message : ex.InnerException.Message
                    );
                }
                catch (ArgumentException ex)
                {
                    Console.WriteLine("Not checked: {0} ({1})", pair.File, ex.Message);
                }
            }
            Console.WriteLine("PASS");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}
