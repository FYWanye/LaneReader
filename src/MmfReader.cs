using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;

namespace LaneReader
{
    // ---------------------------------------------------------------------------
    // Wire constants — copied verbatim from FrostBeat.Bridge (FrostBeat.Bridge.decompiled.cs).
    // The bridge lives inside the game; this EXE only OPENS the mapping for READ.
    // Nothing is written, nothing is injected, no DLL is loaded into the game.
    // ---------------------------------------------------------------------------
    public static class Wire
    {
        public const int Magic = 1178751538;
        public const int DataOffset = 1024;
        public const int EventSize = 24;
        public const int MaxEvents = 87338;
        /// <summary>Judgement stream: int count, then int grade[seqID] per floor.</summary>
        public const int GradeOffset = 3145728; // 0x300000
        public static string Name(int pid) { return "Local\\FrostBeat.ReadOnly." + pid; }
    }

    public sealed class Beat
    {
        public double Time;   // song-clock seconds
        public int Seq;
        public int Kind;      // 0 tap, 1 hold head, 2 hold end
    }

    public sealed class Snapshot
    {
        public int Pid;
        public int Flags;
        public int Epoch;
        public int Version;
        public int Current;
        public int Total;
        public int GameState;
        public long Tick;
        public double Song;
        public double Pitch = 1.0;
        public string Title = "";
        public string Reason = "";
        public Beat[] Beats = new Beat[0];
        public int[] Grades = new int[0];
        public long LocalTick;     // QueryPerformanceCounter at read time

        public bool Playing { get { return (Flags & 1) != 0; } }
        public bool Paused { get { return (Flags & 2) != 0; } }
        public bool Focused { get { return (Flags & 4) != 0; } }
        public bool GameWorld { get { return (Flags & 16) != 0; } }
        public bool Error { get { return (Flags & 8) != 0; } }
    }

    public static class Clock
    {
        // Stopwatch keeps the timestamp and frequency in the same clock domain on every
        // framework/Windows fallback path; mixing DateTime ticks with QPC frequency is invalid.
        public static readonly long Frequency = Stopwatch.Frequency;
        public static long Now { get { return Stopwatch.GetTimestamp(); } }
    }

    /// <summary>
    /// Append-only diagnostics shared by the memory-reading modules (shared memory,
    /// ReadProcessMemory clock scan, path scan). Writes to "lanereader.mem.log" next to the
    /// running EXE, or to the file named by the LREADER_MEMLOG environment variable.
    /// Identical messages are rate-limited (one line per 5 s per key) so a game that stays
    /// broken cannot flood the disk. Never throws.
    /// </summary>
    internal static class MemLog
    {
        private static readonly object Gate = new object();
        private static string LastKey;
        private static long LastTick;
        private static readonly string PathOverride =
            Environment.GetEnvironmentVariable("LREADER_MEMLOG");

        public static void Write(string key, string text)
        {
            try
            {
                lock (Gate)
                {
                    long now = DateTime.UtcNow.Ticks;
                    if (key == LastKey && now - LastTick < TimeSpan.TicksPerSecond * 5) return;
                    LastKey = key;
                    LastTick = now;
                    string file = PathOverride;
                    if (string.IsNullOrEmpty(file))
                        file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lanereader.mem.log");
                    File.AppendAllText(file,
                        DateTime.Now.ToString("HH:mm:ss.fff") + " [" + key + "] " + text + Environment.NewLine);
                }
            }
            catch { }
        }

        public static string Hex(byte[] b, int offset, int count)
        {
            if (b == null) return "<null>";
            int end = Math.Min(offset + count, b.Length);
            if (end <= offset) return "";
            var sb = new StringBuilder((end - offset) * 3);
            for (int i = offset; i < end; i++) sb.Append(b[i].ToString("X2")).Append(' ');
            return sb.ToString();
        }
    }

    /// <summary>Reads FrostBeat's MMF write-only-by-game, read-only-here. No injection.</summary>
    public sealed class MmfReader : IDisposable
    {
        private MemoryMappedFile map;
        private MemoryMappedViewAccessor view;
        private int pid;
        private int lastVersion = -1;
        private Beat[] beats = new Beat[0];
        private int[] grades = new int[0];
        private Snapshot lastGood;
        private readonly byte[] textBuffer = new byte[448];
        private int textReadCount;

        public void Dispose()
        {
            if (view != null) { view.Dispose(); view = null; }
            if (map != null) { map.Dispose(); map = null; }
            lastGood = null;
            lastVersion = -1;
            textReadCount = 0;
        }

        public Snapshot Read(int processId)
        {
            return Read(processId, true);
        }

        /// <summary>
        /// Reads one consistent snapshot. The overlay does not render the judgement stream,
        /// so it can skip copying up to thousands of grade integers on every timer tick.
        /// </summary>
        public Snapshot Read(int processId, bool includeGrades)
        {
            bool busy;
            return Read(processId, includeGrades, out busy);
        }

