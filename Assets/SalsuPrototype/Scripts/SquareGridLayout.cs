using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 배치 방식 ①: 정사각 격자. 지형 위에 1m 격자를 깔고 칸 하나에 한 부대(또는 둑)를 놓는다.
    // 칸마다 구역(PlacementZoneMap)을 미리 정해 두고, 준비 단계에서만 반투명 칸과 마우스 아래 칸 강조를 보여 준다.
    public class SquareGridLayout : PlacementLayout
    {
        public float cellSize = 1f;
        public Vector2 origin = new Vector2(-13f, -9f);
        public int cols = 26;
        public int rows = 18;

        CellZone[,] zones;
        GameObject overlay;
        Transform hover;
        MeshRenderer hoverRenderer;
        Material hoverOk, hoverBad;

        public override string DisplayName => "정사각 격자";

        protected override void OnBuild()
        {
            zones = new CellZone[cols, rows];
            var damCell = WorldToCell(Zones.DamPoint);
            for (int i = 0; i < cols; i++)
            for (int j = 0; j < rows; j++)
            {
                var c = new Vector2Int(i, j);
                zones[i, j] = Zones.Classify(CellCenterFlat(c), Corners(c), c == damCell);
            }

            BuildOverlay();
            BuildHover();
        }

        // ---------- 자리 ----------

        public override bool TrySnap(Vector3 worldPoint, PlaceableKind kind, out PlacementSlot slot)
        {
            var c = WorldToCell(worldPoint);
            slot = default;
            if (!InBounds(c)) return false;
            var p = CellCenterFlat(c);
            p.y = LowPolyTerrain.Height(p.x, p.z);
            slot = new PlacementSlot { position = p, yaw = DefaultYaw, zone = zones[c.x, c.y], key = c, onGrid = true };
            return true;
        }

        public override bool Overlaps(PlacementSlot a, PlacementSlot b) => a.key == b.key;

        public override bool Hit(PlacementSlot placed, Vector3 worldPoint) => WorldToCell(worldPoint) == placed.key;

        // ---------- 좌표 변환 ----------

        Vector2Int WorldToCell(Vector3 w) =>
            new Vector2Int(Mathf.FloorToInt((w.x - origin.x) / cellSize), Mathf.FloorToInt((w.z - origin.y) / cellSize));

        bool InBounds(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < cols && c.y < rows;

        Vector3 CellCenterFlat(Vector2Int c) =>
            new Vector3(origin.x + (c.x + 0.5f) * cellSize, 0f, origin.y + (c.y + 0.5f) * cellSize);

        IEnumerable<Vector3> Corners(Vector2Int c)
        {
            float x0 = origin.x + c.x * cellSize, z0 = origin.y + c.y * cellSize;
            yield return new Vector3(x0, 0, z0);
            yield return new Vector3(x0 + cellSize, 0, z0);
            yield return new Vector3(x0, 0, z0 + cellSize);
            yield return new Vector3(x0 + cellSize, 0, z0 + cellSize);
        }

        // 지형 메시는 칸보다 촘촘하다(0.5m). 칸을 지형 정점에 맞춰 나눠야 칸 가운데로 지형이 뚫고 나오지 않는다.
        int Subdivisions => Mathf.Max(1, Mathf.RoundToInt(cellSize / (LowPolyTerrain.SizeX / LowPolyTerrain.SegX)));

        // 칸 안의 지형 정점 위치(가장자리 포함). 호버 높이를 정할 때 쓴다.
        IEnumerable<Vector3> SamplePoints(Vector2Int c)
        {
            int n = Subdivisions;
            float x0 = origin.x + c.x * cellSize, z0 = origin.y + c.y * cellSize, step = cellSize / n;
            for (int a = 0; a <= n; a++)
            for (int b = 0; b <= n; b++)
                yield return new Vector3(x0 + a * step, 0, z0 + b * step);
        }

        // ---------- 시각화 ----------

        void BuildOverlay()
        {
            var verts = new List<Vector3>();
            var subs = new[] { new List<int>(), new List<int>(), new List<int>() };
            float inset = 0.06f;
            int n = Subdivisions;
            float step = cellSize / n;

            for (int i = 0; i < cols; i++)
            for (int j = 0; j < rows; j++)
            {
                var zone = zones[i, j];
                if (zone == CellZone.None) continue;
                int sub = zone == CellZone.Bank ? 0 : zone == CellZone.Forest ? 1 : 2;

                // 칸을 n×n 조각으로 나눈다. 높이는 지형 정점 위치에서 재고, 바깥 가장자리만 안쪽으로 당겨 칸 사이 틈을 만든다.
                // 대각선 방향을 지형 삼각형(p00-p11)과 같게 둬야 면이 지형과 나란히 놓인다.
                float cx = origin.x + i * cellSize, cz = origin.y + j * cellSize;
                for (int a = 0; a < n; a++)
                for (int b = 0; b < n; b++)
                {
                    float gx0 = cx + a * step, gx1 = gx0 + step;
                    float gz0 = cz + b * step, gz1 = gz0 + step;
                    float x0 = a == 0 ? gx0 + inset : gx0, x1 = a == n - 1 ? gx1 - inset : gx1;
                    float z0 = b == 0 ? gz0 + inset : gz0, z1 = b == n - 1 ? gz1 - inset : gz1;
                    int s = verts.Count;
                    verts.Add(new Vector3(x0, DrapeY(gx0, gz0, zone), z0));
                    verts.Add(new Vector3(x0, DrapeY(gx0, gz1, zone), z1));
                    verts.Add(new Vector3(x1, DrapeY(gx1, gz1, zone), z1));
                    verts.Add(new Vector3(x1, DrapeY(gx1, gz0, zone), z0));
                    subs[sub].AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
                }
            }

            var mesh = new Mesh { name = "SquareGridOverlay" };
            mesh.SetVertices(verts);
            mesh.subMeshCount = 3;
            for (int k = 0; k < 3; k++) mesh.SetTriangles(subs[k], k);
            mesh.RecalculateNormals();

            overlay = new GameObject("GridOverlay");
            overlay.transform.SetParent(transform, false);
            overlay.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = overlay.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            // 강가 칸은 풀밭(0x86B84E)과 구분되도록 옅은 모래색, 숲 칸은 짙은 청록.
            mr.sharedMaterials = new[]
            {
                LowPolyMaterials.GetTransparent(0xFFF2B0, 0.32f),
                LowPolyMaterials.GetTransparent(0x1D9E75, 0.45f),
                LowPolyMaterials.GetTransparent(0xEF9F27, 0.65f),
            };
        }

        void BuildHover()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "HoverCell";
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = Vector3.one * cellSize;
            hover = go.transform;
            hoverRenderer = go.GetComponent<MeshRenderer>();
            hoverRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            hoverOk = LowPolyMaterials.GetTransparent(0xFFFFFF, 0.55f);
            hoverBad = LowPolyMaterials.GetTransparent(0xE24B4A, 0.55f);
            go.SetActive(false);
        }

        public override void ShowHover(PlacementSlot? slot, bool ok)
        {
            if (hover == null) return;
            if (!slot.HasValue || !InBounds(slot.Value.key))
            {
                hover.gameObject.SetActive(false);
                return;
            }
            var c = slot.Value.key;
            var zone = zones[c.x, c.y];
            float maxY = float.MinValue;
            foreach (var p in SamplePoints(c)) maxY = Mathf.Max(maxY, DrapeY(p.x, p.z, zone));
            var center = CellCenterFlat(c);
            hover.position = new Vector3(center.x, maxY + 0.02f, center.z);
            hoverRenderer.sharedMaterial = ok ? hoverOk : hoverBad;
            hover.gameObject.SetActive(true);
        }

        public override void SetVisible(bool visible)
        {
            if (overlay != null) overlay.SetActive(visible);
            if (!visible) ShowHover(null, false);
        }
    }
}
