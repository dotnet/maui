using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;

namespace Microsoft.Maui.Handlers
{
	public partial class WebViewHandler : ViewHandler<IWebView, WebView2>
	{
		WebNavigationResult _navigationResult;
		WebNavigationEvent _eventState;
		readonly WebView2Proxy _proxy = new();
		readonly WebViewCookieSyncState _cookieSyncState = new();

		// Reparenting a loaded WebView2 into a WrapperView throws (https://github.com/dotnet/maui/issues/42194).
		public override bool NeedsContainer => true;

		protected override WebView2 CreatePlatformView() => new MauiWebView(this);

		/// <inheritdoc/>
		public override Size GetDesiredSize(double widthConstraint, double heightConstraint) =>
			// The wrapper is measured, but MAUI maps explicit dimensions onto the WebView2.
			this.GetDesiredSizeFromHandler(widthConstraint, heightConstraint, PlatformView);

		internal WebNavigationEvent CurrentNavigationEvent
		{
			get => _eventState;
			set => _eventState = value;
		}

		protected override void ConnectHandler(WebView2 platformView)
		{
			_proxy.Connect(this, platformView);
			base.ConnectHandler(platformView);
			_navigationResult = WebNavigationResult.Success;

			if (platformView.IsLoaded)
				OnLoaded();
			else
				platformView.Loaded += OnWebViewLoaded;
		}

		void OnWebViewLoaded(object sender, RoutedEventArgs e)
		{
			OnLoaded();
		}

		void OnLoaded()
		{
			var window = MauiContext!.GetPlatformWindow();
			_proxy.Connect(window);
		}

		void Disconnect(WebView2 platformView)
		{
			platformView.Loaded -= OnWebViewLoaded;
			_proxy.Disconnect(platformView);
			if (platformView.CoreWebView2 is not null)
			{
				platformView.Close();
			}
		}

		protected override void DisconnectHandler(WebView2 platformView)
		{
			Disconnect(platformView);
			base.DisconnectHandler(platformView);
		}

		void OnNavigationStarting(CoreWebView2 sender, CoreWebView2NavigationStartingEventArgs args)
		{
			if (Uri.TryCreate(args.Uri, UriKind.Absolute, out Uri? uri) && uri is not null)
			{
				bool cancel = VirtualView.Navigating(CurrentNavigationEvent, uri.AbsoluteUri);

				args.Cancel = cancel;

				// Reset in this case because this is the last event we will get
				if (cancel)
				{
					_eventState = WebNavigationEvent.NewPage;
					_navigationResult = WebNavigationResult.Cancel;
				}
				else
				{
					_navigationResult = WebNavigationResult.Success;
				}
			}
		}

		public static void MapSource(IWebViewHandler handler, IWebView webView)
		{
			IWebViewDelegate? webViewDelegate = handler.PlatformView as IWebViewDelegate;

			handler.PlatformView?.UpdateSource(webView, webViewDelegate);
		}

		public static void MapUserAgent(IWebViewHandler handler, IWebView webView)
		{
			handler.PlatformView?.UpdateUserAgent(webView);
		}

		public static void MapBackground(IWebViewHandler handler, IWebView webView)
		{
			handler.PlatformView?.UpdateBackground(webView);
		}

		public static void MapGoBack(IWebViewHandler handler, IWebView webView, object? arg)
		{
			var platformView = handler.PlatformView;
			if (platformView is null)
			{
				return;
			}

			// Use CoreWebView2.CanGoBack rather than the WebView2 control's CanGoBack,
			// which can be stale (see UpdateCanGoBackForward).
			if ((platformView.CoreWebView2?.CanGoBack ?? platformView.CanGoBack) && handler is WebViewHandler w)
			{
				w.CurrentNavigationEvent = WebNavigationEvent.Back;
			}

			platformView.UpdateGoBack(webView);
		}

		public static void MapGoForward(IWebViewHandler handler, IWebView webView, object? arg)
		{
			var platformView = handler.PlatformView;
			if (platformView is null)
			{
				return;
			}

			// Use CoreWebView2.CanGoForward rather than the WebView2 control's CanGoForward,
			// which can be stale (see UpdateCanGoBackForward).
			if ((platformView.CoreWebView2?.CanGoForward ?? platformView.CanGoForward) && handler is WebViewHandler w)
			{
				w.CurrentNavigationEvent = WebNavigationEvent.Forward;
			}

			platformView.UpdateGoForward(webView);
		}

		public static void MapReload(IWebViewHandler handler, IWebView webView, object? arg)
		{
			var platformView = handler.PlatformView;
			if (platformView is null || !platformView.IsValid())
			{
				return;
			}

			if (handler is WebViewHandler webViewHandler)
			{
				webViewHandler.CurrentNavigationEvent = WebNavigationEvent.Refresh;
			}

			platformView.UpdateReload(webView);
		}

