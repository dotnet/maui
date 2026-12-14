#!/usr/bin/env bash
# Helix work item entry point for the opt-in `dotnet test` on Helix device-test lane.
# The correlation payload carries maui.tar.gz (a pruned repository tree with its SDK and the built
# test apps); tar keeps the executable bits that Helix's zip payloads would lose.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
payload="${HELIX_CORRELATION_PAYLOAD:?HELIX_CORRELATION_PAYLOAD is not set}"
tree="$payload/maui"
# Android payloads are a complete build tree that must keep the absolute path it was built at,
# so the incremental build behind `dotnet test --device` finds its outputs up to date.
if [ -f "$payload/root.txt" ]; then
  tree="$(cat "$payload/root.txt")"
fi
marker="$tree/.extracted-${HELIX_CORRELATION_ID:-local}"

# Work items of one job run one at a time per machine and share the extracted tree.
if [ ! -f "$marker" ]; then
  rm -rf "$tree"
  mkdir -p "$tree"
  start=$(date +%s)
  if [ -f "$payload/maui.tar.gz" ]; then
    echo "Extracting $(du -h "$payload/maui.tar.gz" | cut -f1) payload into $tree..."
    tar -xzf "$payload/maui.tar.gz" -C "$tree"
  else
    # Android: the tree arrives split into maui.tar.gz.partNN (see New-HelixDeviceTestPayload.ps1).
    echo "Extracting $(cat "$payload"/maui.tar.gz.part* | wc -c) bytes of payload parts into $tree..."
    cat "$payload"/maui.tar.gz.part* | tar -xz -C "$tree"
  fi
  echo "Extracted in $(( $(date +%s) - start ))s"
  if [ -f "$tree/jdk-major.txt" ]; then
    major="$(cat "$tree/jdk-major.txt")"
    jdk="$(ls -d /usr/lib/jvm/java-"$major"-openjdk-* 2>/dev/null | head -1 || true)"
    if [ -z "$jdk" ]; then echo "JDK $major is not installed on this machine" >&2; exit 1; fi
    rm -f "$tree/jdk"
    ln -s "$jdk" "$tree/jdk"
    echo "jdk -> $jdk"
  fi
  # adb clients of a different version restart the machine's adb server, which drops its emulator
  # offline mid-deploy. Use the machine's platform-tools wherever the tree's SDK is used.
  machine_adb="$(command -v adb || true)"
  for sdk in "${ANDROID_SDK_ROOT:-}" "${ANDROID_HOME:-}" /usr/local/android-sdk; do
    if [ -z "$machine_adb" ] && [ -n "$sdk" ] && [ -x "$sdk/platform-tools/adb" ]; then machine_adb="$sdk/platform-tools/adb"; fi
  done
  if [ -d "$tree/android-sdk/platform-tools" ] && [ -n "$machine_adb" ]; then
    machine_tools="$(dirname "$(readlink -f "$machine_adb")")"
    rm -rf "$tree/android-sdk/platform-tools"
    ln -s "$machine_tools" "$tree/android-sdk/platform-tools"
    echo "android-sdk/platform-tools -> $machine_tools"
  fi
  touch "$marker"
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
app=()
if [ -f "$here/app.tar.gz" ]; then app=(-AppArchive "$here/app.tar.gz"); fi
exec "$pwsh_bin" -NoProfile -NonInteractive -File "$tree/eng/helix/devicetests/Invoke-HelixDeviceTest.ps1" -RepoRoot "$tree" ${app[@]+"${app[@]}"} "${arguments[@]}"
