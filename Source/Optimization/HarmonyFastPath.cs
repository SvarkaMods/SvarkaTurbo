using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using System.Threading;
using RimWorld;
using SvarkaLib.Core;
using SvarkaLib.Patching;
using SvarkaTurbo.Core;
using SvarkaTurbo.Threading;
using Verse;
using Verse.AI;


namespace SvarkaTurbo.Optimization
{
    public static class HarmonyFastPath
    {
        private static bool _patched;
        private static long _cacheHits;
        private static long _throttledCalls;

        private const int MaxCacheEntries = 100_000;

        private readonly record struct Timed<T>(T Val, int Exp);

        private static readonly ConcurrentDictionary<long, Timed<float>> _tempCache = new();
        private static readonly ConcurrentDictionary<long, Timed<float>> _beautyCache = new();
        private static readonly ConcurrentDictionary<long, Timed<float>> _glowCache = new();

        private static readonly ConcurrentDictionary<long, Timed<bool>> _reachCache = new();
        private static readonly ConcurrentDictionary<long, Timed<bool>> _sightCache = new();

        private static readonly ConcurrentDictionary<long, Timed<float>> _roomStatsCache = new();
        private static readonly ConcurrentDictionary<long, int> _failedBillExpire = new();
        private static readonly ConcurrentDictionary<int, int> _failedApparelExpire = new();

        private static readonly Func<Reachability, Map> _reachMapGetter =
            FastCache.CreateFieldGetter<Reachability, Map>("map");

        private static readonly Func<GlowGrid, Map> _glowMapGetter =
            FastCache.CreateFieldGetter<GlowGrid, Map>("map");

        private const int CellCoordMask = 0x7FFF;
        private const int CellXShift = 16;
        private const int CellZShift = 1;
        private const int CellMapShift = 31;

        private const int SightCoordMask = 0x3FF;
        private const int SightMapMask = 0x3FFFFF;
        private const int SightMapShift = 42;
        private const int SightStartXShift = 32;
        private const int SightStartZShift = 22;
        private const int SightEndXShift = 12;
        private const int SightEndZShift = 2;
        private const long SightSkipCellBit = 2L;

        private const int ReachCoordMask = 0x3FF;
        private const int ReachMapMask = 0x1FFFF;
        private const int ReachModeMask = 0x7;
        private const int ReachMapShift = 47;
        private const int ReachStartXShift = 37;
        private const int ReachStartZShift = 27;
        private const int ReachDestXShift = 17;
        private const int ReachDestZShift = 7;
        private const int ReachPeShift = 4;
        private const int ReachTmShift = 1;

        public static long CacheHits => Interlocked.Read(ref _cacheHits);
        public static long ThrottledCalls => Interlocked.Read(ref _throttledCalls);

