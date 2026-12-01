---
applyTo:
  - "**/*.cs"
  - "**/*.csproj"
  - "**/*.props"
  - "**/*.targets"
---
# Memory Safety and Native Interop

Apply when changing raw-memory operations, native interop, layout, generated
interop, or memory-safety compiler settings; not to unrelated managed code.

## Preserve the safety model

- Prefer safe managed APIs over unnecessary pointers, `Marshal`, or `Unsafe`
  operations. Do not introduce raw-memory operations merely to avoid diagnostics.
- Read the selected branch's `global.json` and effective project settings.
  Adoption is project-scoped, not assumed repository-wide. Where the
  `MauiUpdatedMemorySafetyRules` switch exists, use its existing wiring rather
  than duplicating it; preserve other compiler `Features` when updating settings.
- Never disable updated memory-safety rules, suppress diagnostics/analyzers,
  broaden unsafe contexts, or enable unsafe repository-wide just to make a build
  pass. Do not change supported TFMs or public contracts merely to satisfy the
  compiler.
- Under the updated rules, an `unsafe` member modifier publishes a caller
  obligation; it does **not** make the body an unsafe context. Discharge
  obligations inside a safe boundary, or explicitly propagate and document
  residual obligations. Do not hide them in generated code or delegate conversion.

## Keep boundaries narrow and justified

- Prefer `unsafe(expression)` around only the operation requiring it, including
  return values and initializers, when supported by the selected compiler.
  Retain a minimal `unsafe { ... }` block for statement syntax or shared lifetimes;
  the current compiler rejects standalone `unsafe(VoidCall());` statements.
  Do not invent dummy return values or helpers solely to avoid such a block.
- Document real residual caller obligations with `/// <safety>`. At each boundary,
  add an adjacent `// SAFETY:` comment explaining the concrete guards, ownership,
  bounds, or lifetime invariant that discharges those obligations. "This is safe"
  or "required by the compiler" is not a justification.
- Explicitly classify native declarations (`extern`, including generated interop
  declarations such as `LibraryImport` partial methods) as `safe` or `unsafe`
  under the updated rules. `safe` is an attestation requiring review, not a way
  to silence an error: scalar-only or `IntPtr`/`nint` signatures do not prove
  safety. Check calling conventions, marshalling, ABI, and native contracts.
- Before attesting fields in explicit-layout, packed, or explicitly sized types
  as `safe`, verify offsets, sizes, alignment, and overlap, especially any
  managed references. Do not mechanically annotate every field.

## Audit ownership and lifetimes

- Trace pointers, buffers, and handles from creation through every use and
  release. Verify initialization, bounds, byte-versus-element counts, checked
  size/offset arithmetic, and layout/ABI on each affected platform.
- Prefer `SafeHandle` where applicable; pair allocations and ownership transfers
  with exception-safe cleanup. Prevent double-free and use-after-dispose, including
  early returns and failures between allocations.
- Distinguish synchronous borrowing from native retention. Keep pinned memory,
  handles, callbacks, delegates, and their owners valid/rooted for the **actual**
  native lifetime, including cancellation and teardown. A local variable or
  `GC.KeepAlive` at registration does not root a retained callback until completion.

## Validate the actual boundary

- Build affected TFMs with the selected SDK and enabled safety rules when
  available. Legacy references can lack newer BCL `RequiresUnsafe` annotations:
  a clean `netstandard2.0` build does not prove `Marshal.StructureToPtr` or
  `Marshal.FreeHGlobal` safe. Review their contracts even without diagnostics;
  do not retarget supported projects just for the audit.
- A base .NET TFM build on macOS does not validate Android, iOS, MacCatalyst, or
  Windows conditional code. Use CI for unavailable native toolchains and report
  exact commands, TFMs, and coverage gaps; do not claim unrun builds passed.
  Source scans supplement, not replace, compiler and native-lifetime reasoning.
- Follow repository test conventions and target actual boundary behavior:
  invalid lengths, ownership transfer, failure cleanup, or callback teardown as
  applicable. A passing build or test is not by itself a memory-safety proof.

## References

- [Current C# unsafe-evolution proposal](https://github.com/dotnet/csharplang/blob/main/proposals/unsafe-evolution.md)
  (including `unsafe(expression)`; verify support in the selected compiler).
- [Improving C# Memory Safety](https://devblogs.microsoft.com/dotnet/improving-csharp-memory-safety/)
  explains the model; its block-only examples are not the complete current syntax.