        public Snapshot Read(int processId, bool includeGrades, out bool busy)
        {
            busy = false;
            if (processId <= 0) return null;
            if (pid != processId) { Dispose(); pid = processId; lastVersion = -1; }
            if (map == null)
            {
                try
                {
                    map = MemoryMappedFile.OpenExisting(Wire.Name(pid), MemoryMappedFileRights.Read);
                    view = map.CreateViewAccessor(0L, 0L, MemoryMappedFileAccess.Read);
                }
                catch (Exception ex)
                {
                    MemLog.Write("mmf.open",
                        "pid=" + pid + " name=" + Wire.Name(pid) + " " + ex.GetType().Name + ": " + ex.Message +
                        " — 游戏内读取模块未安装/未运行（游戏更新后需重装 FrostBeat 桥）");
                    Dispose();
                    return null;
                }
            }
            try
            {
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    int seq0 = view.ReadInt32(0L);
                    if ((seq0 & 1) != 0)
                    {
                        // The game can stay mid-update for a whole frame. Never sleep on the
                        // UI render path: reuse the previous snapshot and let its QPC clock
                        // advance until the next frame becomes stable.
                        busy = true;
                        // Keep the previous stable object and its Beat array intact. A game
                        // that stays mid-update is busy, not disconnected.
                        if (attempt == 4)
                        {
                            MemLog.Write("mmf.busy",
                                "pid=" + pid + " seq 卡在更新中 seq=0x" + seq0.ToString("X") +
                                " head=" + HexAt(0, 16) + " — 桥活着但一直没写完？");
                            return lastGood;
                        }
                        continue;
                    }
                    busy = false;
                    int magic = view.ReadInt32(4L);
                    int mapPid = view.ReadInt32(8L);
                    if (magic != Wire.Magic || mapPid != pid)
                    {
                        MemLog.Write("mmf.magic",
                            "pid=" + pid + " magic=" + magic + " (期望 " + Wire.Magic + ") mapPid=" + mapPid +
                            " seq=0x" + seq0.ToString("X") + " head=" + HexAt(0, 32) + " — 桥版本/布局不匹配");
                        return null;
                    }

                    Snapshot s = new Snapshot();
                    s.Pid = pid;
                    s.Flags = view.ReadInt32(12L);
                    s.Epoch = view.ReadInt32(16L);
                    s.Version = view.ReadInt32(20L);
                    s.Current = view.ReadInt32(24L);
                    s.Total = view.ReadInt32(28L);
                    s.Tick = view.ReadInt64(32L);
                    s.Song = view.ReadDouble(40L);
                    s.Pitch = view.ReadDouble(48L);
                    s.GameState = view.ReadInt32(60L);
                    s.LocalTick = Clock.Now;

                    int count = view.ReadInt32(56L);
                    if (count < 0 || count > Wire.MaxEvents || s.Pitch <= 0.0 ||
                        double.IsNaN(s.Song) || double.IsInfinity(s.Song))
                    {
                        MemLog.Write("mmf.invalid",
                            "pid=" + pid + " count=" + count + " song=" + s.Song.ToString("R") +
                            " pitch=" + s.Pitch.ToString("R") + " version=" + s.Version +
                            " flags=0x" + s.Flags.ToString("X") +
                            " songHex=" + HexAt(40, 16) + " pitchHex=" + HexAt(48, 16) + " — 数值非法，快照丢弃");
                        return null;
                    }

                    // The original FrostBeat bridge maps only 2 MB and has no judgement
                    // region at all; the fixed bridge maps 8 MB. Treat a missing region as
                    // "no judgements" instead of failing the whole snapshot.
                    int gcount = 0;
                    if (includeGrades)
                    {
                        long need = (long)Wire.GradeOffset + 4L;
                        if (view.Capacity >= need + 4L)
                        {
                            gcount = view.ReadInt32(Wire.GradeOffset);
                            long full = need + (long)gcount * 4L;
                            if (gcount < 0 || gcount > Wire.MaxEvents || view.Capacity < full)
                            {
                                MemLog.Write("mmf.grade",
                                    "pid=" + pid + " cap=" + view.Capacity + " gcount=" + gcount +
                                    " need=" + full + " — 判定区布局不符（旧版 2MB 桥？），本次跳过判定");
                                gcount = 0;
                            }
                        }
                        else
                        {
                            MemLog.Write("mmf.grade",
                                "pid=" + pid + " cap=" + view.Capacity + " need=" + need +
                                " — 映射容量不足，判定区跳过（旧版 2MB 桥）");
                        }
                    }
                    if (gcount > 0)
                    {
                        int[] garr = grades;
                        if (garr == null || garr.Length != gcount)
                        {
                            garr = new int[gcount];
                            grades = garr;
                        }
                        for (int i = 0; i < gcount; i++)
                            garr[i] = view.ReadInt32(Wire.GradeOffset + 4 + i * 4);
                        s.Grades = garr;
                    }

                    bool newVersion = s.Version != lastVersion;
                    if (lastGood == null || newVersion || ++textReadCount >= 30)
                    {
                        s.Title = Text(64);
                        s.Reason = Text(512);
                        textReadCount = 0;
                    }
                    else
                    {
                        s.Title = lastGood.Title;
                        s.Reason = lastGood.Reason;
                    }

                    Beat[] arr = beats;
                    if (s.Version != lastVersion)
                    {
                        arr = new Beat[count];
                        for (int i = 0; i < count; i++)
                        {
                            long at = Wire.DataOffset + i * Wire.EventSize;
                            arr[i] = new Beat
                            {
                                Time = view.ReadDouble(at),
                                Seq = view.ReadInt32(at + 8),
                                Kind = view.ReadInt32(at + 12)
                            };
                        }
                    }
                    if (view.ReadInt32(0L) == seq0)                // stable snapshot
                    {
                        lastVersion = s.Version;
                        beats = arr;
                        s.Beats = arr;
                        if (lastGood == null)
                            MemLog.Write("mmf.ok",
                                "pid=" + pid + " 共享内存可用 version=" + s.Version + " count=" + count +
                                " song=" + s.Song.ToString("R") + " pitch=" + s.Pitch.ToString("R") +
                                " flags=0x" + s.Flags.ToString("X") + " state=" + s.GameState);
                        lastGood = s;
                        return s;
                    }
                    busy = true;
                    if (attempt == 4) return lastGood;
                }
            }
            catch (Exception ex)
            {
                MemLog.Write("mmf.read",
                    "pid=" + pid + " " + ex.GetType().Name + ": " + ex.Message +
                    " — 映射布局/容量不匹配，读取中止");
                Dispose();
                return null;
            }
            return lastGood;
        }

