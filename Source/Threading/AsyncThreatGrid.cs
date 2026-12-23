using System.Collections.Concurrent;
using SvarkaTurbo.Core;

namespace SvarkaTurbo.Threading
{
    public enum ThreatLevel : byte
    {
        None = 0,
        Low = 1,
        Medium = 2,
        High = 3
    }

    public static class AsyncThreatGrid
    {
        private static readonly ConcurrentDictionary<int, ConcurrentDictionary<int, int>> _nearestThreatDistSqByMap = new();
        private static readonly ConcurrentDictionary<int, int> _threatCountByMap = new();
        private static readonly ConcurrentDictionary<int, ThreatLevel> _threatLevelByMap = new();

        public static bool TryGetNearestThreatDistSq(int mapUniqueId, int seekerId, out int distSq)
        {
            distSq = int.MaxValue;

            if (_nearestThreatDistSqByMap.TryGetValue(mapUniqueId, out var mapCache))
                return mapCache.TryGetValue(seekerId, out distSq);

            return false;
        }

        public static int GetThreatCount(int mapUniqueId)
        {
            if (_threatCountByMap.TryGetValue(mapUniqueId, out int count))
                return count;

            return 0;
        }

        public static ThreatLevel GetThreatLevel(int mapUniqueId)
        {
            if (_threatLevelByMap.TryGetValue(mapUniqueId, out ThreatLevel level))
                return level;

            return ThreatLevel.None;
        }

        public static int GetAdaptiveThresholdSq(int mapUniqueId)
        {
            var settings = TurboMod.Settings;

            if (settings == null || !settings.EnableThreatGridV2)
                return 3600;

            int count = GetThreatCount(mapUniqueId);

            if (count <= 10)
                return 2500;

            if (count <= 40)
                return 3600;

            return 4900;
        }

        public static void UpdateMap(
            int mapUniqueId,
            ConcurrentDictionary<int, int> nearestThreatDistSq,
            int threatCount)
        {
            if (nearestThreatDistSq == null)
            {
                InvalidateMap(mapUniqueId);
                return;
            }

            _nearestThreatDistSqByMap[mapUniqueId] = nearestThreatDistSq;
            _threatCountByMap[mapUniqueId] = threatCount;
            _threatLevelByMap[mapUniqueId] = CalculateThreatLevel(threatCount);
        }

        private static ThreatLevel CalculateThreatLevel(int threatCount)
        {
            if (threatCount <= 0)
                return ThreatLevel.None;

            if (threatCount <= 10)
                return ThreatLevel.Low;

            if (threatCount <= 40)
                return ThreatLevel.Medium;

            return ThreatLevel.High;
        }

        public static void InvalidateMap(int mapUniqueId)
        {
            _nearestThreatDistSqByMap.TryRemove(mapUniqueId, out _);
            _threatCountByMap.TryRemove(mapUniqueId, out _);
            _threatLevelByMap.TryRemove(mapUniqueId, out _);
        }

        public static void ClearAll()
        {
            _nearestThreatDistSqByMap.Clear();
            _threatCountByMap.Clear();
            _threatLevelByMap.Clear();
        }
    }
}