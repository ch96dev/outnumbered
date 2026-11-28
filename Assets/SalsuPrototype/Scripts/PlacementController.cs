using System;
using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    public enum PlaceableKind { Archer, Spearman, Dam }

    // 배치할 수 있는 항목 정의. 나중에 ScriptableObject로 옮기기 쉽도록 데이터만 둔다.
    [Serializable]
    public class PlaceableDef
    {
        public string displayName;
        public PlaceableKind kind;
        public int cost;

        public PlaceableDef(string name, PlaceableKind kind, int cost)
        {
            displayName = name;
            this.kind = kind;
            this.cost = cost;
        }
    }

    // 배치된 자리 하나. 궁병·창병은 한 자리에 한 부대(병사 6명)가 들어간다.
    public class Placement
    {
        public PlaceableDef def;
        public PlacementSlot slot;
        public readonly List<GameObject> models = new List<GameObject>();
        public GameObject arrow;   // 준비 단계에서 부대 방향을 보여 주는 화살표
        public CellZone Zone => slot.zone;
        public bool IsAmbush => def.kind == PlaceableKind.Spearman && slot.zone == CellZone.Forest;
    }

    // 준비 단계의 배치 입력과 규칙. 자리 계산은 지금 고른 배치 방식(PlacementLayout)에 맡긴다.
    // - 숫자키 1~3 또는 UI 버튼으로 항목 선택
    // - 좌클릭: 배치 / 이미 배치된 자리를 다시 좌클릭: 취소(군량 환불)
    // - R: 다음에 놓을 부대의 방향 돌리기. 놓아 둔 부대 위에서 누르면 그 부대를 돌린다
    // - F: 부대 폭 바꾸기 (폭을 지원하는 배치 방식만). 놓아 둔 부대 위에서 누르면 그 부대를 바꾼다
    // - Tab: 배치 방식 바꾸기 (ROADMAP M0-B 비교용). 놓아 둔 배치는 새 방식의 가장 가까운 자리로 옮긴다
    // - 마우스 아래 자리는 흰색(가능) 또는 빨간색(불가)으로 표시되고, 부대 미리보기가 따라다닌다
    public class PlacementController : MonoBehaviour
    {
        public int budget = 300;
        public List<PlaceableDef> catalog = new List<PlaceableDef>
        {
            new PlaceableDef("궁병", PlaceableKind.Archer, 20),
            new PlaceableDef("창병", PlaceableKind.Spearman, 15),
            new PlaceableDef("둑 쌓기", PlaceableKind.Dam, 50),
        };

        public int SelectedIndex { get; private set; }
        public int Spent { get; private set; }
        public int Remaining => budget - Spent;
        // 마우스 아래 자리 설명. 배치 방식을 바꾼 직후 등에는 잠깐 그 안내를 대신 보여 준다.
        public string Hint => Time.unscaledTime < noticeUntil ? notice : hint;
        public bool Active { get; private set; }
        public IEnumerable<Placement> Placements => placements;
        public PlacementLayout Layout => layouts[layoutIndex];
        public int LayoutIndex => layoutIndex;
        public int LayoutCount => layouts.Count;
        public bool HasDam => placements.Exists(p => p.def.kind == PlaceableKind.Dam);

        readonly List<Placement> placements = new List<Placement>();
        List<PlacementLayout> layouts;
        int layoutIndex;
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

        // 방향 화살표: 부대 가운데 위에 눕혀 띄운다. 바닥에 두면 카메라 쪽에서 병사에 가려진다.
        const float ArrowHeight = 1.15f;
        Mesh arrowMesh;

        GameObject preview;
        int previewIndex = -1;
        int previewColumns = -1;

        public void Init(List<PlacementLayout> layoutOptions, Dam d, RiverWater w, Collider terrain, Func<Team, bool, GameObject> factory, Func<Vector2, bool> overUI)
        {
            layouts = layoutOptions;
            terrainCollider = terrain;
            dam = d;
            water = w;
            modelFactory = factory;
            pointerOverUI = overUI;
            layoutIndex = 0;
            foreach (var l in layouts) l.SetVisible(false);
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
            Layout.SetVisible(active);
            foreach (var p in placements) if (p.arrow != null) p.arrow.SetActive(active);
            if (!active) HidePreview();
        }

        void Notify(string message)
        {
            notice = message;
            noticeUntil = Time.unscaledTime + 3f;
        }

        // 배치 방식을 바꾼다. 놓아 둔 항목은 새 방식의 자리로 다시 놓아 보고, 못 놓으면 빼고 군량을 돌려준다.
        public void SetLayout(int index)
        {
            if (index < 0 || index >= layouts.Count || index == layoutIndex) return;

            var previous = new List<(int defIndex, Vector3 position, float yaw, int columns)>();
            foreach (var p in placements) previous.Add((catalog.IndexOf(p.def), p.slot.position, p.slot.yaw, p.slot.Columns));
            ClearAll();

            Layout.SetVisible(false);
            layoutIndex = index;
            Layout.SetVisible(Active);

            int dropped = 0;
            facing = Layout.SnapYaw(facing);
            if (!Layout.SupportsWidth) columns = SquadFormation.DefaultColumns;
            foreach (var (defIndex, position, yaw, cols) in previous)
            {
                var kind = catalog[defIndex].kind;
                bool ok = kind == PlaceableKind.Dam
                    ? Layout.TrySnapDam(out var slot)
                    : Layout.TrySnap(position, kind, out slot);
                if (ok && kind != PlaceableKind.Dam) slot = Shape(slot, yaw, cols);
                if (!ok || !TryPlace(defIndex, slot)) dropped++;
            }
            Notify(dropped > 0
                ? $"배치 방식: {Layout.DisplayName}. 새 자리에 놓을 수 없는 {dropped}개는 빼고 군량을 돌려줬어요"
                : $"배치 방식: {Layout.DisplayName}");
        }

        public void CycleLayout() => SetLayout((layoutIndex + 1) % layouts.Count);

        // 자리에 방향·폭을 넣고 구역을 다시 잰다. 폭은 지원하는 방식에서만 쓴다.
        PlacementSlot Shape(PlacementSlot slot, float yaw, int cols)
        {
            slot.yaw = Layout.SnapYaw(yaw);
            slot.columns = Layout.SupportsWidth ? cols : 0;
            return Layout.Evaluate(slot);
        }

        void Update()
        {
            if (!Active) return;

            if (InputCompat.KeyDown(KeyCode.Alpha1)) Select(0);
            if (InputCompat.KeyDown(KeyCode.Alpha2)) Select(1);
            if (InputCompat.KeyDown(KeyCode.Alpha3)) Select(2);
            if (InputCompat.KeyDown(KeyCode.Tab)) CycleLayout();
            bool rotate = InputCompat.KeyDown(KeyCode.R);
            bool widen = InputCompat.KeyDown(KeyCode.F) && Layout.SupportsWidth;

            var def = catalog[SelectedIndex];
            var mouse = InputCompat.MousePosition;
            bool overUI = pointerOverUI != null && pointerOverUI(mouse);
            var cam = Camera.main;
            if (cam == null) return;
            // 지형 콜라이더에만 쏴서 병사나 둑 블록에 가려지지 않게 한다.
            if (overUI || !terrainCollider.Raycast(cam.ScreenPointToRay(mouse), out var hit, 200f) || !Layout.TrySnap(hit.point, def.kind, out var slot))
            {
                if (rotate) RotateFacing();
                if (widen) columns = SquadFormation.NextColumns(columns);
                Layout.ShowHover(null, false);
                HidePreview();
                if (!overUI) hint = "";
                return;
            }

            var placed = FindAt(hit.point);
            bool placedSquad = placed != null && placed.def.kind != PlaceableKind.Dam;
            if (rotate)
            {
                if (placedSquad) Reshape(placed, placed.slot.yaw + Layout.DirectionStep, placed.slot.Columns);
                else RotateFacing();
            }
            if (widen)
            {
                if (placedSquad) Reshape(placed, placed.slot.yaw, SquadFormation.NextColumns(placed.slot.Columns));
                else columns = SquadFormation.NextColumns(columns);
            }
            if (def.kind != PlaceableKind.Dam) slot = Shape(slot, facing, columns);
            string reason = placed != null ? null : CanPlace(def, slot);

            Layout.ShowHover(placed != null ? placed.slot : slot, placed != null || reason == null);
            hint = placed != null ? PlacedHint(placed) : (reason ?? ZoneHint(def, slot));
            UpdatePreview(def, slot, placed == null && reason == null);

            if (InputCompat.LeftClickDown)
            {
                if (placed != null) Remove(placed);
                else TryPlace(SelectedIndex, slot);
            }
        }

        Placement FindAt(Vector3 worldPoint) => placements.Find(p => Layout.Hit(p.slot, worldPoint));

        string ZoneHint(PlaceableDef def, PlacementSlot slot)
        {
            if (def.kind == PlaceableKind.Spearman && slot.zone == CellZone.Forest) return "숲에 둔 창병은 복병이 돼요. 물이 쏟아지면 돌격합니다";
            if (def.kind == PlaceableKind.Dam) return "둑을 쌓아 두면 전투 중에 무너뜨릴 수 있어요";
            return $"{def.displayName} 배치 가능 · 군량 {def.cost} · 방향 {PlacementLayout.DirectionName(slot.yaw)} (R){WidthHint(slot)}";
        }

        string PlacedHint(Placement p) => p.def.kind == PlaceableKind.Dam
            ? $"{p.def.displayName} 배치됨 · 다시 클릭하면 취소돼요"
            : $"{p.def.displayName} 배치됨 · 방향 {PlacementLayout.DirectionName(p.slot.yaw)} (R){WidthHint(p.slot)} · 다시 클릭하면 취소돼요";

        string WidthHint(PlacementSlot slot) =>
            Layout.SupportsWidth ? $" · 폭 {SquadFormation.WidthName(slot.Columns)} (F)" : "";

        // ---------- 부대 방향·폭 ----------

        void RotateFacing() => facing = Layout.SnapYaw(facing + Layout.DirectionStep);

        // 놓아 둔 부대의 방향·폭을 바꾼다. 바꾼 모양이 구역을 벗어나거나 다른 배치와 겹치면 그대로 둔다.
        void Reshape(Placement p, float yaw, int cols)
        {
            var slot = Shape(p.slot, yaw, cols);
            string reason = slot.zone == CellZone.None ? "구역을 벗어나요"
                : placements.Exists(o => o != p && Layout.Overlaps(o.slot, slot)) ? "다른 배치와 겹쳐요"
                : null;
            if (reason != null)
            {
                Notify($"이 부대는 그렇게 바꾸면 {reason}");
                return;
            }
            p.slot = slot;
            if (p.models.Count != SquadFormation.Size) return;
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

        // 배치 가능하면 null, 불가능하면 이유를 돌려준다.
        public string CanPlace(PlaceableDef def, PlacementSlot slot)
        {
            if (placements.Exists(p => Layout.Overlaps(p.slot, slot))) return "이미 배치된 자리와 겹쳐요";
            if (def.cost > Remaining) return "군량이 부족해요";

            switch (def.kind)
            {
                case PlaceableKind.Dam:
                    if (HasDam) return "둑은 하나만 쌓을 수 있어요";
                    if (slot.zone != CellZone.DamSlot) return "둑은 상류의 주황색 자리에만 쌓을 수 있어요";
                    return null;
                default:
                    if (slot.zone == CellZone.DamSlot) return "둑 자리에는 병사를 둘 수 없어요";
                    if (slot.zone == CellZone.None) return "여기엔 배치할 수 없어요";
                    return null;
            }
        }

        public bool TryPlace(int defIndex, PlacementSlot slot)
        {
            var def = catalog[defIndex];
            if (CanPlace(def, slot) != null) return false;

            var p = new Placement { def = def, slot = slot };
            if (def.kind == PlaceableKind.Dam)
            {
                dam.Build(water);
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
            return true;
        }

        // 월드 위치로 배치한다(기본 배치용). 지금 배치 방식의 가장 가까운 자리에 기본 방향·폭으로 놓인다.
        bool TryPlaceAt(PlaceableKind kind, Vector3 worldPoint) =>
            Layout.TrySnap(worldPoint, kind, out var slot) && TryPlace(IndexOf(kind), slot);

        public void Remove(Placement p)
        {
            if (!placements.Remove(p)) return;
            if (p.def.kind == PlaceableKind.Dam) dam.Clear();
            foreach (var go in p.models) if (go != null) Destroy(go);
            if (p.arrow != null) Destroy(p.arrow);
            Spent -= p.def.cost;
        }

        public void ClearAll()
        {
            foreach (var p in new List<Placement>(placements)) Remove(p);
        }

        // 버튼 한 번으로 시험해 볼 수 있는 기본 배치
        public void ApplyDefaultLayout()
        {
            ClearAll();
            if (Layout.TrySnapDam(out var damSlot)) TryPlace(IndexOf(PlaceableKind.Dam), damSlot);
            foreach (float x in new[] { -1.5f, -0.5f, 0.5f, 1.5f, 2.5f })
                TryPlaceAt(PlaceableKind.Archer, new Vector3(x, 0f, 3.5f));
            foreach (var pos in new[] { new Vector3(7.5f, 0, 5.5f), new Vector3(8.5f, 0, 5.5f), new Vector3(7.5f, 0, 6.5f), new Vector3(8.5f, 0, 6.5f) })
                TryPlaceAt(PlaceableKind.Spearman, pos);
        }

        int IndexOf(PlaceableKind kind) => catalog.FindIndex(d => d.kind == kind);

        // ---------- 미리보기 ----------

        void UpdatePreview(PlaceableDef def, PlacementSlot slot, bool visible)
        {
            if (def.kind == PlaceableKind.Dam || !visible)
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
