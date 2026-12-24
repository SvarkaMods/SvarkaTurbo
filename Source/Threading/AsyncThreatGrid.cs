using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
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
        private sealed class ThreatDoubleBuffer
        {
            public readonly Dictionary<int, int> BufferA = new Dictionary<int, int>(32);
            public readonly Dictionary<int, int> BufferB = new Dictionary<int, int>(32);
            public Dictionary<int, int> Active;

            public ThreatDoubleBuffer()
            {
                Active = BufferA;
            }
        }

        private static readonly ConcurrentDictionary<int, ThreatDoubleBuffer> _nearestThreatDistSqByMap = new();
        private static readonly ConcurrentDictionary<int, int> _threatCountByMap = new();
        private static readonly ConcurrentDictionary<int, ThreatLevel> _threatLevelByMap = new();

        public static bool TryGetNearestThreatDistSq(int mapUniqueId, int seekerId, out int distSq)
        {
            distSq = int.MaxValue;

            if (!_nearestThreatDistSqByMap.TryGetValue(mapUniqueId, out var db))
                return false;

            var dict = Volatile.Read(ref db.Active);
            return dict != null && dict.TryGetValue(seekerId, out distSq);
        }

        public static int GetThreatCount(int mapUniqueId)
        {
            return _threatCountByMap.TryGetValue(mapUniqueId, out int count) ? count : 0;
        }

        public static ThreatLevel GetThreatLevel(int mapUniqueId)
        {
            return _threatLevelByMap.TryGetValue(mapUniqueId, out ThreatLevel level) ? level : ThreatLevel.None;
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

        public static Dictionary<int, int> AcquireBackBuffer(int mapUniqueId)
        {
            var db = _nearestThreatDistSqByMap.GetOrAdd(mapUniqueId, _ => new ThreatDoubleBuffer());
            var active = Volatile.Read(ref db.Active);
            var back = ReferenceEquals(active, db.BufferA) ? db.BufferB : db.BufferA;
            back.Clear();
            return back;
        }

        public static void PublishBackBuffer(int mapUniqueId, Dictionary<int, int> backBuffer, int threatCount)
        {
            if (backBuffer == null)
            {
                InvalidateMap(mapUniqueId);
                return;
            }

            var db = _nearestThreatDistSqByMap.GetOrAdd(mapUniqueId, _ => new ThreatDoubleBuffer());
            Volatile.Write(ref db.Active, backBuffer);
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
