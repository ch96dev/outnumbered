using System;
using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 전투 중 플레이어가 쓰는 전술 명령의 종류 (GDD "전술 명령"). 화공·예비대 등은 그것이 나오는 스테이지를 만들 때 추가한다.
    public enum TacticalCommandType { BreakDam }

    [Serializable]
    public class TacticalCommand
    {
        public TacticalCommandType type;
        [Tooltip("전투 화면 버튼에 쓰는 이름")]
        public string displayName;
    }

    // 적 물결 하나. 적은 무리로 나뉘어 처음부터 서 있다가, 정한 시각에 반드시 출발한다 (2026-12-08 사용자 결정).
    [Serializable]
    public class EnemyWave
    {
        public UnitClass unitClass = UnitClass.Spearman;
        [Tooltip("전투 시작 뒤 출발까지 (초)")]
        public float departDelay;
        [Tooltip("부대마다 처음 서 있는 자리 (x, z)")]
        public Vector2[] squads = Array.Empty<Vector2>();
        [Tooltip("부대 하나의 병사 모델 수")]
        public int squadSize = 9;
        [Tooltip("진형의 가로 열 수")]
        public int columns = 3;
    }

    // "기본 배치" 버튼으로 놓는 항목 하나 (시험용 배치)
    [Serializable]
    public class DefaultPlacement
    {
        public PlaceableDef item;
        [Tooltip("부대 자리 (x, z). 기본 방향·폭으로 놓는다")]
        public Vector2[] squads = Array.Empty<Vector2>();
        [Tooltip("재료로 강을 가로질러 끝까지 채울 줄의 x (둑)")]
        public float[] riverLines = Array.Empty<float>();
    }

    // 이 스테이지에서만 바꾸는 병종 수치 하나
    [Serializable]
    public struct UnitStatOverride
    {
        public UnitClass unitClass;
        public UnitStatField field;
        public float value;
    }

    // 이 스테이지에서만 바꾸는 구조물 수치 하나
    [Serializable]
    public struct StructureStatOverride
    {
        public StructureType structure;
        public StructureStatField field;
        public float value;
    }

    // 스테이지 하나의 데이터. 에셋은 Resources/Stages/{이름}.asset 에 있고,
    // 메뉴 Outnumbered > 전투 데이터 에셋 만들기로 없는 것을 만든다.
    // 씬의 StageDirector가 시작할 때 Activate()로 지형·구역·수치에 적용한다.
    [CreateAssetMenu(menuName = "Outnumbered/Stage Definition", fileName = "Stage")]
    public class StageDefinition : ScriptableObject
    {
        public const string ResourceFolder = "Stages";

        [Tooltip("화면에 \"스테이지 N\"으로 보여 주는 번호. 전투 이름은 역사 재현으로 이기기 전까지 \"???\"")]
        public int stageNumber = 1;

        [Header("지형과 강")]
        public TerrainSettings terrain = new TerrainSettings();

        [Header("배치 구역")]
        public PlacementZoneMap zones = new PlacementZoneMap();

        [Header("보이는 것 (전투에는 영향 없음)")]
        public StageScenery scenery = new StageScenery();
        [Tooltip("처음 카메라 시점과 움직일 수 있는 범위")]
        public CameraView view = new CameraView();
        public ArmyLook ally = new ArmyLook();
        public ArmyLook enemy = new ArmyLook
        {
            bodyColor = new Color32(0xD8, 0x5A, 0x30, 255),
            helmetColor = new Color32(0x99, 0x3C, 0x1D, 255),
            flagColor = new Color32(0xA3, 0x2D, 0x2D, 255),
        };

        [Header("적")]
        public EnemyWave[] waves = Array.Empty<EnemyWave>();

        [Header("준비 단계")]
        [Tooltip("쓸 수 있는 금 (GDD [확정] 자원 이름은 금)")]
        public int gold = 300;
        [Tooltip("쓸 수 있는 배치 항목. 화면 버튼과 숫자키(1~9)가 이 순서다. 해법이 드러나지 않게 쓰지 않는 항목도 섞는다 (GDD [확정])")]
        public PlaceableDef[] placeables = Array.Empty<PlaceableDef>();
        [Tooltip("\"기본 배치\" 버튼으로 놓는 시험용 배치. 비워 두면 버튼이 나오지 않는다")]
        public DefaultPlacement[] defaultLayout = Array.Empty<DefaultPlacement>();

        [Header("전투")]
        [Tooltip("전술 명령. 종류마다 맡는 기믹이 있다 (StageGimmick). 지금은 하나만 쓴다")]
        public TacticalCommand[] commands = Array.Empty<TacticalCommand>();
        [Tooltip("수공 수치. 둑 무너뜨리기 명령이 있는 스테이지만 쓴다")]
        public FloodRules flood = new FloodRules();
        public DefeatRules defeat = new DefeatRules();

        [Header("수치 덮어쓰기 (여기 없는 값은 UnitStats·StructureStats 에셋을 따른다)")]
        public UnitStatOverride[] unitOverrides = Array.Empty<UnitStatOverride>();
        public StructureStatOverride[] structureOverrides = Array.Empty<StructureStatOverride>();

        [Header("문구 (전투 이름을 넣지 않는다)")]
        [Tooltip("상황 브리핑: 병력 차이, 지형 특징, 승리 조건")]
        [TextArea(2, 5)] public string briefing = "";
        [Tooltip("역사 힌트 3단계: ① 관찰 단서 ② 시대·지역 ③ 해법")]
        [TextArea(1, 3)] public string[] hints = new string[HintSteps];

        [Header("역사 재현과 공개할 전투 정보")]
        public HistoryRules history = new HistoryRules();

        public const int HintSteps = 3;

        public TacticalCommand FindCommand(TacticalCommandType type) => Array.Find(commands, c => c.type == type);

        // 지형·구역·수치는 여러 곳에서 정적 함수로 읽는다 (LowPolyTerrain.Height, CombatRules.TerrainAt, UnitStats.Get 등).
        // 스테이지를 시작할 때, 월드를 만들기 전에 한 번 부른다.
        public void Activate()
        {
            LowPolyTerrain.Configure(terrain);
            PlacementZoneMap.Current = zones;
            SquadSpatialIndex.Rebuild();   // 맵 크기에 맞춰 칸을 다시 나눈다
            UnitStats.UseOverrides(unitOverrides);
            StructureStats.UseOverrides(structureOverrides);
        }

        // 살수대첩 (STAGE.md). 에셋이 없을 때의 기본값이자 에셋을 처음 만들 때의 값이다.
        // 지형·구역·카메라·홍수·패배 조건·역사 재현 기준과 양쪽 색은 각 클래스의 기본값이 살수대첩 값이다.
        public static StageDefinition CreateSalsu()
        {
            var s = CreateInstance<StageDefinition>();
            s.name = "Salsu";
            s.stageNumber = 5;
            s.waves = new[]
            {
                // 1진: 건너편 강가 앞줄. 강 중심선에서 2.6m 뒤
                new EnemyWave { departDelay = 0f, squads = new[] { NearRiver(s.terrain, -2.75f), NearRiver(s.terrain, -0.15f), NearRiver(s.terrain, 2.45f) } },
                // 2진: 뒷줄
                new EnemyWave { departDelay = 8f, squads = new[] { new Vector2(-4.55f, -3.55f), new Vector2(0.45f, -3.55f), new Vector2(5.45f, -3.55f) } },
            };
            s.scenery = new StageScenery
            {
                // 적 진영 뒤 고원의 산
                mountains = new[] { new MountainRow { count = 15, startX = -20f, spacing = 2.9f, minZ = -12.4f, maxZ = -10.6f } },
                trees = new[]
                {
                    // 숲 두 곳 (숲 구역과 같은 범위)
                    new TreeArea(new Vector2(5f, 4f), new Vector2(11f, 7.5f), 22, new Vector2(7, 8)),
                    new TreeArea(new Vector2(-11f, 3.5f), new Vector2(-7f, 7f), 14, new Vector2(9, 5)),
                    // 적 강가 뒤
                    new TreeArea(new Vector2(-18f, -4.2f), new Vector2(18f, -5.4f), 16, new Vector2(11, 12)),
                    // 아군 강가 뒤 (배치 구역 밖, z > 10)
                    new TreeArea(new Vector2(-19f, 10.6f), new Vector2(19f, 12.6f), 18, new Vector2(13, 14)),
                },
                flags = new[]
                {
                    new FlagSpot(Team.Ally, -3f, 3.6f), new FlagSpot(Team.Ally, 3.5f, 3.4f),
                    new FlagSpot(Team.Enemy, -5f, -3.6f), new FlagSpot(Team.Enemy, 4f, -3.4f),
                },
            };
            s.gold = 300;
            s.placeables = Array.ConvertAll(PlaceableDef.DefaultNames, PlaceableDef.Load);
            // 상류 x = -8.25 줄을 흙으로 막고, 강가에 궁병, 숲에 창병
            PlaceableDef Item(string name) => Array.Find(s.placeables, d => d.name == name);
            s.defaultLayout = new[]
            {
                new DefaultPlacement { item = Item("Earth"), riverLines = new[] { -8.25f } },
                new DefaultPlacement { item = Item("Archer"), squads = new[] { new Vector2(-1.5f, 3.5f), new Vector2(-0.5f, 3.5f), new Vector2(0.5f, 3.5f), new Vector2(1.5f, 3.5f), new Vector2(2.5f, 3.5f) } },
                new DefaultPlacement { item = Item("Spearman"), squads = new[] { new Vector2(7.5f, 5.5f), new Vector2(8.5f, 5.5f), new Vector2(7.5f, 6.5f), new Vector2(8.5f, 6.5f) } },
            };
            s.commands = new[] { new TacticalCommand { type = TacticalCommandType.BreakDam, displayName = "둑 무너뜨리기" } };
            s.unitOverrides = new[] { new UnitStatOverride { unitClass = UnitClass.Archer, field = UnitStatField.Attack, value = 3f } };
            s.structureOverrides = new[] { new StructureStatOverride { structure = StructureType.Palisade, field = StructureStatField.HealthPerCell, value = 30f } };
            s.briefing = "적 30만 대군이 강을 건너 남하하려 한다. 아군은 소수. 적을 강 건너에서 막아라.";
            s.hints = new[]
            {
                "적은 이 강을 얕다고 믿고 건넌다.",
                "7세기 초, 한반도 북부",
                "상류에 둑을 쌓고, 적이 강 한가운데 왔을 때 무너뜨려라.",
            };
            return s;
        }

        static Vector2 NearRiver(TerrainSettings terrain, float x) => new Vector2(x, terrain.RiverCenter(x) - 2.6f);
    }
}
