using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SalsuPrototype
{
    // 살수대첩 프로토타입 스테이지의 진입점.
    // 빈 씬에 빈 GameObject를 만들고 이 컴포넌트만 붙인 뒤 Play를 누르면
    // 지형, 강물, 격자, 병사, 카메라, 조명, UI가 전부 코드로 생성된다.
    //
    // 흐름: 준비(Preparation) → 적 도하(Crossing) → 둑 붕괴(Flooding) → 복병 돌격(Ambush) → 승리(Victory)
    // 아군 전멸·방어선 돌파·시간 초과면 언제든 패배(Defeat). 조건 수치는 DefeatRules.
    public class SalsuStageDirector : MonoBehaviour
    {
        public enum Phase { Preparation, Crossing, Flooding, Ambush, Victory, Defeat }

        [Header("실제 에셋으로 교체 (비워 두면 기본 도형 병사 사용)")]
        public GameObject suiSoldierPrefab;
        public GameObject goguryeoSpearmanPrefab;
        public GameObject goguryeoArcherPrefab;

        [Header("적 병종 (수나라 별동대 보병. 모델은 창을 든 병사)")]
        public UnitClass suiSoldierClass = UnitClass.Spearman;

        [Header("적 배치")]
        public float[] wadingSquadX = { -3.2f, -0.6f, 2f };
        public float[] farBankSquadX = { -5f, 0f, 5f };
        public float wadingY = -0.5f;

        // 물결 (2026-12-08 사용자 결정): 적은 무리로 나뉘어 처음부터 건너편 강가에 서 있다가, 정한 시각에 반드시 출발한다.
        // 화살을 맞아도 앞당겨지지 않는다. 수치는 [제안]. 나중에 StageDefinition의 적 웨이브로 옮긴다 (ROADMAP M2).
        [Header("적 물결 (전투 시작 뒤 출발까지, 초)")]
        public float firstWaveDelay = 0f;    // 앞줄 (wadingSquadX)
        public float secondWaveDelay = 8f;   // 뒷줄 (farBankSquadX)

        // 홍수 동안 건너편에서 기다리는 적은 아군 원거리 부대의 사거리 밖으로 물러선다 (2026-12-08 사용자 결정). 수치는 [제안].
        [Header("홍수 중 대기")]
        public float holdRangeMargin = 0.5f;   // 사거리보다 이만큼 더 떨어진다 (m)
        public float minHoldZ = -9f;           // 이보다 뒤(고원)로는 물러서지 않는다

        [Header("진행")]
        public float sweptMessageDelay = 3.2f;
        public float ambushTriggerDistance = 2f;

        [Header("패배 조건 (2026-12-23 사용자 결정)")]
        public DefeatRules defeatRules = new DefeatRules();

        [Header("역사 재현 (2026-12-23 사용자 결정)")]
        public HistoryRules history = new HistoryRules();

        public Phase phase { get; private set; } = Phase.Preparation;
        public DefeatReason defeatReason { get; private set; }
        public bool Reproduced { get; private set; }   // 역사를 재현하고 이겼다 (승리할 때 정한다)
        public int LostToFlood { get; private set; }   // 마지막으로 물이 적을 휩쓴 순간까지 잃은 적 (휩쓸린 적 + 그 전에 죽은 적)
        public int CrossedSquads => crossedLine.Count;
        public float BattleTime => phase == Phase.Preparation ? 0f : (IsOver ? endTime : Time.time) - battleStart;
        bool IsOver => phase == Phase.Victory || phase == Phase.Defeat;

        RiverWater water;
        Dam dam;
        ArcherVolley volley;
        PlacementLayout layout;
        PlacementController placement;
        Collider terrainCollider;

        readonly List<Squad> wading = new List<Squad>();        // 강을 건너는 적 부대
        readonly List<Squad> ambushSquads = new List<Squad>();  // 숲 복병 부대
        readonly HashSet<Squad> chargeOrdered = new HashSet<Squad>();
        readonly List<Squad> allSquads = new List<Squad>();    // 양쪽 모든 부대 (휩쓸림 판정)
        readonly List<KeyValuePair<Squad, float>> departDelays = new List<KeyValuePair<Squad, float>>();   // 적 부대 → 출발까지 (초)
        readonly HashSet<Squad> floodHolding = new HashSet<Squad>();   // 홍수가 끝나기를 기다리라고 한 적 부대
        readonly HashSet<Squad> crossedLine = new HashSet<Squad>();    // 방어선을 넘은 적 부대 (한 번 넘으면 계속 센다)
        float battleStart, endTime;
        int alliesTotal;   // 전투를 시작할 때의 아군 부대 수
        int enemyTotal;    // 적 병사 모델 수 (화면 문구는 병사 수로 센다)
        int sweptCount;
        string message = "";
        string startMessage = "";
        string statusTail = "";   // 물결 출발·물 빠짐 남은 시간. message 뒤에 붙여 보여 준다

        void Start()
        {
            SetupLightingAndCamera();
            BuildWorld();
            SpawnWadingEnemies();
            SpawnFarBankEnemies();

            placement = new GameObject("Placement", typeof(PlacementController)).GetComponent<PlacementController>();
            placement.Init(layout, dam, water, terrainCollider, CreateModel, IsPointerOverUI);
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
            if (cam.GetComponent<RtsCamera>() == null) cam.gameObject.AddComponent<RtsCamera>();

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

            var damGo = new GameObject("Dam", typeof(Dam));
            damGo.transform.SetParent(world, false);
            dam = damGo.GetComponent<Dam>();

            // 배치 방식: 혼합 (GDD [확정]). 둑 위치는 재료를 강에 이어 놓은 줄로 정해진다.
            var layoutGo = new GameObject("PlacementLayout", typeof(PlacementLayout));
            layoutGo.transform.SetParent(world, false);
            layout = layoutGo.GetComponent<PlacementLayout>();
            layout.Build(new PlacementZoneMap());

            var deco = new GameObject("Decoration").transform;
            deco.SetParent(world, false);

            // 적 진영 뒤 고원의 산
            float halfX = LowPolyTerrain.SizeX * 0.5f;
            for (int i = 0; i < 15; i++)
            {
                float d = 2.8f + Hash(i, 1) * 2.4f;
                float hgt = 2f + Hash(i, 2) * 1.8f;
                float mx = -halfX + i * 2.9f, mz = -10.6f - Hash(i, 4) * 1.8f;
                var pos = new Vector3(mx, LowPolyTerrain.Height(mx, mz) - 0.6f + Hash(i, 3) * 0.5f, mz);
                LowPolyShapes.CreateCone("Mountain", deco, pos, d, hgt, 5, (i & 1) == 1 ? 0x8A9A7Au : 0x7D8C6Eu);
            }

            // 숲 두 곳 (PlacementZoneMap의 숲 구역과 같은 범위)
            for (int i = 0; i < 22; i++) Tree(deco, 5f + Hash(i, 7) * 6f, 4f + Hash(i, 8) * 3.5f);
            for (int i = 0; i < 14; i++) Tree(deco, -11f + Hash(i, 9) * 4f, 3.5f + Hash(i, 5) * 3.5f);
            // 적 강가 뒤
            for (int i = 0; i < 16; i++) Tree(deco, -(halfX - 2f) + Hash(i, 11) * (halfX - 2f) * 2f, -4.2f - Hash(i, 12) * 1.2f);
            // 아군 강가 뒤 (배치 구역 밖, z > 10)
            for (int i = 0; i < 18; i++) Tree(deco, -(halfX - 1f) + Hash(i, 13) * (halfX - 1f) * 2f, 10.6f + Hash(i, 14) * 2f);

            Flag(deco, -3f, 3.6f, 0x0F6E56);
            Flag(deco, 3.5f, 3.4f, 0x0F6E56);
            Flag(deco, -5f, -3.6f, 0xA32D2D);
            Flag(deco, 4f, -3.4f, 0xA32D2D);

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

        void Tree(Transform parent, float x, float z)
        {
            float y = LowPolyTerrain.Height(x, z);
            var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(trunk.GetComponent<Collider>());
            trunk.name = "Trunk";
            trunk.transform.SetParent(parent, false);
            trunk.transform.position = new Vector3(x, y + 0.15f, z);
            trunk.transform.localScale = new Vector3(0.14f, 0.15f, 0.14f);
            trunk.GetComponent<MeshRenderer>().sharedMaterial = LowPolyMaterials.Get(0x7A5230);

            float d = 0.7f + Hash(x, z) * 0.3f;
            LowPolyShapes.CreateCone("Leaves", parent, new Vector3(x, y + 0.3f, z), d, 0.8f, 6,
                Hash(z, x) > 0.5f ? 0x3B6D11u : 0x27500Au);
        }

        void Flag(Transform parent, float x, float z, uint color)
        {
            float y = LowPolyTerrain.Height(x, z);
            var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(pole.GetComponent<Collider>());
            pole.transform.SetParent(parent, false);
            pole.transform.position = new Vector3(x, y + 0.8f, z);
            pole.transform.localScale = new Vector3(0.06f, 0.8f, 0.06f);
            pole.GetComponent<MeshRenderer>().sharedMaterial = LowPolyMaterials.Get(0x6B4A2A);

            var cloth = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(cloth.GetComponent<Collider>());
            cloth.transform.SetParent(parent, false);
            cloth.transform.position = new Vector3(x, y + 1.35f, z + 0.3f);
            cloth.transform.localScale = new Vector3(0.02f, 0.4f, 0.6f);
            cloth.GetComponent<MeshRenderer>().sharedMaterial = LowPolyMaterials.Get(color);
        }

        // ---------- 유닛 ----------

        // 모델만 만든다(동작 컴포넌트 없음). 배치 미리보기에도 쓴다.
        GameObject CreateModel(Team team, bool archer)
        {
            GameObject prefab = team == Team.Sui ? suiSoldierPrefab : (archer ? goguryeoArcherPrefab : goguryeoSpearmanPrefab);
            return prefab != null ? Instantiate(prefab) : ToonUnit.BuildPlaceholder(team, archer);
        }

        Transform unitsRoot, squadsRoot;
        Transform UnitsRoot => unitsRoot != null ? unitsRoot : (unitsRoot = new GameObject("Units").transform);
        Transform SquadsRoot => squadsRoot != null ? squadsRoot : (squadsRoot = new GameObject("Squads").transform);

        const int EnemySquadSize = 9, EnemyColumns = 3;

        // 적 부대 하나를 만든다. 병사 모델을 진형 슬롯 자리에 세우고 부대에 넘긴다. 적은 +z(아군 쪽)를 본다.
        Squad SpawnEnemySquad(Vector3 center, float departDelay)
        {
            var offsets = SquadFormation.Offsets(EnemySquadSize, EnemyColumns);
            var models = new List<GameObject>();
            foreach (var o in offsets)
            {
                var go = CreateModel(Team.Sui, false);
                go.transform.SetParent(UnitsRoot, false);
                float x = center.x + o.x, z = center.z + o.z;
                go.transform.position = new Vector3(x, LowPolyTerrain.Height(x, z), z);
                models.Add(go);
            }
            var squad = Squad.Create(SquadsRoot, Team.Sui, UnitStats.Get(suiSoldierClass), center, 0f, EnemyColumns, models);
            // 적군은 모두 공격형이다. 조건을 기다리는 부대는 없고, 물결마다 정한 시각에 출발한다 (2026-12-08 사용자 결정).
            // 준비 단계에는 출발하지 않는다. 출발 시각은 StartBattle에서 정한다.
            squad.aggressive = true;
            squad.departAt = float.PositiveInfinity;
            if (defeatRules.protect == ProtectType.DefenseLine) squad.marchZ = defeatRules.lineZ;   // 공격할 아군이 안 보이면 방어선으로
            departDelays.Add(new KeyValuePair<Squad, float>(squad, departDelay));
            squad.OnMemberSweptAway = _ => sweptCount++;
            enemyTotal += squad.members.Count;
            allSquads.Add(squad);
            squad.floorY = wadingY;   // 물속에서 병사 모델이 너무 깊이 잠기지 않게
            return squad;
        }

        // 건너편 뒤쪽 줄 = 2진. 준비 단계부터 보이고, 전투 시작 뒤 secondWaveDelay초에 출발한다.
        void SpawnFarBankEnemies()
        {
            foreach (float sx in farBankSquadX) wading.Add(SpawnEnemySquad(new Vector3(sx + 0.45f, 0f, -3.55f), secondWaveDelay));
        }

        // 건너편 강가 앞줄 = 1진. 출발하면 멈추지 않고 가장 가까운 아군에게 강을 건너온다 (적군은 공격형, 2026-11-29 사용자 결정).
        // 강에 있는 몇 초 사이에 둑을 무너뜨려야 휩쓸 수 있다.
        void SpawnWadingEnemies()
        {
            foreach (float sx in wadingSquadX)
            {
                float x = sx + 0.45f;
                wading.Add(SpawnEnemySquad(new Vector3(x, 0f, LowPolyTerrain.RiverCenter(x) - 2.6f), firstWaveDelay));
            }
        }

        // ---------- 진행 ----------

        public void StartBattle()
        {
            if (phase != Phase.Preparation) return;
            placement.SetActive(false);
            StructureMap.Build(layout, placement.Placements, Team.Goguryeo);   // 땅 칸 구조물(목책·말뚝·참호)의 효과

            // 배치한 부대마다 Squad를 만든다. 병사 모델은 이미 진형 자리에 서 있다.
            foreach (var p in placement.Placements)
            {
                if (p.IsStructure) continue;
                foreach (var go in p.models) go.transform.SetParent(UnitsRoot, true);
                var squad = Squad.Create(SquadsRoot, Team.Goguryeo, UnitStats.Get(Placeables.UnitClassOf(p.def.kind)),
                    p.slot.position, p.slot.yaw, p.slot.Columns, p.models);
                if (squad.IsRanged) squad.OnRangedAttack = volley.Fire;   // 화살이 떨어질 때 피해를 준다
                allSquads.Add(squad);
                squad.floorY = wadingY;   // 물속에서 병사 모델이 너무 깊이 잠기지 않게
                if (p.IsAmbush)
                {
                    squad.hidden = true;   // 숨은 복병은 적이 노리지 않는다. 자리 둘레로 적이 오거나 돌격 명령을 받으면 드러난다
                    ambushSquads.Add(squad);
                }
            }

            foreach (var kv in departDelays) if (kv.Key != null) kv.Key.departAt = Time.time + kv.Value;
            battleStart = Time.time;
            alliesTotal = allSquads.FindAll(s => s.team == Team.Goguryeo).Count;
            phase = Phase.Crossing;
            startMessage = message = dam.IsBuilt
                ? "적이 무리를 지어 차례로 강을 건너와요. 강에 가장 많이 들어왔을 때 둑을 무너뜨리세요."
                : "둑 없이 시작했어요. 수공을 쓸 수 없어요.";
        }

        public void BreakDam()
        {
            if (phase != Phase.Crossing || !dam.IsBuilt) return;
            dam.Break();
            phase = Phase.Flooding;
            int inRiver = 0;
            foreach (var s in wading) if (InRiver(s)) inRiver += s.members.Count;
            message = wading.TrueForAll(s => !s.IsAlive || InRiver(s)) && wading.Exists(InRiver)
                ? "완벽한 타이밍! 물길이 하류로 쏟아집니다."
                : $"둑이 무너졌어요. 강에 들어온 적은 {inRiver}명이에요.";
        }

        void Update()
        {
            if (phase == Phase.Preparation)
            {
                if (InputCompat.KeyDown(KeyCode.Return)) StartBattle();
                return;
            }

            if (IsOver)
            {
                Squad.RiverClosed = water.FloodActive;
                return;
            }

            if (InputCompat.KeyDown(KeyCode.Space)) BreakDam();

            // 홍수가 강을 휩쓰는 동안은 양쪽 모두 강에 새로 들어가지 않는다. 물이 빠지면 남은 물결이 건너온다.
            Squad.RiverClosed = water.FloodActive;
            statusTail = WaveStatus();

            if (phase == Phase.Crossing)
            {
                // 적이 강을 지나가는 동안 둑 타이밍을 알려 준다.
                // "지금이에요"는 출발 전 물결까지 살아 있는 적 부대가 모두 강 안일 때만 (물결이 겹칠 때) 나온다.
                if (dam.IsBuilt)
                {
                    bool allIn = wading.Exists(InRiver) && wading.TrueForAll(s => !s.IsAlive || InRiver(s));
                    bool crossed = wading.Exists(s => s.IsAlive && s.position.z > LowPolyTerrain.RiverCenter(s.position.x) + LowPolyTerrain.RiverHalfWidth);
                    if (allIn) message = "지금이에요! 적이 모두 강에 들어왔어요. Space로 둑을 무너뜨리세요.";
                    else if (crossed) message = "적이 강을 건너왔어요. 지금 둑을 무너뜨리면 강에 남은 적만 휩쓸려요.";
                    else message = startMessage;
                }
                JudgeOutcome();
                return;
            }

            // 홍수 물마루가 지나간 곳의 도하 병력은 휩쓸린다. 물이 빠진 뒤(floodDuration)에는 더 휩쓸지 않는다.
            // 강물 안에서 싸우던 부대도, 강에 들어간 아군 부대도 휩쓸린다.
            float front = water.FrontX;
            if (water.FloodActive) HoldOutOfRange();
            if (water.FloodActive)
            {
                bool sweptEnemy = false;
                foreach (var s in allSquads)
                    // 둑은 강 어디에나 쌓을 수 있으므로, 둑보다 상류에 있는 부대는 물마루에 휩쓸리지 않는다.
                    if (s != null && s.IsAlive && CombatRules.TerrainAt(s.position.x, s.position.z) == BattleTerrain.River
                        && s.position.x > dam.damX - layout.cellSize * 0.5f && front > s.position.x - 0.5f)
                    {
                        s.Sweep();
                        sweptEnemy |= s.team == Team.Sui;
                    }
                if (sweptEnemy) LostToFlood = enemyTotal - LivingEnemies();
            }

            // 물마루가 가까이 온 복병 부대부터 강가로 돌격한다.
            // 같은 줄(x가 가까운) 앞에 다른 복병 부대가 있으면 그만큼 뒤에 서서 강가에서 겹치지 않게 한다.
            foreach (var s in ambushSquads)
            {
                if (s == null || chargeOrdered.Contains(s) || s.state != SquadState.Idle || front < s.position.x - ambushTriggerDistance) continue;
                chargeOrdered.Add(s);
                int ahead = ambushSquads.FindAll(o => o != s && Mathf.Abs(o.position.x - s.position.x) < 0.9f && o.position.z < s.position.z).Count;
                float bankZ = LowPolyTerrain.RiverCenter(s.position.x) + 2.1f + ahead * 0.9f;
                s.Charge(new Vector3(s.position.x, 0f, bankZ));
                phase = Phase.Ambush;
            }

            if (phase == Phase.Flooding && front > 0f) phase = Phase.Ambush;

            // 휩쓸린 수가 계속 늘어나므로 승리 전까지 매 프레임 문구를 갱신한다.
            if (phase == Phase.Ambush && water.FloodTime > sweptMessageDelay)
                message = ambushSquads.Count > 0
                    ? $"강을 건너던 적 {sweptCount}명이 휩쓸렸어요. 숲에 숨어 있던 복병이 돌격합니다."
                    : $"강을 건너던 적 {sweptCount}명이 휩쓸렸어요. 숲에 창병 같은 보병을 숨겨 두면 복병으로 쓸 수 있어요.";

            JudgeOutcome();
        }

        // 아직 멀쩡한(죽지도 휩쓸리지도 않은) 적 병사 수
        int LivingEnemies()
        {
            int n = 0;
            foreach (var s in wading) if (s != null && s.IsAlive) n += s.members.Count;
            return n;
        }

        // 승패를 정한다. 적이 모두 끝났으면 승리, 아니면 패배 조건(DefeatRules)을 본다.
        // 이겼으면 역사 재현(HistoryRules)인지도 따로 정한다. 승패에는 영향이 없다.
        void JudgeOutcome()
        {
            if (defeatRules.protect == ProtectType.DefenseLine)
                foreach (var s in wading)
                    if (s != null && s.IsAlive && s.position.z >= defeatRules.lineZ) crossedLine.Add(s);

            if (!wading.Exists(s => s != null && s.IsAlive))
            {
                // 남은 적이 없으면 지지 않는다. 휩쓸린 적이 모두 떠내려가고 돌격하던 복병이 강가에 닿으면 승리.
                if (wading.TrueForAll(EnemySquadDone) && ambushSquads.TrueForAll(s => s == null || s.state != SquadState.Charging))
                {
                    Reproduced = history.IsReproduced(LostToFlood, enemyTotal);
                    EndBattle(Phase.Victory, "승리! 적을 모두 물리쳤어요.");
                }
                return;
            }

            int alive = allSquads.FindAll(s => s != null && s.team == Team.Goguryeo && s.IsAlive).Count;
            defeatReason = defeatRules.Judge(alive, alliesTotal, crossedLine.Count, BattleTime);
            if (defeatReason != DefeatReason.None) EndBattle(Phase.Defeat, "패배. " + defeatRules.Describe(defeatReason));
        }

        void EndBattle(Phase result, string text)
        {
            endTime = Time.time;
            phase = result;
            message = text;
            statusTail = "";
        }

        // 홍수 동안 건너편에 있는 적 부대(출발 전 물결 포함)는 물이 빠질 때까지 출발하지 않고,
        // 아군 원거리 부대의 사거리 밖으로 곧장 물러서서 기다린다. 근접전 중인 부대는 그대로 싸운다.
        // 물이 빠지면 departAt이 지나 다시 가장 가까운 아군을 찾아 건너온다.
        void HoldOutOfRange()
        {
            float floodEnd = Time.time + water.FloodRemaining;
            foreach (var s in wading)
            {
                if (s == null || !s.IsAlive || floodHolding.Contains(s) || s.state == SquadState.Attack) continue;
                if (s.position.z >= LowPolyTerrain.RiverCenter(s.position.x) - LowPolyTerrain.RiverHalfWidth) continue;   // 강 안이거나 건너온 부대
                floodHolding.Add(s);
                s.departAt = Mathf.Max(s.departAt, floodEnd);
                float z = OutOfRangeZ(s.position);
                if (z < s.position.z - 0.05f) s.Advance(new Vector3(s.position.x, 0f, z), SquadState.Idle, s.floorY);
            }
        }

        // p에서 -z(적 고원 쪽)로 곧장 물러설 때, 살아 있는 아군 원거리 부대 모두의 사거리 밖이 되는 z.
        float OutOfRangeZ(Vector3 p)
        {
            float z = p.z;
            foreach (var a in allSquads)
            {
                if (a == null || a.team != Team.Goguryeo || !a.IsAlive || !a.IsRanged) continue;
                float r = a.stats.range + holdRangeMargin, dx = a.position.x - p.x;
                if (Mathf.Abs(dx) >= r) continue;
                z = Mathf.Min(z, a.position.z - Mathf.Sqrt(r * r - dx * dx));
            }
            return Mathf.Max(z, minHoldZ);
        }

        // 다음 물결 출발, 물 빠짐까지 남은 시간 안내.
        string WaveStatus()
        {
            if (IsOver) return "";
            float next = float.PositiveInfinity;
            foreach (var kv in departDelays)
                if (kv.Key != null && kv.Key.IsAlive && !kv.Key.Departed) next = Mathf.Min(next, kv.Key.departAt);
            string tail = "";
            if (!float.IsPositiveInfinity(next))
                tail += $"  · 다음 무리가 {Mathf.CeilToInt(next - Time.time)}초 뒤 건너편에서 출발해요.";
            if (water.FloodActive && wading.Exists(s => s.IsAlive && s.position.z < LowPolyTerrain.RiverCenter(s.position.x) - LowPolyTerrain.RiverHalfWidth))
                tail += $"  · 물이 빠지면({Mathf.CeilToInt(water.FloodRemaining)}초) 건너편에 남은 적이 건너와요.";
            return tail;
        }

        static bool InRiver(Squad s) =>
            s != null && s.IsAlive && CombatRules.TerrainAt(s.position.x, s.position.z) == BattleTerrain.River;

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

            GUI.Label(new Rect(16, 12, 600, 30), Reproduced ? $"스테이지 5 · {history.battleName} ({history.year})" : "스테이지 5 · ???", label);
            GUI.Label(new Rect(16, 40, 900, 26), "오른쪽 드래그: 회전 · 휠: 확대 · WASD: 이동", label);

            if (phase == Phase.Preparation) DrawPreparationUI();
            else DrawBattleUI();
        }

        void DrawPreparationUI()
        {
            string goal = $"상한 시간 {DefeatRules.FormatTime(defeatRules.timeLimit)}";
            if (defeatRules.protect == ProtectType.DefenseLine) goal = $"적 {defeatRules.lineSquads}부대가 노란 방어선을 넘으면 패배 · " + goal;
            GUI.Label(new Rect(Screen.width - 520, 40, 504, 26), goal, right);
            GUI.Label(new Rect(Screen.width - 260, 12, 244, 30), $"군량 {placement.Remaining} / {placement.budget}", right);

            string hint = string.IsNullOrEmpty(placement.Hint)
                ? "1~6으로 고르고 좌클릭(드래그)으로 배치하세요. 배치한 자리를 누르면 취소, 거기서 드래그하면 지우기. R: 방향 · F: 폭"
                : placement.Hint;
            GUI.Box(new Rect(16, Screen.height - 160, Screen.width - 32, 56), hint, box);

            int count = placement.catalog.Count + 3;
            float gap = 8f, w = (Screen.width - 32f - gap * (count - 1)) / count, y = Screen.height - 92f, h = 64f;
            float x = 16f;

            for (int i = 0; i < placement.catalog.Count; i++)
            {
                var def = placement.catalog[i];
                var style = i == placement.SelectedIndex ? selected : button;
                if (GUI.Button(new Rect(x, y, w, h), $"{i + 1}. {def.displayName}\n군량 {def.cost}", style)) placement.Select(i);
                x += w + gap;
            }
            if (GUI.Button(new Rect(x, y, w, h), "기본 배치", button)) placement.ApplyDefaultLayout();
            x += w + gap;
            if (GUI.Button(new Rect(x, y, w, h), "모두 지우기", button)) placement.ClearAll();
            x += w + gap;
            if (GUI.Button(new Rect(x, y, w, h), "전투 시작\n(Enter)", selected)) StartBattle();
        }

        void DrawBattleUI()
        {
            string goal = $"남은 시간 {DefeatRules.FormatTime(defeatRules.timeLimit - BattleTime)}";
            if (defeatRules.protect == ProtectType.DefenseLine) goal = $"방어선을 넘은 적 {crossedLine.Count} / {defeatRules.lineSquads}부대 · " + goal;
            GUI.Label(new Rect(Screen.width - 520, 40, 504, 26), goal, right);
            GUI.Label(new Rect(Screen.width - 260, 12, 244, 30), $"휩쓸린 적 {sweptCount} / {enemyTotal}", right);
            GUI.Box(new Rect(16, Screen.height - 150, Screen.width - 32, 60), message + statusTail, box);

            float bw = 260, by = Screen.height - 76;
            if (phase == Phase.Crossing && dam.IsBuilt)
            {
                if (GUI.Button(new Rect(Screen.width * 0.5f - bw - 8, by, bw, 56), "둑 무너뜨리기 (Space)", selected)) BreakDam();
            }
            if (phase != Phase.Defeat && GUI.Button(new Rect(Screen.width * 0.5f + 8, by, bw, 56), "처음부터", button))   // 패배 화면에는 같은 버튼이 따로 있다
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);

            if (phase == Phase.Victory) DrawVictory();
            if (phase == Phase.Defeat)
            {
                float pw = 520f, ph = 210f, px = (Screen.width - pw) * 0.5f, py = Screen.height * 0.2f;
                GUI.Box(new Rect(px, py, pw, ph), "", box);
                GUI.Label(new Rect(px, py + 14, pw, 60), "패배", big);
                GUI.Label(new Rect(px, py + 80, pw, 34), defeatRules.Describe(defeatReason), center);
                if (GUI.Button(new Rect(px + (pw - bw) * 0.5f, py + 134, bw, 56), "처음부터 배치", selected))
                    SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            }
        }

        // 역사를 재현하고 이겼을 때만 전투 이름을 공개하고 실제 역사와 비교한다. 아니면 이름은 "???"로 남는다 (GDD [확정]).
        void DrawVictory()
        {
            float pw = Mathf.Min(860f, Screen.width - 32f), ph = Reproduced ? 130f + history.lines.Length * 58f : 150f;
            float px = (Screen.width - pw) * 0.5f, py = Screen.height * 0.2f;
            GUI.Box(new Rect(px, py, pw, ph), "", box);
            GUI.Label(new Rect(px, py + 14, pw, 60), "승리  ★★★", big);
            GUI.Label(new Rect(px, py + 78, pw, 34), Reproduced
                ? $"이 전투는 {history.battleName}({history.year})이었습니다."
                : "이 전투의 이름은 아직 \"???\"입니다.", center);
            if (!Reproduced) return;
            for (int i = 0; i < history.lines.Length; i++)
                GUI.Label(new Rect(px + 24, py + 120 + i * 58f, pw - 48, 54),
                    $"[{HistoryRules.LabelText(history.lines[i].label)}] {history.lines[i].text}", wrapped);
        }

        static float Hash(float x, float z)
        {
            float s = Mathf.Sin(x * 12.9898f + z * 78.233f) * 43758.5453f;
            return s - Mathf.Floor(s);
        }
    }
}
