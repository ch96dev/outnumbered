using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 강가 땅 칸에 놓은 재료·판 칸이 어떤 구조물이 되는지 모양으로 정한다 (GDD [확정] 구조물은 재료로 만든다).
    // - 나무: 상하좌우로 빈틈없이 이어진 덩어리가 목책 최소 칸 수(기본 4) 이상이면 그 덩어리 전체가 목책.
    //   그보다 작은 덩어리(한 칸씩 띄어 놓은 것 포함)의 칸은 말뚝.
    // - 파기: 이어진 판 칸 덩어리가 참호 최소 칸 수(기본 4) 이상이면 참호. 작으면 그냥 판 구덩이(구조물 아님).
    // - 흙·돌: 땅에서는 아직 구조물이 되지 않는다. 강 칸의 재료는 둑 판정(PlacementController.RefreshDam)이 따로 본다.
    public static class StructureShapes
    {
        static readonly Vector2Int[] Neighbors = { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };

        // landCells: 땅 칸 번호 → 그 칸에 놓은 항목. 돌려주는 값: 칸 번호 → 구조물 종류.
        public static Dictionary<Vector2Int, StructureType> Classify(IReadOnlyDictionary<Vector2Int, PlaceableKind> landCells)
        {
            var result = new Dictionary<Vector2Int, StructureType>();
            var seen = new HashSet<Vector2Int>();
            foreach (var pair in landCells)
            {
                if (seen.Contains(pair.Key)) continue;
                var kind = pair.Value;
                var group = Flood(pair.Key, kind, landCells, seen);

                StructureType type;
                if (kind == PlaceableKind.Wood)
                    type = group.Count >= StructureStats.Get(StructureType.Palisade).minCells ? StructureType.Palisade : StructureType.Stakes;
                else if (kind == PlaceableKind.Dig)
                    type = group.Count >= StructureStats.Get(StructureType.Trench).minCells ? StructureType.Trench : StructureType.None;
                else
                    type = StructureType.None;

                foreach (var c in group) result[c] = type;
            }
            return result;
        }

        // 같은 항목으로 상하좌우 이어진 칸 덩어리
        static List<Vector2Int> Flood(Vector2Int start, PlaceableKind kind, IReadOnlyDictionary<Vector2Int, PlaceableKind> cells, HashSet<Vector2Int> seen)
        {
            var group = new List<Vector2Int>();
            var stack = new Stack<Vector2Int>();
            stack.Push(start);
            seen.Add(start);
            while (stack.Count > 0)
            {
                var c = stack.Pop();
                group.Add(c);
                foreach (var d in Neighbors)
                {
                    var n = c + d;
                    if (seen.Contains(n) || !cells.TryGetValue(n, out var k) || k != kind) continue;
                    seen.Add(n);
                    stack.Push(n);
                }
            }
            return group;
        }
    }
}
