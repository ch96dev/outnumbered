using System;
using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 전투에서 쓰는 땅 종류. 배치 구역(CellZone)과 따로 둔다: 배치 구역은 "어디에 놓을 수 있나",
    // 이것은 "그 자리에서 싸우면 어떻게 되나"다.
    public enum BattleTerrain { Open, Forest, River, Mud }

    // 공격받는 부대 쪽에서 본 공격 방향.
    public enum AttackAngle { Front, Side, Rear }

    // 병종 상성 한 줄: attacker가 defender를 칠 때 피해 배수.
    [Serializable]
    public class ClassMatchup
    {
        public UnitClass attacker;
        public UnitClass defender;
        public float multiplier = 1f;
        [Tooltip("정면에서 칠 때만 적용 (예: 창병 정면을 들이받는 기병)")]
        public bool frontOnly;
        public string note;
    }

    // 지형 보정 한 줄. allClasses면 모든 병종, 아니면 unitClass에만 적용.
    [Serializable]
    public class TerrainModifier
    {
        public BattleTerrain terrain;
        public bool allClasses = true;
        public UnitClass unitClass;
        [Tooltip("이동 속도 배수")]
        public float move = 1f;
        [Tooltip("이 지형에 선 부대가 줄 때의 피해 배수")]
        public float attack = 1f;
        [Tooltip("이 지형에 선 부대가 받을 때의 피해 배수 (1보다 작으면 덜 받음)")]
        public float damageTaken = 1f;
        public string note;

        public bool AppliesTo(UnitClass c) => allClasses || unitClass == c;
    }

    // 병종 상성과 지형 보정 (GDD [확정] "병종끼리 상성에 지형 보정을 더한다"). 수치는 모두 임시값이다.
    // 에셋은 Resources/CombatRules.asset. 메뉴 Outnumbered > 전투 데이터 에셋 만들기로 없으면 만든다.
    [CreateAssetMenu(menuName = "Outnumbered/Combat Rules", fileName = "CombatRules")]
    public class CombatRules : ScriptableObject
    {
        public const string ResourcePath = "CombatRules";

        [Header("공격 방향")]
        public float sideMultiplier = 1.25f;
        public float rearMultiplier = 1.5f;
        [Tooltip("기병이 측면·후방을 칠 때 더 곱한다 (GDD: 기병은 측면을 보인 보병에 강함)")]
        public float cavalryFlankBonus = 1.2f;
        [Tooltip("이 각도 안이면 정면, 180에서 이만큼 안이면 후방 (도)")]
        public float frontHalfAngle = 60f;

        [Header("부대 행동 (상태 머신)")]
        [Tooltip("자리 지킴 (GDD [확정]): 배치한 자리에서 이 거리(m) 안으로 들어온 적에게만 나가 싸우고, 적이 없으면 자리로 돌아간다")]
        public float leashRadius = 4f;
        [Tooltip("근접 병종이 맞닿았다고 볼 진형 끝 사이 거리 = 사거리 × 이 값 (m)")]
        public float meleeReachScale = 0.25f;
        [Tooltip("목책 너머를 찌를 수 있는 병종(UnitStats.reachesOverPalisade)이 자기 편 목책을 사이에 둔 적에게 더 닿는 거리 (m). 목책 칸 두께 0.5m + 여유")]
        public float overPalisadeReach = 0.8f;
        [Tooltip("적을 다시 찾는 간격 (초)")]
        public float seekInterval = 0.25f;
        [Tooltip("같은 편 부대와 겹쳤을 때 서로 비키는 속도 = 이동 속도 × 이 값. 0이면 밀어내지 않는다")]
        public float separationSpeed = 1f;
        [Tooltip("싸우지 않고 걷는 같은 편 부대끼리 두는 간격 (m)")]
        public float separationGap = 0.3f;

        [Header("병종 상성")]
        public List<ClassMatchup> matchups = new List<ClassMatchup>();

        [Header("지형 보정")]
        public List<TerrainModifier> terrainModifiers = new List<TerrainModifier>();

        static CombatRules current;

        public static CombatRules Current
        {
            get
            {
                if (current != null) return current;
                current = Resources.Load<CombatRules>(ResourcePath);
                if (current == null)
                {
                    Debug.LogWarning($"[CombatRules] Resources/{ResourcePath}.asset 이 없어 코드 기본값을 씁니다. 메뉴 Outnumbered > 전투 데이터 에셋 만들기");
                    current = CreateDefault();
                }
                return current;
            }
        }

        // ---------- 계산 ----------

        // attacker가 defender를 칠 때 기본 공격력에 곱할 값. 상성 × 방향 × 공격자 지형 × 방어자 지형.
        // useMatchups가 false면 상성을 뺀다 (활을 놓은 궁병: 궁병의 공격 상성은 화살 기준이다).
        public float DamageMultiplier(UnitClass attacker, UnitClass defender, AttackAngle angle,
            BattleTerrain attackerTerrain, BattleTerrain defenderTerrain, bool useMatchups = true)
        {
            float m = 1f;
            foreach (var r in matchups)
                if (useMatchups && r.attacker == attacker && r.defender == defender && (!r.frontOnly || angle == AttackAngle.Front))
                    m *= r.multiplier;

            if (angle != AttackAngle.Front)
            {
                m *= angle == AttackAngle.Rear ? rearMultiplier : sideMultiplier;
                if (attacker == UnitClass.Cavalry) m *= cavalryFlankBonus;
            }

            foreach (var t in terrainModifiers)
            {
                if (t.terrain == attackerTerrain && t.AppliesTo(attacker)) m *= t.attack;
                if (t.terrain == defenderTerrain && t.AppliesTo(defender)) m *= t.damageTaken;
            }
            return m;
        }

        // 이 지형에서의 이동 속도 배수.
        public float MoveMultiplier(UnitClass unitClass, BattleTerrain terrain)
        {
            float m = 1f;
            foreach (var t in terrainModifiers)
                if (t.terrain == terrain && t.AppliesTo(unitClass)) m *= t.move;
            return m;
        }

        // 공격받는 부대(위치, 바라보는 방향 yaw)에서 본 공격자의 방향.
        public AttackAngle AngleOf(Vector3 attackerPos, Vector3 defenderPos, float defenderYaw)
        {
            var toAttacker = attackerPos - defenderPos;
            toAttacker.y = 0f;
            if (toAttacker.sqrMagnitude < 1e-6f) return AttackAngle.Front;
            var forward = Quaternion.Euler(0f, defenderYaw, 0f) * Vector3.forward;
            float angle = Vector3.Angle(forward, toAttacker);
            if (angle <= frontHalfAngle) return AttackAngle.Front;
            if (angle >= 180f - frontHalfAngle) return AttackAngle.Rear;
            return AttackAngle.Side;
        }

        // 월드 위치의 전투 지형. 강물 안 → 강, 숲 구역 → 숲, 진흙 띠 → 진흙, 나머지 → 평지.
        public static BattleTerrain TerrainAt(float x, float z)
        {
            if (LowPolyTerrain.InRiver(x, z)) return BattleTerrain.River;
            if (PlacementZoneMap.IsForest(x, z)) return BattleTerrain.Forest;
            if (LowPolyTerrain.InMud(x, z)) return BattleTerrain.Mud;
            return BattleTerrain.Open;
        }

        // ---------- 기본값 (임시) ----------
        // GDD 병종 표: 창병 > 기병, 검병 > 창병, 궁병 > 느린 보병, 기병 > 궁병·측면 보병,
        // 검병은 방패로 화살에 강함, 궁병은 근접에 약함, 기병은 창병 정면에 약함, 숲·진흙에서 기병이 약해짐.
        public static CombatRules CreateDefault()
        {
            var r = CreateInstance<CombatRules>();
            r.name = "CombatRules";
            r.matchups = new List<ClassMatchup>
            {
                M(UnitClass.Spearman, UnitClass.Cavalry, 1.5f, false, "창병은 기병에 강함"),
                M(UnitClass.Cavalry, UnitClass.Spearman, 0.6f, true, "기병은 창병 정면에 약함"),
                M(UnitClass.Swordsman, UnitClass.Spearman, 1.3f, false, "검병은 창병에 강함"),
                M(UnitClass.Archer, UnitClass.Spearman, 1.2f, false, "궁병은 느린 보병(창병)에 강함"),
                M(UnitClass.Archer, UnitClass.Swordsman, 0.6f, false, "검병은 방패로 화살에 강함"),
                M(UnitClass.Cavalry, UnitClass.Archer, 1.6f, false, "기병은 궁병에 강함"),
                M(UnitClass.Swordsman, UnitClass.Archer, 1.4f, false, "궁병은 근접(검병)에 약함"),
            };
            r.terrainModifiers = new List<TerrainModifier>
            {
                new TerrainModifier { terrain = BattleTerrain.River, allClasses = true, move = 0.7f, attack = 0.8f, damageTaken = 1.2f,
                    note = "강물을 헤치는 부대는 느리고 제대로 싸우지 못한다" },
                new TerrainModifier { terrain = BattleTerrain.Forest, allClasses = true, damageTaken = 0.85f,
                    note = "숲은 몸을 가려 준다" },
                new TerrainModifier { terrain = BattleTerrain.Forest, allClasses = false, unitClass = UnitClass.Cavalry, move = 0.6f, attack = 0.7f,
                    note = "숲에서 기병은 느리고 약해진다" },
                // 진흙은 무거운 병종만 크게 느리게 한다 (GDD [확정], 2026-12-26). 편은 가리지 않는다.
                Mud(UnitClass.Cavalry, 0.45f, 1.3f, "진흙에 말이 빠진다"),
                Mud(UnitClass.Swordsman, 0.5f, 1.3f, "갑옷 입은 보병은 진흙에 빠져 지친다"),
                Mud(UnitClass.Spearman, 0.75f, 1f, "창병은 진흙에서 조금 느려진다"),
                Mud(UnitClass.Archer, 0.95f, 1f, "가벼운 궁병은 거의 영향이 없다"),
            };
            return r;
        }

        static TerrainModifier Mud(UnitClass c, float move, float damageTaken, string note) =>
            new TerrainModifier { terrain = BattleTerrain.Mud, allClasses = false, unitClass = c, move = move, damageTaken = damageTaken, note = note };

        static ClassMatchup M(UnitClass a, UnitClass d, float m, bool frontOnly, string note) =>
            new ClassMatchup { attacker = a, defender = d, multiplier = m, frontOnly = frontOnly, note = note };
    }
}
