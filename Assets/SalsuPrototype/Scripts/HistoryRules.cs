using UnityEngine;

namespace SalsuPrototype
{
    // 역사 내용에 붙이는 라벨 (GDD "역사 고증 표기" [확정])
    public enum HistoryLabel { Record, Legend, Estimate }

    // 문장을 어디에 보여 줄지. 결과 화면은 짧게, 전투 기록관은 자세히 (GDD [확정])
    public enum HistoryPlace { Both, ResultOnly, ArchiveOnly }

    // 역사를 재현했는지 무엇으로 정하는가. 스테이지마다 다르다.
    // Flood: 둑으로 적을 휩쓸기 (살수대첩). StakesAndMud: 기병을 말뚝에 걸고, 적을 진흙·말뚝에서 쓰러뜨리기 (아쟁쿠르)
    public enum ReproductionType { Flood, StakesAndMud }

    // 역사 재현 판정에 쓰는 전투 집계. StageDirector가 전투 중에 센다.
    public struct BattleTally
    {
        public int enemySoldiers;     // 전체 적 병사 수
        public int lostToFlood;       // 휩쓸린 적 + 그 전에 죽은 적. 한 명도 휩쓸리지 않았으면 0
        public int cavalrySquads;     // 전체 적 기병 부대 수
        public int stakedCavalry;     // 말뚝에 걸려 피해를 받은 적 기병 부대 수
        public int lostInMudOrStakes; // 부대가 진흙이나 말뚝 칸에 있을 때 쓰러진 적 병사 수
    }

    // 역사 재현 판정 기준과, 재현하고 이겼을 때 공개할 전투 정보.
    // 기본값은 살수대첩. StageDefinition에 들어 있다.
    [System.Serializable]
    public class HistoryRules
    {
        [System.Serializable]
        public struct Line
        {
            public HistoryLabel label;
            [Tooltip("문구 표(GameText)의 키")]
            public string key;
            [Tooltip("출처 이름의 키 (전투 기록관에서 보여 준다). 확인하지 못했으면 비워 둔다")]
            public string sourceKey;
            public HistoryPlace place;
            public Line(HistoryLabel label, string key, string sourceKey = "", HistoryPlace place = HistoryPlace.Both)
            {
                this.label = label;
                this.key = key;
                this.sourceKey = sourceKey;
                this.place = place;
            }

            public string Text => GameText.Get(key);
        }

        // 학자마다 다른 수치. 기록과 추정 범위를 나란히 보여 준다 (GDD [확정] 전투 기록관)
        [System.Serializable]
        public struct Estimate
        {
            [Tooltip("문구 표의 키. 뒤에 .subject(무엇의 수치인지), .recorded(사료에 적힌 값), .source(그 사료 이름), .range(추정 범위)를 붙여 찾는다. .range는 근거를 찾지 못했으면 문구 표에 넣지 않는다")]
            public string key;
            public Estimate(string key) { this.key = key; }
        }

        public ReproductionType reproduction = ReproductionType.Flood;
        [Tooltip("[Flood] 둑이 휩쓴 적과 그 전에 이미 죽은 적을 더한 수가 전체 적의 이 비율 이상이면 역사 재현 (2026-12-23 사용자 결정)")]
        [Range(0f, 1f)] public float sweptRatio = 0.5f;
        [Tooltip("[StakesAndMud] 적 기병 부대 중 이 비율 이상이 말뚝에 걸려야 한다 (2026-12-26 사용자 결정)")]
        [Range(0f, 1f)] public float stakedCavalryRatio = 0.5f;
        [Tooltip("[StakesAndMud] 전체 적 중 이 비율 이상이 진흙이나 말뚝에서 쓰러져야 한다 (2026-12-26 사용자 결정)")]
        [Range(0f, 1f)] public float mudOrStakesRatio = 0.5f;

        public int year = 612;
        public Line[] lines =
        {
            new Line(HistoryLabel.Record, "Salsu.history.survivors", "Salsu.history.survivors.source"),
            new Line(HistoryLabel.Record, "Salsu.history.crossing", "Salsu.history.crossing.source", HistoryPlace.ArchiveOnly),
            new Line(HistoryLabel.Legend, "Salsu.history.sandbags", "Salsu.history.sandbags.source", HistoryPlace.ArchiveOnly),
            new Line(HistoryLabel.Legend, "Salsu.history.dam"),
        };
        [Tooltip("추정치 범위 (전투 기록관에서 보여 준다)")]
        public Estimate[] estimates = { new Estimate("Salsu.estimate.army") };

        // 이긴 전투가 역사 재현인가. 전술 명령을 썼는지는 보지 않는다.
        public bool IsReproduced(BattleTally t)
        {
            switch (reproduction)
            {
                case ReproductionType.StakesAndMud:
                    return Reached(t.stakedCavalry, t.cavalrySquads, stakedCavalryRatio)
                           && Reached(t.lostInMudOrStakes, t.enemySoldiers, mudOrStakesRatio);
                default:
                    return Reached(t.lostToFlood, t.enemySoldiers, sweptRatio);
            }
        }

        // 한 번도 없었으면 비율과 상관없이 재현이 아니다.
        static bool Reached(int count, int total, float ratio) => count > 0 && count >= total * ratio - 0.001f;

        public static string LabelText(HistoryLabel label)
        {
            switch (label)
            {
                case HistoryLabel.Record: return GameText.Get("history.record");
                case HistoryLabel.Legend: return GameText.Get("history.legend");
                default: return GameText.Get("history.estimate");
            }
        }
    }
}