		public static void MapEval(IWebViewHandler handler, IWebView webView, object? arg)
		{
			if (arg is not string script)
				return;

			handler.PlatformView?.Eval(webView, script);
		}

		void NavigationSucceeded(CoreWebView2 sender, CoreWebView2NavigationCompletedEventArgs e)
		{
			var uri = sender.Source;

			if (uri is not null)
				SendNavigated(uri, CurrentNavigationEvent, WebNavigationResult.Success);

			if (VirtualView is null)
				return;

			PlatformView?.UpdateCanGoBackForward(VirtualView);
		}

		void NavigationFailed(CoreWebView2 sender, CoreWebView2NavigationCompletedEventArgs e)
		{
			var uri = sender.Source;

			if (!string.IsNullOrEmpty(uri))
				SendNavigated(uri, CurrentNavigationEvent, WebNavigationResult.Failure);
		}

		// ProcessFailed is raised when a WebView process ends unexpectedly or becomes unresponsive.
		void ProcessFailed(CoreWebView2 sender, CoreWebView2ProcessFailedEventArgs args)
		{
			SendProcessFailed(args);
		}

		async void SendNavigated(string url, WebNavigationEvent evnt, WebNavigationResult result)
		{
			if (VirtualView is not null)
			{
				await SyncPlatformCookiesToVirtualView(url);

				VirtualView.Navigated(evnt, url, result);
				PlatformView?.UpdateCanGoBackForward(VirtualView);
			}

			CurrentNavigationEvent = WebNavigationEvent.NewPage;
		}

		void SendProcessFailed(CoreWebView2ProcessFailedEventArgs args)
		{
			VirtualView?.ProcessTerminated(new WebProcessTerminatedEventArgs(PlatformView.CoreWebView2, args));
		}

		async Task SyncPlatformCookiesToVirtualView(string url)
		{
			var myCookieJar = VirtualView.Cookies;

			if (myCookieJar is null)
				return;

			var uri = CreateUriForCookies(url);

			if (uri is null)
				return;

			await SyncPlatformCookies(url);
		}

		internal async Task SyncPlatformCookies(string url)
		{
			var uri = CreateUriForCookies(url);

			if (uri is null)
				return;

			var myCookieJar = VirtualView.Cookies;

			if (myCookieJar is null)
				return;

			if (PlatformView.CoreWebView2 is null)
			{
				return;
			}

			var manager = PlatformView.CoreWebView2.CookieManager;
			var nativeCookies = await GetCookiesFromPlatformStore(url);
			_cookieSyncState.UseContainer(myCookieJar);
			var cookies = myCookieJar.GetCookies(uri);
			foreach (var native in nativeCookies)
			{
				if (cookies.Cast<Cookie>().Any(c => WebViewCookieSyncState.MatchesIdentity(c, native.Domain, native.Path, native.Name)))
					continue;

				if (_cookieSyncState.WasSynced(native.Domain, native.Path, native.Name))
				{
					manager.DeleteCookie(native);
					_cookieSyncState.Forget(native.Domain, native.Path, native.Name);
					continue;
				}

				var cookie = new Cookie(native.Name, native.Value, native.Path, native.Domain)
				{
					HttpOnly = native.IsHttpOnly,
					Secure = native.IsSecure,
					Expires = native.IsSession ? DateTime.MinValue : DateTimeOffset.FromUnixTimeSeconds((long)native.Expires).UtcDateTime,
				};
				myCookieJar.Add(uri, cookie);
			}

			foreach (Cookie cookie in myCookieJar.GetCookies(uri))
			{
				var native = nativeCookies.FirstOrDefault(c => WebViewCookieSyncState.MatchesIdentity(cookie, c.Domain, c.Path, c.Name));
				if (!_cookieSyncState.AppChanged(cookie))
				{
					if (native is null)
					{
						cookie.Expired = true;
						_cookieSyncState.Forget(cookie.Domain, cookie.Path, cookie.Name);
						continue;
					}

					cookie.Value = native.Value;
					cookie.Expires = native.IsSession ? DateTime.MinValue : DateTimeOffset.FromUnixTimeSeconds((long)native.Expires).UtcDateTime;
				}
				else if (native is null || native.Value != cookie.Value || !native.IsSession || cookie.Expires != DateTime.MinValue)
				{
					var created = manager.CreateCookie(cookie.Name, cookie.Value, cookie.Domain, cookie.Path);
					created.IsHttpOnly = cookie.HttpOnly;
					created.IsSecure = cookie.Secure;
					if (cookie.Expires != DateTime.MinValue)
						created.Expires = new DateTimeOffset(cookie.Expires).ToUnixTimeSeconds();
					manager.AddOrUpdateCookie(created);
				}
				_cookieSyncState.Record(cookie.Domain, cookie.Path, cookie.Name, cookie.Value, cookie.Expires);
			}
		}

		Task<IReadOnlyList<CoreWebView2Cookie>> GetCookiesFromPlatformStore(string url)
		{
			return PlatformView.CoreWebView2.CookieManager.GetCookiesAsync(url).AsTask();
		}

