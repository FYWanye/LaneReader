using System;
using System.Diagnostics;

namespace LaneReader
{
    internal static class PathProbe
    {
        private static void Main()
        {
            int pid = GameFinder.Find();
            if (pid <= 0) { Console.WriteLine("no game"); return; }
            try
            {
                var p = Process.GetProcessById(pid);
                Console.WriteLine("EXE=" + p.MainModule.FileName);
                string dir = System.IO.Path.GetDirectoryName(p.MainModule.FileName);
                Console.WriteLine("DIR=" + dir);
                // Walk up to find "Levels" or "Editor" folders near the game.
                string root = System.IO.Path.GetPathRoot(dir);
                int found = 0;
                foreach (string candidate in new[] {
                    System.IO.Path.Combine(dir, "Levels"),
                    System.IO.Path.Combine(dir, "..", "Levels"),
                    System.IO.Path.Combine(System.IO.Path.GetDirectoryName(dir) ?? dir, "Levels"),
                    System.IO.Path.Combine(root, "ADOFAI", "Levels")
                })
                {
                    string full;
                    try { full = System.IO.Path.GetFullPath(candidate); } catch { continue; }
                    if (System.IO.Directory.Exists(full))
                    {
                        Console.WriteLine("LEVELS=" + full);
                        foreach (string f in System.IO.Directory.GetFiles(full, "*.adofai", System.IO.SearchOption.AllDirectories))
                        {
                            Console.WriteLine("CHART=" + f);
                            if (++found >= 15) break;
                        }
                    }
                    if (found >= 15) break;
                }
            }
            catch (Exception ex) { Console.WriteLine("ERR=" + ex.Message); }
        }
    }
}
