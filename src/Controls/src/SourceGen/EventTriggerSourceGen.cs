using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls.SourceGen;

static class EventTriggerSourceGen
{
	static readonly XmlName EventName = new("", "Event");
	static readonly XmlName TargetTypeName = new("", "TargetType");

	public static bool TryCreate(
		ElementNode node,
		ITypeSymbol type,
		IndentedTextWriter writer,
		IDictionary<INode, ILocalValue> variables,
		SourceGenContext context)
	{
		var eventTriggerType = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.EventTrigger");
		if (eventTriggerType is null || !type.Equals(eventTriggerType, SymbolEqualityComparer.Default))
			return false;

		if (!node.Properties.TryGetValue(EventName.LocalName, out var eventNode, out var eventPropertyName)
			|| eventNode is not ValueNode { Value: string eventName }
			|| string.IsNullOrEmpty(eventName))
		{
			ReportFallback(node, context, string.Empty, "the Event property is not a literal value");
			return false;
		}

		if (!TryResolveTargetType(node, context, out var targetType) || targetType is null)
		{
			ReportFallback(node, context, eventName, "the event target type is not known at compile time");
			return false;
		}

		if (!TryResolveEvent(targetType, eventName, context, out var eventSymbol))
		{
			ReportFallback(node, context, eventName, $"event '{targetType.ToFQDisplayString()}.{eventName}' is not accessible");
			return false;
		}

		var delegateType = eventSymbol.Type as INamedTypeSymbol;
		var invoke = delegateType?.DelegateInvokeMethod;
		if (invoke is null
			|| invoke.ReturnsByRef
			|| invoke.ReturnsByRefReadonly
			|| invoke.ReturnType.TypeKind is TypeKind.Pointer or TypeKind.FunctionPointer
			|| eventSymbol.AddMethod is null
			|| eventSymbol.RemoveMethod is null
			|| invoke.Parameters.Any(parameter => !TryGetParameterPrefix(parameter.RefKind, out _)
				|| RequiresUnsafeTypeSyntax(parameter.Type)))
		{
			ReportFallback(node, context, eventName, $"delegate '{eventSymbol.Type.ToFQDisplayString()}' has an unsupported signature");
			return false;
		}

		var targetTypeName = targetType.ToFQDisplayString();
		var eventHandlerTypeName = delegateType!.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToFQDisplayStringWithNullability();
		var eventMemberName = GeneratorHelpers.EscapeIdentifier(eventSymbol.Name);
		var declaringTypeName = eventSymbol.ContainingType.ToFQDisplayString();
		var eventReceiver = eventSymbol.IsStatic
			? declaringTypeName
			: !HasInterveningMember(targetType, eventSymbol)
				? "target"
				: $"(({declaringTypeName})target)";
		var variableName = NamingHelpers.CreateUniqueVariableName(context, type);

		writer.WriteLine($"var {variableName} = global::Microsoft.Maui.Controls.EventTrigger.Create<{targetTypeName}, {eventHandlerTypeName}>(");
		writer.Indent++;
		writer.WriteLine($"{SymbolDisplay.FormatLiteral(eventName, true)},");
		writer.WriteLine($"static (target, handler) => {eventReceiver}.{eventMemberName} += handler,");
		writer.WriteLine($"static (target, handler) => {eventReceiver}.{eventMemberName} -= handler,");
		WriteHandlerFactory(writer, invoke, eventHandlerTypeName);
		writer.WriteLine(eventSymbol.IsStatic ? "true);" : "false);");
		writer.Indent--;

		variables[node] = new LocalVariable(type, variableName);
		if (!node.SkipProperties.Contains(eventPropertyName))
			node.SkipProperties.Add(eventPropertyName);
		node.RegisterSourceInfo(context, writer);
		return true;
	}

	static bool TryResolveTargetType(ElementNode node, SourceGenContext context, out INamedTypeSymbol? targetType)
	{
		targetType = null;
		var targetOwner = node.Parent switch
		{
			ListNode listNode => listNode.Parent as ElementNode,
			ElementNode elementNode => elementNode,
			_ => null,
		};
		var propertyNode = node.Parent is ListNode list ? (INode)list : node;
		if (targetOwner is null
			|| !propertyNode.TryGetPropertyName(targetOwner, out var propertyName)
			|| !TryGetTriggersQualifier(propertyName, context, out var qualifierType))
			return false;

		if (targetOwner.IsStyle(context))
			return qualifierType is null && TryResolveStyleTargetType(targetOwner, context, out targetType);

		INamedTypeSymbol? ownerType;
		if (targetOwner is RootNode)
			ownerType = context.RootType as INamedTypeSymbol;
		else if (!targetOwner.XmlType.TryResolveTypeSymbol(
				null,
				context.Compilation,
				context.XmlnsCache,
				context.TypeCache,
				out ownerType))
			return false;

		if (ownerType is null
			|| !InheritsFromBindableObject(ownerType, context)
			|| (qualifierType is not null && !ownerType.InheritsFrom(qualifierType, context)))
		{
			return false;
		}

		targetType = ownerType;
		return true;
	}

