using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 배치 자리 하나. 배치 규칙과 병사·구조물 생성은 이 값만 본다.
    public struct PlacementSlot
    {
        public Vector3 position;   // 자리 가운데. y는 지형 높이
        public float yaw;          // 부대가 바라보는 방향(도). 180 = 적 강가(-z)
        public CellZone zone;
        public Vector2Int key;     // 격자에 놓인 자리(구조물)의 칸 번호
        public bool onGrid;        // 격자에 맞춰 놓은 자리(구조물)인지
        public int columns;        // 부대 폭(가로 열 수). 0이면 기본 폭

        public int Columns => columns > 0 ? columns : SquadFormation.DefaultColumns;
    }

    // 부대 진형. 병사 6명을 columns열로 세운다. 로컬 +z가 부대 앞.
    public static class SquadFormation
    {
        public const int Size = 6;
        public const int DefaultColumns = 3;
        public static readonly int[] ColumnOptions = { 3, 6, 2 };   // F로 이 순서대로 바꾼다: 기본 → 넓게 → 좁게

        const float SpacingX = 0.3f, SpacingZ = 0.36f;

        public static Vector3[] Offsets(int columns) => Offsets(Size, columns);

        // 병사 count명을 columns열로 세운 진형 (적 부대처럼 6명이 아닌 부대도 쓴다).
        public static Vector3[] Offsets(int count, int columns)
        {
            int rows = (count + columns - 1) / columns;
            var result = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                int c = i % columns, r = i / columns;
                result[i] = new Vector3((c - (columns - 1) * 0.5f) * SpacingX, 0f, (r - (rows - 1) * 0.5f) * SpacingZ);
            }
            return result;
        }

        // 부대가 차지하는 직사각형의 반 크기(로컬 x = 폭, 로컬 z = 깊이). 병사 몸 크기만큼 여유를 둔다.
        public static Vector2 HalfExtents(int columns) => HalfExtents(Size, columns);

        // 병사 count명을 columns열로 세운 진형의 반 크기 (Offsets(count, columns)와 같은 배치). 병사가 줄어든 부대에 쓴다.
        public static Vector2 HalfExtents(int count, int columns)
        {
            count = Mathf.Max(1, count);
            columns = Mathf.Clamp(columns, 1, count);
            int rows = (count + columns - 1) / columns;
            return new Vector2((columns - 1) * SpacingX * 0.5f + 0.2f, (rows - 1) * SpacingZ * 0.5f + 0.15f);
        }

        public static int NextColumns(int columns)
        {
            int i = System.Array.IndexOf(ColumnOptions, columns);
            return ColumnOptions[(i + 1) % ColumnOptions.Length];
        }

        // 고를 수 있는 폭이 아니면 기본 폭으로 (저장한 배치를 읽을 때)
        public static int ValidColumns(int columns) =>
            System.Array.IndexOf(ColumnOptions, columns) >= 0 ? columns : DefaultColumns;

        public static string WidthName(int columns) =>
            GameText.Get("width." + columns);
    }

    // 배치 방식: 혼합 (GDD [확정], 2026-11-28).
    // - 부대는 구역 안 아무 데나 놓는다. 자리는 방향·폭에 따라 돌아간 직사각형이고, 직사각형끼리 겹치면 안 된다.
    //   직사각형 둘레 8점이 모두 구역 안이어야 하고, 구역 종류(강가/숲)는 가운데로 정한다. 방향은 8방향(45도).
    // - 구조물 재료·파기는 0.5m 격자 칸에 놓는다. 재료는 강 칸과 강가 땅 칸(부대 구역 안), 파기는 땅 칸에만.
    // - 부대 구역은 지형 정점 간격(0.5m) 타일로 칠해 이어진 면으로 보여 준다.
    //   구조물 격자(강 칸 주황, 땅 칸 흰색)는 재료·파기를 골랐을 때만 보여 준다.
    public class PlacementLayout : MonoBehaviour
    {
        public const float DefaultYaw = 180f;
        public const float DirectionStep = 45f;

        public float cellSize = 0.5f;
        public Vector2 gridOrigin = new Vector2(-LowPolyTerrain.SizeX * 0.5f, -LowPolyTerrain.SizeZ * 0.5f);

        const float OverlayLift = 0f;
        const float HoverLift = 0.04f;
        const float CellInset = 0.03f;

        // 반투명 면끼리 그리는 순서. 구역·격자(0) 위에 힌트 칸, 마우스 강조, 부대 화살표를 차례로 그려야 색이 옅어지지 않는다.
        const int HintOrder = 1, HoverOrder = 2;
        public const int ArrowOrder = 3;

        PlacementZoneMap zones;
        CellZone[,] tiles;   // 부대 구역 (0.5m 타일)
        float tile;
        Vector2 tileOrigin;
        readonly Dictionary<int, List<Vector2Int>> riverColumns = new Dictionary<int, List<Vector2Int>>();

        GameObject groundOverlay, riverOverlay, landOverlay, hintOverlay;
        bool visible, riverGrid, landGrid;
        MeshFilter hoverFilter;
        MeshRenderer hoverRenderer;
        Mesh hoverMesh;
        PlacementSlot? lastHover;
        Material hoverOk, hoverBad;

        // 방향을 허용하는 각도로 맞춘다. 0 이상 360 미만.
        public static float SnapYaw(float yaw) => Mathf.Repeat(Mathf.Round(yaw / DirectionStep) * DirectionStep, 360f);

        // 화면 안내용 방향 이름. 월드 규약: 강과 적은 -z(180), 하류는 +x(90), 상류는 -x(270).
        // 강이 없는 스테이지는 적을 바라볼 때를 기준으로 왼쪽(+x), 오른쪽(-x)이라고 한다.
        public static string DirectionName(float yaw) =>
            GameText.Get((LowPolyTerrain.HasRiver ? "facing." : "facingField.") + Mathf.RoundToInt(SnapYaw(yaw)));

        public void Build(PlacementZoneMap zoneMap)
        {
            zones = zoneMap;

            // 부대 구역 타일. 타일 가장자리가 지형 정점이라 덮개가 지형을 뚫고 나오지 않는다.
            tile = LowPolyTerrain.SizeX / LowPolyTerrain.SegX;
            tileOrigin = new Vector2(-LowPolyTerrain.SizeX * 0.5f, -LowPolyTerrain.SizeZ * 0.5f);
            tiles = new CellZone[LowPolyTerrain.SegX, LowPolyTerrain.SegZ];
            for (int i = 0; i < LowPolyTerrain.SegX; i++)
            for (int j = 0; j < LowPolyTerrain.SegZ; j++)
            {
                float x0 = tileOrigin.x + i * tile, z0 = tileOrigin.y + j * tile;
                var center = new Vector3(x0 + tile * 0.5f, 0f, z0 + tile * 0.5f);
                var corners = new[]
                {
                    new Vector3(x0, 0, z0), new Vector3(x0 + tile, 0, z0),
                    new Vector3(x0, 0, z0 + tile), new Vector3(x0 + tile, 0, z0 + tile),
                };
                tiles[i, j] = zones.ClassifyGround(center, corners);
            }

            // 강 칸: 격자 열마다 강을 가로지르는 칸 목록
            int cols = Mathf.RoundToInt(LowPolyTerrain.SizeX / cellSize), rows = Mathf.RoundToInt(LowPolyTerrain.SizeZ / cellSize);
            for (int i = 0; i < cols; i++)
            for (int j = 0; j < rows; j++)
            {
                var c = new Vector2Int(i, j);
                if (!zones.IsRiver(CellCenter(c))) continue;
                if (!riverColumns.TryGetValue(i, out var list)) riverColumns[i] = list = new List<Vector2Int>();
                list.Add(c);
            }

            BuildOverlays();
            BuildHover();
        }

        // ---------- 자리 ----------

        // 지형 위의 점을 항목을 놓을 자리로 바꾼다. 지도 밖이면 false.
        // structure: 격자 칸에 놓는 재료·파기인지, 아니면 부대인지.
        // 부대는 기본 방향·폭으로 채운다. 바꾼 뒤에는 Evaluate로 구역을 다시 잰다.
        public bool TrySnap(Vector3 worldPoint, bool structure, out PlacementSlot slot)
        {
            slot = default;
            if (Mathf.Abs(worldPoint.x) > LowPolyTerrain.SizeX * 0.5f || Mathf.Abs(worldPoint.z) > LowPolyTerrain.SizeZ * 0.5f) return false;

            if (structure)
            {
                var c = WorldToCell(worldPoint);
                var center = CellCenter(c);
                // 강 칸, 아니면 강가 땅 칸(부대 구역과 같은 강가·숲)
                var zone = zones.IsRiver(center) ? CellZone.River : TileZone(center.x, center.z);
                slot = new PlacementSlot { position = OnGround(center), yaw = DefaultYaw, zone = zone, key = c, onGrid = true };
                return true;
            }

            slot = new PlacementSlot { position = OnGround(worldPoint), yaw = DefaultYaw, columns = SquadFormation.DefaultColumns };
            slot = Evaluate(slot);
            return true;
        }

        // 방향·폭을 바꾼 부대 자리의 구역을 다시 잰다.
        public PlacementSlot Evaluate(PlacementSlot slot)
        {
            if (slot.onGrid) return slot;
            var p = slot.position;
            var zone = TileZone(p.x, p.z);
            if (zone != CellZone.None)
            {
                foreach (var q in RectOutline(slot))
                    if (TileZone(q.x, q.z) == CellZone.None) { zone = CellZone.None; break; }
            }
            slot.zone = zone;
            return slot;
        }

        public bool Overlaps(PlacementSlot a, PlacementSlot b)
        {
            if (a.onGrid && b.onGrid) return a.key == b.key;
            return RectsOverlap(Rect(a), Rect(b));
        }

        // 이미 놓인 자리를 가리켰는지(취소·지우기용).
        public bool Hit(PlacementSlot placed, Vector3 worldPoint)
        {
            if (placed.onGrid) return WorldToCell(worldPoint) == placed.key;
            var r = Rect(placed);
            var d = Flat(worldPoint - r.center);
            return Mathf.Abs(Vector3.Dot(d, r.right)) <= r.half.x && Mathf.Abs(Vector3.Dot(d, r.forward)) <= r.half.y;
        }

        // ---------- 강 칸 (둑 판정용) ----------

        // 이 열에서 강을 가로지르는 칸들. 모두 재료로 채우면 둑이 된다.
        public IReadOnlyList<Vector2Int> RiverCellsInColumn(int column) =>
            riverColumns.TryGetValue(column, out var list) ? list : (IReadOnlyList<Vector2Int>)System.Array.Empty<Vector2Int>();

        public float ColumnCenterX(int column) => gridOrigin.x + (column + 0.5f) * cellSize;

        public int ColumnOf(float x) => Mathf.FloorToInt((x - gridOrigin.x) / cellSize);

        public Vector2Int WorldToCell(Vector3 w) =>
            new Vector2Int(Mathf.FloorToInt((w.x - gridOrigin.x) / cellSize), Mathf.FloorToInt((w.z - gridOrigin.y) / cellSize));

        public Vector3 CellCenter(Vector2Int c) =>
            new Vector3(gridOrigin.x + (c.x + 0.5f) * cellSize, 0f, gridOrigin.y + (c.y + 0.5f) * cellSize);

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

        CellZone TileZone(float x, float z)
        {
            int i = Mathf.FloorToInt((x - tileOrigin.x) / tile), j = Mathf.FloorToInt((z - tileOrigin.y) / tile);
            if (i < 0 || j < 0 || i >= tiles.GetLength(0) || j >= tiles.GetLength(1)) return CellZone.None;
            return tiles[i, j];
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        static Vector3 OnGround(Vector3 p) => new Vector3(p.x, LowPolyTerrain.Height(p.x, p.z), p.z);

        const float RiverDrapeMin = -0.15f;   // 강 칸 덮개의 최소 높이 (물 위로 보이게)
        const float DrapeOffset = 0.05f;

        // 자리를 지형 위에 덮어 그릴 높이. 강 칸은 물 위로 보이도록 최소 높이를 둔다.
        static float DrapeY(float x, float z, CellZone zone)
        {
            float h = LowPolyTerrain.SurfaceHeight(x, z);
            if (zone == CellZone.River) h = Mathf.Max(h, RiverDrapeMin);
            return h + DrapeOffset;
        }

        // 화면에 보이는 배치 면의 높이: 지형 위에 덮은 구역·격자. 강에서는 물 위 최소 높이.
        static float VisibleSurfaceY(float x, float z)
        {
            float h = LowPolyTerrain.SurfaceHeight(x, z);
            return (LowPolyTerrain.HasRiver ? Mathf.Max(h, RiverDrapeMin) : h) + DrapeOffset;
        }

        // 마우스 광선이 지형에 닿은 점을 화면에 보이는 면 위의 점으로 옮긴다.
        // 강 칸 격자는 물 위에 그리는데 광선은 강바닥까지 내려가서 닿는다. 그대로 쓰면 깊이만큼
        // 카메라 반대쪽 칸이 잡힌다. 그래서 지형에 닿은 점 조금 앞(보이는 면보다 확실히 위)에서 출발해
        // 광선을 따라 나아가며 처음으로 면 아래로 들어가는 곳을 찾고, 그 사이를 반으로 나눠 맞춘다.
        public static Vector3 ToVisibleSurface(Ray ray, Vector3 terrainHit)
        {
            const float step = 0.05f, maxRise = 1.2f;   // maxRise: 보이는 면이 지형보다 높을 수 있는 최대값보다 크게
            float tHit = Vector3.Dot(terrainHit - ray.origin, ray.direction);
            float dy = -ray.direction.y;
            if (dy < 0.05f) return terrainHit;   // 거의 수평인 광선은 그대로 쓴다
            float t = Mathf.Max(0f, tHit - maxRise / dy);
            for (int i = 0; i < 400 && t < tHit; i++)
            {
                float next = Mathf.Min(t + step, tHit);
                var p = ray.GetPoint(next);
                if (p.y <= VisibleSurfaceY(p.x, p.z))
                {
                    float a = t, b = next;
                    for (int k = 0; k < 12; k++)
                    {
                        float m = (a + b) * 0.5f;
                        var q = ray.GetPoint(m);
                        if (q.y > VisibleSurfaceY(q.x, q.z)) a = m; else b = m;
                    }
                    return OnGround(ray.GetPoint(b));
                }
                t = next;
            }
            return terrainHit;
        }

        // ---------- 시각화 ----------

        void BuildOverlays()
        {
            // 부대 구역: 강가·숲 타일을 이어진 면으로
            var verts = new List<Vector3>();
            var subs = new[] { new List<int>(), new List<int>() };
            for (int i = 0; i < tiles.GetLength(0); i++)
            for (int j = 0; j < tiles.GetLength(1); j++)
            {
                var zone = tiles[i, j];
                if (zone == CellZone.None) continue;
                float x0 = tileOrigin.x + i * tile, x1 = x0 + tile, z0 = tileOrigin.y + j * tile, z1 = z0 + tile;
                int s = verts.Count;
                // 대각선을 지형 삼각형(p00-p11)과 같게 둬야 면이 지형과 나란히 놓인다.
                verts.Add(new Vector3(x0, DrapeY(x0, z0, zone) + OverlayLift, z0));
                verts.Add(new Vector3(x0, DrapeY(x0, z1, zone) + OverlayLift, z1));
                verts.Add(new Vector3(x1, DrapeY(x1, z1, zone) + OverlayLift, z1));
                verts.Add(new Vector3(x1, DrapeY(x1, z0, zone) + OverlayLift, z0));
                subs[zone == CellZone.Bank ? 0 : 1].AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
            }
            // 강가는 풀밭(0x86B84E)과 구분되도록 옅은 모래색, 숲은 짙은 청록
            groundOverlay = MakeOverlay("GroundZones", verts, subs,
                LowPolyMaterials.GetTransparent(0xFFF2B0, 0.32f), LowPolyMaterials.GetTransparent(0x1D9E75, 0.45f));

            // 강 칸 격자: 구조물 재료를 골랐을 때만 보인다
            var rv = new List<Vector3>();
            var rt = new List<int>();
            foreach (var list in riverColumns.Values)
                foreach (var c in list)
                    AppendGroundRect(Rect(new PlacementSlot { position = CellCenter(c), onGrid = true }), CellZone.River, OverlayLift, CellInset, rv, rt);
            riverOverlay = MakeOverlay("RiverCells", rv, new[] { rt }, LowPolyMaterials.GetTransparent(0xEF9F27, 0.4f));

            // 강가 땅 칸 격자: 목책·말뚝·참호를 놓는 칸. 부대 구역(강가·숲) 안의 칸
            var lv = new List<Vector3>();
            var lt = new List<int>();
            int cols = Mathf.RoundToInt(LowPolyTerrain.SizeX / cellSize), rows = Mathf.RoundToInt(LowPolyTerrain.SizeZ / cellSize);
            for (int i = 0; i < cols; i++)
            for (int j = 0; j < rows; j++)
            {
                var center = CellCenter(new Vector2Int(i, j));
                if (zones.IsRiver(center) || TileZone(center.x, center.z) == CellZone.None) continue;
                AppendGroundRect(Rect(new PlacementSlot { position = center, onGrid = true }), CellZone.Bank, OverlayLift + 0.01f, CellInset, lv, lt);
            }
            landOverlay = MakeOverlay("LandCells", lv, new[] { lt }, LowPolyMaterials.GetTransparent(0xFFFFFF, 0.22f));

            ApplyVisibility();
        }

        GameObject MakeOverlay(string name, List<Vector3> verts, List<int>[] subs, params Material[] materials)
        {
            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.subMeshCount = subs.Length;
            for (int k = 0; k < subs.Length; k++) mesh.SetTriangles(subs[k], k);
            mesh.RecalculateNormals();

            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.sharedMaterials = materials;
            return go;
        }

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
            // 위에서 보았을 때 시계 방향(유니티 앞면)이 되도록 잇는다.
            for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
            {
                int a = start + i * (nz + 1) + j, b = a + 1, c = a + (nz + 1), d = c + 1;
                tris.AddRange(new[] { a, b, d, a, d, c });
            }
        }

        void BuildHover()
        {
            var go = new GameObject("HoverShape");
            go.transform.SetParent(transform, false);
            hoverMesh = new Mesh { name = "HoverShape", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            hoverFilter = go.AddComponent<MeshFilter>();
            hoverFilter.sharedMesh = hoverMesh;
            hoverRenderer = go.AddComponent<MeshRenderer>();
            hoverRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            hoverRenderer.receiveShadows = false;
            hoverRenderer.sortingOrder = HoverOrder;
            hoverOk = LowPolyMaterials.GetTransparent(0xFFFFFF, 0.55f);
            hoverBad = LowPolyMaterials.GetTransparent(0xE24B4A, 0.55f);
            go.SetActive(false);
        }

        static bool SameShape(PlacementSlot a, PlacementSlot b) =>
            Flat(a.position - b.position).sqrMagnitude < 1e-6f && Mathf.Approximately(a.yaw, b.yaw)
            && a.Columns == b.Columns && a.zone == b.zone && a.onGrid == b.onGrid;

        // 땅 칸 하나를 지형에 맞춰 덮는 면 (판 칸 표시 등). lift는 구역 덮개 위로 띄울 높이.
        // 칸마다 한 번만 만들어 재사용한다 (드래그로 다시 판정할 때마다 메시가 쌓이지 않게).
        readonly Dictionary<Vector2Int, Mesh> cellSurfaces = new Dictionary<Vector2Int, Mesh>();

        // 칸 네 모서리를 지형 정점에 맞추고 대각선도 지형 삼각형(p00-p11)과 같게 둬서, 면이 지형과 나란히 놓인다
        // (구조물 칸과 지형 타일이 같은 0.5m 격자라 가능하다). 덕분에 얇게 띄워도 지형이나 격자 표시가 뚫고 나오지 않는다.
        public Mesh CellSurfaceMesh(Vector2Int cell, float lift)
        {
            if (cellSurfaces.TryGetValue(cell, out var cached)) return cached;
            float x0 = gridOrigin.x + cell.x * cellSize, z0 = gridOrigin.y + cell.y * cellSize;
            float x1 = x0 + cellSize, z1 = z0 + cellSize;
            var verts = new List<Vector3>
            {
                new Vector3(x0, DrapeY(x0, z0, CellZone.Bank) + lift, z0),
                new Vector3(x0, DrapeY(x0, z1, CellZone.Bank) + lift, z1),
                new Vector3(x1, DrapeY(x1, z1, CellZone.Bank) + lift, z1),
                new Vector3(x1, DrapeY(x1, z0, CellZone.Bank) + lift, z0),
            };
            var tris = new List<int> { 0, 1, 2, 0, 2, 3 };
            var mesh = new Mesh { name = "CellSurface" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            cellSurfaces[cell] = mesh;
            return mesh;
        }

        // 마우스 아래 자리 강조: 부대는 직사각형, 구조물은 칸. 흰색 = 가능, 빨간색 = 불가.
        public void ShowHover(PlacementSlot? slot, bool ok)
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
                AppendGroundRect(Rect(s), s.zone, HoverLift, s.onGrid ? CellInset : 0f, verts, tris);
                hoverMesh.Clear();
                hoverMesh.SetVertices(verts);
                hoverMesh.SetTriangles(tris, 0);
                hoverMesh.RecalculateNormals();
                hoverMesh.RecalculateBounds();
                lastHover = s;
            }
            hoverRenderer.sharedMaterial = ok ? hoverOk : hoverBad;
            go.SetActive(true);
        }

        // 구역 표시를 켜고 끈다. 끌 때는 마우스 강조도 끈다.
        public void SetVisible(bool on)
        {
            visible = on;
            ApplyVisibility();
            if (!on) ShowHover(null, false);
        }

        // 구조물 격자를 보여 줄지. river = 강 칸(재료), land = 강가 땅 칸(재료·파기)
        public void ShowStructureGrid(bool river, bool land)
        {
            if (riverGrid == river && landGrid == land) return;
            riverGrid = river;
            landGrid = land;
            ApplyVisibility();
        }

        // 역사 힌트 ③을 연 뒤에 기믹 장치 자리를 금색으로 강조한다 (GDD [확정] 기믹 자리 표시). 준비 단계에는 고른 항목과 상관없이 보인다.
        public void ShowHintCells(IEnumerable<Vector2> points)
        {
            if (hintOverlay != null) return;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            foreach (var p in points)
                if (TrySnap(new Vector3(p.x, 0f, p.y), true, out var slot) && slot.zone != CellZone.None)
                    AppendGroundRect(Rect(slot), slot.zone, OverlayLift + 0.02f, CellInset, verts, tris);
            if (verts.Count == 0) return;
            hintOverlay = MakeOverlay("HintCells", verts, new[] { tris }, LowPolyMaterials.GetTransparent(0xFFA800, 0.85f));
            hintOverlay.GetComponent<MeshRenderer>().sortingOrder = HintOrder;
            ApplyVisibility();
        }

        void ApplyVisibility()
        {
            if (groundOverlay != null) groundOverlay.SetActive(visible);
            if (riverOverlay != null) riverOverlay.SetActive(visible && riverGrid);
            if (landOverlay != null) landOverlay.SetActive(visible && landGrid);
            if (hintOverlay != null) hintOverlay.SetActive(visible);
        }
    }
}
