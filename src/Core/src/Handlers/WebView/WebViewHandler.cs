using System;

#if __IOS__ || MACCATALYST
using PlatformView = WebKit.WKWebView;
#elif MONOANDROID
using PlatformView = Android.Webkit.WebView;
#elif WINDOWS
using PlatformView = Microsoft.UI.Xaml.Controls.WebView2;
#elif !PLATFORM || (!IOS && !ANDROID)
using PlatformView = System.Object;
#endif

#if __ANDROID__
using Android.Webkit;
#elif __IOS__
using WebKit;
#endif

namespace Microsoft.Maui.Handlers
{
	public partial class WebViewHandler : IWebViewHandler
	{
		public static IPropertyMapper<IWebView, IWebViewHandler> Mapper = new PropertyMapper<IWebView, IWebViewHandler>(ViewHandler.ViewMapper)
		{
			[nameof(IWebView.Source)] = MapSource,
			[nameof(IWebView.UserAgent)] = MapUserAgent,
#if WINDOWS
	[nameof(IView.FlowDirection)] = MapFlowDirection,
	[nameof(IView.Background)] = MapBackground,
#endif
#if __ANDROID__
			[nameof(WebView.Settings)] =  MapWebViewSettings
#elif __IOS__ || MACCATALYST
			[nameof(IWebView.FlowDirection)] = MapFlowDirection,
			[nameof(WKUIDelegate)] = MapWKUIDelegate,
			[nameof(IWebView.Background)] = MapBackground,
#endif
		}.WithFrameworkMappingsSealed();

		public static CommandMapper<IWebView, IWebViewHandler> CommandMapper = new(ViewCommandMapper)
		{
			[nameof(IWebView.GoBack)] = MapGoBack,
			[nameof(IWebView.GoForward)] = MapGoForward,
			[nameof(IWebView.Reload)] = MapReload,
			[nameof(IWebView.Eval)] = MapEval,
			[nameof(IWebView.EvaluateJavaScriptAsync)] = MapEvaluateJavaScriptAsync,
		};

		public WebViewHandler() : base(Mapper, CommandMapper)
		{
		}

		public WebViewHandler(IPropertyMapper? mapper = null, CommandMapper? commandMapper = null)
			: base(mapper ?? Mapper, commandMapper ?? CommandMapper)
		{
		}

		/// <summary>Where the headers of <see cref="IWebViewRequestDelegate.LoadUrl"/> may be sent (see WebViewRequestHeaders.cs).</summary>
		internal WebViewRequestHeaders? RequestHeaders { get; private set; }

		internal WebViewRequestHeaders GetOrCreateRequestHeaders() => RequestHeaders ??= new();

		void ClearRequestHeaders() => RequestHeaders = null;

		internal static Uri CreateAbsoluteRequestUri(string? url)
		{
			var uri = new Uri(url ?? string.Empty, UriKind.Absolute);
			// Assemble one absolute URI: resolving a path against a base can replace the authority.
			return new Uri($"{uri.Scheme}://{uri.Authority}{uri.PathAndQuery}{uri.Fragment}", UriKind.Absolute);
		}

		IWebView IWebViewHandler.VirtualView => VirtualView;

		PlatformView IWebViewHandler.PlatformView => PlatformView;
	}
}