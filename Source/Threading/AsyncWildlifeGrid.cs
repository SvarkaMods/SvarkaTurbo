using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace SvarkaTurbo.Threading
{
    public static class AsyncWildlifeGrid
    {
        private sealed class MapDoubleBuffer
        {
            public readonly Dictionary<int, bool> BufferA = new Dictionary<int, bool>(128);
            public readonly Dictionary<int, bool> BufferB = new Dictionary<int, bool>(128);
            public Dictionary<int, bool> Active;

            public MapDoubleBuffer()
            {
                Active = BufferA;
            }
        }

        private static readonly ConcurrentDictionary<int, MapDoubleBuffer> _wildByMap = new();

        public static bool IsDistantWild(int mapId, int pawnId)
        {
            if (!_wildByMap.TryGetValue(mapId, out var db))
                return false;

            var dict = Volatile.Read(ref db.Active);
            return dict != null && dict.TryGetValue(pawnId, out bool distant) && distant;
        }

        public static Dictionary<int, bool> AcquireBackBuffer(int mapId)
        {
            var db = _wildByMap.GetOrAdd(mapId, _ => new MapDoubleBuffer());
            var active = Volatile.Read(ref db.Active);
            var back = ReferenceEquals(active, db.BufferA) ? db.BufferB : db.BufferA;
            back.Clear();
            return back;
        }

        public static void PublishBackBuffer(int mapId, Dictionary<int, bool> backBuffer)
        {
            if (backBuffer == null)
            {
                InvalidateMap(mapId);
                return;
            }

            var db = _wildByMap.GetOrAdd(mapId, _ => new MapDoubleBuffer());
            Volatile.Write(ref db.Active, backBuffer);
        }

        public static void InvalidateMap(int mapId)
        {
            _wildByMap.TryRemove(mapId, out _);
        }

        public static void ClearAll()
        {
            _wildByMap.Clear();
        }
    }
}
