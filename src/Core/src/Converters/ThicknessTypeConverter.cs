using System;
using System.ComponentModel;
using System.Globalization;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Converters
{

	/// <inheritdoc/>
	public class ThicknessTypeConverter : TypeConverter
	{
		public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
			=> sourceType == typeof(string)
				|| sourceType == typeof(Size)
				|| PrimitiveTypeConversions.IsImplicitlyConvertibleToDouble(sourceType);

		public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
			=> destinationType == typeof(string);

		public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
		{
			if (PrimitiveTypeConversions.TryGetDouble(value, out double d))
			{
				return (Thickness)d;
			}
			else if (value is Size s)
			{
				return (Thickness)s;
			}

			// IMPORTANT! Update ThicknessTypeDesignConverter.IsValid if making changes here
			var strValue = value?.ToString();

			if (strValue != null)
			{
				strValue = strValue.Trim();

				ReadOnlySpan<char> span = strValue.AsSpan();
				Span<Range> ranges = stackalloc Range[5];

				if (strValue.ContainsChar(','))
				{ //Xaml
					switch (span.Split(ranges, ','))
					{
						case 2:
							if (TryParse(span[ranges[0]], out double h)
								&& TryParse(span[ranges[1]], out double v))
							{
								return new Thickness(h, v);
							}

							break;
						case 4:
							if (TryParse(span[ranges[0]], out double l)
								&& TryParse(span[ranges[1]], out double t)
								&& TryParse(span[ranges[2]], out double r)
								&& TryParse(span[ranges[3]], out double b))
							{
								return new Thickness(l, t, r, b);
							}

							break;
					}
				}
				else if (strValue.ContainsChar(' '))
				{ //CSS
					switch (span.Split(ranges, ' '))
					{
						case 2:
							if (TryParse(span[ranges[0]], out double v)
								&& TryParse(span[ranges[1]], out double h))
							{
								return new Thickness(h, v);
							}

							break;
						case 3:
							if (TryParse(span[ranges[0]], out double t)
								&& TryParse(span[ranges[1]], out h)
								&& TryParse(span[ranges[2]], out double b))
							{
								return new Thickness(h, t, h, b);
							}

							break;
						case 4:
							if (TryParse(span[ranges[0]], out t)
								&& TryParse(span[ranges[1]], out double r)
								&& TryParse(span[ranges[2]], out b)
								&& TryParse(span[ranges[3]], out double l))
							{
								return new Thickness(l, t, r, b);
							}

							break;
					}
				}
				else
				{ //single uniform thickness
					if (TryParse(span, out double l))
					{
						return new Thickness(l);
					}
				}
			}

			throw new InvalidOperationException($"Cannot convert \"{strValue}\" into {typeof(Thickness)}");
		}

		public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
		{
			if (value is not Thickness t)
			{
				throw new NotSupportedException();
			}

			return string.Create(CultureInfo.InvariantCulture, $"{t.Left}, {t.Top}, {t.Right}, {t.Bottom}");
		}

		static bool TryParse(ReadOnlySpan<char> s, out double result)
			=> double.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out result);
	}
}