using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components.WebView;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Maui;
using Microsoft.Maui.Handlers;

namespace Microsoft.AspNetCore.Components.WebView.Maui
{
#if ANDROID
	[SupportedOSPlatform(BlazorWebView.AndroidSupportedOSPlatformVersion)]
#elif IOS
	[SupportedOSPlatform(BlazorWebView.iOSSupportedOSPlatformVersion)]
#elif MACCATALYST
	[SupportedOSPlatform(BlazorWebView.MacCatalystSupportedOSPlatformVersion)]
#endif
	public partial class BlazorWebViewHandler : IBlazorWebViewHandler
	{
		private const string UseBlockingDisposalSwitch = "BlazorWebView.UseBlockingDisposal";

		private static bool IsBlockingDisposalEnabled =>
			AppContext.TryGetSwitch(UseBlockingDisposalSwitch, out var enabled) && enabled;

		/// <summary>
		/// This field is part of MAUI infrastructure and is not intended for use by application code.
		/// </summary>
		public static PropertyMapper<IBlazorWebView, BlazorWebViewHandler> BlazorWebViewMapper = new(ViewMapper)
		{
			[nameof(IBlazorWebView.HostPage)] = MapHostPage,
			[nameof(IBlazorWebView.RootComponents)] = MapRootComponents,
#if WINDOWS
            [nameof(IView.FlowDirection)] = MapFlowDirection,
#endif

		};

		/// <summary>
		/// Initializes a new instance of <see cref="BlazorWebViewHandler"/> with default mappings.
		/// </summary>
		public BlazorWebViewHandler() : this(BlazorWebViewMapper)
		{
		}

		/// <summary>
		/// Initializes a new instance of <see cref="BlazorWebViewHandler"/> using the specified mappings.
		/// </summary>
		/// <param name="mapper">The property mappings.</param>
		public BlazorWebViewHandler(PropertyMapper? mapper) : base(mapper ?? BlazorWebViewMapper)
		{
		}

		IFileProvider IBlazorWebViewHandler.CreateFileProvider(string contentRootDir) =>
			CreateFileProvider(contentRootDir);

		Task<bool> IBlazorWebViewHandler.TryDispatchAsync(Action<IServiceProvider> workItem) =>
			TryDispatchAsync(workItem);

		internal BlazorWebViewDeveloperTools DeveloperTools => MauiContext!.Services.GetRequiredService<BlazorWebViewDeveloperTools>();

		/// <summary>
		/// Maps the <see cref="IBlazorWebView.HostPage"/> property to the specified handler.
		/// </summary>
		/// <param name="handler">The <see cref="BlazorWebViewHandler"/>.</param>
		/// <param name="webView">The <see cref="IBlazorWebView"/>.</param>
		public static void MapHostPage(BlazorWebViewHandler handler, IBlazorWebView webView)
		{
#if PLATFORM
			handler.HostPage = webView.HostPage;
			handler.StartWebViewCoreOrRenderAppType();
#endif
		}

		/// <summary>
		/// Maps the <see cref="IBlazorWebView.RootComponents"/> property to the specified handler.
		/// </summary>
		/// <param name="handler">The <see cref="BlazorWebViewHandler"/>.</param>
		/// <param name="webView">The <see cref="IBlazorWebView"/>.</param>
		public static void MapRootComponents(BlazorWebViewHandler handler, IBlazorWebView webView)
		{
#if PLATFORM
			handler.RootComponents = webView.RootComponents;
			handler.StartWebViewCoreOrRenderAppType();
#endif
		}

		internal bool IsWebViewStarted
		{
			get
			{
#if PLATFORM
				return _webviewManager is not null;
#else
				return false;
#endif
			}
		}

#if PLATFORM
		private BlazorWebViewHostPageProvider? _hostPageProvider;

		private static Uri HostOrigin =>
#if IOS || MACCATALYST
			AppOriginUri;
#else
			new($"https://{BlazorWebView.AppHostAddress}/");
#endif

		// Mappers call this several times while connecting. The provider starts the latest request once.
		private void StartWebViewCoreOrRenderAppType()
		{
			if (IsWebViewStarted || PlatformView is null || CurrentHostPageRequest() is not { } request)
				return;

			_hostPageProvider ??= request.Services.GetService<BlazorWebViewHostPageProvider>() ?? new();
			_hostPageProvider.Request(request, IsCurrentHostPageRequest, StartCurrentHostPage);
		}

		[UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "Source-generated XAML and SetAppType preserve the host type. Runtime XAML and dynamic assignments must preserve it as documented.")]
		[UnconditionalSuppressMessage("Trimming", "IL2067", Justification = "Source-generated XAML and SetAppType preserve the host type. Runtime XAML and dynamic assignments must preserve it as documented.")]
		private BlazorWebViewHostPageRequest? CurrentHostPageRequest()
		{
			if (Services is not { } services || VirtualView is not { } view)
				return null;

			if (view is BlazorWebView { AppType: { } appType } blazorWebView)
			{
				// Wait for RootComponents so the host's own roots can be validated against them.
				return RootComponents is null
					? null
					: new(null, appType, blazorWebView.AppRootElementId, view.StartPath, HostOrigin, services);
			}

			return HostPage is null ? null : new(HostPage, null, null, view.StartPath, HostOrigin, services);
		}

