using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;

namespace Microsoft.Maui.Controls.BindingSourceGen;

/// <summary>
/// Resolves the default binding mode of a BindableProperty at compile time, when it can be determined reliably, for both
/// source generators.
/// </summary>
public static class BindablePropertyDefaultBindingMode
{
	const string ControlsAssemblyName = "Microsoft.Maui.Controls";

	// BindableProperties of Microsoft.Maui.Controls whose default binding mode isn't OneWay and that don't declare it with
	// [BindableProperty<T>(DefaultBindingMode = ...)]. Initializers of referenced assemblies aren't available to the
	// generator, so they're listed here.
	// Keys are "<namespace>.<metadata type name>.<field name>", with '+' separating nested types.
	// BindablePropertyDefaultBindingModeTests verifies this table against the runtime values.
	public static readonly IReadOnlyDictionary<string, string> KnownControlsDefaultModes = new Dictionary<string, string>
	{
		{ "Microsoft.Maui.Controls.SearchHandler.SelectedItemProperty", "OneWayToSource" },
	};

	/// <summary>
	/// Returns the default binding mode of <paramref name="bindableProperty"/>, "TwoWay", "OneWay", "OneWayToSource" or
	/// "OneTime", or null when it can't be determined.
	/// </summary>
	public static string? Get(IFieldSymbol bindableProperty, Compilation compilation)
	{
		if (GetFromAttribute(bindableProperty) is { } declared)
			return declared;

		if (bindableProperty.ContainingAssembly?.Name == ControlsAssemblyName)
			return KnownControlsDefaultModes.TryGetValue(GetKey(bindableProperty), out var mode) ? mode : "OneWay";

		return GetFromSource(bindableProperty, compilation);
	}

	// [BindableProperty<T>] declares the default mode of its field, OneWay unless set.
	static string? GetFromAttribute(IFieldSymbol field)
	{
		foreach (var attribute in field.GetAttributes())
		{
			if (attribute.AttributeClass is not { IsGenericType: true } attributeClass
				|| attributeClass.OriginalDefinition.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) != "global::Microsoft.Maui.Controls.BindablePropertyAttribute<T>")
				continue;

			foreach (var argument in attribute.NamedArguments)
			{
				if (argument.Key == "DefaultBindingMode")
					return argument.Value.Value is int value ? ToName(value) : null;
			}
			return "OneWay";
		}
		return null;
	}

	/// <summary>The name of a value of <c>BindingMode</c>, or null for <c>Default</c> and unknown values.</summary>
	internal static string? ToName(int value) => value switch
	{
		1 => "TwoWay",
		2 => "OneWay",
		3 => "OneWayToSource",
		4 => "OneTime",
		_ => null,
	};

	static string GetKey(IFieldSymbol field)
	{
		var type = field.ContainingType.OriginalDefinition;
		var typeName = type.MetadataName;
		for (var containing = type.ContainingType; containing is not null; containing = containing.ContainingType)
			typeName = $"{containing.MetadataName}+{typeName}";
		for (var ns = type.ContainingNamespace; ns is { IsGlobalNamespace: false }; ns = ns.ContainingNamespace)
			typeName = $"{ns.Name}.{typeName}";
		return $"{typeName}.{field.Name}";
	}

	// BindableProperty.Create*(..., defaultBindingMode: ...) in this compilation.
	static string? GetFromSource(IFieldSymbol field, Compilation compilation)
		=> BindablePropertyInitializer.GetCreateCall(field, compilation, CancellationToken.None) is { } create
			&& create.Arguments.FirstOrDefault(a => a.Parameter?.Name == "defaultBindingMode")?.Value.ConstantValue is { HasValue: true, Value: int value }
			? ToName(value)
			: null;
}
