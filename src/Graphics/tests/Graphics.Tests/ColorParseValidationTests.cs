using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class ColorParseValidationTests
{
	[Theory]
	[InlineData("rgbjunk(255,0,0)")]
	[InlineData("rgb(255,0,0)junk")]
	[InlineData("rgbaExtra(255,0,0,1)")]
	[InlineData("rgba(255,0,0,1)junk")]
	[InlineData("hslOther(0,100%,50%)")]
	[InlineData("hsla(0,100%,50%,1)junk")]
	[InlineData("hsvOther(0,100%,100%)")]
	[InlineData("hsva(0,100%,100%,1)junk")]
	public void MalformedColorDoesNotSilentlyProduceAColor(string value)
	{
		Assert.False(Color.TryParse(value, out var color));
		Assert.Null(color);
		Assert.Throws<System.InvalidOperationException>(() => Color.Parse(value));
	}

	[Theory]
	[InlineData("#F00")]
	[InlineData("#FF00")]
	[InlineData("#FF0000")]
	[InlineData("#FFFF0000")]
	[InlineData("rgb(255,0,0)")]
	[InlineData(" RGBA (255, 0, 0, 1) ")]
	[InlineData("hsl(0,100%,50%)")]
	[InlineData("hsla(0,100%,50%,1)")]
	[InlineData("hsv(0,100%,100%)")]
	[InlineData("hsva(0,100%,100%,1)")]
	public void ValidExistingSyntaxIsPreserved(string value)
	{
		Assert.True(Color.TryParse(value, out var color));
		Assert.Equal(Colors.Red, color);
	}
}
