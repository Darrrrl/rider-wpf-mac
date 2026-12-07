#!/usr/bin/env bash
# Build and test everything. Exit code 0 means green.
set -euo pipefail
cd "$(dirname "$0")"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

echo "== .NET: host and xaml-edit"
# -m:1: test projects share the samples' build output (and some tests touch it), so run them one after another
dotnet test rider-wpf-mac.slnx --nologo -v quiet -m:1

echo "== Plugin"
if [[ -z "${JAVA_HOME:-}" ]] && [[ -x /usr/libexec/java_home ]]; then
  JAVA_HOME=$(/usr/libexec/java_home -v 21) && export JAVA_HOME
fi
(cd plugin && ./gradlew test buildPlugin verifyPlugin --console=plain -q)

if [[ "${RELEASE:-}" == "1" ]]; then
  echo "== Release: install the zip into a clean Rider sandbox (opens Rider briefly)"
  tools/sandbox-install.sh
fi

echo "== All checks passed"
