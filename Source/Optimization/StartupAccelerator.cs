using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using RimWorld;
using SvarkaLib.Core;
using SvarkaTurbo.Threading;
using Verse;

namespace SvarkaTurbo.Optimization
{
    public static class StartupAccelerator
    {
        private static bool _warmedUp;

        public static void PrewarmDatabasesParallel()
        {
            if (_warmedUp)
                return;

            _warmedUp = true;

            long sw = Stopwatch.GetTimestamp();

            var options = WorkerPool.GetOptions();

            SafeLogger.RunSafe("SvarkaTurbo.StartupAccelerator", () =>
            {
                List<ThingDef> things = DefDatabase<ThingDef>.AllDefsListForReading;
                List<RecipeDef> recipes = DefDatabase<RecipeDef>.AllDefsListForReading;
                List<PawnKindDef> kinds = DefDatabase<PawnKindDef>.AllDefsListForReading;

                Parallel.Invoke(
                    options,
                    () =>
                    {
                        for (int i = 0; i < things.Count; i++)
                        {
                            ThingDef td = things[i];

                            _ = td.BaseMarketValue;
                            _ = td.BaseMass;
                            _ = td.IsWeapon;
                            _ = td.IsApparel;
                        }
                    },
                    () =>
                    {
                        for (int i = 0; i < recipes.Count; i++)
                        {
                            RecipeDef rd = recipes[i];
                            _ = rd.WorkAmountTotal(null);
                        }
                    },
                    () =>
                    {
                        for (int i = 0; i < kinds.Count; i++)
                        {
                            PawnKindDef pk = kinds[i];
                            _ = pk.combatPower;
                        }
                    }
                );
            });

            double ms = (Stopwatch.GetTimestamp() - sw) * 1000.0 / Stopwatch.Frequency;

            SafeLogger.Info(
                $"[SvarkaTurbo v2.2.0] StartupAccelerator: база дефов прогрета " +
                $"в {options.MaxDegreeOfParallelism} потока(х) за {ms:F1} мс."
            );
        }
    }
}