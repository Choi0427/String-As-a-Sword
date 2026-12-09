# 전체 흐름: 메인화면 → 스토리 → 전투 → 엔딩 → 흰 메인화면

2026-11-08. 전투 설정 battle-6 (보스 HP 35/8/14/54, 측정은 [ChartBalance.md](ChartBalance.md)의 battle-6 절).

## 흐름

| 단계 | 씬 | 담당 | 내용 |
| --- | --- | --- | --- |
| 메인화면 | `MainMenu` | `MainMenuView` | 피그마 `Main Menu`(node 2:3) 그대로. 시작 / 설정 / 종료 |
| 프롤로그 | `RhythmPrototype` | `IntroDirector` | 시작을 누를 때마다. 레터박스 컷씬, 자막 없음. 샷 하나에 의미 하나(프롤로그 개편 R1~R7-A): 규칙(0~15박, 모든 말이 왕의 줄에 매달려 4~14박에 두 박에 한 수, 왕이 고른 칸이 한 박 먼저 은은하게 빛난다) → 엇박(15~21, 왕은 나이트에게 오른쪽 h3를 비추지만 나이트는 세 번 왼쪽 L자로 e2에 뛴다: 16박 박 위에 착지 → 17박 줄로 되돌려짐 → 18.5박 박 사이에 착지, 잡음이 태어난다 → 19박 다시 되돌려짐 → 20.5박 엇박에 높이 뛰며 자기 줄이 풀린다. 클록은 내내 끊기지 않는다) → 속박(21~32, 왕의 현 여섯 가닥이 공중의 나이트를 다리째 묶어 제 칸에 낮게 박고 잡음은 떼어 어둠에 버린다, 28박부터 맨 아래 현만 밝고 나이트가 그 현을 손에 쥔다) → J 대기(32~36 반복, J 카드 "현을 뜯는다") → 현(36~40, 뜯긴 현이 검이 된다) → 레인(40~48, 남은 다섯 줄이 판을 가로질러 레인이 되고 왕이 말들을 거둬 간다) → 대치(48~54, 버려진 잡음이 판 위로 반 박마다 하나씩 지직거리며 내려앉는다) → 이양(54~56). 마지막 다운비트에 튜토리얼로 이어진다. Esc로 건너뛰면 바로 튜토리얼로 간다 |
| 튜토리얼 | `RhythmPrototype` | `TutorialDirector` | 시작을 누를 때마다 프롤로그 다음에. 설정의 '튜토리얼' 버튼으로 따로 볼 수도 있다. 곡과 분리된 연습 판(87 BPM 체스 클록, 레터박스). 이동 3번 → 일반 공격 막기·회피 → 빗금 회피 → 잡음 수집 → 맨 윗줄 J 공명 8번. 각 단계는 해내야 넘어가고, 맞으면 같은 공격이 다시 온다. 끝나면 체스 클록이 남은 박(6~9박) 동안 한 박씩 잦아들어(마지막 박은 약 −34 dB) 사라지고, 레터박스가 걷히며 그 다운비트에 곡의 도입이 시작된다. Esc로 건너뛰면 곧바로 곡으로 |
| 전투 | `RhythmPrototype` | `PrototypeGame` | 카운트인 없이 곡이 바로 시작된다. 첫 노트 앞 곡의 도입 4박이 카운트인 대신이다(튜토리얼 끝의 다운비트, 건너뛰기, 시작 버튼, 재시작 모두 같다) |
| 무력화 | 〃 | `BattleSession` + `FinaleDirector` | 보스 HP를 다 깎으면 킹이 흔들리고 공격·예고가 멈춘다 |
| 체스판 균열 | 〃 | `BoardWorldPresenter` | 보스 채보의 `싸비1` 구간이 끝나면(123번) 금이 가고, `싸비2`가 끝나면(233번) 금이 늘며 몇 칸이 내려앉고 돌조각이 흩어진다. 보스 HP 페이즈와는 무관하다 |
| 격파 | 〃 | `BattleSession` + `FinaleDirector` | 곡 끝 16분 3연노트(304~306번)가 시작될 때 승리 확정. 3연타마다 섬광, 이후 킹이 쓰러지고 곡이 끝날 때까지 체스판 가운데가 갈라진다. 가운데 6×6칸은 크기가 제각각인 각진 파편(얇은 판)으로 잘려 있다. 파편 사이 틈으로 아래의 하얀 빛이 보이고, 균열마다 빛의 막이 가운데부터 차례로 솟아 바깥으로 기울어 뻗으며(곡 끝으로 갈수록 높아진다), 빛나는 금이 가운데에서 보드 끝까지 뻗는다. 가운데 파편은 들리고 기울며, 가장 안쪽 4개는 빠져 작은 구멍이 열린다 |
| 마무리 | 〃 | 〃 | 남은 14노트는 계속 흐르지만 판정·Miss·페널티 없음 |
| 하얀 세계 | 〃 | `FinaleDirector` | 곡이 끝나면 가운데가 터진다(2초). 파편이 회전하며 바깥과 카메라 쪽으로 날아오고, 구멍에서 빛줄기가 뻗고, 흰 빛이 구멍 위치에서 원형으로 퍼져 화면을 덮는다. 이후 전부 하얀 화면에 나이트와 잡음 하나만 남는다. WASD·방향키로 격자 없이 이동(대각선도 같은 속도), 시간 제한 없음. 잡음은 나이트가 서 있던 곳에서 가장 먼 모서리에 있고, 가까울수록 지직거리는 소리만 커진다 |
| 엔딩 그림 | 〃 | `FinaleDirector` | 잡음에 닿으면 잡음 그림과 소리가 0.8초 동안 사라지고, 흰색이 0.5초 동안 화면 전체(나이트 포함)를 덮은 뒤 2초 동안 흰 화면만 남는다. 이어서 `ArtSet.endingImage`(`Art/UI/Ending/Ending_Title.png`, 易聲 타이틀)가 페이드·줌 없이 한 번에 나타나 5초 머문다. 배경이 투명한 검은 글씨라 게임의 흰색이 그대로 바탕이 되고, 화면 높이의 80%로 가운데에 놓인다. 나타나는 순간 `ArtSet.endingSound`(`Audio/Ending/ending_boom.wav`, 시네마틱 붐)가 `endingSoundVolume` 0.11 × 음량으로 한 번 울린다. 5.6초로 잘라 끝을 페이드해 두어 흰색이 덮일 때 함께 사라지고, 건너뛰면 흰색과 함께 줄어든다. 그다음 그림과 붐이 1.4초 동안 부드럽게 흰색으로 덮이고, 0.3초 흰 화면 뒤 클리어 저장 → 메인화면. 메인화면은 같은 흰색에 덮인 채 열려 0.2초 뒤 1.4초 동안 걷히며 드러난다(그동안 입력 무시). 끊기는 컷이 없다. Space·Enter·Esc로 건너뛴다. `endingImage`가 비어 있으면 예전처럼 `CutscenePlayer`가 레터박스 사이에서 `endingCutscene`을 재생 |
| 흰 메인화면 | `MainMenu` | `MainMenuView` | 체스판·나이트는 그대로, 왼쪽(여백·로고·메뉴)만 반전되어 흰색 |

