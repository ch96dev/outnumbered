namespace SalsuPrototype
{
    // 스테이지의 핵심 기믹. 전술 명령을 받아 전투에 일어나는 일을 맡는다 (예: 수공 = FloodGimmick).
    // StageDirector는 어느 스테이지에나 있는 흐름(배치 → 전투 → 승패)만 다루고, 기믹의 규칙·안내 문구는 여기에 둔다.
    // 새 기믹은 이 클래스를 상속하고 TacticalCommandType과 Create에 한 줄씩 넣는다.
    public abstract class StageGimmick
    {
        protected readonly StageDirector director;
        public readonly TacticalCommand command;

        protected StageGimmick(StageDirector director, TacticalCommand command)
        {
            this.director = director;
            this.command = command;
        }

        // 스테이지의 전술 명령에 맞는 기믹. 명령이 없는 스테이지면 null.
        // 지금은 한 스테이지에 하나만 쓴다. 명령이 여러 개인 스테이지를 만들 때 늘린다.
        public static StageGimmick Create(StageDirector director, StageDefinition stage)
        {
            foreach (var c in stage.commands)
                switch (c.type)
                {
                    case TacticalCommandType.BreakDam when !stage.terrain.hasRiver:
                        UnityEngine.Debug.LogWarning($"[StageGimmick] 스테이지 {stage.name}에는 강이 없어 둑 무너뜨리기 명령을 쓸 수 없습니다.");
                        break;
                    case TacticalCommandType.BreakDam: return new FloodGimmick(director, c, stage.flood);
                    case TacticalCommandType.ArcherCharge: return new ArcherChargeGimmick(director, c, stage.archerCharge);
                }
            return null;
        }

        public string Message => messageKey == null ? "" : GameText.Get(messageKey, messageArgs);   // 전투 화면의 안내 문구
        // 안내 문구를 정한다. 전투 중에 언어를 바꿔도 되도록 문구가 아니라 키를 기억한다.
        protected void Say(string key, params object[] args)
        {
            messageKey = key;
            messageArgs = args;
        }

        string messageKey;
        object[] messageArgs;

        public virtual string Status => "";                    // 안내 문구 뒤에 붙이는 남은 시간 등. 없으면 빈 문자열
        // 화면 오른쪽 위에 보여 주는 성과. 따로 정하지 않으면 남은 적 수
        public virtual string Score => GameText.Get("score.enemies", director.LivingEnemies(), director.EnemyTotal);
        public virtual int LostToFlood => 0;                   // 홍수로 잃게 한 적 병사 수. 역사 재현 판정에 쓴다 (HistoryRules)

        public abstract bool CanUse { get; }                   // 지금 명령을 쓸 수 있는지 (버튼 표시)
        public abstract void Use();

        public abstract void Begin();                          // 전투 시작. 부대가 모두 만들어진 뒤
        public abstract void Tick();                           // 전투 중 매 프레임. 승패를 정하기 전
        public virtual void TickAfterBattle() { }              // 승패가 난 뒤 매 프레임
    }
}
