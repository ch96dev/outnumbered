using UnityEngine;

namespace SalsuPrototype
{
    // 스테이지마다 지켜야 할 것 (GDD "패배 조건" [확정]). 거점·지휘관은 그것이 나오는 스테이지를 만들 때 추가한다.
    public enum ProtectType { None, DefenseLine }

    public enum DefeatReason { None, AllAlliesDead, LineCrossed, TimeOver }

    // 스테이지의 패배 조건 수치. 아군 전멸과 시간 초과는 공통이고, 지켜야 할 것은 스테이지마다 다르다.
    // 기본값은 살수대첩 (2026-12-23 사용자 결정). StageDefinition에 들어 있다.
    [System.Serializable]
    public class DefeatRules
    {
        [Tooltip("스테이지에서 지켜야 할 것")]
        public ProtectType protect = ProtectType.DefenseLine;
        [Tooltip("방어선의 z. 적 부대 가운데가 이 선에 닿으면 넘은 것으로 센다 (아군 진영 뒤, 강가가 언덕으로 오르기 시작하는 곳)")]
        public float lineZ = 9f;
        [Tooltip("이 수의 적 부대가 방어선을 넘으면 패배")]
        public int lineSquads = 3;
        [Tooltip("상한 시간(초). 이 안에 이기지 못하면 패배")]
        public float timeLimit = 360f;

        // 지금 상황이 패배인지. alliesAlive는 살아 있는 아군 부대 수, alliesTotal은 전투를 시작할 때의 아군 부대 수.
        // 부대 없이 시작했으면(둑만 쌓은 배치) 전멸로 치지 않는다.
        public DefeatReason Judge(int alliesAlive, int alliesTotal, int crossedSquads, float battleTime)
        {
            if (alliesTotal > 0 && alliesAlive == 0) return DefeatReason.AllAlliesDead;
            if (protect == ProtectType.DefenseLine && crossedSquads >= lineSquads) return DefeatReason.LineCrossed;
            if (battleTime >= timeLimit) return DefeatReason.TimeOver;
            return DefeatReason.None;
        }

        public string Describe(DefeatReason reason)
        {
            switch (reason)
            {
                case DefeatReason.AllAlliesDead: return GameText.Get("defeat.allDead");
                case DefeatReason.LineCrossed: return GameText.Get("defeat.line", lineSquads);
                case DefeatReason.TimeOver: return GameText.Get("defeat.time", FormatTime(timeLimit));
                default: return "";
            }
        }

        public static string FormatTime(float seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return $"{s / 60}:{s % 60:00}";
        }
    }
}
