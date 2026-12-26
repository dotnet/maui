; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/master/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
BSG0011 | Usage | Error | Inaccessible member requires unsafe code. Under the updated memory safety rules, a binding to a non-public member needs a generated UnsafeAccessor, which requires AllowUnsafeBlocks. Enable AllowUnsafeBlocks or make the member accessible.
BSG0012 | Usage | Error | Member in path requires an unsafe context. Under the updated memory safety rules, a generated binding cannot preserve the unsafe obligation of a field, property or accessor it uses that is marked unsafe. Use a member that does not require an unsafe context, a string-based Binding, or wrap the member access in an unsafe(...) expression in the getter lambda to accept the obligation for the generated code.
BSG0013 | Usage | Error | A task-returning getter with a value-typed setter requires an explicit async/await lambda.
BSG0014 | Usage | Error | An asynchronous getter references an enclosing type parameter that is not available in the generated binding.
BSG0015 | Usage | Error | An asynchronous getter uses a property, positional, or list pattern whose member reads cannot be observed.
BSG0016 | Usage | Error | The setter of an asynchronous binding cannot accept its awaited value.
BSG0017 | Usage | Error | An asynchronous getter references an enclosing local function that is not available in the generated binding.
