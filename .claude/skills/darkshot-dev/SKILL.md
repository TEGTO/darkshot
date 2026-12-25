---
name: darkshot-dev
description: Darkshot repo layout, architecture constraints, conventions, build/test/perf/pack commands. Trigger when writing, reviewing, building, testing or packaging Darkshot code.
---

# Darkshot development

Native AOT + raw Win32 screenshot tool. Budgets: a few MB RAM idle, zero CPU idle, no network code. Requirements and perf budgets: `docs/PRD.md`.

## Layout

```
src/Darkshot/                  the app (single WinExe project, feature folders)
  Program.cs                   entry point + manual wiring
  App/ Capture/ Overlay/ Annotations/ Output/ Pin/ Settings/ Logging/ Native/
  NativeMethods.txt            Win32 APIs CsWin32 generates (add a name here to use it)
tests/Darkshot.Tests/          unit tests
tests/Darkshot.Integration.Tests/  real Win32/GDI/WIC/file system, launches the exe
tests/Darkshot.Perf.Tests/     BenchmarkDotNet benchmarks + footprint budget tests
assets/                        icon.ico, tray.ico, splash.png (tools/make-icons.ps1 regenerates them)
.github/workflows/release.yml  auto-versioned GitHub release on push to main
publish.sh / coverage.sh       packaging / coverage gate
```

## Conventions

- Feature folders and plain classes. No DI container, Generic Host or Microsoft.Extensions.Logging: each would cost more RAM than the whole idle budget.
- Win32 goes through CsWin32 with `allowMarshaling: false` (blittable, AOT-safe). Window procedures are `[UnmanagedCallersOnly]` static methods.
- Analyzers: SonarAnalyzer.CSharp everywhere, root `.editorconfig`, nullable warnings as errors, zero-warning build.
- Tests: NUnit 4 + Moq. Classes `<Subject>Tests`, methods `Method_Condition_Result`, `Assert.EnterMultipleScope()` for multiple asserts.
- Comments explain *why*, never *what*.

## Tooling

- .NET SDK 10+ (`global.json` rolls forward). MSVC linker (VS C++ workload / Build Tools) needed only for `dotnet publish`.
- `publish.sh` and `coverage.sh` need bash; `publish.sh` uses `cygpath`, so Git Bash or MSYS2.
- `vpk` (Velopack CLI) and `reportgenerator` are local tools in `.config/dotnet-tools.json`; scripts run `dotnet tool restore` themselves.

## Build and run

```bash
dotnet build Darkshot.slnx          # must be zero warnings
dotnet run --project src/Darkshot   # JIT debug run; tray icon appears, right-click → Exit
```

The debug run uses JIT, so its memory use is not representative. Measure footprint only on the published AOT exe.

## Tests

```bash
dotnet test Darkshot.slnx                     # everything (footprint tests skip if not published)
dotnet test tests/Darkshot.Tests              # unit
dotnet test tests/Darkshot.Integration.Tests  # integration (close any running Darkshot first)
./coverage.sh                                 # unit + integration coverage, fails below 80%
```

Integration tests use the real desktop: overwrite the clipboard, briefly show windows and the Save, colour and folder dialogs, write a test-only `Darkshot.IntegrationTests` value under HKCU `Run` (removed afterwards). Mouse/keyboard must stay idle.

## Performance

```bash
dotnet publish src/Darkshot -c Release -r win-x64 -o artifacts/publish
dotnet test tests/Darkshot.Perf.Tests --filter TestCategory=Footprint        # RAM / CPU / size / startup budgets vs the AOT exe
dotnet run -c Release --project tests/Darkshot.Perf.Tests -- --filter '*'    # BenchmarkDotNet micro-benchmarks
```

Footprint tests run the exe as a fresh install: they move `%APPDATA%\darkshot\settings.json` aside and restore it afterwards.

## Pack

```bash
./publish.sh --version X.Y.Z        # --skip-tests only when you know why
```

Steps: unit + integration tests → AOT publish to `artifacts/publish/Darkshot.exe` (prints size) → footprint tests → `vpk pack` (dark splash, violet progress) into `artifacts/releases/` (`Darkshot-win-Setup.exe`, `Darkshot-X.Y.Z-full.nupkg`, portable zip, `releases.win.json`).

- Local packs are for testing; never commit installers. Releases come from CI: push conventional commits to `main` and `release.yml` bumps the version from the last `v*` tag (`feat` minor, `fix`/`perf` patch, `!`/`BREAKING CHANGE` major; other types release nothing), runs unit tests + G5 size check, and publishes the GitHub release.
- Bump the version on every local pack (Setup reinstalls the same version too, so untraceable otherwise).
- `PACK_ID` in `publish.sh` is the install identity: changing it installs side by side instead of updating.
- Installs per user to `%LOCALAPPDATA%\Darkshot`; settings in `%APPDATA%\darkshot`. No in-app update check by design; Options shows the version (gray, beside OK/Cancel).