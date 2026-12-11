---
description: "Keep XAML source generator output cheap per instance"
applyTo:
  - "src/Controls/src/SourceGen/**"
---

# Per-instance cost of generated XAML code

Generated `InitializeComponent` runs for every page, view and DataTemplate item, so waste at one
XAML site multiplies per item. In the `--sample-content` app, each of 288 `{StaticResource}`
sites built its own runtime service provider. Rules from #41161, #41198, #41199 and #41201;
measuring: [`docs/design/MeasuringAllocations.md`](../../docs/design/MeasuringAllocations.md).

## Rules

- **Resolve at build time what is known at build time.** Don't emit a runtime
  `XamlServiceProvider`/`SimpleValueTargetProvider`, per-instance `typeof(X).GetProperty("Y")`,
  or a markup extension just to call `ProvideValue`. Call a runtime helper, pass parents as a
  collection expression (`ReadOnlySpan<object?>`) and reflection lazily via a `static` lambda.

  ```csharp
  // Don't: ~728 B and reflection per use, per instance
  var sp = new XamlServiceProvider(this);
  var vtp = new SimpleValueTargetProvider(new object[] { ext, this },
      typeof(AppThemeBindingExtension).GetProperty("Light"), new INameScope[] { ns }, this);
  sp.Add(typeof(IProvideValueTarget), vtp);
  var value = ((IMarkupExtension)new StaticResourceExtension { Key = "Primary" }).ProvideValue(sp);

  // Do (#41161): 0 B per use
  var value = StaticResourceResolver.ResolveAppThemeBinding("Primary", [ext, __root],
      "Light", __root, 8, 5);
  ```

- Use `StaticResourceResolver.ResolveAppThemeBinding` for static resources assigned to theme
  values. Its metadata factories sit behind `RuntimeFeature.EnableMauiDiagnostics`, so disabled
  diagnostics let trimming remove the reflection roots, not merely defer their lookup.
  Custom markup extensions still receive their real `PropertyInfo` value target. Fall back to the
  existing resolver when targeting a runtime without this helper.
- **No wrappers unwrapped by reflection.** An inferred `{OnIdiom}`/`{OnPlatform}` with a known
  target type selects the value directly (a `DeviceInfo.Idiom` switch), not via `OnIdiom<T>` and
  implicit-operator lookup (#41161). Keep the wrapper where user code can see it (explicit
  `x:TypeArguments` resources).
- **Compile known converter strings** (`RoundRectangle 20`, brushes, `Visibility`) to
  constructors, not per-instance `new XTypeConverter().ConvertFromInvariantString(...)` (#41198).
- **Don't allocate compile-time-only objects**: no `BindingExtension` per compiled `{Binding}`
  (#41201), no `AppThemeBindingExtension` per `{AppThemeBinding}` (#41199).
- **Fall back for version skew**: emit the old code if the runtime helper is missing.
- **Check Incremental Hot Reload.** Static lambdas and inline arrays crashed EnC deltas (#41161),
  so gate new shapes on `ProjectItem.EnableIncrementalHotReload`. Run `SourceGen.UnitTests` with
  `DOTNET_MODIFIABLE_ASSEMBLIES=debug` so Hot Reload tests run.
- **Measure with `EnableMauiDiagnostics` off**; otherwise each object also gets
  `RegisterSourceInfo` (`Uri` + `SourceInfo`).

## Verify

Diff generated output for a representative page, add SourceGen.UnitTests for the new output and
the fallback, and measure the helper's bytes per use.
