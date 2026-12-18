#!/usr/bin/env bash
# Runs unit + integration tests with coverage, merges both Cobertura reports and enforces a line+branch threshold.
# Merging matters: each suite covers a different slice, only their union is the real number.
# Usage: ./coverage.sh [threshold, default 80]
set -euo pipefail

THRESHOLD="${1:-80}"
# Relative paths on purpose: reportgenerator's ** glob mishandles Git-Bash /c/ paths.
cd "$(dirname "${BASH_SOURCE[0]}")"

PROJECTS=(
  "tests/Darkshot.Tests/Darkshot.Tests.csproj"
  "tests/Darkshot.Integration.Tests/Darkshot.Integration.Tests.csproj"
)

rm -rf cov coverage-report
dotnet tool restore

for proj in "${PROJECTS[@]}"; do
  echo "==> $proj"
  dotnet test "$proj" --nologo --settings coverlet.runsettings \
    --collect:"XPlat Code Coverage" --results-directory cov
done

dotnet reportgenerator "-reports:cov/**/coverage.cobertura.xml" \
  "-targetdir:coverage-report" "-reporttypes:Html;TextSummary;Cobertura"

sed -n '1,40p' coverage-report/Summary.txt

read_rate() { grep -m1 -oE "$1=\"[0-9.]+\"" coverage-report/Cobertura.xml | grep -oE '[0-9.]+'; }
LINE=$(awk "BEGIN{printf \"%.1f\", $(read_rate line-rate)*100}")
BRANCH=$(awk "BEGIN{printf \"%.1f\", $(read_rate branch-rate)*100}")

echo ""
echo "Merged coverage - line ${LINE}% / branch ${BRANCH}% (threshold ${THRESHOLD}%)"

if awk "BEGIN{exit !($LINE < $THRESHOLD || $BRANCH < $THRESHOLD)}"; then
  echo "FAIL: below ${THRESHOLD}% threshold."
  exit 1
fi
echo "PASS"