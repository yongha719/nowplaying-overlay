# Session Priority Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let the user choose from the tray menu which media app the overlay follows — "자동 (재생 중인 앱 우선)" by default, or pin one app — persisted across restarts, with a dedicated tray icon.

**Architecture:** Selection logic becomes a pure function (`SessionSelector`) over immutable `SessionSnapshot`s. `SmtcTrackSource` changes from following `GetCurrentSession()` to tracking **all** SMTC sessions, recording a monotonically increasing "became Playing" sequence per session, and re-running the selector on every session/playback/properties change. Settings are a small JSON file (`SettingsStore`). The tray menu is rebuilt on each open from a pure `TrayMenuBuilder` model. `OverlayViewModel`, `OverlayWindow`, `DominantColor`, `MarqueePlan` are unchanged.

**Tech Stack:** unchanged (C# / .NET 10, WPF, WinForms `NotifyIcon`, xUnit). JSON via `System.Text.Json` (in-box).

**Spec:** `docs/superpowers/specs/2026-11-30-session-priority-design.md` (earlier specs still apply to everything this one doesn't change)

## Global Constraints

- Branch `feature/session-priority` off `main`.
- No new NuGet packages.
- Settings file: `%APPDATA%\NowPlayingOverlay\settings.json`, shape `{ "mode": "auto" | "pinned", "pinnedAppId": string | null }`. Missing/corrupt/unknown mode → `SourceSettings.Default` (auto). Save failures are swallowed (in-memory settings still apply).
- Menu labels (exact): `자동 (재생 중인 앱 우선)`, `{이름} 고정`, `{이름} 고정 (꺼짐)`, `종료`. Separator between app items and `종료`.
- Display name: `Windows.ApplicationModel.AppInfo.GetFromAppUserModelId(id).DisplayInfo.DisplayName`; on any failure → fallback (strip trailing `.exe`, case-insensitive; empty → the raw id).
- Pinned app not running → overlay hidden (publish `null`), never falls back to another app.
- Tray icon: music-note glyph drawn in code (no image files), tooltip unchanged `Now Playing Overlay`.
- Keep v1 rule: paused session that is still selected stays visible.

## Review Focus

1. Pinned app quits → overlay hides; relaunch → overlay returns without user action. (Task 1 selector tests + Task 3 manual.)
2. Selected session removed → its event handlers are unsubscribed and selection recomputes; no handler left on a dead session. (Task 3: `SessionsChanged` path; covered by `ReplaceSessionAsync`-style unsubscribe-throws test.)
3. Ties (two Playing sessions with same sequence, e.g. both already playing at startup) → deterministic: Windows current session first, then ordinal `Key` order. (Task 1 test.)
4. `settings.json` unreadable / unwritable / garbage → no crash, auto mode. (Task 2 tests.)
5. Events from many sessions on different threads → all state changes and selection run under the existing `gate` lock; stale publishes are dropped by the existing revision check. (Task 3 step.)

---

### Task 1: SessionSelector

**Files:**
- Create: `src/NowPlayingOverlay/Core/SourceSettings.cs`, `src/NowPlayingOverlay/Core/SessionSelector.cs`
- Test: `tests/NowPlayingOverlay.Tests/SessionSelectorTests.cs`

**Interfaces:**
- Produces:
  - `public enum SourceMode { Auto, Pinned }`
  - `public sealed record SourceSettings(SourceMode Mode, string? PinnedAppId) { public static SourceSettings Default { get; } = new(SourceMode.Auto, null); }`
  - `public sealed record SessionSnapshot(string Key, string AppId, bool IsPlaying, long PlayingSequence);` — `PlayingSequence` = value of a global counter when the session last became Playing (0 = never observed).
  - `public static class SessionSelector { public static string? Select(IReadOnlyList<SessionSnapshot> sessions, SourceSettings settings, string? lastShownKey, string? windowsCurrentKey); }` returns the chosen `Key` or `null` (= hide).

Rules (spec "동작 규칙"): candidate set = all sessions (Auto) or sessions with `AppId == PinnedAppId` (Pinned; ordinal-ignore-case). Then: (1) Playing candidates → max `PlayingSequence`, tie → `windowsCurrentKey` if among the tied, else smallest `Key` ordinal; (2) else `lastShownKey` if in candidates; (3) else `windowsCurrentKey` if in candidates; (4) else `null`. Pinned with empty candidate set → `null`.

- [ ] **Step 1: Write failing tests**

```csharp
[Fact] Auto_prefers_most_recently_started_playing()      // A playing seq 3, B playing seq 5 → "B"
[Fact] Auto_playing_beats_last_shown_paused()            // A paused (last shown), B playing seq 1 → "B"   (the YouTube→Spotify bug)
[Fact] Auto_no_playing_keeps_last_shown()                // A paused, B paused, last "A", current "B" → "A"
[Fact] Auto_no_playing_last_gone_uses_windows_current()  // last "X" (absent), current "B" → "B"
[Fact] Auto_nothing_returns_null()                       // empty list → null
[Fact] Tie_prefers_windows_current_then_key_order()      // A,B playing seq 0; current "B" → "B"; current null → "A"
[Fact] Pinned_shows_pinned_app_even_if_paused()          // pinned "Spotify.exe": Spotify paused, Chrome playing → Spotify key
[Fact] Pinned_app_absent_returns_null()                  // pinned "Spotify.exe", only Chrome → null
[Fact] Pinned_appid_match_is_case_insensitive()          // pinned "spotify.exe", session AppId "Spotify.exe" → selected
[Fact] Pinned_with_two_sessions_of_same_app_uses_auto_rules_inside() // two Chrome sessions, one playing → playing one
```

- [ ] **Step 2:** `dotnet test --filter SessionSelectorTests` → FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** `dotnet test` → all PASS.
- [ ] **Step 5:** Commit `feat: session selector`.

### Task 2: SettingsStore, display names, tray menu model

**Files:**
- Create: `src/NowPlayingOverlay/Core/SettingsStore.cs`, `src/NowPlayingOverlay/Core/AppDisplayName.cs`, `src/NowPlayingOverlay/Core/TrayMenuBuilder.cs`
- Test: `tests/NowPlayingOverlay.Tests/SettingsStoreTests.cs`, `tests/NowPlayingOverlay.Tests/TrayMenuBuilderTests.cs`

**Interfaces:**
- Consumes: `SourceSettings`, `SourceMode`
- Produces:
  - `public sealed class SettingsStore { public SettingsStore(string path); public static string DefaultPath { get; } public SourceSettings Load(); public void Save(SourceSettings settings); }` — `Save` creates the directory; all IO/JSON exceptions swallowed.
  - `public static class AppDisplayName { public static string Resolve(string appId); internal static string Fallback(string appId); }`
  - `public sealed record TrayMenuItem(string Label, bool Checked, SourceSettings Select);`
  - `public static class TrayMenuBuilder { public static IReadOnlyList<TrayMenuItem> Build(SourceSettings current, IReadOnlyList<string> runningAppIds, Func<string, string> displayName); }` — first item = auto; then one item per distinct running app id (ordinal-ignore-case, ordered by display name); if pinned app not running, append it with ` (꺼짐)`. `종료` and the separator are added by `TrayIcon`, not here.

- [ ] **Step 1: Write failing tests**

```csharp
// SettingsStoreTests (use a temp dir per test)
[Fact] Load_missing_file_returns_default()
[Fact] Save_then_Load_roundtrips_pinned()          // (Pinned, "Spotify.exe")
[Fact] Load_garbage_returns_default()              // file "{not json"
[Fact] Load_unknown_mode_returns_default()         // {"mode":"weird"}
[Fact] Load_pinned_without_id_returns_default()    // {"mode":"pinned","pinnedAppId":null}
[Fact] Save_to_unwritable_path_does_not_throw()    // path under a file (e.g. "<tempfile>\\x\\settings.json")
// TrayMenuBuilderTests  (displayName = id => AppDisplayName.Fallback(id))
[Fact] Auto_item_first_and_checked_in_auto()       // labels[0] == "자동 (재생 중인 앱 우선)", Checked
[Fact] One_item_per_app_deduplicated()             // ["Spotify.exe","chrome","Chrome"] → "chrome 고정"/"Spotify 고정" (2 app items)
[Fact] Pinned_running_app_is_checked()             // pinned "Spotify.exe" → "Spotify 고정" Checked, auto unchecked
[Fact] Pinned_missing_app_is_listed_as_off()       // pinned "Spotify.exe", running [] → last label "Spotify 고정 (꺼짐)", Checked
[Fact] Item_Select_values_are_correct()            // auto item Select == Default; app item Select == (Pinned, id)
[Theory] Fallback_strips_exe("Spotify.exe","Spotify"), ("chrome","chrome"), ("X.EXE","X"), (".exe",".exe")
```

- [ ] **Step 2:** `dotnet test` → new tests FAIL.
- [ ] **Step 3:** Implement. JSON: `System.Text.Json` with camelCase and `JsonStringEnumConverter(JsonNamingPolicy.CamelCase)`; any exception in `Load` → `Default`.
- [ ] **Step 4:** `dotnet test` → all PASS.
- [ ] **Step 5:** Commit `feat: settings store and tray menu model`.

### Task 3: Multi-session SmtcTrackSource

**Files:**
- Modify: `src/NowPlayingOverlay/Core/SmtcTrackSource.cs`
- Test: `tests/NowPlayingOverlay.Tests/SmtcTrackSourceTests.cs` (keep existing tests passing; adapt `ReplaceSessionAsync` test if that helper is renamed, keeping the "unsubscribe throws → still continues" assertion)

**Interfaces:**
- Consumes: `SessionSelector`, `SessionSnapshot`, `SourceSettings`
- Produces (on `SmtcTrackSource`, not on `ITrackSource`):
  - ctor `SmtcTrackSource(SourceSettings initial)` (keep a parameterless ctor = `Default` for existing tests)
  - `public IReadOnlyList<string> RunningAppIds { get; }` — distinct `SourceAppUserModelId`s of current sessions (thread-safe snapshot)
  - `public void ApplySettings(SourceSettings settings)` — re-selects and publishes immediately

- [ ] **Step 1:** Track all sessions: on start and on `SessionsChanged`, diff `manager.GetSessions()` against tracked entries (match by reference); for new sessions subscribe `PlaybackInfoChanged` + `MediaPropertiesChanged`; for removed ones unsubscribe (exceptions swallowed). Each entry gets a stable `Key` (`"s" + incrementing int`).
- [ ] **Step 2:** Playing sequence: global `long` counter; when an entry's `GetPlaybackInfo().PlaybackStatus` transitions to `Playing`, set its sequence to `++counter`. At start, sessions already Playing get sequence 0 (tie rule picks Windows current — spec insight).
- [ ] **Step 3:** On any change (sessions, playback, properties, `CurrentSessionChanged`, `ApplySettings`): under `gate`, build snapshots, call `SessionSelector.Select(..., lastShownKey, windowsCurrentKey)`. If the result key differs from last shown, or the change was a properties change of the selected session, publish via the existing `PublishAsync` + revision mechanism. `null` → publish `null`. Update `lastShownKey` only when non-null.
- [ ] **Step 4:** `Dispose` unsubscribes every tracked session and the manager events.
- [ ] **Step 5:** `dotnet test` → all PASS. Commit `feat: track all media sessions with selectable priority`.

### Task 4: Tray menu, icon, wiring

**Files:**
- Modify: `src/NowPlayingOverlay/TrayIcon.cs`, `src/NowPlayingOverlay/App.xaml.cs`, `README.md`
- Create: `src/NowPlayingOverlay/TrayIconArt.cs`

**Interfaces:**
- Consumes: `SettingsStore`, `TrayMenuBuilder`, `AppDisplayName.Resolve`, `SmtcTrackSource.RunningAppIds/ApplySettings`
- Produces:
  - `TrayIcon(Func<IReadOnlyList<TrayMenuItem>> getItems, Action<SourceSettings> onSelect, Action onExit)` — rebuilds `ContextMenuStrip` items in its `Opening` event: one `ToolStripMenuItem` per `TrayMenuItem` (`Checked` → radio look via `CheckState`), separator, `종료`.
  - `internal static class TrayIconArt { public static Icon Create(); }` — 32×32, white "♪" (Segoe UI Symbol / Segoe Fluent fallback) on a transparent background with a 1px dark outline so it reads on light and dark taskbars; dispose the GDI handle with `DestroyIcon` when the tray icon is disposed.

- [ ] **Step 1:** `App.OnStartup`: `var store = new SettingsStore(SettingsStore.DefaultPath); var settings = store.Load(); source = new SmtcTrackSource(settings);` tray `getItems = () => TrayMenuBuilder.Build(settings, source.RunningAppIds, AppDisplayName.Resolve)`; `onSelect = s => { settings = s; store.Save(s); source.ApplySettings(s); }`.
- [ ] **Step 2:** Implement `TrayIconArt` and the new `TrayIcon` ctor.
- [ ] **Step 3:** README: tray menu section (자동 / 고정 / 꺼짐), settings file location.
- [ ] **Step 4:** `dotnet test` → all PASS.
- [ ] **Step 5: Manual check** (`dotnet run --project src/NowPlayingOverlay`, Spotify + YouTube in a browser):
  - Tray icon shows a music note, distinguishable from other icons.
  - Auto: play Spotify → Spotify shown; play YouTube → YouTube; pause YouTube, play Spotify → **Spotify** (the original bug).
  - Pin Spotify → only Spotify shown even while YouTube plays; quit Spotify → overlay hides, menu shows `Spotify 고정 (꺼짐)`; relaunch Spotify and play → overlay returns.
  - Restart the app → pinned choice is kept.
  - Back to 자동 → follows playing app again.
- [ ] **Step 6:** Commit `feat: tray source menu and icon`.
