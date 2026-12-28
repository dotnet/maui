using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml;
using Microsoft.CodeAnalysis;
using Microsoft.Maui.Controls.Xaml;
using static Microsoft.Maui.Controls.SourceGen.GeneratorHelpers;
using static Microsoft.Maui.Controls.SourceGen.LocationHelpers;

namespace Microsoft.Maui.Controls.SourceGen.TypeConverters;

class FontSizeConverter : ISGTypeConverter
{
	static readonly string[] s_namedSizes = ["Default", "Micro", "Small", "Medium", "Large", "Body", "Header", "Title", "Subtitle", "Caption"];

	public IEnumerable<string> SupportedTypes => ["FontSize", "double", "System.Double"];

	public string Convert(string value, BaseNode node, ITypeSymbol toType, IndentedTextWriter writer, SourceGenContext context, ILocalValue? parentVar = null)
	{
		var xmlLineInfo = (IXmlLineInfo)node;
		if (!string.IsNullOrEmpty(value))
		{
			value = value.Trim();
			if (double.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out double size))
				return $"{FormatInvariant(size, quoted: true)}D";

			if (GetRetiredName(value) is string namedSize)
			{
				ReportRetiredName(context, xmlLineInfo, value, namedSize);
				return "default";
			}
		}

		context.ReportConversionFailed(xmlLineInfo, value, toType, Descriptors.ConversionFailed);
		return "default";
	}

	internal static string? GetRetiredName(string value)
		=> s_namedSizes.FirstOrDefault(n => string.Equals(n, value, StringComparison.OrdinalIgnoreCase));

	internal static void ReportRetiredName(SourceGenContext context, IXmlLineInfo lineInfo, string value, string namedSize)
	{
		var location = lineInfo.LineNumber > 0 ? LocationCreate(context.ProjectItem?.RelativePath ?? string.Empty, lineInfo, value) : null;
		context.ReportDiagnostic(Diagnostic.Create(Descriptors.ObsoleteFontSize, location, namedSize));
	}
}