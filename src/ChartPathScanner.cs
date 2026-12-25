using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace LaneReader
{
    /// <summary>
    /// Fallback chart locator, zero injection: scans the game's committed readable memory for
    /// UTF-8 / UTF-16 path strings ending in ".adofai" (the game keeps the level file path it
    /// loaded). Used only when the shared-memory channel is unavailable, to auto-detect the
    /// level currently being played. Runs on a background thread; results are picked up and
    /// validated (File.Exists) by the overlay.
    /// </summary>
    public sealed class ChartPathScanner
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadProcessMemory(IntPtr h, IntPtr addr, byte[] buf, int size, out int read);
        [DllImport("kernel32.dll")]
        private static extern int VirtualQueryEx(IntPtr h, IntPtr addr, out MBI m, uint len);

        [StructLayout(LayoutKind.Sequential)]
        private struct MBI
        {
            public IntPtr Base, AllocBase;
            public uint AllocProt, Part;
            public IntPtr Size;
            public uint State, Protect, LType;
        }

        private const uint MEM_COMMIT = 0x1000;
        private const uint PAGE_RW = 0x04, PAGE_RO = 0x02, PAGE_WC = 0x08;
        private const uint ACCESS = 0x0010 | 0x0400; // PROCESS_VM_READ | PROCESS_QUERY_INFORMATION

        private Thread thread;
        private volatile bool cancel;
        private readonly object gate = new object();
        private readonly List<string> results = new List<string>();

        public string Status = "未扫描";
        public bool Running { get { return thread != null && thread.IsAlive; } }

        /// <summary>Set when a scan finishes; the consumer clears it after picking candidates.</summary>
        public volatile bool Dirty;

        public IList<string> Candidates
        {
            get { lock (gate) return new List<string>(results); }
        }

        public void Begin(int pid)
        {
            if (pid <= 0 || Running) return;
            cancel = false;
            Dirty = false;
            thread = new Thread(() => ScanThread(pid))
            {
                IsBackground = true,
                Name = "LaneReader path scan",
                Priority = ThreadPriority.BelowNormal
            };
            thread.Start();
        }

        public void Clear()
        {
            cancel = true;
            lock (gate) { results.Clear(); }
            Status = "未扫描";
        }

        private void ScanThread(int pid)
        {
            try
            {
                var found = ScanOnce(pid, () => cancel);
                lock (gate)
                {
                    results.Clear();
                    results.AddRange(found);
                }
                Dirty = true;
                Status = string.Format("内存扫描完成，候选 {0} 个", found.Count);
            }
            finally
            {
                if (cancel) Status = "扫描已取消";
            }
        }

        /// <summary>Synchronous one-shot scan, returns unique candidate strings.</summary>
        public static List<string> ScanOnce(int pid, Func<bool> shouldCancel)
        {
            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (shouldCancel == null) shouldCancel = () => false;
            IntPtr h = OpenProcess(ACCESS, false, pid);
            if (h == IntPtr.Zero)
            {
                MemLog.Write("path.openfail", "pid=" + pid + " err=" + Marshal.GetLastWin32Error());
                return new List<string>(found);
            }
            try
            {
                MBI m = new MBI();
                int sz = Marshal.SizeOf(typeof(MBI));
                IntPtr p = IntPtr.Zero;
                long scannedBytes = 0;
                int unreadable = 0;
                int hitLogs = 0;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (!shouldCancel() && VirtualQueryEx(h, p, out m, (uint)sz) != 0)
                {
                    long size = m.Size.ToInt64();
                    if (m.State == MEM_COMMIT && size > 0 && size < 0x40000000L &&
                        (m.Protect == PAGE_RW || m.Protect == PAGE_RO || m.Protect == PAGE_WC) &&
                        scannedBytes < 400L * 1024L * 1024L)
                    {
                        int cap = (int)Math.Min(size, 160L * 1024L * 1024L);
                        byte[] buf = new byte[cap];
                        int r;
                        if (ReadProcessMemory(h, m.Base, buf, cap, out r) && r > 8)
                        {
                            scannedBytes += r;
                            Collect(Encoding.Unicode.GetString(buf, 0, r), found, shouldCancel);
                            Collect(Encoding.ASCII.GetString(buf, 0, r), found, shouldCancel);
                            // Log the raw bytes around the first few ".adofai" hits so a
                            // garbled candidate can be reproduced without a debugger.
                            for (int i = 0; i + 7 <= r && hitLogs < 16; i++)
                            {
                                if (buf[i] == (byte)'.' && buf[i + 1] == (byte)'a' &&
                                    (buf[i + 2] == (byte)'d' || buf[i + 2] == (byte)'D') &&
                                    (buf[i + 3] == (byte)'o' || buf[i + 3] == (byte)'O') &&
                                    (buf[i + 4] == (byte)'f' || buf[i + 4] == (byte)'F') &&
                                    (buf[i + 5] == (byte)'a' || buf[i + 5] == (byte)'A') &&
                                    (buf[i + 6] == (byte)'i' || buf[i + 6] == (byte)'I'))
                                {
                                    int from = Math.Max(0, i - 24);
                                    int cnt = Math.Min(r - from, 96);
                                    MemLog.Write("path.hit" + hitLogs,
                                        "pid=" + pid + " region=0x" + m.Base.ToInt64().ToString("X") +
                                        " off=0x" + (m.Base.ToInt64() + i).ToString("X") +
                                        " raw=" + MemLog.Hex(buf, from, cnt));
                                    hitLogs++;
                                    if (hitLogs >= 16) break;
                                }
                            }
                        }
                        else
                        {
                            unreadable++;
                            if (unreadable == 1)
                                MemLog.Write("path.unread",
                                    "pid=" + pid + " region=0x" + m.Base.ToInt64().ToString("X") +
                                    " size=" + cap + " err=" + Marshal.GetLastWin32Error());
                        }
                    }
                    long next = m.Base.ToInt64() + size;
                    if (next <= p.ToInt64()) break;
                    p = new IntPtr(next);
                }
                sw.Stop();
                MemLog.Write("path.scan",
                    "pid=" + pid + " bytes=" + scannedBytes + " unreadable=" + unreadable +
                    " candidates=" + found.Count + " time=" + sw.Elapsed.TotalSeconds.ToString("F1") + "s");
            }
            finally
            {
                CloseHandle(h);
            }
            return new List<string>(found);
        }

        private static void Collect(string s, HashSet<string> found, Func<bool> shouldCancel)
        {
            if (found.Count > 300) return;
            int idx = 0;
            while (!shouldCancel() && (idx = s.IndexOf(".adofai", idx, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                int end = idx + 7;
                int st = idx;
                while (st > 0 && st > idx - 520 && s[st - 1] != '\0' && s[st - 1] != '\r' &&
                       s[st - 1] != '\n' && s[st - 1] != '\t' && s[st - 1] != '"')
                    st--;
                // A real level path ENDS at ".adofai". Cut the fragment at the first control
                // character after the match so trailing heap noise is never part of the
                // candidate; this is what turned raw binary into garbled paths.
                int trimEnd = end;
                while (trimEnd < s.Length && trimEnd < end + 64 && s[trimEnd] >= ' ') trimEnd++;
                string frag = s.Substring(st, Math.Min(trimEnd - st, 600));
                frag = frag.Trim();
                if (frag.Length > 4 && frag.EndsWith(".adofai", StringComparison.OrdinalIgnoreCase) &&
                    !frag.StartsWith("http", StringComparison.OrdinalIgnoreCase) &&
                    HasNoControlChars(frag) &&
                    (frag.Contains(":") || frag.Contains("\\") || frag.Contains("/")))
                    found.Add(frag);
                idx = end;
                if (found.Count > 300) return;
            }
        }

        private static bool HasNoControlChars(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c < ' ' || c == '\uFFFD') return false;
            }
            return true;
        }
    }
}
