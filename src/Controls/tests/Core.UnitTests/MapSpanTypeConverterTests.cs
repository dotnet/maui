using System;
using System.Globalization;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Maps;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class MapSpanTypeConverterTests : BaseTestFixture
	{
		[Fact]
		public void ConvertFromValidString()
		{
			var converter = new MapSpanTypeConverter();
			var result = (MapSpan)converter.ConvertFrom(null, CultureInfo.InvariantCulture, "36.9628,-122.0195,0.01,0.02")!;

			Assert.Equal(36.9628, result.Center.Latitude, 4);
			Assert.Equal(-122.0195, result.Center.Longitude, 4);
			Assert.Equal(0.01, result.LatitudeDegrees, 10);
			Assert.Equal(0.02, result.LongitudeDegrees, 10);
		}

		[Fact]
		public void ConvertFromWithSpaces()
		{
			var converter = new MapSpanTypeConverter();
			var result = (MapSpan)converter.ConvertFrom(null, CultureInfo.InvariantCulture, " 36.9628 , -122.0195 , 0.01 , 0.02 ")!;

			Assert.Equal(36.9628, result.Center.Latitude, 4);
			Assert.Equal(-122.0195, result.Center.Longitude, 4);
		}

		[Theory]
		[InlineData(36.9628, -122.0195, 0.01, 0.02, "36.9628,-122.0195,0.01,0.02")]
		[InlineData(0, 0, 90, 180, "0,0,90,180")]
		[InlineData(1e-7, -1e-7, 0.5, 1.25, "1E-07,-1E-07,0.5,1.25")]
		public void ConvertToString(double latitude, double longitude, double latitudeDegrees, double longitudeDegrees, string expected)
		{
			var converter = new MapSpanTypeConverter();
			var span = new MapSpan(new Location(latitude, longitude), latitudeDegrees, longitudeDegrees);
			var result = converter.ConvertTo(null, CultureInfo.InvariantCulture, span, typeof(string));

			Assert.Equal(expected, result);
		}

		[Theory]
		[InlineData("fr-FR")]
		[InlineData("de-DE")]
		public void ConvertToStringIgnoresCurrentAndSuppliedCulture(string cultureName)
		{
			var originalCulture = CultureInfo.CurrentCulture;
			try
			{
				CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
				var converter = new MapSpanTypeConverter();
				var span = new MapSpan(new Location(36.9628, -122.0195), 0.01, 0.02);

				Assert.Equal("36.9628,-122.0195,0.01,0.02",
					converter.ConvertTo(null, CultureInfo.CurrentCulture, span, typeof(string)));
			}
			finally
			{
				CultureInfo.CurrentCulture = originalCulture;
			}
		}

		[Theory]
		[InlineData(null)]
		[InlineData("36.9628,-122.0195,0.01,0.02")]
		public void ConvertToInvalidValueThrows(object value)
		{
			var converter = new MapSpanTypeConverter();
			Assert.Throws<NotSupportedException>(() =>
				converter.ConvertTo(null, CultureInfo.InvariantCulture, value, typeof(string)));
		}

		[Fact]
		public void ConvertFromInvalidStringThrows()
		{
			var converter = new MapSpanTypeConverter();
			Assert.Throws<InvalidOperationException>(() =>
				converter.ConvertFrom(null, CultureInfo.InvariantCulture, "invalid"));
		}

		[Fact]
		public void ConvertFromTooFewPartsThrows()
		{
			var converter = new MapSpanTypeConverter();
			Assert.Throws<InvalidOperationException>(() =>
				converter.ConvertFrom(null, CultureInfo.InvariantCulture, "36.9628,-122.0195"));
		}

		[Theory]
		[InlineData("1,2,3")]
		[InlineData("1,2,3,4,5")]
		[InlineData("1,2,3,")]
		[InlineData("1,2,,4")]
		[InlineData("1,2,3,abc")]
		public void ConvertFromWrongPartCountOrMalformedThrows(string value)
		{
			var converter = new MapSpanTypeConverter();
			Assert.Throws<InvalidOperationException>(() =>
				converter.ConvertFrom(null, CultureInfo.InvariantCulture, value));
		}

		[Fact]
		public void ConvertFromEmptyStringThrows()
		{
			var converter = new MapSpanTypeConverter();
			Assert.Throws<InvalidOperationException>(() =>
				converter.ConvertFrom(null, CultureInfo.InvariantCulture, ""));
		}

		[Fact]
		public void CanConvertFromString()
		{
			var converter = new MapSpanTypeConverter();
			Assert.True(converter.CanConvertFrom(null, typeof(string)));
			Assert.False(converter.CanConvertFrom(null, typeof(int)));
		}

		[Fact]
		public void RoundTrip()
		{
			var converter = new MapSpanTypeConverter();
			var original = new MapSpan(new Location(47.6062, -122.3321), 0.5, 0.5);
			var str = (string)converter.ConvertTo(null, CultureInfo.InvariantCulture, original, typeof(string))!;
			var result = (MapSpan)converter.ConvertFrom(null, CultureInfo.InvariantCulture, str)!;

			Assert.Equal(original.Center.Latitude, result.Center.Latitude, 10);
			Assert.Equal(original.Center.Longitude, result.Center.Longitude, 10);
			Assert.Equal(original.LatitudeDegrees, result.LatitudeDegrees, 10);
			Assert.Equal(original.LongitudeDegrees, result.LongitudeDegrees, 10);
		}
	}
}
