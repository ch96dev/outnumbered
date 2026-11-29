using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SalsuPrototype.EditorTools
{
    // 병종 능력치 에셋(Resources/UnitStats/{병종}.asset)을 코드 기본값으로 만든다.
    // 이미 있는 에셋은 건드리지 않는다. 수치는 만든 뒤 인스펙터에서 고친다.
    public static class UnitStatsAssetCreator
    {
        const string Folder = "Assets/SalsuPrototype/Resources/" + UnitStats.ResourceFolder;

        [MenuItem("Outnumbered/병종 데이터 에셋 만들기")]
        public static void CreateMissing()
        {
            Directory.CreateDirectory(Folder);
            int created = 0;
            foreach (UnitClass c in Enum.GetValues(typeof(UnitClass)))
            {
                string path = $"{Folder}/{c}.asset";
                if (AssetDatabase.LoadAssetAtPath<UnitStats>(path) != null) continue;
                AssetDatabase.CreateAsset(UnitStats.CreateDefault(c), path);
                created++;
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[UnitStats] 새로 만든 에셋 {created}개 ({Folder})");
        }
    }
}
