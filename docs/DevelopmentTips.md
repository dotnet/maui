### Reproducing an Issue/Debugging .NET MAUI Code
Open the .NET MAUI [workspace](https://code.visualstudio.com/docs/editor/workspaces) in VS Code by simply opening the root of your locally cloned .NET MAUI repository folder. VS Code will detect the workspace automatically and suggest that you open it.

In VS Code, select the device that you will be testing on. Using the Command Palette (<kbd>CTRL</kbd> + <kbd>Shift</kbd> + <kbd>P</kbd> or on macOS <kbd>Command</kbd> + <kbd>Shift</kbd> + <kbd>P</kbd>) type `pick device` and you will be presented with a set of choices for your target device (Android, iOS, etc.). First select the option that describes the platform you want to run the project on, and then select the device that is available for that platform in the next menu.

![VS Code Command Palette to pick a target device](https://github.com/dotnet/maui/assets/939291/d008102f-0295-4034-a60a-8c2b58f86641)

There is a sample project in `src/Controls/samples/Controls.Sample.Sandbox`. This is an empty project, which directly references the .NET MAUI code. In this project you can add your code to reproduce an issue while allowing you to set breakpoints in .NET MAUI source code and debug through it easily.

To let VS Code know this is the project you want to run, select the Sandbox project by going to the Command Palette (<kbd>CTRL</kbd> + <kbd>Shift</kbd> + <kbd>P</kbd> or on macOS <kbd>Command</kbd> + <kbd>Shift</kbd> + <kbd>P</kbd>) and start typing `pick startup` and select ".NET MAUI: Pick Startup Project" and then select the Sandbox project.

![VS Code Command Palette to pick the startup project](https://github.com/dotnet/maui/assets/939291/eae00559-4811-4034-95ae-b6fd1ea6d1b7)

Before using the Command Palette for the first time, you may have to wait a minute
for IntelliSense and other tasks to initialize. If the project hasn't 'settled' yet, you will see an error "Pick Startup Project has resulted in an error."

*Note:* When you are committing your PR, do not include your changes to the Sandbox project.

### Android navigation animation compatibility

Android navigation stacks using MAUI's default transitions use `maui_nav_default_*`
animation resources. These names avoid collisions with AndroidX Navigation's
fade-only `nav_default_*` resources. This applies to `NavigationPage`, including
one presented as a modal inside Shell, and Shell handlers using the same navigation
manager. Forward and back transitions are mirrored for right-to-left layouts.

Apps that override `nav_default_*` resources can move their overrides to the
corresponding `maui_nav_default_*` names. To retain the previous resource lookup
and animation-direction behavior instead, set this switch before creating the
MAUI app:

```csharp
AppContext.SetSwitch("Microsoft.Maui.Platform.Android.UseLegacyNavigationAnimations", true);
```

The switch does not affect modal presentation or dismissal animations. A custom
`StackNavigationManager.OnCreateNavigationAnimation` override remains available
for applications that need to select their own transitions.

### Cake Commands

The below parameters can be used with the `dotnet cake` command in the root of your locally cloned .NET MAUI repository folder.

> **Note:** For provisioning .NET SDK and workloads, prefer using `./build.sh -restore` (or `./build.cmd -restore` on Windows) instead of Cake. The Cake targets below are utility commands.

#### Apple builds on .NET 11

The `net11.0` branch uses the Apple 27.0 workload and requires Xcode 27.
The managed and native iOS deployment minimum is 15.0; the Mac Catalyst
minimum remains 17.0. The Apple workload manifests also require the .NET 10
26.5.10322 compatibility SDK packs, which are pinned separately from the
.NET 11 packs.

The newer .NET 11 SDK also bundles .NET 10 runtime manifests requiring 10.0.15
packs that are not yet on the public feeds. Provisioning pins only the .NET 10
Mono/Emscripten manifests to `11.0.100-rtm.26480.113` (public 10.0.12 packs) and
removes the bundled .NET 10 manifests before installing them. Integration tests
use the same 10.0.12 framework, reference, linker and compiler packs through
`src/Templates/TemplateTestExtraTargets.targets`. Remove both compatibility
overrides together once all required 10.0.15 packs are publicly available;
the current .NET 11 and Apple SDK pins are unchanged.

For .NET 11 servicing, Mono/Emscripten manifest versions use the SDK's full numeric version
and the runtime's release suffix, matching the VMR's workload manifest versioning.
For example, SDK `11.0.101-servicing.*` with runtime `11.0.1` requires manifest
version `11.0.101`, while the package ID retains its `11.0.100` feature band.
Adding a source for the older `11.0.100` manifests would restore `11.0.0`
runtime packs rather than the servicing update.

CI compiles Apple frameworks, apps and packages on the GoldenGate Aces image
until standard hosted images provide Xcode 27. Prebuilt iOS and Mac Catalyst
UI-test apps execute on `AcesShared` / `ACES_VM_SharedPool_Tahoe`, because the
GoldenGate Appium execution environment has not been validated. iOS UI tests
use Xcode 26.5. Both public and internal Mac Catalyst pool defaults use Tahoe
rather than the hosted macOS 14 image; the pool parameters remain
overridable for image validation. These execution images do not determine the
app's build SDK. Simulator runtime provisioning and its bounded recovery
remain enabled.

Normal builds validate the Xcode version rather than bypassing an SDK mismatch.
To use a particular installed Xcode without changing the global selection,
set `DEVELOPER_DIR` for the build command:

```bash
DEVELOPER_DIR=/Applications/Xcode_27.app/Contents/Developer ./build.sh -restore -build
```

#### Tizen backends on .NET 11

Starting with .NET 11, this repository no longer includes a Tizen platform implementation or
builds and packages Tizen target frameworks. Tizen backends must supply their own native
dependencies, handlers, lifecycle integration, and resource and manifest processing outside
this repository.

Platform-neutral compatibility APIs remain available for external backends, including
`DevicePlatform.Tizen`, the legacy `Device.Tizen` constant, `OnPlatformExtension.Tizen`,
`PlatformConfiguration.Tizen`, and the managed `TizenSpecific` attached properties.
External backends can use the [platform-neutral handler contracts](design/ExternalPlatformBackends.md)
and register their platform folders with `MauiPlatformSpecificFolder`; the built-in
`Platforms/Tizen` registration and `IncludeTizenTargetFrameworks` build switch have been removed.

#### PublicAPI Management
`--target=publicapi`
- Clears and regenerates PublicAPI.Unshipped.txt files across all MAUI projects (Core, Controls, Essentials, Graphics)
- Use this when you've added new public APIs and are getting build errors about missing API declarations
- Automatically skips Windows-specific files when not running on Windows

```bash
dotnet cake --target=publicapi
```

#### Clean
`--clean`
- Occasionally, when switching branches or syncing with the main branch, incremental builds may stop working. A common fix for this is to use git clean -xdf to delete all locally cached build information. However, the issue with git clean -xdf is that it will also wipe out any uncommitted changes. Using --clean to recursively delete the local obj/bin folders should hopefully resolve the issue while preserving your changes.

#### Target a specific platform
`--android`
`--ios`
`--windows`
`--catalyst`

```bash
dotnet cake --target=VS --workloads=global --android --ios
```

*Note* you will have to `git clean -xdf` your project if you change or add platforms. 

### Blazor Hybrid

To build and run Blazor Desktop samples, check out the [Blazor Desktop](https://github.com/dotnet/maui/wiki/Blazor-Desktop) wiki topic.

To render a Razor component as the host document, use `AppType="{x:Type components:App}"`
in source-generated XAML or call `blazorWebView.SetAppType<App>()` in C#. Both
preserve the statically specified host component for trimming. A dynamically
assigned `AppType` or a runtime XAML assignment requires explicit preservation.

When `AppType` is set, the handler renders it once for that connection and
doesn't use `HostPage` or add generated mounts to the public `RootComponents`
collection. To use a physical HTML host, leave `AppType` unset. A failed Razor
host render is logged as a startup error; it doesn't fall back to a physical file.
Static host components can read the initial navigation URI; navigating or
handling a Blazor form submission requires an interactive component.

An interactive boundary in the host can receive direct data parameters. Values
must remain usable after the static renderer and its DI scope are disposed.
Don't pass callbacks, child content, or component instances across this boundary;
put them inside the interactive component instead.

Generated mounts use private selectors. To reuse styles targeting `#app` from a
previous `index.html`, set `AppRootElementId="app"` on the `BlazorWebView`. This
sets the HTML id of the first interactive mount other than `HeadOutlet`. Ensure
the id is not already used in the document.

Use ordinary stylesheet URLs (such as `app.css`) for CSS Hot Reload.
Fingerprinted stylesheet URLs from `@Assets` don't currently participate in
CSS Hot Reload.

# Advanced Scenarios

### Public CI Apple toolchains

The macOS template `Build` and `AOT` categories separate current- and
previous-framework cases. Previous-framework iOS-only jobs select Xcode 27.0,
matching the .NET 11 iOS compatibility SDK. Template `Build` cases can target
multiple platforms and use the default compilation pool: the .NET 11
MacCatalyst compatibility SDK recommends Xcode 27.1, as does the .NET 12 iOS
SDK. The pool must provide the Xcode 27.1 SDK for .NET 12 iOS builds; Xcode 27.0
is not sufficient. Apple SDK version validation is currently bypassed in the
integration tests. Compound test filters use single-quoted arguments in the
shared PowerShell runner.

Internal jobs that install the pinned Xcode Universal Package select that exact
application and verify its build version before compiling.

The iOS simulator x64 NativeAOT cases target .NET 11 because the .NET 12 Apple
workload no longer provides an x64 simulator runtime pack. They do not provide
.NET 12 x64 simulator coverage.

macOS jobs, public and internal, select the agent image's Xcode that matches
`XCODE` in `eng/pipelines/common/variables.yml`, because the iOS SDK requires that
exact Xcode version. Internal jobs can opt in to installing the Xcode Universal
Package that dotnet/macios pins with `installXcodePackage: true`
(`xcodePackageVersion` in `eng/pipelines/common/provision.yml`); they then select
that exact application and verify its build version before compiling.

### Compile using a local `.dotnet\dotnet` via `build.*` scripts on the root folder 

This is the **recommended** method for provisioning the .NET SDK and workloads. It uses the Arcade build infrastructure. For more information, you can look [here](https://github.com/dotnet/arcade/blob/main/Documentation/ArcadeSdk.md#build-scripts-and-extensibility-points)

```bash
# Restore .NET SDK and workloads to .dotnet folder
./build.sh -restore
``` 
or on Windows:

```cmd
.\build.cmd -restore
```

To also build the solution:

```bash
./build.sh -restore -build
``` 
or 

```cmd
.\build.cmd -restore -build
```

To pack:

```bash
./build.sh -restore -pack
``` 
or 

```cmd
.\build.cmd -restore -pack
```


#### Cake

You can run a `Cake` target to bootstrap .NET SDK in `bin\dotnet` and launch Visual Studio:

```dotnetcli
dotnet tool restore
dotnet cake --target=VS
```

There is also a `VSCode` target for launching Visual Studio Code.

```dotnetcli
dotnet tool restore
dotnet cake --target=VSCode
```

#### Testing branch against your project
`--sln=<Path to SLN>`
- This will pack .NET and then open a VS instance using the local pack. This is useful if you want to check to see if the changes in a branch will address your particular issues. Pack only runs the first time, so you will need to explicitly add the `--pack` flag if you make changes and need to repack.

```dotnetcli
dotnet tool restore
dotnet cake --sln="<download_directory>\MauiApp2\MauiApp2.sln" --target=VS
```

#### Pack
`--pack`
- This creates .NET MAUI packs inside the local dotnet install. This lets you use the CLI commands with the local dotnet to create/deploy with any changes that have been made on that branch (including template changes).

```dotnetcli
dotnet tool restore
dotnet cake --target=VS --pack --sln="<download_directory>\MauiApp2\MauiApp2.sln"
```

Create a new .NET MAUI app using your new packs
```dotnetcli
dotnet tool restore
dotnet cake --pack
mkdir MyMauiApp
cd MyMauiApp
..\bin\dotnet\dotnet new maui
..\bin\dotnet\dotnet build -t:Run -f net[current_sdk_version]-android
```

You can also run commands individually:
```dotnetcli
# install local tools required to build (cake, pwsh, etc..)
dotnet tool restore
# Provision .NET SDK in bin\dotnet
dotnet build src\DotNet\DotNet.csproj
# Builds Maui MSBuild tasks
.\bin\dotnet\dotnet build Microsoft.Maui.BuildTasks.slnf
# Builds the rest of Maui
.\bin\dotnet\dotnet build Microsoft.Maui.sln
# Launch Visual Studio
dotnet cake --target=VS
```

## Debugging MSBuild Tasks using VS/VSCode

One thing that is very useful is the ability to debug your Tasks while
they are being run on a build process. This is possible thanks to the
`MSBUILDDEBUGONSTART` environment variable. When set to `2` this will
force MSBuild to wait for a debugger connection before continuing.
You will see the following prompt.


```dotnetcli
Waiting for debugger to attach (dotnet PID 13001).  Press enter to continue...
```

You can then use VS or VSCode to attach to this process and debug your tasks.
You can start your test app with the `dotnet-local` script (so it uses your MAUI build).

### [MacOS](#tab/macos)

```dotnetcli
MSBUILDDEBUGONSTART=2 ~/<some maui checkout>/dotnet-local.sh build -m:1
```

### [Linux](#tab/linux)

```dotnetcli
MSBUILDDEBUGONSTART=2 ~/<some maui checkout>/dotnet-local.sh build -m:1
```

### [Windows](#tab/windows)

```dotnetcli
set MSBUILDDEBUGONSTART=2
~/<some maui checkout>/dotnet-local.cmd build -m:1
```

---

Note: the `-m:1` is important as it restricts MSBuild to 1 node.

Once MSBuild starts, it will print the following

```dotnetcli
Waiting for debugger to attach (dotnet PID xxxx).  Press enter to continue...
```

You need to copy the PID value so we can use this in the IDE. For Visual Studio, you can use the `Attach to Process` menu option while you have the Microsoft.Maui.sln solution open. For VSCode, open the workspace, then use the `Attach to Process` Run and Debug option. You will be prompted for the PID and it will then connect.

Once connected, go back to your command prompt and press ENTER so that the MSBuild process can continue.

You will be able to set breakpoints in Tasks (but not Targets) and step through code from this point on.

If you want to test in-tree in VSCode, the `Build Platform Sample` command will ask you if you want to debug MSBuild tasks and fill in the `MSBUILDDEBUGONSTART` for you. The PID text will appear in the `Terminal` window in VSCode. You can then use the `Attach to Process` Run and Debug option to attach to the process.


### Unit-test hang diagnostics

The PR and official unit-test stages enable MTP's HangDump extension with
`-p:EnableUnitTestHangDump=true --hangdump --hangdump-timeout 10m --hangdump-type Mini`.
`TestUtils.UnitTests` registers the extension explicitly in its custom MTP entry
point when this property is enabled.
After ten minutes without test activity, MTP records the in-progress tests, takes
a small dump, and terminates the hung test process. Each build/test step also has
a thirty-minute limit as a fallback for hangs outside test execution, leaving
time for result validation and artifact publication before the job limit.

Download the `UnitTests-<job>-<configuration>-<attempt>` pipeline artifact.
Each project's results directory contains its TRX/binlog and, on a hang, the
`*_hang.dmp` and companion `.log` listing the in-progress tests when the host can
respond. A completely unresponsive host may only produce a dump. Mini dumps
preserve thread stacks without the size of full heap dumps; inspect them with
`dotnet-dump` or a native debugger. A fallback step timeout may not produce a dump.

### Integration Tests

The Integration test project under `src/TestUtils/src/Microsoft.Maui.IntegrationTests` contains tests that build and/or run MAUI templates or other projects.

These tests can be run using Test Explorer in VS or `dotnet test`. Select template rows by category and their target-framework display name:

```bash
dotnet test --project src/TestUtils/src/Microsoft.Maui.IntegrationTests/Microsoft.Maui.IntegrationTests.csproj --configuration Debug --filter-trait "Category=Build" --filter-display-name "*net11.0*" --report-trx --results-directory artifacts/TestResults/Integration
```

CI translates its existing category, method and display-name selectors through
the shared MTP argument helper. Display-name filters require xUnit v3 package
4.0 or later. MTP extensions, including NUnit's VSTest bridge, use the same
platform version to avoid incompatible runtime dependencies.

Integration test commands terminate their process tree on timeout and report the command's PID and timeout duration, using the console when no test output helper is supplied. Emulator startup explicitly leaves the emulator running for the collection fixture to manage. Output draining waits at most 10 seconds after the parent exits, then reports if a descendant still holds the redirected pipes open.

A truncated binlog is reported as incomplete without replacing the original build failure; warning validation rejects incomplete logs. This includes truncation after `BuildFinished`, while the logger is still writing embedded imports or its end-of-file marker.

The harness regression tests do not require MAUI workloads or an emulator:

```bash
dotnet test src/TestUtils/src/Microsoft.Maui.IntegrationTests --filter "FullyQualifiedName~ToolRunnerTests|FullyQualifiedName~BuildWarningsUtilitiesTests"
```

## Handler Initialization Attribution

`Microsoft.Maui` contains opt-in instrumentation that attributes handler initialization time
(`ElementHandler.SetVirtualView`, `PropertyMapper.UpdateProperties`/`UpdateProperty`) using
`System.Diagnostics.Activity`. It is **compile-time** opt-in: it is only compiled when the
`MauiEnableHandlerInstrumentation` MSBuild property is set to `true`, which defines the
`HANDLER_INSTRUMENTATION` constant. A default build compiles none of it, so the handler/mapper hot
paths are unchanged.

```bash
# Build Core (and anything referencing it) with the instrumentation compiled in
dotnet build src/Core/src/Core.csproj -p:MauiEnableHandlerInstrumentation=true

# Build and run the Core unit tests with the instrumented code path (also run in CI)
dotnet cake --target=dotnet-test-handler-instrumentation
```

The spans are emitted on the same `ActivitySource` name/version as the rest of MAUI's diagnostics
(`Microsoft.Maui`, `1.0.0`, see `DiagnosticsIdentity`), so a single `ActivityListener` subscription
observes handler, mapper, and layout spans. Emitted operations: `SetVirtualView`,
`CreatePlatformElement`, `AssignHandler`, `ConnectHandler`, `ResolveMapper`, `UpdateProperties`, and
`MapProperty` (tagged with `element.type`, `handler.type`, and, for `MapProperty`, `mapper.property`).

## Running device tests directly

.NET MAUI device tests run directly on their execution agents using `dotnet test`
and Microsoft.Testing.Platform. Helix submission and XHarness are retired.

### Overview

Device tests run on Android, iOS simulators, Mac Catalyst and Windows.


The device test projects include:
- `Controls.DeviceTests` - UI control tests
- `Core.DeviceTests` - Core framework tests  
- `Graphics.DeviceTests` - Graphics and drawing tests
- `Essentials.DeviceTests` - Platform API tests
- `MauiBlazorWebView.DeviceTests` - Blazor WebView tests


### Execution agents

The direct matrix currently uses these execution environments:

- **iOS / Mac Catalyst**: macOS 27 arm64, CoreCLR iOS and Catalyst
- **Android**: Ubuntu 22.04 x64, API 33, CoreCLR
- **Windows**: interactive Windows x64, packaged and unpackaged

The Android jobs use the emulator-capable `MAUI-DNCENG` execution pool, not the
general-purpose NetCore build image, which does not expose `/dev/kvm`.
Internal runs retain their separately configured pools.
The other pipeline environment retains its per-suite APIs and configurations.
Former submission agents are not assumed to be device-capable; missing runtime,
OS, graphical session or signing support is a provisioning failure, not permission
to silently drop the affected matrix row.

The configured GoldenGate Apple image runs macOS 27 with the required Xcode 27.
The initial direct migration does not preserve the retired Helix macOS 15/26
host coverage. Restoring those hosts requires compatible execution agents and
separate build/execution jobs; changing a lane's label does not provide that
coverage. `applePoolsPublic` and `applePoolsInternal` remain configurable, and
each row still checks its requested host OS and architecture before executing.

For an Android-only device pipeline rerun, set `applePoolsPublic=[]` and
`runWindowsTests=false`. Defaults retain all platforms and both mobile runtimes.
For Windows-only reruns, set `runtimes=[]` and `applePoolsPublic=[]`.
`windowsPackaging` selects `both` (default), `packaged` or `unpackaged`;
focusing a rerun does not remove either packaging mode from the default matrix.

### Running Device Tests Locally

The following commands assume you are on the root of the maui repository.

#### Step 1: Build MSBuild Tasks
First, restore tools and build the required MSBuild tasks:

```bash
# Restore dotnet tools
dotnet tool restore

# Build the MSBuild tasks (required)
./build.sh -restore -build -configuration Release -projects $(PWD)/Microsoft.Maui.BuildTasks.slnf /bl:BuildBuildTasks.binlog -warnAsError false
```

#### Step 2: Build Device Tests
Build the device test projects:

```bash
# Build device tests for all platforms
./build.sh -restore -build -configuration Release /p:BuildDeviceTests=true /bl:BuildDeviceTests.binlog -warnAsError false
```

#### Step 3: Run tests

Select an exact device, not a shared default/booted device. The native host accepts
`MauiTestFilter=Category=Shell` or
`MauiTestFilter=SkipCategories=CollectionView,Shell,HybridWebView`.

HybridWebView device-test helpers allow 60 seconds for page readiness and 25
seconds for status polling, including time spent awaiting each JavaScript
evaluation. Test operations have a separate 60-second limit. On Windows,
initialization errors are reported by `EvaluateJavaScriptAsync`; inspect the
inner exception for WebView2's native controller-creation error. Successful
completion of WinUI's `EnsureCoreWebView2Async` alone does not establish that
`CoreWebView2` was created.

```bash
# Android: substitute the serial of your emulator
dotnet test --project src/Core/tests/DeviceTests/Core.DeviceTests.csproj --configuration Release --framework net11.0-android --device emulator-5554 --report-trx --results-directory artifacts/TestResults/Core-android -p:RuntimeIdentifier=android-x64

# iOS: substitute your exact simulator UDID
dotnet test --project src/Controls/tests/DeviceTests/Controls.DeviceTests.csproj --configuration Release --framework net11.0-ios --device YOUR-SIMULATOR-UDID -p:RuntimeIdentifier=iossimulator-arm64 -p:MauiTestFilter=Category=Shell

# Catalyst: explicitly give the native reporter its host destination
dotnet test --project src/Core/tests/DeviceTests/Core.DeviceTests.csproj --configuration Release --framework net11.0-maccatalyst -p:MauiTestResultsDirectory="$PWD/artifacts/TestResults/Core-catalyst"
```

### Windows Commands

For Windows development, use the corresponding `.cmd` files:

```cmd
REM Build MSBuild tasks
.\build.cmd -restore -build -configuration Release -projects ".\Microsoft.Maui.BuildTasks.slnf" /bl:BuildBuildTasks.binlog -warnAsError false

REM Build device tests
.\build.cmd -restore -build -configuration Release /p:BuildDeviceTests=true /bl:BuildDeviceTests.binlog -warnAsError false

REM Run Android tests on the explicitly selected emulator
dotnet test --project src/Core/tests/DeviceTests/Core.DeviceTests.csproj --configuration Release --framework net11.0-android --device emulator-5554 --report-trx --results-directory artifacts/TestResults/Core-android -p:RuntimeIdentifier=android-x64
```

### Configuration Details

The direct matrix is defined in `eng/pipelines/arcade/stage-device-tests.yml`.
The common device templates provision job-owned devices, build and test in the
same job, and always publish unique job/attempt result directories.

- **Coverage**: all five suites, existing configurations, runtimes and API exclusions
- **iOS shards**: CollectionView, Shell, HybridWebView, and General excluding those
- **Windows**: packaged execution installs the signed MSIX and activates its AUMID
  through the MTP launcher, preserving package identity and the complete server/pipe
  arguments; building MSIX and executing its binary unpackaged is not equivalent
- **Results**: genuine MTP TRX is required; missing, empty or failed results fail CI
- **Ownership**: cleanup deletes only the current job's simulator or emulator.
  Android records absolute provisioning paths and creates an exclusive named
  device root; cleanup from another working directory rejects relative,
  out-of-root or symbolic-link ownership paths rather than deleting foreign AVDs.

Direct Windows jobs use the configured pipeline image, currently Windows Server
2022. They require an interactive desktop and retain both packaging modes. This
does not claim Windows 11 client-specific coverage from the retired Helix queue.
Set `requireWindows11` when selecting a provisioned client pool; that check
remains available rather than treating a server image as a client.

The current Server 2022 image rejects the temporary package signer's chain with
`0x800B0109` despite its public certificate being in the current user's
`TrustedPeople` store. Packaged execution remains blocked until an authorized
signing/agent owner provides an accepted trust chain or approved provisioning.
The runner does not change machine trust, disable validation or substitute loose
registration for signed-MSIX installation.

The current Apple proxy does not register host `--report-trx`, and
`--results-directory` alone does not collect native app results. For iOS, resolve
the app container with `xcrun simctl get_app_container DEVICE APPLICATION_ID data`
and copy its `Documents/TestResults/testResults.trx` before deleting the
simulator. Catalyst uses the explicit `MauiTestResultsDirectory` host path.
Never synthesize TRX from stdout.

The retained Cake `ios-device`/`ios-arm64` lane instead copies the physical
device's app `Documents` through `xcrun devicectl device copy from` with the
`appDataContainer` domain. Pre-run and post-run snapshots reject unchanged
reports; failed app lookup or copy transport is not treated as report absence.
This transport has helper coverage but still needs real physical-device validation.

Without an explicit simulator selector, the iOS Cake caller creates an owned
iPhone 11 Pro, preserving the former runner's screenshot profile. Minimum-runtime
targets retain iPhone 6s below iOS 16 and iPhone SE (3rd generation) thereafter.
It does not borrow an arbitrary booted phone or select the first installed model,
which would change screenshot geometry. An explicit device identifier/name remains respected.

Android xUnit/MTP hosts require an on-disk entry assembly. Their runner props
therefore use SDK fast deployment (`EmbedAssembliesIntoApk=false`) and disable
ReadyToRun, including in Release. Release compiler optimization is retained.
These jobs do not validate bundled-assembly or ReadyToRun loading: both modes
leave the entry assembly without the location required by the xUnit MTP host.

### Troubleshooting

#### Common Issues

1. **Build failures**: Ensure you've built the MSBuild tasks first
2. **Missing devices**: Check the execution pool's SDK/runtime and graphical-session requirements
3. **Results**: Require a real TRX from the reporter, not merely a successful app launch
4. **Timeouts**: Tests have generous timeouts but may need adjustment for complex scenarios

#### Logging and Diagnostics

- Use `/bl:filename.binlog` for detailed MSBuild logs
- Add `-verbosity:diag` for maximum diagnostic output
- Inspect the job's published TRX, binlogs and device logs, including failed attempts
- Windows device CI enables MTP crash collection with `--crashdump --crashdump-type Mini`.
  Dumps and test-sequence diagnostics are published with the job's results when
  the native host crashes; a recovered partial TRX does not make that run successful.
  Windows application errors are also collected for the child PIDs recorded by
  MTP, excluding older events and unrelated processes, when native termination
  produces neither a managed exception nor a dump.

### CI Integration

The device tests are integrated into the CI pipeline via:
- `eng/pipelines/arcade/stage-device-tests.yml` - Pipeline template
- `eng/pipelines/common/device-tests-steps.yml` - Direct CLI and result collection
- Automatic execution on PR builds for qualifying changes

### Additional Resources

- [Direct device CI contracts](../.github/instructions/helix-device-tests.instructions.md)
