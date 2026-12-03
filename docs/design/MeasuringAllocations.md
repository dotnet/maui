# Measuring allocations and guarding against regressions

This note covers how to measure memory and allocation changes in MAUI and how to lock a
fix in with a test. It comes from a startup and navigation investigation of the
`dotnet new maui --sample-content` app (Release, android-arm64, CoreCLR, Pixel 10) that
led to about 20 fixes, for example #41149, #41152, #41153, #41161, #41162, #41181, #41186,
#41188 and #41200.

The coding rules that came out of it are in:

- [`controls-core-performance.instructions.md`](../../.github/instructions/controls-core-performance.instructions.md):
  per-element cost in `BindableObject`, `Element`, styles and visual states.
- [`performance-hotpaths.instructions.md`](../../.github/instructions/performance-hotpaths.instructions.md):
  layout, scrolling, items and graphics hot paths.
- [`android.instructions.md`](../../.github/instructions/android.instructions.md#java-peers-and-jni-cost):
  Java peers, listeners and JNI.
- [`sourcegen-performance.instructions.md`](../../.github/instructions/sourcegen-performance.instructions.md):
  per-instance cost of XAML source generator output.

## Pick the cheapest measurement that answers the question

| Question | Tool | Notes |
|---|---|---|
| Does this code path allocate, and how much? | A unit test with `GC.GetAllocatedBytesForCurrentThread()` | Exact and deterministic. Prefer it. |
| How many objects of a type exist, and who holds them? | A `.gcdump` (`dotnet-gcdump`) | Retained bytes and owners. Read it programmatically (see below). |
| Which call stacks allocate? | An EventPipe allocation trace (`dotnet-trace`) | Per-type totals are exact. Per-stack splits are statistical. |
| Does the app allocate less overall? | `GC.GetTotalAllocatedBytes(true)` logged at first draw and after settling, A/B on a device | Alternate base and head launches; report ranges. |
| How many Java peers exist (Android)? | `Java.Interop.JniEnvironment.Runtime.ValueManager.GetSurfacedPeers().Count` | Read after forced GCs for live counts. |
| Is it faster? | BenchmarkDotNet, or several alternating device runs | Timing on a shared device or emulator is noise; don't claim it. |

Object and byte counts are stable across devices and runs. Timing is not. When the device is
shared or the host is loaded, report allocation and object counts, and call timing
inconclusive.

## Pitfalls that produced wrong conclusions

- **`-p:EnableDiagnostics=true` also turns on MAUI XAML diagnostics.** `EnableMauiDiagnostics`
  defaults to `$(EnableDiagnostics)` and is also on in non-optimized builds
  (`src/Core/src/nuget/buildTransitive/Microsoft.Maui.Core.After.targets`). The XAML source
  generator then emits `VisualDiagnostics.RegisterSourceInfo` (a `Uri` and a `SourceInfo`) for
  every XAML object, about 0.4 MB in the sample. Add `-p:EnableMauiDiagnostics=false` to trace
  builds and keep `EnableDiagnostics=true` for the transport.
- **There is no GC early in an Android app's startup.** dotnet/android's `StartupNoGCRegion`
  suppresses GCs for about 10 s or 24 MB, until `Activity.ReportFullyDrawn()`, which MAUI
  doesn't call. Garbage and transient Java peers (with their global refs and registry entries)
  all stay resident, so a startup heap dump contains garbage. Force full GCs before counting
  live objects, and treat "allocated by first draw" and "retained after GC" as different
  metrics.
- **Per-stack allocation attribution is sampled.** `GCSampledObjectAllocationHigh` is
  throttled per type. Each event carries every allocation of that type since the previous
  sample, but only the sampled allocation's stack. For frequent types (`String`, `Int32[]`,
  `BindablePropertyContext`) a single stack can be credited with allocations from elsewhere.
  Large `String` tiles under fonts, `OnMeasure` or status-bar code were artefacts. Trust
  per-type counts; confirm a suspected site by reading the code or with a unit probe.
