using System;
using System.IO.MemoryMappedFiles;
using LaneReader;

internal static class MmfReaderTests
{
    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void Main()
    {
        TestBusyReturnsLastStableSnapshot();
        TestClockInterpolation();
        Console.WriteLine("MmfReaderTests: PASS (busy identity/Beats reuse, clock interpolation)");
    }

    private static void TestBusyReturnsLastStableSnapshot()
    {
        int pid = new Random().Next(1000, 2000000000);
        string name = Wire.Name(pid);
        using (MemoryMappedFile map = MemoryMappedFile.CreateNew(name, Wire.GradeOffset + 16))
        using (MemoryMappedViewAccessor view = map.CreateViewAccessor())
        using (MmfReader reader = new MmfReader())
        {
            view.Write(0, 2); // even sequence: stable
            view.Write(4, Wire.Magic);
            view.Write(8, pid);
            view.Write(12, 1); // playing
            view.Write(16, 7); // epoch
            view.Write(20, 11); // version
            view.Write(24, 1); // current
            view.Write(28, 1); // total
            view.Write(32, Clock.Now);
            view.Write(40, 12.5);
            view.Write(48, 1.25);
            view.Write(56, 1); // beat count
            view.Write(60, 2); // game state
            view.Write(64, 0); // title length
            view.Write(512, 0); // reason length
            view.Write(Wire.DataOffset, 12.75);
            view.Write(Wire.DataOffset + 8, 42);
            view.Write(Wire.DataOffset + 12, 0);

            bool busy;
            Snapshot first = reader.Read(pid, false, out busy);
            Assert(first != null && !busy, "initial stable read failed");
            Beat[] originalBeats = first.Beats;

            view.Write(0, 3); // odd sequence: writer busy
            Snapshot cached = reader.Read(pid, false, out busy);
            Assert(busy, "busy flag was not preserved after all retries");
            Assert(Object.ReferenceEquals(first, cached), "busy did not return lastGood snapshot");
            Assert(Object.ReferenceEquals(originalBeats, cached.Beats), "busy replaced/shallow-copied Beats");

            Snapshot second = reader.Read(pid, false, out busy);
            Assert(busy && Object.ReferenceEquals(first, second), "persistent busy lost lastGood");
            Assert(Object.ReferenceEquals(originalBeats, second.Beats), "persistent busy changed Beats identity");
        }
    }

    private static void TestClockInterpolation()
    {
        Assert(Clock.Frequency > 0, "invalid Stopwatch frequency");
        long now = Clock.Now;
        Snapshot s = new Snapshot { Song = 10.0, Tick = now, Pitch = 1.5 };
        long later = now + Clock.Frequency / 2;
        double song = MmfReader.CurrentSong(s, later);
        Assert(Math.Abs(song - 10.75) < 0.000001, "QPC song interpolation mismatch: " + song);
    }
}
