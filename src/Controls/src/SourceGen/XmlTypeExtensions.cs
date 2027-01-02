using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using Microsoft.CodeAnalysis;

using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls.SourceGen;

/// <summary>
/// An <see cref="XmlType"/> naming an exact CLR type (e.g. the x:Class), resolved by metadata name
/// without the XAML <c>Extension</c>-suffix lookup, so <c>Foo</c> never resolves to <c>FooExtension</c>.
/// </summary>
sealed class ClrXmlType(string clrNamespace, string name)
	: XmlType($"clr-namespace:{clrNamespace}", name, null)
{
	public string MetadataName { get; } = string.IsNullOrEmpty(clrNamespace) ? name : $"{clrNamespace}.{name}";
}

static class XmlTypeExtensions
{
	public static INamedTypeSymbol? GetTypeSymbol(this XmlType xmlType, SourceGenContext context, IXmlLineInfo? lineInfo)
		=> xmlType.GetTypeSymbol(context.ReportDiagnostic, context.Compilation, context.XmlnsCache, context.TypeCache, context.ProjectItem.AdditionalText.Path, lineInfo);

	public static INamedTypeSymbol? GetTypeSymbol(this XmlType xmlType, Action<Diagnostic>? reportDiagnostic, Compilation compilation, AssemblyAttributes xmlnsCache, IDictionary<XmlType, INamedTypeSymbol> typeCache, string? filePath = null, IXmlLineInfo? lineInfo = null)
	{
		if (TryResolveTypeSymbol(xmlType, reportDiagnostic, compilation, xmlnsCache, typeCache, out var symbol))
			return symbol!;
		if (reportDiagnostic is not null)
		{
			var location = filePath is not null && lineInfo?.HasLineInfo() == true
				? LocationHelpers.LocationCreate(filePath, lineInfo, xmlType.Name)
				: Location.None;
			reportDiagnostic(Diagnostic.Create(Descriptors.TypeResolution, location, $"{xmlType.NamespaceUri}:{xmlType.Name}"));
			return null;
		}
		throw new Exception($"Unable to resolve {xmlType.NamespaceUri}:{xmlType.Name}");
	}

	public static INamedTypeSymbol? GetTypeSymbol(this string nameAndPrefix, SourceGenContext context, INode node)
		=> GetTypeSymbol(nameAndPrefix, context.ReportDiagnostic, context.Compilation, context.XmlnsCache, context.TypeCache, node, context.ProjectItem.AdditionalText.Path);

	public static INamedTypeSymbol? GetTypeSymbol(this string nameAndPrefix, Action<Diagnostic>? reportDiagnostic, Compilation compilation, AssemblyAttributes xmlnsCache, IDictionary<XmlType, INamedTypeSymbol> typeCache, INode node, string? filePath = null)
		=> GetTypeSymbol(nameAndPrefix, reportDiagnostic, compilation, xmlnsCache, typeCache, node.NamespaceResolver, (IXmlLineInfo)node, filePath);

	public static INamedTypeSymbol? GetTypeSymbol(this string nameAndPrefix, Action<Diagnostic>? reportDiagnostic, Compilation compilation, AssemblyAttributes xmlnsCache, IDictionary<XmlType, INamedTypeSymbol> typeCache, IXmlNamespaceResolver resolver, IXmlLineInfo lineInfo, string? filePath = null)
	{
		XmlType xmlType = TypeArgumentsParser.ParseSingle(nameAndPrefix, resolver, lineInfo);
		return xmlType.GetTypeSymbol(reportDiagnostic, compilation, xmlnsCache, typeCache, filePath, lineInfo);
	}

