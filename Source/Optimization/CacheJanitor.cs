using System.Threading;
using SvarkaLib.Core;
using SvarkaTurbo.Core;
using SvarkaTurbo.Threading;
using Verse;

namespace SvarkaTurbo.Optimization
{
    public static class CacheJanitor
    {
        private static int _deferredRuns;

        public static void Tick()
        {
            var settings = TurboMod.Settings;

            if (settings == null || !settings.EnableSmartCacheJanitor)
                return;

            int now = Find.TickManager?.TicksGame ?? 0;

            if (now <= 0)
                return;

            if (!ShouldRun())
            {
                _deferredRuns++;
                return;
            }

            _deferredRuns = 0;

            ThreadPool.QueueUserWorkItem(_ =>
                SafeLogger.RunSafe(
                    "SvarkaTurbo.CacheJanitor",
                    () => HarmonyFastPath.CleanupExpired(now)
                )
            );
        }

        private static bool ShouldRun()
        {
            var settings = TurboMod.Settings;

            if (settings == null)
                return false;

            if (!settings.EnableAdaptiveLoadBalancing)
                return true;

            if (WorkerPool.ActiveTasks > 0)
                return AllowAfterDeferral();

            if (WorkerPool.AdaptiveMultiplier >= 3)
                return AllowAfterDeferral();

            if (WorkerPool.LastBatchMs > 8.0)
                return AllowAfterDeferral();

            if (settings.EnableSpeed3Boost &&
                Find.TickManager?.CurTimeSpeed == TimeSpeed.Ultrafast)
            {
                return AllowAfterDeferral();
            }

            return true;
        }

        private static bool AllowAfterDeferral()
        {
            // Если очистка откладывалась уже несколько раз,
            // всё равно запускаем её, чтобы кэши не росли бесконечно.
            return _deferredRuns >= 4;
        }
    }
}