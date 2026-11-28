using System;
using System.ComponentModel;
using System.Globalization;
using static Microsoft.Maui.Easing;

namespace Microsoft.Maui.Converters
{
	/// <inheritdoc/>
	public class EasingTypeConverter : TypeConverter
	{
		public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
			=> sourceType == typeof(string) || sourceType == typeof(Func<double, double>);

		public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
			=> destinationType == typeof(string);

		public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
		{
			if (value is null)
			{
				return null;
			}

			var strValue = value as string ?? value.ToString();

			if (string.IsNullOrWhiteSpace(strValue))
			{
				return null;
			}

			ReadOnlySpan<char> name = strValue.AsSpan();
			int dotIndex = name.IndexOf('.');
			if (dotIndex >= 0
				&& name.Slice(dotIndex + 1).IndexOf('.') < 0
				&& Compare(name.Slice(0, dotIndex), nameof(Easing)))
				name = name.Slice(dotIndex + 1);

			if (Compare(name, nameof(Linear)))
				return Linear;
			if (Compare(name, nameof(SinIn)))
				return SinIn;
			if (Compare(name, nameof(SinOut)))
				return SinOut;
			if (Compare(name, nameof(SinInOut)))
				return SinInOut;
			if (Compare(name, nameof(CubicIn)))
				return CubicIn;
			if (Compare(name, nameof(CubicOut)))
				return CubicOut;
			if (Compare(name, nameof(CubicInOut)))
				return CubicInOut;
			if (Compare(name, nameof(BounceIn)))
				return BounceIn;
			if (Compare(name, nameof(BounceOut)))
				return BounceOut;
			if (Compare(name, nameof(SpringIn)))
				return SpringIn;
			if (Compare(name, nameof(SpringOut)))
				return SpringOut;

			throw new InvalidOperationException($"Cannot convert \"{name.ToString()}\" into {typeof(Easing)}");

			static bool Compare(ReadOnlySpan<char> left, string right) =>
				left.Equals(right, StringComparison.OrdinalIgnoreCase);
		}

		public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
		{
			if (value is not Easing easing)
			{
				throw new NotSupportedException();
			}

			return easing switch
			{
				_ when easing.Equals(Linear) => nameof(Linear),
				_ when easing.Equals(SinIn) => nameof(SinIn),
				_ when easing.Equals(SinOut) => nameof(SinOut),
				_ when easing.Equals(SinInOut) => nameof(SinInOut),
				_ when easing.Equals(CubicIn) => nameof(CubicIn),
				_ when easing.Equals(CubicOut) => nameof(CubicOut),
				_ when easing.Equals(CubicInOut) => nameof(CubicInOut),
				_ when easing.Equals(BounceIn) => nameof(BounceIn),
				_ when easing.Equals(BounceOut) => nameof(BounceOut),
				_ when easing.Equals(SpringIn) => nameof(SpringIn),
				_ when easing.Equals(SpringOut) => nameof(SpringOut),
				_ => throw new NotSupportedException(),
			};
		}

		public override bool GetStandardValuesSupported(ITypeDescriptorContext? context)
			=> true;

		public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context)
			=> false;

		public override StandardValuesCollection? GetStandardValues(ITypeDescriptorContext? context)
			=> new(new[] {
			"Linear",
			"SinOut",
			"SinIn",
			"SinInOut",
			"CubicIn",
			"CubicOut",
			"CubicInOut",
			"BounceOut",
			"BounceIn",
			"SpringIn",
			"SpringOut"
			});
	}
}