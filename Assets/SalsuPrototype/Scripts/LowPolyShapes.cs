using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 기본 도형에 없는 원뿔을 각진(flat shaded) 메시로 만든다. 나무, 산에 쓴다.
    public static class LowPolyShapes
    {
        static readonly Dictionary<string, Mesh> cache = new Dictionary<string, Mesh>();

        public static Mesh Cone(int segments)
        {
            string key = "cone" + segments;
            if (cache.TryGetValue(key, out var m) && m != null) return m;

            var verts = new List<Vector3>();
            var tris = new List<int>();
            var apex = new Vector3(0f, 1f, 0f);
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * Mathf.PI * 2f / segments;
                float a1 = (i + 1) * Mathf.PI * 2f / segments;
                var p0 = new Vector3(Mathf.Cos(a0) * 0.5f, 0f, Mathf.Sin(a0) * 0.5f);
                var p1 = new Vector3(Mathf.Cos(a1) * 0.5f, 0f, Mathf.Sin(a1) * 0.5f);

                int s = verts.Count;
                verts.Add(p0); verts.Add(apex); verts.Add(p1);
                tris.Add(s); tris.Add(s + 1); tris.Add(s + 2);

                s = verts.Count;
                verts.Add(p1); verts.Add(Vector3.zero); verts.Add(p0);
                tris.Add(s); tris.Add(s + 1); tris.Add(s + 2);
            }
            m = new Mesh { name = key };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            cache[key] = m;
            return m;
        }

        // 바닥 지름 diameter, 높이 height인 원뿔 오브젝트
        public static GameObject CreateCone(string name, Transform parent, Vector3 basePos, float diameter, float height, int segments, uint color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = basePos;
            go.transform.localScale = new Vector3(diameter, height, diameter);
            go.AddComponent<MeshFilter>().sharedMesh = Cone(segments);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = LowPolyMaterials.Get(color);
            return go;
        }
    }
}
