using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls
{
	/// <summary>Converts a comma-separated string of grid lengths to a <see cref="ColumnDefinitionCollection"/>.</summary>
	[ProvideCompiled("Microsoft.Maui.Controls.XamlC.ColumnDefinitionCollectionTypeConverter")]
	public class ColumnDefinitionCollectionTypeConverter : TypeConverter
	{
		public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
			=> sourceType == typeof(string);

		public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
			=> destinationType == typeof(string);

		public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
		{
			var strValue = value as string ?? value?.ToString()
				?? throw new InvalidOperationException(string.Format("Cannot convert \"{0}\" into {1}", value, typeof(ColumnDefinitionCollection)));

			// fast path for no value or empty string
			if (strValue.Length == 0)
				return new ColumnDefinitionCollection();

			var unsplit = (ReadOnlySpan<char>)strValue;
			var count = unsplit.Count(',') + 1;
			var definitions = new List<ColumnDefinition>(count);
			foreach (var range in unsplit.Split(','))
			{
				var length = Converters.GridLengthTypeConverter.ParseStringToGridLength(unsplit[range]);
				definitions.Add(new ColumnDefinition(length));
			}

			return new ColumnDefinitionCollection(definitions, copy: false);
		}


		public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
		{
			if (value is not ColumnDefinitionCollection definitions)
				throw new NotSupportedException();

			var count = definitions.Count;

			// fast path for empty or single definitions
			if (count == 0)
				return string.Empty;
			if (count == 1)
				return Converters.GridLengthTypeConverter.ConvertToString(definitions[0].Width);

			// each item needs at most MaxFormattedLength chars plus ", "; stackalloc for typical counts
			var maxLength = count * (Converters.GridLengthTypeConverter.MaxFormattedLength + 2);
			Span<char> buffer = maxLength <= 512 ? stackalloc char[512] : new char[maxLength];
			var written = 0;
			for (var i = 0; i < count; i++)
			{
				if (i > 0)
				{
					buffer[written++] = ',';
					buffer[written++] = ' ';
				}

				if (!Converters.GridLengthTypeConverter.TryFormat(definitions[i].Width, buffer[written..], out var charsWritten))
					throw new InvalidOperationException($"Cannot format {definitions[i].Width}");
				written += charsWritten;
			}

			return new string(buffer[..written]);
		}
	}
}
