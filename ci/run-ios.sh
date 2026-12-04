#!/usr/bin/env bash
# Installs the built app on a freshly created simulator, runs it and collects its console output.
set -u -o pipefail

package="com.example.drawpathrepro"
out="artifacts/ios"
mkdir -p "$out"

app=$(find bin/Release -name 'DrawPathRepro.app' -type d | head -1)
[ -n "$app" ] || { echo "The built .app is missing."; exit 1; }

xcrun simctl list runtimes
runtime=$(xcrun simctl list -j runtimes | jq -r '[.runtimes[] | select(.platform == "iOS" and .isAvailable and (.identifier | test("^com\\.apple\\.CoreSimulator\\.SimRuntime\\.iOS-[0-9]+-[0-9]+$")))] | sort_by(.version | split(".") | map(tonumber)) | last | .identifier')
device_type=$(xcrun simctl list -j runtimes | jq -r --arg id "$runtime" '[.runtimes[] | select(.identifier == $id)][0].supportedDeviceTypes | map(select(.productFamily == "iPhone")) | first | .identifier')
echo "Runtime: $runtime, device type: $device_type"
udid=$(xcrun simctl create DrawPathRepro "$device_type" "$runtime")
trap 'xcrun simctl delete "$udid" || true' EXIT
xcrun simctl boot "$udid"
xcrun simctl bootstatus "$udid" -b
xcrun simctl install "$udid" "$app"

{
    echo "dotnet: $(dotnet --version)"
    echo "workloads:"
    dotnet workload list
    echo "maui-controls: $(python3 -I -c "import json; print(next((k.split('/')[1] for k in json.load(open('obj/project.assets.json'))['libraries'] if k.lower().startswith('microsoft.maui.controls/')), '?'))")"
    echo "runtime: $runtime"
    echo "device-type: $device_type"
} > "$out/versions.txt" 2>&1

# macOS has no timeout command; perl's alarm survives exec.
perl -e 'alarm shift; exec @ARGV' 240 xcrun simctl launch --console-pty --terminate-running-process "$udid" "$package" 2>&1 | tr -d '\r' > "$out/repro.txt"
cat "$out/repro.txt"
grep -q ' DONE' "$out/repro.txt"
