using System;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.FileProviders;
using Microsoft.Maui;
using Microsoft.Maui.Controls;

namespace Microsoft.AspNetCore.Components.WebView.Maui
{
	/// <summary>
	/// A <see cref="View"/> that can render Blazor content.
	/// </summary>
#if ANDROID
	[SupportedOSPlatform(AndroidSupportedOSPlatformVersion)]
#elif IOS
	[SupportedOSPlatform(iOSSupportedOSPlatformVersion)]
#elif MACCATALYST
	[SupportedOSPlatform(MacCatalystSupportedOSPlatformVersion)]
#endif
	public partial class BlazorWebView : View, IBlazorWebView
	{
		// NOTE: keep these in *reasonably* in sync with:
		// * src\BlazorWebView\src\Maui\Microsoft.AspNetCore.Components.WebView.Maui.csproj
		// * src\Templates\src\templates\maui-blazor\MauiApp.1.csproj
		// * src\Templates\src\templates\maui-blazor-solution\MauiApp.1\MauiApp.1.csproj
		// * https://learn.microsoft.com/dotnet/maui/supported-platforms
		internal const string AndroidSupportedOSPlatformVersion = "android24.0";
		internal const string iOSSupportedOSPlatformVersion = "ios15.0";
		internal const string MacCatalystSupportedOSPlatformVersion = "maccatalyst15.0";

		internal static string AppHostAddress { get; } = HostAddressHelper.GetAppHostAddress();

		private readonly JSComponentConfigurationStore _jSComponents = new();

		/// <summary>
		/// Initializes a new instance of <see cref="BlazorWebView"/>.
		/// </summary>
		public BlazorWebView()
		{
			RootComponents = new RootComponentsCollection(_jSComponents);
		}

		/// <inheritdoc />
		JSComponentConfigurationStore IBlazorWebView.JSComponents => _jSComponents;

		/// <summary>
		/// Gets or sets the path to the HTML file to render.
		/// <para>This is an app relative path to the file such as <c>wwwroot\index.html</c></para>
		/// </summary>
		public string? HostPage { get; set; }

		/// <summary>
		/// Bindable property for <see cref="StartPath"/>.
		/// </summary>
		public static readonly BindableProperty StartPathProperty = BindableProperty.Create(nameof(StartPath), typeof(string), typeof(BlazorWebView), "/");

		/// <summary>
		/// Gets or sets the path for initial navigation within the Blazor navigation context when the Blazor component is finished loading.
		/// </summary>
		public string StartPath
		{
			get { return (string)GetValue(StartPathProperty); }
			set { SetValue(StartPathProperty, value); }
		}

		/// <inheritdoc cref="IBlazorWebView.RootComponents" />
		public RootComponentsCollection RootComponents { get; }

		/// <summary>
		/// Gets or sets a callback that determines the <c>Cache-Control</c> header value used for static content
		/// (such as images, fonts, or stylesheets) served from the app's content root.
		/// <para>
		/// By default no callback is set and all served content uses <c>no-cache, max-age=0, must-revalidate,
		/// no-store</c>, which disables WebView caching. Provide a callback to opt specific resources into caching,
		/// which can avoid repeated file reads and reduce image reload flicker when navigating between pages.
		/// Return <see langword="null"/> or an empty string from the callback to keep the default behavior for a
		/// given request. Cache entries remain subject to platform limits, expiration, and eviction.
		/// </para>
		/// <para>
		/// The callback is invoked from the platform's request handling, which may run on a background thread, so it
		/// must not access UI state directly. If the callback throws, the exception is logged and the request falls
		/// back to the default header.
		/// </para>
		/// </summary>
		public Func<BlazorWebViewStaticContentRequest, string?>? StaticContentCacheControlProvider { get; set; }

		/// <summary>
		/// Allows customizing how links are opened.
		/// By default, opens internal links in the webview and external links in an external app.
		/// </summary>
		public event EventHandler<UrlLoadingEventArgs>? UrlLoading;

		/// <summary>
		/// Raised before the web view is initialized. On some platforms this enables customizing the web view configuration.
		/// </summary>
		public event EventHandler<BlazorWebViewInitializingEventArgs>? BlazorWebViewInitializing;

		/// <summary>
		/// Raised after the web view is initialized but before any component has been rendered. The event arguments provide the instance of the platform-specific web view control.
		/// </summary>
		public event EventHandler<BlazorWebViewInitializedEventArgs>? BlazorWebViewInitialized;

