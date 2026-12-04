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
		InlinedValues = null;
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
	/// The x:DataType of the element referenced by <c>Source={x:Reference}</c>, if known. When set, a leading
	/// <c>BindingContext</c> path part is followed by a cast to this type so the rest of the path can be compiled.
	/// </summary>
	public ITypeSymbol? ReferencedBindingContextType { get; set; }

	// XAML enum conversion emits default for an empty literal and trims named enum members.
	private static string NormalizeLiteralMode(string mode)
		=> mode.Length == 0 ? "Default" : mode.Trim();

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

	public bool TryCompileBinding(ITypeSymbol sourceType, bool isTemplateBinding, out string? newBindingExpression, out Diagnostic? propertyNotFoundDiagnostic, IFieldSymbol? targetProperty = null, ITypeSymbol? targetPropertyType = null)
	{
		newBindingExpression = null;
		propertyNotFoundDiagnostic = null;

		string? bindBack = null;
		if (!isTemplateBinding && !TryGetBindBack(sourceType, out bindBack))
			return false;

		if (!TryParsePath(
			sourceType,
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

		var hasMode = _node.Properties.TryGetValue("Mode", out INode modeNode);
		var literalMode = modeNode is ValueNode { Value: string modeText } ? NormalizeLiteralMode(modeText) : null;
		if (bindBack is null && (!hasMode || literalMode is not null))
			ReportIfSourceNotWritable(binding, sourceType, literalMode);

		//Generate the complete inline binding creation method
		using var stringWriter = new StringWriter();
		using var code = new IndentedTextWriter(stringWriter, "\t");

		const string ParametersPlaceholder = "\u0001PARAMETERS\u0001";
		code.WriteLine($"static global::Microsoft.Maui.Controls.BindingBase {methodName}({ParametersPlaceholder})");
		code.WriteLine("{");
		code.Indent++;

		var targetNullValueExpression = isTemplateBinding || !propertyFlags.HasFlag(BindingPropertyFlags.TargetNullValue) ? null : Access("TargetNullValue");

		// When the binding only writes to the target, its getter converts the value to the type of the target property,
		// so the runtime neither looks up the conversion nor converts the value: a BindableProperty<T> target takes it unboxed.
		// A BindBack method takes the value in the type of the source: the binding keeps that type.
		if (bindBack is null && TryGetTargetConversion(binding, propertyType, propertyFlags, hasConverterCulture, targetProperty, targetPropertyType, out var convertedType, out var convertedGetter, out var convertedWriteBack, out var convertedFlags, out var checkDefaultMode, out var convertedIsOneTime))
		{
			if (checkDefaultMode)
			{
				code.WriteLine($"if ({targetProperty!.ToFQDisplayString()}.DefaultBindingMode is global::Microsoft.Maui.Controls.BindingMode.OneWay or global::Microsoft.Maui.Controls.BindingMode.OneTime)");
				code.WriteLine("{");
				code.Indent++;
			}

			var convertedSetter = "setter: null";
			if (convertedWriteBack is not null)
			{
				// The value of the target is converted back to the type of the source the way the runtime would.
				code.Write($"global::System.Action<{binding.SourceType}, {convertedType}> convertedSetter = ");
				AppendSetterLambda(code, binding, prologue: convertedWriteBack, isWritable: binding.SetterOptions.IsWritable);
				code.WriteLine();
				convertedSetter = "setter: convertedSetter";
			}

			AppendTypedBindingCreation(code, binding, convertedType!, convertedGetter!, convertedSetter, convertedIsOneTime, convertedFlags, hasConverterCulture, isTemplateBinding, conversionLambda: null);

			if (checkDefaultMode)
			{
				code.Indent--;
				code.WriteLine("}");
				code.WriteLine();
			}
			else
			{
				code.Indent--;
				code.WriteLine("}");
				newBindingExpression = AddBindingMethod(stringWriter.ToString(), ParametersPlaceholder, methodName, convertedFlags, hasConverterCulture, isTemplateBinding, readsMode: false, extensionTypeName, extVariable);
				return true;
			}
		}

		// Setter initialization
		// If we can determine the exact binding mode at compile time, we can avoid generating the setter or avoid the ShouldUseSetter method.
		// If we cannot, we need to generate a ShouldUseSetter helper method.
		bool generateSetter = false;
		bool generateShouldUseSetter = false;
		bool isOneTime = false;
		if (hasMode)
		{
			if (literalMode is string mode)
			{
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
				code.WriteLine($"static (source, value) => source.{bindBack}(value);");
			}
			else if (binding.SetterOptions.IsWritable)
			{
				AppendSetterLambda(code, binding);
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
		// The binding keeps the type of its source: values that need a conversion (from the source, or the result of its
		// value converter) are converted at runtime, by a conversion generated here rather than looked up.
		string? conversionLambda = null;
		if (targetPropertyType is not null
			&& (propertyFlags.HasFlag(BindingPropertyFlags.Converter) || !SymbolEqualityComparer.Default.Equals(propertyType, targetPropertyType)))
			conversionLambda = TargetTypeConversion.TryCreateConversionLambda(targetPropertyType, _context.Compilation, propertyType);

		AppendTypedBindingCreation(code, binding, binding.PropertyType.ToString(), GenerateGetterExpression(binding, sourceVariableName: "source", targetNullValueExpression), "setter", isOneTime, propertyFlags, hasConverterCulture, isTemplateBinding, conversionLambda);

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

		newBindingExpression = AddBindingMethod(stringWriter.ToString(), ParametersPlaceholder, methodName, propertyFlags, hasConverterCulture, isTemplateBinding, readsMode: generateShouldUseSetter, extensionTypeName, extVariable);

		return true;
	}

	// Adds the generated binding method, with the parameters it reads, and returns the expression that calls it.
	string AddBindingMethod(string method, string parametersPlaceholder, string methodName, BindingPropertyFlags flags, bool hasConverterCulture, bool isTemplateBinding, bool readsMode, string extensionTypeName, ILocalValue extVariable)
	{
		string parameters, arguments;
		if (InlinedValues is { } inlinedValues)
		{
			var used = GetUsedInlinedParameters(flags, hasConverterCulture, isTemplateBinding, readsMode).ToList();
			parameters = string.Join(", ", used.Select(p => $"{p.Type} {p.Parameter}"));
			arguments = string.Join(", ", used.Select(p => inlinedValues[p.Name]));
		}
		else
		{
			parameters = $"{extensionTypeName} extension";
			arguments = extVariable.ValueAccessor;
		}

		_context.AddLocalMethod(method.Replace(parametersPlaceholder, parameters));
		return $"{methodName}({arguments})";
	}

	bool TryParsePath(
		ITypeSymbol sourceType,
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

			if (p.EndsWith(")", StringComparison.Ordinal))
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
					parsedMethod = ParseMethodWithArguments(p, sourceType, previousPartType, out resultType);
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
					// Don't emit directly — let the caller decide whether to report this.
					// For x:Reference bindings, the caller silently falls back to runtime.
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

	void AppendTypedBindingCreation(IndentedTextWriter code, BindingInvocationDescription binding, string propertyType, string getterExpression, string setterExpression, bool isOneTime, BindingPropertyFlags propertyFlags, bool hasConverterCulture, bool isTemplateBinding, string? conversionLambda)
	{
		code.WriteLine($"{(conversionLambda is null ? "return" : "var __binding =")} new global::Microsoft.Maui.Controls.Internals.TypedBinding<{binding.SourceType}, {propertyType}>(");
		code.Indent++;
		code.WriteLine($"getter: source => ({getterExpression}, true),");
		code.WriteLine($"{setterExpression},");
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
		if (propertyFlags != BindingPropertyFlags.None || hasConverterCulture)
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

		if (conversionLambda is not null)
		{
			code.WriteLine($"global::Microsoft.Maui.Controls.Internals.TargetValueConversion.SetConversion(__binding, {conversionLambda});");
			code.WriteLine("return __binding;");
		}
	}

	bool TryGetTargetConversion(
		BindingInvocationDescription binding,
		ITypeSymbol propertyType,
		BindingPropertyFlags propertyFlags,
		bool hasConverterCulture,
		IFieldSymbol? targetProperty,
		ITypeSymbol? targetPropertyType,
		out string? convertedType,
		out string? convertedGetter,
		out string? writeBack,
		out BindingPropertyFlags convertedFlags,
		out bool checkDefaultMode,
		out bool isOneTime)
	{
		convertedType = null;
		convertedGetter = null;
		writeBack = null;
		convertedFlags = propertyFlags;
		checkDefaultMode = false;
		isOneTime = false;

		if (targetProperty is null || targetPropertyType is null)
			return false;

		// A converter and a target null value take the value of the source.
		if ((propertyFlags & (BindingPropertyFlags.Converter | BindingPropertyFlags.ConverterParameter | BindingPropertyFlags.TargetNullValue)) != 0
			|| hasConverterCulture)
			return false;

		// A literal string format is applied in the getter, as BindingBase.GetSourceValue applies it, when it can't fail.
		string? stringFormat = null;
		if (propertyFlags.HasFlag(BindingPropertyFlags.StringFormat))
		{
			if (targetPropertyType.SpecialType != SpecialType.System_String
				|| !_node.Properties.TryGetValue("StringFormat", out INode formatNode)
				|| formatNode is not ValueNode { Value: string format }
				|| !CanFormatWithoutException(format, propertyType))
				return false;
			stringFormat = format;
			convertedFlags &= ~BindingPropertyFlags.StringFormat;
		}

		// The default mode belongs to the target property, so it is the mode at runtime when it is known.
		var hasMode = _node.Properties.TryGetValue("Mode", out INode modeNode);
		string? mode = "Default";
		if (hasMode)
		{
			if (modeNode is not ValueNode { Value: string literalMode })
				return false;
			mode = NormalizeLiteralMode(literalMode);
			isOneTime = mode == "OneTime";
		}
		if (mode == "Default")
			mode = BindablePropertyDefaultBindingMode.Get(targetProperty, _context.Compilation);
		bool? updatesSource;
		switch (mode)
		{
			case "OneWay" or "OneTime":
				updatesSource = false;
				break;
			case "TwoWay" or "OneWayToSource":
				updatesSource = true;
				break;
			case null:
				updatesSource = null;
				break;
			default:
				return false;
		}

		var getterExpression = GenerateGetterExpression(binding, sourceVariableName: "source");
		var conversion = stringFormat is not null
			? new BindingConversion($"global::System.String.Format({Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(stringFormat, quote: true)}, (object?)({getterExpression}))", BindingWriteBack.Unsupported, null)
			: TargetTypeConversion.TryCreateBindingConversion($"({getterExpression})", propertyType, targetPropertyType, _context.Compilation);
		if (conversion is null)
			return false;
		convertedGetter = conversion.Getter;

		// Without a mode, a binding whose path can't be written has no setter.
		var hasSetter = updatesSource != false && (hasMode || binding.SetterOptions.IsWritable) && conversion.WriteBack != BindingWriteBack.Never;
		if (hasSetter)
		{
			if (conversion.WriteBack == BindingWriteBack.Statements)
				writeBack = conversion.WriteBackStatements;
			else if (updatesSource is null)
				// The value isn't converted back: the binding is only converted when the default mode doesn't update the source.
				checkDefaultMode = true;
			else
				return false;
		}

		convertedType = targetPropertyType.IsValueType
			? targetPropertyType.ToFQDisplayString()
			: $"{targetPropertyType.ToFQDisplayString()}?";
		return true;
	}

	// string.Format throws a FormatException for a malformed format, or a format specifier the value rejects; the
	// runtime then applies the unformatted value. The format is tried here on a value of the same type; a type with no
	// sample value may implement IFormattable, so its format can't have a specifier.
	static bool CanFormatWithoutException(string format, ITypeSymbol valueType)
	{
		if (valueType is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
			valueType = nullable.TypeArguments[0];

		// An object value can be Binding.DoNothing, which the runtime doesn't format.
		if (valueType.SpecialType == SpecialType.System_Object || valueType.TypeKind is TypeKind.TypeParameter or TypeKind.Error)
			return false;

		object? sample = valueType.SpecialType switch
		{
			SpecialType.System_Boolean => true,
			SpecialType.System_Char => 'a',
			SpecialType.System_SByte => (sbyte)1,
			SpecialType.System_Byte => (byte)1,
			SpecialType.System_Int16 => (short)1,
			SpecialType.System_UInt16 => (ushort)1,
			SpecialType.System_Int32 => 1,
			SpecialType.System_UInt32 => 1u,
			SpecialType.System_Int64 => 1L,
			SpecialType.System_UInt64 => 1UL,
			SpecialType.System_Single => 1.5f,
			SpecialType.System_Double => 1.5d,
			SpecialType.System_Decimal => 1.5m,
			SpecialType.System_String => "a",
			SpecialType.System_DateTime => new DateTime(2000, 1, 1),
			_ => valueType.ToFQDisplayString() switch
			{
				"global::System.DateTimeOffset" => new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero),
				"global::System.TimeSpan" => TimeSpan.FromMinutes(1),
				"global::System.Guid" => Guid.Empty,
				_ => null,
			},
		};

		var probe = new FormatProbe();
		try
		{
			string.Format(System.Globalization.CultureInfo.InvariantCulture, format, sample ?? probe);
		}
		catch (FormatException)
		{
			return false;
		}

		return sample is not null || !probe.HasFormat;
	}

	sealed class FormatProbe : IFormattable
	{
		public bool HasFormat { get; private set; }

		public string ToString(string? format, IFormatProvider? formatProvider)
		{
			HasFormat |= !string.IsNullOrEmpty(format);
			return string.Empty;
		}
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
		string? targetNullValueExpression = null)
	{
		string expression = sourceVariableName;
		bool forceConditionalAccessToNextPart = false;
		bool hasConditionalAccess = false;

		foreach (var part in binding.Path)
		{
			// Note: AccessExpressionBuilder will happily call unsafe accessors and it expects them to be available.
			// By calling BindingCodeWriter.GenerateBindingMethod(...), we are ensuring that the unsafe accessors are available.
			expression = AccessExpressionBuilder.ExtendExpression(expression, MaybeWrapInConditionalAccess(part, forceConditionalAccessToNextPart));
			forceConditionalAccessToNextPart = part is Cast;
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
				_ => part,
			};
	}

	// The prologue converts value, the value of the target, to __xsgSourceValue, the value of the source. A setter that
	// isn't writable throws once the value is converted, as the setter of a binding of the source type would.
	void AppendSetterLambda(IndentedTextWriter code, BindingInvocationDescription binding, string? prologue = null, bool isWritable = true)
	{
		code.Write("static (source, value) =>");
		code.WriteLine();
		code.WriteLine("{");
		code.Indent++;

		var valueVariableName = "value";
		if (prologue is not null)
		{
			foreach (var line in prologue.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
				code.WriteLine(line);
			valueVariableName = "__xsgSourceValue";
		}

		if (!isWritable)
		{
			if (prologue is not null)
				code.WriteLine($"_ = {valueVariableName};");
			code.WriteLine("throw new global::System.InvalidOperationException(\"Cannot set value on the source object.\");");
			code.Indent--;
			code.WriteLine("};");
			return;
		}

		var assignedValueExpression = valueVariableName;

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
				code.WriteLine($"if (!{valueVariableName}.HasValue)");
				using (PrePost.NewBlock(code))
				{
					code.WriteLine("return;");
				}
				assignedValueExpression = $"{valueVariableName}.Value";
			}
			else
			{
				assignedValueExpression = $"{valueVariableName}!";
			}
		}

		var setter = Setter.From(binding.Path, "source", assignedValueExpression);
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

		code.Indent--;
		code.WriteLine("};");
	}
}

internal static class ElementNodeExtensions
{
	public static bool HasProperty(this ElementNode node, string propertyName)
		=> node.Properties.TryGetValue(propertyName, out _);
}
