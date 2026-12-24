using System;
using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 배치 구역.
    // - Bank: 아군 강가(평평하고 강에서 충분히 떨어진 곳). 부대를 놓는다
    // - Forest: 숲 속. 여기 둔 보병(UnitStats.hidesInForest: 창병·검병)은 복병이 된다
    // - River: 강 안. 구조물 재료(흙·나무·돌)만 놓는다. 강을 가로질러 끝까지 이으면 둑이 된다
    public enum CellZone { None, Bank, Forest, River }

    // 숲 구역 하나 (x, z 범위)
    [Serializable]
    public struct ForestArea
    {
        public float minX, maxX, minZ, maxZ;
        public ForestArea(float minX, float maxX, float minZ, float maxZ)
        {
            this.minX = minX; this.maxX = maxX; this.minZ = minZ; this.maxZ = maxZ;
        }
        public bool Contains(float x, float z) => x > minX && x < maxX && z > minZ && z < maxZ;
    }

    // 배치 구역 규칙. 기본값은 살수대첩. StageDefinition에 들어 있다.
    [Serializable]
    public class PlacementZoneMap
    {
        // 지금 스테이지의 구역. StageDefinition.Activate가 월드를 만들기 전에 정한다.
        public static PlacementZoneMap Current = new PlacementZoneMap();

        public float bankMinZ = 2.0f;
        public float bankMaxZ = 10f;
        public float minRiverDistance = 2.0f;
        public float maxHeight = 1.0f;
        public float maxSlope = 0.35f;
        // 강 중심선에서 이 거리 안의 칸이 "강 칸"이다. 강 폭 절반(1.7)보다 조금 넓게 잡아 물가까지 덮는다.
        public float riverCellHalfWidth = 1.9f;
        // 숲. 여기 맞춘 나무 장식은 아직 SalsuStageDirector에 따로 적혀 있다 (ROADMAP M2 StageDirector 일반화).
        public ForestArea[] forests = { new ForestArea(4.5f, 11.5f, 3.8f, 8.5f), new ForestArea(-11.5f, -6.5f, 3.3f, 8f) };

        // 부대 구역. center는 자리 가운데, samples는 자리 안의 지형 높이를 잴 점들(가장자리 포함).
        public CellZone ClassifyGround(Vector3 center, IEnumerable<Vector3> samples)
        {
            float minH = float.MaxValue, maxH = float.MinValue;
            foreach (var p in samples)
            {
                float h = LowPolyTerrain.Height(p.x, p.z);
                minH = Mathf.Min(minH, h);
                maxH = Mathf.Max(maxH, h);
            }

            bool onOurBank = center.z > bankMinZ && center.z < bankMaxZ && Mathf.Abs(center.x) < LowPolyTerrain.SizeX * 0.5f - 1.5f;
            bool farFromRiver = Mathf.Abs(center.z - LowPolyTerrain.RiverCenter(center.x)) > minRiverDistance;
            bool flat = maxH < maxHeight && (maxH - minH) < maxSlope;
            if (!(onOurBank && farFromRiver && flat)) return CellZone.None;

            return IsForest(center.x, center.z) ? CellZone.Forest : CellZone.Bank;
        }

        // 지금 스테이지에서 숲인지. 배치 구역과 전투 지형(CombatRules.TerrainAt)이 함께 쓴다.
        public static bool IsForest(float x, float z)
        {
            foreach (var f in Current.forests) if (f.Contains(x, z)) return true;
            return false;
        }

        // 구조물 칸이 강 안인지. 칸 가운데로 판정한다.
        public bool IsRiver(Vector3 center) =>
            Mathf.Abs(center.x) < LowPolyTerrain.SizeX * 0.5f &&
            Mathf.Abs(center.z - LowPolyTerrain.RiverCenter(center.x)) < riverCellHalfWidth;
    }
}
