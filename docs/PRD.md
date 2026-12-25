# Darkshot — Product Requirements

Status: Draft v1 · Owner: project author · Last updated: 2026-12-18

## 1. Overview

Darkshot is a fast, fully **offline** screenshot tool for Windows. Press PrintScreen, select an area of the frozen screen, annotate it, then copy, save or pin it. The interaction model follows the familiar "select, then mini toolbars" pattern of tools like Lightshot. Darkshot is dark-themed, has no internet features, and uses noticeably less memory and CPU.

- Platform: Windows 10 1903+ / Windows 11, x64.
- No network code at all: no upload, telemetry, update check or crash reporting. The app never opens a socket.

## 2. Goals and non-goals

### Goals (measurable)

| # | Goal | Budget | How it is measured |
|---|---|---|---|
| G1 | Idle memory | ≤ 6 MB private bytes (M1: 3.5 MB; M8: 3.7 MB) | `IdleFootprintTests`, Process Explorer |
| G2 | Idle CPU | ~0% (≤ 50 ms CPU per 10 s; M1: 0 ms) | `IdleFootprintTests` |
| G3 | Hotkey → overlay visible, first frame painted | < 130 ms (4K, 2 monitors; M2: 51–68 ms on 1× 1080p without the first paint; 0.9.11: 80–125 ms on 1× 1920×1200 with it, the layered window being painted before it shows; 2×4K not yet measured) | `IdleFootprintTests` (real hotkey message to the AOT exe) + `CaptureBenchmarks` |
| G4 | Memory after capture closes | back to within +1 MB of idle (M8: +0.6 MB after region, fullscreen, window and repeat captures, pin and Options) | `IdleFootprintTests`; every capture ends with an aggressive compacting GC plus a working-set trim, because its multi-MB buffers sit on the large-object heap a normal GC rarely visits |
| G5 | Binary size | `Darkshot.exe` ≤ 5 MB (M1: 1.3 MB; M8: 1.8 MB) | `IdleFootprintTests` (fails the release above budget) |
| G6 | Overlay responsiveness | per mouse move incl. repaint (median, Release): ≤ 2 ms drawing a pen, marker or eraser stroke, no growth along a long stroke (last quarter ≤ 2× first + 0.5 ms); ≤ 6.5 ms dragging the selection over drawings (0.9.6: ~0.7–1 ms and ~3.7–5.3 ms on 1920×1200) | `OverlayResponsivenessTests` (fails the release above budget) |
| G6 | Startup to tray icon | < 150 ms (M1: 45–65 ms warm; M8: 60–68 ms) | `IdleFootprintTests` (second launch; the first is slowed by Defender scanning the new exe) |

### Non-goals

Upload, cloud, sharing links, "search similar", accounts, telemetry, an in-app updater, video or GIF recording, scrolling capture, OCR, cross-platform builds, and localization (English only in v1).

## 3. Technical constraints

- C# on .NET 10, compiled with **Native AOT** into a single native exe. No JIT and no runtime load at startup.
- Raw Win32 and GDI through **CsWin32**, with marshaling disabled (blittable, AOT-safe). No WinForms, WPF, MAUI or GDI+ (`System.Drawing.Common`) in the app. The BCL value types `System.Drawing.Point/Size/Rectangle` are fine and used for geometry. Annotations and toolbar icons use a small built-in anti-aliased rasterizer (strokes as distance-field capsules, one coverage mask per shape) that writes straight into the buffered-paint DIB and the exported image, so there is no Direct2D or GDI+ to load.
- Images are encoded with **WIC** (built into Windows): PNG, JPEG and BMP.
- Settings are stored as JSON through a source-generated `System.Text.Json` context (AOT-safe, no reflection).
- Per-Monitor-V2 DPI awareness (`app.manifest`).
- No DI container, no Generic Host and no Microsoft.Extensions.Logging (each costs MBs). Plain classes are wired in `Program.cs`, and logging uses the small `FileLog`.
- Code structure: one project with **feature folders** (`App/`, `Capture/`, `Overlay/`, `Annotations/`, `Output/`, `Pin/`, `Settings/`, `Native/`, `Logging/`). Plain readable classes, no clean-architecture layers.

## 4. Functional requirements

### 4.1 Tray