	// Accepts both <Button.Triggers> (stored as "Triggers") and a base-qualified <VisualElement.Triggers>,
	// which the parser preserves as "VisualElement.Triggers" and SetPropertyHelpers applies to the owner.
	static bool TryGetTriggersQualifier(XmlName propertyName, SourceGenContext context, out INamedTypeSymbol? qualifierType)
	{
		qualifierType = null;
		var localName = propertyName.LocalName;
		if (localName == "Triggers")
			return true;

		var dotIndex = localName.LastIndexOf('.');
		if (dotIndex <= 0 || localName.Substring(dotIndex + 1) != "Triggers")
			return false;

		var visualElementType = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.VisualElement");
		return new XmlType(propertyName.NamespaceURI, localName.Substring(0, dotIndex), null)
				.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out qualifierType)
			&& qualifierType is not null
			&& visualElementType is not null
			&& qualifierType.InheritsFrom(visualElementType, context);
	}

	static bool TryResolveStyleTargetType(ElementNode styleNode, SourceGenContext context, out INamedTypeSymbol? targetType)
	{
		for (var current = context; current is not null; current = current.ParentContext)
		{
			if (current.Types.TryGetValue(styleNode, out var type) && type is INamedTypeSymbol namedType)
			{
				targetType = namedType;
				return InheritsFromBindableObject(targetType, context);
			}
		}

		if (!styleNode.Properties.TryGetValue(TargetTypeName.LocalName, out var targetTypeNode))
		{
			targetType = null;
			return false;
		}

		switch (targetTypeNode)
		{
			case ValueNode { Value: string targetTypeName }:
				{
					var targetTypeXml = TypeArgumentsParser.ParseSingle(targetTypeName, styleNode.NamespaceResolver, targetTypeNode as IXmlLineInfo);
					if (targetTypeXml.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out targetType))
						return targetType is not null && InheritsFromBindableObject(targetType, context);
					return false;
				}
			case ElementNode targetTypeElement:
				for (var current = context; current is not null; current = current.ParentContext)
				{
					if (current.Types.TryGetValue(targetTypeElement, out var type) && type is INamedTypeSymbol namedType)
					{
						targetType = namedType;
						return InheritsFromBindableObject(targetType, context);
					}
				}
				break;
		}

		targetType = null;
		return false;
	}

	static bool TryResolveEvent(
		ITypeSymbol targetType,
		string eventName,
		SourceGenContext context,
		out IEventSymbol eventSymbol)
	{
		eventSymbol = targetType.GetAllEvents(eventName, context)
			.FirstOrDefault(candidate =>
				candidate.CanBeReferencedByName
				&& candidate.ContainingType.TypeKind != TypeKind.Interface
				&& candidate.AddMethod is not null
				&& candidate.RemoveMethod is not null
				&& context.Compilation.IsSymbolAccessibleWithin(candidate, context.RootType,
					HasInterveningMember(targetType, candidate) ? candidate.ContainingType : targetType)
				&& candidate.Type is INamedTypeSymbol { DelegateInvokeMethod: not null })!;
		return eventSymbol is not null;
	}

	static bool HasInterveningMember(ITypeSymbol targetType, IEventSymbol eventSymbol)
	{
		for (var type = targetType; type is not null && !SymbolEqualityComparer.Default.Equals(type, eventSymbol.ContainingType); type = type.BaseType)
			if (type.GetMembers(eventSymbol.Name).Length != 0)
				return true;

		return false;
	}

	static bool InheritsFromBindableObject(ITypeSymbol type, SourceGenContext context)
	{
		var bindableObjectType = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.BindableObject");
		return bindableObjectType is not null && type.InheritsFrom(bindableObjectType, context);
	}

	static void WriteHandlerFactory(IndentedTextWriter writer, IMethodSymbol invoke, string eventHandlerTypeName)
	{
		var parameters = new List<string>(invoke.Parameters.Length);
		for (var index = 0; index < invoke.Parameters.Length; index++)
		{
			var parameter = invoke.Parameters[index];
			TryGetParameterPrefix(parameter.RefKind, out var prefix);
			// An out parameter is already scoped by default.
			var scopedPrefix = parameter.ScopedKind != ScopedKind.None && parameter.RefKind != RefKind.Out ? "scoped " : "";
			var parameterType = parameter.Type.ToFQDisplayStringWithNullability();
			parameters.Add($"{scopedPrefix}{prefix}{parameterType} __eventArg{index}");
		}

		writer.WriteLine($"static invoke => ({eventHandlerTypeName})(({string.Join(", ", parameters)}) =>");
		using (PrePost.NewBlock(writer, begin: "{", end: "}),"))
		{
			for (var index = 0; index < invoke.Parameters.Length; index++)
				if (invoke.Parameters[index].RefKind == RefKind.Out)
					writer.WriteLine($"__eventArg{index} = default!;");

			writer.WriteLine("invoke();");
			if (!invoke.ReturnsVoid)
				writer.WriteLine("return default!;");
		}
	}

	static bool RequiresUnsafeTypeSyntax(ITypeSymbol type) => type switch
	{
		{ TypeKind: TypeKind.Pointer or TypeKind.FunctionPointer } => true,
		IArrayTypeSymbol array => RequiresUnsafeTypeSyntax(array.ElementType),
		INamedTypeSymbol named => named.TypeArguments.Any(RequiresUnsafeTypeSyntax)
			|| (named.ContainingType is { } containingType && RequiresUnsafeTypeSyntax(containingType)),
		_ => false,
	};

	static bool TryGetParameterPrefix(RefKind refKind, out string prefix)
	{
		prefix = refKind switch
		{
			RefKind.None => "",
			RefKind.Ref => "ref ",
			RefKind.RefReadOnlyParameter => "ref readonly ",
			RefKind.Out => "out ",
			RefKind.In => "in ",
			_ => "",
		};
		return refKind is RefKind.None or RefKind.Ref or RefKind.RefReadOnlyParameter or RefKind.Out or RefKind.In;
	}

	static void ReportFallback(ElementNode node, SourceGenContext context, string eventName, string reason)
		=> context.ReportDiagnostic(Diagnostic.Create(
			Descriptors.EventTriggerReflectionFallback,
			LocationHelpers.LocationCreate(context.ProjectItem.RelativePath!, node, "EventTrigger"),
			string.IsNullOrEmpty(eventName) ? "(dynamic)" : eventName,
			reason));
}
