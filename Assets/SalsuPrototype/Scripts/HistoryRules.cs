using UnityEngine;

namespace SalsuPrototype
{
    // 역사 내용에 붙이는 라벨 (GDD "역사 고증 표기" [확정])
    public enum HistoryLabel { Record, Legend, Estimate }

    // 역사 재현 판정 기준과, 재현하고 이겼을 때 공개할 전투 정보.
    // 기본값은 살수대첩. StageDefinition에 들어 있다.
    [System.Serializable]
    public class HistoryRules
    {
        [System.Serializable]
        public struct Line
        {
            public HistoryLabel label;
            public string text;
            [Tooltip("출처 이름 (전투 기록관에서 보여 준다). 확인하지 못했으면 비워 둔다")]
            public string source;
            public Line(HistoryLabel label, string text, string source = "") { this.label = label; this.text = text; this.source = source; }
        }

        // 학자마다 다른 수치. 기록과 추정 범위를 나란히 보여 준다 (GDD [확정] 전투 기록관)
        [System.Serializable]
        public struct Estimate
        {
            public string subject;    // 무엇의 수치인지
            public string recorded;   // 사료에 적힌 값
            public string range;      // 추정 범위
            public Estimate(string subject, string recorded, string range) { this.subject = subject; this.recorded = recorded; this.range = range; }
        }

        [Tooltip("둑이 휩쓴 적과 그 전에 이미 죽은 적을 더한 수가 전체 적의 이 비율 이상이면 역사 재현 (2026-12-23 사용자 결정)")]
        [Range(0f, 1f)] public float sweptRatio = 0.5f;

        public string battleName = "살수대첩";
        public int year = 612;
        public Line[] lines =
        {
            new Line(HistoryLabel.Record, "『삼국사기』·『수서』에는 수나라 별동대 30만 5천 명 중 2,700명만 살아 돌아갔다고 나옵니다.", "『삼국사기』, 『수서』"),
            new Line(HistoryLabel.Legend, "둑을 터뜨렸다는 이야기는 후대의 전승이며 『삼국사기』에는 나오지 않습니다."),
        };
        [Tooltip("추정치 범위 (전투 기록관에서 보여 준다)")]
        public Estimate[] estimates = { new Estimate("수나라 별동대 병력", "30만 5천", "수만~10만") };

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