- FR-T1: Tray icon (dark, original logo) with the tooltip "Darkshot".
- FR-T2: **Left-click** starts a region capture.
- FR-T3: **Right-click** opens the menu: Capture region · Capture fullscreen · Capture window · Options · Exit (as in Lightshot). Shortcuts are shown right-aligned.
- FR-T4: When Explorer restarts (`TaskbarCreated`), the icon is added back.
- FR-T5: Single instance per user session (named mutex). A second launch exits silently.
- FR-T6: First run (no settings file yet): one balloon says the app lives in the tray, names the region hotkey and points at right-click → Options. Setup starts the app with no window, so without it nothing visible happens after install. Every balloon shows the Darkshot icon, not the stock info/warning glyph. The notification header shows it too: Windows 11 takes the header icon from the app identity, so the app runs under an explicit AppUserModelID (`Darkshot`), registered by Setup in `HKCU\Software\Classes\AppUserModelId\Darkshot` with the tray icon and removed on uninstall. Under the Velopack shortcut's identity, the header icon came out colour-inverted.

### 4.2 Hotkeys

- FR-H1: Global hotkeys via `RegisterHotKey` (not a keyboard hook, so there is no per-keystroke cost).
- FR-H2: Defaults, all rebindable in Options:

| Action | Default |
|---|---|
| Region capture | PrintScreen |
| Fullscreen capture (monitor under the cursor) | Shift+PrintScreen |
| Active window capture | Alt+PrintScreen |
| Repeat last region | Ctrl+PrintScreen |

- FR-H3: If a hotkey is already taken by another app (e.g. Lightshot holds Shift+PrintScreen), Options refuses only a hotkey the user just changed, inline; an unchanged one stays unregistered, as at startup, and never blocks saving the rest. At startup, and after Options closes when a hotkey newly fails, one tray balloon lists the hotkeys that are taken.
- FR-H4: If Windows 11's "Use the Print Screen key to open Snipping Tool" setting is explicitly on (`HKCU\Control Panel\Keyboard\PrintScreenKeyForSnippingEnabled = 1`), a startup balloon explains how to turn it off. It shows once; the settings file remembers that it was shown.

### 4.3 Capture modes

- FR-C1 **Region**: freeze all monitors in one `BitBlt` of the virtual screen and show the overlay (§5). The user drags to select.
- FR-C2 **Fullscreen**: captures the monitor under the cursor (setting "Fullscreen target": that monitor or all monitors, default the monitor). It goes straight to output (copy, plus auto-save if enabled), with no overlay and no dimmed copy. M5: 76–133 ms from hotkey to clipboard for 1920×1200, mostly PNG encoding.
- FR-C3 **Active window**: captures the foreground window's DWM extended frame bounds (no invisible border, no shadow), clipped to the screen; a maximized window is clipped to its monitor's work area. The pixels come from the screen, so anything on top of the window is included. If the desktop or taskbar is in front, it falls back to FR-C2. Goes straight to output.
- FR-C4 **Repeat last region**: opens the overlay with the last copied or saved selection already placed (screen coordinates, clipped if monitors changed); with no previous region it is a normal region capture.
- FR-C5 **Include cursor**: an option (default off, toggled in Options) that draws the cursor with its hotspot into the captured bitmap, for every mode.
- FR-C6: Multiple monitors, mixed DPI and negative virtual-screen coordinates must all be correct.

### 4.4 Selection (region overlay)

- FR-S1: The frozen screenshot is shown with a dark dim (about 50%). The selection area is shown undimmed.
- FR-S2: Drag to create the selection. Only the 8 handle boxes resize it; dragging inside it or on its border line moves it (as in Lightshot). Arrow keys nudge by 1 px (Shift+arrow: 10 px).
- FR-S3: A size label (`W × H`) sits at the top-left corner of the selection.
- FR-S4: A **magnifier loupe** (on by default, a checkbox in Options) near the cursor while selecting shows a zoomed pixel grid with the cursor's row and column lined in violet and its pixel in a bold violet square with a dark outline, readable on white and dark (default 8×, 120 px; both set in Options: 4/6/8/12/16× and Small 100 / Medium 120 / Large 180 px; never narrower than 100 px so the text fits), cursor coordinates and the hex color under the cursor. It hides once the selection is done.
- FR-S5: Esc closes the overlay at once, with or without a selection, and discards any text being typed (as in Lightshot). Right-click opens a menu at the cursor (as in Lightshot): Copy (Ctrl+C) · Save (Ctrl+S) · Pin to screen · Select fullscreen (Ctrl+A: the monitor under the cursor) · Clear selection (Del: drawings stay) · Cancel (Esc). Without a selection only Select fullscreen and Cancel are enabled. While text is being typed, right-click cancels the text instead, and Ctrl+A and Del edit the text.
- FR-S6: Double-click inside the selection copies and closes (same as Enter).
- FR-S7: While selecting, and with the filled rectangle (no stroke width to show), the cursor is Darkshot's own crosshair: a white core with a dark outline and an open centre, sized for the DPI, so it shows on white and on the dim alike.