	public static bool TryResolveTypeSymbol(this XmlType xmlType, Action<Diagnostic>? reportDiagnostic, Compilation compilation, AssemblyAttributes xmlnsCache, IDictionary<XmlType, INamedTypeSymbol> typeCache, out INamedTypeSymbol? symbol)
	{
		// Checked before the cache: ClrXmlType equals a plain XmlType that may be cached as its Extension-suffixed type.
		if (xmlType is ClrXmlType clrType)
		{
			symbol = compilation.GetTypeByMetadataName(clrType.MetadataName);
			return symbol is not null;
		}

		if (typeCache.TryGetValue(xmlType, out symbol))
			return true;

		var name = xmlType.Name.Split(':').Last(); //strip prefix
		var genericSuffix = xmlType.TypeArguments is not null ? $"`{xmlType.TypeArguments.Count}" : string.Empty;

		if (!xmlnsCache.ClrNamespacesForXmlns.TryGetValue(xmlType.NamespaceUri, out var namespaces))
		{
			XmlnsHelper.ParseXmlns(xmlType.NamespaceUri, out _, out var ns, out _, out _);
			namespaces = [ns!];
		}

		var extsuffixes = (name != "DataTemplate" && !name.EndsWith("Extension", StringComparison.Ordinal)) ? new[] { "Extension", string.Empty } : [string.Empty];
		foreach (var suffix in extsuffixes)
		{
			var types = namespaces.Select(ns => $"{ns}.{name}{suffix}{genericSuffix}")
				.SelectMany(typeName => compilation.GetTypesByMetadataName(typeName))
				.Concat(xmlType.NamespaceUri == XamlParser.MauiGlobalUri
					? xmlnsCache.GlobalUsingNamespaces
						.Select(ns => compilation.Assembly.GetTypeByMetadataName($"{ns}.{name}{suffix}{genericSuffix}"))
						.OfType<INamedTypeSymbol>()
					: Enumerable.Empty<INamedTypeSymbol>())
				.Where(ts => ts.IsPublicOrVisibleInternal(xmlnsCache.InternalsVisible))
				.Distinct(SymbolEqualityComparer.Default)
				.Cast<INamedTypeSymbol>()
				.ToArray();

			if (types.Length > 1)
			{
				symbol = null;
				if (reportDiagnostic is not null)
					reportDiagnostic(Diagnostic.Create(Descriptors.DuplicateTypeError, null, $"{xmlType.NamespaceUri}:{xmlType.Name}"));
				return false;
			}
			if (types.Length == 1)
			{
				symbol = types[0];
				// If the match is via the "Extension" suffix but the type is static, it cannot be
				// an IMarkupExtension (static types cannot implement interfaces). In that case, skip
				// this match and continue to try the exact name. This prevents a static helper class
				// like MyEnumExtension from being returned instead of the MyEnum enum type. (#34021)
				if (suffix == "Extension" && symbol.IsStatic)
					continue;
				if (symbol.IsGenericType && xmlType.TypeArguments is not null)
				{
					var typeArgs = new ITypeSymbol[xmlType.TypeArguments.Count];
					for (var i = 0; i < typeArgs.Length; i++)
					{
						if (!xmlType.TypeArguments[i].TryResolveTypeSymbol(reportDiagnostic, compilation, xmlnsCache, typeCache, out var typeArg))
						{
							symbol = null;
							return false;
						}
						typeArgs[i] = typeArg!;
					}
					symbol = symbol.Construct(typeArgs);
				}
				typeCache[xmlType] = symbol;
				return true;
			}
		}
		symbol = null;
		return false;
	}

	public static string? GetClrNamespace(this string namespaceuri)
	{
		if (namespaceuri == XamlParser.X2009Uri)
			return "System";

		if (namespaceuri != XamlParser.X2006Uri &&
			!namespaceuri.StartsWith("clr-namespace", StringComparison.InvariantCulture) &&
			!namespaceuri.StartsWith("using:", StringComparison.InvariantCulture))
		{
			return null;
		}

		return XmlnsHelper.ParseNamespaceFromXmlns(namespaceuri);
	}

	public static bool RepresentsType(this XmlType xmlType, string namespaceUri, string name)
		=> xmlType.Name == name && xmlType.NamespaceUri == namespaceUri;
}