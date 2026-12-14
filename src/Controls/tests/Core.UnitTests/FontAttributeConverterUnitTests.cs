using System;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class FontAttributeConverterUnitTests : BaseTestFixture
	{
		[Theory]
		[InlineData("None", FontAttributes.None)]
		[InlineData("Bold", FontAttributes.Bold)]
		[InlineData("italic", FontAttributes.Italic)]
		[InlineData("oblique", FontAttributes.Italic)]
		[InlineData("oblique, bold", FontAttributes.Italic | FontAttributes.Bold)]
		[InlineData("bold italic", FontAttributes.Italic | FontAttributes.Bold)]
		[InlineData("   ", FontAttributes.None)]
		[InlineData(" bold , italic ", FontAttributes.Italic | FontAttributes.Bold)]
		[InlineData("normal", FontAttributes.None)]
		[InlineData("1", FontAttributes.Bold)]
		public void TestFontAttributeConverter(string input, FontAttributes expected)
		{
			var conv = new FontAttributesConverter();
			Assert.Equal(conv.ConvertFromInvariantString(input), expected);
		}

		[Theory]
		[InlineData(FontAttributes.None)]
		[InlineData(FontAttributes.Bold)]
		[InlineData(FontAttributes.Italic)]
		[InlineData(FontAttributes.Bold | FontAttributes.Italic)]
		public void FontAttributesRoundTripThroughString(FontAttributes attributes)
		{
			var conv = new FontAttributesConverter();
			var converted = conv.ConvertToInvariantString(attributes);

			Assert.Equal(attributes, conv.ConvertFromInvariantString(converted));
		}

		[Theory]
		[InlineData(FontAttributes.None, "")]
		[InlineData(FontAttributes.Bold, "Bold")]
		[InlineData(FontAttributes.Italic, "Italic")]
		[InlineData(FontAttributes.Bold | FontAttributes.Italic, "Bold, Italic")]
		[InlineData((FontAttributes)4, "")]
		[InlineData((FontAttributes)5, "Bold")]
		[InlineData((FontAttributes)7, "Bold, Italic")]
		public void ConvertToStringFormatsKnownFlags(FontAttributes attributes, string expected)
		{
			var conv = new FontAttributesConverter();

			Assert.Equal(expected, conv.ConvertToInvariantString(attributes));
		}

		[Theory]
		[InlineData(",")]
		[InlineData(",,")]
		[InlineData("Bold,,Italic")]
		[InlineData(",Bold")]
		[InlineData("Bold,")]
		[InlineData("Bold  Italic")]
		[InlineData("Bolder")]
		public void MalformedCommaTokensThrow(string input)
		{
			var conv = new FontAttributesConverter();

			Assert.Throws<InvalidOperationException>(() => conv.ConvertFromInvariantString(input));
		}
	}
}
