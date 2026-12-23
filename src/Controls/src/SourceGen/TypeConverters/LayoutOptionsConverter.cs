using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Xml;
using Microsoft.CodeAnalysis;
using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls.SourceGen.TypeConverters;

class LayoutOptionsConverter : ISGTypeConverter
{
	public IEnumerable<string> SupportedTypes => ["LayoutOptions", "Microsoft.Maui.Controls.LayoutOptions"];

	public string Convert(string value, BaseNode node, ITypeSymbol toType, IndentedTextWriter writer, SourceGenContext context, ILocalValue? parentVar = null)
	{
		var xmlLineInfo = (IXmlLineInfo)node;
		if (!string.IsNullOrEmpty(value))
		{
			value = value.Trim();

			var parts = value.Split(['.']);
			if (parts.Length > 2 || (parts.Length == 2 && parts[0] != "LayoutOptions"))
			{
				context.ReportConversionFailed(xmlLineInfo, value, Descriptors.LayoutOptionsConversionFailed);
				return "default";
			}

			value = parts[parts.Length - 1];

			var layoutOptionsType = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.LayoutOptions")!;
			var layoutOptionsMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
			{
				{ "Start", $"{layoutOptionsType.ToFQDisplayString()}.Start" },
				{ "Center", $"{layoutOptionsType.ToFQDisplayString()}.Center" },
				{ "End", $"{layoutOptionsType.ToFQDisplayString()}.End" },
				{ "Fill", $"{layoutOptionsType.ToFQDisplayString()}.Fill" }
			};

			if (layoutOptionsMap.TryGetValue(value, out var layoutOption))
			{
				return layoutOption;
			}

			if (GetRetiredName(value) is not null)
			{
				ReportRetiredName(context, xmlLineInfo, value);
				return "default";
			}
		}

		context.ReportConversionFailed(xmlLineInfo, value, Descriptors.LayoutOptionsConversionFailed);
		return "default";
	}

	internal static string? GetRetiredName(string value)
	{
		const string prefix = "LayoutOptions.";
		if (value.StartsWith(prefix, StringComparison.Ordinal))
			value = value.Substring(prefix.Length);

		return value.Equals("StartAndExpand", StringComparison.OrdinalIgnoreCase)
			|| value.Equals("CenterAndExpand", StringComparison.OrdinalIgnoreCase)
			|| value.Equals("EndAndExpand", StringComparison.OrdinalIgnoreCase)
			|| value.Equals("FillAndExpand", StringComparison.OrdinalIgnoreCase)
			? value : null;
	}

	internal static void ReportRetiredName(SourceGenContext context, IXmlLineInfo lineInfo, string value)
		=> context.ReportDiagnostic(Diagnostic.Create(Descriptors.UnsupportedLayoutOptionsExpansion,
			LocationHelpers.LocationCreate(context.ProjectItem?.RelativePath ?? string.Empty, lineInfo, value), value));
}