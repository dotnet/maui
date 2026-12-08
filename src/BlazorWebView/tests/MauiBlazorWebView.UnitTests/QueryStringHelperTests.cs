using Microsoft.AspNetCore.Components.WebView;

namespace Microsoft.Maui.MauiBlazorWebView.UnitTests;

public class QueryStringHelperTests
{
	[Theory]
	[InlineData("sprites/icons.svg#zoom_in", "sprites/icons.svg")]
	[InlineData("sprites/icons.svg?v=1#zoom_in", "sprites/icons.svg")]
	[InlineData("sprites/icons.svg#zoom_in?v=1", "sprites/icons.svg")]
	[InlineData("sprites/icons.svg?v=1", "sprites/icons.svg")]
	[InlineData("sprites/icons.svg", "sprites/icons.svg")]
	[InlineData("", "")]
	[InlineData(null, "")]
	public void RemovePossibleQueryString_ExcludesQueryAndFragment(string? url, string expected)
	{
		Assert.Equal(expected, QueryStringHelper.RemovePossibleQueryString(url));
	}
}
