using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Maui.Controls.BindingSourceGen;
using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls.SourceGen;

internal struct CompiledBindingMarkup
{
	private readonly SourceGenContext _context;
	private readonly ElementNode _node;
	private readonly string _path;
	private readonly ILocalValue _bindingExtension;

	public CompiledBindingMarkup(ElementNode node, string path, ILocalValue bindingExtension, SourceGenContext context)
	{
		_context = context;
		_node = node;
		_path = path;
		_bindingExtension = bindingExtension;
		ReferencedBindingContextType = null;
		IsParentContextBinding = false;
		IsSourceSelfPath = false;
		ParentContextPath = null;
		InlinedValues = null;
		InferredAttachedPropertySource = false;
	}

	/// <summary>
	/// The expressions of the properties set on a binding extension that isn't instantiated, keyed by property name.
	/// When set, the generated helper takes these values as parameters instead of the extension instance.
	/// </summary>
	public IReadOnlyDictionary<string, string>? InlinedValues { get; set; }

	static readonly (string Name, string Parameter, string Type)[] InlinedParameters =
	[
		("Mode", "mode", "global::Microsoft.Maui.Controls.BindingMode"),
		("Converter", "converter", "global::Microsoft.Maui.Controls.IValueConverter?"),
		("ConverterParameter", "converterParameter", "global::System.Object?"),
		("ConverterCulture", "converterCulture", "global::System.Globalization.CultureInfo?"),
		("StringFormat", "stringFormat", "global::System.String?"),
		("UpdateSourceEventName", "updateSourceEventName", "global::System.String?"),
		("Source", "bindingSource", "global::System.Object?"),
		("FallbackValue", "fallbackValue", "global::System.Object?"),
		("TargetNullValue", "targetNullValue", "global::System.Object?"),
	];

	string Access(string propertyName)
	{
		if (InlinedValues is null)
			return $"extension.{propertyName}";

		foreach (var (name, parameter, _) in InlinedParameters)
			if (name == propertyName)
				return parameter;

		throw new InvalidOperationException($"Unexpected binding property {propertyName}");
	}

	IEnumerable<(string Name, string Parameter, string Type)> GetUsedInlinedParameters(BindingPropertyFlags flags, bool hasConverterCulture, bool isTemplateBinding, bool readsMode)
	{
		foreach (var parameter in InlinedParameters)
		{
			var used = parameter.Name switch
			{
				"Mode" => flags.HasFlag(BindingPropertyFlags.Mode) || readsMode,
				"Converter" => flags.HasFlag(BindingPropertyFlags.Converter),
				"ConverterParameter" => flags.HasFlag(BindingPropertyFlags.ConverterParameter),
				"ConverterCulture" => hasConverterCulture,
				"StringFormat" => flags.HasFlag(BindingPropertyFlags.StringFormat),
				"UpdateSourceEventName" => !isTemplateBinding && _node.HasProperty("UpdateSourceEventName"),
				"Source" => !isTemplateBinding && flags.HasFlag(BindingPropertyFlags.Source),
				"FallbackValue" => !isTemplateBinding && flags.HasFlag(BindingPropertyFlags.FallbackValue),
				"TargetNullValue" => !isTemplateBinding && flags.HasFlag(BindingPropertyFlags.TargetNullValue),
				_ => false,
			};
			if (used)
				yield return parameter;
		}
	}

	/// <summary>
	/// The x:DataType of the element referenced by <c>Source={x:Reference}</c> or captured by ParentContext.
	/// When set, a leading <c>BindingContext</c> path part is followed by a cast to this type.
	/// </summary>
	public ITypeSymbol? ReferencedBindingContextType { get; set; }

	public bool IsParentContextBinding { get; set; }

	public bool IsSourceSelfPath { get; set; }

	internal bool InferredAttachedPropertySource { get; set; }

	public string? ParentContextPath { get; set; }

	// XAML enum conversion emits default for an empty literal and trims named enum members.
	private static string NormalizeLiteralMode(string mode)
		=> mode.Length == 0 ? "Default" : mode.Trim();

	/// <summary>
	/// Writes the assignment of a <c>{Binding}</c> with nothing but a path, a mode, a source, a string format and a converter as a
	/// slim binding, to a bindable property whose value type (see <see cref="SlimBinding.GetValueType"/>) the value of the path
	/// converts to implicitly without boxing, or that a converter converts the value to. A binding with a source reads the type
	/// that a <c>TypedBinding</c> would, and a <c>SourcedBindingSlim</c> applies it to the source.
	/// </summary>
	/// <returns><see langword="false"/> when the binding needs a <c>TypedBinding</c>, and nothing was written.</returns>
	internal static bool TryWriteSlimBinding(ElementNode node, ILocalValue target, XmlName targetName, SourceGenContext context)
	{
		if (target is ElidedValue
			|| context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.BindableObject") is not { } bindableObject
			|| !target.Type.InheritsFrom(bindableObject, context)
			|| !TryGetSlimBindingMarkup(node, context, out var markup, out var parts))
			return false;

		var localName = targetName.LocalName;
		if (target.Type.GetBindableProperty(targetName.NamespaceURI, ref localName, out _, context, node) is not { } field
			|| GetSlimValueType(field, context) is not { } targetType)
			return false;

		var setBinding = $"{target.ValueAccessor}.SetBinding({field.ToFQDisplayString()}, ";
		if (!markup.TryWriteSlimBinding(context.Writer, parts, targetType, ConvertsLikeTheRuntime(field), parts.Mode ?? BindablePropertyDefaultBindingMode.Get(field, context.Compilation), setBinding, out var binding))
			return false;

		if (binding is not null)
			context.Writer.WriteLine($"{setBinding}{binding});");
		return true;
	}

	/// <summary>
	/// Provides a <c>{Binding}</c> that isn't assigned with <c>SetBinding</c> as a slim binding, under the conditions of
	/// <see cref="TryWriteSlimBinding(ElementNode, ILocalValue, XmlName, SourceGenContext)"/>:
	/// <list type="bullet">
	/// <item>the <c>Value</c> of a <c>Setter</c>, which applies a copy of the slim binding to each target, to the setter's
	/// <c>Property</c>;</item>
	/// <item>a binding of a <c>MultiBinding</c>, which updates a property of type <see cref="object"/> of the multi-binding, in
	/// the mode of the multi-binding by default;</item>
	/// <item><c>Picker.ItemDisplayBinding</c>, which reads each item once into a string.</item>
	/// </list>
	/// The last two take a <c>BindingBase</c>, so a <c>BindingSlimAdapter</c> wraps the slim binding.
	/// </summary>
	/// <returns><see langword="false"/> when the binding needs a <c>TypedBinding</c>, and nothing was written.</returns>
	internal static bool TryProvideSlimBinding(ElementNode node, IndentedTextWriter writer, SourceGenContext context, out ITypeSymbol? returnType, out string value)
	{
		returnType = null;
		value = string.Empty;
		if (node.Parent is not { } parent
			|| !TryGetSlimBindingMarkup(node, context, out var markup, out var parts))
			return false;

		var compilation = context.Compilation;
		ITypeSymbol? targetType;
		string? realizedMode;
		string? adapterType = null;
		// The object property of a multi-binding uses MAUI's runtime conversion.
		var canCompileRuntimeConversion = true;
		if (markup.TryGetEnclosingMultiBinding(node, out var multiBinding))
		{
			// A relative source of a MultiBinding's binding resolves from the target of the multi-binding, which a slim binding
			// can't.
			if (HasRelativeSource(node)
				|| (realizedMode = parts.Mode ?? markup.GetMultiBindingMode(multiBinding)) is null)
				return false;
			targetType = compilation.ObjectType;
			adapterType = BindingSlimAdapterTypeName;
		}
		else if (parent is ElementNode element && context.Variables.TryGetValue(element, out var parentVariable))
		{
			var isProperty = node.TryGetPropertyName(element, out var propertyName);
			if (parentVariable.Type.ToFQDisplayString() == "global::Microsoft.Maui.Controls.Setter"
				&& ((isProperty && propertyName.LocalName == "Value") || (!isProperty && element.CollectionItems.Count == 1)))
			{
				if (!element.Properties.TryGetValue("Property", out var setterProperty)
					|| setterProperty is not ValueNode setterPropertyValue
					|| setterPropertyValue.GetBindableProperty(context) is not { } field
					|| (targetType = GetSlimValueType(field, context)) is null)
					return false;
				realizedMode = parts.Mode ?? BindablePropertyDefaultBindingMode.Get(field, compilation);
				canCompileRuntimeConversion = ConvertsLikeTheRuntime(field);
			}
			else if (isProperty && propertyName.LocalName == "ItemDisplayBinding"
				&& compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Picker") is { } picker
				&& parentVariable.Type.InheritsFrom(picker, context))
			{
				// The picker applies the binding to read an item into its string property and unapplies it right away, so a
				// OneWay binding reads it once too, and one that writes back keeps a TypedBinding.
				if (parts.HasSource || parts.Mode is "TwoWay" or "OneWayToSource")
					return false;
				targetType = compilation.GetSpecialType(SpecialType.System_String);
				realizedMode = "OneTime";
				adapterType = BindingSlimAdapterTypeName;
				// Leave runtime conversions on TypedBinding so a StringFormat assigned in code sees the original value.
				canCompileRuntimeConversion = false;
			}
			else
			{
				return false;
			}
		}
		else
		{
			return false;
		}

		var resultType = compilation.GetTypeByMetadataName(adapterType ?? "Microsoft.Maui.Controls.IBinding");
		if (resultType is null
			|| !markup.TryWriteSlimBinding(writer, parts, targetType, canCompileRuntimeConversion, realizedMode, setBinding: null, out var binding)
			|| binding is null)
			return false;

		returnType = resultType;
		value = adapterType is null ? binding : $"new global::{adapterType}({binding})";
		return true;
	}

	const string BindingSlimAdapterTypeName = "Microsoft.Maui.Controls.Internals.BindingSlimAdapter";

