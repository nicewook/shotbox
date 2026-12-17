# AGENTS.md — shotbox 공통 지침

Claude Code와 Codex가 함께 읽는 저장소 지침이다. CLAUDE.md는 `@AGENTS.md`로 이 파일을 가져오므로 규칙은 여기 한 곳만 고친다.

## 이 저장소

- Windows 전용 화면 캡처·주석 도구. 네이버 캡처가 RDP에서 캡처 화면이 커지는 문제를 겪어 대체용으로 2026-11-08 시작했다. 사용자(정현석)는 회사 PC에 RDP로 접속해 쓴다.
- 스택: C# / .NET 10 / WPF(+ 트레이는 WinForms NotifyIcon). framework-dependent 단일 exe(실행 PC에 .NET 10 Desktop Runtime 필요). 근거는 `docs/2026-11-08_캡처도구-기술스택-결론.md`.
- 기능·단축키·구조·알려진 제한은 `README.md`가 SSOT다. 동작을 바꾸면 README의 해당 표를 같은 커밋에서 고친다.
- 이 저장소는 자동 커밋이 없다. 작업 단위가 끝나면 에이전트가 직접 커밋한다(메시지는 영어, 무엇을 왜 바꿨는지 한 줄). 원격은 GitHub private 저장소 `nicewook/shotbox`(origin, 2026-11-09 생성)이고, 커밋 뒤 push한다.
- 볼트(`C:\Users\hsjeong\project\uvc-hsjeong`)와는 별개다. 저널 기록(`/dl this`)만 볼트에 남기고 코드·문서는 여기에 둔다.

## 작업 규칙

