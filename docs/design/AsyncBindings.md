# Async compiled binding prototype

This prototype requires explicit asynchronous expressions. A normal getter
returning a `Task<T>`, `ValueTask<T>`, or `IObservable<T>` binds that object,
not its eventual value. This preserves existing raw-task, raw-observable, and
converter bindings. It is an experiment, not a finalized API proposal.

```csharp
label.SetBinding(Label.TextProperty,
    static async (ViewModel vm) => await vm.NameTask);
label.SetBinding(Label.TextProperty,
    static async (ViewModel vm, CancellationToken ct) =>
        (await vm.GetUserDataAsync(ct)).Name);
```

With `x:DataType` set and XAML source generation enabled, the corresponding
bindings have the same behavior:

```xml
<Label Text="{Binding Path=await NameTask}" />
<Label Text="{Binding Path=(await GetUserDataAsync(ct)).Name}" />
<Label Text="{= await NameTask}" />
<Label Text="{= (await GetUserDataAsync(ct)).Name}" />
```

`await` accepts both `Task<T>` and `ValueTask<T>` and can occur inside an
expression, not just at its leaf. XAML injects `ct` into explicit asynchronous
binding expressions.

All three compiled syntaxes use the `TypedBinding<TSource, TValue>` runtime.
Initialization and hot reload use the same semantics. Reflection bindings
and XamlC are out of scope.

## Semantics

- Without an explicit `setter`, implicit/default mode is `OneWay`, including
  targets such as `Entry.Text` that ordinarily default to `TwoWay`. Explicit
  `TwoWay` and `OneWayToSource` require a `setter`; the awaited expression is
  never implicitly assigned to.
- `OneTime` awaits a task, then stops observing the source path for changes.
- Pending work and errors use `FallbackValue`, or the target property's default.
  Each refresh resets to that pending value.
- Awaited values, not tasks, pass through `Converter`,
  `TargetNullValue`, `StringFormat`, and normal target type conversion.
- The generator instruments property and method receivers read by an async
  expression, including the objects returned by an await. A `Name` notification
  on the returned user therefore updates the binding. Dependency notifications
  reevaluate the **whole** expression; awaited results are not memoized.
  Methods refresh on notifications named for the method, or an all-properties
  notification. Listening never invokes an async method a second time.
- Rebinding, refreshing, or unapplying cancels the previous wait. Operation
  identity plus binding version and
  refresh checks reject stale values, including deliveries already queued
  on the UI dispatcher. Misbehaving producers cannot update a removed binding.
- Result conversion, diagnostics, and target updates run through the
  **target's dispatcher**, not a captured `SynchronizationContext`.
- Task faults (including a task's own cancellation) and getter failures
  produce binding diagnostics and fallback. Missing source
  paths retain normal fallback behavior without an error. Cancellation
  requested by the binding itself is normal teardown, not a failure.
  Discarded tasks' later faults are observed.
- Pending operations hold weak references to the binding, target, and source.
  A producer or the task's own implementation can still retain its own state.

## Cancellation and write-back

The cancellation token is optional in the getter or setter's parameter list.
When present it is always last: `(source, ct)` for a getter and
`(source, value, ct)` for a setter. Existing `(source, value)` synchronous
`setter` delegates continue to work. A view-model method may declare its own
token optional, for example `GetUserDataAsync(CancellationToken ct = default)`.

```csharp
entry.SetBinding(Entry.TextProperty,
    static async (ViewModel vm, CancellationToken ct) =>
        (await vm.GetUserDataAsync(ct)).Name,
    setter: static async (vm, value, ct) =>
        await vm.SetNameAsync(value, ct),
    mode: BindingMode.TwoWay);
```

Setters may be synchronous or return `Task`, with or without a token.
An async setter's value is converted with `ConvertBack` before invocation.
Each target edit starts a write operation; a later edit cancels the previous
write. Rebinding and removal cancel pending reads and writes. Setter errors
are observed and reported as binding failures, never lost in an `async void`
delegate. Cancellation is cooperative: ignoring the token may still allow a
view-model method's side effects to finish.

XAML `BindBack` names a source-instance method with `(value)` or `(value, ct)`
parameters, returning `void` or `Task`.

A getter that omits its token cannot cancel view-model-owned work. The binding
cancels its own wait, rejects old results, and observes later faults. It does
not pretend to cancel arbitrary tasks.

`ValueTask<T>` is converted to a task exactly once per refresh. A property must
not return the same single-consumption `ValueTask<T>` on successive reads.

## Generated-code API

Editor-hidden typed-binding constructors accept instrumented asynchronous
getters and asynchronous setters. `AsyncBindingContext`
collects weak property-change dependencies during evaluation, including after
an await, and refuses new subscriptions after cancellation. These technical
APIs are recorded in every platform's `PublicAPI.Unshipped.txt`.

Adding asynchronous setter overloads makes an untyped `null` setter ambiguous;
cast it to the desired delegate type when testing argument validation. Normal
bindings should omit `setter` rather than pass null.

## Trade-offs and open questions

1. **Explicit syntax:** async lambdas and XAML `await` replace automatic
   task unwrapping. Source methods returning tasks without an explicit await
   keep their original binding behavior.
2. **Reevaluation:** a property notification after an await currently reruns
   the whole getter, including the request. Memoizing completed stages would
   need an explicit invalidation and ownership design.
3. **Pending UX:** resetting to fallback is simple but may flicker. Retaining
   the previous value, exposing loading/error state, and independent pending
   and error placeholders require an API decision. C# expressions currently
   have no syntax for supplying binding options; use `{Binding ..., FallbackValue=...}`
   or `Binding.Create(..., fallbackValue: ...)` for that customization.
4. **Repeated reads:** a getter creating a fresh request on every read will
   restart requests on every relevant notification. Cache task properties or
   deliberately use an async method; there is no implicit request deduplication.
5. **Scope:** validation covers the platform-neutral runtime and both
   generators. Platform-specific targets and real device dispatcher integration
   still require validation before considering production use.
