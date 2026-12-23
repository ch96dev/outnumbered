using UnityEngine;

namespace SalsuPrototype
{
    // 부대 머리 위에 뜨는 체력바 (GDD [제안]). 다친 부대만 보여 주고, 전멸하거나 휩쓸리면 숨긴다.
    // 카메라를 똑바로 바라보도록 카메라(RtsCamera)가 움직인 뒤에 돌린다.
    [DefaultExecutionOrder(100)]
    public class SquadHealthBar : MonoBehaviour
    {
        const float Width = 1f, Thickness = 0.13f, Border = 0.03f;
        const float HeightAbove = 1.35f;   // 부대 가운데 땅에서 막대까지 (병사 머리보다 위)
        const uint AllyColor = 0x4CD07A, EnemyColor = 0xF0503A, BackColor = 0x1E1E1E;

        static Mesh quad;   // 왼쪽 끝이 원점인 1×1 사각형. x로 늘이면 왼쪽부터 찬다
        Squad squad;
        GameObject bar;
        Transform fill;
        Camera cam;

        public static void Attach(Squad squad)
        {
            var hb = squad.gameObject.AddComponent<SquadHealthBar>();
            hb.squad = squad;
            hb.bar = new GameObject("HealthBar");
            hb.bar.transform.SetParent(squad.transform, false);
            var back = CreateQuad(hb.bar.transform, "Back", BackColor);
            back.localPosition = new Vector3(-Width * 0.5f - Border, 0f, 0.01f);
            back.localScale = new Vector3(Width + Border * 2f, Thickness + Border * 2f, 1f);
            hb.fill = CreateQuad(hb.bar.transform, "Fill", squad.team == Team.Goguryeo ? AllyColor : EnemyColor);
            hb.fill.localPosition = new Vector3(-Width * 0.5f, 0f, 0f);
            hb.bar.SetActive(false);
        }

        void LateUpdate()
        {
            float ratio = Mathf.Clamp01(squad.health / squad.stats.maxHealth);
            bool show = squad.IsAlive && ratio < 1f;
            if (bar.activeSelf != show) bar.SetActive(show);
            if (!show) return;

            if (cam == null) cam = Camera.main;
            if (cam == null) return;
            var p = squad.position;
            float y = Mathf.Max(LowPolyTerrain.Height(p.x, p.z), squad.floorY) + HeightAbove;
            bar.transform.SetPositionAndRotation(new Vector3(p.x, y, p.z), cam.transform.rotation);
            fill.localScale = new Vector3(Width * ratio, Thickness, 1f);
        }

        static Transform CreateQuad(Transform parent, string name, uint color)
        {
            if (quad == null)
            {
                quad = new Mesh { name = "HealthBarQuad" };
                quad.vertices = new[] { new Vector3(0, -0.5f, 0), new Vector3(0, 0.5f, 0), new Vector3(1, 0.5f, 0), new Vector3(1, -0.5f, 0) };
                quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                quad.RecalculateNormals();
                quad.RecalculateBounds();
            }
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = quad;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = LowPolyMaterials.GetUnlit(color);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }
    }
}
