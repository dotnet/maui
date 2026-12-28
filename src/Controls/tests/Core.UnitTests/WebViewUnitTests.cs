using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.PlatformConfiguration;
using Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific;
using Microsoft.Maui.Controls.PlatformConfiguration.WindowsSpecific;
using Microsoft.Maui.Graphics;
using Xunit;
using WindowsOS = Microsoft.Maui.Controls.PlatformConfiguration.Windows;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class WebViewUnitTests : BaseTestFixture
	{
		[Fact]
		public void TestSourceImplicitConversion()
		{
			var web = new WebView();
			Assert.Null(web.Source);
			web.Source = "http://www.google.com";
			Assert.NotNull(web.Source);
			Assert.True(web.Source is UrlWebViewSource);
			Assert.Equal("http://www.google.com", ((UrlWebViewSource)web.Source).Url);
		}

		[Fact]
		public void TestSourceChangedPropagation()
		{
			var source = new UrlWebViewSource { Url = "http://www.google.com" };
			var web = new WebView { Source = source };
			bool signaled = false;
			web.PropertyChanged += (sender, args) =>
			{
				if (args.PropertyName == WebView.SourceProperty.PropertyName)
					signaled = true;
			};
			Assert.False(signaled);
			source.Url = "http://www.xamarin.com";
			Assert.True(signaled);
		}

		[Fact]
		public void SettingHeadersPropagatesSourceChanged()
		{
			var source = new UrlWebViewSource { Url = "https://example.com" };
			var web = new WebView { Source = source };
			bool signaled = false;
			web.PropertyChanged += (sender, args) =>
			{
				if (args.PropertyName == WebView.SourceProperty.PropertyName)
					signaled = true;
			};

			source.Headers = new Dictionary<string, string> { ["Authorization"] = "Bearer token" };

			Assert.True(signaled);
		}

		[Fact]
		public void RebindingWebViewSourceLoadsUrlAndHeadersTogether()
		{
			var source = new UrlWebViewSource();
			source.SetBinding(UrlWebViewSource.UrlProperty, nameof(ViewModel.URL));
			source.SetBinding(UrlWebViewSource.HeadersProperty, nameof(ViewModel.Headers));
			var webView = new WebView
			{
				BindingContext = new ViewModel { Headers = new Dictionary<string, string> { ["X-Test"] = "previous" } },
				Source = source,
				Handler = new HandlerStub(),
			};
			var requests = new List<(string Url, string Header)>();
			webView.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(WebView.Source))
				{
					var loader = new RecordingWebViewDelegate();
					source.Load(loader);
					requests.Add((loader.RequestUrl, loader.RequestHeaders["X-Test"]));
				}
			};

			webView.BindingContext = new ViewModel
			{
				URL = "https://example.org",
				Headers = new Dictionary<string, string> { ["X-Test"] = "current" },
			};

			Assert.Equal(("https://example.org", "current"), Assert.Single(requests));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void NotifyingAllBoundPropertiesLoadsUrlAndHeadersTogether(bool compiled)
		{
			var model = new ViewModel { Headers = new Dictionary<string, string> { ["X-Test"] = "previous" } };
			var source = new UrlWebViewSource();
			if (compiled)
			{
				source.SetBinding(UrlWebViewSource.UrlProperty, new OneWayBindingSlim<ViewModel, string>(
					static model => model.URL, 1, static (ViewModel model, ref TypedBindingListeners listeners) =>
						listeners.Listen(model, nameof(ViewModel.URL))));
				source.SetBinding(UrlWebViewSource.HeadersProperty, new OneWayBindingSlim<ViewModel, IDictionary<string, string>>(
					static model => model.Headers, 1, static (ViewModel model, ref TypedBindingListeners listeners) =>
						listeners.Listen(model, nameof(ViewModel.Headers))));
			}
			else
			{
				source.SetBinding(UrlWebViewSource.UrlProperty, nameof(ViewModel.URL));
				source.SetBinding(UrlWebViewSource.HeadersProperty, nameof(ViewModel.Headers));
			}
			var webView = new WebView { BindingContext = model, Source = source, Handler = new HandlerStub() };
			var requests = new List<(string Url, string Header)>();
			webView.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(WebView.Source))
				{
					var loader = new RecordingWebViewDelegate();
					source.Load(loader);
					requests.Add((loader.RequestUrl, loader.RequestHeaders["X-Test"]));
				}
			};

			model.URL = "https://example.org";
			model.Headers = new Dictionary<string, string> { ["X-Test"] = "current" };
			model.NotifyAll();

			Assert.Equal(("https://example.org", "current"), Assert.Single(requests));
		}

		[Fact]
		public void UrlSourceWithHeadersLoadsThroughRequestDelegate()
		{
			var headers = new Dictionary<string, string> { ["Authorization"] = "Bearer token" };
			var source = new UrlWebViewSource { Url = "https://example.com", Headers = headers };
			var loader = new RecordingWebViewDelegate();

			source.Load(loader);
			headers["Authorization"] = "changed later";

			Assert.Null(loader.PlainUrl);
			Assert.Equal("https://example.com", loader.RequestUrl);
			Assert.Equal("Bearer token", loader.RequestHeaders["Authorization"]);
		}

		[Fact]
		public void UrlSourceWithoutHeadersLoadsAsBefore()
		{
			var loader = new RecordingWebViewDelegate();

			new UrlWebViewSource { Url = "https://example.com" }.Load(loader);
			new UrlWebViewSource { Url = "https://example.org", Headers = new Dictionary<string, string>() }.Load(loader);

			Assert.Equal("https://example.org", loader.PlainUrl);
			Assert.Null(loader.RequestUrl);
		}

		[Fact]
		public void UrlSourceWithHeadersFallsBackWhenDelegateHasNoRequestSupport()
		{
			var loader = new PlainWebViewDelegate();

			new UrlWebViewSource { Url = "https://example.com", Headers = new Dictionary<string, string> { ["X-Test"] = "1" } }.Load(loader);

			Assert.Equal("https://example.com", loader.PlainUrl);
		}

		class PlainWebViewDelegate : IWebViewDelegate
		{
			public string PlainUrl { get; private set; }

			public void LoadHtml(string html, string baseUrl) { }

			public void LoadUrl(string url) => PlainUrl = url;
		}

		class RecordingWebViewDelegate : PlainWebViewDelegate, IWebViewRequestDelegate
		{
			public string RequestUrl { get; private set; }

			public IReadOnlyDictionary<string, string> RequestHeaders { get; private set; }

			void IWebViewRequestDelegate.LoadUrl(string url, IReadOnlyDictionary<string, string> headers)
			{
				RequestUrl = url;
				RequestHeaders = headers;
			}
		}

		[Fact]
		public void TestSourceDisconnected()
		{
			var source = new UrlWebViewSource { Url = "http://www.google.com" };
			var web = new WebView { Source = source };
			web.Source = new UrlWebViewSource { Url = "Foo" };
			bool signaled = false;
			web.PropertyChanged += (sender, args) =>
			{
				if (args.PropertyName == WebView.SourceProperty.PropertyName)
					signaled = true;
			};
			Assert.False(signaled);
			source.Url = "http://www.xamarin.com";
			Assert.False(signaled);
		}

		class ViewModel : INotifyPropertyChanged
		{
			public event PropertyChangedEventHandler PropertyChanged;

			public void NotifyAll() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));

			public string HTML { get; set; } = "<html><body><p>This is a WebView!</p></body></html>";

			public string URL { get; set; } = "http://xamarin.com";

			public IDictionary<string, string> Headers { get; set; }
		}

		[Fact]
		public void TestBindingContextPropagatesToSource()
		{
			var htmlWebView = new WebView
			{
			};
			var urlWebView = new WebView
			{
			};

			var htmlSource = new HtmlWebViewSource();
			htmlSource.SetBinding(HtmlWebViewSource.HtmlProperty, "HTML");
			htmlWebView.Source = htmlSource;

			var urlSource = new UrlWebViewSource();
			urlSource.SetBinding(UrlWebViewSource.UrlProperty, "URL");
			urlWebView.Source = urlSource;

			var viewModel = new ViewModel();

			var container = new StackLayout
			{
				BindingContext = viewModel,
				Padding = new Size(20, 20),
				Children = {
					htmlWebView,
					urlWebView
				}
			};

			Assert.Equal("<html><body><p>This is a WebView!</p></body></html>", htmlSource.Html);
			Assert.Equal("http://xamarin.com", urlSource.Url);
		}

		[Fact]
		public void TestAndroidMixedContent()
		{
			var defaultWebView = new WebView();

			var mixedContentWebView = new WebView();
			mixedContentWebView.On<Android>().SetMixedContentMode(MixedContentHandling.AlwaysAllow);

			Assert.Equal(MixedContentHandling.NeverAllow, defaultWebView.On<Android>().MixedContentMode());
			Assert.Equal(MixedContentHandling.AlwaysAllow, mixedContentWebView.On<Android>().MixedContentMode());
		}

		[Fact]
		public void TestEnableZoomControls()
		{
			var defaultWebView = new WebView();

			var enableZoomControlsWebView = new WebView();
			enableZoomControlsWebView.On<Android>().SetEnableZoomControls(true);

			Assert.False(defaultWebView.On<Android>().ZoomControlsEnabled());
			Assert.True(enableZoomControlsWebView.On<Android>().ZoomControlsEnabled());
		}

		[Fact]
		public void TestEnableJavaScript()
		{
			var defaultWebView = new WebView();

			var enableJavaScriptWebView = new WebView();
			enableJavaScriptWebView.On<Android>().SetJavaScriptEnabled(false);

			Assert.True(defaultWebView.On<Android>().IsJavaScriptEnabled());
			Assert.False(enableJavaScriptWebView.On<Android>().IsJavaScriptEnabled());
		}

		[Fact]
		public void TestDisplayZoomControls()
		{
			var defaultWebView = new WebView();

			var displayZoomControlsWebView = new WebView();
			displayZoomControlsWebView.On<Android>().SetDisplayZoomControls(false);

			Assert.True(defaultWebView.On<Android>().ZoomControlsDisplayed());
			Assert.False(displayZoomControlsWebView.On<Android>().ZoomControlsDisplayed());
		}

		[Fact]
		public void TestWindowsSetAllowJavaScriptAlertsFlag()
		{
			var defaultWebView = new WebView();

			var jsAlertsAllowedWebView = new WebView();
			jsAlertsAllowedWebView.On<WindowsOS>().SetIsJavaScriptAlertEnabled(true);

			Assert.False(defaultWebView.On<WindowsOS>().IsJavaScriptAlertEnabled());
			Assert.True(jsAlertsAllowedWebView.On<WindowsOS>().IsJavaScriptAlertEnabled());
		}

		[Fact]
		public void TestSettingOfCookie()
		{
			var defaultWebView = new WebView();
			var CookieContainer = new CookieContainer();

			CookieContainer.Add(new Cookie("TestCookie", "My Test Cookie...", "/", "microsoft.com"));

			defaultWebView.Cookies = CookieContainer;
			defaultWebView.Source = "http://xamarin.com";

			Assert.NotNull(defaultWebView.Cookies);
		}

		// A shared WebViewSource must not keep WebViews alive after their handler is disconnected.
		[Fact]
		public void SharedHtmlSourceDoesNotPreventWebViewGC()
		{
			var sharedSource = new HtmlWebViewSource { Html = "<html/>" };
			var weakRef = CreateWebViewWithSharedSource(sharedSource);

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			Assert.False(weakRef.IsAlive, "WebView should be GC-eligible after handler disconnect even when a shared HtmlWebViewSource is still alive.");
			GC.KeepAlive(sharedSource); // ensure JIT does not elide sharedSource before the GC cycle
		}

		// A shared UrlWebViewSource must not keep WebViews alive after their handler is disconnected.
		[Fact]
		public void SharedUrlSourceDoesNotPreventWebViewGC()
		{
			var sharedSource = new UrlWebViewSource { Url = "https://microsoft.com" };
			var weakRef = CreateWebViewWithSharedSource(sharedSource);

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			Assert.False(weakRef.IsAlive, "WebView should be GC-eligible after handler disconnect even when a shared UrlWebViewSource is still alive.");
			GC.KeepAlive(sharedSource); // ensure JIT does not elide sharedSource before the GC cycle
		}

		// Multiple WebViews sharing one source must all be GC-eligible after their handlers are disconnected.
		[Fact]
		public void MultipleWebViewsWithSharedSourceAreAllGCEligible()
		{
			var sharedSource = new HtmlWebViewSource { Html = "<html/>" };
			var weakRefs = CreateMultipleWebViewsWithSharedSource(sharedSource);

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			for (int i = 0; i < weakRefs.Length; i++)
			{
				Assert.False(weakRefs[i].IsAlive, $"WebView[{i}] should be GC-eligible after handler disconnect even when a shared WebViewSource is still alive.");
			}
			GC.KeepAlive(sharedSource); // ensure JIT does not elide sharedSource before the GC cycle
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference CreateWebViewWithSharedSource(WebViewSource source)
		{
			var webView = new WebView { Source = source };

			// Simulate a full page lifecycle (attach handler, then disconnect on page pop).
			// The retention path under test is created by "Source = source": the propertyChanged
			// callback subscribes WebView.OnSourceChanged to the shared source's SourceChanged
			// event. Attaching and then nulling the handler mirrors what the framework does when
			// a page is pushed and subsequently popped, giving the WebView a realistic lifetime
			// before GC eligibility is asserted.
			webView.Handler = new HandlerStub();
			webView.Handler = null;

			return new WeakReference(webView);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference[] CreateMultipleWebViewsWithSharedSource(WebViewSource source)
		{
			var weakRefs = new WeakReference[5];
			for (int i = 0; i < weakRefs.Length; i++)
			{
				var webView = new WebView { Source = source };

				// Simulate page pop for each WebView — see CreateWebViewWithSharedSource for details.
				webView.Handler = new HandlerStub();
				webView.Handler = null;

				weakRefs[i] = new WeakReference(webView);
			}
			return weakRefs;
		}
	}
}
