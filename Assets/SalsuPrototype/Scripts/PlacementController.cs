using System;
using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 배치 항목 종류. 흙·나무·돌은 구조물 재료다 (GDD [확정]: 구조물은 역사에서 쓴 재료로 만든다).
    public enum PlaceableKind { Archer, Spearman, Earth, Wood, Stone }

    public static class Placeables
    {
        public static bool IsStructure(PlaceableKind kind) =>
            kind == PlaceableKind.Earth || kind == PlaceableKind.Wood || kind == PlaceableKind.Stone;

        // 둑이 되는 재료. [제안] 흙·나무·돌 모두 (둑·보에 흙, 돌, 나무 틀을 썼다). 스테이지별 재료는 M2에서 데이터로 정한다.
        public static bool IsDamMaterial(PlaceableKind kind) => IsStructure(kind);

        // 부대 항목의 병종. 구조물 재료에는 쓰지 않는다.
        public static UnitClass UnitClassOf(PlaceableKind kind) =>
            kind == PlaceableKind.Archer ? UnitClass.Archer : UnitClass.Spearman;

        // 이 부대를 이 구역에 두면 복병이 되는지. 병종 데이터의 hidesInForest를 따른다.
        public static bool IsAmbushIn(PlaceableKind kind, CellZone zone) =>
            !IsStructure(kind) && zone == CellZone.Forest && UnitStats.Get(UnitClassOf(kind)).hidesInForest;
    }

    // 배치할 수 있는 항목 정의. 나중에 ScriptableObject로 옮기기 쉽도록 데이터만 둔다.
    [Serializable]
    public class PlaceableDef
    {
        public string displayName;
        public PlaceableKind kind;
        public int cost;
        public uint color;   // 구조물 재료 블록 색

        public PlaceableDef(string name, PlaceableKind kind, int cost, uint color = 0)
        {
            displayName = name;
            this.kind = kind;
            this.cost = cost;
            this.color = color;
        }
    }

    // 배치된 자리 하나. 궁병·창병은 한 자리에 한 부대(병사 6명), 재료는 한 칸에 블록 하나.
    public class Placement
    {
        public PlaceableDef def;
        public PlacementSlot slot;
        public readonly List<GameObject> models = new List<GameObject>();
        public GameObject arrow;   // 준비 단계에서 부대 방향을 보여 주는 화살표
        public bool IsStructure => Placeables.IsStructure(def.kind);
        // 숲 복병은 지형 규칙 (GDD [확정]): 숲에 둔 보병(숲에 숨는 병종)은 모두 복병이 된다.
        public bool IsAmbush => !IsStructure && Placeables.IsAmbushIn(def.kind, slot.zone);
    }

    // 준비 단계의 배치 입력과 규칙. 자리 계산은 PlacementLayout(혼합 방식)에 맡긴다.
    // - 숫자키 1~5 또는 UI 버튼으로 항목 선택
    // - 좌클릭: 배치 / 놓아 둔 자리를 좌클릭: 취소(군량 환불)
    // - 좌클릭 드래그: 지나간 곳에 고른 항목을 계속 놓는다. 놓아 둔 자리에서 시작하면 지나간 곳을 지운다
    // - R: 다음에 놓을 부대의 방향 돌리기. 놓아 둔 부대 위에서 누르면 그 부대를 돌린다
    // - F: 부대 폭 바꾸기. 놓아 둔 부대 위에서 누르면 그 부대를 바꾼다
    // - 재료가 강을 가로질러 끝까지 이어지면 그 줄이 둑이 된다 (가장 상류의 한 줄)
    public class PlacementController : MonoBehaviour
    {
        public int budget = 300;
        public List<PlaceableDef> catalog = new List<PlaceableDef>
        {
            new PlaceableDef("궁병", PlaceableKind.Archer, 20),
            new PlaceableDef("창병", PlaceableKind.Spearman, 15),
            new PlaceableDef("흙", PlaceableKind.Earth, 5, 0x7B5B3A),
            new PlaceableDef("나무", PlaceableKind.Wood, 6, 0xB08850),
            new PlaceableDef("돌", PlaceableKind.Stone, 8, 0x9C9C88),
        };

        public int SelectedIndex { get; private set; }
        public int Spent { get; private set; }
        public int Remaining => budget - Spent;
        // 마우스 아래 자리 설명. 둑이 생기거나 없어진 직후 등에는 잠깐 그 안내를 대신 보여 준다.
        public string Hint => Time.unscaledTime < noticeUntil ? notice : hint;
        public bool Active { get; private set; }
        public IEnumerable<Placement> Placements => placements;
        public bool HasDam => dam.IsBuilt;

        readonly List<Placement> placements = new List<Placement>();
        PlacementLayout layout;
        Dam dam;
        RiverWater water;
        Func<Team, bool, GameObject> modelFactory;
        Func<Vector2, bool> pointerOverUI;
        Collider terrainCollider;

        string hint = "";
        string notice = "";
        float noticeUntil;
        float facing = PlacementLayout.DefaultYaw;           // 다음에 놓을 부대의 방향
        int columns = SquadFormation.DefaultColumns;          // 다음에 놓을 부대의 폭
        int? damColumn;                                       // 둑이 된 격자 열

        enum Drag { None, Paint, Erase }
        Drag drag;
        bool dragStructure;   // 지우기 드래그가 구조물을 지우는지(아니면 부대)

        // 방향 화살표: 부대 가운데 위에 눕혀 띄운다. 바닥에 두면 카메라 쪽에서 병사에 가려진다.
        const float ArrowHeight = 1.15f;
        Mesh arrowMesh;

        GameObject preview;
        int previewIndex = -1;
        int previewColumns = -1;

        public void Init(PlacementLayout placementLayout, Dam d, RiverWater w, Collider terrain, Func<Team, bool, GameObject> factory, Func<Vector2, bool> overUI)
        {
            layout = placementLayout;
            terrainCollider = terrain;
            dam = d;
            water = w;
            modelFactory = factory;
            pointerOverUI = overUI;
            SetActive(true);
        }

        public void Select(int index)
        {
            if (index < 0 || index >= catalog.Count) return;
            SelectedIndex = index;
        }

        public void SetActive(bool active)
        {
            Active = active;
            layout.SetVisible(active);
            foreach (var p in placements) if (p.arrow != null) p.arrow.SetActive(active);
            if (!active)
            {
                HidePreview();
                drag = Drag.None;
            }
        }

        void Notify(string message)
        {
            notice = message;
            noticeUntil = Time.unscaledTime + 3f;
        }

        // 부대 자리에 방향·폭을 넣고 구역을 다시 잰다.
        PlacementSlot Shape(PlacementSlot slot, float yaw, int cols)
        {
            slot.yaw = PlacementLayout.SnapYaw(yaw);
            slot.columns = cols;
            return layout.Evaluate(slot);
        }

        void Update()
        {
            if (!Active) return;

            for (int i = 0; i < catalog.Count && i < 5; i++)
                if (InputCompat.KeyDown((KeyCode)((int)KeyCode.Alpha1 + i))) Select(i);

            var mouse = InputCompat.MousePosition;
            bool overUI = pointerOverUI != null && pointerOverUI(mouse);
            var cam = Camera.main;
            if (cam == null) return;
            // 지형 콜라이더에만 쏴서 병사나 둑 블록에 가려지지 않게 한다.
            Vector3? ground = null;
            var ray = cam.ScreenPointToRay(mouse);
            if (!overUI && terrainCollider.Raycast(ray, out var hit, 200f)) ground = PlacementLayout.ToVisibleSurface(ray, hit.point);

            HandlePointer(ground, overUI, InputCompat.LeftClickDown, InputCompat.LeftHeld,
                InputCompat.KeyDown(KeyCode.R), InputCompat.KeyDown(KeyCode.F));
        }

        // 마우스 한 프레임 처리: 강조·안내·배치·드래그·방향·폭.
        // ground = 마우스가 가리킨 지형 위치(없으면 null). 입력과 떼어 둬서 자동 확인에서도 드래그 경로를 그대로 넣어 볼 수 있다.
        public void HandlePointer(Vector3? ground, bool overUI, bool down, bool held, bool rotate, bool widen)
        {
            if (!Active) return;
            if (!held && !down) drag = Drag.None;

            var def = catalog[SelectedIndex];
            bool structure = Placeables.IsStructure(def.kind);
            layout.ShowStructureGrid(structure);

            if (!ground.HasValue || !layout.TrySnap(ground.Value, def.kind, out var slot))
            {
                if (rotate) RotateFacing();
                if (widen) columns = SquadFormation.NextColumns(columns);
                layout.ShowHover(null, false);
                HidePreview();
                if (!overUI) hint = "";
                return;
            }

            var point = ground.Value;
            var placed = FindAt(point);
            bool placedSquad = placed != null && !placed.IsStructure;
            if (rotate)
            {
                if (placedSquad) Reshape(placed, placed.slot.yaw + PlacementLayout.DirectionStep, placed.slot.Columns);
                else RotateFacing();
            }
            if (widen)
            {
                if (placedSquad) Reshape(placed, placed.slot.yaw, SquadFormation.NextColumns(placed.slot.Columns));
                else columns = SquadFormation.NextColumns(columns);
            }
            if (!structure) slot = Shape(slot, facing, columns);
            string reason = placed != null ? null : CanPlace(def, slot);

            // 드래그: 누른 자리에 배치가 있으면 지우기, 없으면 칠하기. 버튼을 누르고 있는 동안 계속한다.
            if (down)
            {
                drag = placed != null ? Drag.Erase : Drag.Paint;
                dragStructure = placed != null ? placed.IsStructure : structure;
            }
            if (drag == Drag.Erase && placed != null && placed.IsStructure == dragStructure)
            {
                Remove(placed);
                placed = null;
                reason = CanPlace(def, slot);
            }
            else if (drag == Drag.Paint && placed == null && reason == null)
            {
                TryPlace(SelectedIndex, slot);
                placed = FindAt(point);
            }

            layout.ShowHover(placed != null ? placed.slot : slot, placed != null || reason == null);
            hint = placed != null ? PlacedHint(placed) : (reason ?? ZoneHint(def, slot));
            UpdatePreview(def, slot, placed == null && reason == null);
        }

        Placement FindAt(Vector3 worldPoint) => placements.Find(p => layout.Hit(p.slot, worldPoint));

        string ZoneHint(PlaceableDef def, PlacementSlot slot)
        {
            if (Placeables.IsStructure(def.kind))
            {
                var cells = layout.RiverCellsInColumn(slot.key.x);
                int filled = 0;
                foreach (var c in cells) if (placements.Exists(p => p.IsStructure && p.slot.key == c)) filled++;
                return $"{def.displayName} · 군량 {def.cost} · 강을 가로질러 끝까지 이으면 둑이 돼요 (이 줄 {filled}/{cells.Count}칸) · 드래그로 이어 놓기";
            }
            if (slot.zone == CellZone.Forest)
                return Placeables.IsAmbushIn(def.kind, slot.zone)
                    ? $"숲에 둔 {def.displayName}은(는) 복병이 돼요. 물이 쏟아지면 돌격합니다"
                    : $"숲에 둔 {def.displayName}은(는) 복병이 되지 않아요 (숲에 숨는 건 창병·검병 같은 보병). 숲에서는 피해를 조금 덜 받아요";
            return $"{def.displayName} · 군량 {def.cost} · 방향 {PlacementLayout.DirectionName(slot.yaw)} (R) · 폭 {SquadFormation.WidthName(slot.Columns)} (F) · 드래그로 여러 부대";
        }

        string PlacedHint(Placement p) => p.IsStructure
            ? $"{p.def.displayName} 배치됨{(damColumn == p.slot.key.x ? " (둑)" : "")} · 다시 클릭하면 취소, 여기서 드래그하면 지우기"
            : $"{p.def.displayName} 배치됨 · 방향 {PlacementLayout.DirectionName(p.slot.yaw)} (R) · 폭 {SquadFormation.WidthName(p.slot.Columns)} (F) · 다시 클릭하면 취소";

        // ---------- 부대 방향·폭 ----------

        void RotateFacing() => facing = PlacementLayout.SnapYaw(facing + PlacementLayout.DirectionStep);

        // 놓아 둔 부대의 방향·폭을 바꾼다. 바꾼 모양이 구역을 벗어나거나 다른 배치와 겹치면 그대로 둔다.
        void Reshape(Placement p, float yaw, int cols)
        {
            var slot = Shape(p.slot, yaw, cols);
            string reason = slot.zone == CellZone.None ? "구역을 벗어나요"
                : placements.Exists(o => o != p && layout.Overlaps(o.slot, slot)) ? "다른 배치와 겹쳐요"
                : null;
            if (reason != null)
            {
                Notify($"이 부대는 그렇게 바꾸면 {reason}");
                return;
            }
            p.slot = slot;
            PoseSquad(p);
        }

        // 부대 병사와 방향 화살표를 자리(위치·방향·폭)에 맞춰 놓는다.
        void PoseSquad(Placement p)
        {
            var rot = Quaternion.Euler(0f, p.slot.yaw, 0f);
            var offsets = SquadFormation.Offsets(p.slot.Columns);
            for (int i = 0; i < p.models.Count && i < offsets.Length; i++)
            {
                var w = p.slot.position + rot * offsets[i];
                p.models[i].transform.SetPositionAndRotation(new Vector3(w.x, LowPolyTerrain.Height(w.x, w.z), w.z), rot);
            }
            if (p.arrow != null)
            {
                var c = p.slot.position;
                p.arrow.transform.SetPositionAndRotation(new Vector3(c.x, LowPolyTerrain.Height(c.x, c.z) + ArrowHeight, c.z), rot);
            }
        }

        // 눕힌 삼각형 화살표. 로컬 +z가 앞이다.
        GameObject CreateArrow(Transform parent)
        {
            if (arrowMesh == null)
            {
                arrowMesh = new Mesh { name = "SquadFacingArrow" };
                arrowMesh.SetVertices(new List<Vector3> { new Vector3(-0.22f, 0f, -0.14f), new Vector3(0f, 0f, 0.24f), new Vector3(0.22f, 0f, -0.14f) });
                arrowMesh.SetTriangles(new[] { 0, 1, 2 }, 0);
                arrowMesh.RecalculateNormals();
            }
            var go = new GameObject("FacingArrow");
            if (parent != null) go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = arrowMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = LowPolyMaterials.GetTransparent(0xFFFFFF, 0.85f);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        // ---------- 구조물 재료와 둑 ----------

        // 강 칸에 놓는 재료 블록. 강바닥에서 물 위까지 쌓인 모양.
        GameObject CreateMaterialBlock(PlaceableDef def, PlacementSlot slot)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = $"Material_{def.kind}";
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            float bottom = slot.position.y - 0.05f, top = Mathf.Max(water != null ? water.baseLevel + 0.3f : 0.05f, slot.position.y + 0.2f);
            go.transform.position = new Vector3(slot.position.x, (bottom + top) * 0.5f, slot.position.z);
            float w = layout.cellSize * 0.88f;
            go.transform.localScale = new Vector3(w, top - bottom, w);
            go.GetComponent<MeshRenderer>().sharedMaterial = LowPolyMaterials.Get(def.color);
            return go;
        }

        // 강을 가로질러 끝까지 재료로 채운 열을 찾아 둑으로 만든다. 여러 열이 차 있으면 가장 상류(-x)의 한 줄.
        void RefreshDam()
        {
            int? found = null;
            var columnsWithMaterial = new SortedSet<int>();
            foreach (var p in placements) if (p.IsStructure) columnsWithMaterial.Add(p.slot.key.x);
            foreach (int col in columnsWithMaterial)
            {
                var cells = layout.RiverCellsInColumn(col);
                if (cells.Count == 0) continue;
                bool full = true;
                foreach (var c in cells)
                    if (!placements.Exists(p => p.IsStructure && Placeables.IsDamMaterial(p.def.kind) && p.slot.key == c)) { full = false; break; }
                if (full) { found = col; break; }
            }
            if (found == damColumn) return;

            bool had = damColumn.HasValue;
            if (had) dam.Clear();
            damColumn = found;
            if (found.HasValue)
            {
                dam.damX = layout.ColumnCenterX(found.Value);
                dam.Build(water);
                Notify("둑이 완성됐어요! 전투 중에 Space로 무너뜨릴 수 있어요");
            }
            else if (had)
            {
                Notify("둑이 끊어졌어요. 강을 가로질러 끝까지 이어야 둑이 돼요");
            }
            // 둑이 된 줄의 재료 블록은 둑 모형으로 바꿔 보여 준다.
            foreach (var p in placements)
                if (p.IsStructure)
                    foreach (var m in p.models) if (m != null) m.SetActive(p.slot.key.x != damColumn);
        }

        // ---------- 배치·취소 ----------

        // 배치 가능하면 null, 불가능하면 이유를 돌려준다.
        public string CanPlace(PlaceableDef def, PlacementSlot slot)
        {
            if (placements.Exists(p => layout.Overlaps(p.slot, slot))) return "이미 배치된 자리와 겹쳐요";
            if (def.cost > Remaining) return "군량이 부족해요";
            if (Placeables.IsStructure(def.kind))
                return slot.zone == CellZone.River ? null : "재료는 지금 강 칸(주황)에만 놓을 수 있어요";
            return slot.zone == CellZone.Bank || slot.zone == CellZone.Forest ? null : "여기엔 부대를 둘 수 없어요";
        }

        public bool TryPlace(int defIndex, PlacementSlot slot)
        {
            var def = catalog[defIndex];
            if (CanPlace(def, slot) != null) return false;

            var p = new Placement { def = def, slot = slot };
            if (p.IsStructure)
            {
                p.models.Add(CreateMaterialBlock(def, slot));
            }
            else
            {
                bool archer = def.kind == PlaceableKind.Archer;
                for (int i = 0; i < SquadFormation.Size; i++) p.models.Add(modelFactory(Team.Goguryeo, archer));
                p.arrow = CreateArrow(transform);
                p.arrow.SetActive(Active);
                PoseSquad(p);
            }
            placements.Add(p);
            Spent += def.cost;
            if (p.IsStructure) RefreshDam();
            return true;
        }

        // 월드 위치로 배치한다(기본 배치용). 기본 방향·폭으로 놓는다.
        bool TryPlaceAt(PlaceableKind kind, Vector3 worldPoint) =>
            layout.TrySnap(worldPoint, kind, out var slot) && TryPlace(IndexOf(kind), slot);

        public void Remove(Placement p)
        {
            if (!placements.Remove(p)) return;
            foreach (var go in p.models) if (go != null) Destroy(go);
            if (p.arrow != null) Destroy(p.arrow);
            Spent -= p.def.cost;
            if (p.IsStructure) RefreshDam();
        }

        public void ClearAll()
        {
            foreach (var p in new List<Placement>(placements)) Remove(p);
        }

        // 버튼 한 번으로 시험해 볼 수 있는 기본 배치: 상류 x = -8.25 줄을 흙으로 막고, 강가에 궁병, 숲에 창병.
        public void ApplyDefaultLayout()
        {
            ClearAll();
            int earth = IndexOf(PlaceableKind.Earth);
            foreach (var c in layout.RiverCellsInColumn(layout.ColumnOf(-8.25f)))
                TryPlace(earth, new PlacementSlot { position = OnGround(layout.CellCenter(c)), zone = CellZone.River, key = c, onGrid = true, yaw = PlacementLayout.DefaultYaw });
            foreach (float x in new[] { -1.5f, -0.5f, 0.5f, 1.5f, 2.5f })
                TryPlaceAt(PlaceableKind.Archer, new Vector3(x, 0f, 3.5f));
            foreach (var pos in new[] { new Vector3(7.5f, 0, 5.5f), new Vector3(8.5f, 0, 5.5f), new Vector3(7.5f, 0, 6.5f), new Vector3(8.5f, 0, 6.5f) })
                TryPlaceAt(PlaceableKind.Spearman, pos);
        }

        static Vector3 OnGround(Vector3 p) => new Vector3(p.x, LowPolyTerrain.Height(p.x, p.z), p.z);

        int IndexOf(PlaceableKind kind) => catalog.FindIndex(d => d.kind == kind);

        // ---------- 미리보기 ----------

        void UpdatePreview(PlaceableDef def, PlacementSlot slot, bool visible)
        {
            if (Placeables.IsStructure(def.kind) || !visible)
            {
                HidePreview();
                return;
            }
            if (preview == null || previewIndex != SelectedIndex || previewColumns != slot.Columns)
            {
                if (preview != null) Destroy(preview);
                preview = new GameObject("PlacementPreview");
                foreach (var o in SquadFormation.Offsets(slot.Columns))
                {
                    var m = modelFactory(Team.Goguryeo, def.kind == PlaceableKind.Archer);
                    m.transform.SetParent(preview.transform, false);
                    m.transform.localPosition = o;
                    m.transform.localRotation = Quaternion.identity;
                }
                var arrow = CreateArrow(preview.transform);
                arrow.transform.localPosition = new Vector3(0f, ArrowHeight - 0.08f, 0f);
                previewIndex = SelectedIndex;
                previewColumns = slot.Columns;
            }
            preview.transform.SetPositionAndRotation(slot.position + Vector3.up * 0.08f, Quaternion.Euler(0f, slot.yaw, 0f));
            preview.SetActive(true);
        }

        void HidePreview()
        {
            if (preview != null) preview.SetActive(false);
        }
    }
}
