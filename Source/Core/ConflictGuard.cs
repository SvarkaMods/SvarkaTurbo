using SvarkaLib.Core;
using Verse;

namespace SvarkaTurbo.Core
{
    public static class ConflictGuard
    {
        private static bool _initialized;

        public static bool HasPerformanceGirl { get; private set; }
        public static bool HasRocketMan { get; private set; }
        public static bool HasPerformanceOptimizer { get; private set; }
        public static bool HasExternalGc { get; private set; }

        /// <summary>
        /// Можно ли безопасно кэшировать StatWorker и Reachability (если нет дублирующих модов).
        /// </summary>
        public static bool AllowStatAndReachCache => !HasPerformanceGirl && !HasRocketMan && !HasPerformanceOptimizer;

        public static void DetectMods()
        {
            if (_initialized) return;
            _initialized = true;

            HasPerformanceGirl = ModsConfig.IsActive("vr.missilegirl");
            HasRocketMan = ModsConfig.IsActive("krkr.rocketman");
            HasPerformanceOptimizer = ModsConfig.IsActive("taranchuk.performanceoptimizer");
            HasExternalGc =
                ModsConfig.IsActive("louize.runtimegc.fork") ||
                ModsConfig.IsActive("User19990313.RuntimeGC") ||
                HasPerformanceOptimizer;

            if (HasPerformanceGirl)
            {
                SafeLogger.Info("[SvarkaTurbo v1.5] Обнаружена Performance Girl (vr.missilegirl): включён режим синергии (Stat/Reach уступлены, активны StartupAccelerator, Multi-Thread Grids и Temperature/Room Fast-Path).");
            }
            else if (HasRocketMan || HasPerformanceOptimizer)
            {
                SafeLogger.Info("[SvarkaTurbo v1.5] Обнаружен сторонний кэш-оптимизатор: дублирующие патчи статов отключены автоматически.");
            }
            else
            {
                SafeLogger.Info("[SvarkaTurbo v1.5] Сторонних кэш-модов не найдено: активирован ПОЛНЫЙ режим Harmony Fast-Path (StatWorker + Reachability + Temperature + Multi-Thread).");
            }
        }
    }
}
