using System;
using System.Diagnostics;
using System.IO;

namespace LaneReader
{
    /// <summary>Console diagnostic: scans the game's memory for .adofai path strings.</summary>
    internal static class ScanPath
    {
        private static void Main(string[] args)
        {
            int pid = 0;
            if (args.Length > 0) int.TryParse(args[0], out pid);
            if (pid <= 0) pid = GameFinder.Find();
            if (pid <= 0) { Console.WriteLine("[LaneReader] game not running"); return; }
            Console.WriteLine("[LaneReader] scanning PID=" + pid + " for .adofai paths...");
            var sw = Stopwatch.StartNew();
            var cands = ChartPathScanner.ScanOnce(pid, null);
            sw.Stop();
            Console.WriteLine("  done: " + cands.Count + " candidates, " + sw.Elapsed.TotalSeconds.ToString("F1") + "s");
            int shown = 0;
            foreach (string c in cands)
            {
                Console.WriteLine("  [" + (File.Exists(c) ? "EXISTS" : "no    ") + "] " + c);
                if (++shown >= 40) break;
            }
        }
    }
}
