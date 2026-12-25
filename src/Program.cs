using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace LaneReader
{
    internal static class Program
    {
        public static string SourceMode;   // "auto" | "live" | "disk"
        public static string ChartPath;
        public static bool DebugLog;
        public static bool PerfLogging;
        /// <summary>
        /// Where settings are written when the loaded file cannot be overwritten
        /// (read-only %APPDATA%, a locked file). Null when the loaded file is the only target.
        /// </summary>
        public static string FallbackSettingsPath;

        [STAThread]
        private static void Main(string[] args)
        {
            HookCecilResolver();
            DebugLog = Environment.GetEnvironmentVariable("LREADER_DEBUG") == "1";
            PerfLogging = DebugLog || Environment.GetEnvironmentVariable("LREADER_PERF") == "1";
            // Settings location, in priority order:
            //   1. an explicit /settings:<path> argument -- benchmarks and tests use it to
            //      stay isolated from the user's configuration;
            //   2. %APPDATA%\LaneReader\overlay.ini when it already exists. It is the user's
            //      real configuration, so it wins even when this process cannot write there;
            //   3. %APPDATA%\LaneReader\overlay.ini when it can be created;
            //   4. overlay.ini next to the executable (portable fallback).
            // The old code probed writability first and fell back on failure, which
            // silently swapped the whole configuration for a stale portable copy.
            string settings = null;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i].Trim();
                if (a.StartsWith("/settings:", StringComparison.OrdinalIgnoreCase))
                {
                    settings = a.Substring(10).Trim().Trim('"');
                    break;
                }
            }
            if (settings == null || settings.Length == 0)
            {
                string appData = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "LaneReader", "overlay.ini");
                string portable = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "overlay.ini");
                settings = appData;
                if (!File.Exists(appData))
                {
                    bool writable = false;
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(appData));
                        string probe = appData + ".probe";
                        File.WriteAllText(probe, ""); File.Delete(probe);
                        writable = true;
                    }
                    catch { }
                    if (!writable) settings = portable;
                }
                else
                {
                    // The real configuration is loaded even when it cannot be written, so
                    // find a place to persist changes instead of losing them silently.
                    if (!CanWrite(appData))
                    {
                        FallbackSettingsPath = portable;
                        // A fallback written by an earlier run is the newer truth only when it
                        // really is newer; otherwise the read-only file stays authoritative.
                        try
                        {
                            if (File.Exists(portable) &&
                                File.GetLastWriteTimeUtc(portable) > File.GetLastWriteTimeUtc(appData))
                            {
                                settings = portable;
                                FallbackSettingsPath = null;
                            }
                        }
                        catch { }
                    }
                }
            }

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i].Trim();
                if (string.Equals(a, "/selftest", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine("[LaneReader] Planner self-test:");
                    PlannerBridge.SelfTest();
                    return;
                }
                if (string.Equals(a, "/probe", StringComparison.OrdinalIgnoreCase))
                {
                    int pid = NextPid(args, ref i);
                    ProbeClock(pid);
                    return;
                }
                if (string.Equals(a, "/scanpath", StringComparison.OrdinalIgnoreCase))
                {
                    int pid = NextPid(args, ref i);
                    ScanPath(pid);
                    return;
                }
                if (a.StartsWith("/pid:", StringComparison.OrdinalIgnoreCase))
                {
                    int pid; if (int.TryParse(a.Substring(5), out pid)) GameFinder.ForcedPid = pid;
                    continue;
                }
                if (a.StartsWith("/source:", StringComparison.OrdinalIgnoreCase))
                {
                    string v = a.Substring(8).Trim().ToLowerInvariant();
                    if (v == "live" || v == "disk") SourceMode = v;
                    continue;
                }
                if (a.StartsWith("/chart:", StringComparison.OrdinalIgnoreCase))
                {
                    // A path with spaces arrives split across args; rejoin the tail with spaces.
                    string rest = a.Substring(7);
                    if (i + 1 < args.Length)
                    {
                        for (int j = i + 1; j < args.Length; j++)
                        {
                            string t = args[j];
                            if (t.StartsWith("/")) break;
                            rest = rest + " " + t;
                            i = j;
                        }
                    }
                    string chart = rest.Trim().Trim('"');
                    ChartPath = chart;
                    VerifyChart(chart);
                    AppendChartSetting(settings, chart);
                    continue; // fall through to launch with this chart
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new OverlayForm(settings));
        }

        /// <summary>
        /// Mono.Cecil.dll ships either next to the overlay or in a FrostBeat
        /// subfolder (dist layout). Resolve it from either place on demand so the
        /// one-click repair works in both deployments.
        /// </summary>
        private static void HookCecilResolver()
        {
            try
            {
                AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs args)
                {
                    if (args.Name == null) return null;
                    if (args.Name != "Mono.Cecil" &&
                        !args.Name.StartsWith("Mono.Cecil,", StringComparison.Ordinal))
                    {
                        return null;
                    }
                    string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                    string[] candidates = new string[]
                    {
                        Path.Combine(baseDir, "Mono.Cecil.dll"),
                        Path.Combine(baseDir, "FrostBeat", "Mono.Cecil.dll")
                    };
                    foreach (string c in candidates)
                    {
                        try
                        {
                            if (File.Exists(c)) return Assembly.LoadFrom(c);
                        }
                        catch { }
                    }
                    return null;
                };
            }
            catch { }
        }

        /// <summary>
        /// True when <paramref name="path"/> can be created or overwritten by this process.
        /// Uses a throwaway sibling file so an existing file is never touched.
        /// </summary>
        private static bool CanWrite(string path)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string probe = path + ".wprobe";
                File.WriteAllText(probe, ""); File.Delete(probe);
                return true;
            }
            catch { return false; }
        }

        private static int NextPid(string[] args, ref int i)
        {
            if (i + 1 < args.Length && !args[i + 1].StartsWith("/"))
            {
                i++;
                int pid;
                if (int.TryParse(args[i].Trim(), out pid)) return pid;
            }
            return 0;
        }

        private static void VerifyChart(string path)
        {
            Console.WriteLine("[LaneReader] chart=" + path);
            if (!File.Exists(path)) { Console.WriteLine("  FILE NOT FOUND"); return; }
            var c = new AdofaiChart();
            string err;
            if (c.Load(path, out err))
                Console.WriteLine(string.Format("  OK: {0} | {1} beats | base bpm {2}", c.Title, c.Beats.Length, c.BaseBpm));
            else Console.WriteLine("  LOAD FAILED: " + err);
        }

        private static void AppendChartSetting(string settings, string chart)
        {
            try
            {
                var lines = new System.Collections.Generic.List<string>();
                if (File.Exists(settings)) lines.AddRange(File.ReadAllLines(settings));
                bool found = false;
                for (int i = 0; i < lines.Count; i++)
                    if (lines[i].StartsWith("chartPath=")) { lines[i] = "chartPath=" + chart; found = true; }
                if (!found) lines.Add("chartPath=" + chart);
                File.WriteAllLines(settings, lines.ToArray());
            }
            catch (Exception ex) { Console.WriteLine("  settings write failed: " + ex.Message); }
        }

        private static void ProbeClock(int pid)
        {
            if (pid <= 0) pid = GameFinder.Find();
            if (pid <= 0) { Console.WriteLine("[LaneReader] game not running"); return; }
            Console.WriteLine("[LaneReader] PID=" + pid);
            using (var clock = new SongClock())
            {
                clock.Connect(pid);
                var sw = Stopwatch.StartNew();
                while (sw.Elapsed.TotalSeconds < 6)
                {
                    double v = clock.Read();
                    if (!double.IsNaN(v))
                        Console.WriteLine(string.Format("  t={0,7:F3}s  {1}", v, clock.Status));
                    System.Threading.Thread.Sleep(200);
                }
            }
        }

        private static void ScanPath(int pid)
        {
            if (pid <= 0) pid = GameFinder.Find();
            if (pid <= 0) { Console.WriteLine("[LaneReader] game not running"); return; }
            Console.WriteLine("[LaneReader] scanning PID=" + pid + " for .adofai paths...");
            var sw = Stopwatch.StartNew();
            var cands = ChartPathScanner.ScanOnce(pid, null);
            sw.Stop();
            Console.WriteLine(string.Format("  done: {0} candidates, {1:F1}s", cands.Count, sw.Elapsed.TotalSeconds));
            int shown = 0;
            foreach (string c in cands)
            {
                Console.WriteLine("  " + (File.Exists(c) ? "[EXISTS] " : "[no] ") + c);
                if (++shown >= 40) break;
            }
        }
    }
}
