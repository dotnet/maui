using System.Linq;
using Microsoft.CodeAnalysis;

namespace Microsoft.Maui.Controls.BindingSourceGen;

public static class ITypeSymbolExtensions
{
	internal static readonly SymbolDisplayFormat FullyQualifiedNullableFormat =
		SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(
			SymbolDisplayFormat.FullyQualifiedFormat.MiscellaneousOptions
			| SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

	public static bool IsTypeNullable(this ITypeSymbol typeInfo, bool enabledNullable)
	{
		if (!enabledNullable && typeInfo.IsReferenceType)
		{
			return true;
		}

		return typeInfo.IsNullableValueType() || typeInfo.IsNullableReferenceType();
	}

	/// <summary>
	/// Determines whether a value of this type can be <see langword="null"/> at runtime, ignoring
	/// nullable reference type annotations. Reference types can always be null at runtime regardless
	/// of their annotation, so intermediate members of a binding path must use null-conditional
	/// access to remain null-tolerant, matching the behavior of runtime bindings.
	/// </summary>
	public static bool CanBeNullAtRuntime(this ITypeSymbol typeInfo) =>
		typeInfo.IsTypeNullable(enabledNullable: false);

	public static TypeDescription CreateTypeDescription(this ITypeSymbol typeSymbol, bool enabledNullable)
	{
		var isNullable = IsTypeNullable(typeSymbol, enabledNullable);
		var description = new TypeDescription(
			GlobalName: GetGlobalName(typeSymbol, isNullable, typeSymbol.IsValueType),
			IsNullable: isNullable,
			IsGenericParameter: typeSymbol.Kind == SymbolKind.TypeParameter, //TODO: Add support for generic parameters
			IsValueType: typeSymbol.IsValueType)
		{
			IsReflectionType = IsReflectionType(typeSymbol),
		};

		var mayNotify = typeSymbol.MayNotifyPropertyChanged();
		return mayNotify == description.MayNotifyPropertyChanged
			? description
			: description with { NotifiesPropertyChanged = mayNotify };
	}

	static bool IsReflectionType(ITypeSymbol type)
	{
		for (var current = type as INamedTypeSymbol; current is not null; current = current.BaseType)
			if (current.Name == nameof(Type) && current.ContainingNamespace is { Name: "System", ContainingNamespace.IsGlobalNamespace: true })
				return true;

		return false;
	}

	/// <summary>
	/// Determines whether an object of this type may implement <c>INotifyPropertyChanged</c> at runtime.
	/// </summary>
	/// <remarks>
	/// Only types that can't notify in any version of their assembly are excluded: strings, primitives, arrays,
	/// delegates, enums, and the sealed types and value types of the core library. A type declared in the compilation can
	/// get the interface from an IL weaver or another source generator, and a type from another assembly can implement it
	/// in another version of that assembly.
	/// </remarks>
	public static bool MayNotifyPropertyChanged(this ITypeSymbol typeSymbol)
	{
		if (typeSymbol.IsNullableValueType())
			typeSymbol = ((INamedTypeSymbol)typeSymbol).TypeArguments[0];

		switch (typeSymbol.TypeKind)
		{
			case TypeKind.Array:
			case TypeKind.Delegate:
			case TypeKind.Enum:
			case TypeKind.Pointer:
			case TypeKind.FunctionPointer:
				return false;
			case TypeKind.Class:
			case TypeKind.Struct:
				break;
			default:
				return true;
		}

		if (typeSymbol.AllInterfaces.Any(static i => i.Name == "INotifyPropertyChanged" && i.ContainingNamespace.ToDisplayString() == "System.ComponentModel"))
			return true;

		// A subclass can notify.
		if (!typeSymbol.IsValueType && !typeSymbol.IsSealed)
			return !typeSymbol.IsStatic;

		if (typeSymbol.SpecialType != SpecialType.None)
			return false;

		return typeSymbol.DeclaringSyntaxReferences.Length > 0 || !IsCoreLibrary(typeSymbol.ContainingAssembly);
	}

	// The core library declares System.Object.
	static bool IsCoreLibrary(IAssemblySymbol? assembly) =>
		assembly?.GetTypeByMetadataName("System.Object") is { } objectType
			&& SymbolEqualityComparer.Default.Equals(objectType.ContainingAssembly, assembly);

	private static bool IsNullableValueType(this ITypeSymbol typeInfo) =>
		typeInfo is INamedTypeSymbol namedTypeSymbol
			&& namedTypeSymbol.IsGenericType
			&& namedTypeSymbol.ConstructedFrom.SpecialType == SpecialType.System_Nullable_T;

	private static bool IsNullableReferenceType(this ITypeSymbol typeInfo) =>
		typeInfo.IsReferenceType && typeInfo.NullableAnnotation == NullableAnnotation.Annotated;


	private static string GetGlobalName(this ITypeSymbol typeSymbol, bool isNullable, bool isValueType)
	{
		if (isNullable && isValueType)
		{
			// Strips the "?" from the type name
			return ((INamedTypeSymbol)typeSymbol).TypeArguments[0].ToDisplayString(FullyQualifiedNullableFormat);
		}

		var globalName = typeSymbol.ToDisplayString(FullyQualifiedNullableFormat);

		// Keep nullable annotations in generic arguments but avoid nullable top-level type syntax (e.g. typeof(Foo?)).
		if (globalName.EndsWith("?", StringComparison.Ordinal))
			globalName = globalName.Substring(0, globalName.Length - 1);

		return globalName;
	}

	/// <summary>
	/// Checks if a property name could be generated by CommunityToolkit.Mvvm's [RelayCommand] attribute,
	/// and returns the inferred command type if found.
	/// </summary>
	/// <param name="symbol">The type to search</param>
	/// <param name="propertyName">The name of the property to find (should end with "Command")</param>
	/// <param name="compilation">The compilation (can be null)</param>
	/// <param name="commandType">The inferred command interface type if a RelayCommand method is found</param>
	/// <returns>True if a RelayCommand method was found that would generate this property</returns>
	public static bool TryGetRelayCommandPropertyType(this ITypeSymbol symbol, string propertyName, Compilation? compilation, out ITypeSymbol? commandType)
	{
		commandType = null;

		if (compilation == null)
			return false;

		// Check if the property name ends with "Command"
		if (!propertyName.EndsWith("Command", System.StringComparison.Ordinal))
			return false;

		// Extract the method name (property name without "Command" suffix)
		var methodName = propertyName.Substring(0, propertyName.Length - "Command".Length);

		// CommunityToolkit.Mvvm command naming supports these patterns:
		// - Save => SaveCommand
		// - SaveAsync => SaveCommand
		// - OnSave => SaveCommand
		// - OnSaveAsync => SaveCommand
		foreach (var candidateMethodName in GetRelayCommandMethodNameCandidates(methodName))
		{
			var methods = GetAllMethods(symbol, candidateMethodName);
			foreach (var method in methods)
			{
				// Check if the method has the RelayCommand attribute
				var hasRelayCommand = method.GetAttributes().Any(attr =>
					attr.AttributeClass?.Name == "RelayCommandAttribute" ||
					attr.AttributeClass?.ToDisplayString() == "CommunityToolkit.Mvvm.Input.RelayCommandAttribute");

				if (hasRelayCommand)
				{
					foreach (var metadataName in GetRelayCommandInterfaceMetadataNames(method))
					{
						commandType = compilation.GetTypeByMetadataName(metadataName);
						if (commandType != null)
						{
							return true;
						}
					}
				}
			}
		}

		return false;
	}

	private static string[] GetRelayCommandInterfaceMetadataNames(IMethodSymbol method)
	{
		if (IsAsyncRelayCommandMethod(method))
		{
			return new[]
			{
				"CommunityToolkit.Mvvm.Input.IAsyncRelayCommand",
				"CommunityToolkit.Mvvm.Input.IRelayCommand",
				"System.Windows.Input.ICommand",
			};
		}

		return new[]
		{
			"CommunityToolkit.Mvvm.Input.IRelayCommand",
			"System.Windows.Input.ICommand",
		};
	}

	private static bool IsAsyncRelayCommandMethod(IMethodSymbol method)
	{
		if (method.ReturnType is not INamedTypeSymbol returnType)
			return false;

		var originalDefinition = returnType.OriginalDefinition;
		if (originalDefinition.ContainingNamespace.ToDisplayString() != "System.Threading.Tasks")
			return false;

		return originalDefinition.MetadataName == "Task"
			|| originalDefinition.MetadataName == "Task`1"
			|| originalDefinition.MetadataName == "ValueTask"
			|| originalDefinition.MetadataName == "ValueTask`1";
	}

	private static System.Collections.Generic.IEnumerable<string> GetRelayCommandMethodNameCandidates(string methodName)
	{
		// CommunityToolkit strips "On" prefix: OnSave() → SaveCommand, not OnSaveCommand.
		// So if methodName starts with "On", the base name would only match methods that generate
		// a *different* command property (e.g., "OnLoad" method → "LoadCommand", not "OnLoadCommand").
		// We skip these candidates to avoid false-positive diagnostic suppression.
		if (!HasOnPrefix(methodName))
		{
			yield return methodName;
			yield return methodName + "Async";
		}

		if (methodName.Length > 0
			&& char.IsUpper(methodName[0])
			&& !HasOnPrefix(methodName))
		{
			var onMethodName = "On" + methodName;
			yield return onMethodName;
			yield return onMethodName + "Async";
		}
	}

	// CommunityToolkit only strips "On" when the next character isn't a lowercase letter: OnSave, but not OneOption
	private static bool HasOnPrefix(string methodName)
		=> methodName.Length > 2 && methodName.StartsWith("On", System.StringComparison.Ordinal) && !char.IsLower(methodName[2]);

	/// <summary>
	/// Checks if a property name could be generated by CommunityToolkit.Mvvm's [ObservableProperty] attribute,
	/// and returns the inferred property type if found.
	/// </summary>
	/// <param name="symbol">The type to search</param>
	/// <param name="propertyName">The name of the property to find</param>
	/// <param name="compilation">The compilation (can be null)</param>
	/// <param name="propertyType">The inferred property type if an ObservableProperty field is found</param>
	/// <returns>True if an ObservableProperty field was found that would generate this property</returns>
	public static bool TryGetObservablePropertyType(this ITypeSymbol symbol, string propertyName, Compilation? compilation, out ITypeSymbol? propertyType)
	{
		propertyType = null;

		if (compilation == null || string.IsNullOrEmpty(propertyName))
			return false;

		// ObservableProperty generates a PascalCase property from a camelCase, _camelCase, or m_camelCase field
		// Try common field naming patterns
		var possibleFieldNames = new[]
		{
			char.ToLowerInvariant(propertyName[0]) + propertyName.Substring(1), // name from Name
			"_" + char.ToLowerInvariant(propertyName[0]) + propertyName.Substring(1), // _name from Name
			"m_" + char.ToLowerInvariant(propertyName[0]) + propertyName.Substring(1) // m_name from Name
		};

		// Look for a field with one of the possible names - search in the type and base types
		foreach (var fieldName in possibleFieldNames)
		{
			var fields = GetAllFields(symbol, fieldName);

			foreach (var field in fields)
			{
				// Check if the field has the ObservableProperty attribute
				var hasObservableProperty = field.GetAttributes().Any(attr =>
					attr.AttributeClass?.Name == "ObservablePropertyAttribute" ||
					attr.AttributeClass?.ToDisplayString() == "CommunityToolkit.Mvvm.ComponentModel.ObservablePropertyAttribute");

				if (hasObservableProperty)
				{
					propertyType = field.Type;
					return true;
				}
			}
		}

		return false;
	}

	private static System.Collections.Generic.IEnumerable<IMethodSymbol> GetAllMethods(ITypeSymbol symbol, string name)
	{
		// Search in current type
		foreach (var member in symbol.GetMembers(name))
		{
			if (member is IMethodSymbol method)
				yield return method;
		}

		// Search in base types
		var baseType = symbol.BaseType;
		while (baseType != null)
		{
			foreach (var member in baseType.GetMembers(name))
			{
				if (member is IMethodSymbol method)
					yield return method;
			}
			baseType = baseType.BaseType;
		}
	}

	private static System.Collections.Generic.IEnumerable<IFieldSymbol> GetAllFields(ITypeSymbol? symbol, string name)
	{
		while (symbol != null)
		{
			foreach (var member in symbol.GetMembers(name))
			{
				if (member is IFieldSymbol field)
					yield return field;
			}
			symbol = symbol.BaseType;
		}
	}
}
