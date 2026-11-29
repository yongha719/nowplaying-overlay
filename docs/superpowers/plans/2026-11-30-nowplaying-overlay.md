# Now Playing Overlay Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A Windows tray app that shows the currently playing track (album art, title, artist) in a small semi-transparent, always-on-top, click-through overlay at the bottom-right of the screen.

**Architecture:** WPF app. An `ITrackSource` abstraction wraps Windows SMTC (`GlobalSystemMediaTransportControlsSessionManager`) and raises `TrackChanged`. An `OverlayViewModel` turns `TrackInfo?` into bindable properties and visibility, marshalling to the UI thread through an injected dispatcher. Pure helpers (placement, extended window style, thumbnail decode) are unit-tested; the window and tray are thin glue verified manually.

**Tech Stack:** C# / .NET 10 SDK, WPF, WinRT projection via Windows TFM, `System.Windows.Forms.NotifyIcon` for the tray, xUnit for tests.

**Spec:** `docs/superpowers/specs/2026-11-30-nowplaying-overlay-design.md`

## Global Constraints

- TargetFramework (app and tests): `net10.0-windows10.0.19041.0`
- App: `<UseWPF>true</UseWPF>`, `<UseWindowsForms>true</UseWindowsForms>` (NotifyIcon only), `<Nullable>enable</Nullable>`
- No NuGet packages in the app project. Tests may use `xunit`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`.
- Overlay size **340×96** DIPs, margin **16** DIPs from the work-area edges, bottom-right of the **primary** work area (`SystemParameters.WorkArea`).
- Background black, opacity **0.70** (apply to the background brush, not the whole window, so text stays crisp), corner radius **12**.
- Window: `WindowStyle=None`, `AllowsTransparency=True`, `Background=Transparent`, `Topmost=True`, `ShowInTaskbar=False`, `ShowActivated=False`.
- Click-through + hidden from Alt+Tab via extended style: add `WS_EX_TRANSPARENT (0x20) | WS_EX_LAYERED (0x80000) | WS_EX_TOOLWINDOW (0x80) | WS_EX_NOACTIVATE (0x8000000)`.
- Visibility: hidden when there is no current session or the title is empty/whitespace. **Paused tracks stay visible** (builder's call, avoids flicker on pause).
- Exit only via tray icon right-click → "종료". Tray tooltip: `Now Playing Overlay`.
- Not supported: exclusive-fullscreen games (document in README, do not work around).

## Review Focus

1. SMTC events (`CurrentSessionChanged`, `MediaPropertiesChanged`) fire on background threads → UI must update via dispatcher, never throw cross-thread exceptions. (Task 2 test: VM invokes property changes only through the injected dispatcher.)
2. Thumbnail missing, empty, or not a valid image → overlay shows with a placeholder (no art), never crashes. (Task 1 test: `TryDecode` returns null for null / empty / garbage bytes.)
3. Player closed / session switches to another app / current session becomes null → overlay hides or shows the new app's track; old session's event handlers are unsubscribed. (Task 2 tests for null → hidden; Task 3 step for unsubscribe.)
4. Very long title/artist (e.g. 200 chars, Korean/Japanese) → single line with `TextTrimming="CharacterEllipsis"`, layout does not grow beyond 340×96. (Task 4 manual check.)
5. Artist empty but title present (common for browser videos) → show title, artist line collapses. (Task 2 test.)

---

### Task 1: Solution scaffold + pure helpers

**Files:**
- Create: `NowPlayingOverlay.sln`, `.gitignore` (dotnet template), `README.md`
- Create: `src/NowPlayingOverlay/NowPlayingOverlay.csproj`
- Create: `src/NowPlayingOverlay/Core/TrackInfo.cs`
- Create: `src/NowPlayingOverlay/Core/WindowPlacement.cs`
- Create: `src/NowPlayingOverlay/Core/ClickThrough.cs`
- Create: `src/NowPlayingOverlay/Core/ThumbnailDecoder.cs`
- Test: `tests/NowPlayingOverlay.Tests/NowPlayingOverlay.Tests.csproj`, `tests/NowPlayingOverlay.Tests/HelperTests.cs`

**Interfaces:**
- Produces:
  - `public sealed record TrackInfo(string Title, string Artist, byte[]? Thumbnail);`
  - `public static class WindowPlacement { public static System.Windows.Point BottomRight(System.Windows.Rect workArea, System.Windows.Size size, double margin); }`
  - `public static class ClickThrough { public const int ExtraStyles = 0x20 | 0x80000 | 0x80 | 0x8000000; public static int ComputeExStyle(int current); public static void Apply(System.Windows.Window window); }`
  - `public static class ThumbnailDecoder { public static System.Windows.Media.Imaging.BitmapSource? TryDecode(byte[]? bytes); }` (returned bitmap is `Freeze()`d so it can cross threads)

- [ ] **Step 1:** `git init`, `dotnet new sln`, `dotnet new wpf -o src/NowPlayingOverlay`, `dotnet new xunit -o tests/NowPlayingOverlay.Tests`, add both to sln, add project reference tests → app. Set TFM/properties per Global Constraints in both csproj files.
- [ ] **Step 2: Write failing tests in `HelperTests.cs`**

```csharp
[Fact] public void BottomRight_places_window_inside_work_area_with_margin()
{
    var p = WindowPlacement.BottomRight(new Rect(0, 0, 1920, 1040), new Size(340, 96), 16);
    Assert.Equal(1920 - 340 - 16, p.X);
    Assert.Equal(1040 - 96 - 16, p.Y);
}
[Fact] public void BottomRight_respects_offset_work_area()   // taskbar on left/top
{
    var p = WindowPlacement.BottomRight(new Rect(100, 50, 1820, 1030), new Size(340, 96), 16);
    Assert.Equal(100 + 1820 - 340 - 16, p.X);
    Assert.Equal(50 + 1030 - 96 - 16, p.Y);
}
[Fact] public void ComputeExStyle_adds_flags_and_keeps_existing()
{
    Assert.Equal(0x100 | ClickThrough.ExtraStyles, ClickThrough.ComputeExStyle(0x100));
}
[Theory, InlineData(null), InlineData(new byte[0]), InlineData(new byte[] { 1, 2, 3, 4 })]
public void TryDecode_returns_null_for_invalid(byte[]? bytes) => Assert.Null(ThumbnailDecoder.TryDecode(bytes));
[Fact] public void TryDecode_decodes_png()   // generate a 2x2 PNG in-test via PngBitmapEncoder
{ /* encode, decode */ var bmp = ThumbnailDecoder.TryDecode(png); Assert.NotNull(bmp); Assert.True(bmp!.IsFrozen); }
```

- [ ] **Step 3:** Run `dotnet test` → FAIL (types missing).
- [ ] **Step 4:** Implement the four files. `ClickThrough.Apply` uses `WindowInteropHelper(window).Handle` with `GetWindowLong`/`SetWindowLong` (`GWL_EXSTYLE = -20`, P/Invoke in the same file). `TryDecode` uses `BitmapImage` with `CacheOption=OnLoad`, wraps in try/catch returning null.
- [ ] **Step 5:** Run `dotnet test` → PASS.
- [ ] **Step 6:** Commit `feat: scaffold solution and pure helpers`.

### Task 2: OverlayViewModel

**Files:**
- Create: `src/NowPlayingOverlay/Core/ITrackSource.cs`, `src/NowPlayingOverlay/OverlayViewModel.cs`
- Test: `tests/NowPlayingOverlay.Tests/OverlayViewModelTests.cs` (with a `FakeTrackSource`)

**Interfaces:**
- Consumes: `TrackInfo`, `ThumbnailDecoder.TryDecode`
- Produces:
  - `public interface ITrackSource : IDisposable { event Action<TrackInfo?>? TrackChanged; Task StartAsync(); }`
  - `public sealed class OverlayViewModel : INotifyPropertyChanged` — ctor `(ITrackSource source, Action<Action> dispatch)`; properties `string Title`, `string Artist`, `bool HasArtist`, `BitmapSource? AlbumArt`, `bool IsVisible`. Subscribes to `TrackChanged` in ctor; every state change runs inside `dispatch(...)`.

- [ ] **Step 1: Write failing tests**

```csharp
[Fact] public void Starts_hidden()                              => Assert.False(vm.IsVisible);
[Fact] public void Track_with_title_shows_overlay()             // Raise(new TrackInfo("Song","Band",null)) → IsVisible, Title=="Song", Artist=="Band", HasArtist
[Fact] public void Null_track_hides_overlay()                   // show then Raise(null) → !IsVisible
[Fact] public void Whitespace_title_hides_overlay()             // Raise(new TrackInfo("  ","Band",null)) → !IsVisible
[Fact] public void Empty_artist_sets_HasArtist_false()          // Raise(new TrackInfo("Song","",null)) → IsVisible && !HasArtist
[Fact] public void Invalid_thumbnail_gives_null_art_but_visible()// bytes {1,2,3} → AlbumArt==null, IsVisible
[Fact] public void Updates_go_through_dispatcher()              // dispatch = a => { calls++; a(); }; Raise(...) → calls >= 1; and with dispatch = _ => {} no property changes
```

- [ ] **Step 2:** `dotnet test` → FAIL.
- [ ] **Step 3:** Implement `ITrackSource` and `OverlayViewModel`. Decode thumbnail **before** calling `dispatch` (frozen bitmap is thread-safe).
- [ ] **Step 4:** `dotnet test` → PASS.
- [ ] **Step 5:** Commit `feat: overlay view model`.

### Task 3: SmtcTrackSource

**Files:**
- Create: `src/NowPlayingOverlay/Core/SmtcTrackSource.cs`

**Interfaces:**
- Consumes: `ITrackSource`, `TrackInfo`
- Produces: `public sealed class SmtcTrackSource : ITrackSource`

No unit tests (wraps OS API); verified in Task 4 manual check.

- [ ] **Step 1:** `StartAsync`: `GlobalSystemMediaTransportControlsSessionManager.RequestAsync()`, subscribe `CurrentSessionChanged`, attach to `GetCurrentSession()`, publish once.
- [ ] **Step 2:** Attaching to a session: **unsubscribe `MediaPropertiesChanged` from the previous session first**, then subscribe the new one. Null session → raise `TrackChanged(null)`.
- [ ] **Step 3:** Publish: `TryGetMediaPropertiesAsync()` → `Title`, `Artist` (null → `""`); thumbnail via `Thumbnail?.OpenReadAsync()` → read into `byte[]` (`AsStreamForRead()` + `CopyToAsync`). Wrap the whole publish in try/catch; on exception raise `TrackInfo` without thumbnail if title is known, else `null`. Never let an exception escape an event handler.
- [ ] **Step 4:** `Dispose` unsubscribes everything.
- [ ] **Step 5:** `dotnet build` → succeeds with 0 warnings related to this file. Commit `feat: SMTC track source`.

### Task 4: Overlay window, tray, and app wiring

**Files:**
- Modify: `src/NowPlayingOverlay/App.xaml` (remove `StartupUri`, set `ShutdownMode="OnExplicitShutdown"`), `App.xaml.cs`
- Create/replace: `src/NowPlayingOverlay/OverlayWindow.xaml`, `OverlayWindow.xaml.cs` (delete template `MainWindow.*`)
- Create: `src/NowPlayingOverlay/TrayIcon.cs`
- Modify: `README.md`

**Interfaces:**
- Consumes: everything above.
- Produces: `public sealed class TrayIcon : IDisposable` — ctor `(Action onExit)`; uses `SystemIcons.Application`, tooltip and menu per Global Constraints.

- [ ] **Step 1:** `OverlayWindow.xaml`: window properties per Global Constraints; root `Border` (CornerRadius 12, Background `#B3000000` = black @ 0.70, Padding 10); left 76×76 `Image` bound to `AlbumArt` (placeholder: dark-gray rounded rect when null); right `StackPanel` with Title (FontSize 16, SemiBold, white) and Artist (FontSize 13, `#CCFFFFFF`, collapsed when `!HasArtist`), both `TextTrimming="CharacterEllipsis"`, `TextWrapping="NoWrap"`. Window `Visibility` bound to `IsVisible` via `BooleanToVisibilityConverter`.
- [ ] **Step 2:** `OverlayWindow.xaml.cs`: in `SourceInitialized` call `ClickThrough.Apply(this)`; set `Left/Top` from `WindowPlacement.BottomRight(SystemParameters.WorkArea, new Size(340,96), 16)`.
- [ ] **Step 3:** `App.OnStartup`: create `SmtcTrackSource`, `OverlayViewModel(source, a => Dispatcher.BeginInvoke(a))`, window (DataContext = vm), `TrayIcon(onExit: () => { dispose all; Shutdown(); })`, then `await source.StartAsync()`. Single-instance guard via named `Mutex("NowPlayingOverlay.SingleInstance")` — second instance exits immediately.
- [ ] **Step 4:** README: what it does, `dotnet run --project src/NowPlayingOverlay`, exit via tray, exclusive-fullscreen limitation.
- [ ] **Step 5: Manual verification** (`dotnet run --project src/NowPlayingOverlay`):
  - Play a song in Spotify or YouTube in a browser → overlay appears bottom-right with art/title/artist within ~1s.
  - Skip track → overlay updates.
  - Pause → overlay stays; close the player → overlay hides.
  - Click on the overlay → the window behind receives the click; overlay not in Alt+Tab or taskbar.
  - Play a video with a 200-char title → ellipsis, size unchanged.
  - Tray → "종료" → process exits. Launching twice → only one overlay.
- [ ] **Step 6:** `dotnet test` → all PASS. Commit `feat: overlay window, tray, and wiring`.
