using SvarkaLib.Core;
using SvarkaTurbo.Core;

namespace SvarkaTurbo.Optimization
{
    public static class MemoryGuard
    {
        public static void OnScheduledTick()
        {
            ConflictGuard.DetectMods();
            if (ConflictGuard.HasExternalGc)
                return;

            if (TurboMod.Settings != null && TurboMod.Settings.EnableMemoryGuard)
                TrimNow("SvarkaTurbo.Periodic", compactLoh: false);
        }

        public static void TrimNow(string reason, bool compactLoh)
        {
            ConflictGuard.DetectMods();
            if (ConflictGuard.HasExternalGc)
                return;

            CoreOptimizer.TrimMemorySafe(reason, compactLoh);
        }
    }
}
