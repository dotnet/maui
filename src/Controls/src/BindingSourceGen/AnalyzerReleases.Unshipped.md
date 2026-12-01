; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/master/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
BSG0011 | Usage | Error | Inaccessible member requires unsafe code. Under the updated memory safety rules, a binding to a non-public member needs a generated UnsafeAccessor, which requires AllowUnsafeBlocks. Enable AllowUnsafeBlocks or make the member accessible.
BSG0012 | Usage | Error | Member in path requires an unsafe context. Under the updated memory safety rules, a generated binding cannot preserve the unsafe obligation of a field, property or accessor it uses that is marked unsafe. Use a member that does not require an unsafe context or a string-based Binding.
