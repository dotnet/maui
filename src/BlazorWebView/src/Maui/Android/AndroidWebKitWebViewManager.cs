using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Versioning;
using Android.Webkit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using AUri = Android.Net.Uri;
using AWebView = Android.Webkit.WebView;

namespace Microsoft.AspNetCore.Components.WebView.Maui
{
	/// <summary>
	/// An implementation of <see cref="WebViewManager"/> that uses the Android WebKit WebView browser control
	/// to render web content.
	/// </summary>
	[SupportedOSPlatform("android23.0")]
	internal class AndroidWebKitWebViewManager : WebViewManager
	{
		// Using an IP address means that WebView doesn't wait for any DNS resolution,
		// making it substantially faster. Note that this isn't real HTTP traffic, since
		// we intercept all the requests within this origin.
		private static string AppOrigin { get; } = $"https://{BlazorWebView.AppHostAddress}/";
		private static Uri AppOriginUri { get; } = new(AppOrigin);
		private static AUri AndroidAppOriginUri { get; } = AUri.Parse(AppOrigin)!;
		private readonly ILogger _logger;
		private readonly AWebView _webview;
		private readonly string _contentRootRelativeToAppRoot;
		private WebMessagePort? _nativePort;

		/// <summary>
		/// Constructs an instance of <see cref="AndroidWebKitWebViewManager"/>.
		/// </summary>
		/// <param name="webview">A wrapper to access platform-specific WebView APIs.</param>
		/// <param name="services">A service provider containing services to be used by this class and also by application code.</param>
		/// <param name="dispatcher">A <see cref="Dispatcher"/> instance that can marshal calls to the required thread or sync context.</param>
		/// <param name="fileProvider">Provides static content to the webview.</param>
		/// <param name="contentRootRelativeToAppRoot">Path to the directory containing application content files.</param>
		/// <param name="hostPageRelativePath">Path to the host page within the <paramref name="fileProvider"/>.</param>
		/// <param name="logger">Logger to send log messages to.</param>
		public AndroidWebKitWebViewManager(AWebView webview, IServiceProvider services, Dispatcher dispatcher, IFileProvider fileProvider, JSComponentConfigurationStore jsComponents, string contentRootRelativeToAppRoot, string hostPageRelativePath, ILogger logger)
			: base(services, dispatcher, AppOriginUri, fileProvider, jsComponents, hostPageRelativePath)
		{
			ArgumentNullException.ThrowIfNull(webview);

#if WEBVIEW2_MAUI
			if (services.GetService<MauiBlazorMarkerService>() is null)
			{
				throw new InvalidOperationException(
					"Unable to find the required services. " +
					$"Please add all the required services by calling '{nameof(IServiceCollection)}.{nameof(BlazorWebViewServiceCollectionExtensions.AddMauiBlazorWebView)}' in the application startup code.");
			}
#endif
			_logger = logger;

			_webview = webview;
			_contentRootRelativeToAppRoot = contentRootRelativeToAppRoot;
		}

		/// <inheritdoc />
		protected override void NavigateCore(Uri absoluteUri)
		{
			_logger.NavigatingToUri(absoluteUri);
			_webview.LoadUrl(absoluteUri.AbsoluteUri);
		}

		/// <inheritdoc />
		protected override void SendMessage(string message)
		{
			// Not WebView.PostWebMessage: Chromium drops its messages while the page is paused (e.g. at a JavaScript
			// breakpoint), which loses render batches. A port holds its messages until the page resumes.
			// The undisposed wrapper would keep the Java message, with a copy of the text, alive until the next .NET GC.
			using var webMessage = new WebMessage(message);
			_nativePort?.PostMessage(webMessage);
		}

		internal bool TryGetResponseContentInternal(string uri, bool allowFallbackOnHostPage, out int statusCode, out string statusMessage, out Stream content, out IDictionary<string, string> headers)
		{
			var defaultResult = TryGetResponseContent(uri, allowFallbackOnHostPage, out statusCode, out statusMessage, out content, out headers);

			// Deliberately goes through the same public seam an external backend uses, so the in-box
			// handlers dogfood it. The caller owns the response, so applying the content is done here.
			var hotReloadedResult = BlazorWebViewStaticContentHotReload.TryGetUpdatedStaticContent(
				_contentRootRelativeToAppRoot, uri, out var hotReloadedContent, out var hotReloadedContentType);
			if (hotReloadedResult)
			{
				statusCode = 200;
				content?.Dispose();
				content = hotReloadedContent!;
				if (hotReloadedContentType is not null)
				{
					headers["Content-Type"] = hotReloadedContentType;
				}
			}

			return defaultResult || hotReloadedResult;
		}

		internal void SetUpMessageChannel()
		{
			// These ports will be closed automatically when the webview gets disposed.
			var nativeToJSPorts = _webview.CreateWebMessageChannel();
			var nativePort = nativeToJSPorts[0];

			var nativeToJs = new BlazorWebMessageCallback(message =>
			{
				// Set here and not when the channel is created, because the page ignores a new port if it already has one.
				_nativePort = nativePort;

				MessageReceived(AppOriginUri, message!);
			});

			var destPort = new[] { nativeToJSPorts[1] };

			nativePort.SetWebMessageCallback(nativeToJs);

			using var webMessage = new WebMessage("capturePort", destPort);
			_webview.PostWebMessage(webMessage, AndroidAppOriginUri);
		}

		private class BlazorWebMessageCallback : WebMessagePort.WebMessageCallback
		{
			private readonly Action<string?> _onMessageReceived;

			public BlazorWebMessageCallback(Action<string?> onMessageReceived)
			{
				_onMessageReceived = onMessageReceived ?? throw new ArgumentNullException(nameof(onMessageReceived));
			}

			public override void OnMessage(WebMessagePort? port, WebMessage? message)
			{
				if (message is null)
				{
					throw new ArgumentNullException(nameof(message));
				}

				var data = message.Data;
				message.Dispose();

				_onMessageReceived(data);
			}
		}
	}
}