3연노트까지 HP를 다 깎지 못하면 실패(시간 초과)다. 실패하면 Game Over 화면, Esc는 Pause 화면이다(아래 "전투 화면").

## 규칙 (battle-6)

- `SongDefinition.finishNote`(Inspector): 마무리 연타의 첫 노트. 현재 304. -1이면 이전 규칙(HP 0 즉시 승리, 마지막 노트 후 시간 초과).
- `BattleSettings.FinishNote` / `DecidingNote`(= FinishNote - 1): 이 노트가 닫힐 때 무력화 상태면 승리, 아니면 실패.
- 무력화 순간 `BossPatternSystem.Halt()`가 공개된 예고를 취소하고 이후 공격을 내지 않는다. 로그 이벤트 `king-stunned`.
- 봇 측정의 "남은 노트"는 이제 무력화부터 결정 노트까지의 여유다.

## 메인화면

- 배경: 레이어 세 장(3840×2160)을 뒤→앞 **배경 > 현 > 로고** 순서로 쌓는다. `Art/UI/Menu/MainMenu_BG.png` → `ArtSet.mainMenuBackground`, `MainMenu_Strings.png` → `mainMenuStrings`, `MainMenu_Logo.png` → `mainMenuLogo`. 셋 중 하나라도 비면 예전 한 장짜리 `MainMenu_Logo_BG.png`(`mainMenuDark`)를 그대로 보여 준다.
- 현의 박자 효과(`MenuStrings` + `Resources/MenuStrings.shader`): 박마다 굵은 현부터 가는 현까지 0.045초에 걸쳐 다운 스트로크처럼 튕긴다. 현은 화면 가운데에서 가장 크게 옆으로 옅게 떨리고(기본 1.6px, 1920×1080 기준) 밝아지며 은은한 글로우가 번진 뒤, 떨림은 0.16초·글로우는 그 1.9배 만에 잦아든다. 마디 첫 박은 세게, 나머지 박은 `mainMenuOffbeat`(0.65)만큼. 박과 박 사이에는 그림 그대로다. ArtSet의 `mainMenuStringShake`(떨림 폭), `mainMenuStringGlow`(색 RGB, 세기 A), `mainMenuStringGlowSize`(글로우 번짐), `mainMenuStringDecay`(잦아드는 시간)는 매 프레임 읽으므로 Play 중에 맞춰 볼 수 있다. 선형 색 공간이라 반투명 현(흰색 25%)의 알파를 셰이더에서 감마 보정해 그림과 같은 밝기로 그린다.
- 박자(`MenuBeat`): 전투의 곡 시계처럼 DSP 시계로 센다. `mainMenuMusic`이 비면 소리 없는 87 BPM 시계가 현을 움직이고, `mainMenuMetronome`을 켜면 그 박에 프롤로그 메트로놈(`uiMoveSound`, 첫 박은 더 크게)이 울린다(Play 중에도 켜고 끌 수 있다).
- **임시 배경음악**: 진짜 곡이 오기 전까지 `Audio/MainMenu/MainMenu_TempMetronome.wav`가 `mainMenuMusic`에 들어 있다. 프롤로그 메트로놈(`Audio/Prologue/clock.wav`)을 87 BPM 4마디(16박, 11.03초)로 이어 붙인 반복 음원으로, 마디 첫 박은 크게·나머지는 0.3배(프롤로그와 같은 비율)이고 첫 박이 파일 맨 앞이다(`mainMenuFirstBeat` 0). 크기는 `mainMenuMusicVolume` 0.12(프롤로그 메트로놈의 첫 박과 같은 크기). 진짜 곡으로 바꿀 때 이 파일을 지우고 `mainMenuMusicVolume`을 곡에 맞게(전투 곡은 0.03) 되돌린다.
- 배경음악을 넣을 때: 오디오 파일을 `Audio/` 아래에 넣고 `ArtSet.mainMenuMusic`에 연결한 뒤, `mainMenuBpm`(곡의 템포, 기본 87)과 `mainMenuFirstBeat`(파일 처음부터 첫 마디 1박까지의 초)를 곡에 맞춘다. 음악은 반복 재생되고, 현은 시계 대신 음악의 재생 위치를 따라가므로 몇 바퀴를 돌아도 어긋나지 않는다. 한 바퀴 끝의 남는 꼬리는 마지막 박의 여운으로 이어지고 다음 바퀴의 1박에서 다시 센다. 크기는 `mainMenuMusicVolume`(기본 0.03 = 전투 곡과 같은 크기) × 설정의 **음량**이고, 설정의 **음악 싱크 보정**만큼 음악을 늦추거나 당긴다(전투와 같다). 음원은 저작권이 있으면 전투 곡처럼 `.gitignore`에 넣는다.
- 마우스로 현 튕기기(`MenuStringPlucker` + `MenuStrings`): 마우스가 현을 넘어가면 그 줄이 마우스에 걸려 **마우스 바로 아래가 당겨진 채로 따라온다**(위아래 화면 높이의 22%까지 당김이 줄어든다). `mainMenuPluckBend`(기본 8px, 최대 12px)만큼 당겨지면 미끄러져 놓이고, 놓인 자리에서 가장 세게 떨리며 그 떨림이 물결처럼 줄을 따라 위아래로 퍼지면서 `mainMenuPluckDecay`(0.5초) 만에 잦아든다. 빠르게 쓸면 마우스 진행 방향대로 울린다. 한 프레임에 여러 현을 지나가면 현 간격과 이동 속도에 따라 줄마다 4~14ms 차이를 둔다. 왔던 쪽으로 되돌아가면 당긴 만큼만 약하게 놓인다. 박자 효과와 함께 겹쳐 그려진다. 놓일 때 일렉기타 개방현 E A D G B E(굵은 줄부터)가 울린다. 현의 배음과 짧은 피킹 소리를 합성하고 저음을 줄인 뒤 강한 앰프 디스토션과 고역을 강조한 비대칭 퍼즈를 병렬로 섞어 캐비닛 필터에 통과시킨다. 그림을 아래부터 브리지·중앙·넥 세 구간으로 나눠 아래쪽에서 밝고 위쪽에서 둥글게 들린다. 현을 가로지르는 속도가 기준 해상도에서 초당 850px 이상이면 피킹 어택과 드라이브가 강해지고 퍼즈 비중이 52%에서 72%로 높아진다. 음정은 그대로다. 재생 크기는 `mainMenuPluckVolume`(0.01, 테스트해서 고른 값) × 당긴 정도 × 설정의 **음량**. 0이면 소리 없이 떨리기만 한다. 설정 창이 열려 있거나, 엔딩에서 넘어온 흰색이 덮여 있거나, 시작을 누른 뒤에는 마우스가 현을 건드리지 않는다. 현의 위치는 `MenuStringPlucker.Bottom`·`Lean`(현 그림 기준)이 정한다.
- 클리어 뒤의 흰 메인화면은 손으로 만든 한 장짜리 그림(`mainMenuWhite`, 로고와 현이 그려져 있다)이라 레이어와 현 효과가 꺼진다. 음악과 박자는 계속된다. 흰 버전도 레이어로 나눠 오면 같은 효과를 붙일 수 있다.
- 글자: 80px, `#D9D9D9`, 자간 -3.2px, 왼쪽 184.5px / 위 631·733·835px. 호버: `#929292` 상자 + `#0C0C0C` 글자. 하단 "Inspired by 이승윤 <검을 현>" 16px `#929292`.
- 폰트: 학교안심 곧은제목 B(`Art/Fonts/HakgyoansimGodeunjemokB.ttf`)로 만든 동적 TMP 폰트 에셋 `HakgyoansimGodeunjemokB SDF`가 `ArtSet.menuFont`에 지정되어 있다. 메인화면, 스토리 카드, 컷신 건너뛰기 안내가 이 폰트를 쓴다. `String As a Sword > Art > Set Up Menu Font`를 실행하면 TTF에서 에셋을 다시 만들고 다시 지정한다. 슬롯이 비면 실행 중 OS 한글 폰트(맑은 고딕)를 동적으로 쓴다.
- 흰 버전: `Art/Shaders/MenuInvertLeft.shader`가 이미지 왼쪽만 색을 반전한다. 경계는 아래 36% → 위 45%로 기울고 3.5% 번진다(머티리얼 `Art/Materials/MenuInvertLeft.mat`에서 조정). `ArtSet.mainMenuWhite`에 손으로 만든 흰 이미지를 넣으면 그것을 쓴다.
- 클리어 기록은 저장되어 다음 실행에도 흰색이다. 메인화면에서 **Shift+R**로 되돌린다.
- 설정: 음악 볼륨(0~100%), 입력 싱크·화면 싱크(±200ms). 저장되며 곡 에셋 값 위에 더해진다.
- 키보드: W/S·방향키로 고르고 Enter·Space로 누른다.

