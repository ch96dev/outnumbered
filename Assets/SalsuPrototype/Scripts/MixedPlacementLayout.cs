using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 배치 방식 ④: 혼합. 부대는 자유 배치 + 방향·폭, 구조물(지금은 둑만)은 1m 격자 칸에 맞춘다.
    // - 부대 자리는 원 대신 방향·폭에 따라 돌아간 직사각형이다 (SquadFormation.HalfExtents).
    //   직사각형 둘레 점이 모두 구역 안이어야 놓을 수 있고, 겹침은 직사각형끼리 판정한다.
    // - 구조물은 정사각 격자와 같은 1m 칸(원점 -13, -9)에 놓는다. 둑은 둑 위치가 들어 있는 칸.
    // - 구역 표시는 자유 배치와 같은 이어진 면, 둑 자리만 격자 칸으로 그린다.
    public class MixedPlacementLayout : FreePlacementLayout
    {
        public float cellSize = 1f;
        public Vector2 gridOrigin = new Vector2(-13f, -9f);

        public override string DisplayName => "혼합";
        public override bool SupportsWidth => true;

        // ---------- 자리 ----------

        public override bool TrySnap(Vector3 worldPoint, PlaceableKind kind, out PlacementSlot slot)
        {
            slot = default;
            if (Mathf.Abs(worldPoint.x) > LowPolyTerrain.SizeX * 0.5f || Mathf.Abs(worldPoint.z) > LowPolyTerrain.SizeZ * 0.5f) return false;

            if (IsStructure(kind))
            {
                var c = WorldToCell(worldPoint);
                var center = OnGround(CellCenter(c));
                // 구조물 구역 규칙은 아직 둑 자리 하나뿐이다. 목책·말뚝 등이 생기면 여기서 칸 구역을 정한다.
                var zone = c == WorldToCell(Zones.DamPoint) ? CellZone.DamSlot : CellZone.None;
                slot = new PlacementSlot { position = center, yaw = DefaultYaw, zone = zone, key = c, onGrid = true };
                return true;
            }

            slot = new PlacementSlot { position = OnGround(worldPoint), yaw = DefaultYaw, columns = SquadFormation.DefaultColumns };
            slot = Evaluate(slot);
            return true;
        }

        static bool IsStructure(PlaceableKind kind) => kind == PlaceableKind.Dam;

        // 부대 직사각형 둘레(꼭짓점 4 + 변 가운데 4)가 모두 구역 안이어야 한다. 구역 종류는 가운데로 정한다.
        public override PlacementSlot Evaluate(PlacementSlot slot)
        {
            if (slot.onGrid) return slot;
            var p = slot.position;
            var zone = TileZone(p.x, p.z);
            if (zone != CellZone.None)
            {
                foreach (var q in RectOutline(slot))
                    if (TileZone(q.x, q.z) == CellZone.None) { zone = CellZone.None; break; }
            }
            // 둑 칸 위에는 부대를 둘 수 없다 (둑 칸은 강 안이라 보통 구역 밖이다).
            if (zone != CellZone.None && WorldToCell(p) == WorldToCell(Zones.DamPoint)) zone = CellZone.DamSlot;
            slot.zone = zone;
            return slot;
        }

        public override bool Overlaps(PlacementSlot a, PlacementSlot b)
        {
            if (a.onGrid && b.onGrid) return a.key == b.key;
            return RectsOverlap(Rect(a), Rect(b));
        }

        public override bool Hit(PlacementSlot placed, Vector3 worldPoint)
        {
            if (placed.onGrid) return WorldToCell(worldPoint) == placed.key;
            var r = Rect(placed);
            var d = Flat(worldPoint - r.center);
            return Mathf.Abs(Vector3.Dot(d, r.right)) <= r.half.x && Mathf.Abs(Vector3.Dot(d, r.forward)) <= r.half.y;
        }

        // ---------- 직사각형 ----------

        // 땅 위의 돌아간 직사각형. right/forward는 단위 벡터(y = 0), half는 각 방향 반 길이.
        struct GroundRect
        {
            public Vector3 center, right, forward;
            public Vector2 half;
        }

        GroundRect Rect(PlacementSlot s)
        {
            if (s.onGrid)
                return new GroundRect { center = Flat(s.position), right = Vector3.right, forward = Vector3.forward, half = Vector2.one * (cellSize * 0.5f) };
            var rot = Quaternion.Euler(0f, s.yaw, 0f);
            return new GroundRect
            {
                center = Flat(s.position),
                right = Flat(rot * Vector3.right).normalized,
                forward = Flat(rot * Vector3.forward).normalized,
                half = SquadFormation.HalfExtents(s.Columns),
            };
        }

        IEnumerable<Vector3> RectOutline(PlacementSlot s)
        {
            var r = Rect(s);
            for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
                if (i != 0 || j != 0)
                    yield return r.center + r.right * (i * r.half.x) + r.forward * (j * r.half.y);
        }

        // 분리축 정리: 두 직사각형의 축 4개 중 하나라도 투영이 떨어져 있으면 겹치지 않는다.
        static bool RectsOverlap(GroundRect a, GroundRect b)
        {
            var d = b.center - a.center;
            foreach (var axis in new[] { a.right, a.forward, b.right, b.forward })
            {
                float ra = a.half.x * Mathf.Abs(Vector3.Dot(a.right, axis)) + a.half.y * Mathf.Abs(Vector3.Dot(a.forward, axis));
                float rb = b.half.x * Mathf.Abs(Vector3.Dot(b.right, axis)) + b.half.y * Mathf.Abs(Vector3.Dot(b.forward, axis));
                if (Mathf.Abs(Vector3.Dot(d, axis)) >= ra + rb) return false;
            }
            return true;
        }

        // ---------- 격자 ----------

        Vector2Int WorldToCell(Vector3 w) =>
            new Vector2Int(Mathf.FloorToInt((w.x - gridOrigin.x) / cellSize), Mathf.FloorToInt((w.z - gridOrigin.y) / cellSize));

        Vector3 CellCenter(Vector2Int c) =>
            new Vector3(gridOrigin.x + (c.x + 0.5f) * cellSize, 0f, gridOrigin.y + (c.y + 0.5f) * cellSize);

        // ---------- 시각화 ----------

        // 둑 자리: 둑 위치가 들어 있는 격자 칸.
        protected override void AppendDamSlot(List<Vector3> verts, List<int> tris) =>
            AppendGroundRect(Rect(new PlacementSlot { position = CellCenter(WorldToCell(Zones.DamPoint)), onGrid = true }),
                CellZone.DamSlot, OverlayLift, 0.06f, verts, tris);

        protected override void AppendHoverShape(PlacementSlot s, float lift, List<Vector3> verts, List<int> tris) =>
            AppendGroundRect(Rect(s), s.zone, lift, s.onGrid ? 0.06f : 0f, verts, tris);

        // 돌아간 직사각형을 지형 위에 덮는다. 지형 정점(0.5m)보다 촘촘하게 나눠 지형이 뚫고 나오지 않게 한다.
        static void AppendGroundRect(GroundRect r, CellZone zone, float lift, float inset, List<Vector3> verts, List<int> tris)
        {
            const float step = 0.2f;
            float hx = r.half.x - inset, hz = r.half.y - inset;
            int nx = Mathf.Max(1, Mathf.CeilToInt(hx * 2f / step)), nz = Mathf.Max(1, Mathf.CeilToInt(hz * 2f / step));
            int start = verts.Count;
            for (int i = 0; i <= nx; i++)
            for (int j = 0; j <= nz; j++)
            {
                var p = r.center + r.right * (-hx + 2f * hx * i / nx) + r.forward * (-hz + 2f * hz * j / nz);
                verts.Add(new Vector3(p.x, DrapeY(p.x, p.z, zone) + lift, p.z));
            }
            // right × forward 기준으로 (i, j)는 위에서 보면 반시계로 커지므로 시계 방향(앞면이 위)으로 잇는다.
            for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
            {
                int a = start + i * (nz + 1) + j, b = a + 1, c = a + (nz + 1), d = c + 1;
                tris.AddRange(new[] { a, b, d, a, d, c });
            }
        }
    }
}
