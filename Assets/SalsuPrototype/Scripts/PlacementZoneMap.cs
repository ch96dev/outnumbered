using System;
using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    public enum CellZone { None, Bank, Forest, DamSlot }

    // 배치 구역 규칙. 배치 방식(정사각·육각·자유)과 상관없이 같은 규칙을 쓴다.
    // - Bank: 아군 강가(평평하고 강에서 충분히 떨어진 곳)
    // - Forest: 숲 속. 여기 둔 창병은 복병이 된다
    // - DamSlot: 상류의 둑 자리. 둑 위치(DamPoint)를 덮는 자리 하나만 해당한다
    [Serializable]
    public class PlacementZoneMap
    {
        public float bankMinZ = 2.0f;
        public float bankMaxZ = 7.5f;
        public float minRiverDistance = 2.0f;
        public float maxHeight = 1.0f;
        public float maxSlope = 0.35f;

        public Vector3 DamPoint { get; private set; }

        public PlacementZoneMap(float damX)
        {
            DamPoint = new Vector3(damX, 0f, LowPolyTerrain.RiverCenter(damX));
        }

        // 자리 하나의 구역. center는 자리 가운데, samples는 자리 안의 지형 높이를 잴 점들(가장자리 포함).
        // 둑 자리인지는 자리 모양을 아는 배치 방식이 정해서 containsDamPoint로 넘긴다.
        public CellZone Classify(Vector3 center, IEnumerable<Vector3> samples, bool containsDamPoint)
        {
            if (containsDamPoint) return CellZone.DamSlot;

            float minH = float.MaxValue, maxH = float.MinValue;
            foreach (var p in samples)
            {
                float h = LowPolyTerrain.Height(p.x, p.z);
                minH = Mathf.Min(minH, h);
                maxH = Mathf.Max(maxH, h);
            }

            bool onOurBank = center.z > bankMinZ && center.z < bankMaxZ && Mathf.Abs(center.x) < 12f;
            bool farFromRiver = Mathf.Abs(center.z - LowPolyTerrain.RiverCenter(center.x)) > minRiverDistance;
            bool flat = maxH < maxHeight && (maxH - minH) < maxSlope;
            if (!(onOurBank && farFromRiver && flat)) return CellZone.None;

            bool forest = (center.x > 4.5f && center.z > 3.8f) || (center.x < -6.5f && center.z > 3.3f);
            return forest ? CellZone.Forest : CellZone.Bank;
        }
    }
}
