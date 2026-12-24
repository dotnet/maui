# BenchmarkDotNet on iOS and Mac Catalyst

The app runs the attached-control rebind suite of [Benchmarks.Droid](../Benchmarks.Droid/README.md#attached-control-rebinds)
in-process on iOS and Mac Catalyst. It shares the scenarios (`RebindTemplates.cs`) and items
(`RebindItem.cs`) with the Android app, so results can be compared scenario by scenario.
Launching the app without `REBIND_RUN` does not start a benchmark.

## Attached-control rebinds

After [provisioning the repo SDK and building BuildTasks](../../../../docs/testing/LocalBuildAndTest.md),
run from the repository root:

```bash
# Mac Catalyst, on this Mac
./.dotnet/dotnet build src/Core/tests/Benchmarks.Apple/Benchmarks.Apple.csproj -t:RebindBenchmark -c Release -f net12.0-maccatalyst

# iOS, on a booted simulator
./.dotnet/dotnet build src/Core/tests/Benchmarks.Apple/Benchmarks.Apple.csproj -t:RebindBenchmark -c Release -f net12.0-ios -p:Device=<simulator UDID>
```

Optionally pass `-p:RebindFilter=<substring>` to run only matching scenarios (e.g. `Image` or `Mixed`)
and `-p:RebindOutput=<directory>` to change the output root (default `artifacts/rebind`). The target
builds the Release app, runs the suite, and copies the BDN GitHub Markdown, CSV and logs plus the app
console output (`app.log`) into a new run directory under the output root.

`Bind` and `BindLayoutAndCommit` match Android's `Bind` and `BindLayoutAndDraw`:

- `Bind` applies the new binding context and runs synchronous handler updates.
- `BindLayoutAndCommit` also measures and arranges through MAUI, runs UIKit layout on the native row
  (`SetNeedsLayout` + `LayoutIfNeeded`) and commits the layer tree with `CATransaction.Flush()`.
  It does not rasterize with `RenderInContext`, which would mostly measure CPU gradient and shadow drawing.

The row is hosted in a fixed-size `ContentView` (360 × up to 240 points, start-aligned) instead of being the
page content. Otherwise UIKit's own layout pass re-arranges the row to the window size after MAUI arranged it,
and layers that draw their content (`MauiCALayer`) are re-rasterized at window size on every rebind, so the
result would depend on the window size rather than on the control.

BenchmarkDotNet normalizes time and managed allocation to one rebind and counts process-wide managed
allocations, not native (Objective-C) heap bytes. During a BDN iteration the main thread stays inside
one block and runs the 64-rebind batches handed to it. UIKit's end-of-run-loop CoreAnimation commit,
which would otherwise lay out the page after every batch, and work queued to the main thread (such as
image-loading continuations) run between iterations, outside the measurement.

The app holds an `NSProcessInfo` activity (`UserInitiated | LatencyCritical`) while it runs. Without it, macOS
App Nap throttles the app once it has been in the background for about a minute, and the later scenarios of a
full run measured 3–4× slower than in isolation.

This is not a frame-time benchmark: it does not drive UICollectionView cell reuse or display frames.
Simulator timings are not representative of a device; use the simulator to compare allocations and
Mac Catalyst or a physical device for timings, on an otherwise idle machine. The app uses CoreCLR
without trimming (BDN reflects over the benchmark types). These measurements are not CI gates.

### Profiling a single scenario

`REBIND_PROFILE=<Scenario>:<Bind|BindLayoutAndCommit>:<batches>` skips BenchmarkDotNet, runs 50 warm-up
batches and then `<batches>` batches of 64 rebinds of one scenario, and prints one line:

```text
REBIND_PROFILE scenario=Entry layout=False rebinds=3200 us_per_rebind=446.12 bytes_per_rebind=13152.1
```

Use it to attach `sample`, Instruments or an EventPipe session to a steady rebind loop. On Mac Catalyst run
the app executable directly; for a simulator prefix the variables with `SIMCTL_CHILD_`:

```bash
REBIND_RUN=$(uuidgen | tr -d - | tr A-Z a-z) REBIND_PROFILE=Entry:Bind:50 \
  artifacts/bin/Benchmarks.Apple/Release/net12.0-maccatalyst/maccatalyst-arm64/MauiBenchmarks.app/Contents/MacOS/Microsoft.Maui.Benchmarks.Apple
```

| Variable | Meaning |
|---|---|
| `REBIND_RUN` | Required. GUID in `N` format naming the run directory. |
| `REBIND_FILTER` | Optional scenario substring. |
| `REBIND_OUTPUT` | Optional output root. Defaults to the app's `Documents/rebind`. |
| `REBIND_PROFILE` | Optional single-scenario profile mode, see above. |
