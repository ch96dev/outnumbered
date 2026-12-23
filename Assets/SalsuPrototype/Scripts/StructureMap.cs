using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 전투 중 구조물 칸 지도. 준비 단계에 땅 칸에 놓은 재료·파기가 이룬 구조물(목책·말뚝·참호)을 칸 단위로 들고 있고,
    // 부대 이동(Squad.MoveTo)이 이 지도로 막기·감속·기병 피해를 묻는다. 수치는 StructureStats.
    // 효과는 양쪽 부대 모두에 준다 (2026-12-08 사용자 결정, GDD 구조물 절):
    // - 목책: 이동을 막는다. 적(목책 주인이 아닌 편)은 멈춰서 칸을 부수고 지나간다. 주인 편은 부수지 않고 그 앞에 선다.
    //   돌아가는 편이 더 빠르면 돌아간다 (SquadPathfinder, 2026-12-23 사용자 결정). 주인 편도 열린 길이 있으면 돌아간다.
    // - 말뚝: 지나는 동안 느려진다. 움직이는 기병이 말뚝 칸에 들어오면 피해를 받는다.
    // - 참호: 지나는 동안 느려진다. 기병은 건널 수 없다 (부술 수도 없다).
    // 둑은 기믹 장치라 여기 넣지 않는다 (Dam).
    public static class StructureMap
    {
        class Cell
        {
            public StructureType type;
            public StructureStats stats;
            public Team owner;
            public float health;
            public List<GameObject> models;
        }

        static readonly Dictionary<Vector2Int, Cell> cells = new Dictionary<Vector2Int, Cell>();
        static PlacementLayout layout;

        public static int Count => cells.Count;

        // 칸이 생기거나 부서질 때마다 바뀐다. 길찾기가 막힌 칸 지도를 다시 만들지 정한다.
        public static int Version { get; private set; }
        public static float CellSize => layout != null ? layout.cellSize : 0.5f;
        public static Vector2Int GridSize => new Vector2Int(
            Mathf.RoundToInt(LowPolyTerrain.SizeX / CellSize), Mathf.RoundToInt(LowPolyTerrain.SizeZ / CellSize));

        // 전투 시작 때 한 번 만든다. 땅 칸의 구조물만 넣는다 (재료 더미·판 구덩이·강의 재료는 효과 없음).
        public static void Build(PlacementLayout placementLayout, IEnumerable<Placement> placements, Team owner)
        {
            Clear();
            layout = placementLayout;
            foreach (var p in placements)
            {
                if (!p.IsStructure || p.slot.zone == CellZone.River) continue;
                if (p.structure != StructureType.Palisade && p.structure != StructureType.Stakes && p.structure != StructureType.Trench) continue;
                var stats = StructureStats.Get(p.structure);
                cells[p.slot.key] = new Cell { type = p.structure, stats = stats, owner = owner, health = stats.healthPerCell, models = p.models };
            }
        }

        public static void Clear()
        {
            cells.Clear();
            Version++;
            layout = null;
        }

        public static Vector2Int CellOf(Vector3 world) => layout != null ? layout.WorldToCell(world) : Vector2Int.zero;

        public static Vector3 CellCenter(Vector2Int key) => layout != null ? layout.CellCenter(key) : Vector3.zero;

        public static StructureType TypeAt(Vector2Int key) => cells.TryGetValue(key, out var c) ? c.type : StructureType.None;

        public static float HealthOf(Vector2Int key) => cells.TryGetValue(key, out var c) ? c.health : 0f;

        static bool IsCavalry(UnitClass unitClass) => unitClass == UnitClass.Cavalry;

        // 이 위치를 지나는 병종의 이동 속도 배수 (말뚝·참호 감속). 목책 칸은 막히므로 배수가 없다.
        public static float MoveMultiplier(UnitClass unitClass, Vector3 world)
        {
            if (layout == null || !cells.TryGetValue(layout.WorldToCell(world), out var c)) return 1f;
            return IsCavalry(unitClass) ? c.stats.cavalryMove : c.stats.infantryMove;
        }

        // 이 칸이 이 부대의 이동을 막는가. 목책은 모두를, 참호는 기병을 막는다.
        public static bool Blocks(Vector2Int key, UnitClass unitClass)
        {
            if (!cells.TryGetValue(key, out var c)) return false;
            return c.stats.blocksMovement || (c.stats.cavalryCannotCross && IsCavalry(unitClass));
        }

        // 막힌 칸을 부수고 지나갈 수 있는가. 남의 편 목책(내구도가 있는 칸)만 부순다.
        public static bool CanBash(Vector2Int key, Team team) =>
            cells.TryGetValue(key, out var c) && c.owner != team && c.stats.blocksMovement && c.stats.healthPerCell > 0f;

        // a와 b 사이(직선)에 team 편 목책 칸이 있는가. 0.25m 간격으로 짚어 본다.
        public static bool PalisadeBetween(Vector3 a, Vector3 b, Team team)
        {
            if (layout == null || cells.Count == 0) return false;
            var d = new Vector3(b.x - a.x, 0f, b.z - a.z);
            int n = Mathf.CeilToInt(d.magnitude / 0.25f);
            for (int i = 1; i < n; i++)
                if (cells.TryGetValue(layout.WorldToCell(a + d * (i / (float)n)), out var c) && c.owner == team && c.stats.blocksMovement)
                    return true;
            return false;
        }

        public static bool IsOwnedBy(Vector2Int key, Team team) => cells.TryGetValue(key, out var c) && c.owner == team;

        // 움직이는 기병이 이 칸에 들어올 때 받는 피해 (말뚝). 없으면 0.
        public static float ChargeDamage(Vector2Int key, UnitClass unitClass) =>
            IsCavalry(unitClass) && cells.TryGetValue(key, out var c) ? c.stats.cavalryChargeDamage : 0f;

        // 칸에 피해를 준다. 내구도가 바닥나면 칸이 부서져 모형이 사라지고 지나갈 수 있게 된다. 부서지면 true.
        public static bool Damage(Vector2Int key, float amount)
        {
            if (!cells.TryGetValue(key, out var c) || c.stats.healthPerCell <= 0f) return false;
            c.health -= amount;
            if (c.health > 0f) return false;
            foreach (var m in c.models) if (m != null) Object.Destroy(m);
            c.models.Clear();
            cells.Remove(key);
            Version++;
            return true;
        }

        // Enter Play Mode에서 도메인을 다시 불러오지 않게 설정해도 지난 Play의 구조물이 남지 않게 한다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetMap() => Clear();
    }
}
