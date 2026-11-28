using UnityEngine;

namespace SalsuPrototype
{
    // 배치 방식 하나가 정한 자리. 배치 방식이 달라도 배치 규칙과 병사 생성은 이 값만 본다.
    public struct PlacementSlot
    {
        public Vector3 position;   // 자리 가운데. y는 지형 높이
        public float yaw;          // 부대가 바라보는 방향(도). 180 = 적 강가(-z)
        public CellZone zone;
        public Vector2Int key;     // 격자에 놓인 자리의 칸 번호. 격자에 놓지 않으면 쓰지 않는다
        public bool onGrid;        // 혼합 방식에서 격자에 맞춰 놓은 자리(구조물)인지
        public int columns;        // 부대 폭(가로 열 수). 0이면 기본 폭

        public int Columns => columns > 0 ? columns : SquadFormation.DefaultColumns;
    }

    // 부대 진형. 병사 6명을 columns열로 세운다. 로컬 +z가 부대 앞.
    public static class SquadFormation
    {
        public const int Size = 6;
        public const int DefaultColumns = 3;
        public static readonly int[] ColumnOptions = { 3, 6, 2 };   // F로 이 순서대로 바꾼다: 기본 → 넓게 → 좁게

        const float SpacingX = 0.3f, SpacingZ = 0.36f;

        public static Vector3[] Offsets(int columns)
        {
            int rows = Size / columns;
            var result = new Vector3[Size];
            for (int i = 0; i < Size; i++)
            {
                int c = i % columns, r = i / columns;
                result[i] = new Vector3((c - (columns - 1) * 0.5f) * SpacingX, 0f, (r - (rows - 1) * 0.5f) * SpacingZ);
            }
            return result;
        }

        // 부대가 차지하는 직사각형의 반 크기(로컬 x = 폭, 로컬 z = 깊이). 병사 몸 크기만큼 여유를 둔다.
        public static Vector2 HalfExtents(int columns)
        {
            int rows = Size / columns;
            return new Vector2((columns - 1) * SpacingX * 0.5f + 0.2f, (rows - 1) * SpacingZ * 0.5f + 0.15f);
        }

        public static int NextColumns(int columns)
        {
            int i = System.Array.IndexOf(ColumnOptions, columns);
            return ColumnOptions[(i + 1) % ColumnOptions.Length];
        }

        public static string WidthName(int columns) =>
            columns == 6 ? "넓게(6열)" : columns == 2 ? "좁게(2열)" : "기본(3열)";
    }

    // 배치 방식(정사각 격자, 자유 배치, 혼합)의 공통 틀. ROADMAP M0-B 비교용.
    // 마우스가 가리킨 지형 위치를 자리로 바꾸고, 겹침을 판정하고, 구역 표시와 마우스 강조를 그린다.
    public abstract class PlacementLayout : MonoBehaviour
    {
        public const float DefaultYaw = 180f;

        public abstract string DisplayName { get; }

        // 부대 방향을 한 번에 돌리는 각도(도). 정사각 격자는 4방향(90).
        public virtual float DirectionStep => 90f;

        // 부대 폭을 바꿀 수 있는지 (혼합 방식만)
        public virtual bool SupportsWidth => false;

        // 방향을 이 방식이 허용하는 각도로 맞춘다. 0 이상 360 미만.
        public float SnapYaw(float yaw)
        {
            float s = DirectionStep;
            return Mathf.Repeat(Mathf.Round(yaw / s) * s, 360f);
        }

        // 화면 안내용 방향 이름. 월드 규약: 강과 적은 -z(180), 하류는 +x(90), 상류는 -x(270).
        public static string DirectionName(float yaw)
        {
            switch (Mathf.RoundToInt(Mathf.Repeat(yaw, 360f)))
            {
                case 180: return "강 쪽";
                case 90: return "하류 쪽";
                case 270: return "상류 쪽";
                case 0: return "뒤쪽";
            }
            // 비스듬한 방향(45·135도 등): 앞뒤 성분과 좌우 성분을 합쳐 부른다.
            float rad = yaw * Mathf.Deg2Rad;
            string frontBack = Mathf.Cos(rad) < 0f ? "강 쪽" : "뒤쪽";
            string side = Mathf.Sin(rad) > 0f ? "하류" : "상류";
            return $"{frontBack}·{side} 비스듬히";
        }

        protected PlacementZoneMap Zones { get; private set; }

        public void Build(PlacementZoneMap zones)
        {
            Zones = zones;
            OnBuild();
        }

        protected abstract void OnBuild();

        // 지형 위의 점을 kind 항목을 놓을 자리로 바꾼다. 이 방식의 배치 범위 밖이면 false.
        // 방향과 폭은 기본값으로 채운다. 바꾼 뒤에는 Evaluate로 구역을 다시 잰다.
        public abstract bool TrySnap(Vector3 worldPoint, PlaceableKind kind, out PlacementSlot slot);

        // 방향·폭을 바꾼 자리의 구역을 다시 잰다. 자리 모양이 방향·폭에 따라 달라지는 방식만 고친다.
        public virtual PlacementSlot Evaluate(PlacementSlot slot) => slot;

        // 둑 자리. 기본 배치와 배치 방식 전환 때 둑을 다시 놓는 데 쓴다.
        public bool TrySnapDam(out PlacementSlot slot) =>
            TrySnap(Zones.DamPoint, PlaceableKind.Dam, out slot) && slot.zone == CellZone.DamSlot;

        // 두 자리가 겹치는지. 겹치면 새로 놓을 수 없다.
        public abstract bool Overlaps(PlacementSlot a, PlacementSlot b);

        // 이미 놓인 자리를 클릭했는지(취소용).
        public abstract bool Hit(PlacementSlot placed, Vector3 worldPoint);

        public abstract void ShowHover(PlacementSlot? slot, bool ok);

        // 구역 표시(반투명 칸)를 켜고 끈다. 끌 때는 마우스 강조도 끈다.
        public abstract void SetVisible(bool visible);

        // 자리를 지형 위에 덮어 그릴 높이. 둑 자리는 물 위로 보이도록 최소 높이를 둔다.
        protected static float DrapeY(float x, float z, CellZone zone)
        {
            float h = LowPolyTerrain.Height(x, z);
            if (zone == CellZone.DamSlot) h = Mathf.Max(h, -0.15f);
            return h + 0.05f;
        }
    }
}
