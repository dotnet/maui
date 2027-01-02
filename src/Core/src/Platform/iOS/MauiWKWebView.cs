using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.IO;
using System.Net;
using System.Threading.Tasks;
using CoreGraphics;
using Foundation;
using Microsoft.Extensions.Logging;
using ObjCRuntime;
using UIKit;
using WebKit;

namespace Microsoft.Maui.Platform
{
	public class MauiWKWebView : WKWebView, IWebViewDelegate, IWebViewRequestDelegate, IUIViewLifeCycleEvents
	{
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "Used to persist cookies across WebView instances. Not a leak.")]
		static WKProcessPool? SharedPool;

		string? _pendingUrl;
		int _loadVersion;
		int _reloadVersion;
		int? _pendingUrlLoadVersion;
		bool _pendingUrlLoadHasHeaders;
		int _navigationVersion;
		int _issuedSourceVersion;
		bool _hasDisconnected;
		List<(WKNavigation Navigation, WebViewRequestHeaderScope? Scope, bool FromSource, string? ApprovedUrl, WebNavigationEvent? ApprovedEvent)>? _headerNavigations;
		List<(string? Url, WebViewRequestHeaderScope Scope, WebNavigationEvent? ApprovedEvent)>? _initialHeaderPolicies;
		NativeHandle? _provisionalNavigation;
		bool _loadingPolicyRequest;
		readonly WeakReference<WebViewHandler> _handler;

		public MauiWKWebView(WebViewHandler handler)
			: this(RectangleF.Empty, handler)
		{
		}

		public MauiWKWebView(CGRect frame, WebViewHandler handler)
			: this(frame, handler, CreateConfiguration())
		{
		}

		public MauiWKWebView(CGRect frame, WebViewHandler handler, WKWebViewConfiguration configuration)
			: base(frame, configuration)
		{
			_ = handler ?? throw new ArgumentNullException(nameof(handler));
			_handler = new WeakReference<WebViewHandler>(handler);

			BackgroundColor = UIColor.Clear;
			AutosizesSubviews = true;

			NavigationDelegate = new MauiWebViewNavigationDelegate(handler);
		}

		public string? CurrentUrl =>
			Url?.AbsoluteUrl?.ToString();

		// Where the last HTML source was loaded, so a process-crash recovery can tell whether it's still shown.
		internal string? HtmlUrl { get; private set; }

		public override void MovedToWindow()
		{
			base.MovedToWindow();

			if (!string.IsNullOrWhiteSpace(_pendingUrl))
			{
				var closure = _pendingUrl;
				_pendingUrl = null;

				// I realize this looks like the worst hack ever but iOS 11 and cookies are super quirky
				// and this is the only way I could figure out how to get iOS 11 to inject a cookie 
				// the first time a WkWebView is used in your app. This only has to run the first time a WkWebView is used 
				// anywhere in the application. All subsequents uses of WkWebView won't hit this hack
				// Even if it's a WkWebView on a new page.
				// read through this thread https://developer.apple.com/forums/thread/99674
				// Or Bing "WkWebView and Cookies" to see the myriad of hacks that exist
				// Most of them all came down to different variations of synching the cookies before or after the
				// WebView is added to the controller. This is the only one I was able to make work
				// I think if we could delay adding the WebView to the Controller until after ViewWillAppear fires that might also work
				// But we're not really setup for that
				// If you'd like to try your hand at cleaning this up then UI Test Issue12134 and Issue3262 are your final bosses
				InvokeOnMainThread(async () =>
				{
					await Task.Delay(500);
					if (_handler.TryGetTarget(out var handler))
						await handler.FirstLoadUrlAsync(closure);
				});
			}

			_movedToWindow?.Invoke(this, EventArgs.Empty);
		}

		[Obsolete("Use MauiWebViewNavigationDelegate.DidFinishNavigation instead.")]
		public async void DidFinishNavigation(WKWebView webView, WKNavigation navigation)
		{
			var url = CurrentUrl;

			if (url == null || url == $"file://{NSBundle.MainBundle.BundlePath}/")
				return;

			if (_handler.TryGetTarget(out var handler))
				await handler.ProcessNavigatedAsync(url);
		}

		[Export("webViewWebContentProcessDidTerminate:")]
		public void ContentProcessDidTerminate(WKWebView webView)
		{
			if (_handler.TryGetTarget(out var handler))
				handler.VirtualView.ProcessTerminated(new WebProcessTerminatedEventArgs(webView));
		}

		public void LoadHtml(string? html, string? baseUrl)
		{
			if (html is not null || HasPendingHeaderLoad)
				InvalidatePendingLoad(replacesNavigation: html is not null);

			if (html != null)
			{
				// Use the provided baseUrl, or fall back to the app bundle path so that
				// relative resources (images, CSS, JS) bundled with the app continue to resolve.
				var resolvedBaseUrl = !string.IsNullOrEmpty(baseUrl)
					? ResolveBaseUrl(baseUrl)
					: new NSUrl(NSBundle.MainBundle.BundlePath, true);
				HtmlUrl = resolvedBaseUrl.AbsoluteString;
				++_issuedSourceVersion;

				// LoadSimulatedRequest (iOS 15+ / macCatalyst 15+) is preferred over LoadHtmlString because:
				//   1. History  — creates a back/forward history entry for both the null and non-null
				//                 BaseUrl cases, so GoBack/GoForward work correctly for HtmlWebViewSource.
				//   2. Privacy  — the HTML document is passed as a parameter; WKWebView.Url only reflects
				//                 the base URL, so the page contents are never exposed in URLs, logs, or
				//                 navigation-event arguments.
				//   3. Compat   — preserves the resolved base URL as the origin, keeping cookies,
				//                 JavaScript evaluation, and relative-resource resolution working exactly
				//                 as they did with the previous LoadHtmlString approach.
				// On iOS 13/14 and earlier macCatalyst, fall back to LoadHtmlString.
				if (OperatingSystem.IsIOSVersionAtLeast(15) || OperatingSystem.IsMacCatalystVersionAtLeast(15))
				{
					LoadSimulatedRequest(new NSUrlRequest(resolvedBaseUrl), html);
				}
				else
				{
					LoadHtmlString(html, resolvedBaseUrl);
				}
			}
		}

		// A BaseUrl that carries a scheme (https://, file://, a custom scheme) is already a URL and is used as is.
		// Anything else is a file system path, such as NSBundle.MainBundle.BundlePath, and becomes a directory file URL.
		// Treating every value as a path turned "https://example.com/" into a file URL under the current directory:
		// https://github.com/dotnet/maui/issues/19792
		static NSUrl ResolveBaseUrl(string baseUrl)
		{
			var url = NSUrl.FromString(baseUrl);
			if (url is not null && !string.IsNullOrEmpty(url.Scheme))
				return url;

			return new NSUrl(baseUrl, true);
		}

		internal void InvalidatePendingLoad(bool replacesNavigation = true) => BeginLoad(replacesNavigation);

		internal void DisconnectRequestLoads()
		{
			_hasDisconnected = true;
			InvalidatePendingLoad();
			_headerNavigations = null;
			_initialHeaderPolicies = null;
			_provisionalNavigation = null;
		}

		int BeginLoad(bool replacesNavigation = true)
		{
			// Clearing Source only abandons a pending header load, not the navigation being decided.
			if (replacesNavigation)
			{
				++_navigationVersion;
				InvalidatePendingReload();
			}
			return ++_loadVersion;
		}

		internal int BeginReload() => ++_reloadVersion;

		internal void InvalidatePendingReload() => ++_reloadVersion;

		internal bool IsCurrentReload(int version) => _reloadVersion == version;

		internal bool HasPendingUrlLoad => _pendingUrlLoadVersion == _loadVersion;
		internal bool HasPendingHeaderLoad => HasPendingUrlLoad && _pendingUrlLoadHasHeaders;

		internal int LoadVersion => _loadVersion;
		internal int NavigationVersion => _navigationVersion;
		internal int IssuedSourceVersion => _issuedSourceVersion;

		internal bool IsIndependentView(IWebViewHandler handler) =>
			!_hasDisconnected && _handler.TryGetTarget(out var owner) && ReferenceEquals(handler, owner) &&
			handler.PlatformView is { } attachedView && !ReferenceEquals(attachedView, this);

		bool IsCurrentLoad(IElementHandler handler, IWebView view, int version, bool allowDuringCreation) =>
			_loadVersion == version &&
			ReferenceEquals(handler.VirtualView, view) &&
			(ReferenceEquals(handler.PlatformView, this) ||
				(allowDuringCreation && !_hasDisconnected && handler.PlatformView is null &&
					handler is IElementHandlerStateExhibitor { State: ElementHandlerState.Connecting }));

		internal async Task LoadUrlAsync(string? url, IReadOnlyDictionary<string, string>? headers)
		{
			if (string.IsNullOrEmpty(url))
			{
				if (HasPendingHeaderLoad)
					InvalidatePendingLoad(replacesNavigation: false);
				return;
			}

			var version = BeginLoad();
			_handler.TryGetTarget(out var handler);
			var view = ((IElementHandler?)handler)?.VirtualView as IWebView;
			var replacesNavigationInPolicy = NavigationDelegate is MauiWebViewNavigationDelegate { IsRaisingNavigating: true };
			// A custom handler can call the public LoadUrl before CreatePlatformView returns.
			bool allowDuringCreation = headers is null;
			try
			{
				if (handler is null || view is null || !IsCurrentLoad(handler, view, version, allowDuringCreation))
				{
					// Native-managed loads never change the attached view's request headers.
					if (!_hasDisconnected && headers is not { Count: > 0 } &&
						(NavigationDelegate is not MauiWebViewNavigationDelegate ||
							(handler is not null && IsIndependentView(handler))))
					{
						if (!Uri.TryCreate(url, UriKind.Absolute, out var nativeUri))
							LoadBundledFile(url, handler);
						else if (nativeUri.IsFile && nativeUri.Host.Length == 0)
							LoadRequest(CreateRequest(new NSUrl(WebViewHandler.CreateAbsoluteRequestUri(url).AbsoluteUri), null));
						else if (handler is null && nativeUri.Host.Length > 0 && !nativeUri.IsFile)
						{
							var requestUri = WebViewHandler.CreateAbsoluteRequestUri(url);
							LoadRequest(CreateRequest(new NSUrl(requestUri.AbsoluteUri), null));
						}
						else if (view is not null && handler?.PlatformView is { } attachedView && IsIndependentView(handler))
						{
							bool usesHttp = nativeUri.Scheme == Uri.UriSchemeHttp || nativeUri.Scheme == Uri.UriSchemeHttps;
							var requestUri = usesHttp ? WebViewHandler.CreateAbsoluteRequestUri(url) : nativeUri;
							if (view.Cookies is not null && usesHttp)
							{
								if (attachedView.Configuration.WebsiteDataStore.Handle == Configuration.WebsiteDataStore.Handle)
								{
									CookieContainer? independentCookieJar;
									bool independentCookiesSynced;
									do
									{
										independentCookieJar = view.Cookies;
										independentCookiesSynced = await handler.SyncPlatformCookiesAsync(requestUri.AbsoluteUri, OwnsIndependentLoad);
										if (!OwnsIndependentLoad())
											return;
									}
									while (!independentCookiesSynced || !ReferenceEquals(independentCookieJar, view.Cookies));
								}
							}

							LoadRequest(CreateRequest(new NSUrl(requestUri.AbsoluteUri), null));

							bool OwnsIndependentLoad() => _loadVersion == version && IsIndependentView(handler) &&
								ReferenceEquals(((IElementHandler)handler).VirtualView, view) &&
								ReferenceEquals(handler.PlatformView, attachedView);
						}
					}

					return;
				}

				var safeFullUri = WebViewHandler.CreateAbsoluteRequestUri(url);
				// A hostless URL, such as an absolute bundle file URL, does not use the cookie store.
				allowDuringCreation &= view.Cookies is null || safeFullUri.Host.Length == 0;
				if (!IsCurrentLoad(handler, view, version, allowDuringCreation))
					return;

				var headerSnapshot = WebViewRequestHeaderScope.Snapshot(headers);
				var request = CreateRequest(new NSUrl(safeFullUri.AbsoluteUri), headerSnapshot);

				if (handler.HasCookiesToLoad(safeFullUri.AbsoluteUri) &&
					!(OperatingSystem.IsIOSVersionAtLeast(11) || OperatingSystem.IsTvOSVersionAtLeast(11) || OperatingSystem.IsMacCatalyst()))
				{
					return;
				}

				_pendingUrlLoadVersion = version;
				_pendingUrlLoadHasHeaders = headerSnapshot is not null;
				Func<bool> ownsLoad = () => IsCurrentLoad(handler, view, version, allowDuringCreation);
				CookieContainer? cookieJar;
				bool cookiesSynced;
				bool waitedForCookies = false;
				// Cookie sync abandons a replaced jar; sync its replacement before sending the request.
				do
				{
					cookieJar = view.Cookies;
					var synchronization = handler.SyncPlatformCookiesAsync(safeFullUri.AbsoluteUri, ownsLoad);
					waitedForCookies |= !synchronization.IsCompleted;
					cookiesSynced = await synchronization;
					if (!ownsLoad())
						return;
				}
				while (!cookiesSynced || !ReferenceEquals(cookieJar, view.Cookies));

				// Reloading the previous page may not supersede this Source once it can navigate.
				InvalidatePendingReload();
				if (headerSnapshot is not null)
					LoadRequestWithHeaders(handler, request, headerSnapshot);
				else
				{
					// WebKit can abandon an allowed link as soon as the delayed replacement is issued.
					if (waitedForCookies && (replacesNavigationInPolicy || IsLoading) && SupportsNavigationIdentity &&
						NavigationDelegate is MauiWebViewNavigationDelegate policy && policy.GetType() == typeof(MauiWebViewNavigationDelegate))
					{
						if (!policy.ApproveReplacement(this, request, WebNavigationEvent.NewPage) || !ownsLoad())
							return;

						++_issuedSourceVersion;
						TrackNavigation(LoadPolicyRequest(request), null, fromSource: false, request.Url?.AbsoluteString, WebNavigationEvent.NewPage);
					}
					else
					{
						++_issuedSourceVersion;
						LoadRequest(request);
					}
				}
			}
			catch (UriFormatException)
			{
				// If we got a format exception trying to parse the URI, it might be because
				// someone is passing in a local bundled file page. If we can find a better way
				// to detect that scenario, we should use it; until then, we'll fall back to 
				// local file loading here and see if that works:
				if (handler is not null && view is not null &&
					IsCurrentLoad(handler, view, version, allowDuringCreation))
				{
					InvalidatePendingReload();
					LoadBundledFile(url, handler);
				}
			}
			catch (Exception exc)
			{
				handler?.MauiContext?.CreateLogger<MauiWKWebView>()?.LogWarning($"Unable to Load Url {url}: {exc}");
			}
			finally
			{
				if (_pendingUrlLoadVersion == version)
					_pendingUrlLoadVersion = null;
			}
		}

		void LoadBundledFile(string url, WebViewHandler? handler)
		{
			if (LoadFile(url))
				++_issuedSourceVersion;
			else
				handler?.MauiContext?.CreateLogger<MauiWKWebView>()?.LogWarning("Unable to load bundled URL {Url}.", url);
		}

		internal void LoadRequestWithHeaders(WebViewHandler handler, NSUrlRequest request, IReadOnlyDictionary<string, string> headers,
			bool isReload = false)
		{
			// Issuing a replacement can stop WebKit's provisional load even if policy later vetoes it.
			// Give the app its veto first, without preempting a custom policy delegate.
			WebNavigationEvent? approvedEvent = null;
			if (NavigationDelegate is MauiWebViewNavigationDelegate policy)
			{
				if (FindHeaderScope(_provisionalNavigation, remove: false) is not null &&
					policy.GetType() == typeof(MauiWebViewNavigationDelegate))
				{
					var navigationEvent = isReload ? WebNavigationEvent.Refresh : WebNavigationEvent.NewPage;
					var reloadVersion = _reloadVersion;
					if (!policy.ApproveReplacement(this, request, navigationEvent) ||
						(isReload && !IsCurrentReload(reloadVersion)))
						return;

					approvedEvent = navigationEvent;
				}
				else if (isReload)
					policy.ReloadingWithRequestHeaders = true;
			}

			var url = request.Url?.AbsoluteString;
			var scope = handler.GetOrCreateRequestHeaders().BeginAppleRequest(url, headers);
			if (!isReload)
				++_issuedSourceVersion;
			LoadTrackedRequest(request, scope, fromSource: true, approvedEvent);
		}

		/// <inheritdoc />
		public override WKNavigation? LoadRequest(NSUrlRequest request)
		{
			// A native request issued by the app can explicitly supply headers that happen to match a
			// previous Source. Track its initial action without making those headers part of MAUI Reload.
			if (!_loadingPolicyRequest &&
				_handler.TryGetTarget(out var handler) && handler.RequestHeaders is not null &&
				ReferenceEquals(((IElementHandler)handler).PlatformView, this) &&
				request.Headers is { Count: > 0 } nativeHeaders)
			{
				var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				foreach (var header in nativeHeaders)
				{
					if (header.Key.ToString() is { } name && header.Value?.ToString() is { } value)
						headers[name] = value;
				}

				var scope = new WebViewRequestHeaderScope(request.Url?.AbsoluteString, headers);
				return LoadTrackedRequest(request, scope, fromSource: false);
			}

			return base.LoadRequest(request);
		}

		internal WKNavigation? LoadPolicyRequest(NSUrlRequest request)
		{
			var previouslyLoading = _loadingPolicyRequest;
			_loadingPolicyRequest = true;
			try
			{
				return LoadRequest(request);
			}
			finally
			{
				_loadingPolicyRequest = previouslyLoading;
			}
		}

		internal static bool SupportsNavigationIdentity =>
			OperatingSystem.IsIOSVersionAtLeast(27) || OperatingSystem.IsMacCatalystVersionAtLeast(27);

		bool HasLegacyProvisionalHeaderLoad => !SupportsNavigationIdentity &&
			FindHeaderScope(_provisionalNavigation, remove: false) is not null;

		WKNavigation? LoadTrackedRequest(NSUrlRequest request, WebViewRequestHeaderScope scope, bool fromSource,
			WebNavigationEvent? approvedEvent = null)
		{
			// Older WebKit cannot identify the navigation in a policy action. Stop the
			// superseded provisional load before registering a new initial action: its
			// redirect might otherwise look exactly like the independently issued request.
			if (HasLegacyProvisionalHeaderLoad)
			{
				_provisionalNavigation = null;
				_initialHeaderPolicies?.Clear();
				StopLoading();
			}

			var url = request.Url?.AbsoluteString;
			var policies = _initialHeaderPolicies ??= new();
			if (policies.Count == WebViewRequestHeaders.MaxScopes)
				policies.RemoveAt(0);
			policies.Add((WebViewRequestHeaders.NormalizeUrl(url), scope, approvedEvent));

			var navigation = fromSource ? LoadPolicyRequest(request) : base.LoadRequest(request);
			if (navigation is null)
			{
				ClearInitialHeaderPolicy(scope);
				return null;
			}

			TrackNavigation(navigation, scope, fromSource, url, approvedEvent);
			return navigation;
		}

		internal void TrackNavigation(WKNavigation? navigation, WebViewRequestHeaderScope? scope, bool fromSource,
			string? approvedUrl = null, WebNavigationEvent? approvedEvent = null)
		{
			if (navigation is null)
				return;

			// A policy cancellation may not deliver a failure callback.
			var navigations = _headerNavigations ??= new();
			if (navigations.Count == WebViewRequestHeaders.MaxScopes)
				navigations.RemoveAt(0);

			navigations.Add((navigation, scope, fromSource, approvedUrl, approvedEvent));
		}

		internal void OnProvisionalNavigationStarted(WKNavigation navigation)
		{
			if (_headerNavigations is not null)
			{
				_provisionalNavigation = navigation.Handle;
				ClearInitialHeaderPolicy(FindHeaderScope(navigation.Handle, remove: false), includingOlderPolicies: true);
			}
		}

		internal WebViewRequestHeaderScope? GetHeaderPolicyScope(NSUrlRequest request, WKNavigation? navigation,
			out WebNavigationEvent? approvedEvent)
		{
			approvedEvent = null;
			if (navigation is not null)
			{
				if (_headerNavigations is { } navigations)
				{
					for (int i = navigations.Count - 1; i >= 0; i--)
					{
						var entry = navigations[i];
						if (entry.Navigation.Handle != navigation.Handle)
							continue;

						if (entry.ApprovedEvent is not null)
						{
							if (string.Equals(entry.ApprovedUrl, request.Url?.AbsoluteString, StringComparison.Ordinal))
								approvedEvent = entry.ApprovedEvent;
							navigations[i] = (entry.Navigation, entry.Scope, entry.FromSource, null, null);
						}

						return entry.Scope;
					}
				}

				return null;
			}

			if (_provisionalNavigation is null && _initialHeaderPolicies is { Count: > 0 } policies)
			{
				var url = WebViewRequestHeaders.NormalizeUrl(request.Url?.AbsoluteString);
				for (int i = policies.Count - 1; i >= 0; i--)
				{
					var initial = policies[i];
					if (string.Equals(initial.Url, url, StringComparison.Ordinal) && MatchesInitialHeaders(request, initial.Scope))
					{
						policies.RemoveRange(0, i + 1);
						approvedEvent = initial.ApprovedEvent;
						return initial.Scope;
					}
				}
			}

			// A pending initial action may not authorize a redirect from the provisional navigation.
			return FindHeaderScope(_provisionalNavigation, remove: false);

			static bool MatchesInitialHeaders(NSUrlRequest request, WebViewRequestHeaderScope scope)
			{
				if (request.Headers is not { } nativeHeaders)
					return false;

				int matches = 0;
				foreach (var header in nativeHeaders)
				{
					if (header.Key.ToString() is { } name && scope.Owns(name, header.Value?.ToString()))
						++matches;
				}

				return matches == scope.Headers.Count;
			}
		}

		internal WebViewRequestHeaderScope? TakeHeaderScope(WKNavigation? navigation)
		{
			var navigationHandle = navigation?.Handle;
			if (navigationHandle is not null && _provisionalNavigation == navigationHandle)
				_provisionalNavigation = null;

			var scope = FindHeaderScope(navigationHandle, remove: true, out var fromSource);
			ClearInitialHeaderPolicy(scope);
			return fromSource ? scope : null;
		}

		void ClearInitialHeaderPolicy(WebViewRequestHeaderScope? scope, bool includingOlderPolicies = false)
		{
			if (scope is null || _initialHeaderPolicies is not { } policies)
				return;

			for (int i = policies.Count - 1; i >= 0; i--)
			{
				if (!ReferenceEquals(scope, policies[i].Scope))
					continue;

				if (includingOlderPolicies)
					policies.RemoveRange(0, i + 1);
				else
					policies.RemoveAt(i);
				return;
			}
		}

		WebViewRequestHeaderScope? FindHeaderScope(NativeHandle? navigation, bool remove) =>
			FindHeaderScope(navigation, remove, out _);

		WebViewRequestHeaderScope? FindHeaderScope(NativeHandle? navigation, bool remove, out bool fromSource)
		{
			fromSource = false;
			if (navigation is null || _headerNavigations is not { } navigations)
				return null;

			for (int i = 0; i < navigations.Count; i++)
			{
				var pending = navigations[i];
				if (pending.Navigation.Handle != navigation.Value)
					continue;

				if (remove)
					navigations.RemoveAt(i);
				fromSource = pending.FromSource;
				return pending.Scope;
			}

			return null;
		}

		public void LoadUrl(string? url)
		{
			LoadUrlAsync(url, null).FireAndForget();
		}

		void IWebViewRequestDelegate.LoadUrl(string? url, IReadOnlyDictionary<string, string>? headers)
		{
			LoadUrlAsync(url, headers).FireAndForget();
		}

		/// <summary>A GET request for <paramref name="url"/> with <paramref name="headers"/>, when there are any.</summary>
		internal static NSUrlRequest CreateRequest(NSUrl url, IReadOnlyDictionary<string, string>? headers)
		{
			if (headers is not { Count: > 0 })
				return new NSUrlRequest(url);

			var nativeHeaders = new NSMutableDictionary();
			foreach (var header in headers)
				nativeHeaders[new NSString(header.Key)] = new NSString(header.Value);

			return new NSMutableUrlRequest(url) { Headers = nativeHeaders };
		}

		// https://developer.apple.com/forums/thread/99674
		// WKWebView and making sure cookies synchronize is really quirky
		// The main workaround I've found for ensuring that cookies synchronize 
		// is to share the Process Pool between all WkWebView instances.
		// It also has to be shared at the point you call init
		public static WKWebViewConfiguration CreateConfiguration()
		{
			// By default, setting inline media playback to allowed, including autoplay
			// and picture in picture, since these things MUST be set during the webview
			// creation, and have no effect if set afterwards.
			// A custom handler factory delegate could be set to disable these defaults
			// but if we do not set them here, they cannot be changed once the
			// handler's platform view is created, so erring on the side of wanting this
			// capability by default.
			var config = new WKWebViewConfiguration();
			if (OperatingSystem.IsMacCatalystVersionAtLeast(10) || OperatingSystem.IsIOSVersionAtLeast(10))
			{
				config.AllowsPictureInPictureMediaPlayback = true;
				config.AllowsInlineMediaPlayback = true;
				config.MediaTypesRequiringUserActionForPlayback = WKAudiovisualMediaTypes.None;
			}
			if (!OperatingSystem.IsIOSVersionAtLeast(26) && !OperatingSystem.IsMacCatalystVersionAtLeast(26))
			{
				if (SharedPool == null)
					SharedPool = config.ProcessPool;
				else
					config.ProcessPool = SharedPool;
			}

			return config;
		}

		bool LoadFile(string url)
		{
			ILogger? logger = null;
			if (_handler.TryGetTarget(out var handler))
				logger = handler.MauiContext?.CreateLogger<MauiWKWebView>();

			return this.LoadFile(url, logger);
		}

		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = IUIViewLifeCycleEvents.UnconditionalSuppressMessage)]
		EventHandler? _movedToWindow;
		event EventHandler IUIViewLifeCycleEvents.MovedToWindow
		{
			add => _movedToWindow += value;
			remove => _movedToWindow -= value;
		}
	}
}
