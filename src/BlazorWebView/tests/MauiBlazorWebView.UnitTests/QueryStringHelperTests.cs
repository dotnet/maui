using Microsoft.AspNetCore.Components.WebView;

namespace Microsoft.Maui.MauiBlazorWebView.UnitTests;

public class QueryStringHelperTests
{
	[Theory]
	[InlineData("sprites/icons.svg#zoom_in", "sprites/icons.svg")]
	[InlineData("sprites/icons.svg#zoom_in?v=1", "sprites/icons.svg")]
	[InlineData("app://0.0.0.1/sprites/icons.svg#some_icon", "app://0.0.0.1/sprites/icons.svg")]
	[InlineData("https://0.0.0.1/sprites/icons.svg#some_icon?value=1", "https://0.0.0.1/sprites/icons.svg")]
	[InlineData("sprites/icons.svg?v=1#some_icon", "sprites/icons.svg")]
	[InlineData("sprites/icons.svg?v=1", "sprites/icons.svg")]
	[InlineData("sprites/icons%23name%3F.svg", "sprites/icons%23name%3F.svg")]
	[InlineData("sprites/icons%23name%3F.svg#", "sprites/icons%23name%3F.svg")]
	[InlineData("sprites/icons.svg", "sprites/icons.svg")]
	[InlineData("", "")]
	[InlineData(null, "")]
	public void RemovePossibleQueryString_StripsQueryAndFragment(string? url, string expected)
	{
		Assert.Equal(expected, QueryStringHelper.RemovePossibleQueryString(url));
	}
}
