using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 재료·파기가 모양을 이루면 되는 구조물 (GDD 기본 4종). None은 아직 구조물이 아닌 칸(재료 더미, 판 구덩이).
    public enum StructureType { None, Palisade, Stakes, Trench, Dam }

    // 스테이지가 덮어쓸 수 있는 구조물 수치 (StageDefinition.structureOverrides)
    public enum StructureStatField { MinCells, HealthPerCell, InfantryMove, CavalryMove, CavalryChargeDamage }

    // 구조물 하나의 규칙 수치. 칸 단위 값이다. 효과(막기·감속·기병 피해)는 부대 이동·전투(M1 Squad·상태 머신)에서 쓴다.
    // 에셋은 Resources/StructureStats/{종류}.asset. 둑은 기믹 장치라 수치가 없다.
    // 수치는 모두 임시값이다.
    [CreateAssetMenu(menuName = "Outnumbered/Structure Stats", fileName = "StructureStats")]
    public class StructureStats : ScriptableObject
    {
        public const string ResourceFolder = "StructureStats";

        public StructureType type;
        public string displayName;

        [Header("모양")]
        [Tooltip("빈틈없이(상하좌우로) 이어진 칸이 이 수 이상이어야 이 구조물이 된다")]
        public int minCells = 1;

        [Header("막기·내구도")]
        [Tooltip("부대가 지나갈 수 없다 (부숴야 지나감)")]
        public bool blocksMovement;
        [Tooltip("칸 하나의 내구도. 0이면 부서지지 않는다")]
        public float healthPerCell;

        [Header("감속·피해")]
        [Tooltip("보병(창병·검병·궁병)이 지나갈 때 이동 속도 배수")]
        public float infantryMove = 1f;
        [Tooltip("기병이 지나갈 때 이동 속도 배수")]
        public float cavalryMove = 1f;
        [Tooltip("기병은 이 칸을 건널 수 없다")]
        public bool cavalryCannotCross;
        [Tooltip("돌격하는 기병이 이 칸에 들어올 때 받는 피해")]
        public float cavalryChargeDamage;

        static readonly Dictionary<StructureType, StructureStats> cache = new Dictionary<StructureType, StructureStats>();
        static StructureStatOverride[] overrides = System.Array.Empty<StructureStatOverride>();

        public static readonly StructureType[] WithStats = { StructureType.Palisade, StructureType.Stakes, StructureType.Trench };

        // 지금 스테이지에서 바꾸는 수치 (StageDefinition.Activate). 앞 스테이지에서 바꾼 값은 남지 않는다.
        public static void UseOverrides(StructureStatOverride[] stageOverrides)
        {
            overrides = stageOverrides ?? System.Array.Empty<StructureStatOverride>();
            cache.Clear();
        }

        // 지금 스테이지의 구조물 수치. 에셋이 없으면 코드 기본값을 쓰고 한 번 경고한다.
        public static StructureStats Get(StructureType type)
        {
            if (cache.TryGetValue(type, out var stats) && stats != null) return stats;
            stats = Resources.Load<StructureStats>($"{ResourceFolder}/{type}");
            if (stats == null)
            {
                Debug.LogWarning($"[StructureStats] Resources/{ResourceFolder}/{type}.asset 이 없어 코드 기본값을 씁니다. 메뉴 Outnumbered > 전투 데이터 에셋 만들기");
                stats = CreateDefault(type);
            }
            // 덮어쓸 값이 있으면 복사본에 넣는다. 에셋은 모든 스테이지가 함께 쓰므로 고치지 않는다.
            if (System.Array.Exists(overrides, o => o.structure == type))
            {
                stats = Instantiate(stats);
                foreach (var o in overrides) if (o.structure == type) stats.Apply(o);
            }
            cache[type] = stats;
            return stats;
        }

        void Apply(StructureStatOverride o)
        {
            switch (o.field)
            {
                case StructureStatField.MinCells: minCells = Mathf.RoundToInt(o.value); break;
                case StructureStatField.HealthPerCell: healthPerCell = o.value; break;
                case StructureStatField.InfantryMove: infantryMove = o.value; break;
                case StructureStatField.CavalryMove: cavalryMove = o.value; break;
                case StructureStatField.CavalryChargeDamage: cavalryChargeDamage = o.value; break;
            }
        }

        // 기본값 (임시). GDD 구조물 표:
        // 목책 = 이동을 막음, 적이 부술 수 있음 / 말뚝 = 돌격하는 기병에게 큰 피해, 보병은 천천히 통과 /
        // 참호 = 건너는 동안 크게 느려짐, 기병은 못 건넘.
        public static StructureStats CreateDefault(StructureType type)
        {
            var s = CreateInstance<StructureStats>();
            s.type = type;
            s.name = type.ToString();
            switch (type)
            {
                case StructureType.Palisade:
                    s.displayName = "목책";
                    s.minCells = 4;
                    s.blocksMovement = true;
                    s.healthPerCell = 30f;   // 2026-12-08 150 → 30 (밸런스 시험, ROADMAP 구조물 효과)
                    break;
                case StructureType.Stakes:
                    s.displayName = "말뚝";
                    s.minCells = 1;
                    s.infantryMove = 0.5f;
                    s.cavalryMove = 0.5f;
                    s.cavalryChargeDamage = 25f;
                    break;
                case StructureType.Trench:
                    s.displayName = "참호";
                    s.minCells = 4;
                    s.infantryMove = 0.35f;
                    s.cavalryCannotCross = true;
                    break;
                case StructureType.Dam:
                    s.displayName = "둑";
                    break;
            }
            return s;
        }

        public static string NameOf(StructureType type) =>
            type == StructureType.None ? "" : type == StructureType.Dam ? "둑" : Get(type).displayName;
    }
}
