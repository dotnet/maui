using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components.WebView.Maui;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.MauiBlazorWebView.DeviceTests.Components;
using Xunit;

namespace Microsoft.Maui.MauiBlazorWebView.DeviceTests.Elements;

public partial class BlazorWebViewTests
{
	[Fact]
	public async Task AppTypeReplacementStartsWhileObsoleteHostIsWaiting()
	{
		var gate = new AppTypeRenderGate();
		EnsureHandlerCreated(additionalCreationActions: builder =>
		{
			builder.Services.AddMauiBlazorWebView().Services.AddSingleton(gate);
		});

		await InvokeOnMainThreadAsync(async () =>
		{
			var view = new BlazorWebView { AppType = typeof(GatedHostApp) };
			var handler = CreateHandler<BlazorWebViewHandler>(view);
			try
			{
				await gate.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
				view.AppType = typeof(TestHostApp);

				await WebViewHelpers.WaitForWebViewReady(handler.PlatformView);
				await WebViewHelpers.WaitForControlDiv(handler.PlatformView, controlValueToWaitFor: "0");

				var root = Assert.Single(view.RootComponents);
				Assert.Throws<InvalidOperationException>(() => { view.AppType = null; });
				Assert.Equal(typeof(TestHostApp), view.AppType);
				Assert.Same(root, Assert.Single(view.RootComponents));
			}
			finally
			{
				gate.Release.TrySetResult();
				((IElementHandler)handler).DisconnectHandler();
			}
		});
	}

	[Fact]
	public async Task AppTypeReconnectReusesPendingHostRender()
	{
		var gate = new AppTypeRenderGate();
		EnsureHandlerCreated(additionalCreationActions: builder =>
		{
			builder.Services.AddMauiBlazorWebView().Services.AddSingleton(gate);
		});

		await InvokeOnMainThreadAsync(async () =>
		{
			var view = new BlazorWebView { AppType = typeof(GatedHostApp) };
			var handler = CreateHandler<BlazorWebViewHandler>(view);
			try
			{
				await gate.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
				((IElementHandler)handler).DisconnectHandler();
				var disconnectedHandler = handler;
				handler = CreateHandler<BlazorWebViewHandler>(view);
				gate.Release.TrySetResult();

				await WebViewHelpers.WaitForWebViewReady(handler.PlatformView);
				await WebViewHelpers.WaitForControlDiv(handler.PlatformView, controlValueToWaitFor: "0");
				await WebViewHelpers.WaitForCondition(handler.PlatformView, "document.getElementById('secondCounter')?.textContent === '0'");
				Assert.Collection(view.RootComponents,
					root => Assert.Equal("#app", root.Selector),
					root => Assert.Equal("#app-1", root.Selector));
				Assert.Equal(1, gate.Starts);
				Assert.False(disconnectedHandler.IsWebViewStarted);

				await WebViewHelpers.ExecuteScriptAsync(handler.PlatformView, "document.getElementById('secondCounter').click()");
				await WebViewHelpers.WaitForCondition(handler.PlatformView, "document.getElementById('secondCounter')?.textContent === '1'");
				await WebViewHelpers.WaitForControlDiv(handler.PlatformView, controlValueToWaitFor: "0");
				await WebViewHelpers.ExecuteScriptAsync(handler.PlatformView, "document.getElementById('incrementButton').click()");
				await WebViewHelpers.WaitForControlDiv(handler.PlatformView, controlValueToWaitFor: "1");
				await WebViewHelpers.WaitForCondition(handler.PlatformView, "document.getElementById('secondCounter')?.textContent === '1'");
			}
			finally
			{
				gate.Release.TrySetResult();
				((IElementHandler)handler).DisconnectHandler();
			}
		});
	}

