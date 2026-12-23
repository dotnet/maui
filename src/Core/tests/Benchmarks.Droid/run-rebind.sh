#!/usr/bin/env bash
set -euo pipefail

if [[ $# -lt 2 || $# -gt 3 ]]; then
    echo "Usage: bash $0 <adb-serial> <output-directory> [scenario-substring]" >&2
    exit 2
fi

serial=$1
output=$2
filter=${3:-}
if [[ ! $filter =~ ^[[:alnum:]]*$ ]]; then
    echo "The scenario substring must contain only letters or digits." >&2
    exit 2
fi

here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../../../.." && pwd)
adb=(adb -s "$serial")
case $("${adb[@]}" shell getprop ro.product.cpu.abi | tr -d '\r') in
    arm64-v8a) rid=android-arm64 ;;
    x86_64) rid=android-x64 ;;
    *) echo "Unsupported Android ABI on $serial; use an arm64 or x86_64 device." >&2; exit 2 ;;
esac

dotnet="$root/.dotnet/dotnet"
if [[ ! -x $dotnet ]]; then
    echo "Provision the repository SDK with ./build.sh -restore first." >&2
    exit 2
fi

"$dotnet" build "$here/Benchmarks.Droid.csproj" -t:Install -c Release \
    "-p:Device=$serial" "-p:RuntimeIdentifier=$rid"

package=com.microsoft.maui.benchmarks
run=$(uuidgen | tr -d '-' | tr '[:upper:]' '[:lower:]')
output="${output%/}/$run"
mkdir -p "$output"
device_output="/sdcard/Android/data/$package/files/rebind/$run"
args=(-e rebind-run "$run")
if [[ -n $filter ]]; then
    args+=(-e rebind-filter "$filter")
fi

status=0
"${adb[@]}" shell am instrument -w "${args[@]}" "$package/com.microsoft.maui.MainInstrumentation" \
    | tee "$output/instrumentation.log" || status=$?
"${adb[@]}" pull "$device_output/." "$output" || status=$?
if [[ $status -ne 0 ]] || ! grep -q '^INSTRUMENTATION_RESULT: benchmark=passed' "$output/instrumentation.log"; then
    echo "Rebind benchmark failed. Check $output and run: adb -s $serial logcat -d -s MAUI AndroidRuntime" >&2
    exit 1
fi
echo "BenchmarkDotNet Markdown and CSV: $output/results"
