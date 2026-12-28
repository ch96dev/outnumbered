using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SalsuPrototype
{
    // 스테이지 화면(브리핑 · 준비 · 전투 · 메뉴 · 역사 힌트 · 결과). 모양은 Resources/UI의 StageHud.uxml·uss에 있고, 여기서는 값을 채우고 버튼을 잇는다.
    // 게임 규칙은 갖지 않는다. StageDirector와 PlacementController의 값을 읽고 명령만 부른다.
    public class StageHud : MonoBehaviour
    {
        StageDirector director;
        PlacementController placement;
        // 화면을 덮는 상자. 떠 있는 동안 게임은 멈춘다(StageDirector.SetHalted).
        enum Overlay { None, Briefing, Menu, Quit, Leave, Hints }

        VisualElement root, overlayRoot, briefingPanel, menuPanel, quitPanel, leavePanel, hintPanel, hintLines, result, historyLines, preparationButtons, battleButtons;
        Label stageName, score, goal, starGoal, message, resultTitle, resultText, resultStars, resultHint, briefingTitle, briefingText, briefingWin, briefingLose, briefingStars, facingValue, widthValue;
        Button facingButton, widthButton, commandButton, menuBackButton, hintButton, hintNextButton, nextButton;
        readonly List<Button> placeableButtons = new List<Button>();
        bool resultShown;
        Overlay overlay;
        bool briefingFromMenu;   // 메뉴에서 연 브리핑은 닫으면 메뉴로 돌아간다
        GameLanguage shownLanguage;
        // uxml에서 "@키"로 적어 둔 글자와 그 키. 언어를 바꾸면 다시 채운다.
        readonly List<KeyValuePair<TextElement, string>> fixedTexts = new List<KeyValuePair<TextElement, string>>();

        StageDefinition Stage => director.stage;

        public static StageHud Create(StageDirector director, PlacementController placement)
        {
            var go = new GameObject("StageHud");
            go.SetActive(false);   // 화면 설정을 다 넣은 뒤에 켠다
            var document = go.AddComponent<UIDocument>();
            document.panelSettings = Resources.Load<PanelSettings>("UI/HudPanelSettings");
            document.visualTreeAsset = Resources.Load<VisualTreeAsset>("UI/StageHud");
            var hud = go.AddComponent<StageHud>();
            hud.director = director;
            hud.placement = placement;
            go.SetActive(true);
            hud.Bind(document.rootVisualElement);
            return hud;
        }

        void Bind(VisualElement documentRoot)
        {
            root = documentRoot;
            root.pickingMode = PickingMode.Ignore;   // 버튼과 상자만 마우스를 받고 나머지는 땅으로 통과시킨다

            stageName = root.Q<Label>("stageName");
            score = root.Q<Label>("score");
            goal = root.Q<Label>("goal");
            starGoal = root.Q<Label>("starGoal");
            message = root.Q<Label>("message");
            result = root.Q("result");
            resultTitle = root.Q<Label>("resultTitle");
            resultText = root.Q<Label>("resultText");
            resultStars = root.Q<Label>("resultStars");
            resultHint = root.Q<Label>("resultHint");
            historyLines = root.Q("historyLines");
            preparationButtons = root.Q("preparationButtons");
            battleButtons = root.Q("battleButtons");
            commandButton = root.Q<Button>("commandButton");
            overlayRoot = root.Q("overlay");
            briefingPanel = root.Q("briefing");
            menuPanel = root.Q("menu");
            quitPanel = root.Q("quit");
            leavePanel = root.Q("leave");
            hintPanel = root.Q("hints");
            hintLines = root.Q("hintLines");
            hintButton = root.Q<Button>("hintButton");
            hintNextButton = root.Q<Button>("hintNextButton");
            briefingTitle = root.Q<Label>("briefingTitle");
            briefingText = root.Q<Label>("briefingText");
            briefingWin = root.Q<Label>("briefingWin");
            briefingLose = root.Q<Label>("briefingLose");
            briefingStars = root.Q<Label>("briefingStars");
            menuBackButton = root.Q<Button>("backButton");

            root.Query<TextElement>().ForEach(e =>
            {
                if (e.text.StartsWith("@")) fixedTexts.Add(new KeyValuePair<TextElement, string>(e, e.text.Substring(1)));
            });
            var placeables = root.Q("placeables");
            for (int i = 0; i < placement.catalog.Count; i++)
            {
                int index = i;
                // 버튼은 포커스를 받지 않는다. 받으면 Enter·Space가 단축키와 버튼 누르기로 두 번 먹는다.
                var button = new Button(() => placement.Select(index)) { focusable = false };
                button.AddToClassList("hud-button");
                button.AddToClassList("card");
                if (i < 9) AddCardLabel(button, "card-key").text = (i + 1).ToString();
                AddCardLabel(button, "card-name");
                AddCardLabel(button, "card-value");
                placeables.Add(button);
                placeableButtons.Add(button);
            }

            facingButton = root.Q<Button>("facingButton");
            widthButton = root.Q<Button>("widthButton");
            facingValue = root.Q<Label>("facingValue");
            widthValue = root.Q<Label>("widthValue");
            facingButton.clicked += placement.RotateFacing;
            widthButton.clicked += placement.WidenNext;
            var defaultButton = root.Q<Button>("defaultButton");
            Show(defaultButton, Stage.defaultLayout.Length > 0);
            defaultButton.clicked += () => placement.ApplyDefaultLayout();
            root.Q<Button>("languageButton").clicked += GameText.ToggleLanguage;
            root.Q<Button>("clearButton").clicked += () => placement.ClearAll();
            root.Q<Button>("startButton").clicked += director.StartBattle;
            commandButton.clicked += director.UseCommand;
            menuBackButton.clicked += director.RetryWithPlacement;
            root.Q<Button>("menuButton").clicked += () => Open(Overlay.Menu);
            hintButton.clicked += () => Open(Overlay.Hints);
            hintNextButton.clicked += () =>
            {
                director.OpenNextHint();
                FillHints();
            };
            root.Q<Button>("hintCloseButton").clicked += GoBack;
            root.Q<Button>("resumeButton").clicked += () => Open(Overlay.None);
            root.Q<Button>("briefingButton").clicked += () =>
            {
                briefingFromMenu = true;
                Open(Overlay.Briefing);
            };
            root.Q<Button>("briefingCloseButton").clicked += GoBack;
            root.Q<Button>("quitButton").clicked += () => Open(Overlay.Quit);
            root.Q<Button>("quitCancelButton").clicked += GoBack;
            root.Q<Button>("quitConfirmButton").clicked += Quit;
            // 전투가 끝난 뒤에는 잃을 것이 없어 묻지 않고 나간다.
            root.Q<Button>("selectButton").clicked += () =>
            {
                if (director.IsOver) StageDirector.OpenStageSelect();
                else Open(Overlay.Leave);
            };
            root.Q<Button>("leaveCancelButton").clicked += GoBack;
            root.Q<Button>("leaveConfirmButton").clicked += StageDirector.OpenStageSelect;
            root.Q<Button>("resultSelectButton").clicked += StageDirector.OpenStageSelect;
            nextButton = root.Q<Button>("nextButton");
            nextButton.clicked += () => StageDirector.EnterStage(director.NextStage);
            root.Q<Button>("retryButton").clicked += director.RetryWithPlacement;
            root.Q<Button>("restartButton").clicked += director.RetryFromEmpty;
            ApplyLanguage();
            Refresh();
        }

        // 매 프레임 바뀌지 않는 글자를 지금 언어로 채운다.
        void ApplyLanguage()
        {
            shownLanguage = GameText.Language;
            foreach (var t in fixedTexts) t.Key.text = GameText.Get(t.Value);
            starGoal.text = Stage.stars.Summary;
            for (int i = 0; i < placeableButtons.Count; i++)
            {
                placeableButtons[i].Q<Label>(className: "card-name").text = placement.catalog[i].DisplayName;
                placeableButtons[i].Q<Label>(className: "card-value").text = GameText.Get("ui.cost", placement.catalog[i].cost);
            }
            FillBriefing();
            FillHints();
            placement.ClearHint();
            if (resultShown) ShowResult();
        }

        // 카드 버튼 안의 글자 한 줄. 마우스는 버튼이 받는다.
        static Label AddCardLabel(Button card, string className)
        {
            var label = new Label { pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            card.Add(label);
            return label;
        }

        // ---------- 브리핑과 메뉴 ----------

        public void OpenBriefing()
        {
            briefingFromMenu = false;
            Open(Overlay.Briefing);
        }

        void Open(Overlay next)
        {
            overlay = next;
            Show(overlayRoot, next != Overlay.None);
            Show(briefingPanel, next == Overlay.Briefing);
            Show(menuPanel, next == Overlay.Menu);
            Show(quitPanel, next == Overlay.Quit);
            Show(leavePanel, next == Overlay.Leave);
            Show(hintPanel, next == Overlay.Hints);
            Show(result, resultShown && next == Overlay.None);   // 결과 상자가 메뉴 뒤로 비치지 않게
            Show(menuBackButton, director.phase == StageDirector.Phase.Battle);
            if (next == Overlay.Briefing) FillBriefing();
            if (next == Overlay.Hints) FillHints();
            director.SetHalted(next != Overlay.None);
        }

        // Esc: 한 단계 뒤로. 아무것도 떠 있지 않으면 메뉴를 연다.
        void GoBack()
        {
            bool toMenu = overlay == Overlay.None || overlay == Overlay.Quit || overlay == Overlay.Leave || (overlay == Overlay.Briefing && briefingFromMenu);
            Open(toMenu ? Overlay.Menu : Overlay.None);
        }

        // 상황, 이기는 조건, 지는 조건, 별 조건. 전투 이름과 해법은 알려 주지 않는다 (GDD [확정]).
        void FillBriefing()
        {
            var defeat = Stage.defeat;
            briefingTitle.text = StageTitle;
            briefingText.text = Stage.Briefing;
            briefingWin.text = GameText.Get("briefing.win", DefeatRules.FormatTime(defeat.timeLimit));
            briefingLose.text = defeat.protect == ProtectType.DefenseLine ? GameText.Get("briefing.loseLine", defeat.lineSquads) : GameText.Get("briefing.lose");
            briefingStars.text = Stage.stars.Goals;
        }

        // 역사 힌트. 버튼을 누를 때마다 하나씩 연다. 열지 않은 힌트는 제목만 보인다 (GDD [확정]).
        void FillHints()
        {
            int opened = director.Progress.hintStep;
            hintLines.Clear();
            for (int step = 1; step <= StageProgress.HintCount; step++)
            {
                var row = new VisualElement();
                row.AddToClassList("briefing-row");
                row.EnableInClassList("hint-row--closed", step > opened);
                var label = new Label(GameText.Get("clue.step" + step));
                label.AddToClassList("hint-label");
                string line = step <= opened ? Stage.Hint(step) : GameText.Get("clue.closed");
                if (step == StageProgress.HintCount && step <= opened && Stage.hintCells.Length > 0) line += "\n" + GameText.Get("clue.cells");
                var text = new Label(line);
                text.AddToClassList("briefing-value");
                row.Add(label);
                row.Add(text);
                hintLines.Add(row);
            }
            bool more = opened < StageProgress.HintCount;
            Show(hintNextButton, more);
            if (more) hintNextButton.text = GameText.Get("clue.next", GameText.Get("clue.step" + (opened + 1)));
        }

        string StageTitle => GameText.Get("ui.stage", Stage.stageNumber, Stage.TitleFor(director.Progress));

        internal static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // 마우스(왼쪽 아래가 원점인 화면 좌표)가 버튼이나 상자 위에 있는지. 있으면 격자 클릭을 막는다.
        public bool IsPointerOver(Vector2 mouse)
        {
            if (root?.panel == null) return false;
            var at = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(mouse.x, Screen.height - mouse.y));
            return root.panel.Pick(at) != null;
        }

        // 게임이 한 프레임을 다 계산한 뒤에 화면을 고친다.
        void LateUpdate()
        {
            if (root == null) return;
            // 글쇠는 모든 Update가 끝난 뒤에 본다. 브리핑을 닫은 Enter가 같은 프레임에 전투까지 시작하지 않게 하기 위해서다.
            if (InputCompat.KeyDown(KeyCode.Escape)) GoBack();
            else if (overlay == Overlay.Briefing && InputCompat.KeyDown(KeyCode.Return)) GoBack();
            Refresh();
        }

        void Refresh()
        {
            if (shownLanguage != GameText.Language) ApplyLanguage();
            bool preparing = director.phase == StageDirector.Phase.Preparation;
            stageName.text = StageTitle;
            Show(hintButton, director.Progress.HintUnlocked);
            hintButton.EnableInClassList("hud-button--primary", director.Progress.hintStep == 0 && !director.Progress.revealed);   // 이름을 못 밝혔고 아직 하나도 열지 않았으면 눈에 띄게
            Show(preparationButtons, preparing);
            Show(starGoal, preparing);
            Show(battleButtons, director.phase == StageDirector.Phase.Battle);
            if (preparing) RefreshPreparation();
            else RefreshBattle();
        }

        void RefreshPreparation()
        {
            var defeat = Stage.defeat;
            score.text = GameText.Get("ui.gold", placement.Remaining, placement.gold);
            string limit = DefeatRules.FormatTime(defeat.timeLimit);
            goal.text = defeat.protect == ProtectType.DefenseLine ? GameText.Get("goal.line", defeat.lineSquads, limit) : GameText.Get("goal.time", limit);
            message.text = string.IsNullOrEmpty(placement.Hint)
                ? GameText.Get("ui.placeHelp", Mathf.Min(placement.catalog.Count, 9))
                : placement.Hint;
            for (int i = 0; i < placeableButtons.Count; i++)
                placeableButtons[i].EnableInClassList("hud-button--selected", i == placement.SelectedIndex);
            // 방향과 폭은 부대에만 있다. 재료를 고른 동안에는 흐리게 두고 누를 수 없게 한다.
            bool squad = placement.catalog[placement.SelectedIndex].IsSquad;
            facingButton.SetEnabled(squad);
            widthButton.SetEnabled(squad);
            facingValue.text = placement.FacingName;
            widthValue.text = placement.WidthName;
        }

        void RefreshBattle()
        {
            var defeat = Stage.defeat;
            score.text = director.ScoreText;
            string left = DefeatRules.FormatTime(defeat.timeLimit - director.BattleTime);
            goal.text = defeat.protect == ProtectType.DefenseLine
                ? GameText.Get("goal.lineNow", director.CrossedSquads, defeat.lineSquads, left) : GameText.Get("goal.timeNow", left);
            message.text = director.BattleMessage();
            Show(commandButton, director.CanUseCommand);
            commandButton.text = GameText.Get("ui.command", director.CommandName);
            if (director.IsOver && !resultShown) ShowResult();
        }

        // 결과 화면. 역사를 재현하고 이겼을 때만 전투 이름을 공개하고 실제 역사와 비교한다. 아니면 이름은 그대로다 (GDD [확정]).
        void ShowResult()
        {
            resultShown = true;
            bool won = director.phase == StageDirector.Phase.Victory;
            var history = Stage.history;
            resultTitle.text = won ? GameText.Get("result.victory", PaintStars(director.Stars.Icons)) : GameText.Get("result.defeat");
            resultText.text = !won ? Stage.defeat.Describe(director.defeatReason)
                : director.Reproduced ? GameText.Get("result.revealed", Stage.BattleName, history.year)
                : GameText.Get(director.Progress.revealed ? "result.otherWay" : "result.hidden");
            Show(resultStars, won);
            if (won) resultStars.text = PaintStars(director.Stars.Details);
            Show(resultHint, director.HintJustUnlocked);
            Show(nextButton, director.NextStage != null);
            historyLines.Clear();
            if (won && director.Reproduced) HistoryView.AddLines(historyLines, history, false);
            Show(result, overlay == Overlay.None);
        }

        // Pretendard의 빈 별(☆)은 작은 크기에서 찬 별과 구별하기 어렵다. 받은 별은 금색, 못 받은 별은 흐리게 칠한다.
        internal static string PaintStars(string text) =>
            text.Replace("★", "<color=#FFD84D>★</color>").Replace("☆", "<color=#FFFFFF4D>★</color>");

        static void Show(VisualElement element, bool visible) => element.EnableInClassList("hidden", !visible);
    }
}
