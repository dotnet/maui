#!/usr/bin/env bash
# Helix work item entry point for the opt-in `dotnet test` on Helix device-test lane.
# The correlation payload carries maui.tar.gz (a pruned repository tree with its SDK and the built
# test apps); tar keeps the executable bits that Helix's zip payloads would lose.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
payload="${HELIX_CORRELATION_PAYLOAD:?HELIX_CORRELATION_PAYLOAD is not set}"
tree="$payload/maui"

# Work items of one job run one at a time per machine and share the extracted tree.
if [ ! -f "$tree/.extracted" ]; then
  rm -rf "$tree"
  mkdir -p "$tree"
  echo "Extracting $(du -h "$payload/maui.tar.gz" | cut -f1) payload..."
  start=$(date +%s)
  tar -xzf "$payload/maui.tar.gz" -C "$tree"
  echo "Extracted in $(( $(date +%s) - start ))s"
  touch "$tree/.extracted"
fi

pwsh_bin="$(command -v pwsh || true)"
if [ -z "$pwsh_bin" ]; then
  if [ ! -x "$payload/pwsh/pwsh" ]; then
    mkdir -p "$payload/pwsh"
    tar -xzf "$payload/pwsh.tar.gz" -C "$payload/pwsh"
    chmod +x "$payload/pwsh/pwsh"
  fi
  pwsh_bin="$payload/pwsh/pwsh"
fi

read -r -a arguments < "$here/workitem.args" || true
if [ "${#arguments[@]}" -eq 0 ]; then
  echo "No arguments in $here/workitem.args" >&2
  exit 1
fi
exec "$pwsh_bin" -NoProfile -NonInteractive -File "$tree/eng/helix/devicetests/Invoke-HelixDeviceTest.ps1" -RepoRoot "$tree" -AppArchive "$here/app.tar.gz" "${arguments[@]}"
