using System;
using System.Threading.Tasks;
using Android.Views;
using Android.Webkit;
using Android.Widget;
using AndroidX.Activity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Maui;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using static global::Android.Views.ViewGroup;
using AWebView = global::Android.Webkit.WebView;
using Path = System.IO.Path;

namespace Microsoft.AspNetCore.Components.WebView.Maui
{
	public partial class BlazorWebViewHandler : ViewHandler<IBlazorWebView, AWebView>
	{
		private WebViewClient? _webViewClient;
		private WebChromeClient? _webChromeClient;
		private AndroidWebKitWebViewManager? _webviewManager;
		internal AndroidWebKitWebViewManager? WebviewManager => _webviewManager;
		private BlazorWebViewBackCallback? _backPressedCallback;

		private ILogger? _logger;
		internal ILogger Logger => _logger ??= Services!.GetService<ILogger<BlazorWebViewHandler>>() ?? NullLogger<BlazorWebViewHandler>.Instance;

		protected override AWebView CreatePlatformView()
		{
			Logger.CreatingAndroidWebkitWebView();

#pragma warning disable CA1416, CA1412, CA1422 // Validate platform compatibility
			var blazorAndroidWebView = new BlazorAndroidWebView(Context!)
			{
#pragma warning disable 618 // This can probably be replaced with LinearLayout(LayoutParams.MatchParent, LayoutParams.MatchParent); just need to test that theory
				LayoutParameters = new AbsoluteLayout.LayoutParams(LayoutParams.MatchParent, LayoutParams.MatchParent, 0, 0)
#pragma warning restore 618
			};
#pragma warning restore CA1416, CA1412, CA1422 // Validate platform compatibility

			BlazorAndroidWebView.SetWebContentsDebuggingEnabled(enabled: DeveloperTools.Enabled);

			if (blazorAndroidWebView.Settings != null)
			{
				// To allow overriding UrlLoadingStrategy.OpenInWebView and open links in browser with a _blank target
				blazorAndroidWebView.Settings.SetSupportMultipleWindows(true);

				blazorAndroidWebView.Settings.JavaScriptEnabled = true;
				blazorAndroidWebView.Settings.DomStorageEnabled = true;
				blazorAndroidWebView.Settings.MinimumFontSize = 1;
				blazorAndroidWebView.Settings.MinimumLogicalFontSize = 1;
			}

			_webViewClient = new WebKitWebViewClient(this);
			blazorAndroidWebView.SetWebViewClient(_webViewClient);

			_webChromeClient = new BlazorWebChromeClient(Context.GetActivity() ?? Microsoft.Maui.ApplicationModel.Platform.CurrentActivity);
			blazorAndroidWebView.SetWebChromeClient(_webChromeClient);

			Logger.CreatedAndroidWebkitWebView();

			return blazorAndroidWebView;
		}

		/// <summary>
		/// Connects the handler to the Android <see cref="AWebView"/> and registers a
		/// <see cref="OnBackPressedCallback"/> so the WebView can consume back presses
		/// before the containing page is popped or the back-to-home animation plays.
		/// </summary>
		/// <param name="platformView">The native Android <see cref="AWebView"/> instance associated with this handler.</param>
		/// <remarks>
		/// The callback normally stays disabled when there is no reachable back history so the
		/// predictive back-to-home animation can play. After a touch with skipped history,
		/// it briefly stays enabled to check the live history if Back arrives before Chromium
		/// reports that the history has become reachable.
		/// <para>
		/// The callback is lifecycle-scoped to the <see cref="AndroidX.Activity.ComponentActivity"/>
		/// so it is automatically removed when the activity is destroyed.
		/// </para>
		/// <para>
		/// <b>Multiple instances:</b> The <see cref="AndroidX.Activity.OnBackPressedDispatcher"/>
		/// is LIFO; the last-added callback fires first. If that WebView can't handle the back press
		/// (e.g. it lost focus or was detached), <see cref="BlazorWebViewBackCallback.HandleOnBackPressed"/>
		/// disables itself so the next callback in the stack gets a chance.
		/// </para>
		/// <para>
		/// <b>Note:</b> This requires <see cref="Microsoft.Maui.ApplicationModel.Platform.CurrentActivity"/>
		/// to be a <see cref="AndroidX.Activity.ComponentActivity"/> (which all MAUI apps use via
		/// <c>MauiAppCompatActivity</c>). Custom activities not extending <c>ComponentActivity</c>
		/// will not register this callback.
		/// </para>
		/// </remarks>
		protected override void ConnectHandler(AWebView platformView)
		{
			base.ConnectHandler(platformView);

			// Use OnBackPressedCallback (AndroidX) so that when the WebView has no back history
			// (Enabled = false), the system predictive back-to-home animation plays naturally.
			// Note: requires ComponentActivity — all MAUI apps satisfy this via MauiAppCompatActivity.
			if (Microsoft.Maui.ApplicationModel.Platform.CurrentActivity is ComponentActivity activity)
			{
				var weakPlatformView = new WeakReference<AWebView>(platformView);
				_backPressedCallback = new BlazorWebViewBackCallback(weakPlatformView, activity.OnBackPressedDispatcher);
				activity.OnBackPressedDispatcher.AddCallback(activity, _backPressedCallback);

				if (platformView is BlazorAndroidWebView blazorWebView)
				{
					blazorWebView.TouchCompleted += OnWebViewTouchCompleted;
				}
			}
		}

