using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SalsuPrototype
{
    // 스테이지마다 하나씩 남기는 마지막 배치 (GDD [확정] 재도전). 전투를 시작할 때 저장한다.
    // 파일은 persistentDataPath/Placements/{스테이지 이름}.json 이라 게임을 껐다 켜도 남는다.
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

        // 이번 실행에서 저장한 기록. 파일을 쓰지 못한 경우에도 다시 하기는 되게 한다.
        static readonly Dictionary<string, PlacementRecord> session = new Dictionary<string, PlacementRecord>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSession() => session.Clear();

        public static string PathOf(string stageName)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) stageName = stageName.Replace(c, '_');
            return Path.Combine(Application.persistentDataPath, Folder, stageName + ".json");
        }

        public void Save(string stageName)
        {
            session[stageName] = this;
            string path = PathOf(stageName), temp = path + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                // 쓰다가 꺼져도 앞선 기록이 깨지지 않게, 다 쓴 다음에 바꿔 넣는다.
                File.WriteAllText(temp, JsonUtility.ToJson(this, true));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning($"[PlacementRecord] 배치를 저장하지 못했습니다 ({path}): {e.Message}");
            }
        }

        // 저장한 배치가 없거나 읽을 수 없으면 null.
        public static PlacementRecord Load(string stageName)
        {
            if (session.TryGetValue(stageName, out var saved)) return saved;
            string path = PathOf(stageName);
            if (!File.Exists(path)) return null;
            try
            {
                var record = JsonUtility.FromJson<PlacementRecord>(File.ReadAllText(path));
                if (record != null && record.version == CurrentVersion && record.items != null) return record;
                Debug.LogWarning($"[PlacementRecord] 지금 버전에서 쓸 수 없는 배치 기록이라 건너뜁니다 ({path}).");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                Debug.LogWarning($"[PlacementRecord] 배치 기록을 읽지 못했습니다 ({path}): {e.Message}");
            }
            return null;
        }
    }
}
