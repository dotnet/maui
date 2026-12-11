using System;
using System.Globalization;
using Microsoft.Maui.Devices.Sensors;
using Xunit;

namespace Tests
{
	public class LocationTypeConverter_Tests
	{
		[Fact]
		public void ConvertFromValidString()
		{
			var converter = new LocationTypeConverter();
			var result = (Location)converter.ConvertFrom(null, CultureInfo.InvariantCulture, "36.9628066,-122.0194722")!;

			Assert.Equal(36.9628066, result.Latitude, 7);
			Assert.Equal(-122.0194722, result.Longitude, 7);
		}

		[Fact]
		public void ConvertFromWithSpaces()
		{
			var converter = new LocationTypeConverter();
			var result = (Location)converter.ConvertFrom(null, CultureInfo.InvariantCulture, " 36.9628066 , -122.0194722 ")!;

			Assert.Equal(36.9628066, result.Latitude, 7);
			Assert.Equal(-122.0194722, result.Longitude, 7);
		}

		[Fact]
		public void ConvertFromNegativeValues()
		{
			var converter = new LocationTypeConverter();
			var result = (Location)converter.ConvertFrom(null, CultureInfo.InvariantCulture, "-33.8688,151.2093")!;

			Assert.Equal(-33.8688, result.Latitude, 4);
			Assert.Equal(151.2093, result.Longitude, 4);
		}

		[Fact]
		public void ConvertFromZero()
		{
			var converter = new LocationTypeConverter();
			var result = (Location)converter.ConvertFrom(null, CultureInfo.InvariantCulture, "0,0")!;

			Assert.Equal(0, result.Latitude);
			Assert.Equal(0, result.Longitude);
		}

		[Fact]
		public void ConvertToString()
		{
			var converter = new LocationTypeConverter();
			var location = new Location(36.9628066, -122.0194722);
			var result = converter.ConvertTo(null, CultureInfo.InvariantCulture, location, typeof(string));

			Assert.Equal("36.9628066,-122.0194722", result);
		}

		[Theory]
		[InlineData(0, 0, "0,0")]
		[InlineData(-33.8688, 151.2093, "-33.8688,151.2093")]
		[InlineData(1E-10, -2E-10, "1E-10,-2E-10")]
		public void ConvertToPreservesExactOutput(double latitude, double longitude, string expected)
		{
			var converter = new LocationTypeConverter();
			var result = converter.ConvertTo(null, CultureInfo.InvariantCulture, new Location(latitude, longitude), typeof(string));

			Assert.Equal(expected, result);
		}

		[Theory]
		[InlineData("de-DE")]
		[InlineData("fr-FR")]
		public void ConvertToUsesInvariantCultureRegardlessOfCurrentCulture(string cultureName)
		{
			var originalCulture = CultureInfo.CurrentCulture;
			try
			{
				var culture = CultureInfo.GetCultureInfo(cultureName);
				CultureInfo.CurrentCulture = culture;
				var converter = new LocationTypeConverter();
				var result = converter.ConvertTo(null, culture, new Location(1.5, -2.25), typeof(string));

				Assert.Equal("1.5,-2.25", result);
			}
			finally
			{
				CultureInfo.CurrentCulture = originalCulture;
			}
		}

		[Theory]
		[InlineData(null)]
		[InlineData("1,2")]
		public void ConvertToInvalidValueThrows(object value)
		{
			var converter = new LocationTypeConverter();
			Assert.Throws<NotSupportedException>(() =>
				converter.ConvertTo(null, CultureInfo.InvariantCulture, value, typeof(string)));
		}

		[Fact]
		public void ConvertFromInvalidStringThrows()
		{
			var converter = new LocationTypeConverter();
			Assert.Throws<InvalidOperationException>(() =>
				converter.ConvertFrom(null, CultureInfo.InvariantCulture, "invalid"));
		}

		[Fact]
		public void ConvertFromEmptyStringThrows()
		{
			var converter = new LocationTypeConverter();
			Assert.Throws<InvalidOperationException>(() =>
				converter.ConvertFrom(null, CultureInfo.InvariantCulture, ""));
		}

		[Fact]
		public void ConvertFromTooManyPartsThrows()
		{
			var converter = new LocationTypeConverter();
			Assert.Throws<InvalidOperationException>(() =>
				converter.ConvertFrom(null, CultureInfo.InvariantCulture, "1,2,3"));
		}

		[Theory]
		[InlineData("1")]
		[InlineData("1,")]
		[InlineData(",2")]
		[InlineData("1,,2")]
		[InlineData("1,2,")]
		[InlineData("1;2")]
		[InlineData("1,abc")]
		public void ConvertFromMalformedStringThrows(string value)
		{
			var converter = new LocationTypeConverter();
			Assert.Throws<InvalidOperationException>(() =>
				converter.ConvertFrom(null, CultureInfo.InvariantCulture, value));
		}

		[Fact]
		public void ConvertFromUsesInvariantCultureRegardlessOfCulture()
		{
			var converter = new LocationTypeConverter();
			var result = (Location)converter.ConvertFrom(null, new CultureInfo("de-DE"), "\t1.5,\t-2.25 ")!;

			Assert.Equal(1.5, result.Latitude);
			Assert.Equal(-2.25, result.Longitude);
		}

		[Fact]
		public void CanConvertFromString()
		{
			var converter = new LocationTypeConverter();
			Assert.True(converter.CanConvertFrom(null, typeof(string)));
			Assert.False(converter.CanConvertFrom(null, typeof(int)));
		}

		[Fact]
		public void CanConvertToString()
		{
			var converter = new LocationTypeConverter();
			Assert.True(converter.CanConvertTo(null, typeof(string)));
			Assert.False(converter.CanConvertTo(null, typeof(int)));
		}

		[Fact]
		public void RoundTrip()
		{
			var converter = new LocationTypeConverter();
			var original = new Location(47.6062, -122.3321);
			var str = (string)converter.ConvertTo(null, CultureInfo.InvariantCulture, original, typeof(string))!;
			var result = (Location)converter.ConvertFrom(null, CultureInfo.InvariantCulture, str)!;

			Assert.Equal(original.Latitude, result.Latitude, 10);
			Assert.Equal(original.Longitude, result.Longitude, 10);
		}
	}
}
