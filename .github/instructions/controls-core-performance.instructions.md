---
description: "Allocation rules for per-element code in Controls: BindableObject, Element, styles, visual states, resources and gestures"
applyTo:
  - "src/Controls/src/Core/**"
---

# Per-element cost in Controls

Pages and list items create hundreds of elements, so one extra object per element costs hundreds
of KB. In the `--sample-content` app, about 40% of a `Label`'s retained size was unused
bookkeeping.
Layout and scrolling also follow [`performance-hotpaths.instructions.md`](performance-hotpaths.instructions.md);
for measuring, see [`docs/design/MeasuringAllocations.md`](../../docs/design/MeasuringAllocations.md).

## 1. Create rarely used per-element state on first use

Constructors, `OnParentSet` and handler attach must not allocate for features most elements
don't use: gesture managers, visual-state lists, merged styles, behavior/trigger collections,
child lists, name scopes, navigation proxies, listener lists. Use a nullable field with `??=` on
first write. Read-only paths may return a shared empty instance; getters callers can mutate
(`Triggers`, `Behaviors`) still create a per-owner instance. Internal code checks the field, not
the lazy public getter. Don't use `Lazy<T>` per instance (a `Lazy<T>`, a `Func<T>` and a helper, even
unread).

```csharp
// Don't: the getter creates two AttachedCollections per applied style
foreach (var behavior in Behaviors) ...
// Do (#41166)
(_behaviors as AttachedCollection<Behavior>)?.AttachTo(bindable);
```

Examples: `GestureManager` on the first recognizer (#41181); `VisualStateGroupList` lists and
`MergedStyle` (#41162); leaf `EmptyChildren` and `NameScope` dictionaries (#41188).

## 2. BindableProperty reads and writes can allocate

- `GetValue` on a property with a `defaultValueCreator` creates and keeps the default. To ask
  "is there one?", check `GetContext(property)` or `IsSet`, not `GetValue`/`GetVisualStateGroups`
  (`HasVisualState`, #41162).
- `SetValue` creates a context (and, today, the creator's default) even for the default value.
  Declare defaults on the property; don't write them in constructors or on every parent change
  (`IsEnabled`/`InputTransparent` refresh and lazy `Navigation`, #41200; shape `Aspect`, #41205).
- Back per-layout bookkeeping (`X`/`Y`/`Width`/`Height`) with a field, not stored values
  (#41200, [`TypedBindableProperties.md`](../../docs/design/TypedBindableProperties.md)).
- Prefer a `null` default with a shared immutable fallback over a creator that builds an
  `Element` (Border's default stroke `Rectangle`, #41183, #41205).

## 3. Don't use an Element where a small object will do

An `Element` costs 1.5–3 KB.

- No `Element` per element as a helper or listener. Replacing `AppThemeBinding`'s per-property
  `Element` proxy with a resources-changed callback cut 1.7 KB to 0.3 KB per themed property
  (#41152).
- Interface members handlers read on every map (`IView.Background`,
  `IIndicatorView.IndicatorsShape`, `IBorderStroke.Shape`) must not create a `Brush`, `Shape` or
  other `Element` per read. Return the Core type, or cache until the input changes.

```csharp
// Don't: an Element per read, converted to a SolidPaint and dropped
return new SolidColorBrush(BackgroundColor);
// Do (#41165)
return new SolidPaint(backgroundColor);
```

## 4. Don't build notifications nobody receives

Check for a consumer before allocating event args, key arrays or key sets:
`ResourceDictionary.OnValueChanged` on `Add` (#41188); the merged ancestor key set on
`SetParent`, now replaced by checking each element's own dynamic-resource keys (#41184);
`ParentChangingEventArgs` with no handler or override, pinned by a test (#41180). Don't force
lazy app-wide state from per-element paths: reading `Application.SystemResources` created the
`Device.Styles` dictionary and made Android JNI calls at startup (#41184).

## 5. Many subscribers on one shared object must scale linearly

Field-like events copy the invocation list on each `+=`/`-=`. When every list item subscribes to
the same ancestor (`ParentSet`, `BindingContextChanged`, `PropertyChanged`), building and clearing
is O(n²): 4,000 RelativeSource items allocated 335 MB to build and 435 MB to clear (#41188).
Stop walking ancestors at the first match, and use a store that doesn't copy per subscription
(`ScalableEventHandler<T>`, #41188: O(1) append, allocation-free removal) for events with many
subscribers.

## 6. Track targets once, without a weak reference or box per target

- Don't add a `WeakReference` per target (a GC handle with a finalizer) when a
  `ConditionalWeakTable` already tracks it, and don't box struct values. Merge parallel tables
  into one with a small class value (`Style`, #41166).
- `WeakEventManager` reflects per subscription and allocates a dictionary, list and array. An
  owner listening to its own child calls the owner directly (Grid definitions, #41186).
- Release transient bookkeeping when done, e.g. after a nested set unwinds (#41163).

## 7. No finalizers on element, brush or geometry types

A finalizer keeps the object graph alive for an extra GC; after navigation, whole pages waited
on `~VisualElement`. For needed cleanup (weak-event proxies), create a small finalizable
sentinel on first need that references only what must be cleaned (`WeakEventProxyFinalizer`,
#41186).

## 8. No per-call garbage on frequent paths

- Capturing lambdas allocate per call; pass state and use a `static` lambda
  (`View.CheckPointerOver`, #41163).
- `foreach` over `IList<T>`/`IEnumerable<T>` boxes the enumerator; use `for` or the concrete
  `List<T>` (#41180). Replace `yield` parent walks with loops (`FindMauiContext`, #41180).
- Don't return arrays just to read values (`ShellAppearance.Ingest`, #41186).
- Don't reapply through re-entrancy (`AppThemeBinding.Apply(fromTarget: true)`, #41152).
- Size caches for actual use (`PropertyChangeEventArgsCache` preallocated 2,048 buckets, #41186).

## 9. Don't build what isn't visible

Hidden content (a closed Shell flyout) shouldn't get handlers at startup. Building the flyout on
first open saved about 840 KB allocated and 420 KB retained, for a slower first open (#41153).

## 10. Incremental updates must survive re-entrant notifications

Collection-changed args describe the collection when the event was raised. If a handler changes
the collection again, the outer args reach later handlers after the nested change, and applying
their deltas double-counts: a nested Reset followed by the stale outer Add counted 5 items
instead of 4 (#41547). For sources that don't expose a count, apply a delta only when it can't
change the result (`Move`, or a `Replace` with as many new items as old ones) and recount
otherwise (IndicatorView, #41611). Test nested changes from a handler.

## 11. Narrowing a snapshot must keep its semantics

A snapshot taken before callbacks run fixes which values those callbacks see. Brush attachment
captures resource values before owner callbacks run. Refreshing only the leaf's current keys cut
5k-resource allocations from 452 KB to 1.2 KB, but missed a key that an owner callback registered
during the refresh (rejected; `BrushAttachmentCapturesValuesBeforeOwnerCallbacks`, #41611). Make
the per-descendant work cheaper and keep the snapshot. Turn every "unverified edge case" of a
performance change into a test before shipping it.

## Guard the fix

Add a test that fails without the fix: allocated bytes over a warmed-up, repeated operation, or
the lazy object's absence ([guide](../../docs/design/MeasuringAllocations.md#regression-guards-allocation-count-unit-tests)).
Also test first use on an already attached element.
