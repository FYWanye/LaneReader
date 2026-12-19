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
                catch { Dispose(); return null; }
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
                        if (attempt == 4) return lastGood;
                        continue;
                    }
                    busy = false;
                    if (view.ReadInt32(4L) != Wire.Magic || view.ReadInt32(8L) != pid) return null;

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
                        double.IsNaN(s.Song) || double.IsInfinity(s.Song)) return null;

                    int gcount = includeGrades ? view.ReadInt32(Wire.GradeOffset) : 0;
                    if (includeGrades && gcount >= 0 && gcount <= Wire.MaxEvents)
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
                        lastGood = s;
                        return s;
                    }
                    busy = true;
                    if (attempt == 4) return lastGood;
                }
            }
            catch { Dispose(); return null; }
            return lastGood;
        }

        private string Text(int at)
        {
            int len = view.ReadInt32(at);
            if (len < 0 || len > textBuffer.Length - 4) len = 0;
            view.ReadArray(at + 4, textBuffer, 0, len);
            return Encoding.UTF8.GetString(textBuffer, 0, len);
        }

        /// <summary>Live song time, interpolated with the high-resolution clock.</summary>
        public static double CurrentSong(Snapshot s, long now)
        {
            return s.Song + (double)(now - s.Tick) / (double)Clock.Frequency * s.Pitch;
        }
    }

    /// <summary>Finds the game process by name; verifies readability with OpenProcess+VM_READ.</summary>
    public static class GameFinder
    {
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool ReadProcessMemory(IntPtr h, IntPtr addr, byte[] buf, int size, out int read);

        private static readonly string[] Names = { "A Dance of Fire and Ice", "ADOFAI" };

        /// <summary>
        /// Explicit PID override (used by /pid:N for debugging, or when the process
        /// enumeration below is unavailable). 0 means "search by name".
        /// </summary>
        public static int ForcedPid;

        public static int Find()
        {
            if (ForcedPid > 0)
            {
                // Verify with OpenProcess rather than Process.GetProcessById: process
                // enumeration can be filtered in some environments, a raw handle cannot.
                IntPtr h = OpenProcess(0x0010 | 0x0400, false, ForcedPid);
                if (h != IntPtr.Zero)
                {
                    CloseHandle(h);
                    return ForcedPid;
                }
                ForcedPid = 0;
            }
            // 0x0010 = PROCESS_VM_READ, 0x0400 = PROCESS_QUERY_INFORMATION
            foreach (var name in Names)
            {
                Process[] procs = Process.GetProcessesByName(name);
                try
                {
                    foreach (var p in procs)
                    {
                        try
                        {
                            IntPtr h = OpenProcess(0x0010 | 0x0400, false, p.Id);
                            if (h == IntPtr.Zero) continue;
                            try
                            {
                                byte[] buf = new byte[2];
                                int read;
                                bool ok = ReadProcessMemory(h, p.MainModule.BaseAddress, buf, 2, out read);
                                if (ok && read == 2 && buf[0] == (byte)'M' && buf[1] == (byte)'Z') return p.Id;
                            }
                            finally { CloseHandle(h); }
                        }
                        catch { }
                        finally { p.Dispose(); }
                    }
                }
                finally
                {
                    // Also release Process objects not visited after an early successful return.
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
