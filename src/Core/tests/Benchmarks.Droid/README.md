# BenchmarkDotNet on Android

The benchmark app runs BenchmarkDotNet in-process using Android instrumentation.
Launching the app normally does not start a benchmark.

## Attached-control rebinds

The same scenarios run on iOS and Mac Catalyst in [Benchmarks.Apple](../Benchmarks.Apple/README.md).

After [provisioning the repo SDK and building BuildTasks](../../../../docs/testing/LocalBuildAndTest.md),
boot an arm64 or x86_64 emulator or connect a physical device. From the repository root:

```bash
./.dotnet/dotnet build src/Core/tests/Benchmarks.Droid/Benchmarks.Droid.csproj -t:RebindBenchmark -c Release -p:Device=emulator-5554
```

Replace `emulator-5554` with the exact serial from `adb devices`. Optionally pass
`-p:RebindFilter=<substring>` to run only matching scenarios (e.g. `Image` or `Mixed`),
`-p:RebindOutput=<directory>` to change the output root (default `artifacts/rebind`), and
`-p:RuntimeIdentifier=android-x64` for an x86_64 emulator. The target builds and installs
the Release app, runs the suite on that device, and pulls the BDN GitHub Markdown, CSV,
and logs into a new run directory under the output root.

Each scenario keeps its native view attached to a MAUI activity and alternates
between two prepared items via source-generated one-way bindings. `Bind` applies
the new context and runs synchronous handler updates. `BindLayoutAndDraw` also
measures and arranges through MAUI and draws the native root into a reusable software canvas.
BenchmarkDotNet normalizes time and managed allocation to one rebind. It includes
one main-thread dispatch and wait per 64 rebinds and counts process-wide managed
allocations, not Java/native heap bytes. Setup, bitmap creation and item creation are
outside the measured method.

This is not a frame-time benchmark: it does not drive RecyclerView recycling,
hardware rendering or one display frame per item. Image loading is initiated but
not awaited per rebind, so the numbers do not represent decode or rendering
completion, and work queued by controls can cross measurement windows. The
`Mixed` scenario is a compact grid modeled on a heterogeneous recycled row.
Use the emulator to exercise the suite and compare allocations; collect
representative timings on an otherwise idle physical device. Keep runtime mode,
device and scenario settings the same for comparisons. The app uses CoreCLR
with ReadyToRun and trimming disabled. BDN 0.13.10 may label the runtime NativeAOT
because Android loads core assemblies from the APK without a standalone assembly
path. These measurements are not CI gates.

## List item creation

Rebinding reuses an item's views; a list creates new ones at startup, while the first scroll fills the
RecyclerView pool, and whenever the pool is empty. `CreateBenchmarks` measures that, for the XAML item templates
of the `dotnet new maui --sample-content` app (compiled by the XAML source generator, with the template's
styles applied) and for every control of the rebind suite:

```bash
./.dotnet/dotnet build src/Core/tests/Benchmarks.Droid/Benchmarks.Droid.csproj -t:CreateBenchmark -c Release -p:Device=<serial> [-p:CreateFilter=XamlTask]
```

Each method runs one more stage than the previous one, so differences between methods are stage costs:
`Inflate` (`DataTemplate.CreateContent`), `Bind` (binding context), `Handler` (handlers and native views),
`Attach` (adding to an attached window), `Layout` (measure, arrange and software draw). `Holder` runs the
CollectionView adapter path instead: `CreateViewHolder`, `BindViewHolder`, attach, measure, layout and draw.

For a quicker per-stage breakdown with Java heap bytes, JNI global references and native view counts, and the
cold cost of the first item in the process, run the probe after installing the app:

```bash
adb -s <serial> shell am instrument -w -e create-probe "$(uuidgen | tr -d - | tr A-Z a-z):XamlTask,Label:64" \
  com.microsoft.maui.benchmarks/com.microsoft.maui.MainInstrumentation
```

The probe writes `files/create-probe/<run>.csv` in the app's external data directory. Use `all` for every scenario,
`parts` for individual native constructions, and append `:mappers` to a build with
`-p:MauiEnableHandlerInstrumentation=true` to rank handler mappings. The app uses JIT, so cold numbers include
JIT compilation that a ReadyToRun app avoids.

## Legacy handler creation and image loading benchmarks

```bash
./.dotnet/dotnet build src/Core/tests/Benchmarks.Droid/Benchmarks.Droid.csproj -t:Benchmark -c Release
```

These print output like:

    I/DOTNET  : // * Summary *
    I/DOTNET  :
    I/DOTNET  : BenchmarkDotNet=v0.13.1, OS=Unknown
    I/DOTNET  : Unknown processor
    I/DOTNET  :   [Host] : .NET 6.0.0 (6.0.21.52210), Arm64 RyuJIT
    I/DOTNET  :
    I/DOTNET  : Toolchain=InProcessEmitToolchain
    I/DOTNET  :
    I/DOTNET  : |            Method |       Mean |    Error |   StdDev |  Gen 0 | Allocated |
    I/DOTNET  : |------------------ |-----------:|---------:|---------:|-------:|----------:|
    I/DOTNET  : |            Border |   242.3 µs |  1.34 µs |  1.25 µs | 0.9766 |      5 KB |
    I/DOTNET  : |       ContentView |   258.3 µs |  0.49 µs |  0.43 µs | 1.4648 |      6 KB |
    I/DOTNET  : | ActivityIndicator |   380.3 µs |  1.40 µs |  1.31 µs | 0.9766 |      5 KB |
    I/DOTNET  : |             Label |   542.2 µs |  2.56 µs |  2.40 µs | 0.9766 |      5 KB |
    I/DOTNET  : |             Entry | 1,998.2 µs | 17.01 µs | 15.07 µs |      - |     12 KB |
    I/DOTNET  :
    I/DOTNET  : // * Legends *
    I/DOTNET  :   Mean      : Arithmetic mean of all measurements
    I/DOTNET  :   Error     : Half of 99.9% confidence interval
    I/DOTNET  :   StdDev    : Standard deviation of all measurements
    I/DOTNET  :   Gen 0     : GC Generation 0 collects per 1000 operations
    I/DOTNET  :   Allocated : Allocated memory per single operation (managed only, inclusive, 1KB = 1024B)
    I/DOTNET  :   1 µs      : 1 Microsecond (0.000001 sec)
    I/DOTNET  :
    I/DOTNET  : // * Diagnostic Output - MemoryDiagnoser *
    I/DOTNET  :
    I/DOTNET  :
    I/DOTNET  : // ***** BenchmarkRunner: End *****
    I/DOTNET  : // ** Remained 0 benchmark(s) to run **
    I/DOTNET  : Run time: 00:01:50 (110.92 sec), executed benchmarks: 5
    I/DOTNET  :
    I/DOTNET  : Global total time: 00:01:51 (111.12 sec), executed benchmarks: 5
    I/DOTNET  : // * Artifacts cleanup *
    D/MAUI    : Benchmark complete, success: True
