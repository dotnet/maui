using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Content.Res;
using Android.Views;
using Android.Webkit;
using Android.Widget;
using AndroidX.AppCompat.App;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Platform;
using Microsoft.Maui.Storage;
using Xunit;
using AWebView = Android.Webkit.WebView;
using AndroidUri = Android.Net.Uri;

namespace Microsoft.Maui.DeviceTests
{
	public partial class WebViewHandlerTests
	{
		AWebView GetNativeWebView(WebViewHandler webViewHandler) =>
			webViewHandler.PlatformView;

		string GetNativeSource(WebViewHandler webViewHandler) =>
			GetNativeWebView(webViewHandler).Url;

		[Fact(DisplayName = "Creating a WebView keeps the night mode AppCompat applied in place")]
		public async Task CreatingWebViewKeepsInPlaceNightMode()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var activity = Assert.IsAssignableFrom<AppCompatActivity>(MauiContext.Context.GetActivity());
				var resources = activity.Resources;
				var systemNight = Application.Context.Resources.Configuration.UiMode & UiMode.NightMask;
				var initialNightMode = activity.Delegate.LocalNightMode;

				try
				{
					// Use the opposite of the system theme, applied in place like UserAppTheme at runtime
					activity.Delegate.SetLocalNightMode(systemNight == UiMode.NightYes ? AppCompatDelegate.ModeNightNo : AppCompatDelegate.ModeNightYes);
					var appNight = resources.Configuration.UiMode & UiMode.NightMask;
					Assert.NotEqual(systemNight, appNight);

					// Loading the WebView provider resets the activity's resources to the system uiMode.
					// Reset them here too, in case an earlier test already loaded the provider.
					var config = new Configuration(resources.Configuration);
					config.UiMode = (config.UiMode & ~UiMode.NightMask) | systemNight;
#pragma warning disable CS0618, CA1422 // Type or member is obsolete
					resources.UpdateConfiguration(config, resources.DisplayMetrics);
#pragma warning restore CS0618, CA1422

					CreateHandler(new WebViewStub());

					Assert.Equal(appNight, resources.Configuration.UiMode & UiMode.NightMask);
				}
				finally
				{
					activity.Delegate.SetLocalNightMode(initialNightMode);
				}
			});
		}

		[Fact]
		public void FileChooserRejectsFileUriInsideAppDataDirectory()
		{
			var filePath = Path.Combine(FileSystem.AppDataDirectory, $"webview_picker_{Guid.NewGuid():N}.txt");
			File.WriteAllText(filePath, "application data");

			try
			{
				using var file = new Java.IO.File(filePath);
				using var uri = AndroidUri.FromFile(file);
				using var intent = new Intent();
				intent.SetData(uri);

				Assert.False(MauiWebChromeClient.IsFileChooserResultValid(intent));
			}
			finally
			{
				File.Delete(filePath);
			}
		}

		[Fact]
		public void FileChooserRejectsClipDataFileUriInsideAppDataDirectory()
		{
			var filePath = Path.Combine(FileSystem.AppDataDirectory, $"webview_picker_{Guid.NewGuid():N}.txt");
			File.WriteAllText(filePath, "application data");

			try
			{
				using var file = new Java.IO.File(filePath);
				using var uri = AndroidUri.FromFile(file);
				using var clipData = ClipData.NewRawUri("selected file", uri);
				using var intent = new Intent { ClipData = clipData };

				Assert.False(MauiWebChromeClient.IsFileChooserResultValid(intent));
			}
			finally
			{
				File.Delete(filePath);
			}
		}

		[Fact]
		public void FileChooserAllowsExternalFileUri()
		{
			var externalCacheDirectory = Application.Context.ExternalCacheDir;
			Assert.NotNull(externalCacheDirectory);

			var filePath = Path.Combine(externalCacheDirectory.AbsolutePath, $"webview_picker_{Guid.NewGuid():N}.txt");
			File.WriteAllText(filePath, "external data");

			try
			{
				using var file = new Java.IO.File(filePath);
				using var uri = AndroidUri.FromFile(file);
				using var intent = new Intent();
				intent.SetData(uri);

				Assert.True(MauiWebChromeClient.IsFileChooserResultValid(intent));
			}
			finally
			{
				File.Delete(filePath);
			}
		}

		[Fact]
		public void FileChooserAllowsContentUri()
		{
			using var uri = AndroidUri.Parse("content://maui-test/selected-file");
			using var intent = new Intent();
			intent.SetData(uri);

			Assert.True(MauiWebChromeClient.IsFileChooserResultValid(intent));
		}

		[Fact(DisplayName = "MauiWebView has JS bridge registered at construction time")]
		public async Task WebView_HasScrollCaptureBridge_AfterConstruction()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var stub = new WebViewStub();
				var handler = CreateHandler<WebViewHandler>(stub);
				var webView = new MauiWebView(handler, handler.MauiContext!.Context!);
				Assert.True(RefreshViewWebViewScrollCapture.IsAttached(webView),
					"JS bridge must be registered in the constructor, before any page load.");
			});
		}

		[Theory]
		[InlineData("about:blank#second", false, null, "about:blank#second")]
		[InlineData("index.html", true, null, MauiWebView.AssetBaseUrl + "index.html")]
		[InlineData("maui-test://bundle/second", true, null, "maui-test://bundle/second")]
		[InlineData("https://example.test/second", true, null, "https://example.test/second")]
		[InlineData("https://example.test/second", true, "https://other.example.test/", "https://example.test/second")]
		[InlineData("https://example.test/second", true, "https://example.test/", "https://example.test/second")]
		public async Task SecondNativeManagedMauiWebViewLoadsPlainDelegateUrl(string url, bool withCookies, string cookieUrl, string expectedUrl)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				string navigatingUrl = null;
				var webView = new Controls.WebView { Cookies = withCookies ? new CookieContainer() : null };
				var cookieName = $"MauiSecondary{Guid.NewGuid():N}";
				if (cookieUrl is not null)
					webView.Cookies!.Add(new Uri(cookieUrl), new Cookie(cookieName, "present", "/"));
				webView.Navigating += (_, args) => navigatingUrl = args.Url;
				var handler = CreateHandler<WebViewHandler>(webView);

				try
				{
					using var view = new DelegateLoadTrackingMauiWebView(handler, handler.MauiContext!.Context!);
					using var client = new WebViewClient();
					view.SetWebViewClient(client);

					((IWebViewDelegate)view).LoadUrl(url);

					Assert.Equal(url, navigatingUrl);
					Assert.Equal(expectedUrl, view.RequestedUrl);
					if (cookieUrl is not null && new Uri(cookieUrl).Host == new Uri(url).Host)
						Assert.Contains($"{cookieName}=present", CookieManager.Instance!.GetCookie(url), StringComparison.Ordinal);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task SecondNativeManagedMauiWebViewLoadsWhenNavigatingClearsSource(bool clearUrl)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				const string url = "https://example.test/second";
				var webView = new Controls.WebView();
				var handler = CreateHandler(webView);
				try
				{
					using var view = new DelegateLoadTrackingMauiWebView(handler, handler.MauiContext!.Context!);
					using var client = new WebViewClient();
					view.SetWebViewClient(client);
					var source = new Controls.UrlWebViewSource { Url = "about:blank#primary" };
					webView.Source = clearUrl ? source : new Controls.HtmlWebViewSource { Html = "<p>primary</p>" };
					webView.Navigating += (_, args) =>
					{
						if (args.Url == url)
						{
							if (clearUrl)
								source.Url = null;
							else
								webView.Source = null;
						}
					};

					((IWebViewDelegate)view).LoadUrl(url);

					if (clearUrl)
					{
						Assert.Same(source, webView.Source);
						Assert.Null(source.Url);
					}
					else
						Assert.Null(webView.Source);
					Assert.Equal(url, view.RequestedUrl);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task SecondNativeManagedMauiWebViewKeepsReentrantReplacementLoad(bool clearUrl)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				const string firstUrl = "https://example.test/first";
				const string replacementUrl = "https://example.test/replacement";
				var webView = new Controls.WebView();
				var handler = CreateHandler(webView);
				try
				{
					using var view = new DelegateLoadTrackingMauiWebView(handler, handler.MauiContext!.Context!);
					using var client = new WebViewClient();
					view.SetWebViewClient(client);
					var source = new Controls.UrlWebViewSource { Url = "about:blank#primary" };
					webView.Source = source;
					webView.Navigating += (_, args) =>
					{
						if (args.Url != firstUrl)
							return;

						// Clearing the URL starts no primary navigation, so only the secondary view can tell that
						// the first load was replaced.
						if (clearUrl)
							source.Url = null;
						((IWebViewDelegate)view).LoadUrl(replacementUrl);
					};

					((IWebViewDelegate)view).LoadUrl(firstUrl);

					Assert.Equal(replacementUrl, view.RequestedUrl);
					Assert.Equal(new[] { replacementUrl }, view.RequestedUrls);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact]
		public async Task SecondNativeManagedMauiWebViewClearsCookiesForVisitedHost()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var url = $"https://{Guid.NewGuid():N}.example.test/second";
				const string cookie = "MauiSecondary=present";
				var webView = new Controls.WebView { Cookies = new CookieContainer() };
				webView.Cookies.Add(new Uri(url), new Cookie("MauiSecondary", "present", "/"));
				var handler = CreateHandler(webView);

				try
				{
					handler.SyncPlatformCookies(url);
					Assert.Contains(cookie, CookieManager.Instance!.GetCookie(url), StringComparison.Ordinal);
					webView.Cookies = new CookieContainer();

					using var view = new DelegateLoadTrackingMauiWebView(handler, handler.MauiContext!.Context!);
					((IWebViewDelegate)view).LoadUrl(url);

					Assert.Equal(url, view.RequestedUrl);
					Assert.DoesNotContain(cookie, CookieManager.Instance!.GetCookie(url) ?? "", StringComparison.Ordinal);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact]
		public async Task SecondNativeManagedMauiWebViewCompletionSyncsResponseCookies()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var uri = new Uri($"https://{Guid.NewGuid():N}.example.test/session");
				const string cookieName = "MauiResponse";
				var webView = new Controls.WebView { Cookies = new CookieContainer() };
				webView.Cookies.Add(uri, new Cookie(cookieName, "old", "/"));
				var handler = CreateHandler(webView);

				try
				{
					handler.SyncPlatformCookies(uri.AbsoluteUri);
					CookieManager.Instance!.SetCookie(uri.AbsoluteUri, $"{cookieName}=new; Path=/");
					Assert.Contains($"{cookieName}=new", CookieManager.Instance.GetCookie(uri.AbsoluteUri), StringComparison.Ordinal);

					using var view = new MauiWebView(handler, handler.MauiContext!.Context!);
					using var client = new MauiWebViewClient(handler);
					client.OnPageFinished(view, uri.AbsoluteUri);

					Assert.Equal("new", webView.Cookies.GetCookies(uri)[cookieName]?.Value);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task SecondNativeManagedMauiWebViewLoadKeepsAttachedRequestPending(bool loadHtml)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				const string url = "https://example.test/secondary";
				var events = new List<WebNavigationEvent>();
				var handler = CreateHandler(new WebViewStub
				{
					NavigatingDelegate = (navigationEvent, _) =>
					{
						events.Add(navigationEvent);
						return false;
					},
					NavigatedDelegate = (navigationEvent, _, _) => events.Add(navigationEvent),
				});
				try
				{
					var state = handler.GetOrCreateRequestHeaders();
					state.BeginRequest("https://example.test/attached", new Dictionary<string, string> { ["X-Maui-Test"] = "attached" });
					var pending = state.PendingScope;
					Assert.NotNull(pending);
					handler.CurrentNavigationEvent = WebNavigationEvent.Refresh;

					using var view = new DelegateLoadTrackingMauiWebView(handler, handler.MauiContext!.Context!);
					using var client = new MauiWebViewClient(handler);

					if (loadHtml)
						((IWebViewDelegate)view).LoadHtml("<html><body>second view</body></html>", url);
					else
					{
						((IWebViewDelegate)view).LoadUrl(url);
						Assert.Equal(url, view.RequestedUrl);
					}
					client.OnPageStarted(view, url, null);
					client.OnPageFinished(view, url);

					Assert.Equal(new[] { loadHtml ? WebNavigationEvent.NewPage : WebNavigationEvent.Refresh, WebNavigationEvent.NewPage }, events);
					Assert.Same(pending, state.PendingScope);
					Assert.Equal(WebNavigationEvent.Refresh, handler.CurrentNavigationEvent);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, true, false)]
		[InlineData(false, false, true)]
		[InlineData(true, false, true)]
		[InlineData(false, true, true)]
		public async Task SecondaryNavigationAllowsOnlyAnUncancelledPrimarySourceClear(bool cancel, bool replace, bool plain)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				const string url = "https://example.test/secondary";
				var webView = new Controls.WebView();
				var handler = CreateHandler(webView);
				try
				{
					var context = handler.MauiContext!.Context!;
					using AWebView view = plain ? new AWebView(context) : new MauiWebView(handler, context);
					using var client = new MauiWebViewClient(handler);
					using var requestUrl = AndroidUri.Parse(url)!;
					using var request = new MainFrameRequest(requestUrl);
					webView.Source = new Controls.HtmlWebViewSource { Html = "<p>primary</p>" };
					var replacement = replace ? new Controls.HtmlWebViewSource { Html = "<p>replacement</p>" } : null;
					var decisions = 0;
					var results = new List<WebNavigationResult>();
					webView.Navigating += (_, args) =>
					{
						if (args.Url == url)
						{
							decisions++;
							webView.Source = replacement;
							args.Cancel = cancel;
						}
					};
					webView.Navigated += (_, args) =>
					{
						if (args.Url == url)
							results.Add(args.Result);
					};

					var version = handler.NavigationVersion;
					Assert.Equal(cancel || replace, client.ShouldOverrideUrlLoading(view, request));
					Assert.Same(replacement, webView.Source);
					Assert.Equal(version + 1, handler.NavigationVersion);

					if (!cancel && !replace)
					{
						client.OnPageStarted(view, url, null);
						client.OnPageFinished(view, url);
						Assert.Equal(WebNavigationResult.Success, Assert.Single(results));
					}
					Assert.Equal(1, decisions);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		sealed class MainFrameRequest(AndroidUri url) : Java.Lang.Object, IWebResourceRequest
		{
			public AndroidUri Url => url;
			public bool HasGesture => true;
			public bool IsForMainFrame => true;
			public bool IsRedirect => false;
			public string Method => "GET";
			public IDictionary<string, string> RequestHeaders { get; } = new Dictionary<string, string>();
		}

		sealed class DelegateLoadTrackingMauiWebView(WebViewHandler handler, Context context) : MauiWebView(handler, context)
		{
			public string RequestedUrl { get; private set; }

			public List<string> RequestedUrls { get; } = new();

			public override void LoadUrl(string url)
			{
				RequestedUrl = url;
				RequestedUrls.Add(url);
			}
		}

		[Fact]
		public async Task SourceAssignedDuringOnPageStartedKeepsItsNavigationMarker()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				const string oldUrl = "about:blank#old";
				const string newUrl = "about:blank#new";
				var webView = new WebViewStub();
				var handler = CreateHandler(webView);

				try
				{
					webView.NavigatingDelegate = (_, url) =>
					{
						if (url == oldUrl)
						{
							webView.Source = new UrlWebViewSourceStub { Url = newUrl };
							handler.UpdateValue(nameof(IWebView.Source));
						}

						return false;
					};

					using var client = new MauiWebViewClient(handler);
					client.OnPageStarted(handler.PlatformView, oldUrl, null);
					Assert.Equal(newUrl, handler.UrlCanceled);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact]
		public async Task DisconnectHandlerClearsRequestHeaders()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				const string url = "https://example.test/first";
				var handler = CreateHandler(new WebViewStub());
				try
				{
					var state = handler.GetOrCreateRequestHeaders();
					var headers = new Dictionary<string, string> { ["X-Maui-Test"] = "previous" };
					state.BeginRequest(url, headers);
					state.OnCommitted(url);
					state.BeginRequest(url, headers);
					Assert.NotNull(state.GetReloadHeaders(url));
					Assert.NotNull(state.PendingScope);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}

				Assert.Null(handler.RequestHeaders);
			});
		}

		[Fact(DisplayName = "DisconnectHandler Destroys Native WebView")]
		public async Task DisconnectHandlerDestroysNativeWebView()
		{
			var originalFactory = WebViewHandler.PlatformViewFactory;

			try
			{
				await InvokeOnMainThreadAsync(() =>
				{
					DestroyTrackingMauiWebView platformView = null;

					WebViewHandler.PlatformViewFactory = handler =>
					{
						platformView = new DestroyTrackingMauiWebView((WebViewHandler)handler, handler.MauiContext!.Context!);
						return platformView;
					};

					var webView = new WebViewStub();
					var handler = CreateHandler(webView);
					var parent = new FrameLayout(handler.MauiContext!.Context!);
					var container = Assert.IsType<WrapperView>(handler.ContainerView);
					parent.AddView(container);

					Assert.Same(parent, container.Parent);
					Assert.Same(container, handler.PlatformView.Parent);
					Assert.True(container.ClipChildren);
					Assert.Null(handler.PlatformView.ClipBounds);

					((IElementHandler)handler).DisconnectHandler();

					var destroyTrackingWebView = platformView ?? throw new InvalidOperationException("Expected the WebView factory to create a platform view.");
					Assert.True(destroyTrackingWebView.DestroyCalled);
					Assert.Null(destroyTrackingWebView.ParentWhenDestroyed);
					Assert.Null(handler.ContainerView);
					Assert.False(handler.HasContainer);
					Assert.Equal(0, parent.ChildCount);

					handler.SetVirtualView(webView);
					var newContainer = Assert.IsType<WrapperView>(handler.ContainerView);
					Assert.NotSame(container, newContainer);
					Assert.NotSame(destroyTrackingWebView, handler.PlatformView);
					Assert.Same(newContainer, handler.PlatformView.Parent);
					Assert.True(newContainer.ClipChildren);
					Assert.Null(handler.PlatformView.ClipBounds);
					parent.AddView(newContainer);

					((IElementHandler)handler).DisconnectHandler();
					((IElementHandler)handler).DisconnectHandler();
					Assert.Null(handler.ContainerView);
					Assert.False(handler.HasContainer);
					Assert.Equal(0, parent.ChildCount);
				});
			}
			finally
			{
				WebViewHandler.PlatformViewFactory = originalFactory;
			}
		}

		class DestroyTrackingMauiWebView : MauiWebView
		{
			public DestroyTrackingMauiWebView(WebViewHandler handler, Context context)
				: base(handler, context)
			{
			}

			public bool DestroyCalled { get; private set; }

			public IViewParent ParentWhenDestroyed { get; private set; }

			public override void Destroy()
			{
				DestroyCalled = true;
				ParentWhenDestroyed = Parent;
				base.Destroy();
			}
		}
	}
}