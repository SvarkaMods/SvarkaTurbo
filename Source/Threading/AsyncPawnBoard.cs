using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using RimWorld;
using SvarkaTurbo.Core;
using Verse;
using Verse.AI;

namespace SvarkaTurbo.Threading
{
    public readonly struct BoardPawnEntry
    {
        public readonly int Id;
        public readonly IntVec3 Pos;
        public readonly byte Flags;

        public BoardPawnEntry(int id, IntVec3 pos, byte flags)
        {
            Id = id;
            Pos = pos;
            Flags = flags;
        }
    }

    public static class AsyncPawnBoard
    {
        public const byte FlagColonist = 1;
        public const byte FlagDowned = 2;
        public const byte FlagWildAnimal = 4;
        public const byte FlagPredator = 8;
        public const byte FlagHostile = 16;

        private const int SafeRadiusSq = 45 * 45;

        private static readonly ConcurrentDictionary<int, AtomicFlag> _mapFlags = new();

        public static void ScheduleAllMapsScan()
        {
            var settings = TurboMod.Settings;

            if (settings == null || !settings.EnableAsyncPawnBoard)
                return;

            if (!settings.EnableAsyncThreats && !settings.EnableWildlifeOptimization)
                return;

            WorkerPool.ForEachMap(ScheduleMapScan);
        }

