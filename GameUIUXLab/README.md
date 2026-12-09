# GameUIUXLab

Unity 6, C#, 생성형 AI를 활용해 만든 **턴제 덱빌딩 로그라이트**입니다. Slay the Spire에서 전투와 덱 성장 방식의 영감을 받았습니다. 분기형 맵에서 경로를 고르고, 전투 보상과 상점, 휴식, 보물 이벤트를 이용해 한 판 동안 덱을 발전시킵니다.

게임 클라이언트 프로그래머 포트폴리오로 개발하고 있습니다. 카드 입력부터 효과 적용까지의 실행 흐름, 런과 전투의 데이터 관리, UI와 게임 규칙의 책임 분리에 초점을 두었습니다.

## 실행 방법

- **Unity 에디터** `6000.6.9f1`
- **기준 브랜치** `deckbuilding-roguelite-submission`

1. 저장소에서 위 브랜치를 체크아웃하고, Unity Hub에서 `GameUIUXLab` 폴더를 프로젝트로 엽니다.
2. Project 창에서 [CardGame.unity](Assets/Scenes/CardGame.unity)를 엽니다.
3. Unity 에디터의 Play를 누른 뒤 타이틀 화면에서 게임을 시작합니다.

전투에서는 손패의 카드를 드래그해 사용합니다. 단일 대상 카드는 적 위에 놓고, 행동을 마쳤으면 턴 종료 버튼을 누릅니다.

## 구현 기능

| 시스템 | 플레이에서 확인할 수 있는 기능 |
| --- | --- |
| 턴제 전투 | 카드 드로우, 에너지 소비, 적 행동 예고, 상태이상, 버림 더미 재순환 |
| 카드와 덱 성장 | 공격·스킬·파워 카드, 단일·다중 대상 효과, 카드 강화, 덱 보기 |
| 전투 보상 | 골드와 유물 수령, 카드 후보 세 장 중 한 장 선택 |
| 런 진행 | 분기형 맵, 일반·엘리트·보스 전투, 사건, 휴식, 상점, 보물 |
| 전투·이벤트 UI | 손패 카드 드래그와 대상 표시, 카드 UI 풀링, HUD, 보물 상자 열림과 금화 연출 |

## 핵심 설계

- **원본 데이터와 카드별 상태**를 분리합니다. `CardData`는 공유하는 카드 정의이고, `CardInstance`는 개별 카드의 강화 상태를 가집니다. `BattleDeck`은 전투 시작 시 `MasterDeck`의 카드 인스턴스를 복사해서 드로우 더미, 손패, 버림 더미를 관리합니다. [CardInstance.cs](Assets/Datas/CardInstance.cs) · [BattleDeck.cs](Assets/Script/Card/BattleDeck.cs)
- **입력과 사용 판정**을 분리합니다. `CardUI`는 드롭 입력을 전달하고, `CardManager`는 현재 턴, 손패 소속, 대상, 에너지를 검증한 뒤 효과를 실행합니다. [CardUI.cs](Assets/Script/CardUI.cs) · [CardManager.cs](Assets/Script/Card/CardManager.cs)
- **효과 처리 순서**로 카드 순환 규칙을 지킵니다. 사용한 카드는 손패에서 먼저 제거하고, 효과 실행이 끝난 뒤 버림 더미로 이동합니다. 효과로 새 카드를 뽑다가 버림 더미를 다시 섞더라도 방금 사용한 카드가 그 드로우에 포함되지 않습니다. [BattleDeck.PlayCard](Assets/Script/Card/BattleDeck.cs#L82)

## 검증 방법

- Unity 메뉴의 **Tools → Map → Validate Adventure**에서 맵 진행과 보상 흐름을 검증할 수 있습니다. 보물 상자에 다시 들어가도 골드가 중복 지급되지 않는지 확인하는 시나리오가 포함되어 있습니다. [MapValidation.cs](Assets/Datas/Editor/MapValidation.cs)
- **Tools → Battle → Validate Card Drag Cancel**에서 카드 드래그 취소 동작을 검증할 수 있습니다. [CardDragValidation.cs](Assets/Datas/Editor/CardDragValidation.cs)
- 카드 보상 화면의 제목과 보물 상자의 크기·금화 연출은 에디터 Play 모드에서 해당 화면에 진입해 확인할 수 있습니다.

## AI 활용

- **기능 구현과 코드 학습** — Codex에 관련 코드와 호출 흐름을 확인한 뒤 작업하도록 요청합니다. 변경된 클래스의 역할, 메서드 호출 순서, 상태 변화, 검증 결과를 함께 확인합니다. [협업 규칙](AGENTS.md)
- **UI 이미지 제작** — GPT로 전투 HUD의 체력바 이미지를 제작했습니다. [체력바 UI 작업 기록](https://github.com/rodollp/UGUI/commit/3420ffadad58c6290728d6b8c48894d10079fa2c)

## 설계 문서

- [시스템 구조](Design/SystemDesign.md)
- [런 시작부터 카드 사용까지의 코드 흐름](Design/CodeFlowGuide.md)
- [전투·카드 코드 리팩토링 기록](Design/Refactoring.md)
