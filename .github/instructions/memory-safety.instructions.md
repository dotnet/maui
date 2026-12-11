---
description: "Rules for unsafe code, interop and the updated C# memory-safety rules"
applyTo:
  - "**/*.cs"
  - "**/*.csproj"
  - "Directory.Build.props"
  - "Directory.Build.targets"
---

# Memory safety and `unsafe` code

MAUI is adopting the [updated C# memory-safety rules](https://devblogs.microsoft.com/dotnet/improving-csharp-memory-safety/).
Set `MemorySafetyRulesVersion=2` to opt in. An `unsafe` member declares caller obligations;
its body still needs an explicit unsafe context.

## Do not regress

- Preserve the opt-in and compiler feature; don't lower `LangVersion` or suppress diagnostics to
  make builds pass.
- New repository-built C# projects should opt in; set `AllowUnsafeBlocks` only when needed.
- Current opt-outs: Windows TFMs (CsWinRT, `Directory.Build.targets`), Core iOS/MacCatalyst. Code there must build under both rule sets.
- Prefer safe APIs and helpers (`Span<T>`, safe `MemoryMarshal` overloads, `SafeHandle`). Interop
  annotations alone don't prove safety; measure unsafe optimizations.

## Writing unsafe code

- Keep contexts minimal: prefer `unsafe (expression)` for one value; use a narrow `unsafe { }` for
  void calls or shared pointer/pinning lifetimes. Mark members `unsafe` only for caller obligations.
- Add a nearby `// SAFETY:` comment for each context, explaining relevant bounds, initialization,
  lifetime, pinning, ownership, native guarantees, or checked invariants.
- Classify changed `extern` (including `[UnsafeAccessor]`) and `[LibraryImport]` declarations
  `safe` or `unsafe`. Use `safe` only when native behavior and marshalling leave no caller obligations;
  otherwise use `unsafe` and document them in `/// <safety>`. Null/length checks alone don't validate
  arbitrary pointers; don't hide obligations behind safe wrappers.
- Don't import C functions on Microsoft's banned list (`strcpy`, `memcpy`, `CopyMemory`, `lstrlen`,
  `wsprintf` and so on) with `[DllImport]` or `[LibraryImport]`. `eng/BannedCApis.txt` has the list, and the
  Pack stage fails when a package ships such an import (`eng/scripts/Assert-NoBannedPInvokes.ps1`). Use a
  managed alternative.
- Source generators must preserve annotations/comments, respect consumer language and feature settings,
  and test both opted-in and opted-out consumers.

## Validation and review

- Build every affected TFM; `netstandard` alone may miss modern reference-assembly differences.
  Report platform/TFM gaps and validate them in CI.
- Preserve the satellite-resource exception in `_MauiDisableMemorySafetyRulesForSatellites` and
  `_MauiRestoreMemorySafetyRulesAfterSatellites`.
- Review unsafe scopes, `SAFETY` rationale, interop contracts, and opt-outs or suppressions.
