---
applyTo:
  - "src/Core/src/Layouts/**"
  - "src/Core/src/Platform/**"
  - "src/Controls/src/Core/Handlers/Items/**"
  - "src/Controls/src/Core/Handlers/Items2/**"
  - "src/Controls/src/Core/ScrollView/**"
  - "src/Graphics/src/Graphics/Platforms/**"
  - "src/Graphics/src/Graphics/PathF*.cs"
---
# Performance-Critical Path Rules

> **Scope rationale**: globs target the actual hot paths — layout measure/arrange,
> platform scroll/touch callbacks, CollectionView/CarouselView (Items + Items2)
> recycling, ScrollView, and Graphics drawing and path geometry. The full handler tree is intentionally NOT included;
> most handlers (Button, DatePicker, CheckBox, …) are not hot paths and don't need
> these constraints. If you're working on a handler that IS allocation-sensitive
> (image decoding, animation tick, etc.), apply these rules anyway.

## Hot Paths in MAUI
Measure/arrange cycles, scrolling callbacks, binding propagation, and property change notifications are called at high frequency. All rules below apply to code on these paths.

Per-element code in `src/Controls/src/Core` (BindableObject, Element, styles, visual states)
has its own rules in [`controls-core-performance.instructions.md`](controls-core-performance.instructions.md),
Android peers and JNI in [`android.instructions.md`](android.instructions.md#java-peers-and-jni-cost).
For measuring and for allocation regression tests, see
[`docs/design/MeasuringAllocations.md`](../../docs/design/MeasuringAllocations.md).

## Allocation Avoidance
- No LINQ methods (`.Where`, `.Select`, `.FirstOrDefault`, `.ToList`) — use indexed `for` loops
- No closures or lambdas that capture variables — these allocate a compiler-generated class per invocation. Pass state explicitly and mark the lambda `static`
- Property getters read on every measure, map or draw must not create objects. Cache the result until its input changes
- Reuse scratch objects per draw or layout (rects, paths, paints, matrices); share immutable defaults across instances instead of creating them per canvas or view (#41182)
- Prefer an exact, allocation-free computation to an iterative approximation that builds temporary data. `PathF` bounds flattened arcs into up to 1,024 points and copied them three times per call; analytic extrema need no allocation (#41154)
- No string concatenation or interpolation — use `StringBuilder` or pre-allocated strings if logging is required
- Prefer `Count` + indexer over `IEnumerable` iteration to avoid enumerator allocation

## Caching and Invalidation
- Cache results of expensive computations called multiple times per layout pass
- Invalidate caches when inputs change — stale caches cause incorrect layout
- Skip redundant work: if a property's new value equals the old value, do not trigger layout invalidation or re-render

## Collection Iteration
- When the source implements `IList` or `IReadOnlyList`, use `for (int i = 0; i < list.Count; i++)` instead of `foreach`
- `ObservableCollection` change handlers should process only the affected range, not re-enumerate the entire collection

## Guarding a Fix
- When you remove an allocation from a hot path, add a unit test that asserts `GC.GetAllocatedBytesForCurrentThread()` doesn't grow across a warmed-up, repeated call (for example `PathBoundsTests`, `PropertyMapperExtensionTests`). It must fail without the fix
