using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 기본 4종 병종 (GDD [확정]). 확장 병종은 필요한 스테이지를 만들 때 추가한다.
    // 병종은 역할과 규칙이고 나라와 상관없다. 겉모습은 나라별로 바뀐다.
    public enum UnitClass { Spearman, Swordsman, Archer, Cavalry }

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
        public string displayName;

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

        static readonly Dictionary<UnitClass, UnitStats> cache = new Dictionary<UnitClass, UnitStats>();

        // 병종 능력치. 에셋이 없으면 코드 기본값을 쓰고 한 번 경고한다.
        public static UnitStats Get(UnitClass unitClass)
        {
            if (cache.TryGetValue(unitClass, out var stats) && stats != null) return stats;
            stats = Resources.Load<UnitStats>($"{ResourceFolder}/{unitClass}");
            if (stats == null)
            {
                Debug.LogWarning($"[UnitStats] Resources/{ResourceFolder}/{unitClass}.asset 이 없어 코드 기본값을 씁니다. 메뉴 Outnumbered > 전투 데이터 에셋 만들기");
                stats = CreateDefault(unitClass);
            }
            cache[unitClass] = stats;
            return stats;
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
                    s.Set("창병", health: 120f, attack: 8f, range: 1.2f, interval: 1.2f, speed: 0.7f);
                    s.hidesInForest = true;
                    s.reachesOverPalisade = true;
                    break;
                case UnitClass.Swordsman:
                    s.Set("검병", health: 110f, attack: 10f, range: 0.8f, interval: 1.0f, speed: 0.8f);
                    s.hidesInForest = true;
                    break;
                case UnitClass.Archer:
                    s.Set("궁병", health: 70f, attack: 3f, range: 8f, interval: 2.5f, speed: 0.8f);
                    break;
                case UnitClass.Cavalry:
                    s.Set("기병", health: 100f, attack: 12f, range: 0.9f, interval: 1.1f, speed: 1.8f);
                    break;
            }
            return s;
        }

        void Set(string name, float health, float attack, float range, float interval, float speed)
        {
            displayName = name;
            maxHealth = health;
            this.attack = attack;
            this.range = range;
            attackInterval = interval;
            moveSpeed = speed;
        }
    }
}
