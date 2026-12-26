using System;
using UnityEngine;

namespace SalsuPrototype
{
    // 수공 스테이지의 수치. 기본값은 살수대첩 (모두 [제안]). StageDefinition에 들어 있고, 둑 무너뜨리기 명령이 있는 스테이지만 쓴다.
    [Serializable]
    public class FloodRules
    {
        [Header("물")]
        [Tooltip("둑이 무너진 뒤 물이 빠지기 시작할 때까지 (초). 그동안 강에 있는 부대는 휩쓸리고, 강에 새로 들어가지 못한다")]
        public float duration = 15f;
        [Tooltip("물마루가 하류로 밀려가는 속도 (m/초)")]
        public float frontSpeed = 4.5f;   // 둑(-8.25)에서 지도 끝(20)까지 약 6.3초
        [Tooltip("수위가 오르는 높이 (m)")]
        public float rise = 0.22f;
        [Tooltip("수위가 다 오르거나 내리는 데 걸리는 시간 (초)")]
        public float riseDuration = 1.5f;

        // 홍수 동안 건너편에서 기다리는 적은 아군 원거리 부대의 사거리 밖으로 물러선다 (2026-12-08 사용자 결정)
        [Header("홍수 중 대기하는 적")]
        [Tooltip("아군 사거리보다 이만큼 더 떨어진다 (m)")]
        public float holdRangeMargin = 0.5f;
        [Tooltip("이보다 뒤(고원)로는 물러서지 않는다")]
        public float minHoldZ = -9f;

        [Header("복병 돌격")]
        [Tooltip("물마루가 이 거리 안으로 오면 돌격한다 (m)")]
        public float ambushTriggerDistance = 2f;
        [Tooltip("돌격해서 서는 자리. 강 중심선에서 떨어진 거리 (m)")]
        public float ambushBankDistance = 2.1f;
        [Tooltip("같은 줄 앞에 다른 복병이 있을 때 그 뒤에 서는 간격 (m)")]
        public float ambushRowGap = 0.9f;

        [Header("안내")]
        [Tooltip("둑이 무너지고 휩쓸린 적 수를 알려 줄 때까지 (초)")]
        public float sweptMessageDelay = 3.2f;
    }
}
