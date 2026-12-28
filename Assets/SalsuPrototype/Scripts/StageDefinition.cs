using System;
using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 전투 중 플레이어가 쓰는 전술 명령의 종류 (GDD "전술 명령"). 화공·예비대 등은 그것이 나오는 스테이지를 만들 때 추가한다.
    public enum TacticalCommandType { BreakDam, ArcherCharge }

    [Serializable]
    public class TacticalCommand
    {
        public TacticalCommandType type;
        public string DisplayName => GameText.Get("command." + type);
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
        [Tooltip("재료나 파기를 놓을 땅 칸 (칸 안의 아무 점 x, z)")]
        public Vector2[] cells = Array.Empty<Vector2>();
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
        [Tooltip("궁병 돌격 수치. 궁병 돌격 명령이 있는 스테이지만 쓴다")]
        public ArcherChargeRules archerCharge = new ArcherChargeRules();
        public DefeatRules defeat = new DefeatRules();
        [Tooltip("이겼을 때의 별점 기준")]
        public StarRules stars = new StarRules();

        [Header("수치 덮어쓰기 (여기 없는 값은 UnitStats·StructureStats 에셋을 따른다)")]
        public UnitStatOverride[] unitOverrides = Array.Empty<UnitStatOverride>();
        public StructureStatOverride[] structureOverrides = Array.Empty<StructureStatOverride>();

        [Header("역사 힌트")]
        [Tooltip("역사 힌트 ③(해법)을 연 뒤에 준비 화면에서 강조할 칸 (칸 안의 아무 점 x, z). 자리가 정해지지 않은 기믹이면 비워 둔다")]
        public Vector2[] hintCells = Array.Empty<Vector2>();

        [Header("역사 재현과 공개할 전투 정보")]
        public HistoryRules history = new HistoryRules();

        // 스테이지 문구는 문구 표 Resources/Texts/{스테이지 이름}.csv에 있다. 키는 {스테이지 이름}.name처럼 에셋 이름으로 시작한다.
        public string BattleName => GameText.Get($"{name}.name");       // 역사를 재현하고 이겼을 때만 보여 준다
        // 화면에 보여 줄 이름. 역사를 재현하고 이긴 적이 있으면 전투 이름과 연도, 아니면 "???" (GDD [확정])
        public string TitleFor(StageProgress progress) => progress.revealed ? RevealedTitle : "???";
        public string RevealedTitle => GameText.Get("ui.battleName", BattleName, history.year);
        public string Briefing => GameText.Get($"{name}.briefing");     // 병력 차이, 지형 특징, 승리 조건. 전투 이름을 넣지 않는다
        public string Hint(int step) => GameText.Get($"{name}.hint{step}");   // 역사 힌트 1~3: 관찰 단서, 시대·지역, 해법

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
        // 지형·구역·카메라·홍수·패배 조건·별점·역사 재현 기준과 양쪽 색은 각 클래스의 기본값이 살수대첩 값이다.
        public static StageDefinition CreateSalsu()
        {
            var s = CreateInstance<StageDefinition>();
            s.name = "Salsu";
            s.stageNumber = 1;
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
            s.commands = new[] { new TacticalCommand { type = TacticalCommandType.BreakDam } };
            s.unitOverrides = new[] { new UnitStatOverride { unitClass = UnitClass.Archer, field = UnitStatField.Attack, value = 3f } };
            s.structureOverrides = new[] { new StructureStatOverride { structure = StructureType.Palisade, field = StructureStatField.HealthPerCell, value = 30f } };
            return s;
        }

        // 아쟁쿠르 (STAGE.md, GDD "아쟁쿠르 규칙"). 에셋을 처음 만들 때의 값이다. 강이 없고, 양쪽 숲 사이 들판 가운데가 진흙이다.
        // 적 11부대, 금 300, 방어선 4부대, 말뚝에 걸린 기병 부대는 전멸 — 2026-12-26 사용자 결정. 수치는 전투 시험으로 맞췄다 (ROADMAP M4 아쟁쿠르 밸런스).
        public static StageDefinition CreateAgincourt()
        {
            var s = CreateInstance<StageDefinition>();
            s.name = "Agincourt";
            s.stageNumber = 2;
            s.terrain.hasRiver = false;
            s.terrain.enemyHillSlope = 0f;   // 평평한 들판
            s.terrain.mud = new[] { new MudArea(-20f, 20f, -5f, 1.5f) };
            s.zones.bankMinZ = 2.5f;
            s.zones.forests = new[] { new ForestArea(-20f, -11f, -13f, 13f), new ForestArea(11f, 20f, -13f, 13f) };
            s.scenery = new StageScenery
            {
                trees = new[]
                {
                    // 들판 양쪽의 숲 (숲 구역과 같은 범위)
                    new TreeArea(new Vector2(-19.6f, -12.6f), new Vector2(-11.3f, 12.6f), 110, new Vector2(3, 4)),
                    new TreeArea(new Vector2(11.3f, -12.6f), new Vector2(19.6f, 12.6f), 110, new Vector2(5, 6)),
                },
                flags = new[]
                {
                    new FlagSpot(Team.Ally, -5f, 8.5f), new FlagSpot(Team.Ally, 5f, 8.5f),
                    new FlagSpot(Team.Enemy, -3f, -11.8f), new FlagSpot(Team.Enemy, 3f, -11.8f),
                },
            };
            s.view = new CameraView { pivot = new Vector3(0f, -0.3f, 2.2f), yaw = 0f, distance = 30f, maxDistance = 38f };
            // 잉글랜드군: 흰 겉옷에 붉은 십자. 장궁병은 가벼운 차림, 창을 든 중장병은 판금 갑옷
            s.ally = new ArmyLook
            {
                bodyColor = new Color32(0xE6, 0xDF, 0xCC, 255),
                helmetColor = new Color32(0x6E, 0x73, 0x78, 255),
                flagColor = new Color32(0xB8, 0x32, 0x2E, 255),
                cross = true,
                units = new[]
                {
                    new UnitLook { unitClass = UnitClass.Archer, headgear = Headgear.KettleHat, weapon = HandWeapon.Longbow },
                    new UnitLook { unitClass = UnitClass.Spearman, headgear = Headgear.Bascinet, plate = true },
                },
            };
            // 프랑스군: 푸른 겉옷에 판금 갑옷, 얼굴 가리개가 달린 투구. 걸어오는 기사는 방패 없이 긴 칼을 든다
            s.enemy = new ArmyLook
            {
                bodyColor = new Color32(0x2E, 0x4F, 0x9E, 255),
                helmetColor = new Color32(0xB9, 0xBE, 0xC4, 255),
                flagColor = new Color32(0x2E, 0x4F, 0x9E, 255),
                units = new[]
                {
                    new UnitLook { unitClass = UnitClass.Swordsman, headgear = Headgear.VisoredBascinet, weapon = HandWeapon.Longsword, plate = true },
                    new UnitLook { unitClass = UnitClass.Cavalry, headgear = Headgear.VisoredBascinet, weapon = HandWeapon.Lance, plate = true },
                },
            };
            s.waves = new[]
            {
                // 1진: 양옆의 기병이 먼저 달려든다. 2진·3진: 걸어오는 기사(검병)
                new EnemyWave { unitClass = UnitClass.Cavalry, departDelay = 0f, squads = new[] { new Vector2(-8.5f, -7.5f), new Vector2(-6.5f, -7.5f), new Vector2(6.5f, -7.5f), new Vector2(8.5f, -7.5f) } },
                new EnemyWave { unitClass = UnitClass.Swordsman, departDelay = 6f, squads = new[] { new Vector2(-3.6f, -7.5f), new Vector2(-1.2f, -7.5f), new Vector2(1.2f, -7.5f), new Vector2(3.6f, -7.5f) } },
                new EnemyWave { unitClass = UnitClass.Swordsman, departDelay = 20f, squads = new[] { new Vector2(-2.4f, -10f), new Vector2(0f, -10f), new Vector2(2.4f, -10f) } },
            };
            s.gold = 300;
            s.placeables = Array.ConvertAll(PlaceableDef.DefaultNames, PlaceableDef.Load);
            s.commands = new[] { new TacticalCommand { type = TacticalCommandType.ArcherCharge } };
            s.archerCharge = new ArcherChargeRules { attack = 20f };
            // 말뚝이 없으면 기병과 기사가 위험하고, 말뚝에 걸린 기병 부대는 한 번에 전멸한다 (말뚝 피해 = 기병 체력).
            s.unitOverrides = new[]
            {
                new UnitStatOverride { unitClass = UnitClass.Archer, field = UnitStatField.Attack, value = 6f },         // 장궁
                new UnitStatOverride { unitClass = UnitClass.Swordsman, field = UnitStatField.MaxHealth, value = 140f },  // 갑옷 입은 기사
                new UnitStatOverride { unitClass = UnitClass.Swordsman, field = UnitStatField.Attack, value = 14f },
                new UnitStatOverride { unitClass = UnitClass.Cavalry, field = UnitStatField.MaxHealth, value = 150f },
                new UnitStatOverride { unitClass = UnitClass.Cavalry, field = UnitStatField.Attack, value = 15f },
            };
            s.structureOverrides = new[]
            {
                new StructureStatOverride { structure = StructureType.Stakes, field = StructureStatField.CavalryChargeDamage, value = 150f },
            };
            s.defeat = new DefeatRules { lineSquads = 4 };
            // 궁병 앞줄의 말뚝 자리: 양옆에 두 줄로, 서로 붙지 않게(붙으면 목책) 엇갈려 놓는다. 역사 힌트 ③을 열면 이 칸을 강조한다.
            s.hintCells = new[]
            {
                new Vector2(-8.25f, 2.75f), new Vector2(-7.25f, 2.75f), new Vector2(-6.25f, 2.75f), new Vector2(-5.25f, 2.75f),
                new Vector2(-7.75f, 3.25f), new Vector2(-6.75f, 3.25f), new Vector2(-5.75f, 3.25f),
                new Vector2(5.25f, 2.75f), new Vector2(6.25f, 2.75f), new Vector2(7.25f, 2.75f), new Vector2(8.25f, 2.75f),
                new Vector2(5.75f, 3.25f), new Vector2(6.75f, 3.25f), new Vector2(7.75f, 3.25f),
            };
            // 기본 배치: 그 자리에 말뚝을 박고 뒤에 궁병, 가운데에 창병
            PlaceableDef Item(string name) => Array.Find(s.placeables, d => d.name == name);
            s.defaultLayout = new[]
            {
                new DefaultPlacement { item = Item("Archer"), squads = new[] { new Vector2(-7.5f, 4.6f), new Vector2(-6f, 4.6f), new Vector2(-4.5f, 4.6f), new Vector2(4.5f, 4.6f), new Vector2(6f, 4.6f), new Vector2(7.5f, 4.6f) } },
                new DefaultPlacement { item = Item("Spearman"), squads = new[] { new Vector2(-2.4f, 4f), new Vector2(-1.2f, 4f), new Vector2(0f, 4f), new Vector2(1.2f, 4f), new Vector2(2.4f, 4f) } },
                new DefaultPlacement { item = Item("Wood"), cells = (Vector2[])s.hintCells.Clone() },
            };
            s.history = new HistoryRules
            {
                year = 1415,
                reproduction = ReproductionType.StakesAndMud,
                lines = new[]
                {
                    new HistoryRules.Line(HistoryLabel.Record, "Agincourt.history.stakes", "Agincourt.history.stakes.source"),
                    new HistoryRules.Line(HistoryLabel.Record, "Agincourt.history.mud", "Agincourt.history.mud.source"),
                    new HistoryRules.Line(HistoryLabel.Record, "Agincourt.history.archers", "Agincourt.history.archers.source", HistoryPlace.ArchiveOnly),
                    new HistoryRules.Line(HistoryLabel.Estimate, "Agincourt.history.army", "", HistoryPlace.ResultOnly),   // 기록관은 estimates로 자세히 보여 준다
                    new HistoryRules.Line(HistoryLabel.Estimate, "Agincourt.history.deaths", "Agincourt.history.deaths.source", HistoryPlace.ArchiveOnly),
                },
                estimates = new[] { new HistoryRules.Estimate("Agincourt.estimate.english"), new HistoryRules.Estimate("Agincourt.estimate.french") },
            };
            return s;
        }

        static Vector2 NearRiver(TerrainSettings terrain, float x) => new Vector2(x, terrain.RiverCenter(x) - 2.6f);
    }
}
