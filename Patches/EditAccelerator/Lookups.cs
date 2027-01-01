using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Item = SceneEdit.SMenuItem;

namespace MaidEdit
{
    // SML repeats the same searches for every item. They keep their results here, which
    // changes how long they take and not what they find.
    public static class Lookups
    {
        const BindingFlags Flags =
            BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        sealed class ByReference : IEqualityComparer<object>
        {
            bool IEqualityComparer<object>.Equals(object a, object b) { return ReferenceEquals(a, b); }
            int IEqualityComparer<object>.GetHashCode(object o)
            {
                return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
            }
        }

        static FieldInfo wanted, coloured;
        static Dictionary<object, int> places;
        static Dictionary<object, Dictionary<string, List<Item>>> colours;
        static Stopwatch watch;
        static Action<object> log;

        // The ready-made colours of each item: the same code in SML 1.5.9 and in 1.7 of COM3D2.5
        public static void InstallColours(Harmony h, Assembly sml)
        {
            var closure = sml.GetType("ShortMenuLoader.ShortMenuLoader", true).GetNestedType("<>c__DisplayClass21_0", Flags);
            coloured = closure.GetField("mi", Flags);
            var fixedInit = sml.GetType("ShortMenuLoader.ShortMenuLoader", true).GetNestedType("<FixedInitMenu>d__21", Flags);
            h.Patch(fixedInit.GetMethod("MoveNext", Flags), transpiler: Hook("ColourPatch"), postfix: Hook("Done"));
            h.Patch(sml.GetType("ShortMenuLoader.ShortMenuLoader", true).GetMethod("FixedInitMenu", Flags), prefix: Hook("Forget"));
        }

        public static void Install(Harmony h, Assembly sml, Action<object> logger)
        {
            log = logger;
            InstallColours(h, sml);
            h.Patch(
                sml.GetType("ShortMenuLoader.Loaders.VanillaMenuLoad", true).GetNestedType("<VanillaMenuLoadStart>d__5", Flags).GetMethod("MoveNext", Flags),
                transpiler: Hook("IconPatch"));

            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (a.GetName().Name != "COM3D2.ShortMenuVanillaDatabase")
                    continue;
                var compat = sml.GetType("ShortMenuLoader.Loaders.VanillaMenuLoaderSmvdCompat", true);
                wanted = compat.GetNestedType("<>c__DisplayClass1_0", Flags).GetField("menu", Flags);
                var stub = wanted.FieldType;
                if (stub.GetMethod("Equals", new[] { typeof(object) }).DeclaringType != typeof(object))
                    throw new NotSupportedException("Menu entries are not compared by reference");
                h.Patch(
                    compat.GetMethod("LoadFromSmvdDictionary", Flags),
                    prefix: Hook("Begin"),
                    postfix: Hook("End"),
                    transpiler: Hook("PlacePatch")
                );
            }
        }

        static HarmonyMethod Hook(string name)
        {
            return new HarmonyMethod(typeof(Lookups).GetMethod(name, Flags));
        }

        static IEnumerable<CodeInstruction> Swap(IEnumerable<CodeInstruction> code, string from, string to)
        {
            int n = 0;
            foreach (var ins in code)
            {
                var m = ins.operand as MethodInfo;
                if (m != null && m.Name == from && m.DeclaringType.IsGenericType
                    && m.DeclaringType.GetGenericTypeDefinition() == typeof(List<>))
                {
                    ins.opcode = OpCodes.Call;
                    ins.operand = typeof(Lookups).GetMethod(to, Flags);
                    n++;
                }
                yield return ins;
            }
            if (n != 1)
                throw new InvalidOperationException("Unexpected " + from + " IL");
        }

        static IEnumerable<CodeInstruction> PlacePatch(IEnumerable<CodeInstruction> code) { return Swap(code, "FindIndex", "Place"); }
        static IEnumerable<CodeInstruction> ColourPatch(IEnumerable<CodeInstruction> code) { return Swap(code, "FindAll", "Colours"); }

