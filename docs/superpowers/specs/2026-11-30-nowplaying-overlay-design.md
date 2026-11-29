# Now Playing Overlay — Design (short)

## Intent
현재 재생 중인 음악 정보를 화면 위에 반투명 오버레이로 항상 띄워두는 Windows 프로그램.
작업/게임 중에도 방해 없이 곁눈질로 곡 정보를 확인하는 것이 목적.

## Goals
- 재생 중인 곡의 **앨범아트 / 제목 / 아티스트** 표시
- **반투명** 배경, **항상 위**(Topmost)
- **클릭 통과**: 오버레이 위를 클릭해도 뒤 창으로 전달됨
- 곡이 바뀌면 자동 갱신 (Spotify, 브라우저 YouTube 등 SMTC 지원 앱 전부)

## Non-goals
- 재생/일시정지 등 컨트롤 버튼 (클릭 통과라 의미 없음)
- 가사 표시, OBS 브라우저 소스 출력
- 독점 전체화면 게임 위 표시 (Windows 제약상 불가 — 창 모드 전체화면에서만 동작)

## Anti-goals
- 무겁거나(상주 메모리 100MB+) 시선을 뺏는 큰 오버레이가 되는 것

## Approaches
1. **C# + WPF** ← 선택. SMTC(WinRT) 직접 호출, 투명/클릭통과 쉬움, 가벼움.
2. Electron — 디자인 자유롭지만 SMTC에 네이티브 브리지 필요, 무거움.
3. C# 콘솔 + 웹페이지(OBS) — 방송용엔 좋지만 내 화면 위에 뜨지 않음.

## Decided
- C# / WPF, `net10.0-windows10.0.19041.0`
- 곡 정보: `Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager`

## Builder's calls (변경 가능)
- 위치: 화면 **오른쪽 아래**, 크기 약 340×96
- 배경: 검정 계열, 불투명도 약 70%, 둥근 모서리
- 재생 중인 곡이 없으면 오버레이 **숨김**
- 종료 수단: **트레이 아이콘** 우클릭 → 종료 (클릭 통과라 창 자체로는 닫을 수 없음)
- 작업 표시줄에 표시 안 함, Alt+Tab 목록에서도 숨김
