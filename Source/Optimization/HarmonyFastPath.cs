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
        private static long _cacheHits, _throttledCalls;

        private readonly record struct Timed<T>(T Val, int Exp);

        private static readonly ConcurrentDictionary<long, Timed<float>> _tempCache = new(), _beautyCache = new(), _glowCache = new();
        private static readonly ConcurrentDictionary<long, Timed<bool>> _reachCache = new(), _sightCache = new();
        private static readonly ConcurrentDictionary<long, Timed<float>> _roomStatsCache = new();
        private static readonly ConcurrentDictionary<long, int> _failedBillExpire = new();
        private static readonly ConcurrentDictionary<int, int> _failedApparelExpire = new();

        private static readonly Func<Reachability, Map> _reachMapGetter = FastCache.CreateFieldGetter<Reachability, Map>("map");

        public static long CacheHits => Interlocked.Read(ref _cacheHits);
        public static long ThrottledCalls => Interlocked.Read(ref _throttledCalls);

        public static void ApplyIfEnabled()
        {
            if (_patched || (TurboMod.Settings != null && !TurboMod.Settings.EnableHarmonyFastPath)) return;
            ConflictGuard.DetectMods();
            SafeLogger.RunSafe("SvarkaTurbo.HarmonyFastPath", () =>
            {
                var asm = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "0Harmony");
                if (asm == null) return;
                Type hType = asm.GetType("HarmonyLib.Harmony"), hmType = asm.GetType("HarmonyLib.HarmonyMethod");
                var patch = hType?.GetMethod("Patch", new[] { typeof(MethodBase), hmType, hmType, hmType, hmType });
                if (patch == null) return;
                object harmony = Activator.CreateInstance(hType, "SvarkaMods.SvarkaTurbo.FastPath");
                int count = 0;
                void Bind(MethodInfo target, string pre, string post)
                {
                    if (target == null) return;
                    var f = BindingFlags.NonPublic | BindingFlags.Static;
                    patch.Invoke(harmony, new[] { target, pre != null ? Activator.CreateInstance(hmType, typeof(HarmonyFastPath).GetMethod(pre, f)) : null, post != null ? Activator.CreateInstance(hmType, typeof(HarmonyFastPath).GetMethod(post, f)) : null, null, null });
                    count++;
                }
                Bind(typeof(JobGiver_Wander).GetMethod("TryGiveJob", BindingFlags.NonPublic | BindingFlags.Instance), null, nameof(WildlifeWanderPost));
                Bind(typeof(JobGiver_AIFightEnemy).GetMethod("TryGiveJob", BindingFlags.NonPublic | BindingFlags.Instance), nameof(FightEnemyPre), null);
                Bind(typeof(WorkGiver_DoBill).GetMethod("TryFindBestBillIngredients", BindingFlags.NonPublic | BindingFlags.Static), nameof(DoBillPre), nameof(DoBillPost));
                Bind(typeof(JobGiver_OptimizeApparel).GetMethod("TryGiveJob", BindingFlags.NonPublic | BindingFlags.Instance), nameof(ApparelPre), nameof(ApparelPost));
                Bind(typeof(GenSight).GetMethods(BindingFlags.Public | BindingFlags.Static).FirstOrDefault(m => m.Name == "LineOfSight" && m.GetParameters().Length == 7), nameof(SightPre), nameof(SightPost));
                if (!ConflictGuard.HasPerformanceGirl)
                {
                    Bind(typeof(GenTemperature).GetMethod("GetTemperatureForCell", new[] { typeof(IntVec3), typeof(Map) }), nameof(TempPre), nameof(TempPost));
                    Bind(typeof(BeautyUtility).GetMethod("AverageBeautyPerceptible", new[] { typeof(IntVec3), typeof(Map) }), nameof(BeautyPre), nameof(BeautyPost));
                    Bind(typeof(GlowGrid).GetMethod("GroundGlowAt", new[] { typeof(IntVec3), typeof(bool) }), nameof(GlowPre), nameof(GlowPost));
                }
                if (ConflictGuard.AllowStatAndReachCache && _reachMapGetter != null)
                    Bind(typeof(Reachability).GetMethod("CanReach", new[] { typeof(IntVec3), typeof(LocalTargetInfo), typeof(PathEndMode), typeof(TraverseParms) }), nameof(ReachPre), nameof(ReachPost));
                // Кэш Room.GetStat — новый в v2.1
                Bind(typeof(Room).GetMethod("GetStat", new[] { typeof(StatDef) }), nameof(RoomStatsPre), nameof(RoomStatsPost));
                _patched = true;
                SafeLogger.Info($"[SvarkaTurbo v2.1] Fast-Path активен: ускорителей = {count}.");
            });
        }

        private static long Key(int id, IntVec3 c) => (((long)id << 32) | ((uint)(c.x & 0xFFFF) << 16) | (uint)(c.z & 0xFFFF)) | 1L;
        private static long SightKey(int mapId, IntVec3 s, IntVec3 e) => (((long)(mapId & 0xFF) << 56) | ((long)(s.x & 0x3FF) << 46) | ((long)(s.z & 0x3FF) << 36) | ((long)(e.x & 0x3FF) << 26) | ((long)(e.z & 0x3FF) << 16)) | 1L;
        private static long ReachKey(int mapId, IntVec3 s, LocalTargetInfo d, PathEndMode m, TraverseMode tm) => (((long)(mapId & 0xFF) << 56) | ((long)(s.x & 0x3FF) << 46) | ((long)(s.z & 0x3FF) << 36) | ((long)(d.Cell.x & 0x3FF) << 26) | ((long)(d.Cell.z & 0x3FF) << 16) | ((long)((int)m & 0xFF) << 8) | (uint)((int)tm & 0xFF)) | 1L;
        // RoomStatsKey: [roomId:32][statDefHash:32] | 1
        private static long RoomStatsKey(int roomId, int statDefHash) => (((long)roomId << 32) | (uint)statDefHash) | 1L;

        private static bool TryGet<T>(ConcurrentDictionary<long, Timed<T>> map, long key, out T val)
        {
            if (map.TryGetValue(key, out var e) && (Find.TickManager?.TicksGame ?? 0) < e.Exp)
            { val = e.Val; Interlocked.Increment(ref _cacheHits); return true; }
            val = default; return false;
        }
        private static void Put<T>(ConcurrentDictionary<long, Timed<T>> map, long key, T val, int ttl) => map[key] = new Timed<T>(val, (Find.TickManager?.TicksGame ?? 0) + ttl);

        private static void WildlifeWanderPost(Pawn pawn, Job __result)
        {
            if (__result != null && pawn?.Map != null && AsyncWildlifeGrid.IsDistantWild(pawn.Map.uniqueID, pawn.thingIDNumber))
            { __result.expiryInterval = Math.Max(__result.expiryInterval, 240) * 2; Interlocked.Increment(ref _throttledCalls); }
        }
        private static bool FightEnemyPre(Pawn pawn, ref Job __result)
        {
            if (pawn?.Map != null && pawn.Faction == Faction.OfPlayer && AsyncThreatGrid.TryGetNearestThreatDistSq(pawn.Map.uniqueID, pawn.thingIDNumber, out int distSq) && distSq > 3600 && ((Find.TickManager?.TicksGame ?? 0) + pawn.thingIDNumber) % 2 != 0)
            { __result = null; Interlocked.Increment(ref _throttledCalls); return false; }
            return true;
        }
        private static bool DoBillPre(Bill bill, Pawn pawn, ref bool __result, ref long __state)
        {
            if (bill == null || pawn?.Map == null) return true;
            long key = (((long)pawn.Map.uniqueID << 32) | (uint)bill.GetUniqueLoadID().GetHashCode()) | 1L;
            if (_failedBillExpire.TryGetValue(key, out int exp) && (Find.TickManager?.TicksGame ?? 0) < exp)
            { __result = false; Interlocked.Increment(ref _cacheHits); return false; }
            __state = key; return true;
        }
        private static void DoBillPost(bool __result, long __state) { if (__state == 0) return; if (!__result) _failedBillExpire[__state] = (Find.TickManager?.TicksGame ?? 0) + 45; else _failedBillExpire.TryRemove(__state, out _); }
        private static bool ApparelPre(Pawn pawn, ref Job __result, ref int __state)
        {
            if (pawn == null) return true;
            if (_failedApparelExpire.TryGetValue(pawn.thingIDNumber, out int exp) && (Find.TickManager?.TicksGame ?? 0) < exp)
            { __result = null; Interlocked.Increment(ref _cacheHits); return false; }
            __state = pawn.thingIDNumber; return true;
        }
        private static void ApparelPost(Job __result, int __state) { if (__state == 0) return; if (__result == null) _failedApparelExpire[__state] = (Find.TickManager?.TicksGame ?? 0) + 150; else _failedApparelExpire.TryRemove(__state, out _); }
        private static bool SightPre(IntVec3 start, IntVec3 end, Map map, Func<IntVec3, bool> validator, ref bool __result, ref long __state) => map == null || validator != null || !TryGet(_sightCache, __state = SightKey(map.uniqueID, start, end), out __result);
        private static void SightPost(bool __result, long __state) { if (__state != 0) Put(_sightCache, __state, __result, 18); }
        private static bool TempPre(IntVec3 c, Map map, ref float __result, ref long __state) => map == null || !TryGet(_tempCache, __state = Key(map.uniqueID, c), out __result);
        private static void TempPost(float __result, long __state) { if (__state != 0) Put(_tempCache, __state, __result, 30); }
        private static bool BeautyPre(IntVec3 c, Map map, ref float __result, ref long __state) => map == null || !TryGet(_beautyCache, __state = Key(map.uniqueID, c), out __result);
        private static void BeautyPost(float __result, long __state) { if (__state != 0) Put(_beautyCache, __state, __result, 60); }
        private static bool GlowPre(GlowGrid __instance, IntVec3 c, bool ignoreCavePlants, ref float __result, ref long __state) => __instance == null || ignoreCavePlants || !TryGet(_glowCache, __state = Key(__instance.GetHashCode(), c), out __result);
        private static void GlowPost(float __result, long __state) { if (__state != 0) Put(_glowCache, __state, __result, 45); }
        private static bool ReachPre(Reachability __instance, IntVec3 start, LocalTargetInfo dest, PathEndMode peMode, TraverseParms traverseParams, ref bool __result, ref long __state)
        {
            if (traverseParams.pawn != null || !dest.IsValid || __instance == null) return true;
            Map map = _reachMapGetter(__instance);
            return map == null || !TryGet(_reachCache, __state = ReachKey(map.uniqueID, start, dest, peMode, traverseParams.mode), out __result);
        }
        private static void ReachPost(bool __result, long __state) { if (__state != 0) Put(_reachCache, __state, __result, 45); }

        // ===== RoomStats кэш =====
        private static bool RoomStatsPre(Room __instance, StatDef stat, ref float __result, ref long __state)
        {
            if (__instance == null || stat == null) return true;
            __state = RoomStatsKey(__instance.ID, stat.GetHashCode());
            return !TryGet(_roomStatsCache, __state, out __result);
        }
        private static void RoomStatsPost(float __result, long __state)
        {
            if (__state != 0)
            {
                int ttl = TurboMod.Settings?.RoomStatsCacheTicks ?? 45;
                Put(_roomStatsCache, __state, __result, ttl);
            }
        }

        private static void Sweep<T>(ConcurrentDictionary<long, Timed<T>> map, int now) { foreach (var kv in map) if (now >= kv.Value.Exp) map.TryRemove(kv.Key, out _); }

        public static void CleanupExpired(int now)
        {
            if (now <= 0) return;
            Sweep(_tempCache, now); Sweep(_beautyCache, now); Sweep(_glowCache, now); Sweep(_reachCache, now); Sweep(_sightCache, now); Sweep(_roomStatsCache, now);
            foreach (var kv in _failedBillExpire) if (now >= kv.Value) _failedBillExpire.TryRemove(kv.Key, out _);
            foreach (var kv in _failedApparelExpire) if (now >= kv.Value) _failedApparelExpire.TryRemove(kv.Key, out _);
        }

        public static void ClearCaches()
        {
            _tempCache.Clear(); _beautyCache.Clear(); _glowCache.Clear(); _reachCache.Clear(); _sightCache.Clear(); _roomStatsCache.Clear();
            _failedBillExpire.Clear(); _failedApparelExpire.Clear();
        }
    }
}