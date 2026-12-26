using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SalsuPrototype
{
    // 스테이지의 진입점. 어느 스테이지든 이 컴포넌트 하나가 StageDefinition을 읽어 돌린다.
    // 빈 씬에 빈 GameObject를 만들고 이 컴포넌트만 붙인 뒤 Play를 누르면
    // 지형, 강물, 격자, 병사, 카메라, 조명, UI가 전부 코드로 생성된다.
    //
    // 흐름: 준비(Preparation) → 전투(Battle) → 승리(Victory) 또는 패배(Defeat)
    // 전투 중에 일어나는 스테이지 고유의 일(둑 붕괴, 복병 돌격 등)과 그 안내 문구는 StageGimmick이 맡는다.
    // 아군 전멸·방어선 돌파·시간 초과면 언제든 패배. 조건 수치는 StageDefinition의 DefeatRules.
    public class StageDirector : MonoBehaviour
    {
        public enum Phase { Preparation, Battle, Victory, Defeat }

        [Tooltip("이 씬에서 할 스테이지. 지형·장식·구역·적 물결·금·패배 조건·역사 정보·병사 모델이 들어 있다. 비워 두면 살수대첩 기본값")]
        public StageDefinition stage;

        DefeatRules defeatRules => stage.defeat;
        HistoryRules history => stage.history;
        StageGimmick gimmick;   // 전술 명령이 있는 스테이지에만 있다

        public Phase phase { get; private set; } = Phase.Preparation;
        public DefeatReason defeatReason { get; private set; }
        public bool Reproduced { get; private set; }   // 역사를 재현하고 이겼다 (승리할 때 정한다)
        public int CrossedSquads => crossedLine.Count;
        public float BattleTime => phase == Phase.Preparation ? 0f : (IsOver ? endTime : Time.time) - battleStart;
        bool IsOver => phase == Phase.Victory || phase == Phase.Defeat;

        // 기믹(StageGimmick)이 읽는 전투 상황
        internal RiverWater Water => water;
        internal Dam Dam => dam;
        internal PlacementLayout Layout => layout;
        internal readonly List<Squad> Enemies = new List<Squad>();
        internal readonly List<Squad> Ambushers = new List<Squad>();   // 숲 복병 부대
        internal readonly List<Squad> AllSquads = new List<Squad>();   // 양쪽 모든 부대
        internal int EnemyTotal { get; private set; }                  // 적 병사 모델 수 (화면 문구는 병사 수로 센다)

        RiverWater water;
        Dam dam;
        ArcherVolley volley;
        PlacementLayout layout;
        PlacementController placement;
        Collider terrainCollider;

        readonly List<KeyValuePair<Squad, float>> departDelays = new List<KeyValuePair<Squad, float>>();   // 적 부대 → 출발까지 (초)
        readonly HashSet<Squad> crossedLine = new HashSet<Squad>();    // 방어선을 넘은 적 부대 (한 번 넘으면 계속 센다)
        float battleStart, endTime;
        int alliesTotal;   // 전투를 시작할 때의 아군 부대 수
        string resultMessage = "";

        void Start()
        {
            if (stage == null)
            {
                Debug.LogWarning("[StageDirector] 스테이지가 비어 있어 살수대첩 기본값을 씁니다.");
                stage = StageDefinition.CreateSalsu();
            }
            stage.Activate();   // 월드를 만들기 전에 지형·구역·수치를 정한다
            Squad.RiverClosed = false;   // 홍수 중에 다시 시작했을 때 남은 값을 지운다
            gimmick = StageGimmick.Create(this, stage);

            SetupLightingAndCamera();
            BuildWorld();
            foreach (var wave in stage.waves)
                foreach (var p in wave.squads) Enemies.Add(SpawnEnemySquad(wave, p));

            placement = new GameObject("Placement", typeof(PlacementController)).GetComponent<PlacementController>();
            placement.UseStage(stage);
            placement.Init(layout, dam, water, terrainCollider, CreateModel, IsPointerOverUI);

            // 지난번에 전투를 시작한 배치가 있으면 그대로 놓고 시작한다. "처음부터 배치"를 골랐으면 빈 맵.
            var record = startEmpty ? null : PlacementRecord.Load(stage.name);
            startEmpty = false;
            if (record != null) placement.Restore(record);
        }

        // ---------- 재도전 (GDD [확정]) ----------

        static bool startEmpty;   // 다음에 씬을 불러올 때 빈 맵으로 시작할지

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStart() => startEmpty = false;

        // "배치 고쳐서 다시", "배치로 돌아가기": 방금 전투를 시작한 배치 그대로 준비 단계로. 패배로 세지 않는다.
        public void RetryWithPlacement() => Reload(false);

        // "처음부터 배치": 빈 맵. 저장한 배치는 다음 전투를 시작할 때까지 남아 있다.
        public void RetryFromEmpty() => Reload(true);

        static void Reload(bool empty)
        {
            startEmpty = empty;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        // ---------- 월드 생성 ----------

        void SetupLightingAndCamera()
        {
            var sky = new Color32(0xB5, 0xD4, 0xF4, 255);

            var cam = Camera.main;
            if (cam == null)
            {
                var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = sky;
            cam.fieldOfView = 40f;
            var rts = cam.GetComponent<RtsCamera>();
            if (rts == null) rts = cam.gameObject.AddComponent<RtsCamera>();
            rts.UseView(stage.view);

            var sun = RenderSettings.sun;
            if (sun == null)
            {
                sun = FindFirstObjectByType<Light>();
                if (sun == null || sun.type != LightType.Directional)
                {
                    sun = new GameObject("Sun").AddComponent<Light>();
                    sun.type = LightType.Directional;
                }
            }
            sun.color = new Color32(0xFF, 0xF1, 0xD6, 255);
            sun.intensity = 1.1f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.LookRotation(new Vector3(8f, -14f, -7f));
            RenderSettings.sun = sun;

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.85f, 0.9f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.65f, 0.72f, 0.6f);
            RenderSettings.ambientGroundColor = new Color(0.35f, 0.45f, 0.25f);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = sky;
            RenderSettings.fogStartDistance = 32f;
            RenderSettings.fogEndDistance = 62f;
        }

        void BuildWorld()
        {
            var world = new GameObject("World").transform;

            var terrainGo = new GameObject("Terrain", typeof(LowPolyTerrain));
            terrainGo.transform.SetParent(world, false);
            terrainCollider = terrainGo.GetComponent<MeshCollider>();

            var waterGo = new GameObject("River", typeof(RiverWater));
            waterGo.transform.SetParent(world, false);
            water = waterGo.GetComponent<RiverWater>();
            water.flood = stage.flood;

            var damGo = new GameObject("Dam", typeof(Dam));
            damGo.transform.SetParent(world, false);
            dam = damGo.GetComponent<Dam>();

            // 배치 방식: 혼합 (GDD [확정]). 둑 위치는 재료를 강에 이어 놓은 줄로 정해진다.
            var layoutGo = new GameObject("PlacementLayout", typeof(PlacementLayout));
            layoutGo.transform.SetParent(world, false);
            layout = layoutGo.GetComponent<PlacementLayout>();
            layout.Build(stage.zones);

            var deco = new GameObject("Decoration").transform;
            deco.SetParent(world, false);
            stage.scenery.Build(deco, stage.ally, stage.enemy);

            BuildDefenseLine(world);

            volley = new GameObject("ArcherVolley", typeof(ArcherVolley)).GetComponent<ArcherVolley>();
            volley.transform.SetParent(world, false);
        }

        // 방어선을 땅 위 점선으로 보여 준다 (GDD [제안]: 지켜야 할 것을 준비·전투 화면에 표시).
        void BuildDefenseLine(Transform parent)
        {
            if (defeatRules.protect != ProtectType.DefenseLine) return;
            var line = new GameObject("DefenseLine").transform;
            line.SetParent(parent, false);
            float half = LowPolyTerrain.SizeX * 0.5f;
            for (float x = -half + 0.5f; x < half; x += 1f)
            {
                var dash = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(dash.GetComponent<Collider>());
                dash.transform.SetParent(line, false);
                dash.transform.position = new Vector3(x, LowPolyTerrain.SurfaceHeight(x, defeatRules.lineZ) + 0.05f, defeatRules.lineZ);
                dash.transform.localScale = new Vector3(0.6f, 0.08f, 0.1f);
                var r = dash.GetComponent<MeshRenderer>();
                r.sharedMaterial = LowPolyMaterials.Get(0xE0B040);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        // ---------- 유닛 ----------

        // 병사 모델 하나. 겉모습은 스테이지가 정한다. 배치 미리보기에도 쓴다.
        GameObject CreateModel(Team team, UnitClass unitClass) => (team == Team.Enemy ? stage.enemy : stage.ally).CreateSoldier(unitClass);

        Transform unitsRoot, squadsRoot;
        Transform UnitsRoot => unitsRoot != null ? unitsRoot : (unitsRoot = new GameObject("Units").transform);
        Transform SquadsRoot => squadsRoot != null ? squadsRoot : (squadsRoot = new GameObject("Squads").transform);

        // 적 부대 하나를 만든다. 병사 모델을 진형 슬롯 자리에 세우고 부대에 넘긴다. 적은 +z(아군 쪽)를 본다.
        Squad SpawnEnemySquad(EnemyWave wave, Vector2 at)
        {
            var center = new Vector3(at.x, 0f, at.y);
            var offsets = SquadFormation.Offsets(wave.squadSize, wave.columns);
            var models = new List<GameObject>();
            foreach (var o in offsets)
            {
                var go = CreateModel(Team.Enemy, wave.unitClass);
                go.transform.SetParent(UnitsRoot, false);
                float x = center.x + o.x, z = center.z + o.z;
                go.transform.position = new Vector3(x, LowPolyTerrain.Height(x, z), z);
                models.Add(go);
            }
            var squad = Squad.Create(SquadsRoot, Team.Enemy, UnitStats.Get(wave.unitClass), center, 0f, wave.columns, models);
            // 적군은 모두 공격형이다. 조건을 기다리는 부대는 없고, 물결마다 정한 시각에 출발한다 (2026-12-08 사용자 결정).
            // 준비 단계에는 출발하지 않는다. 출발 시각은 StartBattle에서 정한다.
            squad.aggressive = true;
            squad.departAt = float.PositiveInfinity;
            if (defeatRules.protect == ProtectType.DefenseLine) squad.marchZ = defeatRules.lineZ;   // 공격할 아군이 안 보이면 방어선으로
            departDelays.Add(new KeyValuePair<Squad, float>(squad, wave.departDelay));
            EnemyTotal += squad.members.Count;
            AllSquads.Add(squad);
            squad.floorY = stage.terrain.wadingY;   // 물속에서 병사 모델이 너무 깊이 잠기지 않게
            return squad;
        }

        // ---------- 진행 ----------

        public void StartBattle()
        {
            if (phase != Phase.Preparation) return;
            placement.Capture().Save(stage.name);   // 스테이지마다 마지막 배치 하나 (재도전)
            placement.SetActive(false);
            StructureMap.Build(layout, placement.Placements, Team.Ally);   // 땅 칸 구조물(목책·말뚝·참호)의 효과

            // 배치한 부대마다 Squad를 만든다. 병사 모델은 이미 진형 자리에 서 있다.
            foreach (var p in placement.Placements)
            {
                if (p.IsStructure) continue;
                foreach (var go in p.models) go.transform.SetParent(UnitsRoot, true);
                var squad = Squad.Create(SquadsRoot, Team.Ally, UnitStats.Get(p.def.unitClass),
                    p.slot.position, p.slot.yaw, p.slot.Columns, p.models);
                if (squad.IsRanged) squad.OnRangedAttack = volley.Fire;   // 화살이 떨어질 때 피해를 준다
                AllSquads.Add(squad);
                squad.floorY = stage.terrain.wadingY;   // 물속에서 병사 모델이 너무 깊이 잠기지 않게
                if (p.IsAmbush)
                {
                    squad.hidden = true;   // 숨은 복병은 적이 노리지 않는다. 자리 둘레로 적이 오거나 돌격 명령을 받으면 드러난다
                    Ambushers.Add(squad);
                }
            }

            foreach (var kv in departDelays) if (kv.Key != null) kv.Key.departAt = Time.time + kv.Value;
            battleStart = Time.time;
            alliesTotal = AllSquads.FindAll(s => s.team == Team.Ally).Count;
            phase = Phase.Battle;
            gimmick?.Begin();
        }

        // 전술 명령 (Space 또는 버튼)
        public void UseCommand()
        {
            if (CanUseCommand) gimmick.Use();
        }

        bool CanUseCommand => phase == Phase.Battle && gimmick != null && gimmick.CanUse;

        void Update()
        {
            if (phase == Phase.Preparation)
            {
                if (InputCompat.KeyDown(KeyCode.Return)) StartBattle();
                return;
            }
            if (IsOver)
            {
                gimmick?.TickAfterBattle();
                return;
            }
            if (InputCompat.KeyDown(KeyCode.Space)) UseCommand();
            gimmick?.Tick();
            JudgeOutcome();
        }

        // 아직 멀쩡한(죽지도 휩쓸리지도 않은) 적 병사 수
        internal int LivingEnemies()
        {
            int n = 0;
            foreach (var s in Enemies) if (s != null && s.IsAlive) n += s.members.Count;
            return n;
        }

        // 승패를 정한다. 적이 모두 끝났으면 승리, 아니면 패배 조건(DefeatRules)을 본다.
        // 이겼으면 역사 재현(HistoryRules)인지도 따로 정한다. 승패에는 영향이 없다.
        void JudgeOutcome()
        {
            if (defeatRules.protect == ProtectType.DefenseLine)
                foreach (var s in Enemies)
                    if (s != null && s.IsAlive && s.position.z >= defeatRules.lineZ) crossedLine.Add(s);

            if (!Enemies.Exists(s => s != null && s.IsAlive))
            {
                // 남은 적이 없으면 지지 않는다. 휩쓸린 적이 모두 떠내려가고 돌격하던 복병이 강가에 닿으면 승리.
                if (Enemies.TrueForAll(EnemySquadDone) && Ambushers.TrueForAll(s => s == null || s.state != SquadState.Charging))
                {
                    Reproduced = history.IsReproduced(gimmick != null ? gimmick.LostEnemies : 0, EnemyTotal);
                    EndBattle(Phase.Victory, "승리! 적을 모두 물리쳤어요.");
                }
                return;
            }

            int alive = AllSquads.FindAll(s => s != null && s.team == Team.Ally && s.IsAlive).Count;
            defeatReason = defeatRules.Judge(alive, alliesTotal, crossedLine.Count, BattleTime);
            if (defeatReason != DefeatReason.None) EndBattle(Phase.Defeat, "패배. " + defeatRules.Describe(defeatReason));
        }

        void EndBattle(Phase result, string text)
        {
            endTime = Time.time;
            phase = result;
            resultMessage = text;
        }

        // 전투 화면 아래의 안내 문구
        string BattleMessage() => IsOver ? resultMessage
            : (gimmick != null ? gimmick.Message : "적이 무리를 지어 차례로 몰려와요.") + NextWaveStatus() + gimmick?.Status;

        // 다음 물결이 출발할 때까지 남은 시간 안내
        string NextWaveStatus()
        {
            float next = float.PositiveInfinity;
            foreach (var kv in departDelays)
                if (kv.Key != null && kv.Key.IsAlive && !kv.Key.Departed) next = Mathf.Min(next, kv.Key.departAt);
            return float.IsPositiveInfinity(next) ? "" : $"  · 다음 무리가 {Mathf.CeilToInt(next - Time.time)}초 뒤 건너편에서 출발해요.";
        }

        static bool EnemySquadDone(Squad s) =>
            s == null || s.state == SquadState.Dead
            || (s.state == SquadState.Swept && s.members.TrueForAll(m => m == null));

        // ---------- 프로토타입 UI (IMGUI) ----------
        // 정식 UI는 나중에 UI Toolkit이나 uGUI로 교체하세요.

        const float BottomUiHeight = 190f;
        const float TopUiHeight = 70f;

        // 화면 아래·위 UI 영역에서는 격자 클릭을 막는다. (마우스 좌표는 왼쪽 아래가 원점)
        bool IsPointerOverUI(Vector2 mouse) => mouse.y < BottomUiHeight || mouse.y > Screen.height - TopUiHeight;

        GUIStyle box, label, wrapped, right, center, button, selected, big;

        void OnGUI()
        {
            if (box == null)
            {
                box = new GUIStyle(GUI.skin.box) { fontSize = 18, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(14, 14, 10, 10), wordWrap = true };
                label = new GUIStyle(GUI.skin.label) { fontSize = 18 };
                wrapped = new GUIStyle(label) { wordWrap = true };
                right = new GUIStyle(label) { alignment = TextAnchor.UpperRight };
                center = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter };
                button = new GUIStyle(GUI.skin.button) { fontSize = 18 };
                selected = new GUIStyle(button) { fontStyle = FontStyle.Bold };
                selected.normal.textColor = selected.hover.textColor = new Color(1f, 0.85f, 0.3f);
                big = new GUIStyle(GUI.skin.label) { fontSize = 40, alignment = TextAnchor.MiddleCenter };
            }

            GUI.Label(new Rect(16, 12, 600, 30), $"스테이지 {stage.stageNumber} · " + (Reproduced ? $"{history.battleName} ({history.year})" : "???"), label);
            GUI.Label(new Rect(16, 40, 900, 26), "오른쪽 드래그: 회전 · 휠: 확대 · WASD: 이동", label);

            if (phase == Phase.Preparation) DrawPreparationUI();
            else DrawBattleUI();
        }

        void DrawPreparationUI()
        {
            string goal = $"상한 시간 {DefeatRules.FormatTime(defeatRules.timeLimit)}";
            if (defeatRules.protect == ProtectType.DefenseLine) goal = $"적 {defeatRules.lineSquads}부대가 노란 방어선을 넘으면 패배 · " + goal;
            GUI.Label(new Rect(Screen.width - 520, 40, 504, 26), goal, right);
            GUI.Label(new Rect(Screen.width - 260, 12, 244, 30), $"금 {placement.Remaining} / {placement.gold}", right);

            string hint = string.IsNullOrEmpty(placement.Hint)
                ? $"숫자키(1~{Mathf.Min(placement.catalog.Count, 9)})로 고르고 좌클릭(드래그)으로 배치하세요. 배치한 자리를 누르면 취소, 거기서 드래그하면 지우기. R: 방향 · F: 폭"
                : placement.Hint;
            GUI.Box(new Rect(16, Screen.height - 160, Screen.width - 32, 56), hint, box);

            bool hasDefault = stage.defaultLayout.Length > 0;
            int count = placement.catalog.Count + (hasDefault ? 3 : 2);
            float gap = 8f, w = (Screen.width - 32f - gap * (count - 1)) / count, y = Screen.height - 92f, h = 64f;
            float x = 16f;

            for (int i = 0; i < placement.catalog.Count; i++)
            {
                var def = placement.catalog[i];
                var style = i == placement.SelectedIndex ? selected : button;
                if (GUI.Button(new Rect(x, y, w, h), $"{i + 1}. {def.displayName}\n금 {def.cost}", style)) placement.Select(i);
                x += w + gap;
            }
            if (hasDefault)
            {
                if (GUI.Button(new Rect(x, y, w, h), "기본 배치", button)) placement.ApplyDefaultLayout();
                x += w + gap;
            }
            if (GUI.Button(new Rect(x, y, w, h), "모두 지우기", button)) placement.ClearAll();
            x += w + gap;
            if (GUI.Button(new Rect(x, y, w, h), "전투 시작\n(Enter)", selected)) StartBattle();
        }

        void DrawBattleUI()
        {
            string goal = $"남은 시간 {DefeatRules.FormatTime(defeatRules.timeLimit - BattleTime)}";
            if (defeatRules.protect == ProtectType.DefenseLine) goal = $"방어선을 넘은 적 {crossedLine.Count} / {defeatRules.lineSquads}부대 · " + goal;
            GUI.Label(new Rect(Screen.width - 520, 40, 504, 26), goal, right);
            GUI.Label(new Rect(Screen.width - 260, 12, 244, 30), gimmick != null ? gimmick.Score : $"남은 적 {LivingEnemies()} / {EnemyTotal}", right);
            GUI.Box(new Rect(16, Screen.height - 150, Screen.width - 32, 60), BattleMessage(), box);

            float bw = 260, by = Screen.height - 76;
            if (CanUseCommand && GUI.Button(new Rect(Screen.width * 0.5f - bw - 8, by, bw, 56), gimmick.command.displayName + " (Space)", selected)) UseCommand();
            // 일시정지 메뉴(M3)가 생기면 그 안으로 옮긴다. 결과 화면에는 다시 하기 버튼이 따로 있다.
            if (!IsOver && GUI.Button(new Rect(Screen.width * 0.5f + 8, by, bw, 56), "배치로 돌아가기", button)) RetryWithPlacement();

            if (phase == Phase.Victory) DrawVictory();
            if (phase == Phase.Defeat)
            {
                float pw = 520f, ph = 210f, px = (Screen.width - pw) * 0.5f, py = Screen.height * 0.2f;
                GUI.Box(new Rect(px, py, pw, ph), "", box);
                GUI.Label(new Rect(px, py + 14, pw, 60), "패배", big);
                GUI.Label(new Rect(px, py + 80, pw, 34), defeatRules.Describe(defeatReason), center);
                DrawRetryButtons(px, py + 134, pw);
            }
        }

        // 결과 화면의 다시 하기 버튼. 이겼든 졌든 같다. "배치 고쳐서 다시"가 기본 버튼 (GDD [확정]).
        void DrawRetryButtons(float px, float y, float pw)
        {
            const float w = 230f, gap = 12f;
            float x = px + (pw - w * 2f - gap) * 0.5f;
            if (GUI.Button(new Rect(x, y, w, 56), "배치 고쳐서 다시", selected)) RetryWithPlacement();
            if (GUI.Button(new Rect(x + w + gap, y, w, 56), "처음부터 배치", button)) RetryFromEmpty();
        }

        // 역사를 재현하고 이겼을 때만 전투 이름을 공개하고 실제 역사와 비교한다. 아니면 이름은 "???"로 남는다 (GDD [확정]).
        void DrawVictory()
        {
            float pw = Mathf.Min(860f, Screen.width - 32f), ph = Reproduced ? 206f + history.lines.Length * 58f : 210f;
            float px = (Screen.width - pw) * 0.5f, py = Screen.height * 0.2f;
            GUI.Box(new Rect(px, py, pw, ph), "", box);
            GUI.Label(new Rect(px, py + 14, pw, 60), "승리  ★★★", big);
            GUI.Label(new Rect(px, py + 78, pw, 34), Reproduced
                ? $"이 전투는 {history.battleName}({history.year})이었습니다."
                : "이 전투의 이름은 아직 \"???\"입니다.", center);
            DrawRetryButtons(px, py + ph - 76f, pw);
            if (!Reproduced) return;
            for (int i = 0; i < history.lines.Length; i++)
                GUI.Label(new Rect(px + 24, py + 120 + i * 58f, pw - 48, 54),
                    $"[{HistoryRules.LabelText(history.lines[i].label)}] {history.lines[i].text}", wrapped);
        }
    }
}