	/// <summary>
	/// What a slim binding is made of: its source type, whether it has a source or a converter, its literal mode (null for the
	/// default) and its string format.
	/// </summary>
	readonly record struct SlimBindingParts(ITypeSymbol SourceType, bool HasSource, bool HasConverter, string? Mode, string? StringFormat);

	static bool TryGetSlimBindingMarkup(ElementNode node, SourceGenContext context, out CompiledBindingMarkup markup, out SlimBindingParts parts)
	{
		markup = default;
		parts = default;
		// Hot Reload deltas can't contain the static lambdas.
		if (context.ProjectItem.EnableIncrementalHotReload
			|| !context.ProjectItem.SlimBindings
			|| !context.Variables.TryGetValue(node, out var extension)
			|| extension is not InlinedBindingExtensionValue { IsTemplateBinding: false }
			|| node.Properties.Keys.Any(key => key != XmlName.xDataType && key.LocalName is not ("Path" or "Mode" or "Source" or "StringFormat" or "Converter" or "ConverterParameter"))
			|| !SlimBinding.IsAvailable(context.Compilation))
			return false;

		string? mode = null;
		if (node.Properties.TryGetValue("Mode", out var modeNode))
		{
			var literal = modeNode is ValueNode { Value: string literalMode } ? NormalizeLiteralMode(literalMode) : null;
			if (literal is not ("Default" or "OneWay" or "OneTime" or "TwoWay" or "OneWayToSource"))
				return false;
			mode = literal == "Default" ? null : literal;
		}

		string? stringFormat = null;
		if (node.Properties.TryGetValue("StringFormat", out var stringFormatNode))
		{
			if (stringFormatNode is not ValueNode { Value: string literalFormat })
				return false;
			// A string value that starts with the "{}" escape is the rest of it, as in a TypedBinding's StringFormat.
			stringFormat = literalFormat.StartsWith("{}", StringComparison.Ordinal) ? literalFormat.Substring(2) : literalFormat;
		}

		var pathNode = node.Properties.TryGetValue("Path", out var explicitPath) ? explicitPath : node.CollectionItems.SingleOrDefault();
		var path = pathNode switch
		{
			ValueNode { Value: string literalPath } => literalPath.Trim(),
			null => ".",
			_ => null,
		};
		// The source type is the one that a TypedBinding would read, which an explicit source decides.
		if (path is null
			|| KnownMarkups.GetCompiledBindingSource(node, context, isTemplateBinding: false, reportDiagnostics: false) is not { DataType: { } sourceType } bindingSource)
			return false;

		var hasSource = node.HasProperty("Source");
		if (hasSource && !SlimBinding.IsSourceAvailable(context.Compilation))
			return false;

		// A parameter is only passed to a converter.
		var hasConverter = node.HasProperty("Converter");
		if (hasConverter ? !SlimBinding.IsConverterAvailable(context.Compilation) : node.HasProperty("ConverterParameter"))
			return false;

		markup = new CompiledBindingMarkup(node, path, extension, context) { ReferencedBindingContextType = bindingSource.XReferenceBindingContextType };
		parts = new SlimBindingParts(sourceType, hasSource, hasConverter, mode, stringFormat);
		return true;
	}

	// The value type of a property that a slim binding can update.
	static ITypeSymbol? GetSlimValueType(IFieldSymbol field, SourceGenContext context)
		=> field is { IsStatic: true, IsReadOnly: true }
			&& SlimBinding.GetValueType(field, context.Compilation) is { } valueType
			&& context.Compilation.IsSymbolAccessibleWithin(valueType, context.Compilation.Assembly)
			? valueType
			: null;

	// Whether the runtime converts a value for the property as TargetTypeConversion does. MAUI creates its properties with
	// BindableProperty<T>.CreateCompatible, which converts the value. Another assembly can only create a strict property with
	// BindableProperty<T>.Create, which takes values of its type only, so a converting binding keeps a TypedBinding for it.
	static bool ConvertsLikeTheRuntime(IFieldSymbol field)
		=> field.ContainingAssembly?.Name is "Microsoft.Maui.Controls" or "Microsoft.Maui.Controls.Maps" or "Microsoft.Maui.Controls.Foldable";

	static bool HasRelativeSource(ElementNode node)
		=> node.Properties.TryGetValue("Source", out var source)
			&& source is ElementNode { XmlType.Name: "RelativeSource" or "RelativeSourceExtension" };

	// The mode of the properties that a MultiBinding updates with its bindings: its literal mode, or the default mode of the
	// property that it is assigned to.
	string? GetMultiBindingMode(ElementNode multiBinding)
	{
		if (multiBinding.Properties.TryGetValue("Mode", out var modeNode))
		{
			var mode = modeNode is ValueNode { Value: string literalMode } ? NormalizeLiteralMode(literalMode) : null;
			if (mode is "OneWay" or "OneTime" or "TwoWay" or "OneWayToSource")
				return mode;
			if (mode != "Default")
				return null;
		}

		return TryGetTargetBindableProperty(multiBinding, out var targetProperty, out _) && targetProperty is not null
			? BindablePropertyDefaultBindingMode.Get(targetProperty, _context.Compilation)
			: null;
	}

	/// <param name="parts">The source type, whether it has a source or a converter, the literal mode and the <c>StringFormat</c> of the binding.</param>
	/// <param name="canCompileRuntimeConversion">Whether the binding can move runtime conversion into the getter.</param>
	/// <param name="realizedMode">The mode that the binding realizes for its property, or null when the generator can't tell it.</param>
	/// <param name="setBinding">
	/// The start of the <c>SetBinding</c> call that a binding without a source is written into, or null to write the binding
	/// into a variable.
	/// </param>
	/// <param name="binding">
	/// The expression of the binding, the variable or the <c>SourcedBindingSlim</c> of a binding with a source, or null when it
	/// was written into <paramref name="setBinding"/>.
	/// </param>
	/// <remarks>
	/// The <c>StringFormat</c> is applied by the getter (see <see cref="SlimStringFormat"/>) of a binding that only updates a
	/// <see cref="string"/> or <see cref="object"/> property. A binding that only updates its source doesn't format, and a
	/// TwoWay binding, which would write the formatted value back, keeps a <c>TypedBinding</c>. A <c>Converter</c> is applied by a
	/// <c>ConverterBindingSlim</c> between the value of the path and the property, in both directions, as a <c>TypedBinding</c>
	/// does. The runtime formats the converted value, so a binding with a converter and a format that it applies keeps a
	/// <c>TypedBinding</c>.
	/// </remarks>
	bool TryWriteSlimBinding(IndentedTextWriter code, SlimBindingParts parts, ITypeSymbol targetType, bool canCompileRuntimeConversion, string? realizedMode, string? setBinding, out string? binding)
	{
		binding = null;
		var (sourceType, hasSource, hasConverter, mode, stringFormat) = parts;
		if (!TryParsePath(ref sourceType, out var propertyType, out var setterOptions, out var parsedPath, out _)
			|| propertyType is null || setterOptions is null || !parsedPath.HasValue
			|| !_context.Compilation.IsSymbolAccessibleWithin(propertyType, _context.Compilation.Assembly))
			return false;

		// A TypedBinding resolves a default mode that the generator can't tell from the property, converts the value back to the
		// source, and reports a path that can't be written to.
		var format = realizedMode == "OneWayToSource" ? null : stringFormat;
		var formats = format is not null;
		// A converter takes the value of the path as is, and the runtime formats the value that the converter returns. A
		// conversion that C# doesn't make implicitly, or makes differently than the runtime (such as an operator of a reference
		// type, which the runtime doesn't call for null), is compiled into the getter of a binding that only reads the source.
		var runtimeConversion = false;
		if (!hasConverter && !formats && !TargetTypeConversion.CanUseSlimConversion(propertyType, targetType, _context.Compilation))
		{
			if (!canCompileRuntimeConversion || realizedMode is not ("OneWay" or "OneTime")
				|| TargetTypeConversion.TryCreate("value", propertyType, targetType, _context.Compilation) is null)
				return false;
			runtimeConversion = true;
		}
		if (hasConverter
			? formats
			: formats && (realizedMode is not ("OneWay" or "OneTime") || targetType.SpecialType is not (SpecialType.System_String or SpecialType.System_Object)))
			return false;

		var converts = !hasConverter && !formats && !SymbolEqualityComparer.Default.Equals(propertyType, targetType);
		// A value of the target is written back when it's an instance of the property's type, or null.
		var castsValue = converts && realizedMode is not ("OneWay" or "OneTime");
		if (realizedMode is null
			|| (castsValue && !SlimBinding.WritesBackByReference(propertyType, _context.Compilation.ClassifyCommonConversion(propertyType, targetType)))
			|| (mode is "TwoWay" or "OneWayToSource" && !setterOptions.IsWritable))
			return false;

		var description = new BindingInvocationDescription(
			InterceptableLocation: null,
			SimpleLocation: null,
			SourceType: sourceType.CreateTypeDescription(enabledNullable: true),
			PropertyType: propertyType.CreateTypeDescription(enabledNullable: true),
			Path: parsedPath.Value,
			SetterOptions: setterOptions,
			NullableContextEnabled: true,
			MethodType: InterceptedMethodType.Create,
			IsPublic: false,
			RequiresAllUnsafeGetters: true);

		var argumentGuard = new MethodArgumentGuard("source");
		var path = GenerateGetterExpression(description, "source", argumentGuard: argumentGuard);
		var expression = format is not null ? SlimStringFormat.TryCompile(format, propertyType, path)
			// A cast gives the "?? default" of a conditional access its type.
			: runtimeConversion ? TargetTypeConversion.TryCreate(propertyType.IsValueType ? $"(({description.PropertyType})({path}))" : path, propertyType, targetType, _context.Compilation)
			: path;
		if (argumentGuard.HasChecks || expression is null)
			return false;

		var source = hasSource && _bindingExtension is InlinedBindingExtensionValue extension
			? BindingExtensionInlining.GetPropertyExpression(_node, extension, "Source", code, _context)
			: null;
		if (hasSource && source is null)
			return false;

		(string Converter, string Parameter)? converter = null;
		if (hasConverter)
		{
			if (_bindingExtension is not InlinedBindingExtensionValue inlined
				|| BindingExtensionInlining.GetPropertyExpression(_node, inlined, "Converter", code, _context) is not { } converterExpression)
				return false;
			converter = (converterExpression, BindingExtensionInlining.GetPropertyExpression(_node, inlined, "ConverterParameter", code, _context) ?? "null");
		}

		// The diagnostics that compiling the binding as a TypedBinding would report.
		KnownMarkups.GetCompiledBindingSource(_node, _context, isTemplateBinding: false, reportDiagnostics: true);
		ReportIfSourceNotWritable(description, sourceType, mode);

		// The getter converts the value to the type of the property implicitly. A null object of the path gives null, through
		// the conditional accesses of the expression. A converter can give null to a property of a reference type.
		var valueType = hasConverter
			? targetType.WithNullableAnnotation(targetType.IsReferenceType ? NullableAnnotation.Annotated : targetType.NullableAnnotation).ToFQDisplayStringWithNullability()
			: formats
			? targetType.SpecialType == SpecialType.System_String ? "string" : "object"
			: converts
			? targetType.WithNullableAnnotation(targetType.IsValueType ? targetType.NullableAnnotation : NullableAnnotation.Annotated).ToFQDisplayStringWithNullability()
			: description.PropertyType.ToString();
		var self = this;
		string? bindingVariable = null;
		if (source is null && setBinding is not null)
		{
			code.Write(setBinding);
		}
		else
		{
			var bindingType = _context.Compilation.GetTypeByMetadataName(source is null ? "Microsoft.Maui.Controls.IBinding" : SlimBinding.SourcedTypeName)!;
			bindingVariable = NamingHelpers.CreateUniqueVariableName(_context, bindingType);
			code.Write($"global::Microsoft.Maui.Controls.IBinding {bindingVariable} = ");
		}
		var typeArguments = hasConverter ? $"{description.SourceType}, {description.PropertyType}, {valueType}" : $"{description.SourceType}, {valueType}";
		SlimBinding.AppendNew(code, realizedMode, typeArguments, $"static source => {expression}",
			appendSetter: terminator =>
			{
				if (setterOptions.IsWritable)
					self.AppendSetterLambda(code, description, terminator, castsValue);
				else
					code.WriteLine($"null{terminator}");
			},
			appendSubscriber: () => BindingCodeWriter.AppendSubscriber(code, description),
			close: bindingVariable is null ? "));" : ");",
			converter: converter);
		if (bindingVariable is null)
			return true;

		if (source is null)
		{
			binding = bindingVariable;
			return true;
		}

		var objectType = _context.Compilation.GetSpecialType(SpecialType.System_Object);
		var sourceVariable = NamingHelpers.CreateUniqueVariableName(_context, objectType);
		binding = SlimBinding.Sourced(bindingVariable, source, sourceVariable);
		return true;
	}

