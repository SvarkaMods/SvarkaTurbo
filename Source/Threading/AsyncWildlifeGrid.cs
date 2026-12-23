using System.Collections.Concurrent;

namespace SvarkaTurbo.Threading
{
    public static class AsyncWildlifeGrid
    {
        private static readonly ConcurrentDictionary<int, ConcurrentDictionary<int, bool>> _wildByMap = new();

        public static bool IsDistantWild(int mapId, int pawnId)
        {
            return _wildByMap.TryGetValue(mapId, out var mapDict) &&
                   mapDict.TryGetValue(pawnId, out bool distant) &&
                   distant;
        }

        public static void UpdateMap(int mapId, ConcurrentDictionary<int, bool> wildByPawn)
        {
            if (wildByPawn == null)
            {
                InvalidateMap(mapId);
                return;
            }

            _wildByMap[mapId] = wildByPawn;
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