using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SalsuPrototype
{
    // 스테이지마다 하나씩 남기는 저장 파일. persistentDataPath/{폴더}/{스테이지 이름}.json 이라 게임을 껐다 켜도 남는다.
    public static class SaveFile
    {
        // 이번 실행에서 저장한 값. 파일을 쓰지 못한 경우에도 게임을 끌 때까지는 이어지게 한다.
        static readonly Dictionary<string, object> session = new Dictionary<string, object>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSession() => session.Clear();

        public static string PathOf(string folder, string stageName)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) stageName = stageName.Replace(c, '_');
            return Path.Combine(Application.persistentDataPath, folder, stageName + ".json");
        }

        public static void Write(string folder, string stageName, object data)
        {
            string path = PathOf(folder, stageName), temp = path + ".tmp";
            session[path] = data;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                // 쓰다가 꺼져도 앞선 기록이 깨지지 않게, 다 쓴 다음에 바꿔 넣는다.
                File.WriteAllText(temp, JsonUtility.ToJson(data, true));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning($"[SaveFile] 저장하지 못했습니다 ({path}): {e.Message}");
            }
        }

        // 저장한 것이 없거나 읽을 수 없으면 null.
        public static T Read<T>(string folder, string stageName) where T : class
        {
            string path = PathOf(folder, stageName);
            if (session.TryGetValue(path, out var saved)) return (T)saved;
            if (!File.Exists(path)) return null;
            try
            {
                return JsonUtility.FromJson<T>(File.ReadAllText(path));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                Debug.LogWarning($"[SaveFile] 읽지 못했습니다 ({path}): {e.Message}");
                return null;
            }
        }
    }
}
