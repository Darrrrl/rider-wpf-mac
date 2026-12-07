#!/usr/bin/env bash
# Build and test everything. Exit code 0 means green.
set -euo pipefail
cd "$(dirname "$0")"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

echo "== .NET: host and xaml-edit"
dotnet test rider-wpf-mac.slnx --nologo -v quiet

echo "== Plugin"
if [[ -z "${JAVA_HOME:-}" ]] && [[ -x /usr/libexec/java_home ]]; then
  JAVA_HOME=$(/usr/libexec/java_home -v 21) && export JAVA_HOME
fi
(cd plugin && ./gradlew test buildPlugin --console=plain -q)

echo "== All checks passed"
