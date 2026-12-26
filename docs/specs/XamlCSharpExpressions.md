# XAML C# Expressions

## Overview

XAML C# Expressions allow writing C# expressions directly in XAML attribute values. The source generator parses these expressions and generates appropriate bindings or event handlers.

### Motivation

Currently, XAML property values can be:
1. **Literal strings** - `Text="Hello World"`
2. **Markup extensions** - `Text="{Binding Name}"`, `Text="{StaticResource MyString}"`
3. **Type converters** - `Color="Red"` (converted via `ColorTypeConverter`)

However, there's no way to directly invoke C# code (methods, properties, expressions) from XAML without creating a binding or code-behind event handler. This leads to:
- Boilerplate for simple computed values
- Unnecessary runtime overhead for static computations
- Reduced readability when simple expressions are wrapped in bindings

### Example

```xml
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             x:DataType="local:MainBindingContext">

  <StackLayout>
    <Label Text="{$'{FirstName} {LastName}'}" />
    <Label Text="{Items.Count}" />
    <Button Clicked="{(s, e) => Count++}" />
  </StackLayout>

</ContentPage>
```

## Experimental ParentContext binding source (local PoC)

With `EnablePreviewFeatures=true`, an inline `DataTemplate` can use
`Source={ParentContext}` to bind to its declaration owner's live `BindingContext`,
independently of the row's context:

```xml
<CollectionView ItemsSource="{Binding Items}" IsGrouped="False">
  <CollectionView.ItemTemplate>
    <DataTemplate x:DataType="local:Item">
      <Button Command="{Binding DeleteCommand, Source={ParentContext}}"
              CommandParameter="{Binding .}" />
    </DataTemplate>
  </CollectionView.ItemTemplate>
</CollectionView>
```

The generator captures the element that owns the template and compiles
`BindingContext.DeleteCommand` against its known context type. There is no
runtime ancestor or name lookup. Changes to the owner's context or command update
existing rows; recycling a row updates its item parameter. Nested templates use
their nearest declaration owner, not necessarily the page. Method arguments and
`BindBack` methods resolve against that owner's context.

The prototype accepts inline templates assigned to a `DataTemplate` property of
a `BindableObject`, including `BindableLayout.ItemTemplate`. The owner must have
a known `x:DataType` or inferred context type; a binding-level `x:DataType` can
specify the outer type explicitly. Unknown types, `x:DataType="{x:Null}"`,
unsupported arguments, resource templates, and use outside a supported inline
template produce diagnostics instead of a reflection binding.

Element-form `<Binding Path="DeleteCommand" Source="{ParentContext}" />` is
also supported. Existing page members named `ParentContext` take precedence in
that element form, as do real markup extensions; the nested form in the example
avoids the page-member ambiguity. Resource-template capture, runtime XAML
inflation, and live Hot Reload edits are not implemented. Initial generation
with Hot Reload enabled is covered, not incremental edits. Syntax and the
resource-template capture contract remain design questions; this is not a
production-ready feature.

## Expression Resolution

### Explicit asynchronous expressions

Use C# `await` to opt into asynchronous evaluation in either XAML binding form.
`ct` is the binding-owned `CancellationToken`, available in getter arguments:

```xml
<Label Text="{= (await GetUserDataAsync(ct)).Name}" />
<Label Text="{Binding Path=(await GetUserDataAsync(ct)).Name}" />
<Label Text="{= await FormatAsync(User.Name, ct)}" />
```

Both `Task<T>` and `ValueTask<T>` follow normal C# `await` semantics. Instance
members read before **and after** an await are observed. A dependency notification
cancels the previous evaluation and reevaluates the whole getter; awaited results
are not memoized.

Without `await`, tasks and observables remain ordinary raw binding values.

Getter-only asynchronous bindings default to `OneWay`, use fallback while pending,
and discard results after refresh or removal. A named `BindBack` enables writes
and restores the target's normal default binding mode. Initialization and Hot
Reload use the same contract. Compiled C# `SetBinding`/`Binding.Create` lambdas use
explicit `async`/`await` and the same runtime lifecycle.

When the source generator encounters a `{...}` value, it applies the following rules.

### Simple Expressions

For simple expressions (single identifier or property path), resolution follows this order:

