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

    // 배치 구역 규칙.
    [Serializable]
    public class PlacementZoneMap
    {
        public float bankMinZ = 2.0f;
        public float bankMaxZ = 10f;
        public float minRiverDistance = 2.0f;
        public float maxHeight = 1.0f;
        public float maxSlope = 0.35f;
        // 강 중심선에서 이 거리 안의 칸이 "강 칸"이다. 강 폭 절반(1.7)보다 조금 넓게 잡아 물가까지 덮는다.
        public float riverCellHalfWidth = 1.9f;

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

        // 숲 두 곳 (나무 장식과 같은 범위). 배치 구역과 전투 지형(CombatRules.TerrainAt)이 함께 쓴다.
        public static bool IsForest(float x, float z) =>
            (x > 4.5f && x < 11.5f && z > 3.8f && z < 8.5f)
            || (x > -11.5f && x < -6.5f && z > 3.3f && z < 8f);

        // 구조물 칸이 강 안인지. 칸 가운데로 판정한다.
        public bool IsRiver(Vector3 center) =>
            Mathf.Abs(center.x) < LowPolyTerrain.SizeX * 0.5f &&
            Mathf.Abs(center.z - LowPolyTerrain.RiverCenter(center.x)) < riverCellHalfWidth;
    }
}
