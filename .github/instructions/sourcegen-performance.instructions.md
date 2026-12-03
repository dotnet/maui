---
description: "Keep XAML source generator output cheap per instance"
applyTo:
  - "src/Controls/src/SourceGen/**"
---

# Per-instance cost of generated XAML code

Generated `InitializeComponent` runs for every instance of every page, view and DataTemplate item,
so any waste at one XAML site is multiplied by the number of items. In the `--sample-content`
template app, each of the 288 `{StaticResource}` sites emitted its own runtime service provider.
These rules come from #41161, #41198, #41199 and #41201. For how to measure, see
[`docs/design/MeasuringAllocations.md`](../../docs/design/MeasuringAllocations.md).

## Rules

- **Resolve at build time what is known at build time.** Don't emit a runtime
  `XamlServiceProvider` and `SimpleValueTargetProvider`, a per-instance
  `typeof(X).GetProperty("Y")`, or a markup-extension instance only to call `ProvideValue`.
  Emit a direct call to a runtime helper. Pass the parent chain as a collection expression for a
  `ReadOnlySpan<object?>`, and give reflection results lazily through a `static` lambda.

  ```csharp
  // Don't: about 728 B and a reflection lookup per use, per instance
  var sp = new XamlServiceProvider(this);
  var vtp = new SimpleValueTargetProvider(new object[] { ext, this },
      typeof(AppThemeBindingExtension).GetProperty("Light"), new INameScope[] { ns }, this);
  sp.Add(typeof(IProvideValueTarget), vtp);
  var value = ((IMarkupExtension)new StaticResourceExtension { Key = "Primary" }).ProvideValue(sp);

  // Do (#41161): 0 B per use
  var value = StaticResourceResolver.Resolve("Primary", [ext, __root], typeof(object),
      static () => typeof(AppThemeBindingExtension).GetProperty("Light"), __root, 8, 5);
  ```

- **Don't emit wrappers that the runtime unwraps by reflection.** An inferred `{OnIdiom}` or
  `{OnPlatform}` with a known target type should select the value directly (`DeviceInfo.Idiom`
  switch) instead of creating `OnIdiom<T>` and converting through implicit-operator lookup
  (#41161). Keep the wrapper only where user code can observe it (explicit `x:TypeArguments`
  resources).
- **Compile known type-converter strings** (`RoundRectangle 20`, brushes, `Visibility`) to
  constructor calls. Don't emit `new XTypeConverter().ConvertFromInvariantString(...)` per
  instance (#41198).
- **Don't allocate objects that are only read at compile time.** Compiled `{Binding}`s don't
  need a `BindingExtension` (#41201), and `{AppThemeBinding}` doesn't need an
  `AppThemeBindingExtension` (#41199), once the generator emits the values directly.
- **Keep a fallback for version skew.** If a new runtime helper isn't in the referenced
  Controls assembly, emit the old code.
- **Check Incremental Hot Reload.** Static lambdas and inline arrays crashed EnC deltas in a
  hot-reload test (#41161), so new code shapes there are gated on
  `ProjectItem.EnableIncrementalHotReload`. Run `SourceGen.UnitTests` with
  `DOTNET_MODIFIABLE_ASSEMBLIES=debug` so the Hot Reload tests aren't skipped.
- **Measure with XAML diagnostics off.** When `EnableMauiDiagnostics` is on (Debug builds, and any
  build with `EnableDiagnostics=true`), the generator also emits `RegisterSourceInfo` (a `Uri`
  and a `SourceInfo`) per object. Don't count that as the generated code's cost.

## Verify

- Compare generated output before and after for a representative page; count the emitted
  allocations per instance.
- Add SourceGen.UnitTests that assert the new output shape, and a test for the fallback path.
- Measure bytes per use with a micro-benchmark or a `GC.GetAllocatedBytesForCurrentThread()`
  test around the runtime helper.
