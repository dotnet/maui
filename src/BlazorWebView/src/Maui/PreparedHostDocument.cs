using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace Microsoft.AspNetCore.Components.WebView.Maui
{
	internal sealed record PreparedHostDocument(HybridHostPageResult Page, StaticWebAssetsManifest? Manifest)
	{
		internal const string ContentRoot = "wwwroot";

		// The static web assets provider can precede the supplied provider. Do not reuse the app's index.html.
		internal string Path { get; } = $"__maui_app_{Guid.NewGuid():N}.html";

		internal IFileProvider WrapFileProvider(IFileProvider files) =>
			new BlazorWebViewFileProvider(files, Path, Page.Html, Manifest);

		internal static async Task<PreparedHostDocument> RenderAsync(
			[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] Type appType,
			IServiceProvider services, Uri appOrigin, string startPath, string? rootElementId, ILogger? logger = null)
		{
			var manifest = await StaticWebAssetsManifest.TryLoadAsync(logger).ConfigureAwait(false);
			// Static rendering and the interactive page each own their scoped services.
			await using var scope = services.CreateAsyncScope();
			var startUri = new Uri(appOrigin, startPath);
			// A navigation outside the app has no corresponding Razor host document URL.
			if (!appOrigin.IsBaseOf(startUri))
				startUri = appOrigin;
			var hostServices = new HostServices(scope.ServiceProvider, new HostNavigationManager(appOrigin, startUri));
			var page = await HybridHostPageRenderer.RenderAsync(hostServices, appType, manifest?.Assets, rootElementId).ConfigureAwait(false);
			return new PreparedHostDocument(page, manifest);
		}

		// The stock WebView NavigationManager isn't initialized until the interactive page attaches.
		// Only the static renderer and its components get this read-only navigation context.
		private sealed class HostServices(IServiceProvider scoped, NavigationManager navigation) : IKeyedServiceProvider
		{
			public object? GetService(Type serviceType)
			{
				if (serviceType == typeof(NavigationManager))
					return navigation;
				if (serviceType == typeof(IServiceProvider))
					return this;
				return scoped.GetService(serviceType);
			}

			public object? GetKeyedService(Type serviceType, object? serviceKey) =>
				(scoped as IKeyedServiceProvider)?.GetKeyedService(serviceType, serviceKey);

			public object GetRequiredKeyedService(Type serviceType, object? serviceKey) =>
				scoped.GetRequiredKeyedService(serviceType, serviceKey);
		}

		private sealed class HostNavigationManager : NavigationManager
		{
			public HostNavigationManager(Uri appOrigin, Uri startUri) => Initialize(appOrigin.AbsoluteUri, startUri.AbsoluteUri);

			protected override void NavigateToCore(string uri, NavigationOptions options) =>
				throw new InvalidOperationException("Navigation requires an interactive BlazorWebView component.");
		}
	}
}
