using System;
using SvarkaLib.Core;
using SvarkaLib.Patching;
using SvarkaTurbo.Optimization;
using SvarkaTurbo.Threading;
using Verse;

namespace SvarkaTurbo.Core
{
    [StaticConstructorOnStartup]
    public static class LifecycleHooks
    {
        static LifecycleHooks()
        {
            SafeLogger.RunSafe("SvarkaTurbo.Startup", () =>
            {
                ConflictGuard.DetectMods();

                CoreOptimizer.PrewarmCriticalMethods(new Type[]
                {
                    typeof(WorkerPool),
                    typeof(AsyncPawnBoard),
                    typeof(AsyncThreatGrid),
                    typeof(AsyncWildlifeGrid),
                    typeof(DistributedTicks),
                    typeof(MemoryGuard),
                    typeof(CacheJanitor),
                    typeof(HarmonyFastPath)
                });

                HarmonyFastPath.ApplyIfEnabled();
                StartupAccelerator.PrewarmDatabasesParallel();
            });
        }

        [SvarkaHook("World.Loaded")]
        public static void OnWorldLoaded()
        {
            AsyncPawnBoard.ClearAll();
            HarmonyFastPath.ClearCaches();
            TimedCacheRegistry.ClearAll();

            DistributedTicks.RegisterAll();

            MemoryGuard.TrimNow("SvarkaTurbo.WorldLoaded", compactLoh: true);

            SafeLogger.Info(
                "[SvarkaTurbo v2.2.0] Ядро запущено: AsyncPawnBoard, ThreatGrid v2, WildlifeGrid v2 и SmartCacheJanitor активны."
            );
        }

        [SvarkaHook("Map.Loaded")]
        public static void OnMapLoaded(Map map)
        {
            if (map == null)
                return;

            int uid = map.uniqueID;

            AsyncPawnBoard.InvalidateMap(uid);
            HarmonyFastPath.ClearCaches();

            AsyncPawnBoard.ScheduleMapScan(map);
        }
    }
}