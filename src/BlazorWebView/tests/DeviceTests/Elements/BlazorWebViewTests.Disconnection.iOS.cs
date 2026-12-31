#nullable enable annotations

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Foundation;
using Microsoft.AspNetCore.Components.WebView;
using Microsoft.AspNetCore.Components.WebView.Maui;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.DeviceTests;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.MauiBlazorWebView.DeviceTests.Components;
using WebKit;
using Xunit;

namespace Microsoft.Maui.MauiBlazorWebView.DeviceTests.Elements;

public partial class BlazorWebViewTests
{
	[Fact]
	public async Task NativeCallbacksDoNotRetainRemovedBlazorWebView()
	{
		EnsureHandlerCreated(additionalCreationActions: builder => builder.Services.AddMauiBlazorWebView());

		var references = new List<WeakReference>();
		var schemeHandlers = new List<IWKUrlSchemeHandler>();
		for (int i = 0; i < 3; i++)
		{
			var (removedReferences, schemeHandler) =
				await InvokeOnMainThreadAsync<(WeakReference[], IWKUrlSchemeHandler)>(CreateAndRemoveNativeBlazorWebView);
			references.AddRange(removedReferences);
			schemeHandlers.Add(schemeHandler);
		}

		await AssertionExtensions.WaitForGC(references.ToArray());
		// WebKit owns these callbacks. Verify they do not root the removed views even when still alive.
		GC.KeepAlive(schemeHandlers);
	}

	[Fact]
	public Task BlazorWebViewCanBeReattachedAfterRemoval() =>
		RunBlazorStartupTest(async (_, webView) =>
		{
			for (int expectedValue = 0; expectedValue < 2; expectedValue++)
			{
				await webView.AttachAndRun(async () =>
				{
					await WebViewHelpers.WaitForWebViewReady(webView);
					await WebViewHelpers.WaitForControlDiv(webView, controlValueToWaitFor: expectedValue.ToString());
					await WebViewHelpers.ExecuteScriptAsync(webView, "document.getElementById('incrementButton').click()");
					await WebViewHelpers.WaitForControlDiv(webView, controlValueToWaitFor: (expectedValue + 1).ToString());
				});
			}
		},
		componentType: typeof(TestComponent1),
		waitForReady: async platformView =>
		{
			await WebViewHelpers.WaitForWebViewReady(platformView);
			await WebViewHelpers.WaitForControlDiv(platformView, controlValueToWaitFor: "0");
		});