**1. Markup Extension Match**

If the expression matches a markup extension (e.g., `{Binding ...}`, `{StaticResource ...}`, `{x:Static ...}`), use the markup extension.

**Ambiguity (MAUIX2007):** If a bare identifier like `{Foo}` matches both a markup extension (`FooExtension`) and a resolvable C# property, the markup extension takes precedence and a warning is emitted.

**2. Binding Expression**

If the target property is bindable and the expression can be matched as a BindingContext property path, the generator creates a `Binding`:

```xml
<Label Text="{Username}" />
<Label Text="{User.DisplayName}" />
```

This is equivalent to `{Binding Username}` but with compile-time type checking. The path is resolved against the `x:DataType`.

SourceGen can infer a binding context type from statically known same-file sources and binding
paths. It can also infer item-template types from an `ItemsSource`; for grouped controls, the
grouping setting must be an explicit literal (`CarouselView` and other non-groupable items views
need none). When a type cannot be proven, binding markup falls back to reflection. Set
`x:DataType="{x:Null}"` on a binding or enclosing scope to opt out of compiled binding inference.

For custom markup extensions implementing `IMarkupExtension<T>`, inference uses `T`, not the
extension class. This applies to `BindingContext`, explicit `Binding.Source`, and same-file
`StaticResource` values. Inherited generic implementations are supported. Untyped providers,
`object`/`dynamic` results, and results representing binding or resource instructions remain
reflection-based. An explicit `x:DataType` takes precedence.

Other statically provable sources are also inferred:

- `x:FactoryMethod` values, when every static overload with the same number of arguments returns
  the same type.
- `OnPlatform`/`OnIdiom` values: for a platform-specific build the selected `OnPlatform` branch is
  used (no matching branch means no inference); otherwise every branch must produce the same type.
  Branches containing bindings, `DynamicResource`, or a `Converter` are not inferred.
- `{RelativeSource Self}` inside a `MultiBinding`, or in a `DataTrigger`/`BindingCondition` that
  belongs to an element's `Triggers`, resolves to the owning element.

The following stay reflection-based because their value can change or is not visible to the
generator: resources from other files, merged dictionaries or `App.xaml` (they can be overridden
by resources closer to the element at runtime), `DynamicResource` and trigger-set values,
`{RelativeSource Self}` in `Style` setters and style triggers (a style applies to any matching
target), non-literal `IsGrouped`/`IsGroupingEnabled`, and `TemplatedParent` in a `ControlTemplate`
without a `TargetType`.

