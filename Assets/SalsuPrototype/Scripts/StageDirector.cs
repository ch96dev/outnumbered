using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SalsuPrototype
{
    // 스테이지의 진입점. 어느 스테이지든 이 컴포넌트 하나가 StageDefinition을 읽어 돌린다.
    // 빈 씬에 빈 GameObject를 만들고 이 컴포넌트만 붙인 뒤 Play를 누르면
    // 지형, 강물, 격자, 병사, 카메라, 조명, UI가 전부 코드로 생성된다.
    //
    // 게임을 켜면 스테이지 선택 화면(StageSelectScreen)이 먼저 나오고, 스테이지를 고르면 씬을 다시 불러 아래 흐름을 시작한다.
    // 흐름: 준비(Preparation) → 전투(Battle) → 승리(Victory) 또는 패배(Defeat)
    // 전투 중에 일어나는 스테이지 고유의 일(둑 붕괴, 복병 돌격 등)과 그 안내 문구는 StageGimmick이 맡는다.
    // 아군 전멸·방어선 돌파·시간 초과면 언제든 패배. 조건 수치는 StageDefinition의 DefeatRules.
    public class StageDirector : MonoBehaviour
    {
        public enum Phase { Preparation, Battle, Victory, Defeat }

        [Tooltip("시험용: 에디터에서 선택 화면을 건너뛰고 바로 시작할 스테이지. 비워 두면 선택 화면부터 나온다. 빌드에서는 무시한다")]
        public StageDefinition stage;

        DefeatRules defeatRules => stage.defeat;
        HistoryRules history => stage.history;
        StageGimmick gimmick;   // 전술 명령이 있는 스테이지에만 있다

        public Phase phase { get; private set; } = Phase.Preparation;
        public DefeatReason defeatReason { get; private set; }
        public bool Reproduced { get; private set; }   // 역사를 재현하고 이겼다 (승리할 때 정한다)
        public StarResult Stars { get; private set; }  // 이겼을 때의 별점 (승리할 때 정한다)
        public StageProgress Progress { get; private set; }   // 이 스테이지에서 진 횟수와 연 역사 힌트
        internal BattleTally Tally => tally;
        public bool HintJustUnlocked { get; private set; }    // 이번 결과로 역사 힌트 버튼이 새로 생겼다
        public int CrossedSquads => crossedLine.Count;
        public float BattleTime => phase == Phase.Preparation ? 0f : (IsOver ? endTime : Time.time) - battleStart;
        internal bool IsOver => phase == Phase.Victory || phase == Phase.Defeat;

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
        RtsCamera rtsCamera;
        StageHud hud;
        Collider terrainCollider;

        readonly List<KeyValuePair<Squad, float>> departDelays = new List<KeyValuePair<Squad, float>>();   // 적 부대 → 출발까지 (초)
        readonly HashSet<Squad> crossedLine = new HashSet<Squad>();    // 방어선을 넘은 적 부대 (한 번 넘으면 계속 센다)
        float battleStart, endTime;
        int alliesTotal;      // 전투를 시작할 때의 아군 부대 수
        BattleTally tally;    // 역사 재현 판정에 쓰는 집계 (HistoryRules)
        readonly HashSet<Squad> stakedCavalry = new HashSet<Squad>();   // 말뚝에 걸린 적 기병 부대
        int allySoldiers;     // 전투를 시작할 때의 아군 병사 모델 수

        void Start()
        {
            if (chosen != null) stage = chosen;
            else if (selecting || !Application.isEditor) stage = null;
            selecting = false;
            if (stage == null)
            {
                StageSelectScreen.Create();
                enabled = false;   // 스테이지가 없으니 진행할 것도 없다
                return;
            }
            stage.Activate();   // 월드를 만들기 전에 지형·구역·수치를 정한다
            Progress = StageProgress.Load(stage.name);
            Squad.RiverClosed = false;   // 홍수 중에 다시 시작했을 때 남은 값을 지운다
            gimmick = StageGimmick.Create(this, stage);

            SetupLightingAndCamera();
            BuildWorld();
            foreach (var wave in stage.waves)
                foreach (var p in wave.squads) Enemies.Add(SpawnEnemySquad(wave, p));

            placement = new GameObject("Placement", typeof(PlacementController)).GetComponent<PlacementController>();
            placement.UseStage(stage);
            hud = StageHud.Create(this, placement);
            placement.Init(layout, dam, water, terrainCollider, CreateModel, hud.IsPointerOver);
            ShowHintCells();

            // 지난번에 전투를 시작한 배치가 있으면 그대로 놓고 시작한다. "처음부터 배치"를 골랐으면 빈 맵.
            var record = startEmpty ? null : PlacementRecord.Load(stage.name);
            startEmpty = false;
            if (record != null) placement.Restore(record);

            // 상황 브리핑은 스테이지에 들어올 때 한 번만. 재도전할 때는 건너뛴다 (GDD [확정]).
            if (!retrying) hud.OpenBriefing();
            retrying = false;
        }

        // ---------- 스테이지 고르기 ----------

        static StageDefinition chosen;   // 선택 화면이나 "다음 스테이지"로 고른 스테이지. 재도전하는 동안에도 남는다
        static bool selecting;           // 다음에 씬을 불러올 때 선택 화면을 띄울지

        // 스테이지에 들어간다. 지난번 배치가 있으면 그대로 놓고, 브리핑부터 보여 준다.
        public static void EnterStage(StageDefinition next)
        {
            chosen = next;
            Reload(false, false);
        }

        // 선택 화면으로 나간다. 전투 중에 나가도 패배로 세지 않는다.
        public static void OpenStageSelect()
        {
            chosen = null;
            selecting = true;
            Reload(false, false);
        }

        // 이겼을 때 갈 수 있는 다음 스테이지. 졌거나 마지막 스테이지면 null.
        internal StageDefinition NextStage => phase == Phase.Victory ? StageCatalog.Next(stage) : null;

        // ---------- 재도전 (GDD [확정]) ----------

        static bool startEmpty;   // 다음에 씬을 불러올 때 빈 맵으로 시작할지
        static bool retrying;     // 다음에 씬을 불러오는 것이 재도전인지

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStart()
        {
            startEmpty = retrying = selecting = false;
            chosen = null;
        }

        // "배치 고쳐서 다시", "배치로 돌아가기": 방금 전투를 시작한 배치 그대로 준비 단계로. 패배로 세지 않는다.
        public void RetryWithPlacement() => Reload(false, true);

        // "처음부터 배치": 빈 맵. 저장한 배치는 다음 전투를 시작할 때까지 남아 있다.
        public void RetryFromEmpty() => Reload(true, true);

        static void Reload(bool empty, bool retry)
        {
            startEmpty = empty;
            retrying = retry;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        // ---------- 역사 힌트 ----------

        internal void OpenNextHint()
        {
            Progress.OpenNextHint(stage.name);
            ShowHintCells();
        }

        // 해법 힌트를 이미 연 스테이지면 기믹 장치 자리를 강조한다. 그 전에는 알려 주지 않는다.
        void ShowHintCells()
        {
            if (Progress.hintStep >= StageProgress.HintCount) layout.ShowHintCells(stage.hintCells);
        }

        // ---------- 멈춤 (브리핑, 메뉴) ----------

        // 브리핑이나 메뉴가 떠 있는 동안. 카메라, 배치, 전술 명령을 모두 받지 않고, 전투 중이면 시간도 멈춘다 (GDD [확정]).
        public bool Halted { get; private set; }

        internal void SetHalted(bool halted)
        {
            Halted = halted;
            placement.Halted = halted;
            rtsCamera.locked = halted;
            Time.timeScale = halted && phase != Phase.Preparation ? 0f : 1f;
        }

        void OnDestroy() => Time.timeScale = 1f;   // 멈춘 채로 씬을 다시 불러와도 다음 판은 움직이게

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
            rtsCamera = cam.GetComponent<RtsCamera>();
            if (rtsCamera == null) rtsCamera = cam.gameObject.AddComponent<RtsCamera>();
            rtsCamera.UseView(stage.view);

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

            // 강이 없는 스테이지에는 강물도 둑도 없다 (water와 dam은 null).
            if (stage.terrain.hasRiver)
            {
                var waterGo = new GameObject("River", typeof(RiverWater));
                waterGo.transform.SetParent(world, false);
                water = waterGo.GetComponent<RiverWater>();
                water.flood = stage.flood;

                var damGo = new GameObject("Dam", typeof(Dam));
                damGo.transform.SetParent(world, false);
                dam = damGo.GetComponent<Dam>();
            }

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
            tally.enemySoldiers = EnemyTotal;
            if (wave.unitClass == UnitClass.Cavalry)
            {
                tally.cavalrySquads++;
                squad.OnStaked = s => { if (stakedCavalry.Add(s)) tally.stakedCavalry++; };
            }
            squad.OnCasualties = (s, count) => { if (InMudOrStakes(s.position)) tally.lostInMudOrStakes += count; };
            AllSquads.Add(squad);
            squad.floorY = stage.terrain.wadingY;   // 물속에서 병사 모델이 너무 깊이 잠기지 않게
            return squad;
        }

        static bool InMudOrStakes(Vector3 p) =>
            CombatRules.TerrainAt(p.x, p.z) == BattleTerrain.Mud || StructureMap.TypeAt(StructureMap.CellOf(p)) == StructureType.Stakes;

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
            allySoldiers = Living(Team.Ally);
            phase = Phase.Battle;
            gimmick?.Begin();
        }

        // 전술 명령 (Space 또는 버튼)
        public void UseCommand()
        {
            if (CanUseCommand) gimmick.Use();
        }

        // 화면(StageHud)이 읽는 값
        internal string CommandName => gimmick != null ? gimmick.command.DisplayName : "";
        internal string ScoreText => gimmick != null ? gimmick.Score : GameText.Get("score.enemies", LivingEnemies(), EnemyTotal);
        internal bool CanUseCommand => phase == Phase.Battle && gimmick != null && gimmick.CanUse;

        void Update()
        {
            if (Halted) return;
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
        internal int LivingEnemies() => Living(Team.Enemy);

        int Living(Team team)
        {
            int n = 0;
            foreach (var s in AllSquads) if (s != null && s.team == team && s.IsAlive) n += s.members.Count;
            return n;
        }

        // 승패를 정한다. 적이 모두 끝났으면 승리, 아니면 패배 조건(DefeatRules)을 본다.
        // 이겼으면 별점(StarRules)과 역사 재현(HistoryRules)을 따로 정한다. 승패에는 영향이 없다.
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
                    tally.lostToFlood = gimmick != null ? gimmick.LostToFlood : 0;
                    Reproduced = history.IsReproduced(tally);
                    Stars = stage.stars.Judge(allySoldiers, Living(Team.Ally), placement.Remaining);
                    EndBattle(Phase.Victory);
                }
                return;
            }

            int alive = AllSquads.FindAll(s => s != null && s.team == Team.Ally && s.IsAlive).Count;
            defeatReason = defeatRules.Judge(alive, alliesTotal, crossedLine.Count, BattleTime);
            if (defeatReason != DefeatReason.None) EndBattle(Phase.Defeat);
        }

        void EndBattle(Phase result)
        {
            endTime = Time.time;
            phase = result;
            HintJustUnlocked = Progress.RecordResult(stage.name, result == Phase.Victory, Reproduced, Stars.Count);
        }

        // 전투 화면 아래의 안내 문구
        internal string BattleMessage()
        {
            if (phase == Phase.Victory) return GameText.Get("result.victoryMessage");
            if (phase == Phase.Defeat) return GameText.Get("result.defeatMessage", defeatRules.Describe(defeatReason));
            string text = gimmick != null ? gimmick.Message : GameText.Get("battle.default");
            string wave = NextWaveStatus(), status = gimmick != null ? gimmick.Status : "";
            if (wave.Length > 0) text += "  · " + wave;
            if (status.Length > 0) text += "  · " + status;
            return text;
        }

        // 다음 물결이 출발할 때까지 남은 시간 안내
        string NextWaveStatus()
        {
            float next = float.PositiveInfinity;
            foreach (var kv in departDelays)
                if (kv.Key != null && kv.Key.IsAlive && !kv.Key.Departed) next = Mathf.Min(next, kv.Key.departAt);
            return float.IsPositiveInfinity(next) ? "" : GameText.Get("battle.nextWave", Mathf.CeilToInt(next - Time.time));
        }

        static bool EnemySquadDone(Squad s) =>
            s == null || s.state == SquadState.Dead
            || (s.state == SquadState.Swept && s.members.TrueForAll(m => m == null));
    }
}
