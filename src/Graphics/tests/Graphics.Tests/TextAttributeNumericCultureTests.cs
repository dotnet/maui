using System.Globalization;
using Microsoft.Maui.Graphics.Text;
using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class TextAttributeNumericCultureTests
{
	[Fact]
	public void MissingOrInvalidFloatAttributesKeepTheFallback()
	{
		var attributes = new TextAttributes();
		Assert.Equal(10, attributes.GetFloatAttribute(TextAttribute.FontSize, 10));
		attributes[TextAttribute.FontSize] = "not a number";
		Assert.Equal(10, attributes.GetFloatAttribute(TextAttribute.FontSize, 10));
	}

	[Theory]
	[InlineData("en-US")]
	[InlineData("de-DE")]
	[InlineData("fr-FR")]
	public void FloatAttributesReadTheirInvariantSerializedValues(string culture)
	{
		var previous = CultureInfo.CurrentCulture;
		try
		{
			CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
			var attributes = new TextAttributes();
			attributes.SetFloatAttribute(TextAttribute.FontSize, 12.5f, 10);
			Assert.Equal("12.5", attributes[TextAttribute.FontSize]);
			Assert.Equal(12.5f, attributes.GetFloatAttribute(TextAttribute.FontSize, 10));
		}
		finally
		{
			CultureInfo.CurrentCulture = previous;
		}
	}
}
