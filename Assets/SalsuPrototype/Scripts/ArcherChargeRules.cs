using System;
using UnityEngine;

namespace SalsuPrototype
{
    // 궁병 돌격 수치 (모두 [제안] 임시값). 활을 놓은 궁병은 이 능력치로 근접전을 한다. 체력과 받는 상성은 궁병 그대로다.
    // StageDefinition에 들어 있고, 궁병 돌격 명령이 있는 스테이지만 쓴다.
    [Serializable]
    public class ArcherChargeRules
    {
        [Tooltip("한 번 공격할 때 주는 피해")]
        public float attack = 8f;
        [Tooltip("공격 사이의 시간 (초)")]
        public float attackInterval = 1f;
        [Tooltip("공격 사거리 (m). 근접")]
        public float range = 0.8f;
        [Tooltip("달려드는 속도 = 궁병 걷기 속도 × 이 값")]
        public float speedFactor = 1.75f;

        [Header("안내")]
        [Tooltip("적 병사를 이 비율 이상 쓰러뜨리고, 남은 적 부대의 절반 이상이 진흙에 있으면 돌격할 때라고 알려 준다")]
        [Range(0f, 1f)] public float wornRatio = 0.15f;
    }
}