		static Uri? CreateUriForCookies(string url)
		{
			if (url is null)
				return null;

			Uri? uri;

			if (url.Length > 2000)
				url = url.Substring(0, 2000);

			if (Uri.TryCreate(url, UriKind.Absolute, out uri))
			{
				if (string.IsNullOrWhiteSpace(uri.Host))
					return null;

				return uri;
			}

			return null;
		}

		public static void MapEvaluateJavaScriptAsync(IWebViewHandler handler, IWebView webView, object? arg)
		{
			if (arg is EvaluateJavaScriptAsyncRequest request)
			{
				if (handler.PlatformView is null)
				{
					request.SetCanceled();
					return;
				}

				handler.PlatformView.EvaluateJavaScript(request);
			}
		}

		internal static void MapFlowDirection(IWebViewHandler handler, IWebView webView)
		{
			// Explicitly do nothing here to override the base ViewHandler.MapFlowDirection behavior
			// This prevents the WebView2.FlowDirection from being set, avoiding content mirroring
		}

		internal void ProcessCoreWebView2Initialized(WebView2 sender, Exception? exception) =>
			_proxy.ProcessCoreWebView2Initialized(sender, exception);

		class WebView2Proxy
		{
			WeakReference<Window>? _window;
			WeakReference<WebViewHandler>? _handler;

			Window? Window => _window is not null && _window.TryGetTarget(out var w) ? w : null;
			WebViewHandler? Handler => _handler is not null && _handler.TryGetTarget(out var h) ? h : null;

			public void Connect(WebViewHandler handler, WebView2 platformView)
			{
				_handler = new(handler);
				platformView.CoreWebView2Initialized += OnCoreWebView2Initialized;
			}

			public void Connect(Window window)
			{
				_window = new(window);
				window.Closed += OnWindowClosed;
			}

			public void Disconnect(WebView2 platformView)
			{
				platformView.CoreWebView2Initialized -= OnCoreWebView2Initialized;

				if (platformView.CoreWebView2 is CoreWebView2 webView2)
				{
					webView2.HistoryChanged -= OnHistoryChanged;
					webView2.NavigationStarting -= OnNavigationStarting;
					webView2.NavigationCompleted -= OnNavigationCompleted;
					webView2.ProcessFailed -= OnProcessFailed;
					webView2.Stop();
				}

				if (Window is Window window)
				{
					window.Closed -= OnWindowClosed;
				}

				_handler = null;
				_window = null;
			}

			void OnWindowClosed(object sender, WindowEventArgs args)
			{
				if (Handler is WebViewHandler handler)
				{
					handler.Disconnect(handler.PlatformView);
				}
			}

			void OnCoreWebView2Initialized(WebView2 sender, CoreWebView2InitializedEventArgs args)
			{
				ProcessCoreWebView2Initialized(sender, args.Exception);
			}

			public void ProcessCoreWebView2Initialized(WebView2 sender, Exception? exception)
			{
				if (exception is not null || sender.CoreWebView2 is not CoreWebView2 webView2)
				{
					Handler?.MauiContext?.CreateLogger<WebViewHandler>()?.LogError(exception, "Failed to initialize WebView2.");
					return;
				}

				webView2.HistoryChanged += OnHistoryChanged;
				webView2.NavigationStarting += OnNavigationStarting;
				webView2.NavigationCompleted += OnNavigationCompleted;
				webView2.ProcessFailed += OnProcessFailed;

				if (Handler is WebViewHandler handler)
				{
					sender.UpdateUserAgent(handler.VirtualView);
					sender.UpdateBackground(handler.VirtualView);
					if (sender.Source is not null)
					{
						handler.SyncPlatformCookies(sender.Source.ToString()).FireAndForget();
					}
				}
			}

			void OnHistoryChanged(CoreWebView2 sender, object args)
			{
				if (Handler is WebViewHandler handler)
				{
					handler.PlatformView?.UpdateCanGoBackForward(handler.VirtualView);
				}
			}

			void OnNavigationCompleted(CoreWebView2 sender, CoreWebView2NavigationCompletedEventArgs args)
			{
				if (Handler is WebViewHandler handler && handler._navigationResult is not WebNavigationResult.Cancel)
				{
					if (args.IsSuccess)
						handler.NavigationSucceeded(sender, args);
					else
						handler.NavigationFailed(sender, args);
				}
			}

			void OnNavigationStarting(CoreWebView2 sender, CoreWebView2NavigationStartingEventArgs args)
			{
				if (Handler is WebViewHandler handler)
				{
					handler.OnNavigationStarting(sender, args);
				}
			}

			void OnProcessFailed(CoreWebView2 sender, CoreWebView2ProcessFailedEventArgs args)
			{
				if (Handler is WebViewHandler handler)
				{
					handler.ProcessFailed(sender, args);
				}
			}
		}
	}
}
