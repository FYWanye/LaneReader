using System;

namespace LaneReader
{
    internal static class Selftest
    {
        internal static void Main()
        {
            Console.WriteLine("[LaneReader] Planner self-test:");
            PlannerBridge.SelfTest();
        }
    }
}
