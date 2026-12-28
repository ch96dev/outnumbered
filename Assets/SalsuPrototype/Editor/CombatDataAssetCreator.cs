using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SalsuPrototype.EditorTools
{
    // 전투 데이터 에셋을 코드 기본값으로 만든다.
    // - 병종 능력치: Resources/UnitStats/{병종}.asset
    // - 상성·지형 보정: Resources/CombatRules.asset
    // - 구조물 수치: Resources/StructureStats/{종류}.asset (목책·말뚝·참호)
    // - 배치 항목: Resources/Placeables/{이름}.asset (부대·재료·파기)
    // - 스테이지: Resources/Stages/Salsu.asset (살수대첩), Agincourt.asset (아쟁쿠르)
    // 이미 있는 에셋은 건드리지 않는다. 수치는 만든 뒤 인스펙터에서 고친다.
    public static class CombatDataAssetCreator
    {
        const string ResourcesFolder = "Assets/SalsuPrototype/Resources";

        [MenuItem("Outnumbered/전투 데이터 에셋 만들기")]
        public static void CreateMissing()
        {
            string unitFolder = $"{ResourcesFolder}/{UnitStats.ResourceFolder}";
            Directory.CreateDirectory(unitFolder);
            int created = 0;
            foreach (UnitClass c in Enum.GetValues(typeof(UnitClass)))
            {
                string path = $"{unitFolder}/{c}.asset";
                if (AssetDatabase.LoadAssetAtPath<UnitStats>(path) != null) continue;
                AssetDatabase.CreateAsset(UnitStats.CreateDefault(c), path);
                created++;
            }

            string structureFolder = $"{ResourcesFolder}/{StructureStats.ResourceFolder}";
            Directory.CreateDirectory(structureFolder);
            foreach (var t in StructureStats.WithStats)
            {
                string path = $"{structureFolder}/{t}.asset";
                if (AssetDatabase.LoadAssetAtPath<StructureStats>(path) != null) continue;
                AssetDatabase.CreateAsset(StructureStats.CreateDefault(t), path);
                created++;
            }

            string rulesPath = $"{ResourcesFolder}/{CombatRules.ResourcePath}.asset";
            if (AssetDatabase.LoadAssetAtPath<CombatRules>(rulesPath) == null)
            {
                AssetDatabase.CreateAsset(CombatRules.CreateDefault(), rulesPath);
                created++;
            }

            string placeableFolder = $"{ResourcesFolder}/{PlaceableDef.ResourceFolder}";
            Directory.CreateDirectory(placeableFolder);
            foreach (var n in PlaceableDef.DefaultNames)
            {
                string path = $"{placeableFolder}/{n}.asset";
                if (AssetDatabase.LoadAssetAtPath<PlaceableDef>(path) != null) continue;
                AssetDatabase.CreateAsset(PlaceableDef.CreateDefault(n), path);
                created++;
            }

            // 스테이지는 배치 항목 에셋을 참조하므로 맨 나중에 만든다.
            string stageFolder = $"{ResourcesFolder}/{StageDefinition.ResourceFolder}";
            Directory.CreateDirectory(stageFolder);
            foreach (var create in new Func<StageDefinition>[] { StageDefinition.CreateSalsu, StageDefinition.CreateAgincourt })
            {
                var stage = create();
                string path = $"{stageFolder}/{stage.name}.asset";
                if (AssetDatabase.LoadAssetAtPath<StageDefinition>(path) != null) continue;
                AssetDatabase.CreateAsset(stage, path);
                created++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[CombatData] 새로 만든 에셋 {created}개 ({ResourcesFolder})");
        }
    }
}
