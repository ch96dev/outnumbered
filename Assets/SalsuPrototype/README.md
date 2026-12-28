# Outnumbered 프로토타입 (Unity)

빈 씬에 스크립트 하나만 붙이면 지형, 강물, 둑, 병사, 카메라, UI가 모두 코드로 생성되는 프로토타입입니다.
게임을 켜면 스테이지 선택 화면이 먼저 나옵니다. 지금은 두 스테이지(살수대첩, 아쟁쿠르)가 있어요.
첫 스테이지의 흐름은 **준비(격자 배치) → 적 도하 → 둑 붕괴 → 적이 휩쓸림 → 복병 돌격 → 승리**예요.

## 설치

1. Unity 6 프로젝트를 만드세요. 템플릿은 **Universal 3D (URP)**를 추천해요. Built-in도 동작합니다.
2. `Scripts` 폴더를 프로젝트의 `Assets/SalsuPrototype/Scripts`에 복사하세요.
3. 새 씬을 만들고 저장한 뒤, **File > Build Profiles(또는 Build Settings)에서 씬을 추가**하세요. 다시 하기 버튼들이 씬을 다시 불러올 때 필요해요.
4. 빈 GameObject를 만들고 `StageDirector` 컴포넌트를 붙이세요. `Stage` 칸은 비워 두세요. 에디터에서 여기에 `Resources/Stages`의 스테이지를 넣으면 선택 화면을 건너뛰고 바로 시작해요 (시험용, 빌드에서는 무시).
5. Play를 누르세요.

## 조작

### 스테이지 선택

- 칸을 누르면 그 스테이지로 들어가요. 전에 전투를 시작한 적이 있으면 그때 배치가 놓여 있어요
- 칸에는 번호, 전투 이름("???"는 아직 역사를 재현하지 못한 것), 최고 별점이 나와요
- 앞 스테이지를 이기면 다음 칸의 자물쇠가 풀려요
- "전투 기록관": 역사를 재현하고 이긴 전투의 이름, 연도, 병력, 실제 역사를 모아 봐요. Esc로 돌아와요

### 준비 단계 (격자 배치)

- 숫자키 1~6 또는 아래 버튼: 배치할 항목 선택 (궁병, 창병, 흙, 나무, 돌, 파기). 비용은 버튼에 나와요
- R·F 또는 "방향"·"폭" 버튼: 다음에 놓을 부대의 방향과 폭. 놓아 둔 부대 위에서 R·F를 누르면 그 부대가 바뀌어요
- 좌클릭: 배치 / 배치한 칸을 다시 좌클릭: 취소(금 환불)
- "기본 배치": 시험용 배치를 한 번에 채움 / "모두 지우기": 전부 취소
- Enter 또는 "전투 시작": 전투로 넘어감. 이때의 배치가 저장되고, 게임을 껐다 켜도 그 배치로 시작해요

격자 색의 의미는 이래요.

- 연두색: 아군 강가. 궁병과 창병을 둘 수 있어요
- 청록색: 숲. 여기 둔 창병은 **복병**이 되어, 물마루가 다가오면 강가로 돌격해요
- 주황색: 상류의 둑 자리. 둑은 이 칸에만, 하나만 쌓을 수 있어요
- 마우스 아래 칸: 흰색이면 배치 가능, 빨간색이면 불가능(이유는 아래 안내창에 표시)

금은 300이에요. 둑을 쌓지 않으면 전투 중에 수공을 쓸 수 없어요.

### 전투 단계

- 오른쪽 마우스 드래그: 카메라 회전
- 마우스 휠: 확대·축소
- WASD 또는 방향키: 카메라 이동
- Space 또는 "둑 무너뜨리기" 버튼: 둑 붕괴. 적이 모두 강 한가운데 들어왔을 때 누르는 게 최고의 타이밍이에요
- Esc 또는 "메뉴": 멈추고 메뉴 열기. 계속하기, 상황 보기, 배치로 돌아가기(방금 배치 그대로 준비 단계로), 스테이지 선택, 언어 바꾸기, 게임 끝내기
- "역사 힌트": 역사를 재현하지 못한 채 이기거나 두 번 지면 왼쪽 위에 생겨요. 누를 때마다 힌트가 하나씩 열리고, 봐도 손해가 없어요. 아쟁쿠르는 세 번째 힌트를 열면 말뚝 자리가 준비 화면에 금색으로 보여요
- 결과 화면: "배치 고쳐서 다시"(방금 배치 그대로) / "처음부터 배치"(빈 맵) / "다음 스테이지"(이겼을 때) / "스테이지 선택"

Input System 패키지와 기존 Input Manager를 둘 다 지원해요.

## 파일 구성