### 4.5 Annotations

- FR-A1 tools: **Pen** (P), **Line** (L), **Arrow** (A), **Rectangle** (R), **Filled rectangle** (F), **Ellipse** (O), **Triangle** (apex at the top middle of the dragged box), **Marker / highlighter** (M, freehand, 40% opacity, 4× the stroke width; overlapping parts of one stroke do not darken), **Text** (T), **Eraser** (E, rubs out what was drawn under it back to the screenshot, 4× the stroke width; later drawings go over it). Pressing a tool key or tool button again goes back to moving the selection. With a tool active, dragging anywhere (inside the selection or over the dim) draws; the handles still resize it and the border still moves it. Annotations stay visible over the dim, as in Lightshot; only the part inside the selection is copied, saved or pinned.
- FR-A1a: Pen, marker and eraser strokes are smoothed while drawn: hand tremor is averaged out (more for wider strokes) and a curve runs through the result. The stroke always reaches the cursor and does not change shape on release.
- FR-A2: Color: the swatch button opens the native color dialog (`ChooseColor`) with 8 presets in its custom slots. The last color (default red `#FF3B30`) and width are remembered across restarts (settings file).
- FR-A3: Stroke width: mouse wheel while a tool is active (1–20 px, default 3), shown as "Width N" in the size label for 1 s. With a stroke tool the cursor is only a circle (white ring, dark outline), with no crosshair or pointer, wherever a click would draw. Its inside is exactly the stroke width.
- FR-A4: Shift constrains a line or arrow to 45° steps, a rectangle or ellipse to a square or circle, and a triangle to equilateral.
- FR-A5: Text tool: click to place inline text (typed straight onto the overlay with a caret, no EDIT control), Enter or clicking away commits, right-click cancels (Esc closes the overlay, FR-S5). Like a text box: click or drag in the text to place the caret or select, double-click selects a word, Left/Right/Home/End move the caret (with Shift they select), Ctrl+A selects all, typing replaces the selection, Backspace/Delete delete. The text sits in a thin violet frame; dragging the frame moves the text. With the text tool, clicking a finished text reopens it for editing in its own colour and size (one undo step if it changed). While typing, letter keys type instead of switching tools. The font (Segoe UI semibold, grayscale anti-aliasing so no ClearType fringes are baked in) follows the stroke width.
- FR-A6: Undo (Ctrl+Z) and redo (Ctrl+Y / Ctrl+Shift+Z) without a limit while the overlay is open; reopened text and erasing undo like any other change.
- FR-A7: Annotations are stored as vector shapes and only flattened into pixels on output.
- FR-A8: Moving or resizing the selection after annotating keeps the annotations at their screen positions.

### 4.6 Output

- FR-O1 **Copy** (Ctrl+C, Enter, double-click inside the selection, toolbar): copies the flattened image to the clipboard (bottom-up 32bpp CF_DIB, plus a registered "PNG" format that browsers and chat apps prefer) and closes the overlay. If another app holds the clipboard, Darkshot retries for ~250 ms, then shows an error balloon.
- FR-O2 **Save** (Ctrl+S, toolbar): opens the native Save dialog (`GetSaveFileName`, which shows the same Explorer dialog as `IFileSaveDialog` with far less COM) in the last-used folder (first time: the save folder), with the filename from the pattern and the configured format preselected. The extension typed or the filter chosen decides the format. As in Lightshot, the overlay stays on screen under the dialog and closes only once the file is saved; Cancel returns to it with the selection kept. A failed write shows an error balloon and copies the image to the clipboard instead, so the shot is never lost.
- FR-O3 **Auto-save** (option): every copy also writes the file to the save folder silently.
- FR-O4 **Pin** (toolbar, no shortcut): turns the result into a pinned window (§4.7) and closes the overlay. Like copy and save, it becomes the "last region" for FR-C4.
- FR-O5 Formats: PNG (default), JPEG with quality 0–100 (default 90; the Options box takes at most 3 digits and turns anything above 100 into 100 as you type), BMP. Encoded with the WIC codecs built into Windows (24bpp; screenshots carry no useful alpha), so the exe ships no image library.
- FR-O6 Filename pattern tokens: `{yyyy} {MM} {dd} {HH} {mm} {ss} {n}`. `{n}` takes the lowest free number. Default `Screenshot_{yyyy}-{MM}-{dd}_{HH}-{mm}-{ss}` (a settings file still holding the pre-0.9.12 default `Darkshot_…` moves to it). Without `{n}`, a name collision appends `_1`, `_2`, and so on: nothing is ever overwritten. Characters invalid in file names are dropped; a pattern that ends up empty falls back to `Screenshot`.