	[Fact]
	public async Task AppTypeRenderFailureUsesPhysicalHostAndRetriesOnReconnect()
	{
		var gate = new AppTypeRenderGate();
		EnsureHandlerCreated(additionalCreationActions: builder =>
		{
			builder.Services.AddMauiBlazorWebView().Services.AddSingleton(gate);
		});

		await InvokeOnMainThreadAsync(async () =>
		{
			var view = new BlazorWebView { AppType = typeof(GatedHostApp), HostPage = "wwwroot/index.html" };
			var handler = CreateHandler<BlazorWebViewHandler>(view);
			try
			{
				await gate.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
				gate.Release.SetException(new InvalidOperationException("Host initialization failed."));
				await WebViewHelpers.WaitForWebViewReady(handler.PlatformView);
				await WebViewHelpers.WaitForCondition(handler.PlatformView, "document.getElementById('physical-app-type-fallback') !== null");
				Assert.True(handler.IsWebViewStarted);
				Assert.False(view.IsAppTypeRendered);
				Assert.Empty(view.RootComponents);

				((IElementHandler)handler).DisconnectHandler();
				gate.Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
				gate.Release.SetResult();
				handler = CreateHandler<BlazorWebViewHandler>(view);
				await WebViewHelpers.WaitForWebViewReady(handler.PlatformView);
				await WebViewHelpers.WaitForControlDiv(handler.PlatformView, controlValueToWaitFor: "0");
				Assert.True(view.IsAppTypeRendered);
				Assert.Collection(view.RootComponents,
					root => Assert.Equal("#app", root.Selector),
					root => Assert.Equal("#app-1", root.Selector));
			}
			finally
			{
				gate.Release.TrySetResult();
				((IElementHandler)handler).DisconnectHandler();
			}
		});
	}

	internal sealed class AppTypeRenderGate
	{
		public int Starts { get; private set; }
		public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
		public TaskCompletionSource Release { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public void MarkStarted()
		{
			Starts++;
			Started.TrySetResult();
		}
	}

	[Fact]
	public async Task AppTypeRendersHostDocumentAndAttachesComponent()
	{
		EnsureHandlerCreated(additionalCreationActions: appBuilder =>
		{
			appBuilder.Services.AddMauiBlazorWebView();
		});

		// No HostPage and no RootComponents: AppType renders the full document (its <head>, static
		// markup and script) and converts the interactive <TestComponent1 @rendermode> into a mount
		// element at #app plus an attach registration.
		var bwv = new BlazorWebView
		{
			AppType = typeof(TestHostApp),
		};

		await InvokeOnMainThreadAsync(async () =>
		{
			var bwvHandler = CreateHandler<BlazorWebViewHandler>(bwv);
			var platformWebView = bwvHandler.PlatformView;
			await WebViewHelpers.WaitForWebViewReady(platformWebView);

			// The interactive component rendered by AppType should be live and start at 0.
			await WebViewHelpers.WaitForControlDiv(platformWebView, controlValueToWaitFor: "0");

			// The static document authored in AppType (TestHostApp) should be the served host page.
			var hostMarker = await WebViewHelpers.ExecuteScriptAsync(
				platformWebView,
				"(document.body.innerText.indexOf('coming from AppType') >= 0 ? 'yes' : 'no')");
			Assert.Equal("yes", hostMarker.Trim('"'));

			// Clicking the button in the attached component increments the counter, proving the
			// converted <TestComponent1 @rendermode> is interactive.
			await WebViewHelpers.ExecuteScriptAsync(platformWebView, "document.getElementById('incrementButton').click()");
			await WebViewHelpers.WaitForControlDiv(platformWebView, controlValueToWaitFor: "1");

			var counterValue = await WebViewHelpers.ExecuteScriptAsync(platformWebView, "document.getElementById('counterValue').innerText");
			Assert.Equal("1", counterValue.Trim('"'));
		});
	}

	[Fact]
	public async Task GeneratedRootCanBeRemovedAndReplacedInRunningWebView()
	{
		EnsureHandlerCreated(additionalCreationActions: builder => builder.Services.AddMauiBlazorWebView());
		await InvokeOnMainThreadAsync(async () =>
		{
			var view = new BlazorWebView { AppType = typeof(TestHostApp) };
			var handler = CreateHandler<BlazorWebViewHandler>(view);
			try
			{
				var platformView = handler.PlatformView;
				await WebViewHelpers.WaitForWebViewReady(platformView);
				await WebViewHelpers.WaitForControlDiv(platformView, controlValueToWaitFor: "0");

				var generated = Assert.Single(view.RootComponents);
				Assert.True(view.RootComponents.Remove(generated));
				await WebViewHelpers.WaitForCondition(platformView, "document.getElementById('counterValue') === null");

				view.RootComponents.Add(new RootComponent { Selector = generated.Selector, ComponentType = typeof(TestComponent1) });
				await WebViewHelpers.WaitForControlDiv(platformView, controlValueToWaitFor: "0");
				await WebViewHelpers.ExecuteScriptAsync(platformView, "document.getElementById('incrementButton').click()");
				await WebViewHelpers.WaitForControlDiv(platformView, controlValueToWaitFor: "1");
			}
			finally
			{
				((IElementHandler)handler).DisconnectHandler();
			}
		});
	}

