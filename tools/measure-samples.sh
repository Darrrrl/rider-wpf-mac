#!/usr/bin/env bash
# Builds every sample through LibreWPF, runs it RUNS times with the snapshot hook and prints a Markdown table
# (median startup to first rendered frame, median working set). Screenshots go to docs/screenshots/.
set -euo pipefail
cd "$(dirname "$0")/.."
RUNS=${RUNS:-3}
dotnet build host/WpfMac.Cli -v q -nologo >/dev/null
CLI=host/WpfMac.Cli/bin/Debug/net10.0/wpfmac
OUT=$(mktemp -d)
mkdir -p docs/screenshots
echo "| Sample | Result | Startup to first frame (median ms) | Working set (median MB) | Managed heap (MB) |"
echo "| --- | --- | --- | --- | --- |"
for proj in samples/*/*.csproj; do
  name=$(basename "$proj" .csproj)
  for i in $(seq 1 "$RUNS"); do
    if ! "$CLI" run "$proj" --snap "$OUT/$name.$i.png" --exit-after-snap >"$OUT/$name.$i.log" 2>&1; then
      echo "| $name | FAIL (see log) | | | |"; continue 2
    fi
  done
  cp "$OUT/$name.1.png" "docs/screenshots/$name.png"
  python3 -I - "$OUT" "$name" "$RUNS" <<'PY'
import json, statistics, sys
out, name, runs = sys.argv[1], sys.argv[2], int(sys.argv[3])
r = [json.load(open(f"{out}/{name}.{i}.png.json")) for i in range(1, runs + 1)]
med = lambda k: statistics.median(x[k] for x in r)
print(f"| {name} | renders | {med('StartupMs'):.0f} | {med('WorkingSetMb'):.0f} | {med('ManagedMb'):.0f} |")
PY
done
