#nullable enable

using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Components.WebView.Maui;
using Xunit;

namespace Microsoft.Maui.MauiBlazorWebView.DeviceTests.Elements;

public partial class BlazorWebViewTests
{
	[Theory]
	[InlineData(false, null, null, "/counter", false)]
	[InlineData(true, "https", null, "/counter", false)]
	[InlineData(true, null, "example.invalid", "/counter", false)]
	[InlineData(true, null, null, null, false)]
	[InlineData(true, null, null, "relative", false)]
	[InlineData(true, null, null, "app://example.invalid/counter", false)]
	[InlineData(true, null, null, "/counter", true)]
	public void ScriptMessageDispatchRequiresTrustedMainFrame(
		bool isMainFrame, string? protocol, string? host, string? source, bool shouldDispatch)
	{
		var appOrigin = BlazorWebViewHandler.AppOriginUri;
		var sourceUrl = source?.StartsWith('/', StringComparison.Ordinal) == true ? new Uri(appOrigin, source).AbsoluteUri : source;
		var calls = new List<(Uri Source, string Message)>();

		var dispatched = BlazorWebViewHandler.TryDispatchScriptMessage(
			isMainFrame, protocol ?? appOrigin.Scheme, host ?? appOrigin.Host, sourceUrl, "test message",
			(uri, message) => calls.Add((uri, message)));

		if (shouldDispatch)
		{
			Assert.True(dispatched);
			Assert.Equal((new Uri(appOrigin, "counter"), "test message"), Assert.Single(calls));
		}
		else
		{
			Assert.False(dispatched);
			Assert.Empty(calls);
		}
	}
}
