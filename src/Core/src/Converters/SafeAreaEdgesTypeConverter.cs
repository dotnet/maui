using System;
using System.ComponentModel;
using System.Globalization;

namespace Microsoft.Maui.Converters
{
	/// <summary>
	/// Type converter for SafeAreaEdges struct, supporting XAML parsing of 
	/// SafeArea.Ignore attached property values.
	/// </summary>
	public class SafeAreaEdgesTypeConverter : TypeConverter
	{
		public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
			=> sourceType == typeof(string);

		public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
			=> destinationType == typeof(string);

		public override object ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object? value)
		{
			// IMPORTANT! Update SafeAreaEdgesTypeDesignConverter.IsValid if making changes here
			var strValue = value?.ToString();

			if (strValue != null)
			{
				strValue = strValue.Trim();

				// Split by comma - if no comma, we get a single part.
				// Every part is validated, but only the first four are kept since that's the most we can use.
				Span<SafeAreaRegions> regions = stackalloc SafeAreaRegions[4];
				int count = 0;

				foreach (Range range in strValue.AsSpan().Split(','))
				{
					var region = ParseRegion(strValue.AsSpan(range).Trim());
					if (count < regions.Length)
					{
						regions[count] = region;
					}

					count++;
				}

				// Convert array to SafeAreaEdges using the same logic as before
				return count switch
				{
					1 => new SafeAreaEdges(regions[0]),
					2 => new SafeAreaEdges(regions[0], regions[1]), // horizontal, vertical
					4 => new SafeAreaEdges(regions[0], regions[1], regions[2], regions[3]), // left, top, right, bottom
					_ => throw new FormatException($"SafeAreaEdges must have 1, 2, or 4 values, but got {count}")
				};
			}

			throw new FormatException($"Cannot convert \"{strValue}\" into {typeof(SafeAreaEdges)}");
		}

		static SafeAreaRegions ParseRegion(ReadOnlySpan<char> part)
		{
			// Performance optimization: use string comparison instead of Enum.TryParse
			// since SafeAreaRegions has specific values
			if (part.Equals("All", StringComparison.OrdinalIgnoreCase))
			{
				return SafeAreaRegions.All;
			}
			else if (part.Equals("None", StringComparison.OrdinalIgnoreCase))
			{
				return SafeAreaRegions.None;
			}
			else if (part.Equals("Container", StringComparison.OrdinalIgnoreCase))
			{
				return SafeAreaRegions.Container;
			}
			else if (part.Equals("SoftInput", StringComparison.OrdinalIgnoreCase))
			{
				return SafeAreaRegions.SoftInput;
			}
			else if (part.Equals("Default", StringComparison.OrdinalIgnoreCase))
			{
				return SafeAreaRegions.Default;
			}

			throw new FormatException($"Cannot convert \"{part.ToString()}\" into {typeof(SafeAreaRegions)}");
		}

		public override object ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
		{
			if (value is not SafeAreaEdges edges)
				throw new NotSupportedException();

			return edges.ToString();
		}
	}
}