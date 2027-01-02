using System;
using System.ComponentModel;
using System.Globalization;

namespace Microsoft.Maui.Converters
{
	/// <inheritdoc/>
	public class CornerRadiusTypeConverter : TypeConverter
	{
		public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
			=> sourceType == typeof(string) || PrimitiveTypeConversions.IsImplicitlyConvertibleToDouble(sourceType);

		public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
			=> destinationType == typeof(string);

		public override object ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object? value)
		{
			if (PrimitiveTypeConversions.TryGetDouble(value, out double d))
			{
				return (CornerRadius)d;
			}

			// IMPORTANT! Update CornerRadiusDesignTypeConverter.IsValid if making changes here
			var strValue = value?.ToString();

			if (strValue != null)
			{
				strValue = strValue.Trim();
				ReadOnlySpan<char> span = strValue.AsSpan();
				Span<Range> ranges = stackalloc Range[5];

				if (strValue.ContainsChar(','))
				{ //Xaml
					int count = span.Split(ranges, ',');
					if (count == 4
						&& TryParse(span[ranges[0]], out double tl)
						&& TryParse(span[ranges[1]], out double tr)
						&& TryParse(span[ranges[2]], out double bl)
						&& TryParse(span[ranges[3]], out double br))
						return new CornerRadius(tl, tr, bl, br);
					if (count > 1
						&& count < 4
						&& TryParse(span[ranges[0]], out double l))
						return new CornerRadius(l);
				}
				else if (strValue.ContainsChar(' '))
				{ //CSS
					int count = span.Split(ranges, ' ');
					if (count == 2
						&& TryParse(span[ranges[0]], out double t)
						&& TryParse(span[ranges[1]], out double b))
						return new CornerRadius(t, b, b, t);
					if (count == 3
						&& TryParse(span[ranges[0]], out double tl)
						&& TryParse(span[ranges[1]], out double trbl)
						&& TryParse(span[ranges[2]], out double br))
						return new CornerRadius(tl, trbl, trbl, br);
					if (count == 4
						&& TryParse(span[ranges[0]], out tl)
						&& TryParse(span[ranges[1]], out double tr)
						&& TryParse(span[ranges[2]], out double bl)
						&& TryParse(span[ranges[3]], out br))
						return new CornerRadius(tl, tr, bl, br);
				}
				else
				{ //single uniform CornerRadius
					if (TryParse(span, out double l))
						return new CornerRadius(l);
				}
			}

			throw new InvalidOperationException($"Cannot convert \"{strValue}\" into {typeof(CornerRadius)}");
		}

		public override object ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
		{
			if (value is not CornerRadius cr)
				throw new NotSupportedException();

			return string.Create(CultureInfo.InvariantCulture, $"{cr.TopLeft}, {cr.TopRight}, {cr.BottomLeft}, {cr.BottomRight}");
		}

		static bool TryParse(ReadOnlySpan<char> s, out double result)
			=> double.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out result);
	}
}