        /// <summary>Raw bytes at <paramref name="at"/> as a hex string, for failure logs.</summary>
        private string HexAt(long at, int n)
        {
            try
            {
                byte[] b = new byte[n];
                view.ReadArray(at, b, 0, n);
                return MemLog.Hex(b, 0, n);
            }
            catch { return "<unreadable>"; }
        }

        private string Text(int at)
        {
            int len = view.ReadInt32(at);
            if (len < 0 || len > textBuffer.Length - 4) len = 0;
            view.ReadArray(at + 4, textBuffer, 0, len);
            string s = Encoding.UTF8.GetString(textBuffer, 0, len);
            // A mismatched bridge layout shows up as control characters / U+FFFD here.
            // Clean the string and log the raw bytes once so the layout drift is visible.
            bool cleaned = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c < ' ' || c == '\uFFFD')
                {
                    s = s.Substring(0, i) + "?" + s.Substring(i + 1);
                    cleaned = true;
                }
            }
            if (cleaned)
                MemLog.Write("mmf.text",
                    "at=" + at + " len=" + len + " raw=" + MemLog.Hex(textBuffer, 0, Math.Min(len, 48)) +
                    " — 文本含控制字符/非法 UTF-8，已清洗: " + s);
            return s;
        }

        /// <summary>Live song time, interpolated with the high-resolution clock.</summary>
        public static double CurrentSong(Snapshot s, long now)
        {
            return s.Song + (double)(now - s.Tick) / (double)Clock.Frequency * s.Pitch;
        }
    }

    /// <summary>Finds the game process by name; only the PID is needed (the MMF name).</summary>
    public static class GameFinder
    {
        private static readonly string[] Names = { "A Dance of Fire and Ice", "ADOFAI" };

        /// <summary>
        /// Explicit PID override (used by /pid:N for debugging, or when the process
        /// enumeration below is unavailable). 0 means "search by name".
        /// </summary>
        public static int ForcedPid;

        public static int Find()
        {
            if (ForcedPid > 0) return ForcedPid;
            // Only the PID is needed: the shared-memory mapping is "Local\FrostBeat.ReadOnly.<pid>".
            // Do NOT gate on OpenProcess — AV/HIPS (e.g. 360 HipsDaemon) or an elevated game
            // makes OpenProcess fail even though the game and its MMF stay fully reachable.
            // (This also sidesteps Process.MainModule throwing across the x86/x64 boundary.)
            foreach (var name in Names)
            {
                Process[] procs = Process.GetProcessesByName(name);
                try
                {
                    foreach (var p in procs) return p.Id;
                }
                finally
                {
                    foreach (var p in procs) p.Dispose();
                }
            }
            return 0;
        }

        /// <summary>Sets the override PID once and runs the search immediately.</summary>
        public static int Find(int forcedPid)
        {
            ForcedPid = forcedPid;
            return Find();
        }
    }
}
