using UnityEngine;

namespace SalsuPrototype
{
    // 병사 모델 하나 (표현 계층). 실제 병사 10~20명을 표현한다.
    // 위치·이동·전투는 부대(Squad)가 계산하고, 병사는 자기 진형 슬롯을 따라갈 뿐이다.
    // 모양은 PlaceholderSoldier가 기본 도형으로 조립한다. 실제 에셋을 쓰려면 스테이지의 ArmyLook.prefabs에 병종별로 넣으면
    // 이 도형 대신 프리팹이 생성되고, 동작(따라가기, 휩쓸림)은 그대로 적용된다.
    public class ToonUnit : MonoBehaviour
    {
        const float CatchUpSpeed = 0.6f;   // 부대 속도에 더해 슬롯을 따라잡는 여유 속도 (m/초)

        public Squad squad;
        public int slot;
        public bool swept;

        float seed;
        RiverWater water;

        public void Init(Squad owner, int slotIndex)
        {
            squad = owner;
            slot = slotIndex;
            seed = Random.value;
            water = FindFirstObjectByType<RiverWater>();
        }

        public void Sweep() => swept = true;

        // 쓰러진다 (부대가 피해를 입어 병사 모델이 줄 때, 전멸할 때). 부대에서 빠져 혼자 넘어지고 잠시 뒤 사라진다.
        // 래그돌은 나중에 (GDD: 쓰러질 때와 휩쓸릴 때만 사용).
        public void Fall()
        {
            if (fallen || swept) return;
            fallen = true;
            fallAxis = Quaternion.Euler(0f, seed * 360f, 0f) * Vector3.right;
            Destroy(gameObject, 3f);
        }

        // 활을 놓고 손무기를 든다 (궁병 돌격). 기본 도형 병사만 모양이 바뀐다.
        public void DropBow() => PlaceholderSoldier.DropBow(gameObject);

        bool fallen;
        float fallAngle;
        Vector3 fallAxis;

        void Update()
        {
            if (fallen)
            {
                if (fallAngle < 90f)
                {
                    float d = Mathf.Min(240f * Time.deltaTime, 90f - fallAngle);
                    fallAngle += d;
                    transform.Rotate(fallAxis, d, Space.World);
                }
                else transform.position += Vector3.down * 0.08f * Time.deltaTime;   // 천천히 땅에 묻힌다
                return;
            }
            if (squad == null) return;
            float t = Time.time;
            var p = transform.position;

            if (swept)
            {
                p.x += (3f + seed * 3f) * Time.deltaTime;
                if (water != null) p.y = Mathf.Lerp(p.y, water.Level - 0.15f, Time.deltaTime * 5f);
                transform.Rotate(new Vector3(140f + seed * 100f, 0f, (seed - 0.5f) * 280f) * Time.deltaTime, Space.World);
                transform.position = p;
                if (p.x > LowPolyTerrain.SizeX * 0.5f)
                {
                    squad.MemberSweptAway(this);
                    Destroy(gameObject);
                }
                return;
            }

            // 진형 슬롯을 따라간다. 부대보다 조금 빨라서 늦어지면 따라잡는다.
            var target = squad.SlotPosition(slot);
            var flat = new Vector3(target.x - p.x, 0f, target.z - p.z);
            float dist = flat.magnitude;
            float maxStep = (squad.Speed + CatchUpSpeed) * Time.deltaTime;
            if (dist > 1e-4f)
            {
                var step = flat / dist * Mathf.Min(maxStep, dist);
                p.x += step.x;
                p.z += step.z;
            }

            bool moving = squad.IsMoving || dist > 0.05f;
            float ground = Mathf.Max(LowPolyTerrain.Height(p.x, p.z), squad.floorY);
            bool fast = squad.state == SquadState.Charging;
            float bob = squad.state == SquadState.Attack || squad.IsBashing
                ? Mathf.Abs(Mathf.Sin(t * 7f + seed * 9f)) * 0.06f   // 싸우는 동안 들썩인다 (공격 연출 자리)
                : moving
                    ? Mathf.Abs(Mathf.Sin(t * (fast ? 10f : 8f) + seed * 6f)) * (fast ? 0.05f : 0.03f)
                    : Mathf.Sin(t * 6f + seed * 10f) * 0.02f;
            p.y = ground + bob;
            transform.SetPositionAndRotation(p, Quaternion.RotateTowards(transform.rotation, Quaternion.Euler(0f, squad.yaw, 0f), 360f * Time.deltaTime));
        }
    }
}