		private const string AndroidFireAndForgetAsyncSwitch = "BlazorWebView.AndroidFireAndForgetAsync";

		protected override void DisconnectHandler(AWebView platformView)
		{
			DisconnectRootComponents();

			if (platformView is BlazorAndroidWebView blazorWebView)
			{
				blazorWebView.TouchCompleted -= OnWebViewTouchCompleted;
			}

			if (_backPressedCallback is { } callback)
			{
				_backPressedCallback = null;
				callback.TouchActivationGuard = null;
				callback.Remove();
				callback.Dispose();
			}

			(_webChromeClient as BlazorWebChromeClient)?.Disconnect();

			platformView.StopLoading();

			// Capture and null the client fields now, but dispose them only after the native view
			// detaches them in DestroyPlatformView — the fire-and-forget path below doesn't await,
			// so disposing here first would race ahead of that detach.
			var webViewClient = _webViewClient;
			var webChromeClient = _webChromeClient;
			_webViewClient = null;
			_webChromeClient = null;

			if (_webviewManager != null)
			{
				// Dispose this component's contents so that user-written disposal logic and Blazor disposal logic will complete.

				// Disposing the manager tears down the hot reload notifier along with the renderer, and
				// this handler always builds a new manager on reconnect, so there is nothing to detach.
				// Start the disposal...
				var disposalTask = _webviewManager?
					.DisposeAsync()
					.AsTask()!;

				// When determining whether to block on disposal, we respect the more specific AndroidFireAndForgetAsync switch
				// if specified. If not, we fall back to the general UseBlockingDisposal switch, defaulting to false.
				var shouldBlockOnDispose = AppContext.TryGetSwitch(AndroidFireAndForgetAsyncSwitch, out var enableFireAndForget)
					? !enableFireAndForget
					: IsBlockingDisposalEnabled;

				if (shouldBlockOnDispose)
				{
					// If the app is configured to block on dispose via an AppContext switch,
					// we'll synchronously wait for the disposal to complete. This can cause a deadlock.
					disposalTask
						.GetAwaiter()
						.GetResult();

					// Disposal already finished (we blocked on it above), so it's safe to tear down
					// the native WebView synchronously right here.
					DestroyPlatformView(platformView, webViewClient, webChromeClient);
				}
				else
				{
					// Otherwise, by default, we'll fire-and-forget the disposal task. The native
					// WebView must stay alive until the Blazor/JS teardown driven by disposal has
					// actually completed, so the (Android-native-resource-releasing) teardown below
					// is chained as a continuation instead of running immediately. Routed through the
					// FireAndForget helper (rather than discarded directly) so any exception thrown by
					// the continuation itself -- e.g. from DestroyPlatformView -- is logged instead of
					// becoming an unobserved task exception.
					disposalTask.FireAndForget(_logger);
					DestroyPlatformViewAfterDisposalAsync(disposalTask, platformView, webViewClient, webChromeClient).FireAndForget(_logger);
				}

				_webviewManager = null;
			}
			else
			{
				// No WebViewManager was ever created (e.g. handler connected/disconnected before
				// StartWebViewCoreIfPossible ran) -- nothing to await, so tear down immediately.
				DestroyPlatformView(platformView, webViewClient, webChromeClient);
			}
		}