- **Analyzers can mislabel nested generic types.** Cutting a type name at the first back-tick
  turns `Dictionary`2+Entry<…>[]` into `Dictionary<…>[]`. Keep the nested name.
- **`dotnet-gcdump report` columns were unreliable for these dumps.** Load the dump with
  `GCHeapDump` from the dotnet-gcdump tool assembly and walk the graph yourself (counts by
  type, owners, root paths).
- **This runtime wrote empty type names in `BulkType` events.** Resolve names from TypeDef
  tokens against the trimmed assemblies in the app's `linked/` folder.
- **A heap "held by finalizer handles" is often transient.** After navigation, objects waiting
  for finalizers (including Java peers) can be 40% of a dump. Check whether they drain over 2
  to 3 GC cycles before calling it a leak.
- **Dictionaries don't shrink.** A registry or table at peak capacity after one busy phase is
  slack, not a leak. Compare counts, not capacities.

## Device workflow (Android)

1. Build Release for one RID with the diagnostics transport but without MAUI diagnostics:
   `-p:EnableDiagnostics=true -p:EnableMauiDiagnostics=false -p:DiagnosticAddress=127.0.0.1 -p:DiagnosticPort=<port> -p:DiagnosticSuspend=true -p:DiagnosticListenMode=connect`.
2. Route the port: `dotnet-dsrouter server-server --tcp-server 127.0.0.1:<port> --ipc-server /tmp/<unique>.sock`
   and `adb -s <serial> reverse tcp:<port> tcp:<port>`.
3. Collect with `dotnet-trace collect --diagnostic-port /tmp/<unique>.sock,connect` or
   `dotnet-gcdump collect --diagnostic-port /tmp/<unique>.sock,connect`. For allocation stacks,
   enable the runtime provider's GC and allocation-sampling keywords (for example
   `Microsoft-Windows-DotNETRuntime:0x40280019:5`).
4. For whole-app A/B numbers without a trace, log `GC.GetTotalAllocatedBytes(true)` at first
   draw and a few seconds later, then `GC.GetTotalMemory(true)` after a forced collection.
   Use a unique `ApplicationId` per variant and alternate base and head launches.

Record the experiment contract (commits, configuration, SDK, device, host load) as described in
[`copilot-instructions.md`](../../.github/copilot-instructions.md#performance-measurements).
Build the baseline from the baseline commit; don't reconstruct it with `git stash`, which is
shared by every worktree.

## Regression guards: allocation-count unit tests

Once a fix removes an allocation, add a unit test that fails if the allocation comes back. Count
bytes on the current thread around the operation:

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

Guidelines:

- **Warm up first.** The first call fills caches, runs static constructors and may allocate
  legitimately. Measure later calls.
- **Repeat the operation** (for example 100 times) so a small per-call allocation is clearly
  visible. When background work on the same thread can add noise, take the minimum over a few
  attempts, as `PropertyMapperExtensionTests` does.
- **Assert `0` when the path should be allocation-free.** Otherwise assert a budget derived
  from the expected objects, with a comment, for example "at most one boxed double per update"
  in `VisualElementTests`, or "no more than 8 pointers per read" for a returned `SolidPaint`.
  Compare two variants instead of a constant when sizes differ across runtimes, as
  `PropertyChangeEventArgsUnitTests.DoesNotPreallocateForItsCapacity` does (#41186).
- **Keep the measured region synchronous.** Don't `await` inside it; runtime-async
  continuations allocate and can move to another thread, where this counter doesn't see them.
- **Keep inputs alive** with `GC.KeepAlive` after the measurement, so the test measures the
  operation rather than a collected object.
- **Check behavior too.** Assert the result as well as the bytes, so an allocation-free but
  wrong implementation fails.
- **Prove the guard works.** The test should fail on the code before the fix. Say so in the PR.
- **Test existence, not just bytes, for lazy state.** For "created only when needed" fixes, assert
  that the lazy object doesn't exist (an internal field or `GetContext(...)` is null) after the
  common path, and does exist after the feature is used. See `GestureManagerTests` (#41181) and
  `VisualStateManagerTests` (#41162).
- **Test scaling for many-to-one subscriptions.** When many items subscribe to one shared
  object, assert that subscribing and unsubscribing doesn't copy per-subscriber state (see
  `ScalableEventHandlerTests.UnsubscribingManyBindableObjectHandlersDoesNotCopyInvocationLists`,
  #41188), or measure per-item bytes at two sizes (for example 1,000 and 4,000 items) and check
  they don't grow with N.
- **Use device tests for Java peers.** Count `GetSurfacedPeers()` before and after repeated calls
  (#41182, #41185).

Existing examples on `main`:

- `src/Controls/tests/Core.UnitTests/TypedBindablePropertyUnitTests.cs`: repeated get/set
  doesn't allocate.
- `src/Controls/tests/Core.UnitTests/TypedBindingCompatibilityTests.cs`: binding apply and
  unchanged-value notifications don't allocate.
- `src/Controls/tests/Core.UnitTests/VisualElementTests.cs`: budgeted frame updates.
- `src/Core/tests/UnitTests/PropertyMapperExtensionTests.cs`: minimum over attempts.
- `src/Graphics/tests/Graphics.Tests/PathBoundsTests.cs`: allocation-free path bounds (#41154).
- `src/Graphics/tests/DeviceTests/Tests/PlatformCanvasTests.Android.cs`: platform canvas.

For leak tests (objects must be collectable), follow the GC and runtime-async guidance in
[`copilot-instructions.md`](../../.github/copilot-instructions.md#runtime-async-and-gcleak-tests)
instead.
