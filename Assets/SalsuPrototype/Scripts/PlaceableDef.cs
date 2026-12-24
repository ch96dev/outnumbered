using System;
using UnityEngine;

namespace SalsuPrototype
{
    // 배치 항목 종류. 부대는 어느 병종이든 Squad 하나다 (병종은 PlaceableDef.unitClass).
    // 흙·나무·돌은 구조물 재료다 (GDD [확정]: 구조물은 역사에서 쓴 재료로 만든다).
    // 파기는 재료 없이 땅을 파는 항목이다 (판 칸이 이어지면 참호).
    public enum PlaceableKind { Squad, Earth, Wood, Stone, Dig }

    // 준비 단계에 놓는 항목 하나 (부대·구조물 재료 공통). 스테이지가 쓸 항목을 StageDefinition.placeables에 골라 넣는다.
    // 에셋은 Resources/Placeables/{이름}.asset. 메뉴 Outnumbered > 전투 데이터 에셋 만들기로 없는 것을 만든다.
    // 같은 항목의 비용이 스테이지마다 달라야 하면 에셋을 하나 더 만들어 그 스테이지에 넣는다. 비용은 모두 임시값이다.
    [CreateAssetMenu(menuName = "Outnumbered/Placeable", fileName = "Placeable")]
    public class PlaceableDef : ScriptableObject
    {
        public const string ResourceFolder = "Placeables";

        // 살수대첩에서 쓰는 항목. 화면 버튼 순서와 같다.
        public static readonly string[] DefaultNames = { "Archer", "Spearman", "Earth", "Wood", "Stone", "Dig" };

        [Tooltip("화면 버튼에 쓰는 이름")]
        public string displayName;
        public PlaceableKind kind;
        [Tooltip("한 부대 또는 한 칸의 비용 (금)")]
        public int cost;

        [Header("부대")]
        [Tooltip("종류가 Squad일 때의 병종")]
        public UnitClass unitClass;

        [Header("재료·파기")]
        [Tooltip("블록 색")]
        public Color32 color = new Color32(255, 255, 255, 255);
        [Tooltip("강을 가로질러 이으면 둑이 되는 재료인지 ([제안] 흙·나무·돌 모두)")]
        public bool buildsDam;

        public bool IsSquad => kind == PlaceableKind.Squad;
        // 격자 칸에 놓는 항목 (재료와 파기)
        public bool IsStructure => !IsSquad;
        public bool IsMaterial => IsStructure && kind != PlaceableKind.Dig;
        public uint ColorHex => (uint)(color.r << 16 | color.g << 8 | color.b);

        // 이 항목을 이 구역에 두면 복병이 되는지. 병종 데이터의 hidesInForest를 따른다.
        public bool IsAmbushIn(CellZone zone) => IsSquad && zone == CellZone.Forest && UnitStats.Get(unitClass).hidesInForest;

        // 이름으로 항목을 찾는다. 에셋이 없으면 코드 기본값을 쓰고 경고한다.
        public static PlaceableDef Load(string assetName)
        {
            var def = Resources.Load<PlaceableDef>($"{ResourceFolder}/{assetName}");
            if (def != null) return def;
            Debug.LogWarning($"[PlaceableDef] Resources/{ResourceFolder}/{assetName}.asset 이 없어 코드 기본값을 씁니다. 메뉴 Outnumbered > 전투 데이터 에셋 만들기");
            return CreateDefault(assetName);
        }

        // 기본값 (임시)
        public static PlaceableDef CreateDefault(string assetName)
        {
            switch (assetName)
            {
                case "Archer": return Squad(assetName, "궁병", 20, UnitClass.Archer);
                case "Spearman": return Squad(assetName, "창병", 15, UnitClass.Spearman);
                case "Earth": return Cell(assetName, "흙", 5, PlaceableKind.Earth, new Color32(0x7B, 0x5B, 0x3A, 255), true);
                case "Wood": return Cell(assetName, "나무", 6, PlaceableKind.Wood, new Color32(0xB0, 0x88, 0x50, 255), true);
                case "Stone": return Cell(assetName, "돌", 8, PlaceableKind.Stone, new Color32(0x9C, 0x9C, 0x88, 255), true);
                case "Dig": return Cell(assetName, "파기", 3, PlaceableKind.Dig, new Color32(0x6B, 0x50, 0x38, 255), false);
                default: throw new ArgumentException($"기본값이 없는 배치 항목: {assetName}");
            }
        }

        static PlaceableDef Squad(string assetName, string displayName, int cost, UnitClass unitClass)
        {
            var d = CreateInstance<PlaceableDef>();
            d.name = assetName;
            d.displayName = displayName;
            d.kind = PlaceableKind.Squad;
            d.cost = cost;
            d.unitClass = unitClass;
            return d;
        }

        static PlaceableDef Cell(string assetName, string displayName, int cost, PlaceableKind kind, Color32 color, bool buildsDam)
        {
            var d = CreateInstance<PlaceableDef>();
            d.name = assetName;
            d.displayName = displayName;
            d.kind = kind;
            d.cost = cost;
            d.color = color;
            d.buildsDam = buildsDam;
            return d;
        }
    }
}
