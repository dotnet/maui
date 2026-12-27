using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Maui.Dispatching;

namespace Microsoft.AspNetCore.Components.WebView.Maui
{
	/// <summary>The inputs that determine a <see cref="BlazorWebView"/>'s host page.</summary>
	internal sealed record BlazorWebViewHostPageRequest(
		string? HostPage,
		[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)][property: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] Type? AppType,
		string? RootElementId,
		string StartPath,
		Uri AppOrigin,
		IServiceProvider Services);

	/// <summary>
	/// Provides the host page for one <see cref="BlazorWebViewHandler"/> connection. A
	/// <see cref="BlazorWebView.HostPage"/> file is available immediately. An
	/// <see cref="BlazorWebView.AppType"/> is rendered off the UI thread, and only the latest request starts.
	/// </summary>
	/// <remarks>
	/// Registered as transient: each handler owns one. It holds no disposable resources, so the
	/// root service provider does not track it.
	/// </remarks>
	internal sealed class BlazorWebViewHostPageProvider
	{
		private BlazorWebViewHostPageRequest? _pending;

		/// <summary>The page the handler started with, until <see cref="Reset"/>.</summary>
		public BlazorWebViewHostPage? StartedPage { get; private set; }

		/// <summary>
		/// Supplies the host page for <paramref name="request"/> to <paramref name="start"/> on the UI thread,
		/// unless a later request or <see cref="Reset"/> supersedes it. An equal pending request is reused.
		/// </summary>
		/// <param name="request">The current host page inputs.</param>
		/// <param name="isCurrent">Checks the handler's current inputs and requests a new render if they changed.</param>
		/// <param name="start">Starts the web view.</param>
		public void Request(BlazorWebViewHostPageRequest request, Func<BlazorWebViewHostPageRequest, bool> isCurrent, Action<BlazorWebViewHostPageRequest, BlazorWebViewHostPage> start)
		{
			if (request.AppType is not { } appType)
			{
				_pending = null;
				if (request.HostPage is { } hostPage && isCurrent(request))
					Start(request, BlazorWebViewHostPage.FromFile(hostPage), start);
				return;
			}

			if (request == _pending)
				return;

			_pending = request;
			var services = request.Services;
			var dispatcher = services.GetRequiredService<IDispatcher>();
			var logger = services.GetService<ILogger<BlazorWebViewHostPageProvider>>() ?? NullLogger<BlazorWebViewHostPageProvider>.Instance;
			var render = Task.Run(() => RenderedHostPage.RenderAsync(appType, services, request.AppOrigin, request.StartPath, request.RootElementId, logger));
			_ = StartWhenRenderedAsync(request, render, dispatcher, logger, isCurrent, start).ObserveExceptionsAsync(logger, nameof(StartWhenRenderedAsync));
		}

		/// <summary>Abandons a pending render, for example on disconnect.</summary>
		public void Reset()
		{
			_pending = null;
			StartedPage = null;
		}

		private void Start(BlazorWebViewHostPageRequest request, BlazorWebViewHostPage page, Action<BlazorWebViewHostPageRequest, BlazorWebViewHostPage> start)
		{
			start(request, page);
			StartedPage = page;
		}

		private async Task StartWhenRenderedAsync(
			BlazorWebViewHostPageRequest request,
			Task<BlazorWebViewHostPage> render,
			IDispatcher dispatcher,
			ILogger logger,
			Func<BlazorWebViewHostPageRequest, bool> isCurrent,
			Action<BlazorWebViewHostPageRequest, BlazorWebViewHostPage> start)
		{
			await ((Task)render).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			var applied = false;
			await dispatcher.DispatchAsync(() =>
			{
				if (!ReferenceEquals(_pending, request))
					return;

				_pending = null;
				if (!isCurrent(request))
					return;

				applied = true;
				// A render failure surfaces here. AppType never falls back to HostPage.
				Start(request, render.GetAwaiter().GetResult(), start);
			}).ConfigureAwait(false);

			// A failed current render surfaces through DispatchAsync. A superseded failure is no longer actionable.
			if (!applied && render.Exception is { } superseded)
				logger.LogDebug(superseded, "A superseded BlazorWebView AppType host render failed.");
		}
	}
}