        public static void ApplyIfEnabled()
        {
            if (_patched || (TurboMod.Settings != null && !TurboMod.Settings.EnableHarmonyFastPath))
                return;

            ConflictGuard.DetectMods();

            SafeLogger.RunSafe("SvarkaTurbo.HarmonyFastPath", () =>
            {
                var asm = AppDomain.CurrentDomain.GetAssemblies()
                    .FirstOrDefault(a => a.GetName().Name == "0Harmony");

                if (asm == null)
                    return;

                Type hType = asm.GetType("HarmonyLib.Harmony");
                Type hmType = asm.GetType("HarmonyLib.HarmonyMethod");

                var patch = hType?.GetMethod(
                    "Patch",
                    new[]
                    {
                        typeof(MethodBase),
                        hmType,
                        hmType,
                        hmType,
                        hmType
                    }
                );

                if (patch == null)
                    return;

                object harmony = Activator.CreateInstance(hType, "SvarkaMods.SvarkaTurbo.FastPath");
                int count = 0;

                void Bind(MethodInfo target, string pre, string post)
                {
                    if (target == null)
                        return;

                    var f = BindingFlags.NonPublic | BindingFlags.Static;

                    patch.Invoke(
                        harmony,
                        new[]
                        {
                            target,
                            pre != null
                                ? Activator.CreateInstance(hmType, typeof(HarmonyFastPath).GetMethod(pre, f))
                                : null,
                            post != null
                                ? Activator.CreateInstance(hmType, typeof(HarmonyFastPath).GetMethod(post, f))
                                : null,
                            null,
                            null
                        }
                    );

                    count++;
                }

                Bind(
                    typeof(JobGiver_Wander).GetMethod(
                        "TryGiveJob",
                        BindingFlags.NonPublic | BindingFlags.Instance
                    ),
                    null,
                    nameof(WildlifeWanderPost)
                );

                Bind(
                    typeof(JobGiver_AIFightEnemy).GetMethod(
                        "TryGiveJob",
                        BindingFlags.NonPublic | BindingFlags.Instance
                    ),
                    nameof(FightEnemyPre),
                    null
                );

                Bind(
                    typeof(WorkGiver_DoBill).GetMethod(
                        "TryFindBestBillIngredients",
                        BindingFlags.NonPublic | BindingFlags.Static
                    ),
                    nameof(DoBillPre),
                    nameof(DoBillPost)
                );

                Bind(
                    typeof(JobGiver_OptimizeApparel).GetMethod(
                        "TryGiveJob",
                        BindingFlags.NonPublic | BindingFlags.Instance
                    ),
                    nameof(ApparelPre),
                    nameof(ApparelPost)
                );

                MethodInfo sightMethod = typeof(GenSight).GetMethod(
                    "LineOfSight",
                    BindingFlags.Public | BindingFlags.Static,
                    null,
                    new[]
                    {
                        typeof(IntVec3),
                        typeof(IntVec3),
                        typeof(Map),
                        typeof(bool),
                        typeof(Func<IntVec3, bool>),
                        typeof(int),
                        typeof(int)
                    },
                    null
                );

                Bind(sightMethod, nameof(SightPre), nameof(SightPost));

                if (!ConflictGuard.HasPerformanceGirl)
                {
                    Bind(
                        typeof(GenTemperature).GetMethod(
                            "GetTemperatureForCell",
                            new[] { typeof(IntVec3), typeof(Map) }
                        ),
                        nameof(TempPre),
                        nameof(TempPost)
                    );

                    Bind(
                        typeof(BeautyUtility).GetMethod(
                            "AverageBeautyPerceptible",
                            new[] { typeof(IntVec3), typeof(Map) }
                        ),
                        nameof(BeautyPre),
                        nameof(BeautyPost)
                    );

                    Bind(
                        typeof(GlowGrid).GetMethod(
                            "GroundGlowAt",
                            new[] { typeof(IntVec3), typeof(bool) }
                        ),
                        nameof(GlowPre),
                        nameof(GlowPost)
                    );
                }

                if (ConflictGuard.AllowStatAndReachCache && _reachMapGetter != null)
                {
                    Bind(
                        typeof(Reachability).GetMethod(
                            "CanReach",
                            new[]
                            {
                                typeof(IntVec3),
                                typeof(LocalTargetInfo),
                                typeof(PathEndMode),
                                typeof(TraverseParms)
                            }
                        ),
                        nameof(ReachPre),
                        nameof(ReachPost)
                    );
                }

                Bind(
                    typeof(Room).GetMethod(
                        "GetStat",
                        new[] { typeof(StatDef) }
                    ),
                    nameof(RoomStatsPre),
                    nameof(RoomStatsPost)
                );

                _patched = true;

                SafeLogger.Info($"[SvarkaTurbo v2.3.0] Fast-Path активен: ускорителей = {count}.");
            });
        }

        private static int CurrentTick => Find.TickManager?.TicksGame ?? 0;

