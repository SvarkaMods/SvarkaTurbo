using System.Buffers;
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
        private static readonly ConcurrentDictionary<int, int> _threatCountByMap = new();
        private static readonly ConcurrentDictionary<int, AtomicFlag> _mapFlags = new();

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
                _threatCountByMap.TryRemove(map.uniqueID, out _);
                return;
            }

            ThreatSnapshotEntry[] threats = null;
            int threatLen;
            (int Id, IntVec3 Pos)[] seekers = null;
            int seekerLen;

            try
            {
                threats = ArrayPool<ThreatSnapshotEntry>.Shared.Rent(64);
                threatLen = 0;
                foreach (IAttackTarget target in hostileTargets)
                {
                    if (target?.Thing != null && !target.ThreatDisabled(null))
                    {
                        if (threatLen >= threats.Length)
                        {
                            ThreatSnapshotEntry[] bigger = ArrayPool<ThreatSnapshotEntry>.Shared.Rent(threats.Length * 2);
                            System.Array.Copy(threats, bigger, threats.Length);
                            ArrayPool<ThreatSnapshotEntry>.Shared.Return(threats, clearArray: true);
                            threats = bigger;
                        }
                        threats[threatLen++] = new ThreatSnapshotEntry(target.Thing.thingIDNumber, target.Thing.Position);
                    }
                }
                if (threatLen == 0)
                {
                    _nearestThreatDistSqByMap.TryRemove(map.uniqueID, out _);
                    _threatCountByMap.TryRemove(map.uniqueID, out _);
                    return;
                }

                seekers = ArrayPool<(int, IntVec3)>.Shared.Rent(32);
                seekerLen = 0;
                for (int i = 0; i < colonists.Count; i++)
                {
                    Pawn c = colonists[i];
                    if (c != null && !c.Destroyed && !c.Downed)
                    {
                        if (seekerLen >= seekers.Length)
                        {
                            (int, IntVec3)[] bigger = ArrayPool<(int, IntVec3)>.Shared.Rent(seekers.Length * 2);
                            System.Array.Copy(seekers, bigger, seekers.Length);
                            ArrayPool<(int, IntVec3)>.Shared.Return(seekers, clearArray: true);
                            seekers = bigger;
                        }
                        seekers[seekerLen++] = (c.thingIDNumber, c.Position);
                    }
                }
                if (seekerLen == 0)
                    return;
            }
            catch
            {
                if (threats != null) ArrayPool<ThreatSnapshotEntry>.Shared.Return(threats, clearArray: true);
                if (seekers != null) ArrayPool<(int, IntVec3)>.Shared.Return(seekers, clearArray: true);
                throw;
            }

            int mapId = map.uniqueID;
            _threatCountByMap[mapId] = threatLen;

            var flag = _mapFlags.GetOrAdd(mapId, _ => new AtomicFlag());
            WorkerPool.TryRunBackground(flag, () =>
            {
                try
                {
                    var result = new ConcurrentDictionary<int, int>();
                    WorkerPool.ForEachSafe(seekers, seeker =>
                    {
                        int bestDistSq = int.MaxValue;
                        for (int j = 0; j < threatLen; j++)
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
                }
                finally
                {
                    ArrayPool<ThreatSnapshotEntry>.Shared.Return(threats, clearArray: true);
                    ArrayPool<(int, IntVec3)>.Shared.Return(seekers, clearArray: true);
                }
            }, "SvarkaTurbo.AsyncThreatScan");
        }

        public static void InvalidateMap(int mapUniqueId)
        {
            _nearestThreatDistSqByMap.TryRemove(mapUniqueId, out _);
            _threatCountByMap.TryRemove(mapUniqueId, out _);
            _mapFlags.TryRemove(mapUniqueId, out _);
        }

        public static void ClearAll()
        {
            _nearestThreatDistSqByMap.Clear();
            _threatCountByMap.Clear();
            _mapFlags.Clear();
        }
    }
}