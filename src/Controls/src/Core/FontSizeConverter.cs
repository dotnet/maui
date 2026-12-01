using System;
using System.ComponentModel;
using System.Globalization;
using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls
{
	/// <summary>Converts a string into a font size.</summary>
	[ProvideCompiled("Microsoft.Maui.Controls.XamlC.FontSizeTypeConverter")]
	//FIXME rename to FontSizeTypeConverter
	public class FontSizeConverter : TypeConverter, IExtendedTypeConverter
	{
		public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
			=> sourceType == typeof(string);

		public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
			=> destinationType == typeof(string);

		object IExtendedTypeConverter.ConvertFromInvariantString(string value, IServiceProvider serviceProvider)
		{
			if (serviceProvider == null)
			{
				throw new ArgumentNullException(nameof(serviceProvider));
			}

			if (value != null)
			{
				value = value.Trim();
				if (double.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out double size))
				{
					return size;
				}

				var ignoreCase = (serviceProvider.GetService(typeof(IConverterOptions)) as IConverterOptions)?.IgnoreCase ?? false;
				ThrowIfNamedSize(value, ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
			}
			throw new InvalidOperationException(string.Format("Cannot convert \"{0}\" into {1}", value, typeof(double)));
		}

		public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
		{
			var strValue = value?.ToString();

			if (strValue != null)
			{
				if (double.TryParse(strValue, NumberStyles.Number, CultureInfo.InvariantCulture, out double size))
					return size;
				strValue = strValue.Trim();

				ThrowIfNamedSize(strValue, StringComparison.Ordinal);
			}
			throw new InvalidOperationException(string.Format("Cannot convert \"{0}\" into {1}", strValue, typeof(double)));
		}

		static readonly string[] s_namedSizes = ["Default", "Micro", "Small", "Medium", "Large", "Body", "Header", "Title", "Subtitle", "Caption"];

		static void ThrowIfNamedSize(string value, StringComparison comparison)
		{
			foreach (var namedSize in s_namedSizes)
			{
				if (value.Equals(namedSize, comparison))
					throw new InvalidOperationException($"Named font size \"{value}\" is no longer supported. Use a numeric font size instead. See https://github.com/dotnet/maui/issues/30927");
			}
		}

		public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
		{
			if (value is not double d)
				throw new NotSupportedException();
			return $"{d.ToString(CultureInfo.InvariantCulture)}";
		}
	}
}
