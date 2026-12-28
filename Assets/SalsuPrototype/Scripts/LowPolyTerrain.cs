using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 로우폴리 지형을 코드로 만든다. 강이 가로지르거나(살수대첩) 강 없이 진흙 띠가 있는 들판이다 (TerrainSettings).
    // 삼각형마다 정점을 따로 둬서(flat shading) 면이 각지게 보인다.
    // Height()는 유닛 배치, 나무 배치에도 그대로 쓰는 공용 높이 함수.
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider))]
    public class LowPolyTerrain : MonoBehaviour
    {
        // 지금 스테이지의 지형 모양. StageDefinition.Activate가 월드를 만들기 전에 정한다.
        static TerrainSettings settings = new TerrainSettings();

        public static void Configure(TerrainSettings stageTerrain) => settings = stageTerrain;

        public static float SizeX => settings.sizeX;
        public static float SizeZ => settings.sizeZ;
        public static int SegX => settings.SegX;
        public static int SegZ => settings.SegZ;
        public static float RiverHalfWidth => settings.riverHalfWidth;
        public static float WaterLevel => settings.waterLevel;

        public static bool HasRiver => settings.hasRiver;

        // 강 중심선에서 halfWidth 안인지. 강이 없는 스테이지면 늘 false.
        public static bool NearRiver(float x, float z, float halfWidth) => settings.NearRiver(x, z, halfWidth);
        public static bool InRiver(float x, float z) => NearRiver(x, z, RiverHalfWidth);

        // 진흙 띠 안인지. 땅 색과 전투 지형(CombatRules.TerrainAt)이 함께 쓴다. 강·숲과 겹친 곳은 강·숲이 먼저다.
        public static bool InMud(float x, float z) =>
            settings.InMudArea(x, z) && !InRiver(x, z) && !PlacementZoneMap.IsForest(x, z);

        // 강 중심선(z) — x에 따라 완만하게 굽이친다. 강이 있는 스테이지에서만 뜻이 있다.
        public static float RiverCenter(float x) => settings.RiverCenter(x);

        static float Hash(float x, float z)
        {
            float s = Mathf.Sin(x * 12.9898f + z * 78.233f) * 43758.5453f;
            return s - Mathf.Floor(s);
        }

        public static float Height(float x, float z)
        {
            var s = settings;
            float y = Mathf.Sin(x * 0.9f) * Mathf.Cos(z * 0.8f) * s.bumpHeight + (Hash(x, z) - 0.5f) * s.noiseHeight;
            if (s.NearRiver(x, z, s.riverHalfWidth))
            {
                float d = Mathf.Abs(z - s.RiverCenter(x));
                float k = 1f - d / s.riverHalfWidth;
                y -= s.riverDepth * k * k * (3f - 2f * k);
            }
            // 적 쪽은 언덕으로 올라가다 고원이 되고, 아군 쪽은 강가 뒤부터 완만하게 오른다.
            if (z < s.enemyHillZ) y += Mathf.Min(s.enemyHillZ - z, s.enemyHillLength) * s.enemyHillSlope;
            if (z > s.allyHillZ) y += (z - s.allyHillZ) * s.allyHillSlope;
            return y;
        }

        // 화면에 그려진 지형 메시 위의 높이. Height()는 점마다 잡음(Hash)이 들어가서 정점 사이에서는 메시와 다르다.
        // 지형 위에 얇게 덮는 표시(구역·격자·판 칸)는 이 값을 써야 지형이 뚫고 나오거나 표시가 떠 보이지 않는다.
        // 메시 삼각형 나누기(p00-p01-p11, p00-p11-p10)와 똑같이 보간한다.
        public static float SurfaceHeight(float x, float z)
        {
            float dx = SizeX / SegX, dz = SizeZ / SegZ;
            float x0 = -SizeX * 0.5f, z0 = -SizeZ * 0.5f;
            int i = Mathf.Clamp(Mathf.FloorToInt((x - x0) / dx), 0, SegX - 1);
            int j = Mathf.Clamp(Mathf.FloorToInt((z - z0) / dz), 0, SegZ - 1);
            float ax = x0 + i * dx, az = z0 + j * dz;
            float u = Mathf.Clamp01((x - ax) / dx), v = Mathf.Clamp01((z - az) / dz);
            float h00 = Height(ax, az), h10 = Height(ax + dx, az), h01 = Height(ax, az + dz), h11 = Height(ax + dx, az + dz);
            return v >= u
                ? h00 + (h11 - h01) * u + (h01 - h00) * v
                : h00 + (h10 - h00) * u + (h11 - h10) * v;
        }

        void Awake() => Build();

        public void Build()
        {
            var verts = new List<Vector3>();
            // 땅 색마다 삼각형 묶음 하나 (GroundColors 순서)
            var tris = new List<int>[GroundColors.Length];
            for (int k = 0; k < tris.Length; k++) tris[k] = new List<int>();

            float dx = SizeX / SegX, dz = SizeZ / SegZ;
            float x0 = -SizeX * 0.5f, z0 = -SizeZ * 0.5f;

            for (int i = 0; i < SegX; i++)
            for (int j = 0; j < SegZ; j++)
            {
                var p00 = P(x0 + i * dx, z0 + j * dz);
                var p10 = P(x0 + (i + 1) * dx, z0 + j * dz);
                var p01 = P(x0 + i * dx, z0 + (j + 1) * dz);
                var p11 = P(x0 + (i + 1) * dx, z0 + (j + 1) * dz);
                AddTri(verts, p00, p01, p11, tris);
                AddTri(verts, p00, p11, p10, tris);
            }

            var mesh = new Mesh { name = "StageTerrain" };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            // 이 스테이지에 없는 땅 색(강 없는 곳의 모래, 진흙 없는 곳의 진흙)은 뺀다.
            var used = new List<int>();
            for (int k = 0; k < tris.Length; k++) if (tris[k].Count > 0) used.Add(k);
            mesh.subMeshCount = used.Count;
            for (int k = 0; k < used.Count; k++) mesh.SetTriangles(tris[used[k]], k);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            GetComponent<MeshFilter>().sharedMesh = mesh;
            GetComponent<MeshCollider>().sharedMesh = mesh;
            var mr = GetComponent<MeshRenderer>();
            mr.sharedMaterials = used.ConvertAll(k => LowPolyMaterials.Get(GroundColors[k])).ToArray();
            mr.receiveShadows = true;
        }

        static Vector3 P(float x, float z) => new Vector3(x, Height(x, z), z);

        // 모래, 풀 두 가지, 바위, 진흙 두 가지 (이랑과 고랑)
        const int Sand = 0, GrassA = 1, GrassB = 2, Rock = 3, MudA = 4, MudB = 5;
        static readonly uint[] GroundColors = { 0xCDBB86, 0x86B84E, 0x79AD45, 0x9C9C88, 0x7A5C3E, 0x6A4E34 };

        static void AddTri(List<Vector3> v, Vector3 a, Vector3 b, Vector3 c, List<int>[] tris)
        {
            int start = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            float avgY = (a.y + b.y + c.y) / 3f;
            Vector3 mid = (a + b + c) / 3f;
            int color;
            if (HasRiver && avgY < -0.2f) color = Sand;
            else if (InMud(mid.x, mid.z)) color = Mathf.Repeat(mid.z, 1f) < 0.5f ? MudA : MudB;   // 0.5m마다 번갈아 밭고랑처럼 보이게
            else if (avgY > 1f) color = Rock;
            else color = Hash(mid.x * 3f, mid.z * 3f) > 0.5f ? GrassA : GrassB;
            var target = tris[color];
            target.Add(start); target.Add(start + 1); target.Add(start + 2);
        }
    }
}
