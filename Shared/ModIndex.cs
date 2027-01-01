using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Shared
{
    // Match Unity 5 Mono: files in native directory order, then child folders in order.
    // Each folder is read once. Flatten only after all workers finish: completion order
    // must never affect mod priority. No persistent list that could go stale on RefreshMod.
    public sealed class ModIndex
    {
        sealed class Folder
        {
            internal readonly string Path;
            internal readonly List<string> Files = new List<string>();
            internal List<Folder> Children;

            internal Folder(string path)
            {
                Path = path;
            }

            internal void Flatten(List<string> output)
            {
                output.AddRange(Files);
                if (Children != null)
                    foreach (var child in Children)
                        child.Flatten(output);
            }
        }

        readonly Queue<Folder> work = new Queue<Folder>();
        int active;
        Exception failure;
        const int DirectoryBit = 16,
            ReparsePoint = 1024;

        [DllImport(
            "kernel32.dll",
            CharSet = CharSet.Unicode,
            SetLastError = true,
            ExactSpelling = true
        )]
        static extern IntPtr FindFirstFileW(string pattern, IntPtr result);

        [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
        static extern bool FindNextFileW(IntPtr handle, IntPtr result);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        static extern bool FindClose(IntPtr handle);

        public string[] Scan(string root)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
                throw new PlatformNotSupportedException();
            var tree = new Folder(root);
            work.Enqueue(tree);
            var threads = new List<Thread>();
            try
            {
                for (int i = 1; i < Math.Min(4, Environment.ProcessorCount); i++)
                {
                    var t = new Thread(Consume);
                    t.IsBackground = true;
                    t.Start();
                    threads.Add(t);
                }
                Consume();
            }
            finally
            {
                foreach (var t in threads)
                    t.Join();
            }
            if (failure != null)
                throw failure;
            var output = new List<string>();
            tree.Flatten(output);
            return output.ToArray();
        }

        void Consume()
        {
            IntPtr data = IntPtr.Zero;
            try
            {
                // WIN32_FIND_DATAW: DWORD attributes, 3 FILETIMEs, 4 DWORDs, WCHAR name[260], alternate[14].
                data = Marshal.AllocHGlobal(592);
                while (true)
                {
                    Folder folder;
                    lock (work)
                    {
                        while (work.Count == 0 && active != 0 && failure == null)
                            System.Threading.Monitor.Wait(work);
                        if (failure != null || work.Count == 0)
                            return;
                        folder = work.Dequeue();
                        active++;
                    }
                    ReadFolder(folder, data);
                    lock (work)
                    {
                        active--;
                        if (folder.Children != null)
                            foreach (var child in folder.Children)
                                work.Enqueue(child);
                        if (folder.Children != null || active == 0)
                            System.Threading.Monitor.PulseAll(work);
                    }
                }
            }
            catch (Exception ex)
            {
                lock (work)
                {
                    failure = ex;
                    System.Threading.Monitor.PulseAll(work);
                }
            }
            finally
            {
                if (data != IntPtr.Zero)
                    Marshal.FreeHGlobal(data);
            }
        }

        static void ReadFolder(Folder folder, IntPtr data)
        {
            IntPtr h = FindFirstFileW(folder.Path + "\\*", data);
            if (h == new IntPtr(-1))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                do
                {
                    string name = Marshal.PtrToStringUni(new IntPtr(data.ToInt64() + 44));
                    if (name == "." || name == "..")
                        continue;
                    string path = folder.Path + "\\" + name;
                    int attrs = Marshal.ReadInt32(data);
                    if ((attrs & DirectoryBit) != 0)
                    {
                        if ((attrs & ReparsePoint) != 0)
                            throw new IOException("Use SML for linked directories");
                        if (folder.Children == null)
                            folder.Children = new List<Folder>();
                        folder.Children.Add(new Folder(path));
                    }
                    else
                        folder.Files.Add(path);
                } while (FindNextFileW(h, data));
                int error = Marshal.GetLastWin32Error();
                if (error != 18)
                    throw new Win32Exception(error);
            }
            finally
            {
                FindClose(h);
            }
        }

        public static bool Variant(string key)
        {
            return key.Contains("_zurashi") || key.Contains("_mekure");
        }

        public static IEnumerable<string> Unique(IEnumerable<string> source, int cap)
        {
            if (cap == 0)
                yield break;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string key in source)
                if (seen.Add(key))
                {
                    yield return key;
                    if (--cap == 0)
                        yield break;
                }
        }
    }
}
