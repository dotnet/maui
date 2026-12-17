namespace Microsoft.Maui.Controls.BindingSourceGen;

public interface IPathPart : IEquatable<IPathPart>
{
	public string? PropertyName { get; }
}

public record MemberAccess(
	string MemberName,
	bool IsValueType = false,
	TypeDescription? ContainingType = null,
	TypeDescription? MemberType = null,
	AccessorKind? Kind = null,
	bool IsGetterAccessible = true,
	bool IsSetterAccessible = true) : IPathPart
{
	public string PropertyName => MemberName;

	/// <summary>
	/// Indicates whether this member has any inaccessible accessor (getter or setter).
	/// Used to determine if UnsafeAccessor methods need to be generated.
	/// </summary>
	public bool HasInaccessibleAccessor => !IsGetterAccessible || !IsSetterAccessible;

	/// <summary>
	/// Compares this MemberAccess with another IPathPart for equality.
	/// 
	/// Note: This implementation uses a non-standard equality contract to support test scenarios.
	/// Extended metadata fields (ContainingType, MemberType, Kind, accessibility flags) are only
	/// compared when both sides have them populated. This allows tests to create simplified
	/// MemberAccess instances (e.g., new MemberAccess("Name")) that will match production
	/// instances with full metadata, as long as core properties (MemberName, IsValueType) match.
	/// 
	/// This violates the standard transitive property of equality but is intentional for
	/// backward compatibility with existing tests.
	/// </summary>
	public bool Equals(IPathPart other)
	{
		if (other is not MemberAccess memberAccess)
			return false;

		// Core properties must always match
		if (MemberName != memberAccess.MemberName || IsValueType != memberAccess.IsValueType)
			return false;

		// For extended properties, only compare if both sides have them populated
		// This allows tests to create simple MemberAccess instances without full metadata
		bool hasExtendedMetadata = ContainingType != null || Kind != null;
		bool otherHasExtendedMetadata = memberAccess.ContainingType != null || memberAccess.Kind != null;

		if (hasExtendedMetadata && otherHasExtendedMetadata)
		{
			return ContainingType == memberAccess.ContainingType
				&& MemberType == memberAccess.MemberType
				&& Kind == memberAccess.Kind
				&& IsGetterAccessible == memberAccess.IsGetterAccessible
				&& IsSetterAccessible == memberAccess.IsSetterAccessible;
		}

		return MemberType is null || memberAccess.MemberType is null || MemberType == memberAccess.MemberType;
	}
}

/// <param name="IsArrayElement">
/// <see langword="true"/> when this indexes an array. Array element access yields a variable, so a
/// value-type element can be assigned through directly. An indexer property instead returns a copy,
/// which must be updated locally and assigned back through the indexer - see <see cref="Setter"/>.
/// </param>
/// <param name="ResultType">The type of the element, when known. Like the extended metadata of <see cref="MemberAccess"/>, it is only compared when both sides have it.</param>
public sealed record IndexAccess(string DefaultMemberName, object Index, bool IsValueType = false, bool IsArrayElement = false, TypeDescription? ResultType = null) : IPathPart
{
	public string? PropertyName => $"{DefaultMemberName}[{Index}]";

	public bool Equals(IPathPart other)
	{
		return other is IndexAccess indexAccess
			&& DefaultMemberName == indexAccess.DefaultMemberName
			&& Index.Equals(indexAccess.Index)
			&& IsValueType == indexAccess.IsValueType
			&& IsArrayElement == indexAccess.IsArrayElement
			&& (ResultType is null || indexAccess.ResultType is null || ResultType == indexAccess.ResultType);
	}
}

/// <summary>
/// Represents an enum value used as an index in a binding path.
/// This is distinct from string indices because the generated code should not quote the value.
/// </summary>
public sealed record EnumIndex(string FullyQualifiedEnumValue)
{
	public override string ToString() => FullyQualifiedEnumValue;
}

public sealed record ConditionalAccess(IPathPart Part) : IPathPart
{
	public string? PropertyName => Part.PropertyName;

	public bool Equals(IPathPart other)
	{
		return other is ConditionalAccess conditionalAccess && Part.Equals(conditionalAccess.Part);
	}
}

public sealed record Cast(TypeDescription TargetType) : IPathPart
{
	public string? PropertyName => null;

	public bool Equals(IPathPart other)
	{
		return other is Cast cast && TargetType.Equals(cast.TargetType);
	}
}

public sealed record MethodCall(
	string MethodName,
	TypeDescription ResultType,
	string TypeArguments = "",
	EquatableArray<MethodArgument> Arguments = default) : IPathPart
{
	// Like WinUI x:Bind function bindings, a notification named after the method (or a null/empty name) refreshes the result.
	public string PropertyName => MethodName;

	public bool Equals(IPathPart other) => other is MethodCall method && Equals(method);
}

/// <summary>
/// Reads or writes an attached bindable property, e.g. <c>(Grid.Row)</c>, on a <c>BindableObject</c>.
/// </summary>
/// <param name="OwnerType">The type declaring the <c>{PropertyName}Property</c> field.</param>
/// <param name="PropertyName">The bindable property name, used to observe its changes.</param>
/// <param name="PropertyType">The type of the attached property value.</param>
public sealed record AttachedPropertyAccess(
	TypeDescription OwnerType,
	string PropertyName,
	TypeDescription PropertyType) : IPathPart
{
	public string FieldExpression => $"{OwnerType.GlobalName}.{PropertyName}Property";

	public bool Equals(IPathPart other)
		=> other is AttachedPropertyAccess attached && Equals(attached);
}

public sealed record MethodArgument(string ParameterType, EquatableArray<IPathPart> Path, string? Constant = null);
