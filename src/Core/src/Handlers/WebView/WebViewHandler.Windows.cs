using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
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
		readonly HashSet<string> _loadedCookies = new();
		bool _canSyncCookies;
		CancellationTokenSource? _cookieSyncLifetime;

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
			_canSyncCookies = true;
			(platformView as MauiWebView)?.Connect();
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
			_canSyncCookies = false;
			var cookieSyncLifetime = _cookieSyncLifetime;
			_cookieSyncLifetime = null;

			(platformView as MauiWebView)?.Disconnect();
			cookieSyncLifetime?.Cancel();
			cookieSyncLifetime?.Dispose();

			ClearRequestHeaders();
			platformView.Loaded -= OnWebViewLoaded;
			_proxy.Disconnect(platformView);
			if (platformView.CoreWebView2 is not null)
			{
				platformView.Close();
			}
		}

		protected override void DisconnectHandler(WebView2 platformView)
		{
			_cookieReconciler = null;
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

			(webViewDelegate as MauiWebView)?.OnSourceMapped(webView.Source is not null);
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

			if (handler.PlatformView is MauiWebView mauiWebView && mauiWebView.ReloadWithRequestHeaders())
				return;

			handler.PlatformView?.UpdateReload(webView);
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
			var view = VirtualView;
			var platformView = PlatformView;

			if (uri is not null)
				SendNavigatedAsync(uri, CurrentNavigationEvent, WebNavigationResult.Success).FireAndForget(this);

			if (_canSyncCookies && view is not null && ReferenceEquals(VirtualView, view) &&
				ReferenceEquals(PlatformView, platformView))
				platformView?.UpdateCanGoBackForward(view);
		}

		void NavigationFailed(CoreWebView2 sender, CoreWebView2NavigationCompletedEventArgs e)
		{
			var uri = sender.Source;

			if (!string.IsNullOrEmpty(uri))
				SendNavigatedAsync(uri, CurrentNavigationEvent, WebNavigationResult.Failure).FireAndForget(this);
		}

		// ProcessFailed is raised when a WebView process ends unexpectedly or becomes unresponsive.
		void ProcessFailed(CoreWebView2 sender, CoreWebView2ProcessFailedEventArgs args)
		{
			SendProcessFailed(args);
		}

		internal async Task SendNavigatedAsync(string url, WebNavigationEvent evnt, WebNavigationResult result)
		{
			IElementHandler handler = this;
			if (!_canSyncCookies || handler.VirtualView is not IWebView view ||
				handler.PlatformView is not WebView2 { CoreWebView2: { } core } platformView)
				return;

			var cancellationToken = view.Cookies is null ? CancellationToken.None : (_cookieSyncLifetime ??= new()).Token;
			bool OwnsAttachment() => !cancellationToken.IsCancellationRequested && _canSyncCookies &&
				ReferenceEquals(handler.VirtualView, view) && ReferenceEquals(handler.PlatformView, platformView) &&
				ReferenceEquals(platformView.CoreWebView2, core);

			try
			{
				await SyncPlatformCookiesToVirtualView(url, view, core, cancellationToken, OwnsAttachment);
			}
			catch (OperationCanceledException ex) when (ex.CancellationToken == cancellationToken && cancellationToken.IsCancellationRequested)
			{
				return;
			}

			if (!OwnsAttachment())
				return;

			view.Navigated(evnt, url, result);
			if (OwnsAttachment())
			{
				platformView.UpdateCanGoBackForward(view);
				CurrentNavigationEvent = WebNavigationEvent.NewPage;
			}
		}

		void SendProcessFailed(CoreWebView2ProcessFailedEventArgs args)
		{
			VirtualView?.ProcessTerminated(new WebProcessTerminatedEventArgs(PlatformView.CoreWebView2, args));
		}

		async Task SyncPlatformCookiesToVirtualView(string url, IWebView view, CoreWebView2 core,
			CancellationToken cancellationToken, Func<bool> ownsAttachment)
		{
			var myCookieJar = view.Cookies;

			if (myCookieJar is null)
				return;

			var uri = CreateUriForCookies(url);

			if (uri is null)
				return;

			var cookies = myCookieJar.GetCookies(uri);
			var platformCookies = await core.CookieManager.GetCookiesAsync(uri.AbsoluteUri).AsTask().WaitAsync(cancellationToken);
			if (!ownsAttachment())
				return;

			if (ReferenceEquals(view.Cookies, myCookieJar))
			{
				foreach (Cookie cookie in cookies)
				{
					var httpCookie = platformCookies
						.FirstOrDefault(x => x.Name == cookie.Name);

					if (httpCookie is null)
						cookie.Expired = true;
					else
						cookie.Value = httpCookie.Value;
				}
				(_cookieReconciler ??= new()).Sync(container, uri, nativeCookies, store, completeSnapshot);
			}
			finally
			{
				syncLock.Release();
			}

			await SyncPlatformCookies(url, ownsAttachment);
		}

		internal async Task SyncPlatformCookies(string url, Func<bool>? isCurrentLoad = null)
		{
			var uri = CreateUriForCookies(url);

			if (uri is null)
				return;

			IElementHandler handler = this;
			if (handler.VirtualView is not IWebView { Cookies: not null } view ||
				handler.PlatformView is not WebView2 platformView)
				return;

			if (!_canSyncCookies || platformView.CoreWebView2 is not { } core)
				return;

			var cancellationToken = (_cookieSyncLifetime ??= new()).Token;
			bool OwnsLoad() =>
				!cancellationToken.IsCancellationRequested &&
				ReferenceEquals(handler.VirtualView, view) && ReferenceEquals(handler.PlatformView, platformView) &&
				ReferenceEquals(platformView.CoreWebView2, core) &&
				isCurrentLoad?.Invoke() != false;

			var cookieManager = core.CookieManager;
			while (OwnsLoad() && view.Cookies is { } cookieJar)
			{
				IReadOnlyList<CoreWebView2Cookie> platformCookies;
				try
				{
					// Closing WebView2 can leave the native query without a completion callback.
					platformCookies = await cookieManager.GetCookiesAsync(url).AsTask().WaitAsync(cancellationToken);
				}
				catch (OperationCanceledException ex) when (ex.CancellationToken == cancellationToken && cancellationToken.IsCancellationRequested)
				{
					return;
				}
				if (!OwnsLoad())
					return;
				if (!ReferenceEquals(view.Cookies, cookieJar))
					continue;

				if (_loadedCookies.Add(uri.Host))
					PreloadCookies(cookieJar, uri, platformCookies);

				var cookies = cookieJar.GetCookies(uri);
				foreach (Cookie cookie in cookies)
				{
					var createdCookie = cookieManager.CreateCookie(cookie.Name, cookie.Value, cookie.Domain, cookie.Path);
					createdCookie.IsHttpOnly = cookie.HttpOnly;
					cookieManager.AddOrUpdateCookie(createdCookie);
				}

				foreach (CoreWebView2Cookie cookie in platformCookies)
				{
					if (cookies[cookie.Name] is null)
						cookieManager.DeleteCookie(cookie);
				}

				return;
			}
		}

		static void PreloadCookies(CookieContainer cookieJar, Uri uri, IReadOnlyList<CoreWebView2Cookie> platformCookies)
		{
			var cookies = cookieJar.GetCookies(uri);
			foreach (CoreWebView2Cookie cookie in platformCookies)
			{
				// TODO Ideally we use cookie.ToSystemNetCookie() here, but it's not available for some reason check back later
				if (cookies[cookie.Name] is null)
					cookieJar.SetCookies(uri,
						new Cookie(cookie.Name, cookie.Value, cookie.Path, cookie.Domain)
						{
							Expires = DateTimeOffset.FromUnixTimeMilliseconds((long)cookie.Expires).DateTime,
							HttpOnly = cookie.IsHttpOnly,
							Secure = cookie.IsSecure,
						}.ToString());
			}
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

		internal void EnsureRequestHeaderEvents(CoreWebView2 webView) =>
			_proxy.EnsureRequestHeaderEvents(webView);

		class WebView2Proxy
		{
			WeakReference<Window>? _window;
			WeakReference<WebViewHandler>? _handler;
			WeakReference<CoreWebView2>? _navigationEventsSource;
			WeakReference<CoreWebView2>? _requestHeaderEventsSource;
			Action? _disconnectRequestHeaderEvents;

			Window? Window => _window is not null && _window.TryGetTarget(out var w) ? w : null;
			WebViewHandler? Handler => _handler is not null && _handler.TryGetTarget(out var h) ? h : null;

			public void Connect(WebViewHandler handler, WebView2 platformView)
			{
				_handler = new(handler);
				platformView.CoreWebView2Initialized += OnCoreWebView2Initialized;
				if (platformView.CoreWebView2 is { } webView2)
					ConnectNavigationEvents(webView2);
			}

			public void Connect(Window window)
			{
				_window = new(window);
				window.Closed += OnWindowClosed;
			}

			public void Disconnect(WebView2 platformView)
			{
				platformView.CoreWebView2Initialized -= OnCoreWebView2Initialized;
				DisconnectRequestHeaderEvents();
				DisconnectNavigationEvents();

				if (platformView.CoreWebView2 is CoreWebView2 webView2)
					webView2.Stop();

				if (Window is Window window)
				{
					window.Closed -= OnWindowClosed;
				}

				_handler = null;
				_window = null;
			}

			public void EnsureRequestHeaderEvents(CoreWebView2 webView)
			{
				if (Handler is null ||
					(_requestHeaderEventsSource is not null && _requestHeaderEventsSource.TryGetTarget(out var current) &&
						ReferenceEquals(current, webView)))
					return;

				DisconnectRequestHeaderEvents();
				webView.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.Document, CoreWebView2WebResourceRequestSourceKinds.All);
				var source = new WeakReference<CoreWebView2>(webView);
				bool active = true;
				webView.WebResourceRequested += OnRequest;
				webView.ContentLoading += OnContent;
				_requestHeaderEventsSource = source;
				_disconnectRequestHeaderEvents = () =>
				{
					active = false;
					if (source.TryGetTarget(out var registeredView))
					{
						registeredView.WebResourceRequested -= OnRequest;
						registeredView.ContentLoading -= OnContent;
						registeredView.RemoveWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.Document, CoreWebView2WebResourceRequestSourceKinds.All);
					}
				};

				// Guard the subscription itself rather than comparing WinRT event sender wrappers.
				void OnRequest(CoreWebView2 sender, CoreWebView2WebResourceRequestedEventArgs args)
				{
					if (active)
						OnDocumentRequested(args);
				}

				void OnContent(CoreWebView2 sender, CoreWebView2ContentLoadingEventArgs args)
				{
					if (active)
						Handler?.RequestHeaders?.OnWindowsContentLoading(args.NavigationId, sender.Source);
				}
			}

			void DisconnectRequestHeaderEvents()
			{
				_requestHeaderEventsSource = null;
				var disconnect = _disconnectRequestHeaderEvents;
				_disconnectRequestHeaderEvents = null;
				disconnect?.Invoke();
			}

			void OnDocumentRequested(CoreWebView2WebResourceRequestedEventArgs args)
			{
				if (args.ResourceContext != CoreWebView2WebResourceContext.Document)
					return;

				var request = args.Request;
				var requestHeaders = request.Headers;
				if (!requestHeaders.Contains(MauiWebView.NavigationRequestMarkerHeader))
					return;

				var marker = requestHeaders.GetHeader(MauiWebView.NavigationRequestMarkerHeader);
				requestHeaders.RemoveHeader(MauiWebView.NavigationRequestMarkerHeader);
				if (Handler?.RequestHeaders?.GetWindowsRequestHeaders(request.Uri, marker) is not { } headers)
					return;

				foreach (var header in headers)
					requestHeaders.SetHeader(header.Key, header.Value);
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

				ConnectNavigationEvents(webView2);

				if (Handler is WebViewHandler handler)
				{
					sender.UpdateUserAgent(handler.VirtualView);
					sender.UpdateBackground(handler.VirtualView);
					if (sender.Source is not null)
					{
						handler.SyncPlatformCookies(sender.Source.ToString()).FireAndForget(handler);
					}
				}
			}

			void ConnectNavigationEvents(CoreWebView2 webView2)
			{
				if (_navigationEventsSource is not null && _navigationEventsSource.TryGetTarget(out var current) &&
					ReferenceEquals(current, webView2))
					return;

				DisconnectNavigationEvents();
				webView2.HistoryChanged += OnHistoryChanged;
				webView2.NavigationStarting += OnNavigationStarting;
				webView2.NavigationCompleted += OnNavigationCompleted;
				webView2.ProcessFailed += OnProcessFailed;
				_navigationEventsSource = new(webView2);
			}

			void DisconnectNavigationEvents()
			{
				if (_navigationEventsSource is not null && _navigationEventsSource.TryGetTarget(out var webView2))
				{
					webView2.HistoryChanged -= OnHistoryChanged;
					webView2.NavigationStarting -= OnNavigationStarting;
					webView2.NavigationCompleted -= OnNavigationCompleted;
					webView2.ProcessFailed -= OnProcessFailed;
				}

				_navigationEventsSource = null;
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
				// Drop the headers of a navigation that ended without a commit (failure or stop) before anything else.
				Handler?.RequestHeaders?.OnNavigationCompleted(args.NavigationId);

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
					var state = handler.RequestHeaders;
					var pendingScope = state?.PendingScope;
					handler.OnNavigationStarting(sender, args);

					if (state is not null && ReferenceEquals(Handler, handler) && ReferenceEquals(state, handler.RequestHeaders))
						state.OnWindowsNavigationStarting(pendingScope, args.NavigationId, args.Uri, args.IsRedirected, args.Cancel);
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