- 대화·문서·주석·커밋 본문 설명은 한국어. 식별자·커밋 제목은 영어.
- Windows + PowerShell 환경. 명령은 PowerShell 문법으로. 한글 경로는 따옴표로 감싼다.
- **사용자 결정은 뒤집지 않는다.** UX·기능 결정은 `docs/2026-11-08_편집창-UX-개선안.md` §8과 README의 "(YYYY-MM-DD 사용자 결정)" 표기가 원본이다. 바꾸고 싶으면 제안만 하고 구현은 지시 뒤에.
- 패스(하지 않기로 한 것): 확대경, 단축키 프리셋, 핀(항상 위 고정), 플로팅 미니툴바 모드, OCR, 스크롤 캡처, 지연 캡처, 사용자 지정 색, 되돌리기·다시 버튼, 배율 선택 UI, 강조색 "복사 후 닫기" 버튼. 선택지로 다시 꺼내지 않는다.
- 새 문서는 `docs/YYYY-MM-DD_제목.md`, 볼트와 같은 프론트매터(`type`, `project: shotbox`, `status`, `created`·`updated`는 `Get-Date -Format "yyyy-MM-ddTHH:mm:ss"`로 구한 실제 시각, `tags`). 검수·테스트 결과는 기존 `docs/2026-11-08_테스트-기록.md`에 절을 추가한다.
- 실제로 검사를 돌렸을 때만 "검증했다"고 쓴다. 아니면 "검증 안 함"이라고 쓴다.
- 패치는 Bash 히어독 대신 .py 파일(Write)로 만들어 실행한다. Bash 도구가 `\\`를 `\`로 줄여 C# 문자열과 경로를 깨뜨린 적이 있다.

## 빌드·배포·실행

```powershell
dotnet build D:\dev\shotbox\src\ShotBox -c Debug      # 개발 빌드
D:\dev\shotbox\publish.ps1                            # 배포본 → dist\shotbox.exe (실행 중 shotbox를 먼저 멈추고, 수정 시각이 안 바뀌면 실패 처리)
Start-Process D:\dev\shotbox\dist\shotbox.exe         # 사용자용 실행은 항상 dist 배포본
pwsh D:\dev\shotbox\release.ps1                       # 공개 릴리스(사용자 지시 때만). 절차는 README "빌드와 배포"
```

- 사용자가 쓰는 실행 파일은 `dist\shotbox.exe` 하나다. Debug 빌드(`bin\`)를 사용자용으로 띄우지 않는다.
- 공개 저장소 `nicewook/shotbox-releases`에는 exe·릴리스 노트만 올린다. 소스·내부 정보는 올리지 않고, `CHANGELOG.md`는 공개되는 글로 쓴다.
- `dist/`, `bin/`, `obj/`는 git 제외. 집 PC로 전달할 때는 매터모스트 셀프 DM에 올린다(150MB 미만, 사용자 지시 때만).
- 설정 `%AppData%\shotbox\settings.json`, 히스토리 `%LocalAppData%\shotbox\history`, 오류 `%LocalAppData%\shotbox\error.log`, 단축키·캡처 진입 추적 `%LocalAppData%\shotbox\trace.log`(`WM_HOTKEY id=…` 줄이 없으면 OS·RDP가 키를 안 넘긴 것, `StartRegion busy=True`면 앱 쪽 문제).

## 테스트

자동 조작 스크립트는 `tests/*.ps1`(드래그 좌표, 편집 도구, 선택 도구, 깜빡임, 단축키 반복, 런타임 없음). 러너는 `tests/run-editor-regression.ps1`(새 캡처 → 편집 도구·크롭 → 가드 있는 최대화·복원·우클릭)과 `tests/run-editor-screenshot.ps1`(새 캡처 → 편집기 창 스크린샷)이고 **pwsh로** 돌린다. 2차 실행(`shotbox.exe`를 한 번 더 실행)이 영역 캡처를 시키므로 단축키 없이도 캡처를 띄울 수 있다. 결과 화면은 개인 화면이 찍히므로 `~/scratchpad/shotbox-test/`에 두고 저장소에 넣지 않는다.

- 이 PC에서 `Alt+Shift+3/4`는 네이버 캡처가 쥐고 있을 수 있다. 테스트는 settings.json의 단축키를 `Ctrl+Alt+4/3`로 잠시 바꿔 돌리고 끝나면 복원한다.
- 키·마우스 입력 테스트는 **백그라운드로 실행하고 끝날 때까지 도구를 호출하지 않는다.** 도구 결과가 올 때마다 Claude 앱 창이 앞으로 와서 포그라운드를 뺏고, RDP 세션이 포그라운드를 잃으면 가짜 입력이 전부 버려진다. 스크립트의 Guard(포그라운드가 shotbox가 아니면 중단)는 지우지 않는다.
- 정확성 기준값: 150% 모니터(3840×2160)에서 (400,300)→(1400,900) 드래그 = 1000×600 px, 크롭 테스트 = 494×286 px.
- 생성물(UI·이미지)은 다 만든 뒤 서브 에이전트로 자체 검수하고, 고친 뒤 사용자 최종 검수를 받는다.

## 코드에서 지킬 것

- 좌표는 끝까지 물리 픽셀. 모니터·DPI는 캡처 시점마다 다시 읽는다(`Native/Monitors.cs`). WPF DIP로 창을 배치하지 않고 `SetWindowPos`를 쓴다.
- 캡처는 BitBlt P/Invoke(`SRCCOPY|CAPTUREBLT`). `Graphics.CopyFromScreen`은 그 조합을 거부한다.
- 편집기 내보내기는 `Viewport`만 VisualBrush로 1:1 렌더링한다. 선택 테두리·핸들(`SelLayer`)과 배율 변환(`Zoom`)은 Viewport 밖에 둬야 결과물에 섞이지 않는다.
- 되돌리기 액션은 `Target`을 가진다. 요소를 지울 때 undo·redo 양쪽에서 그 요소의 액션을 함께 제거한다.
- `ReleaseMouseCapture()`는 `LostMouseCapture`를 동기 호출한다. 드래그 종료는 상태를 먼저 None으로 바꾼 뒤 호출한다.
- 오버레이 첫 표시 때 WPF가 `DpiChanged`를 한 번 보낸다. `_ready` 전에는 변환만 갱신하고 취소로 처리하지 않는다.
- 글꼴은 내장 Pretendard(`AppFont` 리소스), 캔버스 배경 #58595C, 색 견본은 라운드 사각형, 버튼에는 단축키를 항상 표시한다.

## 문서 지도

| 문서 | 내용 |
|---|---|
| `README.md` | 기능·단축키·DPI 원리·빌드·제한·구조 (SSOT) |
| `docs/2026-11-08_편집창-UX-개선안.md` | 편집창 UX 명세 v2 + §8 사용자 결정 + §9 미결 |
| `docs/2026-11-08_편집창-UX-개선안-5안-비교.html`, `…-안E-배치변형-3종.html` | 목업. 최종 선택은 안 E의 E-1 배치(2026-11-08) |
| `docs/2026-12-16_커서-모드표시-후보-5종.html` | 도구 모드를 커서에 표시하는 후보 5종(직접 조작 가능). 최종 선택은 D+E 조합(2026-12-16), 구현은 `Editor/ToolCursor.cs` |
| `docs/2026-11-08_테스트-기록.md` | 테스트·검수 반영 기록(추가만) |
| `docs/2026-11-08_코드검수-*.md` | 서브 에이전트 코드 검수 원문 |
| `tools/` | 아이콘 생성(`build_icons.py`), 목업 생성기(`build_ux_*.py`) |
