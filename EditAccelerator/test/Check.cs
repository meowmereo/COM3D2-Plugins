using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using MaidEdit;
using Mono.Cecil.Cil;
using Newtonsoft.Json;
using Item = SceneEdit.SMenuItem;

class Check
{
    static void Assert(bool ok, string message)
    {
        if (!ok)
            throw new Exception(message);
    }

    const BindingFlags Flags =
        BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    static FieldInfo F(Type t, string name)
    {
        return t.GetField(name, Flags);
    }

    // No Unity graphics context in the offline harness. Substitute null for the stock
    // worker's single Texture2D.whiteTexture getter, exactly like the headless fast path.
    static Assembly Headless(string path)
    {
        using (var def = Mono.Cecil.AssemblyDefinition.ReadAssembly(path))
        using (var stream = new MemoryStream())
        {
            var gs = def.MainModule.GetType("ShortMenuLoader.Loaders.GsModMenuLoad");
            var worker = gs
                .NestedTypes.SelectMany(t => t.Methods)
                .Single(m => m.Name == "<GsMenuLoadStart>b__0");
            var getter = worker.Body.Instructions.Single(i =>
                i.Operand is Mono.Cecil.MethodReference
                && ((Mono.Cecil.MethodReference)i.Operand).Name == "get_whiteTexture"
            );
            getter.OpCode = OpCodes.Ldnull;
            getter.Operand = null;
            def.Write(stream);
            return Assembly.Load(stream.ToArray());
        }
    }

