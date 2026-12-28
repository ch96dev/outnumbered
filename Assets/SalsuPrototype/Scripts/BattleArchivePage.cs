using System.Collections.Generic;
using UnityEngine.UIElements;

namespace SalsuPrototype
{
    // 전투 기록관. 역사를 재현하고 이긴 전투의 이름, 연도, 병력, 실제 역사를 모아 본다 (GDD [확정]).
    // 스테이지 선택 화면(StageSelect.uxml) 안의 한 쪽이다. 왼쪽은 전투 목록, 오른쪽은 고른 전투의 내용.
    public class BattleArchivePage
    {
        readonly VisualElement page, list;
        readonly ScrollView detail;
        StageDefinition selected;

        public bool IsOpen => !page.ClassListContains("hidden");

        public BattleArchivePage(VisualElement root)
        {
            page = root.Q("archive");
            list = page.Q("archiveList");
            detail = page.Q<ScrollView>("archiveDetail");
            page.Q<Button>("archiveCloseButton").clicked += Close;
        }

        public void Open()
        {
            page.RemoveFromClassList("hidden");
            Fill();
        }

        public void Close() => page.AddToClassList("hidden");

        void Fill()
        {
            // 밝힌 전투는 연대순. 밝히지 못한 전투는 남은 수만큼 맨 뒤에 둔다. 자리로 시대를 짐작하지 못하게 하기 위해서다.
            var revealed = new List<StageDefinition>(StageCatalog.All.FindAll(s => StageProgress.Load(s.name).revealed));
            revealed.Sort((a, b) => a.history.year.CompareTo(b.history.year));
            if (!revealed.Contains(selected)) selected = revealed.Count > 0 ? revealed[0] : null;

            page.Q<Label>("archiveTitle").text = GameText.Get("archive.title");
            page.Q<Label>("archiveCount").text = GameText.Get("archive.count", revealed.Count, StageCatalog.All.Count);
            page.Q<Label>("archiveNote").text = GameText.Get("archive.note");
            page.Q<Button>("archiveCloseButton").text = GameText.Get("archive.close");

            list.Clear();
            foreach (var stage in revealed) list.Add(Item(stage));
            for (int i = revealed.Count; i < StageCatalog.All.Count; i++) list.Add(Item(null));
            FillDetail();
        }

        Button Item(StageDefinition stage)
        {
            var button = new Button(() =>
            {
                selected = stage;
                Fill();
            }) { focusable = false, text = stage != null ? stage.RevealedTitle : "???" };
            button.AddToClassList("hud-button");
            button.AddToClassList("archive-item");
            button.EnableInClassList("hud-button--selected", stage != null && stage == selected);
            button.SetEnabled(stage != null);
            return button;
        }

        void FillDetail()
        {
            detail.Clear();
            detail.scrollOffset = UnityEngine.Vector2.zero;
            var title = new Label(selected != null ? selected.RevealedTitle : GameText.Get("archive.empty"));
            title.AddToClassList(selected != null ? "archive-name" : "archive-empty");
            detail.Add(title);
            if (selected == null) return;
            HistoryView.AddArmySizes(detail, selected.history);
            HistoryView.AddLines(detail, selected.history, true);
        }
    }
}
