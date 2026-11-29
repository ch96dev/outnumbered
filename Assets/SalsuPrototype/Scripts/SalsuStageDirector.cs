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
    public class SalsuStageDirector : MonoBehaviour
    {
        public enum Phase { Preparation, Crossing, Flooding, Ambush, Victory }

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

        [Header("진행")]
        public float sweptMessageDelay = 3.2f;
        public float ambushTriggerDistance = 2f;

        public Phase phase { get; private set; } = Phase.Preparation;

        RiverWater water;
        Dam dam;
        ArcherVolley volley;
        PlacementLayout layout;
        PlacementController placement;
        Collider terrainCollider;

        readonly List<ToonUnit> wading = new List<ToonUnit>();
        readonly List<AmbushSquad> ambushSquads = new List<AmbushSquad>();
        int wadingTotal;
        int sweptCount;
        string message = "";

        class AmbushSquad
        {
            public float x;
            public bool ordered;
            public readonly List<ToonUnit> units = new List<ToonUnit>();
            public bool Arrived => units.TrueForAll(u => u == null || u.state == UnitState.Arrived);
        }

        void Start()
        {
            SetupLightingAndCamera();
            BuildWorld();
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

            volley = new GameObject("ArcherVolley", typeof(ArcherVolley)).GetComponent<ArcherVolley>();
            volley.transform.SetParent(world, false);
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

        ToonUnit MakeUnit(GameObject go, Team team, UnitClass unitClass, UnitState state)
        {
            var unit = go.GetComponent<ToonUnit>();
            if (unit == null) unit = go.AddComponent<ToonUnit>();
            unit.Init(team, state, water, UnitStats.Get(unitClass));
            return unit;
        }

        Transform unitsRoot;
        Transform UnitsRoot => unitsRoot != null ? unitsRoot : (unitsRoot = new GameObject("Units").transform);

        void SpawnFarBankEnemies()
        {
            foreach (float sx in farBankSquadX)
                for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                {
                    float x = sx + i * 0.45f, z = -3.1f - j * 0.45f;
                    var go = CreateModel(Team.Sui, false);
                    go.transform.SetParent(UnitsRoot, false);
                    go.transform.position = new Vector3(x, LowPolyTerrain.Height(x, z), z);
                    MakeUnit(go, Team.Sui, suiSoldierClass, UnitState.Idle);
                }
        }

        // 도하 부대는 건너편 강가에서 출발해 강 한가운데로 걸어 들어간다.
        void SpawnWadingEnemies()
        {
            foreach (float sx in wadingSquadX)
                for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                {
                    float x = sx + i * 0.45f + (Hash(i, j) - 0.5f) * 0.15f;
                    float targetZ = LowPolyTerrain.RiverCenter(x) + (j - 1) * 0.45f;
                    float startZ = LowPolyTerrain.RiverCenter(x) - 2.2f - j * 0.45f;

                    var go = CreateModel(Team.Sui, false);
                    go.transform.SetParent(UnitsRoot, false);
                    go.transform.position = new Vector3(x, LowPolyTerrain.Height(x, startZ), startZ);
                    var u = MakeUnit(go, Team.Sui, suiSoldierClass, UnitState.Idle);
                    u.Advance(new Vector3(x, 0f, targetZ), wadingY);
                    u.OnSweptAway = _ => sweptCount++;
                    wading.Add(u);
                }
            wadingTotal = wading.Count;
        }

        // ---------- 진행 ----------

        public void StartBattle()
        {
            if (phase != Phase.Preparation) return;
            placement.SetActive(false);

            var archers = new List<ToonUnit>();
            foreach (var p in placement.Placements)
            {
                if (p.IsStructure) continue;
                var unitClass = Placeables.UnitClassOf(p.def.kind);
                bool archer = unitClass == UnitClass.Archer;
                AmbushSquad squad = p.IsAmbush ? new AmbushSquad { x = p.slot.position.x } : null;

                foreach (var go in p.models)
                {
                    go.transform.SetParent(UnitsRoot, true);
                    var u = MakeUnit(go, Team.Goguryeo, unitClass, UnitState.Idle);
                    if (archer) archers.Add(u);
                    squad?.units.Add(u);
                }
                if (squad != null) ambushSquads.Add(squad);
            }

            SpawnWadingEnemies();
            volley.Setup(archers, wading);
            phase = Phase.Crossing;
            message = dam.IsBuilt
                ? "적이 강으로 들어서고 있어요. 한가운데까지 들어왔을 때 둑을 무너뜨리세요."
                : "둑 없이 시작했어요. 수공을 쓸 수 없어요. (전투 계산은 다음 단계에서 붙여요)";
        }

        public void BreakDam()
        {
            if (phase != Phase.Crossing || !dam.IsBuilt) return;
            dam.Break();
            volley.Stop();
            phase = Phase.Flooding;
            int inRiver = wading.FindAll(u => u != null && u.state == UnitState.Wading).Count;
            message = inRiver == wadingTotal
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

            if (InputCompat.KeyDown(KeyCode.Space)) BreakDam();

            if (phase == Phase.Crossing)
            {
                if (dam.IsBuilt && message.StartsWith("적이") && wading.TrueForAll(u => u.state == UnitState.Wading))
                    message = "지금이에요! 적이 모두 강 한가운데에 있어요. Space로 둑을 무너뜨리세요.";
                return;
            }

            // 홍수 물마루가 지나간 곳의 도하 병력은 휩쓸린다.
            // 늦게 강에 들어온 적도 물마루가 이미 지나갔으므로 들어오는 즉시 휩쓸린다.
            float front = water.FrontX;
            foreach (var u in wading)
                // 둑은 강 어디에나 쌓을 수 있으므로, 둑보다 상류에 있는 적은 물마루에 휩쓸리지 않는다.
                if (u != null && u.state == UnitState.Wading && u.transform.position.x > dam.damX - layout.cellSize * 0.5f && front > u.transform.position.x - 0.5f)
                    u.Sweep();

            // 물마루가 가까이 온 복병 부대부터 강가로 돌격한다.
            foreach (var s in ambushSquads)
            {
                if (s.ordered || front < s.x - ambushTriggerDistance) continue;
                s.ordered = true;
                foreach (var u in s.units)
                {
                    if (u == null) continue;
                    var p = u.transform.position;
                    float bankZ = LowPolyTerrain.RiverCenter(p.x) + 2.1f + (p.z - Mathf.Round(p.z)) * 0.6f;
                    u.Charge(new Vector3(p.x, 0f, bankZ));
                }
                phase = Phase.Ambush;
            }

            if (phase == Phase.Flooding && front > 0f) phase = Phase.Ambush;

            // 휩쓸린 수가 계속 늘어나므로 승리 전까지 매 프레임 문구를 갱신한다.
            if (phase == Phase.Ambush && water.FloodTime > sweptMessageDelay)
                message = ambushSquads.Count > 0
                    ? $"강을 건너던 적 {sweptCount}명이 휩쓸렸어요. 숲에 숨어 있던 복병이 돌격합니다."
                    : $"강을 건너던 적 {sweptCount}명이 휩쓸렸어요. 숲에 창병 같은 보병을 숨겨 두면 복병으로 쓸 수 있어요.";

            if (phase == Phase.Ambush && sweptCount >= wadingTotal && ambushSquads.TrueForAll(s => s.Arrived))
            {
                phase = Phase.Victory;
                message = "승리! 실제 역사에서는 30만 5천 명 중 2,700명만 살아 돌아갔다고 전해져요.";
            }
        }

        // ---------- 프로토타입 UI (IMGUI) ----------
        // 정식 UI는 나중에 UI Toolkit이나 uGUI로 교체하세요.

        const float BottomUiHeight = 190f;
        const float TopUiHeight = 70f;

        // 화면 아래·위 UI 영역에서는 격자 클릭을 막는다. (마우스 좌표는 왼쪽 아래가 원점)
        bool IsPointerOverUI(Vector2 mouse) => mouse.y < BottomUiHeight || mouse.y > Screen.height - TopUiHeight;

        GUIStyle box, label, button, selected, big;

        void OnGUI()
        {
            if (box == null)
            {
                box = new GUIStyle(GUI.skin.box) { fontSize = 18, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(14, 14, 10, 10), wordWrap = true };
                label = new GUIStyle(GUI.skin.label) { fontSize = 18 };
                button = new GUIStyle(GUI.skin.button) { fontSize = 18 };
                selected = new GUIStyle(button) { fontStyle = FontStyle.Bold };
                selected.normal.textColor = selected.hover.textColor = new Color(1f, 0.85f, 0.3f);
                big = new GUIStyle(GUI.skin.label) { fontSize = 40, alignment = TextAnchor.MiddleCenter };
            }

            GUI.Label(new Rect(16, 12, 600, 30), "스테이지 5 · 살수대첩 (612)", label);
            GUI.Label(new Rect(16, 40, 900, 26), "오른쪽 드래그: 회전 · 휠: 확대 · WASD: 이동", label);

            if (phase == Phase.Preparation) DrawPreparationUI();
            else DrawBattleUI();
        }

        void DrawPreparationUI()
        {
            GUI.Label(new Rect(Screen.width - 260, 12, 250, 30), $"군량 {placement.Remaining} / {placement.budget}", label);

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
            GUI.Label(new Rect(Screen.width - 260, 12, 250, 30), $"휩쓸린 적 {sweptCount} / {wadingTotal}", label);
            GUI.Box(new Rect(16, Screen.height - 150, Screen.width - 32, 60), message, box);

            float bw = 260, by = Screen.height - 76;
            if (phase == Phase.Crossing && dam.IsBuilt)
            {
                if (GUI.Button(new Rect(Screen.width * 0.5f - bw - 8, by, bw, 56), "둑 무너뜨리기 (Space)", selected)) BreakDam();
            }
            if (GUI.Button(new Rect(Screen.width * 0.5f + 8, by, bw, 56), "처음부터", button))
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);

            if (phase == Phase.Victory)
                GUI.Label(new Rect(0, Screen.height * 0.25f, Screen.width, 60), "승리  ★★★", big);
        }

        static float Hash(float x, float z)
        {
            float s = Mathf.Sin(x * 12.9898f + z * 78.233f) * 43758.5453f;
            return s - Mathf.Floor(s);
        }
    }
}