| 파일 | 역할 |
|---|---|
| `StageDirector.cs` | 진입점. 스테이지 데이터로 월드·유닛 생성, 진행 단계(Preparation → Battle → Victory·Defeat) |
| `StageHud.cs` | 화면(브리핑·준비·전투·메뉴·역사 힌트·결과). 모양은 `Resources/UI`의 `StageHud.uxml`·`StageHud.uss` |
| `StageSelectScreen.cs` | 스테이지 선택 화면. 모양은 `Resources/UI`의 `StageSelect.uxml`·`StageSelect.uss` |
| `BattleArchivePage.cs` | 전투 기록관. 스테이지 선택 화면 안의 한 쪽 |
| `HistoryView.cs` | 역사 문장·병력을 라벨과 함께 늘어놓기 (결과 화면과 기록관이 같이 씀) |
| `HistoryRules.cs` | 역사 재현 판정 기준과 공개할 역사 문장 |
| `StageCatalog.cs` | 스테이지 목록(번호 순서)과 해금 규칙 |
| `StageDefinition.cs` | 스테이지 하나의 데이터. 에셋은 `Resources/Stages` |
| `StageGimmick.cs` | 스테이지 고유의 기믹(전술 명령)이 상속하는 클래스 |
| `FloodGimmick.cs`, `FloodRules.cs` | 수공 기믹: 둑 붕괴, 휩쓸림, 홍수 중 적 대기, 복병 돌격, 안내 문구와 그 수치 |
| `ArcherChargeGimmick.cs`, `ArcherChargeRules.cs` | 궁병 돌격 기믹(아쟁쿠르)과 그 수치 |
| `GameText.cs` | 화면 문구 표(`Resources/Texts`의 csv: 한국어·영어)와 언어 바꾸기 |
| `StarRules.cs` | 별점 기준(승리·아군 손실·남은 금)과 판정 |
| `ArmyLook.cs` | 한 편의 색, 병종별 투구·무기·갑옷, 병사 프리팹 |
| `PlaceholderSoldier.cs` | 기본 도형 병사 조립 (나라별 모양, 말) |
| `StageScenery.cs` | 나무·산·깃발 장식 |
| `PlacementGrid.cs` | 1m 격자, 칸별 구역(강가·숲·둑 자리) 판정, 반투명 격자와 마우스 아래 칸 강조 |
| `PlacementController.cs` | 금 차감과 환불, 배치 규칙, 부대 미리보기, 기본 배치 |
| `PlacementRecord.cs` | 스테이지마다 마지막 배치 하나를 파일로 저장하고 읽기 |
| `StageProgress.cs` | 스테이지마다 최고 별점, 공개된 이름, 진 횟수, 연 역사 힌트 단계를 저장하고 읽기 |
| `SaveFile.cs` | 저장 파일을 쓰고 읽는 공용 부분 |
| `InputCompat.cs` | Input System과 기존 Input Manager를 같은 코드로 쓰는 래퍼 |
| `LowPolyTerrain.cs` | 각진 지형 메시. 강이 가로지르거나, 강 없이 진흙 띠가 있다(`TerrainSettings.hasRiver`, `mud`). `Height(x, z)`는 유닛 배치에도 쓰는 공용 높이 함수 |
| `RiverWater.cs` | 물결치는 수면, 홍수 시 수위 상승과 하류로 밀려가는 물마루 |
| `Dam.cs` | 둑 블록(붕괴 시 물리 적용)과 둑 뒤 저수지 |
| `ToonUnit.cs` | 병사 하나의 움직임(진형 따라가기, 휩쓸림, 쓰러짐) |
| `ArcherVolley.cs` | 궁병이 강을 건너는 적에게 쏘는 포물선 화살 연출 |
| `RtsCamera.cs` | RTS식 카메라 |
| `LowPolyMaterials.cs` | URP·Built-in 겸용 단색 머티리얼 생성과 캐시 |
| `LowPolyShapes.cs` | 각진 원뿔 메시(나무, 산) |

## Toony Tiny RTS Set으로 교체하기

스테이지 에셋(`Resources/Stages/Salsu.asset`)의 `Ally`·`Enemy` 안에 있는 `Prefabs`에 병종과 프리팹을 넣으면 기본 도형 대신 그 프리팹이 생성돼요.
넣지 않은 병종은 기본 도형으로 나옵니다.

- `Enemy` · Spearman: 수나라 병사 (예: 빨간 스킨 보병)
- `Ally` · Spearman: 고구려 창병(복병)
- `Ally` · Archer: 고구려 궁병

휩쓸림·돌격 같은 동작은 `ToonUnit` 컴포넌트가 처리하므로 그대로 적용됩니다.
프리팹의 Animator에서 대기·걷기 애니메이션을 재생하려면 `ToonUnit`의 상태에 맞춰 Animator 파라미터를 바꾸는 코드를 추가하세요.

## 배치 항목 바꾸기

항목마다 `Resources/Placeables`에 에셋이 하나씩 있어요. 여기서 비용을 바꿉니다. 이름은 문구 표(`Resources/Texts/Common.csv`)에 있어요.
스테이지에서 쓸 항목과 순서, 자원 총량, 구역 규칙은 `Resources/Stages/Salsu.asset`에서 바꿉니다.
검병·기병처럼 있는 병종을 새 항목으로 넣으려면 Create > Outnumbered > Placeable로 에셋을 만들고 (종류 `Squad`, 병종 선택) 스테이지의 `Placeables`에 추가하세요.

## 알아 둘 점

- **빌드할 때 셰이더**: 머티리얼을 코드로 만들기 때문에, 빌드에서 분홍색으로 보이면
  Project Settings > Graphics > Always Included Shaders에 `Universal Render Pipeline/Simple Lit`를 추가하세요.
- **문구 고치기**: `Resources/Texts/Common.csv`(공통)와 `Salsu.csv`(살수대첩)를 고치면 돼요. 엑셀로 저장할 때는 "CSV UTF-8" 형식을 고르세요. 다른 CSV 형식은 한글이 깨져요.
- **한글 UI**: 화면은 UI Toolkit이고 글꼴은 `Resources/UI/Fonts`의 Pretendard(SIL OFL 1.1)예요. 한자는 들어 있지 않아요.
- **전투 계산 없음**: 화살은 연출만 있고 피해 계산은 아직 없어요. 다음 단계에서 체력·사거리·부대 AI를 붙이면 됩니다.
- **역사 고증**: 둑을 터뜨렸다는 이야기는 정사보다 민간 전승에 가까워요. 결과 화면 설명에서 구분해 주는 걸 추천해요.
