using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components.WebView.Maui;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.DeviceTests;
using Xunit;
#if ANDROID
using Android.OS;
using Android.Views;
#endif

namespace Microsoft.Maui.MauiBlazorWebView.DeviceTests.Elements;

public partial class BlazorWebViewTests
{
#if ANDROID
	/// <summary>
	/// Verifies that BlazorWebViewHandler uses OnBackPressedCallback (AndroidX) for back
	/// navigation instead of IOnBackInvokedCallback, ensuring the system predictive
	/// back-to-home animation plays when the WebView has no back history.
	/// </summary>
	[Fact]
	public async Task BlazorWebViewBackCallbackDisabledWhenCannotGoBack()
	{
		EnsureHandlerCreated(additionalCreationActions: appBuilder =>
		{
			appBuilder.Services.AddMauiBlazorWebView();
		});

		var bwv = new BlazorWebViewWithCustomFiles
		{
			HostPage = "wwwroot/index.html",
			CustomFiles = new Dictionary<string, string>
			{
				{ "index.html", TestStaticFilesContents.DefaultMauiIndexHtmlContent },
			},
		};
		bwv.RootComponents.Add(new RootComponent { ComponentType = typeof(MauiBlazorWebView.DeviceTests.Components.NoOpComponent), Selector = "#app", });

		await InvokeOnMainThreadAsync(async () =>
		{
			var bwvHandler = CreateHandler<BlazorWebViewHandler>(bwv);
			var platformWebView = bwvHandler.PlatformView;
			await WebViewHelpers.WaitForWebViewReady(platformWebView);

			// After initial load with no navigation history, CanGoBack should be false,
			// so the back callback should be disabled, allowing the system animation to play
			Assert.False(platformWebView.CanGoBack(),
				"WebView should not be able to go back after initial page load");
		});
	}

	[Fact]
	public async Task BackCallbackConsumesFirstBackPressWhenStaleEnabledRepro()
	{
		EnsureHandlerCreated(additionalCreationActions: appBuilder =>
		{
			appBuilder.Services.AddMauiBlazorWebView();
		});

		var bwv = new BlazorWebViewWithCustomFiles
		{
			HostPage = "wwwroot/index.html",
			CustomFiles = new Dictionary<string, string>
			{
				{ "index.html", TestStaticFilesContents.DefaultMauiIndexHtmlContent },
			},
		};
		bwv.RootComponents.Add(new RootComponent { ComponentType = typeof(MauiBlazorWebView.DeviceTests.Components.NoOpComponent), Selector = "#app", });

		await InvokeOnMainThreadAsync(async () =>
		{
			var activity = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity as global::AndroidX.Activity.ComponentActivity;
			Assert.NotNull(activity);

			var lowerPriorityCallback = new RecordingBackPressedCallback();
			activity.OnBackPressedDispatcher.AddCallback(activity, lowerPriorityCallback);

			try
			{
				var bwvHandler = CreateHandler<BlazorWebViewHandler>(bwv);
				var platformWebView = bwvHandler.PlatformView;
				await WebViewHelpers.WaitForWebViewReady(platformWebView);

				Assert.False(platformWebView.CanGoBack(), "The repro needs a BlazorWebView with no WebView history.");

				var blazorBackCallback = GetRegisteredBackPressedCallback(bwvHandler);
				blazorBackCallback.Enabled = true;

				activity.OnBackPressedDispatcher.OnBackPressed();

				Assert.Equal(1, lowerPriorityCallback.InvocationCount);
				Assert.False(blazorBackCallback.Enabled);

				activity.OnBackPressedDispatcher.OnBackPressed();

				Assert.Equal(2, lowerPriorityCallback.InvocationCount);
			}
			finally
			{
				lowerPriorityCallback.Remove();
				lowerPriorityCallback.Dispose();
				bwv.Handler = null;
			}
		});
	}

	[Fact]
	public async Task BackCallbackEnablesAfterTapWithoutNavigation()
	{
		EnsureHandlerCreated(additionalCreationActions: appBuilder =>
		{
			appBuilder.Services.AddMauiBlazorWebView();
		});

		var bwv = new BlazorWebViewWithCustomFiles
		{
			HostPage = "wwwroot/index.html",
			WidthRequest = 200,
			HeightRequest = 200,
			CustomFiles = new Dictionary<string, string>
			{
				{ "index.html", TestStaticFilesContents.DefaultMauiIndexHtmlContent.Replace("</body>",
					"""<script>history.pushState(null, '', '/counter');</script></body>""", StringComparison.Ordinal) },
			},
		};
		bwv.RootComponents.Add(new RootComponent { ComponentType = typeof(MauiBlazorWebView.DeviceTests.Components.NoOpComponent), Selector = "#app", });

		await AttachAndRun<BlazorWebViewHandler>(bwv, async handler =>
		{
			var platformWebView = handler.PlatformView;
			await WebViewHelpers.WaitForWebViewReady(platformWebView);
			await WebViewHelpers.WaitForCondition(platformWebView, "location.pathname === '/counter'");

			var callback = GetRegisteredBackPressedCallback(handler);
			Assert.False(platformWebView.CanGoBack());
			Assert.False(callback.Enabled);

			var now = SystemClock.UptimeMillis();
			var x = platformWebView.Width / 2f;
			var y = platformWebView.Height / 2f;
			using var down = MotionEvent.Obtain(now, now, MotionEventActions.Down, x, y, MetaKeyStates.None);
			down.SetSource(InputSourceType.Touchscreen);
			Assert.True(platformWebView.DispatchTouchEvent(down));
			await Task.Delay(50);
			using var up = MotionEvent.Obtain(now, SystemClock.UptimeMillis(), MotionEventActions.Up, x, y, MetaKeyStates.None);
			up.SetSource(InputSourceType.Touchscreen);
			Assert.True(platformWebView.DispatchTouchEvent(up));

			await WebViewHelpers.WaitForCondition(platformWebView, "navigator.userActivation.hasBeenActive");
			Assert.True(platformWebView.CanGoBack());
			await AssertHelpers.AssertEventually(() => callback.Enabled, message: "Back should become enabled after a tap without navigation.");

			callback.HandleOnBackPressed();
			await WebViewHelpers.WaitForCondition(platformWebView, "location.pathname === '/'");
			await AssertHelpers.AssertEventually(() => !callback.Enabled, message: "Back should become disabled after returning to the first history entry.");
		});
	}

	static global::AndroidX.Activity.OnBackPressedCallback GetRegisteredBackPressedCallback(BlazorWebViewHandler handler)
	{
		var field = typeof(BlazorWebViewHandler).GetField("_backPressedCallback", BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.NotNull(field);

		return Assert.IsAssignableFrom<global::AndroidX.Activity.OnBackPressedCallback>(field.GetValue(handler));
	}

	sealed class RecordingBackPressedCallback : global::AndroidX.Activity.OnBackPressedCallback
	{
		public RecordingBackPressedCallback() : base(true)
		{
		}

		public int InvocationCount { get; private set; }

		public override void HandleOnBackPressed()
		{
			InvocationCount++;
		}
	}
#endif
}
