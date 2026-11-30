#nullable enable
using System;
using System.Threading.Tasks;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

public partial class HybridWebViewTests_EvaluateJavaScriptAsync
{
	[Fact]
	public Task EvaluationAfterFailedInitializationReportsError() =>
		RunTest(new Controls.HybridWebView
		{
			HybridRoot = "HybridTestRoot",
			DefaultFile = "index.html",
			WidthRequest = 100,
			HeightRequest = 100,
		}, async (handler, view) =>
		{
			var platformView = (MauiHybridWebView)handler.PlatformView;
			var readyTask = platformView.WebViewReadyTask;
			var failure = new InvalidOperationException("Controller creation failed.");
			try
			{
				platformView.WebViewReadyTask = Task.FromException<bool>(failure);
				var reported = await Assert.ThrowsAsync<InvalidOperationException>(
					() => view.EvaluateJavaScriptAsync("1+1").WaitAsync(TimeSpan.FromSeconds(5)));
				Assert.Same(failure, reported);
			}
			finally
			{
				platformView.WebViewReadyTask = readyTask;
			}
		});

	[Fact]
	public Task EvaluationAfterDisconnectedInitializationReportsError() =>
		RunTest(new Controls.HybridWebView
		{
			HybridRoot = "HybridTestRoot",
			DefaultFile = "index.html",
			WidthRequest = 100,
			HeightRequest = 100,
		}, async (handler, view) =>
		{
			var platformView = (MauiHybridWebView)handler.PlatformView;
			var readyTask = platformView.WebViewReadyTask;
			try
			{
				platformView.WebViewReadyTask = Task.FromResult(false);
				await Assert.ThrowsAsync<InvalidOperationException>(
					() => view.EvaluateJavaScriptAsync("1+1").WaitAsync(TimeSpan.FromSeconds(5)));
			}
			finally
			{
				platformView.WebViewReadyTask = readyTask;
			}
		});
}