	async Task<(WeakReference[] References, IWKUrlSchemeHandler SchemeHandler)> CreateAndRemoveNativeBlazorWebView()
	{
		var testObjects = CreateNativeBlazorWebViewTestObjects();

		await testObjects.ContainerHandler.PlatformView.AttachAndRun(() =>
		{
			Assert.NotNull(testObjects.PlatformWebView.Window);
			testObjects.Container.Content = null;
			Assert.Null(testObjects.PlatformWebView.Superview);
			Assert.Null(testObjects.PlatformWebView.Window);
			return Task.CompletedTask;
		});

		return (testObjects.ReleaseReferences(), testObjects.SchemeHandler);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	BlazorWebViewTestObjects CreateNativeBlazorWebViewTestObjects()
	{
		var blazorWebView = new BlazorWebView();
		var nativeViewInitialized = false;
		EventHandler<BlazorWebViewInitializedEventArgs> initializedHandler = (_, _) => nativeViewInitialized = true;
		blazorWebView.BlazorWebViewInitialized += initializedHandler;

		var container = new ContentView { Content = blazorWebView, HeightRequest = 400 };
		var containerHandler = CreateHandler<ContentViewHandler>(container);
		var handler = (BlazorWebViewHandler)blazorWebView.Handler;
		blazorWebView.BlazorWebViewInitialized -= initializedHandler;
		Assert.True(nativeViewInitialized);

		var platformWebView = handler.PlatformView;
		var schemeHandler = platformWebView.Configuration.GetUrlSchemeHandler("app");
		Assert.NotNull(schemeHandler);
		return new BlazorWebViewTestObjects(blazorWebView, handler, platformWebView, schemeHandler, container, containerHandler);
	}

	sealed class BlazorWebViewTestObjects(
		BlazorWebView blazorWebView,
		BlazorWebViewHandler handler,
		WKWebView platformWebView,
		IWKUrlSchemeHandler schemeHandler,
		ContentView container,
		ContentViewHandler containerHandler)
	{
		BlazorWebView? _blazorWebView = blazorWebView;
		BlazorWebViewHandler? _handler = handler;
		WKWebView? _platformWebView = platformWebView;
		ContentView? _container = container;
		ContentViewHandler? _containerHandler = containerHandler;

		public IWKUrlSchemeHandler SchemeHandler { get; } = schemeHandler;

		public WKWebView PlatformWebView =>
			_platformWebView ?? throw new InvalidOperationException("The platform WebView was released.");

		public ContentView Container =>
			_container ?? throw new InvalidOperationException("The ContentView was released.");

		public ContentViewHandler ContainerHandler =>
			_containerHandler ?? throw new InvalidOperationException("The ContentView handler was released.");

		public WeakReference[] ReleaseReferences()
		{
			var references = new WeakReference[]
			{
				new(_blazorWebView ?? throw new InvalidOperationException("The BlazorWebView was released.")),
				new(_handler ?? throw new InvalidOperationException("The BlazorWebView handler was released.")),
				new(_platformWebView ?? throw new InvalidOperationException("The platform WebView was released.")),
				new(_container ?? throw new InvalidOperationException("The ContentView was released.")),
				new(_containerHandler ?? throw new InvalidOperationException("The ContentView handler was released.")),
			};

			_blazorWebView = null;
			_handler = null;
			_platformWebView = null;
			_container = null;
			_containerHandler = null;
			return references;
		}
	}

	[Fact]
	public Task SchemeRequestsAfterDisconnectionAreIgnored() =>
		RunBlazorStartupTest((handler, webView) =>
		{
			var schemeHandler = webView.Configuration.GetUrlSchemeHandler("app");
			Assert.NotNull(schemeHandler);

			((IElementHandler)handler).DisconnectHandler();

			using var task = new DisconnectedUrlSchemeTask();
			schemeHandler.StartUrlSchemeTask(webView, task);
			return Task.CompletedTask;
		});

	[Fact]
	public Task SchemeRequestsDisconnectingDuringInterceptionAreIgnored() =>
		RunBlazorStartupTest((handler, webView) =>
		{
			var schemeHandler = webView.Configuration.GetUrlSchemeHandler("app");
			Assert.NotNull(schemeHandler);
			var intercepted = false;
			Assert.IsAssignableFrom<BlazorWebView>(handler.VirtualView).WebResourceRequested += (_, _) =>
			{
				intercepted = true;
				((IElementHandler)handler).DisconnectHandler();
			};

			using var task = new DisconnectedUrlSchemeTask();
			schemeHandler.StartUrlSchemeTask(webView, task);
			Assert.True(intercepted);
			return Task.CompletedTask;
		});

	[Fact]
	public Task NavigationAfterDisconnectionIsCancelled() =>
		RunBlazorStartupTest(async (handler, webView) =>
		{
			var navigationDelegate = webView.NavigationDelegate;
			Assert.NotNull(navigationDelegate);
			var completion = new TaskCompletionSource<WKNavigationActionPolicy>();
			using var disconnectingDelegate = new DisconnectingNavigationDelegate((action, decisionHandler) =>
			{
				decisionHandler(WKNavigationActionPolicy.Cancel);
				((IElementHandler)handler).DisconnectHandler();
				WKNavigationActionPolicy? policy = null;
				var exception = Record.Exception(() =>
					navigationDelegate.DecidePolicy(webView, action, value => policy = value));
				if (exception is not null)
					completion.TrySetException(exception);
				else if (policy.HasValue)
					completion.TrySetResult(policy.Value);
				else
					completion.TrySetException(new InvalidOperationException("The navigation policy callback was not invoked."));
			});

			webView.NavigationDelegate = disconnectingDelegate;
			using var url = new NSUrl("app://0.0.0.1/late-navigation");
			using var request = new NSUrlRequest(url);
			webView.LoadRequest(request);
			Assert.Equal(WKNavigationActionPolicy.Cancel, await completion.Task.WaitAsync(TimeSpan.FromSeconds(10)));
		});

	sealed class DisconnectingNavigationDelegate(Action<WKNavigationAction, Action<WKNavigationActionPolicy>> onNavigation) : WKNavigationDelegate
	{
		public override void DecidePolicy(WKWebView webView, WKNavigationAction navigationAction, Action<WKNavigationActionPolicy> decisionHandler) =>
			onNavigation(navigationAction, decisionHandler);
	}

	sealed class DisconnectedUrlSchemeTask : NSObject, IWKUrlSchemeTask
	{
		public NSUrlRequest Request { get; } = new NSUrlRequest(new NSUrl("app://0.0.0.1/index.html"));

		public void DidReceiveResponse(NSUrlResponse response) => throw new InvalidOperationException("A disconnected request must not receive a response.");

		public void DidReceiveData(NSData data) => throw new InvalidOperationException("A disconnected request must not receive data.");

		public void DidFinish() => throw new InvalidOperationException("A disconnected request must not finish.");

		public void DidFailWithError(NSError error) => throw new InvalidOperationException("A disconnected request must not be completed.");

		protected override void Dispose(bool disposing)
		{
			if (disposing)
				Request.Dispose();
			base.Dispose(disposing);
		}
	}
}
