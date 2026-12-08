# GameUIUXLab 발표·결과 보고서

Unity 6와 C#으로 만든 턴제 덱빌딩 로그라이크입니다. 플레이어는 지도에서 경로를 고르고, 제한된 에너지로 카드를 사용해 전투에서 승리합니다. 보상으로 덱을 성장시키며 보스에 도전합니다. 전투와 덱 성장 방식은 Slay the Spire를 참고했습니다.

개발자가 생성형 AI(Codex)의 도움을 받아 진행한 1인 프로젝트입니다.

## 1. 발표 시연

| 순서 | 보여 줄 장면 | 설명할 내용 |
| --- | --- | --- |
| 1 | 타이틀에서 시작해 지도에서 전투 노드 선택 | 선택한 경로가 다음 플레이를 결정합니다. |
| 2 | 공격 카드를 적 위로 드래그해 놓기 | 에너지가 줄고 적의 방어도와 체력에 피해가 반영됩니다. |
| 3 | 턴 종료 버튼 누르기 | 적이 예고한 행동을 실행하고, 다음 플레이어 턴에 새 손패가 표시됩니다. |
| 4 | 승리 후 카드 보상 선택, 지도 복귀 | 받은 카드가 덱에 추가되고 다음 노드를 선택할 수 있습니다. |

시연 뒤 `Assets/Script/Card/CardManager.cs`의 `UseCard()`를 열어 공격 카드 한 장의 처리 흐름을 설명합니다.

## 2. 설계와 구현

개발은 **전투 기반 구성 → 지도와 보상 연결 → 구조 개선과 회귀 검증** 순으로 정리했습니다. 상세 기록은 `Design/BattleImplementation.md`, `Design/AdventureMap.md`, `Design/Refactoring.md`에 있습니다.

- **카드 데이터** — ScriptableObject인 `CardData`에 공유 정의를 두고, `CardInstance`에 개별 강화 상태를 보관합니다. 같은 원본을 공유하는 카드도 각자 강화할 수 있습니다.
- **전투와 런** — `BattleDeck`은 전투 중 손패와 카드 더미를 관리합니다. `RunManager`는 전투가 끝난 뒤에도 사용할 체력·골드·덱·유물을 보관하고, `AdventureController`는 지도와 전투·사건을 연결합니다.
- **책임 분리** — `CardTargetResolver`가 대상 검증과 선택을 맡고, `CardManager`가 에너지 지불과 효과의 실행 순서를 관리합니다. 적의 패턴 진행 이력은 `EnemyPatternState`에서 개체별로 관리합니다.

### 핵심 코드 · 공격 입력에서 체력 표시까지

1. **입력** — Unity EventSystem이 `CardUI.OnEndDrag()`를 호출합니다. 정상 드롭이면 `OnCardDropped` 이벤트를 발행하고, `CardManager.HandleCardDropped()`가 대상 적을 찾아 `UseCard()`를 호출합니다.
2. **판정과 실행** — `UseCard()`가 턴, 손패, 대상, 에너지를 확인합니다. `PlayerStatus.TryUseEnergy()`로 비용을 지불하고 `BattleDeck.PlayCard()`로 손패에서 카드를 뺀 뒤 효과를 실행합니다. 공격 카드는 효과 처리 후 버림 더미에 들어가므로 같은 효과에서 카드를 추가로 뽑아도 방금 낸 카드는 다시 뽑히지 않습니다.
3. **화면 반영** — `DamageEffect.Execute()`가 `CreatureStatus.TakeDamage()`를 호출합니다. 방어도와 체력이 바뀌면 `OnStatusChanged`를 구독한 `HealthBarUI.RefreshUI()`가 화면을 갱신합니다. 효과가 끝나면 `BattleManager.CheckBattleEnd()`가 승패를 확인합니다.

## 3. 테스트와 개선

### 대표 버그 · 카드 드래그 취소

1. **재현 조건** — 공격 카드를 적 위로 끈 상태에서 같은 프레임에 우클릭하고 왼쪽 버튼을 놓습니다.
2. **예상과 실제** — 취소하면 카드가 손패로 돌아가고 에너지와 적 체력이 유지되어야 합니다. 문제 조건에서는 카드 사용 요청이 먼저 전달될 수 있었습니다.
3. **원인** — EventSystem이 `OnEndDrag()`를 `Update()`보다 먼저 호출하면, `Update()`에서 취소를 처리하기 전에 드롭 이벤트가 발행됩니다.
4. **수정** — `CardUI.OnEndDrag()`에서 드롭 이벤트를 발행하기 전에 `IsCancelPressed()`를 검사하고, 취소 입력이 있으면 `CancelDrag()`를 호출합니다.
5. **재확인** — `Assets/Datas/Editor/CardDragValidation.cs`에서 동시 입력 시 드롭 미발생, 손패 위치 복귀, 다음 드래그 정상 동작을 검사하는 코드를 확인했습니다. Unity 실행 결과는 제출 전 기록에 남깁니다.

### 추가 검증 항목