**Conflict (MAUIX2008):** If the identifier exists on both the page and BindingContext, an error is emitted. See [Disambiguation](#disambiguation) for resolution options.

**3. Local Access**

If the expression cannot be converted to a binding, the generator checks for instance properties or methods on the page/view type:

```xml
<Label Text="{Title}" />
<Label Text="{GetFormattedDate()}" />
```

The value is captured once at initialization time.

**4. Static Invocation**

If no instance member matches, the generator checks for static methods and properties. Global usings are respected:

```xml
<Label Text="{DateTime.Now}" />
<Label Text="{Math.Max(A, B)}" />
```

### Lambda for Events

If the target property is an event and the expression is a lambda, the generator creates a delegate:

```xml
<Button Clicked="{(s, e) => Count++}" />
<Button Clicked="{(s, e) => SaveData()}" />
```

The generator creates a method with the appropriate signature and wires it to the event.

**Note:** Async lambdas (`{async (s, e) => ...}`) are not supported. Use a regular method for async event handling.

### Compound Expressions

Expressions can combine multiple sources. Each part is resolved using the simple expression rules 2-4 above (binding, local, static) — markup extensions are not matched.

**String Interpolation:**

```xml
<Label Text="{$'{FirstName} {LastName}'}" />
<Label Text="{$'{Quantity}x {ProductName}'}" />
<Label Text="{$'Total: {Price:C2}'}" />
```

Each interpolation hole is analyzed and bound appropriately.

**Ternaries inside interpolation holes** are supported and automatically parenthesized.
In C#, the first top-level `:` inside an interpolation hole begins the format specifier,
so a raw conditional fails to compile (`CS8361`). XEPR wraps the conditional in
parentheses for you:

```xml
<!-- Authored: -->
<Label Text="{$'You clicked {Count} {Count == 1 ? 'time' : 'times'}.'}" />

<!-- Generated: $"You clicked {Count} {(Count == 1 ? "time" : "times")}." -->
```

This applies only to a ternary that is the *entire* hole expression. Null-coalescing
(`??`), null-conditional (`?.`, `?[`) and format specifiers (`{value:F2}`) are not
affected. To combine a ternary with an explicit format specifier or alignment, write the
parentheses yourself: `{$'{(IsVip ? Gold : Base):C2}'}`.

**Operators and Mixed Sources:**

```xml
<!-- Arithmetic: binding + method -->
<Label Text="{Price * GetTaxRate()}" />

<!-- Boolean: two bindings -->
<Label IsVisible="{IsAdmin || IsPrivileged}" />

<!-- Comparison: binding + local -->
<Label IsVisible="{Count > MinimumCount}" />

<!-- Mixed: string interpolation, binding, static -->
<Label Text="{$'{Name} - {DateTime.Now:d}'}" />
```

The generator analyzes the expression and creates appropriate bindings or captured values for each part.

## Expression Syntax

Expressions are standard C#. Any valid C# expression can be used, subject to XML escaping rules.

### Operator Aliases

To avoid XML escaping, you can use word-based operator aliases:

| Alias | C# Equivalent | Example |
|-------|---------------|---------|
| `AND` | `&&` | `{.IsLoaded AND .HasData}` |
| `OR` | `\|\|` | `{.IsEmpty OR .HasError}` |
| `LT` | `<` | `{.Count LT 100}` |
| `GT` | `>` | `{.Count GT 0}` |
| `LTE` | `<=` | `{.Count LTE 100}` |
| `GTE` | `>=` | `{.Count GTE 0}` |

```xml
<!-- Readable without escaping -->
<Label IsVisible="{.IsLoaded AND .HasData}" />
<Label IsVisible="{.Count GT 0 AND .Count LT 100}" />
```

Aliases are case-insensitive (`AND`, `and`, `And` all work) and require surrounding spaces.

### XML Escaping

If you prefer standard C# syntax, escape these characters in attributes:

| C# | XAML Attribute |
|----|----------------|
| `&&` | `&amp;&amp;` |
| `<` | `&lt;` |
| `>` | `&gt;` |
| `\|\|` | `\|\|` (no escaping needed) |

```xml
<Label IsVisible="{Count &gt; 0 &amp;&amp; Count &lt; 100}" />
```

### String Quoting

Since XAML attributes use double quotes, C# strings use single quotes:

```xml
<Label Text="{Name ?? 'Unknown'}" />
<Label Text="{IsVip ? 'Gold' : 'Standard'}" />
```

Single quotes are converted to double quotes in the generated C#. Escape single quotes with backslash: `'it\'s'` becomes `"it's"`.

**Char literals:** For methods expecting `char`, the generator inspects the method signature and preserves char literals:

```xml
<Label Text="{GetChar('x')}" />  <!-- GetChar(char) → keeps 'x' as char -->
<Label Text="{GetText('x')}" />  <!-- GetText(string) → converts to "x" -->
```

### CDATA Alternative

For complex expressions, use element syntax with CDATA to avoid escaping entirely:

```xml
<Label>
    <Label.IsVisible><![CDATA[{Count > 0 && Count < 100}]]></Label.IsVisible>
</Label>

<Label>
    <Label.Text><![CDATA[{Value ?? "Default"}]]></Label.Text>
</Label>
```

**Use CDATA when:**
- Expression has multiple `&&` or comparison operators
- You need double-quoted strings
- You need explicit char literals without semantic analysis
- The escaped version is hard to read

### Type References

Types in expressions are resolved using C# rules: global usings, project usings, and fully qualified names. For types that are not in scope via C# usings, you can use **XAML xmlns prefixes** to reference them:

```xml
<ContentPage xmlns:ios="clr-namespace:Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific;assembly=..."
             xmlns:local="clr-namespace:MyApp.Helpers">

  <!-- xmlns prefix to reference a type not in global usings -->
  <Label Text="{ios:Page.GetUseSafeArea(this)}" />

  <!-- Same as writing the fully qualified name -->
  <Label Text="{Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.Page.GetUseSafeArea(this)}" />

  <!-- Types in global usings don't need a prefix -->
  <Label Text="{Math.Max(A, B)}" />
</ContentPage>
```

The `prefix:Type` syntax is expanded to the fully qualified CLR type name before the expression is compiled. This reuses the same xmlns-to-namespace mappings already declared on the XAML document.

**Note:** This is distinct from `{prefix:Name}` at the start of an expression, which is always interpreted as a markup extension (see [Disambiguation](#disambiguation)).

**XAML element and markup-extension names** use separate global xmlns mappings. A C# namespace directive such as
`global using MyApp.Controls;` adds types in that namespace from the current assembly to
`http://schemas.microsoft.com/dotnet/maui/global`, the default when `xmlns` is omitted. This includes MSBuild- and
SDK-generated global usings, but not ordinary output from other source generators in the same pass. Namespace/type
aliases, extern-alias-qualified imports, `global using static`, and types from referenced assemblies are excluded.
Existing explicit mappings can still expose referenced-assembly types. Explicit default namespaces such as
`http://schemas.microsoft.com/dotnet/2021/maui` are unchanged; use a qualified namespace when needed.

## Disambiguation

When a `{...}` value could be interpreted as either a markup extension or an expression, disambiguation rules apply.

### Explicit Expression: `{= ...}`

Prefix with `=` to force expression parsing:

```xml
<Label Text="{= Binding}" />  <!-- Uses the 'Binding' property, not BindingExtension -->
```

### Page Member: `{this.Foo}`

Use `this.` to explicitly reference a member on the page/view type:

```xml
<Label Text="{this.Title}" />
```

### BindingContext Member: `{.Foo}`

Use `.` prefix to explicitly reference a member on the BindingContext:

```xml
<Label Text="{.Title}" />
```

This is useful when both page and BindingContext have a property with the same name.

### Named XAML element as a binding source

An expression can start with an `x:Name` in the accessible XAML namescope. The generator creates a
binding whose source is that element, so it observes both changes to the element's
`BindingContext` and changes along the remaining property path:

```xml
<ContentPage x:Name="Root" x:DataType="local:PageViewModel">
  <CollectionView ItemsSource="{Binding Items}">
    <CollectionView.ItemTemplate>
      <DataTemplate>
        <Button CommandParameter="{Root.BindingContext.SelectedProduct}" />
      </DataTemplate>
    </CollectionView.ItemTemplate>
  </CollectionView>
</ContentPage>
```

The referenced element must have a resolvable type. Paths through `BindingContext` use a
string-based binding because the runtime context may differ from the declared type. An
`x:DataType="{x:Null}"` scope also uses string-based bindings for named-element paths.
This is a SourceGen C# expression, not a new `Binding` markup-extension grammar. Use
`{Binding}` (or `{Binding .}`) to pass the current `BindingContext` object, such as the current
item in a `DataTemplate`.

### Member Conflict (MAUIX2008)

When `{Foo}` exists on both the page and BindingContext:
- **Error**: MAUIX2008 is emitted
- **Resolution**: Use `{this.Foo}` for page or `{.Foo}` for BindingContext

### Explicit Markup Extension: `{prefix:Name}`

Use an xmlns prefix to explicitly invoke a markup extension:

```xml
<Label Text="{local:MyMarkup}" />
```

### Ambiguity Warning (MAUIX2007)

When `{Foo}` matches both a markup extension (`FooExtension`) and a property (`Foo`):
- **Behavior**: Defaults to markup extension (backward compatible)
- **Warning**: MAUIX2007 is emitted
- **Resolution**: Use `{= Foo}` for expression or `{local:Foo}` for explicit markup

This is extremely unlikely in practice—it requires a property name that exactly matches a markup extension name without its `Extension` suffix.

## Method Argument Dependencies

Arguments that read the binding source are observed independently. For example:

```xml
<Label Text="{= Format(Person.Name, Settings.Culture)}" />
<Label Text="{= Format(Person?.Name, Settings?.Culture)}" />
<Label Text="{Binding Path='Format(Person?.Name, Settings?.Culture)'}" />
```

Changing either leaf property or replacing `Person` or `Settings` re-evaluates
`Format`. A null argument path does not prevent the other argument paths from
being observed. Replaced objects are unsubscribed; constants do not add
subscriptions. Methods should be side-effect-free because bindings can evaluate
them more than once.

The same argument dependencies are supported by compiled
`SetBinding`/`Binding.Create` lambdas, for example
`static (ViewModel vm) => vm.Format(vm.Person?.Name, vm.Settings?.Culture)`.
Method-internal dependencies are not inferred.

For compiled `{Binding}` paths, quote the entire `Path` when arguments contain
commas. Arguments may be constants or paths rooted at the binding source;
closed, accessible generic method arguments are supported. Named/ref arguments,
omitted optional arguments, params parameters, casts of argument paths, and computed argument expressions
are rejected, matching compiled `SetBinding`/`Binding.Create` lambdas. C# expressions
retain their existing support for general C# computations.

## Two-Way Binding

Simple property paths support two-way binding automatically:

| Expression | Two-Way? |
|------------|----------|
| `{Name}` | ✅ |
| `{User.Name}` | ✅ |
| `{= Items[0].Name}` | ✅ (when `Name` is writable) |
| `{= Names[0]}` | ✅ (when the indexer is writable) |
| `{= Lookup['primary'].Name}` | ✅ (string indexer) |
| `{= Items?[0]?.Name}` | ✅ (null receivers skip assignment) |
| `{= Groups[0].Items[1].Name}` | ✅ |
| `{Price * Qty}` | ❌ |
| `{Name.ToUpper()}` | ❌ |

Complex expressions (operators, method calls) cannot generate a setter and are one-way only, unless they name a `BindBack` method.

### BindBack

Like [WinUI x:Bind `BindBack`](https://learn.microsoft.com/windows/apps/develop/data-binding/function-bindings#two-way-function-bindings), a trailing `BindBack=MethodName` clause names a method on the BindingContext that receives the target's new value. The binding calls it instead of assigning the expression, so a method call or a read-only property can be bound two-way:

```xml
<Entry Text="{GetName(), BindBack=SetName}" />
<Entry Text="{= FullName, BindBack=SetFullName}" />
<Entry Text="{Binding Name, BindBack=SetName}" />
<Entry Text="{Binding GetName(), Mode=TwoWay, BindBack=SetName}" />
```

The method must be an accessible, non-generic instance method of the `x:DataType`
returning `void` or `Task`, with a by-value parameter accepting the bound value
and an optional second `CancellationToken` parameter. It is called for `TwoWay`
and `OneWayToSource` bindings. For example:

```xml
<Entry Text="{= (await GetUserDataAsync(ct)).Name, BindBack=SaveNameAsync}" />
<Entry Text="{Binding Path=Name, BindBack=SaveNameAsync}" />
```

Both `Task SaveNameAsync(string value)` and
`Task SaveNameAsync(string value, CancellationToken ct)` are supported, as are
their synchronous `void` equivalents. The token belongs to the binding lifecycle.
Compiled `SetBinding`/`Binding.Create` lambdas accept an equivalent `setter`
delegate; its optional token is the last lambda parameter, after the value.

`{Binding ..., BindBack=...}` requires a compiled binding (`x:DataType`); a runtime binding reports MAUIX2028 and throws when the XAML is inflated at runtime.

## Method Call Change Notification

Like [WinUI x:Bind function bindings](https://learn.microsoft.com/windows/apps/develop/data-binding/function-bindings), a method call is re-evaluated when its receiver raises `PropertyChanged` with the method's name (or a null/empty name). Members of a method's result are observed on the result:

| Expression | Listens to |
|------------|------------|
| `{= GetDisplayName()}` | `GetDisplayName` on the source |
| `{= User.GetName()}` | `User` on the source, `GetName` on `User` |
| `{= ReadUser().Name}` | `ReadUser` on the source, `Name` on the result of `ReadUser()` |

Compiled `{Binding}` paths and compiled `SetBinding`/`Binding.Create` lambdas behave the same way. A `{Binding}` path segment can call an accessible instance method that returns a value, e.g. `{Binding ReadUser().Name}` or `{Binding Path='FindUser(Name).Name'}`. Unsupported calls report MAUIG2045 and fall back to a runtime binding. A method result is not writable, but a writable member of a returned reference type is.

For a binding with `Source={x:Reference ...}`, the XAML source generator can report MAUIG2045 for a missing direct CLR property on a sealed type from a referenced assembly. Paths such as `BindingContext.Name` can still depend on runtime objects and are not covered by this check.

### Indexed Paths

Integer and string literal indexers participate in the same path analysis as members,
including array elements, successive indexers (`Groups[0][1].Name`), and null-conditional
access (`Items?[0]?.Name`). String keys use C# expression quoting rules; a dot in a key
is part of the key, not a path separator. Use literal indices: computed indices and
multi-argument indexers do not generate setters.

Bindings observe the collection property on its owner, the indexer on the collection,
and any members after the indexer on the selected item. Replacing a collection or item
rebuilds the subscriptions. Indexer notifications use the declared indexer name
(`Item` by default), including `Item[index]` and the standard all-indices `Item[]`
notification. The shared typed-binding listener handles `Item[]` for C# expressions,
compiled `{Binding}`, and compiled `SetBinding` / `BindingBase.Create` lambdas alike.

Read-only indexers can be traversed to reach writable members of reference-type items,
but cannot themselves be assigned. Value-type indexer results require a writable
indexer for copy-back, while array elements can be updated in place. A non-writable
path remains one-way and reports the normal `MAUIX2010` diagnostic on a two-way-default
target, or `MAUIX2018` for a read-only value-type intermediate.

## Diagnostics

| Code | Severity | Description |
|------|----------|-------------|
| MAUIX2007 | Warning | Bare identifier matches both markup extension and property — defaults to markup |
| MAUIX2008 | Error | Member exists on both page and BindingContext — use `this.` or `.` to disambiguate |
| MAUIX2009 | Error | Member not found on page or BindingContext |
| MAUIX2010 | Info | Complex expression on two-way property — binding will be one-way |
| MAUIX2013 | Error | Async lambda event handlers are not supported |
| MAUIX2028 | Error | `BindBack` requires a compiled binding |
| MAUIX2029 | Error | `BindBack` method not found or not usable as a setter |

## Limitations

- **SourceGen only** — not available with Runtime inflation
- **Single expressions** — no multi-statement blocks or control flow
- **Event lambdas require parameters** — `{(s, e) => ...}` not `{() => ...}`
- **No async lambdas** — use regular methods for async event handling
- **Static types need qualification** — use full path, global usings, or xmlns prefixes (see [Type References](#type-references))

## Attached Bindable Properties

Attached bindable properties (ABPs) can be accessed in expressions using target-qualified `target.(Type.Property)` parenthesized syntax, following the convention established by [x:Bind](https://learn.microsoft.com/en-us/windows/apps/develop/platform/xaml/x-bind-markup-extension#attached-properties).

### Syntax

```
target.(Type.Property)
```

The parentheses distinguish an attached property access from a regular `Type.Property` static member access. `target` must currently be a named element or `this`. `Type` is resolved via C# usings or XAML xmlns prefixes (see [Type References](#type-references)).

### Reading Attached Properties

Because attached properties are set on `BindableObject`s (views), the primary use case is reading from a **named element**. `this` refers to the top-level element (the page/view root), not the element the attribute is on, so `this.(Grid.Row)` reads the row of the *page*, not the current element.

**From a named element** (most common) — read an ABP from another element by `x:Name`:

```xml
<Grid>
  <Button x:Name="myButton" Grid.Row="2" />
  <Label Text="{myButton.(Grid.Row)}" />
</Grid>
```

**From the page root** — `this` is the top-level element in the XAML file:

```xml
<!-- Reads Grid.Row of the page itself, NOT of the Label -->
<Label Text="{this.(Grid.Row)}" />
```

**With xmlns prefix** — for types not in global usings (see [Type References](#type-references)):

```xml
<Label Text="{this.(ios:Page.UseSafeArea)}" />
```

**From BindingContext** — **not yet implemented**. The standalone `(Type.Property)` form is reserved for possible future BindingContext attached-property binding support and is currently rejected by the source generator:

```xml
<!-- Not yet implemented -->
<Label Text="{(Grid.Row)}" />
```

### In Compound Expressions

ABP access can appear anywhere a value is expected:

```xml
<!-- Arithmetic -->
<Label Text="{myButton.(Grid.Row) * 100}" />

<!-- String interpolation -->
<Label Text="{$'Row {myButton.(Grid.Row)}, Col {myButton.(Grid.Column)}'}" />

<!-- Ternary -->
<Label Background="{myButton.(Grid.Row) == 0 ? Colors.Gray : Colors.White}" />

<!-- Method argument -->
<Label Text="{FormatPosition(myButton.(Grid.Row), myButton.(Grid.Column))}" />
```

### Two-Way Binding

**Not yet implemented for attached bindable properties.** Target-qualified ABP expressions are lowered to static getter calls and are one-way initialization/binding inputs only. Supporting generated setters for ABPs needs a separate design decision.

| Expression | Two-Way? |
|------------|----------|
| `{myBtn.(Grid.Row)}` | ❌ |
| `{this.(Grid.Row)}` | ❌ |
| `{myBtn.(Grid.Row) * 2}` | ❌ (compound) |

### Change Notification

**Not yet implemented for attached bindable properties.** The current rewrite does not add `PropertyChanged` subscriptions for ABP changes. Expressions are evaluated through the same expression pipeline as other generated values, but ABP-specific change tracking is future work.

### Classification

The `target.(Type.Property)` pattern is classified as a C# expression when it appears in an expression context (for example `{this.(Grid.Row)}` or `{myButton.(Grid.Row)}`). The source generator rewrites it to the corresponding static getter call (`Type.GetProperty(target)`) before generated C# is emitted.

**Disambiguation from casts and grouping:**

| Expression | Interpretation |
|------------|---------------|
| `{(int)Value}` | Cast — `int` is a keyword, not `Identifier.Identifier` |
| `{(Value)}` | Grouping — single identifier, no dot |
| `{(Grid.Row)}` | Reserved for future BindingContext ABP support — not yet implemented |
| `{(a + b)}` | Grouping — contains operator, not `Identifier.Identifier` |

The current rewrite is textual and target-qualified: `target.(X.Y)` becomes `X.GetY(target)`. XAML xmlns prefixes are resolved before this rewrite, so `this.(ios:Page.UseSafeArea)` becomes a fully qualified static getter call.

### Diagnostics

There are no dedicated ABP-specific diagnostics yet. Invalid ABP expressions currently surface through existing source-generator diagnostics or generated C# compilation errors.

## Future Considerations

- **Parameterless event handlers** — `{() => ...}` and `{args => ...}`
- **RelativeSource bindings** — `{RelativeSource Self.Width}`
- **Explicit two-way** — `{= Name, Mode=TwoWay}` or an inline setter lambda (`BindBack` covers named setter methods)
- **Attached bindable property setters and change notification** — two-way ABP binding and ABP-specific `PropertyChanged` tracking
- **BindingContext attached properties** — standalone `{(Type.Property)}` support when the BindingContext is a `BindableObject`

## Syntax Cheat Sheet

| Want to... | Write |
|------------|-------|
| Bind to property | `{Name}` |
| Bind to nested property | `{User.Email}` |
| Call local method | `{GetDisplayText()}` |
| Call static method | `{Math.Max(A, B)}` |
| Compute value | `{A * B}` |
| Negate bool | `{!Flag}` |
| Combine bools | `{A &amp;&amp; B}` or `{A \|\| B}` |
| Ternary | `{IsVip ? 'Gold' : 'Standard'}` |
| Ternary in interpolation | `{$'{Count} {Count == 1 ? 'item' : 'items'}'}` |
| Null-coalesce | `{Value ?? 'Default'}` |
| Format string | `{$'{Value:F2}'}` |
| Handle event | `{(s, e) => Action()}` |
| Two-way through a setter method | `{GetName(), BindBack=SetName}` or `{Binding Name, BindBack=SetName}` |
| Force expression | `{= Foo}` |
| Force page member | `{this.Foo}` |
| Force BindingContext | `{.Foo}` |
| Bind through a named element | `{Root.BindingContext.SelectedProduct}` |
| Read attached from self | `{this.(Grid.Row)}` |
| Read attached from element | `{myBtn.(Grid.Row)}` |
| Read prefixed attached property | `{this.(ios:Page.UseSafeArea)}` |
