using System;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls.Shapes
{
	/// <summary>
	/// A type converter that converts strings to <see cref="PointCollection"/> objects.
	/// </summary>
	public class PointCollectionConverter : TypeConverter
	{
		public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
			=> sourceType == typeof(string) || sourceType == typeof(Point[]);

		public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
			=> destinationType == typeof(string);

		public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
		{
			if (value is Point[] pointArray)
			{
				return (PointCollection)pointArray;
			}

			var strValue = value?.ToString() ?? string.Empty;

			var points = strValue.AsSpan();
			var pointCollection = new PointCollection();
			double x = 0;
			bool hasX = false;

			foreach (Range range in points.SplitAny(' ', ','))
			{
				var point = points[range];
				if (point.IsWhiteSpace())
				{
					continue;
				}

				if (double.TryParse(point, NumberStyles.Number, CultureInfo.InvariantCulture, out double number))
				{
					if (!hasX)
					{
						x = number;
						hasX = true;
					}
					else
					{
						pointCollection.Add(new Point(x, number));
						hasX = false;
					}
				}
				else
				{
					throw new InvalidOperationException(string.Format("Cannot convert \"{0}\" into {1}", point.ToString(), typeof(double)));
				}
			}

			if (hasX)
			{
				throw new InvalidOperationException(string.Format("Cannot convert string into PointCollection"));
			}

			return pointCollection;
		}

		public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
		{
			if (value is not PointCollection pc)
			{
				throw new NotSupportedException();
			}

			var sb = new StringBuilder();
			for (var i = 0; i < pc.Count; i++)
			{
				if (i > 0)
				{
					sb.Append(", ");
				}

				var point = pc[i];
				sb.Append(CultureInfo.InvariantCulture, $"{point.X}, {point.Y}");
			}

			return sb.ToString();
		}
	}
}
