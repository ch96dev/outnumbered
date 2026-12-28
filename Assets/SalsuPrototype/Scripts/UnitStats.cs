using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 기본 4종 병종 (GDD [확정]). 확장 병종은 필요한 스테이지를 만들 때 추가한다.
    // 병종은 역할과 규칙이고 나라와 상관없다. 겉모습은 나라별로 바뀐다.
    public enum UnitClass { Spearman, Swordsman, Archer, Cavalry }

    // 스테이지가 덮어쓸 수 있는 병종 수치 (StageDefinition.unitOverrides)
    public enum UnitStatField { MaxHealth, Attack, Range, AttackInterval, MoveSpeed }

    // 병종 하나의 능력치. 부대(병사 6명 모델) 단위 값이다 (GDD [제안] "부대 단위로 체력, 공격력, ...").
    // 에셋은 Resources/UnitStats/{병종}.asset 에 있고, 메뉴 Outnumbered > 전투 데이터 에셋 만들기로 없는 것을 만든다.
    // 수치는 모두 임시값이다. 전투 계산을 만들며 맞춘다. 지형에 따른 속도 보정은 CombatRules에 있다.
    [CreateAssetMenu(menuName = "Outnumbered/Unit Stats", fileName = "UnitStats")]
    public class UnitStats : ScriptableObject
    {
        public const string ResourceFolder = "UnitStats";

        // 돌격(복병이 강가로 달려 나갈 때) 속도 = 걷기 속도 × 이 값. 모든 병종 공통.
        public const float ChargeSpeedFactor = 2f;

        public UnitClass unitClass;

        [Header("전투")]
        [Tooltip("부대 체력. 0이 되면 부대가 전멸한다")]
        public float maxHealth = 100f;
        [Tooltip("한 번 공격할 때 주는 피해")]
        public float attack = 10f;
        [Tooltip("공격 사거리(m). 근접 병종은 1m 안팎")]
        public float range = 1f;
        [Tooltip("공격 사이의 시간(초)")]
        public float attackInterval = 1.2f;

        [Header("이동")]
        [Tooltip("걷기 속도(m/초)")]
        public float moveSpeed = 0.7f;

        [Header("지형 규칙")]
        [Tooltip("숲에 두면 숨어 있다가 복병으로 돌격하는 보병인지 (GDD [확정] 숲 복병은 지형 규칙. 창병·검병)")]
        public bool hidesInForest;

        [Header("구조물 규칙")]
        [Tooltip("자기 편 목책 너머의 적을 찌를 수 있는지 (긴 창. GDD [확정] 창병, 2026-12-08)")]
        public bool reachesOverPalisade;

        public float ChargeSpeed => moveSpeed * ChargeSpeedFactor;

        // 활을 놓고 손무기로 싸우는 중 (궁병 돌격). 화살 기준인 공격 상성을 쓰지 않는다.
        [System.NonSerialized] public bool handWeapons;

        // 궁병이 활을 놓고 근접전을 할 때의 능력치. 체력과 병종(받는 상성, 지형 보정)은 그대로다.
        public UnitStats WithHandWeapons(ArcherChargeRules rules)
        {
            var s = Instantiate(this);
            s.name = name + "_HandWeapons";
            s.attack = rules.attack;
            s.range = rules.range;
            s.attackInterval = rules.attackInterval;
            s.moveSpeed = moveSpeed * rules.speedFactor;
            s.handWeapons = true;
            return s;
        }

        static readonly Dictionary<UnitClass, UnitStats> cache = new Dictionary<UnitClass, UnitStats>();
        static UnitStatOverride[] overrides = System.Array.Empty<UnitStatOverride>();

        // 지금 스테이지에서 바꾸는 수치 (StageDefinition.Activate). 앞 스테이지에서 바꾼 값은 남지 않는다.
        public static void UseOverrides(UnitStatOverride[] stageOverrides)
        {
            overrides = stageOverrides ?? System.Array.Empty<UnitStatOverride>();
            cache.Clear();
        }

        // 지금 스테이지의 병종 능력치. 에셋이 없으면 코드 기본값을 쓰고 한 번 경고한다.
        public static UnitStats Get(UnitClass unitClass)
        {
            if (cache.TryGetValue(unitClass, out var stats) && stats != null) return stats;
            stats = Resources.Load<UnitStats>($"{ResourceFolder}/{unitClass}");
            if (stats == null)
            {
                Debug.LogWarning($"[UnitStats] Resources/{ResourceFolder}/{unitClass}.asset 이 없어 코드 기본값을 씁니다. 메뉴 Outnumbered > 전투 데이터 에셋 만들기");
                stats = CreateDefault(unitClass);
            }
            // 덮어쓸 값이 있으면 복사본에 넣는다. 에셋은 모든 스테이지가 함께 쓰므로 고치지 않는다.
            if (System.Array.Exists(overrides, o => o.unitClass == unitClass))
            {
                stats = Instantiate(stats);
                foreach (var o in overrides) if (o.unitClass == unitClass) stats.Apply(o);
            }
            cache[unitClass] = stats;
            return stats;
        }

        void Apply(UnitStatOverride o)
        {
            switch (o.field)
            {
                case UnitStatField.MaxHealth: maxHealth = o.value; break;
                case UnitStatField.Attack: attack = o.value; break;
                case UnitStatField.Range: range = o.value; break;
                case UnitStatField.AttackInterval: attackInterval = o.value; break;
                case UnitStatField.MoveSpeed: moveSpeed = o.value; break;
            }
        }

        // 기본값 (임시). GDD 병종 표의 역할을 따른다:
        // 창병 = 버팀·느림, 검병 = 근접 주력, 궁병 = 원거리·근접에 약함, 기병 = 빠름·돌격.
        public static UnitStats CreateDefault(UnitClass unitClass)
        {
            var s = CreateInstance<UnitStats>();
            s.unitClass = unitClass;
            s.name = unitClass.ToString();
            switch (unitClass)
            {
                case UnitClass.Spearman:
                    s.Set(health: 120f, attack: 8f, range: 1.2f, interval: 1.2f, speed: 0.7f);
                    s.hidesInForest = true;
                    s.reachesOverPalisade = true;
                    break;
                case UnitClass.Swordsman:
                    s.Set(health: 110f, attack: 10f, range: 0.8f, interval: 1.0f, speed: 0.8f);
                    s.hidesInForest = true;
                    break;
                case UnitClass.Archer:
                    s.Set(health: 70f, attack: 3f, range: 8f, interval: 2.5f, speed: 0.8f);
                    break;
                case UnitClass.Cavalry:
                    s.Set(health: 100f, attack: 12f, range: 0.9f, interval: 1.1f, speed: 1.8f);
                    break;
            }
            return s;
        }

        void Set(float health, float attack, float range, float interval, float speed)
        {
            maxHealth = health;
            this.attack = attack;
            this.range = range;
            attackInterval = interval;
            moveSpeed = speed;
        }
    }
}
