using System;

namespace LaneReader
{
    internal static class ChartProbe
    {
        private static void Main(string[] args)
        {
            if (args.Length == 0) { Console.WriteLine("usage: ChartProbe <file.adofai>"); return; }
            string path = args[0];
            Console.WriteLine("[LaneReader] chart=" + path);
            if (!System.IO.File.Exists(path)) { Console.WriteLine("  FILE NOT FOUND"); return; }
            var c = new AdofaiChart();
            string err;
            if (!c.Load(path, out err)) { Console.WriteLine("  LOAD FAILED: " + err); return; }
            Console.WriteLine(string.Format("  OK  title={0}  bpm={1}  offset={2}  beats={3}",
                c.Title, c.BaseBpm, c.Offset, c.Beats.Length));
            // first 12 beat times
            int n = Math.Min(12, c.Beats.Length);
            string s = "";
            for (int i = 0; i < n; i++) s += c.Beats[i].Time.ToString("0.000") + " ";
            Console.WriteLine("  first beats: " + s);
            // Compare last beat time vs a rough duration estimate
            double last = c.Beats[c.Beats.Length - 1].Time;
            Console.WriteLine(string.Format("  last beat t={0:F2}s  (~{1:F1} min)", last, last / 60.0));
            // planner summary
            string sum;
            int[] lanes = PlannerBridge.Assign(c.Beats, PlannerBridge.PlannerKind.TimeReset, c.BaseBpm, out sum);
            Console.WriteLine("  " + sum);
        }
    }
}
