using Microsoft.CodeAnalysis;

namespace Microsoft.Maui.Controls.BindingSourceGen;

public sealed record DiagnosticInfo
{
	public DiagnosticInfo(DiagnosticDescriptor descriptor, Location? location)
	{
		Descriptor = descriptor;
		Location = location is not null ? SourceCodeLocation.CreateFrom(location) : null;
	}

	public DiagnosticDescriptor Descriptor { get; }
	public SourceCodeLocation? Location { get; }
}

internal static class DiagnosticsFactory
{
	static readonly DiagnosticDescriptor UnableToResolvePathDescriptor = new(
		id: "BSG0001",
		title: "Invalid getter method",
		messageFormat: "The getter expression is not valid. The expression can only consist of property access, index access, and type casts.",
		category: "Usage",
		defaultSeverity: DiagnosticSeverity.Error,
		isEnabledByDefault: true);

	static readonly DiagnosticDescriptor GetterIsNotLambdaDescriptor = new(
		id: "BSG0002",
		title: "Getter method is not a lambda",
		messageFormat: "The getter must be a lambda expression",
		category: "Usage",
		defaultSeverity: DiagnosticSeverity.Error,
		isEnabledByDefault: true);

	static readonly DiagnosticDescriptor GetterLambdaBodyIsNotExpressionDescriptor = new(
		id: "BSG0003",
		title: "Getter method body is not an expression",
		messageFormat: "The getter lambda's body must be an expression",
		category: "Usage",
		defaultSeverity: DiagnosticSeverity.Error,
		isEnabledByDefault: true);

	static readonly DiagnosticDescriptor SuboptimalSetBindingOverloadDescriptor = new(
		id: "BSG0004",
		title: "Using SetBinding with a string path",
		messageFormat: "Consider using SetBinding<TSource, TProperty> with a lambda expression for improved performance",
		category: "Usage",
		defaultSeverity: DiagnosticSeverity.Hidden,
		isEnabledByDefault: false);

	static readonly DiagnosticDescriptor LambdaParameterCannotBeResolvedDescriptor = new(
		id: "BSG0005",
		title: "Lambda parameter cannot be resolved",
		messageFormat: "The lambda parameter cannot be resolved. Make sure that it is not source generated.",
		category: "Usage",
		defaultSeverity: DiagnosticSeverity.Error,
		isEnabledByDefault: true);

	static readonly DiagnosticDescriptor LambdaResultCannotBeResolvedDescriptor = new(
		id: "BSG0006",
		title: "Lambda result type cannot be resolved",
		messageFormat: "The lambda result type cannot be resolved. Make sure that source generated fields / properties are not used in the path.",
		category: "Usage",
		defaultSeverity: DiagnosticSeverity.Error,
		isEnabledByDefault: true);

	static readonly DiagnosticDescriptor UnaccessibleTypeUsedAsLambdaParameterDescriptor = new(
		id: "BSG0007",
		title: "Unaccessible type used as lambda parameter",
		messageFormat: "The lambda parameter type has to be declared as public, internal or protected internal",
		category: "Usage",
		defaultSeverity: DiagnosticSeverity.Error,
		isEnabledByDefault: true);

	static readonly DiagnosticDescriptor UnaccessibleFieldInPathDescriptor = new(
		id: "BSG0008",
		title: "Unaccessible field in path",
		messageFormat: "The path can contain only public, internal and protected internal fields",
		category: "Usage",
		defaultSeverity: DiagnosticSeverity.Error,
		isEnabledByDefault: true);

	static readonly DiagnosticDescriptor UnaccessiblePropertyInPathDescriptor = new(
		id: "BSG0009",
		title: "Unaccessible property in path",
		messageFormat: "The path can contain only public, internal and protected internal properties",
		category: "Usage",
		defaultSeverity: DiagnosticSeverity.Error,
		isEnabledByDefault: true);

	static readonly DiagnosticDescriptor LambdaIsNotStaticDescriptor = new(
		id: "BSG0010",
		title: "Lambda is not static",
		messageFormat: "The lambda must be static",
		category: "Usage",
		defaultSeverity: DiagnosticSeverity.Error,
		isEnabledByDefault: true);

	static readonly DiagnosticDescriptor UnsafeAccessorsRequireUnsafeCodeDescriptor = new(
		id: "BSG0011",
		title: "Inaccessible member requires unsafe code",
		messageFormat: "The binding accesses an inaccessible member through an UnsafeAccessor method. With the updated memory safety rules, this requires AllowUnsafeBlocks to be enabled. Enable AllowUnsafeBlocks or make the member accessible.",
		category: "Usage",
		defaultSeverity: DiagnosticSeverity.Error,
		isEnabledByDefault: true);

	static readonly DiagnosticDescriptor MemberRequiresUnsafeContextDescriptor = new(
		id: "BSG0012",
		title: "Member in path requires an unsafe context",
		messageFormat: "The binding accesses a member that requires an unsafe context. Generated bindings cannot preserve that obligation. Use a member that does not require an unsafe context, use a string-based Binding, or wrap the member access in an unsafe(...) expression in the getter lambda to accept the obligation for the generated code.",
		category: "Usage",
		defaultSeverity: DiagnosticSeverity.Error,
		isEnabledByDefault: true);

