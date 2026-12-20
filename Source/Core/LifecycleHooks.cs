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
                    typeof(AsyncThreatGrid),
                    typeof(AsyncWildlifeGrid),
                    typeof(DistributedTicks),
                    typeof(MemoryGuard),
                    typeof(HarmonyFastPath)
                });
                HarmonyFastPath.ApplyIfEnabled();
                StartupAccelerator.PrewarmDatabasesParallel();
            });
        }

        [SvarkaHook("World.Loaded")]
        public static void OnWorldLoaded()
        {
            AsyncThreatGrid.ClearAll();
            AsyncWildlifeGrid.ClearAll();
            HarmonyFastPath.ClearCaches();
            TimedCacheRegistry.ClearAll();
            DistributedTicks.RegisterAll();
            MemoryGuard.TrimNow("SvarkaTurbo.WorldLoaded", compactLoh: true);
            SafeLogger.Info("[SvarkaTurbo v2.1] Ядро запущено: StartupAccelerator, Fast-Path и потоковые сканеры активны.");
        }

        [SvarkaHook("Map.Loaded")]
        public static void OnMapLoaded(Map map)
        {
            if (map == null) return;
            int uid = map.uniqueID;
            AsyncThreatGrid.InvalidateMap(uid);
            AsyncWildlifeGrid.InvalidateMap(uid);
            HarmonyFastPath.ClearCaches();
            AsyncThreatGrid.ScheduleThreatScan(map);
            AsyncWildlifeGrid.ScheduleMapScan(map);
        }
    }
}