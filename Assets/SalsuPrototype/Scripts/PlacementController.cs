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

    // 배치된 한 칸. 궁병·창병은 한 칸에 한 부대(병사 6명)가 들어간다.
    public class Placement
    {
        public PlaceableDef def;
        public Vector2Int cell;
        public CellZone zone;
        public readonly List<GameObject> models = new List<GameObject>();
        public bool IsAmbush => def.kind == PlaceableKind.Spearman && zone == CellZone.Forest;
    }

    // 준비 단계의 배치 입력과 규칙.
    // - 숫자키 1~3 또는 UI 버튼으로 항목 선택
    // - 좌클릭: 배치 / 이미 배치된 칸을 다시 좌클릭: 취소(군량 환불)
    // - 마우스 아래 칸은 흰색(가능) 또는 빨간색(불가)으로 표시되고, 부대 미리보기가 따라다닌다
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
        public string Hint { get; private set; } = "";
        public bool Active { get; private set; }
        public IEnumerable<Placement> Placements => placements.Values;
        public bool HasDam
        {
            get
            {
                foreach (var p in placements.Values) if (p.def.kind == PlaceableKind.Dam) return true;
                return false;
            }
        }

        public static readonly Vector3[] SquadOffsets =
        {
            new Vector3(-0.3f, 0f, -0.18f), new Vector3(0f, 0f, -0.18f), new Vector3(0.3f, 0f, -0.18f),
            new Vector3(-0.3f, 0f, 0.18f), new Vector3(0f, 0f, 0.18f), new Vector3(0.3f, 0f, 0.18f),
        };

        readonly Dictionary<Vector2Int, Placement> placements = new Dictionary<Vector2Int, Placement>();
        PlacementGrid grid;
        Dam dam;
        RiverWater water;
        Func<Team, bool, GameObject> modelFactory;
        Func<Vector2, bool> pointerOverUI;
        Collider terrainCollider;

        GameObject preview;
        int previewIndex = -1;

        public void Init(PlacementGrid g, Dam d, RiverWater w, Collider terrain, Func<Team, bool, GameObject> factory, Func<Vector2, bool> overUI)
        {
            grid = g;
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
            grid.SetVisible(active);
            if (!active && preview != null) preview.SetActive(false);
        }

        void Update()
        {
            if (!Active) return;

            if (InputCompat.KeyDown(KeyCode.Alpha1)) Select(0);
            if (InputCompat.KeyDown(KeyCode.Alpha2)) Select(1);
            if (InputCompat.KeyDown(KeyCode.Alpha3)) Select(2);

            var mouse = InputCompat.MousePosition;
            if (pointerOverUI != null && pointerOverUI(mouse))
            {
                grid.ShowHover(null, false);
                HidePreview();
                return;
            }

            var cam = Camera.main;
            if (cam == null) return;
            // 지형 콜라이더에만 쏴서 병사나 둑 블록에 가려지지 않게 한다.
            if (!terrainCollider.Raycast(cam.ScreenPointToRay(mouse), out var hit, 200f))
            {
                grid.ShowHover(null, false);
                HidePreview();
                Hint = "";
                return;
            }

            var cell = grid.WorldToCell(hit.point);
            var def = catalog[SelectedIndex];
            bool occupied = placements.ContainsKey(cell);
            string reason = occupied ? null : CanPlace(def, cell);

            grid.ShowHover(cell, occupied || reason == null);
            Hint = occupied ? $"{placements[cell].def.displayName} 배치됨 · 다시 클릭하면 취소돼요" : (reason ?? ZoneHint(def, cell));
            UpdatePreview(def, cell, !occupied && reason == null);

            if (InputCompat.LeftClickDown)
            {
                if (occupied) Remove(cell);
                else TryPlace(SelectedIndex, cell);
            }
        }

        string ZoneHint(PlaceableDef def, Vector2Int cell)
        {
            var zone = grid.Zone(cell);
            if (def.kind == PlaceableKind.Spearman && zone == CellZone.Forest) return "숲에 둔 창병은 복병이 돼요. 물이 쏟아지면 돌격합니다";
            if (def.kind == PlaceableKind.Dam) return "둑을 쌓아 두면 전투 중에 무너뜨릴 수 있어요";
            return $"{def.displayName} 배치 가능 · 군량 {def.cost}";
        }

        // 배치 가능하면 null, 불가능하면 이유를 돌려준다.
        public string CanPlace(PlaceableDef def, Vector2Int cell)
        {
            if (!grid.InBounds(cell)) return "격자 밖이에요";
            if (placements.ContainsKey(cell)) return "이미 배치된 칸이에요";
            if (def.cost > Remaining) return "군량이 부족해요";

            var zone = grid.Zone(cell);
            switch (def.kind)
            {
                case PlaceableKind.Dam:
                    if (HasDam) return "둑은 하나만 쌓을 수 있어요";
                    if (zone != CellZone.DamSlot) return "둑은 상류의 주황색 칸에만 쌓을 수 있어요";
                    return null;
                default:
                    if (zone == CellZone.DamSlot) return "둑 자리에는 병사를 둘 수 없어요";
                    if (zone == CellZone.None) return "여기엔 배치할 수 없어요";
                    return null;
            }
        }

        public bool TryPlace(int defIndex, Vector2Int cell)
        {
            var def = catalog[defIndex];
            if (CanPlace(def, cell) != null) return false;

            var p = new Placement { def = def, cell = cell, zone = grid.Zone(cell) };
            if (def.kind == PlaceableKind.Dam)
            {
                dam.Build(water);
            }
            else
            {
                bool archer = def.kind == PlaceableKind.Archer;
                foreach (var go in SpawnSquadModels(cell, archer)) p.models.Add(go);
            }
            placements[cell] = p;
            Spent += def.cost;
            return true;
        }

        public void Remove(Vector2Int cell)
        {
            if (!placements.TryGetValue(cell, out var p)) return;
            if (p.def.kind == PlaceableKind.Dam) dam.Clear();
            foreach (var go in p.models) if (go != null) Destroy(go);
            placements.Remove(cell);
            Spent -= p.def.cost;
        }

        public void ClearAll()
        {
            foreach (var cell in new List<Vector2Int>(placements.Keys)) Remove(cell);
        }

        // 버튼 한 번으로 시험해 볼 수 있는 기본 배치
        public void ApplyDefaultLayout()
        {
            ClearAll();
            TryPlace(IndexOf(PlaceableKind.Dam), grid.DamCell);
            foreach (float x in new[] { -1.5f, -0.5f, 0.5f, 1.5f, 2.5f })
                TryPlace(IndexOf(PlaceableKind.Archer), grid.WorldToCell(new Vector3(x, 0f, 3.5f)));
            foreach (var pos in new[] { new Vector3(7.5f, 0, 5.5f), new Vector3(8.5f, 0, 5.5f), new Vector3(7.5f, 0, 6.5f), new Vector3(8.5f, 0, 6.5f) })
                TryPlace(IndexOf(PlaceableKind.Spearman), grid.WorldToCell(pos));
        }

        int IndexOf(PlaceableKind kind) => catalog.FindIndex(d => d.kind == kind);

        List<GameObject> SpawnSquadModels(Vector2Int cell, bool archer)
        {
            var list = new List<GameObject>();
            var center = grid.CellCenter(cell);
            foreach (var o in SquadOffsets)
            {
                var go = modelFactory(Team.Goguryeo, archer);
                float x = center.x + o.x, z = center.z + o.z;
                go.transform.position = new Vector3(x, LowPolyTerrain.Height(x, z), z);
                go.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                list.Add(go);
            }
            return list;
        }

        // ---------- 미리보기 ----------

        void UpdatePreview(PlaceableDef def, Vector2Int cell, bool visible)
        {
            if (def.kind == PlaceableKind.Dam || !visible)
            {
                HidePreview();
                return;
            }
            if (preview == null || previewIndex != SelectedIndex)
            {
                if (preview != null) Destroy(preview);
                preview = new GameObject("PlacementPreview");
                foreach (var o in SquadOffsets)
                {
                    var m = modelFactory(Team.Goguryeo, def.kind == PlaceableKind.Archer);
                    m.transform.SetParent(preview.transform, false);
                    m.transform.localPosition = o;
                    m.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                }
                previewIndex = SelectedIndex;
            }
            preview.transform.position = grid.CellCenter(cell) + Vector3.up * 0.08f;
            preview.SetActive(true);
        }

        void HidePreview()
        {
            if (preview != null) preview.SetActive(false);
        }
    }
}
