using System;
using System.Threading;
using SvarkaLib.Scheduling;
using SvarkaTurbo.Core;
using SvarkaTurbo.Threading;
using Verse;

namespace SvarkaTurbo.Optimization
{
    public static class DistributedTicks
    {
        private static int _tickCounter;

        private static int GetSpeedMultiplier()
        {
            if (TurboMod.Settings == null || !TurboMod.Settings.EnableSpeed3Boost)
                return 1;
            TimeSpeed speed = Find.TickManager?.CurTimeSpeed ?? TimeSpeed.Normal;
            return speed switch
            {
                TimeSpeed.Ultrafast => 3,
                TimeSpeed.Superfast => 2,
                TimeSpeed.Fast => 2,
                _ => 1
            };
        }

        public static void RegisterAll()
        {
            int threatInterval = Math.Max(10, TurboMod.Settings?.ThreatRefreshTicks ?? 20);
            TickScheduler.RegisterEveryNTicks("SvarkaTurbo.AsyncThreats", threatInterval, () =>
            {
                int mult = Math.Max(WorkerPool.AdaptiveMultiplier, GetSpeedMultiplier());
                if (mult <= 1 || (++_tickCounter % mult) == 0)
                    AsyncThreatGrid.ScheduleAllMapsScan();
            });
            TickScheduler.RegisterEveryNTicks("SvarkaTurbo.AsyncWildlife", 60, AsyncWildlifeGrid.ScheduleAllMapsScan);
            TickScheduler.RegisterEveryNTicks("SvarkaTurbo.FastPathCleanup", 600, () =>
            {
                int now = Find.TickManager?.TicksGame ?? 0;
                if (now > 0)
                    ThreadPool.QueueUserWorkItem(_ => HarmonyFastPath.CleanupExpired(now));
            });
            TickScheduler.RegisterEveryNTicks("SvarkaTurbo.MemoryGuard", 18000, MemoryGuard.OnScheduledTick);
        }
    }
}