		// Android's WebView requires an explicit Destroy() call after removal from the view
		// hierarchy, or it keeps native/Chromium state (and Activity/Context references) alive
		// indefinitely. webViewClient/webChromeClient are disposed here, after being detached via
		// SetWebViewClient(null)/SetWebChromeClient(null), so ordering is correct on both the
		// synchronous and fire-and-forget teardown paths (see DisconnectHandler).
		static void DestroyPlatformView(AWebView platformView, WebViewClient? webViewClient, WebChromeClient? webChromeClient)
		{
			platformView.SetWebViewClient(null!);
			platformView.SetWebChromeClient(null);

			if (platformView.Parent is ViewGroup parent)
				parent.RemoveView(platformView);

			platformView.RemoveAllViews();
			platformView.Destroy();

			webViewClient?.Dispose();
			webChromeClient?.Dispose();
		}

		static async Task DestroyPlatformViewAfterDisposalAsync(Task disposalTask, AWebView platformView, WebViewClient? webViewClient, WebChromeClient? webChromeClient)
		{
			try
			{
				// AWebView.Destroy() must run on the UI thread; ConfigureAwait(true) ensures the
				// continuation resumes there instead of on a background thread.
				await disposalTask.ConfigureAwait(true);
			}
			catch
			{
				// Already logged/handled by the sibling disposalTask.FireAndForget(_logger) call;
				// swallow here so this continuation still runs the native cleanup below.
			}

			DestroyPlatformView(platformView, webViewClient, webChromeClient);
		}

		private bool RequiredStartupPropertiesSet =>
			//_webview != null &&
			HostPage != null &&
			Services != null;

		private void StartWebViewCoreIfPossible()
		{
			if (!RequiredStartupPropertiesSet ||
				_webviewManager != null)
			{
				return;
			}
			if (PlatformView == null)
			{
				throw new InvalidOperationException($"Can't start {nameof(BlazorWebView)} without native web view instance.");
			}

			// We assume the host page is always in the root of the content directory, because it's
			// unclear there's any other use case. We can add more options later if so.
			var contentRootDir = Path.GetDirectoryName(HostPage!) ?? string.Empty;
			var hostPageRelativePath = Path.GetRelativePath(contentRootDir, HostPage!);

			Logger.CreatingFileProvider(contentRootDir, hostPageRelativePath);

			var fileProvider = VirtualView.CreateFileProvider(contentRootDir);

			_webviewManager = new AndroidWebKitWebViewManager(
				PlatformView,
				Services!,
				new MauiDispatcher(Services!.GetRequiredService<IDispatcher>()),
				fileProvider,
				VirtualView.JSComponents,
				contentRootDir,
				hostPageRelativePath,
				Logger);

			_ = BlazorWebViewStaticContentHotReload.TryAttachToWebViewManager(_webviewManager);

			VirtualView.BlazorWebViewInitializing(new BlazorWebViewInitializingEventArgs());
			VirtualView.BlazorWebViewInitialized(new BlazorWebViewInitializedEventArgs(PlatformView));

			if (RootComponents != null)
			{
				foreach (var rootComponent in RootComponents)
				{
					Logger.AddingRootComponent(rootComponent.ComponentType?.FullName ?? string.Empty, rootComponent.Selector ?? string.Empty, rootComponent.Parameters?.Count ?? 0);

					// Since the page isn't loaded yet, this will always complete synchronously
					_ = rootComponent.AddToWebViewManagerAsync(_webviewManager);
				}
			}

			Logger.StartingInitialNavigation(VirtualView.StartPath);
			_webviewManager.Navigate(VirtualView.StartPath);
		}

		internal IFileProvider CreateFileProvider(string contentRootDir)
		{
			return new AndroidMauiAssetFileProvider(Context.Assets, contentRootDir);
		}

