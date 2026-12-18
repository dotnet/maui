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

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	public async Task BackDispatcherUsesCurrentHistoryDuringUserActivation(bool clearHistory, bool useKeyboard)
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

		await InvokeOnMainThreadAsync(async () =>
		{
			var activity = Assert.IsAssignableFrom<global::AndroidX.Activity.ComponentActivity>(
				ApplicationModel.Platform.CurrentActivity);
			var dispatcher = activity.OnBackPressedDispatcher;
			using var fallback = new RecordingBackPressedCallback();
			dispatcher.AddCallback(activity, fallback);
			try
			{
				CreateHandler<BlazorWebViewHandler, FocusedWebViewHandler>(bwv, CreateMauiContextFor(activity));
				await AttachAndRun<BlazorWebViewHandler>(bwv, async handler =>
				{
					var platformWebView = handler.PlatformView;
					await WebViewHelpers.WaitForWebViewReady(platformWebView);
					await WebViewHelpers.WaitForCondition(platformWebView, "location.pathname === '/counter'");
					Assert.True(platformWebView.IsAttachedToWindow);

					var callback = GetRegisteredBackPressedCallback(handler);
					Assert.False(platformWebView.CanGoBack());
					Assert.False(callback.Enabled);
					dispatcher.OnBackPressed();
					Assert.Equal(1, fallback.InvocationCount);

					if (useKeyboard)
						Assert.True(platformWebView.RequestFocus());

					// Keep the renderer busy past the old 500 ms activation timeout.
					await WebViewHelpers.ExecuteScriptAsync(platformWebView, """
						setTimeout(() => {
							const end = performance.now() + 2000;
							while (performance.now() < end) { }
						}, 0);
						true;
						""");

					if (useKeyboard)
					{
						using var keyDown = new KeyEvent(KeyEventActions.Down, Keycode.A);
						using var keyUp = new KeyEvent(KeyEventActions.Up, Keycode.A);
						platformWebView.DispatchKeyEvent(keyDown);
						platformWebView.DispatchKeyEvent(keyUp);
					}
					else
					{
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
					}

					Assert.True(callback.Enabled, "The dispatcher must be able to reach the callback as soon as input is delivered.");
					Assert.False(platformWebView.CanGoBack(), "The history refresh must happen before Chromium processes the input.");
					if (clearHistory)
						platformWebView.ClearHistory();

					handler.UpdateBackNavigationState();

					if (clearHistory)
					{
						Assert.False(callback.Enabled);
						dispatcher.OnBackPressed();
						Assert.Equal(2, fallback.InvocationCount);
						return;
					}

					await Task.Delay(650);
					Assert.False(platformWebView.CanGoBack(), "Chromium must still be processing the input past the old timeout.");
					Assert.True(callback.Enabled);
					dispatcher.OnBackPressed();
					Assert.True(fallback.InvocationCount == 2, $"Pending activation should fall through once; fallback count was {fallback.InvocationCount}.");
					Assert.True(callback.Enabled, "The callback should remain armed after Back falls through during pending activation.");

					await AssertHelpers.AssertEventually(() =>
					{
						if (!platformWebView.CanGoBack())
							return false;

						dispatcher.OnBackPressed();
						return true;
					}, timeout: 5000, interval: 10, message: "The focused WebView did not expose reachable history after activation.");
					Assert.True(fallback.InvocationCount == 2, $"Back should navigate reachable WebView history without falling through; fallback count was {fallback.InvocationCount}.");
					await WebViewHelpers.WaitForCondition(platformWebView, "location.pathname === '/'");
					await AssertHelpers.AssertEventually(() => !callback.Enabled, message: "Back should become disabled after returning to the first history entry.");
					dispatcher.OnBackPressed();
					Assert.Equal(3, fallback.InvocationCount);
				});
			}
			finally
			{
				fallback.Remove();
			}
		});
	}

	[Fact]
	public async Task ScrollingDoesNotEnableBackCallbackForSkippedHistory()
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
					"""
					<div style="height: 300vh"></div>
					<script>history.pushState(null, '', '/counter');</script>
					</body>
					""", StringComparison.Ordinal) },
			},
		};
		bwv.RootComponents.Add(new RootComponent { ComponentType = typeof(MauiBlazorWebView.DeviceTests.Components.NoOpComponent), Selector = "#app", });

		await InvokeOnMainThreadAsync(() => AttachAndRun<BlazorWebViewHandler>(bwv, async handler =>
		{
			var webView = handler.PlatformView;
			await WebViewHelpers.WaitForWebViewReady(webView);
			await WebViewHelpers.WaitForCondition(webView, "location.pathname === '/counter'");

			var callback = GetRegisteredBackPressedCallback(handler);
			using (var history = webView.CopyBackForwardList())
				Assert.True(history.CurrentIndex > 0);
			Assert.False(webView.CanGoBack());
			Assert.False(callback.Enabled);

			var downTime = SystemClock.UptimeMillis();
			DispatchTouch(MotionEventActions.Down, webView.Height * 0.8f);
			await Task.Delay(50);
			DispatchTouch(MotionEventActions.Move, webView.Height * 0.5f);
			await Task.Delay(50);
			DispatchTouch(MotionEventActions.Move, webView.Height * 0.2f);
			await Task.Delay(50);
			DispatchTouch(MotionEventActions.Up, webView.Height * 0.2f);

			var callbackEnabledAtRelease = callback.Enabled;
			await WebViewHelpers.WaitForCondition(webView, "window.scrollY > 0");
			Assert.False(callbackEnabledAtRelease, "Finishing a scroll must not arm the back callback.");
			Assert.False(webView.CanGoBack());
			Assert.False(callback.Enabled);

			void DispatchTouch(MotionEventActions action, float y)
			{
				using var motion = MotionEvent.Obtain(downTime, SystemClock.UptimeMillis(), action, webView.Width / 2f, y, MetaKeyStates.None);
				motion.SetSource(InputSourceType.Touchscreen);
				Assert.True(webView.DispatchTouchEvent(motion));
			}
		}));
	}

	sealed class FocusedWebViewHandler : BlazorWebViewHandler
	{
		internal override BlazorAndroidWebView CreateAndroidWebView(global::Android.Content.Context context) =>
			new FocusedWebView(context);
	}

	sealed class FocusedWebView(global::Android.Content.Context context) : BlazorAndroidWebView(context)
	{
		// Back is dispatched directly in this test, so it needn't depend on which window Android has in front.
		public override bool HasWindowFocus => IsAttachedToWindow;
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
