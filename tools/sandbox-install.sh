#!/usr/bin/env bash
# M7 check: installs the release zip into a clean, throwaway Rider sandbox, starts Rider and confirms the plugin
# loaded without errors, then runs the bundled wpfmac and designer host from the installed location.
# Usage: tools/sandbox-install.sh [path/to/rider-wpf-mac.zip]   (RIDER_APP overrides /Applications/Rider.app)
set -euo pipefail
cd "$(dirname "$0")/.."
ZIP=${1:-$(ls -t plugin/build/distributions/rider-wpf-mac-*.zip | head -1)}
RIDER_APP=${RIDER_APP:-/Applications/Rider.app}
SANDBOX=$(mktemp -d -t rider-wpf-mac-sandbox)
PLUGINS="$SANDBOX/plugins"
LOG="$SANDBOX/log"
mkdir -p "$SANDBOX/config" "$SANDBOX/system" "$PLUGINS" "$LOG"
# Rider starts child processes (the ReSharper backend) that also use the sandbox: stop them all, keep the exit status
cleanup() {
  local status=$?
  set +e
  [[ -n "${RIDER_PID:-}" ]] && kill "$RIDER_PID" 2>/dev/null
  pkill -f "$SANDBOX" 2>/dev/null
  for _ in $(seq 1 20); do pgrep -f "$SANDBOX" >/dev/null || break; sleep 0.5; done
  pkill -9 -f "$SANDBOX" 2>/dev/null
  [[ -n "${RIDER_PID:-}" ]] && kill -9 "$RIDER_PID" 2>/dev/null
  rm -rf "$SANDBOX" 2>/dev/null
  exit $status
}
trap cleanup EXIT

echo "== install $ZIP into $PLUGINS"
unzip -q "$ZIP" -d "$PLUGINS"
ls "$PLUGINS"/rider-wpf-mac/lib/rider-wpf-mac-*.jar >/dev/null

cat > "$SANDBOX/idea.properties" <<PROPS
idea.config.path=$SANDBOX/config
idea.system.path=$SANDBOX/system
idea.plugins.path=$PLUGINS
idea.log.path=$LOG
PROPS
# skip first-run consent dialogs, as the IntelliJ Platform Gradle Plugin's runIde does
grep -v '^-Xmx' "$RIDER_APP/Contents/bin/rider.vmoptions" > "$SANDBOX/rider.vmoptions" || true
printf '%s\n' -Xmx2g -Djb.consents.confirmation.enabled=false '-Djb.privacy.policy.text=<!--999.999-->' -Didea.trust.all.projects=true >> "$SANDBOX/rider.vmoptions"

echo "== start Rider with the sandbox"
RIDER_PROPERTIES="$SANDBOX/idea.properties" RIDER_VM_OPTIONS="$SANDBOX/rider.vmoptions" \
  "$RIDER_APP/Contents/MacOS/rider" >"$SANDBOX/stdout.txt" 2>&1 &
RIDER_PID=$!
for _ in $(seq 1 120); do
  grep -q "Loaded custom plugins" "$LOG/idea.log" 2>/dev/null && break
  sleep 1
done
sleep 10 # let extensions initialize so their errors reach the log
grep -m1 "Loaded custom plugins" "$LOG/idea.log" | tee "$SANDBOX/loaded.txt"
grep -qE "WPF on Mac \((dev\.riderwpfmac, )?0\.1\.1\)" "$SANDBOX/loaded.txt" || { echo "FAIL: plugin not loaded"; tail -50 "$LOG/idea.log"; exit 1; }
if grep -E "ERROR|PluginException" "$LOG/idea.log" | grep -i -E "riderwpfmac|WPF on Mac"; then
  echo "FAIL: plugin errors in idea.log"; exit 1
fi
echo "plugin loaded, no plugin errors"

echo "== bundled wpfmac builds a sample from the installed location"
dotnet "$PLUGINS/rider-wpf-mac/wpfmac/wpfmac.dll" build samples/Hello/Hello.csproj | tail -1 | grep -q "wpfmac-output: "
test -f "$PLUGINS/rider-wpf-mac/wpfmac/WpfMac.Snap.dll"

echo "== bundled designer host renders from the installed location"
python3 -I - "$PLUGINS/rider-wpf-mac/host/Host.dll" "$PWD/samples/Hello" <<'PY'
import json, subprocess, sys
host, sample = sys.argv[1], sys.argv[2]
p = subprocess.Popen(["dotnet", host], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, text=True)
def call(i, method, params=None):
    p.stdin.write(json.dumps({"jsonrpc": "2.0", "id": i, "method": method, "params": params}) + "\n"); p.stdin.flush()
    return json.loads(p.stdout.readline())
assert call(1, "initialize")["result"]["protocolVersion"] == 1
state = call(2, "session/open", {"version": 1, "primaryFileName": "MainWindow.xaml",
    "projectAssemblyPath": f"{sample}/bin/librewpf/Debug/net10.0-windows/Hello.dll",
    "files": [{"fileName": "MainWindow.xaml", "kind": "Source", "text": open(f"{sample}/MainWindow.xaml").read()}]})["result"]
assert state["render"]["width"] == 400 and not state["render"]["stale"], state["diagnostics"]
call(3, "shutdown"); p.wait(10)
print("rendered", state["render"]["width"], "x", state["render"]["height"])
PY
echo "== sandbox install check passed"
