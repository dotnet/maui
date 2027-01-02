# Feature Switches

Certain features of MAUI can be enabled or disabled using feature switches. The easiest way to control the features is by putting the corresponding MSBuild property into the app's project file. Disabling unnecessary features can help reducing the app size when combined with the [`full` trimming mode](https://learn.microsoft.com/dotnet/core/deploying/trimming/trimming-options).

The following switches are toggled for applications running on Mono for `TrimMode=full` as well as NativeAOT.

| MSBuild Property Name | AppContext Setting | Description |
|-|-|-|
| MauiXamlInflator | N/A | Controls how XAML files are processed. See [XAML Inflator](#mauixamlinflator) section below. |
| MauiXamlGenericResourceResolution | N/A | Enables the source generator's shortcut for known keys in the application's [Generic.xaml](#mauixamlgenericresourceresolution). Defaults to `true`. |
| MauiCssEnabled | Microsoft.Maui.RuntimeFeature.IsCssEnabled | When disabled, CSS stylesheets cannot be used. Defaults to `false` when no `MauiCss` items are present in the project, and `true` otherwise. |
| MauiEnhancedCssEnabled | Microsoft.Maui.RuntimeFeature.IsEnhancedCssEnabled | When enabled, stylesheets support custom properties, `@media`, `@import`, pseudo-classes, `calc()`, `!important`, shorthands and a cascade that follows source order. Defaults to `false`, because it changes how some existing stylesheets apply. See [MauiEnhancedCssEnabled](#mauienhancedcssenabled). |
| MauiEnableIVisualAssemblyScanning | Microsoft.Maui.RuntimeFeature.IsIVisualAssemblyScanningEnabled | When enabled, MAUI will scan assemblies for types implementing `IVisual` and for `[assembly: Visual(...)]` attributes and register these types. |
| MauiDependencyServiceAssemblyScanningEnabled | Microsoft.Maui.RuntimeFeature.IsDependencyServiceAssemblyScanningEnabled | When disabled, `DependencyService` does not lazily scan loaded assemblies for `[assembly: Dependency(...)]` attributes. Defaults to `false` for NativeAOT and `TrimMode=full`, and `true` otherwise. See [MauiDependencyServiceAssemblyScanningEnabled](#mauidependencyserviceassemblyscanningenabled). |
| MauiShellSearchResultsRendererDisplayMemberNameSupported | Microsoft.Maui.RuntimeFeature.IsShellSearchResultsRendererDisplayMemberNameSupported | When disabled, it is necessary to always set `ItemTemplate` of any `SearchHandler`. Displaying search results through `DisplayMemberName` will not work. |
| MauiImplicitCastOperatorsUsageViaReflectionSupport | Microsoft.Maui.RuntimeFeature.IsImplicitCastOperatorsUsageViaReflectionSupported | When disabled, MAUI won't look for implicit cast operators when converting values from one type to another. This feature is not trim-compatible. |
| _MauiBindingInterceptorsSupport | Microsoft.Maui.RuntimeFeature.AreBindingInterceptorsSupported | When disabled, MAUI won't intercept any calls to `SetBinding` methods and try to compile them. Enabled by default. |
| MauiNamescopesSupported | Microsoft.Maui.RuntimeFeature.AreNamescopesSupported | Enable support for Namescopes, FindByName if the application uses it, or to keep supporting runtime XAML inflation |
| EnableDiagnostics | Microsoft.Maui.RuntimeFeature.EnableDiagnostics | Enables diagnostics for the running app |
| EnableMauiDiagnostics | Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics | Enables visual-tree, binding, and native element diagnostics. Enabled by default in unoptimized builds; honors EnableDiagnostics when set |
| MauiEnableMobileContextFlyouts | Microsoft.Maui.RuntimeFeature.AreMobileContextFlyoutsEnabled | When disabled, `FlyoutBase.ContextFlyout` works like in earlier versions: context menus only on Windows and Mac Catalyst, and text inputs don't add the items to their text menus. Enabled by default. See [MauiEnableMobileContextFlyouts](#mauienablemobilecontextflyouts). |
| _EnableMauiAspire | Microsoft.Maui.RuntimeFeature.EnableMauiAspire | When enabled, MAUI Aspire integration features are available. **Warning**: Using Aspire outside of Debug configuration may introduce performance and security risks in production. |
| MauiEnableHotReload | Microsoft.Maui.RuntimeFeature.IsHotReloadEnabled | Enables Hot Reload handler/view tracking and XAML Hot Reload hooks. Defaults to `false` for Release, optimized builds (`Optimize=true`), NativeAOT, and full trimming; otherwise `true`. |
| UseMaterial3 | Microsoft.Maui.RuntimeFeature.IsMaterial3Enabled | Enables Android Material 3 handlers. Defaults to `false`; NativeAOT and full-trim builds fix the default at build time so inactive handlers can be removed. |
| MauiImageDownsamplingEnabled | Microsoft.Maui.RuntimeFeature.IsImageDownsamplingEnabled | When enabled (the default), on iOS and Mac Catalyst large images shown by an `Image` are decoded at the size they are displayed at, which uses much less memory. Images are decoded again (from the cache) when their view grows. Stream images and images with caching disabled cannot be read again, so they are only decoded smaller when the `Image` has an explicit `WidthRequest` and `HeightRequest`, and keep that resolution if the size later grows. Set to `false` to always decode images at their full size, for example when they are zoomed in. (Android already decodes images at the size of the view.) |

## MauiEnableHotReload

Hot Reload is a development-only feature. `MauiEnableHotReload=false` disables both
legacy Hot Reload and incremental XAML Hot Reload, including when
`EnableMauiIncrementalHotReload=true`. With trimming enabled, the corresponding
runtime paths can be removed. Untrimmed Release builds disable the hooks but still
contain the library IL. Debug builds retain Hot Reload by default; setting
`EnableMauiIncrementalHotReload=false` alone still allows legacy Hot Reload.

An untrimmed, non-AOT optimized build can explicitly opt back in with
`MauiEnableHotReload=true` for a development scenario. Hot Reload still requires
runtime metadata-update support; it is not supported with NativeAOT.

Defaults are resolved after `Directory.Build.targets` so overrides there (including
`Optimize`, `PublishAot`, and `TrimMode`) agree with the generated runtime switch.

## Android Java trimming

For Android apps with `PublishAot=true`, or with `PublishTrimmed=true` and
`TrimMode=full`, MAUI defaults the Android SDK's private
`_AndroidEnableTypemapR8Trimming` property to `true`. In eligible managed-trimmed
R8 builds, this roots Java classes from the retained typemap rather than keeping
every Android callable wrapper (ACW). This does not enable R8 or managed trimming
by itself, and does not change other platforms.

For NativeAOT, the Android SDK inspects the native object using tools from the
resolved Android NDK. CoreCLR reads the linked managed assemblies and already uses
this policy by default in eligible builds; MAUI's default makes it explicit for
full trimming. Explicit application/library ProGuard rules are still needed for
Java types accessed dynamically that are not represented in the retained managed
bindings.
The SDK's complete `ProguardConfigFiles` override continues to bypass this pipeline.

MAUI does not default `AndroidR8ObfuscationMode` to `runtime-remapping`. The Android
SDK currently forces `_AndroidEnableTypemapR8Trimming=false` in that mode, so it
would discard the retained-typemap size savings. Apps can still opt into
`runtime-remapping` explicitly.

To restore legacy ACW retention, set the property in the app project or
`Directory.Build.targets`:

```xml
<PropertyGroup>
  <_AndroidEnableTypemapR8Trimming>false</_AndroidEnableTypemapR8Trimming>
</PropertyGroup>
```

This is a temporary private Android SDK switch, not a public MAUI API.

## UseMaterial3

Material 3 handlers are Android-specific. Set `<UseMaterial3>true</UseMaterial3>` in
the app project to enable them, or `false` to use the default handlers.

For NativeAOT (`PublishAot=true`) or full trimming (`TrimMode=full`), an unset
`UseMaterial3` resolves to `false` at build time, matching the runtime default.
An explicit `true` or `false` is preserved. The selected value lets the trimmer or
AOT compiler remove the inactive handler paths; changing the AppContext switch
or runtime configuration after publishing cannot restore those paths. Select
Material 3 with the MSBuild property before publishing.

Other builds leave the switch unspecified when `UseMaterial3` is unset, preserving
runtime configuration and `AppContext.SetSwitch` support (set the switch before
handlers are created). The build property is accepted on all target frameworks,
but Material 3 handler selection only affects Android.

## Build-time values in NativeAOT and full-trim builds

For NativeAOT (`PublishAot=true`) or full trimming (`TrimMode=full`), MAUI passes
feature switches to the trimmer with `Trim="true"` so it can remove disabled
code paths. This includes `MauiCssEnabled`, `MauiNamescopesSupported`,
`_MauiBindingInterceptorsSupport`, `EnableDiagnostics`, `EnableMauiDiagnostics`,
`UseWindowsCollectionView2Handler`, `UseiOSShellHandler`,
`MauiAndroidSystemBarsUseMauiChrome`, and `MauiImageDownsamplingEnabled`.
CSS defaults to disabled when no `MauiCss` items are present, and enabled otherwise.
Set the MSBuild property before publishing; changing the AppContext switch cannot
restore trimmed code.

## Behavior switches

The following switches opt in to behavior changes. They are off by default.

| MSBuild Property Name | AppContext Setting | Description |
|-|-|-|
| MauiiOSRetainIdleWrapperViews | Microsoft.Maui.RuntimeFeature.IsiOSIdleWrapperViewRetentionEnabled | iOS and Mac Catalyst only. When enabled, the stock `WrapperView` is kept after the last `Clip` or `Shadow` is cleared, which avoids reparenting the platform view when these properties toggle frequently (for example in scrolling lists). See [MauiiOSRetainIdleWrapperViews](#mauiiosretainidlewrapperviews). |

## Runtime settings

The following runtime settings accept values other than `true` or `false`.

| MSBuild Property Name | AppContext Setting | Default | Description |
|-|-|-|-|
| MauiUriImageSourceMaxResponseContentBufferSize | Microsoft.Maui.Controls.UriImageSource.MaxResponseContentBufferSize | 52428800 bytes (50 MiB) | Maximum number of response content bytes buffered when downloading a `UriImageSource`. |

Set the maximum `UriImageSource` download size in the app project:

```xml
<PropertyGroup>
  <MauiUriImageSourceMaxResponseContentBufferSize>104857600</MauiUriImageSourceMaxResponseContentBufferSize>
</PropertyGroup>
```

## MauiXamlInflator

Controls how XAML files are processed and compiled. Starting with .NET 11, the default value is `SourceGen`.

**Available Values:**
- `SourceGen` (default) - XAML is compiled to C# at build time using a source generator. This provides the best performance and debugging experience, including full XAML Hot Reload support.
- `Runtime` - XAML is inflated at runtime. This has negative performance impact and is deprecated.

**Example:**
```xml
<PropertyGroup>
  <!-- Use default (SourceGen) - recommended -->
  <!-- No need to specify MauiXamlInflator -->
  
  <!-- Or explicitly set deprecated inflators (will produce warning MAUI1001) -->
  <MauiXamlInflator>Runtime</MauiXamlInflator>
</PropertyGroup>
```

**Per-file override:**
You can override the inflator for individual XAML files using item metadata:
```xml
<ItemGroup>
  <MauiXaml Update="MyPage.xaml" Inflator="Runtime" />
</ItemGroup>
```

**Changes in .NET 11:**
- The default inflator changed from configuration-based (Runtime in Debug, XamlC in Release) to `SourceGen` for all configurations.
- The `[XamlCompilation]` attribute is deprecated (produces warning) but still functional.

**Changes in .NET 12:**
- XamlC, its IL weaver, and its post-compilation validation pass are removed. Setting `MauiXamlInflator` or per-file `Inflator` metadata to `XamlC` (including in a list of inflators) fails with `MAUI1004`.
- Remove `MauiXamlInflator=XamlC` and `Inflator="XamlC"` overrides to use SourceGen. Explicit `Inflator="Runtime"` continues to embed and load XAML at runtime, without XamlC validation.
- The `[XamlCompilation]` attribute and `XamlCompilationOptions` remain for compatibility, but no longer select compilation behavior. In .NET 12 they are obsolete with `error: true`. Use MSBuild properties or item metadata instead.
- XamlC-only build properties such as `MauiXamlCValidateOnly`, `_MauiForceXamlCForDebug`, and `MauiKeepXamlResources` no longer have an effect.

### Source-generated XAML line information

The XAML source generator emits line directives by default in all configurations so compiler diagnostics can point to the original XAML. Set `<MauiXamlLineInfo>disable</MauiXamlLineInfo>` to turn them off; `enable` and the values `true` and `false` are also supported.

## MauiXamlGenericResourceResolution

Starting in .NET 12, the XAML source generator registers an eligible `Themes/Generic.xaml` as a fallback resource dictionary. After local, merged, and application resources, MAUI searches the application's Generic.xaml first, then the libraries' dictionaries in registration order. Both XAML inflators use this fallback; dictionaries are created when a lookup first reaches them.

On CoreCLR, a library used only by its resource keys is loaded when a lookup misses the registered dictionaries and could match a key from that library. If the library's complete key list isn't known at build time, any such miss can load it. Use distinct library keys or override them in application resources rather than relying on library load order. Rebuild the app when updating a theme library to refresh the key list.

NativeAOT may run linked libraries' module initializers during startup. Use SourceGen for theme dictionaries and their merged dictionaries in fully trimmed or NativeAOT apps; runtime XAML inflation isn't supported in those configurations.

An existing `Themes/Generic.xaml` can therefore become visible outside the scopes where it was explicitly merged. Use `Generic="false"` to keep it scoped to its explicit merges, or use `Generic="true"` on one `MauiXaml` item to select a different dictionary:

```xml
<ItemGroup>
  <MauiXaml Update="Themes/Generic.xaml" Generic="false" />
  <MauiXaml Update="Resources/Defaults.xaml" Generic="true" />
</ItemGroup>
```

Keep resources that depend on an enclosing scope during initialization in an explicitly merged dictionary. `MAUIX2033` explains why registration or build-time resolution was disabled. Set `<MauiXamlGenericResourceResolution>false</MauiXamlGenericResourceResolution>` to use the normal runtime lookup for all keys without disabling Generic.xaml registration or fallback.

## MauiCssEnabled

When this feature is disabled, CSS stylesheets cannot be parsed or applied to UI elements. Any attempt to use CSS will throw a `NotSupportedException`.

**Default behavior**: In optimized builds (`PublishAot=true` or `TrimMode=full`), this feature is automatically disabled when your project has no `MauiCss` items (CSS files), and automatically enabled when CSS files are present. In development builds, CSS is always enabled regardless of whether `MauiCss` items are present.

**When to enable manually**: If your app loads CSS stylesheets dynamically at runtime (e.g., from a network source or embedded resources) rather than including them as `MauiCss` build items, you need to explicitly enable this feature in your optimized builds:

```xml
<PropertyGroup>
  <MauiCssEnabled>true</MauiCssEnabled>
</PropertyGroup>
```

**Trimming benefits**: When disabled, the .NET trimmer can eliminate CSS-related code paths, reducing the final application size.
## MauiEnhancedCssEnabled

Opts in to enhanced CSS, described in [Enhanced CSS](EnhancedCss.md). The XAML source generator
also uses this property to compile stylesheets with the enhanced grammar, so set it in the project
rather than only as a runtime switch:

```xml
<PropertyGroup>
  <MauiEnhancedCssEnabled>true</MauiEnhancedCssEnabled>
</PropertyGroup>
```

In NativeAOT (`PublishAot=true`) and full trimming (`TrimMode=full`) builds that don't set it, it defaults to `false` at build time, so the enhanced CSS code is trimmed away.

## MauiEnableIVisualAssemblyScanning

When this feature is not enabled, custom and third party `IVisual` types will not be automatically discovered and registered.

## MauiDependencyServiceAssemblyScanningEnabled

Outside an app built with `MauiAppBuilder`, the first `DependencyService.Get<T>()` or `DependencyService.Resolve<T>()` call can discover implementations from `[assembly: Dependency(typeof(MyService))]` attributes by scanning all loaded assemblies. Apps built with `UseMauiApp` mark `DependencyService` as initialized during startup and skip this scan, but the trimmer cannot prove that, so the reflection-based scan stays in the app.

For NativeAOT (`PublishAot=true`) and full trimming (`TrimMode=full`), an unset `MauiDependencyServiceAssemblyScanningEnabled` resolves to `false` and the lazy scan is removed. If `DependencyService` is used before the app is built, `[assembly: Dependency]` attributes are then ignored. Register implementations explicitly instead, for example with `DependencyService.Register<IMyService, MyService>()`, `DependencyService.RegisterSingleton<IMyService>(instance)` or `DependencyService.Register(Assembly[])`, or use the app's `IServiceCollection`.

To keep the scan in a trimmed or NativeAOT app, set the property in the app project:

```xml
<PropertyGroup>
  <MauiDependencyServiceAssemblyScanningEnabled>true</MauiDependencyServiceAssemblyScanningEnabled>
</PropertyGroup>
```

## MauiShellSearchResultsRendererDisplayMemberNameSupported

When this feature is disabled, any value set to [`SearchHandler.DisplayMemberName`](https://learn.microsoft.com/dotnet/api/microsoft.maui.controls.searchhandler.displaymembername) will be ignored. Consider implementing a custom `ItemTemplate` to define the appearance of search results (see [Shell search documentation](https://learn.microsoft.com/dotnet/maui/fundamentals/shell/search#define-search-results-item-appearance)).

## MauiQueryPropertyAttributeSupport

`MauiQueryPropertyAttributeSupport` is no longer supported. Remove it from your project files; the build reports an error if it is set.

For `partial` classes, the Controls source generator turns `[QueryProperty(...)]` attributes into an explicit implementation of `IQueryAttributable` at build time. The generated code sets the properties and converts the values without reflection.

In .NET 12, classes that aren't `partial`, including subclasses that inherit `[QueryProperty]` attributes, or that the generator can't handle (for example properties with `init` setters or ambiguous property names), fail the build with the `MAUI1200` error. There is no runtime assignment or validation fallback. When adding `partial` to editable declarations is sufficient, the IDE offers a "Make type partial" code fix (including Fix All) that adds it to every declaration of the class and its containing types, across files.

The generator also skips classes with a handwritten `IQueryAttributable` implementation. Remove their `[QueryProperty]` attributes and handle the properties in the existing implementation instead. This is a .NET 12 breaking change for precompiled libraries and other referenced binaries that relied on runtime reflection: rebuild them as partial with the .NET MAUI 12 source generator enabled, or remove the attributes and handle the values in `IQueryAttributable.ApplyQueryAttributes`. The source generator does not inspect referenced types, and .NET MAUI does not retry or recover query-property generation at runtime.

The `MAUI1201` analyzer warning reports classes that combine `[QueryProperty]` attributes with a handwritten `IQueryAttributable` implementation, including inherited implementations and attributes. The source generator skips these classes; handle their query properties manually or remove the interface implementation to use generated setters. Implementations emitted by the Controls source generator do not trigger this warning.

## MauiImplicitCastOperatorsUsageViaReflectionSupport

When disabled, MAUI won't look for implicit cast operators when converting values from one type to another. This can affect the following scenarios:
- bindings between properties with different types,
- setting a property value of a bindable object with a value of different type.

If your library or your app defines an implicit operator on a type that can be used in one of the previous scenarios, you should define a custom `TypeConverter` for your type and attach it to the type using the `[TypeConverter(typeof(MyTypeConverter))]` attribute.

_Note: Prefer using the `TypeConverterAttribute` as it can help the trimmer achieve better binary size in certain scenarios._

## _MauiBindingInterceptorsSupport

When enabled, MAUI will enable a source generator which will identify calls to the `SetBinding<TSource, TProperty>(this BindableObject target, BindableProperty property, Func<TSource, TProperty> getter, ...)` methods and generate optimized bindings based on the lambda expression passed as the `getter` parameter.

The BindingSourceGen assembly is still loaded as a dependency of the Controls source generator when this feature is disabled, but it emits no binding interceptor implementations.

This feature is a counterpart of [XAML Compiled bindings](https://learn.microsoft.com/dotnet/maui/fundamentals/data-binding/compiled-bindings).

It is necessary to use this feature instead of the string-based bindings in NativeAOT apps and in apps with full trimming enabled.

### Example use-case

String-based binding in code:
```c#
label.BindingContext = new PageViewModel { Customer = new CustomerViewModel { Name = "John" } };
label.SetBinding(Label.TextProperty, "Customer.Name");
```

Compiled binding in code:
```csharp
label.SetBinding<PageViewModel, string>(Label.TextProperty, static vm => vm.Customer.Name);
// or with type inference:
label.SetBinding(Label.TextProperty, static (PageViewModel vm) => vm.Customer.Name);
```

Compiled binding in XAML:
```xml
<Label Text="{Binding Customer.Name}" x:DataType="local:PageViewModel" />
```

## MauiNamescopesSupported

With source-generated XAML inflation, the XAML infrastructure no longer needs Namescopes. Apps that use Runtime inflation, use FindByName in code, or have MarkupExtensions depending on `IReferenceProvider` will want to turn this back on.

Having this off reduce method body size, making them faster to JIT, and release the pressure on the GC as there are way less allocations.

As of NET10.0, the default is `true` so full compatibility is maintained, but might be changed in the future.

## EnableDiagnostics

Turn on various diagnostics at runtime and Maui level.

Defaults to `false`.

## EnableMauiDiagnostics

Enable visual-tree, binding, and native element diagnostics.

Defaults to `EnableDiagnostics` when that property is set. Otherwise, enabled when `Optimize` is not `true` (including Debug builds), and disabled in optimized builds. The value is passed to the trimmer so visual-tree diagnostics, binding diagnostics, and native element diagnostics can be removed when disabled.

To keep diagnostics available in an optimized build, explicitly enable them in the app project:

```xml
<PropertyGroup>
  <EnableMauiDiagnostics>true</EnableMauiDiagnostics>
</PropertyGroup>
```

`ENABLE_XAML_DIAGNOSTICS_SOURCE_INFO=1` no longer overrides this switch. Enable diagnostics in the project before publishing; setting an environment variable cannot restore code that has been trimmed.

## MauiEnableMobileContextFlyouts

Controls whether `FlyoutBase.ContextFlyout` shows context menus on iOS and Android, and whether the items of a context flyout are added to the system's text menus of `Entry`, `Editor` and `SearchBar` (on iOS 16+, Mac Catalyst 16+ and Android).

**Default Value**: `true`

Elements without a context flyout aren't affected either way. Disable it to keep the behavior of earlier versions, for example when an app sets context flyouts for Windows and Mac Catalyst in XAML that's shared with iOS and Android:

```xml
<PropertyGroup>
  <MauiEnableMobileContextFlyouts>false</MauiEnableMobileContextFlyouts>
</PropertyGroup>
```

## _EnableMauiAspire

Controls whether MAUI Aspire integration features are enabled at runtime.

**Default Value**: `true` in non-optimized builds, `false` in optimized builds. Hosts that don't import MAUI's build targets (and therefore have no switch value) default to `false`.

**Automatic Configuration**: This feature switch is automatically configured by the MAUI build system based on optimization settings:
- **Non-optimized builds (Debug)**: Enabled (`true`)
- **Optimized builds (Release)**: Disabled (`false`)

When enabled, MAUI only adds a configuration source when the app was launched with Aspire-provided environment variables (`ASPNETCORE_*`/`DOTNET_*` environment and launch profile, `OTEL_*`, `LOGGING__CONSOLE*`, `services__*`). Debug apps that are not launched by Aspire don't get an extra configuration source.

The switch is configured for all MAUI Core and Controls apps, including regular builds without AOT or full trimming. When trimming is enabled, this value is also passed to the trimmer so unreachable Aspire integration code can be removed.

**Manual Override** (Not Recommended): While it's possible to manually override this setting, it's not recommended as it may introduce performance and security risks in production:

```xml
<PropertyGroup>
  <_EnableMauiAspire>true</_EnableMauiAspire>
</PropertyGroup>
```

**Warning**: Manually setting this property in optimized builds (where `Optimize=true`) will trigger build warning MA002. Set `MauiDisableAspireValidation=true` only when the optimized Aspire configuration is intentional.

**Trimming Behavior**: When `_EnableMauiAspire=false` and trimming is enabled, the .NET trimmer can eliminate MAUI Aspire-related code paths, reducing the final application size and potentially improving performance in production scenarios.

## MauiiOSRetainIdleWrapperViews

On iOS and Mac Catalyst, setting `Clip` or `Shadow` on a view wraps its platform view in a `WrapperView`. By default, clearing the last of these properties removes the wrapper again and moves the platform view back to its original parent. When `Clip` or `Shadow` toggle often, each swap reparents the native view and forces layout and Core Animation work.

When this switch is enabled, a stock `WrapperView` stays in place, without a mask or shadow, until the handler disconnects:

```xml
<PropertyGroup>
  <MauiiOSRetainIdleWrapperViews>true</MauiiOSRetainIdleWrapperViews>
</PropertyGroup>
```

This changes observable values. After `Clip`/`Shadow` are cleared, `IViewHandler.HasContainer` stays `true`, `ContainerView` stays set, and `ToPlatform()` keeps returning the `WrapperView` instead of the platform view. Setting `handler.HasContainer = false` still removes the wrapper. Handlers whose container is a `WrapperView` subclass always remove it.

