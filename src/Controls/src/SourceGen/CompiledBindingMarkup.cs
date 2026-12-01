using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Globalization;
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
	private readonly bool _preserveRuntimePathSemantics;

	public CompiledBindingMarkup(ElementNode node, string path, ILocalValue bindingExtension, SourceGenContext context, bool preserveRuntimePathSemantics = false)
	{
		_context = context;
		_node = node;
		_path = path;
		_bindingExtension = bindingExtension;
		_preserveRuntimePathSemantics = preserveRuntimePathSemantics;
	}

	private Location GetLocation(INode node, string? context = null)
		=> LocationHelpers.LocationCreate(_context.ProjectItem.RelativePath!, (IXmlLineInfo)node, context ?? "Binding");

	public bool CanCompilePath(ITypeSymbol sourceType)
		=> TryParsePath(sourceType, out _, out _, out _, out _, reportDiagnostics: false);

	public bool TryCompileBinding(ITypeSymbol sourceType, bool isTemplateBinding, out string? newBindingExpression, out Diagnostic? propertyNotFoundDiagnostic)
	{
		newBindingExpression = null;
		propertyNotFoundDiagnostic = null;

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

		//Generate the complete inline binding creation method
		using var stringWriter = new StringWriter();
		using var code = new IndentedTextWriter(stringWriter, "\t");

		code.WriteLine($"static global::Microsoft.Maui.Controls.BindingBase {methodName}({extensionTypeName} extension)");
		code.WriteLine("{");
		code.Indent++;

		// Setter initialization
		// If we can determine the exact binding mode at compile time, we can avoid generating the setter or avoid the ShouldUseSetter method.
		// If we cannot, we need to generate a ShouldUseSetter helper method.
		bool generateSetter = false;
		bool generateShouldUseSetter = false;
		if (_node.Properties.TryGetValue("Mode", out INode modeNode))
		{
			if (modeNode is ValueNode { Value: string mode })
			{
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
			generateSetter = binding.SetterOptions.IsWritable;
			generateShouldUseSetter = false;
		}

		code.Write($"global::System.Action<{binding.SourceType}, {binding.PropertyType}>? setter = ");
		if (generateSetter)
		{
			if (generateShouldUseSetter)
			{
				code.WriteLine("null;");
				code.WriteLine("if (ShouldUseSetter(extension.Mode))");
				code.WriteLine("{");
				code.Indent++;
				code.Write("setter = ");
			}

			if (binding.SetterOptions.IsWritable)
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
		code.WriteLine($"return new global::Microsoft.Maui.Controls.Internals.TypedBinding<{binding.SourceType}, {binding.PropertyType}>(");
		code.Indent++;
		var targetNullValueExpression = isTemplateBinding || !propertyFlags.HasFlag(BindingPropertyFlags.TargetNullValue) ? null : "extension.TargetNullValue";
		if (_preserveRuntimePathSemantics && binding.Path.Any(part => part is ConditionalAccess))
			AppendGuardedGetter(code, binding);
		else
			code.WriteLine($"getter: source => ({GenerateGetterExpression(binding, sourceVariableName: "source", targetNullValueExpression)}, true),");
		code.WriteLine("setter,");
		code.Write("handlers: ");
		AppendHandlersArray(code, binding);
		code.Write(")");
		code.Indent--;

		// Object initializer if any properties are set
		if (propertyFlags != BindingPropertyFlags.None || hasConverterCulture)
		{
			code.WriteLine();
			code.WriteLine("{");
			code.Indent++;

			if (propertyFlags.HasFlag(BindingPropertyFlags.Mode))
				code.WriteLine("Mode = extension.Mode,");
			if (propertyFlags.HasFlag(BindingPropertyFlags.Converter))
				code.WriteLine("Converter = extension.Converter,");
			if (propertyFlags.HasFlag(BindingPropertyFlags.ConverterParameter))
				code.WriteLine("ConverterParameter = extension.ConverterParameter,");
			if (hasConverterCulture)
				code.WriteLine("ConverterCulture = extension.ConverterCulture,");
			if (propertyFlags.HasFlag(BindingPropertyFlags.StringFormat))
				code.WriteLine("StringFormat = extension.StringFormat,");
			if (propertyFlags.HasFlag(BindingPropertyFlags.Source))
			{
				if (isTemplateBinding)
					code.WriteLine("Source = global::Microsoft.Maui.Controls.RelativeBindingSource.TemplatedParent,");
				else
					code.WriteLine("Source = extension.Source,");
			}
			if (propertyFlags.HasFlag(BindingPropertyFlags.FallbackValue))
			{
				if (isTemplateBinding)
					code.WriteLine("FallbackValue = null,");
				else
					code.WriteLine("FallbackValue = extension.FallbackValue,");
			}
			if (propertyFlags.HasFlag(BindingPropertyFlags.TargetNullValue))
			{
				if (isTemplateBinding)
					code.WriteLine("TargetNullValue = null,");
				else
					code.WriteLine("TargetNullValue = extension.TargetNullValue,");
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

		_context.AddLocalMethod(stringWriter.ToString());
		newBindingExpression = $"{methodName}({extVariable.ValueAccessor})";

		return true;
	}

	bool TryParsePath(
		ITypeSymbol sourceType,
		out ITypeSymbol? propertyType,
		out SetterOptions? setterOptions,
		out EquatableArray<IPathPart>? bindingPath,
		out Diagnostic? propertyNotFoundDiagnostic,
		bool reportDiagnostics = true)
	{
		propertyType = sourceType;
		setterOptions = null;
		bindingPath = default;
		propertyNotFoundDiagnostic = null;

		var isNullable = false;
		var path = _path.Trim('.', ' ');
		var parts = path.Split(['.'], StringSplitOptions.RemoveEmptyEntries);
		var bindingPathParts = new List<IPathPart>();
		bool hasReadOnlyStructIntermediate = false;

		var previousPartType = sourceType;
		var previousPartIsNullable = sourceType.IsTypeNullable(enabledNullable: true);

		foreach (var part in parts)
		{
			var p = part;
			string? indexArg = null;
			object? index = null;

			var lbIndex = part.IndexOf('[');
			if (lbIndex != -1)
			{
				// As in BindingExpression, a closing bracket inside the key is not a delimiter.
				p = p.TrimEnd();
				var rbIndex = p.Length - 1;
				if (p[rbIndex] != ']')
				{
					if (reportDiagnostics)
						_context.ReportDiagnostic(Diagnostic.Create(Descriptors.BindingIndexerNotClosed, GetLocation(_node)));
					return false;
				}

				var argLength = rbIndex - lbIndex - 1;
				if (argLength == 0)
				{
					if (reportDiagnostics)
						_context.ReportDiagnostic(Diagnostic.Create(Descriptors.BindingIndexerEmpty, GetLocation(_node)));
					return false;
				}

				indexArg = p.Substring(lbIndex + 1, argLength);

				p = p.Substring(0, lbIndex);
				p = p.Trim();
			}

			if (p.Length > 0)
			{
				hasReadOnlyStructIntermediate |= previousPartType.IsValueType && setterOptions is { IsWritable: false };
				if (!CanUseInferredReceiver(previousPartType, bindingPathParts))
					return false;

				// Try to find property or infer from RelayCommand method or ObservableProperty attribute
				if (!previousPartType.TryGetProperty(p, _context, out var property, out var currentPropertyType, out var isAssumedWritable)
					|| currentPropertyType is null)
				{
					// Don't emit directly — let the caller decide whether to report this.
					// For x:Reference bindings, the caller silently falls back to runtime.
					propertyNotFoundDiagnostic = Diagnostic.Create(Descriptors.BindingPropertyNotFound, GetLocation(_node), p, previousPartType.ToFQDisplayString());
					return false;
				}

				if (property is not null && !CanAccessInferredProperty(property, previousPartType))
					return false;

				// TODO: detect if the type is annotated or not
				var enabledNullable = true;
				// var enabledNullable = previousPartType.NullableAnnotation == NullableAnnotation.Annotated
				// 	|| previousPartType.GetAttributes().Any(a => a.AttributeClass?.ToFQDisplayString() == "global::System.Runtime.CompilerServices.NullableContextAttribute"
				// 		&& a.ConstructorArguments.Length == 1
				// 		&& a.ConstructorArguments[0].Value is int nullableContextValue
				// 		&& nullableContextValue > 0);
				var memberIsNullable = currentPropertyType.IsTypeNullable(enabledNullable);
				isNullable |= memberIsNullable;

				IPathPart memberAccess = new MemberAccess(p, currentPropertyType.IsValueType);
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
				// part. This keeps generated bindings null-tolerant like runtime/XamlC bindings.
				previousPartIsNullable = currentPropertyType.CanBeNullAtRuntime();
			}

			if (indexArg != null)
			{
				hasReadOnlyStructIntermediate |= previousPartType.IsValueType && setterOptions is { IsWritable: false };
				if (!CanUseInferredReceiver(previousPartType, bindingPathParts))
					return false;

				index = indexArg;

				// For arrays, use the element type directly without trying to find an indexer
				if (previousPartType is IArrayTypeSymbol arrayType)
				{
					if (!int.TryParse(indexArg, out int indexArgInt))
					{
						if (reportDiagnostics)
							_context.ReportDiagnostic(Diagnostic.Create(Descriptors.BindingIndexerTypeUnsupported, GetLocation(_node), previousPartType.ToFQDisplayString()));
						return false;
					}
					index = indexArgInt;

					IPathPart indexAccess = new IndexAccess("", index, arrayType.ElementType.IsValueType, IsArrayElement: true);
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
					var isNumericIndex = int.TryParse(indexArg, out int indexArgInt);
					if (isNumericIndex)
					{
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
						// Legacy compiled paths emitted an integer literal even when discovery picked a
						// string or object key. Get metadata from the overload that expression actually calls.
						var useNumericLiteral = isNumericIndex && indexer.Parameters[0].Type.SpecialType == SpecialType.System_Int32;
						if (isNumericIndex && !_preserveRuntimePathSemantics
							&& indexer.Parameters[0].Type.SpecialType is SpecialType.System_Int32 or SpecialType.System_String or SpecialType.System_Object
							&& GetNumericIndexer(previousPartType, indexArgInt) is { } numericIndexer)
						{
							indexer = numericIndexer;
							useNumericLiteral = true;
						}

						if (!CanAccessInferredProperty(indexer, previousPartType))
							return false;
						if (_preserveRuntimePathSemantics && HasNearerIndexer(previousPartType, indexer))
							return false;

						// Use MetadataName because for indexers with [IndexerName("CustomName")], the
						// Name property is "this[]" but MetadataName is "CustomName" which is what
						// PropertyChanged events use (e.g., "CustomName[3]" not "this[][3]")
						// If the indexer parameter is an enum, use the fully qualified enum member wrapped in EnumIndex
						var parameterType = indexer.Parameters[0].Type;
						if (useNumericLiteral)
						{
							index = indexArgInt;
						}
						else if (parameterType.TypeKind == TypeKind.Enum)
						{
							var enumType = parameterType;
							var enumMember = enumType.GetMembers()
								.OfType<IFieldSymbol>()
								.FirstOrDefault(f => f.IsStatic && f.Name == indexArg);
							if (enumMember != null)
							{
								index = new EnumIndex($"{enumType.ToFQDisplayString()}.{indexArg}");
							}
							else
							{
								if (reportDiagnostics)
									_context.ReportDiagnostic(Diagnostic.Create(Descriptors.BindingPropertyNotFound, GetLocation(_node), indexArg, enumType.ToFQDisplayString()));
								return false;
							}
						}

						var actualIndexerName = indexer.MetadataName;
						IPathPart indexAccess = new IndexAccess(actualIndexerName, index, indexer.Type.IsValueType);
						if (previousPartIsNullable)
						{
							indexAccess = new ConditionalAccess(indexAccess);
							isNullable = true;
						}
						bindingPathParts.Add(indexAccess);

						previousPartType = indexer.Type;
						previousPartIsNullable = previousPartType.CanBeNullAtRuntime();

						setterOptions = new SetterOptions(
							IsWritable: indexer.SetMethod != null && indexer.SetMethod.IsPublic() && !indexer.SetMethod.IsInitOnly && !indexer.SetMethod.IsStatic,
							AcceptsNullValue: previousPartType.IsTypeNullable(enabledNullable: true));
					}
					else
					{
						if (reportDiagnostics)
							_context.ReportDiagnostic(Diagnostic.Create(Descriptors.BindingIndexerTypeUnsupported, GetLocation(_node), previousPartType.ToFQDisplayString()));
						return false;
					}
				}
			}
		}

		// A setter would have to copy the modified struct back through a read-only accessor.
		if (hasReadOnlyStructIntermediate && setterOptions is { } options)
			setterOptions = options with { IsWritable = false };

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

	IPropertySymbol? GetNumericIndexer(ITypeSymbol receiverType, int key)
	{
		foreach (var reference in _context.RootType.DeclaringSyntaxReferences)
		{
			if (reference.GetSyntax() is not TypeDeclarationSyntax { CloseBraceToken.IsMissing: false } declaration
				|| !_context.Compilation.ContainsSyntaxTree(reference.SyntaxTree))
				continue;

			var access = SyntaxFactory.ParseExpression($"default({receiverType.ToFQDisplayString()})[{key.ToString(CultureInfo.InvariantCulture)}]");
			var model = _context.Compilation.GetSemanticModel(reference.SyntaxTree);
			return model.GetSpeculativeSymbolInfo(declaration.CloseBraceToken.SpanStart, access, SpeculativeBindingOption.BindAsExpression).Symbol
				is IPropertySymbol { GetMethod: not null } property ? property : null;
		}

		return null;
	}

	static bool HasNearerIndexer(ITypeSymbol receiverType, IPropertySymbol selected)
	{
		// BindingExpression and C# both consider nearer declarations, but they consider
		// different key types applicable. Keep runtime lookup if a nearer indexer may win.
		for (var type = receiverType; type is not null && !SymbolEqualityComparer.Default.Equals(type, selected.ContainingType); type = type.BaseType)
		{
			if (type.GetMembers().OfType<IPropertySymbol>().Any(property => property.IsIndexer))
				return true;
		}

		return false;
	}

	bool CanUseInferredReceiver(ITypeSymbol receiverType, List<IPathPart> parts)
	{
		if (!_preserveRuntimePathSemantics || parts.Count == 0)
			return true;

		// Subscriptions read intermediate indexers outside the getter's exception handling.
		var previous = parts[parts.Count - 1];
		if (previous is ConditionalAccess { Part: var inner })
			previous = inner;
		if (previous is IndexAccess)
			return false;

		// Reflection can select a member hidden by a subtype of an intermediate receiver.
		return receiverType.IsSealed || receiverType.IsValueType || receiverType is IArrayTypeSymbol;
	}

	bool CanAccessInferredProperty(IPropertySymbol property, ITypeSymbol receiverType)
		=> !_preserveRuntimePathSemantics
			|| (property.GetMethod is { DeclaredAccessibility: Accessibility.Public }
				&& (receiverType.TypeKind == TypeKind.Interface || property.ContainingType.TypeKind != TypeKind.Interface));

	static void AppendGuardedGetter(IndentedTextWriter code, BindingInvocationDescription binding)
	{
		code.WriteLine("getter: static source =>");
		code.WriteLine("{");
		code.Indent++;
		var expression = "source";
		int receiverIndex = 0;
		foreach (var part in binding.Path)
		{
			if (part is ConditionalAccess conditional)
			{
				var receiver = $"receiver{receiverIndex++}";
				code.WriteLine($"if ({expression} is not {{ }} {receiver})");
				code.Indent++;
				code.WriteLine("return (default!, false);");
				code.Indent--;
				expression = AccessExpressionBuilder.ExtendExpression(receiver, conditional.Part);
			}
			else
			{
				expression = AccessExpressionBuilder.ExtendExpression(expression, part);
			}
		}
		code.WriteLine($"return ({expression}, true);");
		code.Indent--;
		code.WriteLine("},");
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
				_ => part,
			};
	}

	void AppendSetterLambda(IndentedTextWriter code, BindingInvocationDescription binding)
	{
		code.Write("static (source, value) =>");
		code.WriteLine();
		code.WriteLine("{");
		code.Indent++;

		var assignedValueExpression = "value";

		// TProperty can be nullable either because the final member is declared nullable
		// (AcceptsNullValue) or because null-conditional access somewhere in the path widened it.
		// In the latter case the final member is declared non-nullable, but NRT annotations are not
		// enforced at runtime: runtime and XamlC bindings both write null through to the source, so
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

	void AppendHandlersArray(IndentedTextWriter code, BindingInvocationDescription binding)
	{
		code.WriteLine($"new global::System.Tuple<global::System.Func<{binding.SourceType}, object?>, string>[]");
		code.WriteLine("{");
		code.Indent++;

		string nextExpression = "source";
		bool forceConditionalAccessToNextPart = false;
		foreach (var part in binding.Path)
		{
			var previousExpression = nextExpression;
			nextExpression = AccessExpressionBuilder.ExtendExpression(previousExpression, MaybeWrapInConditionalAccess(part, forceConditionalAccessToNextPart));
			forceConditionalAccessToNextPart = part is Cast;

			// Make binding react for PropertyChanged events on indexer itself
			if (part is IndexAccess indexAccess)
			{
				code.WriteLine($"new(static source => {previousExpression}, \"{indexAccess.DefaultMemberName}\"),");
			}
			else if (part is ConditionalAccess conditionalAccess && conditionalAccess.Part is IndexAccess innerIndexAccess)
			{
				code.WriteLine($"new(static source => {previousExpression}, \"{innerIndexAccess.DefaultMemberName}\"),");
			}

			// Some parts don't have a property name, so we can't generate a handler for them (for example casts)
			if (part.PropertyName is string propertyName)
			{
				code.WriteLine($"new(static source => {previousExpression}, {Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(propertyName, quote: true)}),");
			}
		}

		code.Indent--;
		code.Write("}");

		static IPathPart MaybeWrapInConditionalAccess(IPathPart part, bool forceConditionalAccess)
		{
			if (!forceConditionalAccess)
			{
				return part;
			}

			return part switch
			{
				MemberAccess memberAccess => new ConditionalAccess(memberAccess),
				IndexAccess indexAccess => new ConditionalAccess(indexAccess),
				_ => part,
			};
		}
	}
}

internal static class ElementNodeExtensions
{
	public static bool HasProperty(this ElementNode node, string propertyName)
		=> node.Properties.TryGetValue(propertyName, out _);
}