## 전투 화면 (키 가이드 · Pause · Game Over)

피그마 `Game Play`의 `키 가이드`(node 373:184), `Pause`(389:255), `Game Over`(389:239)를 `BattleScreens`가 1920×1080 좌표 그대로 만든다(전투 캔버스 1600×900에 0.833배). 게임 화면이 뒤에 그대로 보인다.

- 키 가이드: `Art/UI/HUD/KeyGuide.png`(피그마 2배 내보내기, 검은 배경을 알파로 바꿈) → `ArtSet.keyGuide`. 보드 아래 (598, 939) 723×104. 에필로그(하얀 세계)에서는 숨는다. 일시정지에서 복귀할 때의 "GET READY"는 보드 가운데에 뜨고, 개발자 모드 표시는 왼쪽 아래.
- Pause(Esc, 창 포커스 잃음): PAUSED / 판으로 복귀 / 설정 / 메인 메뉴. Esc를 다시 누르면 복귀(설정이 열려 있으면 설정만 닫힘). 복귀하면 멈춘 곳보다 카운트인 길이(4박)만큼 앞에서 곡이 다시 흐르고 "GET READY" 숫자가 멈춘 곳까지 센다. 이 구간의 노트는 이미 판정된 것이라 다시 판정하지 않는다.
- Game Over(플레이어 HP 0 또는 시간 초과): FALLEN / 첫 수부터 / 메인 메뉴. 첫 수부터는 새 판(카운트인 없이 곡의 도입부터). 설정에서 입력 싱크를 바꿨다면 판정기를 새로 만들려고 씬을 다시 연다. R은 여전히 바로 재시작.
- 조작: 마우스 호버·클릭, 또는 W/S·방향키로 고르고 Enter·Space. 호버 모양은 메인화면과 같다(`#929292` 상자 + `#0C0C0C` 글자).
- 설정: 메인화면과 같은 `SettingsPanel`. 볼륨·화면 싱크는 복귀하면 바로, 체력 표시는 즉시, 개발자 무적·보스 HP는 닫을 때, 시작 페이즈는 첫 수부터에서 적용된다.
- 폰트: 항목 Orbit Regular 65px 자간 -10%(`Art/Fonts/Orbit-Regular.ttf`, OFL), 제목 Media Sans Extended Black 80px(`Art/Fonts/MediaSansExtended-Black.otf`). `String As a Sword > Art > Set Up Battle Screens`가 두 TMP 폰트 에셋을 만들고 키 가이드와 함께 `ArtSet.screenFont`·`screenTitleFont`·`keyGuide`에 지정한다. **Media Sans는 체험판(Trial) 라이선스**라 배포 전 정식 라이선스를 사거나 다른 폰트로 바꿔야 한다.
- 메인화면 없이 전투 씬만 실행하면 예전 준비 카드(START / QUIT)가 먼저 뜬다.
- 캡처: [BattleVisual/Screens](BattleVisual/Screens/). 프로젝트가 선형(Linear) 색 공간이라 피그마의 반투명(검정 90%, 키 상자 30%)은 알파를 감마 보정해 같은 밝기로 맞췄다.

