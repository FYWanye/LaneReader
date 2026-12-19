using System;
using System.Collections.Generic;

namespace LaneReader
{
    /// <summary>Turns FrostBeat beats into Notes and assigns DFJK lanes with a LaneReader planner.</summary>
    public static class PlannerBridge
    {
        public enum PlannerKind { Fingering, TimeReset, Hand }

        public static readonly string[] PlannerNames = { "轮指/交替 (Fingering)", "单手重置 (TimeReset)", "分手 (Hand)" };

        /// <summary>Everything the planners need, kept together so the overlay stores one knob set.</summary>
        public sealed class PlannerOptions
        {
            public PlannerKind Kind = PlannerKind.TimeReset;
            public double ResetMs = 165.0;
            public double RollWindowMs = 180.0;
            public double MergeMs = 50.0;
            public double MaxHardResistBpm = 840.0;
            public bool OuterRoll = true;
        }

        /// <summary>
        /// Builds the unified note list (with real hold spans) from beats, runs the chosen
        /// planner, then the double-press merge (the mod's own order: plan first, merge after).
        /// Beat.Kind follows FrostBeat's wire: 0 tap, 1 hold head, 2 hold release.
        /// </summary>
        public static Note[] BuildNotes(Beat[] beats, out int[] lanes, PlannerOptions opt, double levelBpm, out string summary)
        {
            lanes = new int[0];
            summary = "";
            if (beats == null || beats.Length == 0) return new Note[0];
            if (opt == null) opt = new PlannerOptions();

            int n = beats.Length;
            Note[] notes = new Note[n];
            for (int i = 0; i < n; i++)
            {
                notes[i].HitTime = beats[i].Time;
                notes[i].SeqId = beats[i].Seq;
                notes[i].Lane = 1;
                notes[i].HoldSeconds = -1;
                notes[i].HoldBeats = -1;
                notes[i].GridAngle = double.NaN;
                if (beats[i].Kind == 1)
                {
                    // The hold bar spans to the next beat (the release is the next event).
                    double gap = (i + 1 < n) ? beats[i + 1].Time - beats[i].Time : 0.0;
                    if (double.IsNaN(gap) || double.IsInfinity(gap) || gap <= 0.0) gap = 0.3;
                    notes[i].HoldSeconds = gap;
                    notes[i].HoldBeats = 1.0;
                }
            }

            switch (opt.Kind)
            {
                case PlannerKind.Fingering:
                {
                    FingeringPlanner.Result r = FingeringPlanner.Assign(notes, opt.RollWindowMs);
                    summary = string.Format("轮指 {0} / 轻点 {1} / 窗口 {2:F0}ms", r.Rolls, r.Taps, r.WindowMs);
                    break;
                }
                case PlannerKind.TimeReset:
                {
                    TimeResetPlanner.Result r = TimeResetPlanner.Assign(notes, opt.ResetMs, opt.OuterRoll, true);
                    summary = r.Summary;
                    break;
                }
                case PlannerKind.Hand:
                {
                    double bpm = levelBpm > 0 ? levelBpm : EstimateBpm(notes);
                    if (bpm <= 0) bpm = 180.0;
                    HandPlan p = HandPlanner.Assign(CollectTimes(notes), bpm,
                        opt.MaxHardResistBpm, 2, opt.OuterRoll, CollectHoldHeads(beats));
                    for (int i = 0; i < n && i < p.Lanes.Length; i++) notes[i].Lane = p.Lanes[i];
                    summary = string.Format("分手 baseBpm={0:F0} {1}", bpm, p.Summary);
                    break;
                }
            }

            // A hold release is the same key the head is held on, for every planner alike.
            int lastHead = -1;
            for (int i = 0; i < n; i++)
            {
                if (beats[i].Kind == 1) lastHead = i;
                else if (beats[i].Kind == 2 && lastHead >= 0) notes[i].Lane = notes[lastHead].Lane;
            }

            int merged = DoublePressMerge.Apply(notes, opt.MergeMs, true);
            if (merged > 0) summary += string.Format(", 双押合并 {0}", merged);

            lanes = new int[n];
            for (int i = 0; i < n; i++) lanes[i] = notes[i].Lane;
            return notes;
        }

        /// <summary>Build notes from beats, assign lanes, return the resulting lane-per-beat array.</summary>
        public static int[] Assign(Beat[] beats, PlannerKind kind, double levelBpm, out string summary)
        {
            int[] lanes;
            BuildNotes(beats, out lanes, new PlannerOptions { Kind = kind, MergeMs = 0 }, levelBpm, out summary);
            return lanes;
        }

        /// <summary>
        /// A beat length guessed from the chart's own note spacing, ported from the mod's
        /// ChartReader.EstimatedBeatSeconds: the most common gap is doubled until it lands
        /// where a musical beat lives (250ms..1s). Returns BPM, or 0 when unknown.
        /// </summary>
        private static double EstimateBpm(Note[] notes)
        {
            if (notes.Length < 8) return 0.0;
            var buckets = new Dictionary<long, int>();
            for (int i = 0; i + 1 < notes.Length; i++)
            {
                double gap = notes[i + 1].HitTime - notes[i].HitTime;
                if (gap <= 0.0005) continue;
                long bucket = (long)Math.Round(gap * 200.0) * 5;
                int seen;
                buckets.TryGetValue(bucket, out seen);
                buckets[bucket] = seen + 1;
            }
            if (buckets.Count == 0) return 0.0;
            long common = 0;
            int best = -1;
            foreach (KeyValuePair<long, int> kv in buckets)
            {
                if (kv.Value > best) { best = kv.Value; common = kv.Key; }
            }
            double beat = common / 1000.0;
            while (beat > 0.0001 && beat < 0.25) beat *= 2.0;
            while (beat > 1.0) beat /= 2.0;
            return beat > 0.0001 ? 60.0 / beat : 0.0;
        }

        private static IList<double> CollectTimes(Note[] notes)
        {
            List<double> t = new List<double>(notes.Length);
            for (int i = 0; i < notes.Length; i++) t.Add(notes[i].HitTime);
            return t;
        }

        private static int[] CollectHoldHeads(Beat[] beats)
        {
            // -1 for ordinary press; index of the head for a release.
            int[] heads = new int[beats.Length];
            int lastHead = -1;
            for (int i = 0; i < beats.Length; i++)
            {
                heads[i] = -1;
                if (beats[i].Kind == 1) lastHead = i;         // hold head
                else if (beats[i].Kind == 2 && lastHead >= 0) // hold end/release
                {
                    heads[i] = lastHead;
                    lastHead = -1;
                }
            }
            return heads;
        }

        /// <summary>Offline self-test: a synthetic chart with known rolls; prints lane patterns.</summary>
        public static void SelfTest()
        {
            Beat[] beats = new Beat[12];
            double t = 1.0;
            for (int i = 0; i < beats.Length; i++)
            {
                beats[i] = new Beat { Time = t, Seq = i, Kind = 0 };
                t += (i % 3 == 2) ? 0.40 : 0.12;   // fast rolls then a slow tap
            }
            foreach (PlannerKind k in Enum.GetValues(typeof(PlannerKind)))
            {
                string sum;
                int[] lanes = Assign(beats, k, 180.0, out sum);
                string pattern = "";
                for (int i = 0; i < lanes.Length; i++) pattern += "DFJK"[lanes[i]];
                Console.WriteLine("{0,-14} lanes={1}  {2}", k, pattern, sum);
            }
        }
    }
}
