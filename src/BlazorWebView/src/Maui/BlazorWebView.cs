using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.FileProviders;
using Microsoft.Maui;
using Microsoft.Maui.Controls;

namespace Microsoft.AspNetCore.Components.WebView.Maui
{
	[AttributeUsage(AttributeTargets.Property)]
	internal sealed class XamlTypeDependencyAttribute : Attribute
	{
		public XamlTypeDependencyAttribute(DynamicallyAccessedMemberTypes memberTypes)
		{
			MemberTypes = memberTypes;
		}

		public DynamicallyAccessedMemberTypes MemberTypes { get; }
	}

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

		private Type? _appType;
		private string? _appRootElementId;

		/// <summary>
		/// Gets or sets the type of a root component that renders the entire host HTML document (the
		/// hybrid equivalent of a Blazor Web App's <c>App.razor</c>).
		/// <para>
		/// When set, the component is statically rendered to produce the host page, so a physical
		/// <see cref="HostPage"/> file (such as <c>wwwroot/index.html</c>) is not used. Interactive
		/// components declared inside it with a render mode (for example
		/// <c>&lt;Routes @rendermode="InteractiveAuto" /&gt;</c> or
		/// <c>&lt;HeadOutlet @rendermode="InteractiveAuto" /&gt;</c>) are automatically attached to the
		/// live document, so an explicit <see cref="RootComponents"/> entry is not required either.
		/// Interactive boundaries that render table structure, such as rows, must instead enclose
		/// the table; boundaries for cell content can be placed inside a table cell.
		/// </para>
		/// <para>The value can be changed before startup or after the handler disconnects, not while a WebView is running.</para>
		/// <para>
		/// Trimming/NativeAOT: source-generated XAML preserves all members when this property is assigned
		/// a statically specified <c>{x:Type}</c>. In C#, use <see cref="SetAppType{TApp}"/> for a statically
		/// known type. For direct C# assignments, runtime XAML, or a dynamically computed type,
		/// preserve its members explicitly, for example with <c>[DynamicDependency]</c> or a trimming descriptor.
		/// </para>
		/// </summary>
		[XamlTypeDependency(DynamicallyAccessedMemberTypes.All)]
		public Type? AppType
		{
			get => _appType;
			set
			{
				if (_appType == value)
				{
					return;
				}

				if (Handler is BlazorWebViewHandler { IsWebViewStarted: true })
				{
					throw new InvalidOperationException($"Cannot change {nameof(AppType)} while the BlazorWebView is running.");
				}

				_appType = value;
				Handler?.UpdateValue(nameof(HostPage));
			}
		}

		/// <summary>Sets the host document component type and preserves its members for trimming.</summary>
		/// <typeparam name="TApp">The Razor component that renders the host document.</typeparam>
		public void SetAppType<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TApp>()
			where TApp : IComponent
			=> AppType = typeof(TApp);

		/// <summary>
		/// Gets or sets the HTML id of the first interactive mount in the host document, excluding
		/// <see cref="HeadOutlet"/>. For example, set this to <c>app</c> to retain existing <c>#app</c> CSS.
		/// The default is <see langword="null"/>, which emits no id.
		/// </summary>
		/// <remarks>The id must be unique in the document. Set this before the WebView starts.</remarks>
		public string? AppRootElementId
		{
			get => _appRootElementId;
			set
			{
				if (_appRootElementId == value)
					return;

				if (value is not null && (value.Length == 0 || value.AsSpan().IndexOfAny(" \t\r\n\f\0") >= 0))
					throw new ArgumentException("The HTML id must be nonempty and cannot contain ASCII whitespace or null characters.", nameof(value));

				if (Handler is BlazorWebViewHandler { IsWebViewStarted: true })
					throw new InvalidOperationException($"Cannot change {nameof(AppRootElementId)} while the BlazorWebView is running.");

				_appRootElementId = value;
				if (AppType is not null)
				{
					Handler?.UpdateValue(nameof(HostPage));
				}
			}
		}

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
		public virtual IFileProvider CreateFileProvider(string contentRootDir) =>
			GetBlazorWebViewHandler().CreateFileProvider(contentRootDir);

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
