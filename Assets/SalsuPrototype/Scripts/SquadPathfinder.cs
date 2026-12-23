using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 구조물(목책, 기병에게는 참호)에 막힌 부대가 돌아갈 길을 찾아 경유점 목록으로 돌려준다.
    // 규칙 (2026-12-23 사용자 결정, GDD 구조물 절): 돌아가는 시간과 부수고 곧장 가는 시간을 견줘 빠른 쪽을 고른다.
    // - DirectTime: 곧장 갈 때 걸리는 시간. 막는 칸이 남의 목책이면 부수는 시간을 더하고, 부술 수 없으면 무한대.
    // - FindDetour: 막는 칸을 모두 피해 가는 가장 빠른 길 (구조물 격자 0.5m 위의 A*, 비용은 시간).
    // 막힌 부대만 가끔(Squad.PlanInterval) 부른다. 막는 것이 없으면 부대는 곧장 걷는다.
    public static class SquadPathfinder
    {
        // 앞줄을 짚는 간격과 폭 여유. 실제 이동(Squad.FindBlock)이 스치는 칸을 계획에서 놓치지 않게 촘촘하고 조금 넓게 본다.
        const float SampleStep = 0.1f;
        const float SideMargin = 0.05f;
        const float EscapeGain = 0.6f;         // 구조물에 붙어 있을 때는 이 비율 이상 멀어지는 쪽으로만 빠져나온다
        const float FinalLeg = 1.25f;          // 목표 둘레 이 거리 안에서는 곧장 갈 수 있으면 도착으로 본다 (m)
        const float ClosedRiverPenalty = 15f;  // 홍수 중인 강에 들어가려면 기다려야 하므로 더하는 시간 (초)
        const int ClearRange = 3;              // 여유 거리를 재는 범위 (칸)

        // 병종별(0 = 보병, 1 = 기병) 막힌 칸과, 칸 가운데에서 가장 가까운 막힌 칸까지의 거리. 구조물이 바뀔 때만 다시 만든다.
        static readonly bool[][] blocked = new bool[2][];
        static readonly float[][] clearance = new float[2][];
        static readonly int[] builtVersion = { -1, -1 };
        static int cols, rows;

        static float[] g;
        static int[] parent, openStamp, closedStamp;
        static int stamp;
        static readonly List<KeyValuePair<float, int>> heap = new List<KeyValuePair<float, int>>();
        static readonly List<int> cellPath = new List<int>();
        static readonly HashSet<Vector2Int> seen = new HashSet<Vector2Int>();

        // 진형 앞줄을 0.4m 간격으로 짚는 점의 수 (구조물 칸 0.5m보다 촘촘하게). Squad.FindBlock과 같이 쓴다.
        public static int FrontSamples(float halfWidth) => Mathf.Max(2, Mathf.CeilToInt(halfWidth * 2f / 0.4f) + 1);

        // from에서 goal로 곧장(stopShort만큼 앞까지) 갈 때 걸리는 시간(초). isBlocked = 막는 칸이 하나라도 있다.
        public static float DirectTime(Squad squad, Vector3 from, Vector3 goal, float speed, float stopShort, out bool isBlocked)
        {
            isBlocked = false;
            var flat = new Vector3(goal.x - from.x, 0f, goal.z - from.z);
            float full = flat.magnitude, length = full - stopShort;
            if (length <= 0f || full < 1e-4f) return 0f;
            var dir = flat / full;
            var right = new Vector3(dir.z, 0f, -dir.x);
            var half = squad.HalfExtents;
            half.x += SideMargin;
            var stats = squad.stats;
            int n = FrontSamples(half.x), steps = Mathf.CeilToInt(length / SampleStep);
            seen.Clear();
            float time = 0f;
            var prev = from;
            for (int k = 0; k <= steps; k++)
            {
                var p = from + dir * Mathf.Min(k * SampleStep, length);
                if (k > 0) time += StepTime(squad, prev, p, speed);
                prev = p;
                for (int i = 0; i < n; i++)
                {
                    var cell = StructureMap.CellOf(p + dir * half.y + right * Mathf.Lerp(-half.x, half.x, i / (n - 1f)));
                    if (!StructureMap.Blocks(cell, stats.unitClass) || !seen.Add(cell)) continue;
                    isBlocked = true;
                    if (!StructureMap.CanBash(cell, squad.team)) return float.PositiveInfinity;
                    time += Mathf.Ceil(StructureMap.HealthOf(cell) / stats.attack) * stats.attackInterval;
                }
            }
            return time;
        }

        // 막는 칸을 피해 goal(에서 stopShort 안)까지 가는 가장 빠른 길. maxTime보다 오래 걸리거나 길이 없으면 false.
        // region이 0보다 크면 regionCenter에서 그 거리 안으로만 다닌다 (아군 자리 지킴).
        public static bool FindDetour(Squad squad, Vector3 goal, float speed, float stopShort, float maxTime,
            Vector3 regionCenter, float region, List<Vector3> result)
        {
            result.Clear();
            int kind = squad.stats.unitClass == UnitClass.Cavalry ? 1 : 0;
            Prepare(kind);
            var clear = clearance[kind];
            float need = squad.HalfExtents.magnitude + 0.01f;   // 진형이 어느 쪽을 보든 모서리가 닿지 않는 거리

            var startCell = StructureMap.CellOf(squad.position);
            if (!Inside(startCell)) return false;
            int start = Index(startCell);
            stamp++;
            heap.Clear();
            g[start] = 0f;
            parent[start] = -1;
            openStamp[start] = stamp;
            Push(Flat(StructureMap.CellCenter(startCell), goal) / speed, start);

            while (heap.Count > 0)
            {
                int current = Pop(out float f);
                if (closedStamp[current] == stamp) continue;
                closedStamp[current] = stamp;
                if (f >= maxTime) return false;

                var cell = new Vector2Int(current % cols, current / cols);
                var center = StructureMap.CellCenter(cell);
                if (current != start && clear[current] >= need && Reaches(squad, center, goal, speed, stopShort))
                {
                    BuildWaypoints(squad, current, start, speed, need, kind, result);
                    return result.Count > 0;
                }

                for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (dx == 0 && dz == 0) continue;
                    var nextCell = new Vector2Int(cell.x + dx, cell.y + dz);
                    if (!Inside(nextCell)) continue;
                    int next = Index(nextCell);
                    if (closedStamp[next] == stamp) continue;
                    var nextCenter = StructureMap.CellCenter(nextCell);
                    float step = Flat(center, nextCenter);
                    if (clear[next] < need && (clear[current] >= need || clear[next] < clear[current] + step * EscapeGain)) continue;
                    if (region > 0f && Flat(nextCenter, regionCenter) > region) continue;
                    float cost = g[current] + StepTime(squad, center, nextCenter, speed);
                    if (openStamp[next] == stamp && cost >= g[next]) continue;
                    openStamp[next] = stamp;
                    g[next] = cost;
                    parent[next] = current;
                    Push(cost + Mathf.Max(0f, Flat(nextCenter, goal) - stopShort) / speed, next);
                }
            }
            return false;
        }

        static bool Reaches(Squad squad, Vector3 p, Vector3 goal, float speed, float stopShort)
        {
            float dist = Flat(p, goal);
            if (dist <= stopShort) return true;
            if (dist > stopShort + FinalLeg) return false;
            DirectTime(squad, p, goal, speed, stopShort, out bool isBlocked);
            return !isBlocked;
        }

        // 칸 길을 경유점으로 줄인다. 구조물에 닿지 않고 더 느려지지도 않으면 중간 칸을 건너뛴다.
        static void BuildWaypoints(Squad squad, int end, int start, float speed, float need, int kind, List<Vector3> result)
        {
            cellPath.Clear();
            for (int c = end; c != start; c = parent[c]) cellPath.Add(c);
            cellPath.Reverse();
            var from = squad.position;
            float fromTime = 0f;
            int i = 0;
            while (i < cellPath.Count)
            {
                int best = i;
                for (int j = i + 1; j < cellPath.Count; j++)
                {
                    var p = CenterOf(cellPath[j]);
                    if (!SegmentClear(from, p, need, kind)) break;
                    if (SegmentTime(squad, from, p, speed) <= g[cellPath[j]] - fromTime + 0.3f) best = j;
                }
                from = CenterOf(cellPath[best]);
                fromTime = g[cellPath[best]];
                result.Add(from);
                i = best + 1;
            }
        }

        static bool SegmentClear(Vector3 a, Vector3 b, float need, int kind)
        {
            float length = Flat(a, b);
            int n = Mathf.Max(1, Mathf.CeilToInt(length / 0.1f));
            float prev = DistanceToBlocked(a, kind), step = length / n;
            bool free = prev >= need;
            for (int i = 1; i <= n; i++)
            {
                float d = DistanceToBlocked(Vector3.Lerp(a, b, i / (float)n), kind);
                if (d >= need) free = true;
                else if (free || d < prev + step * EscapeGain - 1e-4f) return false;
                prev = d;
            }
            return true;
        }

        static float SegmentTime(Squad squad, Vector3 a, Vector3 b, float speed)
        {
            int n = Mathf.Max(1, Mathf.CeilToInt(Flat(a, b) / SampleStep));
            float time = 0f;
            var prev = a;
            for (int i = 1; i <= n; i++)
            {
                var p = Vector3.Lerp(a, b, i / (float)n);
                time += StepTime(squad, prev, p, speed);
                prev = p;
            }
            return time;
        }

        // 짧은 한 걸음에 걸리는 시간. 지형·말뚝·참호로 느려지는 것까지 본다 (Squad.MoveTo와 같은 배수).
        static float StepTime(Squad squad, Vector3 a, Vector3 b, float speed)
        {
            var unitClass = squad.stats.unitClass;
            var terrain = CombatRules.TerrainAt(b.x, b.z);
            float rate = CombatRules.Current.MoveMultiplier(unitClass, terrain) * StructureMap.MoveMultiplier(unitClass, b);
            float time = Flat(a, b) / (speed * Mathf.Max(0.05f, rate));
            if (Squad.RiverClosed && terrain == BattleTerrain.River && CombatRules.TerrainAt(a.x, a.z) != BattleTerrain.River)
                time += ClosedRiverPenalty;
            return time;
        }

        // ---------- 막힌 칸 지도 ----------

        static void Prepare(int kind)
        {
            var size = StructureMap.GridSize;
            if (g == null || size.x != cols || size.y != rows)
            {
                cols = size.x;
                rows = size.y;
                int count = cols * rows;
                g = new float[count];
                parent = new int[count];
                openStamp = new int[count];
                closedStamp = new int[count];
                stamp = 0;
                builtVersion[0] = builtVersion[1] = -1;
            }
            if (builtVersion[kind] == StructureMap.Version) return;
            builtVersion[kind] = StructureMap.Version;

            int total = cols * rows;
            if (blocked[kind] == null || blocked[kind].Length != total)
            {
                blocked[kind] = new bool[total];
                clearance[kind] = new float[total];
            }
            var unitClass = kind == 1 ? UnitClass.Cavalry : UnitClass.Spearman;
            for (int i = 0; i < total; i++)
            {
                blocked[kind][i] = StructureMap.Blocks(new Vector2Int(i % cols, i / cols), unitClass);
                clearance[kind][i] = float.PositiveInfinity;
            }
            for (int i = 0; i < total; i++)
            {
                if (!blocked[kind][i]) continue;
                int cx = i % cols, cz = i / cols;
                for (int x = Mathf.Max(0, cx - ClearRange); x <= Mathf.Min(cols - 1, cx + ClearRange); x++)
                for (int z = Mathf.Max(0, cz - ClearRange); z <= Mathf.Min(rows - 1, cz + ClearRange); z++)
                {
                    int k = z * cols + x;
                    clearance[kind][k] = Mathf.Min(clearance[kind][k], DistanceToCell(StructureMap.CellCenter(new Vector2Int(x, z)), new Vector2Int(cx, cz)));
                }
            }
        }

        static float DistanceToBlocked(Vector3 p, int kind)
        {
            var c = StructureMap.CellOf(p);
            float best = float.PositiveInfinity;
            for (int x = Mathf.Max(0, c.x - ClearRange); x <= Mathf.Min(cols - 1, c.x + ClearRange); x++)
            for (int z = Mathf.Max(0, c.y - ClearRange); z <= Mathf.Min(rows - 1, c.y + ClearRange); z++)
                if (blocked[kind][z * cols + x]) best = Mathf.Min(best, DistanceToCell(p, new Vector2Int(x, z)));
            return best;
        }

        // p에서 칸(정사각형) 가장자리까지의 거리. 안이면 0.
        static float DistanceToCell(Vector3 p, Vector2Int cell)
        {
            var c = StructureMap.CellCenter(cell);
            float half = StructureMap.CellSize * 0.5f;
            float dx = Mathf.Max(0f, Mathf.Abs(p.x - c.x) - half), dz = Mathf.Max(0f, Mathf.Abs(p.z - c.z) - half);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        static bool Inside(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < cols && c.y < rows;
        static int Index(Vector2Int c) => c.y * cols + c.x;
        static Vector3 CenterOf(int i) => StructureMap.CellCenter(new Vector2Int(i % cols, i / cols));

        static float Flat(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        // ---------- 최소 힙 (예상 시간, 칸) ----------

        static void Push(float f, int cell)
        {
            heap.Add(new KeyValuePair<float, int>(f, cell));
            int i = heap.Count - 1;
            while (i > 0)
            {
                int p = (i - 1) / 2;
                if (heap[p].Key <= heap[i].Key) break;
                (heap[p], heap[i]) = (heap[i], heap[p]);
                i = p;
            }
        }

        static int Pop(out float f)
        {
            var top = heap[0];
            int last = heap.Count - 1;
            heap[0] = heap[last];
            heap.RemoveAt(last);
            int i = 0;
            while (true)
            {
                int l = i * 2 + 1, r = l + 1, m = i;
                if (l < heap.Count && heap[l].Key < heap[m].Key) m = l;
                if (r < heap.Count && heap[r].Key < heap[m].Key) m = r;
                if (m == i) break;
                (heap[m], heap[i]) = (heap[i], heap[m]);
                i = m;
            }
            f = top.Key;
            return top.Value;
        }
    }
}
