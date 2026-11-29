# Device Overlay

Logitech G Hub 기기 배터리를 화면 위에 항상 띄워 두는 Windows 오버레이 (C# / WPF, .NET 9).

## 미리보기

<p align="center">
  <img src="docs/images/preview.gif" alt="슬림바 → 상세 패널 → 설정 → 테토 테마 전환" width="448" />
</p>

| | 미쿠 | 테토 |
|---|---|---|
| 슬림바 | <img src="docs/images/miku-bar.png" alt="미쿠 슬림바" width="380" /> | <img src="docs/images/teto-bar.png" alt="테토 슬림바" width="380" /> |
| 상세 패널 | <img src="docs/images/miku-panel.png" alt="미쿠 상세 패널" width="380" /> | <img src="docs/images/teto-panel.png" alt="테토 상세 패널" width="380" /> |
| 설정 | <img src="docs/images/miku-settings.png" alt="미쿠 설정" width="380" /> | <img src="docs/images/teto-settings.png" alt="테토 설정" width="380" /> |

## 실행

```powershell
dotnet run --project src/DeviceOverlay
```

- G Hub가 실행 중이어야 해요 (`lghub_agent`가 `ws://localhost:9010`을 엶).
- 처음 실행하면 화면 오른쪽 위에 슬림바가 떠요. 트레이 아이콘에서 메뉴를 열 수 있어요.

연결 상태만 빠르게 확인하려면 콘솔 프로브를 쓰세요:

```powershell
dotnet run --project tools/DeviceOverlay.Probe -- 10   # 10초 동안 기기/배터리 출력
```

## 기능 (v1)

| 영역 | 기능 |
|---|---|
| 데이터 | G Hub WebSocket에서 기기 목록 + 배터리, 변경 알림 구독, 30초 폴링 백업, G Hub 재시작 시 5초 간격 자동 재연결, 배터리 없는 기기 숨김 |
| 슬림바 | 캐릭터 + 기기별 배터리 링 (높음 ≥70% 청록 / 중간 30–69% 노랑 / 낮음 <30% 빨강 / 충전 중 초록+번개 / 꺼짐 회색), 자물쇠 버튼(잠금 = 마우스 통과), `∨`로 패널 펼치기 |
| 상세 패널 | 기기 행 (아이콘, 이름, 상태 줄, 고정 폭 배터리 칸), 호버 효과, 새로고침, 설정 |
| 끊긴 기기 | 마지막 배터리 잔량을 회색으로 표시 + "연결 끊김 · 10분 전" (앱 재시작 후에도 유지) |
| 사운드 출력 | 슬림바 아래 칩에 현재 기본 재생 장치 표시, 누를 때마다 다음 장치로 전환 (A→B→C→A, 통화용 장치도 함께). 설정에서 장치별로 순환에 넣기/빼기, 칩 숨기기 |
| 테마 | 미쿠 / 테토: 캐릭터, 색상, 별 이미지가 함께 바뀜 (설정 패널·트레이 메뉴) |
| 설정 | 슬림바 투명도 20–100%, 오버레이 크기 70–150%, 클릭 사운드 볼륨 0–100%(0 = 음소거), 애니메이션(별 반짝임) On/Off, 위치 잠금(클릭 통과), Windows 시작 시 실행 |
| 조작 | 드래그로 이동(위치 기억), `Ctrl+Shift+B` 숨기기/보이기, 트레이 메뉴, 버튼 클릭 사운드 |

- 잠그면 마우스가 오버레이를 통과해요. 슬림바의 자물쇠 버튼만은 계속 눌려서 바로 해제할 수 있어요 (트레이 메뉴로도 가능).
- 잠금 중에는 사운드 출력 칩도 마우스가 통과해서 눌리지 않아요.
- 전체화면 "독점" 모드 게임 위에는 표시되지 않아요. 창 모드/테두리 없는 창 모드에서는 보여요.

설정: `%APPDATA%\DeviceOverlay\settings.json` · 마지막 배터리: `%APPDATA%\DeviceOverlay\last-battery.json` · 로그: `%APPDATA%\DeviceOverlay\overlay.log`

## 구조

```
src/DeviceOverlay.Core/    UI 없는 로직 (테스트 대상)
  GHub/                    WebSocket 클라이언트, 메시지 파서, 기기 상태 추적
  Models/                  Device, 배터리 단계 분류, 짧은 이름
  Presentation/            화면 문구 ("56%", "충전 중", 빈 상태 안내)
  Settings/                settings.json 읽기/쓰기
src/DeviceOverlay/         WPF 앱 (창, 트레이, 단축키, 자동 실행)
  Themes/                  Palette.<테마>.xaml(색상·캐릭터), 디자인 토큰, 아이콘(Lucide), 컨트롤 스타일
  Assets/Images/<테마>/     테마별 캐릭터·별 이미지
docs/images/               README 스크린샷과 미리보기 GIF
tests/DeviceOverlay.Tests/ xUnit (가짜 G Hub 서버 통합 테스트 포함)
tools/DeviceOverlay.Probe/ 콘솔 진단 도구
```

## 테스트

```powershell
dotnet test
```

## 다음 작업 (백로그)

- [x] 연결이 끊긴 기기에 마지막 배터리 잔량 표시
- [ ] 배터리 부족 알림 (20% 이하)
- [ ] 남은 사용 시간 표시 (G Hub `mileage` 값)
- [x] 별 반짝임 애니메이션

## 주의

- G Hub WebSocket API는 비공식이라 G Hub 업데이트 후 동작이 바뀔 수 있어요.
- 기본 재생 장치 전환은 Windows 비공개 COM 인터페이스(`IPolicyConfig`)를 써요. Windows 7부터 계속 동작해 왔지만 공식 API는 아니에요.
- 캐릭터 일러스트는 하츠네 미쿠(Crypton Future Media)와 카사네 테토(TWINDRILL) 팬아트예요. 개인·비상업 용도로만 쓰세요. 배포하려면 각 캐릭터의 이용 가이드라인(Piapro 캐릭터 라이선스, 카사네 테토 이용 규약)을 확인해야 해요.

## 서드파티

- 아이콘: [Lucide](https://lucide.dev) 1.83.0, ISC License → `src/DeviceOverlay/Themes/Icons.xaml` (`third_party/LICENSE-Lucide.txt`)
- 클릭 사운드: "UI Pop Sound" (Pixabay, 원본 파일명 `47313572-ui-pop-sound-316482.mp3`), `src/DeviceOverlay/Assets/Sounds/click.mp3`
- 폰트: [Pretendard](https://github.com/orioncactus/pretendard), SIL Open Font License 1.1 → `src/DeviceOverlay/Assets/Fonts/` (`third_party/LICENSE-Pretendard.txt`)
