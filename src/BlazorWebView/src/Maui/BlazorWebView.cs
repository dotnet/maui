using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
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

		/// <summary>
		/// The synthetic host page path used when <see cref="AppType"/> renders the host document.
		/// </summary>
		internal const string AppTypeHostPage = "wwwroot/index.html";

		private Type? _appType;
		private string? _appRootElementId;
		private bool _appTypeRenderApplying;
		private bool _syntheticHostPageApplied;
		private (IServiceProvider Services, Task<(HybridHostPageResult Result, StaticWebAssetsManifest? Manifest)> Render)? _pendingHost;
		private volatile RenderedHost? _renderedHost;
		private List<RootComponent>? _appTypeRootComponents;

		private sealed class RenderedHost(string html, StaticWebAssetsManifest? manifest)
		{
			public string Html { get; } = html;
			public StaticWebAssetsManifest? Manifest { get; } = manifest;
		}

		/// <summary>
		/// Gets or sets the type of a root component that renders the entire host HTML document (the
		/// hybrid equivalent of a Blazor Web App's <c>App.razor</c>).
		/// <para>
		/// When set, the component is statically rendered to produce the host page, so a physical
		/// <see cref="HostPage"/> file (such as <c>wwwroot/index.html</c>) is not required. Interactive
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

				if (_appTypeRenderApplying || Handler is BlazorWebViewHandler { IsWebViewStarted: true })
				{
					throw new InvalidOperationException($"Cannot change {nameof(AppType)} while the BlazorWebView is starting or running.");
				}

				_appType = value;

				// Any change to AppType invalidates a previous render: drop the rendered host page and
				// remove the root components this class appended for it, so a subsequent start renders the
				// new value cleanly instead of ignoring it (non-null -> non-null) or registering a
				// duplicate selector (non-null -> null -> non-null).
				ResetAppTypeRenderState();

				if (value is not null)
				{
					// Provide a synthetic host page so the existing startup and relative-path logic
					// flows unchanged; the rendered document is overlaid onto the file provider at this
					// path. Only applied when the caller has not set an explicit HostPage.
					if (string.IsNullOrEmpty(HostPage))
					{
						HostPage = AppTypeHostPage;
						_syntheticHostPageApplied = true;
					}
				}
				else if (_syntheticHostPageApplied && HostPage == AppTypeHostPage)
				{
					// Clearing AppType: undo the synthetic host page, but only if it is still the one we
					// applied. A caller that set their own HostPage afterwards keeps it.
					HostPage = null;
					_syntheticHostPageApplied = false;
				}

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

				if (_appTypeRenderApplying || Handler is BlazorWebViewHandler { IsWebViewStarted: true })
					throw new InvalidOperationException($"Cannot change {nameof(AppRootElementId)} while the BlazorWebView is starting or running.");

				_appRootElementId = value;
				if (AppType is not null)
				{
					ResetAppTypeRenderState();
					Handler?.UpdateValue(nameof(HostPage));
				}
			}
		}

		// Drops the rendered host page and removes any root components this class appended for the
		// current AppType, so the next render (if any) starts from a clean slate.
		private void ResetAppTypeRenderState()
		{
			_pendingHost = null;
			_renderedHost = null;

			if (_appTypeRootComponents is { } generatedRoots)
			{
				foreach (var rootComponent in generatedRoots)
				{
					RootComponents.Remove(rootComponent);
				}

				generatedRoots.Clear();
			}
		}

		/// <summary>Gets whether the <see cref="AppType"/> host document has been rendered.</summary>
		internal bool IsAppTypeRendered => _renderedHost is not null;

		/// <summary>
		/// Resolves a fingerprinted <c>@Assets</c> request route (for example <c>app.abc123.css</c>) to its
		/// physical asset file under the web root, using the manifest loaded for the current
		/// <see cref="AppType"/> render. Returns <c>false</c> (and echoes the input) when there is no manifest
		/// or the route needs no remapping.
		/// </summary>
		/// <remarks>
		/// On most platforms the wrapped <see cref="BlazorWebViewFileProvider"/> performs this remap, but the
		/// WinUI static-content pipeline serves files from the package folder directly (its
		/// <c>IFileProvider</c> is a <c>NullFileProvider</c>), so it calls this to apply the same remap and
		/// avoid 404s for fingerprinted assets.
		/// </remarks>
		internal bool TryResolveFingerprintedPath(string requestedPath, out string physicalPath)
		{
			if (_renderedHost?.Manifest is { } manifest)
			{
				return manifest.TryResolvePhysicalPath(requestedPath, out physicalPath);
			}

			physicalPath = requestedPath;
			return false;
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
		public virtual IFileProvider CreateFileProvider(string contentRootDir)
		{
			// Call into the platform-specific code to get that platform's asset file provider
			var platformFileProvider = GetBlazorWebViewHandler().CreateFileProvider(contentRootDir);

			// Only overlay a completed AppType document at a configured host path.
			if (AppType is null || HostPage is not { Length: > 0 } hostPage || _renderedHost is not { } renderedHost)
			{
				return platformFileProvider;
			}

			var hostPageRelativePath = Path.GetRelativePath(contentRootDir, hostPage);
			return new BlazorWebViewFileProvider(platformFileProvider, hostPageRelativePath, renderedHost.Html, renderedHost.Manifest);
		}

		// Called on the MAUI dispatcher. A replacement handler can reuse an outstanding render
		// if it uses the same services, but only the current handler can apply it.
		internal Task<(HybridHostPageResult Result, StaticWebAssetsManifest? Manifest)> GetAppTypeRenderAsync(
			IServiceProvider services, Task? currentStartupRender = null)
		{
			if (_pendingHost is { } pending && ReferenceEquals(services, pending.Services)
				&& ((!pending.Render.IsFaulted && !pending.Render.IsCanceled) || ReferenceEquals(pending.Render, currentStartupRender)))
			{
				return pending.Render;
			}

			var appType = AppType!;
			var appRootElementId = AppRootElementId;
			var render = Task.Run(() => RenderAppTypeAsync(appType, services, appRootElementId));
			_pendingHost = (services, render);
			return render;
		}

		// The task's identity invalidates results on reassignment, including A -> B -> A.
		internal bool TryApplyAppTypeRender(Task<(HybridHostPageResult Result, StaticWebAssetsManifest? Manifest)> render)
		{
			if (!ReferenceEquals(_pendingHost?.Render, render))
			{
				return false;
			}

			_appTypeRenderApplying = true;
			try
			{
				if (render.IsCompletedSuccessfully)
				{
					var (result, manifest) = render.GetAwaiter().GetResult();
					ApplyAppTypeRender(result, manifest);
				}
			}
			finally
			{
				_pendingHost = null;
				_appTypeRenderApplying = false;
			}

			return true;
		}

		[UnconditionalSuppressMessage("Trimming", "IL2067",
			Justification = "AppType is set via XAML reflection, so it cannot carry a DynamicallyAccessedMembers annotation. Source-generated XAML roots statically specified x:Type values; runtime XAML and dynamic assignments must preserve the host type as documented.")]
		private static async Task<(HybridHostPageResult, StaticWebAssetsManifest?)> RenderAppTypeAsync(Type appType, IServiceProvider services, string? appRootElementId)
		{
			var logger = services.GetService<ILoggerFactory>()?.CreateLogger<BlazorWebView>();
			var manifest = await StaticWebAssetsManifest.TryLoadAsync(logger).ConfigureAwait(false);

			// Like the per-request scope ASP.NET Core uses for a statically rendered App component, the
			// host render gets its own scope so scoped and disposable services it resolves do not live
			// (and are not shared) for the lifetime of the window. Interactive root components get a
			// separate scope per page load from the WebViewManager.
			await using var scope = services.CreateAsyncScope();
			var result = await HybridHostPageRenderer.RenderAsync(scope.ServiceProvider, appType, manifest?.Assets, appRootElementId).ConfigureAwait(false);
			return (result, manifest);
		}

		private void ApplyAppTypeRender(HybridHostPageResult result, StaticWebAssetsManifest? manifest)
		{
			foreach (var registration in result.Registrations)
			{
				var rootComponent = new RootComponent
				{
					Selector = registration.Selector,
					ComponentType = registration.ComponentType,
					Parameters = registration.Parameters,
				};

				RootComponents.Add(rootComponent);

				// Track what we added so a later AppType change can remove exactly these entries.
				(_appTypeRootComponents ??= new()).Add(rootComponent);
			}

			// Publish one snapshot only after the matching interactive roots are registered.
			_renderedHost = new RenderedHost(result.Html, manifest);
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