        public static void ScheduleMapScan(Map map)
        {
            if (map == null)
                return;

            var settings = TurboMod.Settings;

            if (settings == null || !settings.EnableAsyncPawnBoard)
                return;

            bool doThreat = settings.EnableAsyncThreats;
            bool doWildlife = settings.EnableWildlifeOptimization;

            if (!doThreat && !doWildlife)
                return;

            int mapId = map.uniqueID;

            var colonistsList = map.mapPawns?.FreeColonistsSpawned;

            if (colonistsList == null || colonistsList.Count == 0)
            {
                if (doThreat)
                    AsyncThreatGrid.InvalidateMap(mapId);

                if (doWildlife)
                    AsyncWildlifeGrid.InvalidateMap(mapId);

                return;
            }

            BoardPawnEntry[] colonists = null;
            BoardPawnEntry[] animals = null;
            BoardPawnEntry[] threats = null;

            int colonistLen = 0;
            int animalLen = 0;
            int threatLen = 0;

            void ReturnArrays()
            {
                if (colonists != null)
                {
                    ArrayPool<BoardPawnEntry>.Shared.Return(colonists, clearArray: true);
                    colonists = null;
                }

                if (animals != null)
                {
                    ArrayPool<BoardPawnEntry>.Shared.Return(animals, clearArray: true);
                    animals = null;
                }

                if (threats != null)
                {
                    ArrayPool<BoardPawnEntry>.Shared.Return(threats, clearArray: true);
                    threats = null;
                }
            }

            try
            {
                // ===== Колонисты: общий снапшот для угроз и дикой природы =====
                colonists = ArrayPool<BoardPawnEntry>.Shared.Rent(Math.Max(16, colonistsList.Count));

                for (int i = 0; i < colonistsList.Count; i++)
                {
                    Pawn c = colonistsList[i];

                    if (c == null || c.Destroyed)
                        continue;

                    byte flags = FlagColonist;

                    if (c.Downed)
                        flags |= FlagDowned;

                    colonists[colonistLen++] = new BoardPawnEntry(c.thingIDNumber, c.Position, flags);
                }

                if (colonistLen == 0)
                {
                    if (doThreat)
                        AsyncThreatGrid.InvalidateMap(mapId);

                    if (doWildlife)
                        AsyncWildlifeGrid.InvalidateMap(mapId);

                    ReturnArrays();
                    return;
                }

                // ===== Дикие животные =====
                if (doWildlife)
                {
                    var allPawns = map.mapPawns?.AllPawnsSpawned;

                    if (allPawns == null || allPawns.Count == 0)
                    {
                        AsyncWildlifeGrid.InvalidateMap(mapId);
                        doWildlife = false;
                    }
                    else
                    {
                        animals = ArrayPool<BoardPawnEntry>.Shared.Rent(128);

                        for (int i = 0; i < allPawns.Count; i++)
                        {
                            Pawn p = allPawns[i];

                            if (p == null ||
                                p.Destroyed ||
                                p.RaceProps == null ||
                                !p.RaceProps.Animal ||
                                p.Faction != null ||
                                p.Downed ||
                                p.InMentalState)
                            {
                                continue;
                            }

                            if (animalLen >= animals.Length)
                                animals = EnsureCapacity(animals, animalLen);

                            byte flags = FlagWildAnimal;

                            if (settings.EnableWildlifeGridV2 && p.RaceProps.predator)
                                flags |= FlagPredator;

                            animals[animalLen++] = new BoardPawnEntry(p.thingIDNumber, p.Position, flags);
                        }

                        if (animalLen == 0)
                        {
                            AsyncWildlifeGrid.InvalidateMap(mapId);
                            ArrayPool<BoardPawnEntry>.Shared.Return(animals, clearArray: true);
                            animals = null;
                            doWildlife = false;
                        }
                    }
                }

                // ===== Угрозы =====
                if (doThreat)
                {
                    var hostileTargets = map.attackTargetsCache?.TargetsHostileToColony;

                    if (hostileTargets == null || hostileTargets.Count == 0)
                    {
                        AsyncThreatGrid.InvalidateMap(mapId);
                        doThreat = false;
                    }
                    else
                    {
                        threats = ArrayPool<BoardPawnEntry>.Shared.Rent(64);

                        foreach (IAttackTarget target in hostileTargets)
                        {
                            Thing thing = target?.Thing;

                            if (thing == null ||
                                thing.Destroyed ||
                                !thing.Spawned ||
                                target.ThreatDisabled(null))
                            {
                                continue;
                            }

                            if (threatLen >= threats.Length)
                                threats = EnsureCapacity(threats, threatLen);

                            threats[threatLen++] = new BoardPawnEntry(
                                thing.thingIDNumber,
                                thing.Position,
                                FlagHostile
                            );
                        }

                        if (threatLen == 0)
                        {
                            AsyncThreatGrid.InvalidateMap(mapId);
                            ArrayPool<BoardPawnEntry>.Shared.Return(threats, clearArray: true);
                            threats = null;
                            doThreat = false;
                        }
                    }
                }

                if (!doThreat && !doWildlife)
                {
                    ReturnArrays();
                    return;
                }
            }
            catch
            {
                ReturnArrays();
                throw;
            }

            bool v2Wildlife = settings.EnableWildlifeGridV2;
            var flag = _mapFlags.GetOrAdd(mapId, _ => new AtomicFlag());

            bool started = WorkerPool.TryRunBackground(
                flag,
                () =>
                {
                    try
                    {
                        if (doThreat)
                        {
                            var result = new ConcurrentDictionary<int, int>();

                            WorkerPool.ForEachSafe(colonists, colonistLen, colonist =>
                            {
                                if ((colonist.Flags & FlagDowned) != 0)
                                    return;

                                int bestDistSq = int.MaxValue;

                                for (int j = 0; j < threatLen; j++)
                                {
                                    var t = threats[j];

                                    int dx = colonist.Pos.x - t.Pos.x;
                                    int dz = colonist.Pos.z - t.Pos.z;
                                    int distSq = dx * dx + dz * dz;

                                    if (distSq < bestDistSq)
                                        bestDistSq = distSq;
                                }

                                if (bestDistSq < int.MaxValue)
                                    result[colonist.Id] = bestDistSq;
                            });

                            AsyncThreatGrid.UpdateMap(mapId, result, threatLen);
                        }

                        if (doWildlife)
                        {
                            var fresh = new ConcurrentDictionary<int, bool>();

                            WorkerPool.ForEachSafe(animals, animalLen, animal =>
                            {
                                bool nearColony = false;

                                if (v2Wildlife && (animal.Flags & FlagPredator) != 0)
                                {
                                    // Хищников не считаем "дальними мирными",
                                    // чтобы не троттлить их слишком агрессивно.
                                    nearColony = true;
                                }
                                else
                                {
                                    for (int j = 0; j < colonistLen; j++)
                                    {
                                        var c = colonists[j];

                                        int dx = animal.Pos.x - c.Pos.x;
                                        int dz = animal.Pos.z - c.Pos.z;

                                        if (dx * dx + dz * dz <= SafeRadiusSq)
                                        {
                                            nearColony = true;
                                            break;
                                        }
                                    }
                                }

                                fresh[animal.Id] = !nearColony;
                            });

                            AsyncWildlifeGrid.UpdateMap(mapId, fresh);
                        }
                    }
                    finally
                    {
                        ReturnArrays();
                    }
                },
                "SvarkaTurbo.AsyncPawnBoard"
            );

            if (!started)
            {
                ReturnArrays();
            }
        }

        private static BoardPawnEntry[] EnsureCapacity(BoardPawnEntry[] array, int currentLength)
        {
            if (currentLength < array.Length)
                return array;

            var bigger = ArrayPool<BoardPawnEntry>.Shared.Rent(array.Length * 2);
            Array.Copy(array, bigger, currentLength);
            ArrayPool<BoardPawnEntry>.Shared.Return(array, clearArray: true);

            return bigger;
        }

        public static void InvalidateMap(int mapId)
        {
            _mapFlags.TryRemove(mapId, out _);
            AsyncThreatGrid.InvalidateMap(mapId);
            AsyncWildlifeGrid.InvalidateMap(mapId);
        }

        public static void ClearAll()
        {
            _mapFlags.Clear();
            AsyncThreatGrid.ClearAll();
            AsyncWildlifeGrid.ClearAll();
        }
    }
}