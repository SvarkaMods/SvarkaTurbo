using System.Collections.Concurrent;
using System.Collections.Generic;
using RimWorld;
using SvarkaTurbo.Core;
using Verse;
using Verse.AI;

namespace SvarkaTurbo.Threading
{
    public readonly struct ThreatSnapshotEntry
    {
        public readonly int ThreatId;
        public readonly IntVec3 Position;
        public ThreatSnapshotEntry(int threatId, IntVec3 position) { ThreatId = threatId; Position = position; }
    }

    public static class AsyncThreatGrid
    {
        private static readonly ConcurrentDictionary<int, ConcurrentDictionary<int, int>> _nearestThreatDistSqByMap = new();
        private static readonly ConcurrentDictionary<int, AtomicFlag> _mapFlags = new();
        private static readonly List<ThreatSnapshotEntry> _threatBuffer = new(64);
        private static readonly List<(int Id, IntVec3 Pos)> _seekerBuffer = new(32);

        public static bool TryGetNearestThreatDistSq(int mapUniqueId, int seekerId, out int distSq)
        {
            distSq = int.MaxValue;
            if (_nearestThreatDistSqByMap.TryGetValue(mapUniqueId, out var mapCache))
                return mapCache.TryGetValue(seekerId, out distSq);
            return false;
        }

        public static void ScheduleAllMapsScan()
        {
            if (TurboMod.Settings == null || !TurboMod.Settings.EnableAsyncThreats)
                return;

            WorkerPool.ForEachMap(ScheduleThreatScan);
        }

        public static void ScheduleThreatScan(Map map)
        {
            var hostileTargets = map.attackTargetsCache?.TargetsHostileToColony;
            var colonists = map.mapPawns?.FreeColonistsSpawned;

            if (hostileTargets == null || hostileTargets.Count == 0 || colonists == null || colonists.Count == 0)
            {
                _nearestThreatDistSqByMap.TryRemove(map.uniqueID, out _);
                return;
            }

            ThreatSnapshotEntry[] threats;
            (int Id, IntVec3 Pos)[] seekers;

            lock (_threatBuffer)
            {
                _threatBuffer.Clear();
                foreach (IAttackTarget target in hostileTargets)
                {
                    if (target?.Thing != null && !target.ThreatDisabled(null))
                        _threatBuffer.Add(new ThreatSnapshotEntry(target.Thing.thingIDNumber, target.Thing.Position));
                }

                if (_threatBuffer.Count == 0)
                {
                    _nearestThreatDistSqByMap.TryRemove(map.uniqueID, out _);
                    return;
                }

                _seekerBuffer.Clear();
                for (int i = 0; i < colonists.Count; i++)
                {
                    Pawn c = colonists[i];
                    if (c != null && !c.Destroyed && !c.Downed)
                        _seekerBuffer.Add((c.thingIDNumber, c.Position));
                }

                if (_seekerBuffer.Count == 0) return;

                threats = _threatBuffer.ToArray();
                seekers = _seekerBuffer.ToArray();
            }

            int mapId = map.uniqueID;
            var flag = _mapFlags.GetOrAdd(mapId, _ => new AtomicFlag());

            WorkerPool.TryRunBackground(flag, () =>
            {
                var result = new ConcurrentDictionary<int, int>();

                WorkerPool.ForEachSafe(seekers, seeker =>
                {
                    int bestDistSq = int.MaxValue;

                    for (int j = 0; j < threats.Length; j++)
                    {
                        var t = threats[j];
                        int dx = seeker.Pos.x - t.Position.x;
                        int dz = seeker.Pos.z - t.Position.z;
                        int distSq = dx * dx + dz * dz;
                        if (distSq < bestDistSq) bestDistSq = distSq;
                    }

                    if (bestDistSq < int.MaxValue)
                        result[seeker.Id] = bestDistSq;
                });

                _nearestThreatDistSqByMap[mapId] = result;
            }, "SvarkaTurbo.AsyncThreatScan");
        }

        public static void InvalidateMap(int mapUniqueId)
        {
            _nearestThreatDistSqByMap.TryRemove(mapUniqueId, out _);
            _mapFlags.TryRemove(mapUniqueId, out _);
        }

        public static void ClearAll()
        {
            _nearestThreatDistSqByMap.Clear();
            _mapFlags.Clear();
        }
    }
}
