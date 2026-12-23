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

        public static bool AllowStatAndReachCache =>
            !HasPerformanceGirl && !HasRocketMan && !HasPerformanceOptimizer;

        public static void DetectMods()
        {
            if (_initialized)
                return;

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
                SafeLogger.Info(
                    "[SvarkaTurbo v2.2.0] Обнаружена Performance Girl: режим синергии " +
                    "(Stat/Reach уступлены, активны Startup/Fast-Path/Grids)."
                );
            }
            else if (HasRocketMan || HasPerformanceOptimizer)
            {
                SafeLogger.Info(
                    "[SvarkaTurbo v2.2.0] Обнаружен сторонний кэш-оптимизатор: " +
                    "дублирующие патчи статов отключены."
                );
            }
            else
            {
                SafeLogger.Info(
                    "[SvarkaTurbo v2.2.0] Сторонних кэш-модов не найдено: " +
                    "активирован ПОЛНЫЙ режим Harmony Fast-Path."
                );
            }
        }
    }
}