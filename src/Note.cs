using System;

namespace LaneReader
{
    /// <summary>One note in the falling timeline, already assigned to a lane.</summary>
    public struct Note
    {
        public double HitTime;   // song-clock seconds when the note reaches the judgement line
        public int Lane;         // 0..3
        public int SeqId;        // chart tile index
        public int Direction;    // +1 clockwise, -1 otherwise
        public object Floor;     // unused in the external EXE (no live game object)
        public bool MidSpin;
        public double Beats;
        public double HoldSeconds;
        public double HoldBeats;
        public double GridAngle;
    }
}
