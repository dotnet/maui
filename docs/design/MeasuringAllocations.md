# Measuring allocations and guarding against regressions

How to measure allocations and lock a fix in with a test, from a startup and navigation
investigation of the `--sample-content` app (Release, Android, Pixel 10) that led to about 20
fixes (e.g. #41152, #41153, #41161, #41181, #41200). Coding rules:

- [`controls-core-performance.instructions.md`](../../.github/instructions/controls-core-performance.instructions.md):
  per-element Controls code.
- [`performance-hotpaths.instructions.md`](../../.github/instructions/performance-hotpaths.instructions.md):
  layout, scrolling, items and graphics.
- [`android.instructions.md`](../../.github/instructions/android.instructions.md#java-peers-and-jni-cost):
  Java peers, listeners and JNI.
- [`sourcegen-performance.instructions.md`](../../.github/instructions/sourcegen-performance.instructions.md):
  XAML source generator output.

## Pick the cheapest measurement

| Question | Tool | Notes |
|---|---|---|
| Does this path allocate, and how much? | Unit test with `GC.GetAllocatedBytesForCurrentThread()` | Exact; prefer it. |
| How many objects of a type exist, and who holds them? | `.gcdump` (`dotnet-gcdump`) | Retained bytes and owners; read programmatically. |
| Which stacks allocate? | EventPipe allocation trace (`dotnet-trace`) | Per-type totals exact up to the last sample (a stopped trace can miss the tail); per-stack splits statistical. |
| Does the app allocate less? | `GC.GetTotalAllocatedBytes(true)` at first draw and after settling, device A/B | Alternate base and head launches; report ranges. |
| How many Java peers exist? | `Java.Interop.JniEnvironment.Runtime.ValueManager.GetSurfacedPeers().Count` | After forced GCs. |
| Is it faster? | BenchmarkDotNet, or alternating device runs | Timing on a shared device or emulator is noise. |

Counts are stable across runs; timing isn't. On a shared device, report counts only.

## Isolating managed app construction

`src/Core/tests/Benchmarks` contains `MauiAppStartupBenchmarker` and
`MauiAppStartupPhaseBenchmarker`. Build with the repository SDK after following
[the fresh-worktree recipe](../testing/LocalBuildAndTest.md):

```bash
./.dotnet/dotnet build src/Core/tests/Benchmarks/Core.Benchmarks.csproj -c Release
PATH="$PWD/.dotnet:$PATH" DOTNET_ROOT="$PWD/.dotnet" \
  ./.dotnet/dotnet artifacts/bin/Core.Benchmarks/Release/net12.0/Core.Benchmarks.dll \
  --filter '*MauiAppStartup*' --artifacts artifacts/startup/bdn --exporters json
```

The end-to-end benchmark measures builder creation, configuration, `Build()`, and
the first `IApplication` resolution. Disposal is outside the timed operation.
`FirstConstruction` uses one invocation in each of ten fresh processes with no
warmup; `WarmedConstruction` reuses a process but creates a fresh app each time.
Do not treat the cold job's `MemoryDiagnoser` column as first-call allocations:
BDN collects allocation statistics in a separate diagnostic invocation.

The phase benchmarks prepare fresh inputs outside measurement and batch 64
operations to reduce harness overhead; built apps coexist until iteration
cleanup, which disposes them in reverse order. Use the serial probe below to
cross-check allocations without that batching. `BuildServiceProvider` is a lower bound,
not equivalent to `Build()`: it omits MAUI's default logging setup, `MauiApp`
construction, and `IMauiInitializeService` resolution/execution.

Scenarios are `Empty` (core defaults disabled), `Defaults`, `Controls`,
`ControlsWithFonts`, `ControlsWithLogging` (logging infrastructure, no output
provider), `ControlsWithAspire`, and `ControlsWithPreferences` (one custom
`IPreferences` registration, including the app-owned lazy version-tracking bridge
and disposal). `Empty` is a diagnostic control, not a
supported replacement for a normally configured application. Fonts and logging
are separate additions to `Controls`, not cumulative.

The phase benchmarks run both `ControlsWithFonts` (no Essentials overrides) and
`ControlsWithPreferences`. The Essentials bridge checks registration availability
before resolving optional services with the built-in DI provider; resolving every
missing interface would create per-provider DI bookkeeping even when no Essentials
API is used. Custom and wrapping providers retain normal resolution because they
can expose services unknown to a forwarded registration checker. Registration
checks do not replace the real resolution of registered factories or change their
order, facade ownership, or cleanup.

These are **plain managed `net12.0` benchmarks**, not native launch benchmarks:
they use an empty `IApplication` stub and a synchronous dispatcher, without app
XAML, platform handlers, a window, or first draw. Font aliases are registered but
native fonts are not loaded. The project disables ReadyToRun. Hot Reload is
disabled and Aspire environment propagation is disabled except in
`ControlsWithAspire`, matching optimized app defaults; an ordinary console host
does not import the MAUI targets that set those switches.

### Traces and exact phase allocation probes

The same executable has a profiler mode that bypasses BDN:

```bash
# scenario, construction count, seconds to retain the final app before disposal
./.dotnet/dotnet artifacts/bin/Core.Benchmarks/Release/net12.0/Core.Benchmarks.dll \
  --startup-profile ControlsWithFonts 1000 0

dotnet-trace collect --profile dotnet-sampled-thread-time \
  --providers 'Microsoft-Windows-DotNETRuntime:0x100043A801D:5,Microsoft-Maui-Startup-Profiling:0xffffffffffffffff:4' \
  -o artifacts/startup/construction.nettrace -- \
  ./.dotnet/dotnet artifacts/bin/Core.Benchmarks/Release/net12.0/Core.Benchmarks.dll \
  --startup-profile ControlsWithFonts 1 0
```

Run the probe **without a trace** for allocation counts. Its CSV reports elapsed
microseconds and `GC.GetAllocatedBytesForCurrentThread()` deltas for
`CreateBuilder`, `Configure`, `Build`, `ResolveApplication`, and `Dispose`.
Iteration zero is cold; later iterations reuse JIT code and process-wide caches,
but not the service provider. These counts exclude background-thread allocation.
EventSource phase boundaries are outside the measured regions and automatic
activity tracking is disabled. Collect a separate repeated-construction trace
when one startup is too short to sample; do not call its percentages cold-start
percentages. The managed stack-sampling profile estimates thread time, not
kernel-measured CPU time.

For retained objects, launch `--startup-profile ControlsWithFonts 1 60`, wait for
`READY pid=...`, then use `dotnet-gcdump collect -p <pid> -o ...` and, separately,
`dotnet-counters collect -p <pid> --counters System.Runtime --duration 00:00:05`.
One app stays alive until the hold ends. Dumps/counters also include the runtime,
profiling harness, and diagnostic infrastructure; they are not app-only totals.
Counters attached after construction cannot identify sub-millisecond startup
phases. Logging and CSV formatting happen outside the measured startup regions.

For native corroboration, use `src/Controls/samples/Controls.Sample.Profiling`,
which uses the default XAML source generator. Capture from suspended runtime
startup using the Android workflow below. Keep its native/ReadyToRun results
separate from the untrimmed managed benchmark.

## Pitfalls that produced wrong conclusions

- **`EnableDiagnostics=true` also enables MAUI XAML diagnostics.** `EnableMauiDiagnostics`
  defaults to `$(EnableDiagnostics)` and is on in non-optimized builds
  (`src/Core/src/nuget/buildTransitive/Microsoft.Maui.Core.After.targets`). The source generator
  then emits `RegisterSourceInfo` (a `Uri` and `SourceInfo`) per XAML object, about 0.4 MB in the
  sample. Trace builds need `-p:EnableMauiDiagnostics=false`.
- **No GC runs early in Android startup.** dotnet/android's `StartupNoGCRegion` blocks GCs for
  about 10 s or 24 MB, until `Activity.ReportFullyDrawn()`, which MAUI doesn't call. Garbage and
  transient Java peers stay resident, so startup dumps contain garbage. Force full GCs before
  counting live objects; "allocated by first draw" and "retained after GC" are different metrics.
- **Per-stack attribution is sampled.** `GCSampledObjectAllocationHigh` is throttled per type;
  each event carries all allocations of that type since the last sample but only one stack. For
  frequent types (`String`, `Int32[]`, `BindablePropertyContext`) a stack can be credited with
  others' allocations; large `String` tiles under fonts or `OnMeasure` were artefacts. Trust
  per-type counts and confirm sites by reading code or with a unit probe.
- **Tooling traps:** analyzers can drop nested generic names (``Dictionary`2+Entry<…>[]`` shown as
  `Dictionary<…>[]`); `dotnet-gcdump report` columns were unreliable (walk the graph via
  `GCHeapDump`); this runtime wrote empty `BulkType` names (resolve TypeDef tokens against
  `linked/` assemblies).
- **Heap "held by finalizer handles" is often transient** (up to 40% after navigation, including
  Java peers). Check that it drains over 2–3 GCs before calling it a leak.
- **Dictionaries don't shrink.** Peak capacity after a busy phase is slack, not a leak; compare
  counts.

## Device workflow (Android)

1. Build Release for one RID:
   `-p:EnableDiagnostics=true -p:EnableMauiDiagnostics=false -p:DiagnosticAddress=127.0.0.1 -p:DiagnosticPort=<port> -p:DiagnosticSuspend=true -p:DiagnosticListenMode=connect`.
2. Route: `dotnet-dsrouter server-server --tcp-server 127.0.0.1:<port> --ipc-server /tmp/<unique>.sock`
   and `adb -s <serial> reverse tcp:<port> tcp:<port>`.
3. Collect with `dotnet-trace collect` or `dotnet-gcdump collect` using
   `--diagnostic-port /tmp/<unique>.sock,connect`. For allocation stacks, enable the runtime
   provider's GC and allocation-sampling keywords (e.g. `Microsoft-Windows-DotNETRuntime:0x40280019:5`).
4. Without a trace, log `GC.GetTotalAllocatedBytes(true)` at first draw and after settling, then
   `GC.GetTotalMemory(true)`; unique `ApplicationId` per variant, alternating launches.

Record the experiment contract per
[`copilot-instructions.md`](../../.github/copilot-instructions.md#performance-measurements).
Build the baseline from the baseline commit, not with `git stash` (shared by all worktrees).

## Regression guards: allocation-count unit tests

After removing an allocation, add a test that fails if it returns:

```csharp
// src/Controls/tests/Core.UnitTests/TypedBindablePropertyUnitTests.cs
[Fact]
public void RepeatedLegacySliderValueReadsDoNotAllocate()
{
	var slider = new Slider { Value = 0.25 };
	BindableProperty property = Slider.ValueProperty;
	object value = slider.GetValue(property); // warm up: first-call caches, statics, JIT
	long before = GC.GetAllocatedBytesForCurrentThread();
	for (int i = 0; i < 100; i++)
		value = slider.GetValue(property);
	long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

	Assert.Equal(0, allocated);
	Assert.Equal(0.25, Assert.IsType<double>(value));
}
```

- **Warm up first**; first calls fill caches and run static constructors.
- **Repeat** (e.g. 100 times) so small per-call costs show. If the thread is noisy, take the
  minimum over attempts (`PropertyMapperExtensionTests`).
- **Assert `0`** for allocation-free paths; otherwise a commented budget ("at most one boxed
  double per update" in `VisualElementTests`). Compare two variants when sizes vary by runtime
  (`PropertyChangeEventArgsUnitTests.DoesNotPreallocateForItsCapacity`, #41186).
- **Keep the measured region synchronous**; async continuations allocate and may switch threads.
- **`GC.KeepAlive` inputs** after measuring, and **assert the result** too.
- **Show the test fails before the fix**, and say so in the PR.
- **For lazy state, assert existence**: the object (internal field, `GetContext(...)`) is null
  after the common path and exists once the feature is used (`GestureManagerTests`, #41181;
  `VisualStateManagerTests`, #41162).
- **For many subscribers on one object**, assert no per-subscriber copying
  (`ScalableEventHandlerTests.UnsubscribingManyBindableObjectHandlersDoesNotCopyInvocationLists`,
  #41188), or that per-item bytes don't grow between, say, 1,000 and 4,000 items.
- **For cached per-target delegates**, compare first attachment with reattachment using
  equally sized, warmed-up listener stores. `DynamicResourceTests.FirstParentAttachmentDoesNotAllocateADelegatePerChild`
  guards direct child resource notifications without a runtime-specific byte budget.
- **For Java peers**, use a device test counting `GetSurfacedPeers()` around repeated calls
  (#41182, #41185).

More examples on `main`: `TypedBindingCompatibilityTests`, `PathBoundsTests` (#41154),
`PlatformCanvasTests.Android.cs`, and the brush resubscribe/unsubscribe guards in
`WeakEventProxyTests`. The latter isolate delegate allocations with a single subscriber;
multicast event stores and first-use weak references can still allocate.

For leak tests, follow the GC and runtime-async guidance in
[`copilot-instructions.md`](../../.github/copilot-instructions.md#runtime-async-and-gcleak-tests).
