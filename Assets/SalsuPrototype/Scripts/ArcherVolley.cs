using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 궁병 부대의 일제 사격. 부대가 공격 주기마다 Fire를 부르면 화살 몇 발을 포물선으로 날리고,
    // 피해를 싣는 화살 한 발이 떨어질 때 대상 부대에 한 번 맞힌다 (Squad.TakeHit).
    // 대상 선택·공격 주기는 부대 상태 머신(Squad)이 정하고, 여기서는 날아가는 시간과 모양만 맡는다.
    // 화살 오브젝트는 풀(pool)로 재사용한다.
    public class ArcherVolley : MonoBehaviour
    {
        public int arrowsPerVolley = 3;      // 한 번 쏠 때 날리는 화살 모델 수 (연출)
        public float flightTime = 1.2f;      // 화살이 떨어지기까지 (초). 이 사이에 대상이 죽거나 휩쓸리면 피해는 없다
        public float spreadDelay = 0.15f;    // 한 일제 사격 안에서 화살마다 늦게 쏘는 최대 시간 (초)
        public float arcHeight = 1.6f;

        class Arrow
        {
            public Transform tr;
            public Vector3 from, to;
            public float t;               // 0~1 진행. 음수면 아직 쏘기 전(지연)
            public Squad attacker, target;
            public UnitStats weapon;      // 쏠 때의 능력치. 그사이 활을 놓고 돌격해도 화살 피해는 그대로다
            public bool carriesHit;       // 이 화살이 떨어질 때 피해를 준다 (일제 사격마다 한 발)
            public bool busy;
        }

        readonly List<Arrow> arrows = new List<Arrow>();

        // 궁병 부대가 공격 주기마다 부른다 (Squad.OnRangedAttack).
        public void Fire(Squad attacker, Squad target)
        {
            for (int i = 0; i < arrowsPerVolley; i++)
            {
                var a = Take();
                a.attacker = attacker;
                a.target = target;
                a.weapon = attacker.stats;
                a.carriesHit = i == 0;
                a.from = RandomMember(attacker) + Vector3.up * 0.55f;
                a.to = RandomMember(target) + Vector3.up * 0.4f;
                a.t = i == 0 ? 0f : -Random.value * spreadDelay / flightTime;
                a.busy = true;
                a.tr.gameObject.SetActive(a.t >= 0f);
            }
        }

        Arrow Take()
        {
            foreach (var a in arrows) if (!a.busy) return a;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.name = "Arrow";
            go.transform.SetParent(transform, false);
            go.transform.localScale = new Vector3(0.025f, 0.025f, 0.4f);
            go.GetComponent<MeshRenderer>().sharedMaterial = LowPolyMaterials.Get(0x412402);
            var arrow = new Arrow { tr = go.transform };
            arrows.Add(arrow);
            return arrow;
        }

        // 부대의 병사 모델 중 하나의 위치 (모델이 없으면 부대 가운데).
        static Vector3 RandomMember(Squad s)
        {
            int count = 0;
            foreach (var m in s.members) if (m != null) count++;
            if (count == 0) return s.position;
            int pick = Random.Range(0, count);
            foreach (var m in s.members)
                if (m != null && pick-- == 0) return m.transform.position;
            return s.position;
        }

        Vector3 Eval(Arrow a, float t)
        {
            var p = Vector3.Lerp(a.from, a.to, t);
            p.y += Mathf.Sin(t * Mathf.PI) * arcHeight;
            return p;
        }

        void Update()
        {
            foreach (var a in arrows)
            {
                if (!a.busy) continue;
                a.t += Time.deltaTime / flightTime;
                if (a.t < 0f) continue;
                if (!a.tr.gameObject.activeSelf) a.tr.gameObject.SetActive(true);
                if (a.t >= 1f)
                {
                    // 떨어졌다. 쏜 부대가 그사이 죽었어도 이미 쏜 화살은 맞는다. 대상이 끝났으면(전멸·휩쓸림) 피해 없음.
                    if (a.carriesHit && a.attacker != null && a.target != null && a.target.IsAlive) a.target.TakeHit(a.attacker, a.weapon);
                    a.busy = false;
                    a.attacker = a.target = null;
                    a.tr.gameObject.SetActive(false);
                    continue;
                }
                var pos = Eval(a, a.t);
                var next = Eval(a, Mathf.Min(a.t + 0.03f, 1f));
                a.tr.position = pos;
                if ((next - pos).sqrMagnitude > 1e-6f) a.tr.rotation = Quaternion.LookRotation(next - pos);
            }
        }
    }
}
