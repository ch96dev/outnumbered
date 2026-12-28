using UnityEngine;

namespace SalsuPrototype
{
    // 이겼을 때의 별점 기준 (GDD "평가" [확정]): 승리 / 아군 손실 / 남은 금. 별마다 따로 받는다.
    // 어떤 방법으로 이겼든 받을 수 있고, 역사 재현(HistoryRules)과는 상관없다. 기본값은 살수대첩. StageDefinition에 들어 있다.
    [System.Serializable]
    public class StarRules
    {
        public const int Max = 3;

        [Tooltip("잃은 아군 병사가 처음의 이 비율 이하면 별 하나")]
        [Range(0f, 1f)] public float maxLossRatio = 0.3f;
        [Tooltip("전투가 끝났을 때 금이 이만큼 이상 남아 있으면 별 하나 (2026-12-26 사용자 결정: 60)")]
        public int minGoldLeft = 60;

        // 별 세 개의 조건. 브리핑은 조건만, 준비 화면은 "별:"을 붙여 보여 준다.
        public string Goals => GameText.Get("star.goals", Percent(maxLossRatio), minGoldLeft);
        public string Summary => GameText.Get("star.summary", Goals);

        // 기준을 넘었는데 같은 숫자로 보이지 않게 올림한다 (30.4% → 31%).
        public static int Percent(float ratio) => Mathf.CeilToInt(ratio * 100f - 0.001f);

        public StarResult Judge(int alliesStart, int alliesAlive, int goldLeft)
        {
            float loss = alliesStart > 0 ? (alliesStart - alliesAlive) / (float)alliesStart : 0f;
            return new StarResult { rules = this, lossRatio = loss, goldLeft = goldLeft, lowLoss = loss <= maxLossRatio + 0.0001f, goldKept = goldLeft >= minGoldLeft };
        }
    }

    // 이긴 전투 한 번의 별점
    public struct StarResult
    {
        public StarRules rules;
        public float lossRatio;
        public int goldLeft;
        public bool lowLoss, goldKept;

        public int Count => 1 + (lowLoss ? 1 : 0) + (goldKept ? 1 : 0);   // 이기면 하나는 늘 받는다
        public string Icons => IconsFor(Count);
        public static string IconsFor(int count) => new string('★', count) + new string('☆', StarRules.Max - count);

        // 결과 화면의 조건별 줄
        public string Details => $"★ {GameText.Get("star.win")}\n"
            + $"{Icon(lowLoss)} {GameText.Get("star.loss", StarRules.Percent(lossRatio), StarRules.Percent(rules.maxLossRatio))}\n"
            + $"{Icon(goldKept)} {GameText.Get("star.gold", goldLeft, rules.minGoldLeft)}";


        static char Icon(bool earned) => earned ? '★' : '☆';
    }
}