		/// <summary>
		/// Raised when a web resource is requested. This event allows the application to intercept the request and provide a
		/// custom response.
		/// The event handler can set the <see cref="WebViewWebResourceRequestedEventArgs.Handled"/> property to true
		/// to indicate that the request has been handled and no further processing is needed. If the event handler does set this
		/// property to true, it must also call the
		/// <see cref="WebViewWebResourceRequestedEventArgs.SetResponse(int, string, System.Collections.Generic.IReadOnlyDictionary{string, string}?, System.IO.Stream?)"/>
		/// or <see cref="WebViewWebResourceRequestedEventArgs.SetResponse(int, string, System.Collections.Generic.IReadOnlyDictionary{string, string}?, System.Threading.Tasks.Task{System.IO.Stream?})"/>
		/// method to provide a response to the request.
		/// </summary>
		public event EventHandler<WebViewWebResourceRequestedEventArgs>? WebResourceRequested;

		/// <summary>
		/// Raised when the process rendering the web content ends unexpectedly, for example because it crashed or the
		/// operating system reclaimed it. The page and the UI state of its components are lost.
		/// <para>
		/// Currently raised on iOS and Mac Catalyst. There the <see cref="BlazorWebView"/> reloads the page after the
		/// event, which starts the Blazor app again, so a handler can save state it wants to restore. While the web view
		/// is not visible (it is not in a window, or its window is in the background), the reload waits until it is.
		/// If the process ends again before the reloaded page has been loaded for 30 seconds, the page is not reloaded
		/// that time, to avoid a crash loop.
		/// </para>
		/// </summary>
		public event EventHandler<WebViewProcessTerminatedEventArgs>? ProcessTerminated;

		/// <inheritdoc />
#if ANDROID
		[System.Runtime.Versioning.SupportedOSPlatform(AndroidSupportedOSPlatformVersion)]
#elif IOS
		[System.Runtime.Versioning.SupportedOSPlatform(iOSSupportedOSPlatformVersion)]
#elif MACCATALYST
		[System.Runtime.Versioning.SupportedOSPlatform(MacCatalystSupportedOSPlatformVersion)]
#endif
		public virtual IFileProvider CreateFileProvider(string contentRootDir)
		{
			// Call into the platform-specific code to get that platform's asset file provider
			return GetBlazorWebViewHandler().CreateFileProvider(contentRootDir);
		}

		/// <summary>
		/// Calls the specified <paramref name="workItem"/> asynchronously and passes in the scoped services available to Razor components.
		/// </summary>
		/// <param name="workItem">The action to call.</param>
		/// <returns>Returns a <see cref="Task"/> representing <c>true</c> if the <paramref name="workItem"/> was called, or <c>false</c> if it was not called because Blazor is not currently running.</returns>
		/// <exception cref="ArgumentNullException">Thrown if <paramref name="workItem"/> is <c>null</c>.</exception>
#if ANDROID
		[System.Runtime.Versioning.SupportedOSPlatform(AndroidSupportedOSPlatformVersion)]
#elif IOS
		[System.Runtime.Versioning.SupportedOSPlatform(iOSSupportedOSPlatformVersion)]
#elif MACCATALYST
		[System.Runtime.Versioning.SupportedOSPlatform(MacCatalystSupportedOSPlatformVersion)]
#endif
		public virtual async Task<bool> TryDispatchAsync(Action<IServiceProvider> workItem)
		{
			ArgumentNullException.ThrowIfNull(workItem);
			var handler = Handler;
			if (handler is null)
			{
				return false;
			}

			return await GetBlazorWebViewHandler(handler).TryDispatchAsync(workItem);
		}

		private IBlazorWebViewHandler GetBlazorWebViewHandler()
		{
			var handler = Handler;
			if (handler is null)
			{
				throw new InvalidOperationException(
					$"{nameof(BlazorWebView)} must be connected to a handler before this operation can be performed.");
			}

			return GetBlazorWebViewHandler(handler);
		}

#if !WINDOWS
		// Windows has its own Window_Destroying (BlazorWebView.Windows.cs), and there Window.Destroying
		// already disconnects the page's handlers.
		private Window? _windowWatchedForDestroying;
		private EventHandler? _windowCreatedHandler;
		private EventHandler? _windowDestroyingHandler;

		/// <inheritdoc/>
		protected override void OnPropertyChanged([CallerMemberName] string? propertyName = null)
		{
			base.OnPropertyChanged(propertyName);

			if (propertyName == nameof(Window))
			{
				WatchWindowForDestroying(Window);
			}
		}

