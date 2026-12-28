using System;
using UnityEngine;

namespace SalsuPrototype
{
    // 병종 하나의 병사 모델 프리팹
    [Serializable]
    public struct SoldierPrefab
    {
        public UnitClass unitClass;
        public GameObject prefab;
    }

    // 기본 도형 병사의 투구. BroadHat은 처음부터 쓰던 모양이다 (고구려군·수나라군)
    public enum Headgear { BroadHat, KettleHat, Bascinet, VisoredBascinet }

    // 기본 도형 병사가 든 무기. 겉모습일 뿐이고 전투 수치는 UnitStats가 정한다. ByClass = 병종의 기본 무기
    public enum HandWeapon { ByClass, Spear, Bow, Longbow, SwordAndShield, Longsword, Lance }

    // 병종 하나의 나라별 모양. 병종의 역할과 규칙은 어느 나라든 같다 (GDD [확정] 공통 병종 + 나라별 외형)
    [Serializable]
    public struct UnitLook
    {
        public UnitClass unitClass;
        public Headgear headgear;
        public HandWeapon weapon;
        [Tooltip("판금 갑옷을 입어 팔다리가 투구와 같은 쇠 색인지")]
        public bool plate;
    }

    // 한 편(아군 또는 적)의 겉모습. 어느 나라 군대인지는 스테이지마다 다르다. StageDefinition에 들어 있다.
    [Serializable]
    public class ArmyLook
    {
        [Header("플레이스홀더 색")]
        public Color32 bodyColor = new Color32(0x1D, 0x9E, 0x75, 255);
        public Color32 helmetColor = new Color32(0x2C, 0x2C, 0x2A, 255);
        public Color32 flagColor = new Color32(0x0F, 0x6E, 0x56, 255);

        [Tooltip("겉옷의 가슴과 등에 십자 표시를 넣을지")]
        public bool cross;
        public Color32 crossColor = new Color32(0xB8, 0x32, 0x2E, 255);
        [Tooltip("모양을 바꿀 병종만 넣는다. 없는 병종은 기본 투구와 병종의 기본 무기로 나온다")]
        public UnitLook[] units = Array.Empty<UnitLook>();

        [Tooltip("실제 에셋으로 교체할 병종만 넣는다. 없는 병종은 위 색의 기본 도형 병사가 나온다")]
        public SoldierPrefab[] prefabs = Array.Empty<SoldierPrefab>();

        // 모델만 만든다(동작 컴포넌트 없음). 배치 미리보기에도 쓴다.
        public GameObject CreateSoldier(UnitClass unitClass)
        {
            foreach (var p in prefabs)
                if (p.unitClass == unitClass && p.prefab != null) return UnityEngine.Object.Instantiate(p.prefab);
            return PlaceholderSoldier.Build(this, unitClass);
        }

        public UnitLook FindUnit(UnitClass unitClass)
        {
            foreach (var u in units)
                if (u.unitClass == unitClass) return u;
            return new UnitLook { unitClass = unitClass };
        }

        public static uint Hex(Color32 c) => (uint)(c.r << 16 | c.g << 8 | c.b);
    }
}
