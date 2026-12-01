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
		messageFormat: "The path contains a member that requires an unsafe context because it or one of its accessors is marked unsafe. Generated bindings cannot preserve that obligation. Use a member that does not require an unsafe context, use a string-based Binding, or call SetBindingUnsafe inside an unsafe block to accept the obligation.",
		category: "Usage",
		defaultSeverity: DiagnosticSeverity.Error,
		isEnabledByDefault: true);

	static readonly DiagnosticDescriptor SetBindingUnsafeRequiresUnsafeContextDescriptor = new(
		id: "BSG0013",
		title: "SetBindingUnsafe must be called in an unsafe block",
		messageFormat: "With the updated memory safety rules, SetBindingUnsafe must be called inside an unsafe block. The binding may access members that require an unsafe context whenever it reads or writes the source, so the caller must accept their obligations where the binding is created.",
		category: "Usage",
		defaultSeverity: DiagnosticSeverity.Error,
		isEnabledByDefault: true);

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

	public static DiagnosticInfo SetBindingUnsafeRequiresUnsafeContext(Location location)
		=> new DiagnosticInfo(SetBindingUnsafeRequiresUnsafeContextDescriptor, location);
}
