using System;
using System.ComponentModel;
using System.Globalization;

namespace Microsoft.Maui.Converters
{
	/// <inheritdoc/>
	public class KeyboardTypeConverter : TypeConverter
	{
		public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
			=> sourceType == typeof(string);

		public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
			=> destinationType == typeof(string);

		public override object ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object? value)
		{
			var strValue = value?.ToString();

			if (strValue != null)
			{
				ReadOnlySpan<char> name = strValue.AsSpan();
				int dotIndex = name.IndexOf('.');
				if (dotIndex >= 0 && name.Slice(0, dotIndex).SequenceEqual(nameof(Keyboard)))
				{
					name = name.Slice(dotIndex + 1);
				}

				if (name.IndexOf('.') < 0 && GetKeyboard(name) is Keyboard keyboard)
				{
					return keyboard;
				}
			}

			throw new InvalidOperationException(string.Format("Cannot convert \"{0}\" into {1}", strValue, typeof(Keyboard)));
		}

		static Keyboard? GetKeyboard(ReadOnlySpan<char> name) => name switch
		{
			nameof(Keyboard.Plain) => Keyboard.Plain,
			nameof(Keyboard.Chat) => Keyboard.Chat,
			nameof(Keyboard.Default) => Keyboard.Default,
			nameof(Keyboard.Email) => Keyboard.Email,
			nameof(Keyboard.Numeric) => Keyboard.Numeric,
			nameof(Keyboard.Telephone) => Keyboard.Telephone,
			nameof(Keyboard.Text) => Keyboard.Text,
			nameof(Keyboard.Url) => Keyboard.Url,
			nameof(Keyboard.Date) => Keyboard.Date,
			nameof(Keyboard.Password) => Keyboard.Password,
			nameof(Keyboard.Time) => Keyboard.Time,
			_ => null,
		};

		public override object ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
		{
			if (!(value is Keyboard keyboard))
			{
				throw new NotSupportedException();
			}

			if (keyboard == Keyboard.Plain)
			{
				return nameof(Keyboard.Plain);
			}

			if (keyboard == Keyboard.Chat)
			{
				return nameof(Keyboard.Chat);
			}

			if (keyboard == Keyboard.Default)
			{
				return nameof(Keyboard.Default);
			}

			if (keyboard == Keyboard.Email)
			{
				return nameof(Keyboard.Email);
			}

			if (keyboard == Keyboard.Numeric)
			{
				return nameof(Keyboard.Numeric);
			}

			if (keyboard == Keyboard.Telephone)
			{
				return nameof(Keyboard.Telephone);
			}

			if (keyboard == Keyboard.Text)
			{
				return nameof(Keyboard.Text);
			}

			if (keyboard == Keyboard.Url)
			{
				return nameof(Keyboard.Url);
			}

			if (keyboard == Keyboard.Date)
			{
				return nameof(Keyboard.Date);
			}

			if (keyboard == Keyboard.Time)
			{
				return nameof(Keyboard.Time);
			}

			if (keyboard == Keyboard.Password)
			{
				return nameof(Keyboard.Password);
			}

			throw new NotSupportedException();
		}
	}
}