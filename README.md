# Darkshot

Offline, minimalist screenshot tool for Windows. PrintScreen → select → annotate → copy / save / pin.
Native AOT + raw Win32: a few MB of RAM idle, zero CPU, no network code. Full requirements: [docs/PRD.md](docs/PRD.md).

## Prerequisites

| Tool | Why |
|---|---|
| .NET SDK 10+ (`global.json` rolls forward) | build and test |
| Visual Studio **Desktop development with C++** workload (or Build Tools for VS with MSVC + Windows SDK) | Native AOT needs the MSVC linker for `dotnet publish` (not for build or tests) |
| Git Bash | runs `publish.sh` and `coverage.sh` |

`vpk` (Velopack CLI) and `reportgenerator` are local tools pinned in `.config/dotnet-tools.json`. The scripts run `dotnet tool restore` themselves.

## Repo layout

```
src/Darkshot/                  the app (single WinExe project, feature folders)
  Program.cs                   entry point + manual wiring
  App/ Capture/ Overlay/ Annotations/ Output/ Pin/ Settings/ Logging/ Native/
  NativeMethods.txt            Win32 APIs CsWin32 generates (add a name here to use it)
tests/Darkshot.Tests/          unit tests
tests/Darkshot.Integration.Tests/  real Win32/GDI/WIC/file system, launches the exe
tests/Darkshot.Perf.Tests/     BenchmarkDotNet benchmarks + footprint budget tests
assets/                        icon.ico, tray.ico, splash.png (tools/make-icons.ps1 regenerates them)
releases/                      latest installer only (committed)
docs/PRD.md                    product requirements
publish.sh / coverage.sh       packaging / coverage gate
```

## Build and run

```bash
dotnet build Darkshot.slnx          # must be zero warnings (Sonar + .editorconfig)
dotnet run --project src/Darkshot   # JIT debug run; tray icon appears, right-click → Exit
```

The debug run uses the JIT runtime, so its memory use is **not** representative. Measure footprint only on the published AOT exe.

## Tests

```bash
dotnet test Darkshot.slnx                                   # everything (footprint tests skip if not published)
dotnet test tests/Darkshot.Tests                            # unit
dotnet test tests/Darkshot.Integration.Tests                # integration (close any running Darkshot first)
./coverage.sh                                               # unit + integration coverage, fails below 80%
```

Integration tests use the real desktop: they overwrite the clipboard, briefly show windows and the Save, colour and folder dialogs, and write a test-only `Darkshot.IntegrationTests` value under HKCU `Run` (removed afterwards). Leave the mouse and keyboard alone while they run.

Performance:

```bash
dotnet publish src/Darkshot -c Release -r win-x64 -o artifacts/publish
dotnet test tests/Darkshot.Perf.Tests --filter TestCategory=Footprint   # RAM / CPU / size / startup budgets vs the AOT exe
dotnet run -c Release --project tests/Darkshot.Perf.Tests -- --filter '*'   # BenchmarkDotNet micro-benchmarks
```

The footprint tests run the exe as a fresh install: they move `%APPDATA%\darkshot\settings.json` aside for the run and put it back afterwards.

## Pack (build the installer)

```bash
./publish.sh --version 1.0.0        # add --skip-tests only when you know why
```

Steps:
1. Unit and integration tests.
2. Native AOT publish to `artifacts/publish/Darkshot.exe` (prints the size).
3. Footprint tests against that exe.
4. `vpk pack` with the dark splash and violet progress bar into `artifacts/releases/`.
5. Replaces `releases/` with the latest `Darkshot-win-Setup.exe`, `Darkshot-X.Y.Z-full.nupkg` and `releases.win.json`.

Bump the version on every pack so installs are traceable (Setup also reinstalls the same version). Commit `releases/` after a successful pack.

## Install and update

- **Install:** run `releases/Darkshot-win-Setup.exe`. It installs per user to `%LOCALAPPDATA%\Darkshot` (no admin), adds a Start menu shortcut, turns on "Start with Windows" (first install only; change it in Options) and starts the app.
- **Update:** run a newer `releases/Darkshot-win-Setup.exe`. It closes a running Darkshot itself, replaces the installed version in place and keeps the settings (`%APPDATA%\darkshot`). The app has no update check and no version UI by design.
- Silent install or update (no splash, no auto-start): `Darkshot-win-Setup.exe --silent`.

## Uninstall

Windows Settings → Apps → Installed apps → Darkshot → Uninstall. This also removes the "Start with Windows" entry. Settings and logs in `%APPDATA%\darkshot` and `%LOCALAPPDATA%\darkshot` are kept. Delete those folders for a clean removal.

## Conventions

- Feature folders and plain classes. No DI container, Generic Host or Microsoft.Extensions.Logging: each would cost more RAM than the whole idle budget.
- Win32 goes through CsWin32 with `allowMarshaling: false` (blittable, AOT-safe). Window procedures are `[UnmanagedCallersOnly]` static methods.
- Analyzers: SonarAnalyzer.CSharp everywhere, root `.editorconfig`, nullable warnings as errors, zero-warning build.
- Tests: NUnit 4 + Moq. Classes are named `<Subject>Tests`, methods `Method_Condition_Result`, with `Assert.EnterMultipleScope()` for multiple asserts.
- Comments explain *why*, never *what*.

## License

[MIT](LICENSE).