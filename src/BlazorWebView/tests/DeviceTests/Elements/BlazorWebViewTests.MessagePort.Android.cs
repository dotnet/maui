#nullable enable

using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components.WebView.Maui;
using Microsoft.Maui.MauiBlazorWebView.DeviceTests.Components;
using Xunit;
using PlatformWebView = Android.Webkit.WebView;

namespace Microsoft.Maui.MauiBlazorWebView.DeviceTests.Elements;

public partial class BlazorWebViewTests
{
	[Fact]
	public Task MessagesToThePageAreNotWindowMessages() => RunMessagePortTest(async (_, platformWebView) =>
	{
		await WebViewHelpers.ExecuteScriptAsync(platformWebView, """
			window.__windowMessageCount = 0;
			window.addEventListener('message', function () { window.__windowMessageCount++; }, false);
			""");

		await ClickIncrementButtonAsync(platformWebView);

		var windowMessageCount = await WebViewHelpers.ExecuteScriptAsync(platformWebView, "window.__windowMessageCount");
		Assert.Equal("0", windowMessageCount);
	});

	[Fact]
	public Task MessagesReachThePageAfterTheMessageChannelIsSetUpAgain() => RunMessagePortTest(async (bwvHandler, platformWebView) =>
	{
		var webViewManager = bwvHandler.WebviewManager;
		Assert.NotNull(webViewManager);

		// The page already has a port, so it ignores the one from this channel.
		webViewManager.SetUpMessageChannel();

		await ClickIncrementButtonAsync(platformWebView);
	});

	Task RunMessagePortTest(Func<BlazorWebViewHandler, PlatformWebView, Task> test) => RunBlazorStartupTest(
		test,
		componentType: typeof(TestComponent1),
		waitForReady: async platformWebView =>
		{
			await WebViewHelpers.WaitForWebViewReady(platformWebView);
			await WebViewHelpers.WaitForControlDiv(platformWebView, controlValueToWaitFor: "0");
		});

	// The click goes to .NET and the new count comes back in a render batch.
	static async Task ClickIncrementButtonAsync(PlatformWebView platformWebView)
	{
		await WebViewHelpers.ExecuteScriptAsync(platformWebView, "document.getElementById('incrementButton').click()");
		await WebViewHelpers.WaitForControlDiv(platformWebView, controlValueToWaitFor: "1");
	}
}
