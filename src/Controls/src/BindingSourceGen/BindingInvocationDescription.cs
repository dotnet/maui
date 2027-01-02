using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Microsoft.Maui.Controls.BindingSourceGen;

public sealed record BindingInvocationDescription(
	InterceptableLocationRecord? InterceptableLocation,
	SimpleLocation? SimpleLocation,
	TypeDescription SourceType,
	TypeDescription PropertyType,
	EquatableArray<IPathPart> Path,
	SetterOptions SetterOptions,
	bool NullableContextEnabled,
	InterceptedMethodType MethodType,
	bool IsPublic = true,
	bool RequiresAllUnsafeGetters = false,
	UnsafeAccessorDeclarationMode UnsafeAccessorMode = UnsafeAccessorDeclarationMode.Legacy,
	bool AcceptsUnsafeContextObligations = false,
	bool HasBindBack = false,
	TargetTypedBindingDescription? TargetTypedBinding = null,
	bool HasReadOnlySetterMarker = false,
	bool GetterIsParameterMemberChain = false)
{
	internal TypeDescription? GetterConversionSourceType { get; init; }

	/// <summary>The slim binding that a <c>SetBinding</c> call creates instead of a <c>TypedBinding</c>.</summary>
	internal SlimBindingDescription? SlimBinding { get; init; }

	internal bool CanEmitOptionalUnsafeAccessors { get; init; } = true;

	/// <summary>
	/// The trimming and AOT requirement attributes that the generated binding method declares, because its getter reads
	/// members that have them.
	/// </summary>
	public EquatableArray<string> Requirements { get; init; } = new([]);

	public TypeDescription? AsyncResultType { get; init; }
	public string? AsyncExpression { get; init; }
	public string AsyncContextParameterName { get; init; } = AsyncBindingExpression.ContextParameterName;
	public string GetterParameterName { get; init; } = "source";
	public string CancellationTokenParameterName { get; init; } = "__mauiCancellationToken";
	public bool GetterHasCancellationToken { get; init; }
	public bool GetterIsAsync { get; init; }
	public string? BindBackDelegateType { get; init; }
	public TypeDescription? GetterReturnType { get; init; }
	public bool BindBackHasCancellationToken { get; init; }
	public bool BindBackReturnsTask { get; init; }
}

/// <summary>
/// How generated <c>UnsafeAccessor</c> extern methods are declared.
/// </summary>
public enum UnsafeAccessorDeclarationMode
{
	/// <summary>
	/// Unmarked <c>extern</c> methods, for compilations that use the legacy memory safety rules.
	/// </summary>
	Legacy,

	/// <summary>
	/// <c>safe extern</c> methods, for compilations that use the updated memory safety rules and allow unsafe code.
	/// </summary>
	Safe,

	/// <summary>
	/// <c>unsafe extern</c> methods, for bindings whose getter lambda wraps members that require an unsafe context in
	/// <c>unsafe(...)</c> expressions, in compilations that use the updated memory safety rules. The generated binding
	/// method body is an <c>unsafe</c> block.
	/// </summary>
	Unsafe,
}

public sealed record InterceptableLocationRecord(int Version, string Data);

public sealed record SourceCodeLocation(string FilePath, TextSpan TextSpan, LinePositionSpan LineSpan)
{
	public static SourceCodeLocation? CreateFrom(Location location)
		=> location.SourceTree is null
			? null
			: new SourceCodeLocation(location.SourceTree.FilePath, location.SourceSpan, location.GetLineSpan().Span);

	public Location ToLocation()
	{
		return Location.Create(FilePath, TextSpan, LineSpan);
	}

	public SimpleLocation ToSimpleLocation()
	{
		return new SimpleLocation(FilePath, LineSpan.Start.Line + 1, LineSpan.Start.Character + 1);
	}
}

public sealed record SimpleLocation(string FilePath, int Line, int Column);

public sealed record TypeDescription(
	string GlobalName,
	bool IsValueType = false,
	bool IsNullable = false,
	bool IsGenericParameter = false)
{
	/// <summary>
	/// Overrides <see cref="MayNotifyPropertyChanged"/> when the type analysis disagrees with the default.
	/// </summary>
	public bool? NotifiesPropertyChanged { get; init; }

	internal bool IsReflectionType { get; init; }

	/// <summary>
	/// Whether an object of this type may implement <c>INotifyPropertyChanged</c> at runtime.
	/// By default, reference types other than <see cref="string"/> may notify and value types don't.
	/// </summary>
	public bool MayNotifyPropertyChanged => NotifiesPropertyChanged ?? (!IsValueType && GlobalName != "string");

	public override string ToString()
		=> IsNullable
			? $"{GlobalName}?"
			: GlobalName;
}

public enum InterceptedMethodType
{
	SetBinding,
	Create
}

[Flags]
public enum BindingPropertyFlags
{
	None = 0,
	Mode = 1 << 0,
	Converter = 1 << 1,
	ConverterParameter = 1 << 2,
	StringFormat = 1 << 3,
	Source = 1 << 4,
	FallbackValue = 1 << 5,
	TargetNullValue = 1 << 6,
	All = Mode | Converter | ConverterParameter | StringFormat | Source | FallbackValue | TargetNullValue
}

public sealed record SetterOptions(bool IsWritable, bool AcceptsNullValue = false);