	[Fact]
	public async Task AppTypeSupportsDynamicHeadViaHeadOutlet()
	{
		EnsureHandlerCreated(additionalCreationActions: appBuilder =>
		{
			appBuilder.Services.AddMauiBlazorWebView();
		});

		// The host document (TestHostAppWithHead) declares <HeadOutlet> and a component that sets
		// <PageTitle>. BlazorWebView attaches HeadOutlet at head::after, so the PageTitle should
		// update the live document title from its static initial value.
		var bwv = new BlazorWebView
		{
			AppType = typeof(TestHostAppWithHead),
		};

		await InvokeOnMainThreadAsync(async () =>
		{
			var bwvHandler = CreateHandler<BlazorWebViewHandler>(bwv);
			var platformWebView = bwvHandler.PlatformView;
			await WebViewHelpers.WaitForWebViewReady(platformWebView);

			// Wait for the interactive component to render.
			await WebViewHelpers.WaitForControlDiv(platformWebView, controlValueToWaitFor: "ready");

			// The document started with <title>Initial Title</title>; the interactive PageTitle,
			// rendered into the attached HeadOutlet, should have updated it.
			var title = await WebViewHelpers.ExecuteScriptAsync(platformWebView, "document.title");
			Assert.Equal("Updated Title", title.Trim('"'));
		});
	}

	[Fact]
	public async Task AppTypeResolvesFingerprintedAssetsViaAssets()
	{
		EnsureHandlerCreated(additionalCreationActions: appBuilder =>
		{
			appBuilder.Services.AddMauiBlazorWebView();
		});

		// The host document references a static asset via @Assets. With the bundled manifest,
		// @Assets should resolve to the fingerprinted URL, and requesting that URL should serve the
		// physical asset file.
		var bwv = new BlazorWebView
		{
			AppType = typeof(TestHostAppWithAssets),
		};

		await InvokeOnMainThreadAsync(async () =>
		{
			var bwvHandler = CreateHandler<BlazorWebViewHandler>(bwv);
			var platformWebView = bwvHandler.PlatformView;
			await WebViewHelpers.WaitForWebViewReady(platformWebView);
			await WebViewHelpers.WaitForControlDiv(platformWebView, controlValueToWaitFor: "0");

			// @Assets should have emitted the fingerprinted URL, not the plain asset path.
			var src = await WebViewHelpers.ExecuteScriptAsync(platformWebView, "document.getElementById('assetImg').getAttribute('src')");
			src = src.Trim('"');
			Assert.Contains("_content/WebViewAppShared/background.", src, StringComparison.Ordinal);
			Assert.DoesNotContain("background.png", src, StringComparison.Ordinal); // fingerprinted, e.g. background.<hash>.png
			Assert.EndsWith(".png", src, StringComparison.Ordinal);

			// The fingerprinted URL must actually serve the physical asset: the image should load
			// (non-zero natural size proves real image bytes were served for the fingerprinted route).
			var loaded = false;
			for (var i = 0; i < 30 && !loaded; i++)
			{
				var result = await WebViewHelpers.ExecuteScriptAsync(
					platformWebView,
					"(function(){ var img = document.getElementById('assetImg'); return (img.complete && img.naturalWidth > 0) ? 'yes' : 'no'; })()");
				loaded = result.Trim('"').Equals("yes", StringComparison.OrdinalIgnoreCase);
				if (!loaded)
				{
					await Task.Delay(500);
				}
			}
			Assert.True(loaded, "The fingerprinted asset URL should serve the physical image file.");
		});
	}
}