	private void ReportIfSourceNotWritable(BindingInvocationDescription binding, ITypeSymbol sourceType, string? mode)
	{
		// Self-bindings (empty path) have no member to set, so only report paths ending in a member.
		var trimmedPath = _path.Trim('.', ' ');
		if (binding.SetterOptions.IsWritable || trimmedPath.Length == 0)
			return;

		string modeDescription;
		if (mode is "TwoWay" or "OneWayToSource")
		{
			modeDescription = mode;
		}
		else if (mode is null or "Default" && GetSourceUpdatingDefaultMode(_node) is { } defaultMode)
		{
			modeDescription = defaultMode;
		}
		else
		{
			return;
		}

		_context.ReportDiagnostic(Diagnostic.Create(Descriptors.BindingSourceNotWritable, GetLocation(_node), trimmedPath, sourceType.ToFQDisplayString(), modeDescription));
	}

	private string? GetSourceUpdatingDefaultMode(ElementNode node)
	{
		while (TryGetEnclosingMultiBinding(node, out var multiBinding))
		{
			// MultiBinding uses its effective mode as the default of each proxy property.
			if (multiBinding.Properties.TryGetValue("Mode", out var modeNode))
			{
				switch (modeNode is ValueNode { Value: string literalMode } ? NormalizeLiteralMode(literalMode) : null)
				{
					case string mode and ("TwoWay" or "OneWayToSource"):
						return $"{mode} (inherited from MultiBinding)";
					case "Default":
						break;
					default:
						return null;
				}
			}
			node = multiBinding;
		}

		return TryGetTargetBindableProperty(node, out var targetProperty, out var targetName)
			&& BindablePropertyDefaultBindingMode.Get(targetProperty!, _context.Compilation) is string modeFromProperty
			&& modeFromProperty is "TwoWay" or "OneWayToSource"
			? $"{modeFromProperty} (default for {targetName})"
			: null;
	}

	private bool TryGetEnclosingMultiBinding(ElementNode node, out ElementNode multiBinding)
	{
		multiBinding = null!;
		var parent = node.Parent;
		if (parent is ListNode list && list.IsCollectionItem(node))
		{
			if (!list.TryGetPropertyName(list.Parent, out var propertyName) || propertyName.LocalName != "Bindings")
				return false;
			parent = list.Parent;
		}
		else if (parent is not ElementNode element
			|| (!element.IsCollectionItem(node)
				&& (!node.TryGetPropertyName(element, out var propertyName) || propertyName.LocalName != "Bindings")))
		{
			return false;
		}

		if (parent is not ElementNode candidate
			|| !_context.Variables.TryGetValue(candidate, out var variable)
			|| variable.Type.ToFQDisplayString() != "global::Microsoft.Maui.Controls.MultiBinding")
			return false;

		multiBinding = candidate;
		return true;
	}

	private bool TryGetTargetBindableProperty(ElementNode node, out IFieldSymbol? bindableProperty, out string? displayName)
	{
		bindableProperty = null;
		displayName = null;
		if (node.Parent is not ElementNode parent
			|| !_context.Variables.TryGetValue(parent, out var parentVariable))
		{
			return false;
		}

		if (!node.TryGetPropertyName(parent, out var propertyName))
		{
			// Implicit content is stored with collection items, but dictionary entries aren't property assignments.
			if (!parent.IsCollectionItem(node)
				|| parent.IsResourceDictionary(_context)
				|| parentVariable.Type.GetContentPropertyName(_context) is not { } contentProperty)
			{
				return false;
			}

			propertyName = new XmlName(node.NamespaceURI, contentProperty);
		}

		var localName = propertyName.LocalName;
		if (string.IsNullOrEmpty(localName))
			return false;

		if (localName == "Value"
			&& parentVariable.Type.ToFQDisplayString() == "global::Microsoft.Maui.Controls.Setter")
		{
			if (parent.Properties.TryGetValue("Property", out var setterProperty)
				&& setterProperty is ValueNode { Value: string property } valueNode)
			{
				bindableProperty = valueNode.GetBindableProperty(_context);
				displayName = property.Contains('.') || bindableProperty is null
					? property
					: $"{bindableProperty.ContainingType.Name}.{property}";
			}
			return bindableProperty is not null;
		}

		bindableProperty = parentVariable.Type.GetBindableProperty(propertyName.NamespaceURI, ref localName, out var attached, _context, node);
		displayName = attached ? propertyName.LocalName : $"{parentVariable.Type.Name}.{localName}";
		return bindableProperty is not null;
	}

	private Location GetLocation(INode node, string? context = null)
		=> LocationHelpers.LocationCreate(_context.ProjectItem.RelativePath!, (IXmlLineInfo)node, context ?? "Binding");

	/// <summary>
	/// Whether <see cref="TryCompileBinding"/> already reported an invalid <c>BindBack</c>.
	/// </summary>
	public bool ReportedBindBackError { get; private set; }

	bool TryGetBindBack(ITypeSymbol sourceType, out string? bindBack)
	{
		bindBack = null;
		if (!_node.Properties.TryGetValue("BindBack", out var bindBackNode))
			return true;

		var name = bindBackNode is ValueNode { Value: string literal } ? literal.Trim() : null;
		if (name is not null
			&& SyntaxFacts.IsValidIdentifier(name)
			&& SetPropertyHelpers.TryGetBindBackMethod(sourceType, name, _context.RootType as INamedTypeSymbol, _context.Compilation, out _))
		{
			bindBack = name;
			return true;
		}

		ReportedBindBackError = true;
		_context.ReportDiagnostic(Diagnostic.Create(Descriptors.BindBackMethodNotFound, GetLocation(bindBackNode, "BindBack"), name ?? "BindBack", sourceType.ToFQDisplayString()));
		return false;
	}