		/// <summary>
		/// Calls the specified <paramref name="workItem"/> asynchronously and passes in the scoped services available to Razor components.
		/// </summary>
		/// <param name="workItem">The action to call.</param>
		/// <returns>Returns a <see cref="Task"/> representing <c>true</c> if the <paramref name="workItem"/> was called, or <c>false</c> if it was not called because Blazor is not currently running.</returns>
		/// <exception cref="ArgumentNullException">Thrown if <paramref name="workItem"/> is <c>null</c>.</exception>
		public virtual async Task<bool> TryDispatchAsync(Action<IServiceProvider> workItem)
		{
			ArgumentNullException.ThrowIfNull(workItem);
			if (_webviewManager is null)
			{
				return false;
			}

			return await _webviewManager.TryDispatchAsync(workItem);
		}

		/// <summary>
		/// Updates the back navigation callback's enabled state based on the WebView's current
		/// <see cref="AWebView.CanGoBack"/> status. Call this after any navigation that may
		/// change the WebView's history.
		/// </summary>
		internal void UpdateBackNavigationState()
		{
			if (_backPressedCallback is { } callback && PlatformView is { } webView)
			{
				var canGoBack = webView.CanGoBack();
				if (!canGoBack && callback.TouchActivationGuard is not null && !HasPriorHistoryEntry(webView))
				{
					callback.TouchActivationGuard = null;
				}

				callback.Enabled = canGoBack || callback.TouchActivationGuard is not null;
			}
		}

		private void OnWebViewTouchCompleted(AWebView webView)
		{
			if (_backPressedCallback is not { Enabled: false, TouchActivationGuard: null } callback)
			{
				return;
			}

			if (webView.CanGoBack())
			{
				callback.Enabled = true;
				return;
			}

			if (HasPriorHistoryEntry(webView))
			{
				RefreshBackNavigationAfterTouchAsync(webView, callback).FireAndForget(_logger);
			}
		}

		private static bool HasPriorHistoryEntry(AWebView webView)
		{
			using var history = webView.CopyBackForwardList();
			return history?.CurrentIndex > 0;
		}

		private async Task RefreshBackNavigationAfterTouchAsync(AWebView webView, BlazorWebViewBackCallback callback)
		{
			// A disabled callback cannot see Back while Chromium is processing the touch.
			var guard = new object();
			callback.TouchActivationGuard = guard;
			callback.Enabled = true;

			await Task.Delay(500).ConfigureAwait(true);
			if (callback.TouchActivationGuard == guard)
			{
				callback.TouchActivationGuard = null;
				callback.Enabled = webView.IsAttachedToWindow && webView.CanGoBack();
			}
		}

		sealed class BlazorWebViewBackCallback : OnBackPressedCallback
		{
			readonly WeakReference<AWebView> _weakWebView;
			readonly OnBackPressedDispatcher _dispatcher;

			internal object? TouchActivationGuard { get; set; }

			public BlazorWebViewBackCallback(WeakReference<AWebView> weakWebView, OnBackPressedDispatcher dispatcher) : base(false)
			{
				_weakWebView = weakWebView;
				_dispatcher = dispatcher;
			}

			public override void HandleOnBackPressed()
			{
				_weakWebView.TryGetTarget(out var webView);
				if (webView is { IsAttachedToWindow: true, HasWindowFocus: true } && webView.CanGoBack())
				{
					webView.GoBack();
					return;
				}

				// Conditions not met (detached, unfocused, or no history) — disable so the next
				// callback in the LIFO dispatcher stack can handle this back press. This is important
				// for multiple BlazorWebView instances: the last-added callback fires first; if it
				// can't handle the press it must yield rather than silently consuming the event.
				// The callback can be re-enabled by a later navigation or touch.
				Enabled = false;

				// Redispatch this same back press so it is not swallowed when this callback was
				// stale-enabled and no longer able to handle.
				try
				{
					_dispatcher.OnBackPressed();
				}
				finally
				{
					if (TouchActivationGuard is not null && webView is { IsAttachedToWindow: true, HasWindowFocus: true })
					{
						Enabled = true;
					}
				}
			}
		}
	}
}
