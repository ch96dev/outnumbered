using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace SalsuPrototype
{
    public enum GameLanguage { Korean, English }

    // 화면 문구 표. Resources/Texts의 csv(key, ko, en)를 모두 읽는다. 공통 문구는 Common.csv, 스테이지 문구는 {스테이지 이름}.csv.
    // 화면에 나오는 문구는 코드나 에셋에 직접 적지 않고 여기서 키로 가져온다. {0} 자리는 두 언어가 같아야 한다.
    public static class GameText
    {
        const string ResourceFolder = "Texts";
        const string PreferenceKey = "language";

        static Dictionary<string, string[]> table;
        static GameLanguage? language;

        // 고른 언어. 고른 적이 없으면 운영체제가 한국어일 때 한국어, 아니면 영어 (GDD [제안]).
        public static GameLanguage Language
        {
            get
            {
                if (language == null)
                {
                    int first = (int)(Application.systemLanguage == SystemLanguage.Korean ? GameLanguage.Korean : GameLanguage.English);
                    language = (GameLanguage)Mathf.Clamp(PlayerPrefs.GetInt(PreferenceKey, first), 0, 1);
                }
                return language.Value;
            }
            set
            {
                language = value;
                PlayerPrefs.SetInt(PreferenceKey, (int)value);
                PlayerPrefs.Save();
            }
        }

        public static void ToggleLanguage() => Language = Language == GameLanguage.Korean ? GameLanguage.English : GameLanguage.Korean;

        public static string Get(string key)
        {
            if (table == null) Load();
            if (table.TryGetValue(key, out var row)) return row[(int)Language];
            Debug.LogWarning($"[GameText] 문구 표에 없는 키: {key}");
            table[key] = new[] { key, key };   // 매 프레임 경고하지 않게 한 번만
            return key;
        }

        public static bool Has(string key)
        {
            if (table == null) Load();
            return table.ContainsKey(key);
        }

        public static string Get(string key, params object[] args) => string.Format(Get(key), args);

        static void Load()
        {
            table = new Dictionary<string, string[]>();
            foreach (var asset in Resources.LoadAll<TextAsset>(ResourceFolder))
            {
                var rows = ParseCsv(asset.text);
                for (int i = 1; i < rows.Count; i++)   // 첫 줄은 제목
                {
                    var r = rows[i];
                    if (r[0].Length == 0) continue;
                    if (r.Count < 3 || r[1].Length == 0 || r[2].Length == 0) Debug.LogWarning($"[GameText] {asset.name}.csv의 {r[0]}에 빈 칸이 있습니다.");
                    if (table.ContainsKey(r[0])) Debug.LogWarning($"[GameText] {asset.name}.csv의 {r[0]}이 두 번 나옵니다.");
                    string ko = r.Count > 1 ? r[1] : r[0];
                    table[r[0]] = new[] { ko, r.Count > 2 && r[2].Length > 0 ? r[2] : ko };   // 영어가 비었으면 한국어
                }
            }
        }

        // 따옴표 안의 쉼표·줄바꿈·""를 지원하는 csv 읽기
        public static List<List<string>> ParseCsv(string text)
        {
            var rows = new List<List<string>>();
            var row = new List<string>();
            var cell = new StringBuilder();
            bool quoted = false;
            text = text.TrimStart('\uFEFF').Replace("\r\n", "\n");
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (quoted)
                {
                    if (c != '"') cell.Append(c);
                    else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                    else quoted = false;
                }
                else if (c == '"') quoted = true;
                else if (c == ',') { row.Add(cell.ToString()); cell.Clear(); }
                else if (c == '\n')
                {
                    row.Add(cell.ToString());
                    cell.Clear();
                    rows.Add(row);
                    row = new List<string>();
                }
                else cell.Append(c);
            }
            if (cell.Length > 0 || row.Count > 0)
            {
                row.Add(cell.ToString());
                rows.Add(row);
            }
            return rows;
        }
    }
}
