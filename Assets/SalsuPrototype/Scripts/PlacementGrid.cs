using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    public enum CellZone { None, Bank, Forest, DamSlot }

    // 지형 위에 1m 격자를 깔고, 칸마다 배치 가능 구역을 정한다.
    // - Bank: 아군 강가(평평하고 강에서 충분히 떨어진 곳)
    // - Forest: 숲 속. 여기 둔 창병은 복병이 된다
    // - DamSlot: 상류의 둑 자리(1칸)
    // 준비 단계에서만 반투명 격자와 마우스 아래 칸 강조를 보여 준다.
    public class PlacementGrid : MonoBehaviour
    {
        public float cellSize = 1f;
        public Vector2 origin = new Vector2(-13f, -9f);
        public int cols = 26;
        public int rows = 18;

        [Header("구역 규칙")]
        public float bankMinZ = 2.0f;
        public float bankMaxZ = 7.5f;
        public float minRiverDistance = 2.0f;
        public float maxHeight = 1.0f;
        public float maxSlope = 0.35f;

        CellZone[,] zones;
        Vector2Int damCell;
        GameObject overlay;
        Transform hover;
        MeshRenderer hoverRenderer;
        Material hoverOk, hoverBad;

        public Vector2Int DamCell => damCell;

        public void Build(float damX)
        {
            zones = new CellZone[cols, rows];
            damCell = WorldToCell(new Vector3(damX, 0f, LowPolyTerrain.RiverCenter(damX)));

            for (int i = 0; i < cols; i++)
            for (int j = 0; j < rows; j++)
                zones[i, j] = Classify(new Vector2Int(i, j));

            BuildOverlay();
            BuildHover();
        }

        CellZone Classify(Vector2Int c)
        {
            if (c == damCell) return CellZone.DamSlot;

            var center = CellCenterFlat(c);
            float minH = float.MaxValue, maxH = float.MinValue;
            foreach (var p in Corners(c))
            {
                float h = LowPolyTerrain.Height(p.x, p.z);
                minH = Mathf.Min(minH, h);
                maxH = Mathf.Max(maxH, h);
            }

            bool onOurBank = center.z > bankMinZ && center.z < bankMaxZ && Mathf.Abs(center.x) < 12f;
            bool farFromRiver = Mathf.Abs(center.z - LowPolyTerrain.RiverCenter(center.x)) > minRiverDistance;
            bool flat = maxH < maxHeight && (maxH - minH) < maxSlope;
            if (!(onOurBank && farFromRiver && flat)) return CellZone.None;

            bool forest = (center.x > 4.5f && center.z > 3.8f) || (center.x < -6.5f && center.z > 3.3f);
            return forest ? CellZone.Forest : CellZone.Bank;
        }

        // ---------- 좌표 변환 ----------

        public Vector2Int WorldToCell(Vector3 w) =>
            new Vector2Int(Mathf.FloorToInt((w.x - origin.x) / cellSize), Mathf.FloorToInt((w.z - origin.y) / cellSize));

        public bool InBounds(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < cols && c.y < rows;

        public CellZone Zone(Vector2Int c) => InBounds(c) ? zones[c.x, c.y] : CellZone.None;

        Vector3 CellCenterFlat(Vector2Int c) =>
            new Vector3(origin.x + (c.x + 0.5f) * cellSize, 0f, origin.y + (c.y + 0.5f) * cellSize);

        public Vector3 CellCenter(Vector2Int c)
        {
            var p = CellCenterFlat(c);
            p.y = LowPolyTerrain.Height(p.x, p.z);
            return p;
        }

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

        // 칸 위에 덮을 높이. 둑 자리는 물 위로 보이도록 최소 높이를 둔다.
        float DrapeY(float x, float z, CellZone zone)
        {
            float h = LowPolyTerrain.Height(x, z);
            if (zone == CellZone.DamSlot) h = Mathf.Max(h, -0.15f);
            return h + 0.05f;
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

            var mesh = new Mesh { name = "PlacementGridOverlay" };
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

        public void ShowHover(Vector2Int? cell, bool ok)
        {
            if (hover == null) return;
            if (!cell.HasValue || !InBounds(cell.Value))
            {
                hover.gameObject.SetActive(false);
                return;
            }
            var c = cell.Value;
            var zone = Zone(c);
            float maxY = float.MinValue;
            foreach (var p in SamplePoints(c)) maxY = Mathf.Max(maxY, DrapeY(p.x, p.z, zone));
            var center = CellCenterFlat(c);
            hover.position = new Vector3(center.x, maxY + 0.02f, center.z);
            hoverRenderer.sharedMaterial = ok ? hoverOk : hoverBad;
            hover.gameObject.SetActive(true);
        }

        public void SetVisible(bool visible)
        {
            if (overlay != null) overlay.SetActive(visible);
            if (!visible) ShowHover(null, false);
        }
    }
}
