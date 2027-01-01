using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components.WebView.Maui;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Microsoft.Maui.MauiBlazorWebView.DeviceTests.Elements;

public partial class BlazorWebViewTests
{
	[Fact]
	public async Task HandlerDisconnectingWhileServingRequestKeepsAppRunning()
	{
		EnsureHandlerCreated(additionalCreationActions: appBuilder =>
		{
			appBuilder.Services.AddMauiBlazorWebView();
		});

		var hostPageOpened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		using var handlerDisconnected = new ManualResetEventSlim();
		var bwv = new BlazorWebViewWithCustomFiles
		{
			HostPage = "wwwroot/index.html",
			CustomFiles = new Dictionary<string, string>
			{
				{ "index.html", TestStaticFilesContents.DefaultMauiIndexHtmlContent },
			},
			// Runs on the WebView thread that serves the host page, after it got the handler's WebViewManager and
			// before it reads the handler's view, so the handler disconnects in between.
			FileOpened = path =>
			{
				if (path.EndsWith("index.html", StringComparison.Ordinal))
				{
					hostPageOpened.TrySetResult();
					handlerDisconnected.Wait(TimeSpan.FromSeconds(10));
				}
			},
		};

		await InvokeOnMainThreadAsync(async () =>
		{
			var bwvHandler = CreateHandler<BlazorWebViewHandler>(bwv);
			await hostPageOpened.Task.WaitAsync(TimeSpan.FromSeconds(10));

			((IElementHandler)bwvHandler).DisconnectHandler();
			handlerDisconnected.Set();

			// The WebView rethrows an exception from that thread on the UI thread, which ends the process.
			await Task.Delay(TimeSpan.FromSeconds(1));
		});
	}
}
