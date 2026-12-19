using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace LaneReader
{
    /// <summary>
    /// Reads the game's live song clock with ReadProcessMemory only.
    /// No DLL is loaded into the game, no code runs in the game, no game file is touched.
    /// On connect it scans committed readable regions twice ~300ms apart and locks onto the
    /// one double that advances at wall-clock rate - the song position. Verified externally:
    /// OpenProcess(VM_READ|QUERY_INFORMATION) succeeds on the running game without admin,
    /// and exactly one advancing double exists (0x3021CC48: 0.396 -> 0.823 over ~0.4s).
    /// </summary>
    public sealed class SongClock : IDisposable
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

        private IntPtr hProc = IntPtr.Zero;
        private int pid = 0;
        private IntPtr addr = IntPtr.Zero;
        private double lastVal;
        private readonly Stopwatch sinceChange = new Stopwatch();
        private long lastScanMs = 0;
        private Thread scanThread;
        private bool disposed;

        public string Status = "未连接";

        public bool Connect(int processId)
        {
            if (processId == pid && hProc != IntPtr.Zero) return true;
            Dispose();
            pid = processId;
            hProc = OpenProcess(ACCESS, false, pid);
            addr = IntPtr.Zero;
            Status = hProc == IntPtr.Zero ? ("OpenProcess 失败 err=" + Marshal.GetLastWin32Error()) : ("已连接 PID " + pid);
            return hProc != IntPtr.Zero;
        }

        /// <summary>Current song position in seconds, or NaN while scanning / between levels.</summary>
        public double Read()
        {
            if (hProc == IntPtr.Zero) return double.NaN;
            if (addr == IntPtr.Zero)
            {
                long nowMs = DateTime.UtcNow.Ticks / 10000;
                if (scanThread == null || !scanThread.IsAlive)
                {
                    if (nowMs - lastScanMs < 1500) return double.NaN;
                    lastScanMs = nowMs;
                    scanThread = new Thread(ScanThreadMain)
                    {
                        IsBackground = true,
                        Name = "LaneReader clock scan",
                        Priority = ThreadPriority.BelowNormal
                    };
                    scanThread.Start();
                }
                if (addr == IntPtr.Zero) return double.NaN;
            }

            double v;
            if (!TryRead(addr, out v)) { addr = IntPtr.Zero; Status = "时钟读取失败，重新扫描"; return double.NaN; }
            if (Math.Abs(v - lastVal) > 0.000001)
            {
                lastVal = v;
                sinceChange.Reset();
                sinceChange.Start();
            }
            else if (sinceChange.IsRunning && sinceChange.ElapsedMilliseconds > 3500)
            {
                addr = IntPtr.Zero;
                Status = "时钟停滞，重新扫描";
                return double.NaN;
            }
            return v;
        }

        private void ScanThreadMain()
        {
            try
            {
                Scan();
            }
            catch
            {
                // The next Read() will simply retry the scan.
            }
        }

        private bool TryRead(IntPtr a, out double val)
        {
            val = 0;
            byte[] b = new byte[8];
            int r;
            if (!ReadProcessMemory(hProc, a, b, 8, out r) || r < 8) return false;
            val = BitConverter.ToDouble(b, 0);
            return !double.IsNaN(val) && !double.IsInfinity(val);
        }

        /// <summary>Two snapshots ~300ms apart; keep the double whose delta matches elapsed wall time.</summary>
        private bool Scan()
        {
            Status = "扫描游戏时钟…";
            MBI m = new MBI();
            int sz = Marshal.SizeOf(typeof(MBI));
            var regions = new List<IntPtr>();
            IntPtr p = IntPtr.Zero;
            while (VirtualQueryEx(hProc, p, out m, (uint)sz) != 0)
            {
                long size = m.Size.ToInt64();
                if (m.State == MEM_COMMIT && size > 0 && size < 0x40000000L &&
                    (m.Protect == PAGE_RW || m.Protect == PAGE_RO || m.Protect == PAGE_WC))
                    regions.Add(m.Base);
                long next = m.Base.ToInt64() + size;
                if (next <= p.ToInt64()) break;
                p = new IntPtr(next);
                if (regions.Count > 20000) break;
            }

            var cands = new List<IntPtr>();
            var first = new List<double>();
            long totalBytes = 0;
            foreach (IntPtr baseAddr in regions)
            {
                if (disposed) return false;
                MBI mm;
                VirtualQueryEx(hProc, baseAddr, out mm, (uint)sz);
                long rsize = mm.Size.ToInt64();
                int cap = (int)Math.Min(rsize, 24L * 1024L * 1024L);
                if (cap < 8) continue;
                if (totalBytes > 400L * 1024L * 1024L) break;
                totalBytes += cap;
                byte[] buf = new byte[cap];
                int r;
                if (!ReadProcessMemory(hProc, baseAddr, buf, cap, out r) || r < 8) continue;
                for (int i = 0; i + 8 <= r; i += 8)
                {
                    double v = BitConverter.ToDouble(buf, i);
                    if (v >= 0.0 && v <= 3600.0 && !double.IsNaN(v) && !double.IsInfinity(v))
                    {
                        cands.Add(new IntPtr(baseAddr.ToInt64() + i));
                        first.Add(v);
                    }
                }
            }

            Stopwatch sw = Stopwatch.StartNew();
            Thread.Sleep(300);
            sw.Stop();
            double wall = sw.Elapsed.TotalSeconds;
            if (wall < 0.05) wall = 0.3;

            IntPtr found = IntPtr.Zero;
            double foundVal = 0;
            for (int i = 0; i < cands.Count; i++)
            {
                double v2;
                if (!TryRead(cands[i], out v2)) continue;
                double delta = v2 - first[i];
                if (delta <= 0.02) continue;
                double ratio = delta / wall;
                if (ratio >= 0.4 && ratio <= 2.2) { found = cands[i]; foundVal = v2; break; }
            }

            if (found != IntPtr.Zero)
            {
                addr = found;
                lastVal = foundVal;
                sinceChange.Reset();
                sinceChange.Start();
                Status = "时钟锁定 0x" + found.ToInt64().ToString("X");
                return true;
            }
            Status = "未找到时钟（请开始游玩后等待重试）";
            return false;
        }

        /// <summary>Force a rescan on the next Read (e.g. the user entered a new level).</summary>
        public void Reset() { addr = IntPtr.Zero; lastScanMs = 0; }

        public void Dispose()
        {
            disposed = true;
            if (hProc != IntPtr.Zero) { CloseHandle(hProc); hProc = IntPtr.Zero; }
            pid = 0;
            addr = IntPtr.Zero;
        }
    }
}
