# Converter Observatory (investigation repro, not a product sample)

A NativeAOT Android app that checks the branch's removal of
`[DynamicallyAccessedMembers]` from `BindableProperty.DeclaringType` against `main`.
Without that annotation, MAUI can no longer reflect over the declaring type to find
`[TypeConverter]` attributes. The app checks that source-generated XAML still
converts every value correctly without that reflection.

It is a standalone package-based app: `Directory.Build.props`/`.targets` stop the
repository's build settings from being imported. `validate.py` replaces the MAUI
assemblies in an isolated `NUGET_PACKAGES` cache with freshly built ones, records
their SHA-256 hashes, and deletes `bin`/`obj` before each publish. It then runs
the app on a device and parses the structured results the app writes to logcat.

## What it exercises (281 distinct checks per run)

Each run creates fresh instances of three source-generated XAML screens.

- **Layout (`LayoutPanel`)**
  - `RowDefinition.Height` and `ColumnDefinition.Width` set to `Auto`, `*`, `2*`
    and `48`, checked against measured native sizes.
  - Three compact/expanded toggles.
  - Color, Brush, Thickness, asymmetric CornerRadius, `Keyboard="Email"`, file
    `ImageSource`, path geometry, `Polygon.Points` and `StrokeDashArray`.
  - Style setters whose values are `{OnPlatform}`/`{OnIdiom}` column and row
    definitions.
- **Triggers (`RulesPanel`)**
  - Non-generic `Trigger` with literal and `{StaticResource}` values for
    `FontSize` and `TextColor`.
  - `MultiTrigger`/`PropertyCondition` with literal enum and Thickness values,
    and with typed resources. Every combination of both conditions is applied in
    both orders, three times.
  - A `BasedOn` style trigger, `VisualStateManager` setters, and restoration of
    local and style values when triggers or states deactivate.
  - A custom converter declared only on a CLR property (`SignalLabel.Signal`,
    which parses `score:N`), used directly, in a setter and in a trigger
    condition.
- **Themes (`ThemesPanel`)**
  - `{OnPlatform}`/`{OnIdiom}` with literals, resources, generic object forms,
    named `FontSize` values (including inside a `Button` style setter) and the
    custom converter.
  - `{AppThemeBinding}` with literals, `{StaticResource}`, property elements,
    `{x:Static}`, named `FontSize` values, an image and the custom converter.
    Light/Dark is toggled three times, together with a themed visual-state
    setter.

The UI harness taps real buttons using bounds read from the UI tree. It checks
visible text and newly logged events for the layout, alert and theme toggles and
navigation, then triggers a full rerun of the matrix.

## Results (11 December 2026)

The branch column was produced from the commits before this README's commit;
the numbers were identical for the earlier prototype.

Setup: emulator-5560 (arm64, Android 16 / API 36), Release, `PublishAot=true`,
`MauiXamlInflator=SourceGen`, SDK 12.0.100-alpha.1.26523.103. "Phone" means the
same APK run with a 1080×2424 display override; the original size was restored
afterwards.

| Run | `main` (61f6949d33) | Branch (f0d978fa70) |
|---|---:|---:|
| Fresh launch, Tablet idiom | 281/281 | 281/281 |
| Two runs with UI interactions in between | 562/562 | 562/562 |
| UI assertions (nine real taps) | 23/23 | 23/23 |
| Fresh launch, Phone idiom | 281/281 | 281/281 |
| IL2026 warnings in generated XAML | 20 | 15 (a subset of `main`'s) |
| Signed APK | 11,770,436 B | 11,508,292 B |

- **No behaviour differences:** every check's actual value is identical between
  `main` and the branch, for both idioms.
- **Remaining warnings:** they come from the three resource-valued `{OnIdiom}`
  values in `ThemesPanel`, which use the runtime `OnIdiomExtension` on both
  builds.

### `main` crash that needed a workaround

`main` crashes at startup on `<Trigger Property="FontSize" Value="40">`: the
generator keeps the value as a string, and `FontSizeConverter` then throws
`ArgumentNull(serviceProvider)`. The branch converts trigger values at build time.

So that the rest of the matrix can run on `main`, the baseline build rewrites
only that element to `<Trigger.Value><x:Double>40</x:Double></Trigger.Value>`.
The rewrite is in `BASE_WORKAROUNDS` in `validate.py`. The branch build uses the
app unchanged.

### Negative control

The same app built from the branch without the `OnIdiom` source-generator fix
crashes at startup:

```
XamlParseException: Position 43:12. Format_InvalidStringWithValue, Large
  at OnIdiomExtension.ConvertValue
  at MauiApp1.ThemesPanel.InitializeComponent
```

`ThemesPanel.xaml:43` is `FontSize="{OnIdiom Phone=Small, Tablet=Large, Default=Small}"`.
Without the annotation, the runtime extension can no longer find the property's
converter. The fix converts such literal branches at build time using the target
property's converter.

### Not covered

- Other platforms, other Android versions or architectures, and the Desktop, TV
  and Watch idioms.
- Runtime XAML inflation and CSS, which were declared out of scope.
- Incremental Hot Reload, and the full cross-product of converters and markup
  extensions.

## Reproduce

```sh
# Baseline sources: git worktree add --detach <files>/base-src 61f6949d33
# Package cache:   <files>/nuget (branch) and <files>/nuget-base (main) with MAUI 12.0.0-dev
MATRIX_VARIANT=base   python3 validate.py build      # build libraries, swap into cache, publish
MATRIX_VARIANT=base   python3 validate.py run        # install, launch, assert all checks
MATRIX_VARIANT=base   python3 validate.py interact   # real taps, then a second run
MATRIX_VARIANT=base   python3 validate.py phone      # same APK as a phone
MATRIX_VARIANT=base   python3 validate.py snapshot   # generated sources + APK manifest
# Repeat with MATRIX_VARIANT=branch (uses this worktree).
```

Set `MATRIX_DEVICE`, `MATRIX_SDK` and `MATRIX_FILES` to override the defaults.
Results are written to `evidence/<variant>/` (git-ignored).
