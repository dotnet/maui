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

For Android scrolling, measure BoxView draw allocations around the native view's `Draw`
using `GC.GetAllocatedBytesForCurrentThread()`, and measure total process allocation
separately across the same window. Android records a custom `GraphicsView` drawable's
first draw into a fresh `Picture`, so a late blend mode composites only with the drawable's
earlier draws. If that draw used no blend mode, later draws of the same drawable type go
straight to the Android canvas; a view whose unrecorded draw does use a blend mode records
from then on. The built-in shape drawable never records because it never sets a blend mode.
Gradient fills reuse their Java shader while the paint, its stops and the bounds are unchanged.

For built-in Controls shapes, measure repeated draws at the same bounds separately from draws
that change the geometry or size. The internal drawing path can reuse the measured geometry,
while public path getters still return mutable paths owned by their callers.

For Android `ICanvas.DrawString`, report repeated labels and changing text or font metrics
separately. The layout cache trades a bounded number of live Java peers for less transient
allocation; the retained peer count does not measure how many wrappers were created.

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

## Rebind microbenchmarks

Use the attached-control BenchmarkDotNet suite for [Android](../../src/Core/tests/Benchmarks.Droid/README.md#attached-control-rebinds)
or [iOS and Mac Catalyst](../../src/Core/tests/Benchmarks.Apple/README.md#attached-control-rebinds)
to compare managed bytes per rebind for individual controls and a mixed row. Both apps share the same scenarios.
Compare `Bind` with `BindLayoutAndDraw` (Android) or `BindLayoutAndCommit` (Apple) to see how much
synchronous layout and draw or commit add. This does not measure a full CollectionView scroll: use a
device trace for recycler callbacks, async image completion, hardware rendering
or frame-level attribution. The suite is a measurement tool, not a regression gate.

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
