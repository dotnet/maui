# Typed bindable properties

`BindableProperty<T>` (internal) stores property values unboxed in `BindableObject.BindablePropertyContext<T>`. Framework properties keep their public `BindableProperty` fields, which already-compiled XAML and libraries reference by IL signature, and hold typed instances:

```csharp
public static readonly BindableProperty AnchorXProperty = BindableProperty<double>.CreateCompatible(...);

public double AnchorX
{
	get => GetValue((BindableProperty<double>)AnchorXProperty);
	set => SetValue((BindableProperty<double>)AnchorXProperty, value);
}
```

- Typed `GetValue<T>`/`SetValue<T>` and compiled `TypedBinding<TSource, T>` into a typed target neither box nor convert.
- The object API keeps working. `GetValue(BindableProperty)` returns a box cached in the context (`TopBox`), and object writes keep today's conversions (`CreateCompatible`).
- The two highest-specificity values are `T` fields. Specificity bookkeeping is non-generic, and rarer lower entries share a boxed `SetterSpecificityList<object>`. This keeps per-`T` native code small, which matters for NativeAOT.

Introduced in [#40798](https://github.com/dotnet/maui/pull/40798); framework-wide adoption in [#41047](https://github.com/dotnet/maui/pull/41047); follow-ups in [#41107](https://github.com/dotnet/maui/issues/41107).

## Frame publication and reentrant layout

`VisualElement` keeps unstored `X`, `Y`, `Width` and `Height` in its frame and
publishes component notifications in that order. From a component's
`PropertyChanged` handler, another layout of the same element is queued until
the current publication unwinds. `Bounds` still returns the outer frame until
that queued layout is applied. A layout called from `SizeChanged`, outside a
component notification, applies synchronously.

The outermost publication drains queued updates even when a notification throws,
and still commits its batch if draining throws. If a queued update throws, the
remaining frame and size notifications are discarded so they cannot retain
elements or replay during an unrelated layout on the same thread.

Before [#41200](https://github.com/dotnet/maui/pull/41200), component-handler
layouts also applied synchronously. Restoring that behavior is a separate
compatibility decision: it would require preserving immediate bounds updates
while handling nested same-property notifications and stored bindings, rather
than simply removing the queue guard. The current exception-safety fix does not
change successful reentrant-layout timing.

## Instance-backed Window propagation

`VisualElement.Window` and `BaseShellItem.Window` use `WithInstanceDefault` to keep propagated
values in an embedded `WindowPropertyValue` rather than allocating a property context on every
element. Typed and object reads, `IsSet`, and the local-value enumerator still report the value.
Property changing/changed notifications and the Window lifecycle callback run in their original
order; reentrant propagation is queued until the current notification completes.

A binding creates a context initialized from the current Window. Subsequent propagation uses
the normal typed property setter, and the embedded value is cleared so it cannot retain an old
Window. A binding installed during a changing notification receives the new value after publication.

## Rejected alternatives

These were prototyped and measured. Don't retry them without new evidence that changes the trade-off.

### Auto-typing `BindableProperty.Create(typeof(double|bool|int|float))`

Idea: make the untyped `BindableProperty.Create` return a `BindableProperty<T>` for common primitive return types, so third-party and app properties get typed storage without code changes.

It was tried twice: before and after object reads got a cached box. Both attempts were rejected. Code compiled against the object API (CommunityToolkit, Syncfusion, apps) can't use the typed accessors. Their object callbacks need boxing adapters, and their writes and bindings then go through more machinery than the untyped path.

- Usage, from an IL scan of 37 libraries (6,216 `Create` calls): `double` 16%, `bool` 14%, `int` 4%, `float` 1%. About 58% of the `double`/`bool` properties have object `propertyChanged`/`coerceValue`/`validateValue` callbacks.
- CommunityToolkit.Maui 17, per 1,000 operations, untyped → auto-typed with typed adapters:

  | Scenario | Untyped | Auto-typed |
  |---|---|---|
  | Writes | 184 µs, 70 KB | 207 µs, 164 KB |
  | Compiled binding | 109 µs, 23 KB | 132 µs, 47 KB |
  | Classic binding | 127 µs, 78 KB | 150 µs, 125 KB |
  | Reads | 11.8 µs | 15.0 µs |

  Before the cached box, reads were 11.8 µs → 32.5 µs (0 B → 94 KB).
- Routing callback properties through the object pipeline kept allocations neutral but was slower: compiled binding 109 → 138 µs, read+write 65 → 91 µs.
- Typing only callback-free properties had one win: a compiled binding into a `double` went from 34 µs / 23 KB to 28 µs / 0 B. Object reads got slower (`bool` 2.0 → 2.6 µs, since `bool` boxes aren't cached for object reads).
- The sample-content app on an Android emulator showed the same allocations (~9.0 MB at ready, ~790 KB per scroll), GC counts and startup in every variant. APK size changed by noise only.

If revisited, it would need cached `bool` boxes for object reads and typing only callback-free properties. Even then, no app-level effect is expected. Prototype: branch `simonrozsival-auto-typed-bindable-create`, behind `MAUI_TYPED_CREATE`.

### A `SetValue<T>(BindableProperty, T)` overload that falls back to the object path

Idea: let framework code write `SetValue(XProperty, value)` without a cast, using the typed path when the property is a `BindableProperty<T>`.

- C# infers `T` from the value, so 736 existing `SetValue(property, value)` calls in Controls.Core bound to the new overload, across about 150 different `T`s. A wrong inference silently took the slow path: an `int` literal written to a `double` property, or a `SolidColorBrush` written to a `Brush` property.
- The `is BindableProperty<T>` check forced NativeAOT type data for every `T`: +36 KiB APK.
- Explicit casts are used instead. A wrong cast throws, so tests catch it.

### Strict conversion semantics for framework properties

Strict `BindableProperty<T>` accepts only instances of `T` on object writes. On an emulator run of the template app, 37% of writes were typed and about 60% were object writes that already had the right type. Strict and compatible cost the same for both. All conversions (2.5%) happened inside bindings and `AppThemeBinding`, for example Color → Brush for the template's own `Border.Stroke` style. Strict would drop those values instead of converting them faster. Framework properties use `CreateCompatible`; compile-time conversion in SourceGen is the way to remove runtime conversions.

### Throwing from `GetValue(BindableProperty)` for typed properties

Framework properties are `BindableProperty<T>` behind `BindableProperty` fields. Precompiled apps, libraries, classic bindings, triggers, animations and design-time tools read them through the object API, and throwing would break all of them.

### Storage layouts

- **Per-`T` virtual methods moved to static or extension helpers:** generic helpers are still instantiated per `T`, so there's no size gain.
- **Index-based accessors (`GetSpecificityAt`/`GetValueAt`):** these pulled in extra `SetterSpecificityList<T>` instantiations, and the typed branches got inlined into untyped callers. Code grew.
- **A typed context that doesn't inherit from the untyped context:** +56 KiB APK with no performance gain.
- **A typed overflow (`T[]` plus a shared specificity array) instead of the boxed overflow list:** +2.2 KB per `T` (+80 KiB APK at full adoption), because a constructed `T[]` brings array interfaces, enumerators and comparers for every `T`. It also allocated 15 KB more per styled page build and was no faster. Overflow is common (110 of 710 value-type contexts in a styled template page held three or more values), but a box is no larger than the array entry it replaces.
- **A typed `SetterSpecificityList<T>` with an `Entry<T>[]` overflow** (the original layout): 5.7 KB per `T`, for the same array-interface reason.

### Related size and performance experiments

- Converting private structs used as BCL collection or `Task<T>` arguments into classes (Registrar, ShellContent, image cache) saved about 42 KB. Lookups got 10–35% slower and allocated more, so it was rejected except where it's neutral.
- Erasing `TSource` in SourceGen compiled bindings (`TypedBinding<object, TProperty>`) saved 17.6 KB but made source → target updates 8–9% slower.
