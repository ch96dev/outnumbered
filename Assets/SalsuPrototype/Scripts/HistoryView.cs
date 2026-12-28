using UnityEngine.UIElements;

namespace SalsuPrototype
{
    // 역사 내용을 화면에 늘어놓는 공용 부분. 결과 화면(짧게)과 전투 기록관(자세히)이 같이 쓴다 (GDD [확정] 역사 고증 표기).
    // 모양은 StageHud.uss의 history-* 클래스.
    public static class HistoryView
    {
        // 기록·추정 문단과 전승 문단을 나눠 넣는다. archive면 문장마다 출처 이름도 붙인다.
        public static void AddLines(VisualElement parent, HistoryRules history, bool archive)
        {
            AddParagraph(parent, history, "history.recordHeading", false, archive);
            AddParagraph(parent, history, "history.legendHeading", true, archive);
        }

        // 전승은 "전해지는 이야기"로 따로 모으고, 문장마다 라벨을 붙인다.
        static void AddParagraph(VisualElement parent, HistoryRules history, string headingKey, bool legend, bool archive)
        {
            var hiddenIn = archive ? HistoryPlace.ResultOnly : HistoryPlace.ArchiveOnly;
            var lines = System.Array.FindAll(history.lines, l => (l.label == HistoryLabel.Legend) == legend && l.place != hiddenIn);
            if (lines.Length == 0) return;
            AddHeading(parent, headingKey);
            foreach (var line in lines)
                AddRow(parent, line.label, line.Text, archive && !string.IsNullOrEmpty(line.sourceKey) ? GameText.Get(line.sourceKey) : "");
        }

        // 병력: 사료에 적힌 값과 학자들의 추정 범위를 나란히. 근거를 찾지 못한 추정은 적지 않는다.
        public static void AddArmySizes(VisualElement parent, HistoryRules history)
        {
            if (history.estimates.Length == 0) return;
            AddHeading(parent, "archive.armies");
            foreach (var e in history.estimates)
            {
                var subject = new Label(GameText.Get(e.key + ".subject"));
                subject.AddToClassList("history-subject");
                parent.Add(subject);
                AddRow(parent, HistoryLabel.Record, GameText.Get(e.key + ".recorded"), GameText.Get(e.key + ".source"));
                if (GameText.Has(e.key + ".range")) AddRow(parent, HistoryLabel.Estimate, GameText.Get(e.key + ".range"), "");
            }
        }

        static void AddHeading(VisualElement parent, string key)
        {
            var heading = new Label(GameText.Get(key));
            heading.AddToClassList("history-heading");
            parent.Add(heading);
        }

        static void AddRow(VisualElement parent, HistoryLabel label, string text, string source)
        {
            var row = new VisualElement();
            row.AddToClassList("history-row");
            var tag = new Label(HistoryRules.LabelText(label));
            tag.AddToClassList("history-tag");
            tag.EnableInClassList("history-tag--legend", label == HistoryLabel.Legend);
            row.Add(tag);
            var body = new VisualElement();
            body.AddToClassList("history-body");
            var line = new Label(text);
            line.AddToClassList("history-line");
            body.Add(line);
            if (source.Length > 0)
            {
                var from = new Label(GameText.Get("archive.source", source));
                from.AddToClassList("history-source");
                body.Add(from);
            }
            row.Add(body);
            parent.Add(row);
        }
    }
}
