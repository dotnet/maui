using System;
using System.Linq;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class LayoutOptionsUnitTests : BaseTestFixture
	{
		[Fact]
		public void TestTypeConverter()
		{
			var converter = new LayoutOptionsConverter();
			Assert.True(converter.CanConvertFrom(typeof(string)));
			Assert.Equal(LayoutOptions.Center, converter.ConvertFromInvariantString("LayoutOptions.Center"));
			Assert.Equal(LayoutOptions.Center, converter.ConvertFromInvariantString("Center"));
			Assert.False(((LayoutOptions)converter.ConvertFromInvariantString("Center")).Expands);
			Assert.Throws<InvalidOperationException>(() => converter.ConvertFromInvariantString("foo"));
			Assert.Throws<InvalidOperationException>(() => converter.ConvertFromInvariantString("foo.bar"));
			Assert.Throws<InvalidOperationException>(() => converter.ConvertFromInvariantString("foo.bar.baz"));
		}

		[Fact]
		public void StandardValuesOnlyOfferConvertibleOptions()
		{
			var converter = new LayoutOptionsConverter();
			var options = converter.GetStandardValues().Cast<string>().ToArray();
			Assert.Equal(new[] { "Start", "Center", "End", "Fill" }, options);
			Assert.All(options, option => Assert.IsType<LayoutOptions>(converter.ConvertFromInvariantString(option)));
		}

		[Theory]
		[InlineData("StartAndExpand")]
		[InlineData("CenterAndExpand")]
		[InlineData("EndAndExpand")]
		[InlineData("FillAndExpand")]
		public void TypeConverterRejectsExpansion(string option)
		{
			var converter = new LayoutOptionsConverter();
			foreach (var value in new[] { option, $"LayoutOptions.{option}" })
			{
				var error = Assert.Throws<InvalidOperationException>(() => converter.ConvertFromInvariantString(value));
				Assert.Contains("use a Grid instead", error.Message, StringComparison.Ordinal);
			}
		}
	}
}