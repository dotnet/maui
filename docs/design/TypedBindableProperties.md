# Typed bindable properties

`BindableProperty<T>` stores property values unboxed in `BindableObject.BindablePropertyContext<T>`. Most framework properties keep their public `BindableProperty` fields, which already-compiled XAML and libraries reference by IL signature, and hold typed instances:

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
  Moving a value between the specificities, as `SetBinding` does with a value above the binding's, copies it as a `T`
  when it stays among the two highest. A default value pushed below them reuses the box that the property already
  holds (`BindableProperty.DefaultValue`). Together they keep re-attaching a TwoWay binding, which writes the handler
  specificity above the binding and default values, from boxing a value type.

## Slim bindings

A slim binding is a compiled binding to a `BindableProperty<TProperty>` without fallback or target-null values, and
without boxing. The binding source generators create one when a `SetBinding` call or a `{Binding}` needs nothing but a
path, a mode, a source, a constant string format (see [String formats](#string-formats)) or a converter (see
[Converters](#converters)), or when a C#
expression in XAML reads the `x:DataType` (see [C# expressions](#c-expressions)), and the getter returns a `TProperty` or
a value that converts to it implicitly in a mode that doesn't write back. XAML setters, multi-bindings and
`Picker.ItemDisplayBinding` take slim bindings too (see [Bindings that aren't set](#bindings-that-arent-set)). The C# generator passes a getter that converts by reference as is, and
wraps any other getter in `source => getter(source)`, whose return converts the value; a user-defined operator from a
reference type isn't called with null, as in a `TypedBinding`. A value type boxes into an `object` property, such as
`CommandParameter`, as it would in a `TypedBinding`. Any other call, such as one with a fallback value, creates a
`TypedBinding`.

A binding that writes back (TwoWay or OneWayToSource) also takes a getter of a reference type, other than `string`, that
converts to the property's type by reference, such as a `Project?` bound to the `object` of `SelectedItem`. Its setter
writes back only an instance of the getter's type, and null when the source member accepts it, which is what a
`TypedBinding` writes without converting it; it skips any other value, which a `TypedBinding` also skips, but without
reporting a binding failure. The runtime converts values to a string or a value type, so those keep a `TypedBinding`,
as does a C# call that passes its own setter, which takes only the getter's type.

An argument that is a literal `null`, such as `converter: null` or `source: null`, is the default of its parameter, so it
doesn't prevent a slim binding. Both it and `BindingBase` implement `IBinding`, which
`BindableObject.SetBinding(BindableProperty, IBinding)` takes.

- The getter is a plain `Func<TSource, TProperty>`. The C# generator passes the caller's lambda as is, so a getter can
  supply its own value for a missing object, for example `vm => vm.Name?.FirstName ?? "<missing>"`: the generator
  observes and writes back to the path on the left of `??` when the right side doesn't read the source. XAML emits
  `static source => path`, with conditional accesses for reference-typed parts.
- The getter handles null objects of its path itself. A missing key or index applies the default value of the property,
  as in the other bindings, and any other exception, including a `NullReferenceException`, is reported and thrown. The C#
  generator therefore creates a slim binding only when the path dereferences no object that the nullable analysis says
  can be null without a conditional access, and a `TypedBinding`, which skips a null object of its path, otherwise.

- Each realized mode has its own public sealed class in `Microsoft.Maui.Controls.Internals`, without a base class, which
  holds only what the mode needs and whose constructor takes only what the mode uses:
  `OneTimeBindingSlim(getter)` (target, specificity, source, version; 64 B), `OneWayBindingSlim(getter, listenerCount,
  subscriber)` (also the subscriptions; 80 B), `TwoWayBindingSlim(getter, setter, listenerCount, subscriber)` (also the
  value it is writing; 96 B) and `OneWayToSourceBindingSlim(setter)` (target and source, without a specificity or a
  version since it never writes its target; 56 B). Each class implements `IBinding` with the steps of its mode only, so
  the hot paths don't decide whether to read, write back or observe. The steps they share (type-checking the binding
  context, attaching, reading the getter, computing the default value, writing the target, calling the setter, walking
  the path and reporting failures) are static methods of `TypedBindingSlimHelpers`, which take the state they need as
  arguments. There's no factory: the generators always know the class to create.
- A binding stores its source as a `TSource` with a flag for whether it has one; a struct source is copied into the
  binding. A binding is single-threaded, like its target: an `int` version, incremented on every apply and unapply, only
  guards against user code (a getter, an event accessor or a default value creator) applying or unapplying the binding
  while it reads its source. The slim classes, helpers and subscriptions use no `unsafe` code, null-forgiving operators
  or suppressed warnings.
- `TypedBindingSlimSubscriptions` observes the path for the OneWay and TwoWay bindings. It follows the rules of the
  `TypedBinding` subscriptions, and shares their `PropertyChanged` handlers through `TypedBindingListeners`, but keeps
  less state: the first position is inline and the others in an array, the listeners share one weak reference to the
  binding, and a finalizer removes the handlers from sources that outlive the binding. A path whose only position is the
  binding context isn't walked again when the context notifies.
- The generators emit the class of the realized mode, with only its lambdas: no setter for a OneWay or OneTime binding,
  no subscriber for a OneTime or OneWayToSource one, and no getter for a OneWayToSource one. Both generators write the
  construction with `SlimBinding.AppendNew`. A `Default` mode is resolved
  from the default mode of the property (`BindablePropertyDefaultBindingMode`): the `DefaultBindingMode` of its
  `[BindableProperty<T>]` attribute (OneWay unless set), which also works for a property of a referenced assembly, or else
  the initializer of a property of the compilation, or a table of the Controls properties that have no attribute. When
  neither the mode nor the property's default is known at compile time (a mode that isn't a constant, or a property of
  a referenced assembly without the attribute), they create a `TypedBinding`, which resolves the mode when it's applied.
  The lambdas are static.
- `Mode` is the mode of the class, a constant, so a binding doesn't store a mode. A binding that a generator created for
  the default mode of one property keeps that mode if it's assigned to another property, as a binding with that
  explicit mode would. A TwoWay binding of a read-only property only writes to its source, as a `Binding` does, so a
  generator needn't know whether the property is read-only.
- The property's context and the write path are fixed when the binding is attached; the binding context
  is type-checked when it changes. A source update walks the path (unless it has a single position), reads the getter and
  writes the value with `SetValueFromBinding`, which takes the typed path also for the handler specificity of a TwoWay
  binding, and falls back to `SetValueTyped` for validation, coercion, animations, dynamic resources and projections.
- A source that changes while the property is being set (a TwoWay write-back that the source normalizes) is read again
  once the set settles (`RefreshBindingWhenSetSettles`), instead of queuing a boxed write.
- A TwoWay binding doesn't write back the value that it is itself writing to the target.
- A binding without a setter keeps its realized mode, as a `TypedBinding` with `ReadOnlySetter` does: a TwoWay binding to
  a path that can't be written still has the handler specificity of TwoWay, and reports every write to the source as a
  binding failure instead of silently becoming OneWay, also when a `Default` mode realizes TwoWay.
- In XAML, only a `{Binding}` with nothing but `Path`, `Mode`, `Source`, a literal `StringFormat`, `Converter` and
  `ConverterParameter` (and an `x:DataType`) becomes a slim binding,
  and not a template binding or a binding compiled for incremental Hot Reload, whose deltas can't contain the static
  lambdas. It
  reports the diagnostics that compiling it as a `TypedBinding` would. A value that converts to the property's type
  with a user-defined operator of a reference type, or boxing after a user-defined operator, keeps a `TypedBinding`.
- The MSBuild property `MauiXamlSlimBindings=false` turns slim bindings off in XAML, which then compiles every binding
  to a `TypedBinding`.
- `BindingContextProperty` is a `[BindableProperty<object>]`, so it is bound with a slim binding too. A binding of it
  reads the context inherited from the parent, not the value that it sets: the property context keeps the inherited
  context once it's bound, and `BindableObject` passes it to `IBinding.Apply` of any binding (#10792). Without an
  inherited context, the binding reads the object's own context.

### Explicit sources

A typed binding of an explicit source is no different from one of the binding context, so it is a slim binding too.
`SourcedBindingSlim(binding, source)`, a public sealed class in `Microsoft.Maui.Controls.Internals`, applies a slim
binding of any mode to its source instead of the binding context. The slim binding reads, observes and writes the source
as it does a binding context, so the four classes are unchanged: a binding of the binding context has no field, branch
or allocation for sources, and a binding with a source pays for one more object. The behaviour is that of a
`TypedBinding` with a `Source`:

- A fixed source (`Source={x:Reference}`, `{x:Static}`, `{StaticResource}`, a constructed object, or the `source:` of a
  `SetBinding` call) is applied once. Changes of the binding context, also of an inherited one, don't apply it again.
- A `RelativeBindingSource` is resolved from the target when the binding is applied: `Self`, the `TemplatedParent`
  (waiting for the template to be in the tree when it isn't yet), or the ancestor (`FindAncestor`) or the binding context
  of an ancestor (`FindAncestorBindingContext`) of `AncestorType` at `AncestorLevel`. A behavior resolves from the element
  that it is attached to (or is itself the source of `Self`), and is resolved again when it is attached or detached. The
  binding follows the ancestry with the `RelativeSourceAncestryChain` that `TypedBinding` and `BindingExpression` use,
  whose `OnParentSet` decides for all three how a change of a parent in the chain is followed. A version guards against
  a resolution of the templated parent that completes after the binding was unapplied or resolved again. Failures to
  resolve are reported with `BindingDiagnostics`, as for the other bindings.
- A target that is neither an element nor a behavior can't resolve a relative source and throws, as `TypedBinding` does.
  A relative source has no override target: a binding of a `MultiBinding` with a relative source keeps a `TypedBinding`.
- A source of another type than `TSource` gives the default value of the property and reports the mismatch, as a binding
  context of another type does.
- A source that is null at run time is the binding context, as it is for a `TypedBinding`, so the generators assign the
  slim binding itself then: `source is { } s ? new SourcedBindingSlim(binding, s) : binding`. The C# generator does so for
  a `source:` argument that isn't a literal `null`, and XSG for a `Source` whose type it resolves as it does for a
  `TypedBinding` (`x:Reference`, including `{Binding BindingContext.X, Source={x:Reference e}}` with the referenced
  element's `x:DataType`, `RelativeSource Self` of a known target, `TemplatedParent` of a `ControlTemplate` with a
  `TargetType`, `AncestorType`, `x:Static`, `StaticResource` and constructed values).
- A source whose type XSG can't resolve keeps the reflection `Binding`, and a `Source` that is a custom markup extension,
  which keeps the binding extension instance, keeps a `TypedBinding`, as do bindings with a fallback or a target-null
  value.

### String formats

A string format is compiled into the getter, as the C# a user would write: `{Binding Count, StringFormat='{0:N2} items'}`
reads `static source => $"{source.Count:N2} items"`, and `SetBinding(..., getter, stringFormat: "{0:N2} items")` reads
`source => $"{(getter(source)):N2} items"`. An interpolated string formats the value as `string.Format(format, value)` in
`BindingBase.GetSourceValue` does, without boxing it: with the culture that is current when the value is read, through
`IFormattable`/`ISpanFormattable` with the same format and no custom formatter, with the same alignment, and a null value
(also a null object of the path, which the getter reads as null) as an empty string. A missing key or index gives the
property's default value without formatting it, as the `TypedBinding` does when its getter fails.

The runtime catches a `FormatException`, logs it and gives the target the unformatted value; a getter that returns a
string can't. So only a format that can't throw is compiled (`SlimStringFormat`), and any other keeps a `TypedBinding`:

- exactly one item, `{0}`, with an optional alignment (`{0,-10}`, under a million) and format clause (`{0:N2}`), and
  literal text with `{{` and `}}` escapes. More items, another index, spaces in the item, an empty format clause, a clause
  with `{`, `"`, `\` or a control character, or unbalanced braces keep a `TypedBinding`;
- a format clause only for a value whose type decides whether the clause throws, regardless of the value: a primitive,
  `decimal`, `DateTime`, `DateTimeOffset`, `TimeSpan`, `Guid`, `DateOnly` or `TimeOnly` (the generator formats a default
  value of the type with the clause, and keeps a `TypedBinding` if that throws or its runtime lacks the type), an
  enumeration (`G`, `D`, `X` or `F`), `string`, or a sealed class or struct that isn't `IFormattable`, which ignores it. A
  value of another type, such as `object` or an interface, could be an `IFormattable` that throws at runtime;
- a property of type `string` or `object`: the runtime converts the formatted string to a property of another type;
- a realized mode of OneWay or OneTime. A OneWayToSource binding never formats, so its format is ignored. A TwoWay binding
  keeps a `TypedBinding`: it writes the formatted text back, which the runtime converts to the type of the source, and a
  slim setter takes only the property's type.

The difference from `TypedBinding`: a value whose `ToString()` throws a `FormatException` without a format clause (which
the runtime catches) throws from the getter, and is reported, as any exception of a getter is.

### Converters

A binding with a converter is a `ConverterBindingSlim<TSource, TValue, TProperty>`, a public sealed class in
`Microsoft.Maui.Controls.Internals` for all four modes. Its getter and setter read and write the value of the path, a
`TValue`, unboxed, as those of the other slim bindings do, and the binding writes its target as a `TProperty`, unboxed.
Only the converter boxes: it takes and returns an `object`. The binding holds the converter and its parameter, so the
lambdas stay static, and the mode is a field and a few branches, which cost nothing next to the converter. The bindings
without a converter don't change.

It converts as a `TypedBinding` with the converter does (`TypedBindingBase.TryConvertToTarget`/`TryConvertToSource`,
which follow its `GetSourceValue`, `UpdateTarget`, `GetTargetValue` and `TryGetValueForSource`):

- `Convert` takes the value, the property's `ReturnType`, the parameter and `CultureInfo.CurrentUICulture`, which a
  `ConverterCulture` that isn't set gives. `ConvertBack` takes the value of the target and `TValue`.
- A result of the property's type is written as is, and any other is converted by `BindingExpressionHelper.TryConvert`,
  as the result of a `Binding` is: a string to a double with the current culture, a type converter, a nullable or
  `null`. A result that it can't convert is reported (`'{0}' cannot be converted to type '{1}'`) and leaves the target
  unchanged. Writing back, the result must be a `TValue` or convert to one; otherwise the source is unchanged.
- `Binding.DoNothing` leaves the target, or writing back the source, unchanged.
- `BindableProperty.UnsetValue` has no meaning in a single binding (only a `MultiBinding` gives its fallback value for
  it), so it is converted as any other value: a `double` property can't take it, which is reported, and an `object`
  property takes it.
- A missing key or index of the path gives the default value of the property without calling the converter, and a
  null object of the path gives the converter null, as the getters of a `TypedBinding` do.
- An exception of the converter is reported (`Exception thrown from converter: {0}`) and thrown.
- A null converter (a C# `converter:` argument that is null at runtime) passes the value on, through the same conversions.

A `SetBinding` call with a `converter` that isn't a literal `null` creates one, with the caller's getter and the
setter of the path, and passes its `converter` and `converterParameter`. A `{Binding}` with a `Converter` does too, with
the converter that XAML gives (a `StaticResource`, an `x:Static`, an element). A converter element that sets nothing,
`Converter={local:MyConverter}` or `<Binding.Converter><local:MyConverter /></Binding.Converter>`, is shared by every
binding: XSG passes `ConverterHelper.GetInstance<MyConverter>()`, a static instance per type, instead of creating one per
binding, for a non-abstract class with a public parameterless constructor and no required members that isn't a markup
extension. This assumes that a converter keeps no state between conversions; one that sets a property or has a name keeps
its own instance, and a converter with state should be a resource. Incremental Hot Reload keeps creating it.

These keep a `TypedBinding`: a string format with a converter (the runtime formats the converted value), a
`ConverterParameter` without a converter, a `ConverterCulture`, and a fallback or target-null value. A
`IMultiValueConverter` belongs to a `MultiBinding`.

The differences from `TypedBinding` are those of the slim bindings: a TwoWay binding doesn't convert back the value that
it has just written to the target, and the `SwallowCompiledBindingExceptions` switch doesn't swallow exceptions of the
converter.

### C# expressions

A C# expression in XAML that reads the `x:DataType` (`Text="{$'{Count} items'}"`, `{Name}`, `{.Name}`,
`{BindingContext.Name}`, `{Price * Quantity}`, `{Format(Name)}`, `{other.Text}` of a named element) is the getter of a
slim binding: `static __source => $"{__source.Count} items"`. It observes the members that it reads, as the `TypedBinding`
of the expression does, and its setter is the member that it reads, when it's writable, or its `BindBack` method. The
rules are those of a `{Binding}`:

- The property's value type and default mode must be known (expressions have no `Mode`), and the binding isn't compiled
  for incremental Hot Reload, whose update component keeps the `TypedBinding`.
- The value type of the expression is the type of the member that it reads, or the type that C# gives it, in the
  semantic model of the page. In a mode that doesn't write back it converts to the property's type implicitly
  (`TargetTypeConversion.CanUseSlimConversion`); in a TwoWay or OneWayToSource mode with a setter it must be the
  property's type, and a `BindBack` method must take it. An expression that converts an interpolated string to the
  property's type contextually (an `IFormattable` property) keeps a `TypedBinding`.
- The `TypedBinding` of an expression checks the objects that the expression dereferences, and gives the property its
  default value when one is null, as when a lifted value-type result (`{Child?.Count}`) is null. A getter can't, so these
  expressions keep a `TypedBinding`; an expression that handles null itself (`{Child?.Name}`) is a slim binding.
- An expression that reads the page (`{Prefix + Name}`, or a captured method of the page) captures it in a lambda that
  isn't static, as the `TypedBinding` does; the others are static.
- A named element (`{other.Text}`) is the source of a `SourcedBindingSlim`.
- The diagnostics are those of the `TypedBinding`, such as an expression that can't be written to a TwoWay property. Such
  a binding is a TwoWay slim binding without a setter, which reports every write to the source as a binding failure,
  where the `TypedBinding` without a setter ignored it.

### Bindings that aren't set

Some `{Binding}`s aren't assigned with `SetBinding` but given to an object that applies them: the `Value` of a `Setter`
(of a `Style`, a trigger or a visual state), the bindings of a `MultiBinding` and `Picker.ItemDisplayBinding`. They are
slim bindings too, under the rules of a `{Binding}` (only `Path`, `Mode`, `Source` and a literal `StringFormat`, a known
value type and default mode, no incremental Hot Reload), with the `x:DataType` in scope as their source type:

- A slim binding is applied to one target, and a setter applies its value to every element that it styles. `IBinding`
  has an internal `Clone()`, which returns an unapplied copy that shares the getter, setter and subscriber delegates
  (`BindingBase` forwards it to its `Clone()`, and a `SourcedBindingSlim` copies its slim binding), and `Setter.Apply`
  applies a copy of any `IBinding` value, as it did of a `BindingBase`. The setter's binding itself is never applied. The
  value type and default mode are those of the setter's `Property`. XSG assigns `Setter.Value` the slim binding, an
  `object`, so a setter costs no more than the slim binding. A `Setter` of `{OnPlatform}` gets the binding that OnPlatform
  selects at compile time.
- `MultiBinding.Bindings` and `Picker.ItemDisplayBinding` are `BindingBase`s, which a slim binding isn't. XSG wraps the
  slim binding in `BindingSlimAdapter(IBinding)`, a public sealed `BindingBase` in `Microsoft.Maui.Controls.Internals`
  (`[EditorBrowsable(Never)]`) whose `Mode` is that of the slim binding and which forwards `Apply`, `Unapply` and `Clone`
  to it. The adapter is one more object per binding, created with it; the slim binding writes its target itself, so the
  adapter isn't involved when the source changes. The alternative, giving these APIs an `IBinding` overload, would add a
  property next to `Bindings` that user code reading `Bindings` wouldn't see, and a property can't be overloaded.
- A `MultiBinding` applies its bindings to properties of its own proxy element, which are now `BindableProperty<object>`
  (they held `object`s before, so nothing changes for the other bindings). Their value type is `object` (a value type is
  boxed, as the `MultiBinding` boxes every value into its `object[]` anyway), and their mode that of the `MultiBinding`
  when it's literal, else the default mode of the multi-binding's property, as the proxy properties' default mode is at
  run time. The `MultiBinding`'s converter, string format and `ConvertBack` are unchanged; `ConvertBack` writes `object`s
  to the proxy properties, so a TwoWay binding writes back an instance of a reference type other than `string`, as any
  slim binding of an `object` property does. A relative source keeps a `TypedBinding`: it resolves from the
  multi-binding's target (`RelativeSourceTargetOverride`), not from the proxy.
- The `Picker` applies `ItemDisplayBinding` to each item to read it into its private `BindableProperty<string>`, and
  unapplies it right away, so XSG creates a `OneTimeBindingSlim<TItem, string>` for the `Default`, `OneWay` and `OneTime`
  modes: a OneWay binding would observe the item only until it's unapplied. A slim binding applied without `SetBinding`
  creates the storage of the property when it is the first to use it. A value that the runtime would convert to the string
  (`{Binding Id}` of an `int`), a binding that writes back and a `Source` keep a `TypedBinding`.
- `DataTrigger.Binding` (a `BindingCondition`) still creates a `TypedBinding`: it binds a nongeneric `object` property of
  the condition. The C# `Binding.Create` doesn't know the property that the binding will be assigned to, and a slim
  binding only attaches to a `BindableProperty<T>` of its value type, so it keeps a `TypedBinding` too.

The differences from a `TypedBinding` are those of other slim bindings, and a OneWay `ItemDisplayBinding` that doesn't
subscribe to the item while it reads it.

### The value type of a nongeneric field

Changing a public field from `BindableProperty` to `BindableProperty<T>` would break binaries compiled against it. The
generators (`SlimBinding.GetValueType`) therefore learn the value type of a field, in this order, from:

1. a `BindableProperty<T>` field type;
2. `[BindableProperty<T>]` on a nongeneric field: `[BindableProperty<string>] public static readonly BindableProperty TextProperty = BindableProperty<string>.CreateCompatible(...)`;
3. the initializer of a field in the same compilation (`BindableProperty.Create(..., typeof(T), ...)`, `BindableProperty<T>.Create*`);
4. the CLR property `X` (or static `GetX` method) of a field `XProperty` in a referenced assembly, by naming convention.

A slim binding needs a `BindableProperty<TProperty>`: attaching it to another property throws an `ArgumentException`,
and it has no boxed path. Generators therefore create one only for a field whose type is declared by the first two
sources, or by a `BindableProperty<T>.Create*` initializer in the same compilation. A nongeneric `Create(..., typeof(T))`
initializer and the naming convention only guess the type, which can be wrong (a static constructor can reassign the
field), so those fields get a `TypedBinding`, which checks the type at runtime.

The Controls, Maps and Foldable fields of typed properties declare their value type with `[BindableProperty<T>]`, and
`TypedBindingSlimTests` checks that every public Controls one does and that the declared type matches the property. The
properties of type `object`, such as `CommandParameter`, `SelectedItem`, `CurrentItem`, `Header`, `Footer` and
`EmptyView`, are `BindableProperty<object>` too: a reference type compares by the same `IsSameValue` as the object path,
and every value is an `object`, so their object writes don't change. The only public property whose values are still
boxed is `SearchHandler.SelectedItemProperty`, which isn't `readonly`, so the generators can't trust its type; the
default-mode table lists it. A converter is part of a binding, not of a property (see [Converters](#converters)): a
converter type in the attribute would apply to every binding of the property.

`BindablePropertyAttribute<T>` is only read by generators. Controls.Core embeds `ILLink.LinkAttributes.xml`, which removes
its instances when an app is trimmed.

The CommunityToolkit.Maui `[BindableProperty]` attribute doesn't conflict with it: C# resolves `[BindableProperty]` to the
toolkit's nongeneric `CommunityToolkit.Maui.BindablePropertyAttribute`, and `[BindableProperty<T>]` to this generic one.
They mean different things, though. The toolkit's attribute goes on a partial property and generates the field and the
property body, while this one only declares the value type of an existing field.

### Future: generating the fields

The attribute could replace the `Create` call, with a generator initializing the fields in a generated static
constructor. Not done, because:

- A type can have only one static constructor, and C# 14 partial constructors are instance constructors only, so the
  generator can't initialize fields of a type that declares its own static constructor.
- An explicit static constructor removes `beforefieldinit`. ReadyToRun and Native AOT code then checks class
  initialization on static accesses, and the initialization runs at a stricter point.
- Attribute arguments must be constants. Default values such as colors and thicknesses, and callbacks, would need method
  names or creator methods, as the toolkit uses.
- It saves no IL: the generated initializer makes the same `Create` call.

The workable shape is the toolkit's: the generator declares the field with an initializer for an attributed partial
property. That keeps `beforefieldinit`, avoids static constructors, and can emit `BindableProperty<T>`, or the
nongeneric field with `[BindableProperty<T>]` for existing public fields. MAUI would duplicate the toolkit's generator,
so this should be coordinated with the toolkit, for example by having its generator emit the typed field or this
attribute.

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
