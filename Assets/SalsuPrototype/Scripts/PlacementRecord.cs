using System;
using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 스테이지마다 하나씩 남기는 마지막 배치 (GDD [확정] 재도전). 전투를 시작할 때 저장한다.
    [Serializable]
    public class PlacementRecord
    {
        // 배치 하나. 구역·높이는 스테이지 데이터에서 다시 구하므로 적지 않는다.
        [Serializable]
        public struct Item
        {
            public string item;       // 배치 항목 에셋 이름 (PlaceableDef.name)
            public float x, z;        // 부대 가운데 (구조물은 쓰지 않음)
            public float yaw;         // 부대 방향
            public int columns;       // 부대 폭
            public Vector2Int cell;   // 구조물 칸 번호
        }

        const int CurrentVersion = 1;
        const string Folder = "Placements";

        public int version = CurrentVersion;
        public List<Item> items = new List<Item>();   // 놓은 순서 그대로

        public void Save(string stageName) => SaveFile.Write(Folder, stageName, this);

        // 저장한 배치가 없거나 읽을 수 없으면 null.
        public static PlacementRecord Load(string stageName)
        {
            var record = SaveFile.Read<PlacementRecord>(Folder, stageName);
            if (record == null || (record.version == CurrentVersion && record.items != null)) return record;
            Debug.LogWarning($"[PlacementRecord] 지금 버전에서 쓸 수 없는 배치 기록이라 건너뜁니다 ({stageName}).");
            return null;
        }
    }
}