### 4.7 Pin to screen

- FR-P1: A borderless, always-on-top tool window that shows the image (annotations included) at 1:1 physical pixels, exactly where it was captured, with a 1 px violet border so it is not mistaken for the real screen. Moving it to a monitor with another DPI keeps 1:1.
- FR-P2: Drag anywhere to move it (the whole pin is a caption for Windows, except its buttons while visible).
- FR-P3: On hover a small strip appears in the top-right corner: **Edit**, **Copy**, **Save**, **×**. Edit reopens the image in the region overlay at the same spot, already selected, to draw on, copy, save or pin again; the pin is hidden meanwhile and comes back if the overlay is closed without output. Copy and Save act as in the overlay. Close with Esc (it takes focus when created), a double-click or the ×. A pin too narrow for all four drops buttons from the left, never the ×. No right-click/system menu.
- FR-P4: Any number of pins at once. Each releases its bitmap on close (M6: a 300×200 pin costs ~0.25 MB, fully returned).

### 4.8 Options

One small native dialog, opened from the tray menu:

| Setting | Default |
|---|---|
| Hotkeys (4, see FR-H2) | as listed |
| Image format | PNG |
| JPEG quality | 90 |
| Save folder | `Pictures\Darkshot` |
| Filename pattern | see FR-O6 |
| Auto-save on copy | off |
| Include cursor | off |
| Magnifier zoom / size | 8× / Medium (120 px) |
| Fullscreen target | monitor under the cursor |
| Start with Windows | on (HKCU `Run` key) |

- FR-OP1: Changes apply on OK. Cancel discards them.
- FR-OP2: Settings live in `%APPDATA%\darkshot\settings.json` (readable JSON, comments allowed, unknown keys ignored, out-of-range values fall back). A corrupt file falls back to the defaults, logs a warning and is overwritten on the next save; a missing file is a normal first run. Writes go to a temporary file that is then swapped in.
- FR-OP3: Each hotkey row has a checkbox (unticked = no hotkey; the field greys out and keeps its combination, or shows the default if none was set) and a field that works like a text box: sunken edge, a caret while focused, held modifiers shown live ("Ctrl+Shift+") until the key is pressed. Keys: PrintScreen, letters, digits, F1–F24, the numpad (except Enter and NumLock), Home, End, Insert, Delete, PageUp, PageDown and arrows. A letter, main-row digit, arrow or Delete needs Ctrl, Alt or Win (a bare key or Shift+key would be lost to every app). Duplicates and combinations another app holds are shown in red beside the field; nothing is applied until all are fixed (FR-H3). While Options is open, Darkshot's hotkeys are paused, so PrintScreen can be recorded.
- FR-OP4: "Start with Windows" is the HKCU `Run` value itself, not a copy in the settings file. The first install turns it on; reinstalls and updates leave the user's choice; uninstall removes it. Dev builds (`dotnet run`) never touch it.
- FR-OP5: The annotation colour and width, and the "Snipping Tool hint shown" flag, are stored in the same file but are not in the dialog.

## 5. UI / UX — very minimalist

