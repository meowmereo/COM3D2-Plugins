using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using FastModScan;
using HarmonyLib;

// Compares the patched and the original Directory.GetFiles. Only reads the game folder.
class Check
{
    static int fast;

    static void Assert(bool ok, string message)
    {
        if (!ok)
            throw new Exception(message);
    }

    static string[] All(string path, string pattern)
    {
        return Directory.GetFiles(path, pattern, SearchOption.AllDirectories);
    }

    static void Log(object text)
    {
        Console.WriteLine(text);
        if (text.ToString().Contains(" files in "))
            fast++;
    }

    static int Main(string[] args)
    {
        try
        {
            // Same mix of separators as UTY.gameProjectPath in the game.
            string mod = args[0].Replace('\\', '/') + "\\Mod";
            string tree = Path.GetFullPath("tree");
            string own = tree + "\\Mod";
            string hidden = own + "\\a.b\\.hidden";
            if (File.Exists(hidden))
                File.Delete(hidden);
            foreach (string dir in new[] { "b\\z", "a\\empty", "a\\\u30E1\u30A4\u30C9", "a.b" })
                Directory.CreateDirectory(own + "\\" + dir);
            Directory.CreateDirectory(tree + "\\Mod2");
            foreach (string file in new[] {
                "Mod\\z.ks", "Mod\\noext", "Mod\\A.OGG", "Mod\\b\\1.menu", "Mod\\b\\z\\2.tex",
                "Mod\\a\\\u30E1\u30A4\u30C9\\\u670D.menu", "Mod\\a.b\\.hidden", "Mod2\\x.ks",
            })
                File.WriteAllText(tree + "\\" + file, "");
            File.SetAttributes(hidden, FileAttributes.Hidden);

            // folder, pattern, answered by the fast scanner?
            var cases = new[] {
                new { Path = own, Pattern = "*.*", Fast = true },
                new { Path = own, Pattern = "*", Fast = true },
                new { Path = own + "\\a", Pattern = "*.*", Fast = true },
                new { Path = own.ToUpper(), Pattern = "*.*", Fast = true },
                new { Path = own + "\\", Pattern = "*.*", Fast = false },
                new { Path = own.Replace('\\', '/'), Pattern = "*.*", Fast = true },
                new { Path = tree.Replace('\\', '/') + "\\Mod", Pattern = "*.*", Fast = true },
                new { Path = own + "/", Pattern = "*.*", Fast = false },
                new { Path = own, Pattern = "*.menu", Fast = false },
                new { Path = tree + "\\Mod2", Pattern = "*.*", Fast = false },
                new { Path = tree, Pattern = "*.*", Fast = false },
            };
            var expected = cases.Select(c => All(c.Path, c.Pattern)).ToArray();
            var top = Directory.GetFiles(own, "*.*", SearchOption.TopDirectoryOnly);
            Assert(expected[0].Length == 7, "Bad test data");
            var watch = Stopwatch.StartNew();
            string[] original = All(mod, "*.*");
            Console.WriteLine("Original: {0} files in {1} ms", original.Length, watch.ElapsedMilliseconds);

            var harmony = new Harmony("fastmodscan.check");
            Scanner.Install(harmony, own, Log);
            for (int i = 0; i < cases.Length; i++)
            {
                string name = cases[i].Path + " " + cases[i].Pattern;
                int before = fast;
                Assert(All(cases[i].Path, cases[i].Pattern).SequenceEqual(expected[i]), "Differs: " + name);
                Assert(fast - before == (cases[i].Fast ? 1 : 0), "Wrong scanner: " + name);
            }
            int calls = fast;
            Assert(
                Directory.GetFiles(own, "*.*", SearchOption.TopDirectoryOnly).SequenceEqual(top)
                    && fast == calls,
                "Top folder changed"
            );
            bool missing = false;
            try
            {
                All(own + "\\missing", "*.*");
            }
            catch (DirectoryNotFoundException)
            {
                missing = true;
            }
            Assert(missing, "Wrong exception for a missing folder");

            harmony.UnpatchSelf();
            Scanner.Install(harmony, mod, Log);
            calls = fast;
            Assert(All(mod, "*.*").SequenceEqual(original), "Real Mod folder differs");
            Assert(fast == calls + 1, "Real Mod folder used the original scan");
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
