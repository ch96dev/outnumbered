using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 강가 궁병이 강을 건너는 적에게 포물선으로 화살을 쏘는 연출.
    // 화살은 미리 만들어 둔 풀(pool)을 재사용한다. 피해 계산은 아직 없다.
    public class ArcherVolley : MonoBehaviour
    {
        public int arrowCount = 12;
        public float flightTime = 1.4f;
        public float arcHeight = 1.6f;

        readonly List<Squad> archers = new List<Squad>();
        readonly List<Squad> targets = new List<Squad>();
        Arrow[] arrows;
        bool active = true;

        class Arrow
        {
            public Transform tr;
            public Vector3 from, to;
            public float t;
        }

        public void Setup(IEnumerable<Squad> archerSquads, IEnumerable<Squad> targetSquads)
        {
            archers.Clear(); archers.AddRange(archerSquads);
            targets.Clear(); targets.AddRange(targetSquads);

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

        void Retarget(Arrow a)
        {
            targets.RemoveAll(s => s == null || s.state != SquadState.Wading);
            if (archers.Count == 0 || targets.Count == 0)
            {
                a.tr.gameObject.SetActive(false);
                return;
            }
            var shooter = RandomMember(archers[Random.Range(0, archers.Count)]);
            var target = RandomMember(targets[Random.Range(0, targets.Count)]);
            a.from = shooter + Vector3.up * 0.55f;
            a.to = target + Vector3.up * 0.4f;
            a.tr.gameObject.SetActive(true);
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