## 스토리 문구 수정

`Data/Story/IntroStory.asset`의 카드 목록. 카드마다 문장과 선택 그림(`image`). 현재 문구는 GDD 콘셉트(잡음·주선율·흑백 체스판)로 쓴 초안이다.

## 씬 다시 만들기

`String As a Sword > Build Main Menu Scene`. `MainMenu` 씬과 스토리·머티리얼 에셋을 만들고 빌드 순서를 `MainMenu, RhythmPrototype, …`으로 맞춘다.

## 확인

- EditMode `FinaleTests`: 무력화·결정 노트·실패·이전 규칙.
- PlayMode `PrototypeIntegrationTests.ReadyCardThenPauseAndGameOverScreens`: Esc 일시정지 → 설정 열고 Esc로 닫기 → S로 고르기 → 판으로 복귀(되감기) → 시간 초과 → FALLEN → 첫 수부터.
- EditMode `MenuBeatTests`: 87 BPM 시계, 음악의 첫 박 위치, 반복 재생 때의 박 번호와 꼬리, 현의 울림 곡선. `MenuStringPluckerTests`: 천천히 밀면 걸려 따라오다 놓임, 양방향 스트럼 순서와 시차, 튕긴 위치와 속도에 따른 음색 선택, 되돌아가면 약하게 놓이고 반대쪽에서 다시 걸림, 현 밖으로 나가거나 설정이 열리면 놓임.
- PlayMode `GameFlowTests`: 피그마 위치·호버·흰 버전·레이어 순서(배경 > 현 > 로고) / 메인화면에서 87 BPM으로 현이 박마다 울리고 사이에 멈춤 / 시작 → 프롤로그 → 튜토리얼(Esc로 각각 건너뜀) → 카운트인 없이 곡 / 자유 이동(대각선 정규화) → 잡음에 닿기 전에는 머무름 → 닿으면 흰 화면 → 엔딩 그림 등장 → Space로 건너뛰기 → 흰 메인화면 복귀.
- 프롤로그 스틸(필요할 때만): `-testFilter StringAsASword.Tests.PrologueCaptureTests -prologueCaptureDir <폴더>` → 샷마다 인트로 카메라 그림 PNG(레터박스·J 카드 제외).
- 화면 캡처(필요할 때만): `-testFilter StringAsASword.Tests.MenuCaptureTests -menuCaptureDir <폴더>` → 메뉴(어두운/호버/흰/설정), 전투 화면(키 가이드, Pause, Game Over와 호버), 체스판 균열 1~3단계, 가운데가 갈라지는 과정과 터짐, 엔딩 단계별 PNG. 배치 모드에서는 `WaitForEndOfFrame`이 오지 않으므로 캔버스를 카메라로 직접 렌더한다.
