using UnityEngine;

namespace SalsuPrototype
{
    public enum Team { Goguryeo, Sui }
    public enum UnitState { Idle, Advancing, Wading, Swept, Charging, Arrived }

    // 프로토타입용 유닛. 머리가 큰 블록형 병사를 기본 도형으로 조립한다.
    // Toony Tiny RTS 같은 실제 에셋을 쓰려면 StageDirector의 프리팹 슬롯에 넣으면
    // 이 도형 대신 프리팹이 생성되고, 동작(휩쓸림, 돌격)은 그대로 적용된다.
    public class ToonUnit : MonoBehaviour
    {
        public Team team;
        public UnitState state = UnitState.Idle;
        public UnitStats stats;
        public bool isArcher => stats != null && stats.unitClass == UnitClass.Archer;

        float seed;
        float baseY;
        Vector3 chargeTarget;
        float wadeHeight = -0.5f;
        RiverWater water;

        public System.Action<ToonUnit> OnSweptAway;

        public void Init(Team t, UnitState s, RiverWater riverWater, UnitStats unitStats)
        {
            team = t;
            state = s;
            water = riverWater;
            stats = unitStats;
            seed = Random.value;
            baseY = transform.position.y;
        }

        public void Sweep()
        {
            if (state != UnitState.Wading) return;
            state = UnitState.Swept;
        }

        // 목표 지점(강 한가운데)까지 걸어 들어간 뒤 도하(Wading) 상태가 된다.
        // 물속에서는 wadeY보다 깊이 내려가지 않는다.
        public void Advance(Vector3 target, float wadeY)
        {
            chargeTarget = target;
            wadeHeight = wadeY;
            state = UnitState.Advancing;
        }

        public void Charge(Vector3 target)
        {
            if (state != UnitState.Idle) return;
            chargeTarget = target;
            state = UnitState.Charging;
        }

        void Update()
        {
            float t = Time.time;
            var p = transform.position;

            switch (state)
            {
                case UnitState.Idle:
                case UnitState.Wading:
                    p.y = baseY + Mathf.Sin(t * 6f + seed * 10f) * 0.02f;
                    break;

                case UnitState.Swept:
                    p.x += (3f + seed * 3f) * Time.deltaTime;
                    p.y = Mathf.Lerp(p.y, water.Level - 0.15f, Time.deltaTime * 5f);
                    transform.Rotate(new Vector3(140f + seed * 100f, 0f, (seed - 0.5f) * 280f) * Time.deltaTime, Space.World);
                    if (p.x > LowPolyTerrain.SizeX * 0.5f)
                    {
                        OnSweptAway?.Invoke(this);
                        Destroy(gameObject);
                        return;
                    }
                    break;

                case UnitState.Advancing:
                {
                    var flatA = new Vector3(chargeTarget.x - p.x, 0f, chargeTarget.z - p.z);
                    if (flatA.magnitude < 0.03f)
                    {
                        state = UnitState.Wading;
                        baseY = p.y;
                        break;
                    }
                    // 걷기 속도 × 지형 보정 (강물 안에서는 느려진다. 창병 기본값이면 물속 약 0.5m/초)
                    float speedA = stats.moveSpeed * CombatRules.Current.MoveMultiplier(stats.unitClass, CombatRules.TerrainAt(p.x, p.z));
                    var stepA = flatA.normalized * Mathf.Min(speedA * Time.deltaTime, flatA.magnitude);
                    p.x += stepA.x;
                    p.z += stepA.z;
                    p.y = Mathf.Max(LowPolyTerrain.Height(p.x, p.z), wadeHeight) + Mathf.Abs(Mathf.Sin(t * 8f + seed * 6f)) * 0.03f;
                    break;
                }

                case UnitState.Charging:
                    var flat = new Vector3(chargeTarget.x - p.x, 0f, chargeTarget.z - p.z);
                    if (flat.magnitude < 0.05f)
                    {
                        state = UnitState.Arrived;
                        break;
                    }
                    float speed = stats.ChargeSpeed * CombatRules.Current.MoveMultiplier(stats.unitClass, CombatRules.TerrainAt(p.x, p.z));
                    var step = flat.normalized * Mathf.Min(speed * Time.deltaTime, flat.magnitude);
                    p.x += step.x;
                    p.z += step.z;
                    p.y = LowPolyTerrain.Height(p.x, p.z) + Mathf.Abs(Mathf.Sin(t * 10f + seed * 6f)) * 0.05f;
                    break;

                case UnitState.Arrived:
                    p.y = LowPolyTerrain.Height(p.x, p.z);
                    break;
            }
            transform.position = p;
        }

        // ---------- 기본 도형 병사 만들기 ----------

        public static GameObject BuildPlaceholder(Team team, bool archer)
        {
            uint body = team == Team.Sui ? 0xD85A30u : 0x1D9E75u;
            uint helmet = team == Team.Sui ? 0x993C1Du : 0x2C2C2Au;

            var root = new GameObject(team == Team.Sui ? "Sui_Soldier" : (archer ? "Goguryeo_Archer" : "Goguryeo_Spearman"));
            Part(root, PrimitiveType.Cube, new Vector3(0, 0.07f, 0), new Vector3(0.26f, 0.14f, 0.16f), 0x4A3A2A);
            Part(root, PrimitiveType.Cube, new Vector3(0, 0.30f, 0), new Vector3(0.30f, 0.32f, 0.20f), body);
            Part(root, PrimitiveType.Sphere, new Vector3(0, 0.60f, 0), Vector3.one * 0.30f, 0xF5C9A8);
            Part(root, PrimitiveType.Cylinder, new Vector3(0, 0.75f, 0), new Vector3(0.36f, 0.04f, 0.36f), helmet);
            Part(root, PrimitiveType.Cube, new Vector3(0, 0.80f, 0), new Vector3(0.14f, 0.08f, 0.14f), helmet);

            if (archer)
            {
                var bow = Part(root, PrimitiveType.Cube, new Vector3(0.2f, 0.42f, 0), new Vector3(0.03f, 0.42f, 0.04f), 0x6B4A2A);
                bow.transform.localRotation = Quaternion.Euler(0, 0, 8f);
            }
            else
            {
                Part(root, PrimitiveType.Cylinder, new Vector3(0.19f, 0.48f, 0), new Vector3(0.03f, 0.45f, 0.03f), 0x6B4A2A);
                Part(root, PrimitiveType.Cube, new Vector3(0.19f, 0.96f, 0), new Vector3(0.05f, 0.09f, 0.05f), 0xD8D8D8);
            }
            return root;
        }

        static GameObject Part(GameObject parent, PrimitiveType type, Vector3 pos, Vector3 scale, uint color)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = LowPolyMaterials.Get(color);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return go;
        }
    }
}
