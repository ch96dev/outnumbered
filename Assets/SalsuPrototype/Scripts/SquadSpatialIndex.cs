using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 부대 찾기용 공간 해싱 (격자 버킷). 모든 부대를 서로 비교하는 O(n²) 탐색을 쓰지 않는다 (CLAUDE.md 성능 목표 [제안]).
    // - 맵을 CellSize 크기 칸으로 나눈 배열을 두고, 칸마다 그 안에 가운데가 있는 부대 목록을 둔다.
    //   맵 밖으로 나간 부대는 가장자리 칸에 넣는다 (거리는 실제 위치로 재므로 결과는 그대로 맞다).
    // - 부대는 만들어질 때 등록되고, 움직여서 칸이 바뀔 때만 버킷을 옮긴다 (Squad.Update → Move). 없어지면 빠진다.
    // - 반경 탐색은 반경을 덮는 칸들만 본다. 사거리 8m면 9 × 9 칸, 근접 1.2m면 2 × 2 칸.
    public static class SquadSpatialIndex
    {
        public const float CellSize = 2f;

        static float originX, originZ;
        static int cellsX, cellsZ;
        static List<Squad>[] buckets;
        static readonly Dictionary<Squad, int> cellOf = new Dictionary<Squad, int>();

        static SquadSpatialIndex() => Rebuild();

        public static int Count => cellOf.Count;

        // 지금 스테이지의 맵 크기에 맞춰 칸을 새로 나눈다 (StageDefinition.Activate). 등록된 부대는 모두 빠진다.
        public static void Rebuild()
        {
            originX = -LowPolyTerrain.SizeX * 0.5f;
            originZ = -LowPolyTerrain.SizeZ * 0.5f;
            cellsX = Mathf.CeilToInt(LowPolyTerrain.SizeX / CellSize);
            cellsZ = Mathf.CeilToInt(LowPolyTerrain.SizeZ / CellSize);
            buckets = new List<Squad>[cellsX * cellsZ];
            for (int i = 0; i < buckets.Length; i++) buckets[i] = new List<Squad>();
            cellOf.Clear();
        }

        static int CellX(float x) => Mathf.Clamp(Mathf.FloorToInt((x - originX) / CellSize), 0, cellsX - 1);
        static int CellZ(float z) => Mathf.Clamp(Mathf.FloorToInt((z - originZ) / CellSize), 0, cellsZ - 1);
        static int CellOf(Vector3 p) => CellX(p.x) + CellZ(p.z) * cellsX;

        public static void Add(Squad s)
        {
            if (cellOf.ContainsKey(s)) return;
            int c = CellOf(s.position);
            cellOf[s] = c;
            buckets[c].Add(s);
        }

        public static void Remove(Squad s)
        {
            if (!cellOf.TryGetValue(s, out int c)) return;
            cellOf.Remove(s);
            buckets[c].Remove(s);
        }

        // 부대가 움직인 뒤 부른다. 칸이 바뀌었을 때만 버킷을 옮긴다.
        public static void Move(Squad s)
        {
            if (!cellOf.TryGetValue(s, out int old)) return;
            int c = CellOf(s.position);
            if (c == old) return;
            buckets[old].Remove(s);
            cellOf[s] = c;
            buckets[c].Add(s);
        }

        public static void Clear()
        {
            foreach (var b in buckets) b.Clear();
            cellOf.Clear();
        }

        // center에서 radius 안(가운데 기준, xz 거리)에 있는 부대 중 filter를 만족하는 것을 results에 담는다.
        public static void Query(Vector3 center, float radius, List<Squad> results, System.Predicate<Squad> filter = null)
        {
            results.Clear();
            float r2 = radius * radius;
            int x0 = CellX(center.x - radius), x1 = CellX(center.x + radius);
            int z0 = CellZ(center.z - radius), z1 = CellZ(center.z + radius);
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                var list = buckets[x + z * cellsX];
                for (int i = 0; i < list.Count; i++)
                {
                    var s = list[i];
                    float dx = s.position.x - center.x, dz = s.position.z - center.z;
                    if (dx * dx + dz * dz <= r2 && (filter == null || filter(s))) results.Add(s);
                }
            }
        }

        // center에서 radius 안의 가장 가까운 부대 (없으면 null).
        public static Squad Nearest(Vector3 center, float radius, System.Predicate<Squad> filter = null) =>
            NearestCore(center, radius, null, filter);

        // 적 부대 찾기: from과 다른 편이고, 아직 싸울 수 있고, 숨어 있지 않은 부대 중 가장 가까운 것 (없으면 null).
        // 매 프레임 많이 부르므로 필터 함수를 만들지 않는다.
        public static Squad NearestEnemy(Squad from, float radius) => NearestCore(from.position, radius, from, null);

        static Squad NearestCore(Vector3 center, float radius, Squad enemyOf, System.Predicate<Squad> filter)
        {
            Squad best = null;
            float best2 = radius * radius;
            int x0 = CellX(center.x - radius), x1 = CellX(center.x + radius);
            int z0 = CellZ(center.z - radius), z1 = CellZ(center.z + radius);
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                var list = buckets[x + z * cellsX];
                for (int i = 0; i < list.Count; i++)
                {
                    var s = list[i];
                    float dx = s.position.x - center.x, dz = s.position.z - center.z;
                    float d2 = dx * dx + dz * dz;
                    if (d2 > best2) continue;
                    if (enemyOf != null && (s.team == enemyOf.team || !s.IsAlive || s.hidden)) continue;
                    if (filter != null && !filter(s)) continue;
                    best2 = d2;
                    best = s;
                }
            }
            return best;
        }
    }
}
