using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 배치 방식 ③: 자유 배치. 칸 없이 배치 구역 안 아무 데나 놓는다. 겹침만 막는다.
    // - 부대 하나는 반지름 footprintRadius인 원을 차지한다. 두 부대 중심이 지름보다 가까우면 겹친다.
    // - 구역은 지형 정점 간격(0.5m) 타일로 나눠 이어진 면으로 보여 준다. 부대 원 전체가 구역 안에 있어야 놓을 수 있다.
    // - 둑은 둑 위치(DamPoint) 둘레 damRadius 안을 가리키면 그 위치에 딱 맞춰 놓는다.
    // - 방향은 8방향(45도).
    public class FreePlacementLayout : PlacementLayout
    {
        public float footprintRadius = 0.45f;
        public float damRadius = 0.6f;

        protected const float OverlayLift = 0f;
        protected const float HoverLift = 0.04f;
        const int DiscSegments = 24;
        const int DiscRings = 3;

        CellZone[,] tiles;
        float tile;
        Vector2 origin;
        GameObject overlay;
        MeshFilter hoverFilter;
        MeshRenderer hoverRenderer;
        Mesh hoverMesh;
        PlacementSlot? lastHover;
        Material hoverOk, hoverBad;

        static bool SameShape(PlacementSlot a, PlacementSlot b) =>
            Flat(a.position - b.position).sqrMagnitude < 1e-6f && Mathf.Approximately(a.yaw, b.yaw)
            && a.Columns == b.Columns && a.zone == b.zone && a.onGrid == b.onGrid;

        public override string DisplayName => "자유 배치";
        public override float DirectionStep => 45f;

        protected override void OnBuild()
        {
            // 지형 정점에 맞춘 타일. 타일 가장자리가 지형 정점이라 덮개가 지형을 뚫고 나오지 않는다.
            tile = LowPolyTerrain.SizeX / LowPolyTerrain.SegX;
            origin = new Vector2(-LowPolyTerrain.SizeX * 0.5f, -LowPolyTerrain.SizeZ * 0.5f);
            tiles = new CellZone[LowPolyTerrain.SegX, LowPolyTerrain.SegZ];
            for (int i = 0; i < LowPolyTerrain.SegX; i++)
            for (int j = 0; j < LowPolyTerrain.SegZ; j++)
            {
                float x0 = origin.x + i * tile, z0 = origin.y + j * tile;
                var center = new Vector3(x0 + tile * 0.5f, 0f, z0 + tile * 0.5f);
                var corners = new[]
                {
                    new Vector3(x0, 0, z0), new Vector3(x0 + tile, 0, z0),
                    new Vector3(x0, 0, z0 + tile), new Vector3(x0 + tile, 0, z0 + tile),
                };
                tiles[i, j] = Zones.Classify(center, corners, false);
            }

            BuildOverlay();
            BuildHover();
        }

        // ---------- 자리 ----------

        public override bool TrySnap(Vector3 worldPoint, PlaceableKind kind, out PlacementSlot slot)
        {
            slot = default;
            if (Mathf.Abs(worldPoint.x) > LowPolyTerrain.SizeX * 0.5f || Mathf.Abs(worldPoint.z) > LowPolyTerrain.SizeZ * 0.5f) return false;

            var dam = Zones.DamPoint;
            if (Flat(worldPoint - dam).sqrMagnitude <= damRadius * damRadius)
            {
                slot = new PlacementSlot { position = OnGround(dam), yaw = DefaultYaw, zone = CellZone.DamSlot };
                return true;
            }

            slot = new PlacementSlot { position = OnGround(worldPoint), yaw = DefaultYaw, zone = FootprintZone(worldPoint) };
            return true;
        }

        public override bool Overlaps(PlacementSlot a, PlacementSlot b)
        {
            float d = footprintRadius * 2f;
            return Flat(a.position - b.position).sqrMagnitude < d * d;
        }

        public override bool Hit(PlacementSlot placed, Vector3 worldPoint)
        {
            float r = placed.zone == CellZone.DamSlot ? damRadius : footprintRadius;
            return Flat(placed.position - worldPoint).sqrMagnitude <= r * r;
        }

        // 부대 원의 구역: 가운데 타일의 구역. 원 둘레 8곳 중 하나라도 배치 불가 타일이면 놓을 수 없다.
        protected CellZone FootprintZone(Vector3 p)
        {
            var zone = TileZone(p.x, p.z);
            if (zone == CellZone.None) return CellZone.None;
            for (int k = 0; k < 8; k++)
            {
                float a = k * Mathf.PI * 0.25f;
                if (TileZone(p.x + Mathf.Cos(a) * footprintRadius, p.z + Mathf.Sin(a) * footprintRadius) == CellZone.None)
                    return CellZone.None;
            }
            return zone;
        }

        protected CellZone TileZone(float x, float z)
        {
            int i = Mathf.FloorToInt((x - origin.x) / tile), j = Mathf.FloorToInt((z - origin.y) / tile);
            if (i < 0 || j < 0 || i >= tiles.GetLength(0) || j >= tiles.GetLength(1)) return CellZone.None;
            return tiles[i, j];
        }

        protected static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        protected static Vector3 OnGround(Vector3 p) => new Vector3(p.x, LowPolyTerrain.Height(p.x, p.z), p.z);

        // ---------- 시각화 ----------

        void BuildOverlay()
        {
            var verts = new List<Vector3>();
            var subs = new[] { new List<int>(), new List<int>(), new List<int>() };

            for (int i = 0; i < tiles.GetLength(0); i++)
            for (int j = 0; j < tiles.GetLength(1); j++)
            {
                var zone = tiles[i, j];
                if (zone == CellZone.None) continue;
                int sub = zone == CellZone.Bank ? 0 : 1;
                float x0 = origin.x + i * tile, x1 = x0 + tile, z0 = origin.y + j * tile, z1 = z0 + tile;
                int s = verts.Count;
                // 대각선을 지형 삼각형(p00-p11)과 같게 둬야 면이 지형과 나란히 놓인다.
                verts.Add(new Vector3(x0, DrapeY(x0, z0, zone) + OverlayLift, z0));
                verts.Add(new Vector3(x0, DrapeY(x0, z1, zone) + OverlayLift, z1));
                verts.Add(new Vector3(x1, DrapeY(x1, z1, zone) + OverlayLift, z1));
                verts.Add(new Vector3(x1, DrapeY(x1, z0, zone) + OverlayLift, z0));
                subs[sub].AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
            }

            AppendDamSlot(verts, subs[2]);

            var mesh = new Mesh { name = "FreePlacementOverlay" };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.subMeshCount = 3;
            for (int k = 0; k < 3; k++) mesh.SetTriangles(subs[k], k);
            mesh.RecalculateNormals();

            overlay = new GameObject("FreeOverlay");
            overlay.transform.SetParent(transform, false);
            overlay.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = overlay.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            // 정사각 격자와 같은 구역 색
            mr.sharedMaterials = new[]
            {
                LowPolyMaterials.GetTransparent(0xFFF2B0, 0.32f),
                LowPolyMaterials.GetTransparent(0x1D9E75, 0.45f),
                LowPolyMaterials.GetTransparent(0xEF9F27, 0.65f),
            };
        }

        // 둑 자리 표시. 자유 배치는 둑 위치 둘레 원.
        protected virtual void AppendDamSlot(List<Vector3> verts, List<int> tris) =>
            AppendDisc(Zones.DamPoint, damRadius, CellZone.DamSlot, OverlayLift, verts, tris);

        // 마우스 강조 모양. 자유 배치는 부대 원(둑이면 둑 자리 원).
        protected virtual void AppendHoverShape(PlacementSlot s, float lift, List<Vector3> verts, List<int> tris)
        {
            float radius = s.zone == CellZone.DamSlot ? damRadius : footprintRadius;
            AppendDisc(s.position, radius, s.zone, lift, verts, tris);
        }

        // 지형 위에 덮는 원. 가운데에서 바깥으로 DiscRings개의 고리, 고리마다 DiscSegments개의 점.
        protected static void AppendDisc(Vector3 center, float radius, CellZone zone, float lift, List<Vector3> verts, List<int> tris)
        {
            int start = verts.Count;
            verts.Add(new Vector3(center.x, DrapeY(center.x, center.z, zone) + lift, center.z));
            for (int ring = 1; ring <= DiscRings; ring++)
            {
                float r = radius * ring / DiscRings;
                for (int k = 0; k < DiscSegments; k++)
                {
                    float a = k * Mathf.PI * 2f / DiscSegments;
                    float x = center.x + Mathf.Cos(a) * r, z = center.z + Mathf.Sin(a) * r;
                    verts.Add(new Vector3(x, DrapeY(x, z, zone) + lift, z));
                }
            }
            int RingIndex(int ring, int k) => start + 1 + (ring - 1) * DiscSegments + (k % DiscSegments);

            // 각도가 +x에서 +z로 커지므로(위에서 보면 반시계) 앞면이 위를 보도록 역순으로 잇는다.
            for (int k = 0; k < DiscSegments; k++)
                tris.AddRange(new[] { start, RingIndex(1, k + 1), RingIndex(1, k) });
            for (int ring = 1; ring < DiscRings; ring++)
            for (int k = 0; k < DiscSegments; k++)
            {
                int a0 = RingIndex(ring, k), a1 = RingIndex(ring, k + 1);
                int b0 = RingIndex(ring + 1, k), b1 = RingIndex(ring + 1, k + 1);
                tris.AddRange(new[] { a0, a1, b1, a0, b1, b0 });
            }
        }

        void BuildHover()
        {
            var go = new GameObject("HoverDisc");
            go.transform.SetParent(transform, false);
            hoverMesh = new Mesh { name = "HoverDisc" };
            hoverFilter = go.AddComponent<MeshFilter>();
            hoverFilter.sharedMesh = hoverMesh;
            hoverRenderer = go.AddComponent<MeshRenderer>();
            hoverRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            hoverRenderer.receiveShadows = false;
            hoverOk = LowPolyMaterials.GetTransparent(0xFFFFFF, 0.55f);
            hoverBad = LowPolyMaterials.GetTransparent(0xE24B4A, 0.55f);
            go.SetActive(false);
        }

        public override void ShowHover(PlacementSlot? slot, bool ok)
        {
            if (hoverFilter == null) return;
            var go = hoverFilter.gameObject;
            if (!slot.HasValue)
            {
                go.SetActive(false);
                return;
            }
            var s = slot.Value;
            // 마우스를 따라 움직이므로 자리(위치·방향·폭·구역)가 바뀔 때만 지형에 다시 덮는다.
            if (!lastHover.HasValue || !SameShape(lastHover.Value, s))
            {
                var verts = new List<Vector3>();
                var tris = new List<int>();
                AppendHoverShape(s, HoverLift, verts, tris);
                hoverMesh.Clear();
                hoverMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                hoverMesh.SetVertices(verts);
                hoverMesh.SetTriangles(tris, 0);
                hoverMesh.RecalculateNormals();
                hoverMesh.RecalculateBounds();
                lastHover = s;
            }
            hoverRenderer.sharedMaterial = ok ? hoverOk : hoverBad;
            go.SetActive(true);
        }

        public override void SetVisible(bool visible)
        {
            if (overlay != null) overlay.SetActive(visible);
            if (!visible) ShowHover(null, false);
        }
    }
}
