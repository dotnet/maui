; Shipped analyzer releases
; https://github.com/dotnet/roslyn-analyzers/blob/master/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

## Release 9.0.0

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
BSG0001 | Usage | Error | Invalid getter method
BSG0002 | Usage | Error | Getter method is not a lambda
BSG0003 | Usage | Error | Getter method body is not an expression
BSG0004 | Usage | Disabled | Using SetBinding with a string path
BSG0005 | Usage | Error | Lambda parameter cannot be resolved
BSG0006 | Usage | Error | Lambda result type cannot be resolved
BSG0007 | Usage | Error | Unaccessible type used as lambda parameter
BSG0008 | Usage | Error | Unaccessible field in path
BSG0009 | Usage | Error | Unaccessible property in path
BSG0010 | Usage | Error | Lambda is not static
