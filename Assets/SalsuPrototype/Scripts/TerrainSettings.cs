using System;
using UnityEngine;

namespace SalsuPrototype
{
    // 스테이지의 지형 모양과 강 경로. 기본값은 살수대첩. StageDefinition에 들어 있고 LowPolyTerrain이 읽는다.
    [Serializable]
    public class TerrainSettings
    {
        // 지형 정점 간격 (m). 구조물 격자(0.5m)와 같아야 칸 표시가 지형에 딱 붙는다.
        public const float VertexSpacing = 0.5f;

        [Header("크기 (m, 0.5의 배수)")]
        public float sizeX = 40f;
        public float sizeZ = 26f;

        [Header("울퉁불퉁함")]
        public float bumpHeight = 0.15f;
        public float noiseHeight = 0.12f;

        [Header("강 (x축 방향. 중심선 z = 굽이 폭 × sin(x × 굽이 빈도))")]
        public float riverBend = 0.7f;
        public float riverBendFrequency = 0.3f;
        public float riverHalfWidth = 1.7f;
        public float riverDepth = 0.85f;
        [Tooltip("평소 수면 높이")]
        public float waterLevel = -0.25f;
        [Tooltip("물속에서 병사 모델이 서는 가장 낮은 높이. 강바닥까지 내려가면 너무 깊이 잠긴다")]
        public float wadingY = -0.5f;

        [Header("적 쪽 언덕 (이 z보다 뒤로 가면 오르다가 고원이 된다)")]
        public float enemyHillZ = -4.5f;
        public float enemyHillLength = 5f;
        public float enemyHillSlope = 0.45f;

        [Header("아군 쪽 언덕 (이 z보다 뒤로 가면 완만하게 오른다)")]
        public float allyHillZ = 9f;
        public float allyHillSlope = 0.2f;

        public int SegX => Mathf.RoundToInt(sizeX / VertexSpacing);
        public int SegZ => Mathf.RoundToInt(sizeZ / VertexSpacing);

        public float RiverCenter(float x) => riverBend * Mathf.Sin(x * riverBendFrequency);
    }
}