        static IEnumerable<CodeInstruction> IconPatch(IEnumerable<CodeInstruction> code)
        {
            int n = 0;
            foreach (var ins in code)
            {
                var m = ins.operand as MethodInfo;
                if (m != null && m.Name == "IsExistentFile" && m.DeclaringType == typeof(AFileSystemBase))
                {
                    ins.opcode = OpCodes.Call;
                    ins.operand = typeof(Lookups).GetMethod("Exists", Flags);
                    n++;
                }
                yield return ins;
            }
            if (n != 1)
                throw new InvalidOperationException("Unexpected IsExistentFile IL");
        }

        // The game asks its archives for the icon of every item, each time Edit opens. An icon once
        // found stays found until the game closes. A missing one is asked for again.
        static readonly HashSet<string> icons = new HashSet<string>();

        public static bool Exists(AFileSystemBase files, string name)
        {
            if (icons.Contains(name))
                return true;
            if (!files.IsExistentFile(name))
                return false;
            icons.Add(name);
            return true;
        }

        static void Begin() { places = null; watch = Stopwatch.StartNew(); }

        static void End()
        {
            log("Game items: " + watch.ElapsedMilliseconds + " ms, " + (places == null ? 0 : places.Count) + " known");
            places = null;
        }

        // Where in the list of all game items the wanted one is.
        public static int Place(object list, object match)
        {
            var all = (IList)list;
            object item = wanted.GetValue(((Delegate)match).Target);
            if (places == null)
            {
                places = new Dictionary<object, int>(all.Count, new ByReference());
                for (int i = 0; i < all.Count; i++)
                    if (all[i] != null && !places.ContainsKey(all[i]))
                        places.Add(all[i], i);
            }
            int at;
            return places.TryGetValue(item, out at) && at < all.Count && ReferenceEquals(all[at], item) ? at : -1;
        }

        static List<Item> Find(List<Item> all, Predicate<Item> match, string needed)
        {
            if (needed.Length == 0)
                return all.FindAll(match);
            return all.FindAll(x => x.m_strMenuFileName.IndexOf(needed, StringComparison.Ordinal) >= 0 && match(x));
        }

        // Text that every match has to contain, or "" when the pattern is more than plain text, "." and ".*".
        // Looking for it first is much cheaper than running the expression on every colour.
        public static string Needed(string pattern)
        {
            string best = "";
            int from = 0;
            for (int i = 0; i <= pattern.Length; i++)
            {
                char c = i < pattern.Length ? pattern[i] : '.';
                if (c < 128 && (char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == ' '))
                    continue;
                if (i - from > best.Length)
                    best = pattern.Substring(from, i - from);
                if (c != '.' && !(c == '*' && i > 0 && pattern[i - 1] == '.'))
                    return "";
                from = i + 1;
            }
            return best;
        }

        static void Forget() { colours = null; }
        static void Done(bool __result) { if (!__result) colours = null; }   // do not keep the items of a closed scene

        // Thousands of items ask for the same few colour sets. Every item still gets a list of its own.
        public static List<Item> Colours(List<Item> all, Predicate<Item> match)
        {
            string pattern = ((Item)coloured.GetValue(match.Target)).m_strMenuNameInColorSet;
            if (pattern == null)
                return all.FindAll(match);
            if (colours == null)
                colours = new Dictionary<object, Dictionary<string, List<Item>>>(new ByReference());
            Dictionary<string, List<Item>> known;
            if (!colours.TryGetValue(all, out known))
                colours.Add(all, known = new Dictionary<string, List<Item>>());
            List<Item> found;
            if (!known.TryGetValue(pattern, out found))
                known.Add(pattern, found = Find(all, match, Needed(pattern)));
            return new List<Item>(found);
        }
    }
}
