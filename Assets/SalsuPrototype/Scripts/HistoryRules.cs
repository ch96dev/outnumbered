using UnityEngine;

namespace SalsuPrototype
{
    // 역사 내용에 붙이는 라벨 (GDD "역사 고증 표기" [확정])
    public enum HistoryLabel { Record, Legend, Estimate }

    // 역사 재현 판정 기준과, 재현하고 이겼을 때 공개할 전투 정보.
    // 기본값은 살수대첩. 나중에 StageDefinition으로 옮긴다 (ROADMAP M2).
    [System.Serializable]
    public class HistoryRules
    {
        [System.Serializable]
        public struct Line
        {
            public HistoryLabel label;
            public string text;
            public Line(HistoryLabel label, string text) { this.label = label; this.text = text; }
        }

        [Tooltip("둑이 휩쓴 적과 그 전에 이미 죽은 적을 더한 수가 전체 적의 이 비율 이상이면 역사 재현 (2026-12-23 사용자 결정)")]
        [Range(0f, 1f)] public float sweptRatio = 0.5f;

        public string battleName = "살수대첩";
        public int year = 612;
        public Line[] lines =
        {
            new Line(HistoryLabel.Record, "『삼국사기』·『수서』에는 수나라 별동대 30만 5천 명 중 2,700명만 살아 돌아갔다고 나옵니다."),
            new Line(HistoryLabel.Legend, "둑을 터뜨렸다는 이야기는 후대의 전승이며 『삼국사기』에는 나오지 않습니다."),
        };

        // lostToFlood: 휩쓸린 적 + 그 전에 죽은 적. 둑에 한 명도 휩쓸리지 않았으면 0이라 재현이 되지 않는다.
        public bool IsReproduced(int lostToFlood, int enemyTotal) =>
            lostToFlood > 0 && lostToFlood >= enemyTotal * sweptRatio - 0.001f;

        public static string LabelText(HistoryLabel label)
        {
            switch (label)
            {
                case HistoryLabel.Record: return "기록";
                case HistoryLabel.Legend: return "전승";
                default: return "추정";
            }
        }
    }
}
