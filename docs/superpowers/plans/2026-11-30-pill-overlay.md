# Pill Overlay Redesign Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the v1 bottom-right 340×96 black card with a small top-center pill whose background is the album art's dominant color, with a thin light border and a ping-pong marquee for long text.

**Architecture:** Two new pure helpers in `Core/` — `DominantColor` (extract + adjust) and `MarqueePlan` (keyframes) — plus `WindowPlacement.TopCenter`. `OverlayViewModel` gains color properties computed off the UI thread from the already-frozen bitmap. `OverlayWindow` XAML is rewritten; code-behind recenters on width change and drives the marquee storyboard. `SmtcTrackSource`, `TrayIcon`, `ClickThrough`, `App` are unchanged.

**Tech Stack:** unchanged (C# / .NET 10, WPF, xUnit).

**Spec:** `docs/superpowers/specs/2026-11-30-pill-overlay-design.md` (v1 spec `2026-11-30-nowplaying-overlay-design.md` still applies for everything this one doesn't change)

## Global Constraints

- Work on a new branch `feature/pill-overlay` off `main`.
- No new NuGet packages. TFM stays `net10.0-windows10.0.19041.0`.
- Pill: height **36**, CornerRadius **18**, padding left **4** / right **14**, gap **8**, MaxWidth **280**, `SizeToContent="Width"`.
- Art: **28** diameter circle; placeholder fill `#3A3A3A`.
- Title 13px SemiBold `#FFFFFF`; artist text `· {Artist}` 12px, color = `DominantColor.ToTint(raw)`.
- Background brush: color = `DominantColor.ToBackground(raw)`, Opacity **0.82**. Border 1px `#24FFFFFF`.
- Fallback color `#282828` (no art, decode failure, grayscale art).
- Position: horizontal center of `SystemParameters.WorkArea`, top = `WorkArea.Top + 12`.
- Marquee: hold **1.5 s**, move at **30 px/s**, hold **1.5 s**, return, repeat forever. Only when text is wider than the viewport.
- Background color change animates over **300 ms**.
- Keep from v1: click-through ex-styles, Topmost, not in taskbar/Alt+Tab, hidden when no title, tray exit.

## Review Focus

1. Track change makes the window narrower/wider → must re-center (SizeToContent changes `ActualWidth` after layout). Task 3 test: short title then long title, `Left` recomputed both times.
2. Track change while marquee is running → restarts from x = 0; new track that fits → marquee stops and offset is 0. Task 3 test.
3. Color extraction runs on the SMTC thread → must work on a frozen bitmap off the UI thread. Task 1 test runs `Extract` inside `Task.Run`.
4. Odd thumbnails (1×1, non-square, `Gray8`/`Indexed8` formats, fully transparent) → no exception, sensible color. Task 1 tests.
5. Very bright (yellow) or very dark art → background still dark enough for white text (L ≤ 0.22), tint still light (L ≈ 0.85). Task 1 tests.

---

### Task 1: DominantColor

**Files:**
- Create: `src/NowPlayingOverlay/Core/DominantColor.cs`
- Test: `tests/NowPlayingOverlay.Tests/DominantColorTests.cs`

**Interfaces:**
- Produces:
  - `public static class DominantColor`
    - `public static readonly Color Fallback; // #282828`
    - `public static Color Extract(BitmapSource? bitmap)` — raw dominant color per spec steps 1–4; `Fallback` for null/failure/grayscale/fully transparent.
    - `public static Color ToBackground(Color raw)` — HSL clamp L ≤ 0.22, S ≤ 0.60.
    - `public static Color ToTint(Color raw)` — same H and S, L = 0.85.
    - `internal static (double H, double S, double L) ToHsl(Color c)` — H in [0,360), S/L in [0,1]; used by tests.

- [ ] **Step 1: Write failing tests** (build test bitmaps with `BitmapSource.Create(... PixelFormats.Bgra32 ...)` and `.Freeze()`)

```csharp
[Fact] Extract_null_returns_fallback                 => Assert.Equal(Color.FromRgb(0x28,0x28,0x28), DominantColor.Extract(null));
[Fact] Extract_solid_red_is_red                      // 64x64 #E03030 → H within 0±10, S > 0.5
[Fact] Extract_majority_saturated_beats_gray         // 75% #2060E0 + 25% #808080 → H within 220±15
[Fact] Extract_grayscale_returns_fallback            // gradient of grays → Fallback
[Fact] Extract_ignores_transparent_pixels            // half alpha=0 red, half opaque blue → blue hue
[Fact] Extract_fully_transparent_returns_fallback
[Theory] Extract_handles_odd_formats_and_sizes       // 1x1 Bgra32, 300x40 Bgra32, 32x32 Gray8, 32x32 Indexed8 → no throw
[Fact] Extract_works_off_ui_thread                   // frozen bitmap, await Task.Run(() => Extract(bmp)) → not Fallback for solid red
[Fact] ToBackground_darkens_bright_yellow            // #F2C230 → L <= 0.22 + 1e-3, S <= 0.60 + 1e-3, H within 45±10
[Fact] ToBackground_keeps_already_dark_color         // #282828 → equals input (±1 per channel)
[Fact] ToTint_is_light_same_hue                      // #C96A3B → L within 0.85±0.01, H within ToHsl(input).H ±2
```

- [ ] **Step 2:** `dotnet test --filter DominantColorTests` → FAIL (type missing).
- [ ] **Step 3:** Implement. Normalize with `FormatConvertedBitmap(..., PixelFormats.Bgra32, null, 0)`, scale with `TransformedBitmap(ScaleTransform)` to 32×32 (skip scaling when already ≤ 32), `CopyPixels`. Wrap the whole `Extract` in try/catch → `Fallback`. Hue buckets: 12 × 30°, weight = S × V (HSV). "Average saturation < 0.15" uses the unweighted mean HSV S of counted pixels.
- [ ] **Step 4:** `dotnet test` → all PASS.
- [ ] **Step 5:** Commit `feat: dominant color extraction`.

### Task 2: TopCenter placement, MarqueePlan, view model colors

**Files:**
- Modify: `src/NowPlayingOverlay/Core/WindowPlacement.cs`, `src/NowPlayingOverlay/OverlayViewModel.cs`
- Create: `src/NowPlayingOverlay/Core/MarqueePlan.cs`
- Test: `tests/NowPlayingOverlay.Tests/HelperTests.cs` (replace the two `BottomRight_*` tests), `tests/NowPlayingOverlay.Tests/MarqueePlanTests.cs`, `tests/NowPlayingOverlay.Tests/OverlayViewModelTests.cs`

**Interfaces:**
- Consumes: `DominantColor`, `ThumbnailDecoder`
- Produces:
  - `WindowPlacement.TopCenter(Rect workArea, double width, double top) -> Point` (remove `BottomRight`)
  - `public static class MarqueePlan { public const double Speed = 30; public static readonly TimeSpan Hold = TimeSpan.FromSeconds(1.5); public static IReadOnlyList<(TimeSpan At, double X)>? Create(double textWidth, double viewportWidth); }` — null when `textWidth <= viewportWidth`; otherwise 5 keyframes: `(0,0) (H,0) (H+t,-d) (2H+t,-d) (2H+2t,0)` where `d = textWidth - viewportWidth`, `t = d / Speed` seconds.
  - `OverlayViewModel` adds `Color Accent` (= `ToBackground(raw)`), `Color ArtistTint` (= `ToTint(raw)`), `string ArtistText` (`"· " + Artist` or `""`). All computed before `dispatch` and raised via `PropertyChanged` inside it. Null track keeps the last colors (window is hidden anyway).

- [ ] **Step 1: Write failing tests**

```csharp
// HelperTests
[Fact] TopCenter_centers_horizontally()        // (0,0,1920,1040), 200, 12 → (860, 12)
[Fact] TopCenter_respects_offset_work_area()   // (100,50,1820,1030), 280, 12 → (870, 62)
// MarqueePlanTests
[Fact] Create_returns_null_when_text_fits()    // (200, 224) and (224, 224) → null
[Fact] Create_builds_ping_pong_keyframes()     // (284, 224): d=60, t=2s → times 0,1.5,3.5,5,7 s; X 0,0,-60,-60,0
// OverlayViewModelTests
[Fact] Track_without_art_uses_fallback_colors()     // Accent == ToBackground(Fallback), ArtistTint == ToTint(Fallback)
[Fact] Track_with_red_art_sets_red_accent()         // PNG bytes of solid #E03030 → Accent == ToBackground(Extract(decoded))
[Fact] ArtistText_has_separator_or_is_empty()       // "Band" → "· Band"; "" → ""
```

- [ ] **Step 2:** `dotnet test` → new tests FAIL.
- [ ] **Step 3:** Implement the three changes.
- [ ] **Step 4:** `dotnet test` → PASS except existing `OverlayWindowTests` that assert v1 layout/placement (expected; fixed in Task 3). List which fail in the commit message body.
- [ ] **Step 5:** Commit `feat: top-center placement, marquee plan, accent colors`.

### Task 3: Pill window

**Files:**
- Modify: `src/NowPlayingOverlay/OverlayWindow.xaml`, `src/NowPlayingOverlay/OverlayWindow.xaml.cs`
- Test: `tests/NowPlayingOverlay.Tests/OverlayWindowTests.cs` (update v1 assertions; keep the `WithWindow`/`FlushDispatcher`/`FindText` helpers)

**Interfaces:**
- Consumes: `WindowPlacement.TopCenter`, `MarqueePlan.Create`, VM `Accent`/`ArtistTint`/`ArtistText`/`HasArtist`/`AlbumArt`/`Title`/`IsVisible`.
- Produces (for tests): named elements `Pill` (Border), `ArtPlaceholder` (Ellipse), `Art` (Ellipse with `ImageBrush`), `MarqueeViewport` (clipping container), `MarqueeText` (StackPanel holding `Title` and `Artist` TextBlocks, `RenderTransform` = `TranslateTransform`); `internal bool IsMarqueeRunning { get; }`.

- [ ] **Step 1: Update/write failing tests**

```csharp
[Fact] Window_visibility_follows_tracks_without_losing_binding()   // keep as is
[Fact] Pill_has_spec_shape_and_colors()       // Height 36, Pill.CornerRadius 18, BorderThickness 1, BorderBrush #24FFFFFF, Background SolidColorBrush Opacity 0.82; ActualWidth <= 280
[Fact] Native_window_keeps_click_through_and_top_center_placement()
    // ex-style mask 0x080800A0 kept; Left == WorkArea.Left + (WorkArea.Width - ActualWidth)/2 (±0.5); Top == WorkArea.Top + 12
[Fact] Window_recenters_when_track_changes_width()
    // Raise short title, flush, UpdateLayout → centered; Raise 200-char title → ActualWidth == 280 and centered again
[Fact] Long_text_runs_marquee_and_short_text_stops_it()
    // 200-char → IsMarqueeRunning, Title.TextTrimming == None, NoWrap; then "Hi" → !IsMarqueeRunning, TranslateTransform.X == 0
[Fact] Track_change_restarts_marquee_from_zero()
    // long A, let dispatcher run ~2.5s (or set storyboard time), long B → TranslateTransform.X == 0 right after change
[Fact] Empty_artist_collapses_and_invalid_art_shows_placeholder()
    // "Video","",{1,2,3} → Artist Collapsed, Art brush ImageSource null, ArtPlaceholder 28x28 visible
[Fact] Work_area_change_repositions_on_the_window_dispatcher()     // keep, update expected values to TopCenter
```

- [ ] **Step 2:** `dotnet test --filter OverlayWindowTests` → FAIL.
- [ ] **Step 3:** Rewrite XAML per Global Constraints. Text viewport max width = 280 − 4 − 28 − 8 − 14 − 2 = **224**. Text TextBlocks: `TextTrimming="None"`, `NoWrap`.
- [ ] **Step 4:** Code-behind:
  - `SizeChanged` and work-area change → `Left/Top = TopCenter(getWorkArea(), ActualWidth, 12)`.
  - After each `Title`/`ArtistText` change: measure `MarqueeText` (`Measure(∞)` → `DesiredSize.Width`), stop the current storyboard, reset X to 0, `MarqueePlan.Create(width, 224)`; if non-null start a `DoubleAnimationUsingKeyFrames` (`LinearDoubleKeyFrame` per plan point, `RepeatBehavior.Forever`) on the `TranslateTransform.X`.
  - `Accent` change → `ColorAnimation` 300 ms on the background brush color (first set: no animation).
- [ ] **Step 5:** `dotnet test` → all PASS.
- [ ] **Step 6: Manual check** (`dotnet run --project src/NowPlayingOverlay`): pill at top center; color matches album art; long YouTube title scrolls, pauses at both ends; next track recenters and color fades; click passes through; tray exit works.
- [ ] **Step 7:** Update README (position, look). Commit `feat: pill overlay window with marquee`.
