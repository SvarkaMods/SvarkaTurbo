using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using RimWorld;
using SvarkaTurbo.Core;
using Verse;

namespace SvarkaTurbo.Threading
{
    public static class AsyncWildlifeGrid
    {
        private static readonly ConcurrentDictionary<int, ConcurrentDictionary<int, bool>> _wildByMap = new();
        private static readonly ConcurrentDictionary<int, AtomicFlag> _mapFlags = new();

        private const int SafeRadiusSq = 45 * 45;

        public static bool IsDistantWild(int mapId, int pawnId)
        {
            return _wildByMap.TryGetValue(mapId, out var mapDict) &&
                   mapDict.TryGetValue(pawnId, out bool distant) && distant;
        }

        public static void ScheduleAllMapsScan()
        {
            if (TurboMod.Settings == null || !TurboMod.Settings.EnableWildlifeOptimization)
                return;
            WorkerPool.ForEachMap(ScheduleMapScan);
        }

        public static void ScheduleMapScan(Map map)
        {
            var allPawns = map.mapPawns?.AllPawnsSpawned;
            var colonists = map.mapPawns?.FreeColonistsSpawned;
            if (allPawns == null || allPawns.Count == 0 || colonists == null || colonists.Count == 0)
            {
                _wildByMap.TryRemove(map.uniqueID, out _);
                return;
            }

            (int Id, IntVec3 Pos)[] animals = null;
            int animalLen;
            IntVec3[] anchors = null;
            int anchorLen;

            try
            {
                animals = ArrayPool<(int, IntVec3)>.Shared.Rent(128);
                animalLen = 0;
                for (int i = 0; i < allPawns.Count; i++)
                {
                    Pawn p = allPawns[i];
                    if (p != null && !p.Destroyed && p.RaceProps != null && p.RaceProps.Animal
                        && p.Faction == null && !p.Downed && !p.InMentalState)
                    {
                        if (animalLen >= animals.Length)
                        {
                            (int, IntVec3)[] bigger = ArrayPool<(int, IntVec3)>.Shared.Rent(animals.Length * 2);
                            System.Array.Copy(animals, bigger, animals.Length);
                            ArrayPool<(int, IntVec3)>.Shared.Return(animals, clearArray: true);
                            animals = bigger;
                        }
                        animals[animalLen++] = (p.thingIDNumber, p.Position);
                    }
                }
                if (animalLen == 0)
                {
                    _wildByMap.TryRemove(map.uniqueID, out _);
                    return;
                }

                anchors = ArrayPool<IntVec3>.Shared.Rent(64);
                anchorLen = 0;
                for (int i = 0; i < colonists.Count; i++)
                {
                    Pawn c = colonists[i];
                    if (c != null && !c.Destroyed)
                    {
                        if (anchorLen >= anchors.Length)
                        {
                            IntVec3[] bigger = ArrayPool<IntVec3>.Shared.Rent(anchors.Length * 2);
                            System.Array.Copy(anchors, bigger, anchors.Length);
                            ArrayPool<IntVec3>.Shared.Return(anchors, clearArray: true);
                            anchors = bigger;
                        }
                        anchors[anchorLen++] = c.Position;
                    }
                }
                if (anchorLen == 0)
                    return;
            }
            catch
            {
                if (animals != null) ArrayPool<(int, IntVec3)>.Shared.Return(animals, clearArray: true);
                if (anchors != null) ArrayPool<IntVec3>.Shared.Return(anchors, clearArray: true);
                throw;
            }

            int mapId = map.uniqueID;
            var flag = _mapFlags.GetOrAdd(mapId, _ => new AtomicFlag());
            WorkerPool.TryRunBackground(flag, () =>
            {
                try
                {
                    var fresh = new ConcurrentDictionary<int, bool>();
                    WorkerPool.ForEachSafe(animals, animal =>
                    {
                        bool nearColony = false;
                        for (int j = 0; j < anchorLen; j++)
                        {
                            int dx = animal.Pos.x - anchors[j].x;
                            int dz = animal.Pos.z - anchors[j].z;
                            if (dx * dx + dz * dz <= SafeRadiusSq)
                            {
                                nearColony = true;
                                break;
                            }
                        }
                        fresh[animal.Id] = !nearColony;
                    });
                    _wildByMap[mapId] = fresh;
                }
                finally
                {
                    ArrayPool<(int, IntVec3)>.Shared.Return(animals, clearArray: true);
                    ArrayPool<IntVec3>.Shared.Return(anchors, clearArray: true);
                }
            }, "SvarkaTurbo.AsyncWildlife");
        }

        public static void InvalidateMap(int mapId)
        {
            _wildByMap.TryRemove(mapId, out _);
            _mapFlags.TryRemove(mapId, out _);
        }

        public static void ClearAll()
        {
            _wildByMap.Clear();
            _mapFlags.Clear();
        }
    }
}