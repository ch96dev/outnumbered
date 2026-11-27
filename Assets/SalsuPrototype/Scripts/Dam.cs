using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 상류에 쌓은 둑과 그 뒤에 고인 물(저수지).
    // Break()를 부르면 둑 블록이 물리 객체로 바뀌어 하류로 튕겨 나가고, 저수지 수면이 내려간다.
    public class Dam : MonoBehaviour
    {
        public float damX = -8.5f;
        public int blocksPerRow = 9;
        public float blockSpacing = 0.38f;
        public Vector3 blockSize = new Vector3(0.5f, 0.34f, 0.36f);
        public float breakForce = 3.5f;

        readonly List<Rigidbody> blocks = new List<Rigidbody>();
        Transform reservoir;
        RiverWater water;
        bool broken;

        public bool IsBroken => broken;
        public bool IsBuilt => blocks.Count > 0;

        public void Build(RiverWater riverWater)
        {
            if (IsBuilt) return;
            water = riverWater;
            water.frontStartX = damX;
            broken = false;
            float cz = LowPolyTerrain.RiverCenter(damX);
            int half = blocksPerRow / 2;

            for (int k = -half; k <= half; k++)
            for (int layer = 0; layer < 2; layer++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = $"DamBlock_{k}_{layer}";
                go.transform.SetParent(transform, false);
                go.transform.localScale = blockSize;
                float z = cz + k * blockSpacing;
                float bottom = Mathf.Max(LowPolyTerrain.Height(damX, z) + blockSize.y * 0.5f, -0.45f);
                go.transform.position = new Vector3(damX, bottom + layer * blockSize.y, z);
                bool wood = ((k + layer) & 1) != 0;
                go.GetComponent<MeshRenderer>().sharedMaterial = LowPolyMaterials.Get(wood ? 0x8B6B42u : 0x9C9C88u);

                var rb = go.AddComponent<Rigidbody>();
                rb.isKinematic = true;
                rb.mass = 2f;
                blocks.Add(rb);
            }

            var res = GameObject.CreatePrimitive(PrimitiveType.Quad);
            res.name = "Reservoir";
            Destroy(res.GetComponent<Collider>());
            res.transform.SetParent(transform, false);
            res.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            res.transform.localScale = new Vector3(4.6f, 3.6f, 1f);
            res.transform.position = new Vector3(damX - 2.6f, 0.08f, LowPolyTerrain.RiverCenter(damX - 2.6f));
            res.GetComponent<MeshRenderer>().sharedMaterial = LowPolyMaterials.GetTransparent(0x378ADD, 0.9f);
            reservoir = res.transform;
        }

        public void Clear()
        {
            foreach (var rb in blocks) if (rb != null) Destroy(rb.gameObject);
            blocks.Clear();
            if (reservoir != null) Destroy(reservoir.gameObject);
            reservoir = null;
            broken = false;
        }

        public void Break()
        {
            if (broken || !IsBuilt) return;
            broken = true;
            foreach (var rb in blocks)
            {
                rb.isKinematic = false;
                var dir = new Vector3(1f, 1.2f + Random.value * 0.6f, (Random.value - 0.5f) * 0.6f);
                rb.AddForce(dir.normalized * breakForce * (0.8f + Random.value * 0.6f), ForceMode.Impulse);
                rb.AddTorque(Random.insideUnitSphere * 2f, ForceMode.Impulse);
            }
            water.StartFlood();
        }

        void Update()
        {
            if (!broken || reservoir == null) return;
            var p = reservoir.position;
            p.y = Mathf.Lerp(p.y, water.Level, Time.deltaTime * 3f);
            reservoir.position = p;
        }
    }
}
