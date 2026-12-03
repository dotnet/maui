---
description: "Allocation rules for per-element code in Controls: BindableObject, Element, styles, visual states, resources and gestures"
applyTo:
  - "src/Controls/src/Core/**"
---

# Per-element cost in Controls

A page creates hundreds of elements, and every navigation, DataTemplate and CollectionView item
creates more. One extra object per element quickly adds up to hundreds of KB. In the
`--sample-content` template app, about 40% of a `Label`'s retained size was framework
bookkeeping the page never used. These rules come from the fixes for that (#41152, #41162,
#41181, #41186, #41188, #41200 and others). Layout and scrolling code also follows
[`performance-hotpaths.instructions.md`](performance-hotpaths.instructions.md). For measuring,
see [`docs/design/MeasuringAllocations.md`](../../docs/design/MeasuringAllocations.md).

## 1. Create rarely used per-element state on first use

Don't allocate in constructors, `OnParentSet` or handler-attach paths for features most elements
never use: gesture managers, visual-state lists, merged styles, behavior/trigger collections,
child lists, name scopes, navigation proxies, listener lists. Use a nullable field and `??=`
at the first write. Reads return a shared empty instance. Internal code checks the field, not
the lazy public getter, which would create it.

```csharp
// Don't: the public getter creates two AttachedCollections for every applied style
foreach (var behavior in Behaviors) ...
// Do: skip when nothing was ever added
(_behaviors as AttachedCollection<Behavior>)?.AttachTo(bindable);
```

Avoid `Lazy<T>` per instance: it costs a `Lazy<T>`, a `Func<T>` and a helper even when never
read. Use a nullable field.

Examples: `View` creates `GestureManager` on the first gesture recognizer (#41181);
`VisualStateGroupList` creates its lists on first mutation, and `MergedStyle` exists only once
a style applies (#41162); `Style` uses `_behaviors`/`_triggers` (#41166); a leaf element returns
`EmptyChildren` and `NameScope` creates dictionaries on first `RegisterName` (#41188).

## 2. Reading or writing a BindableProperty can allocate

- `GetValue` on a property with a `defaultValueCreator` runs the creator and stores the result
  for the element's lifetime. Don't call `GetValue` (or `GetVisualStateGroups`) to ask "is there
  one?". Check the stored context (`GetContext(property)` is null, or `IsSet`). Example:
  `HasVisualState` and `PropagateBindingContextToStateTriggers` (#41162).
- `SetValue` creates a property context (and, today, the creator's default) even when the value
  equals the default. Don't write defaults from constructors or on every parent change: each
  write costs a context per element. Declare the default on the property instead. Examples:
  `IsEnabled`/`InputTransparent` refresh and lazy `Navigation` (#41200), shape `Aspect = Fill`
  in constructors (#41205).
- Don't store framework bookkeeping that changes every layout (`X`/`Y`/`Width`/`Height`) as
  regular stored BindableProperty values when a field can back it (#41200,
  [`TypedBindableProperties.md`](../../docs/design/TypedBindableProperties.md)).
- Prefer a `null` default plus a shared immutable fallback over a `defaultValueCreator` that
  builds an `Element` (for example Border's default stroke `Rectangle`, #41183 and #41205).

## 3. Don't use an Element where a small object will do

An `Element` brings a property dictionary, contexts, a dynamic-resource dictionary, a merged
style, implicit-style registration and gesture state: 1.5 to 3 KB.

- Don't create an `Element` per element as a helper or listener. `AppThemeBinding` used a
  private `Element` proxy per themed property just to observe theme changes; replacing it with
  a resources-changed callback cut each themed property from 1.7 KB to 0.3 KB (#41152).
- Explicit interface members that handlers read on every map (`IView.Background`,
  `IIndicatorView.IndicatorsShape`, `IBorderStroke.Shape`) must not create `Brush`, `Shape` or
  other `Element`s per read. Return the Core type directly or cache it until the input changes.

```csharp
// Don't: a full Element per read, converted to a SolidPaint and dropped
return new SolidColorBrush(BackgroundColor);
// Do (#41165)
return new SolidPaint(backgroundColor);
```

## 4. Don't build notifications nobody receives

Check for a consumer before allocating event args, key arrays or key sets.

- `ResourceDictionary.OnValueChanged` allocated a key array and args on every `Add`, before
  any listener existed (#41188).
- `Element.SetParent` built the union of all ancestor resource keys for every attached
  element. Now each element checks only its own dynamic-resource keys (#41184).
- Don't force lazy app-wide state from per-element paths: reading `Application.SystemResources`
  there created the `Device.Styles` dictionary and made Android theme JNI calls at startup
  (#41184).
- `ParentChangingEventArgs` are created only when a handler is subscribed or the type may
  override `OnParentChanging`, and a test pins that no Controls type overrides it (#41180).

## 5. Many subscribers on one shared object must scale linearly

Field-like events copy the whole invocation list on each `+=`/`-=`. When every item in a list
subscribes to the same ancestor (`ParentSet`, `BindingContextChanged`, `PropertyChanged`),
building and clearing the list becomes O(n²) in time and allocation: 4,000 RelativeSource items
allocated 335 MB to build and 435 MB to clear (#41188). Avoid per-item subscriptions to every
ancestor, stop walking at the first match, and use a store with amortized O(1) add and remove
(`ScalableEventHandler<T>`, #41188) on events that collect many subscribers.

## 6. Track targets once, without a weak reference or a box per target

- Don't keep a `WeakReference` per target (each is a GC handle with a finalizer) when a
  `ConditionalWeakTable` already tracks the same targets. Don't box structs as table values.
  Merge parallel per-target tables into one table with a small class value (`Style`, #41166).
- `WeakEventManager` reflects (`Delegate.GetMethodInfo()`) per subscription and each manager
  allocates a dictionary, a list and a subscription array. Don't use it for an owner listening
  to its own child. Call the owner directly (Grid definition collections, #41186).
- Release transient bookkeeping when the operation completes: don't leave a dictionary on the
  element after a nested set unwinds (#41163).

## 7. No finalizers on element, brush or geometry types

A finalizer keeps the object and everything it references alive for an extra GC and queues work
on the finalizer thread. On navigation, whole pages waited on `~VisualElement`. If cleanup
is needed (for example weak-event proxies), create a small finalizable sentinel that references
only what must be cleaned, on first need (`WeakEventProxyFinalizer`, #41186).

## 8. No per-call closures, boxed enumerators or iterators on frequent paths

Visual-state changes, style apply, parent changes, binding-context propagation and property-set
paths run per element and repeat after startup.

- A lambda that captures `this` or a parameter allocates a delegate and a closure on every call.
  Pass state explicitly and use a `static` lambda (`View.CheckPointerOver`, #41163).
- `foreach` over `IList<T>`/`IEnumerable<T>` boxes the enumerator. Use `for` with the indexer,
  or iterate the concrete `List<T>` (style setters and visual-state loops, #41180).
- Replace `yield` iterators on parent walks with a loop (`FindMauiContext`, #41180).
- Don't return arrays from helpers just to read values (`ShellAppearance.Ingest`, #41186).
- Don't apply a value twice through re-entrancy: `AppThemeBinding.Apply(fromTarget: true)` had
  nothing to push back but reapplied itself (#41152).
- Size caches for what is actually used: `PropertyChangeEventArgsCache` preallocated 2,048
  buckets for a few entries (#41186).

## 9. Don't build what isn't visible yet

Content that isn't shown (a closed Shell flyout, an inactive placeholder) shouldn't get handlers
and platform views at startup. Building the flyout on first open saved about 840 KB allocated
and 420 KB retained (#41153). Note the trade-off: the first open does that work later.

## Guard the fix

Add a focused unit test that fails without the fix: assert allocated bytes with
`GC.GetAllocatedBytesForCurrentThread()` around a warmed-up, repeated operation, or assert that
the lazy object wasn't created. See
[`docs/design/MeasuringAllocations.md`](../../docs/design/MeasuringAllocations.md#regression-guards-allocation-count-unit-tests).
Lazy creation must keep behavior: test that the feature still works when it is first used
after the element is already attached.