        private static bool TryCellKey(int mapId, IntVec3 c, out long key)
        {
            key = 0;

            if (mapId < 0 || c.x < 0 || c.z < 0 || c.x > CellCoordMask || c.z > CellCoordMask)
                return false;

            key = ((long)mapId << CellMapShift)
                | ((long)(c.x & CellCoordMask) << CellXShift)
                | ((long)(c.z & CellCoordMask) << CellZShift)
                | 1L;

            return true;
        }

        private static bool TrySightKey(int mapId, IntVec3 start, IntVec3 end, bool skipFirstCell, out long key)
        {
            key = 0;

            if (mapId < 0 || mapId > SightMapMask)
                return false;

            if (start.x < 0 || start.x > SightCoordMask ||
                                start.z < 0 || start.z > SightCoordMask ||
                end.x < 0 || end.x > SightCoordMask ||
                end.z < 0 || end.z > SightCoordMask)
            {
                return false;
            }

            key = ((long)(mapId & SightMapMask) << SightMapShift)
                | ((long)(start.x & SightCoordMask) << SightStartXShift)
                | ((long)(start.z & SightCoordMask) << SightStartZShift)
                | ((long)(end.x & SightCoordMask) << SightEndXShift)
                | ((long)(end.z & SightCoordMask) << SightEndZShift)
                | (skipFirstCell ? SightSkipCellBit : 0L)
                | 1L;

            return true;
        }

        private static bool TryReachKey(
            int mapId,
            IntVec3 start,
            LocalTargetInfo dest,
            PathEndMode peMode,
            TraverseMode traverseMode,
            out long key)
        {
            key = 0;

            if (mapId < 0 || mapId > ReachMapMask)
                return false;

            if (!dest.IsValid)
                return false;

            IntVec3 destCell = dest.Cell;

            if (start.x < 0 || start.x > ReachCoordMask ||
                start.z < 0 || start.z > ReachCoordMask ||
                destCell.x < 0 || destCell.x > ReachCoordMask ||
                destCell.z < 0 || destCell.z > ReachCoordMask)
            {
                return false;
            }

            int pe = (int)peMode;
            int tm = (int)traverseMode;

            if (pe < 0 || pe > ReachModeMask || tm < 0 || tm > ReachModeMask)
                return false;

            key = ((long)(mapId & ReachMapMask) << ReachMapShift)
                | ((long)(start.x & ReachCoordMask) << ReachStartXShift)
                | ((long)(start.z & ReachCoordMask) << ReachStartZShift)
                | ((long)(destCell.x & ReachCoordMask) << ReachDestXShift)
                | ((long)(destCell.z & ReachCoordMask) << ReachDestZShift)
                | ((long)(pe & ReachModeMask) << ReachPeShift)
                | ((long)(tm & ReachModeMask) << ReachTmShift)
                | 1L;

            return true;
        }

        private static long MakeCompositeKey(int a, int b)
        {
            return ((long)(a & 0x7FFFFFFF) << 32)
                 | ((long)(b & 0x7FFFFFFF) << 1)
                 | 1L;
        }

        private static bool TryGet<T>(ConcurrentDictionary<long, Timed<T>> map, long key, out T val)
        {
            int now = CurrentTick;

            if (map.TryGetValue(key, out var e) && now < e.Exp)
            {
                val = e.Val;
                Interlocked.Increment(ref _cacheHits);
                return true;
            }

            val = default;
            return false;
        }

        private static void Put<T>(ConcurrentDictionary<long, Timed<T>> map, long key, T val, int ttl)
        {
            if (map.Count > MaxCacheEntries)
                map.Clear();

            int now = CurrentTick;
            int exp = now + ttl;

            if (exp < now)
                exp = int.MaxValue;

            map[key] = new Timed<T>(val, exp);
        }

