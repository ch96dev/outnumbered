using System;
using UnityEngine;

namespace SalsuPrototype
{
    // 스테이지마다 남기는 진행 기록. 스테이지 선택 화면(클리어, 별점, 공개된 이름)과 역사 힌트가 읽는다.
    [Serializable]
    public class StageProgress
    {
        public const int HintCount = 3;       // 관찰 단서, 시대·지역, 해법
        const int DefeatsForHint = 2;         // 이만큼 지면 힌트 버튼이 생긴다 (이어서 지지 않아도 센다)
        const string Folder = "Progress";

        public int bestStars;                 // 한 번의 전투에서 받은 가장 많은 별. 이기면 하나는 받으므로 0이면 아직 클리어하지 못했다
        public bool revealed;                 // 역사를 재현하고 이겨 전투 이름이 공개됐다. 뒤에 지거나 다른 방법으로 이겨도 그대로다
        public int defeats;                   // 진 횟수. "배치로 돌아가기"는 세지 않는다
        public bool wonWithoutGimmick;        // 이겼지만 역사를 재현하지 못해 이름이 "???"로 남은 적이 있다
        public int hintStep;                  // 연 힌트 수 (0~HintCount)

        public bool Cleared => bestStars > 0;
        public bool HintUnlocked => wonWithoutGimmick || defeats >= DefeatsForHint;

        public static StageProgress Load(string stageName)
        {
            var progress = SaveFile.Read<StageProgress>(Folder, stageName) ?? new StageProgress();
            progress.hintStep = Mathf.Clamp(progress.hintStep, 0, HintCount);
            progress.bestStars = Mathf.Clamp(progress.bestStars, progress.wonWithoutGimmick ? 1 : 0, StarRules.Max);   // 별점을 적기 전의 기록도 이겼으면 클리어
            return progress;
        }

        // 전투 결과를 적는다. 이번 결과로 힌트 버튼이 새로 생겼으면 true.
        public bool RecordResult(string stageName, bool won, bool reproduced, int stars)
        {
            bool before = HintUnlocked;
            if (won)
            {
                bestStars = Mathf.Max(bestStars, stars);
                if (reproduced) revealed = true;
                else if (!revealed) wonWithoutGimmick = true;
            }
            else defeats++;
            SaveFile.Write(Folder, stageName, this);
            return HintUnlocked && !before;
        }

        // 다음 힌트를 하나 연다.
        public void OpenNextHint(string stageName)
        {
            if (!HintUnlocked || hintStep >= HintCount) return;
            hintStep++;
            SaveFile.Write(Folder, stageName, this);
        }
    }
}