- Nothing over the capture except: the dim, the selection border (2 px violet `#8B5CF6` 4 px dashes on a dark track, solid corners), the handles (hollow 9 px squares: a violet ring with a dark outline, the screenshot showing through), the size label, the loupe and **two compact icon-only toolbars**.
- **Vertical toolbar** (right of the selection), Photoshop-style groups: **Freehand** (Pen, Marker) · **Lines** (Arrow, Line) · **Shapes** (Rectangle, Filled rectangle, Ellipse, Triangle) · Text · Eraser · Color swatch. A group button shows its active or last-used tool and a small corner triangle; a click picks that tool (or turns it off when it is already active), and holding it (300 ms) opens a flyout row of the group's tools beside the bar (away from the selection, flipped at the monitor edge). Click a tool in the flyout, or hold, drag onto it and release; clicking anywhere else closes it.
- **Horizontal toolbar** (below the selection): Undo · Pin · Copy · Save · Close.
- The toolbars flip to the other side or inside the selection when they would leave the monitor. They never cross monitor edges. As in Lightshot they hide while anything is dragged: the selection being created, moved or resized, a stroke or shape being drawn, text being moved or selected.
- Dark theme: toolbar background `#1E1E24`, icons `#E6E6EB`, active tool in violet, 28 px buttons, 1 px separators, no labels.
- Tooltips show the name and shortcut, e.g. "Arrow (A)"; a group adds "· hold for more". On a pin the hovered button is highlighted the same way as on the toolbars.
- All icons are drawn by Darkshot itself (simple monochrome glyphs). No third-party or Lightshot assets.
- The app icon, tray icon and installer splash show the logo `assets/logo.svg`: a low-poly white arrow with a dark outline. `tools/make-icons.ps1` renders it with Edge (headless) and writes `assets/icon.ico`, `tray.ico` and `splash.png`.

## 6. Keyboard map (overlay)

| Key | Action |
|---|---|
| Esc | Close the overlay |
| Enter / Ctrl+C | Copy and close |
| Ctrl+S | Save as |
| Ctrl+A / Del | Select the whole monitor / clear the selection |
| Right-click | Menu: copy, save, pin, select fullscreen, clear selection, cancel |
| Ctrl+Z / Ctrl+Y | Undo / redo |
| P M L A R F O T E | Pick a tool (Triangle: from the Shapes flyout) |
| Arrows / Shift+Arrows | Nudge the selection 1 / 10 px |
| Mouse wheel | Stroke width |

## 7. Non-functional requirements

- NFR-1 Repainting: only invalidate dirty rectangles (the strips between the old and new selection outlines, the toolbar, loupe and brush areas); each changed rectangle is painted on its own into the overlay's own copy of its frame, and the box around them is handed to the compositor whole as a layered window (UpdateLayeredWindow), straight after the input that changed it, so drags never trail the mouse. Painting the window's own surface (WM_PAINT and blits) let the compositor present frames missing part of the latest update, so the far sides of a fast-growing rectangle blinked off. During a drag, paints are paced to the display (one per composition), since a real mouse moves several times per frame. Never redraw the full virtual screen or the whole selection on mouse move.
- NFR-2 Memory: delete all HBITMAPs and DCs when the overlay or a pin closes, then call `SetProcessWorkingSetSize(-1, -1)` to return to the idle budget (G4).
- NFR-3 Idle: the main thread blocks in `GetMessage`. No timers, polling or background threads while idle.
- NFR-4 No admin rights needed. Runs `asInvoker`.
- NFR-5 Logging: per-launch file `%LOCALAPPDATA%\darkshot\logs\darkshot-<timestamp>.log`, keeping the newest 10. Release logs Warning and above, Debug logs Information and above.
- NFR-6 Crash safety: unhandled exceptions are logged and the overlay is torn down so the screen is never left frozen.

## 8. Edge cases

| Case | Expected behaviour |
|---|---|
| Windows 11 PrintScreen opens Snipping Tool | First-run balloon with the setting path. Other hotkeys still work. |
| Elevated (admin) window focused | The hotkey may not fire over it. Documented limitation (fixing it needs UIAccess signing). |
| Exclusive-fullscreen game | `BitBlt` may return black. Documented. DXGI fallback is a v2 item (§12). |
| HDR monitor | Capture may look washed out. Documented. |
| Monitor plugged or unplugged while idle | The next capture re-reads the monitor layout. Nothing is cached. |
| Monitor change while the overlay is open | Close the overlay safely. |
| Secure desktop (UAC prompt, lock screen) | No capture, no crash. |
| Settings file corrupt | Defaults plus a logged warning (FR-OP2). |
| Save folder missing or not writable | Create it. If that fails, show an error balloon and keep the image on the clipboard. |
| Setup.exe run while Darkshot is running | Velopack Setup kills the running copy, then replaces it in place (verified with Velopack 1.2.161). |

