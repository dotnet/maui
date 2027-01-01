using System.ComponentModel;
using System.Globalization;
using Controls.Core.Design;

namespace Microsoft.Maui.Controls.Design
{
	/// <summary>
	/// Provides design-time type conversion for Rect values.
	/// </summary>
	public class RectTypeDesignConverter : StringConverter
	{
		/// <inheritdoc/>
		public override bool IsValid(ITypeDescriptorContext context, object value)
		{
			// MUST MATCH Rect.TryParse
			int? count = DesignTypeConverterHelper.TryParseNumbers(value?.ToString(), ',', 4, NumberStyles.Number | NumberStyles.AllowExponent);
			return count == 4;
		}
	}
}