| 확인 항목 | 확인 방법 | 결과 |
| --- | --- | --- |
| 드래그 취소 | **Tools → Battle → Validate Card Drag Cancel**에서 드롭 미발생, 카드 복귀, 다음 드래그 동작 검사 | 실행 결과 미기록 |
| 지도 진행 | **Tools → Map → Validate Adventure**에서 보물 보상 중복 지급 방지와 지도 복귀 후 진행 검사 | 실행 결과 미기록 |
| 제출 빌드 플레이 | 압축을 푼 실행 파일로 전투 승리 후 카드 보상을 선택하고 지도에서 다음 경로 선택 | 첫 전투 진입 확인. 승리 이후 결과 미기록 |
| 보스 및 설정 | 보스 결과 화면 표시와 재실행 후 볼륨·전체화면 설정 복원 확인 | 실행 결과 미기록 |

**현재 검증 범위** — Unity `6000.6.9f1`에서 Windows x64 빌드가 오류 없이 완료됐습니다. 제출 ZIP을 새 폴더에 풀고 실행해 타이틀에서 첫 전투 진입까지 확인했습니다. 드래그 취소 동시 입력 재검증과 보스 결과 화면의 확인 결과는 아직 기록하지 않았습니다.

## 4. 실행과 제출

### Windows 실행 빌드

1. `GameUIUXLab_Windows_x64.zip`을 새 폴더에 압축 해제합니다.
2. 압축을 푼 폴더에서 `GameUIUXLab.exe`를 실행합니다.
3. 타이틀에서 **플레이 → 일반 → 플레이하기**를 선택합니다. 지도에서 전투 노드를 클릭하고, 공격 카드를 적 위로 드래그합니다. **턴 종료** 버튼으로 적의 행동과 다음 손패를 확인할 수 있습니다.

| 항목 | 내용 |
| --- | --- |
| 제출 파일 | `GameUIUXLab_Windows_x64.zip` (약 94 MB) |
| 빌드 플랫폼 | Windows 64비트 (x64) |
| Unity 버전 | `6000.6.9f1` |
| 시작 씬 | `Assets/Scenes/CardGame.unity` |
| 확인한 실행 환경 | Windows 25H2 (OS 빌드 `26200.9974`) |

### 소스와 제출 자료

- **에디터 실행** — Unity Hub에서 Unity `6000.6.9f1`로 `GameUIUXLab`을 엽니다. `Assets/Scenes/CardGame.unity`를 열고 Play를 누릅니다.
- **소스에서 다시 빌드** — Unity의 **File → Build Profiles**에서 Windows x64를 선택하고, **Scene List**에 `Assets/Scenes/CardGame.unity`를 추가해 활성화한 뒤 빌드합니다.
- **제출 파일** — 실행 파일과 동반 파일, 소스의 `Assets`(메타파일 포함)·`Packages`·`ProjectSettings`·`Design`, 이 보고서를 포함합니다. 새 폴더에 압축을 풀어 실행하고, 빌드·소스·보고서 버전과 제출 링크 권한을 확인합니다.
- **확인한 소스** — `rodollp/UGUI`, 브랜치 `codex/slay-style-battle-20261111`, [확인한 커밋의 프로젝트 소스 (adee5e8)](https://github.com/rodollp/UGUI/tree/adee5e83142096925ba9bcdd4abb61ecf90fd65b/GameUIUXLab).

### 발표자와 개발 일정

- **발표자** — [이름]
- **개발 기간** — [시작일] ~ [종료일]

| 기간 | 단계 | 주요 작업 |
| --- | --- | --- |
| [기간] | 전투 기반 구성 | 카드 사용, 에너지 소모, 턴 진행 구현 |
| [기간] | 지도와 보상 연결 | 지도에서 전투에 진입하고, 승리 보상을 받은 뒤 다음 경로를 선택하도록 연결 |
| [기간] | 구조 개선과 검증 | 카드 대상 판정의 책임 분리, 드래그 취소 문제 수정, Windows 빌드 확인 |

- **계획 변경** — [변경한 작업과 이유]

### 본인 작업과 자료 출처
- **본인 작업** — 1인 프로젝트로 진행하며 카드 대상의 시각 효과, 유물 보상 표시, 상점 구매 조작의 개선 방향을 정했습니다. Windows 실행 파일을 직접 실행해 정상 구동을 확인했습니다.
- **생성형 AI 활용** — Codex의 도움을 받아 카드 사용 코드 흐름을 분석하고 보고서를 정리했습니다. Codex는 `CardTargetArrow.Show()`의 대상 강조, `BattleRewardUI`의 유물 아이콘과 툴팁 연결, `ShopUI`의 카드·유물 즉시 구매, 관련 `MapValidation` 검증 코드 수정에 사용했습니다.
- **자료 출처** — TextMesh Pro와 프로젝트에 포함된 Pretendard를 사용했습니다. 한글 폰트 구성은 `Design/KoreanFont.md`에 기록되어 있습니다. [이미지·수업 코드·외부 코드의 출처, 라이선스와 활용 범위]
