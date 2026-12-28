using System;
using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // 게임에 들어 있는 스테이지 목록. Resources/Stages의 에셋을 번호 순서로 늘어놓는다. 에셋을 더하면 목록에 저절로 나온다.
    public static class StageCatalog
    {
        static List<StageDefinition> all;

        public static List<StageDefinition> All
        {
            get
            {
                if (all == null)
                {
                    all = new List<StageDefinition>(Resources.LoadAll<StageDefinition>(StageDefinition.ResourceFolder));
                    all.Sort((a, b) => a.stageNumber.CompareTo(b.stageNumber));
                }
                return all;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => all = null;

        // 바로 다음 스테이지. 마지막이거나 목록에 없는 스테이지면 null.
        public static StageDefinition Next(StageDefinition stage)
        {
            int i = All.FindIndex(s => s.name == stage.name);
            return i >= 0 && i + 1 < All.Count ? All[i + 1] : null;
        }

        // 첫 스테이지는 처음부터 열려 있고, 나머지는 바로 앞 스테이지를 클리어하면 열린다 (GDD [확정]).
        // 이미 클리어한 스테이지는 나중에 순서가 바뀌어도 잠그지 않는다.
        public static bool IsOpen(int index) =>
            index == 0 || StageProgress.Load(All[index].name).Cleared || StageProgress.Load(All[index - 1].name).Cleared;
    }
}
