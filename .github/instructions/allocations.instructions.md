---
description: "Allocation patterns to avoid in MAUI product code"
applyTo:
  - "src/Core/src/**/*.cs"
  - "src/Core/maps/src/**/*.cs"
  - "src/Controls/src/**/*.cs"
  - "src/Controls/Maps/src/**/*.cs"
  - "src/Controls/Foldable/src/**/*.cs"
  - "src/Graphics/src/**/*.cs"
  - "src/Essentials/src/**/*.cs"
  - "src/BlazorWebView/src/**/*.cs"
---

# Allocation-conscious framework code

Framework code runs per element, binding or layout pass; one stray object multiplies by hundreds:

- **Pay on use.** Create rare per-element state on first write (`??=`), not in constructors, parent
  changes or handler attach. Skip unreceived notifications.
  Declare `BindableProperty` defaults; don't set them.
- **Getters must not allocate.** Return cached or Core values, not a new `Brush`, `Shape`, `Element` or
  Java peer per read (`IView.Background`).
- **No hidden allocations:** capturing lambdas, method-group delegates per `+=`/`-=` (cache them),
  boxed structs or `IEnumerable<T>` enumerators, LINQ, `Substring`/`Split` in parsers (use spans),
  repeated reflection lookups.
- **Share transient state.** Use a `[ThreadStatic]` stack or `ArrayPool` buffer, not a field or array
  per object.
- **Scale linearly.** Many subscribers to one object must not copy invocation lists or rescan
  ancestors.
- **Reuse generic instantiations.** Each new value-type instantiation adds Native AOT code; prefer
  existing ones like `Dictionary<string, object>`.

Guard fixes with a test failing without them. Area rules: [`controls-core-performance`](controls-core-performance.instructions.md),
[`performance-hotpaths`](performance-hotpaths.instructions.md), [`android`](android.instructions.md#java-peers-and-jni-cost),
[`sourcegen-performance`](sourcegen-performance.instructions.md).
