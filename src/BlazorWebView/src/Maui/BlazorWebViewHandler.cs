using System;
using System.Linq;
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
		private (Task Render, object Token)? _appTypeStartup;

		// AppType startup needs both mappers and the rendered document. The legacy HostPage path
		// still starts synchronously.
		private void StartWebViewCoreOrRenderAppType()
		{
			if (VirtualView is BlazorWebView { AppType: not null } appTypeView)
			{
				if (RootComponents is null || Services is not { } services || PlatformView is null || IsWebViewStarted)
				{
					return;
				}

				if (!appTypeView.IsAppTypeRendered)
				{
					var render = appTypeView.GetAppTypeRenderAsync(services, _appTypeStartup?.Render);
					if (ReferenceEquals(_appTypeStartup?.Render, render))
					{
						return;
					}

					var token = new object();
					_appTypeStartup = (render, token);
					var dispatcher = services.GetRequiredService<IDispatcher>();
					var logger = services.GetService<ILogger<BlazorWebViewHandler>>() ?? NullLogger<BlazorWebViewHandler>.Instance;
					_ = RenderAppTypeThenStartAsync(appTypeView, render, token, dispatcher, logger).ObserveExceptionsAsync(logger);
					return;
				}
			}

			_appTypeStartup = null;
			StartWebViewCoreIfPossible();
		}

		private async Task RenderAppTypeThenStartAsync(
			BlazorWebView appTypeView,
			Task<(HybridHostPageResult Result, StaticWebAssetsManifest? Manifest)> render,
			object token,
			IDispatcher dispatcher,
			ILogger logger)
		{
			try
			{
				await render.ConfigureAwait(false);
			}
			catch (Exception ex)
			{
				logger.LogError(ex, "Failed to render the BlazorWebView AppType host document.");
			}

			bool IsCurrentStartup() =>
				ReferenceEquals(_appTypeStartup?.Token, token) && PlatformView is not null
				&& ReferenceEquals(VirtualView, appTypeView) && ReferenceEquals(appTypeView.Handler, this);

			void ApplyAndStart()
			{
				if (!IsCurrentStartup())
				{
					return;
				}

				try
				{
					if ((appTypeView.IsAppTypeRendered || appTypeView.TryApplyAppTypeRender(render)) && IsCurrentStartup())
					{
						// On render failure, keep the ordinary HostPage fallback.
						StartWebViewCoreIfPossible();
					}
				}
				finally
				{
					if (ReferenceEquals(_appTypeStartup?.Token, token))
					{
						_appTypeStartup = null;
					}
				}
			}

			// Queue even if the render already completed. RootComponents notifications can
			// synchronously reconnect a handler while another startup is still applying its result.
			await dispatcher.DispatchAsync(ApplyAndStart).ConfigureAwait(false);
		}

		private string? HostPage { get; set; }

		internal void UrlLoading(UrlLoadingEventArgs args) =>
			VirtualView.UrlLoading(args);

		internal void ProcessTerminated(WebProcessTerminatedEventArgs args) =>
			VirtualView.ProcessTerminated(args);

		private RootComponentsCollection? _rootComponents;

		private void DisconnectRootComponents()
		{
			_appTypeStartup = null;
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
			if (_webviewManager != null)
			{
				var logger = Services!.GetService<ILogger<BlazorWebViewHandler>>()
					?? NullLogger<BlazorWebViewHandler>.Instance;

				// Dispatch because this is going to be async, and we want to catch any errors
				var dispatchTask = _webviewManager.Dispatcher.InvokeAsync(async () =>
				{
					// Add has no OldItems and Remove has no NewItems.
					var newItems = (eventArgs.NewItems ?? global::System.Array.Empty<object>()).Cast<RootComponent>();
					var oldItems = (eventArgs.OldItems ?? global::System.Array.Empty<object>()).Cast<RootComponent>();

					foreach (var item in newItems.Except(oldItems))
					{
						await item.AddToWebViewManagerAsync(_webviewManager);
					}

					foreach (var item in oldItems.Except(newItems))
					{
						await item.RemoveFromWebViewManagerAsync(_webviewManager);
					}
				});
				_ = dispatchTask.ObserveExceptionsAsync(logger);
			}
		}
#endif
	}
}