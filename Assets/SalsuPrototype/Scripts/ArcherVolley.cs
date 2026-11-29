using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 궁병 부대가 사거리 안의 가장 가까운 적 부대에 포물선으로 화살을 쏘는 연출.
    // 화살은 미리 만들어 둔 풀(pool)을 재사용한다. 피해 계산은 아직 없다.
    public class ArcherVolley : MonoBehaviour
    {
        public int arrowCount = 12;
        public float flightTime = 1.4f;
        public float arcHeight = 1.6f;

        readonly List<Squad> archers = new List<Squad>();
        Arrow[] arrows;
        bool active = true;

        class Arrow
        {
            public Transform tr;
            public Vector3 from, to;
            public float t;
        }

        public void Setup(IEnumerable<Squad> archerSquads)
        {
            archers.Clear(); archers.AddRange(archerSquads);

            arrows = new Arrow[arrowCount];
            for (int i = 0; i < arrowCount; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(go.GetComponent<Collider>());
                go.name = "Arrow";
                go.transform.SetParent(transform, false);
                go.transform.localScale = new Vector3(0.025f, 0.025f, 0.4f);
                go.GetComponent<MeshRenderer>().sharedMaterial = LowPolyMaterials.Get(0x412402);
                arrows[i] = new Arrow { tr = go.transform, t = Random.value };
                Retarget(arrows[i]);
            }
        }

        public void Stop()
        {
            active = false;
            if (arrows == null) return;
            foreach (var a in arrows) a.tr.gameObject.SetActive(false);
        }

        // 아무 궁병 부대나 골라, 그 부대의 사거리(UnitStats.range) 안에서 가장 가까운 적 부대에 쏜다.
        // 적 찾기는 공간 해싱(SquadSpatialIndex)으로 한다. 사거리 안에 적이 없는 궁병은 건너뛴다.
        void Retarget(Arrow a)
        {
            archers.RemoveAll(s => s == null || !s.IsAlive);
            int start = archers.Count > 0 ? Random.Range(0, archers.Count) : 0;
            for (int k = 0; k < archers.Count; k++)
            {
                var archer = archers[(start + k) % archers.Count];
                var target = SquadSpatialIndex.NearestEnemy(archer, archer.stats.range);
                if (target == null) continue;
                a.from = RandomMember(archer) + Vector3.up * 0.55f;
                a.to = RandomMember(target) + Vector3.up * 0.4f;
                a.tr.gameObject.SetActive(true);
                return;
            }
            a.tr.gameObject.SetActive(false);
        }

        // 부대의 병사 모델 중 하나의 위치 (모델이 없으면 부대 가운데).
        static Vector3 RandomMember(Squad s)
        {
            var alive = s.members.FindAll(m => m != null);
            return alive.Count > 0 ? alive[Random.Range(0, alive.Count)].transform.position : s.position;
        }

        Vector3 Eval(Arrow a, float t)
        {
            var p = Vector3.Lerp(a.from, a.to, t);
            p.y += Mathf.Sin(t * Mathf.PI) * arcHeight;
            return p;
        }

        void Update()
        {
            if (!active || arrows == null) return;
            foreach (var a in arrows)
            {
                a.t += Time.deltaTime / flightTime;
                if (a.t >= 1f)
                {
                    a.t = 0f;
                    Retarget(a);
                }
                if (!a.tr.gameObject.activeSelf) continue;
                var pos = Eval(a, a.t);
                var next = Eval(a, Mathf.Min(a.t + 0.03f, 1f));
                a.tr.position = pos;
                if ((next - pos).sqrMagnitude > 1e-6f) a.tr.rotation = Quaternion.LookRotation(next - pos);
            }
        }
    }
}