	static readonly DiagnosticDescriptor AsyncGetterRequiresAwaitDescriptor = new(
		id: "BSG0013",
		title: "Asynchronous getter requires explicit await",
		messageFormat: "A task-returning getter with a value-typed setter must explicitly await its result. Use an async getter lambda.",
		category: "Usage",
		defaultSeverity: DiagnosticSeverity.Error,
		isEnabledByDefault: true);

	public static DiagnosticInfo AsyncGetterRequiresAwait(Location location)
		=> new DiagnosticInfo(AsyncGetterRequiresAwaitDescriptor, location);

	static readonly DiagnosticDescriptor AsyncGetterUsesUnboundTypeParameterDescriptor = new(
		id: "BSG0014",
		title: "Asynchronous getter uses an enclosing type parameter",
		messageFormat: "This type parameter is not available in the generated binding. Move the generic operation to a member of the binding source or use a concrete type.",
		category: "Usage",
		defaultSeverity: DiagnosticSeverity.Error,
		isEnabledByDefault: true);

	public static DiagnosticInfo AsyncGetterUsesUnboundTypeParameter(Location location)
		=> new DiagnosticInfo(AsyncGetterUsesUnboundTypeParameterDescriptor, location);

	static readonly DiagnosticDescriptor AsyncGetterUsesUnsupportedPatternDescriptor = new(
		id: "BSG0015",
		title: "Asynchronous getter uses an unobservable pattern",
		messageFormat: "Generated asynchronous bindings cannot observe members read by a property, positional, or list pattern. Read the members directly in the binding expression instead.",
		category: "Usage",
		defaultSeverity: DiagnosticSeverity.Error,
		isEnabledByDefault: true);

	public static DiagnosticInfo AsyncGetterUsesUnsupportedPattern(Location location)
		=> new DiagnosticInfo(AsyncGetterUsesUnsupportedPatternDescriptor, location);

	static readonly DiagnosticDescriptor AsyncSetterRequiresAwaitedValueDescriptor = new(
		id: "BSG0016",
		title: "Setter cannot accept the awaited binding value",
		messageFormat: "The setter must accept the awaited result of the async getter, not its task. Remove the explicit task return type from the getter lambda so the binding can infer the result type.",
		category: "Usage",
		defaultSeverity: DiagnosticSeverity.Error,
		isEnabledByDefault: true);

	public static DiagnosticInfo AsyncSetterRequiresAwaitedValue(Location location)
		=> new DiagnosticInfo(AsyncSetterRequiresAwaitedValueDescriptor, location);

	static readonly DiagnosticDescriptor AsyncGetterUsesEnclosingLocalFunctionDescriptor = new(
		id: "BSG0017",
		title: "Asynchronous getter references an enclosing local function",
		messageFormat: "Generated asynchronous bindings cannot call an enclosing local function. Move the function to an accessible static member and call it from the binding expression instead.",
		category: "Usage",
		defaultSeverity: DiagnosticSeverity.Error,
		isEnabledByDefault: true);

	public static DiagnosticInfo AsyncGetterUsesEnclosingLocalFunction(Location location)
		=> new DiagnosticInfo(AsyncGetterUsesEnclosingLocalFunctionDescriptor, location);

	public static DiagnosticInfo UnableToResolvePath(Location location)
		=> new DiagnosticInfo(UnableToResolvePathDescriptor, location);

	public static DiagnosticInfo GetterIsNotLambda(Location location)
		=> new DiagnosticInfo(GetterIsNotLambdaDescriptor, location);

	public static DiagnosticInfo GetterLambdaBodyIsNotExpression(Location location)
		=> new DiagnosticInfo(GetterLambdaBodyIsNotExpressionDescriptor, location);

	public static DiagnosticInfo SuboptimalSetBindingOverload(Location location)
		=> new DiagnosticInfo(SuboptimalSetBindingOverloadDescriptor, location);

	public static DiagnosticInfo LambdaParameterCannotBeResolved(Location location)
		=> new DiagnosticInfo(LambdaParameterCannotBeResolvedDescriptor, location);

	public static DiagnosticInfo LambdaResultCannotBeResolved(Location location)
		=> new DiagnosticInfo(LambdaResultCannotBeResolvedDescriptor, location);

	public static DiagnosticInfo UnaccessibleTypeUsedAsLambdaParameter(Location location)
		=> new DiagnosticInfo(UnaccessibleTypeUsedAsLambdaParameterDescriptor, location);

	public static DiagnosticInfo UnaccessibleFieldInPath(Location location)
		=> new DiagnosticInfo(UnaccessibleFieldInPathDescriptor, location);

	public static DiagnosticInfo UnaccessiblePropertyInPath(Location location)
		=> new DiagnosticInfo(UnaccessiblePropertyInPathDescriptor, location);

	public static DiagnosticInfo LambdaIsNotStatic(Location location)
		=> new DiagnosticInfo(LambdaIsNotStaticDescriptor, location);

	public static DiagnosticInfo UnsafeAccessorsRequireUnsafeCode(Location? location)
		=> new DiagnosticInfo(UnsafeAccessorsRequireUnsafeCodeDescriptor, location);

	public static DiagnosticInfo MemberRequiresUnsafeContext(Location location)
		=> new DiagnosticInfo(MemberRequiresUnsafeContextDescriptor, location);
}
