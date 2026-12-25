using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml;
using Microsoft.CodeAnalysis;
using Microsoft.Maui.Controls.Xaml;
using static Microsoft.Maui.Controls.SourceGen.GeneratorHelpers;

namespace Microsoft.Maui.Controls.SourceGen.TypeConverters;

class FontSizeConverter : ISGTypeConverter
{
	public IEnumerable<string> SupportedTypes => ["FontSize", "double", "System.Double"];

	public string Convert(string value, BaseNode node, ITypeSymbol toType, IndentedTextWriter writer, SourceGenContext context, ILocalValue? parentVar = null)
	{
		var xmlLineInfo = (IXmlLineInfo)node;
		if (!string.IsNullOrEmpty(value))
		{
			value = value.Trim();
			if (double.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out double size))
				return $"{FormatInvariant(size, quoted: true)}D";

			var namedSizeSymbol = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.NamedSize")!;

			var detectedEnumValue = namedSizeSymbol.GetFields().FirstOrDefault(
				f => string.Equals(f.Name, value, StringComparison.OrdinalIgnoreCase));
			if (detectedEnumValue is not null)
			{
				var type = parentVar?.Type ?? context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Label")!;
				var deviceType = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Device")!;
				var namedSizeType = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.NamedSize")!;
				var expression = $"{deviceType.ToFQDisplayString()}.GetNamedSize(({namedSizeType.ToFQDisplayString()}){detectedEnumValue.ConstantValue}, typeof({type.ToFQDisplayString()}))";
				var line = xmlLineInfo.LineNumber;
				var column = xmlLineInfo.LinePosition;
				// Enhanced #line rejects coordinates beyond the C# compiler's supported range.
				const int maxLine = 0xfeefed;
				const int maxColumn = 0x10000;
				if (line is > 0 and <= maxLine && column is > 0 and <= maxColumn && expression.Length <= maxColumn
					&& context.ProjectItem is { EnableLineInfo: true } item)
				{
					// Spans starting before the offset map to the XAML position, not to columns in the generated call.
					return FormattableString.Invariant($"\n#line ({line},{column})-({line},{column}) {expression.Length} \"{item.AdditionalText.Path}\"\n{expression}\n#line default\n");
				}

				return expression;
			}
		}

		context.ReportConversionFailed(xmlLineInfo, value, toType, Descriptors.ConversionFailed);
		return "default";
	}
}