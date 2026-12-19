using System;
using System.Diagnostics;
using System.Threading;

namespace LaneReader
{
    /// <summary>Console probe: validates SongClock against the live game with zero injection.</summary>
    internal static class Probe
    {
        private static void Main(string[] args)
        {
            Console.WriteLine("[LaneReader] External read-only clock probe");
            int pid = 0;
            if (args.Length > 0) int.TryParse(args[0], out pid);
            if (pid <= 0) pid = GameFinder.Find();
            if (pid <= 0) { Console.WriteLine("  Game not running."); return; }
            Console.WriteLine("  PID=" + pid);
            using (var clock = new SongClock())
            {
                if (!clock.Connect(pid)) { Console.WriteLine("  " + clock.Status); return; }
                var sw = Stopwatch.StartNew();
                int shown = 0;
                while (sw.Elapsed.TotalSeconds < 8 && shown < 30)
                {
                    double v = clock.Read();
                    if (!double.IsNaN(v))
                    {
                        Console.WriteLine(string.Format("  t={0,8:F3}s  {1}", v, clock.Status));
                        shown++;
                    }
                    else if (shown == 0 && (int)sw.Elapsed.TotalSeconds > (int)(sw.Elapsed.TotalSeconds) - 1)
                        Console.Write(".");
                    Thread.Sleep(200);
                }
                Console.WriteLine("  final: " + clock.Status);
            }
        }
    }
}
