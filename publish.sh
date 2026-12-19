#!/usr/bin/env bash
# Build a Darkshot installer: test -> Native AOT publish -> Velopack pack -> copy the latest release into releases/.
#
# Usage: ./publish.sh --version 1.0.0 [--skip-tests]
#
# Output: releases/Darkshot-win-Setup.exe (+ the full nupkg and releases.win.json Velopack needs to update in place).
# Installing a newer Setup.exe over an existing install replaces it; there is no in-app updater.
set -euo pipefail

VERSION=""
SKIP_TESTS="false"
while [[ $# -gt 0 ]]; do
  case "$1" in
    --version) VERSION="$2"; shift 2 ;;
    --skip-tests) SKIP_TESTS="true"; shift ;;
    *) echo "Unknown argument: $1" >&2; exit 2 ;;
  esac
done
[[ "$VERSION" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || { echo "--version X.Y.Z is required" >&2; exit 2; }

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$ROOT"
PUBLISH_DIR="artifacts/publish"
PACK_DIR="artifacts/releases"
RELEASES_DIR="releases"
PACK_ID="Darkshot"   # Velopack install identity: changing it makes a new Setup.exe install side by side instead of updating.
ACCENT="#8B5CF6"

if [[ "$SKIP_TESTS" != "true" ]]; then
  echo "==> Tests (unit + integration)"
  dotnet test tests/Darkshot.Tests/Darkshot.Tests.csproj -nologo
  dotnet test tests/Darkshot.Integration.Tests/Darkshot.Integration.Tests.csproj -nologo
fi

# The ILCompiler's VS lookup calls a bare `vswhere.exe`; when it's not on PATH the error text gets glued onto the linker command.
VS_INSTALLER="$(cygpath -u "$(printenv 'ProgramFiles(x86)')")/Microsoft Visual Studio/Installer"
[[ -x "$VS_INSTALLER/vswhere.exe" ]] && export PATH="$PATH:$VS_INSTALLER"

echo "==> Native AOT publish $VERSION"
rm -rf "$PUBLISH_DIR"
dotnet publish src/Darkshot/Darkshot.csproj -c Release -r win-x64 -p:Version="$VERSION" -o "$PUBLISH_DIR" -nologo
# Debug symbols are useful locally but would ship inside the installer.
rm -f "$PUBLISH_DIR"/*.pdb
echo "    Darkshot.exe: $(( $(stat -c %s "$PUBLISH_DIR/Darkshot.exe") / 1024 )) KB"

if [[ "$SKIP_TESTS" != "true" ]]; then
  echo "==> Footprint tests against the published exe"
  dotnet test tests/Darkshot.Perf.Tests/Darkshot.Perf.Tests.csproj -c Release -nologo --filter "TestCategory=Footprint" --logger "console;verbosity=detailed"
fi

echo "==> Velopack pack"
dotnet tool restore >/dev/null
rm -rf "$PACK_DIR"
dotnet vpk pack --packId "$PACK_ID" --packTitle "Darkshot" --packVersion "$VERSION" --packDir "$PUBLISH_DIR" \
  --mainExe Darkshot.exe --channel win --icon assets/icon.ico --shortcuts StartMenuRoot \
  --splashImage assets/splash.png --splashProgressColor "$ACCENT" -o "$PACK_DIR"

echo "==> Copy latest release to $RELEASES_DIR/"
rm -rf "$RELEASES_DIR"
mkdir -p "$RELEASES_DIR"
cp "$PACK_DIR/$PACK_ID-win-Setup.exe" "$PACK_DIR/$PACK_ID-$VERSION-full.nupkg" "$PACK_DIR/releases.win.json" "$RELEASES_DIR/"

echo "Done: $RELEASES_DIR/$PACK_ID-win-Setup.exe ($VERSION)"