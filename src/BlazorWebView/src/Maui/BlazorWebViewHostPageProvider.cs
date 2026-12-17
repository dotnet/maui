using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Maui.Dispatching;

namespace Microsoft.AspNetCore.Components.WebView.Maui
{
	/// <summary>
	/// The inputs that determine a <see cref="BlazorWebView"/>'s host page.
	/// </summary>
	internal sealed record BlazorWebViewHostPageRequest(
		string? HostPage,
		[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)][property: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] Type? AppType,
		string? RootElementId,
		string StartPath,
		Uri AppOrigin,
		IServiceProvider Services)
	{
		// A provider's own Equals must not merge distinct service scopes.
		public bool Equals(BlazorWebViewHostPageRequest? other) =>
			other is not null && HostPage == other.HostPage && AppType == other.AppType &&
			RootElementId == other.RootElementId && StartPath == other.StartPath &&
			AppOrigin == other.AppOrigin && ReferenceEquals(Services, other.Services);

		public override int GetHashCode() =>
			HashCode.Combine(HostPage, AppType, RootElementId, StartPath, AppOrigin, RuntimeHelpers.GetHashCode(Services));
	}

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

		/// <summary>Gets the host page the current connection started with.</summary>
		public BlazorWebViewHostPage? StartedPage { get; private set; }

		/// <summary>
		/// Supplies the host page for <paramref name="request"/> to <paramref name="tryStart"/> on the UI thread,
		/// unless a later request or <see cref="Reset"/> supersedes it. An equal pending request is reused.
		/// </summary>
		/// <param name="request">The current host page inputs.</param>
		/// <param name="tryStart">Starts the web view and returns <see langword="true"/>, or returns <see langword="false"/> if it cannot start with this page.</param>
		public void Request(BlazorWebViewHostPageRequest request, Func<BlazorWebViewHostPageRequest, BlazorWebViewHostPage, bool> tryStart)
		{
			if (request.AppType is not { } appType)
			{
				_pending = null;
				if (request.HostPage is { } hostPage)
					Start(request, new StaticHostPage(hostPage), tryStart);
				return;
			}

			if (request == _pending)
				return;

			_pending = request;
			var services = request.Services;
			var dispatcher = services.GetRequiredService<IDispatcher>();
			var logger = services.GetService<ILogger<BlazorWebViewHostPageProvider>>() ?? NullLogger<BlazorWebViewHostPageProvider>.Instance;
			var render = Task.Run(() => RenderedHostPage.RenderAsync(appType, services, request.AppOrigin, request.StartPath, request.RootElementId, logger));
			_ = StartWhenRenderedAsync(request, render, dispatcher, logger, tryStart).ObserveExceptionsAsync(logger, nameof(StartWhenRenderedAsync));
		}

		/// <summary>Abandons a pending render and forgets the started page, for example on disconnect.</summary>
		public void Reset()
		{
			_pending = null;
			StartedPage = null;
		}

		private void Start(BlazorWebViewHostPageRequest request, BlazorWebViewHostPage page, Func<BlazorWebViewHostPageRequest, BlazorWebViewHostPage, bool> tryStart)
		{
			// Publish first: startup registers the page's roots, and collection changes during startup must see them.
			// A throw leaves the manager created, so the page stays published.
			StartedPage = page;
			if (!tryStart(request, page) && ReferenceEquals(StartedPage, page))
				StartedPage = null;
		}

		private async Task StartWhenRenderedAsync(
			BlazorWebViewHostPageRequest request,
			Task<RenderedHostPage> render,
			IDispatcher dispatcher,
			ILogger logger,
			Func<BlazorWebViewHostPageRequest, BlazorWebViewHostPage, bool> tryStart)
		{
			await ((Task)render).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			var applied = false;
			await dispatcher.DispatchAsync(() =>
			{
				if (!ReferenceEquals(_pending, request))
					return;

				_pending = null;
				applied = true;
				// A render failure surfaces here. AppType never falls back to HostPage.
				Start(request, render.GetAwaiter().GetResult(), tryStart);
			}).ConfigureAwait(false);

			// A failed current render surfaces through DispatchAsync. A superseded failure is no longer actionable.
			if (!applied && render.Exception is { } superseded)
				logger.LogDebug(superseded, "A superseded BlazorWebView AppType host render failed.");
		}
	}
}