	public bool TryCompileBinding(ITypeSymbol sourceType, bool isTemplateBinding, out string? newBindingExpression, out Diagnostic? propertyNotFoundDiagnostic)
	{
		newBindingExpression = null;
		propertyNotFoundDiagnostic = null;

		string? bindBack = null;
		var bindBackSourceType = IsParentContextBinding && ReferencedBindingContextType is { } parentContextType
			? parentContextType
			: sourceType;
		if (!isTemplateBinding && !TryGetBindBack(bindBackSourceType, out bindBack))
			return false;

		var path = ParentContextPath ?? _path;
		var bindingMarkup = this;
		if (SetPropertyHelpers.TryGetExplicitBinding(path, bindBack, bindBackSourceType, _context.RootType, _context.Compilation,
			out var explicitBinding, out var analysis, out var error, IsParentContextBinding ? null : ReferencedBindingContextType,
			parentContextOwnerType: IsParentContextBinding ? sourceType : null,
			isSelfPath: IsSourceSelfPath || path.AsSpan().Trim(" .").IsEmpty, isBindingPath: true,
			lowerIndexerPath: bindBack is not null && path.IndexOf('[') >= 0
				? (text, parameter) => bindingMarkup.LowerIndexerPath(text, parameter, sourceType)
				: null))
		{
			if (error is not null || analysis.HasLocalCaptures)
			{
				ReportedBindBackError = true;
				_context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, GetLocation(_node),
					error ?? "Compiled Binding paths cannot capture page members. Use a C# XAML expression instead."));
				return false;
			}
			var explicitMethodName = $"CreateTypedBindingFrom_{_bindingExtension.ValueAccessor}";
			var extensionType = isTemplateBinding ? "TemplateBindingExtension" : "BindingExtension";
			var node = _node;
			var inlined = InlinedValues is not null;
			var setProperties = new[] { "Mode", "Converter", "ConverterParameter", "ConverterCulture", "StringFormat", "Source", "FallbackValue", "TargetNullValue" }
				.Where(property => node.HasProperty(property) && !(isTemplateBinding && (property == "ConverterCulture"
					// Inlined template bindings don't pass these values (see GetUsedInlinedParameters).
					|| (inlined && property is "Source" or "FallbackValue" or "TargetNullValue"))))
				.ToList();
			if (IsParentContextBinding && node.HasProperty("UpdateSourceEventName"))
				setProperties.Add("UpdateSourceEventName");
			string explicitParameters, explicitArguments;
			if (InlinedValues is { } explicitInlinedValues)
			{
				var used = InlinedParameters.Where(parameter => setProperties.Contains(parameter.Name)).ToList();
				explicitParameters = string.Join(", ", used.Select(p => $"{p.Type} {p.Parameter}"));
				explicitArguments = string.Join(", ", used.Select(p => explicitInlinedValues[p.Name]));
			}
			else
			{
				explicitParameters = $"global::Microsoft.Maui.Controls.Xaml.{extensionType} extension";
				explicitArguments = _bindingExtension.ValueAccessor;
			}
			var statements = new StringBuilder($"static global::Microsoft.Maui.Controls.BindingBase {explicitMethodName}({explicitParameters}) {{ var binding = {explicitBinding};");
			foreach (var property in setProperties)
				if (property != "Mode")
					statements.Append($" binding.{property} = {Access(property)};");
			if (isTemplateBinding)
				statements.Append(" binding.Source = global::Microsoft.Maui.Controls.RelativeBindingSource.TemplatedParent;");
			if (setProperties.Contains("Mode"))
				statements.Append(bindBack is null
					? $" binding.Mode = {Access("Mode")} == global::Microsoft.Maui.Controls.BindingMode.Default ? global::Microsoft.Maui.Controls.BindingMode.OneWay : {Access("Mode")};"
					: $" binding.Mode = {Access("Mode")};");
			statements.Append(" return binding; }");
			_context.AddLocalMethod(statements.ToString());
			newBindingExpression = $"{explicitMethodName}({explicitArguments})";
			return true;
		}

		if (!TryParsePath(
			ref sourceType,
			out ITypeSymbol? propertyType,
			out SetterOptions? setterOptions,
			out EquatableArray<IPathPart>? parsedPath,
			out propertyNotFoundDiagnostic)
			|| propertyType is null
			|| setterOptions is null
			|| !parsedPath.HasValue)
		{
			return false;
		}

		var binding = new BindingInvocationDescription(
			InterceptableLocation: null,
			SimpleLocation: null,
			SourceType: sourceType.CreateTypeDescription(enabledNullable: true),
			PropertyType: propertyType.CreateTypeDescription(enabledNullable: true),
			Path: parsedPath.Value,
			SetterOptions: setterOptions,
			NullableContextEnabled: true,
			MethodType: InterceptedMethodType.Create,
			IsPublic: false,
			RequiresAllUnsafeGetters: true);

		ILocalValue extVariable;
		if (!_context.Variables.TryGetValue(_node, out extVariable))
		{
			// This should not happen normally, but report a diagnostic instead of throwing
			_context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, GetLocation(_node), "BindingExtension not found"));
			return false;
		}

		var methodName = $"CreateTypedBindingFrom_{_bindingExtension.ValueAccessor}";

		// TODO emit #line info?

		var extensionTypeName = isTemplateBinding
			? "global::Microsoft.Maui.Controls.Xaml.TemplateBindingExtension"
			: "global::Microsoft.Maui.Controls.Xaml.BindingExtension";

		// Determine which properties were set in XAML
		var propertyFlags = BindingPropertyFlags.None;

		if (_node.HasProperty("Mode"))
			propertyFlags |= BindingPropertyFlags.Mode;
		if (_node.HasProperty("Converter"))
			propertyFlags |= BindingPropertyFlags.Converter;
		if (_node.HasProperty("ConverterParameter"))
			propertyFlags |= BindingPropertyFlags.ConverterParameter;
		if (_node.HasProperty("StringFormat"))
			propertyFlags |= BindingPropertyFlags.StringFormat;
		if (_node.HasProperty("Source") || isTemplateBinding)
			propertyFlags |= BindingPropertyFlags.Source;
		if (_node.HasProperty("FallbackValue"))
			propertyFlags |= BindingPropertyFlags.FallbackValue;
		if (_node.HasProperty("TargetNullValue"))
			propertyFlags |= BindingPropertyFlags.TargetNullValue;
		var hasConverterCulture = !isTemplateBinding && _node.HasProperty("ConverterCulture");
		var hasUpdateSourceEventName = IsParentContextBinding && !isTemplateBinding && _node.HasProperty("UpdateSourceEventName");

		//Generate the complete inline binding creation method
		using var stringWriter = new StringWriter();
		using var code = new IndentedTextWriter(stringWriter, "\t");

		const string ParametersPlaceholder = "\u0001PARAMETERS\u0001";
		code.WriteLine($"static global::Microsoft.Maui.Controls.BindingBase {methodName}({ParametersPlaceholder})");
		code.WriteLine("{");
		code.Indent++;

		// Setter initialization
		// If we can determine the exact binding mode at compile time, we can avoid generating the setter or avoid the ShouldUseSetter method.
		// If we cannot, we need to generate a ShouldUseSetter helper method.
		bool generateSetter = false;
		bool generateShouldUseSetter = false;
		bool isOneTime = false;
		if (_node.Properties.TryGetValue("Mode", out INode modeNode))
		{
			if (modeNode is ValueNode { Value: string literalMode })
			{
				var mode = NormalizeLiteralMode(literalMode);
				isOneTime = mode == "OneTime";
				generateSetter = mode switch
				{
					"OneWayToSource" => true,
					"TwoWay" => true,
					"Default" => true,
					"OneWay" => false,
					"OneTime" => false,
					_ => true, // unknown mode, be safe and generate the setter
				};

				if (bindBack is null)
					ReportIfSourceNotWritable(binding, sourceType, mode);
			}
			else
			{
				// There is Mono, but it doesn't have a static value -- check `extension.Mode` at runtime
				generateSetter = true;
				generateShouldUseSetter = true;
			}
		}
		else
		{
			// The user did not set the Mode property, so the binding mode is determined by the target bindable property and its default binding mode.
			// TODO: Ideally, we should be able to figure out what the default binding mode of the target property is and use that information here.
			//       Unfortunately, this seems rather difficult at this time. We might be able to do this for built-in MAUI controls at some later point,
			//       although it is unclear if that could be done in a reliable and future-proof way.
			//
			// Skip generating the binding if the property or field at the end of the path is read-only and a propagating the value from target to source
			// does not make any sense.
			generateSetter = binding.SetterOptions.IsWritable || bindBack is not null;
			generateShouldUseSetter = false;

			if (bindBack is null)
				ReportIfSourceNotWritable(binding, sourceType, mode: null);
		}

		// The lowered BindingContext path observes the owner, but "." must not replace its context.
		if (IsSourceSelfPath && bindBack is null)
		{
			generateSetter = false;
			generateShouldUseSetter = false;
		}

		code.Write($"global::System.Action<{binding.SourceType}, {binding.PropertyType}>? setter = ");
		if (generateSetter)
		{
			if (generateShouldUseSetter)
			{
				code.WriteLine("null;");
				code.WriteLine($"if (ShouldUseSetter({Access("Mode")}))");
				code.WriteLine("{");
				code.Indent++;
				code.Write("setter = ");
			}

			if (bindBack is not null)
			{
				if (IsParentContextBinding)
				{
					code.WriteLine("static (source, value) =>");
					code.WriteLine("{");
					code.Indent++;
					code.WriteLine($"if (source.BindingContext is {bindBackSourceType.ToFQDisplayString()} parentContext)");
					code.Indent++;
					code.WriteLine($"parentContext.{bindBack}(value);");
					code.Indent--;
					code.Indent--;
					code.WriteLine("};");
				}
				else
				{
					code.WriteLine($"static (source, value) => source.{bindBack}(value);");
				}
			}
			else if (binding.SetterOptions.IsWritable)
			{
				AppendSetterLambda(code, binding);
			}
			else if (_context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Internals.TypedBinding`2")
				?.GetMembers("ReadOnlySetter").Length > 0)
			{
				code.WriteLine($"global::Microsoft.Maui.Controls.Internals.TypedBinding<{binding.SourceType}, {binding.PropertyType}>.ReadOnlySetter;");
			}
			else
			{
				code.WriteLine("static (source, value) =>");
				code.WriteLine("{");
				code.Indent++;
				code.WriteLine("throw new global::System.InvalidOperationException(\"Cannot set value on the source object.\");");
				code.Indent--;
				code.WriteLine("};");
			}

			if (generateShouldUseSetter)
			{
				code.Indent--;
				code.WriteLine("}");
			}

			code.WriteLine();
		}
		else
		{
			code.WriteLine("null;");
		}

		// TypedBinding creation
		code.WriteLine($"return new global::Microsoft.Maui.Controls.Internals.TypedBinding<{binding.SourceType}, {binding.PropertyType}>(");
		code.Indent++;
		var targetNullValueExpression = isTemplateBinding || !propertyFlags.HasFlag(BindingPropertyFlags.TargetNullValue) ? null : Access("TargetNullValue");
		if (IsParentContextBinding)
			AppendParentContextGetter(code, binding);
		else
		{
			var argumentGuard = new MethodArgumentGuard("source");
			var expression = GenerateGetterExpression(binding, "source", targetNullValueExpression, argumentGuard);
			if (argumentGuard.HasChecks)
			{
				code.WriteLine("getter: source =>");
				code.WriteLine("{");
				code.Indent++;
				foreach (var line in argumentGuard.GetSetup().Split('\n'))
					code.WriteLine(line);
				code.WriteLine($"try {{ return ({expression}, true); }}");
				code.WriteLine($"{MethodArgumentGuard.Catch} {{ return (default!, false); }}");
				code.Indent--;
				code.WriteLine("},");
			}
			else
			{
				code.WriteLine($"getter: source => ({expression}, true),");
			}
		}
		code.WriteLine("setter,");
		if (isOneTime)
		{
			// A OneTime binding reads its path once and doesn't observe it, so the runtime never calls a subscriber.
			code.WriteLine("listenerCount: 0,");
			code.Write("subscriber: null");
		}
		else
		{
			BindingCodeWriter.AppendSubscriber(code, binding);
		}
		code.Write(")");
		code.Indent--;

		// Object initializer if any properties are set
		if (propertyFlags != BindingPropertyFlags.None || hasConverterCulture || hasUpdateSourceEventName)
		{
			code.WriteLine();
			code.WriteLine("{");
			code.Indent++;

			if (propertyFlags.HasFlag(BindingPropertyFlags.Mode))
				code.WriteLine($"Mode = {Access("Mode")},");
			if (propertyFlags.HasFlag(BindingPropertyFlags.Converter))
				code.WriteLine($"Converter = {Access("Converter")},");
			if (propertyFlags.HasFlag(BindingPropertyFlags.ConverterParameter))
				code.WriteLine($"ConverterParameter = {Access("ConverterParameter")},");
			if (hasConverterCulture)
				code.WriteLine($"ConverterCulture = {Access("ConverterCulture")},");
			if (propertyFlags.HasFlag(BindingPropertyFlags.StringFormat))
				code.WriteLine($"StringFormat = {Access("StringFormat")},");
			if (hasUpdateSourceEventName)
				code.WriteLine($"UpdateSourceEventName = {Access("UpdateSourceEventName")},");
			if (propertyFlags.HasFlag(BindingPropertyFlags.Source))
			{
				if (isTemplateBinding)
					code.WriteLine("Source = global::Microsoft.Maui.Controls.RelativeBindingSource.TemplatedParent,");
				else
					code.WriteLine($"Source = {Access("Source")},");
			}
			if (propertyFlags.HasFlag(BindingPropertyFlags.FallbackValue))
			{
				if (isTemplateBinding)
					code.WriteLine("FallbackValue = null,");
				else
					code.WriteLine($"FallbackValue = {Access("FallbackValue")},");
			}
			if (propertyFlags.HasFlag(BindingPropertyFlags.TargetNullValue))
			{
				if (isTemplateBinding)
					code.WriteLine("TargetNullValue = null,");
				else
					code.WriteLine($"TargetNullValue = {Access("TargetNullValue")},");
			}

			code.Indent--;
			code.WriteLine("};");
		}
		else
		{
			code.WriteLine(";");
		}

		if (generateShouldUseSetter)
		{
			code.WriteLine();

			// ShouldUseSetter helper
			code.WriteLine("[global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]");
			code.WriteLine("static bool ShouldUseSetter(global::Microsoft.Maui.Controls.BindingMode mode)");
			code.Indent++;
			code.WriteLine("=> mode == global::Microsoft.Maui.Controls.BindingMode.OneWayToSource");
			code.Indent++;
			code.WriteLine("|| mode == global::Microsoft.Maui.Controls.BindingMode.TwoWay");
			code.WriteLine("|| mode == global::Microsoft.Maui.Controls.BindingMode.Default;");
			code.Indent -= 2;
		}

		code.Indent--;
		code.WriteLine("}");

		string parameters, arguments;
		if (InlinedValues is { } inlinedValues)
		{
			var used = GetUsedInlinedParameters(propertyFlags, hasConverterCulture, isTemplateBinding, readsMode: generateShouldUseSetter).ToList();
			parameters = string.Join(", ", used.Select(p => $"{p.Type} {p.Parameter}"));
			arguments = string.Join(", ", used.Select(p => inlinedValues[p.Name]));
		}
		else
		{
			parameters = $"{extensionTypeName} extension";
			arguments = extVariable.ValueAccessor;
		}

		_context.AddLocalMethod(stringWriter.ToString().Replace(ParametersPlaceholder, parameters));
		newBindingExpression = $"{methodName}({arguments})";

		return true;
	}

	void AppendParentContextGetter(IndentedTextWriter code, BindingInvocationDescription binding)
	{
		code.WriteLine("getter: static source =>");
		code.WriteLine("{");
		code.Indent++;

		var expression = "source";
		var nextVariable = 0;
		var previousWasCast = false;
		var checks = new List<(string Expression, string Pattern, string Variable)>();
		var argumentGuard = new MethodArgumentGuard("source");

		void RequireValue(string pattern)
		{
			var variable = $"__path{nextVariable++}";
			checks.Add((expression, pattern, variable));
			expression = variable;
		}

		foreach (var part in binding.Path)
		{
			if (part is Cast cast)
			{
				RequireValue(cast.TargetType.GlobalName);
				previousWasCast = true;
			}
			else
			{
				var access = part;
				if (part is ConditionalAccess conditional)
				{
					if (!previousWasCast)
						RequireValue("{ }");
					access = conditional.Part;
				}
				expression = argumentGuard.Extend(expression, access);
				previousWasCast = false;
			}
		}

		if (IsSourceSelfPath)
			RequireValue(ReferencedBindingContextType!.CreateTypeDescription(enabledNullable: true).GlobalName);
		if (argumentGuard.HasChecks)
		{
			foreach (var line in argumentGuard.GetSetup().Split('\n'))
				code.WriteLine(line);
			code.WriteLine("try");
			code.WriteLine("{");
			code.Indent++;
		}
		foreach (var (receiver, pattern, variable) in checks)
		{
			code.WriteLine($"if ({receiver} is not {pattern} {variable})");
			code.Indent++;
			code.WriteLine("return (default!, false);");
			code.Indent--;
		}
		code.WriteLine($"return ({expression}, true);");
		if (argumentGuard.HasChecks)
		{
			code.Indent--;
			code.WriteLine("}");
			code.WriteLine($"{MethodArgumentGuard.Catch} {{ return (default!, false); }}");
		}
		code.Indent--;
		code.WriteLine("},");
	}

	string LowerIndexerPath(string path, string sourceParameter, ITypeSymbol sourceType)
	{
		if (!TryParsePath(ref sourceType, out _, out _, out var parsedPath, out _) || parsedPath is not { } parsed)
			return path;

		var parts = SplitPath(path.Trim('.', ' '));
		var pathPart = 0;
		for (var i = 0; i < parts.Count; i++)
		{
			var part = parts[i].Trim();
			var open = FindTopLevelIndexer(part);
			if (open < 0)
				continue;
			var close = part.IndexOf(']', open + 1);
			IndexAccess? index = null;
			while (pathPart < parsed.Length && index is null)
			{
				var access = parsed[pathPart++];
				index = (access is ConditionalAccess conditional ? conditional.Part : access) as IndexAccess;
			}
			if (close < 0 || index is null)
				return path;
			var receiver = open == 0 ? sourceParameter : part.Substring(0, open);
			parts[i] = AccessExpressionBuilder.ExtendExpression(receiver, index) + part.Substring(close + 1);
		}
		return string.Join(".", parts);
	}

	bool TryParsePath(
		ref ITypeSymbol sourceType,
		out ITypeSymbol? propertyType,
		out SetterOptions? setterOptions,
		out EquatableArray<IPathPart>? bindingPath,
		out Diagnostic? propertyNotFoundDiagnostic)
	{
		propertyType = sourceType;
		setterOptions = null;
		bindingPath = default;
		propertyNotFoundDiagnostic = null;

		var isNullable = false;
		var path = _path.Trim('.', ' ');
		var parts = SplitPath(path);
		var bindingPathParts = new List<IPathPart>();

		var previousPartType = sourceType;
		var previousPartIsNullable = sourceType.IsTypeNullable(enabledNullable: true);

		foreach (var part in parts)
		{
			var p = part.Trim().TrimEnd('?');
			string? indexArg = null;
			object? index = null;

			var lbIndex = FindTopLevelIndexer(p);
			if (lbIndex != -1)
			{
				var rbIndex = p.IndexOf(']', lbIndex);
				if (rbIndex == -1)
				{
					_context.ReportDiagnostic(Diagnostic.Create(Descriptors.BindingIndexerNotClosed, GetLocation(_node)));
					return false;
				}

				var argLength = rbIndex - lbIndex - 1;
				if (argLength == 0)
				{
					_context.ReportDiagnostic(Diagnostic.Create(Descriptors.BindingIndexerEmpty, GetLocation(_node)));
					return false;
				}

				indexArg = p.Substring(lbIndex + 1, argLength);

				p = p.Substring(0, lbIndex);
				p = p.Trim();
			}

			if (p.Length > 2 && p[0] == '(' && p[p.Length - 1] == ')')
			{
				if (!TryResolveAttachedProperty(p.Substring(1, p.Length - 2), previousPartType, InferredAttachedPropertySource && bindingPathParts.Count == 0,
					out var attachedOwner, out var attachedName, out var attachedType, out var attachedIsWritable, out var narrowerSourceType))
				{
					propertyNotFoundDiagnostic = Diagnostic.Create(Descriptors.BindingPropertyNotFound, GetLocation(_node), p, previousPartType.ToFQDisplayString());
					return false;
				}

				// Let TypedBinding reject incompatible contexts before reading or observing the property.
				if (narrowerSourceType is not null)
				{
					if (bindingPathParts.Count == 0)
						sourceType = narrowerSourceType;
					else
						bindingPathParts.Add(new Cast(narrowerSourceType.CreateTypeDescription(enabledNullable: false)));
				}

				var attachedIsNullable = attachedType.IsTypeNullable(enabledNullable: true);
				isNullable |= attachedIsNullable;

				IPathPart attachedAccess = new AttachedPropertyAccess(
					attachedOwner.CreateTypeDescription(enabledNullable: false),
					attachedName,
					attachedType.CreateTypeDescription(enabledNullable: true));
				if (previousPartIsNullable)
				{
					attachedAccess = new ConditionalAccess(attachedAccess);
					isNullable = true;
				}

				bindingPathParts.Add(attachedAccess);
				setterOptions = new SetterOptions(IsWritable: attachedIsWritable, AcceptsNullValue: attachedIsNullable);

				previousPartType = attachedType;
				previousPartIsNullable = attachedType.CanBeNullAtRuntime();
			}
			else if (p.EndsWith(")", StringComparison.Ordinal))
			{
				MethodCall? parsedMethod;
				ITypeSymbol? resultType;
				if (p.EndsWith("()", StringComparison.Ordinal) && p.IndexOf('<') < 0)
				{
					var methodName = p.Substring(0, p.Length - 2).Trim();
					var method = FindBindableMethod(previousPartType, methodName);
					resultType = method?.ReturnType;
					parsedMethod = resultType is null ? null : new MethodCall(methodName, resultType.CreateTypeDescription(enabledNullable: true));
				}
				else
				{
					var argumentSourceType = IsParentContextBinding && ReferencedBindingContextType is { } parentType
						? parentType
						: sourceType;
					parsedMethod = ParseMethodWithArguments(p, argumentSourceType, previousPartType, out resultType);
					if (parsedMethod is not null && IsParentContextBinding)
						parsedMethod = PrefixParentContextArguments(parsedMethod, bindingPathParts.Take(2).ToArray());
				}
				if (parsedMethod is null || resultType is null)
				{
					propertyNotFoundDiagnostic = Diagnostic.Create(Descriptors.BindingPropertyNotFound, GetLocation(_node), p, previousPartType.ToFQDisplayString());
					return false;
				}

				isNullable |= resultType.IsTypeNullable(enabledNullable: true);

				IPathPart methodCall = parsedMethod;
				if (previousPartIsNullable)
				{
					methodCall = new ConditionalAccess(methodCall);
					isNullable = true;
				}

				bindingPathParts.Add(methodCall);

				// A method result cannot be assigned.
				setterOptions = new SetterOptions(IsWritable: false, AcceptsNullValue: false);

				previousPartType = resultType;
				previousPartIsNullable = resultType.CanBeNullAtRuntime();
			}
			else if (p.Length > 0)
			{
				// Try to find property or infer from RelayCommand method or ObservableProperty attribute
				if (!previousPartType.TryGetProperty(p, _context, out var property, out var currentPropertyType, out var isAssumedWritable)
					|| currentPropertyType is null)
				{
					// Let the caller decide whether the source is known well enough to report this.
					propertyNotFoundDiagnostic = Diagnostic.Create(Descriptors.BindingPropertyNotFound, GetLocation(_node), p, previousPartType.ToFQDisplayString());
					return false;
				}

				// TODO: detect if the type is annotated or not
				var enabledNullable = true;
				// var enabledNullable = previousPartType.NullableAnnotation == NullableAnnotation.Annotated
				// 	|| previousPartType.GetAttributes().Any(a => a.AttributeClass?.ToFQDisplayString() == "global::System.Runtime.CompilerServices.NullableContextAttribute"
				// 		&& a.ConstructorArguments.Length == 1
				// 		&& a.ConstructorArguments[0].Value is int nullableContextValue
				// 		&& nullableContextValue > 0);
				var memberIsNullable = currentPropertyType.IsTypeNullable(enabledNullable);
				isNullable |= memberIsNullable;

				IPathPart memberAccess = new MemberAccess(p, currentPropertyType.IsValueType, MemberType: currentPropertyType.CreateTypeDescription(enabledNullable));
				if (previousPartIsNullable)
				{
					memberAccess = new ConditionalAccess(memberAccess);
					// Accessing a member through a possibly-null receiver produces a value
					// that can itself be null, so the overall binding value is nullable.
					isNullable = true;
				}

				bindingPathParts.Add(memberAccess);

				// Determine if the property is writable
				// ObservableProperty-generated properties are always writable (they have a public setter)
				bool isWritable = isAssumedWritable
					|| (property is not null
						&& property.SetMethod is not null
						&& property.SetMethod.IsPublic()
						&& !property.SetMethod.IsInitOnly
						&& !property.SetMethod.IsStatic);

				// TODO: do this only if it is the last part?
				setterOptions = new SetterOptions(
					IsWritable: isWritable,
					AcceptsNullValue: memberIsNullable);

				previousPartType = currentPropertyType;
				// A reference type (or nullable value type) can be null at runtime regardless of its
				// nullable annotation, so treat it as nullable for null-conditional access of the next
				// part. This keeps generated bindings null-tolerant like runtime bindings.
				previousPartIsNullable = currentPropertyType.CanBeNullAtRuntime();

				// {Binding BindingContext.X, Source={x:Reference e}}: BindingContext is typed as object, so cast it
				// to the referenced element's x:DataType. The `as` cast keeps the getter null-safe if it doesn't match.
				if (bindingPathParts.Count == 1
					&& indexArg is null
					&& p == "BindingContext"
					&& parts.Count > 1
					&& ReferencedBindingContextType is ITypeSymbol bindingContextType
					&& currentPropertyType.SpecialType == SpecialType.System_Object)
				{
					bindingPathParts.Add(new Cast(bindingContextType.CreateTypeDescription(enabledNullable)));
					previousPartType = bindingContextType;
					previousPartIsNullable = true;
					isNullable = true;
				}
			}

			if (indexArg != null)
			{
				index = indexArg;

				// For arrays, use the element type directly without trying to find an indexer
				if (previousPartType is IArrayTypeSymbol arrayType)
				{
					if (!int.TryParse(indexArg, out int indexArgInt))
					{
						_context.ReportDiagnostic(Diagnostic.Create(Descriptors.BindingIndexerTypeUnsupported, GetLocation(_node), previousPartType.ToFQDisplayString()));
						return false;
					}
					index = indexArgInt;

					IPathPart indexAccess = new IndexAccess("", index, arrayType.ElementType.IsValueType, IsArrayElement: true, ResultType: arrayType.ElementType.CreateTypeDescription(enabledNullable: true));
					if (previousPartIsNullable)
					{
						indexAccess = new ConditionalAccess(indexAccess);
						isNullable = true;
					}
					bindingPathParts.Add(indexAccess);

					previousPartType = arrayType.ElementType;
					previousPartIsNullable = previousPartType.CanBeNullAtRuntime();

					setterOptions = new SetterOptions(
						IsWritable: true, // arrays are writable by index
						AcceptsNullValue: previousPartType.IsTypeNullable(enabledNullable: true));
				}
				else
				{
					// For constructed generic types, we need to check the OriginalDefinition for the DefaultMemberAttribute
					var typeToCheckForAttribute = previousPartType is INamedTypeSymbol namedType && namedType.IsGenericType
						? namedType.OriginalDefinition
						: previousPartType;
					var defaultMemberAttribute = typeToCheckForAttribute.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToFQDisplayString() == "global::System.Reflection.DefaultMemberAttribute");
					var indexerName = defaultMemberAttribute?.ConstructorArguments.FirstOrDefault().Value as string ?? "Item";

					// For indexer lookup, we also need to search properties that are indexers (have parameters)
					// The indexer may be declared directly on the type or inherited from interfaces
					IPropertySymbol? indexer = null;
					if (int.TryParse(indexArg, out int indexArgInt))
					{
						index = indexArgInt;
						indexer = previousPartType
							.GetAllProperties(indexerName, _context)
							.FirstOrDefault(property =>
								property.GetMethod != null
								&& !property.GetMethod.IsStatic
								&& property.Parameters.Length == 1
								&& property.Parameters[0].Type.SpecialType == SpecialType.System_Int32);

						// If not found by name, try to find any indexer with int parameter (for cases where DefaultMemberAttribute is missing or different)
						// But prefer indexers that are not from non-generic interfaces like IList (which returns object)
						indexer ??= previousPartType
							.GetAllProperties(_context)
							.Where(property =>
								property.IsIndexer
								&& property.GetMethod != null
								&& !property.GetMethod.IsStatic
								&& property.Parameters.Length == 1
								&& property.Parameters[0].Type.SpecialType == SpecialType.System_Int32)
							.OrderByDescending(p => p.Type.SpecialType != SpecialType.System_Object) // Prefer non-object return types
							.FirstOrDefault();
					}

					indexer ??= previousPartType
						.GetAllProperties(indexerName, _context)
						.FirstOrDefault(property =>
							property.GetMethod != null
							&& !property.GetMethod.IsStatic
							&& property.Parameters.Length == 1
							&& property.Parameters[0].Type.SpecialType == SpecialType.System_String);

					// Fallback: try to find any indexer with string parameter, preferring non-object return types
					indexer ??= previousPartType
						.GetAllProperties(_context)
						.Where(property =>
							property.IsIndexer
							&& property.GetMethod != null
							&& !property.GetMethod.IsStatic
							&& property.Parameters.Length == 1
							&& property.Parameters[0].Type.SpecialType == SpecialType.System_String)
						.OrderByDescending(p => p.Type.SpecialType != SpecialType.System_Object)
						.FirstOrDefault();

					// Try enum indexer before object: Dictionary<TEnum,TValue> also implements the non-generic
					// IDictionary (object indexer), which would otherwise match first and generate incorrect code.
					indexer ??= previousPartType
						.GetAllProperties(indexerName, _context)
						.FirstOrDefault(property =>
							property.GetMethod != null
							&& !property.GetMethod.IsStatic
							&& property.Parameters.Length == 1
							&& property.Parameters[0].Type.TypeKind == TypeKind.Enum);

					// Fallback: try to find any indexer with enum parameter.
					// Uses broad GetAllProperties (no name filter) to handle source-defined types
					// where GetMembers(name) misses indexers (source IPropertySymbol.Name is "this[]",
					// not the indexer metadata name). Consistent with int/string/object second fallbacks.
					indexer ??= previousPartType
						.GetAllProperties(_context)
						.FirstOrDefault(property =>
							property.IsIndexer
							&& property.GetMethod != null
							&& !property.GetMethod.IsStatic
							&& property.Parameters.Length == 1
							&& property.Parameters[0].Type.TypeKind == TypeKind.Enum);

					indexer ??= previousPartType
						.GetAllProperties(indexerName, _context)
						.FirstOrDefault(property =>
							property.GetMethod != null
							&& !property.GetMethod.IsStatic
							&& property.Parameters.Length == 1
							&& property.Parameters[0].Type.SpecialType == SpecialType.System_Object);

					// Fallback: try to find any indexer with object parameter
					indexer ??= previousPartType
						.GetAllProperties(_context)
						.FirstOrDefault(property =>
							property.IsIndexer
							&& property.GetMethod != null
							&& !property.GetMethod.IsStatic
							&& property.Parameters.Length == 1
							&& property.Parameters[0].Type.SpecialType == SpecialType.System_Object);

					if (indexer is not null)
					{
						// Use MetadataName because for indexers with [IndexerName("CustomName")], the
						// Name property is "this[]" but MetadataName is "CustomName" which is what
						// PropertyChanged events use (e.g., "CustomName[3]" not "this[][3]")
						// If the indexer parameter is an enum, use the fully qualified enum member wrapped in EnumIndex
						if (indexer.Parameters[0].Type.TypeKind == TypeKind.Enum)
						{
							var enumType = indexer.Parameters[0].Type;
							var enumMember = enumType.GetMembers()
								.OfType<IFieldSymbol>()
								.FirstOrDefault(f => f.IsStatic && f.Name == indexArg);
							if (enumMember != null)
							{
								index = new EnumIndex($"{enumType.ToFQDisplayString()}.{indexArg}");
							}
							else
							{
								_context.ReportDiagnostic(Diagnostic.Create(Descriptors.BindingPropertyNotFound, GetLocation(_node), indexArg, enumType.ToFQDisplayString()));
								return false;
							}
						}

						var actualIndexerName = indexer.MetadataName;
						IPathPart indexAccess = new IndexAccess(actualIndexerName, index, indexer.Type.IsValueType, ResultType: indexer.Type.CreateTypeDescription(enabledNullable: true));
						if (previousPartIsNullable)
						{
							indexAccess = new ConditionalAccess(indexAccess);
							isNullable = true;
						}
						bindingPathParts.Add(indexAccess);

						previousPartType = indexer.Type;
						previousPartIsNullable = previousPartType.CanBeNullAtRuntime();

						setterOptions = new SetterOptions(
							IsWritable: indexer.SetMethod != null && indexer.SetMethod.IsPublic() && !indexer.SetMethod.IsStatic,
							AcceptsNullValue: previousPartType.IsTypeNullable(enabledNullable: true));
					}
					else
					{
						_context.ReportDiagnostic(Diagnostic.Create(Descriptors.BindingIndexerTypeUnsupported, GetLocation(_node), previousPartType.ToFQDisplayString()));
						return false;
					}
				}
			}
		}

		if (bindingPathParts.Count == 0)
		{
			// Handle self-binding case (path is "." or empty after splitting)
			// For self-bindings, the property type is the source type itself
			// and there's no property to set, so we mark it as not writable
			setterOptions = new SetterOptions(
				IsWritable: false,
				AcceptsNullValue: sourceType.IsTypeNullable(enabledNullable: true));
		}

		// After the loop, update propertyType to the type of the last property in the path
		// For self-bindings (empty path), propertyType remains as sourceType
		propertyType = previousPartType;

		if (setterOptions is { IsWritable: true } && PathParser.SetterMutatesNonVariable(bindingPathParts))
		{
			setterOptions = setterOptions with { IsWritable = false };
		}

		// Apply nullable annotation if any part of the path introduces nullability
		// For reference types, mark as nullable so the TypedBinding signature is correct
		// For value types, we don't mark as nullable here because GenerateGetterExpression
		// will add ?? default fallback for non-nullable value types with conditional access
		if (isNullable && !propertyType.IsValueType)
		{
			propertyType = propertyType.WithNullableAnnotation(NullableAnnotation.Annotated);
		}

		bindingPath = new EquatableArray<IPathPart>(bindingPathParts.ToArray());
		return true;
	}

	// Dots inside C# arguments, generic type names and literal index keys are not path separators.
	static List<string> SplitPath(string path)
	{
		var parts = new List<string>();
		var start = 0;
		var offset = 0;
		while (offset < path.Length)
		{
			var nextOffset = path.Length;
			foreach (var token in GetTopLevelPathSeparators(path.Substring(offset)))
			{
				if (token.IsKind(SyntaxKind.OpenBracketToken))
				{
					// Legacy binding indexers consume raw text up to the first ']'. Lex again
					// after it so even a C# quote or comment opener in the key stays literal.
					var close = path.IndexOf(']', offset + token.Span.End);
					if (close >= 0)
						nextOffset = close + 1;
					break;
				}
				var end = offset + token.SpanStart;
				if (end > start)
					parts.Add(path.Substring(start, end - start));
				start = offset + token.Span.End;
			}
			offset = nextOffset;
		}
		if (start < path.Length)
			parts.Add(path.Substring(start));
		return parts;
	}

	static int FindTopLevelIndexer(string part)
	{
		foreach (var token in GetTopLevelPathSeparators(part))
			if (token.IsKind(SyntaxKind.OpenBracketToken))
				return token.SpanStart;
		return -1;
	}

	static IEnumerable<SyntaxToken> GetTopLevelPathSeparators(string part)
	{
		var parenDepth = 0;
		var genericDepth = 0;
		foreach (var token in SyntaxFactory.ParseTokens(part))
		{
			switch (token.Kind())
			{
				case SyntaxKind.OpenParenToken:
					parenDepth++;
					break;
				case SyntaxKind.CloseParenToken:
					parenDepth--;
					break;
				case SyntaxKind.LessThanToken when parenDepth == 0:
					genericDepth++;
					break;
				case SyntaxKind.GreaterThanToken or SyntaxKind.GreaterThanGreaterThanToken
					or SyntaxKind.GreaterThanGreaterThanGreaterThanToken when parenDepth == 0:
					genericDepth -= token.Span.Length;
					break;
				case SyntaxKind.DotToken or SyntaxKind.OpenBracketToken when parenDepth == 0 && genericDepth == 0:
					yield return token;
					break;
			}
		}
	}

	MethodCall? ParseMethodWithArguments(string text, ITypeSymbol sourceType, ITypeSymbol receiverType, out ITypeSymbol? resultType)
	{
		resultType = null;
		if (SyntaxFactory.ParseExpression(text) is not InvocationExpressionSyntax { Expression: SimpleNameSyntax } invocation)
			return null;

		var sourceCompilation = _context.Compilation;
		// Let C# resolve overloads, conversions and closed generic arguments, then reuse the
		// lambda path parser instead of maintaining different method rules for XAML paths.
		var arguments = invocation.ArgumentList.Arguments.Select(argument => argument.WithExpression(
			SyntaxFactory.ParseExpression(ExpressionAnalyzer.TransformRootIdentifiers(argument.Expression.ToString(),
				"source", sourceType, new HashSet<string>(), sourceCompilation))));
		var call = $"receiver.{invocation.Expression}{invocation.ArgumentList.WithArguments(SyntaxFactory.SeparatedList(arguments))}";
		var sourceName = sourceType.ToFQDisplayString();
		var receiverName = receiverType.ToFQDisplayString();
		var ns = sourceType.ContainingNamespace.IsGlobalNamespace ? "" : $"namespace {MemberResolver.GetContainingNamespace(sourceType)} {{";
		var closeNamespace = sourceType.ContainingNamespace.IsGlobalNamespace ? "" : "}";
		var code = $$"""
			#nullable enable
			{{ns}}
			internal static class __MauiBindingArgumentProbe
			{
				static global::System.Func<{{sourceName}}, {{receiverName}}, object?> Getter =
					static ({{sourceName}} source, {{receiverName}} receiver) => {{call}};
			}
			{{closeNamespace}}
			""";
		var options = sourceCompilation.SyntaxTrees.FirstOrDefault()?.Options as CSharpParseOptions;
		var tree = CSharpSyntaxTree.ParseText(code, options);
		var compilation = sourceCompilation.AddSyntaxTrees(tree);
		var model = compilation.GetSemanticModel(tree);
		var getter = tree.GetRoot().DescendantNodes().OfType<FieldDeclarationSyntax>()
			.SelectMany(static field => field.Declaration.Variables)
			.FirstOrDefault(static variable => variable.Identifier.ValueText == "Getter");
		if (getter?.Initializer?.Value is not LambdaExpressionSyntax { ExpressionBody: InvocationExpressionSyntax expression })
			return null;
		if (model.GetSymbolInfo(expression).Symbol is not IMethodSymbol method)
			return null;

		var parsed = PathParser.ParseInvocation(model, expression);
		if (parsed.HasDiagnostics)
			return null;

		resultType = method.ReturnType;
		return parsed.Value;
	}

	static MethodCall PrefixParentContextArguments(MethodCall method, IReadOnlyList<IPathPart> prefix)
	{
		if (method.Arguments.Length == 0)
			return method;

		var arguments = method.Arguments.Select(argument =>
		{
			if (argument.Constant is not null)
				return argument;

			var path = argument.Path.Select(RewriteNestedMethod).ToArray();
			if (path.Length > 0 && path[0] is MemberAccess or IndexAccess or MethodCall)
				path[0] = new ConditionalAccess(path[0]);
			return argument with { Path = new EquatableArray<IPathPart>(prefix.Concat(path).ToArray()) };
		}).ToArray();

		return method with { Arguments = new EquatableArray<MethodArgument>(arguments) };

		IPathPart RewriteNestedMethod(IPathPart part) => part switch
		{
			MethodCall nested => PrefixParentContextArguments(nested, prefix),
			ConditionalAccess { Part: MethodCall nested } => new ConditionalAccess(PrefixParentContextArguments(nested, prefix)),
			_ => part,
		};
	}

	// Resolves "(Type.Property)" or "(prefix:Type.Property)" to an attached bindable property readable on receiverType.
	bool TryResolveAttachedProperty(
		string member,
		ITypeSymbol receiverType,
		bool inferredReceiver,
		out INamedTypeSymbol ownerType,
		out string propertyName,
		out ITypeSymbol propertyType,
		out bool isWritable,
		out ITypeSymbol? narrowerReceiverType)
	{
		ownerType = null!;
		propertyType = null!;
		isWritable = false;
		narrowerReceiverType = null;

		member = member.Trim();
		var lastDot = member.LastIndexOf('.');
		propertyName = lastDot < 0 ? string.Empty : member.Substring(lastDot + 1).Trim();
		if (lastDot <= 0 || !SyntaxFacts.IsValidIdentifier(propertyName))
			return false;

		var typeName = member.Substring(0, lastDot).Trim();
		var colon = typeName.IndexOf(':');
		var prefix = colon < 0 ? string.Empty : typeName.Substring(0, colon);
		typeName = typeName.Substring(colon + 1);
		if (_node.NamespaceResolver?.LookupNamespace(prefix) is not string namespaceUri
			|| !new XmlType(namespaceUri, typeName, null).TryResolveTypeSymbol(null, _context.Compilation, _context.XmlnsCache, _context.TypeCache, out var owner)
			|| owner is null)
			return false;

		var bindableObjectType = _context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.BindableObject");
		var bindablePropertyType = _context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.BindableProperty");
		var isObjectReceiver = receiverType is INamedTypeSymbol { SpecialType: SpecialType.System_Object };
		if (bindableObjectType is null || (!isObjectReceiver && !receiverType.InheritsFrom(bindableObjectType, _context)))
			return false;

		var name = propertyName;
		var context = _context;
		var field = owner.GetAllFields($"{name}Property", context).FirstOrDefault(f =>
			f.IsStatic && f.DeclaredAccessibility == Accessibility.Public && SymbolEqualityComparer.Default.Equals(f.Type, bindablePropertyType));
		if (field is null)
			return false;

		// Attached properties expose their value type through the static Get{Name} accessor.
		var getters = owner.GetAllMethods($"Get{name}", context).Where(m =>
			m is { IsStatic: true, DeclaredAccessibility: Accessibility.Public, ReturnsVoid: false, Parameters.Length: 1 });
		var getter = getters.FirstOrDefault(m =>
			receiverType.InheritsFrom(m.Parameters[0].Type, context) || receiverType.Implements(m.Parameters[0].Type));
		if (getter is null && (inferredReceiver || isObjectReceiver))
		{
			var narrowerGetters = getters.Where(m => !m.IsGenericMethod && m.Parameters[0].Type.InheritsFrom(bindableObjectType, context)).Take(2).ToArray();
			if (narrowerGetters.Length == 1)
			{
				getter = narrowerGetters[0];
				narrowerReceiverType = getter.Parameters[0].Type;
			}
		}
		if (getter is null)
			return false;

		ownerType = owner;
		propertyType = getter.ReturnType;
		// Read-only attached properties are created from a BindablePropertyKey and can't be set through SetValue.
		isWritable = !owner.GetAllFields($"{name}PropertyKey", _context).Any();
		return true;
	}

	// Parameterless non-generic calls do not need a semantic probe.
	IMethodSymbol? FindBindableMethod(ITypeSymbol type, string name)
	{
		var compilation = _context.Compilation;
		return type.GetAllMethods(name, _context).FirstOrDefault(m =>
			m is
			{
				MethodKind: MethodKind.Ordinary,
				IsStatic: false,
				IsGenericMethod: false,
				Parameters.Length: 0,
				ReturnsVoid: false,
				ReturnsByRef: false,
				ReturnsByRefReadonly: false,
			}
			// Interface members are only invocable through a class or struct receiver when implemented implicitly,
			// in which case the implementation is found on the type itself.
			&& (m.ContainingType.TypeKind != TypeKind.Interface || type.TypeKind is TypeKind.Interface or TypeKind.TypeParameter)
			&& compilation.IsSymbolAccessibleWithin(m, compilation.Assembly));
	}

	string GenerateGetterLambda(BindingInvocationDescription binding, string? targetNullValueExpression)
	{
		return $"static source => {GenerateGetterExpression(binding, sourceVariableName: "source", targetNullValueExpression)}";
	}

	string GenerateGetterExpression(
		BindingInvocationDescription binding,
		string sourceVariableName,
		string? targetNullValueExpression = null,
		MethodArgumentGuard? argumentGuard = null)
	{
		string expression = sourceVariableName;
		bool forceConditionalAccessToNextPart = false;
		bool hasConditionalAccess = false;

		foreach (var part in binding.Path)
		{
			// Note: AccessExpressionBuilder will happily call unsafe accessors and it expects them to be available.
			// By calling BindingCodeWriter.GenerateBindingMethod(...), we are ensuring that the unsafe accessors are available.
			var access = MaybeWrapInConditionalAccess(part, forceConditionalAccessToNextPart);
			expression = argumentGuard?.Extend(expression, access) ?? AccessExpressionBuilder.ExtendExpression(expression, access);
			// A cast or a parenthesized attached-property read ends the conditional chain.
			forceConditionalAccessToNextPart = part is Cast or ConditionalAccess { Part: AttachedPropertyAccess };
			hasConditionalAccess |= forceConditionalAccessToNextPart || part is ConditionalAccess;
		}

		if (hasConditionalAccess && binding.PropertyType is { IsValueType: true, IsNullable: false })
		{
			// for non-nullable value types with conditional access in the path, we need to unwrap the getter result
			// with fallback to either the target null value or default
			if (targetNullValueExpression is not null)
			{
				var nullablePropertyType = binding.PropertyType with { IsNullable = true };
				expression = $"{expression} ?? {targetNullValueExpression} as {nullablePropertyType}";
			}

			expression = $"{expression} ?? default";
		}

		return expression;

		static IPathPart MaybeWrapInConditionalAccess(IPathPart part, bool forceConditionalAccessToNextPart)
			=> (forceConditionalAccessToNextPart, part) switch
			{
				(true, MemberAccess memberAccess) => new ConditionalAccess(memberAccess),
				(true, IndexAccess indexAccess) => new ConditionalAccess(indexAccess),
				(true, MethodCall methodCall) => new ConditionalAccess(methodCall),
				(true, AttachedPropertyAccess attached) => new ConditionalAccess(attached),
				_ => part,
			};
	}

	void AppendSetterLambda(IndentedTextWriter code, BindingInvocationDescription binding, string terminator = ";", bool castValue = false)
	{
		code.Write("static (source, value) =>");
		code.WriteLine();
		code.WriteLine("{");
		code.Indent++;

		var assignedValueExpression = "value";

		// The target holds a value of a supertype of the source property: only an instance of the property's type, or null,
		// is written back, as a TypedBinding does.
		if (castValue)
		{
			code.WriteLine($"if (value is not (null or {binding.PropertyType.GlobalName}))");
			using (PrePost.NewBlock(code))
			{
				code.WriteLine("return;");
			}
		}

		// TProperty can be nullable either because the final member is declared nullable
		// (AcceptsNullValue) or because null-conditional access somewhere in the path widened it.
		// In the latter case the final member is declared non-nullable, but NRT annotations are not
		// enforced at runtime: runtime bindings write null through to the source, so
		// dropping the assignment here would silently break two-way bindings (e.g. clearing a
		// selection). Only non-nullable *value* types genuinely cannot be assigned null.
		if (binding.PropertyType.IsNullable && !binding.SetterOptions.AcceptsNullValue)
		{
			if (binding.PropertyType.IsValueType)
			{
				code.WriteLine("if (!value.HasValue)");
				using (PrePost.NewBlock(code))
				{
					code.WriteLine("return;");
				}
				assignedValueExpression = "value.Value";
			}
			else
			{
				assignedValueExpression = "value!";
			}
		}

		// Runtime bindings write null through to the source, as above.
		if (castValue)
		{
			assignedValueExpression = binding.PropertyType.IsNullable && binding.SetterOptions.AcceptsNullValue
				? $"({binding.PropertyType})value"
				: $"({binding.PropertyType.GlobalName})value!";
		}

		var argumentGuard = new MethodArgumentGuard("source");
		var setter = Setter.From(binding.Path, "source", assignedValueExpression, guardDereferences: true, argumentGuard);
		if (argumentGuard.HasChecks)
		{
			foreach (var line in argumentGuard.GetSetup().Split('\n'))
				code.WriteLine(line);
			code.WriteLine("try");
			code.WriteLine("{");
			code.Indent++;
		}
		if (setter.PatternMatchingExpressions.Length > 0)
		{
			code.Write("if (");

			for (int i = 0; i < setter.PatternMatchingExpressions.Length; i++)
			{
				if (i > 0)
				{
					code.WriteLine();
					code.Write("&& ");
				}
				code.Write(setter.PatternMatchingExpressions[i]);
			}

			code.WriteLine(")");
			code.WriteLine("{");
			code.Indent++;
			code.WriteLine(setter.AssignmentStatement);
			foreach (var copyBackStatement in setter.CopyBackStatements)
			{
				code.WriteLine(copyBackStatement);
			}
			code.Indent--;
			code.WriteLine("}");
		}
		else
		{
			code.WriteLine(setter.AssignmentStatement);
			foreach (var copyBackStatement in setter.CopyBackStatements)
			{
				code.WriteLine(copyBackStatement);
			}
		}

		if (argumentGuard.HasChecks)
		{
			code.Indent--;
			code.WriteLine("}");
			code.WriteLine($"{MethodArgumentGuard.Catch} {{ }}");
		}
		code.Indent--;
		code.WriteLine("}" + terminator);
	}
}

internal static class ElementNodeExtensions
{
	public static bool HasProperty(this ElementNode node, string propertyName)
		=> node.Properties.TryGetValue(propertyName, out _);
}