## 9. Quality and tests

Tooling matches the author's other .NET projects:
- SonarAnalyzer.CSharp on every project, a root `.editorconfig` (file-scoped namespaces as an error), selected nullable warnings as errors, and a **zero-warning build**.
- NUnit 4 + Moq, `<Subject>Tests` classes, `Method_Condition_Result` names, `Assert.EnterMultipleScope()`.
- `coverage.sh` merges unit and integration coverage with an **80% line and branch gate**.

| Suite | Project | Covers |
|---|---|---|
| Unit | `tests/Darkshot.Tests` | Selection geometry and handles, toolbar placement and flipping, filename pattern, settings defaults and serialization, undo/redo stack, hotkey parsing, log rotation |
| Integration | `tests/Darkshot.Integration.Tests` | Real GDI capture of a known window, every frame presented to the monitor while a rectangle grows fast shows all four sides (Desktop Duplication), WIC encode/decode round trip (PNG/JPEG/BMP), clipboard round trip, settings file IO incl. corrupt file, hotkey register and conflict, autostart registry, launching the exe (single instance) |
| Perf | `tests/Darkshot.Perf.Tests` | BenchmarkDotNet (capture, encode, overlay frame render, annotation flatten). **Footprint tests** run against the published AOT exe: idle private bytes (G1), idle CPU (G2), memory after capture (G4) |

`publish.sh` runs the unit and integration tests first, then the footprint tests against the freshly published exe. A failure stops packaging.

## 10. Packaging and update

- Velopack is used **only as the installer**: `Darkshot-win-Setup.exe` with a custom dark splash (`assets/splash.png`) and violet progress bar. It installs per user to `%LOCALAPPDATA%\Darkshot` (no admin) and adds a Start menu shortcut only (no desktop icon).
- The app does **not** reference the Velopack SDK (it would add about 4.4 MB to the exe). `App/InstallerHooks` answers the `--veloapp-*` hook arguments Setup sends and exits at once.
- `./publish.sh --version X.Y.Z` produces the installer in `artifacts/releases/`. Installers are not committed.
- Releases come from `.github/workflows/release.yml` on every push to `main`: the version is bumped from the conventional commits since the last `v*` tag, the unit tests and the G5 size check run, and the Velopack output is published as a GitHub release `vX.Y.Z`. Integration and footprint tests stay local (`publish.sh`): they need an idle real desktop and stable timings.
- **Update** = run the `Darkshot-win-Setup.exe` of a newer GitHub release, which replaces the installed version in place. There is no in-app update check; Options shows the version in gray beside OK/Cancel.
- Uninstall via Windows "Installed apps". The autostart key is removed on uninstall (`--veloapp-uninstall` in `InstallerHooks`, M7).

## 11. Milestones

| M | Scope | Done when |
|---|---|---|
| M0 ✅ | Repo skeleton, tooling, tray stub, packaging | Build has zero warnings, tests are green, and Setup.exe installs |
| M1 ✅ | Tray menu, hotkeys, AOT idle baseline | G1, G2 and G6 measured and passing |
| M2 ✅ | Capture, overlay, selection, handles, size label, magnifier | Region capture visible < 130 ms (G3) |
| M3 ✅ | Copy, save, formats, filename pattern | FR-O1, O2, O5, O6 |
| M4 ✅ | Annotation tools, color, width, undo/redo, both toolbars | FR-A*, §5 |
| M5 ✅ | Fullscreen, active window, repeat region, include cursor | FR-C2 to C5 |
| M6 ✅ | Pin to screen | FR-P* |
| M7 ✅ | Options dialog, settings file, autostart, auto-save | §4.8 |
| M8 ✅ | Perf budgets enforced (G4), packaging polish, first-run balloon | All goals green in `publish.sh` |

## 12. Open questions

None.

### Decided

- A DXGI capture fallback for exclusive-fullscreen games is a v2 item. Lightshot has none either, and loading the GPU driver for it would leave idle memory well over G4 after the first such capture.
- Fullscreen and Active window captures stay instant: straight to the clipboard, no editor.
- The magnifier can be turned off, and its zoom and size are configurable (FR-S4).
- License: MIT.