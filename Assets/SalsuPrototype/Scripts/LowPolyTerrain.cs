using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 강이 가로지르는 로우폴리 지형을 코드로 만든다.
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

        // 강 중심선(z) — x에 따라 완만하게 굽이친다.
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
            float d = Mathf.Abs(z - s.RiverCenter(x));
            if (d < s.riverHalfWidth)
            {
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
            var sand = new List<int>();
            var grassA = new List<int>();
            var grassB = new List<int>();
            var rock = new List<int>();

            float dx = SizeX / SegX, dz = SizeZ / SegZ;
            float x0 = -SizeX * 0.5f, z0 = -SizeZ * 0.5f;

            for (int i = 0; i < SegX; i++)
            for (int j = 0; j < SegZ; j++)
            {
                var p00 = P(x0 + i * dx, z0 + j * dz);
                var p10 = P(x0 + (i + 1) * dx, z0 + j * dz);
                var p01 = P(x0 + i * dx, z0 + (j + 1) * dz);
                var p11 = P(x0 + (i + 1) * dx, z0 + (j + 1) * dz);
                AddTri(verts, p00, p01, p11, sand, grassA, grassB, rock);
                AddTri(verts, p00, p11, p10, sand, grassA, grassB, rock);
            }

            var mesh = new Mesh { name = "StageTerrain" };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.subMeshCount = 4;
            mesh.SetTriangles(sand, 0);
            mesh.SetTriangles(grassA, 1);
            mesh.SetTriangles(grassB, 2);
            mesh.SetTriangles(rock, 3);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            GetComponent<MeshFilter>().sharedMesh = mesh;
            GetComponent<MeshCollider>().sharedMesh = mesh;
            var mr = GetComponent<MeshRenderer>();
            mr.sharedMaterials = new[]
            {
                LowPolyMaterials.Get(0xCDBB86),
                LowPolyMaterials.Get(0x86B84E),
                LowPolyMaterials.Get(0x79AD45),
                LowPolyMaterials.Get(0x9C9C88),
            };
            mr.receiveShadows = true;
        }

        static Vector3 P(float x, float z) => new Vector3(x, Height(x, z), z);

        static void AddTri(List<Vector3> v, Vector3 a, Vector3 b, Vector3 c,
            List<int> sand, List<int> grassA, List<int> grassB, List<int> rock)
        {
            int start = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            float avgY = (a.y + b.y + c.y) / 3f;
            Vector3 mid = (a + b + c) / 3f;
            List<int> target;
            if (avgY < -0.2f) target = sand;
            else if (avgY > 1f) target = rock;
            else target = Hash(mid.x * 3f, mid.z * 3f) > 0.5f ? grassA : grassB;
            target.Add(start); target.Add(start + 1); target.Add(start + 2);
        }
    }
}
