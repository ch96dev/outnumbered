using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 수공: 적이 강을 건널 때 둑을 무너뜨린다. 물마루가 강에 있는 부대를 휩쓸고, 물마루가 지나간 숲의 복병이 강가로 돌격한다.
    // 둑을 쌓지 않고 시작하면 명령을 쓸 수 없고, 전투는 그대로 이어진다.
    public class FloodGimmick : StageGimmick
    {
        readonly FloodRules rules;
        readonly HashSet<Squad> chargeOrdered = new HashSet<Squad>();
        readonly HashSet<Squad> holding = new HashSet<Squad>();   // 홍수가 끝나기를 기다리라고 한 적 부대
        string startMessage = "";
        bool broken;         // 둑을 무너뜨렸다
        bool waveArrived;    // 물마루가 맵 가운데에 왔거나 복병이 돌격을 시작했다 (휩쓸린 적 수를 알려 주기 시작)
        int sweptCount;      // 떠내려간 적 병사 수
        int lostToFlood;     // 마지막으로 물이 적을 휩쓴 순간까지 잃은 적 (휩쓸린 적 + 그 전에 죽은 적)

        RiverWater Water => director.Water;
        List<Squad> Enemies => director.Enemies;

        public FloodGimmick(StageDirector director, TacticalCommand command, FloodRules rules) : base(director, command) => this.rules = rules;

        public override string Score => $"휩쓸린 적 {sweptCount} / {director.EnemyTotal}";
        public override int LostEnemies => lostToFlood;
        public override bool CanUse => !broken && director.Dam.IsBuilt;

        public override void Begin()
        {
            foreach (var s in Enemies) s.OnMemberSweptAway = _ => sweptCount++;
            startMessage = Message = CanUse
                ? "적이 무리를 지어 차례로 강을 건너와요. 강에 가장 많이 들어왔을 때 둑을 무너뜨리세요."
                : "둑 없이 시작했어요. 수공을 쓸 수 없어요.";
        }

        public override void Use()
        {
            if (!CanUse) return;
            director.Dam.Break();
            broken = true;
            int inRiver = 0;
            foreach (var s in Enemies) if (InRiver(s)) inRiver += s.members.Count;
            Message = AllInRiver()
                ? "완벽한 타이밍! 물길이 하류로 쏟아집니다."
                : $"둑이 무너졌어요. 강에 들어온 적은 {inRiver}명이에요.";
        }

        public override void Tick()
        {
            // 홍수가 강을 휩쓰는 동안은 양쪽 모두 강에 새로 들어가지 않는다. 물이 빠지면 남은 물결이 건너온다.
            Squad.RiverClosed = Water.FloodActive;
            if (!broken)
            {
                if (CanUse) Message = TimingMessage();
                return;
            }

            float front = Water.FrontX;
            if (Water.FloodActive)
            {
                HoldOutOfRange();
                Sweep(front);
            }
            ChargeAmbushers(front);
            if (front > 0f) waveArrived = true;

            // 휩쓸린 수가 계속 늘어나므로 승리 전까지 매 프레임 문구를 갱신한다.
            if (waveArrived && Water.FloodTime > rules.sweptMessageDelay)
                Message = director.Ambushers.Count > 0
                    ? $"강을 건너던 적 {sweptCount}명이 휩쓸렸어요. 숲에 숨어 있던 복병이 돌격합니다."
                    : $"강을 건너던 적 {sweptCount}명이 휩쓸렸어요. 숲에 창병 같은 보병을 숨겨 두면 복병으로 쓸 수 있어요.";
        }

        public override void TickAfterBattle() => Squad.RiverClosed = Water.FloodActive;

        public override string Status =>
            Water.FloodActive && Enemies.Exists(s => s != null && s.IsAlive && s.position.z < EnemyBankZ(s))
                ? $"  · 물이 빠지면({Mathf.CeilToInt(Water.FloodRemaining)}초) 건너편에 남은 적이 건너와요."
                : "";

        // 적이 강을 지나가는 동안 둑 타이밍을 알려 준다.
        // "지금이에요"는 출발 전 물결까지 살아 있는 적 부대가 모두 강 안일 때만 (물결이 겹칠 때) 나온다.
        string TimingMessage()
        {
            if (AllInRiver()) return "지금이에요! 적이 모두 강에 들어왔어요. Space로 둑을 무너뜨리세요.";
            bool crossed = Enemies.Exists(s => s != null && s.IsAlive && s.position.z > LowPolyTerrain.RiverCenter(s.position.x) + LowPolyTerrain.RiverHalfWidth);
            return crossed ? "적이 강을 건너왔어요. 지금 둑을 무너뜨리면 강에 남은 적만 휩쓸려요." : startMessage;
        }

        // 홍수 물마루가 지나간 곳의 부대는 휩쓸린다. 물이 빠진 뒤(FloodRules.duration)에는 더 휩쓸지 않는다.
        // 강물 안에서 싸우던 부대도, 강에 들어간 아군 부대도 휩쓸린다.
        void Sweep(float front)
        {
            // 둑은 강 어디에나 쌓을 수 있으므로, 둑보다 상류에 있는 부대는 물마루에 휩쓸리지 않는다.
            float damEdge = director.Dam.damX - director.Layout.cellSize * 0.5f;
            bool sweptEnemy = false;
            foreach (var s in director.AllSquads)
                if (InRiver(s) && s.position.x > damEdge && front > s.position.x - 0.5f)
                {
                    s.Sweep();
                    sweptEnemy |= s.team == Team.Enemy;
                }
            if (sweptEnemy) lostToFlood = director.EnemyTotal - director.LivingEnemies();
        }

        // 물마루가 가까이 온 복병 부대부터 강가로 돌격한다.
        // 같은 줄(x가 가까운) 앞에 다른 복병 부대가 있으면 그만큼 뒤에 서서 강가에서 겹치지 않게 한다.
        void ChargeAmbushers(float front)
        {
            var ambushers = director.Ambushers;
            foreach (var s in ambushers)
            {
                if (s == null || chargeOrdered.Contains(s) || s.state != SquadState.Idle || front < s.position.x - rules.ambushTriggerDistance) continue;
                chargeOrdered.Add(s);
                int ahead = ambushers.FindAll(o => o != s && Mathf.Abs(o.position.x - s.position.x) < 0.9f && o.position.z < s.position.z).Count;
                float bankZ = LowPolyTerrain.RiverCenter(s.position.x) + rules.ambushBankDistance + ahead * rules.ambushRowGap;
                s.Charge(new Vector3(s.position.x, 0f, bankZ));
                waveArrived = true;
            }
        }

        // 홍수 동안 건너편에 있는 적 부대(출발 전 물결 포함)는 물이 빠질 때까지 출발하지 않고,
        // 아군 원거리 부대의 사거리 밖으로 곧장 물러서서 기다린다. 근접전 중인 부대는 그대로 싸운다.
        // 물이 빠지면 departAt이 지나 다시 가장 가까운 아군을 찾아 건너온다.
        void HoldOutOfRange()
        {
            float floodEnd = Time.time + Water.FloodRemaining;
            foreach (var s in Enemies)
            {
                if (s == null || !s.IsAlive || holding.Contains(s) || s.state == SquadState.Attack) continue;
                if (s.position.z >= EnemyBankZ(s)) continue;   // 강 안이거나 건너온 부대
                holding.Add(s);
                s.departAt = Mathf.Max(s.departAt, floodEnd);
                float z = OutOfRangeZ(s.position);
                if (z < s.position.z - 0.05f) s.Advance(new Vector3(s.position.x, 0f, z), SquadState.Idle, s.floorY);
            }
        }

        // p에서 -z(적 고원 쪽)로 곧장 물러설 때, 살아 있는 아군 원거리 부대 모두의 사거리 밖이 되는 z.
        float OutOfRangeZ(Vector3 p)
        {
            float z = p.z;
            foreach (var a in director.AllSquads)
            {
                if (a == null || a.team != Team.Ally || !a.IsAlive || !a.IsRanged) continue;
                float r = a.stats.range + rules.holdRangeMargin, dx = a.position.x - p.x;
                if (Mathf.Abs(dx) >= r) continue;
                z = Mathf.Min(z, a.position.z - Mathf.Sqrt(r * r - dx * dx));
            }
            return Mathf.Max(z, rules.minHoldZ);
        }

        bool AllInRiver() => Enemies.Exists(InRiver) && Enemies.TrueForAll(s => s == null || !s.IsAlive || InRiver(s));

        // 부대가 있는 곳의 적 쪽 물가 z
        static float EnemyBankZ(Squad s) => LowPolyTerrain.RiverCenter(s.position.x) - LowPolyTerrain.RiverHalfWidth;

        static bool InRiver(Squad s) =>
            s != null && s.IsAlive && CombatRules.TerrainAt(s.position.x, s.position.z) == BattleTerrain.River;
    }
}
