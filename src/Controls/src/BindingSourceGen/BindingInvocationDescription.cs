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
	TargetConversionDescription? TargetConversion = null,
	bool HasBindBack = false);

/// <summary>
/// How a <c>SetBinding</c> call converts values to the type of its target property, when the property is a static field
/// whose type is known at compile time.
/// </summary>
/// <param name="TargetType">The type of the target property.</param>
/// <param name="ConvertedPropertyType">The type argument of a binding whose getter returns <paramref name="TargetType"/>.</param>
/// <param name="ConvertedBinding">When the binding gets a getter that returns <paramref name="TargetType"/>.</param>
/// <param name="ConvertedGetter">The getter body that converts <c>getter(source)</c>.</param>
/// <param name="WriteBack">Statements of the setter of the converted binding that convert <c>value</c> to <c>__xsgSourceValue</c>, or <see langword="null"/> when the converted binding doesn't update its source.</param>
/// <param name="CheckShouldUseSetter">The mode is only known at runtime: the setter is created when the binding updates its source.</param>
/// <param name="UpdatesSourceWithConversion">The path can be written: the setter assigns <c>__xsgSourceValue</c>, or else throws as the setter of the unconverted binding does.</param>
/// <param name="CheckReturnType">The type of the property is inferred from its accessors: the generated code checks its <c>ReturnType</c>.</param>
/// <param name="Conversion">A lambda that converts the values of a binding that keeps the source type, or <see langword="null"/>.</param>
public sealed record TargetConversionDescription(
	string TargetType,
	string ConvertedPropertyType,
	ConvertedBindingKind ConvertedBinding,
	string? ConvertedGetter,
	string? WriteBack,
	bool CheckShouldUseSetter,
	bool UpdatesSourceWithConversion,
	bool CheckReturnType,
	string? Conversion);

/// <summary>When a <c>SetBinding</c> call creates a binding whose getter returns the type of the target property.</summary>
public enum ConvertedBindingKind
{
	/// <summary>Never: the binding keeps the type of its source.</summary>
	None,

	/// <summary>Always: the conversion back to the source, if any, is generated as well.</summary>
	Always,

	/// <summary>When the binding doesn't update its source, which depends on the default mode of the target property.</summary>
	WhenNotUpdatingSource,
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