        private static void WildlifeWanderPost(Pawn pawn, Job __result)
        {
            if (__result == null || pawn?.Map == null)
                return;

            if (pawn.RaceProps != null && pawn.RaceProps.Animal)
            {
                if (pawn.Faction == Faction.OfPlayer)
                {
                    __result.collideWithPawns = false;
                }
                else if (AsyncWildlifeGrid.IsDistantWild(pawn.Map.uniqueID, pawn.thingIDNumber))
                {
                    __result.collideWithPawns = false;

                    int interval = Math.Max(__result.expiryInterval, 240);
                    __result.expiryInterval = interval > int.MaxValue / 2
                        ? int.MaxValue
                        : interval * 2;

                    Interlocked.Increment(ref _throttledCalls);
                }
            }
        }

        private static bool FightEnemyPre(Pawn pawn, ref Job __result)
        {
            if (pawn?.Map == null || pawn.Faction != Faction.OfPlayer)
                return true;

            if (!AsyncThreatGrid.TryGetNearestThreatDistSq(
                    pawn.Map.uniqueID,
                    pawn.thingIDNumber,
                    out int distSq))
            {
                return true;
            }

            int thresholdSq = AsyncThreatGrid.GetAdaptiveThresholdSq(pawn.Map.uniqueID);
            int now = CurrentTick;

            if (distSq > thresholdSq && (((long)now + pawn.thingIDNumber) % 2L) != 0L)
            {
                __result = null;
                Interlocked.Increment(ref _throttledCalls);
                return false;
            }

            return true;
        }

        private static bool DoBillPre(Bill bill, Pawn pawn, ref bool __result, ref long __state)
        {
            __state = 0;

            if (bill == null || pawn?.Map == null)
                return true;

                        long key = MakeCompositeKey(
                pawn.Map.uniqueID,
                bill.GetUniqueLoadID().GetHashCode()
            );

            if (_failedBillExpire.TryGetValue(key, out int exp) && CurrentTick < exp)
            {
                __result = false;
                Interlocked.Increment(ref _cacheHits);
                return false;
            }


            __state = key;
            return true;
        }

        private static void DoBillPost(bool __result, long __state)
        {
            if (__state == 0)
                return;

            if (__result)
            {
                _failedBillExpire.TryRemove(__state, out _);
            }
            else
            {
                if (_failedBillExpire.Count > MaxCacheEntries)
                    _failedBillExpire.Clear();

                _failedBillExpire[__state] = CurrentTick + 45;
            }
        }

        private static bool ApparelPre(Pawn pawn, ref Job __result, ref int __state)
        {
            __state = 0;

            if (pawn == null)
                return true;

            if (_failedApparelExpire.TryGetValue(pawn.thingIDNumber, out int exp) && CurrentTick < exp)
            {
                __result = null;
                Interlocked.Increment(ref _cacheHits);
                return false;
            }

            __state = pawn.thingIDNumber;
            return true;
        }

        private static void ApparelPost(Job __result, int __state)
        {
            if (__state == 0)
                return;

            if (__result == null)
            {
                if (_failedApparelExpire.Count > MaxCacheEntries)
                    _failedApparelExpire.Clear();

                _failedApparelExpire[__state] = CurrentTick + 150;
            }
            else
            {
                _failedApparelExpire.TryRemove(__state, out _);
            }
        }

        private static bool SightPre(
            IntVec3 start,
            IntVec3 end,
            Map map,
            bool skipFirstCell,
            Func<IntVec3, bool> validator,
            int halfXOffset,
            int halfZOffset,
            ref bool __result,
            ref long __state)
        {
            __state = 0;

            if (map == null || validator != null || halfXOffset != 0 || halfZOffset != 0)
                return true;

            if (!TrySightKey(map.uniqueID, start, end, skipFirstCell, out long key))
                return true;

            __state = key;
            return !TryGet(_sightCache, key, out __result);
        }

        private static void SightPost(bool __result, long __state)
        {
            if (__state != 0)
                Put(_sightCache, __state, __result, 18);
        }

        private static bool TempPre(IntVec3 c, Map map, ref float __result, ref long __state)
        {
            __state = 0;

            if (map == null)
                return true;

            if (!TryCellKey(map.uniqueID, c, out long key))
                return true;

            __state = key;
            return !TryGet(_tempCache, key, out __result);
        }

