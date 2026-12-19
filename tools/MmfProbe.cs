using System;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;

namespace LaneReader
{
    /// <summary>Diagnostic: enumerate candidate MMF names and read header via MmfReader.</summary>
    internal static class MmfProbe
    {
        private static void Main(string[] args)
        {
            int pidArg = 0;
            if (args.Length > 0) int.TryParse(args[0], out pidArg);
            if (pidArg > 0) GameFinder.ForcedPid = pidArg;
            string[] names = { "A Dance of Fire and Ice", "ADOFAI" };
            bool anyGame = false;
            if (pidArg > 0)
            {
                anyGame = true;
                MmfReader r0 = new MmfReader();
                Snapshot s0 = r0.Read(pidArg);
                if (s0 == null) Console.WriteLine("  MmfReader.Read -> null");
                else
                {
                    Console.WriteLine("  READ  title={0} version={1} epoch={2} beats={3} total={4} song={5:F2} pitch={6:F2} flags={7} state={8} current={9}",
                        s0.Title, s0.Version, s0.Epoch, s0.Beats.Length, s0.Total, s0.Song, s0.Pitch, s0.Flags, s0.GameState, s0.Current);
                    int show = Math.Min(s0.Beats.Length, 12);
                    for (int i = 0; i < show; i++)
                        Console.WriteLine(string.Format("    beat[{0}] t={1,8:F3} seq={2,5} kind={3}", i, s0.Beats[i].Time, s0.Beats[i].Seq, s0.Beats[i].Kind));
                    if (s0.Grades.Length > 0)
                    {
                        int judged = 0;
                        foreach (int gr in s0.Grades) if (gr != 0) judged++;
                        string sample = "";
                        for (int j = 0; j < Math.Min(s0.Grades.Length, 20); j++)
                            sample += (sample.Length > 0 ? "," : "") + s0.Grades[j].ToString();
                        Console.WriteLine("    grades: {0} floors, {1} judged (first 20: {2})", s0.Grades.Length, judged, sample);
                    }
                    else Console.WriteLine("    grades: none (bridge too old?)");
                }
                r0.Dispose();
            }
            else
            {
                foreach (string name in names)
                {
                    foreach (Process p in Process.GetProcessesByName(name))
                    {
                        anyGame = true;
                        Console.WriteLine("process: {0} pid={1}", p.ProcessName, p.Id);
                        foreach (string cand in new string[] {
                            "Local\\FrostBeat.ReadOnly." + p.Id,
                            "Local\\\\FrostBeat.ReadOnly." + p.Id,
                            "FrostBeat.ReadOnly." + p.Id })
                        {
                            try
                            {
                                using (MemoryMappedFile m = MemoryMappedFile.OpenExisting(cand, MemoryMappedFileRights.Read))
                                using (MemoryMappedViewAccessor v = m.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read))
                                {
                                    Console.WriteLine("  OPEN  {0}  seq={1} magic={2} pid={3} ver={4} cnt={5}",
                                        cand, v.ReadInt32(0), v.ReadInt32(4), v.ReadInt32(8), v.ReadInt32(20), v.ReadInt32(56));
                                }
                            }
                            catch (Exception ex) { Console.WriteLine("  miss  {0}  ({1})", cand, ex.GetType().Name); }
                        }
                        MmfReader r = new MmfReader();
                        Snapshot s = r.Read(p.Id);
                        if (s == null) Console.WriteLine("  MmfReader.Read -> null");
                        else Console.WriteLine("  READ  title={0} version={1} beats={2} song={3:F2} pitch={4:F2} flags={5}",
                            s.Title, s.Version, s.Beats.Length, s.Song, s.Pitch, s.Flags);
                        r.Dispose();
                    }
                }
            }
            if (!anyGame) Console.WriteLine("no game process found");
        }
    }
}
