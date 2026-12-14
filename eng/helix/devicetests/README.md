# Device tests on Helix with `dotnet test` (opt-in)

The device-test pipeline runs every suite directly on Azure DevOps agents
([`stage-device-tests.yml`](../../pipelines/arcade/stage-device-tests.yml)). This folder adds an
**opt-in** lane that runs the same `dotnet test` command on Helix machines instead, without
XHarness. It exists to keep Helix available as extra capacity and to compare the two setups. It
also records what a test machine needs for `dotnet test --device`, which other repositories that
still use XHarness can reuse.

It is off by default and only runs in the public project. To run it, queue `maui-pr-devicetests` with
`runOnHelix: true`. To run only the Helix lane, also set `runDirectDeviceTests: false`.
`helixPlatforms` (default `ios`, `catalyst`, `android`, `windows`) selects the platforms, and
`appleHelixQueue` (`osx.27.arm64.open`), `androidHelixQueue` (`ubuntu.2204.amd64.android.33.open`)
and `windowsHelixQueue` (`windows.11.amd64.client.open`) select the queues.

## How it works

1. **Build** (`helix_build_<platform>` on the Apple or Windows pool): build each test app for
   the Helix machine's runtime identifier. The iOS Controls tests are built
   once per category shard, because the test filter is compiled into the app.
   Windows builds the Controls app once and runs it as one work item per
   category (`-SharedApp`). Android builds and submits in one Linux job
   (`helix_android`); see the Android row below.
2. **Stage** (`New-HelixDeviceTestPayload.ps1`):
   - Shared correlation payload `maui.tar.gz`, containing:
     - the repository's tracked MSBuild and script files;
     - the repository `.dotnet` SDK with only this platform's workload pack;
     - the MSBuild SDKs from `global.json`;
     - a PowerShell tarball for machines without `pwsh`.
   - One work item per app: `app.tar.gz` plus its arguments.
   - tar keeps the executable bits that Helix's zip payloads drop.
   - Android ships its whole build tree instead (`-Mode FullTree`), split into 900 MB store-only
     `maui-tree-NN.zip` archives: the Helix SDK zips payload directories in memory and fails above
     2 GB, and the Helix client refuses to unpack archives that large.
3. **Submit** (Linux pool, `helix_run_<platform>`): send the job with
   [`eng/helix_devicetests.proj`](../helix_devicetests.proj) and wait. This
   agent is cheap; the Apple pool is not held while the tests run.
4. **Run** (`run.sh`, or `run.cmd` on Windows, then `Invoke-HelixDeviceTest.ps1` on the Helix machine):
   - extract the tree once per job and the app into it;
   - select the Xcode the app was built with;
   - start a job-owned simulator with the usual `Start-TestDevice.ps1`; Android uses the
     emulator the Helix machine has already booted, and Windows runs on the machine itself;
   - run `dotnet test --no-build --device` from the repository root, where
     `global.json` selects Microsoft.Testing.Platform;
   - collect the native TRX, check it with `Assert-TestResults.ps1`, and
     release the device with `Stop-TestDevice.ps1`. A category shard whose tests are all
     skipped on the platform passes (`-AllowAllSkipped`); MTP exit code 8 (no test matched
     the filter) also passes.

   `machine.json` and `timings.json` in each work item's uploaded files record
   the machine and the time spent in each phase.

## Requirements found

| Platform | What the test machine needs | Result |
|---|---|---|
| iOS simulator | Pruned SDK (~200 MB compressed), tracked MSBuild files, the Arcade SDK and the `.app`. It does not need `obj`, project assets or other NuGet packages. Project evaluation requires the exact Xcode the workload pins (27.1). Helix Mac images (`osx.26`/`osx.27.arm64.open`, December 2026) only have Xcode 26.0.1, so the driver then launches with the installed Xcode and `-p:ValidateXcodeVersion=false`. | Works |
| Mac Catalyst | Same as iOS. The app writes its TRX to the `MauiTestResultsDirectory` compiled into it, so the build sets `/tmp/maui-helix-results`. | Works |
| Android | `dotnet test --device` packages, signs and fast-deploys the app, so it needs the full build context: sources, `bin`/`obj`, the NuGet cache, the JDK and Android build tools. xUnit v3 needs the test assembly on disk, so an APK with embedded assemblies cannot be used (`Microsoft.Maui.TestUtils.DeviceTests.Runners.props`). The lane builds at the fixed path `/tmp/maui-helix` with a trimmed SDK and the agent's JDK, ships that tree (~3.5 GB compressed, with the NuGet cache) and extracts it at the same path (3–5 minutes once per machine), so the deploy targets are up to date. Helix's pre-booted API 33 emulator is used. | Works |
| Windows | An unpackaged, self-contained `win-x64` build (`WindowsPackageType=None`), the pruned SDK with the Windows packs and `pwsh.zip`. Helix Windows 11 client machines run the work item in the interactive console session, so WinUI windows open. Controls runs as one work item per category. | Works |
