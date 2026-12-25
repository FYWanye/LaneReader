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
    ///
    /// Lock strategy (reworked for ADOFAI 3.4.2): the conductor object now carries several
    /// doubles that advance at wall-clock rate (dspTime, previousFrameTime,
    /// lastReportedPlayheadPosition, prev_dspTime, ...), so a blind "first advancing double"
    /// scan can lock a decoy and the overlay then scrolls at the wrong speed. Instead we scan
    /// for the conductor's field signature, all offsets relative to the discovered pair:
    ///   slot 0: a double advancing at ~1.0x wall rate (dspTime),
    ///   slot 1: a tiny double right after it that stays tiny (deltaSongPos, per-frame advance),
    ///   slot 7: 56 bytes after the pair, the first double field that follows the integer/bool
    ///           block — scrConductor._songposition_minusi, which advances at pitch x wall.
    /// No hardcoded addresses; a game update that moves the module or the fields cannot break
    /// the lock permanently — the rate-consistent multi-sample scan remains as fallback.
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
        private bool pauseLogged;
        private int scanFails;

        public string Status = "未连接";

        public bool Connect(int processId)
        {
            if (processId == pid && hProc != IntPtr.Zero) return true;
            Dispose();
            // Connect() deliberately reuses this object after Dispose() when the game PID
            // changes. Clear the flag or Scan() exits at its first cancellation check even
            // after OpenProcess succeeds.
            disposed = false;
            pid = processId;
            hProc = OpenProcess(ACCESS, false, pid);
            addr = IntPtr.Zero;
            if (hProc == IntPtr.Zero)
            {
                int err = Marshal.GetLastWin32Error();
                MemLog.Write("clock.openfail", "pid=" + pid + " err=" + err);
                Status = "OpenProcess 失败 err=" + err;
            }
            else
            {
                Status = "已连接 PID " + pid;
            }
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
                    // Back off after repeated misses so a menu doesn't trigger a full-memory
                    // sweep every couple of seconds; 1.5s first, up to 8s.
                    long gate = 1500L + 1500L * scanFails;
                    if (gate > 8000L) gate = 8000L;
                    if (nowMs - lastScanMs < gate) return double.NaN;
                    lastScanMs = nowMs;
                    scanThread = new Thread(ScanThreadMain)
                    {
                        IsBackground = true,
                        Name = "LaneReader clock scan",
                        // One short burst (~3-4 s) of heavy Compare; BelowNormal gets starved
                        // behind the game and the scan then never finishes in a busy level.
                        Priority = ThreadPriority.Normal
                    };
                    scanThread.Start();
                }
                if (addr == IntPtr.Zero) return double.NaN;
            }

            double v;
            if (!TryRead(addr, out v))
            {
                MemLog.Write("clock.readfail",
                    "addr=0x" + addr.ToInt64().ToString("X") + " err=" + Marshal.GetLastWin32Error() +
                    " — 区域已释放/游戏已退出，重新扫描");
                addr = IntPtr.Zero;
                Status = "时钟读取失败，重新扫描";
                return double.NaN;
            }
            if (double.IsNaN(v) || double.IsInfinity(v) || v < -60.0 || v > 7200.0)
            {
                MemLog.Write("clock.badvalue",
                    "addr=0x" + addr.ToInt64().ToString("X") + " v=" + v.ToString("R") +
                    " — 锁到异常值（可能不是时钟），重新扫描");
                addr = IntPtr.Zero;
                Status = "时钟值异常，重新扫描";
                return double.NaN;
            }
            if (Math.Abs(v - lastVal) > 0.000001)
            {
                lastVal = v;
                sinceChange.Reset();
                sinceChange.Start();
                pauseLogged = false;
            }
            else if (sinceChange.IsRunning && sinceChange.ElapsedMilliseconds > 3500)
            {
                // A frozen value while reads keep succeeding is a pause / level end, not a
                // dead address. Keep the lock so it resumes instantly; rescanning here would
                // risk locking a wall-clock decoy that keeps running while the song is paused.
                sinceChange.Stop();
                if (!pauseLogged)
                {
                    MemLog.Write("clock.frozen",
                        "addr=0x" + addr.ToInt64().ToString("X") + " v=" + v.ToString("R") +
                        " — 值停滞（暂停/关卡结束），保持锁定");
                    pauseLogged = true;
                }
            }
            return v;
        }

        private void ScanThreadMain()
        {
            try
            {
                Scan();
            }
            catch (Exception ex)
            {
                MemLog.Write("clock.scanerr", ex.GetType().Name + ": " + ex.Message);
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

        /// <summary>Reads 16 doubles starting at <paramref name="a"/>; false when unreadable.</summary>
        private bool TryReadWindow(IntPtr a, double[] win)
        {
            byte[] b = new byte[128];
            int r;
            if (!ReadProcessMemory(hProc, a, b, 128, out r) || r < 128) return false;
            for (int k = 0; k < 16; k++) win[k] = BitConverter.ToDouble(b, k * 8);
            return true;
        }

        /// <summary>
        /// Two full sweeps of every readable region, compared in memory (a per-candidate
        /// ReadProcessMemory call for each of the millions of doubles that merely fall in the
        /// song range would take minutes and is how the previous version could stall or lock a
        /// decoy). The signature pair locates scrConductor, then the first double field after
        /// its integer block is the song clock.
        /// </summary>
        private bool Scan()
        {
            Status = "扫描游戏时钟…";
            MBI m = new MBI();
            int sz = Marshal.SizeOf(typeof(MBI));
            var bases = new List<IntPtr>();
            IntPtr p = IntPtr.Zero;
            while (VirtualQueryEx(hProc, p, out m, (uint)sz) != 0)
            {
                long size = m.Size.ToInt64();
                if (m.State == MEM_COMMIT && size > 0 && size < 0x40000000L &&
                    (m.Protect == PAGE_RW || m.Protect == PAGE_RO || m.Protect == PAGE_WC))
                    bases.Add(m.Base);
                long next = m.Base.ToInt64() + size;
                if (next <= p.ToInt64()) break;
                p = new IntPtr(next);
                if (bases.Count > 20000) break;
            }

            // Pass A: read every region once, keep the bytes for the delta comparison.
            var bufA = new List<byte[]>();
            var baseA = new List<IntPtr>();
            long total = 0;
            int unreadable = 0;
            foreach (IntPtr b in bases)
            {
                if (disposed) return false;
                VirtualQueryEx(hProc, b, out m, (uint)sz);
                long rsize = m.Size.ToInt64();
                int cap = (int)Math.Min(rsize, 24L * 1024L * 1024L);
                if (cap < 16) continue;
                if (total + cap > 400L * 1024L * 1024L) break;
                byte[] buf = new byte[cap];
                int r;
                if (!ReadProcessMemory(hProc, b, buf, cap, out r) || r < 16)
                {
                    unreadable++;
                    continue;
                }
                total += r;
                baseA.Add(b);
                bufA.Add(buf);
            }

            Stopwatch sw = Stopwatch.StartNew();
            Thread.Sleep(300);
            sw.Stop();
            double wall1 = sw.Elapsed.TotalSeconds;
            if (wall1 < 0.05) wall1 = 0.3;

            // Pass B: re-read and compare in memory. Collect general advancing candidates
            // (fallback) and signature pairs (dspTime + deltaSongPos).
            var cands = new List<IntPtr>();
            var valsB = new List<double>();
            var deltaB = new List<double>();
            var pairs = new List<IntPtr>();
            var winB = new List<double[]>();
            var pairDeltaB = new List<double>();
            for (int ri = 0; ri < baseA.Count; ri++)
            {
                if (disposed) return false;
                byte[] a = bufA[ri];
                byte[] b = new byte[a.Length];
                int r;
                if (!ReadProcessMemory(hProc, baseA[ri], b, a.Length, out r) || r < a.Length) continue;
                for (int i = 0; i + 16 <= a.Length; i += 8)
                {
                    double va = BitConverter.ToDouble(a, i);
                    if (va >= 0.0 && va <= 3600.0)
                    {
                        double vb = BitConverter.ToDouble(b, i);
                        double d = vb - va;
                        if (d > 0.02 && d <= 4.5 * wall1)
                        {
                            cands.Add(new IntPtr(baseA[ri].ToInt64() + i));
                            valsB.Add(vb);
                            deltaB.Add(d);
                        }
                    }
                    if (va >= 0.0 && va <= 86400.0)
                    {
                        double w1a = BitConverter.ToDouble(a, i + 8);
                        if (w1a >= 0.0 && w1a <= 1.5)
                        {
                            double w0b = BitConverter.ToDouble(b, i);
                            double w1b = BitConverter.ToDouble(b, i + 8);
                            double d0 = w0b - va;
                            if (d0 >= 0.5 * wall1 && d0 <= 1.5 * wall1 &&
                                w1b >= 0.0 && w1b <= 3.0 && Math.Abs(w1b - w1a) <= 0.6)
                            {
                                double[] win = new double[16];
                                for (int k = 0; k < 16; k++) win[k] = BitConverter.ToDouble(b, i + k * 8);
                                pairs.Add(new IntPtr(baseA[ri].ToInt64() + i));
                                winB.Add(win);
                                pairDeltaB.Add(d0);
                            }
                        }
                    }
                }
                bufA[ri] = null; // release pass A as we go
            }
            bufA = null;

            sw = Stopwatch.StartNew();
            Thread.Sleep(300);
            sw.Stop();
            double wall2 = sw.Elapsed.TotalSeconds;
            if (wall2 < 0.05) wall2 = 0.3;
            MemLog.Write("clock.scan1",
                "pid=" + pid + " regions=" + bases.Count + " bytes=" + total + " unreadable=" + unreadable +
                " cands=" + cands.Count + " pairs=" + pairs.Count);

            // Signature pass: for each surviving pair, slot 7 (pair + 56) is the first double
            // field after the integer/bool block — the song clock. Lock only when it actually
            // advances (during countdown / menus it stays frozen and we report "not found"
            // instead of grabbing the wall-clock fields that follow it).
            for (int i = 0; i < pairs.Count; i++)
            {
                if (disposed) return false;
                double[] win = new double[16];
                if (!TryReadWindow(pairs[i], win)) continue;
                double d0 = win[0] - winB[i][0];
                if (d0 < 0.5 * wall2 || d0 > 1.5 * wall2 ||
                    Math.Abs(d0 - pairDeltaB[i]) > 0.35 * Math.Max(pairDeltaB[i], 0.0001)) continue;
                if (win[1] < 0.0 || win[1] > 3.5 || Math.Abs(win[1] - winB[i][1]) > 0.6) continue;

                double vB = winB[i][7];
                double vC = win[7];
                if (double.IsNaN(vC) || double.IsInfinity(vC) || vC < -60.0 || vC > 7200.0) continue;
                double dd = vC - vB;
                if (dd > 0.02 && dd <= 4.5 * wall2)
                {
                    addr = new IntPtr(pairs[i].ToInt64() + 56);
                    lastVal = vC;
                    sinceChange.Reset();
                    sinceChange.Start();
                    scanFails = 0;
                    Status = "时钟锁定(特征) 0x" + addr.ToInt64().ToString("X");
                    MemLog.Write("clock.lock",
                        "signature pid=" + pid + " pair=0x" + pairs[i].ToInt64().ToString("X") +
                        " slot=7 addr=0x" + addr.ToInt64().ToString("X") +
                        " v=" + vC.ToString("R") + " rate=" + (dd / wall2).ToString("F3") +
                        " pairRate=" + (d0 / wall2).ToString("F3"));
                    return true;
                }
            }

            // Fallback: rate-consistent candidates from the general scan. Prefer a rate that
            // differs from exactly 1.0 (the song clock runs at pitch x wall while every
            // wall-clock decoy runs at exactly 1.0); exclude dense arrays of advancing doubles
            // (timer tables) and values beyond a plausible song length.
            var finals = new List<IntPtr>();
            var finalVals = new List<double>();
            var finalRates = new List<double>();
            for (int i = 0; i < cands.Count; i++)
            {
                double vC;
                if (!TryRead(cands[i], out vC)) continue;
                double d2 = vC - valsB[i];
                if (d2 <= 0.02 || d2 > 4.5 * wall2) continue;
                if (Math.Abs(d2 - deltaB[i]) > 0.35 * Math.Max(deltaB[i], 0.0001)) continue;
                if (vC < -60.0 || vC > 1200.0) continue;
                double rate = (deltaB[i] + d2) / (wall1 + wall2);
                if (rate < 0.85 || rate > 2.2) continue;
                finals.Add(cands[i]);
                finalVals.Add(vC);
                finalRates.Add(rate);
            }
            // Drop candidates that are part of a dense run of advancing doubles (timer arrays).
            var dense = new bool[finals.Count];
            for (int i = 0; i < finals.Count; i++)
            {
                int close = 0;
                for (int j = 0; j < finals.Count; j++)
                {
                    if (i == j) continue;
                    long gap = Math.Abs(finals[j].ToInt64() - finals[i].ToInt64());
                    if (gap <= 40 && Math.Abs(finalRates[j] - finalRates[i]) <= 0.05) close++;
                }
                dense[i] = close >= 5;
            }

            IntPtr found = IntPtr.Zero;
            double foundVal = 0;
            double foundRate = 0;
            string how = "";
            for (int i = 0; i < finals.Count; i++)
            {
                if (dense[i]) continue;
                if (Math.Abs(finalRates[i] - 1.0) > 0.03)
                {
                    found = finals[i];
                    foundVal = finalVals[i];
                    foundRate = finalRates[i];
                    how = "rate-offset";
                    break;
                }
            }
            if (found == IntPtr.Zero)
            {
                for (int i = 0; i < finals.Count; i++)
                {
                    if (dense[i]) continue;
                    found = finals[i];
                    foundVal = finalVals[i];
                    foundRate = finalRates[i];
                    how = "first";
                    break;
                }
            }

            MemLog.Write("clock.scan2",
                "pid=" + pid + " finals=" + finals.Count + " pairsC=" + pairs.Count);
            if (found != IntPtr.Zero)
            {
                addr = found;
                lastVal = foundVal;
                sinceChange.Reset();
                sinceChange.Start();
                scanFails = 0;
                Status = "时钟锁定 0x" + found.ToInt64().ToString("X");
                MemLog.Write("clock.lock",
                    "fallback(" + how + ") pid=" + pid + " addr=0x" + found.ToInt64().ToString("X") +
                    " v=" + foundVal.ToString("R") + " rate=" + foundRate.ToString("F3") +
                    " — 特征扫描未命中，用速率扫描兜底");
                return true;
            }
            MemLog.Write("clock.nolock",
                "pid=" + pid + " cands=" + cands.Count + " finals=" + finals.Count +
                " pairs=" + pairs.Count + " wall1=" + wall1.ToString("F3") + " wall2=" + wall2.ToString("F3") +
                " — 未找到时钟（请开始游玩后等待重试）");
            scanFails++;
            Status = "未找到时钟（请开始游玩后等待重试）";
            return false;
        }

        /// <summary>Force a rescan on the next Read (e.g. the user entered a new level).</summary>
        public void Reset()
        {
            addr = IntPtr.Zero;
            lastScanMs = 0;
            pauseLogged = false;
            scanFails = 0;
        }

        public void Dispose()
        {
            disposed = true;
            if (hProc != IntPtr.Zero) { CloseHandle(hProc); hProc = IntPtr.Zero; }
            pid = 0;
            addr = IntPtr.Zero;
        }
    }
}
