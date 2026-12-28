using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 궁병 돌격: 궁병이 모두 활을 놓고 가장 가까운 적에게 달려들어 근접전을 한다. 한 번만 쓸 수 있고, 다시 활을 들지 않는다.
    // 진흙에 빠져 약해진 적을 칠 때 유리하고, 너무 일찍 쓰면 손해다 (GDD [확정] 아쟁쿠르 규칙).
    public class ArcherChargeGimmick : StageGimmick
    {
        readonly ArcherChargeRules rules;
        bool used;
        bool hadArchers;   // 궁병을 두고 시작했다

        public ArcherChargeGimmick(StageDirector director, TacticalCommand command, ArcherChargeRules rules) : base(director, command) => this.rules = rules;

        public override bool CanUse => !used && director.AllSquads.Exists(IsArcher);

        public override void Begin()
        {
            hadArchers = CanUse;
            Say(hadArchers ? "charge.start" : "charge.noArchers");
        }

        public override void Use()
        {
            if (!CanUse) return;
            used = true;
            int count = 0;
            var handWeapons = new Dictionary<UnitStats, UnitStats>();   // 같은 능력치를 쓰는 부대끼리 복사본 하나를 함께 쓴다
            foreach (var s in director.AllSquads)
            {
                if (!IsArcher(s)) continue;
                if (!handWeapons.TryGetValue(s.stats, out var stats)) handWeapons[s.stats] = stats = s.stats.WithHandWeapons(rules);
                s.ChargeWithHandWeapons(stats);
                count++;
            }
            Say("charge.used", count);
        }

        // 적이 조금 줄고(먼저 온 기병을 막아 냈고) 살아 있는 적 부대의 절반 이상이 진흙에 들어왔으면 돌격할 때라고 알려 준다.
        public override void Tick()
        {
            if (used || !hadArchers) return;
            if (!CanUse) { Say("battle.default"); return; }   // 돌격하기 전에 궁병이 전멸했다
            int alive = 0, inMud = 0;
            foreach (var s in director.Enemies)
            {
                if (s == null || !s.IsAlive) continue;
                alive++;
                if (CombatRules.TerrainAt(s.position.x, s.position.z) == BattleTerrain.Mud) inMud++;
            }
            bool worn = director.EnemyTotal - director.LivingEnemies() >= director.EnemyTotal * rules.wornRatio;
            Say(worn && inMud > 0 && inMud * 2 >= alive ? "charge.now" : "charge.start");
        }

        static bool IsArcher(Squad s) => s != null && s.team == Team.Ally && s.IsAlive && s.IsArcher && s.IsRanged;
    }
}
