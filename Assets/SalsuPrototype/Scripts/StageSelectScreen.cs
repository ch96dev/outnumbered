using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SalsuPrototype
{
    // 스테이지 선택 화면. 게임을 켜면 먼저 나온다 (GDD [확정]). 모양은 Resources/UI의 StageSelect.uxml·uss.
    // 스테이지 월드를 만들지 않고 화면만 띄운다. 고르면 StageDirector가 씬을 다시 불러 그 스테이지를 시작한다.
    public class StageSelectScreen : MonoBehaviour
    {
        VisualElement root, cards;
        BattleArchivePage archive;

        public static StageSelectScreen Create()
        {
            var go = new GameObject("StageSelect");
            go.SetActive(false);   // 화면 설정을 다 넣은 뒤에 켠다
            var document = go.AddComponent<UIDocument>();
            document.panelSettings = Resources.Load<PanelSettings>("UI/HudPanelSettings");
            document.visualTreeAsset = Resources.Load<VisualTreeAsset>("UI/StageSelect");
            var screen = go.AddComponent<StageSelectScreen>();
            go.SetActive(true);
            screen.Bind(document.rootVisualElement);
            return screen;
        }

        void Bind(VisualElement documentRoot)
        {
            root = documentRoot;
            cards = root.Q("cards");
            root.Q<Button>("languageButton").clicked += () =>
            {
                GameText.ToggleLanguage();
                Fill();
            };
            root.Q<Button>("quitButton").clicked += StageHud.Quit;
            archive = new BattleArchivePage(root);
            root.Q<Button>("archiveButton").clicked += archive.Open;
            Fill();
        }

        void Update()
        {
            if (archive.IsOpen && InputCompat.KeyDown(KeyCode.Escape)) archive.Close();
        }

        void Fill()
        {
            root.Q<Button>("archiveButton").text = GameText.Get("archive.title");
            root.Q<Label>("selectTitle").text = GameText.Get("select.title");
            root.Q<Button>("languageButton").text = GameText.Get("ui.language");
            root.Q<Button>("quitButton").text = GameText.Get("menu.quit");
            cards.Clear();
            bool nextMarked = false;   // 이제 할 차례인 스테이지(열렸지만 아직 못 깬 첫 칸) 하나만 금색으로
            for (int i = 0; i < StageCatalog.All.Count; i++)
            {
                var stage = StageCatalog.All[i];
                if (!StageCatalog.IsOpen(i))
                {
                    cards.Add(LockedCard(stage));
                    continue;
                }
                var progress = StageProgress.Load(stage.name);
                bool next = !progress.Cleared && !nextMarked;
                nextMarked |= next;
                cards.Add(OpenCard(stage, progress, next));
            }
        }

        // 고를 수 있는 칸: 번호, 전투 이름(역사를 재현하기 전에는 "???"), 최고 별점
        static VisualElement OpenCard(StageDefinition stage, StageProgress progress, bool next)
        {
            var card = Card(stage, () => StageDirector.EnterStage(stage));
            card.EnableInClassList("hud-button--selected", next);
            AddLabel(card, "stage-name", stage.TitleFor(progress));
            AddLabel(card, "stage-stars", StageHud.PaintStars(StarResult.IconsFor(progress.bestStars)));
            return card;
        }

        // 잠긴 칸: 번호와 자물쇠만 (GDD [확정]). 글꼴에 자물쇠 글자가 없어 상자 두 개로 그린다.
        static VisualElement LockedCard(StageDefinition stage)
        {
            var card = Card(stage, null);
            card.SetEnabled(false);
            var box = new VisualElement { name = "lock", pickingMode = PickingMode.Ignore };
            box.AddToClassList("lock");
            foreach (var part in new[] { "lock-shackle", "lock-body" })
            {
                var piece = new VisualElement { pickingMode = PickingMode.Ignore };
                piece.AddToClassList(part);
                box.Add(piece);
            }
            card.Add(box);
            return card;
        }

        static Button Card(StageDefinition stage, Action onClick)
        {
            var card = new Button(onClick) { focusable = false };
            card.AddToClassList("hud-button");
            card.AddToClassList("stage-card");
            AddLabel(card, "stage-number", stage.stageNumber.ToString());
            return card;
        }

        static void AddLabel(VisualElement card, string className, string text)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            card.Add(label);
        }
    }
}
