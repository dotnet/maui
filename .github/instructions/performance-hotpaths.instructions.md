---
applyTo:
  - "src/Core/src/Layouts/**"
  - "src/Core/src/Platform/**"
  - "src/Controls/src/Core/Handlers/Items/**"
  - "src/Controls/src/Core/Handlers/Items2/**"
  - "src/Controls/src/Core/ScrollView/**"
  - "src/Graphics/src/Graphics/Platforms/**"
  - "src/Graphics/src/Graphics/PathF*.cs"
  - "src/Graphics/src/Graphics/ArcFlattener.cs"
---
# Performance-Critical Path Rules

> **Scope rationale**: globs target the actual hot paths — layout measure/arrange,
> platform scroll/touch callbacks, CollectionView/CarouselView (Items + Items2)
> recycling, ScrollView, and Graphics drawing and paths. The full handler tree is intentionally NOT included;
> most handlers (Button, DatePicker, CheckBox, …) are not hot paths and don't need
> these constraints. If you're working on a handler that IS allocation-sensitive
> (image decoding, animation tick, etc.), apply these rules anyway.

## Hot Paths in MAUI
Measure/arrange cycles, scrolling callbacks, binding propagation, and property change notifications are called at high frequency. All rules below apply to code on these paths.

See also [`controls-core-performance.instructions.md`](controls-core-performance.instructions.md)
(per-element Controls code), [`android.instructions.md`](android.instructions.md#java-peers-and-jni-cost)
(Java peers) and [`docs/design/MeasuringAllocations.md`](../../docs/design/MeasuringAllocations.md).

## Allocation Avoidance
- No LINQ methods (`.Where`, `.Select`, `.FirstOrDefault`, `.ToList`) — use indexed `for` loops
- No closures or lambdas that capture variables — these allocate a compiler-generated class per invocation. Pass state and use `static` lambdas
- Getters read on every measure, map or draw must not allocate; cache until the input changes
- Reuse scratch rects, paths, paints and matrices; share immutable defaults instead of creating them per canvas or view (#41182)
- Prefer exact, allocation-free math to approximations that build temporary data: `PathF` bounds flattened arcs into up to 1,024 points, copied three times per call (#41154)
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
- After removing an allocation, add a test asserting `GC.GetAllocatedBytesForCurrentThread()` doesn't grow over a warmed-up, repeated call (`PathBoundsTests`, `PropertyMapperExtensionTests`); it must fail without the fix
