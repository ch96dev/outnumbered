using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    public enum Team { Goguryeo, Sui }

    // 부대 상태. 전투 상태 머신(탐색 → 접근 → 공격 → 도주 → 사망)은 다음 항목에서 이 위에 붙인다.
    public enum SquadState { Idle, Advancing, Wading, Swept, Charging, Arrived }

    // 부대 하나. 시뮬레이션(위치·방향·이동·체력·사기)은 부대 단위로 한다 (CLAUDE.md 설계 원칙 [제안]).
    // 병사 모델(ToonUnit)은 표현 계층이라 진형 슬롯(부대 위치 + 방향으로 돌린 진형 오프셋)을 따라갈 뿐이다.
    public class Squad : MonoBehaviour
    {
        const float TurnSpeed = 240f;      // 도/초. 이동 방향으로 몸을 돌리는 빠르기
        const float ArriveDistance = 0.03f;

        public Team team;
        public UnitStats stats;
        public SquadState state = SquadState.Idle;

        public Vector3 position;   // 부대 가운데 (y는 지형 높이)
        public float yaw;          // 바라보는 방향(도). 0 = +z(아군 강가 쪽), 180 = -z(적 강가 쪽)
        public int columns = SquadFormation.DefaultColumns;

        // 부대 단위 체력·사기. 아직 깎는 곳은 없다 (상태 머신·궁병 피해 항목에서 쓴다).
        public float health;
        public float morale;

        // 물속에서 병사 모델이 이보다 깊이 내려가지 않는다 (도하 중인 부대만 쓴다).
        public float floorY = float.NegativeInfinity;

        public readonly List<ToonUnit> members = new List<ToonUnit>();
        Vector3[] offsets;
        Vector3 moveTarget;
        SquadState arriveState;

        public bool IsArcher => stats.unitClass == UnitClass.Archer;
        public bool IsMoving => state == SquadState.Advancing || state == SquadState.Charging;
        public bool IsAlive => state != SquadState.Swept;   // 아직 싸울 수 있는 부대 (사망·도주는 상태 머신 항목에서 더한다)
        public float Speed { get; private set; }   // 지금 프레임의 이동 속도 (병사 모델이 따라잡는 데 쓴다)

        public System.Action<ToonUnit> OnMemberSweptAway;

        public static Squad Create(Transform parent, Team team, UnitStats stats, Vector3 center, float yaw, int columns, IList<GameObject> models)
        {
            var go = new GameObject($"Squad_{team}_{stats.unitClass}");
            go.transform.SetParent(parent, false);
            var s = go.AddComponent<Squad>();
            s.team = team;
            s.stats = stats;
            s.position = new Vector3(center.x, LowPolyTerrain.Height(center.x, center.z), center.z);
            s.yaw = yaw;
            s.columns = columns;
            s.health = stats.maxHealth;
            s.morale = stats.maxMorale;
            s.offsets = SquadFormation.Offsets(models.Count, columns);
            go.transform.SetPositionAndRotation(s.position, Quaternion.Euler(0f, yaw, 0f));
            SquadSpatialIndex.Add(s);

            for (int i = 0; i < models.Count; i++)
            {
                var unit = models[i].GetComponent<ToonUnit>();
                if (unit == null) unit = models[i].AddComponent<ToonUnit>();
                unit.Init(s, i);
                s.members.Add(unit);
            }
            return s;
        }

        // 진형 슬롯 i의 월드 위치 (xz만 의미 있음).
        public Vector3 SlotPosition(int i) => position + Quaternion.Euler(0f, yaw, 0f) * offsets[i];

        // 목표 지점까지 걷는다. 도착하면 arrive 상태가 된다.
        public void Advance(Vector3 target, SquadState arrive, float wadeFloorY = float.NegativeInfinity)
        {
            moveTarget = target;
            arriveState = arrive;
            floorY = wadeFloorY;
            state = SquadState.Advancing;
        }

        // 돌격: 걷기보다 빠르게(UnitStats.ChargeSpeed) 목표로 달려간다.
        public void Charge(Vector3 target)
        {
            if (state != SquadState.Idle) return;
            moveTarget = target;
            arriveState = SquadState.Arrived;
            state = SquadState.Charging;
        }

        // 홍수에 휩쓸린다. 부대는 끝나고, 병사 모델은 각자 떠내려간다(연출).
        public void Sweep()
        {
            if (state != SquadState.Wading) return;
            state = SquadState.Swept;
            foreach (var m in members) if (m != null) m.Sweep();
        }

        internal void MemberSweptAway(ToonUnit unit) => OnMemberSweptAway?.Invoke(unit);

        void Update()
        {
            Speed = 0f;
            if (!IsMoving) return;

            var flat = new Vector3(moveTarget.x - position.x, 0f, moveTarget.z - position.z);
            float dist = flat.magnitude;
            if (dist < ArriveDistance)
            {
                state = arriveState;
                return;
            }

            float baseSpeed = state == SquadState.Charging ? stats.ChargeSpeed : stats.moveSpeed;
            Speed = baseSpeed * CombatRules.Current.MoveMultiplier(stats.unitClass, CombatRules.TerrainAt(position.x, position.z));
            var step = flat / dist * Mathf.Min(Speed * Time.deltaTime, dist);
            position.x += step.x;
            position.z += step.z;
            position.y = LowPolyTerrain.Height(position.x, position.z);

            // 이동 방향으로 몸을 돌린다 (진형도 같이 돈다).
            float targetYaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
            yaw = Mathf.MoveTowardsAngle(yaw, targetYaw, TurnSpeed * Time.deltaTime);

            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            SquadSpatialIndex.Move(this);
        }

        void OnDestroy() => SquadSpatialIndex.Remove(this);

        // Enter Play Mode에서 도메인을 다시 불러오지 않게 설정해도 지난 Play의 부대가 남지 않게 한다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetIndex() => SquadSpatialIndex.Clear();
    }
}