    static string Digest(IEnumerable<Item> items, Dictionary<int, string> icons)
    {
        using (var hash = SHA256.Create())
        using (var output = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write))
        {
            var w = new BinaryWriter(output);
            foreach (var it in items.OrderBy(i => i.m_strMenuFileName, StringComparer.Ordinal))
            {
                w.Write(it.m_strMenuFileName);
                w.Write(it.m_nMenuFileRID);
                w.Write(it.m_strMenuName ?? "");
                w.Write(it.m_strInfo ?? "");
                w.Write(it.m_strCateName ?? "");
                w.Write(it.m_fPriority);
                w.Write(it.m_bMan);
                w.Write(it.m_boDelOnly);
                w.Write((int)it.m_eColorSetMPN);
                w.Write((int)it.m_pcMultiColorID);
                w.Write(it.m_strMenuNameInColorSet ?? "");
                w.Write(icons[it.m_nMenuFileRID]);
            }
            w.Flush();
            output.FlushFinalBlock();
            return BitConverter.ToString(hash.Hash).Replace("-", "");
        }
    }

    // The kept results against the searches of SML itself, through SML's own closures.
    static void CheckLookups(Assembly sml, string game)
    {
        Assembly.LoadFrom(game + "\\BepinEx\\plugins\\COM3D2.ShortMenuVanillaDatabase.dll");
        Lookups.Install(new Harmony("local.edit.check.lookups"), sml, Console.WriteLine);
        var closure = sml.GetType("ShortMenuLoader.Loaders.VanillaMenuLoaderSmvdCompat")
            .GetNestedType("<>c__DisplayClass1_0", Flags);
        var stub = F(closure, "menu").FieldType;
        var all = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(stub));
        for (int i = 0; i < 2000; i++)
            all.Add(System.Runtime.Serialization.FormatterServices.GetUninitializedObject(stub));
        all[700] = all[300];
        var find = all.GetType().GetMethods().Single(m => m.Name == "FindIndex" && m.GetParameters().Length == 1);
        typeof(Lookups).GetMethod("Begin", Flags).Invoke(null, null);
        for (int i = 0; i <= all.Count; i++)
        {
            object holder = Activator.CreateInstance(closure, true);
            F(closure, "menu").SetValue(holder, i < all.Count ? all[i] : System.Runtime.Serialization.FormatterServices.GetUninitializedObject(stub));
            var match = Delegate.CreateDelegate(
                typeof(Predicate<>).MakeGenericType(stub), holder, closure.GetMethod("<LoadFromSmvdDictionary>b__0", Flags));
            Assert((int)find.Invoke(all, new object[] { match }) == Lookups.Place(all, match), "Wrong game item " + i);
        }
        typeof(Lookups).GetMethod("End", Flags).Invoke(null, null);

        CheckColours(sml);
    }

    static void CheckColours(Assembly sml)
    {
        var closure = sml.GetType("ShortMenuLoader.ShortMenuLoader").GetNestedType("<>c__DisplayClass21_0", Flags);
        var names = new[] { "a_red.menu", "a_blue.menu", "b_red.menu", "b_z1.menu", "b_z2.menu", "c.menu" };
        var lists = Enumerable.Range(0, 2)
            .Select(n => Enumerable.Range(0, 300).Select(i => new Item { m_strMenuFileName = i + names[(i * 7 + n) % 6] }).ToList())
            .ToArray();
        List<Item> last = null;
        for (int round = 0; round < 2; round++)
            foreach (var list in lists)
                foreach (string pattern in new[] { ".*red.*", ".*_z.*", "^1.*", "nothing", "red|blue", "1.a_red.menu", "a_z*", "(b)_z[12]", "_red.menu", ".*", null })
                {
                    object holder = Activator.CreateInstance(closure, true);
                    F(closure, "mi").SetValue(holder, new Item { m_strMenuNameInColorSet = pattern });
                    if (pattern == null)
                        continue;
                    var match = (Predicate<Item>)Delegate.CreateDelegate(
                        typeof(Predicate<Item>), holder, closure.GetMethod("<FixedInitMenu>b__2", Flags));
                    var got = Lookups.Colours(list, match);
                    Assert(got.SequenceEqual(list.FindAll(match)) && !ReferenceEquals(got, last), "Wrong colours for " + pattern);
                    last = got;
                    got.Add(null);   // changing one item's list must not change another's
                }
        foreach (var p in new[] { "eye_.*.menu|eye_", "a_z*|", "x|", ".*|", "ab.*longer.*c|longer", "a(b)|", "目.*|" })
            Assert(Lookups.Needed(p.Substring(0, p.LastIndexOf('|'))) == p.Substring(p.LastIndexOf('|') + 1) || p == "x|" && Lookups.Needed("x") == "x", "Wrong shortcut for " + p);
        Console.WriteLine("Lookups equal to the original searches");
    }

    static int Main(string[] args)
    {
        try
        {
            string root = args[0] + "\\Mod";
            bool stock = args.Contains("stock");
            bool verify = !stock && !args.Contains("quick");
            Console.WriteLine("Mono {0}; stock={1}", Environment.Version, stock);
            typeof(BepInEx.Paths)
                .GetMethod("SetExecutablePath", Flags)
                .Invoke(
                    null,
                    new object[]
                    {
                        Path.GetFullPath("Check.exe"),
                        Path.GetFullPath("."),
                        null,
                        null,
                    }
                );
            string dll = args[0] + "\\BepinEx\\plugins\\COM3D2.ShortMenuLoader.dll";
            var asm = stock ? Headless(dll) : Assembly.LoadFrom(dll);
            var h = new Harmony("local.edit.check");
            if (asm.GetType("ShortMenuLoader.QuickEdit") == null)
            {
                Lookups.InstallColours(h, asm);
                CheckColours(asm);
                Console.WriteLine("PASS");
                return 0;
            }
            Engine.Install(h, asm, !stock, stock ? -1 : 0, Console.WriteLine);
            var sml = asm.GetType("ShortMenuLoader.ShortMenuLoader");
            var gs = asm.GetType("ShortMenuLoader.Loaders.GsModMenuLoad");
            var quick = asm.GetType("ShortMenuLoader.QuickEdit");
            var config = new ConfigFile(Path.GetFullPath("check.cfg"), false);
            config.SaveOnConfigSet = false;
            F(sml, "PutMenuFileNameInItemDescription")
                .SetValue(null, config.Bind("test", "name", false, ""));
            F(sml, "TimeoutLimit").SetValue(null, config.Bind("test", "timeout", 50000, ""));
            var logger = Logger.CreateLogSource("Check");
            if (!stock)
            {
                var tabs = typeof(Engine).Assembly.GetType("MaidEdit.Tabs", true);
                tabs.GetMethod("Install", Flags)
                    .Invoke(null, new object[] { h, asm, config, logger });
                Console.WriteLine("Tab hooks installed");
            }
            if (!stock)
                CheckLookups(asm, args[0]);
            int errors = 0;
            logger.LogEvent += (sender, e) =>
            {
                if (e.Level <= LogLevel.Warning && errors++ < 3)
                    Console.WriteLine(e.Data);
            };
            F(sml, "PLogger").SetValue(null, logger);
            var cache = F(gs, "_menuCache");
            var sw = Stopwatch.StartNew();
            var data = (IDictionary)
                JsonConvert.DeserializeObject(
                    File.ReadAllText(args[0] + "\\BepinEx\\cache\\ShortMenuLoaderCache.json"),
                    cache.FieldType
                );
            Console.WriteLine("Read JSON {0} entries: {1} ms", data.Count, sw.ElapsedMilliseconds);
            cache.SetValue(null, data);
            F(gs, "_cacheLoadDone").SetValue(null, true);
            string[] input = Engine.ScanFiles(root, "*.*", SearchOption.AllDirectories);
            F(sml, "FilesInModFolder").SetValue(null, input);
            var closure = Engine.Worker.DeclaringType;
            object obj = Activator.CreateInstance(closure, true);
            var items = new HashSet<Item>();
            var dup = new List<string>();
            F(closure, "listOfLoads").SetValue(obj, items);
            F(closure, "listOfDuplicates").SetValue(obj, dup);
            if (stock)
            {
                var cts = F(closure, "cts");
                var source = Activator.CreateInstance(cts.FieldType);
                cts.SetValue(obj, source);
                F(closure, "token")
                    .SetValue(obj, cts.FieldType.GetProperty("Token").GetValue(source, null));
            }
            var before = new Hashtable(data);
            sw.Reset();
            sw.Start();
            Engine.Worker.Invoke(obj, null);
            Console.WriteLine(
                "Worker {0} ms; {1} items, duplicates={2}, errors/warnings={3}",
                sw.ElapsedMilliseconds,
                items.Count,
                dup.Count,
                errors
            );
            var icons = (Dictionary<int, string>)F(quick, "FRidsToStubs").GetValue(null);
            var paths = (Dictionary<string, string>)F(gs, "FilesDictionary").GetValue(null);
            var streams = (IDictionary)F(gs, "FilesToRead").GetValue(null);
            Assert(
                items.Count > 0 && errors == 0 && streams.Count == 0,
                "Parse failure or leftover streams"
            );
            Assert(
                paths.Count == input.Count(x => x.ToLower().EndsWith(".menu")) - dup.Count,
                "Lost overrides"
            );
            string digest = Digest(items, icons);
            Console.WriteLine(
                "Digest {0}, RID map={1}, distinct icons={2}",
                digest,
                icons.Count,
                icons.Values.Distinct().Count()
            );
            if (args.Contains("compare"))
                Assert(File.ReadAllText("fast.sha256") == digest, "Worker output mismatch");
            if (!stock)
                File.WriteAllText("fast.sha256", digest);
            if (verify)
            {
                var original = Directory.GetFiles(root, "*.*", SearchOption.AllDirectories);
                Assert(input.SequenceEqual(original), "File order differs");
                Console.WriteLine("File order exact.");
                Assert(!Engine.Limit(icons.Values).Any(), "Queue should be empty");
                var tex = quick.GetNestedType("<>c__DisplayClass12_0", Flags);
                var task = Activator.CreateInstance(tex, true);
                F(tex, "watch1").SetValue(task, Stopwatch.StartNew());
                F(tex, "maxThreadsToSpawn").SetValue(task, 4);
                F(sml, "ThreadsDone").SetValue(null, 3);
                tex.GetMethod("<TextureLoader>b__0", Flags).Invoke(task, null);
                var map = (Dictionary<string, string>)F(quick, "_fTexInModFolder").GetValue(null);
                Console.WriteLine("Texture index: {0} filenames", map.Count);
                Assert(
                    map.Count
                        == input
                            .Where(x => x.ToLower().EndsWith(".tex"))
                            .Select(x => Path.GetFileName(x).ToLower())
                            .Distinct()
                            .Count(),
                    "Texture lookup incomplete"
                );
                var loaded = F(quick, "FProcessedTextures").GetValue(null);
                Assert(
                    (int)loaded.GetType().GetProperty("Count").GetValue(loaded, null) == 0,
                    "Accidental preload"
                );
                var color = sml.GetNestedType("<>c__DisplayClass21_0", Flags);
                var match = Activator.CreateInstance(color, true);
                F(color, "mi").SetValue(match, new Item { m_strMenuNameInColorSet = "^red.*" });
                foreach (string name in new[] { "red.menu", "blue.menu" })
                    Assert(
                        (bool)
                            color
                                .GetMethod("<FixedInitMenu>b__2", Flags)
                                .Invoke(
                                    match,
                                    new object[] { new Item { m_strMenuFileName = name } }
                                ) == name.StartsWith("red"),
                        "Color filter changed"
                    );
                F(sml, "UseIconPreloader").SetValue(null, config.Bind("test", "icon", true, ""));
                var sink = new Profile();
                var source = Logger.CreateLogSource("ShortMenuLoader");
                string csv = Path.GetFullPath("EditAccelerator.csv");
                long len = File.Exists(csv) ? new FileInfo(csv).Length : 0;
                sink.LogEvent(
                    null,
                    new LogEventArgs("Loading completely done", LogLevel.Info, source)
                );
                Assert(new FileInfo(csv).Length > len, "Missing CSV");
                Assert(
                    Shared.ModIndex.Unique(new[] { "a", "a", "b", "c" }, 2).SequenceEqual(new[] { "a", "b" }),
                    "icon limit"
                );
                // Mods may have been added, changed or removed since the game last saved its
                // cache. The file must be rewritten in exactly those cases.
                bool changed =
                    before.Count != data.Count
                    || before.Keys.Cast<string>().Any(
                        x => !paths.ContainsKey(x) || !object.ReferenceEquals(before[x], data[x])
                    );
                Console.WriteLine("Mods changed since the last cache save: {0}", changed);
                Assert(
                    (bool)typeof(Engine).GetMethod("NeedSave", Flags).Invoke(null, null) == changed,
                    "Wrong decision about saving the cache"
                );
                // A synthetic miss with a real menu, a duplicate basename and a deleted
                // entry. Never call the real cache saver or write to the game tree.
                string key = items.First(i => i.m_strCateName == "wear").m_strMenuFileName;
                string file = paths[key];
                data.Remove(key);
                items.Clear();
                paths.Clear();
                dup.Clear();
                Engine.ScanFiles(Path.GetFullPath("."), "*.*", SearchOption.AllDirectories);
                F(sml, "FilesInModFolder")
                    .SetValue(null, new[] { file, "fake\\" + key, "fake\\hidden_mekure.menu" });
                Engine.Worker.Invoke(obj, null);
                Assert(
                    items.Count == 1
                        && dup.Count == 1
                        && paths[key] == file
                        && paths.Count == 2
                        && data.Contains(key),
                    "Cache miss/override failed"
                );
                Assert(
                    (bool)typeof(Engine).GetMethod("NeedSave", Flags).Invoke(null, null),
                    "Miss must save"
                );
                var stub = data[key];
                data.Clear();
                data[key] = stub;
                var modified = stub.GetType().GetProperty("DateModified");
                DateTime timestamp = File.GetLastWriteTimeUtc(file);
                modified.SetValue(stub, timestamp.AddDays(-1), null);
                items.Clear();
                paths.Clear();
                dup.Clear();
                F(sml, "FilesInModFolder").SetValue(null, new[] { file });
                Engine.Worker.Invoke(obj, null);
                Assert(
                    items.Count == 1
                        && !object.ReferenceEquals(stub, data[key])
                        && (DateTime)modified.GetValue(data[key], null) == timestamp,
                    "Stale menu did not refresh"
                );
                Assert(
                    (bool)typeof(Engine).GetMethod("NeedSave", Flags).Invoke(null, null),
                    "Changed timestamp must save"
                );
                items.Clear();
                paths.Clear();
                Engine.Worker.Invoke(obj, null);
                Assert(
                    items.Count == 1
                        && !(bool)typeof(Engine).GetMethod("NeedSave", Flags).Invoke(null, null),
                    "Second entry failed to reuse the cache"
                );
                items.Clear();
                paths.Clear();
                F(sml, "FilesInModFolder").SetValue(null, new string[0]);
                Engine.Worker.Invoke(obj, null);
                Assert(
                    items.Count == 0
                        && (bool)typeof(Engine).GetMethod("NeedSave", Flags).Invoke(null, null),
                    "Deleted menu must trigger cache cleanup"
                );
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
