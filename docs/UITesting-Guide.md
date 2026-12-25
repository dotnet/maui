---
description: "Comprehensive guidance for creating automated UI tests for .NET MAUI using Appium and NUnit."
date: 2025-10-30
---

# UI Testing Guide for .NET MAUI Repository

Comprehensive guidance for creating automated UI tests for .NET MAUI using Appium and NUnit. This document works in conjunction with the main Copilot Instructions.

## Quick Reference

**Two-part requirement for any UI test:**
1. HostApp page in `src/Controls/tests/TestCases.HostApp/Issues/IssueXXXXX.xaml`
2. NUnit test in `src/Controls/tests/TestCases.Shared.Tests/Tests/Issues/IssueXXXXX.cs`

## Prerequisites

### All Platforms

**Appium Package**: All UI tests use `Appium.WebDriver@8.0.1` (latest stable version)

```bash
# Restore tools (required)

dotnet tool restore

# Install Node.js LTS from https://nodejs.org

# Provision Appium

dotnet build ./src/Provisioning/Provisioning.csproj -t:ProvisionAppium -p:SkipAppiumDoctor="true"
```

### Windows-Specific

- Enable Developer Mode in Windows Settings
- Windows UI tests use [Appium WinCore Driver](https://github.com/appium/appium-wincore-driver);
  WinAppDriver is not required.
- `ProvisionAppium` installs the Windows Appium and WinCore versions pinned in
  `eng/Versions.props`. If Node.js is older than 24 or npm is older than 10, it
  downloads a checksum-verified Windows Node.js distribution under
  `artifacts/tools/node` and uses it for provisioning. Azure Pipelines also
  prepends that directory to `PATH` for subsequent test steps. This allows
  selected-test runs to use older trusted pipeline templates without inheriting
  an incompatible Node.js runtime.
- For local runs, install Node.js 24 LTS before provisioning, or add the
  downloaded Node.js directory to the test process's `PATH`.
- Ensure `%USERPROFILE%\AppData\Roaming\npm` is in PATH
- Windows provisioning applies `eng/scripts/patch-wincore-mouse-input.cjs` to the
  pinned WinCore driver. Version 3.3.2 repositions the cursor with
  `SetCursorPos`, which does not trigger WinUI drag recognition in these tests.
  The workaround injects mouse movement with `SendInput`, using physical-pixel
  virtual-desktop coordinates. It runs locally and in CI, is idempotent, and fails
  provisioning for an unsupported version or unexpected implementation. Recheck
  upstream and update or remove the workaround when upgrading WinCore.
- WinCore 3.3.2 supports mouse, but not touch, W3C pointer actions. The shared
  `TouchAndHold`, `SwipeLeftToRight`, and `SwipeRightToLeft` helpers use Windows
  touch injection so XAML holding and swipe controls receive real touch input
  instead of mouse clicks or row-selecting mouse drags. Swipe contacts move
  continuously to the requested endpoint over the supplied duration. Injection
  temporarily sets per-monitor DPI
  awareness on the calling thread to interpret physical-pixel coordinates
  correctly, then restores the previous context. Run the test runner and Appium
  on the same interactive Windows desktop; native injection failures are reported
  explicitly. Mouse drag-and-drop and other platforms' gesture implementations
  are unchanged.
- On WinCore, `ScrollStrategy.Gesture` also uses native touch input, including
  pull-to-refresh gestures. `Auto` and `Programmatically` retain wheel-based
  scrolling. Use swipe helpers for SwipeView interactions; `DragCoordinates`
  intentionally remains a mouse drag on WinCore for drag-and-drop tests.
  `Issue18896` uses touch gestures in both directions so its return-to-top
  gesture does not have to undo a different wheel-scroll distance.
- WinCore can find offscreen controls in its automation tree. `ScrollTo` keeps
  scrolling until the target is displayed, rather than stopping as soon as the
  target exists. This prevents subsequent physical taps from targeting controls
  that are still outside the visible scroll area. Core-gallery state tests also
  scroll their state-change buttons into view before tapping them.
- WinCore element taps and left clicks use direct, element-origin mouse actions
  after the target stops moving. This avoids the driver's ancestor pre-focus,
  which can produce extra focus/unfocus events or dismiss a popup. A 50 ms
  press-to-release interval lets WinUI publish asynchronous focus changes before
  a button's click callback reads them. Calendar-day selection must use the
  selection API: WinCore's XML snapshot does not contain `IsSelected`.
  These WinCore paths do not change other drivers' failed-tap fallbacks: iOS
  uses element-relative `mobile: tap`, while the remaining tap fallback uses
  the driver's `ClickablePoint` rather than assuming the element center.
- WinCore returns `ClickablePoint` as an object with numeric `x` and `y`, not
  a comma-separated string. The CV1 group-footer regression test reads the raw
  attribute response and physically clicks that UIA hit point; it must not use
  the button's Invoke pattern or substitute its bounding-box center.
- Time-picker hours can exist in the automation tree with zero bounds while
  virtualized. Windows tests use `windows: select` on the hour's selection
  pattern before accepting or canceling. For asynchronous button commands,
  wait for the expected result text before asserting it.
- Windows SearchBar text transformation and `TextChanged` callbacks can finish
  after text entry returns. Wait for the exact transformed text or event-label
  value. Likewise, wait for the expected switch state between rapid VSM toggles.
  The CheckBox checked-state test also waits for its bound label after reset and
  each switch tap, before continuing to the next action or assertion.
- Windows WebView tests must distinguish page/control existence from completion.
  `Issue23315` waits for the navigation status to report success. A capture-result
  label alone does not prove that the captured image contains rendered content.
- Windows CarouselView can publish its requested position before the native
  animation finishes. The `Issue29261` and `Issue29544` tests also wait for the
  rendered target item to be centered before continuing. The bounce test reads
  the label's live UIA `Name`, matching the Windows page-source value.
- For asynchronous formatted-span updates, label existence alone does not mean
  the spans are ready. The Windows `Issue2894` test allows 500 ms for the sample's
  deliberately delayed updates before refreshing the tap coordinates. Each
  gesture is sent once, and the original counter checks are unchanged.
- Windows alert lookup recognizes WinCore's visible `ContentDialog`, dialog
  `Popup`, and action-sheet `Flyout`/`FlyoutPresenter` containers, accepting both
  `False` and `false` visibility values. Popup dialog markers and the action-sheet
  title distinguish dialogs from unrelated popups. After dismissal, wait for the
  result label as well as popup removal: the result can arrive after the dialog
  leaves the accessibility tree.
- After double-tapping a Windows context-menu item, dismiss any remaining menu
  and wait for it to disappear before tapping a row behind it.
- WinCore screenshots are cropped to the visible window frame returned by
  `DwmGetWindowAttribute(DWMWA_EXTENDED_FRAME_BOUNDS)` before the existing
  title-bar and test-specific crops. The WinCore root rectangle and DWM bounds
  use physical screen pixels; screenshots are never resized. This removes
  invisible resize margins without changing `includeTitleBar` or app content.
  The test runner must run on the same Windows desktop as Appium. Invalid or
  changing capture bounds fail explicitly instead of producing clipped baselines.
  Window size and display scaling must match the baseline environment; image
  dimension differences are not percentage-tolerance failures.
- When a Windows CollectionView becomes visible, its scrollbar can appear
  temporarily. `Issue17400` uses the screenshot retry timeout to wait for the
  unchanged baseline to match after it fades, without increasing tolerance.

Run the Node provisioning regression checks with
`Invoke-Pester ./src/Provisioning/Provisioning.Tests.ps1`.

Run the WinCore mouse-input workaround checks with
`node --test ./src/Provisioning/WinCoreMouseInput.test.cjs`.

### Android-Specific

- Set `ANDROID_HOME` environment variable
- Set `JAVA_HOME` environment variable
- Install Android API 30 SDK with x86/x64 emulator image

### iOS/MacCatalyst-Specific

- macOS required
- Xcode with command-line tools installed
- iOS Simulator configured

On Catalyst CI agents where setup leaves Notification Center responsive
(`MAUI_DISMISS_CATALYST_TIPS_ALERT=true`), the harness checks for visible
Notification Center windows (such as the screenshot Tips banner) with a
CoreGraphics window probe before each Mac snapshot. If a banner is visible, it
terminates Notification Center (at most three times per test run) and verifies
that the window is gone. It never opens another Appium session. Search the
Catalyst job log for `Catalyst Tips cleanup:` to see each outcome.

## Android Shell Handler and Renderer Lanes

The main Android UI-test stage runs `Shell1` and `Shell2` as separate matrix jobs
using Shell Handler. The separate `android_ui_tests_shell_renderer` stage runs the
same two shards as separate matrix jobs using Shell Renderer. Each renderer job
uses its shard category as the test filter, so the entire Shell suite is not
repeated in each job. Both stages depend on `build_ui_tests_coreclr` and download
the same `ui-tests-samples-coreclr` artifact; there is no separate app build or
MSBuild property for Shell selection.

Android Mono is not supported when targeting .NET 11 or later. Enabling
`UseMonoRuntime=true` for `net11.0-android` fails with `NETSDK1242`, so there is no
Android Mono build or test lane on this branch. Mono coverage requires a separate
.NET 10-targeted app build; the shared templates' `Mono` option does not make a
.NET 11 Android app compatible with Mono.

The renderer lane sets `testConfigurationArgs: "ShellRenderer"`. The Android Cake
runner forwards this through `TEST_CONFIGURATION_ARGS` to Appium, which passes it
as an activity intent extra on startup and relaunch. `MainActivity` reads the
setting before creating the window, and the Shell handler factory in
`MauiProgram.cs` selects the renderer when each Shell is created. Without the
setting, it selects Shell Handler. The selected implementation is logged to logcat
under the `MauiUITests` tag.

To run the renderer configuration locally with an already-built HostApp:

```bash
./build.sh -Script eng/devices/android.cake --target=uitest \
  --test-filter="TestCategory=Shell" --TEST_CONFIGURATION_ARGS="ShellRenderer"
```

The `Shell` umbrella category still selects the complete suite locally. Use
`TestCategory=Shell1` or `TestCategory=Shell2` to run an individual shard, matching
the CI jobs.

Omit `--TEST_CONFIGURATION_ARGS` (and unset that environment variable) to run the
default Shell Handler configuration. Both configurations use the existing Android
snapshot baselines.

For a known renderer-only failure, call the shared test extension at the start of
the affected test, including the tracking issue in the reason:

```csharp
this.IgnoreOnAndroidShellRenderer(
    "Fails with Android ShellRenderer: https://github.com/dotnet/maui/issues/39461");
```

This reports the test as ignored only in the Android Shell Renderer configuration.
The default Handler lane and other platforms continue running the test.

For a known Handler-only failure, use
`this.IgnoreOnAndroidShellHandler("Reason and tracking issue URL")` instead. This
skips only the Android Handler configuration, leaving Renderer coverage enabled.
Both helpers leave other platforms unaffected. Use only the relevant helper for
each affected test and remove the call when its issue is fixed.

## Direct fixture startup (experimental)

Direct launch opens a fixture's issue or gallery page when the HostApp starts.
It avoids typing into the gallery search and tapping **Go to Test**.
Gallery fixtures still select their requested subpage.

### Defaults and flags

| Platform | Default behavior | Environment variable |
| --- | --- | --- |
| Android | Direct launch | `MAUI_UITEST_DIRECT_LAUNCH_ANDROID` |
| iOS | Direct launch | `MAUI_UITEST_DIRECT_LAUNCH_IOS` |
| MacCatalyst | Direct launch | `MAUI_UITEST_DIRECT_LAUNCH_MAC` |
| Windows | Gallery navigation | `MAUI_UITEST_DIRECT_LAUNCH_WINDOWS` |

Set a flag to `true` for direct launch or `false` for gallery navigation.
No flag is needed to use a platform's default.
Windows remains opt-in until its session-recreation cost has been measured.

The global flag `MAUI_UITEST_DIRECT_LAUNCH` applies to all four platforms.
A platform-specific flag takes priority over the global flag.
The policy is defined in `UseDirectLaunch` in
`src/Controls/tests/TestCases.Shared.Tests/UITest.cs`; individual tests do not
need to set it.

For example, in Bash or Zsh, switch MacCatalyst to gallery navigation:

```bash
export MAUI_UITEST_DIRECT_LAUNCH_MAC=false
```

To restore its default, remove the override. If the global flag is also set,
remove it too to restore all platform defaults:

```bash
unset MAUI_UITEST_DIRECT_LAUNCH_MAC
unset MAUI_UITEST_DIRECT_LAUNCH
```

In PowerShell, use `$env:MAUI_UITEST_DIRECT_LAUNCH_MAC = 'false'`.
Set flags in the shell that starts the test runner.

### How startup and fixture switching work

The runner passes the issue description or gallery title as the `test` target:

| Platform | Startup mechanism |
| --- | --- |
| Android | Intent string extra |
| iOS and MacCatalyst | Process environment variable |
| Windows | URI-encoded JSON in `appArguments` |

The HostApp opens the target during initial-window creation. Missing, empty, or
unknown targets fall back to the gallery. Fixtures without a startup target do
not use direct launch, regardless of the flag.

- Android, iOS, and MacCatalyst reuse driver sessions and relaunch with the current fixture's configuration.
- Switching fixtures replaces startup configuration, so the previous target is not reused.
- Resets and recovery keep the current target. Gallery subpage selection and readiness checks run inside fixture retries.
- Android resets use Appium's `am start -S` path to stop and relaunch with current extras, including when clearing a target.
- Direct Apple launches stop if termination fails, rather than foregrounding a stale page.
- Windows recreates its session for each direct fixture and reset because launch arguments cannot change within an existing session.

### Compare direct launch with gallery navigation

The Android and iOS defaults are experimental. Enabling direct launch does not
mean that the full native CI matrix has been validated.

1. Run both modes with the **same build, tests, device, runtime, configuration arguments, shard, and test order**.
2. Archive results and logs after every run, before the runner replaces them.
3. Repeat and interleave both modes. Compare total execution time and reliability, including failed attempts.

Use `.github/scripts/BuildAndRunHostApp.ps1`. For example, in PowerShell:

```powershell
$env:MAUI_UITEST_DIRECT_LAUNCH_IOS = 'false'
pwsh .github/scripts/BuildAndRunHostApp.ps1 -Platform ios -DeviceUdid <udid> `
  -TestFilter 'FullyQualifiedName~AbsoluteLayoutFeatureTests|FullyQualifiedName~StepperFeatureTests|FullyQualifiedName~ShellSearchHandlerFeatureTests'
# Archive the results/logs before the runner replaces them.
$env:MAUI_UITEST_DIRECT_LAUNCH_IOS = 'true'
pwsh .github/scripts/BuildAndRunHostApp.ps1 -Platform ios -DeviceUdid <udid> `
  -TestFilter 'FullyQualifiedName~AbsoluteLayoutFeatureTests|FullyQualifiedName~StepperFeatureTests|FullyQualifiedName~ShellSearchHandlerFeatureTests'
```

Include issue fixtures, gallery fixtures, fixture switching, subpage resets,
`Issue34211` on Android (density recreation), and instrumentation retries.
Run complete stateful fixtures: one passing method does not validate the fixture.
Utility tests in `UITest.NUnit.Tests` cover startup and lifecycle logic but do not
replace native runs.

Record failures, hangs, timeouts, retries, test names/counts, skips, and total
wall-clock time. The logs also provide:

| Log prefix | Measures |
| --- | --- |
| `UITest session` | Session creation, including failed creation |
| `UITest fixture` | Fixture preparation, including retries and subpage selection |

For Windows, include session disposal and recreation in the total time, not just
the time saved by skipping gallery navigation.

### Required before rollout

Repeat the comparison in each platform's actual `maui-pr-uitests` configuration.
Investigate the Android **CoreCLR ShellSearch setup timeout** and iOS **Stepper
assertion failures** reported in
[dotnet/maui#39621](https://github.com/dotnet/maui/pull/39621), with direct launch
disabled as the control in the same CI lane. Keep the Android runtime set to
CoreCLR in both modes. Multiple failed tests caused by one fixture-setup timeout
are not independent defects.

Require **no increase in failures, hangs, or timeouts**. Do not weaken assertions,
change goldens or tolerances, or add skips to obtain passing results.
Roll out platforms separately after demonstrating reliability and an end-to-end
performance benefit. Keep Windows opt-in until its session cost is measured.

## Creating a UI Test

### Step 1: Create the HostApp Page

**File:** `src/Controls/tests/TestCases.HostApp/Issues/IssueXXXXX.xaml`

```xml
<?xml version="1.0" encoding="utf-8" ?>
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             Title="Issue XXXXX - Issue Title">

    <VerticalStackLayout Padding="20" Spacing="10">
        <!-- CRITICAL: Every interactive element needs AutomationId -->
        
        <Label Text="Instructions or description"
               AutomationId="InstructionLabel"/>
        
        <Button Text="Click Me"
                AutomationId="ClickButton"
                Clicked="OnButtonClicked"/>
        
        <Label Text="Result will appear here"
               AutomationId="ResultLabel"
               IsVisible="False"/>
    </VerticalStackLayout>
</ContentPage>
```

**File:** `src/Controls/tests/TestCases.HostApp/Issues/IssueXXXXX.xaml.cs`

```csharp
namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, XXXXX, "Issue description", PlatformAffected.All)]
public partial class IssueXXXXX : ContentPage
{
    public IssueXXXXX()
    {
        InitializeComponent();
    }

    private void OnButtonClicked(object sender, EventArgs e)
    {
        ResultLabel.IsVisible = true;
        ResultLabel.Text = "Expected behavior verified";
    }
}
```

### Step 2: Create the NUnit Test

**File:** `src/Controls/tests/TestCases.Shared.Tests/Tests/Issues/IssueXXXXX.cs`

```csharp
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class IssueXXXXX : _IssuesUITest
{
    public IssueXXXXX(TestDevice device) : base(device)
    {
    }

    public override string Issue => "Clear description of what the issue is testing";
    
    [Test]
    [Category(UITestCategories.Button)]  // Use most appropriate category
    public void TestMethodName()
    {
        // Arrange - Setup initial state
        App.WaitForElement("ClickButton");
    
        // Act - Perform user interaction
        App.Tap("ClickButton");
    
        // Assert - Verify result
        App.WaitForElement("ResultLabel");
        
        // Optional: Screenshot verification
        VerifyScreenshot();
    }
}
```

## Common UI Test Operations

### Element Interaction

```csharp
// Single tap
App.Tap("ButtonAutomationId");

// Double tap
App.DoubleTap("ElementAutomationId");

// Long press
App.TouchAndHold("ElementAutomationId");

// Text entry
App.EnterText("EntryAutomationId", "Sample text");
App.ClearText("EntryAutomationId");

// Slider
App.SetSliderValue("SliderAutomationId", 0.5);

// Stepper
App.IncreaseStepper("StepperAutomationId");
App.DecreaseStepper("StepperAutomationId");
```

### Gestures

```csharp
// Swipe left to right
App.SwipeLeftToRight();

// Swipe right to left
App.SwipeRightToLeft();

// Drag and drop
App.DragAndDrop("SourceId", "TargetId");

// Pinch to zoom
App.PinchToZoomIn("ImageId");
App.PinchToZoomOut("ImageId");

// Tap coordinates
App.TapCoordinates(100, 100);
```

### Scrolling

```csharp
// Scroll down
App.ScrollDown("CollectionViewId");

// Scroll up
App.ScrollUp("CollectionViewId");

// Scroll to element
App.ScrollTo("TargetElementId", down: true);

// With custom strategy
App.ScrollDown("CollectionViewId",
ScrollStrategy.Gesture,
swipePercentage: 0.5);
```

### Waiting and Queries

```csharp
// Wait for element
App.WaitForElement("ElementAutomationId",
timeout: TimeSpan.FromSeconds(10));

// Wait until present (with retries)
App.QueryUntilPresent(() => App.WaitForElement("ElementId"));

// Wait until not present
App.QueryUntilNotPresent(() => App.WaitForElement("ElementId"));
```

### Navigation and Device

```csharp
// Navigate back
App.Back();

// App background/foreground
App.BackgroundApp();
App.ForegroundApp();

// Keyboard
App.DismissKeyboard();
bool isShown = App.IsKeyboardShown();
App.PressEnter();

// Orientation
App.SetOrientationLandscape();
App.SetOrientationPortrait();

// Theme (Android/iOS)
App.SetLightMode();
App.SetDarkMode();

// Screen recording (Android/iOS/Windows)
App.StartRecording();
// ... perform actions
App.StopRecording();

// Screenshots
App.Screenshot("TestName_Step1");
VerifyScreenshot();  // Automated screenshot comparison
```

## Test Categories

Use the most appropriate category per test:

```csharp
[Category(UITestCategories.Button)]
[Category(UITestCategories.Label)]
[Category(UITestCategories.Entry)]
[Category(UITestCategories.CollectionView)]
[Category(UITestCategories.ListView)]
[Category(UITestCategories.Navigation)]
[Category(UITestCategories.Layout)]
[Category(UITestCategories.Gestures)]
[Category(UITestCategories.Shell)]
[Category(UITestCategories.Border)]
[Category(UITestCategories.Image)]
[Category(UITestCategories.Slider)]
[Category(UITestCategories.Stepper)]
```

Apply the category that match the primary control being tested. For tests involving multiple controls, use the most relevant category.

**Only ONE category per test method.**

## Platform-Specific Tests

### Creating Platform-Specific Test Projects

Each platform can have unique tests:

**Android Tests** (`src/Controls/tests/TestCases.Android.Tests/IssueXXXXX.cs`):

```csharp
[Test]
[Category(UITestCategories.Android)]
public void AndroidOnlyFeature()
{
App.ToggleWifi();
// Android-specific test logic
}
```

**iOS Tests** (`src/Controls/tests/TestCases.iOS.Tests/IssueXXXXX.cs`):

```csharp
[Test]
[Category(UITestCategories.iOS)]
public void iOSOnlyFeature()
{
    App.Shake();
    // iOS-specific test logic
}
```

## Running Tests

### Quick Start: Running Specific Tests

For rapid development and debugging, you can run specific tests directly:

**Android:**

1. Deploy TestCases.HostApp to Android emulator/device:
   ```bash
   # Use local dotnet if available, otherwise use global dotnet
   ./bin/dotnet/dotnet build src/Controls/tests/TestCases.HostApp/Controls.TestCases.HostApp.csproj -f net10.0-android -t:Run
   # OR:
   dotnet build src/Controls/tests/TestCases.HostApp/Controls.TestCases.HostApp.csproj -f net10.0-android -t:Run
   ```

2. Run specific test:
   ```bash
   dotnet test src/Controls/tests/TestCases.Android.Tests/Controls.TestCases.Android.Tests.csproj --filter "FullyQualifiedName~Issue11311"
   ```

**iOS (3-step process):**

1. **Find iPhone Xs with highest API level:**
   ```bash
   # Extract UDID of iPhone Xs with highest iOS version
   UDID=$(xcrun simctl list devices available --json | jq -r '.devices | to_entries | map(select(.key | startswith("com.apple.CoreSimulator.SimRuntime.iOS"))) | map({key: .key, version: (.key | sub("com.apple.CoreSimulator.SimRuntime.iOS-"; "") | split("-") | map(tonumber)), devices: .value}) | sort_by(.version) | reverse | map(select(.devices | any(.name == "iPhone Xs"))) | first | .devices[] | select(.name == "iPhone Xs") | .udid')

   # Verify UDID was found
   if [ -z "$UDID" ]; then
       echo "ERROR: No iPhone Xs simulator found. Please create an iPhone Xs simulator before running iOS tests."
       exit 1
   fi

   echo "Using iPhone Xs with UDID: $UDID"
   ```

2. **Build the iOS app:**
   ```bash
   # Use local dotnet if available, otherwise use global dotnet
   ./bin/dotnet/dotnet build src/Controls/tests/TestCases.HostApp/Controls.TestCases.HostApp.csproj -f net10.0-ios
   # OR:
   dotnet build src/Controls/tests/TestCases.HostApp/Controls.TestCases.HostApp.csproj -f net10.0-ios
   ```

3. **Boot simulator and install app (non-blocking):**
   ```bash
   # Boot the simulator (will error if already booted, which is fine)
   xcrun simctl boot $UDID 2>/dev/null || true

   # Install the app to the simulator
   xcrun simctl install $UDID artifacts/bin/Controls.TestCases.HostApp/Debug/net10.0-ios/iossimulator-arm64/Controls.TestCases.HostApp.app

   # Verify simulator is booted
   xcrun simctl list devices | grep "$UDID"
   ```

4. **Run specific test:**
   ```bash
   dotnet test src/Controls/tests/TestCases.iOS.Tests/Controls.TestCases.iOS.Tests.csproj --filter "FullyQualifiedName~Issue11311"
   ```

**MacCatalyst:**

1. Deploy TestCases.HostApp to MacCatalyst:
   ```bash
   # Use local dotnet if available, otherwise use global dotnet
   ./bin/dotnet/dotnet build src/Controls/tests/TestCases.HostApp/Controls.TestCases.HostApp.csproj -f net10.0-maccatalyst -t:Run
   # OR:
   dotnet build src/Controls/tests/TestCases.HostApp/Controls.TestCases.HostApp.csproj -f net10.0-maccatalyst -t:Run
   ```

2. Run specific test:
   ```bash
   dotnet test src/Controls/tests/TestCases.Mac.Tests/Controls.TestCases.Mac.Tests.csproj --filter "FullyQualifiedName~Issue11311"
   ```

Mac screenshots retain logical window dimensions. The screenshot helper masks
only the bottom-left and bottom-right rounded-corner fringes before and after
display-scale normalization. The top and straight edges are not inset or masked.
Review and regenerate affected visual baselines when
changing this mask; do not increase comparison tolerances to hide edge differences.

### Multiple Screenshots in One Test

When a test verifies multiple UI states, use `VerifyScreenshotOrSetException`
with one exception variable for the entire test. This allows later states to be
captured even when an earlier screenshot comparison fails:

```csharp
Exception? exception = null;

VerifyScreenshotOrSetException(ref exception, "BeforeChange");
App.Tap("ChangeButton");
VerifyScreenshotOrSetException(ref exception, "AfterChange");

if (exception is not null)
{
    throw exception;
}
```

Keep the final rethrow after any cleanup so the test still fails if a screenshot
failed. Preserve screenshot names, cropping, tolerances, and other options.
UI interactions and assertions outside the screenshot helper still fail
immediately; this pattern does not make an invalid UI state safe to continue.
Tests capturing only one screenshot can continue to use `VerifyScreenshot`.

### Full Test Suite: Using Cake Build System

For comprehensive CI-like test runs:

Android, iOS, MacCatalyst, and Windows CI runs retry once after a failure using
the shared UI test runner. For an exact category group such as
`TestCategory=Editor|TestCategory=Effects|TestCategory=Essentials`, the second
attempt runs only the individual tests that failed, except for feature matrices.
Exact NUnit `fullname` selectors distinguish parameterized cases and retain the
original category/shard constraint. A generated `retry.runsettings` file uses
`NUnit.Where` instead of a
VSTest command-line filter, avoiding argument quoting and length limits.
NUnit XML provides inherited fixture and method categories; only categories in
the original group are selected. Missing, incomplete, unmappable, or ambiguous
test names fall back to the original filter with a warning. Custom filters retain
their original selection, and local runs do not retry. No extra retry is added.

Feature-matrix fixtures follow the `*FeatureTests` class naming convention.
When one fails, the retry selects that exact NUnit fixture instance, including
passing prerequisite tests, so ordered navigation and shared application state
are preserved. Other feature matrices and passing ordinary tests are not
selected. The original category/shard constraint still applies: tests outside
that lane are not added. This costs a full fixture rerun only after a failure,
without adding per-test app resets or extra retry attempts. New feature matrices
must retain this naming convention to receive fixture-level retries.

Feature-matrix subpage navigation belongs in fixture setup, not an `Order(1)`
test. Override `_GalleryUITest.GallerySubPageButton` with the entry button's
AutomationId and remove the corresponding wait/tap from the first test. Setup
then opens the subpage even when only a later method or a category shard is
selected. This reuses the existing once-per-fixture navigation without enabling
`ResetAfterEachTest`. Navigation setup alone does not remove other focus,
flyout, data, or nested-navigation dependencies; whole-fixture retries preserve
those existing ordered flows within the original shard. Tests should still
establish their own prerequisites, particularly when split across shards or
selected individually for local runs.

Explicitly separated preparation and test-project build phases on Android, iOS,
MacCatalyst, and Windows CI allow at most five total attempts per failed phase,
before test execution starts. These retries do not restart completed tests.
Local runs and device-test Cake targets do not retry these phases. Shared agent
provisioning also uses bounded setup-only recovery; see
[Setup-only retries](../.github/docs/maui-ci-facts.md#setup-only-retries) for its
coverage and limits.

NUnit XML is checked whether VSTest succeeds or throws. Fixture-only failures
such as `OneTimeTearDown` errors in other fixtures still retry their affected
categories because they cannot safely be attributed to individual tests. They
are recorded as TRX run errors if they persist. Missing or malformed reports are
logged without replacing an existing VSTest exception.

The published TRX combines untouched first-attempt results with retry results.
Failures not reported by the retry, or only skipped/inconclusive on retry, remain
failures. Failed NUnit cases must be confirmed passed by complete retry NUnit XML
for the same fully qualified name and assembly, even if VSTest reports success.
Fixture errors are cleared
only when retry NUnit XML confirms that the same fixture in the same assembly
completed successfully; omitted, skipped, or incomplete fixtures remain run
errors, even if all retained test cases passed.

Available raw TRX and NUnit XML files are copied before XML parsing,
reconciliation, or retry selection, including for full-filter retries. The
first attempt's snapshots are under `nunit-<id>/raw/` and the retry's snapshots
under `nunit-<id>/retry/raw/`, beneath the result directory. Retry output always
uses a separate directory, even when the first TRX is missing or malformed.
Only the combined top-level TRX is published; if the first TRX cannot be read,
the retry TRX is published instead. If raw reports cannot be archived, the runner
stops without retrying or overwriting the available evidence.

**Android:**

```powershell
./build.ps1 -Script eng/devices/android.cake --target=uitest-build
./build.ps1 -Script eng/devices/android.cake --target=uitest
```

**iOS:**

```powershell
./build.ps1 -Script eng/devices/ios.cake --target=uitest-build
./build.ps1 -Script eng/devices/ios.cake --target=uitest
```

**Windows:**

```powershell
./build.ps1 -Script eng/devices/windows.cake --target=uitest-build
./build.ps1 -Script eng/devices/windows.cake --target=uitest
```

**MacCatalyst:**

```powershell
./build.ps1 -Script eng/devices/catalyst.cake --target=uitest-build
./build.ps1 -Script eng/devices/catalyst.cake --target=uitest
```

### Filter Tests by Category

```bash
# Single category

dotnet cake eng/devices/android.cake --target=uitest --test-filter="TestCategory=Button"

# Multiple categories

dotnet cake eng/devices/android.cake --target=uitest --test-filter="TestCategory=Button|TestCategory=Navigation"

# Specific test name

dotnet cake eng/devices/android.cake --target=uitest --test-filter="FullyQualifiedName~IssueXXXXX"
```

### Visual Studio

1. Build test project (TestCases.Shared.Tests.csproj)
2. Tests appear in Test Explorer
3. Right-click and run

### Visual Studio Code

1. Install C# Dev Kit with .NET MAUI Extension
2. Build test project first
3. Open Testing panel
4. Click play icon next to test

## Best Practices

### AutomationId Best Practices

```xaml
// BAD - Generic names
<Button AutomationId="Button1"/>
<Label AutomationId="Label2"/>

// GOOD - Descriptive names
<Button AutomationId="SubmitButton"/>
<Label AutomationId="StatusLabel"/>
```

Do:

* Always set AutomationId on testable elements.
* Use descriptive, meaningful identifiers.
* Keep IDs consistent across test runs.
* Use unique IDs within the same view.
* Document complex ID schemes.

Don't:

* Use generic IDs like "button1" or "test".
* Reuse the same ID for different elements.
* Include spaces or special characters.
* Change IDs between test runs.
* Rely on Text property for identification.

### Always Wait for Elements

```csharp
// BAD - May fail
App.Tap("ButtonId");

// GOOD - Wait first
App.WaitForElement("ButtonId");
App.Tap("ButtonId");
```

### Test Orientation Changes

```csharp
[Test]
public void ResponsiveLayoutTest()
{
    App.WaitForElement("MainLayout");
    VerifyScreenshot("Portrait");

    App.SetOrientationLandscape();
    App.WaitForElement("MainLayout");
    VerifyScreenshot("Landscape");
}
```

### Best Practices for Assertions

Do:

* Use `VerifyScreenshot()` as primary validation.
* Wait for elements before asserting.
* Use descriptive assertion messages.
* Test one concept per test method.
* Validate both positive and negative cases.

Don't:

* Assert immediately without waiting.
* Use `Thread.Sleep()` instead of proper waits.
* Test multiple unrelated concepts in one test.
* Skip assertions (tests should validate something).
* Rely solely on element existence without visual validation.

## Troubleshooting

### Android App Crashes on Launch

If you encounter navigation fragment errors or resource ID issues when launching the Android HostApp:

```
java.lang.IllegalArgumentException: No view found for id 0x7f0800f8 (com.microsoft.maui.uitests:id/inward) for fragment NavigationRootManager_ElementBasedFragment
```

**Solution:** Read the crash logs to find the full exception and investigate the root cause:

```bash
# Monitor logcat for the full crash details
adb logcat -c  # Clear logcat buffer
adb logcat | grep -E "(FATAL|AndroidRuntime|Exception|Error|Crash)"
```

**Debugging Steps:**

1. **Find the full exception** in logcat - look for the complete stack trace

2. **Investigate the root cause**:
   - Does the resource ID (`0x7f0800f8`) actually exist in the APK?
   - Is the fragment being created before the resource is available?
   - Are there initialization order issues?
   - Check for null references or missing dependencies

3. **If you can't determine the fix**, ask for guidance with:
   - The full exception stack trace
   - What you've tried so far
   - Any patterns you've noticed

3. Check Android emulator is running:
   ```bash
   adb devices
   ```

## Pre-Commit Checklist

Before committing UI tests:

- Both projects compile without errors
- HostApp has XAML with proper `AutomationId` values
- Test project references match AutomationIds
- Naming convention matches (IssueXXXXX)
- Only ONE `[Category]` attribute per test
- Tests pass locally on at least one platform
- No build warnings


## Example: Complete Test

```csharp
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue22769 : _IssuesUITest
{
    public Issue22769(TestDevice device) : base(device)
    {
    }

    public override string Issue => "Background set to Transparent doesn't have the same behavior as BackgroundColor Transparent";
    
    [Test]
    [Category(UITestCategories.Navigation)]
    public void ModalPageBackgroundShouldBeTransparent()
    {
        // Wait for initial button
        App.WaitForElement("NavigateToModalButton");
        
        // Tap to navigate to modal
        App.Tap("NavigateToModalButton");
        
        // Verify modal page loaded
        App.WaitForElement("ModalPageLabel");
        
        // Verify transparent background allows seeing underlying content
        VerifyScreenshot();
    }
    
    [SetUp]
    public void Setup()
    {
        App.SetOrientationPortrait();
    }
}
```

## Xamarin.UITest Migration

If migrating from Xamarin.UITest:

| Xamarin.UITest | .NET MAUI Appium |
|---|---|
| `App.Tap(c => c.Marked("Id"))` | `App.Tap("Id")` |
| `App.WaitForElement(c => c.Marked("Id"))` | `App.WaitForElement("Id")` |
| `App.ScrollDownTo(...)` | `App.ScrollTo("ElementId", down: true)` |
| `App.SetOrientation(...)` | `App.SetOrientationPortrait()` |
| `App.Screenshot(...)` | `App.Screenshot(...)`/`VerifyScreenshot()` |

## Additional Resources

- [UITesting-Architecture.md](design/UITesting-Architecture.md) - CI/CD integration, advanced patterns, and architecture decisions
- [UI Testing Instructions](../.github/instructions/uitests.instructions.md) - Agent-specific UI testing guidelines
- [Appium Documentation](https://appium.io/docs/en/latest/)
- [NUnit Documentation](https://docs.nunit.org/)
- [.NET MAUI Testing Wiki](https://github.com/dotnet/maui/wiki/UITests)
- [UI Tests Pipeline](../eng/pipelines/ui-tests.yml) - CI/CD pipeline for UI tests

**Last Updated:** October 2025