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

    // 한 편(아군 또는 적)의 겉모습. 어느 나라 군대인지는 스테이지마다 다르다. StageDefinition에 들어 있다.
    [Serializable]
    public class ArmyLook
    {
        [Header("플레이스홀더 색")]
        public Color32 bodyColor = new Color32(0x1D, 0x9E, 0x75, 255);
        public Color32 helmetColor = new Color32(0x2C, 0x2C, 0x2A, 255);
        public Color32 flagColor = new Color32(0x0F, 0x6E, 0x56, 255);

        [Tooltip("실제 에셋으로 교체할 병종만 넣는다. 없는 병종은 위 색의 기본 도형 병사가 나온다")]
        public SoldierPrefab[] prefabs = Array.Empty<SoldierPrefab>();

        // 모델만 만든다(동작 컴포넌트 없음). 배치 미리보기에도 쓴다.
        public GameObject CreateSoldier(UnitClass unitClass)
        {
            foreach (var p in prefabs)
                if (p.unitClass == unitClass && p.prefab != null) return UnityEngine.Object.Instantiate(p.prefab);
            return ToonUnit.BuildPlaceholder(this, unitClass);
        }

        public static uint Hex(Color32 c) => (uint)(c.r << 16 | c.g << 8 | c.b);
    }
}
