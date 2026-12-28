using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 편. 어느 나라 군대인지는 스테이지가 정한다 (StageDefinition.ally·enemy)
    public enum Team { Ally, Enemy }

    // 부대 상태.
    // - 명령(스테이지 연출): Advancing(목표로 걷기) → Wading(강 한가운데서 대기), Charging(복병 돌격), Swept(홍수에 휩쓸림)
    // - 전투 상태 머신: Idle(자리에서 탐색) → Approach(접근) → Attack(공격) → Return(자리로 돌아감)
    //                   체력이 바닥나면 Dead(전멸). 사기·도주는 없다 (2026-12-08 사용자 결정으로 뺌).
    //                   March: 공격할 아군이 보이지 않는 적이 방어선으로 진격 (2026-12-23 사용자 결정)
    public enum SquadState { Idle, Advancing, Wading, Swept, Charging, Approach, Attack, Return, March, Dead }

    // 부대 하나. 시뮬레이션(위치·방향·이동·체력·전투)은 부대 단위로 한다 (CLAUDE.md 설계 원칙 [제안]).
    // 병사 모델(ToonUnit)은 표현 계층이라 진형 슬롯(부대 위치 + 방향으로 돌린 진형 오프셋)을 따라갈 뿐이다.
    //
    // 전투 규칙 (GDD 전투 계산 절):
    // - 아군은 자리 지킴(지역 방어) [확정]: 자리(post)에서 leashRadius 안으로 들어온 적만 노린다. 쫓다가 자리에서 그보다 멀어지면 돌아간다.
    // - 적군은 공격형(aggressive) [확정]: 맵 전체에서 가장 가까운 아군(숨은 복병 제외)을 찾아 공격하러 온다.
    // - 공격: 공격 주기마다 공격력 × CombatRules.DamageMultiplier(상성·방향·지형)만큼 피해.
    //   궁병은 OnRangedAttack으로 화살을 쏘고, 화살이 떨어질 때 피해를 준다 (ArcherVolley).
    // - 사기·도주는 없다 [확정] (2026-12-08 사용자 결정): 부대는 체력이 0이 될 때까지 싸운다.
    public class Squad : MonoBehaviour
    {
        const float TurnSpeed = 240f;      // 도/초. 이동·공격 방향으로 몸을 돌리는 빠르기
        const float ArriveDistance = 0.03f;
        const float MaxPersonalRadius = 1.5f;   // 이웃 부대를 찾을 때 상대 반지름의 최댓값 (m)
        const float OverlapSlack = 0.03f;       // 이만큼 겹친 것은 그냥 둔다 (떨림 방지, m)
        const float FightingShare = 0.2f;       // 싸우는 부대와 다가가는 부대가 겹치면 싸우는 쪽이 비키는 몫
        const float CrowdedArrive = 0.8f;       // 목표 자리를 다른 부대가 차지했으면 이 안에서 도착한 것으로 친다 (m)
        const float CorpseTime = 4f;       // 전멸한 부대 오브젝트를 지우기까지 (병사 쓰러지는 연출 시간)

        public Team team;
        public UnitStats stats;
        public SquadState state = SquadState.Idle;

        public Vector3 position;   // 부대 가운데 (y는 지형 높이)
        public float yaw;          // 바라보는 방향(도). 0 = +z(아군 강가 쪽), 180 = -z(적 강가 쪽)
        public int columns = SquadFormation.DefaultColumns;

        public float health;

        // 자리 지킴의 기준. 배치한 자리, 명령으로 도착한 곳이 자리가 된다.
        public Vector3 post;
        public float postYaw;
        SquadState homeState = SquadState.Idle;   // 자리에 있을 때의 상태 (도하 중인 적은 Wading)

        // 행동 방식 (2026-11-29 사용자 결정): 아군은 지역 방어(자리 지킴), 적군은 공격형 — 가장 가까운 아군을 찾아 공격하러 온다.
        // 공격형은 지금 대상이 전멸하거나 공격할 수 없게 되면(휩쓸림·숨음) 그때 가장 가까운 적(숨은 복병 제외)을 다음 대상으로 고른다.
        // 대상을 정한 뒤에는 더 가까운 적이 생겨도 바꾸지 않는다 (2026-12-08 사용자 결정).
        // 조건을 기다리는 적 부대는 없다 (2026-12-08 사용자 결정. 전에는 예비대가 공격받을 때까지 기다렸다).
        public bool aggressive;
        const float AggressiveSearchRadius = 60f;   // 맵 전체 (40 × 26)

        // 물결 (2026-12-08 사용자 결정): 공격형은 이 시각(Time.time)이 되어야 출발한다. 화살을 맞아도 앞당겨지지 않는다.
        // 출발 전에는 진형이 닿은 적에게만 맞선다. 기본값 0 = 처음부터 출발.
        public float departAt;
        public bool Departed => Time.time >= departAt;

        // 홍수가 강을 휩쓰는 동안은 양쪽 모두 강에 새로 들어가지 않고 강가에서 기다린다 (2026-12-08 사용자 결정).
        // 디렉터가 매 프레임 정한다. 이미 강 안에 있는 부대는 그대로 움직인다.
        public static bool RiverClosed;

        // 방어선 진격 (2026-12-23 사용자 결정): 공격형은 공격할 아군이 보이지 않으면(숨은 복병만 남음) 이 z까지 곧장 걸어간다.
        // 가는 길에 아군이 드러나면 공격한다. null이면 그 자리에 선다. 디렉터가 스테이지의 방어선으로 정한다.
        public float? marchZ;
        const float MarchPast = 0.5f;   // 선에 걸치지 않게 이만큼 더 간다 (m)

        // 숨은 부대 (숲 복병). 적이 노리지 않는다. 나서는 순간(돌격·접근) 드러난다.
        public bool hidden;

        // 물속에서 병사 모델이 이보다 깊이 내려가지 않는다 (도하 중인 부대만 쓴다).
        public float floorY = float.NegativeInfinity;

        public readonly List<ToonUnit> members = new List<ToonUnit>();
        int initialCount;
        Vector3[] offsets;
        Vector3 moveTarget;
        SquadState arriveState;
        public Squad target { get; private set; }
        float seekTimer, attackTimer;

        // 지나갈 경유점 (GDD [제안]). 지금은 구조물에 막혔을 때 SquadPathfinder가 정하고, 나중에는 유저 경로가 될 수 있다.
        const float PlanInterval = 0.5f;
        readonly List<Vector3> waypoints = new List<Vector3>();
        public IReadOnlyList<Vector3> Waypoints => waypoints;
        Vector3 plannedGoal = Vector3.positiveInfinity;
        float planTimer;

        // 구조물 (StructureMap). MoveTo가 이번 프레임 이동을 막은 칸을 적어 둔다.
        Vector2Int? blockedCell;
        Vector2Int lastCell = new Vector2Int(int.MinValue, int.MinValue);   // 말뚝 피해는 칸에 들어올 때 한 번
        // 남의 목책을 부수고 있다 (병사 모델이 싸우는 것처럼 들썩인다).
        public bool IsBashing { get; private set; }

        public bool IsArcher => stats.unitClass == UnitClass.Archer;
        public bool IsRanged => stats.range > 2f;
        public bool IsMoving => state == SquadState.Advancing || state == SquadState.Charging || state == SquadState.Approach
                                || state == SquadState.Return || state == SquadState.March;
        // 싸울 수 있는(공격 대상이 되는) 부대
        public bool IsAlive => state != SquadState.Swept && state != SquadState.Dead;
        public float Speed { get; private set; }   // 지금 프레임의 이동 속도 (병사 모델이 따라잡는 데 쓴다)

        // 진형 끝까지의 거리 (부대 가운데에서 앞쪽 끝). 근접 접촉 거리에 쓴다.
        // 남은 병사 수로 잰다 (전에는 6명 기준이라 병사가 열 수보다 적게 남으면 오히려 길어졌다).
        public float BodyRadius => HalfExtents.y;
        public Vector2 HalfExtents => SquadFormation.HalfExtents(members.Count, columns);

        public System.Action<ToonUnit> OnMemberSweptAway;
        public System.Action<Squad, int> OnCasualties;   // 병사가 쓰러질 때 (부대, 쓰러진 수). 역사 재현 판정에 쓴다
        public System.Action<Squad> OnStaked;            // 말뚝에 걸려 피해를 받을 때
        // 원거리 부대가 공격 주기마다 부른다 (쏜 부대, 대상). 피해는 받은 쪽이 화살이 닿을 때 TakeHit으로 준다.
        // 비어 있으면 바로 피해를 준다.
        public System.Action<Squad, Squad> OnRangedAttack;

        public static Squad Create(Transform parent, Team team, UnitStats stats, Vector3 center, float yaw, int columns, IList<GameObject> models)
        {
            var go = new GameObject($"Squad_{team}_{stats.unitClass}");
            go.transform.SetParent(parent, false);
            var s = go.AddComponent<Squad>();
            s.team = team;
            s.stats = stats;
            s.position = new Vector3(center.x, LowPolyTerrain.Height(center.x, center.z), center.z);
            s.yaw = yaw;
            s.post = s.position;
            s.postYaw = yaw;
            s.columns = columns;
            s.health = stats.maxHealth;
            s.initialCount = models.Count;
            s.offsets = SquadFormation.Offsets(models.Count, columns);
            s.seekTimer = Random.value * CombatRules.Current.seekInterval;   // 부대마다 탐색 시점을 흩는다
            go.transform.SetPositionAndRotation(s.position, Quaternion.Euler(0f, yaw, 0f));
            SquadSpatialIndex.Add(s);

            for (int i = 0; i < models.Count; i++)
            {
                var unit = models[i].GetComponent<ToonUnit>();
                if (unit == null) unit = models[i].AddComponent<ToonUnit>();
                unit.Init(s, i);
                s.members.Add(unit);
            }
            SquadHealthBar.Attach(s);
            return s;
        }

        // 진형 슬롯 i의 월드 위치 (xz만 의미 있음).
        public Vector3 SlotPosition(int i) => position + Quaternion.Euler(0f, yaw, 0f) * offsets[i];

        // ---------- 명령 (스테이지 연출) ----------

        // 목표 지점까지 걷는다. 도착하면 그곳이 자리가 되고 arrive 상태가 된다.
        public void Advance(Vector3 target, SquadState arrive, float wadeFloorY = float.NegativeInfinity)
        {
            moveTarget = target;
            arriveState = arrive;
            floorY = wadeFloorY;
            state = SquadState.Advancing;
        }

        // 돌격: 걷기보다 빠르게(UnitStats.ChargeSpeed) 목표로 달려간다. 도착하면 그곳을 자리로 삼아 싸운다.
        public void Charge(Vector3 target)
        {
            if (state != SquadState.Idle) return;
            moveTarget = target;
            arriveState = SquadState.Idle;
            state = SquadState.Charging;
        }

        // 궁병 돌격: 활을 놓고 손무기를 들어 가장 가까운 적에게 달려든다. 자리를 지키지 않고 전투가 끝날 때까지 싸우며, 다시 활을 들지 않는다.
        public void ChargeWithHandWeapons(UnitStats handWeapons)
        {
            if (!IsAlive || !IsRanged) return;
            stats = handWeapons;
            OnRangedAttack = null;
            aggressive = true;
            LoseTarget();   // 쏘던 대상을 놓고 바로 가장 가까운 적을 찾는다
            foreach (var m in members) if (m != null) m.DropBow();
        }

        // 홍수에 휩쓸린다. 부대는 끝나고, 병사 모델은 각자 떠내려간다(연출).
        public void Sweep()
        {
            if (!IsAlive) return;
            state = SquadState.Swept;
            target = null;
            foreach (var m in members) if (m != null) m.Sweep();
        }

        internal void MemberSweptAway(ToonUnit unit) => OnMemberSweptAway?.Invoke(unit);

        // ---------- 전투 ----------

        // attacker에게 한 번 맞는다. 피해(상성·방향·지형 보정)를 계산해 적용한다. weapon은 화살을 쏠 때의 능력치 (없으면 지금 능력치).
        public void TakeHit(Squad attacker, UnitStats weapon = null)
        {
            if (!IsAlive) return;
            var rules = CombatRules.Current;
            if (weapon == null) weapon = attacker.stats;
            var angle = rules.AngleOf(attacker.position, position, yaw);
            float damage = weapon.attack * rules.DamageMultiplier(weapon.unitClass, stats.unitClass, angle,
                CombatRules.TerrainAt(attacker.position.x, attacker.position.z), CombatRules.TerrainAt(position.x, position.z), !weapon.handWeapons);

            health -= damage;
            UpdateCasualties();
            if (health <= 0f) { Die(); return; }

            // 싸우고 있지 않으면 공격자에게 맞선다. 공격형은 맞서지 않고 대상이 끝날 때마다 가장 가까운 적을 고른다.
            if (aggressive) return;
            if ((state == SquadState.Idle || state == SquadState.Wading || state == SquadState.Return) && (!IsRanged || InReach(attacker)))
            {
                target = attacker;
                state = InReach(attacker) ? SquadState.Attack : SquadState.Approach;
            }
        }

        // 구조물(말뚝)에 다친다. 공격자가 없으니 맞서지는 않는다.
        public void TakeStructureDamage(float damage)
        {
            if (!IsAlive) return;
            health -= damage;
            UpdateCasualties();
            if (health <= 0f) Die();
        }

        // 남은 체력 비율만큼만 병사 모델을 남긴다. 줄어든 만큼 뒷줄부터 쓰러지고, 남은 병사로 진형을 다시 짠다.
        void UpdateCasualties()
        {
            int alive = health <= 0f ? 0 : Mathf.CeilToInt(health / stats.maxHealth * initialCount);
            if (alive >= members.Count) return;
            OnCasualties?.Invoke(this, members.Count - alive);
            while (members.Count > alive)
            {
                var m = members[members.Count - 1];
                members.RemoveAt(members.Count - 1);
                if (m != null) m.Fall();
            }
            if (members.Count > 0)
            {
                offsets = SquadFormation.Offsets(members.Count, Mathf.Min(columns, members.Count));
                for (int i = 0; i < members.Count; i++) if (members[i] != null) members[i].slot = i;
            }
        }

        void Die()
        {
            state = SquadState.Dead;
            target = null;
            SquadSpatialIndex.Remove(this);
            foreach (var m in members) if (m != null) m.Fall();
            members.Clear();
            Destroy(gameObject, CorpseTime);
        }

        // 공격이 닿는 거리 (부대 가운데 사이). 궁병은 사거리, 근접은 진형 끝이 맞닿을 때.
        // 긴 창(창병)은 자기 편 목책 너머의 적도 찌른다 (2026-12-08 사용자 결정). 목책을 부수는 적은 너머로 반격하지 못한다.
        float ReachTo(Squad other)
        {
            if (IsRanged) return stats.range;
            float reach = BodyRadius + other.BodyRadius + stats.range * CombatRules.Current.meleeReachScale;
            if (stats.reachesOverPalisade && StructureMap.PalisadeBetween(position, other.position, team))
                reach += CombatRules.Current.overPalisadeReach;
            return reach;
        }

        bool InReach(Squad other) => FlatDistance(position, other.position) <= ReachTo(other);

        static float FlatDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        // 자리에서 leash 안에 있고 공격이 닿을 수 있는 가장 가까운 적.
        // 궁병(원거리)은 걸어 나가지 않고 제자리에서 사거리 안의 적만 노린다.
        // 공격형(적군)은 자리와 상관없이 맵 전체에서 가장 가까운 적을 노린다.
        Squad FindTarget()
        {
            if (IsRanged) return SquadSpatialIndex.NearestEnemy(this, stats.range);
            if (aggressive) return SquadSpatialIndex.NearestEnemy(this, Departed ? AggressiveSearchRadius : ReachGuess());
            float leash = CombatRules.Current.leashRadius;
            var found = SquadSpatialIndex.NearestEnemy(this, leash + ReachGuess());
            if (found == null) return null;
            return FlatDistance(found.position, post) <= leash + ReachTo(found) ? found : null;
        }

        float ReachGuess() => IsRanged ? stats.range : BodyRadius * 2f + 0.5f + stats.range * CombatRules.Current.meleeReachScale;

        // ---------- 매 프레임 ----------

        void Update()
        {
            Speed = 0f;
            IsBashing = false;
            var rules = CombatRules.Current;
            if (hidden && state != SquadState.Idle) hidden = false;   // 나서는 순간 드러난다

            switch (state)
            {
                case SquadState.Advancing:
                case SquadState.Charging:
                    // 부술 수 없는 구조물(자기 편 목책, 기병 앞의 참호)에 막히면 그 앞을 도착 지점으로 삼는다.
                    if (FollowTo(moveTarget, state == SquadState.Charging ? stats.ChargeSpeed : stats.moveSpeed) || CrowdedAt(moveTarget) || HandleBlocked())
                    {
                        post = position;
                        postYaw = yaw;
                        homeState = arriveState;
                        state = arriveState;
                    }
                    break;

                case SquadState.Idle:
                case SquadState.Wading:
                    if (state == homeState) yaw = Mathf.MoveTowardsAngle(yaw, postYaw, TurnSpeed * Time.deltaTime);
                    if ((seekTimer -= Time.deltaTime) > 0f) break;
                    seekTimer = rules.seekInterval;
                    target = FindTarget();
                    if (target != null) state = InReach(target) ? SquadState.Attack : SquadState.Approach;
                    else if (aggressive && Departed && marchZ.HasValue && position.z < marchZ.Value)
                    {
                        moveTarget = new Vector3(position.x, 0f, marchZ.Value + MarchPast);
                        state = SquadState.March;
                    }
                    break;

                case SquadState.March:
                    if (!Departed) { state = SquadState.Idle; break; }   // 홍수 동안 기다리라는 명령을 받았다
                    if (FollowTo(moveTarget, stats.moveSpeed))
                    {
                        post = position;
                        postYaw = yaw;
                        state = homeState = SquadState.Idle;
                        break;
                    }
                    HandleBlocked();
                    if ((seekTimer -= Time.deltaTime) > 0f) break;
                    seekTimer = rules.seekInterval;
                    target = FindTarget();
                    if (target != null) state = InReach(target) ? SquadState.Attack : SquadState.Approach;
                    break;

                case SquadState.Approach:
                    if (!ValidTarget()) { LoseTarget(); break; }
                    if (!aggressive && FlatDistance(position, post) > rules.leashRadius && FlatDistance(target.position, post) > rules.leashRadius + ReachTo(target))
                    {
                        LoseTarget();   // 자리에서 너무 멀어졌다 → 돌아간다
                        break;
                    }
                    if (aggressive && !Departed)
                    {
                        LoseTarget();   // 출발 전 물결은 닿은 적만 상대하고 쫓아가지 않는다
                        break;
                    }
                    if (InReach(target)) { state = SquadState.Attack; break; }
                    FollowTo(target.position, stats.moveSpeed, ReachTo(target) * 0.9f, aggressive ? 0f : rules.leashRadius);
                    HandleBlocked();   // 남의 목책이면 부수고, 부술 수 없으면 그 앞에서 기다린다
                    break;

                case SquadState.Attack:
                    if (!ValidTarget()) { LoseTarget(); break; }
                    if (!InReach(target))
                    {
                        if (IsRanged) LoseTarget();   // 궁병은 쫓지 않고 다음 적을 찾는다
                        else state = SquadState.Approach;
                        break;
                    }
                    Face(target.position);
                    if ((attackTimer -= Time.deltaTime) <= 0f)
                    {
                        attackTimer = stats.attackInterval;
                        // 궁병은 화살을 쏘고, 피해는 화살이 떨어질 때 준다 (ArcherVolley).
                        if (IsRanged && OnRangedAttack != null) OnRangedAttack(this, target);
                        else target.TakeHit(this);
                    }
                    break;

                case SquadState.Return:
                    if (FollowTo(post, stats.moveSpeed)) state = homeState;
                    else if (HandleBlocked())
                    {
                        // 자리로 가는 길이 막혔다 → 선 자리를 새 자리로 삼는다
                        post = position;
                        postYaw = yaw;
                        state = homeState;
                    }
                    else if ((seekTimer -= Time.deltaTime) <= 0f)
                    {
                        // 돌아가는 길에도 새 적이 자리 둘레에 오면 다시 맞선다.
                        seekTimer = rules.seekInterval;
                        target = FindTarget();
                        if (target != null) state = InReach(target) ? SquadState.Attack : SquadState.Approach;
                    }
                    break;
            }

            Separate();
        }

        // 지금 대상을 계속 공격할 수 있는가. 전멸·휩쓸림이면 끝, 숨은 부대(복병)는 공격형이 노리지 않는다.
        // 끝나면 LoseTarget → 공격형은 그 자리에서 다음으로 가장 가까운 적을 고른다.
        bool ValidTarget() => target != null && target.IsAlive && !(aggressive && target.hidden);

        void LoseTarget()
        {
            target = null;
            attackTimer = 0f;
            if (aggressive)
            {
                // 공격형은 돌아가지 않고 선 자리에서 바로 다음 적을 찾는다.
                post = position;
                postYaw = yaw;
                state = SquadState.Idle;
                seekTimer = 0f;
                return;
            }
            state = FlatDistance(position, post) > ArriveDistance ? SquadState.Return : homeState;
        }

        // 경유점을 차례로 지나 goal로 간다. stopShort만큼 앞에서 멈춘다. 도착하면 true.
        // leash가 0보다 크면 자리(post)에서 그 거리 안으로만 돌아간다 (아군 자리 지킴).
        bool FollowTo(Vector3 goal, float baseSpeed, float stopShort = 0f, float leash = 0f)
        {
            PlanRoute(goal, baseSpeed, stopShort, leash);
            while (waypoints.Count > 0)
            {
                if (!MoveTo(waypoints[0], baseSpeed)) return false;
                waypoints.RemoveAt(0);
            }
            return MoveTo(goal, baseSpeed, stopShort);
        }

        // 곧장 가는 길이 구조물에 막혔으면 돌아가는 길을 경유점으로 삼는다. 부수는 편이 더 빠르거나 돌아갈 길이 없으면
        // 경유점 없이 곧장 간다 (남의 목책은 부수고, 부술 수 없으면 그 앞에 선다).
        // 목책이 부서지거나 대상이 움직일 수 있으므로 PlanInterval마다 다시 정한다.
        void PlanRoute(Vector3 goal, float baseSpeed, float stopShort, float leash)
        {
            if (StructureMap.Count == 0) { waypoints.Clear(); return; }
            if ((planTimer -= Time.deltaTime) > 0f && FlatDistance(goal, plannedGoal) < 0.5f) return;
            planTimer = PlanInterval;
            plannedGoal = goal;
            waypoints.Clear();
            float direct = SquadPathfinder.DirectTime(this, position, goal, baseSpeed, stopShort, out bool isBlocked);
            if (isBlocked) SquadPathfinder.FindDetour(this, goal, baseSpeed, stopShort, direct, post, leash, waypoints);
        }

        // point로 이동한다 (지형 보정 적용). stopShort만큼 앞에서 멈춘다. 도착하면 true.
        bool MoveTo(Vector3 point, float baseSpeed, float stopShort = 0f)
        {
            var flat = new Vector3(point.x - position.x, 0f, point.z - position.z);
            float dist = flat.magnitude - stopShort;
            if (dist < ArriveDistance) return true;

            Speed = baseSpeed * CombatRules.Current.MoveMultiplier(stats.unitClass, CombatRules.TerrainAt(position.x, position.z))
                    * StructureMap.MoveMultiplier(stats.unitClass, position);   // 말뚝·참호를 지나는 동안 느려진다
            var dir = flat / flat.magnitude;
            var step = dir * Mathf.Min(Speed * Time.deltaTime, dist);
            Face(point);
            if (FindBlock(position, position + step, dir, HalfExtents, out var cell))
            {
                blockedCell = cell;
                Speed = 0f;
                return false;
            }
            if (RiverClosed && !InRiverAt(position) && InRiverAt(position + step))
            {
                Speed = 0f;   // 홍수가 지나는 강에는 들어가지 않는다. 물이 빠지면 그대로 이어 간다
                return false;
            }
            position.x += step.x;
            position.z += step.z;
            position.y = LowPolyTerrain.Height(position.x, position.z);
            SquadSpatialIndex.Move(this);
            EnterCell();
            return false;
        }

        static bool InRiverAt(Vector3 p) => CombatRules.TerrainAt(p.x, p.z) == BattleTerrain.River;

        // ---------- 부대끼리 밀어내기 ----------

        // 밀려날 수 있는 부대. 적군은 늘, 아군은 나가서 싸우는 근접 부대만.
        // 자리를 지키는 아군, 돌격하는 복병, 자리로 돌아가는 아군은 밀지도 밀리지도 않는다
        // (밀면 배치가 흐트러지고, 궁병 줄이 벽이 되어 복병이 지나가지 못한다).
        bool CanBePushed => IsAlive && (aggressive || (!IsRanged && (state == SquadState.Approach || state == SquadState.Attack)));

        // 다른 부대와 떨어져 있을 반지름. 진형을 원으로 본다 (병사가 줄면 작아진다).
        public float PersonalRadius { get { var h = HalfExtents; return (h.x + h.y) * 0.5f; } }

        // 목표 자리 가까이 왔는데 다른 부대에 밀려 더 못 간다
        bool CrowdedAt(Vector3 goal) => crowded && waypoints.Count == 0 && FlatDistance(position, goal) < CrowdedArrive;

        static readonly List<Squad> neighbors = new List<Squad>();
        bool crowded;   // 이번 프레임에 다른 부대에 밀렸다

        // 같은 편 부대와 겹쳤으면 서로 반대쪽으로 비킨다. 싸우는 부대는 덜, 다가가는 부대는 더 비켜서
        // 나중에 온 부대가 대상을 둘러싸게 된다. 구조물 칸이나 물이 지나는 강으로는 밀려나지 않는다.
        void Separate()
        {
            crowded = false;
            float pushSpeed = stats.moveSpeed * CombatRules.Current.separationSpeed;
            if (pushSpeed <= 0f || !CanBePushed) return;
            float radius = PersonalRadius;
            SquadSpatialIndex.Query(position, radius + MaxPersonalRadius + CombatRules.Current.separationGap, neighbors);
            var push = Vector3.zero;
            foreach (var o in neighbors)
            {
                if (o == this || o.team != team || !o.CanBePushed) continue;
                var away = new Vector3(position.x - o.position.x, 0f, position.z - o.position.z);
                bool fighting = state == SquadState.Attack, otherFighting = o.state == SquadState.Attack;
                float gap = fighting || otherFighting ? 0f : CombatRules.Current.separationGap;   // 걷는 부대끼리는 사이를 띄워 몇 부대인지 보이게
                float dist = away.magnitude, overlap = radius + o.PersonalRadius + gap - dist;
                if (overlap <= OverlapSlack) continue;
                // 거의 같은 자리면 방향을 정할 수 없으므로 번호 순서로 좌우를 가른다.
                if (dist < 0.01f) away = GetInstanceID() < o.GetInstanceID() ? Vector3.right : Vector3.left;
                else away /= dist;
                float share = fighting == otherFighting ? 0.5f : fighting ? FightingShare : 1f - FightingShare;
                push += away * (overlap * share);
            }
            if (push.sqrMagnitude < 1e-8f) return;
            crowded = true;
            float length = push.magnitude;
            var dir = push / length;
            var next = position + dir * Mathf.Min(length, pushSpeed * Time.deltaTime);
            // 옆으로 밀리면 진형의 옆면이 앞이 되므로 앞뒤·좌우 크기를 바꿔서 본다.
            var half = HalfExtents;
            if (Mathf.Abs(Vector3.Dot(dir, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward)) < 0.7f) half = new Vector2(half.y, half.x);
            if (FindBlock(position, next, dir, half, out _)) return;
            if (RiverClosed && !InRiverAt(position) && InRiverAt(next)) return;
            Speed += pushSpeed;   // 병사 모델이 밀려난 자리를 따라잡게
            position = new Vector3(next.x, LowPolyTerrain.Height(next.x, next.z), next.z);
            SquadSpatialIndex.Move(this);
        }

        // ---------- 구조물 ----------

        // from → to로 움직일 때 진형 앞줄이 막는 구조물 칸에 새로 들어가는가. 여러 칸이면 가운데에 가까운 칸.
        // 앞줄을 0.4m 간격으로 짚어 본다 (구조물 칸 0.5m보다 촘촘하게). 이미 걸쳐 있던 칸은 막지 않는다.
        bool FindBlock(Vector3 from, Vector3 to, Vector3 dir, Vector2 half, out Vector2Int cell)
        {
            cell = default;
            if (StructureMap.Count == 0) return false;
            var right = new Vector3(dir.z, 0f, -dir.x);
            int n = SquadPathfinder.FrontSamples(half.x);
            float best = float.MaxValue;
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                float t = Mathf.Lerp(-half.x, half.x, i / (n - 1f));
                var offset = dir * half.y + right * t;
                var next = StructureMap.CellOf(to + offset);
                if (!StructureMap.Blocks(next, stats.unitClass) || StructureMap.CellOf(from + offset) == next) continue;
                if (Mathf.Abs(t) >= best) continue;
                best = Mathf.Abs(t);
                cell = next;
                found = true;
            }
            return found;
        }

        // 이번 프레임 이동이 구조물에 막혔으면 처리한다. 남의 목책이면 공격 주기마다 칸을 부수고(부서지면 지나감),
        // 부술 수 없으면(자기 편 목책, 기병 앞의 참호) 멈춰야 하므로 true.
        bool HandleBlocked()
        {
            if (!blockedCell.HasValue) return false;
            var cell = blockedCell.Value;
            blockedCell = null;
            if (!StructureMap.CanBash(cell, team)) return true;
            IsBashing = true;
            if ((attackTimer -= Time.deltaTime) <= 0f)
            {
                attackTimer = stats.attackInterval;
                StructureMap.Damage(cell, stats.attack);
            }
            return false;
        }

        // 부대 가운데가 새 칸에 들어왔다. 움직이는 기병이 말뚝 칸에 들어오면 피해를 받는다 (돌격 기병 피해).
        void EnterCell()
        {
            if (StructureMap.Count == 0) return;
            var cell = StructureMap.CellOf(position);
            if (cell == lastCell) return;
            lastCell = cell;
            if (state != SquadState.Approach && state != SquadState.Charging && state != SquadState.Advancing && state != SquadState.March) return;
            float damage = StructureMap.ChargeDamage(cell, stats.unitClass);
            if (damage <= 0f) return;
            OnStaked?.Invoke(this);
            TakeStructureDamage(damage);
        }

        // point 쪽으로 몸을 돌린다 (진형도 같이 돈다).
        void Face(Vector3 point)
        {
            var d = new Vector3(point.x - position.x, 0f, point.z - position.z);
            if (d.sqrMagnitude > 1e-6f)
                yaw = Mathf.MoveTowardsAngle(yaw, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, TurnSpeed * Time.deltaTime);
        }

        void LateUpdate() => transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));

        void OnDestroy() => SquadSpatialIndex.Remove(this);

        // Enter Play Mode에서 도메인을 다시 불러오지 않게 설정해도 지난 Play의 부대가 남지 않게 한다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetIndex()
        {
            SquadSpatialIndex.Clear();
            RiverClosed = false;
        }
    }
}
