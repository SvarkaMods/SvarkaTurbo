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
        private static readonly List<(int Id, IntVec3 Pos)> _animalBuffer = new(128);
        private static readonly List<IntVec3> _anchorBuffer = new(64);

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

            (int Id, IntVec3 Pos)[] animals;
            IntVec3[] anchors;

            lock (_animalBuffer)
            {
                _animalBuffer.Clear();
                for (int i = 0; i < allPawns.Count; i++)
                {
                    Pawn p = allPawns[i];
                    if (p != null && !p.Destroyed && p.RaceProps != null && p.RaceProps.Animal && p.Faction == null && !p.Downed && !p.InMentalState)
                        _animalBuffer.Add((p.thingIDNumber, p.Position));
                }

                if (_animalBuffer.Count == 0)
                {
                    _wildByMap.TryRemove(map.uniqueID, out _);
                    return;
                }

                _anchorBuffer.Clear();
                for (int i = 0; i < colonists.Count; i++)
                {
                    Pawn c = colonists[i];
                    if (c != null && !c.Destroyed)
                        _anchorBuffer.Add(c.Position);
                }

                if (_anchorBuffer.Count == 0) return;

                animals = _animalBuffer.ToArray();
                anchors = _anchorBuffer.ToArray();
            }

            int mapId = map.uniqueID;
            var flag = _mapFlags.GetOrAdd(mapId, _ => new AtomicFlag());

            WorkerPool.TryRunBackground(flag, () =>
            {
                // Собираем свежий снимок и атомарно заменяем старый — старые ID не утекают!
                var fresh = new ConcurrentDictionary<int, bool>();

                WorkerPool.ForEachSafe(animals, animal =>
                {
                    bool nearColony = false;
                    for (int j = 0; j < anchors.Length; j++)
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
