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

			ReadOnlySpan<char> name = strValue.AsSpan().Trim();
			if (name.StartsWith("Easing.", StringComparison.OrdinalIgnoreCase))
				name = name.Slice("Easing.".Length);

			var namedEasing = FromName(name);
			if (namedEasing is not null)
				return namedEasing;

			var parsed = EasingSyntax.Parse(strValue);
			return parsed.Kind switch
			{
				EasingSyntax.Kind.Named => FromName(parsed.Name!) ?? throw new InvalidOperationException($"Cannot convert \"{parsed.Name}\" into {typeof(Easing)}"),
				EasingSyntax.Kind.CubicBezier => CubicBezier(parsed.A, parsed.B, parsed.C, parsed.D),
				EasingSyntax.Kind.Spring => Spring(parsed.A),
				EasingSyntax.Kind.Steps => Steps((int)parsed.A, parsed.Flag),
				_ => throw new InvalidOperationException($"Cannot convert \"{strValue}\" into {typeof(Easing)}. {parsed.Error}")
			};

			static Easing? FromName(ReadOnlySpan<char> name)
			{
				if (name.Equals(nameof(Linear), StringComparison.OrdinalIgnoreCase))
					return Linear;
				if (name.Equals(nameof(SinIn), StringComparison.OrdinalIgnoreCase))
					return SinIn;
				if (name.Equals(nameof(SinOut), StringComparison.OrdinalIgnoreCase))
					return SinOut;
				if (name.Equals(nameof(SinInOut), StringComparison.OrdinalIgnoreCase))
					return SinInOut;
				if (name.Equals(nameof(CubicIn), StringComparison.OrdinalIgnoreCase))
					return CubicIn;
				if (name.Equals(nameof(CubicOut), StringComparison.OrdinalIgnoreCase))
					return CubicOut;
				if (name.Equals(nameof(CubicInOut), StringComparison.OrdinalIgnoreCase))
					return CubicInOut;
				if (name.Equals(nameof(BounceIn), StringComparison.OrdinalIgnoreCase))
					return BounceIn;
				if (name.Equals(nameof(BounceOut), StringComparison.OrdinalIgnoreCase))
					return BounceOut;
				if (name.Equals(nameof(SpringIn), StringComparison.OrdinalIgnoreCase))
					return SpringIn;
				if (name.Equals(nameof(SpringOut), StringComparison.OrdinalIgnoreCase))
					return SpringOut;
				if (name.Equals(nameof(Hold), StringComparison.OrdinalIgnoreCase))
					return Hold;

				return null;
			}
		}

		public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
		{
			if (value is not Easing easing)
			{
				throw new NotSupportedException();
			}

			if (easing.Syntax is string syntax)
			{
				return syntax;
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
			"SpringOut",
			"Hold",
			"CubicBezier(0.25, 0.1, 0.25, 1)",
			"Spring(0.2)",
			"Steps(4)"
			});
	}
}