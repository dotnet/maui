using System;
using System.ComponentModel;
using System.Globalization;

namespace Microsoft.Maui.Converters;

public sealed class GridLengthTypeConverter : TypeConverter
{
	public override bool CanConvertFrom(ITypeDescriptorContext? context, Type? sourceType)
		=> sourceType == typeof(double) || sourceType == typeof(string);

	public override object ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object? value)
	{
		if (value is double d)
			return (GridLength)d;

		var strValue = value as string ?? value?.ToString();
		if (strValue is null)
			throw new FormatException($"Invalid GridLength format: {value}");

		return ParseStringToGridLength(strValue);
	}

	internal static GridLength ParseStringToGridLength(ReadOnlySpan<char> value)
	{
		value = value.Trim();

		if (value.Length != 0)
		{
			if (value.Length == 4 && value.Equals("auto", StringComparison.OrdinalIgnoreCase))
				return GridLength.Auto;

			if (value.Length == 1 && value[0] == '*')
				return GridLength.Star;

			var lastChar = value[^1];
			if (lastChar == '*')
			{
				var prefix = value[..^1];

				if (double.TryParse(prefix, NumberStyles.Number, CultureInfo.InvariantCulture, out var starLength))
					return new GridLength(starLength, GridUnitType.Star);
			}

			if (double.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var absoluteLength))
				return new GridLength(absoluteLength);
		}

		throw new FormatException($"Invalid GridLength format: {value.ToString()}");
	}

	public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) => destinationType == typeof(string);

	public override object ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type? destinationType)
	{
		if (destinationType == typeof(string) && value is GridLength length)
			return ConvertToString(length);
		throw new NotSupportedException($"Cannot convert {value?.GetType()} to {destinationType}");

	}

	internal static string ConvertToString(GridLength length)
	{
		if (length.IsAuto)
			return "auto";
		if (length.IsStar)
			return $"{length.Value.ToString(CultureInfo.InvariantCulture)}*";
		return length.Value.ToString(CultureInfo.InvariantCulture);
	}

	/// <summary>
	/// Upper bound of characters written by <see cref="TryFormat"/>: 24 for an invariant round-trip
	/// double such as "-1.7976931348623157E+308", plus 1 for the star suffix.
	/// </summary>
	internal const int MaxFormattedLength = 25;

	/// <summary>Formats <paramref name="length"/> exactly like <see cref="ConvertToString"/>.</summary>
	internal static bool TryFormat(GridLength length, Span<char> destination, out int charsWritten)
	{
		if (length.IsAuto)
		{
			if ("auto".AsSpan().TryCopyTo(destination))
			{
				charsWritten = 4;
				return true;
			}

			charsWritten = 0;
			return false;
		}

		if (!length.Value.TryFormat(destination, out charsWritten, provider: CultureInfo.InvariantCulture))
			return false;

		if (length.IsStar)
		{
			if (charsWritten >= destination.Length)
			{
				charsWritten = 0;
				return false;
			}

			destination[charsWritten++] = '*';
		}

		return true;
	}
}