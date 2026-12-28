using System;
using System.IO;

namespace DcmPlay
{
    static class Program
    {
        static int Main(string[] args)
        {
            bool plain = args.Length > 0 && args[0] == "-plain";
            if (plain)
            { var rest = new string[args.Length - 1]; Array.Copy(args, 1, rest, 0, rest.Length); args = rest; }
            if (args.Length < 1 || args.Length > 2)
            { Console.Error.WriteLine("VmdToAnm [-plain] dance.vmd [dance.anm]"); return 2; }
            string output = args.Length == 2 ? args[1] : Path.ChangeExtension(args[0], ".anm");
            if (File.Exists(output))
            { Console.Error.WriteLine("Already exists, not replaced: " + output); return 1; }
            var time = System.Diagnostics.Stopwatch.StartNew();
            byte[] anm = Converter.ToAnm(File.ReadAllBytes(args[0]), !plain, null);
            File.WriteAllBytes(output, anm);
            Console.WriteLine("{0:0.0} MB in {1:0.0} s: {2}", anm.Length / 1048576.0, time.Elapsed.TotalSeconds, output);
            return 0;
        }
    }
}
