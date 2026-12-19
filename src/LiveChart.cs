using System;

namespace LaneReader
{
    /// <summary>
    /// The live-chart source: reads the game's shared-memory snapshot that the FrostBeat-style
    /// read module publishes from inside the game (the same channel the 冰与火之舞 macro uses).
    /// This EXE never injects anything - it only opens the mapping read-only.
    ///
    /// On every snapshot version change (a new chart) the note list is rebuilt and re-planned;
    /// on every epoch change (a restart) the run-start gate is re-armed. The song clock is
    /// interpolated from the snapshot's own high-resolution tick while playing, and frozen
    /// otherwise, which mirrors the mod's pause/death gating.
    /// </summary>
    public sealed class LiveChart : IDisposable
    {
        private readonly MmfReader reader = new MmfReader();
        private int pid;
        private int lastVersion = -1;
        private int lastEpoch = -1;
        private int startSeq = -1;
        private double frozenSong = double.NaN;
        private long lastFindMs = 0;
        private Snapshot latest;

        // ---- smoothed song clock -------------------------------------------------
        // The game publishes (Song, Tick) once per game frame. Re-basing the on-screen
        // clock on every publish turns any jitter of that pair into a positional jump of
        // every note, which reads as stutter even when the frame pacing is perfect. The
        // overlay therefore runs its own clock at wall-clock rate and only lets the
        // published value pull it back through a slow correction.
        private double anchorSong = double.NaN;
        private long anchorQpc;
        private double anchorPitch = 1.0;
        private long lastPublishedTick = long.MinValue;
        /// <summary>A published value this far from the smooth clock is a real jump (restart, seek): re-sync at once.</summary>
        private const double ResyncSeconds = 0.12;
        /// <summary>
        /// Fraction of the remaining error corrected per published snapshot. The published
        /// song time is noisy by a frame or more, so a large gain would copy that noise onto
        /// the screen; a small gain converges on a real drift (pitch change, audio-clock
        /// slip) in well under a second while leaving the per-frame noise behind.
        /// </summary>
        private const double CorrectionGain = 0.06;
        /// <summary>
        /// Diagnostic switch: LREADER_RAWCLOCK=1 restores the old behaviour (re-base on every
        /// published snapshot) so the smoothing can be A/B measured with JitterBench.exe.
        /// </summary>
        private static readonly bool RawClock =
            Environment.GetEnvironmentVariable("LREADER_RAWCLOCK") == "1";

        public PlannerBridge.PlannerOptions Options = new PlannerBridge.PlannerOptions();

        public bool Connected;
        public bool GameWorld;
        public bool Playing;
        public bool Paused;
        public bool Error;
        public int Total;
        public int CurrentSeq;
        public int State;
        public double RawSong = double.NaN;
        public double Song = double.NaN;
        public double Pitch = 1.0;
        public string Title = "";
        public string Reason = "";
        public string PlanSummary = "";
        public Note[] Notes = new Note[0];
        public int[] Lanes = new int[0];
        public int[] Grades = new int[0];
        public string Status = "未连接";

        /// <summary>True when a level is loaded and the note list has been read from memory.</summary>
        public bool InLevel { get { return Connected && GameWorld && Total > 0; } }

        /// <summary>The locked run-start sequence gate (mod §6.9); notes with SeqId &lt;= this are skipped.</summary>
        public int StartSeq { get { return startSeq; } }

        public int Version { get { return lastVersion; } }
        public int ProcessId { get { return pid; } }

        public void Dispose() { reader.Dispose(); }

        public void Tick()
        {
            long nowMs = DateTime.UtcNow.Ticks / 10000;
            if (nowMs - lastFindMs > 1000)
            {
                lastFindMs = nowMs;
                int found = GameFinder.Find();
                if (found != pid)
                {
                    // The game was closed, restarted, or is not there yet. Re-aim the reader
                    // at the current process instead of holding a stale handle forever.
                    pid = found;
                    reader.Dispose();
                    lastVersion = -1;
                    lastEpoch = -1;
                    startSeq = -1;
                    frozenSong = double.NaN;
                    Status = found > 0 ? "已连接 PID " + found : "等待游戏…";
                }
            }
            if (pid <= 0)
            {
                Connected = false;
                GameWorld = false;
                Playing = false;
                Status = "等待游戏…";
                return;
            }

            bool busy;
            Snapshot s = reader.Read(pid, false, out busy);
            if (busy)
            {
                // A game frame may be longer than ours. Keep the last stable snapshot
                // connected and extrapolate its song clock instead of stalling the UI.
                if (latest != null) AdvanceClock();
                return;
            }
            if (s == null)
            {
                latest = null;
                Connected = false;
                GameWorld = false;
                Playing = false;
                Status = "共享内存不可用（游戏里未安装读取模块，将改用磁盘谱面+时钟扫描）";
                return;
            }

            latest = s;
            Connected = true;
            GameWorld = s.GameWorld;
            Paused = s.Paused;
            Error = s.Error;
            Total = s.Total;
            CurrentSeq = s.Current;
            State = s.GameState;
            Title = TitleText.Clean(s.Title);
            Reason = s.Reason;
            Pitch = s.Pitch;
            RawSong = s.Song;
            Grades = s.Grades ?? new int[0];

            if (s.Version != lastVersion)
            {
                lastVersion = s.Version;
                Rebuild(s);
                startSeq = -1;
                frozenSong = s.Song;
                Status = "已从游戏内存读取谱面：" + (Title.Length > 0 ? Title : "未命名");
            }
            if (s.Epoch != lastEpoch)
            {
                lastEpoch = s.Epoch;
                startSeq = -1;
                Status = "本局重新开始";
            }

            Playing = s.Playing;
            if (Playing)
            {
                if (startSeq < 0) startSeq = s.Current;
                SyncClock(s);
                AdvanceClock();
            }
            else
            {
                // Frozen while not playing (menu, paused, dead, countdown, level cleared).
                // The smooth clock is dropped so the next resume snaps to the real position
                // instead of drifting in from wherever it was before the pause.
                ResetClock();
                Song = double.IsNaN(frozenSong) ? s.Song : frozenSong;
            }

            if (Error && Reason.Length > 0) Status = Reason;
        }

