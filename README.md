<p align="center">
  <img src="assets/logo.svg" alt="" width="128" height="128">
</p>

<h1 align="center">Darkshot</h1>

A screenshot tool for Windows, inspired by Lightshot but built for performance. It is fully offline, with no upload, account or telemetry, so a screenshot can never be published to the internet by accident.

**Windows only:** Windows 10 (version 1903 or later) or Windows 11, 64-bit (x64).

| Feature | What it does |
|---|---|
| Capture | Region, full monitor, active window, or repeat the last region |
| Draw | Pen, highlighter, line, arrow, rectangle, filled rectangle, ellipse, triangle, text and eraser, with undo/redo |
| Magnifier | Zoomed pixel grid next to the cursor for precise selection |
| Copy | To the clipboard, ready to paste anywhere |
| Save | PNG, JPEG or BMP, with optional auto-save to a folder |
| Pin | Keeps the screenshot on top of other windows |

<br>

![A region selected over a landscape photo, annotated with a rectangle, an arrow and text, with the toolbars beside it](docs/images/showcase-annotate.jpg)

![The Shapes group opened into a row of tools, next to an ellipse and a highlighter stroke](docs/images/showcase-tools.jpg)

<sub>Photos by Julian Lupyan, CC0, via Wikimedia Commons: [Urbino at late sunset](https://commons.wikimedia.org/wiki/File:Landscape_South_of_Urbino,_Taken_from_Parco_della_Resistenza_at_Late_Sunset.jpg), [Emilia-Romagna](https://commons.wikimedia.org/wiki/File:Landscape_in_Emilia-Romagna.jpg).</sub>

## Install

1. Download [`Darkshot-win-Setup.exe`](https://github.com/TEGTO/darkshot/releases/latest/download/Darkshot-win-Setup.exe) from the [latest release](https://github.com/TEGTO/darkshot/releases/latest).
2. Run it. You do not need admin rights, .NET or anything else: the app is a single native exe.
3. If Windows SmartScreen warns about an unknown publisher (the installer is not code-signed), click **More info → Run anyway**.

Setup installs Darkshot for the current user, adds a Start menu shortcut, turns on "Start with Windows" and starts the app. Look for the Darkshot icon in the tray.

For a silent install (no splash, no auto-start): `Darkshot-win-Setup.exe --silent`.

### Update

Download and run the `Darkshot-win-Setup.exe` from a newer release. It closes Darkshot, replaces it and keeps your settings. The app does not check for updates itself.

### Uninstall

Windows Settings → Apps → Installed apps → Darkshot → Uninstall. Your settings and logs stay in `%APPDATA%\darkshot` and `%LOCALAPPDATA%\darkshot`. Delete those folders for a clean removal.

## Use

| Hotkey | Action |
|---|---|
| PrintScreen | Select a region |
| Shift+PrintScreen | Capture the whole monitor under the cursor |
| Alt+PrintScreen | Capture the active window |
| Ctrl+PrintScreen | Repeat the last region |

Change hotkeys and other settings via right-click on the tray icon → **Options**.

- On Windows 11, if PrintScreen opens the Snipping Tool, turn off Settings → Accessibility → Keyboard → **Use the Print Screen key to open Snipping Tool**.
- A hotkey goes to whichever app starts first. If one is taken, Darkshot tells you so you can change it in Options.

## Compared with Lightshot

| | Darkshot 1.0.0 | Lightshot 5.5.0.7 |
|---|---|---|
| Hotkey to selection screen (median of 15) | 61 ms | 91 ms |
| Memory while selecting (working set) | 61.5 MB | 52.0 MB |
| Idle private memory | 3.6 MB | 28.7 MB |
| Idle working set | 12.9 MB | 30.6 MB |
| Idle working set after a capture | 1.3 MB | 43.2 MB |
| Idle threads / handles | 3 / 173 | 9 / 249 |
| Idle CPU | 0 | 0 |
| Installed app size | 1.9 MB | 4.0 MB |

Memory while selecting is higher in Darkshot because it keeps extra screen copies for faster drawing, and frees them on close.

<sub>For illustration only: measured on a single machine with simple scripts, not proper benchmarks. Both apps are light and fast, and the difference has no noticeable impact on everyday use.</sub>

## Build it yourself

### Prerequisites

- Windows 10 1903+ / 11, x64
- [.NET SDK 10](https://dotnet.microsoft.com/download) or later
- The MSVC C++ toolset, which the native build links with: Visual Studio with the **Desktop development with C++** workload, or the standalone [Build Tools for Visual Studio](https://visualstudio.microsoft.com/downloads/) with the same workload (no IDE)

### Build the installer

From the repo folder, in any bash shell:

```bash
./publish.sh --version 1.0.0
```

This runs the tests, builds the native exe and creates the installer in `artifacts/releases/Darkshot-win-Setup.exe`. Install it as described above. Use a higher version number for each build so it installs as an update.

The tests use the real desktop (clipboard, windows, dialogs), so leave the mouse and keyboard alone while they run. Add `--skip-tests` to build without them.

Without bash, run the same steps by hand:

```bash
dotnet publish src/Darkshot -c Release -r win-x64 -p:Version=1.0.0 -o artifacts/publish
dotnet tool restore
dotnet vpk pack --packId Darkshot --packTitle Darkshot --packVersion 1.0.0 --packDir artifacts/publish --mainExe Darkshot.exe --channel win --icon assets/icon.ico --shortcuts StartMenuRoot --splashImage assets/splash.png --splashProgressColor "#8B5CF6" -o artifacts/releases
```

The installer is then in `artifacts/releases/Darkshot-win-Setup.exe`.

## License

[MIT](LICENSE).
