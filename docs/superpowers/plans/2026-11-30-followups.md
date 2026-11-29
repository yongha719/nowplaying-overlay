# Follow-ups (after v1)

v1 검증 결과(2026-11-30, Debug 빌드): `dotnet test` 30/30 통과, 단일 인스턴스 동작 확인.
실행 8초 후 메모리 **Working Set 145.3 MiB / Private 78.5 MiB**.

아래 두 항목은 아직 설계 전 단계 메모다. 착수 시 brainstorming → 계획 순서로 진행.

## 1. 메모리 100 MiB 이하로

목표: 상주 상태 Working Set < 100 MiB (설계 문서 Anti-goal).

먼저 측정 기준부터 고정:
- **Release** 빌드로 다시 측정 (Debug는 JIT/디버그 정보로 부풀려짐)
- Working Set과 Private Bytes를 둘 다 기록, 곡 재생 중 / 곡 없음 두 상태

줄일 후보 (효과 큰 순 추정, 측정으로 확인할 것):
- **WinForms 제거**: 트레이 하나 때문에 `System.Windows.Forms` 전체가 로드됨. `Shell_NotifyIcon` P/Invoke 직접 구현으로 대체 검토.
- **GC 설정**: `<ConcurrentGarbageCollection>false</ConcurrentGarbageCollection>`, `<TieredPGO>false</TieredPGO>`, 필요 시 `GCHeapHardLimit`.
- **ReadyToRun** 퍼블리시 (`PublishReadyToRun`)로 JIT 메모리 감소.
- 썸네일 디코드 크기 256px → 오버레이 표시 크기(76px × DPI)에 맞게 축소.
- 시작 직후 `SetProcessWorkingSetSize(-1,-1)` 등 working set 트리밍은 숫자만 줄이는 미봉책이므로 마지막 수단.

## 2. 오버레이 위치 조절

현재: 주 모니터 작업 영역 오른쪽 아래 고정 (여백 16).

정해야 할 것 (사용자 결정 필요):
- 방식: (a) 트레이 메뉴에서 네 모서리 중 선택, (b) 트레이 "위치 이동 모드"로 클릭 통과를 잠시 끄고 드래그, (c) 둘 다
- 다중 모니터 지원 여부
- 설정 저장 위치: `%APPDATA%\NowPlayingOverlay\settings.json` 제안

구현 메모:
- `WindowPlacement`에 모서리 enum을 받는 함수 추가 (순수 함수 → 단위 테스트)
- 드래그 모드는 `ClickThrough`에 `WS_EX_TRANSPARENT` 해제/복원 함수 필요
- 저장된 위치가 현재 화면 밖이면(모니터 분리 등) 기본 위치로 복귀