        /// <summary>
        /// Re-anchors the smooth song clock from a freshly published snapshot. A new
        /// published tick means the game really advanced; the clock only moves by a
        /// fraction of the measured error, so jitter in the published (Song, Tick) pair
        /// does not move the notes on screen. A large error is a real discontinuity
        /// (restart, seek, pitch change) and re-syncs immediately.
        /// </summary>
        private void SyncClock(Snapshot s)
        {
            if (RawClock) return;
            long now = Clock.Now;
            if (s.Tick == lastPublishedTick) return;
            lastPublishedTick = s.Tick;
            double published = MmfReader.CurrentSong(s, now);
            if (double.IsNaN(anchorSong) || anchorQpc <= 0)
            {
                Anchor(published, now, s.Pitch);
                return;
            }
            double smooth = anchorSong + (double)(now - anchorQpc) / (double)Clock.Frequency * anchorPitch;
            double error = published - smooth;
            if (Math.Abs(error) > ResyncSeconds)
            {
                Anchor(published, now, s.Pitch);
                return;
            }
            anchorSong += error * CorrectionGain;
            anchorPitch = s.Pitch;
        }

        private void Anchor(double song, long now, double pitch)
        {
            anchorSong = song;
            anchorQpc = now;
            anchorPitch = pitch > 0 ? pitch : 1.0;
        }

        private void ResetClock()
        {
            anchorSong = double.NaN;
            anchorQpc = 0;
            anchorPitch = 1.0;
            lastPublishedTick = long.MinValue;
        }

        /// <summary>
        /// Advances the smoothed song clock without touching shared memory. The overlay
        /// can therefore paint at monitor cadence while polling the game snapshot at a lower,
        /// sufficient rate, and the notes move at a constant rate between publishes.
        /// </summary>
        public void AdvanceClock()
        {
            Snapshot s = latest;
            if (s == null || !Playing) return;
            long now = Clock.Now;
            if (RawClock)
            {
                Song = MmfReader.CurrentSong(s, now);
                frozenSong = Song;
                return;
            }
            if (double.IsNaN(anchorSong) || anchorQpc <= 0)
            {
                Anchor(MmfReader.CurrentSong(s, now), now, s.Pitch);
            }
            Song = anchorSong + (double)(now - anchorQpc) / (double)Clock.Frequency * anchorPitch;
            frozenSong = Song;
        }

        /// <summary>Force a re-read on the next tick (F7 / level change helper).</summary>
        public void Reset()
        {
            lastVersion = -1;
            lastEpoch = -1;
            startSeq = -1;
            frozenSong = double.NaN;
            latest = null;
            ResetClock();
            reader.Dispose();
        }

        private void Rebuild(Snapshot s)
        {
            int[] lanes;
            double bpm = 0; // the wire has no BPM; the Hand planner estimates it from the note gaps
            Notes = PlannerBridge.BuildNotes(s.Beats, out lanes, Options, bpm, out PlanSummary);
            Lanes = lanes;
            if (Environment.GetEnvironmentVariable("LREADER_DEBUG") == "1")
            {
                string pat = "";
                for (int i = 0; i < Math.Min(lanes.Length, 8); i++) pat += "DFJK"[lanes[i]];
                try
                {
                    System.IO.File.AppendAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lanereader.debug.log"),
                        DateTime.Now.ToString("HH:mm:ss.fff") + " rebuild: n=" + Notes.Length + " lanes=" + pat + " " + PlanSummary + Environment.NewLine);
                }
                catch { }
            }
        }
    }
}
