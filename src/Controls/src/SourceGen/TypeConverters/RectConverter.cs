using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;
using Microsoft.CodeAnalysis;
using Microsoft.Maui.Controls.Xaml;
using static Microsoft.Maui.Controls.SourceGen.GeneratorHelpers;

namespace Microsoft.Maui.Controls.SourceGen.TypeConverters;

class RectConverter : ISGTypeConverter
{
	public IEnumerable<string> SupportedTypes => ["Rect", "Microsoft.Maui.Graphics.Rect"];

	public string Convert(string value, BaseNode node, ITypeSymbol toType, IndentedTextWriter writer, SourceGenContext context, ILocalValue? parentVar = null)
	{
		var xmlLineInfo = (IXmlLineInfo)node;
		// IMPORTANT! Update RectTypeDesignConverter.IsValid if making changes here
		const NumberStyles styles = NumberStyles.Number | NumberStyles.AllowExponent;
		if (!string.IsNullOrEmpty(value))
		{
			string[] xywh = value.Split([',']);
			if (xywh.Length == 4
				&& double.TryParse(xywh[0], styles, CultureInfo.InvariantCulture, out double x)
				&& double.TryParse(xywh[1], styles, CultureInfo.InvariantCulture, out double y)
				&& double.TryParse(xywh[2], styles, CultureInfo.InvariantCulture, out double w)
				&& double.TryParse(xywh[3], styles, CultureInfo.InvariantCulture, out double h))
			{
				var rectType = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Graphics.Rect")!;
				return $"new {rectType.ToFQDisplayString()}({FormatInvariant(x)}, {FormatInvariant(y)}, {FormatInvariant(w)}, {FormatInvariant(h)})";
			}
		}

		context.ReportConversionFailed(xmlLineInfo, value, Descriptors.RectConversionFailed);
		return "default";
	}
}