using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using SvarkaLib.Core;
using SvarkaTurbo.Core;
using Verse;

namespace SvarkaTurbo.Threading
{
    public sealed class AtomicFlag
    {
        private int _state;

        public bool TryAcquire() => Interlocked.CompareExchange(ref _state, 1, 0) == 0;

        public void Release() => Volatile.Write(ref _state, 0);
    }

    public static class WorkerPool
    {
        private static int _activeTasks;
        private static double _lastBatchMs;
        private static int _adaptiveMultiplier = 1;

        public static int ActiveTasks => Volatile.Read(ref _activeTasks);
        public static double LastBatchMs => Volatile.Read(ref _lastBatchMs);
        public static int AdaptiveMultiplier => Volatile.Read(ref _adaptiveMultiplier);

        public static ParallelOptions GetOptions()
        {
            int limit = TurboMod.Settings?.GetEffectiveThreadCount() ?? TurboSettings.GetRecommendedThreadCount();
            return new ParallelOptions { MaxDegreeOfParallelism = limit };
        }

        public static void ForEachMap(Action<Map> mapAction)
        {
            List<Map> maps = Find.Maps;

            if (maps == null || maps.Count == 0)
                return;

            for (int i = 0; i < maps.Count; i++)
            {
                Map m = maps[i];

                if (m != null)
                    mapAction(m);
            }
        }

        public static void ForEachSafe<T>(IReadOnlyList<T> snapshot, Action<T> body)
        {
            if (snapshot == null)
                return;

            ForEachSafe(snapshot, snapshot.Count, body);
        }

        public static void ForEachSafe<T>(IReadOnlyList<T> snapshot, int count, Action<T> body)
        {
            if (snapshot == null || count <= 0)
                return;

            count = Math.Min(count, snapshot.Count);

            if (count <= 0)
                return;

            var options = GetOptions();

            if (options.MaxDegreeOfParallelism <= 1 || count < 6)
            {
                for (int i = 0; i < count; i++)
                {
                    int index = i;
                    SafeLogger.RunSafe(
                        "SvarkaTurbo.WorkerSequential",
                        () => body(snapshot[index])
                    );
                }

                return;
            }

            Parallel.For(
                0,
                count,
                options,
                i =>
                {
                    int index = i;
                    SafeLogger.RunSafe(
                        "SvarkaTurbo.WorkerParallel",
                        () => body(snapshot[index])
                    );
                }
            );
        }

        public static bool TryRunBackground(AtomicFlag flag, Action work, string contextName)
        {
            if (!flag.TryAcquire())
                return false;

            Interlocked.Increment(ref _activeTasks);

            Task.Run(() =>
            {
                long start = Stopwatch.GetTimestamp();

                try
                {
                    SvarkaProfiler.Measure(
                        contextName,
                        () => SafeLogger.RunSafe(contextName, work)
                    );
                }
                finally
                {
                    double elapsedMs = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;

                    Volatile.Write(ref _lastBatchMs, elapsedMs);
                    UpdateAdaptiveThrottle(elapsedMs);

                    Interlocked.Decrement(ref _activeTasks);
                    flag.Release();
                }
            });

            return true;
        }

        private static void UpdateAdaptiveThrottle(double elapsedMs)
        {
            if (TurboMod.Settings == null || !TurboMod.Settings.EnableAdaptiveLoadBalancing)
            {
                Volatile.Write(ref _adaptiveMultiplier, 1);
                return;
            }

            int next = elapsedMs switch
            {
                > 10.0 => 3,
                > 4.0 => 2,
                _ => 1
            };

            Volatile.Write(ref _adaptiveMultiplier, next);
        }
    }
}