		private bool IsCurrentHostPageRequest(BlazorWebViewHostPageRequest request)
		{
			// The handler may have disconnected or started while an AppType rendered.
			if (IsWebViewStarted || PlatformView is null || VirtualView?.Handler != this)
				return false;

			// Inputs may change without a remap. Start only with the page they currently describe.
			if (CurrentHostPageRequest() != request)
			{
				StartWebViewCoreOrRenderAppType();
				return false;
			}

			return true;
		}

		private void StartCurrentHostPage(BlazorWebViewHostPageRequest request, BlazorWebViewHostPage hostPage)
		{
			hostPage.ValidateRootComponents(RootComponents);
			StartWebViewCore(request.Services, hostPage);
		}

		private IFileProvider CreateStartupFileProvider(BlazorWebViewHostPage hostPage) =>
			hostPage.WrapFileProvider(VirtualView.CreateFileProvider(hostPage.ContentRoot));

		private string? HostPage { get; set; }

		internal void UrlLoading(UrlLoadingEventArgs args) =>
			VirtualView.UrlLoading(args);

		internal void ProcessTerminated(WebProcessTerminatedEventArgs args) =>
			VirtualView.ProcessTerminated(args);

		private RootComponentsCollection? _rootComponents;
		private RootComponent[] _rootComponentsSnapshot = Array.Empty<RootComponent>();

		private void DisconnectRootComponents()
		{
			_hostPageProvider?.Reset();
			if (_rootComponents != null)
			{
				_rootComponents.CollectionChanged -= OnRootComponentsCollectionChanged;
				_rootComponents = null;
			}
			_rootComponentsSnapshot = Array.Empty<RootComponent>();
		}

		private RootComponentsCollection? RootComponents
		{
			get => _rootComponents;
			set
			{
				if (ReferenceEquals(_rootComponents, value))
					return;

				if (_rootComponents != null)
				{
					// Remove any previously-known root components and unhook events
					_rootComponents.Clear();
					_rootComponents.CollectionChanged -= OnRootComponentsCollectionChanged;
				}

				_rootComponents = value;
				_rootComponentsSnapshot = value?.ToArray() ?? Array.Empty<RootComponent>();

				if (_rootComponents != null)
				{
					// Add new root components and hook events
					if (_rootComponents.Count > 0 && _webviewManager != null)
					{
						_webviewManager.Dispatcher.AssertAccess();
						foreach (var component in _rootComponents)
						{
							_ = component.AddToWebViewManagerAsync(_webviewManager);
						}
					}
					_rootComponents.CollectionChanged += OnRootComponentsCollectionChanged;
				}
			}
		}

		private void OnRootComponentsCollectionChanged(object? sender, global::System.Collections.Specialized.NotifyCollectionChangedEventArgs eventArgs)
		{
			// Reset does not include the removed items, so capture the previous collection before updating it.
			var previousComponents = _rootComponentsSnapshot;
			var currentComponents = _rootComponents?.ToArray() ?? Array.Empty<RootComponent>();
			_rootComponentsSnapshot = currentComponents;
			var isReset = eventArgs.Action == global::System.Collections.Specialized.NotifyCollectionChangedAction.Reset;
			var newItems = isReset ? currentComponents : eventArgs.NewItems?.Cast<RootComponent>() ?? Enumerable.Empty<RootComponent>();
			var oldItems = isReset ? previousComponents : eventArgs.OldItems?.Cast<RootComponent>() ?? Enumerable.Empty<RootComponent>();

			// If we haven't initialized yet, this is a no-op
			if (_webviewManager is { } manager)
			{
				var logger = Services!.GetService<ILogger<BlazorWebViewHandler>>()
					?? NullLogger<BlazorWebViewHandler>.Instance;

				// Dispatch because this is going to be async, and we want to catch any errors
				var dispatchTask = manager.Dispatcher.InvokeAsync(async () =>
				{
					if (!ReferenceEquals(_webviewManager, manager))
						return;

					// Add has no OldItems and Remove has no NewItems.
					var newItems = (eventArgs.NewItems ?? global::System.Array.Empty<object>()).Cast<RootComponent>();
					var oldItems = (eventArgs.OldItems ?? global::System.Array.Empty<object>()).Cast<RootComponent>();

					foreach (var item in newItems.Except(oldItems))
					{
						await item.AddToWebViewManagerAsync(manager);
					}

					foreach (var item in oldItems.Except(newItems))
					{
						// A rejected duplicate of a page-owned root must not remove the page's registration.
						if (_hostPageProvider?.StartedPage?.OwnsSelector(item.Selector) != true)
							await item.RemoveFromWebViewManagerAsync(manager);
					}
				});
				_ = dispatchTask.ObserveExceptionsAsync(logger);
			}
		}
#endif
	}
}