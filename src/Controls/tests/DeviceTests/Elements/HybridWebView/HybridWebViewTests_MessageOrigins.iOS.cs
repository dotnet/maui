#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using WebKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

public partial class HybridWebViewTests_MessageOrigins
{
	[Theory]
	[InlineData("app://0.0.0.1/index.html", "empty", 0)]
	[InlineData("https://example.invalid/", "empty", 1)]
	[InlineData("app://0.0.0.1/index.html", "iframe", 1)]
	public Task BinaryAppleOriginRequiresALocalReferer(string referer, string destination, int expected) =>
		RunTest(async view =>
		{
			view.BinaryInvoker = new EchoBinaryInvoker();
			var handler = Assert.IsType<HybridWebViewHandler>(view.Handler);
			using var script = handler.GetHybridScriptStream();
			var headers = new Dictionary<string, string>
			{
				["Origin"] = "null",
				["Referer"] = referer,
				["Sec-Fetch-Dest"] = destination,
				[HybridWebViewHandler.BinaryTokenHeader] = HybridWebViewHandler.BinaryTokenValue,
				["X-Maui-Binary-Session"] = handler.BinaryDocumentSession,
				["X-Maui-Binary-Operation"] = "begin",
				["X-Maui-Binary-Id"] = "1",
				["X-Maui-Binary-Metadata"] = Uri.EscapeDataString("{\"MethodName\":\"echo\",\"Length\":0}"),
			};
			Assert.Equal(expected, (await handler.InvokeDotNetBinaryAsync(headers, "POST", true, false))[0]);
		});

	sealed class EchoBinaryInvoker : HybridWebViewBinaryInvoker
	{
		public override Task<byte[]> InvokeAsync(HybridWebViewBinaryRequest request, CancellationToken cancellationToken) =>
			Task.FromResult(request.Payload);
	}

	private static partial async Task LoadOtherOriginDocumentAsync(
		HybridWebViewHandler handler,
		HybridWebView hybridWebView,
		string html)
	{
		var navigationDelegate = new NavigationDelegate();
		var previousNavigationDelegate = handler.PlatformView.NavigationDelegate;
		handler.PlatformView.NavigationDelegate = navigationDelegate;

		try
		{
			handler.PlatformView.LoadHtmlString(html, new NSUrl(OtherOrigin));
			await navigationDelegate.NavigationCompleted.Task.WaitAsync(OperationWaitTimeout);
		}
		finally
		{
			handler.PlatformView.NavigationDelegate = previousNavigationDelegate;
		}
	}

	sealed class NavigationDelegate : WKNavigationDelegate
	{
		public TaskCompletionSource NavigationCompleted { get; } =
			new(TaskCreationOptions.RunContinuationsAsynchronously);

		public override void DidFinishNavigation(WKWebView webView, WKNavigation? navigation) =>
			NavigationCompleted.TrySetResult();

		public override void DidFailNavigation(WKWebView webView, WKNavigation? navigation, NSError error) =>
			NavigationCompleted.TrySetException(new InvalidOperationException(error.LocalizedDescription));

		public override void DidFailProvisionalNavigation(WKWebView webView, WKNavigation? navigation, NSError error) =>
			NavigationCompleted.TrySetException(new InvalidOperationException(error.LocalizedDescription));
	}
}
