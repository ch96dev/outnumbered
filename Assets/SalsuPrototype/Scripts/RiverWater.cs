using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 물결치는 로우폴리 수면. 강 중심선을 따라 강폭보다 조금 넓은 띠 모양으로만 만든다.
    // StartFlood()를 부르면 수위가 오르고, 둑 위치에서 하류(+x)로 물마루가 밀려간다. floodDuration 뒤에는 물이 빠진다.
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class RiverWater : MonoBehaviour
    {
        [Header("수위")]
        public float baseLevel = -0.25f;
        public float floodRise = 0.22f;
        public float riseDuration = 1.5f;
        [Tooltip("둑이 무너진 뒤 물이 빠지기 시작할 때까지 (초). 그동안 강에 있는 부대는 휩쓸리고, 강에 새로 들어가지 못한다")]
        public float floodDuration = 15f;   // 2026-12-08 [제안] 물결 항목

        [Header("홍수 물마루")]
        public float frontStartX = -8.5f;
        public float frontSpeed = 4.5f; // 둑(-8.25)에서 지도 끝(20)까지 약 6.3초
        public float surgeHeight = 0.18f;
        public float surgeWidth = 1.5f;

        [Header("물결")]
        public float waveAmp = 0.04f;

        [Header("수면 범위")]
        [Tooltip("강 가장자리(RiverHalfWidth) 바깥으로 수면을 더 펼칠 폭")]
        public float bankMargin = 0.4f;

        static int SegX => LowPolyTerrain.SegX;
        static int SegZ => LowPolyTerrain.SegZ;

        Mesh mesh;
        Vector3[] baseVerts;
        Vector3[] verts;
        float floodStartTime = -1f;

        // IsFlooding: 둑이 무너졌다 (그 뒤로 계속 true). FloodActive: 아직 물이 빠지지 않았다.
        public bool IsFlooding => floodStartTime >= 0f;
        public float FloodTime => IsFlooding ? Time.time - floodStartTime : 0f;
        public bool FloodActive => IsFlooding && FloodTime < floodDuration;
        public float FloodRemaining => FloodActive ? floodDuration - FloodTime : 0f;
        public float Level => baseLevel + (IsFlooding
            ? (Mathf.Clamp01(FloodTime / riseDuration) - Mathf.Clamp01((FloodTime - floodDuration) / riseDuration)) * floodRise
            : 0f);
        public float FrontX => IsFlooding ? frontStartX + FloodTime * frontSpeed : float.NegativeInfinity;

        void Awake()
        {
            BuildMesh();
            GetComponent<MeshRenderer>().sharedMaterial = LowPolyMaterials.GetTransparent(0x378ADD, 0.85f);
            GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        public void StartFlood() { if (!IsFlooding) floodStartTime = Time.time; }
        public void ResetWater() { floodStartTime = -1f; }

        void BuildMesh()
        {
            float sx = LowPolyTerrain.SizeX, sz = LowPolyTerrain.SizeZ;
            float dx = sx / SegX, dz = sz / SegZ;
            var list = new List<Vector3>();
            for (int i = 0; i < SegX; i++)
            for (int j = 0; j < SegZ; j++)
            {
                float x0 = -sx * 0.5f + i * dx, z0 = -sz * 0.5f + j * dz;
                // 강 띠 안의 칸만 수면을 만든다. 지도 전체를 덮으면 홍수 때 들판까지 잠긴다.
                float cx = x0 + dx * 0.5f, cz = z0 + dz * 0.5f;
                if (Mathf.Abs(cz - LowPolyTerrain.RiverCenter(cx)) > LowPolyTerrain.RiverHalfWidth + bankMargin) continue;

                var a = new Vector3(x0, 0, z0);
                var b = new Vector3(x0, 0, z0 + dz);
                var c = new Vector3(x0 + dx, 0, z0 + dz);
                var d = new Vector3(x0 + dx, 0, z0);
                list.Add(a); list.Add(b); list.Add(c);
                list.Add(a); list.Add(c); list.Add(d);
            }
            baseVerts = list.ToArray();
            var tris = new int[baseVerts.Length];
            for (int t = 0; t < tris.Length; t++) tris[t] = t;

            verts = (Vector3[])baseVerts.Clone();
            mesh = new Mesh { name = "SalsuWater" };
            mesh.MarkDynamic();
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        void Update()
        {
            float t = Time.time;
            float level = Level;
            float front = FrontX;
            bool flooding = IsFlooding;

            for (int i = 0; i < verts.Length; i++)
            {
                var p = baseVerts[i];
                float surge = 0f;
                if (flooding)
                {
                    float dist = Mathf.Abs(p.x - front);
                    if (dist < surgeWidth) surge = surgeHeight * (1f - dist / surgeWidth);
                }
                p.y = level + surge + waveAmp * Mathf.Sin(p.x * 1.5f + t * 2f) * Mathf.Cos(p.z * 1.3f + t);
                verts[i] = p;
            }
            mesh.vertices = verts;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }
    }
}
