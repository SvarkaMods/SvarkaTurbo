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
        public static void RegisterAll()
        {
            var settings = TurboMod.Settings;

            int boardInterval = Math.Clamp(
                settings?.GetPawnBoardRefreshTicks() ?? 30,
                10,
                240
            );

            TickScheduler.RegisterEveryNTicks(
                "SvarkaTurbo.AsyncPawnBoard",
                boardInterval,
                AsyncPawnBoard.ScheduleAllMapsScan
            );

            if (settings?.EnableSmartCacheJanitor ?? true)
            {
                TickScheduler.RegisterEveryNTicks(
                    "SvarkaTurbo.CacheJanitor",
                    300,
                    CacheJanitor.Tick
                );
            }
            else
            {
                TickScheduler.RegisterEveryNTicks(
                    "SvarkaTurbo.FastPathCleanup",
                    600,
                    () =>
                    {
                        int now = Find.TickManager?.TicksGame ?? 0;

                        if (now > 0)
                        {
                            ThreadPool.QueueUserWorkItem(_ =>
                                HarmonyFastPath.CleanupExpired(now)
                            );
                        }
                    }
                );
            }

            TickScheduler.RegisterEveryNTicks(
                "SvarkaTurbo.MemoryGuard",
                18000,
                MemoryGuard.OnScheduledTick
            );
        }
    }
}