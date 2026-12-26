using System;
using UnityEngine;

namespace SalsuPrototype
{
    // 나무를 흩뿌리는 직사각형 범위. 숲 구역(PlacementZoneMap.forests)에는 같은 범위의 나무를 여기 따로 넣어야 숲으로 보인다.
    [Serializable]
    public struct TreeArea
    {
        [Tooltip("범위의 두 모서리 (x, z)")]
        public Vector2 from, to;
        public int count;
        [Tooltip("자리를 정하는 씨앗 (x용, z용). 바꾸면 나무 자리가 달라진다")]
        public Vector2 seed;
        public TreeArea(Vector2 from, Vector2 to, int count, Vector2 seed)
        {
            this.from = from; this.to = to; this.count = count; this.seed = seed;
        }
    }

    // x축을 따라 늘어선 산줄기
    [Serializable]
    public struct MountainRow
    {
        public int count;
        public float startX, spacing;
        [Tooltip("산이 놓이는 z 범위")]
        public float minZ, maxZ;
    }

    [Serializable]
    public struct FlagSpot
    {
        public Team team;
        public Vector2 position;   // (x, z)
        public FlagSpot(Team team, float x, float z) { this.team = team; position = new Vector2(x, z); }
    }

    // 스테이지의 장식(나무·산·깃발). 보이기만 하고 전투에는 영향이 없다. StageDefinition에 들어 있다.
    [Serializable]
    public class StageScenery
    {
        public MountainRow[] mountains = Array.Empty<MountainRow>();
        public TreeArea[] trees = Array.Empty<TreeArea>();
        public FlagSpot[] flags = Array.Empty<FlagSpot>();

        public void Build(Transform parent, ArmyLook ally, ArmyLook enemy)
        {
            foreach (var row in mountains)
                for (int i = 0; i < row.count; i++)
                {
                    float d = 2.8f + Hash(i, 1) * 2.4f;
                    float hgt = 2f + Hash(i, 2) * 1.8f;
                    float x = row.startX + i * row.spacing, z = Mathf.Lerp(row.maxZ, row.minZ, Hash(i, 4));
                    var pos = new Vector3(x, LowPolyTerrain.Height(x, z) - 0.6f + Hash(i, 3) * 0.5f, z);
                    LowPolyShapes.CreateCone("Mountain", parent, pos, d, hgt, 5, (i & 1) == 1 ? 0x8A9A7Au : 0x7D8C6Eu);
                }
            foreach (var a in trees)
                for (int i = 0; i < a.count; i++)
                    Tree(parent, Mathf.Lerp(a.from.x, a.to.x, Hash(i, a.seed.x)), Mathf.Lerp(a.from.y, a.to.y, Hash(i, a.seed.y)));
            foreach (var f in flags)
                Flag(parent, f.position.x, f.position.y, ArmyLook.Hex((f.team == Team.Ally ? ally : enemy).flagColor));
        }

        static void Tree(Transform parent, float x, float z)
        {
            float y = LowPolyTerrain.Height(x, z);
            Part(PrimitiveType.Cylinder, "Trunk", parent, new Vector3(x, y + 0.15f, z), new Vector3(0.14f, 0.15f, 0.14f), 0x7A5230);
            float d = 0.7f + Hash(x, z) * 0.3f;
            LowPolyShapes.CreateCone("Leaves", parent, new Vector3(x, y + 0.3f, z), d, 0.8f, 6,
                Hash(z, x) > 0.5f ? 0x3B6D11u : 0x27500Au);
        }

        static void Flag(Transform parent, float x, float z, uint color)
        {
            float y = LowPolyTerrain.Height(x, z);
            Part(PrimitiveType.Cylinder, "FlagPole", parent, new Vector3(x, y + 0.8f, z), new Vector3(0.06f, 0.8f, 0.06f), 0x6B4A2A);
            Part(PrimitiveType.Cube, "FlagCloth", parent, new Vector3(x, y + 1.35f, z + 0.3f), new Vector3(0.02f, 0.4f, 0.6f), color);
        }

        static void Part(PrimitiveType type, string name, Transform parent, Vector3 position, Vector3 scale, uint color)
        {
            var go = GameObject.CreatePrimitive(type);
            UnityEngine.Object.Destroy(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = LowPolyMaterials.Get(color);
        }

        static float Hash(float x, float z)
        {
            float s = Mathf.Sin(x * 12.9898f + z * 78.233f) * 43758.5453f;
            return s - Mathf.Floor(s);
        }
    }
}
