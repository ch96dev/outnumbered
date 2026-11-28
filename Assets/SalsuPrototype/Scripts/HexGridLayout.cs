using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 배치 방식 ②: 육각 격자. 칸 하나에 한 부대(또는 둑)를 놓는다. 이웃 6칸까지의 거리가 모두 같다.
    // - 위아래가 평평한(flat-top) 육각이라서 6방향 중 하나가 정확히 강 쪽(-z, yaw 180)을 향한다.
    // - 칸 넓이는 정사각 격자 1칸(1m²)과 비슷하게 맞췄다 (꼭짓점 반지름 0.62m → 넓이 약 1.0m²).
    // - 좌표는 축 좌표(q, r)를 쓴다. 칸 중심: x = 1.5·size·q, z = √3·size·(r + q/2).
    public class HexGridLayout : PlacementLayout
    {
        public float size = 0.62f;                       // 가운데에서 꼭짓점까지
        public Vector2 halfExtent = new Vector2(13f, 9f); // 월드 크기 26 × 18의 절반

        const int Subdiv = 3;        // 지형에 덮을 때 삼각형 하나를 나누는 수. 지형 정점(0.5m)보다 촘촘하게.
        const float Inset = 0.06f;   // 칸 사이 틈
        // 육각 칸은 지형 정점과 줄이 맞지 않아서 볼록한 곳에서 지형이 뚫고 나온다. 정사각 격자보다 조금 더 띄운다.
        const float OverlayLift = 0.04f;

        static readonly float Sqrt3 = Mathf.Sqrt(3f);

        readonly Dictionary<Vector2Int, CellZone> zones = new Dictionary<Vector2Int, CellZone>();
        GameObject overlay;
        MeshFilter hoverFilter;
        MeshRenderer hoverRenderer;
        Mesh hoverMesh;
        Vector2Int? hoverKey;
        Material hoverOk, hoverBad;

        public override string DisplayName => "육각 격자";
        public override float DirectionStep => 60f;

        protected override void OnBuild()
        {
            var damHex = WorldToHex(Zones.DamPoint);
            int qMax = Mathf.CeilToInt(halfExtent.x / (1.5f * size)) + 1;
            int rMax = Mathf.CeilToInt(halfExtent.y / (Sqrt3 * size)) + qMax;
            for (int q = -qMax; q <= qMax; q++)
            for (int r = -rMax; r <= rMax; r++)
            {
                var h = new Vector2Int(q, r);
                var c = HexCenterFlat(h);
                // 칸 전체가 월드 안에 들어오는 것만 쓴다.
                if (Mathf.Abs(c.x) > halfExtent.x - size || Mathf.Abs(c.z) > halfExtent.y - size) continue;
                zones[h] = Zones.Classify(c, SamplePoints(h), h == damHex);
            }

            BuildOverlay();
            BuildHover();
        }

        // ---------- 자리 ----------

        public override bool TrySnap(Vector3 worldPoint, out PlacementSlot slot)
        {
            var h = WorldToHex(worldPoint);
            slot = default;
            if (!zones.TryGetValue(h, out var zone)) return false;
            var p = HexCenterFlat(h);
            p.y = LowPolyTerrain.Height(p.x, p.z);
            slot = new PlacementSlot { position = p, yaw = DefaultYaw, zone = zone, key = h };
            return true;
        }

        public override bool Overlaps(PlacementSlot a, PlacementSlot b) => a.key == b.key;

        public override bool Hit(PlacementSlot placed, Vector3 worldPoint) => WorldToHex(worldPoint) == placed.key;

        // ---------- 좌표 변환 ----------

        Vector3 HexCenterFlat(Vector2Int h) =>
            new Vector3(1.5f * size * h.x, 0f, Sqrt3 * size * (h.y + h.x * 0.5f));

        Vector2Int WorldToHex(Vector3 w)
        {
            float q = (2f / 3f * w.x) / size;
            float r = (-1f / 3f * w.x + Sqrt3 / 3f * w.z) / size;
            return CubeRound(q, r);
        }

        // 실수 축 좌표를 가장 가까운 칸으로 반올림한다 (큐브 좌표 x + y + z = 0 유지).
        static Vector2Int CubeRound(float q, float r)
        {
            float s = -q - r;
            int rq = Mathf.RoundToInt(q), rr = Mathf.RoundToInt(r), rs = Mathf.RoundToInt(s);
            float dq = Mathf.Abs(rq - q), dr = Mathf.Abs(rr - r), ds = Mathf.Abs(rs - s);
            if (dq > dr && dq > ds) rq = -rr - rs;
            else if (dr > ds) rr = -rq - rs;
            return new Vector2Int(rq, rr);
        }

        // 꼭짓점 i (0~5). flat-top이라 0번이 +x 쪽 꼭짓점이다. radius로 안쪽으로 당길 수 있다.
        Vector3 Corner(Vector3 center, int i, float radius)
        {
            float a = Mathf.Deg2Rad * 60f * i;
            return new Vector3(center.x + radius * Mathf.Cos(a), 0f, center.z + radius * Mathf.Sin(a));
        }

        // 구역 판정용 높이 측정 점: 가운데, 꼭짓점 6개, 변 가운데 6개.
        IEnumerable<Vector3> SamplePoints(Vector2Int h)
        {
            var c = HexCenterFlat(h);
            yield return c;
            for (int i = 0; i < 6; i++)
            {
                var a = Corner(c, i, size);
                yield return a;
                yield return (a + Corner(c, (i + 1) % 6, size)) * 0.5f;
            }
        }

        // ---------- 시각화 ----------

        // 칸 하나를 지형 위에 덮는 삼각형을 verts/tris에 추가한다.
        // 가운데-꼭짓점-꼭짓점 삼각형 6개를 Subdiv로 잘게 나누고, 정점마다 지형 높이를 잰다.
        void AppendHex(Vector2Int h, CellZone zone, float lift, List<Vector3> verts, List<int> tris)
        {
            var c = HexCenterFlat(h);
            float radius = size - Inset;
            for (int i = 0; i < 6; i++)
            {
                var a = Corner(c, i, radius);
                var b = Corner(c, (i + 1) % 6, radius);
                int start = verts.Count;
                // 무게중심 좌표 격자: 줄 u(0..n), 줄 안의 v(0..n-u)
                for (int u = 0; u <= Subdiv; u++)
                for (int v = 0; v <= Subdiv - u; v++)
                {
                    float fu = (float)u / Subdiv, fv = (float)v / Subdiv;
                    var p = c + (a - c) * fu + (b - c) * fv;
                    verts.Add(new Vector3(p.x, DrapeY(p.x, p.z, zone) + lift, p.z));
                }
                for (int u = 0; u < Subdiv; u++)
                for (int v = 0; v < Subdiv - u; v++)
                {
                    int i0 = start + Index(u, v), i1 = start + Index(u + 1, v), i2 = start + Index(u, v + 1);
                    // 위에서 보았을 때 시계 방향(유니티 앞면)이 되도록 순서를 맞춘다.
                    tris.AddRange(new[] { i0, i2, i1 });
                    if (v < Subdiv - u - 1)
                    {
                        int i3 = start + Index(u + 1, v + 1);
                        tris.AddRange(new[] { i1, i2, i3 });
                    }
                }
            }
        }

        // 무게중심 격자에서 (u, v) 정점의 순번
        static int Index(int u, int v)
        {
            int idx = 0;
            for (int k = 0; k < u; k++) idx += Subdiv - k + 1;
            return idx + v;
        }

        void BuildOverlay()
        {
            var verts = new List<Vector3>();
            var subs = new[] { new List<int>(), new List<int>(), new List<int>() };
            foreach (var kv in zones)
            {
                if (kv.Value == CellZone.None) continue;
                int sub = kv.Value == CellZone.Bank ? 0 : kv.Value == CellZone.Forest ? 1 : 2;
                AppendHex(kv.Key, kv.Value, OverlayLift, verts, subs[sub]);
            }

            var mesh = new Mesh { name = "HexGridOverlay" };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.subMeshCount = 3;
            for (int k = 0; k < 3; k++) mesh.SetTriangles(subs[k], k);
            mesh.RecalculateNormals();

            overlay = new GameObject("HexOverlay");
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

        void BuildHover()
        {
            var go = new GameObject("HoverHex");
            go.transform.SetParent(transform, false);
            hoverMesh = new Mesh { name = "HoverHex" };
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
            if (!slot.HasValue || !zones.TryGetValue(slot.Value.key, out var zone))
            {
                go.SetActive(false);
                return;
            }
            var h = slot.Value.key;
            if (hoverKey != h)
            {
                // 강조 칸은 지형 높이를 따라 덮어야 하므로 칸이 바뀔 때마다 다시 만든다.
                var verts = new List<Vector3>();
                var tris = new List<int>();
                AppendHex(h, zone, OverlayLift + 0.02f, verts, tris);
                hoverMesh.Clear();
                hoverMesh.SetVertices(verts);
                hoverMesh.SetTriangles(tris, 0);
                hoverMesh.RecalculateNormals();
                hoverMesh.RecalculateBounds();
                hoverKey = h;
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