		private void WatchWindowForDestroying(Window? window)
		{
			if (_windowWatchedForDestroying is not null)
			{
				_windowWatchedForDestroying.Created -= _windowCreatedHandler;
				_windowWatchedForDestroying.Destroying -= _windowDestroyingHandler;
			}

			_windowWatchedForDestroying = window;

			if (window is null)
			{
				return;
			}

			// A recreated activity can reuse the same Window without a Window property change.
			if (window.IsDestroyed)
			{
				window.Created += _windowCreatedHandler ??= OnWindowCreated;
			}
			else
			{
				window.Destroying += _windowDestroyingHandler ??= OnWindowDestroying;
			}
		}

		private void OnWindowCreated(object? sender, EventArgs e)
		{
			if (ReferenceEquals(sender, _windowWatchedForDestroying))
			{
				WatchWindowForDestroying(_windowWatchedForDestroying);
			}
		}

		/// <summary>
		/// Window.Destroying disconnects the window's own handler but not this view's: on Android the window
		/// keeps its scope so a recreated activity can reuse it, and on iOS and Mac Catalyst the page stays
		/// connected (https://github.com/dotnet/maui/issues/40928). Nothing else disposes the WebViewManager
		/// then, so the Razor components, their timers and JS calls would keep running next to the app the
		/// next window starts, for the life of the process (https://github.com/dotnet/maui/issues/40056).
		/// </summary>
		private void OnWindowDestroying(object? sender, EventArgs e)
		{
			// An earlier Destroying subscriber can move the page into another window. The event still reaches
			// this callback, because it was raised before the move unsubscribed it.
			if (!ReferenceEquals(sender, _windowWatchedForDestroying))
			{
				return;
			}

			WatchWindowForDestroying(_windowWatchedForDestroying);

			if (Handler is null || IsHandlerDisconnectPolicyManual())
			{
				return;
			}

			this.DisconnectHandlers();
		}

		private bool IsHandlerDisconnectPolicyManual()
		{
			// RealParent, not Parent: a ContentPresenter makes its templated page the Parent of the view it hosts,
			// while a page-level DisconnectHandlers() walks down through the presenter and stops at its policy.
			for (Element? element = this; element is not null and not Microsoft.Maui.Controls.Window; element = element.RealParent)
			{
				if (HandlerProperties.GetDisconnectPolicy(element) == HandlerDisconnectPolicy.Manual)
				{
					return true;
				}
			}

			return false;
		}
#endif

		private static IBlazorWebViewHandler GetBlazorWebViewHandler(IViewHandler handler) =>
			handler as IBlazorWebViewHandler ??
				throw new InvalidOperationException(
					$"The handler type '{handler.GetType().FullName}' must implement {nameof(IBlazorWebViewHandler)}.");

		/// <inheritdoc />
		void IBlazorWebView.UrlLoading(UrlLoadingEventArgs args) =>
			UrlLoading?.Invoke(this, args);

		/// <inheritdoc />
		void IBlazorWebView.BlazorWebViewInitializing(BlazorWebViewInitializingEventArgs args) =>
			BlazorWebViewInitializing?.Invoke(this, args);

		/// <inheritdoc />
		void IBlazorWebView.BlazorWebViewInitialized(BlazorWebViewInitializedEventArgs args) =>
			BlazorWebViewInitialized?.Invoke(this, args);

		/// <inheritdoc />
		void IBlazorWebView.ProcessTerminated(WebProcessTerminatedEventArgs args)
		{
#if ANDROID
			var platformArgs = new PlatformWebViewProcessTerminatedEventArgs(args.Sender, args.RenderProcessGoneDetail);
			var webViewProcessTerminatedEventArgs = new WebViewProcessTerminatedEventArgs(platformArgs);
#elif IOS || MACCATALYST
			var platformArgs = new PlatformWebViewProcessTerminatedEventArgs(args.Sender);
			var webViewProcessTerminatedEventArgs = new WebViewProcessTerminatedEventArgs(platformArgs);
#elif WINDOWS
			var platformArgs = new PlatformWebViewProcessTerminatedEventArgs(args.Sender, args.CoreWebView2ProcessFailedEventArgs);
			var webViewProcessTerminatedEventArgs = new WebViewProcessTerminatedEventArgs(platformArgs);
#else
			var webViewProcessTerminatedEventArgs = new WebViewProcessTerminatedEventArgs();
#endif
			ProcessTerminated?.Invoke(this, webViewProcessTerminatedEventArgs);
		}

		/// <inheritdoc />
		bool IWebRequestInterceptingWebView.WebResourceRequested(WebResourceRequestedEventArgs args)
		{
			var platformArgs = new PlatformWebViewWebResourceRequestedEventArgs(args);
			var e = new WebViewWebResourceRequestedEventArgs(platformArgs);
			WebResourceRequested?.Invoke(this, e);
			return e.Handled;
		}
	}
}