        private static void TempPost(float __result, long __state)
        {
            if (__state != 0)
                Put(_tempCache, __state, __result, 30);
        }

        private static bool BeautyPre(IntVec3 c, Map map, ref float __result, ref long __state)
        {
            __state = 0;

            if (map == null)
                return true;

            if (!TryCellKey(map.uniqueID, c, out long key))
                return true;

            __state = key;
            return !TryGet(_beautyCache, key, out __result);
        }

        private static void BeautyPost(float __result, long __state)
        {
            if (__state != 0)
                Put(_beautyCache, __state, __result, 60);
        }

        private static bool GlowPre(
            GlowGrid __instance,
            IntVec3 c,
            bool ignoreCavePlants,
            ref float __result,
            ref long __state)
        {
            __state = 0;

            if (__instance == null || ignoreCavePlants)
                return true;

            Map map = _glowMapGetter?.Invoke(__instance);

            if (map == null)
                return true;

            if (!TryCellKey(map.uniqueID, c, out long key))
                return true;

            __state = key;
            return !TryGet(_glowCache, key, out __result);
        }

        private static void GlowPost(float __result, long __state)
        {
            if (__state != 0)
                Put(_glowCache, __state, __result, 45);
        }

        private static bool ReachPre(
            Reachability __instance,
            IntVec3 start,
            LocalTargetInfo dest,
            PathEndMode peMode,
            TraverseParms traverseParams,
            ref bool __result,
                        ref long __state)
        {
            __state = 0;

            if (traverseParams.pawn != null || !dest.IsValid || __instance == null)
                return true;

            Map map = _reachMapGetter?.Invoke(__instance);

            if (map == null)
                return true;

            if (!TryReachKey(
                    map.uniqueID,
                    start,
                    dest,
                    peMode,
                    traverseParams.mode,
                    out long key))
            {
                return true;
            }

            __state = key;
            return !TryGet(_reachCache, key, out __result);
        }

        private static void ReachPost(bool __result, long __state)
        {
            if (__state != 0)
                Put(_reachCache, __state, __result, 45);
        }

        private static bool RoomStatsPre(Room __instance, StatDef stat, ref float __result, ref long __state)
        {
            __state = 0;

            if (__instance == null || stat == null)
                return true;

            __state = MakeCompositeKey(__instance.ID, stat.shortHash);
            return !TryGet(_roomStatsCache, __state, out __result);
        }

        private static void RoomStatsPost(float __result, long __state)
        {
            if (__state == 0)
                return;

            int ttl = TurboMod.Settings?.GetRoomStatsCacheTicks() ?? 45;
            Put(_roomStatsCache, __state, __result, ttl);
        }

        private static void Sweep<T>(ConcurrentDictionary<long, Timed<T>> map, int now)
        {
            foreach (var kv in map)
            {
                if (now >= kv.Value.Exp)
                    map.TryRemove(kv.Key, out _);
            }
        }

        public static void CleanupExpired(int now)
        {
            if (now <= 0)
                return;

            Sweep(_tempCache, now);
            Sweep(_beautyCache, now);
            Sweep(_glowCache, now);
            Sweep(_reachCache, now);
            Sweep(_sightCache, now);
            Sweep(_roomStatsCache, now);

            foreach (var kv in _failedBillExpire)
            {
                if (now >= kv.Value)
                    _failedBillExpire.TryRemove(kv.Key, out _);
            }

            foreach (var kv in _failedApparelExpire)
            {
                if (now >= kv.Value)
                    _failedApparelExpire.TryRemove(kv.Key, out _);
            }
        }

        public static void ClearCaches()
        {
            _tempCache.Clear();
            _beautyCache.Clear();
            _glowCache.Clear();
            _reachCache.Clear();
            _sightCache.Clear();
            _roomStatsCache.Clear();

            _failedBillExpire.Clear();
            _failedApparelExpire.Clear();
        }
    }
}


