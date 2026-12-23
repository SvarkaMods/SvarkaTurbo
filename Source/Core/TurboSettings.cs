using System;
using SvarkaLib.Settings;
using Verse;

namespace SvarkaTurbo.Core
{
    public class TurboSettings : ModSettings
    {
        [SvarkaSetting("Автовыбор потоков под мой процессор (рекомендуется)")]
        public bool AutoDetectCpuThreads = true;

        [SvarkaSetting("Ручной лимит рабочих потоков (если автовыбор выключен)", 1f, 16f)]
        public int ManualWorkerThreads = GetRecommendedThreadCount();

        [SvarkaSetting("Турбо-оптимизация 3-й скорости (разгрузка ЦП на x3/x4)")]
        public bool EnableSpeed3Boost = true;

        [SvarkaSetting("Оптимизация диких животных и стад (C# + XML)")]
        public bool EnableWildlifeOptimization = true;

        [SvarkaSetting("Умный Fast-Path кэш (авто-совместимость с Performance Girl)")]
        public bool EnableHarmonyFastPath = true;

        [SvarkaSetting("Адаптивный контроль нагрузки ЦП")]
        public bool EnableAdaptiveLoadBalancing = true;

        [SvarkaSetting("Асинхронный сканер угроз и дистанций")]
        public bool EnableAsyncThreats = true;

        [SvarkaSetting("Интервал сканера угроз (тики)", 10f, 240f)]
        public int ThreatRefreshTicks = 20;

        [SvarkaSetting("Оптимизация интервалов отдыха и совместимости (XML)")]
        public bool EnableXmlTickOptimization = true;

        [SvarkaSetting("Оптимизация фоновой уборки (XML WorkGivers)")]
        public bool EnableWorkGiverOptimization = true;

        [SvarkaSetting("Автоматическая оптимизация памяти (.NET 10 GC)")]
        public bool EnableMemoryGuard = false;

        [SvarkaSetting("Кэш статистики комнат (тики, 15-120)", 15f, 120f)]
        public int RoomStatsCacheTicks = 45;

        // ===== НОВОЕ v2.2.0 =====

        [SvarkaSetting("Объединённый сканер пешек (AsyncPawnBoard)")]
        public bool EnableAsyncPawnBoard = true;

        [SvarkaSetting("Интервал объединённого сканера пешек (тики)", 10f, 240f)]
        public int PawnBoardRefreshTicks = 30;

        [SvarkaSetting("Улучшенный радар угроз (ThreatGrid v2)")]
        public bool EnableThreatGridV2 = true;

        [SvarkaSetting("Улучшенный контроль диких животных (хищники не троттлятся)")]
        public bool EnableWildlifeGridV2 = true;

        [SvarkaSetting("Умная фоновая очистка кэшей")]
        public bool EnableSmartCacheJanitor = true;

        public static int GetRecommendedThreadCount()
        {
            int cores = Math.Max(1, Environment.ProcessorCount);

            if (cores <= 2)
                return 1;

            if (cores <= 4)
                return cores - 1;

            if (cores <= 8)
                return Math.Min(6, cores - 1);

            return Math.Min(8, cores - 2);
        }

        public int GetEffectiveThreadCount()
        {
            int cores = Math.Max(1, Environment.ProcessorCount);

            if (AutoDetectCpuThreads)
                return GetRecommendedThreadCount();

            int safeMax = cores > 1 ? cores - 1 : 1;

            return Math.Clamp(ManualWorkerThreads, 1, safeMax);
        }

        public int GetThreatRefreshTicks()
        {
            return Math.Clamp(ThreatRefreshTicks, 10, 240);
        }

        public int GetRoomStatsCacheTicks()
        {
            return Math.Clamp(RoomStatsCacheTicks, 15, 120);
        }

        public int GetPawnBoardRefreshTicks()
        {
            return Math.Clamp(PawnBoardRefreshTicks, 10, 240);
        }

        public override void ExposeData()
        {
            base.ExposeData();

            Scribe_Values.Look(ref AutoDetectCpuThreads, "AutoDetectCpuThreads", true);
            Scribe_Values.Look(ref ManualWorkerThreads, "ManualWorkerThreads", GetRecommendedThreadCount());
            Scribe_Values.Look(ref EnableSpeed3Boost, "EnableSpeed3Boost", true);
            Scribe_Values.Look(ref EnableWildlifeOptimization, "EnableWildlifeOptimization", true);
            Scribe_Values.Look(ref EnableHarmonyFastPath, "EnableHarmonyFastPath", true);
            Scribe_Values.Look(ref EnableAdaptiveLoadBalancing, "EnableAdaptiveLoadBalancing", true);
            Scribe_Values.Look(ref EnableAsyncThreats, "EnableAsyncThreats", true);
            Scribe_Values.Look(ref ThreatRefreshTicks, "ThreatRefreshTicks", 20);
            Scribe_Values.Look(ref EnableXmlTickOptimization, "EnableXmlTickOptimization", true);
            Scribe_Values.Look(ref EnableWorkGiverOptimization, "EnableWorkGiverOptimization", true);
            Scribe_Values.Look(ref EnableMemoryGuard, "EnableMemoryGuard", false);
            Scribe_Values.Look(ref RoomStatsCacheTicks, "RoomStatsCacheTicks", 45);

            // v2.2.0
            Scribe_Values.Look(ref EnableAsyncPawnBoard, "EnableAsyncPawnBoard", true);
            Scribe_Values.Look(ref PawnBoardRefreshTicks, "PawnBoardRefreshTicks", 30);
            Scribe_Values.Look(ref EnableThreatGridV2, "EnableThreatGridV2", true);
            Scribe_Values.Look(ref EnableWildlifeGridV2, "EnableWildlifeGridV2", true);
            Scribe_Values.Look(ref EnableSmartCacheJanitor, "EnableSmartCacheJanitor", true);

            ManualWorkerThreads = Math.Clamp(ManualWorkerThreads, 1, 16);
            ThreatRefreshTicks = Math.Clamp(ThreatRefreshTicks, 10, 240);
            RoomStatsCacheTicks = Math.Clamp(RoomStatsCacheTicks, 15, 120);
            PawnBoardRefreshTicks = Math.Clamp(PawnBoardRefreshTicks, 10, 240);
        }
    }
}