# Async compiled binding prototype

This prototype automatically unwraps a `Task<T>`, `ValueTask<T>`, or
`IObservable<T>` at the **leaf** of a compiled binding. It is an experiment,
not a finalized API proposal. No blocking `.Result` or new XAML operator is
required.

```csharp
label.SetBinding(Label.TextProperty, static (ViewModel vm) => vm.NameTask);
label.SetBinding(Label.TextProperty, Binding.Create(static (ViewModel vm) => vm.LoadNameAsync()));
label.SetBinding(Label.TextProperty, static (ViewModel vm) => vm.NameChanges);
```

With `x:DataType` set and XAML source generation enabled, the corresponding
bindings have the same behavior:

```xml
<Label Text="{Binding NameTask}" />
<Label Text="{Binding LoadNameAsync()}" />
<Label Text="{= NameTask}" />
<Label Text="{= LoadNameAsync()}" />
<Label Text="{= NameChanges}" />
```

All three compiled syntaxes share async-leaf classification and the
`TypedBinding<TSource, TValue>` runtime. C# expression hot reload uses the
same classification and constructors. Compiled markup hot reload uses the
compiled binding emitter. Reflection bindings and XamlC are out of scope.

## Semantics

- Implicit/default mode is `OneWay`, including targets such as `Entry.Text`
  that ordinarily default to `TwoWay`. Explicit `TwoWay` and `OneWayToSource`
  are rejected; there is no meaningful setter for a result delivered later.
- `OneTime` awaits a task or accepts the first observable value, then releases
  the observable subscription. The source path is not observed for changes.
- Pending work, a null task/observable, and errors use `FallbackValue`, or
  the target property's default. Each refresh resets to that pending value.
  Observable completion keeps the last delivered value.
- Delivered values, not tasks or observables, pass through `Converter`,
  `TargetNullValue`, `StringFormat`, and normal target type conversion.
- Existing property/path notifications restart the operation and rewire
  source subscriptions. Method paths refresh on notifications named for the
  method, or an all-properties notification. A leaf method is invoked once
  per refresh, not while collecting its listeners.
- Rebinding, refreshing, or unapplying cancels the previous wait and disposes
  its observable subscription. Operation identity plus binding version and
  refresh checks reject stale values, including deliveries already queued
  on the UI dispatcher. Misbehaving producers cannot update a removed binding.
- Result conversion, diagnostics, and target updates run through the
  **target's dispatcher**, not a captured `SynchronizationContext`.
- Task faults (including a task's own cancellation), observable errors, and
  getter failures produce binding diagnostics and fallback. Missing source
  paths retain normal fallback behavior without an error. Cancellation
  requested by the binding itself is normal teardown, not a failure.
  Discarded tasks' later faults are observed. Subscription disposal failures
  are reported rather than silently swallowed.
- Pending operations hold weak references to the binding, target, and source.
  A producer or the task's own implementation can still retain its own state.

## Cancellation and API boundary

Two editor-hidden runtime constructors are added to the existing typed binding:

```csharp
new TypedBinding<ViewModel, string>(
    asyncGetter: (vm, cancellationToken) => vm.LoadNameAsync(cancellationToken),
    listenerCount: 0, subscriber: null);

new TypedBinding<ViewModel, string>(
    observableGetter: vm => vm.NameChanges,
    listenerCount: 0, subscriber: null);
```

The async constructor supports **cooperative cancellation** when its getter
passes the token to the operation. Ordinary generated single-parameter lambdas
cannot pass that token: their already-created tasks remain owned by the view
model. The binding cancels only its wait, rejects the old result, and observes
any later fault. It must not pretend to cancel arbitrary `Task<T>` work.

`ValueTask<T>` is converted to a task exactly once per refresh. A property must
not return the same single-consumption `ValueTask<T>` on successive reads.

## Trade-offs and open questions

1. **Automatic vs explicit opt-in:** automatic leaf unwrapping keeps C# and
   XAML syntax aligned, but changes existing bindings that intentionally
   expose a task/observable as an object. A shipping design may need an
   explicit operator, API, or opt-in switch.
2. **Cancellation-aware lambdas:** should compiled C# support
   `static (VM vm, CancellationToken ct) => vm.LoadAsync(ct)`? XAML would
   need an equivalent token injection contract, not C#-only behavior.
3. **Intermediate awaits:** this prototype does not unwrap inside a path,
   e.g. awaiting `PersonTask` before observing `Person.Name`. Explicit async
   lambda bodies, nested streams, and nullable `ValueTask<T>` leaves are
   also not supported.
4. **Observable contract:** notifications should be serialized as required by
   the observable contract. No throttling, backpressure, scheduler selection,
   or shared/replayed subscriptions are supplied.
5. **Pending UX:** resetting to fallback is simple but may flicker. Retaining
   the previous value, exposing loading/error state, and independent pending
   and error placeholders require an API decision. C# expressions currently
   have no syntax for supplying binding options; use `{Binding ..., FallbackValue=...}`
   or `Binding.Create(..., fallbackValue: ...)` for that customization.
6. **Repeated reads:** a getter creating a fresh request on every read will
   restart requests on every relevant notification. Cache task properties or
   deliberately use an async method; there is no implicit request deduplication.
7. **Scope:** validation covers the platform-neutral runtime and both
   generators. Platform-specific targets and real device dispatcher integration
   still require validation before considering production use.
