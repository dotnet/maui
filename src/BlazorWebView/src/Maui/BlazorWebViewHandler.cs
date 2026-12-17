using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components.WebView;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Maui;
using Microsoft.Maui.Dispatching;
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
		private HostStartup? _hostStartup;
		private IReadOnlyList<HybridRootComponentRegistration>? _hostRoots;

		private sealed record HostStartup(Type AppType, string? RootElementId, string StartPath, IServiceProvider Services)
		{
			// A provider's own Equals must not merge distinct service scopes.
			public bool Equals(HostStartup? other) =>
				other is not null && AppType == other.AppType && RootElementId == other.RootElementId &&
				StartPath == other.StartPath && ReferenceEquals(Services, other.Services);

			public override int GetHashCode() =>
				HashCode.Combine(AppType, RootElementId, StartPath, RuntimeHelpers.GetHashCode(Services));
		}

		private static Uri HostOrigin =>
#if IOS || MACCATALYST
			AppOriginUri;
#else
			new($"https://{BlazorWebView.AppHostAddress}/");
#endif

		// AppType startup needs both mappers and the rendered document. The legacy HostPage path
		// still starts synchronously.
		[UnconditionalSuppressMessage("Trimming", "IL2067",
			Justification = "Source-generated XAML and SetAppType preserve the host type. Runtime XAML and dynamic assignments must preserve it as documented.")]
		private void StartWebViewCoreOrRenderAppType()
		{
			if (IsWebViewStarted)
				return;

			if (VirtualView is not BlazorWebView { AppType: { } appType } view)
			{
				_hostStartup = null;
				if (HostPage is not null && Services is { } legacyServices)
					StartWebViewCore(legacyServices, HostPage, document: null);
				return;
			}

			if (RootComponents is null || PlatformView is null || CurrentHostStartup() is not { } startup)
				return;

			// Record equality defines one startup; an equal pending render is reused.
			if (startup == _hostStartup)
				return;

			_hostStartup = startup;
			var services = startup.Services;
			var dispatcher = services.GetRequiredService<IDispatcher>();
			var logger = services.GetService<ILogger<BlazorWebViewHandler>>() ?? NullLogger<BlazorWebViewHandler>.Instance;
			var render = Task.Run(() => PreparedHostDocument.RenderAsync(appType, services, HostOrigin, startup.StartPath, startup.RootElementId, logger));
			_ = RenderAppTypeThenStartAsync(view, startup, render, dispatcher, logger).ObserveExceptionsAsync(logger, nameof(RenderAppTypeThenStartAsync));
		}

		private HostStartup? CurrentHostStartup() =>
			VirtualView is BlazorWebView { AppType: { } appType } view && Services is { } services
				? new HostStartup(appType, view.AppRootElementId, view.StartPath, services)
				: null;

		private async Task RenderAppTypeThenStartAsync(
			BlazorWebView view, HostStartup startup, Task<PreparedHostDocument> render, IDispatcher dispatcher, ILogger logger)
		{
			await ((Task)render).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			var applied = false;
			await dispatcher.DispatchAsync(() =>
			{
				if (!ReferenceEquals(_hostStartup, startup) || PlatformView is null ||
					!ReferenceEquals(VirtualView, view) || !ReferenceEquals(view.Handler, this))
					return;

				_hostStartup = null;
				if (CurrentHostStartup() != startup)
				{
					StartWebViewCoreOrRenderAppType();
					return;
				}

				applied = true;
				var document = render.GetAwaiter().GetResult();
				ValidateHostRoots(document);
				StartWebViewCore(startup.Services, hostPage: null, document);
			}).ConfigureAwait(false);

			// A failed current render surfaces through DispatchAsync. A superseded failure is no longer actionable.
			if (!applied && render.Exception is { } superseded)
				logger.LogDebug(superseded, "A superseded BlazorWebView AppType host render failed.");
		}

		private static (string ContentRoot, string HostPath) GetHostPaths(string? hostPage, PreparedHostDocument? document)
		{
			if (document is not null)
				return (PreparedHostDocument.ContentRoot, document.Path);

			var contentRoot = Path.GetDirectoryName(hostPage!) ?? string.Empty;
			return (contentRoot, contentRoot.Length == 0 ? hostPage! : Path.GetRelativePath(contentRoot, hostPage!));
		}

		private IFileProvider CreateStartupFileProvider(string contentRoot, PreparedHostDocument? document)
		{
			var files = VirtualView.CreateFileProvider(contentRoot);
			return document?.WrapFileProvider(files) ?? files;
		}

		private void ValidateHostRoots(PreparedHostDocument document)
		{
			var selectors = new HashSet<string>(StringComparer.Ordinal);
			foreach (var root in document.Page.Registrations)
			{
				if (!selectors.Add(root.Selector) || RootComponents!.Any(userRoot => userRoot?.Selector == root.Selector))
					throw new InvalidOperationException($"The BlazorWebView AppType host has more than one root component for selector '{root.Selector}'.");
			}
		}

		private void AddHostRoots(WebViewManager manager, PreparedHostDocument? document)
		{
			_hostRoots = document?.Page.Registrations;
			if (document is null)
				return;

			foreach (var root in document.Page.Registrations)
			{
				var parameters = root.Parameters is null ? ParameterView.Empty : ParameterView.FromDictionary(root.Parameters);
				// No page is attached yet, so this only updates the manager's registration table.
				_ = manager.AddRootComponentAsync(root.ComponentType, root.Selector, parameters);
			}
		}

		private string? HostPage { get; set; }

		internal void UrlLoading(UrlLoadingEventArgs args) =>
			VirtualView.UrlLoading(args);

		internal void ProcessTerminated(WebProcessTerminatedEventArgs args) =>
			VirtualView.ProcessTerminated(args);

		private RootComponentsCollection? _rootComponents;

		private void DisconnectRootComponents()
		{
			_hostStartup = null;
			_hostRoots = null;
			if (_rootComponents != null)
			{
				_rootComponents.CollectionChanged -= OnRootComponentsCollectionChanged;
				_rootComponents = null;
			}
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
			// If we haven't initialized yet, this is a no-op
			if (_webviewManager is { } manager)
			{
				var hostRoots = _hostRoots;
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
						// A rejected duplicate in the public collection does not own the generated root.
						if (hostRoots?.Any(root => root.Selector == item.Selector) != true)
							await item.RemoveFromWebViewManagerAsync(manager);
					}
				});
				_ = dispatchTask.ObserveExceptionsAsync(logger);
			}
		}
#endif
	}
}